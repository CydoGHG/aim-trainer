<h1 align="center">Aim Trainer</h1>

<p align="center">
  <b>Finds out why you miss, and what to train next.</b><br>
  A small, fast aim trainer for Windows, with a sensitivity finder for six games.
</p>

<p align="center"><a href="https://github.com/CydoGHG/aim-trainer/releases/latest"><b>Download for Windows</b></a></p>

<p align="center"><img src="docs/readme/home.png" alt="Home screen: what to work on, eight skills as bars, warm-ups and today's plan" width="900"></p>

| | |
|---|---|
| **50 ranked drills and 3 warm-ups** | Search, filter by skill, bookmark favourites and switch between three layouts |
| **Your setup** | Customise the crosshair, sidebar, menu colours, room and in-game display |
| **Sensitivity finder** | nine kinds of aiming, blind, in about six minutes, and it tells you why |
| **Every flick measured** | too far, too short, off to the side, late or shaky, with a slow-motion replay |
| **Six games** | Valorant, CS2, Apex Legends, Overwatch 2, Fortnite, Rainbow Six Siege |
| **No account** | everything stays on your PC unless you turn on online scores |

## How it works

```mermaid
flowchart LR
    A[Warm up] --> B[Play a drill]
    B --> C[Every flick is measured]
    C --> D[Your main mistake]
    D --> E[The drill that trains it]
    E --> B
```

After a run, **Overview** recommends a drill to work on your biggest mistake. The other tabs let you check what happened.

| Result tab | What to look for |
|---|---|
| Timing | Compare your reaction, first shot and time to hit. Select a bar to inspect the attempt. |
| Shot map | Filter hits, misses or late shots. Select a mark and choose **Replay this shot** to pause at that instant. |
| Splits | Compare the first and second halves of your run and, in peek drills, your left and right sides. |
| History | Compare scores and accuracy over the last 12 comparable runs, with ranked and practice runs kept separate. |
| Stops and Flashes | Check how early you fired when stopping, or how long you were blind and when you turned back. |
| Accuracy and Aim error | In tracking, inspect each time interval and jump to it in the replay. |

| Reaction and first shot for each peek | Every shot relative to the moving target |
|---|---|
| ![Smoke timing chart](docs/readme/smoke-timing.png) | ![Smoke shot map with hits and misses](docs/readme/smoke-map.png) |

![Result of a round: 44% of the flicks went too far, with the matching drill to start](docs/readme/result.png)

Replay one movement at full speed, 0.5x, 0.25x or 0.1x. Turn on **Loop** to study it on repeat.
Choose **First stops** to see where your first movements landed relative to the target. Select any point and press
**Play** to follow the mouse path. Peek replays show your crosshair height when the enemy first appeared.
Tracking replays let you inspect horizontal and vertical movement separately. Drag the graph or use the mouse wheel
and **±1 ms** buttons for fine adjustments. Switch between **Mouse speed** and **Aim error** to compare movement
with distance to the target. The cursor uses your recorded mouse reports and interpolates gaps of up to 20 ms.
Mouse speed uses a 16 ms window. Choose your preferred speed, loop, markers and graph in **Settings → Replay**.

See a [smoke peek paused on the aim error curve](docs/readme/replay-error.png).

![Replay of one flick with its path, its speed and its times](docs/readme/replay.png)

## Find your sensitivity

You play short rounds at five sensitivities around yours, in mixed order and without knowing which one is on. Every round
has nine kinds of aiming: wide flicks, short flicks, micro adjustments, target switching, slow and fast tracking, slow and
fast direction changes, and heads on a line. For each one the finder weighs speed, first shots, landing, corrections, time
on target, lag and shaking.

| | Time | What you learn |
|---|---|---|
| **Quick test** | about 6 minutes | your best sensitivity overall |
| **Full test** | about 17 minutes, in three parts | also what each kind of aiming wants, and where they disagree |
| **Refine** | about 3 minutes | plays only what is still uncertain |

![Sensitivity finder: recommended value, range, reasons and the matching value for every game](docs/readme/sens-result.png)

Tactical shooters reward precise shots, Apex and Overwatch reward tracking, so the kinds of aiming count differently:

![Graph: share of flicks, small corrections and tracking in the score for each group of games](docs/readme/finder-weights.svg)

Does testing every kind of aiming help? With simulated players whose best sensitivity was known, the quick test came closer
than the old mix of flicks and tracking, in the same play time:

![Graph: average error of the finder for four kinds of players, with the old mix and with every kind of aiming](docs/readme/finder-error.svg)

These are simulated players, not people. When there is no clear winner, the finder says so and you keep your value.
The averages are over the tests that gave an answer.

