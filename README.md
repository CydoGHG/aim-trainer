# Aim Trainer

A small, fast aim trainer for Windows. It uses the sensitivity of your game, shows after every round what went wrong
(too far, too short, off to the side, late, shaky) and suggests what to train next.

- 34 drills in nine groups: flicking, micro adjusting, target switching, tracking, speed, click timing, scoped aim, reaction and tactical, plus easy ones for warming up
- Reaction test in milliseconds with every single try, shoot or leave, and pick the signal
- Tactical drills in the style of Valorant: a range test with 30 heads in three difficulties, duels, holding an angle with your crosshair height, clearing corners and one tap
- Warm-ups of 3, 6 and 10 minutes, one for tactical shooters and one made for you, training programmes with a goal for each day
- A blind sensitivity finder that weighs speed, flying past, corrections, shaking and following for your game and tells
  you why. It gives the matching value for Valorant, CS2, Apex Legends, Overwatch 2, Fortnite and Rainbow Six Siege
- Every flick to look at again in slow motion, progress by drill, direction and distance
- Balls, cubes or squares in your own size, speed and colours, scoped aim with your game's scopes
- No account. Nothing is sent unless you turn on online scores, and then only the name you chose, a random player number with its key and, for each ranked run, drill, score, accuracy and time

## Start

Run `AimTrainerSetup.exe`, or start `dist\AimTrainer.exe` directly. It needs Windows 10 or 11 (64 bit) and nothing else.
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

## Online leaderboard

A copy with a file `online.json` beside `AimTrainer.exe` can also show an online leaderboard. The file holds the address of the server:

    {"url": "https://your-leaderboard.example"}

Without that file there is nothing about it in the program. With it, it stays off until you turn it on under Leaderboard.
From then on your display name, a random player number with its key and, for each ranked run, the drill, score, accuracy and time are sent.
Mouse movements, settings and anything else about your PC are never sent. In Settings you can turn it off again and delete your online scores.
The server is in the folder `server`.

## Build and test

Python 3 is needed for the tools, Pillow for the pictures and the icon. The C# compiler is the one that comes with Windows.

| Tool | What it does | Example |
|---|---|---|
| `build.py` | Builds `dist\AimTrainer.exe` | `python toolbox\build.py` |
| `build.py` | Tests of window, mouse, drawing and sound, hidden | `python toolbox\build.py --platform-tests` |
| `test.py` | Tests of drills, analysis, coach and storage | `python toolbox\test.py --filter analyzer` |
| `server_test.py` | Tests of the leaderboard server and of the program's side of it | `python toolbox\server_test.py` |
| `shots.py` | Pictures of every screen and a contact sheet in `build\shots` | `python toolbox\shots.py --only play` |
| `package.py` | Builds the installer `dist\AimTrainerSetup.exe` and its checksum | `python toolbox\package.py` |
| `make_icon.py` | Draws `assets\icon.ico` again | `python toolbox\make_icon.py` |

`dist\AimTrainer.exe --selftest` plays through the whole program with a simulated player, without a visible window, and ends
with exit code 0 if all is well. The tools have tests of their own: `python -m unittest discover -s toolbox\tests`.

The version number is in `VERSION`. How it all works is in `docs\DESIGN.md`.

## If something goes wrong

After a crash, `error.log` in the data folder says what happened.
