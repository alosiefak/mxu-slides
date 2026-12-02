# Phase 16: Covenant and Anthem, the house looks

Church members said the app looked "basic, like OpenLP". This phase adds two looks made for this church, a matching style in the lower-thirds gallery for each, and designs that put a live camera on a slide. Everything is built for the **projector in the room** first: big words that read from the back of the hall, and calm motion. The app's HDMI picture can still reach the ATEM, so the lower thirds and side panels also work over a camera.

## The two looks

| | **Covenant** | **Anthem** |
|---|---|---|
| Use it for | Hymns (the CAC Gospel Hymn Book), scripture, prayer | Contemporary songs, announcements, the welcome |
| Theme id | `pack.covenant.theme` | `pack.anthem.theme` |
| Words | Montserrat SemiBold, warm ivory (`#FBF5EA`), sentence case, 150 pt, lines 1.14 apart | Montserrat Black, white, CAPITALS, 136 pt, lines 1.1 apart |
| Small print | Montserrat SemiBold capitals in muted gold (`#CDAE72`), spaced wide | Montserrat ExtraBold capitals in sky blue |
| Accent | A gold hairline (1.5 px) | A sky-blue-to-violet bar (`#3DB8FF` → `#7C6CFF`), 6–10 px thick |
| Behind the words | A soft shade band behind full-screen lyrics; a warm floor under lower thirds | Dark plates that wipe on with a hard edge; a floor under lyric lower thirds |
| Motion | **Dissolve**: 1.3 s, the words drift up 14 px while fading in; lines follow 0.42 s apart. Plates fade over 1.1 s | **Lift**: 0.7 s, the words rise 46 px; lines follow 0.15 s apart. Plates wipe on in 0.5 s |
| Section titles | Engraved capitals: a light weight, spaced very wide | Huge Montserrat Black capitals |

Both looks have every design the other worship looks have (Lyrics and its lower and side thirds, Verse + Reference full, lower and side, Name + Title, Point, Points, Quote, Section Title, Call to Action, Countdown, the eight photo designs), plus the three camera designs below. Each has its own overlay pack (the eleven overlays every pack has, plus a **Camera Box**), filed under "Covenant/…" and "Anthem/…" in the Overlays bin.

**Picking one.** They appear wherever themes are listed: a song's or slide's theme menu, the theme editor, Settings › default theme. Nothing changed the church's default theme setting. To use them, set a hymn's theme to Covenant and a contemporary song's to Anthem (or pick the look per slide).

**An existing library gets them by itself.** The seeder saves any starter theme a library is missing (`LibrarySeeder.RefreshStarterPacks`), so the next launch adds Covenant and Anthem and their overlays without touching anything anyone made or edited. Their line-by-line lyric builds are saved beside the themes as Windows extras, as Arena's are (HOW-IT-WORKS section 41).

## Sized for the back of the hall

The church's main screen is a 75-inch TV, read from up to 30 m. Its picture is about 1.66 m wide and 0.93 m tall, so on the 1920 × 1080 canvas one point is about 0.86 mm on the screen.

- Someone with good eyesight can just make out letters about 4–5 cm tall at 30 m. Reading comfortably needs about two to three times that.
- Montserrat's capitals are 0.7 of the font size. So Covenant's lyrics are **150 pt** (capitals about 9 cm) and Anthem's **136 pt** (all capitals, about 8 cm, in the heaviest weight). They were 76 and 94 pt, which put the capitals at 4.6 and 5.7 cm: at the very edge for the back rows.
- Covenant's lyrics moved from Montserrat Regular to **SemiBold**: thin strokes are the first thing to blur with distance. The gold accents, ivory colour and slow fade keep it elegant.
- The lyric boxes use nearly the full width, so more words fit on a line.
- With two lyric lines per slide (Screens & Settings › New songs › Lines per slide) most slides stay at full size. Full-screen lyrics never turn pages: a long one shrinks to fit, because a hidden second page would surprise a volunteer's Next.

