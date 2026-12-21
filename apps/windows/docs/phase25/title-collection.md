# Phase 25: the title collection

The church loved the Welcome title card's motion and asked for many more of that calibre. This
phase adds **fifteen new title looks**, each built round its own *set piece* (a pane of frosted
glass, Adire cloth, a ring of light, two doors parting…), and **36 ready-made title cards** for the
moments of a service and of the year. It's all Windows-only: the Mac has no openers, and nothing
new goes into a shared document.

## How it works, in plain words

Openers already worked in three layers (HOW-IT-WORKS section 61, and Phase 19's
`docs/phase19/advanced-motion.md`): the **recipe** (what the volunteer filled in), the **plan**
(`OpenerPlan.FrameAt(seconds)`, a description of one moment) and the **painter**
(`OpenerRenderer`, which turns the description into pixels). Phase 25 keeps that shape.

- A look's style now names a **scene** (`OpenerStyle.Scene`, a `TitleScene`), a **delay** (how
  long the set piece plays before the title arrives) and an **ink** (white, deep for words on a
  light card, or gold foil).
- The plan adds an `OpenerStage` to each frame: which set piece, how far it has come in (`In`,
  0–1) and gone out (`Out`), the seconds since the start and since the title landed (`Landed`),
  and the background's phase. Anything that keeps moving while the words hold follows the phase,
  so a loop (the Offering card) comes round without a seam. In a loop the set piece is simply
  there (`Held`).
- The painter draws the set piece in up to four places, so it can sit behind or in front of the
  words: a **backdrop** (behind everything but the motion background), **behind** the words,
  **in front** of them, and an **overlay** over the whole picture (the light leak). The
  dispatch is in `OpenerRenderer.Scenes.cs`; each set piece is in `OpenerRenderer.Sets.cs`.
- Three new ways for text to arrive (`KineticText.cs`): **Reveal** (uncovered by a soft edge, as
  light passes), **Trace** (drawn as a line, then filled: the Ink pen and the Neon tubes) and
  **Shutter** (rows shoot in from alternate sides and lock: the Kinetic Stack).

Everything is still a pure function of time: the same frame is the same picture every time, the
preview and the video can't disagree, and a slow PC makes exactly the same video, more slowly.

## The fifteen looks

The first seven looks (Clean … Vibrant) are unchanged and keep their places; the new ones come
after, so old recipes still make the videos they made. Each look is on a **shelf** (`LookGroup`)
in "Make an opener…".

| Look | Shelf | The idea | How it moves | When to use it |
|---|---|---|---|---|
| **Glass** | Everyday | A pane of frosted glass over soft coloured lights | The pane glides in from the right and settles; the words rise word by word; a streak of light crosses the glass; it glides out left | Any Sunday welcome; modern and calm |
| **Heritage** | Everyday | Adire-inspired indigo cloth: a grid of hand-drawn motifs (rings, ladders, lozenges, rays, zigzags), alternate panels dyed lighter and darker | The cloth dyes in, the pattern draws itself on behind a diagonal wave, strong capitals rise letter by letter between two ruled lines with diamonds; a shimmer passes along the cloth | Yoruba welcomes, harvest, cultural Sundays. The motifs are original, in the spirit of Adire, not copies of any cloth |
| **Light Leak** | Worship | Warm film light | A big leak crosses the screen and uncovers a serif title as it passes; a smaller leak lingers and breathes at the edge; grain and dust | Testimony, thanksgiving, Mother's Day |
| **Aurora** | Worship | Northern lights | Ribbons of colour rise and sway; airy, widely spaced words come into focus | Praise and worship, Pentecost |
| **Halo** | Seasons | A ring of light | A ring draws itself round a serif title (a bright head leading), then breathes | Easter, baptism, dedication, weddings |
| **Editorial** | Word | A magazine page | A huge tinted initial rises at the left; fine rules; small capitals and a serif title set off-centre | The Word, guest speakers |
| **Monolith** | Word | Two doors | Two tall dark slabs part slowly, light spilling between them, and stay as pillars either side of wide capitals | Sending out, Father's Day, solemn openings |
| **Kinetic Stack** | Word | A justified block of words | Each row a different Montserrat weight, every row exactly as wide; rows shoot in from alternate sides and lock; an accent rule wipes across | Sermon series, notices |
| **Ink** | Word | A pen | The title is written as a fine stroke, then fills like wet ink; a flourish signs beneath | Communion, Palm Sunday, Bible study |
| **Royal** | Celebrations | Gold foil | Gold serif capitals track in inside an ornamental frame that draws itself, with a crest; a sheen sweeps across | Anniversaries, Christmas, the big Sundays |
| **Celebration** | Celebrations | A party | Heavy words land with a burst of light, rays, a ring and 180 pieces of confetti (real drag physics), then confetti drifts down | Thanksgiving, New Year, birthdays |
| **Constellation** | Seasons | Stars | Points of light gather on the title's outline and join into a constellation, then the title glows into being | Carol service, watch night, Advent |
| **Neon Line** | Youth | Neon tubes | A bright line traces every letter, the tubes flicker on and hum; a second tube traces a frame | Youth Sunday, evening events |
| **Paper** | Youth | Cut paper | Pastel paper hills slide up with soft shadows under a paper sky and sun; bold words on a taped paper card | Children's Sunday, family services |
| **Vigil** | Solemn | One candle-like light | A warm light glows and breathes beneath quiet serif words; a thin line of light spreads | Prayer, Good Friday, memorials |

