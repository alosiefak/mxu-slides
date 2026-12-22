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
- The full suites were run while a film was rendering on the same laptop, which had the processor nearly full. Two unit tests failed and passed when run alone; the full self-test ran out of its 45 minutes. See the last commit for the rerun.

## Not checked

- The church laptop, the church projector or TV, and the sound in the room.
- The full five minutes without a break: the runs jumped the clock forward between the parts.
- The separate stream picture and the ATEM: only the ordinary church screen was looked at.
- A real sleep and wake: the tests move the clock instead.

## Good to know

- When it joins late, the film can be up to about a second behind for its first two seconds, then it is put right.
- It is only as right as the laptop's clock.
- A film that has been trimmed or slowed in the media editor is refused, with the reason.
