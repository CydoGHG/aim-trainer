# Aim trainer: design

## What it is for
A native Windows aim trainer for one player and their friends. It finds the player's weak spot, explains every
mistake (overshoot, undershoot, off-axis, late, shaky tracking), says what to train next, and finds a sensitivity for
Valorant, CS2, Apex, Overwatch 2, Fortnite and Rainbow Six Siege.

Decided by the owner: native app, low input lag; the six games; balanced test first; roughly 5 minute sensitivity test,
refined during training; findings, graphs and a mouse path replay per flick; simple profiles with a shared leaderboard;
clean, minimal, dark look without distractions.

Not in scope: online accounts, a server, weapons, recoil, bots with guns.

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
steps (0.70, 0.84, 1.00, 1.19, 1.41 times), two rounds each, about 25 s per round, shuffled and then mirrored so
getting warm or tired cancels out. Each round mixes flicks and tracking. The player is not told which is which.
Fit a weighted parabola over log(cm/360) to the round scores, clamp to the tested range, and report a range and a
confidence instead of a falsely exact number. If the curve is flat, say so and keep the current sensitivity.
Refining: short follow-up tests compare the current value with neighbours about 8 % away and pool with old data, with
older data counting less.

## Sharing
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
- **Many training methods**: about 24 drills over flicking, micro, switching, tracking, speed, click timing and scoped,
  including peeking targets at head height, targets that vanish, strafing, air arcs and moving targets.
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
  a frame. A movement that began before, or within 100 ms, is no reaction. It is the only count drill that may adapt.
- **Enemies that shoot back** (`Drill.Fire`): seconds after the first glimpse (`VisibleT`), divided by the difficulty and
  speed. The enemy then stays 0.6 s so that the lateness can be measured; clicks in that time are `ClickEvent.Late`, no
  hit and no miss. Being hit is a soft tint at the edge. `RunOptions.HoldFire` turns it off; such runs are not ranked.
- **Flash dodge** (`flash`, group Situations): 16 rounds, always the same mix: 2 without a flash, 2 without an enemy, 2
  flashes behind a wall. `Flash.cs` holds everything: 80 degrees away or a wall between is safe, up to 1.7 s blind when
  looked at. For sensitive eyes: pops at least 4 s apart at every speed and difficulty, one soft rise and one fall to a
  light grey, a note before the drill and a darker version. The result names one thing only, the one that costs most.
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
- This replaces the rule "never send anything over the network" with: only after the player has turned online scores
  on, and only the chosen display name, a random player id, and per ranked run the drill, score, accuracy and time.
  Never mouse paths, settings, or anything about the PC. Off by default, easy to turn off, and "Delete my online
  scores" really deletes them.
- The app works fully without a connection. Network calls never touch the play loop and fail quietly.
- Players prove ownership with a random secret made on their PC; the server stores only a hash.
- Scores come from the players' own PCs, so determined cheating is possible. The server rejects impossible values and
  floods, and the owner can remove entries. The app does not claim more than that.