Each look has an entrance, a living hold (something always gently moves) and a graceful exit.
**A still**: any opener can be saved as a still picture (see below); a look's still is its *hero
frame*, when the title has landed and the set piece is at its fullest (`OpenerPlan.HeroSeconds`,
which now never comes before a slow look's title has landed).

### Yoruba

Only the bundled Montserrat has every Yoruba letter (ẹ ọ ṣ with tone marks). When a look's font
hasn't got a letter, the painter now picks a **stand-in of the same kind** (`Stand_in`): a serif
look borrows Windows' Cambria (bold, or italic for Ink), a sans look borrows the nearest Montserrat
weight. The whole line changes, never one letter. The Kinetic Stack and Heritage are set in
Montserrat throughout. A unit test checks every look, in every role, has every letter of a Yoruba
sentence, upper and lower case.

### Legible on a 75" TV and at 720p

Titles are big (0.10–0.15 of the screen's height), the small lines are never thinner than
Montserrat Regular, every word is kept inside the title-safe area (5 % in from each edge; a test
checks all 22 looks × 36 cards), and soft washes are dithered so they never band.

## Ready-made title cards (`Core/Openers/TitleCards.cs`)

A card is a **recipe, not a video**: a Welcome recipe with the look, background, palette and
placeholder words chosen. Picking one in "Make an opener…" fills the form in; the volunteer changes
the words (the church's name typed already is kept, and so is a logo) and makes it as usual. So
cards cost nothing to keep and are never out of step with the looks.

| Shelf | Cards |
|---|---|
| Everyday | Welcome · Welcome (warm light) · Welcome home · Welcome in Yoruba (*Ẹ káàbọ̀*) · Welcome · Ẹ káàbọ̀ · Notices |
| Worship | Praise & Worship · Prayer · Communion · Offering & giving · Altar call · Sending out |
| Word | The Word · Sermon series · Guest speaker · Bible study |
| Celebrations | Testimony · Thanksgiving · Baptism · Child dedication · Church anniversary · Wedding · Father's Day · Mother's Day |
| Seasons | Palm Sunday · Easter · Pentecost · Harvest · Christmas · Carol service · Watch night / Crossover · New Year |
| Youth | Youth Sunday · Children's Sunday |
| Solemn | In loving memory · A time to reflect |

Card ids (`welcome-yoruba`, `praise-worship`…) never change, so an AI helper can name one.

## In "Make an opener…"

- The looks sit on their shelves. **Point at a look and it plays in its tile** (the previewer
  draws the hovered look small, about 15 pictures a second, on its own thread; the still comes
  back when the mouse leaves).
- The Welcome form starts with **Ready-made cards**: a list on the same shelves.
- **Save a still picture** under the preview adds a 1920 × 1080 PNG of the opener's hero frame to
  the Media bin (`MotionTemplates/Openers/OpenerStill.cs`).

## Speed

Openers are made into video files, so they don't have to draw in real time, but a set piece
mustn't make "Make" crawl. Big soft pieces (washes, doors, the cloth, the paper hills) are drawn
**in bands on several threads**, as the motion background already was (`Banded`, and `Spread`
for pieces inside a card, which keeps the camera's move). The glass's frosting reads the pixels
behind the pane, shrinks them to a quarter, blurs them there and enlarges them back: about four
times cheaper than blurring at full size, and it looks the same because a blur is soft anyway.
Pictures that never change (the Adire pattern, the paper layers, the glass's shadow, the halo
ring, the neon glow) are drawn once and kept.

Measured on the development PC (12 threads), release build, a Yoruba Welcome, 1920 × 1080, the
words and set piece alone (no motion background), average per frame across the whole card:

| Look | ms | | Look | ms |
|---|---|---|---|---|
| Glass | 22 | | Kinetic Stack | 3 |
| Heritage | 38 | | Ink | 4 |
| Light Leak | 17 | | Royal | 11 |
| Aurora | 21 | | Celebration | 11 |
| Halo | 17 | | Constellation | 16 |
| Editorial | 13 | | Neon Line | 23 |
| Monolith | 30 | | Paper | 12 |
| | | | Vigil | 16 |

For comparison the old looks take 3–11 ms, and the motion background behind any look costs about
50 ms a 1080p frame by itself (Phase 13/19's figure; unchanged here). So no look reaches 60
frames a second *with* its background, as none did before; on their own, Kinetic Stack, Ink,
Royal, Celebration, Paper, Editorial, Constellation, Vigil and Light Leak do. The first frame
that needs a kept picture (the Adire pattern, the paper) takes 0.3–0.5 s once. The self-test
writes this PC's own figures into its report (`INFO  1080p frame, …`).

## Tests

- `tests/MxU.Slides.Core.Tests/Openers/TitleCollectionTests.cs`: fifteen new looks, each its own
  set piece, on shelves; the old seven unchanged; every moment has a card and every card points at
  a look, palette and background that exist; the set piece comes in, holds and goes, and in a
  loop is simply there.
- `tests/MxU.Slides.MotionTemplates.Tests/TitleCollectionRenderTests.cs`: every look draws every
  card without failing, with its words inside the title-safe area; Yoruba never loses a letter;
  the same frame is the same picture every time (also in bands on three threads); a giving loop in
  each new look comes round exactly; each set piece stays within a frame budget (120 ms on
  average, a generous ceiling for a test machine).
- Self-test section `TitleCollection` (`SelfTest.TitleCollection.cs`): a contact sheet per look
  (`tc-01…15-look-<id>.png`: eight moments, English over black and Yoruba over a busy
  background), frame times, a short video of each look (scratch folder, deleted after), every
  card on one sheet (`tc-30-ready-made-cards.png`), and the window: shelves, a card picked
  (`tc-31`, `tc-32`), a look playing under the mouse (`tc-33`), a still saved to the Media bin.

## For PORTING.md

All Windows-only; no Swift twin and nothing in `packages/schema`.

| C# | Swift twin | Notes |
|---|---|---|
| `Core/Openers/TitleScenes.cs` | none (Windows-only) | `TitleScene`, `TitleInk`, `LookGroup`, `OpenerStage` |
| `Core/Openers/TitleCards.cs` | none (Windows-only) | The ready-made title cards (recipes) |
| `Core/Openers/OpenerLooks.cs` (Phase 25 looks) | none (Windows-only) | Fifteen looks appended after the first seven |
| `MotionTemplates/Openers/OpenerRenderer.Scenes.cs`, `OpenerRenderer.Sets.cs` | none (Windows-only) | The set pieces |
| `MotionTemplates/Openers/OpenerStill.cs` | none (Windows-only) | An opener's hero frame as a PNG |
