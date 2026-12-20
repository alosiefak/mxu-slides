namespace MxU.Slides.Core.Branding;

/// <summary>
/// Cuts a logo out of a plain white background, the way you would cut round a sticker with
/// scissors. Most church logos arrive as a JPEG on white; put in a corner over a video, that
/// white square would cover the picture. Everything that is not plain white counts as "ink".
/// One smooth outline is drawn a little way out from the ink, everything inside it is kept
/// exactly as it was (the white inside a badge included), and everything outside becomes
/// see-through. The thin white edge left round the logo is deliberate: dark lettering would
/// vanish on a dark video without it.
/// <para>Pure: it works on plain bytes (blue, green, red, alpha for each dot, rows top to bottom),
/// so a test can check it without any picture library.</para>
/// </summary>
public static class StickerCutout
{
    public sealed record Picture(byte[] Bgra, int Width, int Height);

    /// <summary>A dot darker than this in any colour is ink.</summary>
    public const int WhiteLevel = 238;

    /// <summary>How far the white edge reaches past the ink, as a share of the picture's width.</summary>
    public const double Edge = 0.011;

    /// <summary>Gaps narrower than this (between letters, say) are bridged; a share of the width too.</summary>
    public const double Bridge = 0.02;

    /// <summary>
    /// True when the picture is solid and its border is nearly all plain white: a logo on a white
    /// page, which wants cutting out. A photo, or a picture that is already see-through, is not.
    /// </summary>
    public static bool HasWhiteBackground(byte[] bgra, int width, int height)
    {
        if (width < 8 || height < 8 || bgra.Length < width * height * 4) return false;
        int border = 0, white = 0;
        void Look(int x, int y)
        {
            var i = (y * width + x) * 4;
            border++;
            if (bgra[i + 3] >= 250 && Math.Min(bgra[i], Math.Min(bgra[i + 1], bgra[i + 2])) >= WhiteLevel) white++;
        }
        for (var x = 0; x < width; x++) { Look(x, 0); Look(x, height - 1); }
        for (var y = 1; y < height - 1; y++) { Look(0, y); Look(width - 1, y); }
        return white >= border * 0.97;
    }

