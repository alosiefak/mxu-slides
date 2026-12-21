# Phase 20: Whisper, the scripture listener's better ears

## What it is

The scripture spotter and the live captions (HOW-IT-WORKS section 59) listen to the preacher and turn speech into words. Until now only **Windows' own recognizer** (`System.Speech`) did that. It works offline, but it is weak on real preaching: it heard "Grace is not something you earn" as "Greece is not something you learn".

Phase 20 adds a second recognizer, **Whisper**. Whisper is OpenAI's open speech model. Here it runs through **whisper.cpp** (a C++ version of it) and the **Whisper.net** NuGet package, entirely on the laptop. No sound and no words leave the computer, and nothing is downloaded: the model is a file the church copies onto the laptop.

Beside **Listen for scripture** in the Bible window there is now a picker:

- **Windows (built in)**, the default. Nothing changes for a church that never touches the picker.
- **Whisper (more accurate)**. It is greyed when the model file is missing or doesn't look right. Its tooltip says why, and Listen then uses Windows' recognizer.

The choice is a setting on this PC (`speechEngine` in `settings.json`). It is not in the library, so a Mac never sees it.

## Setting it up on the church laptop

1. Copy `ggml-small.en.bin` (the "small" Whisper model, English only, about 466 MB) onto the laptop.
2. Either put it in a folder called `Models` beside `MxUSlides.exe`, where it is found by itself, or open **Settings › Assistant › Speech** and press **Browse…** to point at it. A file chosen in Settings wins over the `Models` folder. **Default** goes back to the `Models` folder.
3. In the Bible window (Ctrl+B), choose **Whisper (more accurate)** beside Listen, then press Listen. The status line says "Listening (Whisper small.en, cpu, on this PC only)" after a few seconds, once the model has loaded.

The church's model was checked on 21 December 2026: 487,614,201 bytes, SHA-256 starting `c6138d6d` and ending `c41e5d`.

## How it works

### The same worker process

Whisper runs inside the same **speech worker** as Windows' recognizer: a second copy of the app, started as `MxUSlides.exe --speech-worker --engine whisper --model <file>`, with no window and below-normal priority. The app sends it sound down the same pipe (16,000 samples a second, one channel), and it sends back the same lines of JSON. So:

- If Whisper's native code crashes or hangs, only the worker dies. The show carries on.
- The spotter (`ScriptureSpotter`, `SpokenScripture`) and the captions read Whisper's words exactly as they read Windows'. "John three sixteen" and "John 3:16" both work, because `SpokenScripture` already reads both.

The code is in `MxU.Slides.Assistant/Spotting/`:

| File | What it does |
|---|---|
| `SpeechEngine.cs` | The rules: which engine, where the model is, whether the file looks right, when to fall back. Pure, tested with no model. |
| `WhisperChunks.cs` | Cutting the sound into pieces (`WhisperChunker`), joining their words (`WhisperJoiner`), tidying Whisper's text (`WhisperText`). Pure, tested with made-up sound. |
| `WhisperWorker.cs` | Whisper inside the worker: load the model, hear each piece, write JSON lines. |
| `SpeechWorker.cs` | Reads `--engine` and `--model`, and tries Whisper first when asked. |
| `SpeechListener.cs` | The app's side: starts the worker with the right switches, reads Whisper's pace, and starts a Windows worker if Whisper dies before it's ready. |

The app's side is `ViewModels/MainViewModel.Whisper.cs`, the picker in `Views/Assistant/SpotterStrip.cs`, and the model setting in `Views/Assistant/SpeechModelSettings.cs`.

### Cutting the sound into pieces

Windows' recognizer hears word by word. Whisper hears a whole piece of sound at a time. Pieces must be short so that a reference reaches the operator within a few seconds. They should also end where the preacher pauses, so that no reference is cut in half. `WhisperChunker` does this:

- **A pause ends a piece.** Once a piece is at least 2 seconds long, 0.6 seconds of quiet closes it.
- **A long sentence is cut anyway** at 8 seconds. The next piece then starts 1 second *before* the cut, so the word on the cut is heard whole once.
- **Quiet is never sent.** Whisper invents words in silence ("Thank you."), so quiet stretches are thrown away. Only 0.3 seconds before the first word is kept.
- **"Quiet" is judged against the room.** Every 30 ms the loudness is measured. The quietest level is tracked (it drops at once and creeps up slowly), and speech is anything three times louder. A hall's steady hum becomes the room's quiet after a moment.

