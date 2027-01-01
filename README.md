# PES 2017 One Button Dribble

Version: **5.3.0**  
Status: source and configuration archived; live-match behavior has not been validated.

A Sider 3 Lua launcher starts a small C# Windows helper. The helper registers keyboard hotkeys, sends input sequences, and uses a conservative, memory-informed smart trigger on SPACE.

## Repository layout

- `src/one_button_dribble.cs` — complete C# helper source.
- `config/one_button_dribble.ini` — user-editable hotkeys and macros.
- `sider/one_button_dribble.lua` — Sider 3 launcher.
- `docs/native_ai_research.md` — research notes about AI parameters and feint enums found in the active gameplay CPK.
- `build.ps1` — build the Windows helper with the .NET Framework C# compiler.

## Build

Open Windows PowerShell in this repository and run:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

The script writes `bin\one_button_dribble.exe`. It expects the .NET Framework 4.x compiler at `%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe`.

## Install

1. Back up your existing Sider `modules` directory and current helper/config files.
2. Copy `sider\one_button_dribble.lua` into the game's `modules\` directory.
3. Copy `config\one_button_dribble.ini` and the built EXE into `modules\one_button_dribble\`.
4. Copy `src\one_button_dribble.cs` there if you want to retain the editable source beside the executable.
5. Ensure `sider.ini` contains:
   ```ini
   luajit.ext.enabled = 1
   lua.module = "one_button_dribble.lua"
   ```
6. Start PES 2017 through Sider.

## Hotkeys

- SPACE — smart feint selection, only when its context/safety checks pass.
- F9 — stop the current macro.
- F10 — enable/disable macros.
- Other hotkeys — manual skills and chained combinations; see the INI file.

## Important limitations

- The CPK files expose configurable AI parameters and debug feint names; the actual game decision engine remains compiled in `PES2017.exe`. This project is data-informed, not a copy of Konami's AI.
- Smart selection assumes the controlled team occupies player slots 0–10 (home side in the tested installation). Away-side possession is intentionally blocked. Verify this in a live match before relying on smart mode.
- The memory addresses and ball hook depend on the specific PES 2017 executable/mod build and the local Sider/pitchsize setup.
- A successful compile and helper startup were verified, but the 5.3.0 build has **not** been validated through a live match or confirmed skill animations.
- The compiled EXE is not included in this source commit; rebuild it using `build.ps1`.

## Safety and scope

Do not distribute the game's CPK archives, executable, proprietary assets, or extracted copyrighted game data. This repository contains only the helper source, configuration, launcher, and authored research notes.