How it was checked: each lyric picture was shrunk to about 190 dots across (what a normal eye resolves of a 75-inch screen at 30 m: one arc-minute per dot) and enlarged again. At the old sizes the words went soft and thin; at the new sizes both looks read clearly. That is an approximation for good eyesight and a well-lit screen; check once from the back of the real hall.

## Why every word is in Montserrat (Yoruba)

The suggestion was DM Serif Display for titles and scripture, and Bebas Neue for big words. We checked every bundled font's character list: **only Montserrat has Yoruba's under-dotted letters** (ẹ ọ ṣ and their capitals, and the combining dot below). DM Serif Display, Bebas Neue and Poppins have none of them. When a font lacks a letter, Windows quietly borrows it from another font, so "Ọlọ́run" in DM Serif would show a Segoe UI "Ọ" in the middle of a serif word. In a church that sings mostly in Yoruba, that would look broken.

So Covenant and Anthem set **every word someone types** (lyrics, verses, names, titles, references, captions) in Montserrat. DM Serif Display appears only as Covenant's big gold quotation mark, a fixed glyph no one types into. Bebas Neue appears only for countdown digits and a date's day number, because its figures are all the same width and a ticking clock doesn't shift.

Covenant's elegance comes from the rest: the light weight, the ivory and gold, wide spacing, generous margins and line spacing, hairlines, and slow motion.

**Room for the marks.** A Yoruba line can have a tone mark above a capital and an under-dot below the line at the same time. The house looks never set lines closer than 1.04 apart (the builder enforces it), and every text box is at least 1.2 times its font size tall. A test lays out a made-up Yoruba lyric in every design and measures where the ink really falls, line by line: no line's under-dots reach the next line's tone marks.

## The camera designs

A **camera box** is an ordinary shape whose fill is a live input: the same shared-format fields the Mac uses for picture-in-picture. It is made with "a camera, not chosen yet", so in the editor and the thumbnails it shows the striped camera placeholder. **Open the theme in the theme editor, select the camera box and pick the church's camera** for it once; every slide made from that design then shows it.

| Design | What it is |
|---|---|
| **Camera (Picture in Picture)** | The camera framed on the right: rounded corners (20 px for Covenant, 8 px for Anthem), a soft shadow, a thin accent border (gold, or sky blue). The words sit on the left; a small caption under the camera. |
| **Camera + Words** | The camera fills the left half of the screen; a gold hairline (or a colour bar) marks the edge; a caption and the words sit on the right. |
| **Camera (Full) + Lower Third** | The camera fills the screen, with a name and caption in a lower third. On a key feed the full-screen camera counts as a background and is left out, so only the lower third goes to the switcher. |
| **Camera Box** (overlay) | A framed camera in the bottom-right corner with a caption, to put a live picture over whatever slide is up. |

Like the photo designs, the camera designs don't leave on a click: the picture stays until the next slide.

## The gallery's new styles

The lower-thirds gallery (**Lower Thirds Gallery** in the Overlays bin) gained two looks in its filter row, **Covenant** and **Anthem**, with one design in each for every category: Speaker, Scripture, Sermon Point, Song Credits, Social, Giving, Announcement, Prayer, Celebration, Welcome, Live, Starting Soon, Countdown. That is 26 new designs; the gallery now has 53. Their ids are `gallery.<what>.covenant` and `gallery.<what>.anthem` (for example `gallery.speaker.covenant`, `gallery.announcement.anthem`). Every older id still works.

- **Covenant** designs put ivory words straight on the picture over a warm, soft floor, with gold hairlines and small gold capitals. Everything fades and drifts in slowly; the prayer and welcome headings come into focus word by word.
- **Anthem** designs use dark plates with a soft shadow that wipe on crisply, sky-to-violet colour bars and tags, and Montserrat Black capitals whose words lift in one after another.
- The full-screen titles (Welcome, Starting Soon, Countdown) shade a **band** behind their words instead of the whole picture, so a key feed's camera isn't dimmed all over.

