using System.Windows;
using MxU.Slides.Core.Updates;
using MxU.Slides.Core.Updates.Testing;
using MxU.Slides.Windows.ViewModels;
using MxU.Slides.Windows.Views;

namespace MxU.Slides.Windows.Infrastructure;

/// <summary>
/// Phase 21, updates from inside the app, against a fake release feed on this PC (never GitHub):
/// <list type="bullet">
/// <item>A check finds the newer version and the bar appears at the top of the main window.</item>
/// <item>"Update now" is refused while a slide is live, and nothing is downloaded.</item>
/// <item>This copy isn't the installed one, so with the screens clear it says to use install.ps1.</item>
/// <item>What's new shows the release's notes; Later hides the bar until a newer version.</item>
/// </list>
/// It never replaces the self-test's own exe (the folder swap is the unit tests' job: UpdateFlowTests).
/// Pictures up-1 to up-4.
/// </summary>
public sealed partial class SelfTest
{
    private async Task UpdatesCheck()
    {
        const string offered = "2026.12.22.1";
        if (AppUpdates.ThisVersion >= AppVersion.Parse(offered)!)
        {
            Skip("the update bar", $"this build is already {AppUpdates.ThisVersion}");
            return;
        }
        var feedBefore = model.Settings.UpdateFeed;
        using var feed = new FakeUpdateFeed();
        feed.AddRelease("2026.12.21.1", FakeUpdateFeed.MakeZip("2026.12.21.1"), notes: "An older one.");
        feed.AddRelease(offered, FakeUpdateFeed.MakeZip(offered),
            notes: "Updates now come from inside the app: a bar says when a new version is out.\nThe Service builder remembers the last motion folder.\nA fix for the stage clock after midnight.");
        feed.AddRelease("2026.12.30.1", FakeUpdateFeed.MakeZip("2026.12.30.1"), prerelease: true);
        var windows = new List<Window>();
        try
        {
            model.ClearAllCommand.Execute(null);
            model.Settings.UpdateFeed = feed.Feed.ToString();
            var said = await model.CheckForUpdatesAsync(byHand: true);
            await Delay(500);
            Check("a check finds the newest Windows release (not the pre-release) and the bar shows it",
                said is null && model.AvailableUpdate?.Version.ToString() == offered && window.UpdateBar.Visibility == Visibility.Visible
                && window.UpdateBar.Buttons.ContainsKey("Update now") && window.UpdateBar.Buttons.ContainsKey("What's new") && window.UpdateBar.Buttons.ContainsKey("Later"));
            Check("the check sends nothing personal: just the app's name", feed.Requests.All(r => r.UserAgent == UpdateClient.UserAgent));
            Save(window, "up-1-update-bar");

            // A slide live: Update now says no, and nothing is fetched.
            var deck = model.ServiceItems.FirstOrDefault(r => r.Name == "Welcome to MxU Slides") ?? model.ServiceItems.FirstOrDefault();
            model.SelectedServiceItem = deck;
            model.GoLiveCommand.Execute(model.Slides.FirstOrDefault());
            await Delay(900);
            var why = await model.UpdateNowAsync();
            await Delay(400);
            Check("Update now is refused while a slide is live, and the bar says why",
                !model.Show.IsEmpty && why?.Contains("showing on the screens", StringComparison.Ordinal) == true
                && window.UpdateBar.StatusText?.Contains("showing on the screens", StringComparison.Ordinal) == true);
            Check("nothing was downloaded or backed up", !feed.Requests.Any(r => r.Path.EndsWith(".zip", StringComparison.Ordinal))
                && !Directory.Exists(Path.Combine(AppUpdates.UpdatesFolder, offered)));
            Save(window, "up-2-refused-while-live");
            model.ClearAllCommand.Execute(null);
            await Delay(400);

            // Screens clear, but this is a build folder, not the installed app.
            if (!AppUpdates.IsInstalledCopy)
                Check("a copy that isn't installed says to install it with install.ps1",
                    await model.UpdateNowAsync() == UpdateRules.NotInstalled && !feed.Requests.Any(r => r.Path.EndsWith(".zip", StringComparison.Ordinal)));

            var whatsNew = WhatsNewWindow.Open(window, model.AvailableUpdate!);
            windows.Add(whatsNew);
            await Delay(600);
            Check("What's new shows the release's notes", whatsNew.Notes.Text.StartsWith("Updates now come from inside the app", StringComparison.Ordinal));
            Save(whatsNew, "up-3-whats-new");
            whatsNew.Close();

            model.HideUpdateUntilNext();
            await Delay(300);
            Check("Later hides the bar", window.UpdateBar.Visibility == Visibility.Collapsed);
            feed.AddRelease("2026.12.23.1", FakeUpdateFeed.MakeZip("2026.12.23.1"), notes: "A newer one.");
            await model.CheckForUpdatesAsync(byHand: false);
            await Delay(300);
            Check("a newer version brings the bar back", window.UpdateBar.Visibility == Visibility.Visible && model.AvailableUpdate?.Version.ToString() == "2026.12.23.1");

            var settings = new SettingsWindow(model, model.Outputs!) { Owner = window };
            windows.Add(settings);
            settings.Show();
            await Delay(600);
            settings.AboutPanel.BringIntoView();
            await Delay(400);
            Check("Settings › About has the version and \"Check for updates automatically\", on by default",
                settings.AboutPanel.AutoCheck.IsChecked == true && model.Settings.UpdateCheckAutomatically
                && Descendants<System.Windows.Controls.TextBlock>(settings.AboutPanel).Any(t => t.Text.Contains(MainViewModel.VersionText, StringComparison.Ordinal)));
            Save(settings, "up-4-settings-about");
        }
        finally
        {
            foreach (var open in windows) open.Close();
            model.HideUpdateUntilNext();
            model.Settings.UpdateFeed = feedBefore;
            model.ClearAllCommand.Execute(null);
        }
    }
}
