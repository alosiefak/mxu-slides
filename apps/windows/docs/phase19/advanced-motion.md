# Phase 19B: advanced motion for openers and motion templates

The Service builder (Phase 19A) dresses a whole service in openers and motion templates. This phase makes those look produced, not typed: words that arrive one by one on springs, a camera that pushes in, light that sweeps across a title, floating particles, colour shapes, date chips and photo splits, plus four new kinds of opener, two new looks and five new motion templates. The Mac has none of this, so it's all Windows-only code, and nothing new goes into a shared document.

## The big idea: still a pure function of time

Openers (HOW-IT-WORKS section 61) already worked in three layers: the **recipe** (what you filled in), the **plan** (`OpenerPlan.FrameAt(seconds)`, which describes one moment without drawing it), and the **painter** (`OpenerRenderer`, which turns a description into pixels). Phase 19 keeps that shape. Every new effect is decided in the plan, from the time alone, and the painter only draws what it's told. So:

- the preview and the final video still ask the same function, and can't disagree;
- a slow PC makes exactly the same video, just more slowly;
- the tests check "the camera has pushed in further at 8 s than at 1 s" or "the letters arrive one after another" without drawing anything.

## The motion toolkit (`src/MxU.Slides.Core/Openers/`)

| File | What it is |
|---|---|
| `Easing.cs` | The curves. `Spring` is a real damped spring (it overshoots and settles, and is exactly at rest at the end). `Bezier` is the cubic-bezier curve designers pick in After Effects or Figma. `BackOut` overshoots a little; `OutExpo` is the trailer-title "fast then very slow". |
| `KineticText.cs` | Words and letters that move one by one. A `TextMotion` says which animator (Rise, Settle, Blur, Slide, Track, Pop, Wipe), by what pieces (line, word, letter), and how far the line is through arriving and leaving. `KineticText.State` says where piece *i* of *n* is: its opacity, offset, scale, blur and how much of it a wipe has uncovered. Offsets are in *ems* of the line's own letter size, so a footnote and a title move alike. |
| `Particles.cs` | Bokeh, embers, snow and dust. Every particle comes from a seeded random sequence of our own (`SplitMix64`, because .NET's `Random` doesn't promise the same numbers forever), and where it is depends only on the background's *phase*. Each particle makes a whole number of trips per turn, so the field comes round with the background and a loop stays seamless. |
| `OpenerCamera.cs` | A slow push in and a gentle figure-of-eight drift. `Layer(depth)` gives the camera as a layer at that depth sees it: the background moves least, the pictures more, the words most. That difference is what the eye reads as depth (parallax). |
| `DateChip.cs` | The little calendar block. `DateChip.Find` spots "Saturday 9 January", "Jan 9th" or "Friday at 7 pm" in an announcement's words; `DateChip.For` makes one from a date. |
| `OpenerStyle.cs` | A look's motion as data: its title and text animators, particles, push, drift, light sweep, bloom, cinema bars, grain and accent shape (`Block`, `Frame`, `Blobs`, `Wings`). Also `OpenerTransition`: Fade, Flash or Push. |

## The looks

`OpenerLook` gained a `Style` and a `Transition`. The five Phase 13 looks keep their fonts, layout and colours, so an old recipe still makes the video it was meant to, only better made:

| Look | Title | Extras |
|---|---|---|
| Clean | words rise on a spring | slow push, light sweep, dust |
| Bold | letters slam in from large | push, sweep with a glint, glow, embers |
| Serif | words come into focus | drift, bokeh, soft glow |
| Broadcast | words slide in behind a wipe | a colour tag under the title, sweep |
| Minimal | letters spread out ("tracking expand") | a frame that draws itself, dust |
| **Cinematic** (new) | wide serif capitals spread out of a blur | cinema bars, push, sweep, glow, grain, rules either side of the small line; starts and ends with a push |
| **Vibrant** (new) | bold words pop up with a bounce | big gradient shapes sweep in and float, coloured bokeh; starts and ends with a flash |

New palettes for them and the seasons: **Carnival**, **Christmas Gold**, **Easter Morning** and **Harvest** (`Core/Motion/MotionPalette.cs`).

## The new kinds

`OpenerKind` lives only in the recipe, a Windows extra, so new values can be added (at the end, never renamed: a recipe stores the name). New recipe fields have defaults, so a Phase 13 recipe reads exactly as before; `Transition` is null for "the look's own", which is Fade for the old looks.

