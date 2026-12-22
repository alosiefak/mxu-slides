# Phase 28: the countdown that lands on midnight

Branch `phase28/exact-countdown`, from `main`, 22 December 2026. Separate from Phase 27, so it can be released on its own before 31 December.

## Done

- The timing rules, with a pretend clock in the tests (`Core/Countdown`).
- The window, the bar (in the usual layout and in Volunteer Mode), starting by itself, joining late, staying on the clock, holding the last picture.
- Practice, labelled, which never changes the real plan.
- The app's own numbers and year when the film is missing or stuck, and trying a failed film again.
- HOW-IT-WORKS section 82, and a page for volunteers.

## Checked with the real film

- From the start, half-way, after a restart, after a pause, through the last ten seconds and at zero, on a stand-in screen, with pictures looked at. In the runs that passed it was at most 0.2 seconds from the clock, once the first second or two of joining was over.
- The real app was opened 45 seconds before a pretend midnight, stopped as in a crash, and opened again. It joined by itself both times.

## Test runs

- All 35 countdown unit tests and the whole `Countdown` self-test section pass.
- The first full run shared the laptop with a film render and was not reliable. It was done again on a free laptop: 4,681 of 4,691 unit tests passed, 9 were skipped and 1 failed; 1,480 self-test checks passed and 1 failed.
- The self-test failure (a half-hidden Overlays button) passed when its section was run again.
- The unit test failure is not from this branch. `ATrackStillEndsOnTimeWhenThePoolIsBusy` also failed for `main`, unchanged, in 5 of 7 runs from other folders, and it passes when run alone. The cause has not been looked into.

## Not checked

- The church laptop, the church projector or TV, and the sound in the room.
- The full five minutes without a break: the runs jumped the clock forward between the parts.
- The separate stream picture and the ATEM: only the ordinary church screen was looked at.
- A real sleep and wake: the tests move the clock instead.

## Good to know

- When it joins late, the film can be up to about a second behind for its first two seconds, then it is put right.
- It is only as right as the laptop's clock.
- A film that has been trimmed or slowed in the media editor is refused, with the reason.
