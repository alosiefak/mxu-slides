using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Motion;
using MxU.Slides.Core.MotionTemplates;
using MxU.Slides.Core.Openers;
using MxU.Slides.MotionTemplates.Lottie;
using MxU.Slides.MotionTemplates.Openers;
using MxU.Slides.Windows.ViewModels;
using MxU.Slides.Windows.Views;

namespace MxU.Slides.Windows.Infrastructure;

/// <summary>
/// The Phase 19 advanced-motion checks: a full-size frame of each new kind (Welcome, Sermon
/// title, Event, Offering) and each new look (Cinematic, Vibrant), the five old looks with their
/// new motion side by side, a contact sheet of a Sermon title moving, how fast a 1080p opener of
/// each new kind is made on this PC, the new kinds in "Make an opener…" with their preview (one
/// made small and filed in the Media bin), and the five new motion templates playing in the
/// motion templates window's preview. Pictures are named "am-…".
/// </summary>
public sealed partial class SelfTest
{
    private async Task AdvancedMotionCheck()
    {
        var scratch = Path.Combine(Path.GetTempPath(), $"MxU self-test motion {Guid.NewGuid():N}");
        Directory.CreateDirectory(scratch);
        try
        {
            var (photo, code) = MotionPictures(scratch);
            await MotionKindPictures(photo, code);
            await MotionContactSheet();
            await MotionSpeeds(scratch, code);
            await MotionOpenerWindow(photo);
            await MotionStarterPreviews();
        }
        finally
        {
            foreach (var open in Application.Current.Windows.OfType<OpenerWindow>().ToList()) open.Close();
            foreach (var open in Application.Current.Windows.OfType<MotionTemplatesWindow>().ToList()) open.Close();
            model.OpenerJob?.Cancel();
            model.ClearAllCommand.Execute(null);
            try { Directory.Delete(scratch, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>A made-up photo (a warm hall at dusk) and a made-up square pattern standing in for a giving QR code (not a real code).</summary>
    private static (string Photo, string Code) MotionPictures(string scratch)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x2B, 0x1B, 0x4D), Color.FromRgb(0xE0, 0x8A, 0x2E), 90), null, new Rect(0, 0, 1600, 1000));
            for (var i = 0; i < 7; i++)
                dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb(220, 255, 226, 160), Color.FromArgb(0, 255, 200, 120)), null, new Point(160 + i * 210, 300 + (i % 2) * 60), 90, 90);
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x24, 0x12, 0x0A)), null, new Rect(0, 760, 1600, 240));
        }
        var bitmap = new RenderTargetBitmap(1600, 1000, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var photo = Path.Combine(scratch, "hall.jpg");
        var jpeg = new JpegBitmapEncoder { QualityLevel = 90 };
        jpeg.Frames.Add(BitmapFrame.Create(bitmap));
        using (var file = File.Create(photo)) jpeg.Save(file);

        var pixels = new byte[29 * 29 * 4];
        var random = new Random(4);
        for (var y = 0; y < 29; y++)
            for (var x = 0; x < 29; x++)
            {
                var corner = (x < 7 && y < 7) || (x > 21 && y < 7) || (x < 7 && y > 21);
                var dark = corner ? Math.Max(Math.Abs(x % 22 - 3), Math.Abs(y % 22 - 3)) is 3 or < 2 : random.Next(2) == 0;
                var i = (y * 29 + x) * 4;
                pixels[i] = pixels[i + 1] = pixels[i + 2] = (byte)(dark ? 0 : 255);
                pixels[i + 3] = 255;
            }
        var code = Path.Combine(scratch, "code.png");
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(29, 29, 96, 96, PixelFormats.Bgra32, null, pixels, 29 * 4)));
        using (var file = File.Create(code)) png.Save(file);
        return (photo, code);
    }

    /// <summary>Draws frames straight from the renderer (no encoding), on a background thread, as a church screen would show them.</summary>
    private Task<List<(string Name, byte[] Pixels)>> DrawOpenerFrames(IReadOnlyList<(string Name, OpenerRecipe Recipe, double At)> wanted, int width, int height)
    {
        var fonts = model.MotionFonts;
        return Task.Factory.StartNew(() =>
        {
            using var crew = new RenderCrew("Self-test motion");
            using var target = new LottieFrame(width, height);
            var drawn = new List<(string, byte[])>();
            foreach (var (name, recipe, at) in wanted)
            {
                var plan = OpenerPlan.For(recipe);
                using var renderer = new OpenerRenderer(plan, width, height, crew, fonts);
                renderer.Render(plan.FrameAt(at), (long)(at * plan.Recipe.FrameRate), target);
                drawn.Add((name, [.. target.Pixels]));
            }
            return drawn;
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    private static bool HasWords(byte[] pixels) => pixels.Where((_, i) => i % 4 == 1).Count(g => g > 220) > 2000;

    private async Task MotionKindPictures(string photo, string code)
    {
        (string, OpenerRecipe, double)[] wanted =
        [
            ("am-01-welcome-cinematic", OpenerRecipe.For(OpenerKind.Welcome) with { Church = "Hope Chapel" }, 5),
            ("am-02-sermon-title-cinematic", OpenerRecipe.For(OpenerKind.SermonTitle), 5),
            ("am-03-event-vibrant-photo", OpenerRecipe.For(OpenerKind.Event) with { EventDate = new DateOnly(2026, 12, 24), Picture = photo }, 5),
            ("am-04-offering-serif-code", OpenerRecipe.For(OpenerKind.Offering) with { Picture = code }, 3),
            ("am-05-look-cinematic-bumper", OpenerRecipe.For(OpenerKind.Bumper) with { Look = "cinematic" }, 4),
            ("am-06-look-vibrant-announcements", OpenerRecipe.For(OpenerKind.Announcements) with
            {
                Look = "vibrant", Cards = [new("Youth Night", "Friday at 7 pm in the hall.\nGames, food and a short talk."), new("Small Groups", "Sign up at the welcome desk", photo)],
            }, 3),
            ("am-07-look-vibrant-split", OpenerRecipe.For(OpenerKind.Announcements) with
            {
                Look = "vibrant", Cards = [new("Small Groups", "New groups start this month.\nSign up at the welcome desk.", photo)],
            }, 3),
            ("am-08-welcome-vibrant", OpenerRecipe.For(OpenerKind.Welcome) with { Look = "vibrant", Church = "Hope Chapel", Subtitle = "Youth Sunday" }, 5),
            ("am-09-event-cinematic", OpenerRecipe.For(OpenerKind.Event) with { EventDate = new DateOnly(2026, 12, 24), Look = "cinematic" }, 5),
        ];
        const string yoruba = "Ọlọ́run Ṣeun";
        wanted =
        [
            .. wanted,
            ("am-12-long-event-cinematic", OpenerRecipe.For(OpenerKind.Event) with
            {
                Look = "cinematic", EventDate = new DateOnly(2027, 1, 9), Title = "Sunday School Teachers Meeting and Training Morning",
                EventTime = "10 am until 1 pm", Place = "The main hall", Picture = photo,
                Details = "Bring your Bible and a notebook. Lunch is provided for everyone who comes along; please tell the office by Thursday.",
            }, 5),
            ("am-13-yoruba-bold", OpenerRecipe.For(OpenerKind.Bumper) with { Look = "bold", Title = yoruba, Subtitle = "Ẹ kú àbọ̀" }, 4),
            ("am-14-yoruba-minimal", OpenerRecipe.For(OpenerKind.Bumper) with { Look = "minimal", Title = yoruba, Subtitle = "Ẹ kú àbọ̀" }, 4),
            ("am-15-yoruba-cinematic-arriving", OpenerRecipe.For(OpenerKind.Welcome) with { Title = "Ẹ kú àbọ̀", Church = "Ìjọ Ọlọ́run", Subtitle = "Ìsìn Ọpẹ́" }, 1.6),
            ("am-16-split-loop-drift", OpenerRecipe.For(OpenerKind.Announcements) with
            {
                Look = "serif", CardSeconds = 10, Cards = [new("Small Groups", "New groups start on 10 January.\nSign up at the welcome desk.", photo)],
            }, 3.75),
            ("am-17-old-look-chip", OpenerRecipe.For(OpenerKind.Announcements) with
            {
                Look = "broadcast", Cards = [new("Youth Night", "Friday at 7 pm in the hall.\nGames, food and a short talk.")],
            }, 3),
        ];
        var drawn = await DrawOpenerFrames(wanted, 1920, 1080);
        foreach (var (name, pixels) in drawn) Write(BitmapSource.Create(1920, 1080, 96, 96, PixelFormats.Bgr32, null, pixels, 1920 * 4), name);
        Check($"each new kind and look draws its words at full size ({drawn.Count(d => HasWords(d.Pixels))} of {wanted.Length})", drawn.All(d => HasWords(d.Pixels)));

        // The five Phase 13 looks with their new motion, caught mid-way in and at rest, on one sheet.
        var old = OpenerLooks.All.Take(5).SelectMany(l => new[]
        {
            ($"{l.Id} arriving", OpenerRecipe.For(OpenerKind.Bumper) with { Look = l.Id }, 1.1),
            ($"{l.Id}", OpenerRecipe.For(OpenerKind.Bumper) with { Look = l.Id }, 4.0),
        }).ToList();
        var looks = await DrawOpenerFrames(old, 640, 360);
        Write(Sheet(looks, 640, 360, columns: 2), "am-10-old-looks-new-motion");
        Check("the five old looks still draw their words, now moving piece by piece", looks.Where((_, i) => i % 2 == 1).All(d => d.Pixels.Where((_, i) => i % 4 == 1).Count(g => g > 220) > 300));
    }

    /// <summary>A grid of small pictures in one.</summary>
    private static BitmapSource Sheet(IReadOnlyList<(string Name, byte[] Pixels)> tiles, int width, int height, int columns)
    {
        var rows = (tiles.Count + columns - 1) / columns;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, columns * width, rows * height));
            for (var i = 0; i < tiles.Count; i++)
            {
                var (x, y) = (i % columns * width, i / columns * height);
                dc.DrawImage(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, tiles[i].Pixels, width * 4), new Rect(x, y, width, height));
                dc.DrawText(new FormattedText(tiles[i].Name, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 14, Brushes.Yellow, 1),
                    new Point(x + 6, y + 4));
            }
        }
        var bitmap = new RenderTargetBitmap(columns * width, rows * height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        return bitmap;
    }

    /// <summary>Nine moments of a Sermon title in the Cinematic look: the push in, the letters spreading, the light sweep, the way out.</summary>
    private async Task MotionContactSheet()
    {
        var recipe = OpenerRecipe.For(OpenerKind.SermonTitle);
        double[] moments = [0.15, 0.6, 1.0, 1.5, 2.2, 3.3, 3.8, 6.0, 9.3];
        var drawn = await DrawOpenerFrames([.. moments.Select(t => ($"{t:0.0} s", recipe, t))], 640, 360);
        Write(Sheet(drawn, 640, 360, columns: 3), "am-11-sermon-title-contact-sheet");
        // It changes from moment to moment (it really moves), and the light passes over the title once it's in.
        var distinct = drawn.Select(d => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(d.Pixels))).Distinct().Count();
        var plan = OpenerPlan.For(recipe);
        Check($"a sermon title moves: {distinct} different pictures of {moments.Length}, with a push from {plan.FrameAt(1).Camera?.Zoom:0.000} to {plan.FrameAt(8).Camera?.Zoom:0.000}",
            distinct == moments.Length && plan.FrameAt(8).Camera!.Zoom > plan.FrameAt(1).Camera!.Zoom);
    }

    /// <summary>Makes one 1080p opener of each new kind (6 to 8 seconds) and reports how long each took per second of video.</summary>
    private async Task MotionSpeeds(string scratch, string code)
    {
        var fonts = model.MotionFonts;
        var results = await Task.Factory.StartNew(() =>
        {
            var lines = new List<(OpenerKind Kind, double Video, double Took)>();
            foreach (var kind in new[] { OpenerKind.Welcome, OpenerKind.SermonTitle, OpenerKind.Event, OpenerKind.Offering })
            {
                var recipe = OpenerRecipe.For(kind) with { Seconds = kind == OpenerKind.Offering ? 8 : 6, Picture = kind == OpenerKind.Offering ? code : null };
                var plan = OpenerPlan.For(recipe);
                var clock = Stopwatch.StartNew();
                OpenerVideoMaker.Render(plan, Path.Combine(scratch, $"{kind}.mp4"), fonts);
                lines.Add((kind, plan.Seconds, clock.Elapsed.TotalSeconds));
            }
            return lines;
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        foreach (var (kind, video, took) in results)
            report.AppendLine($"INFO  1080p {kind} ({OpenerRecipe.For(kind).Look}): {video:0} s of video made in {took:0.0} s = {took / video:0.00} s per second ({video * 30 / took:0.0} frames a second)");
        Check("a 1080p opener of each new kind is made", results.Count == 4 && results.All(r => File.Exists(Path.Combine(scratch, $"{r.Kind}.mp4"))));
    }

    /// <summary>The new kinds in "Make an opener…": each with its form and live preview; an Event made small and filed in the Media bin.</summary>
    private async Task MotionOpenerWindow(string photo)
    {
        model.Bin = BinTab.Media;
        await Delay(300);
        var editor = OpenerWindow.Open(window, model);
        editor.SizeOverride = (480, 270);
        await Delay(600);
        (OpenerKind Kind, string Name, Func<OpenerRecipe, OpenerRecipe> Fill, double At)[] kinds =
        [
            (OpenerKind.Welcome, "am-20-window-welcome", r => r with { Church = "Hope Chapel" }, 4),
            (OpenerKind.SermonTitle, "am-21-window-sermon-title", r => r, 4),
            (OpenerKind.Event, "am-22-window-event", r => r with { Picture = photo, Seconds = 6, EventDate = new DateOnly(2026, 12, 24) }, 4),
            (OpenerKind.Offering, "am-23-window-offering", r => r, 2),
        ];
        foreach (var (kind, name, fill, at) in kinds)
        {
            editor.Pick(kind);
            editor.Adjust(fill);
            editor.Preview.Seek(at);
            await OpenerSettle(editor);
            Save(editor, name);
            Check($"the window makes a {kind} with a moving preview ({editor.Summary})", editor.Plan.Recipe.Kind == kind && editor.Preview.FramesShown > 5);
        }
        // On a 1080p laptop at 150 % the window is about 1256 × 648: Start and end can still be reached.
        var (width, height) = (editor.Width, editor.Height);
        (editor.Width, editor.Height) = (1256, 648);
        editor.Pick(OpenerKind.Event);
        await Delay(400);
        var dateBox = Descendants<TextBox>(editor).FirstOrDefault(b => b.Tag as string == "24 December");
        dateBox?.Focus();
        if (dateBox is not null) dateBox.Text = "Saturday 9th January 2027";
        editor.Preview.Seek(4);
        await OpenerSettle(editor);
        Save(editor, "am-25-window-small-typed-date");
        Check("a typed date becomes the event's day", editor.Plan.Recipe.EventDate == new DateOnly(2027, 1, 9));
        var picker = Descendants<ComboBox>(editor).FirstOrDefault(c => c.Items.OfType<ComboBoxItem>().Any(i => i.Content as string == "A smooth push"));
        var reachable = picker is not null && Descendants<ScrollViewer>(editor).Any(v => v.IsAncestorOf(picker) && v.ScrollableHeight >= 0);
        Check("on a small window, Start and end is in a part that scrolls", reachable);
        (editor.Width, editor.Height) = (width, height);
        var made = await Within(editor.MakeAsync(replaceExisting: false), TimeSpan.FromMinutes(3));
        Check("an Event card is made and filed: 6 seconds, plays once, named for its title", made is { Classification: MediaClassification.Foreground, Loops: false, FileStatus: MediaFileStatus.Ready, Name: "Carol Night · Event" }
            && Math.Abs((made.DurationSeconds ?? 0) - 6) < 0.1 && model.OpenerRecipeOf(made) is { Kind: OpenerKind.Event, EventDate: not null });
        if (made is not null) OpenerFrame(made, 4, "am-24-event-frame-from-file");
        editor.Close();
    }

    /// <summary>The five new motion templates, each picked in the motion templates window and caught playing in its preview.</summary>
    private async Task MotionStarterPreviews()
    {
        model.ShowingOverlays = true;
        await Delay(300);
        var button = Descendants<Button>(window).FirstOrDefault(b => b.Content as string == "Motion templates…");
        if (button?.Command is { } command && command.CanExecute(button.CommandParameter)) command.Execute(button.CommandParameter);
        await Delay(500);
        var editor = Application.Current.Windows.OfType<MotionTemplatesWindow>().FirstOrDefault();
        Check("the motion templates window opens", editor is not null);
        if (editor is null) return;
        var starters = await Until(() => model.MotionStore.All().Count(t => t.Starter), n => n >= StarterMotionTemplates.All.Count, 10000);
        Check($"all {StarterMotionTemplates.All.Count} starter templates are in the library ({starters})", starters == StarterMotionTemplates.All.Count);
        var number = 30;
        foreach (var id in new[] { "starter.speaker-strap", "starter.sermon-point", "starter.announcement-card", "starter.offering", "starter.welcome" })
        {
            editor.Pick(id);
            var before = editor.Preview.FramesShown;
            var frames = await Until(() => editor.Preview.FramesShown, n => n >= before + 40, 10000);
            await Delay(300);
            Save(editor, $"am-{number++}-template-{id[8..]}");
            Check($"the {StarterMotionTemplates.All.Single(s => s.Id == id).Name} template plays in the preview ({frames - before} frames)", frames >= before + 40);
        }
        editor.Close();
    }
}
