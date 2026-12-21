using static MxU.Slides.Core.MotionTemplates.LottieBuilder;

namespace MxU.Slides.Core.MotionTemplates;

/// <summary>
/// Phase 19's five starter templates. Each is 1920 × 1080 at 60 frames a second, marked In,
/// Hold and Out, so it animates in, holds as long as it's up, and animates out on Take Down.
/// The ways in and out are designed, as a motion designer would key them in After Effects:
/// <list type="bullet">
/// <item>things that arrive <b>snap</b> into place with a little overshoot (the "back" curve,
/// <see cref="Ease.Back"/>) or <b>wipe</b> out from an edge (a scale from 0 about one side);</item>
/// <item>pieces follow one another a few frames apart, the biggest shape first and the words
/// last, so the eye is led to the words;</item>
/// <item>on the way out the order is reversed and quicker, with a small pull back before going
/// (<see cref="Ease.BackIn"/>).</item>
/// </list>
/// The words are made-up samples to type over; the colours are fields too (<see cref="MotionFields"/>).
/// </summary>
public static partial class StarterMotionTemplates
{
    private const string Ink = "#0B1220";
    private const string Paper = "#F8FAFC";
    private const string Rose = "#E11D48";
    private const string Violet = "#6D28D9";
    private const string Sun = "#FBBF24";

    /// <summary>Two keys that hold a value until <paramref name="at"/> and then move to the next, for the out half of a value.</summary>
    private static Key[] InOut(double inFrom, double inTo, double outFrom, double outTo, Ease inCurve, Ease outCurve, double[] start, double[] rest, double[] end) =>
    [
        At(inFrom, inCurve, start), At(inTo, Ease.Linear, rest), At(outFrom, outCurve, rest), At(outTo, Ease.Linear, end),
    ];

    /// <summary>1920 × 1080 at 60 fps, 4.5 s: In 0–50, Hold 50–222, Out 222–270. A light plate rising from a coloured line.</summary>
    public static LottieDocument SpeakerStrap()
    {
        const double frames = 270, o = 222;
        var b = new LottieBuilder("Speaker Strap", 1920, 1080, 60, frames)
            .Font("Montserrat-ExtraBold", "Montserrat", "ExtraBold")
            .Font("Montserrat-SemiBold", "Montserrat", "SemiBold")
            .Marker("In", 0, 50).Marker("Hold", 50, o - 50).Marker("Out", o, frames - o);

        // The words slide in from the left, the role after the name; on the way out they slip left first.
        b.Layer(b.TextLayer("Name", Transform(Animated(InOut(16, 40, o, o + 16, Ease.Out, Ease.BackIn, [190, 846, 0], [232, 846, 0], [196, 846, 0])),
                opacity: Animated(InOut(16, 30, o + 4, o + 16, Ease.Out, Ease.In, [0], [100], [0]))),
            "Pastor Grace Okafor", "Montserrat-ExtraBold", 52, Ink, 820, 64));
        b.Layer(b.TextLayer("Role", Transform(Animated(InOut(24, 48, o, o + 14, Ease.Out, Ease.BackIn, [196, 912, 0], [234, 912, 0], [200, 912, 0])),
                opacity: Animated(InOut(24, 38, o, o + 12, Ease.Out, Ease.In, [0], [100], [0]))),
            "GUEST SPEAKER", "Montserrat-SemiBold", 26, Rose, 820, 36, tracking: 180));

        // The square accent snaps in at the plate's left end, spinning a quarter turn.
        b.Layer(b.ShapeLayer("Accent", Transform(Static(200, 904, 0),
                scale: Animated(InOut(10, 30, o + 10, o + 26, Ease.Back, Ease.BackIn, [0, 0, 100], [100, 100, 100], [0, 0, 100])),
                rotation: Animated(InOut(10, 30, o + 10, o + 26, Ease.Back, Ease.In, [-90], [0], [90]))),
            Group("Accent", Rect(0, 0, 22, 22, 3), Fill(Rose))));

        // The plate grows up out of the line (its bottom edge is the layer's origin), and sinks back.
        b.Layer(b.ShapeLayer("Plate", Transform(Static(176, 966, 0),
                scale: Animated(InOut(6, 28, o + 8, o + 30, Ease.Back, Ease.In, [100, 0, 100], [100, 100, 100], [100, 0, 100]))),
            Group("Plate", Rect(440, -76, 880, 152, 6), Fill(Paper, 96))));

        // The coloured line draws out from the left first, and goes last.
        b.Layer(b.ShapeLayer("Line", Transform(Static(176, 970, 0),
                scale: Animated(InOut(0, 18, o + 24, o + 46, Ease.Out, Ease.In, [0, 100, 100], [100, 100, 100], [0, 100, 100]))),
            Group("Line", Rect(440, 0, 880, 8), Fill(Rose))));
        return b.Document();
    }

