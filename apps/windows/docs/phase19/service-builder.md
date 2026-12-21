# The Service builder (Phase 19)

The Service builder turns the church's order of programme into a whole service: the slides, the
backgrounds, the countdown and opener, name straps, fillers, stage messages, and a cue sheet for
the operator. It works like an experienced operator would. It reads the programme, designs the
service, lets a person check it, and then builds it.

Open it from **Service builder…** on the toolbar (beside Assistant) or from the **⋯** menu in the
SERVICE panel.

## The four steps

1. **Read.** Paste the programme or open the Word, PDF, ODT or text file. Each line is a moment.
   Times (`9:55`), lengths (`(5 min)`), people at the end of a line (`– Bro. Ade`, `(Sis. Kemi)`),
   Bible references, hymn numbers (`Hymn 245`, `GHB 12`) and song titles are found in each line.
   Moments are recognised in English and in Yoruba, for example *Ìjọsìn* (worship), *Ọrẹ* (offering),
   *Ìkéde* (announcements) and *Ìwàásù* (sermon). Accents don't matter. The keyword table is in
   `MxU.Slides.Assistant/Builder/Moments.cs` and is easy to extend.
   A capital or colon line with a list under it (`PRAISE & WORSHIP:`) becomes a header. Its list
   ends at the first line that is not indented and is a different kind of moment.
   Prayer requests are never read: `PrayerPrivacy` withholds them, as the Assistant's
   order-of-service reader does.
2. **Design.** The rules engine in `MxU.Slides.Assistant/Builder/ServiceDesigner.cs` has no WPF and
   no AI. It picks:
   - **Content:** library songs matched by title, hymns by number. A song you don't have is marked
     "Needs lyrics", and the builder never makes one up. Lyrics you give it are cut into songs by
     title (`LyricsSplitter`). Readings come from the app's own Bible, two translations side by side
     when a second one is set. The preacher's notes become the sermon slides. Announcements become
     the announcement loop. Every spoken moment gets a title card.
   - **Motion:** the motion library first (a countdown that fits the time, a mini-movie for the
     season, mood backgrounds). Anything missing is made here: a countdown ending on "Welcome", a
     bumper, generated backgrounds. Backgrounds change only when the mood changes, and never
     between two quiet moments.
   - **Fillers:** the walk-in loop before the service, the background held between moments, the
     offering card, the announcement loop after the benediction, and stage messages.
   - **Variety:** the same programme and date always give the same design (a hash of the date picks
     between equals).
3. **Review.** A table with these columns: time · moment · content · background · motion · name
   strap · cue note. Each drop-down lists real alternatives only. A missing song offers **Add
   lyrics…** or **Leave as a plain row**. The four rules' warnings show under their rows.
   **Design with AI** sends the programme (without prayer requests) and the choices to Anthropic.
   The answer must use the listed ids: anything else is ignored and the rules' choice stays. The
   button is greyed, with the reason, when there's no key or the assistant is off. The cost is shown
   before and after.
4. **Build.** One step that Ctrl+Z undoes. It makes the songs, readings, sermon and cards and saves
   the service, named for example "Carol Service · 27 Dec 2026", with its date. Videos (made
   backgrounds, the countdown, the opener, the announcement loop) are made afterwards, one at a
   time. Their rows say "making …" until each video is ready, and then the row plays it. A video
   already made from the same recipe is reused. Building the same date again asks whether to
   **Replace** the service (same service, made again) or **Make a copy**. It never overwrites
   without asking.

## The four rules

The checker is `FourRules.cs`, and the rules head the cue sheet:

- **Never black.** There is always a background or a video up.
- **Change under sound.** Backgrounds change while music plays, not in silence.
- **Words first, then pretty things.** Every sung moment has its words.
- **One press, one moment.** A moment starts with one press. Each deck the builder makes carries its
  background, opener and name strap as first-slide actions. A library song can't carry them, so
  its background gets its own row just before it ("press as the music starts").

## Where things are kept

- **Cue notes** go in fields a Mac already has: `MxuDescription` holds the note, and `MxuNotes`
  holds "Room sees", "You do", "Filler" and "Stage", the same fields a Planning Center import
  fills. No new field or enum value was added to a shared document.
- **Stage messages** are ordinary alert presets for the stage screen, ready in the Alerts bin.
- **Name straps** are overlays made from the starter Name Strap motion template, one per person and
  role, reused after.
- **Motion files** are imported normally, into the media folder "Service builder".
- **Per-PC settings** (settings.json, Settings › Service builder): the motion library folder, the
  start time (10:00), doors-open minutes (30), two translations and the second translation.
- **Local data:** the motion index cache (`%LOCALAPPDATA%\MxU Slides\Service builder\motion-index.json`)
  and the cue sheets (`…\Service builder\Cue sheets\yyyy-MM-dd <name>.html`). The window also
  shows the cue sheet, with **Open cue sheet** (browser) and **Print…** (no browser needed).

## The motion library

Choose the folder in Settings › Service builder. It can be a synced Google Drive folder. The
builder reads it off the UI thread and only opens new or changed files for their length
(`MotionIndex.Scan`, cached). It reads the folder again when files change. Each file is
described by its folder and file name: countdown (with its minutes), mini-movie, background loop,
overlay, still or title, plus its seasons and moods. Nothing is copied anywhere until a design uses
it. With no folder, everything is made here, and the review says so.

## Tests

- Unit tests: `tests/MxU.Slides.Assistant.Tests/ServiceBuilderTests.cs` (28 tests, made-up content,
  `FakeAnthropicServer` for AI).
- Self-test section **ServiceBuilder** (`Infrastructure/SelfTest.ServiceBuilder.cs`), pictures `sb-…`.

## For PORTING.md

**Windows-only** (the Mac has no Service builder yet):
- `MxU.Slides.Assistant/Builder/` (Moments, ProgrammeReader, LyricsSplitter, MotionIndex,
  ServiceDesign, ServiceDesigner, OpenerChoices, FourRules, ServiceBuild, CueSheet, BuilderAi);
  `ViewModels/MainViewModel.ServiceBuilder.cs`; `Views/ServiceBuilder/ServiceBuilderWindow.cs`,
  `Views/ServiceBuilder/ServiceBuilderSettingsSection.cs`, `Views/MainWindow.ServiceBuilder.cs`;
  `Infrastructure/AppSettings.ServiceBuilder.cs`; `Infrastructure/SelfTest.ServiceBuilder.cs`.
- Hooks: the toolbar button (MainWindow.xaml), the ⋯ menu item (ServiceMenus.cs), one line in
  SettingsWindow.xaml, one Section line in SelfTest.cs.
- Shared documents written: Service, ServiceItem (existing fields only), Presentation, Slide actions
  (FireMedia, FireOverlay), Overlay, AlertPreset, MediaItem. A Mac opens and plays them all.

**Not done, not verified:**
- Never tried with the church's real motion subscription. Classification by name was written from
  typical naming (`… Countdown 5 min`, `Mini Movies/…`, `… Loop`), and the real folder may need more
  keywords in `MotionIndex.Classify`.
- Design with AI was tested only against the stand-in server; the prompt has not met the real model.
- Opener choices use today's opener kinds (`OpenerChoices.For`). When the motion engine grows,
  that one function is the place to use it.
- The sermon slides open in the editor as they are made (Make Slides does that); the built service
  is selected afterwards.
