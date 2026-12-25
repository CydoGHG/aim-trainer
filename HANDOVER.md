# Aim Trainer handover

You are joining another model in a shared working tree. Start with the user's latest request. Use `python toolbox/handover.py` to see these notes and the current Git status.

The outgoing model can pass an assignment and list any work still in progress. For example, run `python toolbox/handover.py --task "Review replay controls" --active "I am editing src/Platform/Sound.cs"`. Share the resulting text with the incoming model. The script only prints to the local terminal.

## Working together

- State which files you plan to touch in the shared conversation. If both models need the same file, agree on separate sections or take turns. Re-read the file immediately before editing.
- Check `git diff -- <path>` and `git diff --cached -- <path>` separately. Preserve staged, unstaged and untracked work. Leave the index alone unless the user asks for staging.
- Coordinate builds because the compiler writes to shared `build/` and `dist/` paths. Use a unique output folder for screenshots. Keep player profiles and recordings private.
- When you finish, report the files changed, tests run and any remaining issues to the other model.

## Current feature work

- Flash dodge uses eight original projectile designs. The renderer is in `src/Platform/FlashModels.cs` and `FlashEffects.cs`. Flight paths and exposure are in `src/Core/Scenarios.cs` and `Flash.cs`.
- The live drill triggers directional approach and impact sounds in `src/App/PlayScreen.cs`. The WASAPI mixer in `src/Platform/Sound.cs` loads embedded 48 kHz mono PCM16 from `assets/flash.pcm` and `assets/flash/` at device startup. Keep audio work off the gameplay thread.
- Flash results compare quick, curved and high throws. The safe angle is 80 degrees. Less than 150 ms blind counts as a dodge. Covered and absent flashes do not enter the dodge rate. See `src/App/Rounds.cs` and `FlowScreens.cs`.
- Replay controls, flash timelines, round comparisons, flick landing maps, peek heights and tracking axes live in `src/App/ReplayScreen.cs` and `ReplayCharts.cs`. Recorded flashes store their path type, not their cosmetic model. Keep existing recordings readable.

## Local checks

Use Windows PowerShell from the repository root. The project uses C# 5 and the .NET Framework compiler. Run whichever checks match your assignment.

```powershell
python toolbox/build.py
python toolbox/test.py --filter flash
python toolbox/build.py --platform-tests
python -m unittest discover -s toolbox/tests
Start-Process -FilePath .\dist\AimTrainer.exe -ArgumentList '--selftest' -WindowStyle Hidden -Wait -PassThru
git diff --check
```

The self-test uses simulated input and temporary data. For visual checks the executable accepts `--shots <folder>` and renders sample screens at 720p and 1440p. Confirm the current state yourself since another model may be editing while you work.