- **Welcome**: the church's name, a big **Welcome** (a new `Hero` role, half as big again as a title) and the service's title, 6–20 s.
- **Sermon title**: series, title, speaker and scripture, with a stronger camera move. Series artwork, if given, fills the screen behind, pushing in slowly under a darkening `Scrim` so the words read.
- **Event**: a date chip, the time and place, a line of details; a photo fills half the screen edge to edge (`OpenerLayout.Split`). A logo stays a panel.
- **Offering**: a giving card (a chapter and verse such as "2 Corinthians 9:7" is never split across lines) held while the offering is taken. It *loops*, so its words are fully in from the first frame to the last; a QR code or logo sits whole on a white tile (`OpenerLayout.Giving`), drawn pixel-sharp so a phone can read it from the back.

Announcement loops now choose a layout per card: a photo gets the split, words with a date get a chip.

## How the painter keeps up (`src/MxU.Slides.MotionTemplates/Openers/`)

`OpenerRenderer.Motion.cs` is new; `OpenerRenderer.cs` changed in a few places. The rule is: make the costly thing once, then only place it.

- **Words** are still drawn once per line into a *sprite* (with its shadow). For kinetic type the sprite is also cut into pieces (`Units`): each word or letter's slice, meeting its neighbour halfway, so the slices tile the sprite exactly. A moving letter is just its slice drawn somewhere else. At rest the whole sprite is drawn in one go.
- A title in a look with a sweep or glow keeps two more copies: **bare** (no shadow), which the light band tints through a layer with `SrcIn`, and **blurred**, added with `Plus` for the glow.
- **Particles** are drawn into the background's own half-size picture, before it's enlarged: they're soft, so nothing is lost, and it's a quarter of the work.
- **Grain** is one tile of noise, laid with the *overlay* blend into the background's half-size picture (a quarter of the work of laying it over the whole frame) at a different (but fixed) place each frame.
- The **camera** is a canvas transform per layer; the background is drawn a touch bigger when the look drifts, so no edge ever shows.

### Render speed

Seconds of work per second of 1080p video (30 fps, H.264 encoding included), Release build, on this laptop. The PC was busy with other work while this was measured, so single runs swing by up to a third; the old kinds are the middle of three runs each, taken in turns on `main` and on this branch:

| Opener | `main` | Phase 19 |
|---|---|---|
| Series bumper, Clean | 1.06 | 1.15 |
| Series bumper, Bold | 1.29 | 1.46 |
| Series bumper, Serif | 0.92 | 1.05 |
| Countdown 0:10, Bold | 1.80 | 1.23 |
| Announcement loop, Clean | 1.23 | 0.97 |
| Welcome, Cinematic | | 1.63 |
| Sermon title, Cinematic | | 1.52 |
| Event, Vibrant | | 1.19 |
| Offering, Serif | | 0.99 |

