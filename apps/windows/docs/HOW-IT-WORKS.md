# How MxU Slides for Windows works

This guide walks through the app the way the data flows: from a song on disk to light on the projector. Each section names the files involved, so you can open them alongside. Every file is short enough to read in one sitting.

## The big picture

```mermaid
flowchart LR
    Schema["packages/schema/documents.json<br/>(shared with the Mac)"] -->|tools/codegen-csharp.mjs| Models["Core/Generated/Models.cs<br/>Presentation, Slide, Theme, Service…"]
    Disk[("Library folder<br/>one JSON file per document")] <--> Store["Core/Library/LibraryStore.cs"]
    Models --- Store
    Store --> VM["Windows/ViewModels<br/>MainViewModel"]
    VM -->|"click a slide"| Show["Core/Scene/ShowState.cs<br/>what is live, which builds have played"]
    Show -->|"AnimatedScene()"| Builder["Core/Scene/SlideSceneBuilder.cs<br/>slide + theme → items + animation steps"]
    Builder --> Scene["AnimatedScene<br/>layers of boxes, text, media"]
    Scene --> Eval["Core/Animation/AnimationEvaluator.cs<br/>where is each item right now?"]
    Eval --> View["Windows/Rendering/SceneView.cs<br/>draws it with WPF, every frame while it moves"]
    View --> Out["Outputs/OutputWindow<br/>projector, stage, preview"]
    Remote["Phone / tablet / Companion"] -->|"HTTP + WebSocket"| Api["LocalApi<br/>remote control"]
    Api --> VM
```

The code is split into projects:

- **`src/MxU.Slides.Core`** holds everything that isn't Windows-specific: the document models, the library on disk, turning lyrics into slides, working out what the screen should show, the animation engine, timers and stage-display text. It has no UI code, so it's easy to unit-test (`tests/MxU.Slides.Core.Tests`). It's also the part that mirrors the Mac's Swift code most closely.
- **`src/MxU.Slides.Windows`** is the WPF app: windows, buttons, drawing, video playback, and putting outputs on displays.
- **`src/MxU.Slides.LocalApi`** is the remote-control server (section 15).
- **`src/MxU.Slides.PptxImport`** and **`src/MxU.Slides.ProImport`** read PowerPoint and ProPresenter files (section 16).
- **`src/MxU.Slides.Audio`** plays music and captures the app's own sound (section 21).
- **`src/MxU.Slides.VideoIO`** sends to and receives from NDI and DeckLink, and reads cameras (sections 20 and 22).
- **`src/MxU.Slides.Broadcast`** records the program to MP4 and streams it over RTMP/RTMPS or HLS (section 25).
- **`src/MxU.Slides.Production`** talks to switchers, OBS, vMix and lights (section 46).
- **`src/MxU.Slides.Sync`** shares the library with a Mac through a folder, using Automerge (section 52). The Rust code behind its `automerge.dll` is in `native/automerge-ffi`.
- **`src/MxU.Slides.MotionTemplates`** draws Lottie animations and talks to After Effects (section 53). It also draws openers and montages and writes their videos (section 61).
- **`src/MxU.Slides.Assistant`** is the optional AI assistant: jobs sent to Claude, the scripture spotter and the speech worker (sections 57 to 60). The rest of the app works without it.

Each has its own test project under `tests/`. The Core/app split is the most important design decision. The Mac app has the same shape: its `PresenterCore` and `SlideScene` packages are the "core", and its SwiftUI/Metal code is the "app".

## 1. Documents: what a song *is*

Open `src/MxU.Slides.Core/Generated/Models.cs`. Every type there (a `Presentation`, a `Slide`, a `SlideObject`, a `Theme`, a `Service`) is generated from `packages/schema/documents.json`, the same file the Mac app generates its Swift models from. **Don't edit it by hand.** Change the schema, then run:

```powershell
node apps/windows/tools/codegen-csharp.mjs
```

Because both apps come from one schema, a song saved on Windows has the same field names and values as one saved on the Mac.

A song is a `Presentation` with these parts:

- **`Sections`**: Verse 1, Chorus, …
- **`Slides`**: each one points at its section with `SectionId`. A slide holds `Objects`, usually one text object called "Lyrics".
- **`Arrangements`** (optional): orders of section ids, for example "Verse 1, Chorus, Verse 2, Chorus".
- **`ThemeId`**: the theme it's drawn with.

## 2. The library: saving safely

`src/MxU.Slides.Core/Library/LibraryStore.cs` keeps one JSON file per document under folders such as `Presentations/` and `Services/`. Media files are copied into `Blobs/` and named by their SHA-256 hash, so the same video imported twice is stored once.

The part to study is `AtomicWrite`:

1. It writes to `song.json.tmp` and flushes it to disk.
2. It uses `File.Replace` to swap the new file in, keeping the old one as `song.json.bak`.

If the power goes in the middle, you have either the old file or the new one, never half of each. `TryRead` uses the `.bak` when a file is damaged. Deleting moves files to `Trash/`, and `BackupIfDue` snapshots everything once a day.

## 3. Lyrics → slides

`src/MxU.Slides.Core/Lyrics/` is a line-for-line port of the Mac's lyric code.

- **`LyricTextImporter`** works out what kind of text you pasted (SongSelect, ChordPro, a chord chart or plain lyrics), then pulls out the title, CCLI number and key.
- **`Reflow.Parse`** walks the lines:
  - a line that matches a section name starts a section (the regex is in `Reflow.LabelPattern`);
  - a blank line ends a stanza;
  - each stanza is cut into slides of *N* lines.
- **`Reflow.Build`** turns that into `Sections`, `Slides` and, if a section repeats ("Chorus" pasted twice), an "As Pasted" arrangement.
- **`SongEditing`** (Windows-only) is what the song editor uses. It also keeps a slide's background and notes when you re-edit the words, and parses play orders like `V1, C, V2, C x2`.

The tests in `tests/MxU.Slides.Core.Tests/Lyrics/` were ported from the Mac's tests. Reading them is the quickest way to see the rules.

## 4. Themes: how a slide gets its look

A slide's text box usually has no font or position of its own. It borrows them from a **theme slide** (a "design"). Open `SlideSceneBuilder.cs`, look at `ThemeSlide`, `PlaceholderAssignments` and `ComposedStack`, and follow these steps:

1. Pick the theme slide whose name matches `slide.ThemeSlideName` (for example "Lyrics" or "Lyrics (Lower Third)").
2. Match each text object on the slide to a text **placeholder** in the design, by name first and then in order.
3. Build the stack: the design's shapes (bands, rules), with the slide's text dropped into the placeholders' places.
4. Each text property is resolved as *slide's own style → placeholder's style → theme default*. See `StyledTextFor`.

So changing a song's theme restyles every slide at once, and a slide can still override one thing. `Library/StarterPacks.cs` builds the four starter themes with the Mac's coordinates and colours.

## 5. What's live: `ShowState`

`src/MxU.Slides.Core/Scene/ShowState.cs` is a small state machine for what is on the audience screen:

- the live **slide**, with its presentation and theme;
- live **media** on each layer: background loops, still graphics, foreground videos;
- **overlays** and a **message**.

Some rules worth spotting, all straight from the Mac:

- A background set to *until replaced* stays when the next slide comes up. Foreground media is swept off by the next slide (see `Fire`).
- Each clear (F1–F6) removes one "function" (`Clear(ShowFunction)`).
- It remembers where the live slide's **builds** are: which clicks have played and whether the exit has (section 14).
- `AnimatedScene()` produces the picture of all of it, each item carrying its animation steps and clock. `Scene()` is the same picture with everything at rest, used for thumbnails, the self-test and text checks.

## 6. The picture: `RenderScene`

`Scene/SceneModel.cs` describes a frame without saying how to draw it. A frame is a canvas (1920×1080) made of layers in order: background media, stills, videos, slide, overlays, alerts. Each layer holds `RenderItem`s, and each item is a text box, a shape or a piece of media with a frame, rotation, opacity and so on.

Because this is just data, the stage display, the slide thumbnails, the audience output and the self-test all build scenes the same way and differ only in where they're drawn.

## 7. Drawing: `SceneView` and `TextLayout`

`src/MxU.Slides.Windows/Rendering/SceneView.cs` is a WPF element that draws a `RenderScene`.

- It scales the 1920×1080 canvas to fit any window, letterboxing the rest.
- Each item becomes its own `DrawingVisual`, so WPF can apply shadows, blur, rotation and skew on the GPU.
- `Present(scene, transition)` changes the picture: audience views change layer by layer, as on the Mac (section 29), and the stage display still uses one whole-view cut, dissolve or fade. `Update(scene)` redraws in place without a transition, which is used every second for clocks and timers, and when a click plays a build.
- While anything moves, it asks the animation engine where every item is on each screen refresh (`OnFrame` → `Render`). It reuses each item's drawing and only changes its position, opacity, wipe or blur. It stops asking as soon as nothing is moving (`AnimationTimeline.IsAnimating`), so a still slide costs nothing.
- Text is laid out by `TextLayout.cs`, which copies the Mac's `TextRasterizer` rules:
  - insets, then word wrap;
  - a line-height multiple;
  - auto-shrink: a binary search down to the minimum size, exactly like the Mac;
  - line fills (the coloured bars behind lines) and letter tracking;
  - chords above lines.
- Media goes through `MediaHub.cs`. Images are decoded off the UI thread. Videos use one shared `MediaPlayer` per live item, so the projector and the operator preview show the same frame.

## 8. Outputs on real screens

`Outputs/OutputManager.cs` and `OutputWindow.cs` handle the displays.

- `Infrastructure/Displays.cs` asks Windows for every monitor, including friendly names like "EPSON PJ".
- Each output window is borderless and topmost, covers its monitor exactly, hides the cursor, and is marked *no-activate*, so pressing → still goes to the main window.
- When a display is plugged in or out, `SystemEvents.DisplaySettingsChanged` re-places the windows.
- With one screen, an output becomes an ordinary resizable window: `ShowAsPreviewWindow`.

## 9. The stage display

`src/MxU.Slides.Core/Stage/` is the confidence monitor.