The older styles got a small polish: the Clean plates and the Broadcast plates now cast a soft shadow, so they sit on the picture instead of looking pasted on.

## How it's built (for reading the code)

- `Core/Library/StarterPacks.cs`: `StarterPack` gained `Covenant` and `Anthem` at the end (it's Windows' own list; documents store a theme's id, never this enum).
- `Core/Library/StarterPacks.Worship.cs`: the worship-look builder. `WorshipLookOf` holds each look's fonts, colours, spacing and motion. Two helpers group the looks: `Elegant` (Modern Serif, Covenant: hairlines, square buttons) and `Loud` (Arena, Anthem: capitals, thick bars). Each design method has a case for the new looks where they differ. `MakeCameraDesigns` and `CameraBox` are new. `Motion.Dissolve` and `Motion.Lift` are the two new ways words arrive. The kinetic (line-by-line) builds come from the same `Kinetically` call as the other looks.
- `Core/Library/LowerThirdGallery.House.cs`: the 26 gallery designs, each a short method that adds objects with their In and Out steps to a `Composer`, exactly like the older designs in `LowerThirdGallery.cs`.
- `ViewModels/LowerThirdGalleryViewModel.cs`: the filter row now lists every style from `LowerThirdGallery.StyleNames`, and a design with title-sized words (120 pt or more) previews over the worship picture.

Nothing new is written into shared documents: every theme, design and overlay uses fields and values the Mac already reads.

## Tests and pictures

- `tests/MxU.Slides.Core.Tests/Library/HouseLookTests.cs`: ids never change; every design the other looks have is present; every typed word is Montserrat; boxes leave room for marks; nothing sits off the canvas or covers it (except the full-screen camera); the camera designs; shared-format only; an older library gains both looks. `StarterPackTests` and `LowerThirdGalleryTests` run over the new packs and designs too.
- `tests/MxU.Slides.Windows.Tests/Rendering/HouseLooksYorubaTests.cs`: lays out a Yoruba lyric in every design with the real fonts, checks every letter comes from the design's own font, and that each line's ink clears the next.
- Self-test (section **Looks**, `Infrastructure/SelfTest.HouseLooks.cs`):
  - `66-house-<Look>-<Design>-<en|yo>-<black|photo>`: the main designs in English and Yoruba, over black and over the busy stage photo. Start with `66-house-Covenant-Lyrics-yo-photo`, `66-house-Anthem-Lyrics-yo-black`, `66-house-Covenant-VerseReferenceLowerThird-yo-photo` and `66-house-Anthem-NameTitle-yo-photo`.
  - `66-house-<Look>-kinetic-<t>s`: the lyric build part of the way through.
  - `67-camera-<Look>-<Design>`: the camera designs with a stand-in camera shot in the box; `67-camera-<Look>-unassigned` before a camera is picked; `67-camera-<Look>-overlay-box`.
  - `68-keyfeed-<Look>-…`: each look on a black key feed.
  - `63-gallery-<Category>-Covenant-…` and `63-gallery-<Category>-Anthem-…`: every new gallery design, part-way in, settled and going out; `63-gallery-yoruba-…`: Speaker, Scripture and Celebration with Yoruba names and verses typed in.
  - `61-look-Covenant-…` and `61-look-Anthem-…`: every design of both looks with its own sample words.

## For PORTING.md

- **Windows-only:** the Covenant and Anthem looks (`StarterPacks.Worship.cs`), their camera designs and Camera Box overlay, and their 26 gallery designs (`LowerThirdGallery.House.cs`). Built only from shared-format fields; the Mac reads them as ordinary themes and overlays (without the line-by-line lyric builds, which are Windows extras).
- **Not ported yet:** nothing (the Mac has no twin).
- **Not done:** the Pre-Service Countdown deck still has the four Phase 6 looks only (a library adds that deck once, so a new page wouldn't reach existing libraries anyway). The older gallery Editorial designs and the Modern Serif look still use DM Serif Display for names, which lacks Yoruba's under-dotted letters.