### Joining the pieces

Because of the overlap, two pieces can hear the same words. `WhisperJoiner` takes out the words heard twice. It also **holds back the last three words** of a piece that was cut mid-sentence. Those words were said right on the cut. The next piece hears them again, with what follows. Without this, "John three | sixteen" would be offered as John 3 first, and then as John 3:16. If the next piece heard the held words differently, its version wins, because it heard them in context. A pause, or the end of the sound, lets held words go.

### Helping Whisper spell

Whisper can be given a **prompt**, which it takes as what was said just before. Ours is the list of the Bible's 66 books as the app spells them, then "Turn with me to John 3:16 and Romans 8:28." So it writes "Habakkuk" and not "Habacuc", and it tends to write references with digits. Each piece starts from the prompt alone (`WithNoContext`), so one mishearing doesn't carry on into the next piece. Whisper sometimes writes the prompt back over near-silence, and it labels sounds ("[BLANK_AUDIO]", "(music)"). `WhisperText.Clean` takes both out.

### Keeping up

Whisper is made for 30-second pieces. Left alone, whisper.cpp pads every piece to 30 seconds and does all that work, so a 3-second piece cost as much as a 30-second one. Measured on this laptop: **about 3 seconds of work for each second of speech**, so it could never keep up. Our pieces are at most 8 seconds, so Whisper is told to look at a little under 9 seconds (`WithAudioContextSize(448)`: its encoder looks at 50 steps a second). With flash attention also on, that fell to **about 0.4 seconds of work per second of speech**, on 6 threads.

Live, at most two pieces wait for Whisper. If a third arrives, the oldest waiting piece is dropped and counted, just as Windows' recognizer drops old sound. The strip shows the pace beside the processor use ("Whisper: 0.40 s of work a second"). It turns amber above 0.8, or as soon as a piece has been dropped.

**Measured on this laptop** (i5-10500H, 6 cores and 12 threads; other programs were running, including another self-test):