    /// <summary>The picture cut out and trimmed to its sticker shape; null when there is no ink at all.</summary>
    public static Picture? Cut(byte[] bgra, int width, int height)
    {
        if (width < 1 || height < 1 || bgra.Length < width * height * 4) return null;
        var edge = Math.Max(2, width * Edge);
        var bridge = Math.Max(2, width * Bridge);
        var pad = (int)Math.Ceiling(edge + bridge) + 4;
        int w = width + 2 * pad, h = height + 2 * pad;

        // 1. Ink: anything solid that is not near-white. Tiny specks (JPEG noise) are thrown away.
        var ink = new bool[w * h];
        var any = false;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var i = (y * width + x) * 4;
                if (bgra[i + 3] < 32 || Math.Min(bgra[i], Math.Min(bgra[i + 1], bgra[i + 2])) >= WhiteLevel) continue;
                ink[(y + pad) * w + x + pad] = true;
                any = true;
            }
        }
        if (!any) return null;
        DropSpecks(ink, w, h, Math.Max(4, (int)(width * (long)height * 0.00002)));
        if (!Array.Exists(ink, on => on)) return null;

        // 2. One smooth shape: grow the ink by bridge + edge, then take the bridge back off. Small
        //    gaps close and stay closed; the outline ends up `edge` outside the ink.
        var grown = Within(DistanceTo(ink, w, h, true), edge + bridge);
        var shape = Beyond(DistanceTo(grown, w, h, false), bridge);

        // 3. Fill the holes: whatever the outside cannot reach is inside (the white of a badge).
        var outside = Flood(shape, w, h);

        // 4. A soft edge about a dot and a half wide, so the outline is not jagged.
        var inside = new bool[w * h];
        for (var i = 0; i < inside.Length; i++) inside[i] = !outside[i];
        var away = DistanceTo(inside, w, h, true);

        var result = new byte[w * h * 4];
        int left = w, top = h, right = -1, bottom = -1;
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var at = y * w + x;
                var alpha = inside[at] ? 1.0 : Math.Clamp(1 - away[at] / 3.0 / 1.5, 0, 1);
                if (alpha <= 0) continue;
                var o = at * 4;
                int sx = x - pad, sy = y - pad;
                if (sx >= 0 && sy >= 0 && sx < width && sy < height)
                {
                    var i = (sy * width + sx) * 4;
                    // A see-through dot of the original counts as the white page it was drawn on.
                    var a = bgra[i + 3] / 255.0;
                    result[o] = (byte)Math.Round(bgra[i] * a + 255 * (1 - a));
                    result[o + 1] = (byte)Math.Round(bgra[i + 1] * a + 255 * (1 - a));
                    result[o + 2] = (byte)Math.Round(bgra[i + 2] * a + 255 * (1 - a));
                }
                else result[o] = result[o + 1] = result[o + 2] = 255;
                result[o + 3] = (byte)Math.Round(alpha * 255);
                if (x < left) left = x;
                if (x > right) right = x;
                if (y < top) top = y;
                if (y > bottom) bottom = y;
            }
        }
        if (right < left) return null;

        // 5. Trim to the sticker, leaving two clear dots round it.
        left = Math.Max(0, left - 2);
        top = Math.Max(0, top - 2);
        right = Math.Min(w - 1, right + 2);
        bottom = Math.Min(h - 1, bottom + 2);
        int tw = right - left + 1, th = bottom - top + 1;
        var trimmed = new byte[tw * th * 4];
        for (var y = 0; y < th; y++)
            Buffer.BlockCopy(result, ((y + top) * w + left) * 4, trimmed, y * tw * 4, tw * 4);
        return new Picture(trimmed, tw, th);
    }

    /// <summary>
    /// For every dot, roughly how far it is from the nearest dot that is on (or, with
    /// <paramref name="toOn"/> false, the nearest that is off), in thirds of a dot. Two sweeps over
    /// the picture (a "chamfer" distance): a step sideways costs 3, a diagonal step 4.
    /// </summary>
    private static int[] DistanceTo(bool[] mask, int w, int h, bool toOn)
    {
        const int Far = int.MaxValue / 2;
        var d = new int[w * h];
        for (var i = 0; i < d.Length; i++) d[i] = mask[i] == toOn ? 0 : Far;
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var at = y * w + x;
                var best = d[at];
                if (best == 0) continue;
                if (x > 0) best = Math.Min(best, d[at - 1] + 3);
                if (y > 0)
                {
                    best = Math.Min(best, d[at - w] + 3);
                    if (x > 0) best = Math.Min(best, d[at - w - 1] + 4);
                    if (x < w - 1) best = Math.Min(best, d[at - w + 1] + 4);
                }
                d[at] = best;
            }
        }
        for (var y = h - 1; y >= 0; y--)
        {
            for (var x = w - 1; x >= 0; x--)
            {
                var at = y * w + x;
                var best = d[at];
                if (best == 0) continue;
                if (x < w - 1) best = Math.Min(best, d[at + 1] + 3);
                if (y < h - 1)
                {
                    best = Math.Min(best, d[at + w] + 3);
                    if (x < w - 1) best = Math.Min(best, d[at + w + 1] + 4);
                    if (x > 0) best = Math.Min(best, d[at + w - 1] + 4);
                }
                d[at] = best;
            }
        }
        return d;
    }

    private static bool[] Within(int[] distance, double dots)
    {
        var limit = (int)Math.Round(dots * 3);
        var result = new bool[distance.Length];
        for (var i = 0; i < result.Length; i++) result[i] = distance[i] <= limit;
        return result;
    }

    private static bool[] Beyond(int[] distance, double dots)
    {
        var limit = (int)Math.Round(dots * 3);
        var result = new bool[distance.Length];
        for (var i = 0; i < result.Length; i++) result[i] = distance[i] > limit;
        return result;
    }

    /// <summary>Every dot the picture's border can reach without crossing the shape.</summary>
    private static bool[] Flood(bool[] shape, int w, int h)
    {
        var reached = new bool[w * h];
        var queue = new Stack<int>();
        void Try(int at)
        {
            if (shape[at] || reached[at]) return;
            reached[at] = true;
            queue.Push(at);
        }
        for (var x = 0; x < w; x++) { Try(x); Try((h - 1) * w + x); }
        for (var y = 0; y < h; y++) { Try(y * w); Try(y * w + w - 1); }
        while (queue.Count > 0)
        {
            var at = queue.Pop();
            int x = at % w, y = at / w;
            if (x > 0) Try(at - 1);
            if (x < w - 1) Try(at + 1);
            if (y > 0) Try(at - w);
            if (y < h - 1) Try(at + w);
        }
        return reached;
    }

    /// <summary>Turns off every patch of ink smaller than <paramref name="smallest"/> dots.</summary>
    private static void DropSpecks(bool[] ink, int w, int h, int smallest)
    {
        var seen = new bool[ink.Length];
        var patch = new List<int>();
        var queue = new Stack<int>();
        for (var start = 0; start < ink.Length; start++)
        {
            if (!ink[start] || seen[start]) continue;
            patch.Clear();
            seen[start] = true;
            queue.Push(start);
            while (queue.Count > 0)
            {
                var at = queue.Pop();
                patch.Add(at);
                int x = at % w, y = at / w;
                for (var dy = -1; dy <= 1; dy++)
                {
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        int nx = x + dx, ny = y + dy;
                        if ((dx == 0 && dy == 0) || nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                        var next = ny * w + nx;
                        if (!ink[next] || seen[next]) continue;
                        seen[next] = true;
                        queue.Push(next);
                    }
                }
            }
            if (patch.Count >= smallest) continue;
            foreach (var at in patch) ink[at] = false;
        }
    }
}
