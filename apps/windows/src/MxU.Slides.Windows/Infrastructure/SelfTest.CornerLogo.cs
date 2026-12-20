using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MxU.Slides.Core.Branding;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Outputs;
using MxU.Slides.Core.Scene;
using MxU.Slides.Windows.Views;

namespace MxU.Slides.Windows.Infrastructure;

// The corner logo (MainViewModel.CornerLogo.cs, HOW-IT-WORKS section 75): a small logo in a corner
// of the screen that takes turns with others. Two made-up logos are added, one drawn on a white
// page (it must be cut out) and one already see-through. An ordinary screen and a green key feed,
// both on stand-in outputs, show what the audience and a video switcher would get, and the
// pictures they sent are checked dot by dot. Pictures 13-logo-….
public sealed partial class SelfTest
{
    private static bool IsLogoBlue((byte R, byte G, byte B) p) => p is { B: > 170, R: < 90, G: < 130 };
    private static bool IsLogoRed((byte R, byte G, byte B) p) => p is { R: > 190, G: < 80, B: < 80 };

    /// <summary>A made-up logo: a blue ring with a white middle on a white page, or a red disc on nothing.</summary>
    private static string LogoPicture(string folder, string name, bool onWhite)
    {
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            if (onWhite)
            {
                context.DrawRectangle(Brushes.White, null, new Rect(0, 0, 600, 400));
                context.DrawEllipse(Brushes.White, new Pen(new SolidColorBrush(Color.FromRgb(20, 60, 220)), 46), new Point(300, 200), 130, 130);
                context.DrawRectangle(new SolidColorBrush(Color.FromRgb(20, 60, 220)), null, new Rect(270, 170, 60, 60));
            }
            else
            {
                context.DrawEllipse(new SolidColorBrush(Color.FromRgb(225, 30, 40)), null, new Point(200, 200), 180, 180);
            }
        }
        var bitmap = new RenderTargetBitmap(onWhite ? 600 : 400, 400, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var path = Path.Combine(folder, name);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
        return path;
    }

