# More modes

What the next versions add, in the order they are built. The rules in `DESIGN.md` stay: calm and dark, nothing that
distracts, no allocations while playing, the same seed gives the same run, every drill ends.

## Enemies

A simple figure, head and body, no blood, no weapon in the hand. Drills with balls, cubes or squares stay as they are.
In the enemy modes figures shoot back: a visible enemy fires after a time that depends on the difficulty, and being hit
loses the round. The player always learns how late they were ("0.12 s too late"). Settings has a switch that turns
shooting back off; such runs are not ranked.

## 1. New situations

| Id | Name | What happens |
|---|---|---|
| `react_peek` | Peek reaction | Enemies swing out from behind a wall, milliseconds after every try |
| `clutch` | Clutch, 1 against 3 | Three enemies from different angles, sometimes two at once. One hit and the round is lost |
| `survival` | Survival | Faster and harder until the third miss. The score is how far you get |
| `friend_foe` | Friend or enemy | Enemies and teammates differ in colour and in shape, so it also works for colour-blind players |
| `smoke` | Smoke | Enemies briefly emerge from either side of spherical cover |
| `smoke_tap` | Smoke one tap | One shot per peek, 20 peeks, the same curved cover as Smoke |
| `flash` | Flash dodge | A flash flies in like in a tactical shooter. Look away before it pops, turn back and hit the head |
| `flash_rush` | Flash rush | Each of eight flash cues appears twice. After every pop a target starts moving within 150–400 ms. |
| `turn_around` | Turn around | Enemies beside and behind you; a small mark shows the side |
| `memory` | Memory | Targets light up one after the other, then you hit them in that order |

How the flash works: a small bright orb flies in from the side, over a wall or around a corner, and pops after a short,
varying wind-up. Different kinds (quick and close, slow curve, high throw) are made by hand and marked as approximate.
How blind you are depends on the angle between your view and the orb when it pops, and on whether a wall is between:
fully looking at it is the longest, turned away is nothing. An enemy swings out shortly after, so turning far away costs
time. Sometimes no flash comes, or no enemy, so nobody learns a rhythm. Only the head counts as a clean win. Measured for
every round: how early you looked away, how blind you were, time back to the enemy, time to the head, crosshair height.
The result names the one thing to work on (turned too late, turned too far, slow way back, missed the head).

The flash must be safe for sensitive eyes: one soft change to a light grey, never a series, at least 4 seconds apart,
with a note before the drill and a darker version in Settings.

## 2. Spray and movement

| Id | Name | What happens |
|---|---|---|
| `spray_*` | Spray control | Hold the button and pull against the recoil. Afterwards the pattern and the own path are shown on top of each other |
| `counter_strafe` | Counter-strafe | Move with A and D. Only shots while standing still are exact |
| `peek_out` | Peek and shoot | Step out with A and D, shoot, step back before the enemy shoots |
| `rooms` | Clear the rooms | Small rooms, walking with W, A, S and D |

Hold Shift to walk in all three movement drills. Walking is quiet. Shots require slowing down below the
accuracy threshold. The modifier and movement keys are configurable in **Settings → Movement**.

Spray patterns feel like known rifles but are made by hand and marked as approximate. No names or art of a game are
used as if they were official.

## 3. Playing with friends

- **Daily challenge**: one drill a day, same drill and same seed for everyone, its own ranking. Changes at 00:00 UTC.
- **Race**: while playing, one small number shows how far ahead or behind the other run you are, once a second. It can be switched off.
- **Ranks**: Bronze to Diamond for every skill, from the best 3 of the last 20 ranked runs. Every drill has a fixed scale (`src\Core\Ranks.cs`),
  made with four simulated players, so an easy drill gives no better rank than a hard one. A new drill gets an average scale until its
  line is added; `python toolbox\test.py --filter "ranks: the"` prints it. Ranks are ours and say nothing about the rank in a game.
- **Own drills**: number of targets, size, speed, distance, movement, time and shape, shared as a code. Never ranked, own best on this
  PC only. All numbers are in the drill's id (`src\Core\OwnDrills.cs`), and `OwnDrills.Read` refuses everything outside the limits.

## First bullet

A programme and a warm-up for players who are in time but miss with the first shot: landing exactly, stopping before the
shot, crosshair height. The coach looks at first-shot hits first when the player says that this is the problem.