<details>
<summary><b>Everything it measured, step by step</b></summary>

![Score at every tested sensitivity, and the parts it is made of](docs/readme/sens-details.png)

</details>

## Find your way around

Click **Find** or press **Ctrl+K** from a menu. Type a drill name or a setting such as `footsteps`, `gap` or `countdown`.
Recent drills and bookmarks appear first when the search is empty. Press **Esc** to close the search and stay on the same page.

| Shortcut | What it does |
|---|---|
| Ctrl+1 through Ctrl+4 | Open Home, Drills, Training or Daily |
| Ctrl+5 through Ctrl+8 | Open Progress, Ranks, Leaderboard or Sensitivity finder |
| Ctrl+9 or Ctrl+, | Open Crosshair or General settings |
| F11 or Alt+Enter | Switch between Windowed and Borderless fullscreen |
| Ctrl+F | Search the current drill list in Drills, Progress or Leaderboard |
| Arrow keys and Enter | Select and open a card or search result |
| Ctrl+D | Toggle the selected drill's bookmark in Drills |
| Ctrl+Tab or Ctrl+Shift+Tab | Cycle forward or back through Settings, result tabs and available replay views |
| Esc or the mouse Back button | Go back in menus. During play, press Esc to pause. |

| Find a drill or setting | Switch drills in Progress or Leaderboard |
|---|---|
| ![Quick search showing the two smoke drills and the Audio tab](docs/readme/find.png) | ![Four columns of drill icons with search, Played and Bookmarks](docs/readme/switch-drill.png) |

## Drills

Open **All drills** to search and filter the library. Click the bookmark on a card to save it on this PC.
The trainer remembers your choice of [four across](docs/readme/drills.png), [five across](docs/readme/drills-five.png)
or [two detailed columns](docs/readme/drills-details.png).

![Four-column drill browser with icons, bookmarks and category filters](docs/readme/drills.png)

| Tactical: corners, angles, duels, one tap | Reaction in milliseconds, every try |
|---|---|
| ![Corner clearing: a target behind one of four walls](docs/readme/corners.png) | ![Reaction test with a bar for every try](docs/readme/reaction.png) |
| **Peek reaction: enemies swing out from behind a wall** | **Time to hit, reaction and heads for every peek** |
| ![Peek reaction: a figure steps out from behind the left wall](docs/readme/peek-reaction.png) | ![Result of 15 peeks with a bar for each](docs/readme/peek-result.png) |
| **Flash dodge: look away in time, turn back, hit the head** | **How late you turned, how long you were blind** |
| ![Flash dodge: a small bright orb flies in over the walls](docs/readme/flash.png) | ![Result of 16 rounds with a flash, with what to work on](docs/readme/flash-result.png) |
| **Clutch: three against you, sometimes two at once** | **Fights won, and who shot first** |
| ![Clutch: two figures beside two of four pillars](docs/readme/clutch.png) | ![Result of 8 fights against 24 enemies](docs/readme/clutch-result.png) |
| **Head range with 30 heads, three difficulties** | **Scoped aim with your game's scopes** |
| ![Head range: 23 of 30 heads](docs/readme/range.png) | ![Aiming through a scope](docs/readme/scope.png) |

In **Smoke**, you can shoot again after a miss. **Smoke one tap** gives you a single chance on each of 20 peeks.
The round smoke blocks shots along its curved edge. Switch off smoke animation in **Settings → Audio** to
freeze the surface. The cover and timing stay the same.

| Smoke at the edge of cover | Shot timing relative to the stop |
|---|---|
| ![A figure emerges from the spherical smoke](docs/readme/smoke.png) | ![Stop margins for counter-strafing](docs/readme/stops.png) |

Other situations include friend or enemy, enemies behind you, and survival, where every enemy is faster than the last.
Memory lights up three to six targets, and you hit them in the same order. The replay shows where you lost it.

**Spray control** uses three hand-made patterns for the light rifle, heavy rifle and machine pistol.
Hold fire and follow the tracer to the newest impact. Mint dots mark hits and amber diamonds mark misses.
The map stays centred on the target as you pull down. Its strip shows each bullet in firing order.

Open [**Settings → Recoil**](docs/readme/recoil.png) or search for `tracers` with **Ctrl+K**. Preview each weapon,
change the tracer length, origin, brightness and lifetime, or move the map to the other side. You can also hide
the map, ring, marks, trail and tracers independently. During a spray, **Esc → Settings** opens these controls.

In **Replay → One spray**, click the strip or step through the bullets. The same number marks the impact
and your hand position. The readout shows the time from the first shot and the horizontal and vertical error.

