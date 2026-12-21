# Phase 21: updates from inside the app

## What it does

The Windows app changes quickly, and the church laptop shouldn't need someone with a terminal
every time. Now the app finds new versions, downloads them and installs them itself. It is
always a person who says "go", and never in the middle of a service.

What the operator sees:

- **A slim bar at the top of the main window** when a new version is out:
  *Update available: 2026.12.22.1 · What's new · Update now · Later*. It is a bar, never a
  pop-up over the show. **Later** hides it until a newer version comes out, or until the app
  next starts.
- **Help › Check for Updates…** checks at once, and says "newest version" or why it couldn't check.
- **Help › Go Back to the Previous Version (x)…** appears after an update, to undo it.
- **Help** also shows this copy's version, as does **Settings › About**, which also has
  **Check for updates automatically** (on by default).

## Why it is built this way

A church relies on the app every Sunday, so the design starts from "what could go wrong":

| Worry | What the app does |
|---|---|
| Updating during a service | **Update now** is refused while anything shows on an output, or a recording or stream runs. It says why on the bar. On a Sunday between 06:00 and 14:00 it asks "It's Sunday morning. Update anyway?" The automatic check only ever shows the bar. |
| A broken or swapped download | update.json gives the zip's exact size and SHA-256 fingerprint. The zip is checked before anything is touched. A mismatch deletes it and says so. Downloads come only over HTTPS from github.com and *.githubusercontent.com. Every redirect is checked too. |
| The new version doesn't start | The old version is kept as `MxU Slides.previous`. If the new one hasn't said "started OK" within 90 seconds, or it crashes, the old one is put back and started. It then says "The update to X didn't start, so you're back on Y." |
| Losing the library | A library backup is made first (a `.mxubackup` in the library's Backups folder), and the bar says where. The library itself lives elsewhere (%APPDATA%) and the update never touches it. |
| Losing Whisper's model | The `Models\` folder isn't in the zip. Anything in the old install that the new one lacks is carried across: Models, a font someone added, anything. |
| Needing admin rights | The app is installed per user (`%LOCALAPPDATA%\Programs`), so no. |
| A copy that isn't installed | Only the copy in the install folder updates itself. A copy run from a build folder or an unzipped Desktop folder still shows the bar. Its **Update now** says "Install this app with install.ps1…" and offers the release page. |

## How it works, step by step

The logic is in `src/MxU.Slides.Core/Updates` (no WPF, so it is unit tested). The window parts
are in the app.

1. **Check** (`UpdateClient.CheckAsync`). The app asks GitHub for the fork's releases:
   `GET https://api.github.com/repos/alosiefak/mxu-slides/releases?per_page=10`. It sends no
   sign-in and nothing personal, just the name `MxU-Slides-Windows-Updater`. `ReleaseFeed.Newest`
   picks the newest release tagged `win-v…`, skipping drafts, pre-releases and Mac tags, and
   reads its `update.json`. If that version is newer than this copy's (`AppVersion`: numbers
   compared one by one, so `2026.12.22.10` beats `2026.12.22.9`), the bar shows.
   It checks 30 seconds after the window opens and every 6 hours (`MainViewModel.Updates.cs`).
