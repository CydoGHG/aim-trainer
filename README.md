<h1 align="center">Aim Trainer</h1>

<p align="center">
  <b>Finds out why you miss, and what to train next.</b><br>
  A small, fast aim trainer for Windows, with a sensitivity finder for six games.
</p>

<p align="center"><a href="https://github.com/CydoGHG/aim-trainer/releases/latest"><b>Download for Windows</b></a></p>

<p align="center"><img src="docs/readme/home.png" alt="Home screen: what to work on, eight skills as bars, warm-ups and today's plan" width="900"></p>

| | |
|---|---|
| **48 drills** in eleven groups | flicking, micro adjusting, switching, tracking, speed, click timing, scoped aim, reaction, tactical, situations, spray, movement |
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

After every round you see what went wrong and get the drill that trains it, one click away. If a drill does not help
after a few runs, you get a different one.

![Result of a round: 44% of the flicks went too far, with the matching drill to start](docs/readme/result.png)

Replay one movement at full speed, 0.5x, 0.25x or 0.1x. Turn on **Loop** to study it on repeat.
Choose **First stops** to see where your first movements landed relative to the target. Select any point and press
**Play** to follow the mouse path. Peek replays show your crosshair height when the enemy first appeared.
Tracking replays let you inspect horizontal and vertical movement separately.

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

## Drills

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

More situations: friend or enemy, smoke, enemies behind you, and survival, where every enemy is faster than the last.
Memory lights up three to six targets, and you hit them in the same order. The replay shows where you lost it.

Spray control has three patterns: a light rifle, a heavy rifle and a machine pistol. They are made by hand to feel like
real weapons, so they are approximate. You see your own pull on top of the perfect one, and from which bullet on it drifts.

Three drills train your feet. **Counter-strafe**: run, stop with the opposite key, and shoot once. **Peek and shoot**: step
out, stand, shoot, and get back behind the wall. You see to the millisecond whether the shot came before you stood or too
long after it. **Clear the rooms**: walk with W, A, S and D through sixteen small rooms with one hidden enemy each, and open
one corner after the other. The replay shows every room from above, with your way and the corner that you left open or
opened too early. The view never bobs or sways, and you can choose your own keys.

In Peek reaction and in all situations but Memory the enemies shoot back, and you see how late you were. Turning this off in
Settings makes the run unranked. Each Flash dodge set includes eight animated projectiles with distinct approach sounds and pops.
Its throws take as long as flashes in Valorant: 0.5, 0.6, and 1.0 or 1.6 seconds until they go off.
Turn away when you see one and turn back at the pop. Walls muffle the blast. Direct exposure adds a brief ringing sound.
Flashes fade in and out at least 4 seconds apart. Settings has a darker option for sensitive eyes.

Click a result bar to replay that round. Choose **Quick**, **Curve** or **High** to inspect the longest blind time for
that throw. **Compare rounds** shows how much blind time overlapped an enemy peek. **Jump to pop** freezes the
timeline at detonation. An angle of 80 degrees or more prevents blindness. Under 150 ms counts as a dodge.

There are warm-ups of 3, 6 and 10 minutes, one for tactical shooters, one for the first bullet and one made for you, and
training programmes with a goal for each day. While you play the programme "First bullet", the coach looks at your first
shots before anything else.

<details>
<summary><b>All drills</b></summary>

![List of all drills with best scores](docs/readme/drills.png)

</details>

## Your targets, your progress

Balls, cubes or squares, in your own size, speed and colours:

![Target editor with yellow cubes](docs/readme/targets.png)

See how you improve in each drill, and in which direction and at which distance you miss:

![Progress: skill, missed first movements, time per target and misses by direction](docs/readme/progress.png)

<sub>The names and scores in the pictures are made up.</sub>

## Start

Download `AimTrainerSetup.exe` from the [latest release](https://github.com/CydoGHG/aim-trainer/releases/latest) and run it. It needs Windows 10 or 11 (64 bit) and nothing else.
Type in your game, mouse DPI and in-game sensitivity once. Esc pauses a run and goes back everywhere else, F11
switches full screen, the right mouse button scopes in.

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

A copy with a file `online.json` beside `AimTrainer.exe` can also show an online leaderboard. The file holds the address of the server:

    {"url": "https://your-leaderboard.example"}

Without that file there is nothing about it in the program. With it, it stays off until you turn it on under Leaderboard.
From then on your display name, a random player number with its key and, for each ranked run, the drill, score, accuracy, time and
the score at each second are sent. The last one is there so that others can race against your best run, and everybody can load it.
Mouse movements, settings and anything else about your PC are never sent. In Settings you can turn it off again and delete your online scores.
The server is in the folder `server`.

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
