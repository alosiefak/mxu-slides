using System.Collections;
using System.Collections.Specialized;
using System.IO;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.Input;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Outputs;
using MxU.Slides.Core.Scene;
using MxU.Slides.Production.Atem;
using MxU.Slides.Production.Devices;
using MxU.Slides.Windows.Infrastructure;
using MxU.Slides.Windows.Rendering;

namespace MxU.Slides.Windows.ViewModels;

/// <summary>
/// Phase 23, the stream output (Windows only). One screen, set up once by the wizard
/// (Views/Stream/StreamSetupWindow.cs), goes down one cable into the ATEM. Each time the outputs are
/// drawn, <see cref="PlanStream"/> asks the rules (Core/Outputs/StreamOutput.cs) what the stream and
/// the church screens should do with what is live, and hands the answer to the outputs. The Stream
/// strip (Views/Stream/StreamStrip.cs) is the one control on the main window: a thumbnail, Stream
/// graphics On/Off, Clear stream and Logo. With no stream set up, nothing here changes anything.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>The Windows extra that holds an item's Church / Stream choice (Both is no file).</summary>
    public const string StreamAudienceKind = "stream-audience";

    private sealed record AudienceRecord(string Audience);

    private readonly Dictionary<string, StreamAudience> audiences = new(StringComparer.Ordinal);
    private readonly StreamKeyFollow keyFollow = new();
    private DispatcherTimer? streamWatch;

    /// <summary>The stream's setup, when it is set up and its screen still exists; null otherwise.</summary>
    public StreamSetup? Stream =>
        Settings.Stream is { ScreenId: { } id } setup && Outputs?.Config.Screen(id) is not null ? setup : null;

    public bool IsStreamSetUp => Stream is not null;

    /// <summary>The plan the outputs are drawing now (null without a stream).</summary>
    public StreamPlan? StreamPlanNow { get; private set; }

    /// <summary>The ATEM's upstream key is on air, as the switcher itself last said.</summary>
    public bool StreamOnAir { get; private set; }

    /// <summary>The ATEM link's light: null when the app doesn't switch the keyer.</summary>
    public DeviceStatus? StreamAtemStatus { get; private set; }

    /// <summary>Raised when anything the Stream strip shows has changed.</summary>
    public event Action? StreamChanged;

    private void InitializeStream()
    {
        try
        {
            foreach (var owner in Library.Extras.Owners(StreamAudienceKind))
                if (Library.Extras.Get<AudienceRecord>(StreamAudienceKind, owner) is { } saved && StreamRules.ParseAudience(saved.Audience) is var value and not StreamAudience.Both)
                    audiences[owner] = value;
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            Log.Error("Reading the Church / Stream choices failed", ex);
        }
        // New rows and tiles get their chip as they arrive.
        void Stamp(object? _, NotifyCollectionChangedEventArgs e) => StampChips(e.NewItems);
        ServiceItems.CollectionChanged += Stamp;
        Overlays.CollectionChanged += Stamp;
        MediaItems.CollectionChanged += Stamp;
    }

    // MARK: Church / Stream / Both

    public StreamAudience AudienceOf(string? id) => id is not null && audiences.TryGetValue(id, out var value) ? value : StreamAudience.Both;

    /// <summary>Saves an item's choice (a Windows extra, never in the shared document) and redraws the screens.</summary>
    public void SetAudience(string id, StreamAudience value)
    {
        if (AudienceOf(id) == value) return;
        try
        {
            if (value == StreamAudience.Both)
            {
                audiences.Remove(id);
                Library.Extras.Delete(StreamAudienceKind, id);
            }
            else
            {
                audiences[id] = value;
                Library.Extras.Save(StreamAudienceKind, id, new AudienceRecord(value.Raw()!));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("Saving a Church / Stream choice failed", ex);
            Problem = $"Couldn't save where that item goes: {ex.Message}";
        }
        StampChips(null);
        RenderOutputs(SceneTransition.Cut, refreshOnly: true);
    }

    /// <summary>The chip: Both → Church → Stream → Both.</summary>
    [RelayCommand]
    private void CycleAudience(AudienceChip? chip)
    {
        if (chip is null || !IsStreamSetUp) return;
        SetAudience(chip.Id, chip.Value.Next());
    }

    /// <summary>Gives chips their value, and shows them only once a stream is set up. Null: every row and tile.</summary>
    private void StampChips(IList? items)
    {
        var shows = IsStreamSetUp;
        IEnumerable<AudienceChip> chips = items is null
            ? [.. ServiceItems.Select(r => r.Audience), .. Overlays.Select(o => o.Audience), .. MediaItems.Select(m => m.Audience)]
            : items.OfType<object>().Select(i => i switch
            {
                ServiceItemViewModel row => row.Audience,
                OverlayTileViewModel tile => tile.Audience,
                MediaTileViewModel media => media.Audience,
                _ => null,
            }).OfType<AudienceChip>();
        foreach (var chip in chips)
        {
            chip.Value = AudienceOf(chip.Id);
            // A header row is not an item that goes anywhere.
            chip.Shows = shows && !ServiceItems.Any(r => r.IsHeader && ReferenceEquals(r.Audience, chip));
        }
    }

    // MARK: The plan, each time the outputs are drawn

    /// <summary>
    /// What is live now, as the rules need it: the slide's kind and its service row's choice, media
    /// fired by itself (a looping video under the words of a live slide is a background, not an item),
    /// every overlay up, and the corner logo.
    /// </summary>
    private StreamNow StreamNowFromShow()
    {
        StreamContent? media = null;
        LayerKind? mediaLayer = null;
        var mediaAudience = StreamAudience.Both;
        foreach (var layer in new[] { LayerKind.Videos, LayerKind.StillGraphics })
        {
            if (!Show.FiredByItself(layer) || !Show.LiveMedia.TryGetValue(layer, out var cue)) continue;
            if (Show.Live is not null && cue.Loops == true) continue;
            var item = Library.Get<MediaItem>(cue.MediaId);
            media = item?.MediaKind == MediaKind.Video || layer == LayerKind.Videos && item is null ? StreamContent.Video : StreamContent.Photo;
            mediaLayer = layer;
            mediaAudience = AudienceOf(cue.MediaId) is var own and not StreamAudience.Both
                ? own
                : AudienceOf(ServiceItems.FirstOrDefault(r => r.Item.RefId == cue.MediaId)?.Item.Id);
            break;
        }
        return new StreamNow
        {
            Slide = Show.Live is { } live ? StreamRules.Classify(live.Slide, live.Presentation) : null,
            LiveSlide = Show.Live?.Slide,
            SlideAudience = AudienceOf(Live?.ItemId),
            Media = media,
            MediaLayer = mediaLayer,
            MediaAudience = mediaAudience,
            Overlays = [.. Show.LiveOverlays.Select(o => (o.Id, AudienceOf(o.Id)))],
            LogoUp = Show.HasCornerLogo,
        };
    }

    /// <summary>Called at the start of every RenderOutputs: works out the plan and hands it to the outputs.</summary>
    private void PlanStream()
    {
        if (Outputs is not { } outputs) return;
        if (Stream is not { } setup)
        {
            outputs.Config.SetStreamPlan(null, null);
            if (StreamPlanNow is null) return;
            StreamPlanNow = null;
            StreamChanged?.Invoke();
            return;
        }
        var style = setup.StyleThemeId is { } themeId ? Library.Get<Theme>(themeId) : null;
        var plan = StreamPlanner.Plan(StreamNowFromShow(), setup, style);
        outputs.Config.SetStreamPlan(setup.ScreenId, plan);
        var changed = StreamPlanNow is null || StreamPlanNow.ShowsSomething != plan.ShowsSomething || StreamPlanNow.Content != plan.Content || StreamPlanNow.Shape != plan.Shape;
        StreamPlanNow = plan;
        FollowKey(setup, plan);
        if (changed) StreamChanged?.Invoke();
    }

    // MARK: The Stream strip's buttons

    public bool StreamGraphicsOn => Stream?.GraphicsOn ?? true;

    /// <summary>Stream graphics On/Off: off, the stream shows nothing at all (the camera clean); on again, it all comes back.</summary>
    [RelayCommand]
    public void ToggleStreamGraphics()
    {
        if (Stream is not { } setup) return;
        setup.GraphicsOn = !setup.GraphicsOn;
        Log.Info($"Stream: graphics {(setup.GraphicsOn ? "on" : "off")}");
        Settings.Save();
        RenderOutputs(DefaultTransition());
        StreamChanged?.Invoke();
    }

    /// <summary>
    /// Clear stream: takes down every stream-only overlay and the corner logo, now. The church screens
    /// never showed those, so the hall doesn't change. The words of a song stay (that is the rule's job).
    /// </summary>
    [RelayCommand]
    public void ClearStream()
    {
        if (!IsStreamSetUp) return;
        Log.Info("Stream: clear stream graphics");
        var now = ShowState.HostClock();
        foreach (var overlay in Show.LiveOverlays.Where(o => AudienceOf(o.Id) == StreamAudience.Stream).ToList())
            Show.DismissOverlay(overlay.Id, now);
        if (cornerLogo.On) SetCornerLogo(cornerLogo with { On = false });
        MarkLiveOverlays();
        RenderOutputs(SceneTransition.Cut, refreshOnly: true);
        StreamChanged?.Invoke();
    }

    public bool StreamLogoOn => cornerLogo.On;

    /// <summary>Whether the Logo button can do anything: a logo picture has been added (Overlays › Corner logo…).</summary>
    public bool HasStreamLogo => CornerLogoPictures.Count > 0;

    /// <summary>Logo on/off: the corner logo (stream only while a stream is set up).</summary>
    [RelayCommand]
    public void ToggleStreamLogo()
    {
        if (!HasStreamLogo) return;
        SetCornerLogo(cornerLogo with { On = !cornerLogo.On });
        StreamChanged?.Invoke();
    }

    /// <summary>The picture cards that match the setup now.</summary>
    public (StreamCard Stream, StreamCard Church)? StreamCards => Stream is { } setup ? StreamCard.Current(setup) : null;

    /// <summary>A card was tapped: songs change to it until another is tapped.</summary>
    public void PickStreamCard(StreamCard card)
    {
        if (Stream is not { } setup) return;
        card.Apply(setup);
        Log.Info($"Stream: songs now \"{card.Title}\"");
        Settings.Save();
        RenderOutputs(DefaultTransition());
        StreamChanged?.Invoke();
    }

    /// <summary>A rule changed on the rules card (in Screens &amp; Settings).</summary>
    public void SetStreamRule(StreamContent content, StreamShape? stream, ChurchShape? church)
    {
        if (Stream is not { } setup) return;
        if (stream is { } s) setup.SetShape(content, s);
        if (church is { } c) setup.SetChurch(content, c);
        Settings.Save();
        RenderOutputs(DefaultTransition());
        StreamChanged?.Invoke();
    }

    // MARK: Setting it up (the wizard)

    /// <summary>
    /// Makes (or updates) the one screen marked as the Stream output: it goes to <paramref name="display"/>,
    /// over <paramref name="colour"/>, with <paramref name="styleThemeId"/>'s lower and side thirds. Undo with
    /// <see cref="RemoveStream"/>. Returns the screen.
    /// </summary>
    public PlaceholderScreen? SetUpStream(string? display, string? displayName, KeyFeedMode colour, string? styleThemeId)
    {
        if (Outputs is not { } outputs || colour == KeyFeedMode.Off) return null;
        var config = outputs.Config;
        var setup = Settings.Stream ?? new StreamSetup();
        var screen = setup.ScreenId is { } id ? config.Screen(id) : null;
        screen ??= config.AddScreen("Stream (to the ATEM)", 1920, 1080);
        if (screen is null) return null;
        if (display is not null && config.Device(screen.Id) != display) config.AssignDevice(screen.Id, display, displayName);
        config.SetRole(screen.Id, ScreenRole.Audience);
        config.SetKeyFeed(screen.Id, colour);
        config.SetScreenLook(screen.Id, null); // the rules pick its look for each slide
        setup.ScreenId = screen.Id;
        setup.StyleThemeId = styleThemeId;
        Settings.Stream = setup;
        Settings.Save();
        Log.Info($"Stream: set up on \"{displayName ?? display ?? "no display yet"}\" over {colour.Raw()}");
        keyFollow.Reset();
        outputs.Apply();
        StampChips(null);
        RenderOutputs(SceneTransition.Cut);
        StreamChanged?.Invoke();
        return screen;
    }

    /// <summary>Stops using a stream output: its screen goes, and every screen shows what it showed before.</summary>
    public void RemoveStream()
    {
        if (Outputs is not { } outputs || Settings.Stream is not { } setup) return;
        if (setup.ScreenId is { } id && outputs.Config.Screen(id) is not null) outputs.Config.RemoveScreen(id);
        Settings.Stream = null;
        Settings.Save();
        StopStreamWatch();
        outputs.Apply();
        StampChips(null);
        RenderOutputs(SceneTransition.Cut);
        StreamChanged?.Invoke();
    }

    /// <summary>"Let MxU Slides switch the stream keyer": on with an ATEM and its input, or off.</summary>
    public void SetStreamAtem(bool follows, string? deviceId, int input, int keyer = 1)
    {
        if (Stream is not { } setup) return;
        setup.AtemFollows = follows && deviceId is not null;
        setup.AtemDeviceId = deviceId;
        setup.AtemInput = Math.Clamp(input, 1, 20);
        setup.AtemKeyer = Math.Clamp(keyer, 1, 4);
        Settings.Save();
        keyFollow.Reset();
        if (setup.AtemFollows) Production.Start();
        RenderOutputs(SceneTransition.Cut, refreshOnly: true);
        StreamChanged?.Invoke();
    }

    /// <summary>The ATEMs this PC knows (Screens &amp; Settings › Production).</summary>
    public IReadOnlyList<DeviceSettings> AtemDevices => [.. Production.Setups.Where(d => d.Kind == DeviceKind.Atem)];

    /// <summary>Adds an ATEM by its address, as Production's own form does, and returns its id.</summary>
    public string AddAtem(string host)
    {
        var device = new DeviceSettings { Kind = DeviceKind.Atem, Name = "ATEM", Host = host.Trim() };
        Production.SaveDevice(device);
        Production.Start();
        return device.Id;
    }

    // MARK: The ATEM follows

    /// <summary>
    /// Anything shown on the stream: the upstream key goes on air; Stream graphics off or nothing to
    /// show: off. A command goes only when that changes, onto the device's own queue, so a missing
    /// ATEM never holds anything up (its light goes red and it is skipped). Never switches cameras.
    /// </summary>
    private void FollowKey(StreamSetup setup, StreamPlan plan)
    {
        if (!setup.AtemFollows || setup.AtemDeviceId is not { } id || Production.Device(id) is not AtemSwitcher atem)
        {
            StreamAtemStatus = null;
            return;
        }
        EnsureStreamWatch();
        if (!atem.Status.IsOnline)
        {
            keyFollow.Reset(); // ask again once it's back
            return;
        }
        if (keyFollow.Next(plan.ShowsSomething, atem.State.UpstreamKeyOnAir(0, setup.AtemKeyer - 1)) is not { } onAir) return;
        Log.Info($"Stream: ATEM key {setup.AtemKeyer} {(onAir ? "on" : "off")} air");
        _ = atem.UpstreamKey(1, setup.AtemKeyer, onAir).ContinueWith(sent =>
        {
            if (sent.IsFaulted || !sent.Result) Log.Warn("Stream: the ATEM didn't take the key change");
        }, TaskScheduler.Default);
    }

    /// <summary>Twice a second while the ATEM link is on: its light and its key's on-air state, for the strip.</summary>
    private void EnsureStreamWatch()
    {
        if (streamWatch is not null) return;
        streamWatch = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(500) };
        streamWatch.Tick += (_, _) =>
        {
            if (Stream is not { AtemFollows: true, AtemDeviceId: { } id } setup || Production.Device(id) is not AtemSwitcher atem)
            {
                if (StreamAtemStatus is null && !StreamOnAir) return;
                StreamAtemStatus = null;
                StreamOnAir = false;
                StreamChanged?.Invoke();
                return;
            }
            var status = atem.Status;
            var onAir = status.IsOnline && atem.State.UpstreamKeyOnAir(0, setup.AtemKeyer - 1) == true;
            var wasOnline = StreamAtemStatus?.IsOnline == true;
            if (status == StreamAtemStatus && onAir == StreamOnAir) return;
            StreamAtemStatus = status;
            StreamOnAir = onAir;
            // Just connected (or back): bring the key in line with what the stream shows.
            if (status.IsOnline && !wasOnline && StreamPlanNow is { } plan) FollowKey(setup, plan);
            StreamChanged?.Invoke();
        };
        streamWatch.Start();
    }

    private void StopStreamWatch()
    {
        streamWatch?.Stop();
        streamWatch = null;
        StreamAtemStatus = null;
        StreamOnAir = false;
    }
}
