# Phase 22: Follow the sermon, and the Quote look

## What it is

Whisper (Phase 20) now hears the preacher well. Phase 22 uses what it hears to put the sermon's
**points** on screen at the right moment, in a new **Quote** card design.

- **Follow the sermon** listens, and when the preacher reaches one of the points in their notes,
  that point's slide flashes amber and waits in **Next up**. The operator presses **Enter** to show it.
- **Without notes**, it listens for the phrases preachers use to mark a point ("my first point",
  "secondly", "write this down", "say it with me"…) and offers the sentence that follows as a draft
  card, with **Use**, **Edit**, **Distil** and **Dismiss**.
- **The Quote look** is a card for a sermon point: one large serif line, one word in gold, a thin gold
  rule under a small-capitals label ("POINT TWO"), and the preacher's name and the passage small beneath.

Everything is **off until someone switches it on**. A service that never touches the switch runs
exactly as before. It is Windows-only: the Mac has nothing like it.

## Why it is built this way

The church's rule for the assistant (HOW-IT-WORKS section 57) is *the AI suggests, a person decides*.
So Follow the sermon **never shows a point by itself** unless the operator has ticked an
experimental setting, and even then only when it is sure and nothing else is on the screens.

Recognising a point uses **no AI and no internet**. It is plain rules on the laptop, so it works
with the Wi-Fi down and costs nothing. The only part that can use the internet is **Distil**, and
only when the operator presses it.

It listens with the **same listener** as "Listen for scripture": the same speech worker process, the
same recognizer (Windows or Whisper), the same sound input and the same channel. It never opens a
second microphone stream. The listener's words are simply handed to two readers: the scripture
spotter and the sermon follower.

## On a Sunday: how the operator uses it

1. **Before the service**, make the sermon slides from the pastor's notes as usual (Notes ›
   Make Slides…). To get the new look, tick **Points and quotes as Quote cards** under the options.
   Each point gets its own card, labelled Point one, Point two… Put the deck in the service.
2. In the Bible window (Ctrl+B), choose **Whisper (more accurate)** and the sound input, as for
   Listen for scripture. Type the preacher's name in the box under Follow the sermon (it goes
   beneath each card made from a marked point).
3. When the sermon starts, press **Follow the sermon**. It starts listening if it wasn't already.
   The strip says "Following 'Five things for the road': 5 points from the notes".
4. When a point is heard, the strip glows amber: **"Point 2 heard · Enter shows it"**. The slide
   waits in Next up under the live preview, outlined in amber. Press **Enter** (or Space, or Take)
   in the main window, or **Show it** in the strip. The point's chip turns to ✓.
5. If the preacher **skips** a point, or **reorders** them, that's fine: every point not yet shown is
   listened for all the time. A point is offered once.
6. If the preacher preaches **without notes**, the strip offers drafts instead. Read the card,
   change it with **Edit** if needed, press **Use** (it goes in Next up), then **Enter**.
7. Press **Follow the sermon** again to stop. A heard point still waiting in Next up is taken away.

If the operator has cued something of their own in Next up, a heard point does **not** replace it;
the strip says "your own cue is waiting". A heard point left waiting for two minutes is taken out of
Next up by itself, so a stale point can't be shown by a later Space press.

**Show by itself when sure (experimental)** is off by default. When ticked, a point goes up by
itself only if all of these hold (`Following/AutoShow.cs`):

- the match is strong: the point's own words, not just "point two" said aloud;
- nothing was shown by itself in the last 20 seconds;
- no video, song or scripture is on the screens (then it waits in Next up instead).

## How a point is recognised (`MxU.Slides.Assistant/Following/`)

| File | What it does |
|---|---|
| `SermonWords.cs` | Words as they're compared: lower case, no punctuation, a light stemming ("positions", "positioned" → "position"; "honour" and Whisper's "honor" meet), the little words left out, and numbers ("two", "second", "secondly", "2nd"). |
| `PointMatcher.cs` | The notes' points against the last 30 seconds of speech. |
| `PointMarkers.cs` | The marker phrases, and a phrase said three times. |
| `AsSaid.cs` | The offline wording rules. |
| `PointDistil.cs` | The optional AI wording. |
| `AutoShow.cs` | The auto-show guards. |

`PointMatcher` gives each point a score from 0 to 1:

- **Key words, weighted (70%).** Each point's meaningful words are looked for in what was heard
  lately. A word found in only one point counts for more than a word in several ("God", "faith"),
  because the words that tell the points apart should decide.
- **Order, loosely (30%).** The longest run of the point's words heard in the same order (a *longest
  common subsequence*). A reworded point with the same words still scores; the same words scattered
  through other talk score less.