The old kinds cost about the same as before (the differences are within the noise, at most about a tenth more for the bumper's new motion). Cinematic is the costliest look; moving its film grain into the half-size background picture took it from about 2.0 to about 1.6. Neither `main` nor this branch reaches real time on this laptop for every look: the motion background (Phase 13) is most of each frame. The self-test's `INFO 1080p` lines are a Debug build and read higher.

## Transitions inside the video

`OpenerTransition` is only ever in the recipe, never a shared `TransitionKind`:

- **Fade**: from black and back (every old recipe).
- **Flash**: a burst of soft light (`Frame.Flash`, drawn with *screen*) peaks a fifth of a second in, with the black gone under it; another just before the end.
- **Push**: the camera glides in from 22 % too close, settling fast, and out past the words at the end.

Loops have neither: they never start or end.

## Five new motion templates (`Core/MotionTemplates/StarterMotionTemplates.More.cs`)

Speaker Strap, Sermon Point, Announcement Card, Offering and Welcome. Each is a Lottie animation written in code with `LottieBuilder`, marked In, Hold and Out. The ways in and out are designed: pieces snap in with an overshoot (the new `Ease.Back`), wipe out from an edge (a scale from 0 about one side), and follow each other a few frames apart, biggest shape first, words last; out is the reverse, quicker, with a small pull back (`Ease.BackIn`). The words are made-up samples; every text layer and colour is a field. The three Phase 11 starters are unchanged.

## The window

**Make an opener…** has the four new kinds along the top, each with its form (an event's date is typed, "24 Dec" or "24/12/2026", and the line under it says which day it read: `DateChip.ParseDay`), and a **Start and end** picker under the background (disabled for loops).

## After the review

A read-only review found these, now fixed:

- **Date chips**: a month or a day counts only as a name ("March", "Mar", "MARCH", never "march", "Mark", "married" or "may"); a weekday counts only when it's written right before its date or time, so "Sunday School … Saturday 9 January" is a Saturday; a chapter and verse ("Mark 4:35") is never a date. Each announcement card has a tick box to turn its chip off (`AnnouncementCard.NoDateChip`, in the recipe, a Windows extra). The chip's weekday and month are bigger and heavier, to read from the back. The Event sample has no date until one is typed, so it never goes stale.
- **Yoruba**: text is composed (NFC) first; an accent that is still its own character (ọ̀, ẹ́ have no single character) takes no room, belongs to its letter's piece, and is centred over its letter (lifted over a capital). Skia's plain text drawing left it after the letter, in every line, because placing it is a text shaper's job and the app has none; the opener painter now places it by hand from the glyph's own outline. (Bold and Minimal's title fonts have no Ọ, so a Yoruba title in those looks still switches to a Windows font, as before.)
- **Particles**: bokeh and dust leave the screen before they wrap round; a loop shorter than 12 s keeps its bokeh swaying in place and its embers slow, and the camera drifts less.
- **Tall cards** shrink to fit inside the title-safe area, or between the cinema bars with room for the push.
- **The photo split** is taller than the screen, so the drift never shows a strip of background; its edge shadow fades to see-through black, not grey.
- **Starter templates**: every typed word is in Montserrat (which has ẹ ọ ṣ and the tone marks); the lines that matter are 34 px or more; everything sits inside the 5 % title-safe margin; parts that looked alike now have their own colour fields; Welcome has a dark plate behind its words and no glow (a keyer and a bright camera picture both need that), and one rule above the kicker instead of two beside it.
- **The window**: the middle column scrolls (a 1080p laptop at 150 % cuts it off otherwise) and the chosen look scrolls into view; the event's date is typed.
- **A template restarted under the same id** on the screens is copied whole the next time (`MediaHub.Motion`), not just the part that changed.
- **A blank title** on a Sermon title or Event leaves no gap.

## Also fixed

- **A crash when a playing template was replaced** (`MotionPlayers.Start`). Picking templates one after another in the motion templates window replaced the preview's template while the drawing thread was still drawing it, and freed its pictures under it. `Stop` already waited for the drawing to finish; `Start` now does too. `MotionPlayersTests.ReplacingATemplateWhileItsBeingDrawnIsSafe` crashed the test run before the fix.

## For the Service builder

The builder's `OpenerChoices.For(moment, style)` uses today's kinds. After merging, switch: welcome → `OpenerKind.Welcome` (set `Church`, `Subtitle` to the service's title), sermon → `OpenerKind.SermonTitle` (`Title`, `Subtitle` = series, `Speaker`, `Reference`), offering → `OpenerKind.Offering` (`Details` = how to give, `Picture` = a QR code), announcements → `Announcements` with `Look = "vibrant"`, events → `OpenerKind.Event`. Season palettes: `Palette = "Christmas Gold"`, `"Easter Morning"`, `"Harvest"`.

## Tests

- `tests/MxU.Slides.Core.Tests/Openers/AdvancedMotionTests.cs`: the curves, kinetic text, particles (same every time, seamless), the camera, date chips, each new kind's plan, the offering loop's seam, transitions, a Phase 13 recipe meaning what it did, the new fields kept in Windows extras.
- `tests/MxU.Slides.MotionTemplates.Tests/AdvancedMotionRenderTests.cs`: each kind and look draws its words the same every time, the offering loop's pixels come round, a split's photo reaches the edge, a giving code sits on white inside the cinema bars, a flash lights the screen, words arrive piece by piece and at rest are the line, the five new templates come in, hold and go out.
- The announcement-loop seam test now runs for all seven looks; the starter tests list all eight templates.
- With `MXU_OPENER_PICTURES` set, `PicturesToLookAt` and `StarterPicturesToLookAt` write full-size PNGs of everything to look at.
- Self-test section **AdvancedMotion** (`Infrastructure/SelfTest.AdvancedMotion.cs`): pictures `am-…`.

## For PORTING.md

**Ported line by line**

- Nothing: there is no Mac twin of any of this.

**Windows-only**

- Opener motion toolkit: `Core/Openers/Easing.cs`, `KineticText.cs`, `Particles.cs`, `OpenerCamera.cs`, `DateChip.cs`, `OpenerStyle.cs`.
- Opener looks Cinematic and Vibrant; motion styles for all looks; palettes Carnival, Christmas Gold, Easter Morning, Harvest.
- Opener kinds Welcome, Sermon title, Event, Offering; in-video transitions Fade, Flash, Push (recipe only).
- `MotionTemplates/Openers/OpenerRenderer.Motion.cs`: camera, particles, kinetic words, light sweep, glow, grain, cinema bars, flash, shapes, date chips, split and giving layouts.
- Starter motion templates Speaker Strap, Sermon Point, Announcement Card, Offering, Welcome (`StarterMotionTemplates.More.cs`); `LottieBuilder.Ease.Back` / `BackIn`.

**Not ported yet**

- Nothing: the Mac has no openers or motion templates.
