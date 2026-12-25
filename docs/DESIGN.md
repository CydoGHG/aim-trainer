# Aim trainer: design

## What it is for
A native Windows aim trainer for one player and their friends. It finds the player's weak spot, explains every
mistake (overshoot, undershoot, off-axis, late, shaky tracking), says what to train next, and finds a sensitivity for
Valorant, CS2, Apex, Overwatch 2, Fortnite and Rainbow Six Siege.

Decided by the owner: native app, low input lag; the six games; balanced test first; roughly 5 minute sensitivity test,
refined during training; findings, graphs and a mouse path replay per flick; simple profiles with a shared leaderboard;
clean, minimal, dark look without distractions.

Profiles stay on the PC. The optional online leaderboard works without an account.

## Approaches considered
1. **C# with the compiler built into Windows, plus OpenGL and raw input called directly (chosen).** Nothing to
   install to build or to play, one small exe to give to friends, full control over input timing.
   Cost: C# 5 syntax only, and we write the small engine ourselves.
2. Godot or Unity. Faster to make pretty, but a large install and less control over when mouse input is read.
3. Rust or C++ with Direct3D. Lowest overhead, but needs a multi-gigabyte toolchain, for a gain that is small next to
   monitor and mouse delay.

## Rules for all code
- C# 5 only (`csc.exe` 4.8 from the .NET Framework): no `$""`, `?.`, `nameof`, `=>` members, `out var`, tuples,
  auto-property initialisers, `using static`, or exception filters.
- References allowed: System, System.Core, System.Drawing, System.Windows.Forms, System.Web.Extensions, System.Security. No downloads.
- 64-bit. Nothing allocated per frame or per mouse report in the play loop.
- `src/Core` is pure logic: no window, no OpenGL, no clock, no static mutable state. Everything there is testable.
- Angles are degrees. Yaw grows to the right and is unwrapped, pitch grows upwards. Times are seconds from run start.
- Culture-invariant number parsing and formatting everywhere (the PC is German).
- Never write outside the data folder. Never send anything over the network.

## Layout
    src/Core/       Contracts.cs (shared types), games, scenarios, analysis, coach, sensitivity finder, storage
    src/Platform/   raw mouse, window, OpenGL, 2D and 3D drawing, text, sound, clock
    src/App/        screens and the play loop
    tests/          CoreTests.cs, a console program: one PASS/FAIL line per test, exit code 1 on any failure
    toolbox/        build.py, test.py, shots.py and their tests, listed in README.md
    dist/           AimTrainer.exe and data/ (never deleted by a build)

## Input and timing
A dedicated high-priority thread owns a message-only window, registers for raw mouse input and stamps every report with
QueryPerformanceCounter. It pushes to a preallocated lock-free ring buffer. Each frame, right before drawing, the play
loop drains the ring in order, so a click is judged against the aim at the moment of that report, not at frame time.
Every report becomes an `AimSample`. No acceleration, no smoothing. Vsync is off by default, with an optional frame cap.

## Scenarios
| id | name | skill | length |
|---|---|---|---|
| wide_flick | Wide flicks | Flicking | 60 s |
| micro | Micro adjust | Micro | 60 s |
| switch | Target switch | Switching | 60 s |
| track_smooth | Smooth tracking | Tracking | 60 s |
| track_react | Reactive tracking | Tracking | 60 s |
| speed_grid | Speed grid | Speed | 60 s |

Balanced test: all six, 30 s each, in a fixed order. Flick scenarios show one static target at a time (switch shows
three, speed_grid shows three) and spawn the next from the last target's position, so direction and distance are known.

## Analysis of one flick
Start: the target's spawn, or the previous kill if later. For each flick:
1. Resample the path to 1 ms and smooth speed with a zero-phase filter (about 7 ms, so 125 Hz to 8000 Hz mice agree).
2. Reaction: first time speed passes 5 % of peak (at least 8 deg/s) and stays above for 15 ms.
3. Primary movement end: after the main speed peak, the first zero crossing of speed along the target axis, or the
   first local minimum below 12 % of peak, whichever comes first.
