# Phase 23: the stream output

The church screens and the live stream want different things. In the hall, a song fills the TV with
its moving background. On the stream, people want to see the worship leader with the words along the
bottom. This phase gives the laptop a second picture made just for the stream, and sends it to the
ATEM by cable. The ATEM lays it over the camera.

Nothing here changes the church screens unless you ask it to.

## The idea in one picture

```
            ┌─────────── church TV (as before: full slides, backgrounds)
 MxU Slides ┤
            └─────────── stream screen ──HDMI──▶ ATEM input 2 ──key──▶ over the camera ──▶ YouTube
                          (words over flat blue)
```

The stream screen shows the words over **pure blue** (red 0, green 0, blue 255). The ATEM's
**chroma key** makes that blue see-through, so the camera shows through and only the words are left.

## Setting it up (once, by whoever looks after the tech)

**Screens & Settings › Settings › Set up the stream…** opens a four-step wizard:

1. **The cable.** Plug a cable from the laptop into an ATEM input. Windows sees the ATEM as another
   display; pick it. *Identify displays* shows each display's number. The laptop's own screen, and any
   display already used by another screen, can't be picked, so the wizard can never blank the hall TV.
   *No cable yet* sets everything up now; pick the display later.
2. **The colour.** Blue (recommended), Green or Black. Each card shows a sample. Blue is
   recommended because green in your logo or words stays whole; avoid pure blue in the words. Black
   only suits plain white words (dark boxes and shadows vanish too).
3. **The words.** Pick a style that has lower and side thirds (Covenant, Anthem, Broadcast, …).
4. **Done.** It says what was set up and gives the ATEM steps (below). Optionally, tick *Put the
   ATEM's key on air when the stream shows something* (off unless you tick it).

It makes one screen called "Stream (to the ATEM)", marked as the stream. The setup lives in this PC's
`settings.json` (`stream`), not in the library, so a Mac opening the same library sees nothing new.

*Settings* also has **What the stream shows…** (the rules card) and **Stop using the stream output**.
Both are hidden in volunteer mode.

## What the stream shows (the rules)

| Live now | On the stream (default) | You can choose |
|---|---|---|
| Songs | Lyrics at the bottom (lower third) | side, full screen, camera only |
| Bible readings | On the side (side third) | bottom, full screen, camera only |
| Names, sermon points, quotes | At the bottom | side, full screen, camera only |
| Announcements | Full screen | bottom, side, camera only |
| Videos, photos | Full screen | camera only (never keyed: a keyed video would be full of holes) |
| Countdown | Small, in the corner | full screen, camera only |
| Prayer, blank slides | Camera only | full screen |
| The church logo | Corner, on the stream only | (the Logo button) |

**Solid panels over a chroma key.** A chroma key (blue or green) turns anything part-way between the
key colour and the graphics, such as a design's soft dark band fading into the blue, into half-keyed,
tinted mush over the camera. So on the stream, over blue or green, those soft bands are left out and
the words stand on a solid near-black panel instead (`StreamTreatments.Solidify`). Things close
together share one panel, padded so text edges and shadows land on the panel. The panel's edges sit on
whole pixels and its corners are square, so every pixel is either pure key colour or solid graphics.
Over black (a luma key) keeps the designs' own soft bands. The church logo keeps its own look.

**Sermon points made with the Quote look** (Phase 22) as a lower third already are a lower third, so
the stream shows them as made (on a solid panel), not through the style's Point design.

Each kind also has a church choice: *As designed* (the default), *Plain* (white words on black,
no background) or *Hidden* (the slide stays off the church screens; the background stays up, so the
hall TV never goes black).

"At the bottom" and "On the side" use the style's own lower- and side-third designs, the same looks
machinery as Phase 15. "Full screen" passes the whole slide through, background and all, and nothing
is keyed out. "Camera only" leaves pure blue, so the ATEM shows only the camera.

## Church, Stream or Both

Once the stream is set up, every service item, overlay tile and media tile gets a small chip:
**Both** (the default), **Church** or **Stream**. Tap it to go round. A *Stream* name strap is on the
stream and never in the hall; a *Church* notice is in the hall and never on the stream. The chip is
saved as a Windows extra, so a Mac ignores it.

## The Stream strip (what volunteers see)

Under the cue panel, in both the full app and volunteer mode:

- a live thumbnail of exactly what goes to the ATEM;
- **STREAM**, or a red **● ON AIR** — only when the ATEM itself says its key is on air;
- the ATEM light (green connected, red can't reach it) when the ATEM follows;
- **Stream graphics: On/Off** — Off makes the stream pure blue (the camera clean) whatever is live;
  the church screens don't change;
- **Clear stream** — takes stream-only overlays and the logo off the stream; the hall is untouched;
- **Logo: On/Off** — the church logo in the stream's corner;
- the songs card: *Songs on the stream: Lyrics at the bottom · Church screens: Full lyrics with
  background · tap to change*. Tapping opens picture cards. Each says what the ATEM should do.

## The ATEM follows (optional)

With the tick box on, the app puts the ATEM's **Upstream Key 1** on air when the stream shows
something and off when it shows nothing (prayer, Camera only, graphics off). It sends a command only
when that changes, so if someone takes the key off at the desk the app doesn't fight them. It **never
switches cameras**. If the ATEM can't be reached, the show carries on and the light goes red.

## On the ATEM (once)

**Blue (recommended)**
1. Plug the laptop into an ATEM input (say Input 2).
2. In ATEM Software Control, open *Switcher › Upstream Key 1*, choose **Chroma**.
3. Set **Fill Source** to Input 2.
4. Use the colour picker on a patch of plain blue, or set **Hue about 240°**.
5. Raise *Key Adjustments* until the blue has gone and the letters' edges are clean.
6. Press **KEY 1 ON AIR** when words should show (or let MxU Slides do it).

**Green**: the same, Hue about **120°**. Anything green in the words or logo becomes see-through.

**Black**: choose **Luma** instead of Chroma, Key Source and Fill Source both Input 2.

## Sunday: what to press (the volunteer card)

> **Before the service**
> - The Stream strip is under the cue panel. The little picture shows what goes to the stream.
> - If the ATEM light is red, tell the tech person. The church screens still work.
>
> **During the service** — just run the slides as usual. The stream sorts itself out:
> songs at the bottom, Bible readings at the side, announcements full screen, prayer on a clean camera.
>
> **If something's wrong on the stream**
> - Words in the way? Press **Stream graphics: Off**. Press again to bring them back.
> - A name or notice stuck on the stream? Press **Clear stream**.
> - Want songs at the side today? Tap the songs card and pick **Lyrics on the side**.
>
> None of these change the church screens.

## How it works (for the curious)

- `Core/Outputs/StreamOutput.cs` — the kinds (`StreamKind`), shapes, rules and defaults
  (`StreamSetup`, `StreamRules`), the picture cards (`StreamCard`), what is live (`StreamNow`) and the
  plan (`StreamPlanner.Plan`) saying what the stream and the church screens each get. `StreamKeyFollow`
  decides when to send the ATEM a key command.
- `Core/Outputs/OutputConfiguration.Stream.cs` — the plan is held at run time only (never saved). The
  stream screen's look is added to the active looks; `KeyedProgram` gives the stream screen its picture
  (keyed over blue, passed through for full screen, placed in the corner for the countdown, or clean)
  and the church screens theirs (filtered, plain, or as before).
- `Core/Outputs/KeyFeed.cs` — `KeyFeedMode.Blue` (0, 0, 255), alongside Black and Green.
- `ViewModels/MainViewModel.Stream.cs` — works out what's live each time the outputs are drawn, the
  strip's buttons, the chips, setting up and removing the stream, and the ATEM following.
- `Production/Atem/AtemState.cs` reads the ATEM's `KeOn` (key on air) messages; the simulator answers
  `CKOn` with one, so ON AIR is tested without a real ATEM.
- `Views/Stream/` — the strip, the wizard, the rules card, the pictures and the chip.

## Tests

- `tests/MxU.Slides.Core.Tests/Outputs/StreamOutputTests.cs` — what each slide is, the defaults,
  videos only full screen, cards, the chip, design choice, the plan (song, video, prayer, graphics off,
  Church/Stream/Both), the pictures each screen gets (pure blue, full-screen pass-through, corner
  countdown, clean, plain in church) and the ATEM-follow decisions.
- `tests/MxU.Slides.Production.Tests/AtemTests.cs` — the key's on-air state comes back from the
  (simulated) switcher, and no camera command is ever sent.
- Self-test section `StreamOutput` (pictures `160-…` to `171-…`).

## Not done / limits

- Not tried on a real ATEM: only on the ATEM simulator. The chroma steps above are the usual ones for
  an ATEM Mini Pro; check them on the day.
- The preview thumbnails inside the Screens window show the key feed without the stream rules; the
  strip's thumbnail and the real output show the rules.
- A stream-only name strap and the song's lower third can overlap at the bottom of the stream. Move
  songs to the side (one tap) while a name strap is up.
- A sermon point that isn't a Quote lower-third card (a plain Point slide, or a full-screen Quote
  card) uses the style's *Point (Lower Third)* design on the stream. Turning a full Quote card into
  its lower-third twin would need a new kind of look.
- The solid panel covers each text box as designed, not just the letters (the app's core can't
  measure text), so a wide lyric box gives a wide bar. While words animate in or a slide dissolves,
  edges can blend for a moment; a strap's wide soft shadow reaches a few pixels past its panel at
  251–254 blue, which the ATEM keys out completely.

## For PORTING.md

**Windows-only**

| What | Where |
|---|---|
| Stream output: rules, plan, picture cards, ATEM-follow decisions | `Core/Outputs/StreamOutput.cs`, `OutputConfiguration.Stream.cs` |
| Blue key colour | `Core/Outputs/KeyFeed.cs` (`KeyFeedMode.Blue`) |
| ATEM key on-air state (`KeOn`) and the simulator's answer | `Production/Atem/AtemState.cs`, `Simulators/AtemSimulator.cs` |
| Stream strip, setup wizard, rules card, Church/Stream/Both chip | `Views/Stream/*`, `ViewModels/MainViewModel.Stream.cs` |
| Setting: `stream` (this PC's stream setup) | `Infrastructure/AppSettings.Stream.cs` |
| Library extra `stream-audience` (Church/Stream/Both per item) | `MainViewModel.Stream.cs` |

**Ported line by line**: none (the Mac has no such feature).

**Not ported yet**: none.