- **Numbers.** "Point two", "point number two", "my second point" said aloud offer point two at
  once, even before its words come. A bare "secondly" only helps point two's words, because people
  say "secondly" in ordinary talk.
- **Guards against everyday talk.** At least three of the point's key words must be heard (all of
  them for a point of one or two key words, in order), the score must reach 0.6, and the best point
  must beat the second best clearly. After a point is heard, the remembered words are cleared, so
  one point's words don't help its neighbour.

The score is the **confidence**. It goes in the app's log (`Log.Info`, "Follow the sermon: point 2
heard at 23.2 s, confidence 0.72 ("point 2" said…)") and decides "sure" for auto-show (0.85 and at
least four key words). It is not shown to the operator as a number.

## The wording rules: succinct but deep

Every card is short, weighty and quotable. There are two wordings, chosen per card.

### As said (offline, the default)

The preacher's own words, trimmed (`AsSaid.cs`). It never adds a word.

1. A Bible reference said with the point is kept for the line beneath, and its clause ("As Romans
   8:28 says,") comes out of the statement.
2. Fillers come out: "you know", "amen", "I want you to (know that)", "let me tell you",
   "hallelujah", "um". Words of address come out at the edge of a clause: "church", "listen",
   "hear me", "somebody", "beloved".
3. A word or short phrase said twice in a row is kept once ("Your capacity, your capacity" →
   "Your capacity").
4. One clause: the first sentence with something to say ("So here it is." is passed over), cut at
   a clause boundary (", and…", ", but…", ";") when it runs past 14 words. Two halves joined by a
   semicolon, or a "not… but…" contrast, stay together up to 18 words.
5. 6–14 words ideally, never more than 18; a cut never ends on "and" or "the". Sentence case, a full
   stop, no exclamation marks, nothing trailing ("right?", "okay").
6. **One emphasis word** for the gold: the strongest word, preferring the Kingdom words a preacher
   builds a line on (grace, glory, purpose, altar, capacity, encounter, destiny, faith…), and, between
   equals, the later word (the second half of a contrast is usually the punch).

Examples (made up, from the unit tests):

| Heard | Card |
|---|---|
| You know, church, grace qualifies you, but obedience positions you. Amen? | Grace qualifies you, but **obedience** positions you. |
| I want you to know that your altar determines your capacity. | Your altar determines your **capacity**. |
| Pressure, you know what, reveals what preparation produced. | Pressure reveals what **preparation** produced. |
| As Romans 8:28 says, nothing in your story is wasted in his hands. | Nothing in your story is wasted in his hands. (Romans 8:28 beneath) |

### Distilled (AI, opt-in)

Only when the assistant is set up with a key and the operator presses **Distil** on a draft
(`PointDistil.cs`). It sends the **text of that one point only**: never sound, never the transcript,
never the notes. A sentence that names someone to pray for is not sent at all (`PrayerPrivacy`).

The instructions describe a house style, without naming any real preacher and without asking the
model to imitate anyone:

- one principle per card, stated as a timeless truth in the present tense;
- 6–14 words, short and rhythmic, often two halves in contrast or parallel;
- the Kingdom vocabulary the preacher actually used, no clichés added, no exclamation marks, no emojis;
- never add an idea the preacher did not say, and keep any scripture reference;
- return the line, one emphasis word, and an optional 2–5 word kicker.

The answer is checked before it is used: 3–18 words; exclamation marks become full stops; an
emphasis word that isn't in the line is chosen again by the offline rule; and **at least 60% of the
line's meaningful words must be words the preacher said**, otherwise the answer is refused and the
card keeps its As-said line. The operator can still edit all three fields afterwards.

## The Quote look (`Core/Sermon/QuoteCards.cs`)

A Quote card is an **ordinary slide** built only from what the shared format already has: text
boxes, shapes, a colour run for the gold word, and animation steps on ranges of the text. So a Mac
opens it and shows it the same, and it works with Next up, Take, the key feed and Make Slides like
any slide. It needs no theme (`Unthemed`) and has no background of its own, so the church's motion
background (or black) shows through.

- **Full screen**: the statement in DM Serif Display, centred, at most three lines, sized from its
  longest line (72–124 pt; 124 pt capitals are about 7.5 cm tall on the church's TV). The box also
  shrinks its words if a line turns out wider than guessed. Above it a small-capitals label in gold
  Montserrat with wide letter spacing, and a 120-point gold rule; beneath it "Pastor Ade Bello ·
  Romans 5:2" in soft ivory.
- **Lower third**: the same, at most two lines (54–84 pt), on a dark band that fades up from clear,
  so it reads over a camera picture and on the switcher's key feed.
- **Lines are phrases.** The statement is broken where its clauses break ("Grace qualifies you;" /
  "obedience positions you.") when they are of sensible length, otherwise into the most even lines.
  Each line then rises in as one phrase.
- **Yoruba.** DM Serif Display has no under-dotted letters (ẹ ọ ṣ). A line with any of them is set
  in Montserrat SemiBold, which has every letter, so Windows never borrows a letter from another font
  mid-word (HOW-IT-WORKS section 65). A unit test checks the rule against the font files.
- **Motion** (the house looks' idiom, section 65): a soft warm light fades in (1.6 s) and drifts
  slowly (an 18-second out-and-back); the label rises in and the rule wipes across; each phrase rises
  18 points as it fades in (0.75 s each, 0.2 s apart); then the gold word comes into focus from a
  blur. All in about 1.4 seconds, then it holds. There are no exits and no clicks, so one press of
  Next moves on (section 76), and the slide's dissolve takes it away gently. **Still** (a tick box
  in the strip) makes the same card with no motion.
- The colours are Covenant's: warm ivory `#FBF5EA`, gold `#CDAE72`.

## Limits: what to know before relying on it

- **Whisper's delay.** Whisper hears in pieces of 2–8 seconds, so a point flashes a few seconds
  after it is said. Measured in the self-test on this laptop with Whisper (21 December 2026), from the
  moment a point began to be spoken to its flash: 3.9 to 8.8 seconds, about 6 on average, and no point
  flashed early. Windows' recognizer is quicker but
  hears less well.
- **English only.** Whisper's small.en model doesn't understand Yoruba, so a point preached in Yoruba
  won't be heard. (A Yoruba line typed into a card displays correctly.)
- **Untested on a real preacher.** Every test uses Windows' synthetic voice reading made-up words.
  A real microphone, the hall's echo, accents and a preacher who paraphrases freely will match less
  well. Try it at a rehearsal with the switch off for auto-show, and watch the log.
- **Make Slides' Update badges were not tried with Quote cards.** When the notes change after Make
  Slides made Quote cards, expect the Update button to remake a changed slide in the theme's ordinary
  design rather than as a Quote card. Make the slides again with the box ticked instead.
- **A list of points must be a list in the notes** (or picked by Make Slides as points) to be
  followed. Title, scripture and lyric slides are never followed.
- **The marker phrases are English** and only the common ones; a preacher with their own way of
  marking points may need the notes route.

## Tests

- Unit (`tests/MxU.Slides.Assistant.Tests/FollowSermonTests.cs`): the matcher (in order, reworded,
  skipped and reordered, "point number four", "my third point", "secondly", ten sentences of
  everyday talk that must flag nothing, words heard far apart), the marker phrases (and talk that
  isn't one, like "can you hear me at the back?"), 22 As-said cases plus references and Yoruba,
  Distil's request content with the stand-in server (only the point's text) and its refusals, the
  auto-show guards, and a five-point sermon read by Windows' voice and heard by the real Whisper
  model (skipped without `models\ggml-small.en.bin`).
- Unit (`tests/MxU.Slides.Core.Tests/Sermon/QuoteCardTests.cs`): phrases, the gold run, the motion
  (no clicks, no exits, about 1.4 s), still, the lower third's band, Yoruba fonts against the real
  font files, and that the card round-trips through the shared JSON.
- Self-test section `FollowSermon` (`Infrastructure/SelfTest.FollowSermon.cs`, pictures `fs-…`).

## For PORTING.md

**Windows-only**

| What | Where |
|---|---|
| Follow the sermon (points from the notes heard by the listener; Next-up cue; experimental auto-show) | `MxU.Slides.Assistant/Following/PointMatcher.cs`, `AutoShow.cs`, `ViewModels/MainViewModel.FollowSermon.cs`, `Views/Assistant/FollowSermonStrip.cs` |
| Points marked out loud, as draft cards (Use, Edit, Distil, Dismiss) | `Following/PointMarkers.cs`, `AsSaid.cs`, `PointDistil.cs` |
| The Quote look for sermon points (full screen and lower third) | `Core/Sermon/QuoteCards.cs` |
| Make Slides: "Points and quotes as Quote cards" (this PC's setting) | `MainViewModel.FollowSermon.cs` (`AsQuoteCards`), `Views/Notes/MakeSlidesWindow.cs` |
| Settings: `followAutoShow`, `quoteLowerThird`, `quoteStill`, `sermonPreacher`, `makeSlidesQuoteLook` | `Infrastructure/AppSettings.FollowSermon.cs` |

**Ported line by line**: none (the Mac has no such feature).

**Not ported yet**: none. A Quote card is an ordinary slide, so a Mac shows it as made.