4. Error at that point, along the start-to-target axis and across it. Beyond the far target edge is **overshoot**,
   short of the near edge is **undershoot**, inside is **clean**, along-axis fine but outside sideways is **off-axis**.
5. Corrections: later speed peaks above a noise floor. Also correction time, path efficiency, peak speed, click error,
   and hesitation (on target but no click yet).

## Analysis of tracking
Time on target, mean error, lag (best cross-correlation shift between aim and target speed), ahead or behind bias, and
shake (aim speed left after removing the target's motion, above about 4 Hz), reaction after direction changes.

## Sensitivity finder
Works in cm/360, which is the same in every game. Start from the current sensitivity, or 40 cm if unknown. Test five
steps (0.70, 0.84, 1.00, 1.19, 1.41 times), two rounds each, shuffled and then mirrored so getting warm or tired cancels
out. The player is not told which is which; only the name of the current scenario is shown.

Every round of 33 s holds nine scenarios (SensScenarios.cs): wide flicks (18 to 40 degrees), short flicks (6 to 15), micro
adjustments (1.6 to 5, tiny target), target switching, slow and fast tracking, slow and fast direction changes, and the
head line (a head at one height that walks, turns and stops). Their order is random and reversed in the second round at the
same value. Up and down has no scenario of its own: flicks go in every direction, and cm/360 is the same for both axes.

- Quick test: one part of ten rounds, 5.5 minutes of play. Full test: three such parts, 16.5 minutes, with breaks. The first
  part of a full test is a quick test, so a quick test can be made a full one.
- The seed of each round says which test, part and round it is (SensPlan.cs). What is left of a stopped test follows from the
  saved points alone, so it survives a restart. It can be continued for two weeks.
- Refining: values 15 % apart around the best one, two rounds each of 24 s, with only the four scenarios that are most
  uncertain or disagree most. The missing ones are filled in from their curves and the rounds count for less.

Scoring: a round is cut into its scenarios and each is analysed on its own. Its parts (speed, first shot, landing,
corrections, straightness, or time on target, error, lag, shake, reaction to turns, height on the head line) make one score
per scenario, and the scenarios are weighed for the game. Fit a weighted parabola over log(cm/360), each test with its own
level and trend, clamp to the tested range, and report a range and a confidence instead of a falsely exact number. If the
curve is flat, say so and keep the current sensitivity. Older data counts less. Rounds from before the scenarios are on
another scale: they are used alone or not at all.

Per scenario the same curve is fitted, but nine questions at once need stricter limits (0.5 % chance each). What does not
pass is shown as open. A scenario disagrees when it still clearly gets better at the point where all the others together are
best, and its own best value is more than 20 % away.

Tested with simulated players whose best value is known (CoreTestsSensAll.cs; `--sens-study` for the long version). Average
error in Valorant, the finder before (flicks and one kind of tracking) and now, for the same time of play:

| Player | Before | Quick | Full |
|---|---|---|---|
| overshooter | 6.6 % | 4.1 % | 3.5 % |
| shaky tracker | 4.4 % | 3.6 % | 3.3 % |
| slow arm | 5.5 % | 4.8 % | 4.7 % |
| all-rounder | 3.3 % | 2.7 % | 1.6 % |

Without a real difference it names a winner in 4 % of quick tests, as before. A quick test gives an answer of its own for
about one scenario in six, a full test for about two in three.

## Sharing
Files are written beside the old one and put in its place in one step (`FileSwap`), so there is never a moment without the file.
`File.Replace` has such a moment: never use it here.

Each profile is one file in the data folder, and the leaderboard is built from all files found there. The data folder can
be pointed at any shared or cloud-synced folder, so friends on other PCs see each other without a server.

## Verifying without touching the owner's mouse
`AimTrainer.exe --shots <dir>` draws every screen from made-up data into an off-screen buffer behind a hidden window and
saves PNGs. It never shows a window, takes focus or captures the mouse. A simulated player with a known overshoot rate
feeds the tests, so the analysis is checked against a known truth.

## Added by the owner on 2026-12-24 (wins over anything above)
For the owner and others, each on their own PC, installed with a downloadable installer.
**No OneDrive or Google Drive**: remove the shared-folder idea. There is a live online leaderboard (see below), and
friends can also swap short score codes by copy and paste.

- **Targets**: ball, cube, square, fully customisable (size, speed, colours, outline) with saved presets. Size or speed
  changes make a run unranked; looks do not. Cubes are world-aligned real cubes and hits are a true ray against the
  real shape, never a round stand-in.
- **Scoped / ADS aim**: per game optics with zoom and that game's own scoped sensitivity setting. Right mouse button,
  hold or toggle. Field of view changes with the zoom, and degrees per count follow the game's rule. Rules we are not
  sure of are marked approximate in the app, and the player can correct them.
- **Drill library** groups 50 ranked drills and three warm-ups. `DrillArt` draws vector icons. The layout and bookmarks
  persist in device settings. The library indexes personal bests when it opens and draws just the visible rows.
- **Warm-ups**: ready playlists of about 3, 6 and 10 minutes that start slow and large and end at normal pace, and one
  that adapts to the player's current weak spot.
- **Suggestions after each round**: each finding names a drill that trains it and says why, and the drill can start
  with one click. If a suggested drill is not helping after several runs, say so and suggest a different one.
- **What AimLabs sells as Aimlabs+**: coach, adaptive difficulty, sensitivity finder, training programmes with daily
  goals, Valorant-specific training, detailed analysis, and short written lessons. Everything free, no accounts.
  Not copied: members' chat, shop discounts, battle pass tiers, and their pro players' video courses.
- **Peek reaction** (`react_peek`): enemies with head and body swing out from behind two walls, 15 per run, always the
  same mix of sides, tight and wide swings and short shoulder peeks. The body is `Hit.OnBody`, drawn by `Draw3D.Body`;
  it stands on the floor 8 m away. Time runs from the exact moment the shoulders pass the edge (`VisibleT`), never from
  a frame. A movement that began before, or within 100 ms, is no reaction.
- **Enemies that shoot back** (`Drill.Fire`): seconds after the first glimpse (`VisibleT`), divided by the difficulty and
  speed. The enemy then stays 0.6 s so that the lateness can be measured; clicks in that time are `ClickEvent.Late`, no
  hit and no miss. Being hit is a soft tint at the edge. `RunOptions.HoldFire` turns it off; such runs are not ranked.
- **Flash dodge** (`flash`, group Situations): 16 rounds, always the same mix: 2 without a flash, 2 without an enemy, 2
  flashes behind a wall. In `Flash.cs`, 80 degrees away or a wall between is safe, up to 1.5 s (Curve) or 2.25 s (Quick, High) blind when
  looked at. Eight animated models share the three flight paths. Each has a tinted wash that rises and fades once.
  Quick goes off after 0.5 s, Curve after 0.6 s, High after 1.0 or 1.6 s, always the same at normal speed (Valorant's
  values of 2026-12-25). They are in view for 0.45, 0.54 and 0.9 s at least. A quick one can hardly be dodged by reaction,
  so it does not decide what to work on, and the result says so. `RunRecord.Rules` marks runs with these times. Older
  runs are read as they were, but no longer ranked. The result shows how close the speed was to a real match.
  Pops are at least 4 s apart at every speed and difficulty. A darker option is available before the drill.
  The first uncovered frame triggers the approach sound. Detonation uses the model and bearing of the last pop.
  The mixer resamples the original mono PCM16 effects at device startup. It pans the throw and impact independently,
  softens a blocked blast and centres the ringing for exposed players. Ringing and the main flash cue have separate levels.
  In Flash rush, every throw has an enemy, the two fake rounds are replaced and each model appears twice.
  Results group uncovered detonations by flight path. Blind time during a peek is the intersection of the blind
  interval and the time from the enemy becoming visible to the end of the round. The replay graph uses angular
  distance to the fixed detonation point and marks the scored angle at the pop.
- **Situations with figures** (`Drills.Enemies`): all shoot back, seconds from the first glimpse in brackets.
  - `clutch` (1.25): 8 fights, 3 enemies each, behind different pillars. Half of the fights have two at once. The first
    shot loses the fight; its other enemies end as `TryEnd.FightOver`. Rounds are enemies, `Info.Fight` = 3.
  - `friend_foe` (1.1): 12 enemies and 6 friends, who differ in colour, shape of the head and a mark above it.
  - `smoke` (0.85) and `smoke_tap` (0.88) use the same spherical cover for rendering, hit tests and replays.
    `SmokeCover.Opening` computes the first visible part of the figure. The shader changes only the surface.
    The tap variant ends the peek on the first miss. Older Smoke runs retain their rectangular cover.
  - `turn_around` (1.4): 50 to 180 degrees to the side, visible at once. An arrow shows the side while out of view.
  - `survival` (1.6): every round 3.5 % faster, over after the third lost round (`Info.Lives`), never adaptive.
    Rounds = 60 is only a cap. Runs left early are not ranked.
- **Memory** (`memory`): 7 sequences of 3, 3, 4, 4, 5, 5 and 6 targets, 30 in all, places new each time. The lights follow
  a fixed clock (`Memory` in `Scenarios.cs`), so the replay can show them again without extra data. While shooting all
  look alike. Another target than the next ends the sequence, a shot beside them only costs time, 3 s without a hit end
  it as well. Rounds are targets (`Info.Sequences` = 7); those never reached count as `TryEnd.FightOver`. An average
  made-up player gets 25, a slow one 20 and a good one 28.
- **Spray** (`spray_light`, `spray_heavy`, `spray_quick`): 8 sprays each, patterns in `Sprays.cs`, made by hand and
  approximate. Bullet i lands at the aim plus place i of the pattern; the view does not kick and nothing is random.
  Bullets leave on a fixed clock from the press, whatever the frame rate. Letting go, an empty magazine or 4 s without a
  press ends a spray. Rounds are bullets, and bullets never fired count as not hit. `ClickEvent.Yaw/Pitch` is where the
  bullet went, not the aim. `RunRecord.Rules` = `Pattern.Rules`: raise it when a pattern changes. The first 5 bullets are
  counted on their own. A drift is named only when it is at least three bullets long, over 0.6 target radii, and most
  sprays go the same way (mean above 3.5 standard errors). Skill is Tracking, although `IsTracking` is false.
- **Walking** in `counter_strafe`, `peek_out` and `rooms` runs in 1 ms steps. A key takes effect from the next step.
  Rule set 2 uses 5.4 m/s running, 3.24 m/s walking and a 27.5% accuracy threshold inspired by
  [Riot's patch 3.0 notes](https://playvalorant.com/en-us/news/game-updates/valorant-patch-notes-3-0/).
  Acceleration and braking are trainer estimates. Full-speed release takes 87 ms to reach accuracy and reversing takes
  80 ms. Footsteps follow distance travelled after collision resolution. Walking is silent. Wall pressure still counts
  as moving. `RunRecord.Keys` saves changes to five bits, including the walk modifier. Rule set 1 retains the original
  acceleration, 1.4 m/s threshold and 100/50 ms braking in older recordings.
  - `counter_strafe`: 30 rounds. The target lights up after 0.12 to 0.6 s at full speed, then 0.9 s. The first shot decides.
  - `peek_out`: 20 rounds. A wall 1.2 m in front, the enemy 8 m away. They shoot after 1.4 s in the open, counted anew for
    every peek, also after the hit. Won = hit and back behind the wall. At most 9 s for one enemy.
- **Rooms** (`rooms`; `Info.Walk` = 2): `RoomsRun` in `Rooms.cs`, with the same speeds and steps of 1 ms; both drills share
  `Walking`. 16 rooms in a row, 8 hand-made ones twice each in shuffled order, one enemy per room in one of three places. The
  boxes of `RoomPlan` stop the player, block the view, stop bullets and are drawn, so the four can never differ.
  - Walls: the player is 0.6 m wide and is moved along X, then along Z, so walking into a wall at an angle slides along it.
    The speed stays what the keys make it: a wall is no way to stop for an exact shot. No head bob, no sway, steady speed.
  - Doors open one at a time. The next one opens when the room is won or lost, and the one behind closes. The enemy shoots
    after 1.4 s in view, counted anew each time they come into view. At most 10 s for one room.
  - Corners: in view when the shoulders or the middle of somebody standing there could be seen. Looked at when the
    crosshair stays within 9 degrees for 50 ms. **Left open**: never looked at, or only after more than 1 s. **Too wide**: it
    came into view while another one was unchecked, and both waited for 0.25 s. One mistake is never counted as both, unless
    the corner was not looked at at all.
  - The analysis (`RoomJudge`) and the replay play the saved keys and mouse reports once more. `RunRecord.Rules` =
    `RoomsRun.Rules`. Versions 1 and 2 reconstruct their own movement. Unknown versions retain the score without corners.
  - Drawing (`Draw3DRooms.cs`) needs no depth buffer: cells from far to near, and in a cell nothing is drawn before what it
    can hide.
- **Movement keys** are places on the keyboard (scan codes), so the layout does not matter, and can be changed on the start
  panel and in Settings. `RawMouse.Listen` registers the keyboard only while a walking drill runs, and records only the
  chosen keys, in one stream with the mouse. A pause lets go of all keys.
- **Detailed results** use `RunBreakdown` to join clicks to replay attempts by target ID. Hit times, reactions and
  first shots are separate measurements. Missing times stay absent when computing percentiles. Tracking graphs reuse
  the 4 ms scoring pass. Late shots are visible without affecting accuracy. History compares runs of matching rules,
  ranked status, optic and duration where applicable.
- **Replay** uses the recorded aim and target tracks. First stops show angular distance in target radii, with
  outliers beyond three radii on the outer ring. The peek graph compares pitch at reveal against one head radius.
  A shared playhead supports scrubbing, four playback speeds and looping for all three drill types and tracking.
- **First bullet**: a programme (`Training.FirstBullet`) and a warm-up. While the programme is chosen, the coach puts the
  reasons for missed first shots before all others.
- **Installer**: `AimTrainerSetup.exe`, per user, no admin rights, start menu entry, clean uninstall that asks before
  removing training data. Installed copies keep data in `%LOCALAPPDATA%\AimTrainerData`; a copy with a
  `portable.txt` beside the exe keeps it in `data` beside the exe.

## Public repository and live leaderboard (owner, 2026-12-24)
The code is public on GitHub and the installer is a release download there. Nothing personal goes into the repository:
no real names, e-mail addresses, local paths or private settings.

The live leaderboard is a small Cloudflare Worker with a D1 database in `server/`, deployable with one click from the
public repository, on the free plan. Supabase was the alternative, but its free projects pause after a quiet week.
- The public page at `/` and the app share a top 100 query and cache. The page shows display names, best scores,
  accuracy and dates. The app can also load the score at each second for a race. The web page accepts no scores.
- The build supplies the Worker address in `online.json`. The app sends ranked runs only after a player opts in.
  Each submission includes the display name, player ID and key, drill, score, accuracy, time and progress by second.
  Mouse paths and settings stay local. Players can turn sharing off and delete their online scores.
- The app works fully without a connection. Network calls never touch the play loop and fail quietly.
- Players prove ownership with a random secret made on their PC; the server stores only a hash.
- Scores come from the players' own PCs, so determined cheating is possible. The server rejects impossible values and
  floods, and the owner can remove entries. The app does not claim more than that.
