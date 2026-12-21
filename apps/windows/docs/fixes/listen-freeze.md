# Fix: "Listen for scripture" froze at times and was slow (2026-12-21)

The church's report: Listen for scripture (the Bible window, Ctrl+B, with Whisper) "does work,
then it freezes out at times, and can be slow". The app's log from that afternoon showed the
UI thread blocked for longer and longer (258, 347, 586, 936, 524, 761 ms…) while it listened,
and then the app ended without a clean exit. The listener itself wrote nothing in the log, so
there was nothing to say what it was doing.

## How it was found

A new self-test section, **ListenSoak** (`Infrastructure/SelfTest.ListenSoak.cs`), plays a long
made-up sermon (Windows' own voice; 16 minutes, 48 references said in many ways: whole chapters,
chapter and verse split by a pause, repeats) into the real speech worker running Whisper, with
the real Bible window open. Every 30 seconds it notes the longest UI block, memory, handles and
how many listeners the media hub holds; at the end, how long each reference took from being said
to being offered. Run it with:

```powershell
pwsh apps/windows/scripts/self-test.ps1 -Only ListenSoak   # 15 minutes; 2 in a full run
```

It writes `listen-soak.csv` (one row per half minute) and `listen-soak-freezes.txt` (the UI
thread's stack at every block over a quarter of a second) beside the report.

A second tool was the speech worker on its own, transcribing a file: `MxUSlides.exe
--speech-worker --wav sermon.wav --engine whisper --model ggml-small.en.bin [--gpu off]
[--threads N]`. It prints a `pace` line per piece (seconds of speech, seconds of work), which is
how the speeds below were measured.

## What was wrong, and what changed

1. **Every thumbnail ever drawn stayed in memory.** A `SceneView` (anything that draws a slide)
   listens to the media hub's `MediaReady`, so it can redraw when a picture finishes loading.
   The hub lives as long as the app, and an event holds whoever listens to it, so no view was
   ever freed. Each passage the spotter offered becomes slides in the Bible window, with a
   thumbnail per slide: a whole chapter is 30 to 50. In the 16-minute soak the hub's listeners
   went from 370 to 729 and kept climbing, and each `MediaReady` went to all of them.
   *Now* a view listens through a small go-between that holds it weakly
   (`SceneView.MediaListener`), and stops listening when it's taken off screen.
2. **Each offered passage drew all its thumbnails at once, on the UI thread.** The Bible window
   built a picture for every slide of the passage, even the ones scrolled out of its strip.
   *Now* a tile's picture is drawn only while the tile is on screen (`BibleWindow.PageView`), and
   the large preview is drawn again only when it's a different slide (it used to be redrawn on
   every live mark and status change).
3. **"John chapter three … verse sixteen" became the whole of John 3.** A preacher pauses before
   the verse; Whisper hears the two halves as two sentences, and the first alone names a whole
   chapter. *Now* the spotter (`ScriptureSpotter.Hold/Settle`) keeps a whole chapter said at the
   end of a sentence for up to 4 seconds: if the next sentence carries on with a verse ("verse
   eight", "sixteen"), the verse is offered; if not, the chapter is (a preacher does say "Psalm
   23"). Whisper also writes "Philippians four thirteen" as "Philippians 4-13", which typed means
   chapters 4 to 13; spoken, it is now read as 4:13.
4. **Whisper was slow on the processor.** 0.5 to 1 second of work for each second of speech on
   this laptop, so references came several seconds late and, when the PC was busy, sound was
   dropped. *Now* it runs on the graphics card (below).
5. **Nothing grows without end.** The spotter keeps its last 64 passages (it kept every one).

## Whisper on the graphics card

`Whisper.net.Runtime.Vulkan` 1.9.6 (MIT, the same author and version as Whisper.net) is
whisper.cpp built for Vulkan, which every recent NVIDIA, AMD and Intel driver supports. Measured
on this laptop (i5-10500H, GTX 1650 Max-Q), transcribing the same 5½-minute sermon
(283 s of speech in 78 pieces):

| Where | Work per second of speech | Slowest piece |
|---|---|---|
| Processor, 6 threads (before) | 0.53 s | 3.5 s |
| Processor, 4 threads | 0.58 s | |
| Processor, 8 threads | 0.61 s | |
| Intel UHD chip, through Vulkan | 0.62 s | |
| GTX 1650, with flash attention | 0.36 s | |
| **GTX 1650, without flash attention (now)** | **0.11 s** | **0.6 s** |

The words heard were the same on the card as on the processor (one full stop different).

So the worker (`WhisperWorker.Run`):
- asks Vulkan for the list of cards (`VulkanDevices.cs`) and uses the first *dedicated* one,
  through `WhisperFactoryOptions.GpuDevice`. The Intel chip is skipped: on it Whisper is slower
  than on the processor. A laptop with no dedicated card (or no Vulkan) stays on the processor.
- turns flash attention off on the card (it is three times slower there) and keeps it on the
  processor.
- if the card's build won't start, it says so (`{"t":"nogpu"}`) and the app starts a new worker
  on the processor (`SpeechListener`: `--gpu off`), and only if that fails too, Windows' own
  recognizer. The strip says which, as before.
- six threads stays the processor's setting: four and eight were both slower.

## The log

The listener now writes, in `Logs\mxu-slides-<date>.log` (never the sermon's words):

```
Listen for scripture: starting Whisper (ggml-small.en.bin, 6 threads) on "Microphone" (inputs mixed)
Listen for scripture: ready (Whisper small.en, on the graphics card (NVIDIA GeForce GTX 1650 with Max-Q Design))
Listen for scripture: offered John 3:16
Listen for scripture, minute 3: 13 lines heard, 3 passages offered, Whisper 0.11 s of work a second (0 dropped so far), lines 4.1 s after their piece began (worst 8.4 s), CPU 40% of one core
Listen for scripture: the speech worker ended (exit code -1)
Listen for scripture: stopped after 16.5 min: 190 lines heard, 48 passages offered, …
```

and notes and failures as warnings. The hang watch's "UI thread blocked" line now says what the
UI thread was doing when it can tell (`UiWork.cs`: "during: Bible window: drawing the passage").

## Not verified

- The soak runs on this laptop without the rest of a Sunday's show (motion backgrounds,
  overlays, a 4,500-document library). The church's log had those running too.
- Why the app ended without a clean exit on 21 December wasn't proven: no hang report was
  saved (that needs five seconds without an answer), and no crash report. The log will now say
  much more if it happens again.

## For PORTING.md

- Windows-only: Whisper on the graphics card (Vulkan), `VulkanDevices`; the long-sermon soak
  (ListenSoak); Listen for scripture's log lines; UiWork labels on hang-watch lines.
- Windows-only: the spotter waits up to 4 s for a verse after a whole chapter.