2. **Update now** (`MainViewModel.UpdateNowAsync`):
   1. The rules (`UpdateRules`): nothing live, no recording or stream, this is the installed
      copy, Windows is new enough. On a Sunday morning, it asks.
   2. A library backup, made with the app's own backup feature.
   3. The download, to `%LOCALAPPDATA%\MxU Slides\Updates\<version>\`. The bar shows progress
      and a Cancel button. A download cut short is kept as `.part` and picks up from where it
      stopped next time (an HTTP "Range" request). If the server won't do that, it starts again.
      Then the size and SHA-256 check.
   4. Unzip to `MxU Slides.new` beside the install, and check `MxUSlides.exe` is in it.
   5. If a slide went live during the download, stop there. The download is kept for later.
   6. The app copies itself to `Updates\applier\` and starts that copy as
      `MxUSlides.exe --apply-update --staging … --target … --wait-pid … --relaunch`. Then it
      closes the normal way, so everything is saved.
3. **The applier** (`UpdateRun.Run`, started by `AppUpdates.RunApplierIfAsked`). This is the
   same exe, but it opens no library and no main window, just a small "Updating MxU Slides…"
   window. It:
   1. waits (up to 60 s) for the old app to close. If it never does, nothing is changed;
   2. renames the install to `MxU Slides.previous` (an older `.previous` is deleted first) and
      `MxU Slides.new` to the install. These are two renames on one drive, and each one either
      happens completely or not at all;
   3. moves across whatever the old install had and the new one doesn't (`UpdateApplier.CarryOver`);
   4. starts the new version with `--updated-from <old version>` and waits for its
      `Updates\started-ok.txt`. The new version writes that file once its window is up;
   5. if no marker comes within 90 s, or the new version quits first, it stops the new version,
      moves the carried files back, and renames `.previous` back to the install
      (`UpdateApplier.Restore`). It then starts the old version with `--update-failed <version>`.
   Each run adds a line to `Updates\update-history.txt`.
4. **First start of the new version.** A one-time note says "Updated to X. What's new: …" (the
   notes were saved beside the download). The next check tidies `Updates\`: it removes the
   applier's copy and old downloads.
5. **Go back.** This is the same applier with `--go-back`. After the app closes, `.previous` is
   renamed to be the staging folder, and the same swap runs. Today's version becomes `.previous`,
   so you can go forward again.

## Making a release (the lead)

On the laptop that builds releases, in the main checkout:

```powershell
pwsh apps/windows/scripts/release.ps1 -Version 2026.12.22.1 -Notes "Updates now come from inside the app."
```

- It refuses unless the checkout is clean, on `main`, and the same as `origin/main`.
- It runs `scripts/unit-tests.ps1`, then `scripts/publish.ps1 -Version …`. That stamps the
  version into the exe. Without `-Version` it uses today's date and time, `yyyy.MM.dd.HHmm`.
- It writes `artifacts\update.json`: the version, zip name, size, SHA-256, the notes, and
  `minWindows`.
- It prints the exact `gh release create win-v… <zip> <update.json> …` command. That is a dry
  run. Add `-Publish` to run the command.

Write the notes for the church, a few plain lines, because they show under "What's new".

## How the church updates

- Update on a **Saturday** (or any weekday), not Sunday morning. When the bar shows, press
  **What's new**, then **Update now**. The app backs up, downloads, closes, and comes back on
  the new version within a minute or two.
- If something about the new version is wrong, use **Help › Go Back to the Previous Version**.
- If the laptop is offline, nothing happens: the check is silent, and the show never needs the internet.

## Limits

- Only the copy installed by `install.ps1` updates itself. The first install of a Phase 21
  build is still done by hand.
- The updater keeps one previous version, not a history. After an update that didn't start
  (and was rolled back), there is no previous version left to go back to: the version before
  last was cleared to make room, and the version that was put back is the current one again.
- Tried by hand on this PC (not part of any automatic test): two real published builds
  (2026.12.20.1 and 2026.12.22.1) on a scratch install (`MXU_SLIDES_INSTALL_DIR`), with the
  fake feed. Update now was pressed through Windows UI Automation. The backup, the 200 MB
  download, the copy of the 460 MB exe, the swap, the carried Models folder and the
  "started OK" check all worked, in about 15 seconds. A deliberately broken "new version" was
  rolled back, and the old one restarted and said so.
- The real GitHub release was not tried: nothing has been published. The automatic tests never
  replace a real 460 MB install. The unit
  tests use a fake feed on 127.0.0.1 and a stand-in exe. The self-test checks the bar against
  the same fake feed and never replaces itself.
- `MXU_SLIDES_UPDATE_FEED` (or the `UpdateFeed` setting) points the app at another feed, for
  tests. `MXU_SLIDES_INSTALL_DIR` points "the installed folder" somewhere else, to try a real
  update on a scratch install.

## Tests

- `tests/MxU.Slides.Core.Tests/Updates/UpdateLogicTests.cs` covers:
  - reading and comparing versions (`yyyy.MM.dd.N` and `0.1.0`);
  - the release list (drafts, pre-releases and non-`win-v` tags skipped);
  - update.json checks and the GitHub-only address rule;
  - the Sunday and live rules, "Later", the installed-copy rule and the rollback decision;
  - the applier's command line.
- `tests/MxU.Slides.Core.Tests/Updates/UpdateFlowTests.cs` runs the whole flow against
  `FakeUpdateFeed`:
  - check, download through a redirect, then verify;
  - a wrong fingerprint is deleted;
  - a cut download is resumed;
  - stage, swap and carry-over of `Models`;
  - rollback when the marker never comes, and when the new app crashes;
  - giving up when the old app won't close;
  - going back, and refusing a zip without the exe.
- The self-test section `Updates` (pictures up-1 to up-4) checks:
  - the bar;
  - Update now refused while a slide is live;
  - "install it with install.ps1";
  - What's new;
  - Later, and a newer version bringing the bar back;
  - Settings › About.

## For PORTING.md

- **Windows-only:** updates from inside the app (Core/Updates, MainViewModel.Updates.cs,
  Views/UpdateBanner.cs, Infrastructure/AppUpdates.cs, scripts/release.ps1). The Mac app is
  distributed differently and has no twin.
- **Ported line by line:** none.
- **Not ported yet:** none.
