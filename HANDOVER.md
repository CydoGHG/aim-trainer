# Aim Trainer handover

You are joining another model in a shared working tree. Start with the user's latest request. Use `python toolbox/handover.py` to see these notes and the current Git status.

The outgoing model can pass an assignment and list any work still in progress. For example, run `python toolbox/handover.py --task "Review replay controls" --active "I am editing src/Platform/Sound.cs"`. Share the resulting text with the incoming model. The script only prints to the local terminal.

## Working together

- State which files you plan to touch in the shared conversation. If both models need the same file, agree on separate sections or take turns. Re-read the file immediately before editing.
- Check `git diff -- <path>` and `git diff --cached -- <path>` separately. Preserve staged, unstaged and untracked work. Leave the index alone unless the user asks for staging.
- Coordinate builds because the compiler writes to shared `build/` and `dist/` paths. Use a unique output folder for screenshots. Keep player profiles and recordings private.
- When you finish, report the files changed, tests run and any remaining issues to the other model.

## Current feature work

- The menu sidebar, navigation history and Ctrl+K live in `src/App/Navigation.cs` and `QuickFind.cs`. Keep menu shortcuts out of live play and key capture. The default library layout is four cards across. `DrillPicker.cs` switches drills on Progress and Leaderboard without starting a run.
- `src/Core/Personalization.cs` holds local preferences and the AT1 crosshair code. The actual sight renderer in `src/App/PlayScreen.cs` also draws the previews. `CrosshairSettings.cs`, `PersonalSettings.cs` and `Appearance.cs` handle the editor, practice view and menu appearance. A paused run offers display mode, crosshair, audio, recoil and practice settings.
- Keep `AppSettings.Fullscreen` for compatibility. True means borderless on the current monitor, false means windowed. `src/Platform/AppWindow.cs` owns the native frame, saved placement and focus handling. `App.cs` applies the preferred mode before showing the window and consumes F11 and Alt+Enter before drill input. Test changes with the hidden platform window and `SelfTestNavigation.cs`.
- `src/App/RecoilFeedback.cs` uses each fired `BulletMark.T` and the last scene camera to draw the three spray drills. Keep the live path allocation-free and separate from scoring. `RecoilSettings.cs` previews the same renderer. `ReplaySprays.cs` steps through the recorded clicks for each target, including early releases. `SelfTestRecoil.cs` exercises both screens.
- Run `python toolbox/test.py --filter "personal settings"` for code validation and legacy settings. The native app self-test includes `SelfTestNavigation.cs` with keyboard, mouse, search and pause checks. Run the toolbox tests and the core suite one after the other because they both build `build/tests/CoreTests.exe`.

- Flash dodge uses eight original projectile designs. The renderer is in `src/Platform/FlashModels.cs` and `FlashEffects.cs`. Flight paths and exposure are in `src/Core/Scenarios.cs` and `Flash.cs`.
- The live drill triggers directional approach, impact and running sounds in `src/App/PlayScreen.cs`. The WASAPI mixer in `src/Platform/Sound.cs` loads embedded 48 kHz mono PCM16 from `assets/flash.pcm`, `assets/flash/` and `assets/sound/` at device startup. Keep audio work off the gameplay thread.
- Flash results compare quick, curved and high throws. The safe angle is 80 degrees. Less than 150 ms blind counts as a dodge. Covered and absent flashes do not enter the dodge rate. See `src/App/Rounds.cs` and `FlowScreens.cs`.
- Replay controls, flash timelines, round comparisons, flick landing maps, peek heights and tracking axes live in `src/App/ReplayScreen.cs` and `ReplayCharts.cs`. Recorded flashes store their path type, not their cosmetic model. Keep existing recordings readable.
- `src/App/DrillLibrary.cs` and `DrillArt.cs` cover 50 ranked drills and three warm-ups. Add an icon when adding a drill. The newest ranked drills are Smoke one tap and Flash rush.
- Smoke cover uses the same sphere for visibility and hit tests in `src/Core/SmokeCover.cs` and for drawing in `src/Platform/Smoke.cs`. Old recordings retain their original cover and braking rules. Walking is integrated in 1 ms steps in `src/Core/Walk.cs`. Rooms count actual distance after wall collisions for footsteps.
- The extra settings pages live in `src/App/AdvancedSettings.cs`. `src/Core/Storage.cs` preserves previous profiles, including four-key bindings. Keep the physical modifier separate from the effective walk state recorded in `src/App/Session.cs`.
- `src/Core/RunBreakdown.cs` prepares the data for `src/App/ResultTabs.cs`, `ShotMap.cs` and `ResultTrends.cs`. Test with `tests/CoreTestsBreakdown.cs` and the app self-test. A selected shot should open its own attempt at its recorded time.
- The [public leaderboard](https://aim-trainer-board.blockirei20.workers.dev/) and desktop API use the same Worker. The build copies `assets/online.json` beside the executable unless a custom file is already there. The standard installer keeps existing custom configurations on upgrade. Only the explicit `package.py --online` option builds an installer that replaces one. Posting scores requires the player to opt in.
- `src/App/OnlineScores.cs` scopes consent and saved data to the player and the normalised board URL. The first confirmed board uses the profile's original queue directory. Check `OnlineTest` in the app self-test before changing this. Older choices without an address require confirmation in the app.
- After changing ranked drills, run `python toolbox/server_test.py --write-drills` and test locally. Cloudflare deploys from the separate [aim-trainer-board repository](https://github.com/CydoGHG/aim-trainer-board). Keep its D1 binding when publishing an approved update. See [server/README.md](server/README.md).

## Local checks

Use Windows PowerShell from the repository root. The project uses C# 5 and the .NET Framework compiler. Run whichever checks match your assignment.

```powershell
python toolbox/build.py
python toolbox/test.py --filter flash
python toolbox/server_test.py
python toolbox/server_test.py --app dist/AimTrainer.exe
python toolbox/build.py --platform-tests
python -m unittest discover -s toolbox/tests
Start-Process -FilePath .\dist\AimTrainer.exe -ArgumentList '--selftest' -WindowStyle Hidden -Wait -PassThru
git diff --check
```

The self-test uses simulated input and temporary data. For visual checks the executable accepts `--shots <folder>` and renders sample screens at 720p and 1440p. Confirm the current state yourself since another model may be editing while you work.

For an approved release, update `VERSION`, add matching notes under `docs/releases/` and run the complete `python toolbox/test.py` suite. A matching version tag triggers the public Windows installer build and publishes its SHA-256 checksum. The Worker deploys separately.