| Heavy rifle in play | A missed shot in the replay |
|---|---|
| ![A tracer ending at the newest shot with an enlarged impact map in the corner](docs/readme/spray.png) | ![Bullet 20 on both charts with its time and offset from the target](docs/readme/spray-replay.png) |

**Counter-strafe** trains you to run, brake and fire one accurate shot. **Peek and shoot** adds a return to cover.
**Clear the rooms** lets you move with WASD through sixteen rooms with one hidden enemy each. The replay shows
the route and missed corners from above.

Hold **Shift** to walk quietly. The speed meter turns green when a shot becomes accurate. From a full run, the
trainer takes 87 ms on release and 80 ms with the opposite key. These are training approximations. Rebind the keys,
invert walking and running, or turn on the movement crosshair in **Settings → Movement**.

In Peek reaction and in all situations but Memory the enemies shoot back, and you see how late you were. Turning this off in
Settings makes the run unranked. Each Flash dodge set includes eight animated projectiles with distinct approach sounds and pops.
[**Flash rush**](docs/readme/flash-rush.png) follows every throw with a fast enemy peek and uses each of the eight cues twice.
At normal speed, throws take 0.5, 0.6, 1.0 or 1.6 seconds to go off.
Turn away when you see one and turn back at the pop. Walls muffle the blast. Direct exposure adds a brief ringing sound.
Flashes fade in and out at least 4 seconds apart. The designs and sounds are original.
**Settings → Audio** lets you preview each throw from either side or the centre, adjust ringing,
footsteps and feedback levels separately, and choose a darker flash.

Click a result bar to replay that round. Choose **Quick**, **Curve** or **High** to inspect the longest blind time for
that throw. **Compare rounds** shows how much blind time overlapped an enemy peek. **Jump to pop** freezes the
timeline at detonation. An angle of 80 degrees or more prevents blindness. Under 150 ms counts as a dodge.

There are warm-ups of 3, 6 and 10 minutes, one for tactical shooters, one for the first bullet and one made for you, and
training programmes with a goal for each day. While you play the programme "First bullet", the coach looks at your first
shots before anything else.

## Set up your view

Choose **Windowed** or **Borderless fullscreen** in [**Settings → General → Display mode**](docs/readme/display.png).
Press **F11** or **Alt+Enter** to switch, even during a drill. The trainer remembers your choice on this PC.
Borderless fills the current monitor at its desktop resolution and refresh rate. To play on another display,
switch to Windowed, move the window there and switch back. **Alt+Tab** pauses an active run and releases the mouse.
You can also change the display mode from [**Pause → Settings**](docs/readme/display-paused.png).

Open **Crosshair** from the sidebar, the start panel or **Pause → Settings**. Compare the game-size sight and a
magnified preview on the room, a light background or a target. Choose **Moving** to check movement feedback or
**Scoped** to preview a different sight while aiming down sights.

Start from a preset, then adjust the shape, colour, line length, thickness, centre gap, dot, opacity and outline.
Save up to three crosshairs on this PC. Select **Copy code** to share a setup, or **Paste code** to apply an
Aim Trainer code beginning with `AT1-`. A code contains only the crosshair settings.

| Crosshair editor | A ring with a scoped dot and the Midnight theme |
|---|---|
| ![Crosshair previews, precise controls and save slots](docs/readme/crosshair.png) | ![Ring sight on a dark blue background with purple accents](docs/readme/crosshair-ring.png) |

In [**Settings → Interface**](docs/readme/interface.png), choose a theme, accent, sidebar style, launch page, card layout
and menu frame limit. Higher contrast, reduced motion and shortcut hints are independent options.
[**Settings → Practice**](docs/readme/practice.png) controls the room, grid, countdowns, timer, score, race difference,
hit marker, bullet marks and frame rate display. These preferences leave scoring and replay data unchanged.

## Your targets, your progress

Balls, cubes or squares, in your own size, speed and colours:

![Target editor with yellow cubes](docs/readme/targets.png)

See how you improve in each drill, and in which direction and at which distance you miss:

![Progress: skill, missed first movements, time per target and misses by direction](docs/readme/progress.png)

<sub>The names and scores in the pictures are made up.</sub>

## Start

