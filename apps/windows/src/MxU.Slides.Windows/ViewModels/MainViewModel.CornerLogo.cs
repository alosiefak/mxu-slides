using System.IO;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.Input;
using MxU.Slides.Core.Branding;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Scene;
using MxU.Slides.Windows.Infrastructure;
using MxU.Slides.Windows.Rendering;

namespace MxU.Slides.Windows.ViewModels;

/// <summary>
/// The corner logo (Windows only; the Mac has no twin): a small church logo in a corner of the
/// screen. Several logos take turns: one leaves, the next arrives. It sits on the Overlays layer,
/// so it is over the background and any video, and a key feed for a video switcher carries it over
/// the camera. Its settings live beside the library as a Windows extra
/// ("Windows extras/corner-logo/settings.json"), so a Mac never sees them; the logos themselves are
/// ordinary pictures in the media library. What is drawn is built by <see cref="CornerLogos"/> and
/// held by <see cref="ShowState.ShowCornerLogo"/>; this file is the switch and the timer.
/// </summary>
public sealed partial class MainViewModel
{
    private CornerLogoSettings cornerLogo = CornerLogoSettings.Default;
    private DispatcherTimer? cornerLogoTimer;
    private int cornerLogoIndex = -1;
    private int cornerLogoSerial;

    /// <summary>The settings as they are now.</summary>
    public CornerLogoSettings CornerLogo => cornerLogo;

    /// <summary>The logos that can be shown: the listed pictures still in the library, in order.</summary>
    public IReadOnlyList<MediaItem> CornerLogoPictures =>
        [.. cornerLogo.Ids.Select(id => Library.Get<MediaItem>(id)).OfType<MediaItem>().Where(item => item.MediaKind == MediaKind.Image)];

    /// <summary>The picture in the corner now (or arriving), or null.</summary>
    public MediaItem? CornerLogoShowing { get; private set; }

    private void InitializeCornerLogo()
    {
        try
        {
            cornerLogo = (Library.Extras.Get<CornerLogoSettings>(CornerLogos.ExtrasKind, CornerLogos.ExtrasOwner) ?? CornerLogoSettings.Default).Tidied();
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            Log.Error("Reading the corner logo's settings failed", ex);
        }
        StartCornerLogo();
    }

    /// <summary>Saves new settings and shows them straight away.</summary>
    public void SetCornerLogo(CornerLogoSettings next)
    {
        cornerLogo = next.Tidied();
        try
        {
            // Settings never touched are no file at all, like the other Windows extras.
            if (cornerLogo.Matches(CornerLogoSettings.Default)) Library.Extras.Delete(CornerLogos.ExtrasKind, CornerLogos.ExtrasOwner);
            else Library.Extras.Save(CornerLogos.ExtrasKind, CornerLogos.ExtrasOwner, cornerLogo);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("Saving the corner logo's settings failed", ex);
            Problem = $"Couldn't save the corner logo's settings: {ex.Message}";
        }
        OnPropertyChanged(nameof(CornerLogo));
        StartCornerLogo();
    }

    /// <summary>Starts the logos taking turns from the first one, or takes the logo off when it is switched off or there is none.</summary>
    private void StartCornerLogo()
    {
        cornerLogoTimer?.Stop();
        if (!cornerLogo.On || CornerLogoPictures.Count == 0)
        {
            CornerLogoShowing = null;
            if (!Show.HasCornerLogo) return;
            Show.HideCornerLogo(ShowState.HostClock());
            RenderOutputs(SceneTransition.Cut, refreshOnly: true);
            return;
        }
        cornerLogoIndex = -1;
        RollCornerLogo();
        cornerLogoTimer ??= NewCornerLogoTimer();
        cornerLogoTimer.Interval = TimeSpan.FromSeconds(cornerLogo.Seconds);
        cornerLogoTimer.Start();
    }

    private DispatcherTimer NewCornerLogoTimer()
    {
        var timer = new DispatcherTimer(DispatcherPriority.Normal);
        timer.Tick += (_, _) => RollCornerLogo();
        return timer;
    }

    /// <summary>The next logo's turn: the one that is up leaves and the next arrives (with one logo, it comes round again).</summary>
    public void RollCornerLogo()
    {
        var pictures = CornerLogoPictures;
        if (!cornerLogo.On || pictures.Count == 0)
        {
            // The last picture was deleted from the library while it was on.
            StartCornerLogo();
            return;
        }
        cornerLogoIndex = CornerLogos.Next(cornerLogoIndex, pictures.Count);
        var picture = pictures[cornerLogoIndex];
        var settings = cornerLogo;
        var id = $"corner-logo-{++cornerLogoSerial}";
        CornerLogoShowing = picture;
        Show.ShowCornerLogo(canvas => CornerLogos.Overlay(settings, picture, canvas, id));
        RenderOutputs(SceneTransition.Cut, refreshOnly: true);
    }

    /// <summary>
    /// Adds pictures to the logo list, importing each into the media library first. With
    /// <paramref name="cutOut"/>, a picture on a plain white page is cut out like a sticker
    /// (<see cref="StickerCutout"/>) so the white doesn't cover the video. Returns how many were added.
    /// </summary>
    public async Task<int> AddCornerLogoPicturesAsync(IReadOnlyList<string> paths, bool cutOut)
    {
        var scratch = Path.Combine(AppPaths.LocalRoot, "Logo cut-outs", Guid.NewGuid().ToString("N"));
        var added = new List<string>();
        try
        {
            foreach (var path in paths)
            {
                var source = path;
                if (cutOut)
                {
                    try
                    {
                        source = await LogoCutouts.PreparedAsync(path, scratch) ?? path;
                    }
                    catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException or ArgumentException
                        or System.Runtime.InteropServices.COMException or InvalidOperationException)
                    {
                        Log.Error($"Cutting out {path} failed; using it as it is", ex);
                    }
                }
                var item = ImportMediaFiles([source]).FirstOrDefault(m => m.MediaKind == MediaKind.Image);
                if (item is not null) added.Add(item.Id);
            }
        }
        finally
        {
            try
            {
                if (Directory.Exists(scratch)) Directory.Delete(scratch, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Error("Removing the logo cut-out scratch folder failed", ex);
            }
        }
        if (added.Count > 0) SetCornerLogo(cornerLogo with { Logos = [.. cornerLogo.Ids, .. added] });
        return added.Count;
    }

    /// <summary>Opens the corner logo's window.</summary>
    [RelayCommand]
    private void OpenCornerLogo()
    {
        if (System.Windows.Application.Current?.MainWindow is not { } owner) return;
        Views.CornerLogoWindow.Open(owner, this);
    }
}