    private async Task CornerLogoCheck()
    {
        if (model.Outputs is not { } outputs) return;
        var config = outputs.Config;
        var folder = Path.Combine(Path.GetTempPath(), $"MxU Slides logo test {Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        var sinks = new[] { new CountingSink(), new CountingSink() };
        var factory = outputs.DeviceSinkFactory;
        outputs.DeviceSinkFactory = device => device switch
        {
            "ndi:MxU logo test ordinary" => sinks[0],
            "ndi:MxU logo test green" => sinks[1],
            _ => factory?.Invoke(device),
        };
        var ordinary = config.AddScreen("Logo test: TV", 1280, 720)!;
        var green = config.AddScreen("Logo test: switcher key", 1280, 720)!;
        var added = new List<MediaItem>();
        try
        {
            config.AssignDevice(ordinary.Id, "ndi:MxU logo test ordinary", "Logo test ordinary");
            config.AssignDevice(green.Id, "ndi:MxU logo test green", "Logo test green");
            config.SetKeyFeed(green.Id, KeyFeedMode.Green);
            outputs.Apply();
            model.ClearAllCommand.Execute(null);

            Check("the corner logo is off to begin with, with no logos and no settings file",
                !model.CornerLogo.On && !model.Show.HasCornerLogo && model.CornerLogoPictures.Count == 0
                && model.Library.Extras.Read<CornerLogoSettings>(CornerLogos.ExtrasKind, CornerLogos.ExtrasOwner) is null);
            model.ShowingOverlays = true;
            model.OpenCornerLogoCommand.Execute(null);
            await Delay(500);
            var logoWindow = CornerLogoWindow.Current;
            Check("Overlays › Corner logo… opens its window: switch off, no logo yet",
                logoWindow is not null && logoWindow.Switch.IsChecked == false && logoWindow.TileCount == 0);
            logoWindow?.Close();

            // Two logos: one on a white page (cut out on the way in), one already see-through (left alone).
            var onWhite = LogoPicture(folder, "Test church logo.png", onWhite: true);
            var clear = LogoPicture(folder, "Second logo.png", onWhite: false);
            var count = await model.AddCornerLogoPicturesAsync([onWhite, clear], cutOut: true);
            added.AddRange(model.CornerLogoPictures);
            var logos = added.ToList();
            Check($"two logo pictures are added to the list and to the media library ({count} added)", count == 2 && logos.Count == 2);
            if (logos.Count < 2) return;
            Check($"the one on a white page was cut out, the see-through one left as it was ({logos[0].FileName}; {logos[1].FileName})",
                logos[0].FileName.EndsWith("(cut out).png", StringComparison.Ordinal) && logos[1].FileName == "Second logo.png");
            if (model.Library.BlobPath(logos[0]) is { } cutPath)
            {
                var cut = new FormatConvertedBitmap(new BitmapImage(new Uri(cutPath)), PixelFormats.Bgra32, null, 0);
                var dots = new byte[cut.PixelWidth * cut.PixelHeight * 4];
                cut.CopyPixels(dots, cut.PixelWidth * 4, 0);
                var middle = (cut.PixelHeight / 2 * cut.PixelWidth + cut.PixelWidth / 2) * 4;
                Check($"the cut-out is trimmed to the logo ({cut.PixelWidth} × {cut.PixelHeight}), clear at its corner and solid in the middle",
                    cut.PixelWidth is > 300 and < 380 && dots[3] == 0 && dots[middle + 3] == 255);
            }
            Check("adding logos does not switch the logo on", !model.Show.HasCornerLogo && !model.CornerLogo.On);

            // Over a background, as on a Sunday. Count the logo-coloured dots in its corner before and after.
            var (worship, camera) = await LooksBackdrops();
            // Taken away again at the end: a later section imports the same pictures and must not be asked about copies.
            added.Add(worship);
            added.Add(camera);
            model.FireMedia(worship);
            await Delay(1500);
            var settings = model.CornerLogo with { On = true, Seconds = CornerLogoSettings.MinimumSeconds, Motion = LogoMotion.Zoom, Size = 0.22 };
            var place = CornerLogos.Frame(settings, CornerLogos.AspectOf(logos[0]), SceneSize.Hd);
            var corner = new SceneRect(place.X / 1920, place.Y / 1080, place.Width / 1920, place.Height / 1080);
            var before = await KeyFeedFrame(outputs, ordinary.Id, sinks[0], "13-logo-0-before");
            var blueBefore = before.Count(corner, IsLogoBlue);

            model.SetCornerLogo(settings);
            var switchedOn = ShowState.HostClock();
            await Delay(1800);
            var a = await KeyFeedFrame(outputs, ordinary.Id, sinks[0], "13-logo-1-first-on-tv");
            var b = await KeyFeedFrame(outputs, green.Id, sinks[1], "13-logo-1-first-on-key-feed");
            Save(window, "13-logo-1-operator");
            Check($"switched on, the first logo is in the top right corner of the TV ({a.Count(corner, IsLogoBlue) - blueBefore} more blue dots there)",
                model.Show.HasCornerLogo && model.CornerLogoShowing?.Id == logos[0].Id && a.Count(corner, IsLogoBlue) - blueBefore > 2000);
            var elsewhere = new SceneRect(0, 0.5, 1, 0.5);
            Check("…and nowhere else: the bottom half of the TV is as it was",
                Math.Abs(a.Count(elsewhere, IsLogoBlue) - before.Count(elsewhere, IsLogoBlue)) < 400);
            Check($"the key feed for a video switcher carries it over pure green ({b.Count(corner, IsLogoBlue)} blue dots; the far corners still green)",
                b.Count(corner, IsLogoBlue) > 2000 && b.At(4, 4) == (0, 255, 0) && b.At(4, 715) == (0, 255, 0) && b.At(1275, 715) == (0, 255, 0));
            Check("the logo is not one of the live overlays, and the show still counts as media only",
                model.Show.LiveOverlays.Count == 0 && model.Show.LiveMedia.Count > 0);

            // The second logo takes its turn: the first leaves, then the second arrives.
            var rolled = await Until(() => model.CornerLogoShowing?.Id == logos[1].Id, TimeSpan.FromSeconds(8));
            var tookTurn = ShowState.HostClock() - switchedOn;
            await Delay(1900);
            a = await KeyFeedFrame(outputs, ordinary.Id, sinks[0], "13-logo-2-second-on-tv");
            Check($"after {tookTurn:0.0} s the second logo takes its turn ({a.Count(corner, IsLogoRed)} red dots in the corner, {a.Count(corner, IsLogoBlue) - blueBefore} blue left)",
                rolled && a.Count(corner, IsLogoRed) > 2000 && a.Count(corner, IsLogoBlue) - blueBefore < 300);

            // A longer stay with a card and the spin, so the rest can be checked without a turn happening underneath.
            model.SetCornerLogo(model.CornerLogo with { Seconds = 60, Motion = LogoMotion.Spin, Plate = LogoPlate.White, Corner = LogoCorner.BottomLeft });
            place = CornerLogos.Frame(model.CornerLogo, CornerLogos.AspectOf(logos[0]), SceneSize.Hd);
            corner = new SceneRect(place.X / 1920, place.Y / 1080, place.Width / 1920, place.Height / 1080);
            await Delay(2200);
            a = await KeyFeedFrame(outputs, ordinary.Id, sinks[0], "13-logo-3-card-bottom-left");
            Check($"moved to the bottom left on a white card ({a.Count(corner, IsLogoBlue)} blue and {a.Count(corner, IsWhite)} white dots there)",
                a.Count(corner, IsLogoBlue) > 2000 && a.Count(corner, IsWhite) > 2000);

            model.ClearAllCommand.Execute(null);
            await Delay(1200);
            a = await KeyFeedFrame(outputs, ordinary.Id, sinks[0], "13-logo-4-after-clear-all");
            Check($"Clear all takes the background off but leaves the logo up ({a.Count(corner, IsLogoBlue)} blue dots)",
                model.Show.IsEmpty && model.Show.HasCornerLogo && a.Count(corner, IsLogoBlue) > 2000);

            model.OpenCornerLogoCommand.Execute(null);
            await Delay(1500);
            logoWindow = CornerLogoWindow.Current;
            Check("the window now shows the switch on, both logos, and the sample picture playing",
                logoWindow is not null && logoWindow.Switch.IsChecked == true && logoWindow.TileCount == 2
                && logoWindow.Preview.Scene is { } sample && sample.AllItems.Count() >= 3);
            if (logoWindow is not null)
            {
                Save(logoWindow, "13-logo-5-window");
                logoWindow.Switch.IsChecked = false;
                logoWindow.Switch.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                await Delay(1500);
                a = await KeyFeedFrame(outputs, ordinary.Id, sinks[0], "13-logo-6-switched-off");
                Check($"the window's switch takes the logo off ({a.Count(corner, IsLogoBlue)} blue dots left)",
                    !model.CornerLogo.On && !model.Show.HasCornerLogo && a.Count(corner, IsLogoBlue) < 50);
                logoWindow.Close();
            }
            var saved = model.Library.Extras.Read<CornerLogoSettings>(CornerLogos.ExtrasKind, CornerLogos.ExtrasOwner)?.Value;
            Check("the settings are kept beside the library as a Windows extra (off, two logos, bottom left)",
                saved is { On: false, Corner: LogoCorner.BottomLeft } && saved.Ids.SequenceEqual(logos.Select(m => m.Id)));
        }
        catch (Exception ex)
        {
            failures++;
            report.AppendLine($"FAIL  the corner logo checks crashed: {ex}");
        }
        finally
        {
            CornerLogoWindow.Current?.Close();
            // Back to never having been used, so the sections after this one start as they always did.
            model.SetCornerLogo(CornerLogoSettings.Default);
            foreach (var item in added) model.Library.Delete<MediaItem>(item.Id);
            model.RefreshMedia();
            model.ClearAllCommand.Execute(null);
            config.RemoveScreen(ordinary.Id);
            config.RemoveScreen(green.Id);
            outputs.Apply();
            outputs.DeviceSinkFactory = factory;
            try { Directory.Delete(folder, recursive: true); }
            catch (IOException) { }
        }
    }
}
