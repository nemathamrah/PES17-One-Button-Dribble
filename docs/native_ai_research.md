# PES 2017 Native AI Research — One Button Dribble 5.3.0

## Source inspected
- Active gameplay archive: download\Gameplay Efootball 22.cpk (present in download\DpFileList.bin).
- Extracted without modifying the original CPK.
- Main AI configuration files inspected:
  - common/match/ai/player/offence/ballplayerDribble.json
  - common/match/ai/player/offence/ballplayerFeint.json
  - common/match/ai/player/offence/ballplayerClear.json
  - common/match/ai/player/offence/ballplayerAnalyze.json
  - common/match/ai/player/offence/ballplayerPass.json
  - common/match/ai/player/offence/avoid.json
  - common/match/ai/player/offence/ballDodge.json
  - common/match/ai/player/defence/press.json
  - team offence/defence configuration, stamina and CPU-level parameters.
- Data\dt90_win.cpk contains developer/debug scripts. menuDataFeintCheck.lua exposes the native feint enum list; animeAutoMoveDribble.json documents movement frames, speed types and stop distances.

## Native values used by the selector
- Dribble enemy search radius: 20m.
- Offensive enemy search cone: 60 degrees (normal/safety profiles also expose 90 degrees).
- Normal dribble decision circle: approximately 1.5–5.0m.
- Double Touch defender window: 0.5–2.2m; ball-distance check 1.5m.
- Elastico/Eracico defender window: 2.0–5.0m; ball-distance check 1.5m.
- Scissors Out ball-distance check: 1.25m; defender window 1.0–1.5m.
- Safety checks in feint data use nearby-player counts and local safety widths; the helper now refuses crowded lanes (>2 opponents within 4m).

## Native feint names found
DOUBLETOUCH, INOUT, OUTIN, DRAWOPENCLOSE, L_FEINT, ELASTICOTURN, ERACICO, ERACICO_REVERSE, ROULETTE, STEP_KICK, SCISSORS_OUT_LOOP, plus additional player-specific variants.

## Input model
- Left stick: arrow keys.
- Right stick: R (up), F (down), Right Ctrl (left), Numpad 0 (right).
- Horizontal inputs are mirrored from the current home-side attack direction, sampled from player slot 0.

## Helper changes in 5.3.0
- No longer cycles through a skill list or invents a skill when no defender is close.
- Requires a controlled ball within 1.8m.
- Considers only defenders within a 20m forward 60-degree cone.
- Refuses a feint if the defender is outside 0.5–5m or the nearby area is crowded.
- Uses the native Double Touch 0.5–2.2m window and separate mid-range feint windows.
- Removes the forced extra held-direction overlay that could conflict with a feint's required LS direction.
- Adds semantic direction tokens so right/left-side commands mirror when the teams change ends.
- Corrects the Double Touch command to hold RS up with an LS direction.
- Removes trigger hotkeys accidentally embedded in chained macros.
- Preserves original CPK archives and creates timestamped backups before source/config changes.

## Scope and validation
The CPK files provide AI parameters and debug enums; the core match decision code remains compiled in PES2017.exe. The helper is now data-informed, not a replacement for Konami's native AI.
Build and configuration startup were verified (macros=21, smart=on, version 5.3.0). A live match has not yet been run after this build, so actual animation success and the possession-side assumption still need in-match log confirmation.

[executed on device: Samsung-GlaxyS24 (f04fb1f8-45d6-4f89-a316-3235010b3994)]