    /// <summary>1920 × 1080 at 60 fps, 5 s: In 0–56, Hold 56–252, Out 252–300. A numbered disc and the point beside it.</summary>
    public static LottieDocument SermonPoint()
    {
        const double frames = 300, o = 252;
        var b = new LottieBuilder("Sermon Point", 1920, 1080, 60, frames)
            .Font("BebasNeue-Regular", "Bebas Neue", "Regular")
            .Font("Montserrat-SemiBold", "Montserrat", "SemiBold")
            .Font("DMSerifDisplay-Regular", "DM Serif Display", "Regular")
            .Marker("In", 0, 56).Marker("Hold", 56, o - 56).Marker("Out", o, frames - o);

        b.Layer(b.TextLayer("Point", Transform(Animated(InOut(22, 50, o, o + 16, Ease.Out, Ease.In, [300, 886, 0], [340, 886, 0], [380, 886, 0])),
                opacity: Animated(InOut(22, 38, o, o + 14, Ease.Out, Ease.In, [0], [100], [0]))),
            "Grace meets us before we ever reach for it", "DMSerifDisplay-Regular", 50, "#FFFFFF", 1340, 112, lineHeight: 56));
        b.Layer(b.TextLayer("Label", Transform(Animated(InOut(18, 42, o, o + 12, Ease.Out, Ease.In, [312, 848, 0], [342, 848, 0], [372, 848, 0])),
                opacity: Animated(InOut(18, 32, o, o + 10, Ease.Out, Ease.In, [0], [100], [0]))),
            "POINT ONE", "Montserrat-SemiBold", 24, Sun, 800, 34, tracking: 220));
        // The number turns in on its disc (both are pinned to the disc's middle).
        // (Lottie sets a text box's first line from its top, so the box sits lower than the disc's middle to centre the figure in it.)
        b.Layer(b.TextLayer("Number", Transform(Static(170, 944, 0),
                scale: Animated(InOut(8, 32, o + 14, o + 30, Ease.Back, Ease.BackIn, [0, 0, 100], [100, 100, 100], [0, 0, 100])),
                anchor: Static(80, 70, 0)),
            "1", "BebasNeue-Regular", 130, Ink, 160, 130, justify: 2));
        b.Layer(b.ShapeLayer("Disc", Transform(Static(170, 920, 0),
                scale: Animated(InOut(4, 28, o + 16, o + 34, Ease.Back, Ease.BackIn, [0, 0, 100], [100, 100, 100], [0, 0, 100])),
                rotation: Animated(InOut(4, 28, o + 16, o + 34, Ease.Out, Ease.In, [-120], [0], [120]))),
            Group("Disc", Ellipse(0, 0, 196, 196), Fill(Sun)), Group("Notch", Rect(0, -88, 10, 14, 3), Fill(Ink, 60))));
        // The bar runs out to the right from behind the disc, and back into it.
        b.Layer(b.ShapeLayer("Bar", Transform(Static(170, 920, 0),
                scale: Animated(InOut(14, 40, o + 6, o + 28, Ease.Out, Ease.In, [0, 100, 100], [100, 100, 100], [0, 100, 100]))),
            Group("Bar", Rect(760, 0, 1520, 180, 90), Fill(Ink, 88))));
        return b.Document();
    }