- A **layout** (`ConfidenceLayoutTemplate.cs` has the Mac's six) is a set of text boxes with a `TextLink`: "current slide", "next slide", "clock", "timer", "video countdown", "stage message".
- Every second, `MainViewModel.BuildConfidenceInfo` gathers the live facts, and `LinkedText.ResolvedObjects` fills each box in.
- `TimerSnapshot` and `TimerController` do the timer maths: countdown, count up, count down to a time of day, plus the amber and red warnings.

## 10. The screen you click: MVVM

The WPF part uses **MVVM** (Model–View–ViewModel):

- **Views** (`Views/*.xaml`) are just layout. A button says `Command="{Binding NextCommand}"`.
- **ViewModels** (`ViewModels/`) hold the state and commands. `MainViewModel` is split by area into `.Live.cs`, `.Services.cs`, `.Media.cs`, `.Editing.cs`, `.Stage.cs` and `.Lyrics.cs`.
- `[ObservableProperty]` and `[RelayCommand]` come from CommunityToolkit.Mvvm. A source generator writes the property-changed and command boilerplate for you.

Trace one click from start to finish:

1. Clicking a slide tile calls `SlideTile_Click` in `MainWindow.xaml.cs`.
2. That runs `SlideClickedCommand` → `GoLive` → `Fire`.
3. `Fire` calls `ShowState.Fire` → `RenderOutputs`.
4. `RenderOutputs` calls `Show.AnimatedScene()` → `SceneView.Present` on the projector and the preview.

## 11. Overlays and masks (Phase 2)

An **overlay** is a free-standing set of objects: a name plate, a scripture lower third, a ticker or cinematic bars. It sits on its own layer above the slide, so it stays up while the slides change underneath. `Library/StarterPacks.cs` builds eleven per theme pack, with the Mac's coordinates and animation steps, and `ShowState.Fire(overlay)` / `DismissOverlay` put them up and take them down. Taking one down plays its Out animation first; it leaves the show once that finishes (`SweepFinishedExits`).

Several overlays use **masks**: text slides in from behind an invisible edge.

- A *matte* is a shape that other objects name in `MaskObjectId`.
- `SlideSceneBuilder.MaskWiring` works out which objects are mattes and which are masked.
- The renderer never draws a matte. It clips each masked item to its matte's shape (`SceneView.MatteGeometry`).

## 12. The canvas editor (Phase 2)

`Scene/EditorGeometry.cs` is a pure port of the Mac's editor maths:

- what's under the pointer, even when the object is rotated;
- the eight resize handles and their minimum size;
- snapping to the slide's edges, its centre and other objects within 8 units;
- marquee selection, and align and distribute.

Its tests are in `tests/.../Scene/EditorGeometryTests.cs`.

`Views/SlideCanvasEditor.cs` is the WPF control. It draws the slide with the real `SceneView`, and an overlay on top draws the selection, handles, guides and marquee and turns mouse gestures into frame changes.

A text box on a themed slide has no position of its own; it sits where its placeholder is. The first time you move it, it gets explicit `X/Y/Width/Height`, an *override*. **Reset to theme** clears them, just like the Mac. The inspector (`ViewModels/ObjectInspectorViewModel.cs`) follows the same rule: it shows the value you see, theme included, and writes any change onto the object itself.

## 13. Hot keys and MIDI (Phase 2)

- `Scene/HotKeyJump.cs` maps letters to sections. The Mac's defaults are A/S/D/F for Verses 1–4, C for Chorus and B for Bridge. `JumpStart` finds the next block of that section in the live arrangement, cycling through repeats.
- `Control/MidiControl.cs` maps MIDI note-on messages to commands with the same notes as the Mac and ProPresenter. For "select by index" commands, the velocity is the number: Trigger Slide with velocity 3 takes slide 3 live. It also parses raw MIDI bytes, including running status and SysEx.
- `Infrastructure/MidiInputService.cs` listens through Windows' own MIDI API (`Windows.Devices.Midi`). MIDI control is off until you switch it on in Settings.

**MIDI devices (Phase 4).** The Mac keeps a list of named MIDI devices ("Lighting desk", "Keys") in the library. Windows now does too (`MIDIDevice` documents, folder `MidiDevices`):

- Each device is on or off, In, Out or In + Out, and listens on one channel or all of them.
- On this PC each device is tied to the ports whose names match (`Core/Control/MidiDevices.cs`, a port of `MIDIDeviceResolver`), or to ports you picked (kept in `settings.json`, because port ids belong to this PC).
- MIDI control listens only to devices that are on, on their channel, once any listed device takes input. With no devices listed, it listens to every input, as before.
- A slide action's MIDI Out goes to its device's port. A device that's off, input-only or unplugged is skipped with a reason, and never sent to every port by mistake.
- Set them up in **Screens & Settings › MIDI › MIDI devices**. `GET /v1/midi/devices` lists them and `PUT …/enabled` switches one on or off.

## 14. Animations and builds (Phase 2)

Slides, theme designs and overlays can animate: text rising in, a plate wiping across, words appearing one by one. `src/MxU.Slides.Core/Animation/` is a line-for-line port of the Mac's engine.

- Each object has **steps** (`AnimationStep` in the schema): an In, Out, Emphasis or Morph, with an effect (fade, move, scale, wipe, blur, type, draw…) and a **trigger**: *With Previous*, *After Previous*, *On Click* or *On Dismiss*.
- `AnimationSequence.Groups` sorts the steps into an automatic group (plays when the slide fires), one group per click, and an exit group.
- A text box on a themed slide with no steps of its own borrows its placeholder's (`PlaceholderAnimations.Compose`). That's how every lyric slide gets the theme's animation.
- `ShowState` keeps the clock: when the slide fired, when each click happened, and when an exit or a clear was pressed. `SlideAnimationContext` hands those times to the scene.
- `AnimationEvaluator.Resolve(scene, now)` is a pure function: given the scene and a time, it says what to draw and how each piece is moved. That makes it easy to test (`tests/.../Animation/`) and to freeze at any instant. The self-test takes pictures 0.15, 0.35 and 0.6 s into a lower third.

What **Next** does depends on the slide, as on the Mac:

1. If the slide has click groups left, Next plays the next one and stays on the slide.
2. Then, if it has an exit group, Next plays that.
3. Otherwise Next moves to the next slide.

The starter lyric designs put the words' Out on a click, so the first Next plays the Out and the second moves on. **Alt+→** goes straight to the next slide, skipping any builds left (Option+→ on the Mac). The live label shows "build 1 of 1". Previous takes builds back.

What `SceneView` draws: moves, scales, rotation, fades, wipes with soft edges, blur, typewriter and word-by-word reveals, and line drawing. The 3-D tilt and swing are flattened into a squash. Burn, glitch and tint are drawn on the graphics card (section 18), and keystone by its own shader (section 37).
- Page turns (section 28) are morph steps, so they count as clicks: the stage display's "build 2 of 4" counts them.

## 15. Remote control: the Local API (Phase 2)

`src/MxU.Slides.LocalApi/` is a port of the Mac's LocalAPI package. It's a small web server built into the app (ASP.NET Core's Kestrel), off until you switch it on in **Screens & Settings › Network & API**. It speaks the same REST and WebSocket protocol as the Mac, so the same remotes and scripts work with both.

- `ApiRouteTable.cs` lists every endpoint: `GET /v1/status`, `POST /v1/show/slide`, `POST /v1/show/advance`, `POST /v1/alerts/fire` and the rest. Each one needs a **key** (`Authorization: Bearer mxu_…`) with enough scope: *View* reads, *Control* runs the show, *Edit* also changes the library.
- `ApiScope.cs` stores only salted hashes of keys, in `local-api-tokens.json`. The default key's secret is kept encrypted for your Windows account with DPAPI (`MainViewModel.ApiServer.cs`), so Settings can copy it again.
- The server knows nothing about WPF. It calls the app through one interface, `IApiBridge`, which `ViewModels/MainViewModel.Api.cs` implements. The server always calls it on the UI thread, so the bridge can touch the show directly.
- When the show, timers or library change, `PublishApi` pushes a fresh snapshot to every WebSocket client subscribed to that topic (`/v1/ws?token=…`).
- `/docs` serves a page listing every endpoint, and `/openapi.json` describes them for tools.

Try it: turn the API on, copy the default key, then in PowerShell:

```powershell
$key = "mxu_paste_your_key_here"
Invoke-RestMethod http://localhost:6980/v1/status -Headers @{ Authorization = "Bearer $key" }
Invoke-RestMethod http://localhost:6980/v1/show/advance -Method Post -Headers @{ Authorization = "Bearer $key" } -ContentType application/json -Body '{"steps":1}'
```

## 16. Importing PowerPoint and ProPresenter (Phase 2)

Both importers are ports of the Mac's and save straight into the `LibraryStore`. They run on a background thread and report progress, which the notice bar shows.

- **PowerPoint** (`src/MxU.Slides.PptxImport/`): unzips the `.pptx` safely (no `..` paths, no zip bombs), reads the slide XML with its master and layout inheritance, maps shapes, text, pictures, videos and animations, and bakes textures into PNGs. Importing the same file again replaces it in place.
- **ProPresenter 7** (`src/MxU.Slides.ProImport/`): ProPresenter stores documents as *protocol buffers*. `Proto/` holds the open `.proto` descriptions of that format (MIT licensed), and the build turns them into C# classes. The importer maps presentations with their groups, arrangements and media, playlists (each becomes a service), themes, props, messages and stage layouts. Before replacing something already in your library, it asks.
- **`.pro`** is also ChordPro's extension. `MainViewModel.IsProPresenterFile` tells them apart: ProPresenter's is binary, ChordPro's is text.
- **A whole ProPresenter library**: **Screens & Settings › Import ProPresenter library…** opens at `Documents\ProPresenter`. Run it again later to pick up changes; anything you've edited here is kept.

**Everything else a ProPresenter workspace holds (Phase 4).** A ProPresenter library import used to bring in presentations, media, themes, props, messages, stage layouts, playlists, macros and calendar events. It now also brings in:

- **Screens:** ProPresenter's screens become screens here (by name; a screen you already have is reused), with their role, colour and keystone corrections, slices and edge blends. `src/MxU.Slides.ProImport/ProWorkspacePlans.cs` does this; it is a port of the second half of the Mac's `WorkspaceImport.swift`. "Update unedited" never reconfigures a screen you already had; "Replace" does.
- **Looks** become **output presets** (each screen's layers, theme and mask), so switching a preset switches the look.
- **Timers** and **video inputs** join the timer list and the input inventory.
- **Stage layouts:** the first one ProPresenter assigns becomes the stage layout (this app has one stage layout for every confidence screen).
- **Group hot keys:** ProPresenter lets you change which key jumps to which group. The library now keeps a **group palette** (`Core/Library/GroupPalettes.cs`, one document, id `group-palette`, as on the Mac) and the hot keys come from it. `ProImport/ProGroupHotKeys.cs` applies imported letters under the import policy. The import ledger (`ImportLedger.json`) remembers each letter an import set, so "Update unedited" can tell your change from an untouched import.
- **MIDI devices** (below).

## 17. The program feed (Phase 3)

Recording, streaming, NDI and DeckLink all need the audience picture as a stream of frames, not just a window. `Outputs/ProgramFeed.cs` makes that stream, the way the Mac's OutputMirror does.

1. When something starts listening, it opens a hidden **program window** with its own `SceneView`. It's given exactly the same scenes as the projector, so transitions, animations and videos match. Videos share the projector's player (same playback key), so they stay in step.
2. `Outputs/WindowCapture.cs` reads that window's picture through the graphics card (Windows.Graphics.Capture plus Direct3D 11, via the Vortice library) and copies it into memory.
3. A pacing thread hands the newest picture to every destination 30 times a second. It repeats the last one when nothing changed, because encoders want a steady rate.

Destinations implement one small interface, `IProgramSink` in `Core/Media/ProgramFeed.cs`: `WriteVideo(VideoFrame)` and `WriteAudio(AudioBuffer)`. They must return quickly; if one falls behind, frames are skipped and counted rather than slowing your screen.

Two things learnt the hard way, both checked by the self-test:

- **WPF's own `RenderTargetBitmap` draws on the CPU.** It managed 13 frames a second at 1080p and stalled the operator screen. Capturing a real window uses the GPU and holds 30.
- **Windows doesn't draw windows that are entirely off-screen.** So the program window sits at the top-left of the main screen, behind everything, fully transparent (alpha 0) and click-through. You never see it, but Windows keeps its picture current.
- **The picture may be bigger than the screen.** A 1080p stream from a 1366 × 768 laptop, or 4K NDI from a 1080p one, needs more pixels than the screen has. Windows won't let a window be bigger than the screens, a WPF `Window` also caps its layout at the screen's size, and WPF only draws the part of a window that's on a screen anyway. So `HiddenCapture` cuts such a picture into screen-sized **pieces** (`Core/Outputs/CaptureTiles.cs` plans them: as few as possible, cut evenly). The content sits on a "stage" the size of the whole picture inside the first hidden window. Each other hidden window shows its own piece of the stage through a `VisualBrush`. Each window is captured separately, and its picture is copied into its place in the whole frame. The windows are bare `HwndSource`s (the thing inside every WPF `Window`), so nothing caps their size. One small cost: in fast motion, neighbouring pieces can be a frame apart for a moment. The software copy draws the stage itself, so in that mode only the first window is kept. On a PC without a graphics card, WPF draws every window in software, and each extra one would slow the whole app down.

**On a PC that can't capture (Phase 4).** Some PCs (virtual machines like the CI runner, some remote sessions) start Windows' capture but never get a picture from it. Two seconds without one, `HiddenCapture` switches to a **software copy**: WPF draws the program into a bitmap on the UI thread. It runs as often as it can without taking more than about a third of that thread's time, and later captures start on it straight away. WPF's software drawing skips pixel-shader effects, so pictures from the copy lack the graphics-card effects and the screen's output corrections (brightness, edge blends, masks). The projector itself still shows them; only NDI, recordings and streams from such a PC go without.

- Recordings, streams and NDI still work, at a lower frame rate.
- The copy can't draw pixel shader 3.0 effects, so GPU effects and output corrections are missing from those frames.
- `MXU_SLIDES_CAPTURE=software` forces it, to test it or on a PC whose capture misbehaves.

## 18. GPU shaders (Phase 3)

Some looks can only be drawn pixel by pixel on the graphics card: keystone correction, edge blending, and effects like pixelate or stained glass. WPF allows that through a `ShaderEffect` with an HLSL pixel shader.

- `Rendering/ShaderCompiler.cs` compiles the shader source when the app starts, with the compiler that's part of Windows (`d3dcompiler_47.dll`). The repo holds readable shader code and no compiled binaries.
- `Rendering/ItemEffect.cs` holds all of an object's picture effects in one shader: colour adjust, hue rotate, invert, posterize, pixelate, vignette, warp, scatter, stained glass and grain, plus the animation passes glitch, burn and tint. Each is a line-for-line port of the Mac's Metal shader in `RenderEngine/ShaderSource.swift`.
- `SceneView` gives each item one layer per effect, first effect innermost. Effects that move (warp, scatter, grain, stained glass) keep the frame loop running.
- `Rendering/OutputAdjustEffect.cs` is the per-screen correction pass: corner-pin keystone, brightness, contrast, gamma, black level, RGB levels, edge-blend ramps and masks. It's a port of `output_adjust_fragment`.
- Echo and ghost trails need what the item looked like a moment ago, which a WPF shader can't read; section 30 explains how they're drawn.
- On a PC without a graphics card that supports pixel shader 3.0, effects and corrections are skipped; the picture still shows.

## 19. Screens (Phase 3)

The Windows app used to have exactly two outputs, Audience and Stage. It now has the Mac's screen model, in `src/MxU.Slides.Core/Outputs/`:

- A **screen** has a name, a size (1920×1080, 4K, an odd LED-wall size…), a job (the audience program or the stage display) and a fit (show everything, or fill and trim).
- A screen has one or more **slices**: the part of its picture an output shows. One slice is the whole screen.
  - **Mirror** makes several outputs show the same thing.
  - **Grouped** splits a wide picture across side-by-side projectors.
  - **Edge blend** does the same with an overlap that ramps down so the seam disappears.
  - **LED wall** places the picture at an exact spot on a processor's input.
- Each slice is **carried** by a device id: `display:\\.\DISPLAY2`, `ndi:MxU Slides Stage`, or `decklink:<card>`.
- Each slice can be **corrected**: corner-pin keystone, rotation, brightness, contrast, gamma, black level, red/green/blue, edge-blend ramps and masks.
- `ScreenSetup` saves the whole thing in `settings.json` in the Mac's own JSON shape. On first run your old Audience and Stage display choices become two screens.
- A screen can show the live slide through a **look**: a theme it restyles the slide with (section 27).

The WPF half is in `src/MxU.Slides.Windows/Outputs/`:

- `OutputManager` opens one `OutputWindow` per display that carries slices, and one `DeviceFeed` per NDI source or DeckLink card. It sends every screen its picture: the program reshaped to its size (`Config.Program`), the stage display, or the alignment grid while you line projectors up.
- A `SliceView` shows its part of the screen's picture at full resolution: the scene is drawn larger than the slice and clipped. Then the correction shader runs on it (section 18). The maths (warp matrix, blend uniforms) comes from `Core/Outputs/OutputPass.cs`, so it's tested without a graphics card.
- `Views/ScreensWindow` is where you set it all up (**Screens & Settings › More screens, NDI, DeckLink, edge blending…**). Changes apply live and save themselves.

## 20. NDI and DeckLink (Phase 3)

`src/MxU.Slides.VideoIO/` is a port of the Mac's NDIKit and DeckLinkKit.

- **NDI:** nothing is shipped with the app. `NdiLibrary` loads the NDI runtime that NDI Tools installs, through a table of functions it checks against the DLL's exports. Without NDI Tools it reports "NDI runtime not installed" and nothing else changes.
  - A screen carried by `ndi:<name>` becomes a source other NDI programs (OBS, vMix, NDI Studio Monitor) can pick. The self-test checks it appears on the network.
- **DeckLink:** the app talks to Blackmagic's Desktop Video driver through COM. The interfaces are declared by hand in `DeckLinkInterop.cs`, with the IDs from Blackmagic's headers. Frames go out as BGRA, or are converted to 10-bit-safe 8-bit YUV (BT.709) when a mode needs it. Keying uses the picture's alpha.
- **Cards:** a DeckLink card shows up in the Screens window as an output if one is installed.

## 21. Music (Phase 3)

`src/MxU.Slides.Audio/` is a port of the Mac's AudioEngine, built on NAudio (MIT) and Windows' WASAPI.

- `AudioController` is the Audio function: playlists with crossfades, single songs, fades when stopping, next/previous/seek. The **Music** tab in the bottom bin plays them, and F5 stops them.
- Each output runs on its own sound device stream. With **no** sound device (a server, or speakers unplugged) the engine keeps time anyway, so playlists still advance and streams still get sound. It recovers when the device comes back. Which device music and video sound play on is chosen in Settings › Sound (section 38).
- `ProgramAudioTap` records *this app's* sound only, through Windows' "process loopback". That includes video sound and music, but not system sounds or other apps. It's what recordings and streams hear.
- Multitrack (stems and click tracks) is ported too: `MultitrackEngine`, and a separate tracks-player process so heavy decoding can't stall the show. The timeline editor (section 32) makes and edits them.

## 22. Live video inputs (Phase 3)

Cameras, capture cards, NDI sources and DeckLink inputs are **inputs**: named entries ("Pulpit camera") kept in `video-inputs.json` by `VideoInputInventory`.

- Set them up with **Media › Video inputs…**. Each one then appears as a tile at the start of the Media tab; clicking it puts it on the Video Input layer, under the slides.
- Their cue ids start with `input::item::`, as on the Mac. `MediaHub.LiveInputs` copies each input's newest frame into one `WriteableBitmap` per refresh, and every view showing it draws that bitmap, so all outputs stay in step.
- `LiveInputDelay` can hold an input back a few frames so lips line up with the sound.
- An input can also fill a shape on a slide: a picture-in-picture camera (section 37).

## 23. Show automation (Phase 3)

`src/MxU.Slides.Core/Automation/` is a port of the Mac's ActionRouter, scheduler, timecode readers and presentation timelines.

- **Slide actions:** a slide (or a media item) can carry actions that run when it goes live, such as firing a background, putting up a message, starting a timer, switching the output preset or sending MIDI. `ActionRouter.SlideDidFire` runs them, with their delays. Clear All (F1) cancels any still waiting.
- **Action combos:** a named list of actions. Run one from the **Combos** tab, with MIDI "Run Action Combo" (velocity = number), or with `POST /v1/action-combos/{id}/fire`. ProPresenter macros import as combos.
- **What actions can do:** the router never touches the show directly. It calls `IShowActions`, which `ViewModels/MainViewModel.Actions.cs` implements over the live show, timers, overlays, music, inputs and MIDI out. Anything this PC can't do yet is logged and skipped, so one missing piece doesn't stop a combo.
- **Scheduler:** schedule triggers run their actions on chosen days at a time, once on a date, or when a timer reaches a value. The scheduler's memory (`scheduler.json`) remembers what has fired, so a restart never fires anything twice. It looks again when the clock changes or the PC wakes. ProPresenter calendar events import as triggers.
- **Timecode and timelines:** see the next section.

## 24. Song timelines and timecode (Phase 3)

A **timeline** belongs to a song (one per arrangement). It is a list of cues at times in seconds: "slide 3 at 0:42", "this background at 1:10", "the music from 0:00", "run these actions at 2:05". `TimelinePlayer` (in `Core/Automation/Timelines/`, ported from the Mac's PresentationTimelineController) plays one song's timeline on its own clock, 30 ticks a second. Each tick it asks `PresentationTimelines.Crossing` what the playhead passed since the last tick and does it.

- **In the app:** the bar under the slides (**Timeline** in the song's header, or it shows by itself when the song has a timeline). ▶ plays, ⏮ goes back to the start, the slider moves the playhead.
- **Recording a take:** press **Record**, then click each slide when it should change while the song plays. `Fire` in `MainViewModel.Live.cs` calls `NoteSlideLanded`, and the player turns each click into a cue at the playhead. Press **Finish** to save it. **⋯ › Undo the last take** puts the timeline back as it was.
- **Music:** **⋯ › Play this music with the timeline** puts a song from the Music tab on the timeline's music lane, so pressing ▶ starts the music and the slides together. The music plays through the same `AudioController` as the Music tab (`TimelineMusic` in the Audio project is the adapter).
- **Where a slide cue points:** not at "slide 7" but at "the 2nd time the chorus plays, its first slide" (`TimelineSlideAnchor`). So changing the arrangement doesn't move cues onto the wrong words.
- **The app's half** is `ViewModels/MainViewModel.Timeline.cs`. It implements `ITimelineHost` (find a presentation, fire a slide, run actions, what's live) and draws the bar. A presentation opened from the library rather than a service gets an item id of `presentation:<id>`, so it can still have a timeline.
- **Stems (multitrack):** a timeline can carry stems (click, guide, pads). They play on a separate `MultitrackEngine`, made only the first time a song has stems (`LazyTracksPlayer`). The timeline editor (section 32) adds them on Windows too.

**Timecode in.** A playback rig (Ableton, QLab, a video playback machine) can send timecode, and the app follows it: each song whose timeline has **⋯ › Follow timecode** on, and a start time (**⋯ › Timecode start**, e.g. `01:00:00:00`), plays when the timecode reaches it.

- Choose the input in **Screens & Settings › Timecode in**: **LTC** from one channel of a sound input, or **MTC** from a MIDI input. The readout there shows the timecode and Locked / Stopped / No timecode.
- `TimecodeFollower` (Core) reads the input 30 times a second and drives the `TimelinePlayer`. The app supplies the readers (`ITimecodeInputs` in `MainViewModel.Timeline.cs`):
  - LTC: `AudioInputHub` captures the device; one channel goes to `LtcReader`, which decodes the audio waveform into frames.
  - MTC: `MidiInputService` hands every MIDI message's bytes to `MtcReader`, stamped with the time it arrived.
- The stage display can show the timecode (a Timecode text link), and `GET /v1/timecode` reports it to remotes.
- These settings belong to this PC (they name its devices), so they're kept in `settings.json`, not in the library.

## 25. Recording and streaming (Phase 3)

`src/MxU.Slides.Broadcast/` is a port of the Mac's StreamEngine and recorder. It has no WPF in it; the app gives it pictures and sound.

- **Pictures** come from the program feed (section 17): each recording or stream is one more `IProgramSink`. `FramePacer` thins the feed to the preset's frame rate, and each sink scales the picture to its own size.
- **Sound:** each recording or stream opens the sound its preset asks for (section 35). The default is `ProgramAudioTap` (section 21): the videos and music this app plays, and nothing else on the PC.
- **Encoding** uses Windows' own Media Foundation encoders (H.264 video, AAC sound), through hand-written COM declarations in `Media/MediaFoundationInterop.cs`. A hardware encoder (Intel Quick Sync, NVIDIA, AMD) is tried first; if it fails the rest of the run uses the software one.
- **Recordings** are MP4 files, filed into the media library when they finish (section 35), with an optional copy in a folder such as Videos\MxU Slides. The file is written as `name.partial.mp4` in fragments, so a crash or power cut still leaves a file that plays. It's renamed when the recording stops, and leftovers are renamed at the next launch (`RecoverInterrupted`).
- **Streams** go out over RTMP or RTMPS (YouTube, Facebook, Restream, any RTMP server: `Rtmp/RtmpPublisher.cs`, written from scratch) or HLS. A dropped connection reconnects with back-off; the status line says "Reconnecting (try 2)". When the network can't keep up, video is dropped until the next keyframe rather than letting a delay build up.
- **Stream keys are secrets.** `StreamKeyVault` keeps them encrypted for your Windows user (DPAPI) in `%LOCALAPPDATA%\MxU Slides\StreamKeys`. They are never written into the library, so a backup or a shared library never leaks them.
- **In the app:** **Stream & Record** in the toolbar opens `Views/BroadcastWindow.cs`. A **preset** says what to do: record only, or stream to the ticked destinations (and maybe record too), at what size, frame rate and bitrate. While anything runs, the toolbar button shows "REC 12:03" or "LIVE 4:10 · REC 4:10". It turns orange if a stream is struggling and red if one failed.
- **Automation:** the slide/combo actions "Start capture" and "Stop capture" start and stop presets (`StartBroadcast` in `MainViewModel.Broadcast.cs`).
- **Quitting** while recording asks first, then waits for the files to finish before closing.

Not on Windows (yet): SRT, HDR/HEVC streaming, ProRes recording, and signing in to YouTube or Facebook. Streams use a server URL and key.

## 26. Keeping it running

- `App.xaml.cs` catches unexpected errors, logs them (`Infrastructure/Log.cs`) and keeps going.
- **Show timing never waits for spare threads.** .NET has a shared "thread pool" that runs small background jobs and timer callbacks. If something ties it up (a big import, a slow disk, a busy PC), jobs on it run late. So anything a service depends on has its own threads, in `src/MxU.Slides.Core/Threading/`:
  - `ShowTimeProvider.Shared` is the show clock: one dedicated thread that fires the timers for timelines, delayed slide actions, the scheduler, timecode and the audio feeds.
  - A `WorkQueue` runs jobs in order on its own thread. The music engine has four (`MxU.Slides.Audio/AudioThreads.cs`): events (a song ended, so the playlist moves on), chores, stem preloading, and Windows' audio-device calls.
  - `BusyThreadPoolTests` and `BusyPoolThreadingTests` tie up every pool thread on purpose and check a song still ends on time, the next song still loads and the clock still ticks.
- A `running.marker` file shows when the last session crashed.
- `Infrastructure/SelfTest.cs` drives the real app through a service and checks what's on screen. It covers lyrics, builds, overlays, video, the Local API (over real HTTP and a WebSocket), both importers, the program feed, screens, NDI, music, live inputs, actions, timelines, recording, recording the stage screen, recording the Music tab's sound, 60 fps, recordings filed into the Media tab, replaying the newest recording, looks, page turns, transitions, trails, and the combo, scheduler, timeline, overlay and mask editors. Run `scripts/self-test.ps1` after any change. Checks that need hardware this PC doesn't have (a graphics card, NDI Tools, a sound device) report SKIP, not FAIL.
- **When a run never finishes.** The self-test writes its report so far to `report.partial.txt` every two seconds. A watchdog thread (`SelfTest.Trail.cs`) notices if the UI thread stops answering for 20 seconds. It then logs the last check reached and every thread's call stack, so the code that's stuck can be read straight off the report. Reading another thread's stack isn't something .NET can do by itself; `Infrastructure/ThreadStacks.cs` uses Microsoft's ClrMD library to read them from a snapshot of the app.
- **Pretending to be a different PC.** Two environment variables make this PC behave like the GitHub test machine, to reproduce its problems here:
  - `MXU_SLIDES_CAPTURE=software` makes recording and streaming use the slower software copy (no graphics-card capture);
  - `MXU_SLIDES_AUDIO=none` makes the app see no sound devices at all.
- **How the self-test copes with a slow PC.** The GitHub machine is several times slower than a laptop. A check that sleeps a fixed time and then looks ("wait 300 ms, then the video should be paused") passes on a fast PC and fails there, because the app simply hasn't got round to it yet. So the checks **wait for what they're looking for** instead. `Until(...)` (`SelfTest.Sound.cs`) and `WhenShown(...)` (`SelfTest.Show.cs`) look again every 50 ms until the condition is true, and give up only after a generous limit, usually 10 to 15 seconds. On a fast PC they return straight away, so the run is no slower. Four more habits:
  - **A clock is compared with the time that really passed.** "Item Remaining shows about 2:00" became "Item Remaining shows 2:00 less the seconds since the row was fired", measured with the computer's clock. On the GitHub machine 7 seconds passed between firing and looking, so the right answer there is 1:53.
  - **A picture is taken from a frame drawn after the change.** Each captured frame carries the time it was drawn. "Wait 250 ms, then take the newest frame" could hand back a frame from before the change on a busy PC, which captures late. So `FrameAfter` (`SelfTest.Slow.cs`) waits for a frame drawn at least 250 ms after it.
  - **Something that must happen at a moment is done at that moment.** To test holding a 1.2-second slide timer, the test used to wait 300 ms and then press hold. On a slow PC the timer could run out first. Now the test listens for the chip changing (`AutoAdvance.Changed`) and holds the timer the instant it starts.
  - **Windows' own media calls get a time limit** (`SelfTest.Slow.cs`). On the GitHub machine, Windows' video encoder (`MediaComposition.RenderToFileAsync`) can start making the test video and never finish. After 90 seconds the test stops waiting, writes a NOTE and reports the video checks as SKIP, like the other checks that need hardware.

  To try it here, set the two variables above and keep the computer busy while the self-test runs.
- **The unit tests run a few projects at a time** (`--max-parallel-test-modules`: 3 on a laptop, 2 on GitHub's four-core machine). `dotnet test` normally runs every test project at once. The ones that measure real time, a 20 ms timer or a recording at 30 pictures a second, then compete with Phase 6's heavy ones, which draw motion-background frames on every core, and fail at random. A few at a time is steadier, and faster too. The same lesson goes for the self-test: six at once on one laptop failed checks that pass on their own. So `scripts/unit-tests.ps1` and `self-test.ps1` share a lock (`scripts/test-lock.ps1`, a named mutex that every copy of the scripts on the PC opens by the same name). A second run waits until the first has finished, even from another folder or worktree.
- **Checking one area quickly.** `self-test.ps1 -Only Scripture,Looks` runs the basics (a song live, Next, the stage, editing), which every later section builds on, and then just the sections named. The names are the `Section("…", …)` lines in `SelfTest.cs`. It takes a few minutes instead of ten, so it can be run after every change to that area. The full run is still what counts before a merge.

## 27. Looks: one slide, a different design on each screen (Phase 4)

A church often wants the projector to show the lyric full screen while the livestream shows the same words as a lower third over the camera. ProPresenter calls this *Looks*. Here a screen's look is a theme it shows the live slide through, while every other screen shows the slide as designed.

- **Setting one:** **Screens & Settings › More screens…**, pick the screen, then **Look**. Choose a theme, and in the second box which of its designs to use: all of them, one folder (*Only its "Lower Thirds" designs*), or one design (*Just "Lyrics (Lower Third)"*). The choice is saved with the screen in `settings.json` (`slideThemeId`, `slideThemeFolder`, `slideThemeSlideId`: the same names the Mac uses for this in output presets).
- **Output presets can switch looks too**, as on the Mac. A preset's *slide theme* for a screen beats the screen's own look while the preset is active. Switching presets (a slide action, a combo, the Local API) changes looks live. The active preset is now applied at launch, as on the Mac.
- **How a look restyles a slide:** `Scene/ShowState.cs` → `AddSlide`. The slide's text loses its own font, size and position and takes the look's placeholder instead, keeping only the emphasis the look allows (bold words stay bold, a bigger word stays bigger in proportion: `PlaceholderAnimations.OverrideObjects`). A slide can also choose which design it uses in a given theme (`OverrideDesigns`).
- **One scene per look:** `RenderOutputs` in `ViewModels/MainViewModel.Live.cs` builds the audience scene once as designed and once per look some screen shows (`Show.AnimatedScene(slideThemeOverride: look)`). `OutputManager.SceneFor` gives each screen the one for its look. The program feed (recording, streaming) and the operator preview show the slide as designed.
- **Builds count across looks:** every look shares the slide's clock. If only the stream's lower third has a click-off Out, the first Next plays it on the stream and the second moves on, everywhere. `ShowState.SlideClickCount` takes the most clicks any look needs.
- **Holding a look:** going from verse 1 to verse 2 on the same lower-third design, the stream doesn't rebuild the plate; it keeps it up and fades the new words in (`HoldsLook`, `HoldFade`).
- **Hand-offs:** when the next slide makes a look go away (its preset drops it, the slide needs another design, or the slide is blank), that look plays its Outs first, then the slide lands everywhere (`ShowState.Handoff`, `MainViewModel.Fire`). The wait is timed on the show clock, and pressing anything else meanwhile cuts straight through.

## 28. Long lyrics turn pages (Phase 4)

A lower third has room for two lines. Put a long verse on it and the text would shrink to nothing, so designs mark their text box *page on click*: text that doesn't fit becomes pages, and Next turns to the next page before the slide moves on.

- `Rendering/TextLayout.cs` → `Pages` measures it, the way the Mac's `TextRasterizer.pages` does: shrink as far as the minimum size allows, then cut into runs of whole lines that fit. Text on a path, a ticker and a block scroll never page.
- `Core/Animation/Paging.cs` turns the pages into click steps: the text box shows page 1 and each further page is a *morph* step that swaps in the next page's text, placed after the build-in and before the design's Out.
- `ShowState.Pager` is set to `TextLayout.Pager` the first time the outputs are drawn. Without it nothing pages, which is how the unit tests can count clicks without fonts.
- Pages turn the way slides change (Settings › Transitions › Slides): a cut, or a fade of the same length (`ShowState.PageTurn`).
- The stage display's "build 2 of 4" counts page turns, because they are clicks.

## 29. Each layer changes its own way (Phase 4)

Until now every change on the outputs used one app-wide cut or dissolve. Now each layer changes on its own, decided exactly as the Mac decides it (`Core/Animation/LiveTransitions.cs`):

- A slide comes in with **its own transition**, else **its presentation's**, else the **room default** (Settings › Transitions › Slides).
- A background a slide brings uses the **media item's own transition**, else the presentation's. Media fired on its own uses its own transition, and so does media cleared off. Otherwise media follows **Settings › Transitions › Media** (a 0.7 s dissolve unless you change it), and slides follow **Slides**: the Mac's two room defaults.
- Overlays, alerts and live cameras cut: overlays play their own In and Out animations.
- Only layers whose items actually change transition. A clock ticking, a build playing or a page turning never fades.

The transitions are Cut, Dissolve, Fade Black/White/Colour, Blur Dissolve and Film Burn (the Mac has no push or wipe). `Core/Animation/SceneTransitionEngine.cs` composites them: leaving items get `::leaving` ids and fade, blur or burn out while arriving ones come in, and a fade puts a coloured plate over the layer. `SceneView.PresentLayered` runs one engine per view and draws its result every frame until the transition lands. A video fading out keeps its player (`PlaybackId`), and players nothing draws any more are let go every frame (`ReleaseUnusedPlayers`).

## 30. Echo and ghost trails (Phase 4)

These two effects need what the item looked like a moment ago, which a WPF shader can't read. So:

1. Each frame, `Rendering/TrailStore.cs` takes a small picture of the item (at most 384 pixels across) with `RenderTargetBitmap`.
2. `Core/Animation/EffectTrail.cs` keeps the history and works out the *trail*: Echo fades the old picture (to a tenth after the effect's fade time), Ghost Trails also pushes it about with slow noise. It's plain arithmetic on pixels, so it has unit tests.
3. `Rendering/TrailEffect.cs`, a small shader, combines the live picture with the trail: the brighter of the two for Echo, a mix for Ghost Trails.
4. Without pixel shader 3.0 the trail is drawn under the item instead. It never stops the frame: a failure shows the item without its trail.

The projector, its preview and the program feed share one trail, so the work is done once a frame. As on the Mac, the trail follows the item: moving an item doesn't smear it, but anything changing inside it (a video, a colour, words swapping) leaves a trail. Trails only run on live views; thumbnails and the editor show the item as it is.

**Self-test.** `Infrastructure/SelfTest.Render.cs` checks all four: two stand-in network screens show the same slide through a lower-third and a side-third look; a long lyric shows page 1 on the lower third and Next turns to page 2; a verse with its own Fade White passes through white on the program feed; and Echo and Ghost Trails show in the program feed's pictures (`20-*` to `23-*`).

## 31. Editing show automation (Phase 4)

Section 23 explains how actions, combos and schedule triggers *run*. Phase 4 adds the windows that *make and change* them. There are three, and they share one piece:

- **The action list** (`Views/ActionListEditor.cs`) edits a list of steps. Each step is a card: its kind at the top ("FIRE MEDIA"), its settings, and a Delay box. ↑ ↓ move it, ✕ removes it, **+ Add action** opens the Add Action menu (Clear ›, Alert ›, Timer › Start › Sermon …). The same control sits in all three windows, because a combo, a slide, a media item and a trigger all hold the same kind of list.
- **Action Combos** (`Views/ActionCombosWindow.cs`): every combo on the left, in folders and in your order; the selected combo on the right with its name, colour, icon, "Run when MxU Slides starts" and its steps. Ctrl+click or Shift+click picks several to colour, move or delete at once.
- **Slide Actions** (`Views/SlideActionsWindow.cs`): the steps a slide runs each time it goes live, or a media item runs each time it's fired.
- **Scheduler** (`Views/SchedulerWindow.cs`): every trigger, in folders, with when it fires next ("Sun 09:00"), an On/Paused chip, and the selected trigger's conditions and steps. Right-click a trigger to skip its next fire, pause it until a moment, or give it an end date. **History…** shows every run on this PC and one-time triggers that have finished.

**Where the rules live.** The windows only draw things. What each kind of step lets you set, its defaults and its limits (MIDI channel 1–16, a delay of 0–3600 seconds in tenths), what the Add Action menu holds, how a trigger's summary reads, what the On/Paused chip does: all of that is in Core, ported from the Mac, with unit tests:

- `Core/Automation/Actions/ActionEditing.cs`: each step kind's settings (`Fields`), what its pickers list (`Entries`), the Add Action menu (`AddMenu`) and reading a typed delay. The window turns each setting into a control: a picker becomes a drop-down (or, for media, songs and music, a search window: `Views/LibraryPickerWindow.cs`), a number becomes a box with − and +.
- `Core/Automation/Scheduling/ScheduleEditing.cs` and `ScheduleConditionFormat.cs`: new conditions (Sundays at 9:00; an hour from now; the first timer at 0:00), the summaries, what a row shows on its right, the chip, and reading typed dates and times ("25/10/2026", "tomorrow", "9:30 pm").
- `Core/Automation/AutomationLibrary.cs`: making, changing, duplicating and deleting combos and triggers, keeping their **boards** (the folders and order) in step. It always changes a *copy* of a document and saves the copy, so nobody else holding the old one (the scheduler, for instance) sees a half-made change. On the Mac documents are Swift values, which gives the same safety for free.
- `Core/Automation/BoardSteps.cs` (Windows-only): Move up / Move down and the Folder picker. The Mac reorders by dragging.

**Saving.** Every change saves straight away, as on the Mac: there is no Save button, only Done. Text boxes (names, delays, times) save when you press Enter or click elsewhere, not on every key, so a half-typed name never fires anything. Esc puts the old text back.

**Keeping up.** Each window listens to `LibraryStore.Changed`. Its own saves just redraw the list; a change from somewhere else (an import, the Local API) redraws everything. The Scheduler window also listens to `Scheduler.Changed`, which fires after each sweep, so the "next" times move on by themselves. Saving a trigger makes the scheduler sweep again (`MainViewModel.Scheduler.cs`), which is how a new trigger's next time appears a moment after you make it.

**Try it.** Make a combo with two steps, an alert and then an overlay with a 2-second delay, and press Run: the message comes up at once, the overlay two seconds later. Then open `ActionCombos/` in your *test* library and find the combo's JSON: the delay is stored as `"delaySeconds": 2`, and a zero delay isn't stored at all.

The self-test (`Infrastructure/SelfTest.Editors.cs`) drives all three windows: it makes a two-step combo and runs it, gives a slide a background and a timer and fires it, and makes a trigger and checks its next time is listed. Pictures: `30-editor-combos-window`, `30b`/`30c` (the Add Action menu and a submenu), `31-editor-slide-actions-window`, `32-editor-scheduler-window`.

Open them from the **Combos** tab (**Edit combos…**, **Scheduler…**), a slide's right-click menu (**Actions: N**), and **Actions…** on a media tile or a service item.

## 32. Editing a timeline (Phase 4)

Section 24 is how a timeline *plays*. This is how you *edit* one: the Mac's timeline card,
as a window. Open a song, then **Timeline › ⋯ › Edit timeline…**. The window follows the
song open in the main window, so you can leave it open and pick another song.

### What you see

- **Lanes**, one row each: Slides, Background Media, Music always; Alerts, Overlays, Foreground
  Videos, Still Graphics, Video Input and Actions once they hold a cue (or **+ Add a layer**).
- **Track rows** for the song's stems (click, guide, keys…), folded into one bar
  ("12 stems") or one row per track (click **▸ Tracks**).
- A **ruler** along the top (click or drag it to move the playhead) and the song's
  **sections** as a coloured line under it.
- A **slide cue** is a pin with the slide's first words; a **block** (an overlay, a video,
  a music clip, a stem) spans its length. Music clips and stems show their **waveform**.
- The song's **transition** to the next service item (**Song › Transition to the Next
  Item**) is drawn as curves on the music: drag the blue dot to change how long it takes.

### What you can do

| Do this | And |
|---|---|
| **+** beside a lane | adds at the playhead: a slide, a background or video, an overlay, an alert, a video input, a music clip, an action |
| Drag a cue | moves it, on the 30 fps grid, snapping to other cues' edges and the playhead (hold **Alt** to drag freely) |
| Drag a block's right edge | changes how long it runs |
| Drag a block's left edge | trims its start (a music clip keeps its audio where it was: it reads further into the file) |
| Ctrl-click or Shift-click | picks several; drag one and they move together |
| Drag across empty lane | picks a stretch of time: **Copy** it, or **Ripple Delete** it (everything after moves up) |
| **←** **→** (Shift: a second) | nudges a frame; or type a time in the box |
| **Delete**, **Ctrl+B**, **Ctrl+C**, **Ctrl+V** | remove, split at the playhead, copy, paste at the playhead |
| **Ctrl+Z**, **Ctrl+Y** | undo and redo every edit |
| Right-click a music clip | fades (five curve shapes), crossfades where clips overlap or butt together, edge fades |
| Drag a fade's square handle / round handle | its length / how its curve bends |
| **Ctrl+wheel**, wheel, Shift+wheel | zoom, scroll along, scroll up and down |
| Space, Home | play/pause, go to the start |

### Stems (multitrack)

**+ beside Tracks › Import Audio Files…** (or **a Song's Folder…**, or drop files on the
track rows) copies the files into the library and puts each one on the track its name
matches: "EG 2.wav" goes on *Electric Guitar 2*, "Click.wav" on *Click*. Tracks are made
for names nothing matches; with tracks already set up, a dialog asks first. The files of
one download become a **track set**, so dropping the same folder again reuses them and the
stems remember their tracks. A MultiTracks.com download's `MultiTrack.als` becomes the
song's **section map** (**Song › Section Map…**): where each section is in the recording, so
every arrangement lays its audio out in its order.

**Song › Track Outputs and Interface…** says where this computer plays them: the audio
interface, how many of its outputs go to the sound board (each family, click, guide, drums,
keys…, then gets its own) and each track's **M**ute and **S**olo. Click and guide never go
to the house. This is per computer, kept in `tracks-setup.json` next to `settings.json`.

### How it's built

- **The rules are Core's**, pure functions you can test without a window:
  - `Automation/Timelines/TimelineEditing.cs`: which lanes show, what moves together, what a
    drag, nudge, delete, split, copy or paste does, fades and crossfades, snapping, new cues.
    Every edit returns a *new* list of cues, so the old one can be kept for undo.
  - `TimelineEditorLayout.cs`: the rows and cards in points, and **hit-testing** (which card
    and which edge is under the pointer). `TimelineCardDrag` is one press: it becomes a drag
    after three points, the edge grabbed picks move/stretch/trim, and the distance snaps.
  - `TimelineEditHistory.cs`: undo and redo. Before each edit the song's timelines and
    section map are copied; Undo puts the copy back. One history per song.
- **The Audio project** adds what needs it: cue labels (`Timeline/TimelineLabels.cs`), fade
  handles (`ClipFadeGeometry.cs`), the tracks' mixer (`TrackRouting.cs`), importing stems
  (`StemImport.cs`) and waveforms (`TimelineWaveformStore.cs`).
- **The window** is `Views/TimelineEditorWindow.cs` (+ `.Menus.cs`, `TimelineEditorDialogs.cs`).
  `Views/TimelineLanesView.cs` draws the lanes straight onto a `DrawingContext`, only the part
  in view, and turns the mouse into `PointerPressed/Moved/Released` on the view model; the
  playhead is a separate layer (`TimelinePlayheadLayer`) so it can move 30 times a second
  without redrawing everything under it.
- **The view model** `ViewModels/TimelineEditorViewModel.cs` (+ `.Input.cs`, `.Tracks.cs`)
  applies the rules to the library. Every edit goes through `EditTimeline`: copy for undo,
  change a copy of the timeline, save it through the `TimelinePlayer`. Edits wait while a take
  is recording (the take is writing the timeline as it plays).
- **Waveforms never block the screen.** The editor asks for a clip's waveform while drawing;
  the first time it gets nothing and the store works it out on its own thread, then the
  lanes draw again. Each file's peaks are kept on disk (`Waveforms` in the local folder).

Two things learnt while building it:

- **Starting music used to hold the slides up.** A new music engine opens the sound device on
  the thread that plays it: for a timeline that's the UI thread, and it took up to 0.8 s, so
  the slide cue just after the music fired late. Now the main mix's engine is opened in the
  background (`AudioController.Warm`) as soon as a song with music on its timeline is opened
  or played. The self-test checks the slides still fire on time with music.
- **Stems were silent on Windows** until now: the stems player had no mixer settings, so every
  track went nowhere. `TrackRouting` builds the mixer from the track list, and the tracks
  player gets it before each song.

The self-test (`Infrastructure/SelfTest.Timeline.cs`) opens the editor on the sample song,
adds a music clip and two slide cues, drags one, trims the clip, undoes and redoes, adds a
fade, plays and checks the slides fire at their new times, imports two stems, sets and drags
a transition, makes a section map and pictures every dialog (`20-…` to `31-…`).

### Things to try

1. **Drag a slide cue onto another.** It steps a frame at a time until it's clear: slide cues
   can't share a frame (`SteppingSlideCuesApart`). Then Ctrl+Z.
2. **Trim a music clip and watch its waveform.** The audio stays where it was; only where it
   starts changes (`TimelineClips.TrimmedStart`). Open the song's JSON in your *test* library:
   the cue gained an `inPoint`.
3. **Make two stems from any audio file.** Copy one file as `Click.wav` and `Keys.wav`, drop
   both on the track rows. `TimelineTracks.Plan` decides where each goes; read its tests.

## 33. Designing overlays (Phase 4)

Section 11 explains what an overlay is: a lower third, a scripture plate, a ticker, sitting on its own layer above the slides. Until now you could only put the starter ones up and type into their fields. The **overlay editor** lets you make your own and change any of them.

Open it with **Edit…** in the Overlays bin. It has three parts:

- **Left: the overlays, by pack.** A *pack* is just the first part of an overlay's folder: "Clean Geometric" in "Clean Geometric/Lower Thirds" (the rest, "Lower Thirds", is its *category*). So a pack exists while something is filed in it, and renaming a pack re-files every overlay in it. You can make, duplicate, rename and delete overlays and packs here.
- **Middle: the canvas.** It is the slide editor's canvas (`Views/SlideCanvasEditor.cs`, section 12), so moving, resizing, snapping, the arrow keys, Delete and Ctrl+D all work the same way. Below it, ▶ plays the overlay going up, a short hold, then coming down; the slider lets you stop it at any moment. **Go live** puts it on the program for real.
- **Right: three tabs.**
  - *Object*: the slide editor's inspector (font, colour, size, position), plus the label, what a text box shows (typed text, or the clock, the current slide…), and its **mask**.
  - *Animation*: add an effect to the selected objects, and see every step in the order it plays.
  - *Overlay*: its name, pack, category and layer, and its **fields**: the text boxes the operator types into in the bin.

**How editing works.** The editor changes the overlay itself: the library's own copy, the same one the bin and the program use. The Mac edits an overlay in its slide editor as a "one-slide composition"; Windows does the same trick. `OverlayEditorViewModel` makes a stand-in `Slide` (the *mirror*) whose object list *is* the overlay's object list, and gives that to the canvas. When the canvas moves an object, it is moving the overlay's object.

The canvas doesn't draw the mirror the way it draws a slide. `SlideCanvasEditor.SceneBuilder` lets the overlay editor supply the picture: `OverlayPreview.Still` (in `Core/Animation/OverlayPreview.cs`) draws the overlay exactly as the overlay layer does. It also adds pale blue "ghosts" of the *mattes*, because a matte is never drawn on an output and would otherwise be invisible while you design.

After every change, `MainViewModel.OverlayChanged` does three things:

1. It redraws the overlay's thumbnail in the bin.
2. If the overlay is up, it calls `ShowState.OverlayEdited`, which swaps the edited overlay in without replaying its entrance. A typo fixed while a lower third is up is fixed on the screen straight away.
3. It saves the file 600 ms after the changes stop, as the slide editor does.

**Masks inside an overlay.** An object can be *masked* by another (section 11): "Mask with" names the matte, and "Keep" chooses inside or cut out. `Core/Scene/ObjectMasks.cs` holds the rules from the Mac's inspector. For example, it won't offer a matte whose own mask leads back to this object, because that would be a loop.

**Animations.** Each object carries its own steps, and the overlay's `AnimationOrder` says what order they play in (section 14). `Core/Animation/AnimationEditing.cs` is the non-UI half of the Mac's animation editor: add a step, swap its effect, re-time, reorder or remove it, and the words for each ("Name · Slides in from bottom", "After · 0.5s").

The list shows the steps grouped by when they run (`AnimationSequence.Groups`):

- **When it goes up**: everything that plays as soon as it is fired.
- **When it's taken down**: the exit, which plays when you take it down or press F4.

An overlay never gets a click. So an In step left waiting for a click would never play, and the editor flags it. That is also why the editor's **Bring in** effects go into "when it goes up" (the Mac starts them on a click).

**The preview** is built the same way as the program. `OverlayPreview.PlayThrough` makes the overlay's items with `AnimationSequence.PreviewContext` as their clock, just as `ShowState` makes a live overlay's items with the time it was fired. So what you preview is what the audience will see. Dragging the slider freezes that clock at one moment.

**Starter overlays** are the ones the app ships (their ids start with `pack.`). The app puts them back when they're missing and refreshes them when its starter packs change (`LibrarySeeder.RefreshStarterPacks`). So the editor says so, and offers **Make my copy**.

## 34. Output masks (Phase 4)

An **output mask** blacks out part of a screen: the pillar in front of the projection, the stage wings, or everything except a window in an LED wall. Section 19's screens already applied masks imported from ProPresenter. The **mask editor** (`Views/MaskEditorWindow.cs`) is where you draw your own. The Screens window opens it for a screen (**Masks…** under Corrections).

- A mask is a shape stored as SVG path data in the screen's *unit square*: 0 to 1 across and down, whatever the screen's size. So "M 0.25 0 L 0.75 0 L 0.75 1 L 0.25 1 Z" is the middle half.
- **Draw a mask**: click to place points. Drag while placing one to pull out a curve. Click the first point again, double-click, or press Enter to close the shape; Esc gives up.
- **Edit points**: drag a square point to move it, or a round handle to bend the curve. Right-click a point to remove it.
- **+ Rectangle** drops in a rectangle to drag into place.
- Each mask can **black out what's inside** or **show only what's inside**. **Feather** softens its edge. **Always on** means it's part of the room; turn it off and an output preset switches it on when needed. On a screen with several outputs (edge blend, mirrors), **On** picks which output it darkens.

The pen's rules are in Core, so they are tested without a window. `Core/Outputs/OutputMaskEditing.cs` holds `OutputMaskPen` (what each click, drag and key does) and `OutputMaskLibrary` (adding, changing and removing masks). `Core/Scene/PathAnchors.cs` holds `PathAnchorCodec`, which reads and writes the path data as a list of points with Bézier handles.

Every change goes to `OutputConfiguration.SetMasks`, which saves the setup. The mask raster is rebuilt and the outputs' correction shader multiplies the picture by it (section 18), so the real screens change as you edit.

The editor draws over the screen's live picture (`OutputManager.Picture`), or over the alignment grid. It darkens the parts the mask will black out, using the same coverage raster the outputs use.

### Things to try

- **Make a lower third from nothing.** Open Overlays › Edit…, press + New, add a Box and a Text. Select the box, pick *Slide* under Bring in; select the text, pick *Fade*, then set its Plays to *After previous*. Press ▶. Then Go live, and type a new name in the bin while it's up.
- **Hide a pillar.** In Screens, open a screen's masks, press + Rectangle, and drag its corners over where the pillar is. Turn up Feather so the edge isn't harsh.
- **Read the pen.** Open `OutputMaskPen.Press` and follow what a click does while drawing, then while editing. The tests in `OutputMaskEditingTests.cs` do exactly what a user does with the mouse.

## 35. What a preset records and streams (Phase 4)

A preset now says three things: what the **picture** is, what the **sound** is, and where **recordings** are filed. You set them in **Stream & Record**.

**The picture**

- **The audience program** (the default): what the audience sees, from the program feed (section 17).
- **One screen**: the stage display, a lower-thirds-only screen, an LED wall. `Outputs/ScreenFeeds.cs` makes a hidden copy of that screen, exactly like the program feed does for the audience: a `SceneView` in a hidden window, captured by `HiddenCapture`.
  - It shows exactly what that screen's outputs show (`OutputManager.Picture`): the program reshaped to the screen's size with its layer routing and its look, the stage display, or the alignment grid while you line projectors up.
  - It gets every new scene at the same moment the real outputs do. `RenderOutputs` and `RenderStage` hand their scenes to `ScreenFeeds.Show` right after they send them to the outputs, so transitions, builds and videos match the real screen.
  - A screen feed only exists while something records or streams that screen. Two destinations wanting the same screen at the same size share one.
- **60 frames a second**: the program feed runs at 30. A 60 fps preset gets the program from a screen feed running at 60 instead.
- **A media file ("replay")**: a stream preset can play out a video from the library, or **the newest recording** in a folder. Use this to stream a pre-recorded service. `Broadcast/Media/MediaFileSource.cs` decodes the file with Windows' own decoders (the Media Foundation source reader), and two threads hand its pictures and sound to the stream in real time. The stream ends by itself when the video does, and the toolbar counts down ("REPLAY 41:10"). A replay isn't recorded again.
  - `Broadcast/Library/StreamSources.cs` works out which file a preset means, and why it can't play if it can't: "no finished recording in “Recordings”", "newest recording … is 3 days old — over the 24h limit", "“Intro” isn't ready to play". The window shows this line under the preset before you go live.

The code that picks the picture is `CaptureSources` (in `Broadcast/Control/`). The app fills it in with the program feed, `ScreenFeeds` and the sound opener described next. The controllers just ask it for "the pictures of screen X at this size and rate". The tests give it fakes.

**The sound**

Each recording or stream opens its own sound, chosen by its preset. `Audio/SessionAudioFeed.cs` is a port of the Mac's `SessionAudioFeed`.

- **Program audio** (the default): everything this app plays, from `ProgramAudioTap` (section 21).
- **The main mix**: just the Music tab (playlists, songs, timeline music), with no video sound. `Audio/AudioMixFeeds.cs` takes each music bus's sound after its fader and adds them up on a steady 10 ms clock (`AudioMixFeed`). This works even on a PC with no sound card.
- **A sound input**: for example, the mixing desk plugged into a USB sound interface. Pick the device, then which channels (1–2, 3–4, or one channel in mono). `Audio/AudioInputInventory.cs` remembers these inputs in `audio-inputs.json` beside the settings, because they name this PC's devices. The device is opened only while a recording or stream uses it, so Windows' "microphone in use" light isn't on all service.
- **Add the program audio too**: mixes the program into a mix or input (`ProgramAudioSummer`).
- **Delay the sound** (0–2000 ms): holds the sound back so lips line up with a late picture (`AudioDelayLine`).
- If the chosen mix or input can't be opened (unplugged, or blocked in Windows Settings › Privacy › Microphone), the session falls back to program audio. The app shows a notice saying why.

The program feed no longer carries sound itself: every session opens exactly the sound it asked for (`OpenSessionAudio` in `MainViewModel.Broadcast.cs`).

**Recordings in the media library**

As on the Mac, a finished recording is filed into the media library, so it appears in the **Media** tab:

1. While recording, the file is written to the library's `spool` folder (on the same disk, so filing it is just a rename).
2. When it's finished, `Broadcast/Library/RecordingLibrary.Adopt` fingerprints it, saves a `MediaItem` (folder "Recordings" unless the preset says otherwise, with when and by which preset it was recorded) and moves the file into the library's Blobs folder. This runs on its own thread (`BroadcastController.FileRecordingsIntoLibrary`), so the screen never waits for a long recording.
3. **Also copy to** puts a copy in an ordinary folder too, such as Videos\MxU Slides, OneDrive or Dropbox.
4. If the app stops before a recording is filed, the file is still in the spool. The next launch files it. The item is saved before the file moves, so this never makes two items.
5. Saving the item makes the Media tab add its tile at once, a moment *before* the file has moved. On a busy PC the tile could be drawn in that moment and stay marked "FILE MISSING". So when filing finishes (`RecordingFiled`), the Media tab checks its files again.

**Something learnt the hard way:** in a COM interface, .NET sends a `byte[]` as a SAFEARRAY unless told otherwise. Media Foundation expects a plain pointer. So reading a blob overwrote memory and crashed the app, and the MP4 writer had been giving Windows a garbage H.264 header; recordings only played because the decoder found the real one inside the video. Every blob in `MediaFoundationInterop.cs` is now marked `LPArray`, and `MediaFoundationBlobTests` checks a blob round-trips byte for byte.

**And another:** a graphics-card encoder (Intel Quick Sync, NVIDIA, AMD) works *asynchronously*. It says "need input" when it wants a picture, and "have output" when one is encoded. `MftEncoder` used to hand a waiting picture over only after the *next* event arrived. If the encoder had already asked while no picture was waiting, it then waited for a picture that never came: each picture stalled a quarter of a second and was dropped. Quick Sync does exactly that (it asks for two pictures at the start, and for the next one as soon as it hands one back), and a busy graphics card (OBS, a second stream) makes it much worse. Now a "need input" is kept like an IOU and spent on the next picture straight away. `MftEncoderTests` checks this with a fake encoder that behaves like Quick Sync (the old code dropped 27 of 30 pictures), and runs two real encoders at once.

**And two from the GitHub test machine,** which has no graphics card, so Windows' fast capture gives nothing and the slower software copy (`Outputs/HiddenCapture.cs`) does the work:

- *The picture came out shrunk, with black bars.* That machine's screen is small (about 1024 × 768), and **Windows won't let a window be bigger than the screens** unless the window says otherwise. On top of that, a WPF `Window` caps its own layout at the screen's size. So the hidden 1920 × 1080 program window was really screen-sized, the 16:9 slide was letterboxed inside it, and the copy stretched that back to 1080p. It would have happened on a real PC too: a 1366 × 768 laptop streaming in 1080p, or any laptop sending 4K NDI. Just letting the window be bigger wasn't enough. WPF then drew only the on-screen part, and the rest came back blank. So a picture bigger than the screen is now drawn in screen-sized pieces and put back together (see "The picture may be bigger than the screen" above). The self-test makes a 4K capture on a smaller screen and checks each corner of the picture shows its own colour. The software copy's brush also now frames exactly the window's area (`ViewboxUnits = Absolute`), rather than whatever the content draws, which reaches off screen when the next page of a lyric is waiting.
- *A replay froze on a slow PC.* Like the Mac, a replayed file drops a picture that's more than a quarter of a second late. But dropping a picture doesn't save decoding it, so a PC that decodes slower than the file plays fell further and further behind until it dropped every picture. `Broadcast/Media/ReplayPacer.cs` adds two rules: a picture goes out at least every half second, even a late one; and more than a second behind, the reader jumps to the present instead of decoding the backlog. The sound plays on time throughout. `ReplayPacerTests` acts out a decoder that can't keep up.

## 36. A show that runs itself, and the service list (Phase 5)

The Windows app used to ignore a slide's timer: imported announcement loops sat on their first slide. Now:

- **Auto-advance.** `Core/Automation/AutoAdvanceController.cs` (a port of the auto-advance half of the Mac's `ServiceControls.swift`) arms a timer on the show clock when a slide with a timer goes live. It covers:
  - "advance after 8 seconds";
  - a presentation set to loop back to its first slide (a walk-in loop);
  - a video that moves on when it ends, to the next slide or the next service item.

  A manual Next, Clear, Hold, or firing something else cancels the timer, as on the Mac. The live area's chip shows the time left, and a click holds it. A looping *background* video never moves anything on; only the slide's own video does.
- **Music rows play.** A song or playlist in a service plays when you double-click it or arrive on it with Next (`MainViewModel.ServiceMusic.cs`). Selecting it shows a card with its songs.
- **The transport strip** controls the live video: play/pause, scrub, time left, back to start, and go to a typed time (`MainViewModel.Transport.cs`, `Core/Media/MediaTransport.cs`).
- **Clear** has Music and Inputs buttons, one button per layer (green while something is on it), and a checklist for what Clear All clears (`Core/Scene/ClearAllScope.cs`).
- **Service tracking timers.** "Item Remaining", "Service Elapsed" and eight more are timed from this PC's own fires (`Core/Stage/ServiceTiming.cs`). They're filed in the Timers board's read-only "Service Tracking" folder (section 39), and a stage layout can show them like any timer.
- **The service list:**
  - hide and unhide rows (a "HIDDEN" group);
  - give a row its own look;
  - duplicate a service and change its date;
  - **service versions** (9am and 11am of the same service). Each PC remembers which version it runs (`Core/Library/ServiceVersions.cs`, `Infrastructure/ThisComputer.cs`).

The full walkthrough is [phase5/show.md](phase5/show.md).

## 37. Drawing Mac documents faithfully (Phase 5)

Several things a Mac or ProPresenter document asks for were drawn wrongly, or not at all:

- **Each slide's own theme.** A slide can name its own theme (or "Blank", none), not just the deck's. `Core/Library/PerSlideTheme.cs` and `MainViewModel.ThemeFor` decide, everywhere a slide is drawn.
- **Trim and speed.** A video's in point, out point and play rate are honoured (`Rendering/MediaHub.Trim.cs`). WPF's player has no "stop here", so a trimmed video's position is checked on every screen refresh. A loop goes back to the in point. `VideoEnded` fires once per pass.
- **Fonts saved in the library.** Fonts that came inside a PowerPoint or a `.mxuslides` file are loaded privately for drawing (`FontMap.ActivateStored`); nothing is installed into Windows.
- **Tickers, and text on a path or a shape's edge** (`Core/Scene/PathTextLayout.cs`, `Rendering/PathTextRenderer.cs`).
- **Live inputs and screen mirrors inside a shape**: a camera picture-in-picture on a slide. A placeholder shows while the input isn't there.
- **Keystone on objects**, drawn by a small shader (`Rendering/KeystoneEffect.cs`).
- **A warning triangle** on a slide tile whose text doesn't fit its box. It is about words being cut off, so a box that holds no letters or digits (the Quote design's big “ mark) never raises it (`SlideSceneBuilder.HasWords`; a Windows rule, the Mac measures the mark like any text).

The full walkthrough is [phase5/render.md](phase5/render.md).

## 38. Where the sound goes (Phase 5)

Before, music and video sound always played on the Windows default device. Now **Settings › Sound** chooses, for music and separately for video sound, an output (device, channels, delay), in the Mac's own shape (`Audio/Routing/`). An unplugged device falls back to the default and moves back when it returns.

Video sound needed real engineering, because WPF's video player can't choose a device. So the picture's player is muted, and our own engine plays the file's sound track:
- `Audio/Video/VideoSoundPlayer.cs` decodes the track with Media Foundation and plays it on the chosen output.
- `Rendering/MediaHub.Sound.cs` reads the picture player's clock 25 times a second, and straight away on a pause, seek or loop.
- `VideoClockFollower` keeps the sound on that clock. It nudges the speed by at most half a percent, so lips stay in sync: the self-test measures 0 to 8 ms between sound and picture.
- A sped-up or slowed video keeps its pitch (`TimeStretch.cs`).
- A file our engine can't read is handed back to WPF's player.

The **Music tab** can now make and edit playlists: add, reorder and remove songs, Repeat, Shuffle and crossfade, and fades on play, pause and stop (`Views/MusicBin.xaml`, `MusicManagerWindow.cs`, `Core/Library/PlaylistLibrary.cs`).

The full walkthrough is [phase5/sound.md](phase5/sound.md).

## 39. The operator's panels (Phase 5)

The right-hand column is now made of panels (`Views/Operator/`):

- **Alerts:** saved alerts with folders, and `{blanks}` you fill in before sending ("Parent of child {number}"). Each has a target (stage, audience or both), a layer, a theme, and Flash or Persist. Send Update changes one that's already up. Imported ProPresenter messages appear here (`Core/Stage/AlertLibrary.cs`, `AlertScene.cs`).
- **Timers:** a board with folders, saved in `timer-board.json` in the Mac's shape (`Core/Stage/TimerBoard.cs`). Each timer can have warning colours and a count-up limit, and there's a quick-length menu. The service-tracking timers (section 36) sit in their own read-only folder.
- **Screens:** turn each screen Live or Off (an Off screen goes black, but recordings and previews keep their picture), and switch the look (output preset) from a chip.
- **Stage:** each stage screen has its own layout, saved under `confidence.screenLayouts` as on the Mac.
- **Previews:** pick which screen or stage layout the preview shows, and pop it out into its own window (handy on a second monitor).

The full walkthrough is [phase5/operator.md](phase5/operator.md).

## 40. Moving presentations between the Mac and Windows, and missing media (Phase 5)

- **`.mxuslides` files.** A `.mxuslides` file is one presentation with its themes, media and fonts, zipped (`Core/Library/SlidesPresentationFile.cs`). It's the simple way to pass one presentation between the two apps. (Sharing a whole library with a Mac came later: section 52.) The layout matches the Mac's byte for byte: a test builds a file exactly as the Mac writes one and imports it. Import asks Keep Both, Replace or Skip.
- **Missing media.** A media file that isn't on this PC shows a "FILE MISSING" badge, on its tile, on slides that use it and on service rows:
  - **Locate** finds it in a folder by its contents, and suggests files with the same name.
  - **Replace Everywhere** swaps it in every place it's used.
  - **Delete** says where a file is still used before removing it.
- **Probing on import.** Each video is opened with Media Foundation as it's imported: its length, size and codec are read, and the first frame is decoded. A file Windows can't play is flagged then, not during the service. "Transcode now" makes an H.264 copy.
- **The duplicate prompt.** Importing a file the library already has asks Use Existing or Add as New Copy.

The full walkthrough is [phase5/library.md](phase5/library.md).

## 41. Windows-only additions a Mac can still open (Phase 6)

Phase 6 goes beyond the Mac: transitions it hasn't got, production steps, Planning Center links. But the library is shared with the Mac, and the Mac's reader is strict. The shared format's lists of kinds (`TransitionKind`, `StepAnimation`, `SlideActionKind`…) are closed, and **a Mac refuses a whole document that names a kind it doesn't know**. So Phase 6 never writes a new kind or a new field into a shared document. It does two things instead:

- **The document keeps something the Mac can play.** A slide set to Push gets a Dissolve of the same length in its shared `transition` field: the nearest thing the Mac has.
- **The Windows-only part is kept beside the library**, in `Windows extras/<kind>/<owner id>.json`, where the Mac never looks (`Core/Library/WindowsExtras.cs`, reached through `LibraryStore.Extras`). Backups include that folder.

Each extra is saved with a **fingerprint**: a short hash of the shared part it was made against (`WindowsExtras.Fingerprint`). When Windows reads the extra back, it compares the fingerprint with the document as it is now. If a Mac has changed that part since (say, the slide's transition to Fade Black), they no longer match and the extra is ignored, so **the Mac's edit wins** instead of being silently overridden.

Settings that belong to one PC (`settings.json`, `production.json`) aren't shared, so they may hold Windows-only values directly.

## 42. Looks, lower thirds and kinetic text (Phase 6)

- **Fonts.** 15 fonts ship with the app, all under the SIL Open Font License: Poppins, Montserrat, Bebas Neue and DM Serif Display. They're copied into every library's `fonts` folder (`Core/Library/BundledFonts.cs`), so they're drawn without being installed into Windows, and a `.mxuslides` export carries them to a Mac. **Settings › About** shows the credits and the licence.
- **Lower-thirds gallery.** **Gallery…** in the Overlays bin opens 27 designed, animated overlays in four looks (Clean, Broadcast, Glass, Editorial). They cover speakers, scripture, sermon points, song credits with the CCLI line, social handles, giving, announcements, prayer, celebrations, welcome, a LIVE bug, starting soon and countdowns (`Core/Library/LowerThirdGallery.cs`, `Views/LowerThirdGalleryWindow.cs`). Point at a tile to play it, fill in its fields, then **Add to library** or **Add and go live**. Once added, each is an ordinary overlay, so the Mac can play it too.
- **Worship looks.** Four new starter themes, Arena, Broadcast, Modern Serif and Minimal Sans, each with the full set of designs (lyrics, lower and side thirds, scripture, name, points, quote, countdown…). Their lyrics build in line by line. That build is a Windows extra beside the theme (`Core/Library/KineticExtras.cs`, `Core/Animation/KineticText.cs`), so on a Mac the same slides simply appear. Their words have soft shadows, which a graphics card draws for free. But on a PC that has to use the software copy for its stream (section 17), each shadowed picture costs several times more, so the stream gets fewer pictures a second than with a plainer theme.
- **Countdowns.** A Pre-Service Countdown deck and countdown overlays, whose digits are linked to a timer (a `textLink`, which the Mac already understands).
- **Animation presets.** The Mac's preset catalogues are ported (`Core/Animation/AnimationPresets.cs`), plus 17 Windows kinetic-text presets: word-by-word rise, typewriter, blur in, scale pop and more. They're all built from the step kinds the Mac already has, using its `ranges` field to aim a step at one word or line. In the overlay editor's Animation tab, a **presets gallery** plays each preset on a sample; **One step per Line / Word** splits a text box's animation.

The full walkthrough is [phase6/looks.md](phase6/looks.md).

## 43. Eighteen more transitions (Phase 6)

The Mac has seven transitions. Windows adds eighteen, drawn by the graphics card:
- push, slide over and slide reveal, and whip pan;
- zoom in, zoom out, zoom through and cross zoom;
- iris, diamond, clock, soft wipe and luma wipe;
- cube and flip;
- light leak, glitch and ripple.

Choose them for a slide or a presentation (right-click › **Transition…**), a media item, or the room defaults (the live header's chips, or Settings › Transitions). The picker's tiles play themselves.

- **How they're drawn.** Each kind is a small pixel shader (`Rendering/TransitionShaders.cs`) that gets the old picture, the new one and how far along it is. The geometry (where a pushed picture is, the cube's faces) is worked out in Core (`Core/Animation/PictureTransitions.cs`), where it's unit-tested. The shaders are compiled at start-up on a thread of their own, and each live view draws each one once out of sight, so the first push of a service doesn't stutter.
- **Mac compatibility.** As in section 41, the document keeps the nearest Mac kind (`WindowsTransitions.ToShared`), and the real kind is a Windows extra (`Core/Library/TransitionExtras.cs`).
- **Drawing without the graphics card.** WPF's software drawing is slow: about half a second for one 1080p frame of a push. A stream or recording that's copied in software (the software copy, section 17), and every live view on a PC with no graphics card, play a plain Dissolve instead (`LiveTransitions.InSoftware`). So does the Mac's Blur Dissolve, whose blur costs about 9 s a frame there and would freeze the operator's screen. The projectors still play the real transition.

The full walkthrough is [phase6/transitions.md](phase6/transitions.md).

## 44. The Bible (Phase 6)

Press **Ctrl+B** and type a reference the way people say it: `John 3:16`, `jn 3 16`, `1 Cor 13:4-8`, `Psalm 23`, `Rom 8:28,31-39`, or words to search, like `love is patient`. **Enter** puts it on screen. **↓**, **PageDown** (a clicker) or **Next** go to the next verse, past the end of a chapter and into the next book. The KJV, WEB and ASV are built in (`Core/Scripture/Bibles/`, made by `tools/bible-convert.py`), and a second translation can sit beside the first, on screen too.

- **References** are read by `Core/Scripture/PassageReference.cs`. The Mac's `ScriptureReference.swift`, which spots references inside pasted text, is ported line by line.
- **The engine** (`Core/Scripture/Bible.cs`) loads a translation on first use, on its own thread. **Search** (`BibleSearch.cs`) reduces words to rough stems, so "loved" and "loveth" both find "love". A verse scores for each search word it has, more for rare words than common ones, and most when the words stand together as the phrase you typed.
- **Slides.** `ScriptureSlides.cs` turns a passage into an ordinary presentation in a theme's scripture design (full screen, lower third or side third). It splits a long passage with the app's own text measuring, so nothing overflows, and shrinks a long reference line to fit. A saved passage is a plain shared document, so a Mac can open it.
- **Safe keys.** While a song is on screen, the Bible window's keys move the song on, as the main window's would. Scripture goes up only on Enter or **Show**, never by accident.

The full walkthrough is [phase6/scripture.md](phase6/scripture.md).

## 45. Planning Center and the browser remote (Phase 6)

- **Planning Center Services.** Paste the church's Personal Access Token in **Screens & Settings › Planning Center**, then **Service ⋯ › Import from Planning Center…**. A plan becomes a service (`Core/PlanningCenter/`):
  - **Songs:** each song is matched to the library's own copy by CCLI number, then by title and author. If there's no copy, a new song is made from Planning Center's lyrics through the usual lyrics pipeline (section 3).
  - **Lengths:** each item's length becomes the row's Duration, which the service-tracking timers count down (section 36).
  - **Re-importing:** importing a plan again updates the service in place and keeps the operator's own changes. It's a three-way merge: what Planning Center said last time, what it says now, and what the operator did.
  - **Safety:** the token is kept with DPAPI (only this Windows user can read it) and never appears in a log or a web address. Rate limits (HTTP 429) are waited out.
- **Browser remote** (`LocalApi/Remote/`). With the Local API on, any phone on the church Wi-Fi can open `http://<this PC>:<port>/remote` (Settings shows a QR code). It pairs once with a short code, and then shows the service, the slides as thumbnails (tap one to go live), Next and Previous, the clears, timers, and the stage message.
  - **The key:** a View key can look but not control. It stays in the browser's storage and is never put in a web address; it travels in a header, or in the WebSocket's first message.
  - **Live updates:** the page updates live over the WebSocket.
- **Stage view** (`/remote/stage`). Any spare screen with a browser becomes a confidence monitor: the slide, the next slide, the clock, timers and the stage message, in big type.

The self-test opens these pages in the PC's own Edge with no window (`Infrastructure/HeadlessBrowser.cs`) and photographs them. The full walkthrough is [phase6/connect.md](phase6/connect.md).

## 46. Production control: switchers, OBS, vMix and lights (Phase 6)

A slide, a combo, a schedule trigger or a timeline cue can now also switch an ATEM to camera 2, change the OBS scene, cut in vMix, or bring the lights to the sermon look over 3 s. All of it lives in its own project, `src/MxU.Slides.Production`:

- **Blackmagic ATEM** (`Atem/`): its UDP protocol on port 9910, as the open-source atem-connection library documents it. That covers the handshake, numbered packets with acks and resends, keepalives, input names, cut, auto, fade to black, macros, aux and keyers.
- **OBS Studio** (`Obs/`): obs-websocket v5, with its SHA-256 password challenge, over a small WebSocket client of our own.
- **vMix** (`Vmix/`): its HTTP API.
- **DMX lighting** (`Dmx/`, `Lighting/`): Art-Net and sACN packets, looks and a cue list with fades, and a grand master. An engine on its own thread sends about 40 times a second and merges looks the way lighting desks do (highest takes precedence for brightness, latest for colour and position).

The steps are stored as Windows extras (kind `production`) and run beside the slide's shared actions, honouring their delays (`Core/Automation/Actions/IExtraSteps.cs`). **A missing device never holds up the show:** it times out quickly on its own thread, its light goes red, and the next steps skip it at once. Devices are added in **Screens & Settings › Production (Windows)**. The tests and the self-test use pretend devices (`Simulators/`) on this PC only.

The full walkthrough is [phase6/production.md](phase6/production.md).

## 47. Motion backgrounds (Phase 6)

**Media › Motion background…** makes the looping background videos churches usually buy. Pick one of eleven styles: gradient flow, aurora, light rays, bokeh, floating dust, smoke, waves, geometric drift, starfield, film wash or liquid. Colour it with a palette (the church seasons are there) or two to four of your own colours, set its speed, strength and length, and press **Render**. The result is an ordinary looping H.264 MP4 in the Media bin, so a Mac plays it like any other video.

- **A seamless loop.** A video that loops shows a jump if its last frame doesn't flow into its first. Here time goes round a circle: the drifting "noise" each style is built from is sampled at a point that travels once round a circle over the loop's length (`Core/Motion/LoopNoise.cs`). After the last frame it is back where it began, so frame N equals frame 0 pixel for pixel. Unit tests check this for every style.
- **Drawn, not recorded.** Each frame is worked out from the recipe and its number (frame *i* is at time *i* ÷ fps), on a crew of threads of its own at below-normal priority (`MotionRenderer`, `RenderCrew`). It never touches .NET's shared pool, so the show stays smooth during a render. The same recipe always gives the same video.
- **Colours** blend in OKLab, a colour space where halfway between two colours looks halfway to the eye, and keep their strength, so a blend of purple and gold doesn't turn grey (`MotionColor.cs`).
- **Into the library.** `Broadcast/Library/MotionBackgroundMaker.cs` feeds the frames to the app's own H.264 encoder (the recorder's, section 25), writes under a `.partial` name, then files the video as a looping background. The recipe is kept as a Windows extra (`motion-background`), so **Edit motion background…** on its tile can render a variation and replace it, even while it's live.
- **Speed** on this laptop: 1080p30 draws at 7 to 29 frames a second depending on the style (a 20 s loop takes 20 s to 1½ min). 4K60 works, but slowly: several minutes for a 20 s loop.

The full walkthrough is [phase6/backgrounds.md](phase6/backgrounds.md).

## 48. Undo, the clipboard and drag and drop (Phase 7)

Phase 7 makes editing safe to try. Everything can be undone, slides and objects can be cut, copied and pasted, and things can be dragged to where they belong.

- **Undo lives in the library.** Every edit ends as a call to `LibraryStore.Save` or `Delete` (or `Extras.Save` for a Windows extra). So that is where undo listens (`Core/Library/LibraryStore.Undo.cs`, rules in `Core/Undo/`). While an **undo scope** is current, the library notes a document's JSON just before and just after each save. Undo puts the "before" back. An editor gets undo just by saving as usual.
- **One scope per window.** The main window has one (`MainViewModel.UndoScope`). The overlay editor, the combos window, the scheduler and the music manager each make their own with one line, `UndoWindows.AttachEditor(...)` (`Infrastructure/UndoWindows.cs`). So Ctrl+Z in the overlay editor never undoes something done in the main window. A window with no scope of its own (a rename box) uses its owner's. Closing a window forgets its steps. The theme, media and stage layout editors (section 49) haven't been given a scope of their own yet, and the timeline editor still keeps its own history (section 32).
- **Steps.** Everything saved while one click or key press is handled is one step, so a rename that also renames three service rows undoes in one go. Quick edits of the same kind to the same thing join up if they're within 5 seconds: a burst of typing is one "Typing", a drag is one "Move". A step's name comes from comparing the two JSON versions (`UndoDescription.cs`): "Undo Delete Slide", "Undo Rename". Each scope keeps 50 steps. The 50 and the 5 seconds are the Mac undo journal's numbers.
- **Undo never loses a later edit.** Two windows can edit the same presentation. If undo simply wrote back its old copy, the other window's newer edit would vanish. So an undo is a **three-way merge** (`JsonMerge.cs`) of the step's before, the step's after, and the document now. A part nobody has touched since goes back. A part the step didn't change stays as it is now. Lists of things with ids (slides, objects, service rows) merge item by item.
- **On screen.** After an undo the library raises `Library.Undo.Restored`. The main window rebuilds the grid and canvas, and a live slide is drawn again with the undone version (`ViewModels/MainViewModel.Undo.cs`).
- **Not recorded:** saves on a background thread (an import), saves from the Local API and the browser remote, and anything that isn't a library document (`settings.json`, the timer board).

The rest of the editing core:

- **Cut, copy, paste, duplicate** (`Core/Editing/EditorClipboard.cs`, `Infrastructure/AppClipboard.cs`, `ViewModels/MainViewModel.Clipboard.cs`). Slides and objects go on the Windows clipboard as their JSON in formats of our own, with plain text beside them so Word gets the words. Pasted things get fresh ids, keep their media, and keep their Windows extras (a Push transition comes along). Ctrl+click and Shift+click pick several slides in Edit mode. **Merge Slides** joins the picked slides into the first (`Core/Lyrics/SlideBulkEdit.cs`).
- **Drag and drop** (`Core/Editing/Dropping.cs`, `Views/EditorDragDrop.cs`, `ViewModels/MainViewModel.Dropping.cs`). Slides drag to a new place. The bins are drag sources: media onto a slide tile becomes its background or a new slide, onto the canvas a picture box, onto the service list a row, onto a timeline lane a cue. Files drop in from Explorer. A blue line shows where a drop will land (`Views/DropFeedback.cs`). In Show mode a drag only starts after a long pull, so a shaky click still fires the slide.
- **Layers** (`Views/LayersPanel.cs`, `Core/Editing/Layers.cs`): the slide's objects as a list, to pick, rename, hide, lock and restack, with align, distribute, group and ungroup. Hide is a shared field. Lock has none, so it's a Windows extra (`Core/Editing/ObjectLocks.cs`).
- **Text tools.** Select words in the inspector's text box and style just those (`Views/TextFormatBar.cs`). They're saved as the shared format's style runs. When you type, `ObjectText.SetText` works out the one stretch that changed and moves the style runs and chords after it (`Core/Editing/TextStyleRuns.cs`, a port of the Mac's). **Find and Replace** (Ctrl+H, `Core/Editing/FindReplace.cs`) works on one presentation or every song, and Replace All is one undo step.
- **Chords.** The chord editor (`Views/ChordEditorWindow.cs`, rules in `Core/Editing/ChordEditing.cs`) shows each line with its chords above it. The key chip (`Views/SongKeyChip.cs`) transposes. A **capo** is a Windows extra: the stage display shows the shapes the guitarist plays, and everyone else keeps the sounding key (`Core/Stage/ConfidenceSceneBuilder.Capo.cs`).

Open `Core/Undo/UndoScope.cs` and `JsonMerge.cs` first, with their tests in `tests/MxU.Slides.Core.Tests/Undo/`. The full walkthrough is [phase7/editing.md](phase7/editing.md).

## 49. The editors: themes, media, stage layouts and effects (Phase 7)

Before Phase 7, several things could be shown on Windows but only made on a Mac. Now they have editors. All of them work the same way, so learn the pattern once:

- **An editor changes the library's own copy.** There's no private copy and no Save button. The editor changes the document the library holds, redraws at once, and saves about half a second after the changes stop (`Flush()` in each view model). Closing the window saves.
- **The canvas is the slide editor's.** `SlideCanvasEditor` edits a `Slide`. A theme design is a slide. An overlay and a stage layout aren't, so their editors hand the canvas a *mirror*: a slide whose object list is the real list.
- **The rules are in Core, with tests.** The windows only draw and ask "are you sure?".
- **Nothing new goes into a shared document** (section 41). What the shared format can't say is a Windows extra.

The editors:

- **Theme editor** (`ViewModels/ThemeEditorViewModel.cs`, `Views/ThemeEditorWindow.xaml`; right-click a presentation › **Edit Theme…**). A theme's designs, their placeholders, background and animation, with a sample slide. Making, copying and renaming are in `Core/Library/ThemeLibrary.cs`. A copy gets fresh ids so a Windows extra can't leak from one theme to the other. Design names are kept unique, because slides find their design by name.
- **Apply Theme** (`Core/Library/ThemeApplication.cs`, `DesignActions.cs`, `Views/ThemePickerWindow.cs`) follows the Mac's rules: a slide keeps its kind of design (Lyrics stays Lyrics). Before a deck's new theme reaches slides that chose their own theme, the app asks. **Theme Designs…** (`Views/ThemeDesignsWindow.cs`) shows each design as a picture, and a design can be dragged onto a slide.
- **Media editor** (`ViewModels/MediaEditorViewModel.cs`, `Views/MediaEditorWindow.cs`; right-click media › **Edit…**). Trim with a scrub bar, speed, loop, effects: all shared fields, so a Mac uses them. The trim rules are a port of the Mac's (`Core/Media/MediaTrimEdit.cs`). Volume, fit, zoom and crop have no shared field, so they're a Windows extra (`Core/Library/MediaLookExtras.cs`). `Core/Media/MediaDressing.cs` applies the effects and the look to the scene just before it's drawn. The preview plays through its own `MediaHub`, so scrubbing never touches the outputs.
- **Auto Advance** (`Views/AutoAdvanceWindow.cs`, `Core/Automation/AutoAdvanceEditing.cs`): one sheet for a slide (or its group, or every slide), a deck's Slide Show, and a media item. Section 36 explains how the timers run.
- **Effects** (`Views/EffectsPanel.cs`, `Core/Animation/EffectEditing.cs`): one panel, used in every inspector and in the media editor. A PC that can't draw pixel shaders is told so in words.
- **Stage layout editor** (`ViewModels/StageLayoutEditorViewModel.cs`, `Views/StageLayoutEditorWindow.xaml`, `Core/Stage/StageLayoutEditing.cs`; the pencil in the Stage panel). Add boxes for the current slide, next slide, chords, notes, clock, timers and more, choose what each shows, and snap them inside a safe margin. A notes box is the existing "current slide" link with the object name "Notes", so no new kind was needed.
- **The overlay editor's extras.** The Animation tab is now one control shared by the overlay and theme editors (`Views/AnimationTab.xaml`, `ViewModels/AnimationTabViewModel.cs`). It adds **Change** (morph) steps posed on the canvas, a custom start for an In, camera push settings, and an **animation timeline** you can drag (`Views/AnimationTimelineView.cs`, rules in `Core/Animation/AnimationTimelineEditing.cs`).
- **Picture and video slides.** A slide whose media is its background has three menus: **Layer**, a picture's **Scale**, and **When the video ends** (`Core/Media/CueMediaEditing.cs`, `ViewModels/MainViewModel.SlideMedia.cs`).

The full walkthrough is [phase7/editors.md](phase7/editors.md).

## 50. The library in depth (Phase 8)

Phase 8 makes the library something a church can live in for years. As before, nothing new is written into a shared document: a Windows-only fact goes in Windows extras or `settings.json`.

- **Folders, sorting and search** (`Core/Library/LibraryBrowse.cs`, `FolderPaths.cs`, `LibrarySearch.cs`). A folder exists while something is filed in it, or while it's new and empty (those are remembered in `settings.json`). Each list remembers its own sort: Name, Date Modified, Date Added or Recently Used. "Recently used" is kept in `usage.json` beside the library (`LibraryDates.cs`). Search covers songs, presentations, media, music and tags, and ranks the hits: an exact CCLI number first, then titles, then words in the lyrics.
- **Favourites and tags** (`LibraryMarks.cs`). Media and music have shared fields for these, so a Mac sees them. Songs and presentations don't, so theirs are a Windows extra (`library-marks`).
- **Many at once** (`LibraryBatch.cs`). Ctrl+click and Shift+click pick several rows, and a right-click acts on all of them: add to the service, move, duplicate, apply a theme, export, delete. Deleting songs that are in a service says which services first.
- **Export** (`Core/Export/`). PDF (a sheet of slides, a page per slide, a lyric sheet or a chord chart), a picture per slide, plain text, or ChordPro. The PDF writer is our own (`PdfDocument.cs`, `TrueTypeFont.cs`): it embeds only the letters used, and adds a text layer so a PDF reader can search.
- **Backups** (`Core/Library/LibraryBackup.cs`, `BackupFiles.cs`). A backup is one `.mxubackup` zip of every document, the Windows extras, the fonts and, if you choose, the media. Restoring first compares the backup with the library, so you choose what comes back. It takes a safety copy before changing anything. A nightly backup is due once after each 3 AM (the Mac's `ScheduledBackup` rule), and the newest 7 are kept. A backup made on a Mac is refused with a clear message.
- **Media files as files** (`Core/Library/BlobEdits.cs`, `Rendering/MediaHub.ReloadInPlace.cs`). Media is stored by the hash of its bytes. Edit a stored picture in a photo editor and, ten seconds after it stops changing, the app renames it to its new hash and every item follows. A video on screen plays a replaced file at once, from the same point.
- **Opening files from Explorer** (`Infrastructure/FileHandoff.cs`, `Core/Library/OpenRequests.cs`, `scripts/file-types.ps1`). Installing registers `.mxuslides` and `.mxubackup` for this Windows user only. If the app is already running, the second copy sends the file names to the first over a named pipe and quits.
- **The welcome guide and Help** (`Views/OnboardingWindow.cs`, `Core/Library/OnboardingFlow.cs`, `Views/HelpMenu.cs`).
- **Diagnostics** (`Core/Diagnostics/`, `Views/DiagnosticsWindow.cs`). Facts about this PC, health checks (low disk space, on battery, missing media, no recent backup), and the logs. **Check this PC…** runs the self-test in a separate copy of the app on a throwaway library (`Infrastructure/PcCheckRunner.cs`). The self-test now refuses to run on a real library. **Hang detection** (`Infrastructure/HangWatch.cs`) pings the UI thread four times a second from a background thread, and writes every thread's stack to the log if there's no answer for 5 seconds. **Report a problem** zips the logs and facts with secrets removed. Nothing is sent anywhere.

The full walkthrough is [phase8/library.md](phase8/library.md).

## 51. Running a service well: arrangements, the continuous view, volunteer mode and shortcuts (Phase 8)

- **Song arrangements** (`Core/Lyrics/ArrangementEditing.cs`, `Views/Arrangements/`). An arrangement is a named order of a song's sections. The chorus may play three times, but its slides exist once. The chip in the slide grid's header picks, makes, renames and deletes arrangements. The pills under the title are the blocks: drag one to move it. You can pick another arrangement while the song is live: the slide stays up, and `MainViewModel.ReanchorLive` finds the same slide in the new order so Next carries on from there. Arrangements use the shared `arrangements` field, so a Mac reads every change.
- **The continuous view** (`Core/Scene/ContinuousRows.cs`, `Views/ContinuousSlidesView.xaml`, `ViewModels/MainViewModel.Continuous.cs`). A switch under the slides picks Grid or Continuous: the whole service as one scroll of cards. The list is **virtualized**: only the cards on screen are made into controls, so a service of 300 slides scrolls smoothly. Thumbnails arrive card by card at background priority.
- **Volunteer (run-only) mode** (`Core/Control/VolunteerMode.cs`, `Views/Volunteer/`). A locked layout for running a service: the service, its slides, Next, Previous, the clears, and the panels you allow. Rather than disabling a hundred controls one by one, `VolunteerLayout.cs` swaps the window's content for a separate view. If a control isn't in that view, a volunteer can't reach it. The commands that change things also ask one table first (`RunOnly.Allows`). An optional PIN is stored only as a salted PBKDF2 hash. The Local API and the browser remote aren't limited by it.
- **Keyboard shortcuts** (`Core/Control/KeyboardControl.cs`, `Views/Keys/`, `Views/MainWindow.Keys.cs`). **Screens & Settings › Keyboard Shortcuts…** lists every command, and you can change its keys. A `KeyCommandMap` stores only what you changed. `Resolve` finds what a key runs, and `ConflictedKeys` finds clashes. While a text box has the keyboard, only keys that type nothing fire, so typing a title never clears the screen. Looks, timers, overlays and combos can be given keys too. Press **?** for a cheat sheet. The old hard-coded key `switch` is gone: `MainWindow.Keys.cs` is the only key handler.
- **Service list extras** (`Core/Library/RunOrderSelection.cs`, `ServicePicking.cs`, `Views/ServiceListExtras.cs`, `Views/ServicePicker.cs`). Collapse a header, pick several rows for a bulk menu, and a picker that lists today's and later services first. A Planning Center service with several times (9:00 and 11:00) can run just one of them on this PC. `MainViewModel.RunOfShow` is the one place the app asks "which rows, in what order".
- **Board and panel extras.** Alerts, timers, combos and schedule triggers drag to a new place (`Core/Automation/BoardDrops.cs`, `Views/Operator/BoardDragging.cs`). The live preview keeps the shape of the screen it shows (`PreviewShape.cs`). The transport strip draws a video's marks on its scrub bar and names the next one (`Views/Operator/ScrubMarks.cs`; section 56 explains marks).

Everything a PC chooses for itself (its shortcuts, its volunteer PIN, collapsed headers) is in `settings.json` (`Infrastructure/AppSettings.Operator.cs`), never in a shared document. The full walkthrough is [phase8/operator.md](phase8/operator.md).

Phase 9 (broadcast and devices) was skipped on purpose, so the numbers go from 8 to 10.

## 52. Sharing one library with the Mac (Phase 10)

Until Phase 10 a Mac and a PC could only pass each other single presentations (section 40). Now they can share one library through a folder both can reach: OneDrive, Dropbox, iCloud for Windows or a network share. Turn it on in **Settings › Library sync**.

- **The Mac's format.** On the Mac each library document is one **Automerge** file. Automerge keeps a document as a history of changes, so two copies that were each edited can be merged, and every computer ends up with the same result.
- **Automerge on Windows.** Automerge's core is written in Rust. `native/automerge-ffi` is a small Rust library of our own that wraps the same version the Mac uses (0.7.2) with a C interface. `tools/build-automerge.ps1` builds it into `src/MxU.Slides.Sync/Native/automerge.dll`. The DLL is committed, so building the app needs no Rust. `Automerge/AmDocument.cs` is the C# side.
- **Reading and writing the Mac's way** (`MxU.Slides.Sync/Format/`). The Mac's reader is strict, so `MacDecoder.cs` copies its rules exactly and `MacEncoder.cs` writes exactly the types the Mac writes. `DocumentDiff.cs` turns a Windows edit into the *smallest* Automerge edit: a change to slide 3 touches only slide 3, so a Mac's change to slide 5 at the same moment survives the merge. Every write is checked against the schema, made, then read back with the Mac's rules. If it doesn't say exactly what Windows meant, it's thrown away. That's the rule "never write a document the Mac couldn't open".
- **The engine** (`MxU.Slides.Sync/Engine/`). The JSON library (`LibraryStore`) is still what the app works from. Beside it, sync keeps a **replica** of each document (this PC's own Automerge copy) and a **ledger** (`SyncLedger.cs`) of what each side looked like last time. Comparing the ledger with what's there now says which side changed. A pass runs on its own `WorkQueue`, never the UI thread.
- **Safety.** The first sync backs up both sides. Before saving a Mac change into the library, sync checks the file is still the one it read (`LibraryStore.SaveIfUnchanged`), so it can't overwrite an edit made a moment before. If many documents vanish at once, sync stops and asks. A document from a newer Mac that this version can't read is left alone in the folder.
- **Media** is copied both ways by `BlobMirror.cs`. **Windows extras** stay on the PC and never go into the Mac's documents.

This has been tested against a stand-in that writes documents the way the Mac's code does (`tests/MxU.Slides.Sync.Tests/Fakes/MacSimulator.cs`), and against the Mac's own test fixtures. **It has not been tried with a real Mac.** The walkthrough says exactly how to try it safely: [phase10/sync.md](phase10/sync.md).

## 53. Motion templates: Lottie and After Effects (Phase 11)

Churches design lower thirds and title cards in After Effects. A **Lottie** file is such an animation saved as JSON: shapes, text and keyframes, not pixels. So the app can draw any frame at any size, keep it see-through, and change the words first. Open **Overlays › Motion templates…**. The Mac has none of this, so it's all Windows-only code.

- **Reading the file** (`Core/MotionTemplates/LottieDocument.cs`, `LottieFiles.cs`). A `.json` or a `.lottie` package becomes one self-contained animation, with its pictures inside it.
- **Fields** (`MotionFields.cs`). Lottie has no list of things you can edit, so the fields are worked out from the file: every text layer, every distinct colour, every picture. `Apply` makes a changed copy. The template itself is never touched.
- **Which frame, when** (`MotionTimeline.cs`). Designers mark the parts **In**, **Hold** and **Out**. `FrameAt` is a pure function, like the animation engine in section 14: given how long the template has been up (and how long since it was taken down), it says which frame to draw. Taking it down jumps straight to the Out.
- **Drawing** (`src/MxU.Slides.MotionTemplates/`, a project of its own because it brings Skia's native library). `LottieRenderer.cs` draws a frame with **Skottie**, the Lottie player in Google's Skia (the `SkiaSharp.Skottie` package). `MotionPlayers.cs` draws every playing template on one thread of its own. A lower third holding still costs nothing, because Skottie reports that nothing changed. A heavy full-screen template is drawn in four bands on four threads (`BandedRenderer.cs`).
- **On the screens** (`Rendering/MediaHub.Motion.cs`). A playing template is drawn like a live camera (section 22): one bitmap, updated in place, that every view shows.
- **What a Mac sees.** A lower third is an ordinary overlay holding one PNG of the design at rest. A full-screen template is an ordinary looping MP4. The template, the values and the playback are Windows extras, with a fingerprint so a Mac's edit wins (section 41).
- **MP4 export** (`Export/LottieVideoMaker.cs`) uses the motion backgrounds' H.264 writer (section 47).
- **The After Effects bridge** (`AfterEffects/`). For compositions that don't export to Lottie, the app asks After Effects itself to render one, with new words and colours put in first, and imports the video. It works on a copy, so your `.aep` is never changed. After Effects isn't installed on the test PCs, so the tests use a stand-in program (`tests/MxU.Slides.FakeAfterEffects`). **It has not been run with real After Effects.**

Three starter templates are written in code (`Core/MotionTemplates/StarterMotionTemplates.cs`): Name Strap, Scripture Bar and Title Card. The full walkthrough is [phase11/motion.md](phase11/motion.md).

## 54. Make Slides from notes (MxU's autumn 2026 updates)

MxU released three Mac updates in October and November 2026. Sections 54 to 56 are their Windows ports.

A pastor sends sermon notes as a Word file, a PDF or pasted text. Click **Notes** in the library, bring the notes in, and **Make Slides…** builds the title, verses, points and quotes as slides in the church's theme. When the notes change later, the slides they made are offered the change.

- **A note is a shared document** (`NoteDocument`), so a note made here opens on a Mac. Its body is a list of blocks, and each block holds runs of text. A slide mark is four fields on a run.
- **The rules are in `Core/Notes/`**, ported from the Mac file for file with its tests:
  - `NoteSlideSuggestions.cs` is *Pick for me*: it guesses which lines are a title, a Bible reference, a list of points or a quote.
  - `SlidePlanner.cs` turns marked passages into a plan: how many slides, which design, where the lines break. It measures text with the same letter widths the Mac uses, so both apps split a long verse at the same words. It sits behind an interface, `ISlidePlanner`.
  - `NoteSlideBuilder.cs` builds each slide from the theme's design. Picture slides use the design's photo spots (section 56).
  - `NoteLiveUpdates.cs` and `NoteSlideUpdate.cs` work out the **Update**, **Add** and **Remove** badges when the notes change.
  - `NoteFollowAlong.cs` lights the passage of the live slide.
- **Reading files** (`NoteFileReader.cs`, `NoteDocumentReaders.cs`). Word and ODT are zips of XML, read directly. PDF text comes from the PdfPig package. RTF and PowerPoint reuse the import readers from section 16. Reading happens off the UI thread.
- **The windows** are in `Views/Notes/` (`NotesWindow`, `MakeSlidesWindow`, `NoteChangesWindow`), with their commands in `ViewModels/MainViewModel.Notes.cs`.

Different from the Mac: the notes window marks and edits whole lines, not part of a paragraph, and Paste takes plain text only. The full walkthrough is [upstream-2026-11/notes.md](upstream-2026-11/notes.md).

## 55. The backup computer (MxU's autumn 2026 updates)

A second computer on the same network can follow the booth computer fire for fire. If the booth freezes, the backup takes over where the booth was. Set it up in **Settings › Backup**.

- **The booth tells.** Every fire (a slide, a clear, media, an alert, a timer, music) is published on a new Local API topic, `fires` (`LocalApi/Follow/ApiFireFeed.cs`). A fire set off by another fire (a slide's actions) names that fire as its *cause*. The backup replays only fires with no cause, because the effects follow by themselves. In the app, one line at each place that fires calls `Fired(...)` (`ViewModels/MainViewModel.Follow.cs`).
- **The backup follows** (`Follow/FollowController.cs`, `LocalApi/Follow/LocalApiClient.cs`). It keeps a WebSocket to the booth and pings every second. The answer carries the booth's *beat*: a counter its UI thread moves four times a second. No answers means the booth is gone. Answers with a beat that stands still mean its app froze.
- **Who is in charge** is a number (`Core/Follow/FollowLogic.cs`, ported from the Mac with its tests). Each takeover or hand-back counts one up, and the higher number wins. So a booth that wakes from a freeze and hears a higher number steps down.
- **Pairing** uses a four-digit code. The backup then holds an Operate key for the booth's API, kept encrypted for this Windows user (DPAPI).
- **Finding each other** (`LocalApi/Follow/DnsSd.cs`) uses Windows' own DNS-SD, the same protocol as a Mac's Bonjour.
- **Copying items** (`Core/Follow/FollowCopy.cs`). Between two Windows PCs the booth's library items and media are copied to the backup. Between a Mac and a PC they aren't: copy the library across once by hand.

This has been tested between two copies of the Windows app on one PC, and against the Mac's own tests for the messages. **It has not been run with a real Mac.** The full walkthrough is [upstream-2026-11/backup.md](upstream-2026-11/backup.md).

## 56. Engine catch-up: video marks, photo spots, Scale and Blur, end fades, dissolves and the Screen Map (MxU's autumn 2026 updates)

The shared schema was already up to date, so Windows could *read* Mac documents that use these features. This port makes Windows *do* them. Nothing new is written into a shared document: every field used here is one the Mac's schema already has.

- **Video marks** (`Core/Media/VideoMarks.cs`, `ViewModels/MainViewModel.VideoMarks.cs`, `Views/VideoActionsWindow.cs`). A video can carry named points, each with a list of actions. Right-click a video › **Video Actions…** to make them. While a video plays, the app reads its position four times a second and `Crossed` decides which marks it passed. The rule is "only what the time explains": if the position moved further than the time allows, that was a seek, and nothing fires. A stage countdown can count to the next mark or a named one.
- **Photo spots** (`Core/Library/PhotoSpots.cs`). A theme design can mark shapes as photo spots. A picture slide lays its photos over the spots in reading order, each with its spot's corners, border and shadow. Every starter theme gained eight photo designs. An older library is repaired gently: the designs are added and nothing you changed is touched (`StarterPacks.Repair.cs`).
- **Scale and Blur** (`Core/Animation/MediaLooks.cs`). A tall phone photo on a wide screen shows whole, over a blurred, zoomed copy of itself, so there are no black bars. `MediaLooks.Expanding` turns the one item into two ordinary items just before each frame is drawn, so the renderer needed no other change.
- **End fades.** A video slide can fade over its last second, to black or to clear. `SceneView` asks the player how long is left (`MediaHub.PlaybackRemaining`). The choice is saved in the slide's shared fields, and read through `SlideOptions.VideoEnds` in `Core/Notes/`.
- **Dissolves** (`Core/Animation/SceneTransitionEngine.cs`, `Rendering/SceneView.Layers.cs`). Before, a dissolve faded every item on its own, so what a fading backdrop covered showed through. Now a layer of words dissolves as one picture: the whole old stack and the whole new stack are each drawn into a container, and the containers fade. Each layer also runs on its own length.
- **The Screen Map** (`Core/Outputs/ScreenMap.cs`, `ScreenMapEditing.cs`, `Views/ScreenMapWindow.cs`; Screens › **Screen Map…**). It draws the room as one big picture, with each screen where it really sits. An output preset can *place* a layer on the map: "the slide across both side screens". `ScreenMapResolver.Resolve` turns a placement into frames in each screen's own units. The map belongs to this PC, so it's saved in `settings.json`.
- **Custom layers** (`Core/Scene/ShowState.CustomLayers.cs`). A preset can add layers of its own, each above a layer it names. Scenes now hold layers by id. `MainViewModel.CustomLayers` is one list of every preset's layers. A slide's Layer menu, a media tile's **Play on Layer** menu and a Clear Layer step can name one. The transport strip's layer picker and the Clear row don't list them yet.
- **Streams** (`Broadcast/Streaming/UploadWatch.cs`). A stalled upload reconnects by itself. A stream can be **Adaptive**: it lowers its bitrate to what really leaves the PC, and climbs back after 15 good seconds.
- **Smaller things.** Decoded pictures are kept up to a memory budget and the least recently used go first (`Rendering/ImageCache.cs`).

The full walkthrough is [upstream-2026-11/engine.md](upstream-2026-11/engine.md).

## 57. The service assistant: its foundation and three rules (Phase 12)

Phase 12 adds an optional AI helper for the person running slides. It uses Claude, a model made by Anthropic, over the internet. The church pastes its own Anthropic API key in **Settings › Assistant**, and each job costs a little money on the church's Anthropic account. With no key, the assistant's buttons are grey and everything else in the app works as before. The Mac has none of this, so it's all Windows-only code, and it writes nothing new into shared documents.

> **Not verified against the real API.** Every test talks to a stand-in server on this PC (`MxU.Slides.Assistant/Testing/FakeAnthropicServer.cs`) that gives scripted answers. No call was ever made to Anthropic. So the tests prove what the app sends and what it does with each kind of answer. They can't prove that the real model answers well, or that the real API accepts every request exactly as sent. The first real use needs a person watching the log.

Everything that talks to Claude or listens to speech is in a new project, `src/MxU.Slides.Assistant`. The app's side is `ViewModels/MainViewModel.Assistant.cs`, `MainViewModel.AssistantTasks.cs` and `Views/Assistant/`.

**Three rules the code keeps:**

1. **The AI suggests, a person decides.** A suggestion lands in a window: as rows in Make Slides, as text in the song editor, as a reference in the Bible window's box. It reaches a screen only on a click or the Enter key. There is one exception, translated live captions (section 60).
2. **The show never needs the internet.** With no key, no network or the switch off, a job fails at once with calm words and nothing else changes. Every job runs on the assistant's own thread, never the UI thread.
3. **Scripture and lyrics come from the church's own files.** The model's answers have no field for verse text. Verses are read from the Bible built into the app (section 44). Lyrics are the words you pasted, checked word by word.

The foundation, file by file:

- **The key** (`AssistantKeyVault.cs`). Windows' DPAPI encrypts data so only the same Windows user on the same PC can read it back. The key is kept that way in `Assistant\key.bin` in the app's *local* data folder. It is never in `settings.json`, the library, a backup or the log. It travels only in a request header, never in a web address. **Check and save** first tests the key with a call that costs nothing.
- **The switch** (`Infrastructure/AppSettings.Assistant.cs`). `AssistantEnabled` is this PC's on/off switch and `AssistantModel` is the chosen model. `AssistantService.Unavailable` answers "may a job go at all?". Windows use the same answer to grey their buttons and say why.
- **One job** (`AssistantClient.cs`). A job is an `AssistantRequest`: instructions that never change, the part that does (this note, these lyrics), and a JSON Schema the answer must fit. It is sent with Anthropic's own C# package. The schema lists the real values and nothing else, so an invented slide type can't come back. The code that reads a reply checks again anyway.
- **Look-ups.** The model can ask the app to check something, for up to six rounds. `look_up_passage` says whether a Bible reference exists. It does not return the verse. `LibraryFacts.cs` adds `search_library`, `read_current_service` and `list_themes`. They answer from a **snapshot** of names and ids taken just before the job, so the model never touches the live library, and an id it makes up matches nothing.
- **When it fails** (`AssistantModels.cs`). Every failure becomes an `AssistantException` with plain words for the operator, such as "The assistant can't reach the internet. Everything else works as usual." A busy or broken server is tried twice more. Each job has a time limit, and **Cancel** stops it.
- **Off the UI thread** (`AssistantService.cs`). Jobs run one at a time on a `WorkQueue` named "Assistant" (section 26), below normal priority.
- **The log** (`AssistantLog.cs`). Every job is written to `Assistant\log.jsonl` in the local data folder: the words sent, each look-up and its answer, the words received, the tokens and the cost. **Settings › Assistant › What was sent and received…** shows it. Anything shaped like an API key is blanked before it's written.
- **Privacy** (`PrayerPrivacy.cs`). Notes often hold a list such as "Prayer requests: Mary Okafor, surgery Tuesday". Before a note is sent, those lines are replaced by `(private: not sent)`, and the window says how many were held back. It errs towards holding back too much. Sound never leaves the PC at all (section 59).
- **Cost.** The API reports the tokens each job used. (A token is about three-quarters of a word.) The app multiplies them by the list prices in `AssistantModels.cs` and shows the result after every job, and the month's total in Settings. Before a big job it shows a guess. These are estimates. The real bill is on the church's Anthropic account.

The full walkthrough for sections 57 to 60 is [phase12/assistant.md](phase12/assistant.md).

## 58. Suggest with AI and lyrics clean-up (Phase 12)

These are the two "before Sunday" jobs. Both hand their result to code that was already there.

**Suggest with AI** (`NoteSuggester.cs`; **Notes › Make Slides… › Suggest with AI**) is built on Make Slides (section 54), not beside it. *Pick for me* works by marking passages in a note as "suggested", and the planner turns marked passages into slides. Suggest with AI does only the marking. From there the same planner, the same builder and the same window run. So what's saved is an ordinary note.

1. `Prepare` numbers the note's blocks and writes them out, with prayer-request lines held back.
2. The model answers with passages: first block, last block, a kind (`title`, `scripture`, `points`, `quote` or `body`), and for scripture a reference.
3. `Read` keeps only what is safe: block numbers inside the note, a kind from the list, no overlaps.
4. `Apply` marks the passages. A passage that is only a reference ("John 3:16") gets its verse from the built-in Bible. The reference is read from the note by the app's own parser. The model's reference is used only when the note's can't be read.

One test gives the reply a wrong verse and a wrong reference on purpose. The slide still holds the King James words for the reference in the note.

**Clean up with AI** (`LyricsCleanup.cs`; in the song editor) sorts lyrics pasted from a website into Verse, Chorus and Bridge. The model returns sections and the order they're sung in. The code turns that into the labelled text `Reflow` has always read (section 3).

**The words can't change.** `Read` walks the answer's words through the pasted words in order. If a word of the answer isn't found, it was changed, added or moved, and the whole reply is thrown away with a message naming the word. The model may leave words out (a website's "Lyrics provided by…"), and those lines are listed for you to check. **Put my text back** undoes the clean-up.

## 59. The scripture spotter and the speech worker (Phase 12)

In the Bible window (Ctrl+B), **Listen for scripture** listens to the preacher. Each passage it hears named becomes a button, and the newest is put in the reference box with an amber flash. **Enter shows it.** It is never shown by itself.

- **Listening stays on the PC.** Speech becomes text in Windows' desktop speech recognizer (Microsoft's `System.Speech` package), using the speech pack Windows already has. Nothing is downloaded and no sound leaves the machine.
- **Its own process** (`Spotting/SpeechWorker.cs`, `SpeechListener.cs`). The recognizer runs in a second copy of the app, started as `MxUSlides.exe --speech-worker`, with no window and no library. That copy runs below normal priority, so the show gets the processor first. And if the recognizer hangs or crashes, the show is untouched. The app sends it sound down a pipe and reads back one line of JSON for each thing heard. If the recognizer falls behind, old sound is dropped.
- **Two listeners on one sound.** Free dictation is weak at numbers: it wrote "john 316" for "John three sixteen". So a second recognizer listens with a small grammar that knows only "book, chapter, verse". The grammar gets the numbers right but sometimes the wrong book. Dictation gets the book right but muddles the numbers. `ScriptureSpotter` keeps the grammar's numbers when both agree on the book, and dictation's book when they don't.
- **Finding the reference** (`SpokenScripture.cs`). No AI is used here. Spoken words are rewritten into what the Bible window's parser reads: "first Corinthians" becomes "1 Corinthians", and "316" after John becomes 3:16 because John has no chapter 316. Only a book's full name followed by a number counts, since "John", "Mark" and "Acts" are everyday words in a sermon. The result is checked against the Bible.
- **Only vague phrases go to Claude.** A sentence with no reference is sent only if it sounds like an allusion ("the story of the prodigal son"). It goes alone, at most once every eight seconds, and never if it names someone to pray for. The answer is checked against the Bible and shown with a question mark, as a guess. With the assistant off, the spotter carries on with what it hears itself.
- **What you see** (`Views/Assistant/SpotterStrip.cs`): the Listen switch, the sound input and which of its inputs (inputs 1–2, or one alone, for a desk aux on input 3 of a USB sound card: `ViewModels/SpotterChannels.cs`; no Voicemeeter needed), the last sentence heard, the processor use, and a button for each passage. There is a flash and no chime, because a sound from this PC could come out of the hall's speakers.

Two bugs here were found by the self-test and not by the unit tests. Both are worth reading in `SpeechWorker.cs`. A pipe often hands over less sound than was asked for, and the recognizer took a short read as the end of the sound, so `SoundPipe.Read` now waits for all of it. And the recognizer hands results to the thread that made it. In the worker that thread was busy waiting, so nothing was ever heard. It is now made on a plain thread.

**The speech has only been tested with Windows' own synthetic voice.** A real microphone, a real preacher, a noisy hall and accents were never tried. Expect a real sermon to be heard less well. The speech worker was also not run from the published single-file build (`scripts/publish.ps1`), only from the ordinary build.

## 60. The Assistant window (Phase 12)

The **Assistant** button in the toolbar opens a window with seven pages (`Views/Assistant/AssistantWindow.cs`). The window only draws. The app's side of each job is in `ViewModels/MainViewModel.AssistantTasks.cs`. Each job's thinking is one file in `MxU.Slides.Assistant` with no screen code in it, so it can be tested alone. Four pages do their main job with no AI at all.

- **Ask** (`TypedRequests.cs`). You type "next song". The Local API's routes that *control the show* (section 15) are offered to the model as tools. Routes that create, change or delete documents are left out. When the model calls a tool, the tool does **nothing**: it checks the call and keeps it as a `ReadyAction`. The window shows it on a blue card with the exact route and inputs. **Enter** runs it as a remote control would. **Esc** forgets it. An Enter within six tenths of a second of the card appearing is ignored, so a double press can't run something nobody has read.
- **Order of service** (`ServicePlanReader.cs`). Paste a bulletin. **Read it** needs no AI: one line is one row. **Read with AI** handles prose and untidy layouts. Either way, songs are matched to the library with the Planning Center import's matcher (`PlanSongMatcher`, section 45). A song you don't have is listed, never made. **Add as a service** saves an ordinary service. Nothing is saved before that.
- **Slide checks** (`SlideChecks.cs`). Plain arithmetic on each slide finds weak contrast, a busy background behind words, too much text, words cut off, a box off the slide and small text. Two findings have a safe **Fix**: shrink to fit, and move onto the slide. **Ask the assistant to look too** sends pictures of up to eight slides for a second opinion. It changes nothing.
- **Translate** (`SlideTranslator.cs`). Makes a *copy* of an announcements deck in another language, named as an AI translation to check, with the original words kept in each slide's notes. Scripture slides are never sent and stay as they are. Songs are refused, because lyrics are licensed language by language.
- **Live captions** (`Captions.cs`). Each sentence the speech worker hears goes up as a live alert (the channel the stage message uses), on the stage screens, the audience screens or both. An alert is written into no document. Captions *as heard* use no AI.
- **Service report** (`ServiceReport.cs`). Service tracking (section 36) knows when each row was first fired. Those moments are now written to `Assistant\service-runs.jsonl` in the local data folder. The report is arithmetic on that file: what ran when, and what went over. "Notes for next week" is the only AI part.
- **Sermon summary** (`SermonSummary.cs`, `Infrastructure/SermonSound.cs`). A recording is turned into text on this PC by the speech worker (`--speech-worker --wav <file>`). Only if you press **Summarise with AI** is the transcript's *text* sent. Each quote that comes back is looked for in the transcript, word for word. A quote that isn't there is thrown away.

**Where the first rule bends.** With translation switched on, each caption sentence is sent to Claude and the translation goes to the screen a second or two later. The operator's switch covers every sentence after it. Nobody reads each one first. The page says so in words and suggests the stage screens first.

Know the limits before a Sunday. Captions and the transcript were tried only with a synthetic voice, for about ten seconds. Windows' recognizer heard that voice say "Grace is not something you earn" as "Greece is not something you learn", so a transcript and its summary both need a person's read. Whisper, a more accurate recognizer, is not built. The slide checks' thresholds were set by reasoning, not in a real room.

## 61. Openers and montages (Phase 13)

Most churches open a service with short videos: a countdown, an announcement loop, a bumper for the sermon series, a photo montage. **Media › Make an opener…** makes them in the app. Pick one of four kinds and one of five looks (Clean, Bold, Serif, Broadcast, Minimal), fill in a short form, watch the preview and press **Make**. An ordinary MP4 lands in the Media bin's **Openers** folder. The Mac has nothing like it, so this is Windows-only code.

The code is in three layers, and only the last one touches pixels:

| Step | What it is | Where |
|---|---|---|
| **Recipe** | What you filled in: the kind, the look, the words, the files | `Core/Openers/OpenerRecipe.cs`, `OpenerLooks.cs` |
| **Plan** | The recipe laid out in time | `Core/Openers/OpenerPlan.cs`, `OpenerFrame.cs` |
| **Picture** | One moment drawn | `MotionTemplates/Openers/OpenerRenderer.cs` |

- **`OpenerPlan.FrameAt(seconds)` is a pure function**, like the animation engine (section 14) and the motion backgrounds (section 47). Given a time, it returns an `OpenerFrame`: where the background is in its loop, which shots show, where each line of words sits, and how much black is on top. It reads no clock and remembers nothing. So a slow PC makes exactly the same video, just more slowly. The preview and the final video ask the same function, so the preview can't lie. And the tests can check "the clock reads 0:08 at 2.5 seconds" without drawing anything.
- **The countdown rounds up**, as a kitchen timer does. "5:00" shows for the whole first second, so the count reaches zero exactly when the time is up.
- **A loop with no seam.** In an announcement loop, each card changes at the *end* of its time, and the background makes a whole number of turns. So the frame after the last is the first. The tests check this in the description and in the pixels.
- **Finding the beat** (`Core/Openers/BeatDetector.cs`). A montage cuts its pictures on the beats of a music track. The detector measures loudness every 5 ms. It keeps the sudden *rises*, which is where drum hits are. Then it looks for the spacing at which the rises line up with themselves, between 60 and 180 beats a minute. How well they line up is the *confidence*. A held organ note or speech lines up with nothing, so the montage cuts evenly instead. `OpenerPlan.PlanShots` moves each cut to the nearest beat that doesn't make a shot too short.
- **Drawing** (`MotionTemplates/Openers/`). It lives in the motion templates' project because Skia is already there (section 53). `OpenerRenderer` draws the motion background, then the pictures (`OpenerPictures.cs`), then the words, then the black. Each line of words is drawn once into a small picture of its own and then just placed, faded and moved frame by frame. A big picture is cut into twelve bands, and the crew's threads draw one band each.
- **Writing the video** (`OpenerVideoMaker.cs`). It uses the motion backgrounds' H.264 writer, `RenderedVideoWriter`. The one new thing is **sound**: the writer can now take stereo sound, encoded to AAC. Sound and picture are both timed by counting samples and frames, never by a clock, so they can't drift apart. The music is read by `Audio/Decoding/MusicFileReader.cs`.
- **What a Mac sees.** An ordinary video. The recipe is a Windows extra (`opener`, section 41), saved with a fingerprint of the video file. **Edit opener…** (right-click the tile) opens the recipe again, so next week's series title is one box to retype.
- **The window** is `Views/OpenerWindow.cs`. The job is in `ViewModels/MainViewModel.Openers.cs`, and the preview in `Rendering/OpenerPreviewer.cs`.

What to know before relying on it:

- The beat detector has only heard click tracks the tests make themselves. It has never been tried on a recording of a band, and nobody has listened to a finished montage. The preview is silent.
- Photos, clips and music are named in the recipe by their full path on this PC. They are **not copied into the library**. If one has moved when you edit the opener, the form says it can't be found and leaves it out.
- **HEIC photos** (an iPhone's default) can't be read. Export them as JPEG first.
- The window always makes 1080p at 30 frames a second.

The full walkthrough is [phase13/openers.md](phase13/openers.md).

## 62. A key feed for a video switcher (Phase 14)

A church that streams often has a video switcher, such as a Blackmagic ATEM Mini Pro. The switcher can lay the lyrics over the live camera, but only if the laptop sends it a picture made for that: the words and overlays, and one flat colour everywhere else. The switcher's *keyer* makes that colour see-through. This picture is called a **key feed**. Black is the colour for a *luma key* (it reads brightness) and pure green for a *chroma key* (it reads colour).

Any screen can be a key feed: **Screens & Settings › More screens…**, pick the screen, then **Key feed**: Off, Over black or Over green. The other screens are not changed. The Mac has no twin for this. It gets a similar picture from an output preset made with its "Broadcast Feed" template, which is always over black and keeps a slide's backdrop.

**The rules** are four small pure functions in `Core/Outputs/KeyFeed.cs` (the class is `KeyFeeds`). "Pure" means each one only looks at what it is given and returns an answer, so a test can check it with no app running.

- `Shows(layer)`: a key feed keeps three layers: Slide, Overlays and Alerts. The others are media layers (backgrounds, videos, live inputs), and on a key feed that is the camera's job. Alerts are kept on purpose: only an alert aimed at the audience is ever in the program, and a message that interrupts the room should reach the stream too.
- `Fill(mode)`: black, or green with red 0, green 255, blue 0.
- `IsBackground(item, canvas)`: the Slide layer holds more than words. A song's or slide's own background fill is added to it as a piece whose id ends in `-backdrop`, and a theme design or an imported PowerPoint slide can have a shape or picture that covers the whole slide. Both are backgrounds, so they are dropped. Text never is. A lower third's bar is not, because it doesn't cover the slide.
- `Transition(t)`: a cut or a dissolve only fades the words, so it stays. Anything else (fade through white, film burn, a wipe) would put a colour across the whole picture, and the switcher would lay that over the camera as a flash. It becomes a dissolve of the same length.

`Apply(scene, mode)` puts the first three together. It returns a *copy* of the scene over the key colour, with the media layers hidden and the backgrounds taken out. It must be a copy: the same scene object is what the projector shows.

**One thing learned by checking.** A theme has a background colour (`BackgroundColorHex`), but the live program never paints it. Only slide thumbnails do. So on an output, a "theme background" is always a media background or one of the two Slide-layer pieces above. The key feed sets the scene's background colour anyway, because that colour is also what shows in the bars beside a 4:3 slide.

**Where the setting lives.** A screen's Look is saved with the screen (`PlaceholderScreenConfig` in `Core/Outputs/ScreenSetup.cs`), in this PC's `settings.json`. Screens are set up per PC, so the key feed is saved the same way, right beside it, as `keyFeed`: `"black"`, `"green"`, or left out. Nothing is written to a shared library document, so a Mac never sees it. In memory it is a small dictionary in `Core/Outputs/OutputConfiguration.KeyFeed.cs`.

**Where it is applied.** `OutputConfiguration.KeyedProgram` wraps the existing `Program` (reshape the scene for the screen, then layer routing). It takes the backgrounds out *before* the reshape, because a background is recognised by covering the slide's own canvas, and a 4:3 slide no longer covers a 16:9 screen once it has been centred on it. It applies the rules once more afterwards, in case the Screen Map brought a layer in from another look. The screen's **Look** is chosen before any of this, so a look and a key feed work together: lyrics as a lower third, over black.

**The WPF side is thin** (`Windows/Outputs/OutputManager.cs`):

- `SceneFor` calls `KeyedProgram` instead of `Program`.
- `Backdrop(screen)` is the brush for everything the scene doesn't cover. `SliceView.SetBackdrop` uses it behind the scene and for the letterbox bars (`SceneView.Letterbox`), and it is what shows when nothing is live at all. `OutputWindow.SetBackdrop` covers any part of the display no slice covers. Before this, all of these were always black.
- `TransitionFor(screen, transition)` passes each layer's transition through `KeyFeeds.Transition` for a key feed screen only.

The Screens window's part is `ShowKeyFeed` and `KeyFeed_Changed` in `Views/ScreensWindow.xaml.cs`, and the **KEY** chip in its list. Changing the drop-down calls `Config.SetKeyFeed`; the outputs redraw themselves because `OutputManager` already listens for changes to the setup.

**What is left as it is.** Slices, masks, keystone, colour correction and edge blending still apply to a key feed screen. They make no sense on one (a mask paints black, which a chroma key shows as a black patch), so leave them off there. A stage screen and the test pictures are never keyed. NDI and DeckLink outputs get the setting too, because they draw with the same `SliceView`, but they can carry real see-through pixels, which is better.

**Tests.** `tests/MxU.Slides.Core.Tests/Outputs/KeyFeedTests.cs` checks the rules. The self-test section `KeyFeed` (`Infrastructure/SelfTest.KeyFeed.cs`) puts three screens on stand-in outputs, an ordinary one, one over black and one over green, and checks the pictures they send: corners exactly the key colour, letters drawn, the ordinary screen's background still there, and green corners all the way through a Fade White.

**Not tried on a real ATEM.** The pictures are right; whether an ATEM Mini Pro keys them well has not been seen. The set-up steps, luma against chroma and "pre multiplied key" are in [phase14/atem-key-feed.md](phase14/atem-key-feed.md).

## 63. Importing from OpenLP (Phase 15)

A church that moves here from **OpenLP** has years of songs in it. **Screens & Settings › Import from OpenLP…** brings them across in one go: the songs, and the "custom slides" used for liturgy and notices. The user's guide is [phase15/openlp-import.md](phase15/openlp-import.md). The Mac has no twin for this.

> **Not tried on a real OpenLP database.** It was written from OpenLP's source code and tested on made-up databases that the tests build. Treat the first real import as a trial.

**What SQLite is.** SQLite is a small database that lives in one ordinary file: tables, rows and all, with no server program to install. A program reads it through a library built into itself, and asks questions in SQL (`SELECT title FROM songs`). OpenLP keeps its songs in `data\songs\songs.sqlite` and its custom slides in `data\custom\custom.sqlite`. The app reads them with the NuGet package `Microsoft.Data.Sqlite` (MIT), which brings SQLite itself as `e_sqlite3.dll` (public domain) through `SQLitePCLRaw` (Apache-2.0).

**The code** is one project with no windows in it, `src/MxU.Slides.OpenLpImport`. Five small files, each with one job, in the order the data flows:

1. **`OpenLpSource.cs`: find the files, and copy them.** The operator may choose a `.sqlite` file, OpenLP's data folder, or a zip of either. This finds the databases and makes *working copies* in a temp folder; everything after reads the copies. The church's own file is only ever copied, never opened as a database. That matters because merely opening a database can make SQLite tidy it or leave a journal file beside it. A zip is checked first for **zip slip**: an entry named `..\..\somewhere` that would be written outside the folder being unpacked into. One bad name refuses the whole zip, and files are unpacked under names of our own, never the zip's. Disposing the source deletes the temp folder.
2. **`OpenLpDatabase.cs`: read the rows.** OpenLP changed its tables over the years. OpenLP 2.0 kept the song book on the song; 2.4 added dates and a "temporary" flag; 3.x added favourites. So nothing assumes a column: `Columns("songs")` asks the file what it has (`PRAGMA table_info`), and the `SELECT` names only those, with `NULL` standing in for the rest. A helper, `Text`, turns whatever SQLite stored (text, a number, raw bytes) into a string, because SQLite lets any column hold any kind of value. Each row is read inside its own `try`, so a damaged row is reported and skipped.
3. **`OpenLpLyrics.cs`: read a song's words.** OpenLP stores them as a small XML document: `<song><lyrics><verse type="v" label="1"><![CDATA[words]]></verse>…`. `type` is one letter (v verse, c chorus, b bridge, p pre-chorus, i intro, e ending, o other). `Parse` returns the verses, each already cut into slides at OpenLP's split marks (`[---]`, and `[--}{--]` in OpenLP 3). `CleanVerse` drops formatting tags such as `{r}…{/r}` and keeps their words. A church can make its own tags, and we can't see OpenLP's settings where they are listed, so `PairedTags` uses a simple test: a name that appears both opened and closed (`{gold}` and `{/gold}`) is a tag. A brace word that fails the test is kept as words, with a warning. Very old songs are plain text, not XML; each block between blank lines becomes a verse. The XML reader refuses DTDs, so a database from elsewhere can't make it fetch anything.
4. **`OpenLpSongMapper.cs`: make the app's song.** This is the part worth reading twice. It does **not** build slides itself. It writes the song out as *ChordPro* text, a plain-text song format the app already imports, and calls `LyricTextImporter.MakePresentation` (section 3), the same door SongSelect and ChordPro files come in by. So section names, the blank opening slide, the phrasing of lines into slides, and chords (`[C]` lifted out of the words into chord marks) are all made by the code that already makes them. Two importers that built slides separately would drift apart; one door can't. Afterwards the mapper sets the title and credits from the database's own columns, and `ApplyVerseOrder` turns OpenLP's `v1 c1 v2 c1` into an **arrangement**: the list of section ids in sung order (sections 3 and 51), which is how one stored chorus is shown three times. A custom slide becomes a plain presentation in the folder "OpenLP custom slides", its words left exactly as typed.
5. **`OpenLpImporter.cs`: do it for every song.** It reads everything, maps each song, leaves out duplicates and saves the rest with `LibraryStore.Save`. Each song is handled inside its own `try`: whatever goes wrong becomes a line in the result, and the next song still gets its turn. The **duplicate** rule is a set of short strings ("keys"). Every document already in the library adds its keys: its title with its CCLI number, and its title with its first line of words. A new song is a duplicate when the one key it is matched on (CCLI if it has one, else first line) is already in the set. `Plain` makes text comparable first: lower case, single spaces, and one way of writing an accented letter (Unicode lets "é" be one character or two).

**Nothing new goes into shared documents.** An imported song is an ordinary `Presentation`. Its origin is `lyricsFile` with the detail "OpenLP", because the origin kinds are a closed list the Mac must recognise (section 41), so there can be no "openLP" kind.

**In the app.** `MainViewModel.ImportOpenLpAsync` (`ViewModels/MainViewModel.OpenLp.cs`) is the one call everything uses. It runs the importer on a background thread, shows progress in the notice bar, refreshes the library and opens the first song. `Views/OpenLpImportWindow.cs` is the window, with three stages in one: choose where the data is, a progress bar, then the summary with its **Copy** button. `Views/MainWindow.OpenLp.cs` opens it from Settings, from the welcome guide, and for a `.sqlite` or `.zip` picked in Import or dropped on the library. Like the ProPresenter import it is not an undo step; an imported song can be deleted, which moves it to the library's Trash.

**Tests.** `tests/MxU.Slides.OpenLpImport.Tests` has no database file checked in. `Testing/OpenLpSampleData.cs` *builds* one each time, with the same SQLite package, in three layouts (OpenLP 2.0, 2.4, 3.x). Its dozen songs are invented, one per rule: a verse order with a missing verse, damaged XML, Yoruba letters, chords, both split marks. One test takes a fingerprint of the data folder before and after an import and checks that not a byte or a date changed. The self-test section `OpenLp` (`Infrastructure/SelfTest.OpenLp.cs`, pictures `95-openlp-…`) imports the same made-up data through the real window, puts a song live, and imports again to see that nothing doubles.

**OpenLyrics files (Phase 17).** OpenLP also *exports* songs as OpenLyrics: one public-format `.xml` file per song (`<verse name="v1"><lines>line<br/>line</lines></verse>`). The church has thousands. They come in through the **same** window and the **same** route. `OpenLyricsReader.cs` reads a file and writes its words back out the way OpenLP's database holds them (`<verse type="v" label="1">`, `[---]` between `<lines>`, `{r}…{/r}` for `<tag>`, `[G]` for `<chord>`), producing an ordinary `OpenLpSong` row. From there `OpenLpSongMapper` and `LyricTextImporter` do what they always did, so stand-in authors, tags, verse order, duplicates and warnings follow the database's rules exactly, and a song already brought in from the database is recognised in its export file. `OpenLpSource` collects `.xml` files from picked files, every level of a picked folder (which may also hold a data folder) and zips; files that aren't songs are counted and left alone, and a damaged one is a line in the summary. Song books are not kept (no field; the hymn number is not put in the title, which would defeat the duplicate rule). 3,500 files take about 15 s. Guide: [phase15/openlp-import.md](phase15/openlp-import.md) section 7.

## 64. Keeping typing quick: nothing slow on the UI thread

At church on 28 November, typing in the app went wrong: letters arrived late, and pasted text landed in the box clicked a moment before. The app's own watchdog (`Infrastructure/HangWatch.cs`) had written down why: dozens of "UI thread blocked" lines of a quarter of a second to nearly two seconds, and one hang of five seconds with its call stack saved. WPF has **one** thread for the whole screen: drawing, every window, the keyboard and the mouse. While it does anything slow, a keystroke waits.

**What was slow, and what changed:**

| Freeze | Why | Now |
|---|---|---|
| 5 s, the first time an item with an effect (a lyric's shadow) was drawn | its pixel shader was compiled on the UI thread, inside a frame | `TransitionShaders.WarmUp` compiles the four effect shaders (`ItemEffect`, `OutputAdjustEffect`, `KeystoneEffect`, `TrailEffect`) at start-up on its own thread, before the transitions |
| about 0.9 s opening the Bible window or Settings | both list the sound inputs, and Windows answers that by asking every device for its format (slow with virtual devices such as Voicemeeter) | `AudioDeviceList` remembers the list, reads it once at start-up off the UI thread (`WarmUp`), and forgets it only when Windows reports a device change: the watcher calls `Forget` *before* telling anyone, so a hot-plug still sees the new list |
| about 0.5 s opening the lower-thirds gallery | 27 live tiles made in one go | `RebuildTiles` makes four, then `await Dispatcher.Yield(DispatcherPriority.Background)` lets waiting input through before the next four; a newer rebuild (a filter) stops an older one |

**How it's measured** (`Infrastructure/SelfTest.Responsiveness.cs`, section `Responsiveness`). WPF handles the keyboard and mouse at `DispatcherPriority.Input`. The test repeatedly asks "how long does a job at Input priority wait?", which is how late a keystroke would be. A `FreezeWatcher` on a thread of its own pings the UI thread and, when a ping isn't answered within 250 ms, saves the UI thread's call stack *while it is still stuck* (`responsiveness-freezes.txt`). That file is how the three causes above were found: the stack pointed straight at `AudioDeviceList.InputDevices` and at the gallery's tile loop. The section opens each window the demo used for the first time, then runs a busy show (a motion background, an Arena song moving on, gallery lower thirds up and down, the opener window open) and checks typing waits under 100 ms for 95% of keys and nothing freezes for half a second.

**The rule to keep:** never ask Windows, the disk or the network for something on the UI thread while a window opens. Ask on another thread, show what you know, and fill in the rest when the answer comes.

## 65. The house looks: Covenant and Anthem (Phase 16)

Church members said the app looked "basic, like OpenLP". Phase 16 adds two looks made for this church, styles to match in the lower-thirds gallery, and designs that put a live camera on a slide. The guide, with the colours, fonts and picture names, is [phase16/looks.md](phase16/looks.md).

- **Covenant** (`pack.covenant.theme`) is for hymns and scripture: warm ivory words in Montserrat Regular, muted gold hairlines and small capitals, generous spacing, a soft shade behind full-screen lyrics, and slow motion (each line dissolves in over 1.3 seconds, drifting up a little).
- **Anthem** (`pack.anthem.theme`) is for contemporary songs and announcements: big white capitals in Montserrat Black, sky-to-violet colour bars, dark plates that wipe on crisply, and each line lifting in quickly after the one before.

**How a look is built.** A theme is a list of *designs* (slides with placeholder text boxes). `StarterPacks.Worship.cs` builds every worship look from one recipe. `WorshipLookOf` is a table of each look's fonts, colours, sizes and motion; each design method (`LyricsSlide`, `VerseLowerThird`, `NamePlate`…) reads that table and switches on the look only where the layout really differs. Two helpers keep that short: `Elegant` (Modern Serif and Covenant: hairlines, square buttons) and `Loud` (Arena and Anthem: capitals, thick bars). The new looks are two more rows in that table and a few more cases, not a new builder, which is why they have every design the older looks have.

**Why only Montserrat for words.** The fonts that ship with the app were checked letter by letter: only Montserrat has Yoruba's under-dotted letters (ẹ ọ ṣ). When a font lacks a letter, Windows borrows it from another font, so a Yoruba word in DM Serif Display would have a Segoe UI letter in the middle. So every word anyone types in these two looks is Montserrat; DM Serif Display is only Covenant's gold quotation mark, and Bebas Neue only the countdown's digits. Yoruba also stacks marks above and below the same line, so the builder never sets these looks' lines closer than 1.04 apart, and a test measures the real ink of a Yoruba lyric line by line (`HouseLooksYorubaTests`).

**Camera designs.** A camera on a slide is just a shape whose fill is a live input (section 56 shows how such fills are drawn). The three camera designs (picture in picture, camera beside the words, camera full screen under a lower third) are made with "a camera, not chosen yet", which draws the striped placeholder; you pick the church's camera for the box once in the theme editor. Each look also has a **Camera Box** overlay. On a key feed (section 62) the full-screen camera is a background and is left out, so only the lower third reaches the switcher.

**Reaching existing libraries.** `StarterPack` is Windows' own list, so the two looks were added at its end. At start-up `LibrarySeeder.RefreshStarterPacks` saves any starter theme a library is missing, so an existing library gains both looks and their overlays at the next launch, and nothing anyone edited is touched.

**The gallery** (`LowerThirdGallery.House.cs`) has a Covenant and an Anthem design for each of its 13 categories, made the same way as the older ones: a `Composer` adds each object with its In and Out steps, and works out the play order. Full-screen titles shade a band behind their words rather than the whole picture, so a key feed's camera isn't dimmed all over.

**Tests.** `HouseLookTests` (Core) checks the ids never change, every design is present, every typed word is Montserrat, nothing sits off the canvas or covers it, and an older library gains the looks. The self-test (section `Looks`, `SelfTest.HouseLooks.cs`) saves pictures `66-house-…` (English and Yoruba, over a busy photo and over black), `67-camera-…` and `68-keyfeed-…`, and `63-gallery-…` for every gallery design.

## 66. Where the app's look lives, and how to change it

The operator's windows (not the slides) take their look from **one file**: `src/MxU.Slides.Windows/Themes/Dark.xaml`. `App.xaml` loads it, so everything in it reaches every window: the XAML windows through `{StaticResource Card}`, and the windows built in code through `EditorKit.Res<Brush>("Card")`. In December 2026 church members called the app "basic", so this file was refined, with nothing moved: every button, panel and menu is where it was, with the same name and the same keys.

**The palette** is a deep, slightly warm charcoal. Surfaces get lighter as they come forward:

| Name | Colour | Used for |
|---|---|---|
| `ChromeBar` | `#151412` | the top toolbar, and the title bars |
| `BasePlane` | `#1A1917` | the window behind everything |
| `Card` | `#22211E` | panels (`Panel` style), menus, tool tips |
| `Raised` / `Hover` / `Pressed` | `#2B2A26` / `#363430` / `#1E1D1A` | a button, under the mouse, held down |
| `Field` | `#141311` | text boxes: a darker well that says "type here" |
| `Border` / `BorderStrong` | `#393732` / `#55524B` | hairline edges; the edge under the mouse |
| `Text` / `MutedText` / `FaintText` | `#F2EFEA` / `#ADA79E` / `#938D84` | words, quieter words, hints |
| `Accent` / `AccentFill` | `#5B95F5` / `#2F6BD6` | the one accent: rings and selection; the filled main button |
| `Live` / `Good` / `Warn` | `#EF4444` / `#7ED957` / `#FFB826` | unchanged meanings: live and Clear All, on air, warnings |

Blue means only "chosen" or "where the keyboard is". Rows under the mouse in menus and drop-downs use a neutral grey (`MenuHighlight`), so the eye goes to what is selected, not to what the mouse happens to touch. Every text colour reads at WCAG AA (4.5:1) on every surface, hints included; `tests/MxU.Slides.Windows.Tests/Views/AppLookTests.cs` reads the colours out of `Dark.xaml` and checks this, so a future change can't quietly make text unreadable.

**Type.** One font, Segoe UI Variable (Windows 11's own; Segoe UI on Windows 10), which is drawn crisply at 100% and 125%. The scale has five sizes, named so code can use them: `CaptionSize` 11 (section labels such as SERVICE, hints), `SmallSize` 12 (tool tips, secondary lines), `BodySize` 13 (everything else), `SubtitleSize` 15 and `TitleSize` 18.

**Controls.** Every common control has one template here, with the same 6-pixel corners and the same states:
- *Hover* lightens the surface and strengthens the edge; *pressed* darkens it; *disabled* fades to 45%.
- *Keyboard focus* draws an accent ring just outside the control (`FocusRing`). WPF shows a `FocusVisualStyle` only when you move with Tab or the arrow keys, never after a click, so mouse users don't see rings flashing. The ring floats above the window, so nothing moves.
- *Text boxes* turn their edge blue and show a soft blue halo while you type in them. The halo is drawn outside the box (a negative margin), so the layout is the same as before.
- *Tick boxes, radio buttons, sliders, expanders and the progress bar* used Windows' light-theme drawings before, which looked out of place on dark panels. They now have dark templates: a rounded box that fills blue with a white tick, a thin rail with a round knob. The slider keeps the standard `Slider.DecreaseLarge`/`IncreaseLarge` commands, so clicking the rail still pages it.
- *Menus, drop-downs and tool tips* float on a soft shadow (`FloatShadow`). The shadow needs room, so their card has a right and bottom margin; the left and top edges stay where they were, so a menu still opens exactly under the mouse. Panels have no shadow, only a hairline edge: shadows cost drawing time, and the `Responsiveness` self-test checks that windows still open quickly.

**Title bars.** Windows draws a window's title bar itself, outside WPF, so it stayed white. `Views/DarkTitleBars.cs` asks the Desktop Window Manager for a dark one (`DwmSetWindowAttribute`), and on Windows 11 for the exact caption, text and edge colours from `Dark.xaml`. `App.OnStartup` installs it once; it then runs as each window loads.

**The slide grid is untouched on purpose:** the live slide's red border, the selected slide's blue one and the section colour bars are drawn by `MainWindow.xaml`'s slide tile, not by this file.

**To change the look:** change a colour in `Dark.xaml` and the whole app follows. To change how a control behaves when hovered or focused, edit its `ControlTemplate.Triggers`. Run `AppLookTests` after a colour change, and look at the self-test pictures.

**Still to improve:** many code-built windows still set their own font sizes (`FontSize = 12`) and a few hard-coded greys (the slide tiles' `#141414`, `OperatorKit`'s washes, the notice bars). Moving them onto the named sizes and brushes would make the next change even easier. Layout rounding (`UseLayoutRounding`) would make hairlines sharper at 125%, but it can shift things by a pixel, so it was left for a change that can test every window.

## 67. Adding Bible translations from files (Phase 17)

The church reads from the Yoruba Bible, and used the NIV, NKJV, NASB, Amplified and RSV in OpenLP. Most of these are copyrighted, so the app can't carry them; instead the church adds the files it has. In the Bible window press **+** (or **About these Bibles › Add a Bible…**), pick an **OpenSong** or **Zefania** XML file, or either of OpenLP's **books.csv** / **verses.csv**, check the suggested name and short name ("Yoruba", "NIV"), and press **Add**. It appears in both translation pickers at once; **Remove** is in About these Bibles. The walkthrough is [phase17/bibles.md](phase17/bibles.md).

- **Only on this PC.** An added Bible is converted once into `%LOCALAPPDATA%\MxU Slides\Bibles` (`AppPaths.BiblesDirectory`): `bibles.json` lists them and `<id>.tsv.gz` holds each text. That folder is machine-local and is not the library, so the text is never synced, backed up, exported or sent to a Mac. Nothing copyrighted is in the repository: the tests write tiny made-up Bibles while they run.
- **Same form as the built-in Bibles.** `Core/Scripture/BibleImport.cs` reads the three formats; `Core/Scripture/AddedBibles.cs` writes the verses in the same gzip'd `BOOK chapter verse text` lines and manifest as `Scripture/Bibles/` (section 44). So loading, references, search, next verse and slides are the same code, at the same speed. `BibleCatalog` now takes added translations after the built-in ones (`Add`, `Remove`, `Changed`).
- **Every book maps to the 66.** Zefania's `bnumber` and OpenLP's book id say which book it is; an OpenSong file with all 66 books is read in order, one with fewer by English name. So **"John 3:16" finds the verse in the Yoruba Bible**. The file's own book names are kept (`BibleTranslation.BookNames`) and used on the slides ("Johanu 3:16 Yoruba") and can be typed too, with or without accents ("Jòhánù 3:16", "johanu 3 16"). English names always win.
- **Yoruba stays exact.** The words are stored exactly as the file has them, tone marks and under-dots included; only spaces are tidied, and a verse that starts with its own number (OpenLP's Yoruba file) loses that number. Search compares words without their marks, so "olorun" finds "Ọlọ́run". In the Covenant look the verse is Montserrat, which has every Yoruba letter.
- **Never waiting.** Reading and saving run on a "Bible import" thread at below-normal priority, with a progress bar, never on the UI or Bible threads (`ViewModels/MainViewModel.Bibles.cs`). The button, Remove and the self-test call the same methods.

## 68. What a live show taught us (overlays that make room, buttons that always answer)

A live show on the church TV (4 December 2026) turned up three faults. Each has a check in the self-test's `LiveShow` section (`Infrastructure/SelfTest.LiveShow.cs`, pictures 180–186).

**Overlays that make room.** A "Speaker" lower third was up; clicking the "Celebration" tile put that one on top of it, both readable through each other. Nothing was broken: several overlays at once is a feature (a LIVE bug in a corner plus a name along the bottom), and every overlay simply went on the list of live ones. What was missing was a rule for two that want the same part of the screen. The rule now is: **an overlay going up takes down any live overlay it would land on, with that one's own exit; overlays elsewhere on the screen stay.**

- **How "would land on" is decided** (`Core/Scene/OverlayCollisions.cs`, tested in `OverlayCollisionsTests`). An overlay is a full-canvas document, so comparing canvases would make every pair collide. Instead each overlay is reduced to the boxes of what it really draws: not hidden or see-through objects, not empty text boxes, not mattes (a matte is only the edge another object is cut by), and an object clipped inside a matte counts only where the matte lets it show. Two overlays collide when any box of one overlaps any box of the other by more than a sliver (1.5% of the canvas's shorter side, about 16 px in each direction). Comparing box by box, not one big rectangle round everything, is what lets letterbox bars (top and bottom) stay up with a caption in the middle.
- **One place enforces it.** Every way of putting an overlay up (a bin tile, the gallery's "Add and go live", a shortcut, a slide action, MIDI, the remote) ends in `MainViewModel.SetOverlay`, which first calls `MakeRoomFor`. The ones in the way are taken down through the same `SetOverlay(…, up: false)` a click on their tile uses, so their Out animations play and a backup computer is told.
- **What it does with the designs we ship:** any two lower thirds replace each other; the gallery's LIVE bugs and corner countdowns stay up with a name plate; a full-screen design takes everything down. A full-frame picture or motion template counts as the whole screen, because the app can't see which parts of a picture are empty.
- **Windows-only.** The Mac stacks them. Nothing is written into a document, so the Mac never sees the rule. There is no setting: a volunteer should not have to know this exists.

**Buttons that always answer.** Twice the Clear panel's "Overlays F4" button did nothing while the F4 key cleared at once, and in the Bible window the first click on **Show** after changing the Design did nothing. We could not make either happen again. Read as code, the button and the key run the same command, and Show fires whatever the preview shows. Driven with the real mouse on the development PC (two stacked Covenant lower thirds, the Covenant Bible designs, the gallery open, a window just closed), every first click worked, on screen as well as in the model. So the cause is **not known**, and what follows is a safeguard, not a proven cure:

- **They act on the press.** An ordinary WPF button "clicks" when the mouse is let go, and only if it still holds the mouse and the pointer is still over it; anything in between (the layout moving, another window taking the mouse) silently loses the click. The six Clear buttons, the layer buttons, Clear All, and the Bible window's Show, Clear and ◀ ▶ now use `ClickMode.Press` (`Views/ShowButtons.cs`; `ClickMode="Press"` in `LiveShowControls.xaml`): they act the moment the mouse goes down, as a broadcast desk's keys do. The self-test sends each one a mouse press and nothing else, including one to a button half out of view in a scrolled column.
- **They leave a trace.** Each press is written to the log before anything else happens ("Clear button: Overlays", "Bible: Show (LowerThird, KJV)"), and so is each clear and each overlay going up or down ("Live: clear overlays", "Live: overlay "Speaker" up"). If a button ever seems dead again, the day's log (`%LOCALAPPDATA%\MxU Slides\Logs`) says whether the click reached the app. No line means the click never arrived (the mouse, a pop-up that swallowed it, another window on top); a line means the app got it and the fault is further in.

A lesson worth keeping: "it works when I test it" is not the same as "I found the cause". When a fault can't be reproduced, say so, make the path harder to break, and add the evidence you were missing the first time.
## 69. Opening quickly with thousands of songs (Phase 18)

After a big song import the church's library held 4,356 presentations, and the app's log showed 33 seconds between "starting" and the first sign of life, with no window at all. Someone watching an empty desktop for half a minute thinks the app has crashed and starts it again.

**Where the time went.** The library keeps one small JSON file per document, and the app read them one after another, on the UI thread, before it made any window. Reading the bytes is quick. *Opening* each file is not: Windows has to find it, and the antivirus looks inside the first time a file is opened after it was written. Measured on this laptop with 4,500 made-up songs: 89 seconds when the files had just been written, 2 to 4 seconds when Windows had seen them before. So the cost was 4,356 file openings, not the songs themselves.

**What changed:**

| Before | Now |
|---|---|
| No window until the whole library was read | `Views/OpeningWindow.cs` is on screen about a second after starting and says "Opening your library… 2,300 of 4,356". `App.OpenAsync` reads the library on another thread (`Task.Run`) and builds the main window afterwards |
| Every file opened, one at a time | One cache file on this PC holds a copy of every document file (`Core/Library/LibraryDocumentCache.cs`), so a start opens one file instead of thousands |
| Each document made from its JSON one at a time | `LibraryStore.Load` (`Core/Library/LibraryStore.Loading.cs`) gives the work to every processor core at once (`Parallel.For`) |
| The first key typed into the library search waited about a second while every song's words were worked out | `LibraryCatalog.WarmSearch` does that in the background at start-up; and `LibrarySearch.Rank` no longer makes a new list of words for every song on every key |

**How the cache stays right.** A cache that could show last week's words would be worse than a slow start, so it is only ever a copy, checked every time:

1. `Load` still lists every library folder. A listing is quick, because it gives each file's size and last-written time *without opening the file*.
2. For each file, the cache's copy is used only if its size and time are exactly what the cache wrote down. A file that is new or changed (edited here, synced from the Mac, restored from a backup) is read from the disk. A file that has gone is simply not in the listing, so it is not loaded.
3. The cache ends with a checksum (SHA-256). If the file is damaged, cut short, or was made for a different library folder, the whole cache is ignored and the files are read.
4. A file written in the last five seconds is not cached yet, because some disks (USB sticks) only record times to the nearest two seconds.
5. After the window is up, a background thread writes a fresh cache if anything differed (`LibraryStore.SaveDocumentCache`).

The cache lives at `%LOCALAPPDATA%\MxU Slides\Cache\library-documents.cache`. It is not in the library, so the Mac, library sync and backups never see it, and the shared documents are unchanged. **Deleting it is always safe**: the next start reads the files (slower, once) and writes it again.

**The numbers** (this laptop, 4,500 made-up songs, reading the library only):

| | Before | Now |
|---|---|---|
| Files not opened since they were written (the slow case) | 89 s, one at a time | 12 s with no cache yet (every core reading); 1.5 s from the cache |
| Files Windows has seen before | 2 to 4 s | 1.3 s |

The first start after installing this version has no cache, so it is the "12 s" kind once, with the opening window counting. The same is true for songs added since the last start: only those are read from their files.

**In the log.** Each start now writes two lines you can check: `Library opened: 4,631 documents in 1.3 s (4,631 from this PC's cache); ready to build the window 1.9 s after starting` and `Start-up took 6.8 s`. If a start is ever slow again, these say which half was slow.

**How it's tested.** `LibraryDocumentCacheTests` (Core) changes, adds and deletes files behind the cache's back and checks the library that opens is always what the files say; it also damages the cache four ways. The self-test's `BigLibrary` section makes 3,000 made-up songs, starts a second copy of the app on them twice (without and with the cache) and reads the times from its log, then lists 2,500 songs in "All songs" and types into the search box, measuring how long each key takes.

**What is still slow.** After the library is read, building the main window takes a few seconds whatever the library's size (setting up sound takes over a second of it). The opening window covers that wait; shortening it is a separate job.
## 70. Words big enough for the back of the hall, in every design

A live show on the church's 75-inch TV (4 December 2026) showed three things the tests had missed.

- **A library keeps its own copy of a look.** The Covenant and Anthem designs are saved inside your library the first time the app opens it. When a newer build made the verses bigger, your library still had the old, smaller copy, so the Bible window kept showing small verses. Now each build carries a number, `StarterPacks.HouseLookRevision`. When it goes up, `LibrarySeeder.RefreshHouseLooks` replaces the two house looks with the new designs. A small file beside the library, `windows-house-looks.txt`, holds a fingerprint (a SHA-256 hash) of each design as the app last saved it. If the design in your library no longer matches its fingerprint, someone edited it by hand, and it is left alone.
- **Verses in the thirds are bigger too.** In the house looks a verse is 84 pt full screen, 60 pt on the lower third and 50 pt on the side third, in a heavier weight (SemiBold or Bold, never Regular, which fades at 30 m). A longer verse turns the page rather than shrinking.
- **Short hymn lines stay whole.** "Thy kingdom come, O God," was a little too wide at full size, so it broke in two: "Thy kingdom / come, O God,". The house looks' lyrics now ask to keep each line whole (`KeepLinesWhole`), but only if shrinking to 72 % of the size is enough (`StarterPacks.HouseWholeLineFloor`; Covenant's 150 pt becomes no less than 108 pt, with capitals still about 6.5 cm tall). A line too long even at that size wraps at full size, as before. The rule is in `TextLayout.WholeLinesIfTheyFit`. Every other look, and every Mac look, is unchanged. The 72 % is a Windows-only setting on the screen text (`StyledText.WholeLineFloor`): it is never saved in a shared document.

- **One press of Next per slide.** In the original designs, the words on a lyric slide had an exit animation that waited for a click. The app counts every such click as a press of Next (`AnimationSequence.AdvanceCount`), so each press first blanked the screen and a second press reached the next slide. In Covenant and Anthem, the lyric and verse slide designs now have no exits at all (`StayingUntilTheNextSlide` in `StarterPacks.Worship.cs`): the slide transition changes the words. A first attempt removed only the words' exit, and the reference line then faded out right after it came in, because its exit had been chained to the words'. That is why every exit goes. Overlays keep their exits, so a name plate still leaves gracefully when you take it down.
- **Two translations side by side keep a verse whole when they can.** `ScriptureSlides.SideBySideScales` tries 75 %, then 68 %, then 60 % of the design's size, and the whole passage uses the largest size at which every verse fits its half. Before, John 3:16 in the KJV left "but have everlasting life." alone on a second slide. Section 71 says when the words do not shrink.

Tests: `HouseLookTests` (sizes, the refresh, an edited design kept) and `HouseLooksYorubaTests.AShortHymnLineShrinksALittleRatherThanBreakInTwo`.
Also `HouseLookTests.ALyricOrVerseSlideTakesOnePressOfNext`.

## 71. Four more things the Christmas run-through showed (4 December 2026)

A full Christmas-style show on the church TV found four faults. Each fix is small, and each one is a rule you can read in one place.

- **A finished video gets out of the way.** A video that plays once sits on the *Foreground Videos* layer, above the background. When it ended it stayed on its last frame, and an opener's last frame is black, so the next background was hidden until someone cleared Foreground Videos by hand. Now a play-once video fired from the Media bin fades away over its last second, and what is under it shows again. The rule is `FiredVideoEnding.Applied` in `Core/Scene/FiredVideoEnding.cs`: it gives the live cue the "fade to clear" ending that a video slide could already have (`Animation/MediaLooks.cs` does the fading). Nothing is saved to the media item, so a Mac sharing the library sees no change. Loops, background videos and pictures are left alone.
- **Two languages on a third stay readable.** On the lower third a verse is 60 pt, so side by side it is 45 pt. The side-by-side rule from section 70 then tried 68 % and 60 % to keep Isaiah 9:6 whole, which made the words 36 pt: nobody at the back could read them. `ScriptureSlides.SideBySideScalesFor` now lets only the full-screen design step down. On the lower third and the side third the words stay at 75 % and a long verse turns the page. And on any design, if no size keeps every verse whole, the words go back to the largest size, because the verse is cut whatever the size.
- **An animated name strap leaves the LIVE tag up.** Section 68's rule says an overlay going up takes down the overlays it would draw over, judged by the boxes of what each one draws. A motion template is one picture the size of the whole screen, clear everywhere except its strap. Judged by its box it covered everything, so it took the LIVE tag in the far corner down too. Now a picture counts only where it is not see-through. `MediaHub.DrawnPart` (`Rendering/MediaHub.DrawnPart.cs`) opens the picture small, and `OverlayCollisions.DrawnPartOf` finds the box around the pixels that have something in them. `OverlayCollisions.Drawn` then places that box on the slide the way the picture is drawn (fitted, filling or stretched). The strap still replaces another lower third, because they share the bottom of the screen.
- **A full verse stays clear of the LIVE tag.** The gallery's LIVE tags sit in the top left corner and end at y = 120. The house looks' full-screen verse box started at y = 120 too, so a verse in two languages that filled its box had its first line touching the tag. The box now starts at y = 160 (`StarterPacks.HouseVerseTop`). Five lines of an 84 pt verse still fit. Because the design changed, `HouseLookRevision` went up to 5, and section 70's refresh brings the new box into a library that never edited it.

Tests: `FiredVideoEndingTests`, the picture tests at the end of `OverlayCollisionsTests`, `ScriptureSlidesTests.OnAThirdSideBySideWordsNeverGoBelowThreeQuarters` and `SideBySideWordsStepDownToKeepAVerseWholeAndGoBackUpWhenItMustBeCutAnyway`, and `HouseLookTests.TheFullScreenVerseBoxStaysClearOfALiveTag`. The self-test checks the first and third in the real app (`SelfTest.Openers.cs`, `SelfTest.MotionTemplates.cs`).

## 72. Imported countdowns and mini-movies play once (8 December 2026)

Bought media comes in two sorts. **Motion backgrounds** are silent and made to loop behind the words. **Countdowns and mini-movies** are short films with sound that play once, in front, and then finish. Until now the Windows app imported every video as a looping background, so a mini-movie began again at the start when it ended. (The Mac does the opposite: every video plays once in front, and the operator switches backgrounds by hand.)

Now each video is sorted as it comes in. The rule is `MediaImportSorting.ForVideo` in `Core/Library/MediaImportSorting.cs`, and it asks three questions in order:

1. **What does the name say?** It reads the file's name first, then its folder's, then the folder above, and the nearest name that says something decides. Names are turned into plain words first, so `MW_ChristmasGlow_CountDown_HD` reads as "mw christmas glow count down hd". Words such as *countdown*, *mini-movie*, *film*, *intro*, *bumper*, *testimony* and *announcement* mean play once. *Loop*, *background*, *BG* and *longplay* mean background. Only whole words count, so "Introspection" is not "intro". When one name says both, the background word is believed ("Announcement Loop", "Film Grain Background"). The one exception is a countdown: "Countdown Loop" plays once, because a looping countdown would start again at zero.
2. **Can you hear it?** If no name says anything, a video you can hear plays once. The import already opens each file with Windows' own decoders to check it will play (`LibraryStore.Prober`). Now it also *listens*: `MediaImportProbe.SoundIsHeard` reads half a second of sound at five moments spread through the file (a film can start quietly) and asks whether any of it is louder than near-silence (`HeardLevel`, about −50 dB). If the PC can't decode the sound at all, nobody listened, and the rule falls back on "it has a sound track". This matters because many backgrounds carry a sound track of pure silence, which video tools add on their own. Windows' own video maker does it too, and the first self-test run caught exactly that: a silent background came in as play-once. A track of silence now counts as no sound.
3. Otherwise it is a **looping background**, as before.

`MediaImporting.AddMedia` uses the rule only when the caller hasn't said what the video is. The motion-background maker, the opener maker and the PowerPoint import still say so themselves. A background loops and a film plays once (section 73 adds a third sort, the light overlay, which loops in front). The import's notice names the ones that will play once, for example "Imported 3 of 3 files — 2 set to play once in front (a countdown, a mini-movie)", and the bin labels them **Video** instead of **Loop**. If the guess is wrong, right-click the tile and choose **Switch to Background** and **Loop**. Combined with section 71's fade, a mini-movie fired from the bin plays once, fades away, and leaves the background showing.

Nothing new is written to the library documents: `Classification` and `Loops` were always there, so a Mac reading the library sees ordinary media items.

Tests: `MediaImportSortingTests`, and `MediaImportProbeTests.ASoundTrackOfSilenceIsNotHeardButATuneIs`, which makes real MP4s with a silent track, a tune and no track at all. The self-test imports a silent video (it must arrive as a looping background), the same file renamed "Christmas Countdown" (it must play once, and the notice must say why), and a video with sound (`SelfTest.cs` `VideoCheck`, `SelfTest.Sound.cs`).

## 73. Light that adds to the picture: blend modes (8 December 2026)

Light leaks, lens flares, film burns, sparkles and particle clips are filmed **on black**. They are meant to be laid over another picture so that only their light shows. Shown normally, the black covers everything under it. Paper and grunge textures are the opposite: filmed **on white**, meant to darken what's under them. Editors call these *blend modes*.

The shared slide format already had them (`blendMode` on a slide object: normal, multiply, screen, add), and the Mac draws them. The Windows app read the setting but always drew "normal", so a Mac slide with a screen-blended flare showed a black box here. Now:

- **The renderer draws them.** `Rendering/BlendEffect.cs` is a small pixel shader on the outermost layer of an item, so it acts after the item's own effects, blur and opacity. WPF has no blend modes, but it always mixes a picture onto what's under it the same way: *result = picture + under × (1 − picture's alpha)*, with colours already multiplied by their alpha. So the shader only chooses the alpha it hands on:
  - **Add**: alpha 0, so the result is picture + under, exactly.
  - **Screen**: alpha = the darkest of red, green and blue. True Screen is picture + under × (1 − picture), worked out separately for red, green and blue. One alpha can't do that for every colour. This choice is exact for white and grey light and for pure colours. For mixed colours such as an orange light leak it comes out a little brighter than the Mac, somewhere between Screen and Add. It can never darken what's under it, which is the point of Screen.
  - **Multiply**: no colour, and alpha reduced by the picture's brightness. Under a solid picture the result is under × brightness; where the picture is see-through, nothing changes. It darkens but cannot tint, so it is exact for black, white and grey (paper, film grain) and wrong for colour. For that reason it is only used on pictures and videos. A coloured Multiply shape on a Mac slide is still drawn Normal here, as before.

  A blended item has to have something solid under it. Exported with a see-through background, Add and Screen light has nothing to add to.

  It's a ps_2_0 shader, so software drawing does it too: thumbnails, recordings and the self-test's pictures.
- **A media item can have one.** The media editor has a new **Blend** choice beside Fit and Zoom: Normal, Screen, Add or Multiply. The editor's own preview shows the picture without the blend (there is nothing under it there); the blend shows on the outputs. Transcoding a video keeps its look. It's kept in the item's Windows look (`MediaLook.Blend`, section 49's extras), not in the shared item, so a Mac sees an ordinary media item. `MediaDressing` puts it on the picture wherever the item is shown: as a background, as a video fired from the bin, or behind a slide.
- **Imports set it.** Section 72's sorting now also knows light filmed on black. Light leaks, flares, film burns, sparkles and anything called an "overlay" come in set to **Screen**. Particles, stars and snowfall are left alone, because churches use those as full backgrounds as often as overlays; set their Blend by hand in the media editor. Transitions, film burns and flares play once. Other overlays loop on the Foreground Videos layer: in front of the background, under the words. Normally a new slide sweeps foreground media away, as on the Mac. A looping video you fired by hand onto that layer is now spared (`ShowState.SweepsOnSlideFire`), so the overlay stays through a whole song until you replace it or press Clear Media. `AddMedia` saves the Screen look itself, so a ProPresenter or notes import gets it too. When a blended item dissolves in over another, the old one fades out (`SceneTransitionEngine`), because light that adds never covers what it replaces. Grids, gradients, topographic patterns and paper textures count as backgrounds, even inside a folder called "transitions". The notice says how many were set to Screen.

So a church can lay sparkles over a Christmas background, or run a light-leak flash between songs, and the words stay on top.

Tests: `MediaDressingTests.ABlendOnlySetsTheBlendAndKeepsThePictureWhereItWas`, the blend round trip in `ALookIsKeptBesideTheLibraryAndDroppedWhenTheFileChanges`, the light and transition cases in `MediaImportSortingTests`, `ShowStateTests` for the overlay that stays, and `SceneTransitionEngineTests` for the dissolve. The self-test draws a flare-like picture with Screen over a coloured background and checks the pixels (`SelfTest.Looks.cs`).

## 74. Preview first: check it on the laptop, then Take (20 December 2026)

Normally one click on a slide or a media tile puts it on the screens at once. That is fast, but a volunteer has no chance to check a video before the congregation sees it. OpenLP has a preview step, and now this app has one too. It is a Windows addition; the Mac has no such step.

Under the live preview there is a **Preview first** tick box. With it on:

1. **A click cues.** The slide or media item appears in a **NEXT UP** box under the live preview, with an amber outline, and its tile gets the same amber outline. Nothing changes on the TV. A video plays in the box, without sound, so it can be watched before anyone else sees it.
2. **Take shows it.** Press the **Take** button, or Space, Enter or the right arrow, or click the same tile a second time. It goes to the screens exactly as a plain click would have.
3. **Cancel** empties the box. Clicking something else swaps what waits.

With nothing waiting, Space and the arrows move through the slides as they always did. So a volunteer can click a song's first slide, check it, press Space, and keep pressing Space.

How it is built:

- **`ViewModels/MainViewModel.Cue.cs`** holds the whole idea. `Cued` is a small record (`ShowCue`) saying what waits: for media, its id; for a slide, the presentation, the arrangement, the place in it and the service row it was clicked in. That is everything the ordinary `Fire` needs, so `TakeCue()` just calls `FireMedia` or `Fire`. There is no second way of showing things, which is why a taken slide behaves exactly like a clicked one (its actions, its transition, its timer). The slide is found again by its id, in case the song was edited while it waited.
- **The clicks.** `SlideClicked`, `MediaClicked` and the continuous view's `FireContinuous` and `FireContinuousRow` (a picture or video row's card) ask `CuesClicks` (the switch is on and we are not editing) and cue instead of firing. A cued media row remembers its row, so Take fires it as that row, with the row's preset and auto-advance. `Next` asks `TakeCue()` first and only steps on if nothing was waiting. Right-click › **Go live**, a double-click on a service row, MIDI, the remote and the Local API still show things straight away, and none of them ever takes what is waiting: that is the operator's call.
- **The box** is `Views/Operator/CuePanel.cs`, a small control built in code and placed in both the main window and Volunteer Mode. Its picture is a `SceneView` with the playback scope `"cue"`. Scopes keep players apart (a player's key is "scope:item:media"), so the video in the box is a different player from the one the TV will use, and it is created not audible: muted, and never handed to the app's sound engine (`MediaHub.IsSilent` lets the self-test prove that).
- **The switch** is saved in this PC's settings (`AppSettings.PreviewFirst`), not in the library, so each laptop keeps its own choice and a Mac sees nothing new.

Going into Edit, or switching Preview first off, empties the box. The Bible window, overlays, alerts and music rows are not cued: they still act on the click.

Tests: the self-test's `Cue` section (`Infrastructure/SelfTest.Cue.cs`, pictures `12-cue-…`) clicks a slide and a video with the switch on, checks nothing reaches the screens, checks the video plays silently, then takes each one three ways.

## 75. The corner logo: church logos taking turns (20 December 2026)

Television channels keep a small logo in a corner of the picture. **Overlays › Corner logo…** does the same for the church: one logo, or several that take turns. One leaves, the next arrives, each with a short animation, and while a logo stays it swells and settles gently, like breathing. The Mac has no twin for this.

Using it:

1. Open **Overlays › Corner logo…** and press **Add logo pictures…**. Each picture goes into the media library like any other.
2. Leave **Cut out a white background** ticked. Most logos are drawn on a white page, and that white square would cover the video. The app cuts round the logo like a sticker and leaves a thin white edge, so dark lettering still reads on a dark picture. A picture that is already see-through, or a photo, is left alone.
3. Choose the corner, the size, how long each stays, how it arrives (Spin, Zoom, Slide or Fade) and what sits behind it (nothing, a white card or a dark glass card). The small picture at the top of the window plays each change straight away; the real screens follow a third of a second after you stop.
4. Tick **Show the logo on the screens**.

**Clear (F1) and F4 leave the logo up.** It is not one of the overlays in the bin. Only its own switch takes it off.

**Where it sits.** The app draws its picture in layers (section 11). The logo is on the Overlays layer: above the background, any video and the words, below an alert. So it is over whatever video is playing. A **key feed** (section 62) keeps the Overlays layer, so a video switcher lays the logo over the camera as well.

How it is built:

- **`Core/Branding/CornerLogo.cs`** holds the idea, with no windows in it.
  - `CornerLogoSettings` is the list of logo pictures (their media ids) and the choices above. `Tidied()` keeps every number in range.
  - `CornerLogos.Frame` works out where the logo goes: its height is a share of the screen's height, its width follows the picture's shape, and it is tucked into its corner.
  - `CornerLogos.Overlay` builds an ordinary **overlay** (section 11) in memory: a picture object, an optional card behind it, and animation steps. An *In* step brings it on, *Emphasis* steps are the breaths, and an *Out* step takes it off. Spin uses a custom start (`FromObject`): the logo starts edge-on, small and tipped, and the engine turns it to face you.
  - Because it is a real overlay, the animation engine, every output, NDI and the key feed draw it with no new drawing code.
- **`Core/Scene/ShowState.CornerLogo.cs`** holds what is up. It is kept apart from the live overlays on purpose, which is why Clear leaves it alone. `ShowCornerLogo` tells the logo that is up to leave and starts the new one at the moment the old one has gone, so two logos are never on top of each other. `SweepCornerLogos` forgets a logo once it has finished leaving. It is separate from `SweepFinishedExits` because the app treats that one as "a cue has ended" and, for example, cancels an auto-advance timer.
- **`Core/Branding/StickerCutout.cs`** is the cut-out. It works on plain bytes, so a test needs no picture library.
  1. Every dot that is not near-white is *ink*.
  2. The ink is grown outwards and then pulled back a little, which closes small gaps (between letters, say) and leaves the outline a short way outside the ink.
  3. Whatever the page's border cannot reach is *inside* and is kept as it was, including the white middle of a badge.
  4. The outside becomes see-through, with a soft edge.
  
  "How far is each dot from the ink" is found in two sweeps over the picture, a trick called a *chamfer distance*.
- **`Rendering/LogoCutouts.cs`** is the Windows half: open the picture, hand the bytes over, save a PNG (the picture format that can be see-through).
- **`ViewModels/MainViewModel.CornerLogo.cs`** is the switch and the timer. Each tick, `RollCornerLogo` asks for the next picture's turn.
- **`Views/CornerLogoWindow.cs`** is the form. Its sample picture uses a throwaway `ShowState`, so what you see there is built exactly as the screens build it.

**Where the settings live.** In the library folder as a Windows extra, `Windows extras/corner-logo/settings.json` (the same place as the media looks in section 72). A Mac ignores that folder, and nothing is added to the shared documents. Settings never touched are no file at all.

**Cost.** While a logo is up the screens redraw every frame, as they do for a ticker. That has not been measured on the church laptop.

**With a video switcher (ATEM).** There are two ways to use the app with cameras, and both work.

- *The laptop as one of the switcher's sources.* The switcher shows either the laptop or a camera. Nothing special is needed: the app does not know the switcher is there.
- *Words and logo over the camera.* Add a second screen for the switcher and make it a **key feed** (section 62): the words, overlays and the corner logo over black or green, with the backgrounds and videos left out. The switcher's keyer makes that colour see-through and lays the rest over the camera. The TV in the room is not changed and still shows the backgrounds.

The key feed's pictures are checked dot by dot in the self-test. It has not been tried on a real ATEM.

Tests: `tests/MxU.Slides.Core.Tests/Branding/` (where the logo sits, the steps each motion makes, Clear leaving it up, the next logo waiting for the last to go, a key feed keeping it, and the cut-out on a made-up ring). The self-test's `CornerLogo` section (`Infrastructure/SelfTest.CornerLogo.cs`, pictures `13-logo-…`) adds two made-up logos, one on a white page, switches the logo on over a background, and checks the dots a TV screen and a green key feed were really sent.

## 76. One press of Next per slide, in every look (20 December 2026)

While writing the volunteer training, we walked every step in the app. In the default look (Clean Geometric) and most of the others, each lyric slide took **two** presses of Next. The first press played the words' exit and left the TV blank; the label above the preview said "build 1 of 1". The second press brought the next slide. The Mac does the same, on purpose: its designs let the words leave on a click. Section 70 had already removed that click from Covenant and Anthem. Now every look works that way.

- **New designs.** Both theme builders (`StarterPacks.cs` for the Mac's four looks, `StarterPacks.Worship.cs` for the rest) run every slide through `StarterPacks.StayingUntilTheNextSlide`. On a slide whose name starts with "Lyrics" or "Verse", it takes away every exit and its place in the order. The words still arrive with the look's motion. The slide transition takes them away when the next slide comes.
- **Libraries that already exist.** A library keeps its own copy of each look (section 70). So `LibrarySeeder.OnePressWords` runs once per library. It removes those exits from the saved looks and keeps every other edit, such as a renamed look or a changed colour. A small file beside the library, `windows-one-press.txt`, records that this has been done. If you later add an exit back by hand, it stays.
- **Overlays keep their exits.** A lyric or verse lower third used as an overlay still leaves smoothly when you take it down.
- **The shared files are the Mac's format.** Nothing new is written into them: a slide design simply has fewer animation steps. A Mac opening the same library sees words that change with the slide transition.

Tests: `HouseLookTests.EveryLooksLyricAndVerseSlidesTakeOnePressOfNext` and `OnePressWordsTests`. The self-test now checks that one press of Next on Amazing Grace moves straight from Verse 1 to the next slide.

## 77. The Service builder and advanced motion (21 December 2026)

**What it is for.** Give the app the church's order of programme, and it builds the whole service
the way an experienced operator would: the countdown, the opener, the welcome card, praise and
worship, hymns, Bible readings, the sermon slides, the offering, announcements and the fillers in
between. It also prints a **cue sheet**: one line per moment saying what the room sees and what the
operator does. Open it from **Service builder…** on the toolbar.

**The four steps, and why there are four.**

1. **Read.** `ProgrammeReader` turns each line of the programme into a *moment* ("Praise",
   "Ìwàásù", "Hymn 245", "Bible reading: John 1:1-14 – Bro. Ade"). It knows Yoruba words, times as a
   church writes them, and Word tables. Prayer request lists are never read or sent anywhere
   (`PrayerPrivacy`).
2. **Design.** `ServiceDesigner` is plain rules with no AI and no internet, so it gives the same
   answer every time. For each moment it picks content (a library song, a hymn, a Bible passage,
   the preacher's notes), a background, a name strap and an opener. A song the library doesn't
   have is marked **Needs lyrics**: the builder never invents lyrics or scripture.
3. **Review.** A person checks the table and can change any choice. **Design with AI** is
   optional: it only *suggests* changes from the same lists of choices, and every answer is checked
   before it is used. The app works fully without it.
4. **Build.** Only now is anything saved: a service named "Sunday Service · 27 Dec 2026", the
   decks, the made videos (they are made in the background, and never while the show is live), and
   the cue sheet. Building again for the same date replaces the old build in place; it doesn't make
   duplicates.

Splitting thinking (steps 1–2) from doing (step 4) is the main idea: the thinking parts are pure
functions you can test without a window, and nothing touches the library until a person has said
yes.

**One place picks every opener.** `OpenerChoices.For(moment, style, ask)` in
`MxU.Slides.Assistant/Builder/OpenerChoices.cs` decides which opener each moment gets. The welcome
gets a Cinematic Welcome card, the sermon a Sermon title card with the preacher and passage, the
offering a quiet giving loop, announcements the Vibrant look, and carols, Easter and harvest get
their season's colours. Change that one function and every build changes with it.

**Advanced motion.** The openers learned to move like a produced video (Phase 19B). Every effect is
still worked out from the time alone (section 61), so the preview and the final video can't
disagree:

- `Easing.cs`: springs that overshoot and settle, and the curves designers use in After Effects.
- `KineticText.cs`: words or letters that arrive one after another. Yoruba accents stay on their
  letters.
- `OpenerCamera.cs`: a slow push in, with the words moving more than the background, which reads as
  depth.
- `Particles.cs`: bokeh, embers, snow and dust from a seeded sequence, so a loop has no seam.
- `DateChip.cs`: the calendar block on announcement cards. It reads "Saturday 9 January", and
  knows "Mark 4" is not a date.
- New kinds: Welcome, Sermon title, Event and Offering. New looks: Cinematic and Vibrant. Five new
  motion templates: Speaker Strap, Sermon Point, Announcement Card, Offering and Welcome.

**Things to know.**

- Making a video still takes longer than playing it (about 1–1.5 seconds of work for each second).
  Build the day before, not during the service.
- The motion library folder must be a folder synced to the laptop (Google Drive for desktop, set to
  "available offline"). Files that are online-only are skipped, not downloaded.
- A Yoruba title in the Bold or Minimal look borrows a Windows font for its letters, because those
  fonts have no Ọ. The other looks are fine.

The walkthroughs are [phase19/service-builder.md](phase19/service-builder.md) and
[phase19/advanced-motion.md](phase19/advanced-motion.md).

## 78. Whisper: better ears for the scripture listener (21 December 2026)

**Why.** Windows' own recognizer struggles with real preaching: accents, pace, a congregation in the
background, and numbers ("John 316"). **Whisper** is a speech model that is far better at all of these,
and it runs entirely on this laptop. No sound ever leaves the PC, which is the church's rule for
sermon audio.

**How to switch it on.** Next to **Listen** in the Bible window, pick **Whisper (more accurate)**
instead of **Windows (built in)**. It needs the model file `ggml-small.en.bin` (about 465 MB,
downloaded once). The app looks for it in a `Models` folder beside `MxUSlides.exe`, or wherever
**Settings › Assistant › Speech** points. Without the file, Whisper is greyed out and says why.

**How it works.**
- It runs inside the same separate listening process as before (`--speech-worker`), so a crash or
  freeze never touches the show. If Whisper can't start, Windows' recognizer takes over and the strip
  says why in amber.
- `Spotting/WhisperChunks.cs` cuts the sound into pieces of 2–8 seconds at natural pauses, skips
  silence, and joins the words back up. It holds back the last few words at a cut, so "John 3…" isn't
  offered before "…16" has been heard.
- Whisper is given a list of Bible book names to help it spell "Habakkuk" and "Philippians".
- It costs about a third of a second of work per second of speech on this laptop's processor (no
  graphics card needed).

**Limits.** The small.en model understands English only, so a passage read out in Yoruba won't be
spotted. It has only been tried with Windows' synthetic voice: try it with a real preacher, a real
microphone and the hall's echo before relying on it. Windows stays the default until then.

The walkthrough is [phase20/whisper.md](phase20/whisper.md).

## 79. Updates from inside the app (21 December 2026)

**Why.** The app changes quickly, and the church laptop shouldn't need someone with a terminal each time. So the app now finds new versions, downloads them and installs them itself. A person always says "go", and never during a service.

**What you see.** When a new version is out, a slim bar appears at the top: *Update available · What's new · Update now · Later*. **Help › Check for Updates…** checks at once. After an update, **Help › Go Back to the Previous Version** undoes it. **Settings › About** shows the version and the "check automatically" box.

**Where versions come from.** Releases on the church's fork on GitHub, tagged `win-v<version>` (for example `win-v2026.12.22.1`). Each has the zip and a small `update.json` giving the version, the zip's exact size, its SHA-256 fingerprint and a few lines of "what's new". The lead makes a release on the laptop with `scripts/release.ps1`. It refuses unless the code is clean and pushed, runs the unit tests, publishes with the version stamped in (`publish.ps1 -Version`), writes `update.json`, and only creates the release when given `-Publish`.

**Safe by design** (`src/MxU.Slides.Core/Updates/`, unit tested without WPF):
- *Never mid-service* (`UpdateRules`): Update now is refused while anything is on an output or a recording or stream runs. On Sunday 06:00–14:00 it asks first.
- *Only the real file* (`ReleaseFeed`, `UpdateClient`): HTTPS from github.com and *.githubusercontent.com only, every redirect checked by hand, and the zip's size and fingerprint checked before anything is touched. A wrong one is deleted.
- *Library first*: a `.mxubackup` is made before the download.
- *The swap* (`UpdateApplier`, `UpdateRun`): the app copies itself to the Updates folder and starts that copy with `--apply-update`, then closes normally. The copy waits for it to close, renames the install to `MxU Slides.previous`, moves the new one in, and carries across anything the old install had that the new one doesn't, such as Whisper's `Models` folder.
- *Rollback*: if the new version doesn't write its "started OK" marker within 90 seconds, or crashes, the old one is put back and restarted, and it says so.

**Limits.** Only the copy installed by `install.ps1` updates itself; one run from a Desktop folder shows the bar but sends you to the release page. The first in-app update needs one manual install of a version that has the updater. It has not yet been tried against a real GitHub release. The walkthrough is [phase21/updates.md](phase21/updates.md).

## 80. Follow the sermon and the Quote look (21 December 2026)

**What.** Whisper (section 78) now hears the preacher well, so the app can follow the sermon. When the preacher reaches one of the points in their notes, that point's slide flashes amber and waits in **Next up**: "Point 2 heard · Enter shows it". The operator presses Enter. Without notes, it listens for the phrases preachers use to mark a point ("my first point", "secondly", "write this down", "say it with me") and offers the next sentence as a draft card with Use, Edit, Distil and Dismiss.

**The three rules hold** (section 57). It never shows a point by itself unless the experimental **Show by itself when sure** box is ticked, and even then only on a strong match, never twice in 20 seconds, and never over a video, song or Bible passage (`Following/AutoShow.cs`). Recognising a point uses no AI and no internet. It uses the same listener as Listen for scripture, so there is never a second microphone stream.

**How a point is recognised** (`MxU.Slides.Assistant/Following/`). `SermonWords` tidies words (lower case, light stemming, "honour" meets Whisper's "honor", numbers like "secondly"). `PointMatcher` scores every point not yet shown against the last 30 seconds of speech: 70% from its key words (a word only one point uses counts more), 30% from how many come in the same order (a *longest common subsequence*). "Point two" said aloud offers point two at once. Guards keep everyday talk out: at least three key words, a score of 0.6, and a clear lead over the next point. The score is written to the log, never shown as a number.

**Succinct but deep.** `AsSaid` trims the preacher's own words into one quotable line: fillers out ("you know", "amen"), repeats kept once, one clause of 6–14 words (never over 18), a full stop, and one word picked for gold, preferring the Kingdom words a line is built on. **Distil** (`PointDistil`) is optional: it sends only that point's text, removes prayer names first, describes the house style without naming any real preacher, and rejects an answer that adds ideas the preacher didn't say.

**The Quote look** (`Core/Sermon/QuoteCards.cs`): one large serif line (DM Serif Display; Montserrat for Yoruba lines with under-dots, which that serif font lacks), one word in gold, a small-capitals label and a thin gold rule above, and the preacher and passage small beneath. Full screen and lower third. The phrases rise in and the gold word comes into focus last, in about 1.4 seconds. It is an ordinary slide built from types the Mac already has, so a Mac can open it. **Make Slides** has a "Points and quotes as Quote cards" box.

**Limits.** About 4–9 seconds from a spoken point to the flash. English only. Tried only with Windows' synthetic voice reading a made-up sermon, where all five points were caught in order and nothing flagged falsely. Try it on a recording of a real sermon before a Sunday. The walkthrough is [phase22/follow-sermon.md](phase22/follow-sermon.md).

## 81. The stream output (21 December 2026)

**Why.** The hall and the live stream want different pictures. In the hall a song fills the TV with its moving background; on the stream, people want to see the worship leader with the words along the bottom. So the laptop now makes a second picture just for the stream and sends it by HDMI to the ATEM, which lays it over the camera.

**How the key works.** The stream screen draws the words over **pure blue** (0, 0, 255). The ATEM's chroma key makes that blue see-through, so only the words remain over the camera. Blue is the default because green may be in the church's logo or clothing; Green and Black (a luma key) are the other choices.

**The rules** (`Core/Outputs/OutputConfiguration.Stream.cs`): each kind of item has a default place on the stream. Songs go at the bottom, Bible readings on the side, names and sermon points at the bottom, announcements and videos full screen (never keyed, or they'd be full of holes), prayer as camera only, and the logo in a corner. The church screens keep the full design unless someone picks Plain or Hidden. Volunteers change these with **picture cards** rather than settings.

**Clean edges.** A chroma key turns anything half-way between the key colour and the graphics into blue-tinted mush over the camera. So over blue or green, the designs' soft bands are left out and the words stand on a **solid near-black panel**, with square corners on whole pixels (`StreamTreatments.Solidify`). Every pixel is either pure key colour or solid graphics, and a self-test check (`CleanEdges`) scans for any that aren't.

**What volunteers see.** A small **Stream strip** under the live preview shows a thumbnail of the stream, **Stream graphics On/Off**, **Clear stream**, **Logo**, and one sentence saying what songs do. Every item gets a **Both / Church / Stream** chip, so a name strap can go on the stream only. The tech person runs a four-step **Set up the stream…** wizard once. If the ATEM is added under Production, the app can put the key on air when the stream has something to show. It never switches cameras. ON AIR lights only when the ATEM itself reports the key on air (its `KeOn` message).

**Limits.** Never tried on a real ATEM: the key quality on blue and the `KeOn` byte layout are tested only against the simulator. Panels cover the whole text box, so a lyric bar is wider than its words. Edges can blend for a moment while words animate in. The walkthrough is [phase23/stream-output.md](phase23/stream-output.md).

## 82. The midnight countdown (22 December 2026)

A countdown film is only right if it reaches zero at midnight, not five minutes after someone clicked it. **Media › Midnight countdown…** does that. You choose the film, read when it lands ("Midnight at the end of Thursday 31 December 2026. The film starts at 11:55:00 PM"), and press **Get ready for midnight**. The volunteer's page is [phase28-countdown-for-volunteers.md](phase28-countdown-for-volunteers.md).

**The one idea.** The app never asks "how long has the film been playing?" About ten times a second it asks "how long until midnight?", and works out where the film ought to be: *film position = 300 − seconds left* (this film's own zero is at 5:00). Starting late, a crash, a pause, a laptop that slept and a corrected clock then all need the same answer, so there is only one piece of code to get right.

- **`Core/Countdown/CountdownPlan.cs`** holds the plan (film, date and time, where the film's zero is) and `At(...)`, which turns a time into *waiting*, *playing*, *after zero* or *finished*. The time is kept as London wall time with its zone, so a PC set to another zone still lands right. The seconds left never go below nothing.
- **`Core/Countdown/CountdownRun.cs`** is the minder. Each `Tick` is given the clock and what the film's player is doing, and answers: put it up, move it to here, set it playing, or cover it.
  - It moves the film only when it is more than 0.2 seconds out, and at most every two seconds. A move takes a moment to happen, so it measures that and aims ahead next time.
  - It never aims past zero before zero, so the year can't show early.
  - Once zero has come it uses a clock that only goes forward. If Windows puts the PC's clock back a second later, the new year isn't counted down twice.
- **`Core/Countdown/CountdownCard.cs`** is the backup: plain large numbers on ivory, then 2027 and HAPPY NEW YEAR. It covers the screen when the film is missing, won't open, or has stopped moving for a second and a half. The film gets the screen back when it is running on time again.
- **`ViewModels/MainViewModel.Countdown.cs`** reads the clocks and the player and does what the minder says. It fires the film like any other video, but with no ending set, so the last picture stays up instead of going black.
- **`Views/CountdownWindow.cs`** is the form, and **`Views/CountdownBanner.cs`** the bar across the top. Volunteer Mode swaps the whole window's content, so it has a bar of its own.

**The operator always wins.** Stop, a Clear, a slide or another video takes the countdown off and it does not come back by itself. **Put it back** joins again at the right place. A crash is different: nobody chose that, so opening the app again carries on by itself.

**Practice** is the same code with a pretend deadline a few seconds or minutes away, and a PRACTICE label on the screens. It never saves anything, and it gives way if the real countdown falls due.

The plan is in this PC's `settings.json` (`AppSettings.Countdown.cs`), never in the library, so a Mac sharing the library is not affected. For the last twelve hours before it lands, the app also keeps the PC from going to sleep.

Tests: `tests/MxU.Slides.Core.Tests/Countdown/` runs pretend evenings with a pretend clock. The self-test's `Countdown` section plays a film on a stand-in screen. Give it the real one with `$env:MXU_SLIDES_TEST_COUNTDOWN = 'path to the film'`; without that it makes a plain 32-second one.

## 83. The Bible trivia countdown (25 December 2026)

**Media › Bible trivia…** counts down to the service with simple Bible questions. Each question has about 27 seconds: four answers, a line that runs out, then the wrong answers fade and the verse appears. The last minute is the time on its own with "Welcome to church". At zero the welcome stays up, or a film you chose (your opener) plays.

**The one idea** is the same as the midnight countdown's: nothing counts. Ten times a second the app asks "how long until the service?", and `TriviaPlan.At(secondsLeft)` answers with the question that should be up and how far into it we are. So starting late, or reopening the app, joins at the right place.

- `Core/Trivia/TriviaPlan.cs` is the timing. The questions share the time before the last minute exactly.
- `Core/Trivia/TriviaQuestions.cs` holds 40 questions. A test looks up every quoted verse in the KJV built into the app. Your own questions come first; each week starts where the last one stopped.
- `Core/Trivia/TriviaCards.cs` draws them as ordinary overlays, so the engine's own animations do the moving. A question that is joined part-way is simply fired "in the past".
- `ViewModels/MainViewModel.Trivia.cs` puts cards up and takes them down. A slide going live, a Clear or Stop always wins.

## 84. Flowing lyrics (25 December 2026)

The **Lyrics** button under the slides chooses how songs look on the church screens: slide by slide, **Scrolling**, **Floating** or **Zoom**. You run the song exactly as before. One song can have its own style, from the same menu or with a line in a slide's notes: `look: column`, `look: space`, `look: tunnel` or `look: slides`. The stream's lower thirds and the stage screen are not changed.

The design is Josh Nassar's Worship Lyrics for ProPresenter ([notice](THIRD-PARTY-NOTICES.md)). That one draws a web page and sends it back over NDI. Here the app's own engine draws it, so there is no second program and no delay.

**The one idea.** Usually each slide replaces the last. Here the slide layer holds *every line of the song at once*, and one number says where in the song the picture is. Pressing Next slides that number from 3 to 4. `LyricsLayout.Pose(line, number)` says where each line stands for any number, even 3.4. A jump back to the chorus, or a press in the middle of a move, is only a new start and end, so nothing ever jumps.

**One line to sing.** The line being sung is always at least twice the size of any other, as well as brighter, so the church never reads the wrong one. `WaitingSize` in `LyricsFlow.cs` is that rule, and a test checks all three styles against it.

- `Core/Flowing/LyricsFlow.cs`: the lines, the moving number (`LyricsTrack`) and the three styles.
- `Core/Scene/ShowState.LyricsFlow.cs`: puts the lines on the slide layer. The lines keep the same ids from slide to slide, which is how the transition engine knows not to dissolve them.
- The words are drawn once and then only moved, scaled and faded, so it stays smooth.

## Things to try, to learn by doing

1. **Add a section name.** Make "Spontaneous" a recognised label. In `Lyrics/Reflow.cs`, add it to the list of names just above `LabelPattern`, then add a test in `ReflowTests.cs` and run `dotnet test`.
2. **Change the default transition time.** Find `TransitionSeconds` in `Infrastructure/AppSettings.cs`.
3. **Change a keyboard shortcut.** Open **Screens & Settings › Keyboard Shortcuts…** and give Clear Slide the key B, ProPresenter-style. Then read how it works: the commands and their default keys are in `Core/Control/KeyboardControl.cs`, and `Views/MainWindow.Keys.cs` runs them (section 51).
4. **Make a stage layout.** Copy `CurrentAndNext` in `Stage/ConfidenceLayoutTemplate.cs`, move the boxes, and add it to `WorkspaceStarters`. It appears in the Stage menu on a new library.
5. **Script the show.** Turn on the Local API, then write a PowerShell loop that calls `POST /v1/show/advance` with `{"steps":1,"settled":true}` every 5 seconds: an instant announcement loop.
6. **Slow an animation down.** In `Library/StarterPacks.cs`, find `TextIn` and double its duration. Delete `starter-revision.txt` in your *test* library so the themes are rebuilt, then fire a lyric slide.
7. **Record a timeline.** Open a song, press **Timeline › Record**, and click through the slides while you sing it in your head. Press ▶ and watch it run itself. Then look at the cues it wrote: open the song's JSON in your *test* library and find `timelines`.
8. **Give the stream a lower third.** Add a screen, set its Look to a starter theme and *Just "Lyrics (Lower Third)"*, then make a stream preset that sends that screen (section 35). The stream gets lyrics along the bottom while the projector keeps the full-screen design.
9. **Follow an upstream change.** When MxU changes a Swift file, find its C# twin in [PORTING.md](PORTING.md), compare the two, and port the change.
10. **See a Windows extra at work.** In your *test* library, give a slide a Push transition. Open its presentation's JSON: the slide says Dissolve. Then look in `Windows extras/slide transitions/` for the file named after the slide's id: that's where the Push is (section 41).
11. **Teach the Bible a nickname.** Make `Revs` mean Revelation. Find the book names in `Core/Scripture/BibleBooks.cs`, add it, and add a case to `PassageReferenceTests.cs`.
12. **Run the show from your phone.** Turn on the Local API, open the address Settings shows on your phone (same Wi-Fi), pair with the code, and press Next (section 45).
13. **Watch undo merge.** Read `JsonMergeTests.cs` beside `Core/Undo/JsonMerge.cs`. Then, in your *test* library, rename a slide in the main window, retype an overlay in the overlay editor, and press Ctrl+Z in each window: each undoes only its own edit (section 48).
14. **Read a one-line rule.** `ScheduledBackup.Due` in `Core/Library/BackupFiles.cs` is the whole "once after each 3 AM, catching up a missed night" rule (section 50).
15. **See what a Mac gets from a motion template.** Add a lower third from **Overlays › Motion templates…**, then open its overlay's JSON in your *test* library: one media object pointing at a PNG. The rest is in `Windows extras/motion template uses/` (section 53).
16. **Follow a video mark.** Open `VideoMarksTests.cs` and find a test where a seek fires nothing. Then read `VideoMarks.Crossed` (section 56).
17. **See the assistant refuse a changed word.** Open `tests/MxU.Slides.Assistant.Tests/BeforeSundayTests.cs` and find `AReplyThatChangesAddsOrMovesAWordIsRejected`. Then read `LyricsCleanup.Read` (section 58). No API key is needed: the tests use the stand-in server.
18. **Teach the spotter a phrase.** Read `SpottingTests.cs` beside `Spotting/SpokenScripture.cs`. Its first test has a list of `[InlineData(...)]` lines: what was said, and the reference expected. Add a line for a reference said a new way, such as "Psalm twenty three verse one", and see whether it passes (section 59).
19. **Read a bulletin with no AI.** Open **Assistant › Order of service**, paste five lines with a time on each, and press **Read it**. Then find the rules in `ServicePlanReader.cs` (section 60).
20. **Make a countdown.** **Media › Make an opener…**, Countdown, look Bold. Drag the preview's slider to the end. Then read `CountdownText` in `Core/Openers/OpenerPlan.cs` and find out why it rounds up (section 61).
21. **Watch the seam.** Read the test `AnAnnouncementLoopHasNoSeam` in `tests/MxU.Slides.Core.Tests/Openers/OpenerTests.cs`. Then add a look: add a line to `OpenerLooks.All`, and the tests that run over every look check yours too.
22. **Call something a background.** Read `BackgroundsAreTheBackdropAndAnythingCoveringTheCanvas` in `tests/MxU.Slides.Core.Tests/Outputs/KeyFeedTests.cs`, then `KeyFeeds.IsBackground`. Would a box covering the left half of the slide be dropped from a key feed? Add an `Assert` line that says what you expect and run the test (section 62).
23. **Break a song on purpose.** Open `src/MxU.Slides.OpenLpImport/Testing/OpenLpSampleData.cs` and add a song whose verse order names a verse it does not have. Run `dotnet test --project tests/MxU.Slides.OpenLpImport.Tests` and see which test notices. Then read `ApplyVerseOrder` in `OpenLpSongMapper.cs` (section 63).
24. **Read a programme with no AI.** Open `tests/MxU.Slides.Assistant.Tests/ServiceBuilderReviewTests.cs` and find `ClockTimesAreReadAsAChurchWritesThem`. Add a line with a time written your church's way and see whether it passes. Then read `ProgrammeReader.cs` (section 77).
25. **Change an opener choice.** In `Builder/OpenerChoices.cs`, give the offering the Cinematic look. Run the Assistant tests and see which test notices (section 77).
26. **Teach the follower a phrase.** Open `tests/MxU.Slides.Assistant.Tests/FollowSermonTests.cs` and find the everyday sentences that must flag nothing. Add one a preacher at your church really says, and see whether it stays quiet. Then read the guards in `Following/PointMatcher.cs` (section 80).
27. **Compare two versions.** In `tests/MxU.Slides.Core.Tests/Updates/UpdateLogicTests.cs`, find the version tests. Add a line checking that `2026.12.22.10` is newer than `2026.12.22.9`, and read `AppVersion` to see why text sorting would get it wrong (section 79).
28. **Find the mush.** Open `tests/MxU.Slides.Core.Tests/Outputs/StreamOutputTests.cs` and find the test that checks panels are fully opaque. Change the panel's opacity in `StreamTreatments.Solidify` to 0.9, run the tests and see which one notices, then put it back (section 81).
29. **Miss midnight.** Open `tests/MxU.Slides.Core.Tests/Countdown/CountdownTests.cs` and read `MidnightComesOnceEvenIfTheClockIsPutBack`. Then delete the line in `CountdownRun.Tick` that starts `if (zeroHost is` (and the `else` after it), run the tests, see what the congregation would have seen, and put it back (section 82).
30. **Change how the lines move.** In `src/MxU.Slides.Core/Flowing/LyricsFlow.cs`, change `MoveSeconds` from 0.62 to 2 and run a song with **Lyrics: Scrolling**. Then press Next twice quickly and watch it carry on from where it was.
