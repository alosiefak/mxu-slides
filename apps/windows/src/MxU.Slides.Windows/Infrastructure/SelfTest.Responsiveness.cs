using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using MxU.Slides.Core.Model;
using MxU.Slides.Windows.Views;

namespace MxU.Slides.Windows.Infrastructure;

/// <summary>
/// Typing must never wait behind the show. At church on 2026-11-28 the app's own watchdog logged
/// the UI thread blocked for a quarter of a second to nearly two seconds, dozens of times, while the
/// demo ran: keystrokes arrived late and pasted text landed in the wrong box.
/// <para>
/// WPF does the keyboard and the mouse at <see cref="DispatcherPriority.Input"/>. So this section
/// asks, many times, "how long does a piece of work at Input priority wait?" while the same kind of
/// show runs: a motion background, an Arena song moving on, gallery lower thirds going up and down,
/// and the opener window open. A watcher on its own thread saves the UI thread's call stack whenever
/// it doesn't answer for a quarter of a second, so a freeze shows what it was doing.
/// </para>
/// </summary>
public sealed partial class SelfTest
{
    private async Task ResponsivenessCheck()
    {
        var quiet = await InputWait(TimeSpan.FromSeconds(2));
        report.AppendLine($"NOTE  typing delay with nothing showing: {quiet}");
        await FirstOpenCheck();

        // A looping motion background, as the demo had (Bokeh, short and small so it renders quickly).
        var maker = MotionBackgroundWindow.Open(window, model);
        maker.PickStyle("bokeh");
        maker.Adjust(r => r with { Seconds = 6 });
        maker.SizeOverride = (1280, 720);
        var background = await maker.RenderAsync(replaceExisting: false);
        maker.Close();
        Check("a motion background for the busy show was made", background is not null);

        var arena = model.Library.All<Theme>().FirstOrDefault(t => t.Name == "Arena");
        Check("the Arena look is there", arena is not null);
        if (background is null || arena is null) return;
        Slide Lyric(int n, string text) => new()
        {
            Id = $"selftest-busy-{n}", Name = "Verse", ThemeSlideName = "Lyrics",
            Objects = [new SlideObject { Id = $"selftest-busy-{n}-lyrics", ObjectKind = SlideObjectKind.Text, Name = "Lyrics", Text = text }],
        };
        var song = new Presentation
        {
            Id = "selftest-busy-song", Name = "Busy show song", PresentationKind = PresentationKind.Song, ThemeId = arena.Id,
            Slides = [Lyric(1, "Morning light has come again\nover roof and road and rain"), Lyric(2, "Every window starts to glow\nwith a kindness we can know"),
                Lyric(3, "So we lift our voices high\nlike the swallows in the sky"), Lyric(4, "All our thanks we gladly bring\nto the Maker of the spring")],
        };
        model.Library.Save(song);
        model.SelectedOverlayPack = model.OverlayPacks.FirstOrDefault(p => p == "Arena") ?? model.SelectedOverlayPack;
        await Delay(500);
        var overlays = model.Overlays.Take(6).ToList();

        var opener = OpenerWindow.Open(window, model);
        using var watcher = new FreezeWatcher(window.Dispatcher);
        try
        {
            model.FireMedia(background);
            var showing = RunBusyShow(song, overlays);
            await Delay(1000);
            var busy = await InputWait(TimeSpan.FromSeconds(16));
            await showing;
            report.AppendLine($"NOTE  {watcher.Summary}");
            if (watcher.Stacks.Length > 0) await File.WriteAllTextAsync(Path.Combine(folder, "responsiveness-freezes.txt"), watcher.Stacks);
            Check($"typing isn't held up while the show runs ({busy})", busy.Typical < 30 && busy.Worst95 < 100);
            Check($"the screen never freezes for half a second while the show runs (longest {watcher.Longest:0} ms)", watcher.Longest < 500);
        }
        finally
        {
            opener.Close();
            model.ClearAllCommand.Execute(null);
            model.Library.Delete<Presentation>(song.Id);
        }
    }

    /// <summary>
    /// The first time each window the demo used is opened, and the first time an item with an effect
    /// is drawn: how long the screen stops answering. At church these came one after another and each
    /// froze the app for up to two seconds (the first effect for five).
    /// </summary>
    private async Task FirstOpenCheck()
    {
        async Task Time(string what, Func<Window?> open)
        {
            using var watcher = new FreezeWatcher(window.Dispatcher, label: what);
            var opened = open();
            await Delay(1500);
            opened?.Close();
            await Delay(300);
            report.AppendLine($"NOTE  first {what}: longest freeze {watcher.Longest:0} ms");
            if (watcher.Stacks.Length > 0) await File.AppendAllTextAsync(Path.Combine(folder, "responsiveness-freezes.txt"), watcher.Stacks);
            firstOpenWorst = Math.Max(firstOpenWorst, watcher.Longest);
        }
        await Time("lower-thirds gallery", () => LowerThirdGalleryWindow.Open(window, model));
        await Time("Bible window", () => BibleWindow.Open(window, model));
        await Time("Notes window", () => Views.Notes.NotesWindow.Open(window, model));
        await Time("opener window", () => OpenerWindow.Open(window, model));
        await Time("motion background window", () => MotionBackgroundWindow.Open(window, model));
        await Time("Screens & Settings", () => { var s = new SettingsWindow(model, model.Outputs!) { Owner = window }; s.Show(); return s; });
        Check($"no window freezes the screen for half a second the first time it opens (worst {firstOpenWorst:0} ms)", firstOpenWorst < 500);
    }