    /// <summary>1920 × 1080 at 60 fps, 6 s: In 0–60, Hold 60–312, Out 312–360. A colour card sweeping in from the right.</summary>
    public static LottieDocument AnnouncementCard()
    {
        const double frames = 360, o = 312;
        var b = new LottieBuilder("Announcement Card", 1920, 1080, 60, frames)
            .Font("Poppins-Black", "Poppins", "Black")
            .Font("Poppins-Medium", "Poppins", "Medium")
            .Font("Poppins-Bold", "Poppins", "Bold")
            .Marker("In", 0, 60).Marker("Hold", 60, o - 60).Marker("Out", o, frames - o);

        double[] At2(double x, double y) => [x, y, 0];
        // Words: each follows the card in from the right, a few frames apart; they leave first.
        b.Layer(b.TextLayer("When", Transform(Animated(InOut(30, 58, o, o + 18, Ease.Out, Ease.BackIn, At2(1260, 752), At2(1180, 752), At2(1300, 752))),
                opacity: Animated(InOut(30, 44, o, o + 14, Ease.Out, Ease.In, [0], [100], [0]))),
            "SUNDAY 3 JANUARY · 4 PM", "Poppins-Bold", 28, Sun, 620, 40, tracking: 80));
        b.Layer(b.TextLayer("Details", Transform(Animated(InOut(26, 54, o, o + 18, Ease.Out, Ease.BackIn, At2(1260, 596), At2(1180, 596), At2(1300, 596))),
                opacity: Animated(InOut(26, 40, o, o + 14, Ease.Out, Ease.In, [0], [100], [0]))),
            "Food, games and a short talk for the whole family. Everyone welcome.", "Poppins-Medium", 34, "#FFFFFF", 620, 140, lineHeight: 46));
        b.Layer(b.TextLayer("Title", Transform(Animated(InOut(20, 48, o, o + 18, Ease.Back, Ease.BackIn, At2(1260, 420), At2(1180, 420), At2(1300, 420))),
                opacity: Animated(InOut(20, 32, o, o + 14, Ease.Out, Ease.In, [0], [100], [0]))),
            "New Year Family Party", "Poppins-Black", 72, "#FFFFFF", 620, 170, lineHeight: 80));
        b.Layer(b.TextLayer("Kicker", Transform(Animated(InOut(16, 40, o, o + 16, Ease.Out, Ease.In, At2(1260, 362), At2(1180, 362), At2(1300, 362))),
                opacity: Animated(InOut(16, 30, o, o + 12, Ease.Out, Ease.In, [0], [100], [0]))),
            "COMING UP", "Poppins-Bold", 26, Sun, 620, 36, tracking: 260));
        // The card snaps in with an overshoot; its gold shadow card follows a beat later, offset, for depth.
        b.Layer(b.ShapeLayer("Card", Transform(Animated(InOut(6, 36, o + 10, o + 40, Ease.Back, Ease.BackIn, At2(2400, 540), At2(1480, 540), At2(2400, 540)))),
            Group("Card", Rect(0, 0, 760, 600, 28), Fill(Violet))));
        b.Layer(b.ShapeLayer("Shadow Card", Transform(Animated(InOut(12, 44, o + 6, o + 42, Ease.Back, Ease.BackIn, At2(2420, 540), At2(1510, 570), At2(2420, 540))),
                rotation: Animated(InOut(12, 44, o + 6, o + 42, Ease.Out, Ease.In, [8], [3], [8]))),
            Group("Shadow Card", Rect(0, 0, 760, 600, 28), Fill(Rose))));
        return b.Document();
    }

    /// <summary>1920 × 1080 at 60 fps, 5 s: In 0–56, Hold 56–252, Out 252–300. A band across the bottom for the offering.</summary>
    public static LottieDocument Offering()
    {
        const double frames = 300, o = 252;
        const string gold = "#D4AF37";
        var b = new LottieBuilder("Offering", 1920, 1080, 60, frames)
            .Font("DMSerifDisplay-Regular", "DM Serif Display", "Regular")
            .Font("Montserrat-SemiBold", "Montserrat", "SemiBold")
            .Marker("In", 0, 56).Marker("Hold", 56, o - 56).Marker("Out", o, frames - o);

        b.Layer(b.TextLayer("Giving", Transform(Animated(InOut(26, 52, o, o + 16, Ease.Out, Ease.In, [260, 958, 0], [260, 944, 0], [260, 932, 0])),
                opacity: Animated(InOut(26, 42, o, o + 14, Ease.Out, Ease.In, [0], [100], [0]))),
            "Give at the welcome desk, or by card at the back of the hall", "Montserrat-SemiBold", 34, "#E2E8F0", 1400, 44));
        b.Layer(b.TextLayer("Title", Transform(Animated(InOut(18, 46, o, o + 16, Ease.Out, Ease.In, [260, 892, 0], [260, 872, 0], [260, 862, 0])),
                opacity: Animated(InOut(18, 34, o, o + 14, Ease.Out, Ease.In, [0], [100], [0]))),
            "Tithes & Offering", "DMSerifDisplay-Regular", 60, "#FFFFFF", 1400, 74));
        // A gold diamond pops at the band's left.
        b.Layer(b.ShapeLayer("Diamond", Transform(Static(200, 912, 0),
                scale: Animated(InOut(14, 36, o + 10, o + 26, Ease.Back, Ease.BackIn, [0, 0, 100], [100, 100, 100], [0, 0, 100])),
                rotation: Static(45)),
            Group("Diamond", Rect(0, 0, 30, 30, 2), Fill(gold))));
        // The rule draws out from the middle, then the band rises behind it; out, the band sinks and the rule closes.
        b.Layer(b.ShapeLayer("Rule", Transform(Static(960, 838, 0),
                scale: Animated(InOut(0, 26, o + 14, o + 40, Ease.Out, Ease.In, [0, 100, 100], [100, 100, 100], [0, 100, 100]))),
            Group("Rule", Rect(0, 0, 1640, 4), Fill(gold))));
        b.Layer(b.ShapeLayer("Band", Transform(Animated(InOut(8, 40, o + 6, o + 38, Ease.Out, Ease.In, [960, 960, 0], [960, 918, 0], [960, 960, 0])),
                opacity: Animated(InOut(8, 30, o + 10, o + 38, Ease.Out, Ease.In, [0], [100], [0]))),
            Group("Band", Rect(0, 0, 1640, 160, 4), Fill("#140C06", 88))));
        return b.Document();
    }