Download `AimTrainerSetup.exe` from the [latest release](https://github.com/CydoGHG/aim-trainer/releases/latest) and run it. It needs Windows 10 or 11 (64 bit) and nothing else.
Enter your game, mouse DPI and in-game sensitivity once. Press **Esc** to pause a run or go back in menus.
Use **F11** or **Alt+Enter** for borderless fullscreen and the right mouse button to scope in.

Your runs are in `%LOCALAPPDATA%\AimTrainerData`. For a copy that keeps them beside itself (on a USB stick, for example),
put an empty file called `portable.txt` next to `AimTrainer.exe`; the data is then in the folder `data` beside it.

## Share with friends

Build the installer (`python toolbox\package.py`) and give your friends `dist\AimTrainerSetup.exe`. It is not signed, so
Windows may show a warning when it is first started. The file `AimTrainerSetup.exe.sha256` lets them check that the download is complete.

To compare scores, open Leaderboard, choose "Copy my score code" and send the text in any chat. Your friend
copies it and chooses "Paste a friend's code". Ranked are runs of full length (60 seconds, or all rounds) at normal target size and speed. Codes
are not protected against cheating.

## Daily challenge and races

Every day (from 00:00 UTC) there is one drill with the same targets for everybody. Play it as often as you like, the best try counts.
You can also race: against your own best run, a row of the leaderboard or a friend's score code. While you play, a small number says how
far ahead or behind you are; it can be switched off. A score code only holds the final score, so there you race a steady pace.
Both work without a connection. With online scores the daily challenge has a ranking of its own.

## Ranks

Every skill has a rank from Bronze to Diamond, and the page says which score is missing for the next one. The best 3 of your last 20
ranked runs count. The scale comes from four simulated players, not from real ones, and says nothing about your rank in a game.

## Own drills

Under All drills, Own drills, you can make your own: how many targets, how big, how far apart, how they move and for how long, with a
moving preview. "Copy code" gives a line of text that takes the drill to a friend. A pasted code is checked and opens in the editor first.
Own drills are never ranked and never sent; your best full run is kept on your PC.

## Online leaderboard

Browse the [public leaderboard](https://aim-trainer-board.blockirei20.workers.dev/) or
[today’s challenge](https://aim-trainer-board.blockirei20.workers.dev/?day=today) in a browser. Each board shows the best run
per player, up to 100 players. Use **Copy public link** in the trainer to share a particular drill or day.

To post a score, choose **Leaderboard → Online → Turn on** and finish a new ranked run. Older runs stay on your PC.
If the Online tab is missing, save [online.json](https://aim-trainer-board.blockirei20.workers.dev/online.json)
beside `AimTrainer.exe` and restart the app.
The file sets the server address. Sharing stays off until you choose to turn it on.
The standard installer keeps an existing `online.json` on upgrade, including a private board added by hand.
Each board has a separate opt-in and queue. Older versions saved your choice without the board address.
If you already played online, check the address on the Online tab and reconnect to your original board first.
The trainer uses the first board you confirm for that profile's existing online identity and pending scores.

With sharing on, the trainer sends your display name, a random player number and key, and each ranked run’s drill,
score, accuracy, time and score at each second. Anyone can see your name and best scores and load your progress to race
against you. Mouse movements and settings stay on your PC. You can turn sharing off or delete your online scores in Settings.

To [host your own board](server/README.md), replace the address in `online.json` or run
`python toolbox\package.py --online https://your-leaderboard.example` when making the installer.
An installer built with that explicit flag will replace an existing address.

![Online leaderboard with places, scores and accuracy](docs/readme/leaderboard.png)

## Build and test

Python 3 is needed for the tools, Pillow for the pictures and the icon. The C# compiler is the one that comes with Windows.

| Tool | What it does | Example |
|---|---|---|
| `build.py` | Builds `dist\AimTrainer.exe` | `python toolbox\build.py` |
| `build.py` | Tests of window, mouse, drawing and sound, hidden | `python toolbox\build.py --platform-tests` |
| `test.py` | Tests of drills, analysis, coach and storage | `python toolbox\test.py --filter analyzer` |
| `server_test.py` | Tests of the leaderboard server and of the program's side of it | `python toolbox\server_test.py` |
| `server_test.py` | The self test of the program against the real server code on this PC | `python toolbox\server_test.py --app dist\AimTrainer.exe` |
| `workcopy.py` | An own copy to work in beside others, merged back line by line | `python toolbox\workcopy.py start build\mine` |
| `shots.py` | Pictures of every screen and a contact sheet in `build\shots` | `python toolbox\shots.py --only play` |
| `package.py` | Builds the installer `dist\AimTrainerSetup.exe` and its checksum | `python toolbox\package.py` |
| `readme_pictures.py` | Pictures and graphs of this page, after `shots.py` | `python toolbox\readme_pictures.py` |
| `make_icon.py` | Draws `assets\icon.ico` again | `python toolbox\make_icon.py` |

`dist\AimTrainer.exe --selftest` plays through the whole program with a simulated player, without a visible window, and ends
with exit code 0 if all is well. The tools have tests of their own: `python -m unittest discover -s toolbox\tests`.

The version number is in `VERSION`. How it all works is in `docs\DESIGN.md`.

## If something goes wrong

After a crash, `error.log` in the data folder says what happened.