    private double firstOpenWorst;

    /// <summary>What the operator did at church, compressed: the next verse every few seconds, lower thirds up and down.</summary>
    private async Task RunBusyShow(Presentation song, List<ViewModels.OverlayTileViewModel> overlays)
    {
        for (var step = 0; step < 8; step++)
        {
            FireSlide(song, step % song.Slides.Count);
            if (overlays.Count > 0)
            {
                var tile = overlays[step % overlays.Count];
                model.ToggleOverlayCommand.Execute(tile);
                await Delay(1000);
                model.ToggleOverlayCommand.Execute(tile);
            }
            await Delay(1000);
        }
    }

    private sealed record InputDelay(double Typical, double Worst95, double Worst)
    {
        public override string ToString() => $"typically {Typical:0} ms, 95% within {Worst95:0} ms, worst {Worst:0} ms";
    }

    /// <summary>Over <paramref name="span"/>, how long work at Input priority waits for the UI thread (milliseconds).</summary>
    private async Task<InputDelay> InputWait(TimeSpan span)
    {
        var waits = new List<double>();
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < span)
        {
            var asked = Stopwatch.GetTimestamp();
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Input);
            waits.Add(Stopwatch.GetElapsedTime(asked).TotalMilliseconds);
            await Task.Delay(20); // about as often as fast typing
        }
        waits.Sort();
        double At(double share) => waits[Math.Clamp((int)(share * waits.Count), 0, waits.Count - 1)];
        return new InputDelay(At(0.5), At(0.95), waits[^1]);
    }

    /// <summary>
    /// Pings the UI thread from a thread of its own, like the app's HangWatch, but saves the UI thread's
    /// call stack whenever a ping isn't answered within a quarter of a second (at most 8 times), while
    /// the freeze is still happening.
    /// </summary>
    private sealed class FreezeWatcher : IDisposable
    {
        private readonly Dispatcher dispatcher;
        private readonly int uiThreadId;
        private readonly Thread thread;
        private readonly StringBuilder stacks = new();
        private readonly List<double> freezes = [];
        private readonly string label;
        private volatile bool done;

        public FreezeWatcher(Dispatcher dispatcher, string label = "the busy show")
        {
            this.dispatcher = dispatcher;
            this.label = label;
            uiThreadId = dispatcher.Thread.ManagedThreadId;
            thread = new Thread(Watch) { IsBackground = true, Name = "MxU self-test freeze watcher" };
            thread.Start();
        }

        public double Longest { get; private set; }
        public string Stacks { get { lock (stacks) return stacks.ToString(); } }
        public string Summary => freezes.Count == 0
            ? "the UI thread never stopped answering for a quarter of a second"
            : $"the UI thread stopped answering {freezes.Count} time(s) for over 250 ms (longest {Longest:0} ms); stacks in responsiveness-freezes.txt";

        private void Watch()
        {
            var captured = 0;
            while (!done)
            {
                var asked = Stopwatch.GetTimestamp();
                var ping = dispatcher.InvokeAsync(() => { }, DispatcherPriority.Normal).Task;
                if (!ping.Wait(250) && !done)
                {
                    // Reading the stacks pauses the whole app (a snapshot of the process), longer when it
                    // holds a lot of memory. That pause isn't the app's own freeze, so it's taken off.
                    var capture = 0.0;
                    if (captured < 8)
                    {
                        captured++;
                        var reading = Stopwatch.GetTimestamp();
                        var described = ThreadStacks.Describe(uiThreadId, maxFrames: 25);
                        capture = Stopwatch.GetElapsedTime(reading).TotalMilliseconds;
                        var uiOnly = described.Split("\nThread ", 2)[0];
                        lock (stacks) stacks.AppendLine($"--- {label}: freeze {captured}, {Stopwatch.GetElapsedTime(asked).TotalMilliseconds - capture:0} ms in (reading the stacks took {capture:0} ms more) ---").AppendLine(uiOnly);
                    }
                    ping.Wait(TimeSpan.FromSeconds(30));
                    var lasted = Math.Max(250, Stopwatch.GetElapsedTime(asked).TotalMilliseconds - capture);
                    freezes.Add(lasted);
                    Longest = Math.Max(Longest, lasted);
                }
                Thread.Sleep(50);
            }
        }

        public void Dispose()
        {
            done = true;
            thread.Join(TimeSpan.FromSeconds(2));
        }
    }
}
