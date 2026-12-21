using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Motion;
using MxU.Slides.Core.Openers;
using MxU.Slides.MotionTemplates.Lottie;
using MxU.Slides.MotionTemplates.Openers;
using MxU.Slides.Windows.ViewModels;
using MxU.Slides.Windows.Views;

namespace MxU.Slides.Windows.Infrastructure;

/// <summary>
/// The Phase 25 title collection checks: a contact sheet of each new look (eight moments at
/// 1080p, in English over black and in Yoruba over a busy background), what each costs a 1080p
/// frame, a short video of each made in a scratch folder, a sheet of every ready-made card, and
/// "Make an opener…" with the looks on shelves, a card picked, a look playing under the mouse and
/// a still picture saved to the Media bin. Pictures are named "tc-…".
/// </summary>
public sealed partial class SelfTest
{
    private const int SheetTileWidth = 480, SheetTileHeight = 270;

    private async Task TitleCollectionCheck()
    {
        var scratch = Path.Combine(Path.GetTempPath(), $"MxU self-test titles {Guid.NewGuid():N}");
        Directory.CreateDirectory(scratch);
        try
        {
            await TitleLookSheets();
            await TitleFrameTimes();
            await TitleVideos(scratch);
            await TitleCardSheet();
            await TitleGallery();
        }
        finally
        {
            foreach (var open in Application.Current.Windows.OfType<OpenerWindow>().ToList()) open.Close();
            model.OpenerJob?.Cancel();
            model.ClearAllCommand.Execute(null);
            try { Directory.Delete(scratch, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static IEnumerable<OpenerLook> TitleLooks => OpenerLooks.All.Where(l => l.Style.Scene != TitleScene.None);

    private static OpenerRecipe EnglishWelcome(string look) =>
        OpenerRecipe.For(OpenerKind.Welcome) with { Look = look, Church = "Grace Community Church", Title = "Welcome", Subtitle = "Sunday Service" };

    private static OpenerRecipe YorubaWelcome(string look) =>
        OpenerRecipe.For(OpenerKind.Welcome) with { Look = look, Church = "Ìjọ Ọlọ́run", Title = "Ẹ káàbọ̀", Subtitle = "Ìsìn Ọjọ́ Àìkú", Background = "geometric" };

    /// <summary>
    /// Draws each wanted frame at 1080p (straight from the renderer, on a background thread) and
    /// returns it shrunk to a sheet tile, with the full-size frame's lit-pixel count.
    /// <paramref name="Black"/> leaves the motion background out (the words and set piece alone).
    /// </summary>
    private Task<List<(string Name, byte[] Pixels, int Lit)>> DrawTitleTiles(IReadOnlyList<(string Name, OpenerRecipe Recipe, double At, bool Black)> wanted)
    {
        var fonts = model.MotionFonts;
        return Task.Factory.StartNew(() =>
        {
            using var crew = new RenderCrew("Self-test titles");
            using var target = new LottieFrame(1920, 1080);
            var drawn = new List<(string, byte[], int)>();
            OpenerRecipe? last = null;
            OpenerRenderer? renderer = null;
            OpenerPlan? plan = null;
            try
            {
                foreach (var (name, recipe, at, black) in wanted)
                {
                    if (!ReferenceEquals(recipe, last))
                    {
                        renderer?.Dispose();
                        plan = OpenerPlan.For(recipe);
                        renderer = new OpenerRenderer(plan, 1920, 1080, crew, fonts);
                        last = recipe;
                    }
                    var frame = plan!.FrameAt(Math.Clamp(at, 0, plan.Seconds - 0.02));
                    if (black) frame = frame with { ShowBackground = false };
                    renderer!.Render(frame, (long)(at * plan.Recipe.FrameRate), target);
                    var lit = 0;
                    for (var i = 0; i < target.Pixels.Length; i += 4)
                        if (target.Pixels[i + 1] > 200 && target.Pixels[i + 2] > 200) lit++;
                    drawn.Add((name, Shrink(target.Pixels, 1920, 1080), lit));
                }
            }
            finally
            {
                renderer?.Dispose();
            }
            return drawn;
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    /// <summary>A 1920 × 1080 picture shrunk to a sheet tile (each tile pixel the average of a 4 × 4 block).</summary>
    private static byte[] Shrink(byte[] pixels, int width, int height)
    {
        var tile = new byte[SheetTileWidth * SheetTileHeight * 4];
        var step = width / SheetTileWidth;
        for (var y = 0; y < SheetTileHeight; y++)
            for (var x = 0; x < SheetTileWidth; x++)
                for (var c = 0; c < 4; c++)
                {
                    var sum = 0;
                    for (var dy = 0; dy < step; dy++)
                        for (var dx = 0; dx < step; dx++)
                            sum += pixels[((y * step + dy) * width + x * step + dx) * 4 + c];
                    tile[(y * SheetTileWidth + x) * 4 + c] = (byte)(sum / (step * step));
                }
        return tile;
    }

    /// <summary>Eight moments of each new look, in English over black and in Yoruba over a busy background: one sheet a look.</summary>
    private async Task TitleLookSheets()
    {
        var number = 1;
        foreach (var look in TitleLooks)
        {
            var english = EnglishWelcome(look.Id);
            var yoruba = YorubaWelcome(look.Id);
            var seconds = OpenerPlan.For(english).Seconds;
            double[] moments = [0.35, 0.9, 1.5, 2.2, 3.2, 5.0, seconds - 1.1, seconds - 0.4];
            var wanted = moments.Select(t => ($"EN black {t:0.0} s", english, t, true))
                .Concat(moments.Select(t => ($"YO busy {t:0.0} s", yoruba, t, false))).ToList();
            var drawn = await DrawTitleTiles(wanted);
            Write(Sheet([.. drawn.Select(d => (d.Name, d.Pixels))], SheetTileWidth, SheetTileHeight, columns: 4), $"tc-{number++:00}-look-{look.Id}");
            // The words are there once the title has landed (5 s), in both languages, and the look moves.
            var landed = drawn.Where(d => d.Name.EndsWith("5.0 s", StringComparison.Ordinal)).ToList();
            var distinct = drawn.Take(moments.Length).Select(d => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(d.Pixels))).Distinct().Count();
            Check($"the {look.Name} look draws its words in English and Yoruba and moves ({string.Join(" / ", landed.Select(d => d.Lit))} lit pixels, {distinct} different moments)",
                landed.Count == 2 && landed.All(d => d.Lit > 1500) && distinct >= 6);
        }
    }

    /// <summary>What each new look costs a 1080p frame, with and without the motion background behind it (INFO lines; there's no pass mark).</summary>
    private async Task TitleFrameTimes()
    {
        var fonts = model.MotionFonts;
        var lines = await Task.Factory.StartNew(() =>
        {
            var results = new List<string>();
            using var crew = new RenderCrew("Self-test title times");
            using var target = new LottieFrame(1920, 1080);
            foreach (var look in TitleLooks)
            {
                var plan = OpenerPlan.For(YorubaWelcome(look.Id) with { Background = null });
                using var renderer = new OpenerRenderer(plan, 1920, 1080, crew, fonts);
                for (var s = 0.0; s < plan.Seconds; s += 0.5) renderer.Render(plan.FrameAt(s) with { ShowBackground = false }, 0, target);
                double Time(bool background)
                {
                    var clock = Stopwatch.StartNew();
                    var frames = 0;
                    for (var s = 0.1; s < plan.Seconds; s += 0.33, frames++)
                    {
                        var frame = plan.FrameAt(s);
                        renderer.Render(background ? frame : frame with { ShowBackground = false }, (long)(s * 30), target);
                    }
                    return clock.Elapsed.TotalMilliseconds / frames;
                }
                var alone = Time(false);
                var whole = Time(true);
                results.Add($"INFO  1080p frame, {look.Id} ({plan.Background.Style}): {alone:0.0} ms for the words and set piece, {whole:0.0} ms with its motion background");
            }
            return results;
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        foreach (var line in lines) report.AppendLine(line);
        Check($"every new look was timed ({lines.Count})", lines.Count == TitleLooks.Count());
    }

    /// <summary>Makes a short (6 s, 960 × 540) video of each new look in the scratch folder, as "Make" would, and reports how long each took.</summary>
    private async Task TitleVideos(string scratch)
    {
        var fonts = model.MotionFonts;
        var results = await Task.Factory.StartNew(() =>
        {
            var made = new List<(string Look, double Took, bool There)>();
            foreach (var look in TitleLooks)
            {
                var plan = OpenerPlan.For(EnglishWelcome(look.Id) with { Seconds = 6 });
                var path = Path.Combine(scratch, $"{look.Id}.mp4");
                var clock = Stopwatch.StartNew();
                OpenerVideoMaker.Render(plan, path, fonts, width: 960, height: 540);
                made.Add((look.Id, clock.Elapsed.TotalSeconds, File.Exists(path) && new FileInfo(path).Length > 20_000));
            }
            return made;
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        foreach (var (look, took, _) in results) report.AppendLine($"INFO  540p 6 s video, {look}: made in {took:0.0} s");
        Check($"a short video of every new look is made ({results.Count(r => r.There)} of {results.Count})", results.Count > 0 && results.All(r => r.There));
    }

    /// <summary>Every ready-made card at its best moment, on one sheet.</summary>
    private async Task TitleCardSheet()
    {
        var wanted = TitleCards.All.Select(c => (c.Name, c.Recipe, OpenerPlan.For(c.Recipe).HeroSeconds, false)).ToList();
        var drawn = await DrawTitleTiles(wanted);
        Write(Sheet([.. drawn.Select(d => (d.Name, d.Pixels))], SheetTileWidth, SheetTileHeight, columns: 6), "tc-30-ready-made-cards");
        var quiet = drawn.Where(d => d.Lit < 1500).Select(d => d.Name).ToList();
        Check($"every ready-made card shows its words ({drawn.Count - quiet.Count} of {drawn.Count}{(quiet.Count > 0 ? "; not: " + string.Join(", ", quiet) : "")})", quiet.Count == 0);
    }

    /// <summary>"Make an opener…": the looks on shelves, a ready-made card picked, a look playing under the mouse, a still saved.</summary>
    private async Task TitleGallery()
    {
        model.Bin = BinTab.Media;
        await Delay(300);
        var editor = OpenerWindow.Open(window, model);
        await Delay(600);
        editor.Pick(OpenerKind.Welcome);
        await OpenerSettle(editor);
        var shelves = Descendants<TextBlock>(editor).Select(t => t.Text).Where(t => Enum.GetValues<LookGroup>().Select(OpenerWindow.ShelfName).Contains(t)).Distinct().Count();
        Check($"the looks sit on their shelves ({shelves} of {Enum.GetValues<LookGroup>().Length})", shelves == Enum.GetValues<LookGroup>().Length);

        editor.Adjust(r => r with { Church = "Hope Chapel" });
        editor.UseCard(TitleCards.Find("welcome-yoruba")!);
        editor.Preview.Seek(5);
        await OpenerSettle(editor);
        Save(editor, "tc-31-window-yoruba-card");
        Check("picking the Yoruba welcome card sets its look and words", editor.Plan.Recipe is { Look: "heritage", Title: "Ẹ káàbọ̀" });

        editor.UseCard(TitleCards.Find("praise-worship")!);
        editor.Preview.Seek(5);
        await OpenerSettle(editor);
        Save(editor, "tc-32-window-praise-card");
        Check("a card keeps the church's name typed already", editor.Plan.Recipe is { Look: "aurora", Church: "Hope Chapel", Title: "Praise & Worship" });

        // Pointing at a look plays it in its tile.
        var before = editor.Preview.HoverFramesShown;
        editor.Preview.Hovered = "constellation";
        var shown = await Until(() => editor.Preview.HoverFramesShown, n => n >= before + 20, 10000);
        Save(editor, "tc-33-window-look-playing-under-the-mouse");
        editor.Preview.Hovered = null;
        Check($"a look plays in its tile under the mouse ({shown - before} pictures)", shown >= before + 20);

        var still = await Within(editor.SaveStillAsync(), TimeSpan.FromMinutes(1));
        Check($"a still picture of the opener goes into the Media bin ({still?.Name})", still is { MediaKind: MediaKind.Image });
        editor.Close();
    }
}