    /// <summary>1920 × 1080 at 60 fps, 6 s: In 0–64, Hold 64–312, Out 312–360. A full-screen WELCOME over whatever is behind.</summary>
    public static LottieDocument Welcome()
    {
        const double frames = 360, o = 312;
        var b = new LottieBuilder("Welcome", 1920, 1080, 60, frames)
            .Font("BebasNeue-Regular", "Bebas Neue", "Regular")
            .Font("Montserrat-SemiBold", "Montserrat", "SemiBold")
            .Marker("In", 0, 64).Marker("Hold", 64, o - 64).Marker("Out", o, frames - o);

        b.Layer(b.TextLayer("Subtitle", Transform(Animated(InOut(28, 58, o, o + 16, Ease.Out, Ease.In, [160, 712, 0], [160, 690, 0], [160, 676, 0])),
                opacity: Animated(InOut(28, 44, o, o + 14, Ease.Out, Ease.In, [0], [100], [0]))),
            "We're so glad you're here", "Montserrat-SemiBold", 46, "#F1F5F9", 1600, 64, justify: 2));
        // The big word settles from too big (pinned at its middle), and swells away on the way out.
        b.Layer(b.TextLayer("Title", Transform(Static(960, 470, 0),
                scale: Animated(InOut(6, 40, o, o + 24, Ease.Back, Ease.In, [135, 135, 100], [100, 100, 100], [112, 112, 100])),
                opacity: Animated(InOut(6, 22, o + 4, o + 24, Ease.Out, Ease.In, [0], [100], [0])),
                anchor: Static(800, 130, 0)),
            "WELCOME", "BebasNeue-Regular", 270, "#FFFFFF", 1600, 270, justify: 2, tracking: 80));
        b.Layer(b.TextLayer("Kicker", Transform(Animated(InOut(20, 46, o, o + 12, Ease.Out, Ease.In, [160, 284, 0], [160, 300, 0], [160, 310, 0])),
                opacity: Animated(InOut(20, 36, o, o + 10, Ease.Out, Ease.In, [0], [100], [0]))),
            "SUNDAY SERVICE", "Montserrat-SemiBold", 30, Sun, 1600, 42, justify: 2, tracking: 400));
        // Rules either side of the kicker draw outward.
        foreach (var (name, x, anchor) in new[] { ("Rule Left", 700.0, 90.0), ("Rule Right", 1220.0, -90.0) })
            b.Layer(b.ShapeLayer(name, Transform(Static(x, 320, 0),
                    scale: Animated(InOut(24, 50, o, o + 20, Ease.Out, Ease.In, [0, 100, 100], [100, 100, 100], [0, 100, 100]))),
                Group(name, Rect(-anchor, 0, 180, 3), Fill(Sun))));
        // A warm glow blooms behind the word.
        b.Layer(b.ShapeLayer("Glow", Transform(Static(960, 540, 0),
                scale: Animated(InOut(0, 50, o + 6, o + 44, Ease.Out, Ease.In, [40, 40, 100], [100, 100, 100], [140, 140, 100])),
                opacity: Animated(InOut(0, 40, o + 6, o + 44, Ease.Out, Ease.In, [0], [70], [0]))),
            Group("Glow", Ellipse(0, 0, 1500, 1500), Glow(Sun, 0, 0, 750, 0.45))));
        return b.Document();
    }
}