| What | Result |
|---|---|
| Unit test, a 21-second synthetic sermon, read from a file | 0.40 s of work per second of speech, 6 threads (0.86 s/s while a full self-test ran beside it) |
| Self-test, the same sermon played into the real worker at speaking speed | 0.33 and 0.35 s of work per second of speech (two runs), nothing dropped; 152–170% of one core averaged over the 22 s, about 13–14% of the PC |
| Published single-file build, one sentence from a file | 1.24 s of work for 4 s of speech (0.31 s/s), first piece included |
| Loading the model | 0.6 s (the file was already in Windows' cache) |

Whisper uses several cores at once on purpose: about 6 × 0.4, so roughly 2½ cores, or a fifth of this PC, while someone is speaking. The worker runs below normal priority, so the show's threads always get the processor first.

### GPU

The laptop has a GTX 1650. Whisper.net has a Vulkan runtime and a CUDA runtime, both MIT licensed. Neither is shipped. The processor build keeps up with speech with room to spare, works on any PC, and adds about 2 MB. A GPU runtime would add many megabytes (CUDA's libraries add hundreds), plus a driver dependency on Sunday morning, for a gain we don't need. `RuntimeOptions.RuntimeLibraryOrder` is set to the processor builds only (with AVX, then without), so a GPU library left on the PC is never picked up by accident.

### When Whisper can't start

There are three layers, and each one ends with Windows' recognizer listening and the strip saying why:

1. **No usable model file** (missing, too small, or not starting with whisper.cpp's "ggml" mark). The app doesn't even try Whisper. The picker is greyed with the reason. If Whisper was chosen earlier, the strip's amber line says "Whisper can't be used (…), so Windows' recognizer is listening".
2. **The model won't load** (a damaged file, a missing native DLL). The worker catches the error before it has read any sound. It writes a `note` line and listens with Windows' recognizer on the same sound. This was seen in a published build before the fix below: "Native Library not found", then Windows listening.
3. **Whisper's native code crashes the worker before it's ready.** `SpeechListener` sees the worker end before its `ready` line and starts a Windows worker in its place. The self-test's broken model (right size, right "ggml" mark, nonsense inside) crashes whisper.cpp this way, and the strip said "Whisper stopped before it was ready, so Windows' recognizer is listening."

After Whisper is ready, a crash ends listening exactly as a crash of Windows' recognizer always has: "The speech recognizer stopped." Press Listen again.

## Packages

| Package | Version | Licence | What it adds to the publish folder |
|---|---|---|---|
| Whisper.net | 1.9.6 | MIT | The .NET wrapper (one small DLL, in the single-file .exe) |
| Whisper.net.Runtime | 1.9.6 | MIT | whisper.cpp for the processor: `whisper.dll`, `ggml-whisper.dll`, `ggml-base-whisper.dll`, `ggml-cpu-whisper.dll` in `runtimes\win-x64` (about 2.2 MB) |
| Whisper.net.Runtime.Metal | 1.9.6 | MIT | Pulled in by the runtime; Apple-only files, none on Windows |
| Microsoft.Extensions.AI.Abstractions | 11.1.0 | MIT | Pulled in by Whisper.net (a small DLL) |

The model file is **not** in the repo or the zip.

## Tests

- `tests/MxU.Slides.Assistant.Tests/WhisperTests.cs`:
  - Cutting the sound: a pause ends a piece, silence is never sent, a long sentence is cut with a 1-second overlap, a pause after a cut lets the held words go, and a hum is taken as quiet.
  - Joining: words heard twice are said once, a reference on the cut is never offered half heard, the new piece's version wins, and a pause lets held words go.
  - Cleaning: sound labels and prompt echoes are taken out.
  - Engines: Windows is the default, the model path, the model file checks, the fall-back rules, and a worker that can't load Whisper writes nothing (so Windows can take over).
  - `ASynthesizedSermonIsHeardByWhisper` runs the real model on a sermon made by Windows' synthetic voice. It checks that John 3:16 ("John chapter three verse sixteen"), Habakkuk 2:4 and Romans 8:28 ("Romans eight twenty eight") are all spotted. It is skipped when the model isn't on the PC (`MXU_WHISPER_MODEL`, or `models\ggml-small.en.bin` in a folder above the tests).
- Self-test section **Whisper** (`Infrastructure/SelfTest.Whisper.cs`), with pictures `wh-1` to `wh-3`. With no model, Whisper is greyed and Settings says why. With the model, the same sermon is played at speaking speed into the real worker, Whisper spots all three references, and its pace is checked (under 1 s of work per second, nothing dropped). With a broken model, Windows' recognizer takes over and the strip says why.

## Limits

- **English only.** `small.en` does not understand Yoruba. Choose Windows (built in) for a Yoruba sermon, or expect nonsense words, which the spotter will mostly ignore.
- **Only Windows' synthetic voice has been tried.** It has not been tried with a real preacher, a real microphone, a hall's echo, or a real sound card input. Expect less than the test's perfect score.
- **A reference arrives a few seconds late:** after the preacher's next pause (or at most 8 seconds), plus about half a second of work per second of speech.
- **The first press of Listen takes a few seconds** while the 466 MB model loads.
- **The published build.** In the single-file .exe, Whisper.net couldn't find whisper.cpp's DLLs, so Whisper always fell back to Windows. The fix is a small target in `MxU.Slides.Windows.csproj` (`WhisperBesideTheExe`). It keeps the four DLLs beside the .exe in `runtimes\win-x64`, and leaves out the x86 and ARM copies. After the fix, the published worker ran Whisper on a sentence. The full app and the self-test were only run from the ordinary build.
- The sermon summary's transcript (`--speech-worker --wav`) still uses Windows' recognizer. The worker can already run Whisper on a file (the unit test does), but wiring it into Service report › Sermon summary is left for later.

## For PORTING.md

- **Windows-only:** Whisper as a second speech recognizer for the scripture spotter and captions (`Assistant/Spotting/SpeechEngine.cs`, `WhisperChunks.cs`, `WhisperWorker.cs`; `ViewModels/MainViewModel.Whisper.cs`; `Views/Assistant/SpeechModelSettings.cs`). It uses the per-PC settings `speechEngine` and `whisperModelPath`, and nothing in the library. The Mac app has no scripture spotter.
- **Not ported yet:** none. (Not built: Whisper for the sermon summary's transcript, and a GPU runtime.)
