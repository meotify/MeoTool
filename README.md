<div align="center">

# MeoTool — All-in-One Soulsborne Free Cam, Photo Mode & Video Recording Tool

**A unified, lightweight cinematic camera, recording, and sandbox utility built from scratch for every Soulsborne game on PC.**

`Windows 10/11 x64` · `8 Soulsborne Titles` · `Tested & Verified`

*Elden Ring · Elden Ring: Nightreign · Sekiro: Shadows Die Twice · Dark Souls III · Dark Souls II: SotFS · Dark Souls: Remastered · Bloodborne PC · Demon's Souls PC*

</div>

## Overview

**MeoTool** is a single standalone tool designed for **content creators, video editors, virtual photographers, and Soulsborne researchers**. Instead of juggling different cheat tables, scripts, and per-game camera tools, MeoTool provides one consistent interface, unified hotkeys, and a complete cinematic & gameplay toolkit across the entire FromSoftware / Soulsborne lineup.

> [!NOTE]
> Every feature across all 8 supported titles has been **thoroughly tested and verified in-game** for stability, visual quality, and overlay compatibility.

## Supported Soulsborne Games & PC Ports

<table width="100%">
  <thead>
    <tr>
      <th align="left" width="22%">Game</th>
      <th align="left" width="13%">Platform</th>
      <th align="center" width="13%">Free Cam</th>
      <th align="center" width="13%">Freeze &amp; Speed</th>
      <th align="center" width="13%">Visuals &amp; Debug</th>
      <th align="center" width="13%">Enemy Control</th>
      <th align="center" width="13%">Boss Respawn</th>
    </tr>
  </thead>
  <tbody>
    <tr>
      <td><strong>Elden Ring</strong></td>
      <td>Steam</td>
      <td align="center">✓</td>
      <td align="center">✓</td>
      <td align="center">✓</td>
      <td align="center">✓</td>
      <td align="center">✓</td>
    </tr>
    <tr>
      <td><strong>ER: Nightreign</strong></td>
      <td>Steam</td>
      <td align="center">✓</td>
      <td align="center">✓</td>
      <td align="center">✓</td>
      <td align="center">✓</td>
      <td align="center">—</td>
    </tr>
    <tr>
      <td><strong>Sekiro</strong></td>
      <td>Steam</td>
      <td align="center">✓</td>
      <td align="center">✓</td>
      <td align="center">✓</td>
      <td align="center">✓</td>
      <td align="center">✓</td>
    </tr>
    <tr>
      <td><strong>Dark Souls III</strong></td>
      <td>Steam</td>
      <td align="center">✓</td>
      <td align="center">✓</td>
      <td align="center">✓</td>
      <td align="center">✓</td>
      <td align="center">✓</td>
    </tr>
    <tr>
      <td><strong>Dark Souls II: SotFS</strong></td>
      <td>Steam</td>
      <td align="center">✓</td>
      <td align="center">✓</td>
      <td align="center">✓</td>
      <td align="center">✓</td>
      <td align="center">✓</td>
    </tr>
    <tr>
      <td><strong>DS: Remastered</strong></td>
      <td>Steam</td>
      <td align="center">✓</td>
      <td align="center">✓</td>
      <td align="center">✓</td>
      <td align="center">✓</td>
      <td align="center">✓</td>
    </tr>
    <tr>
      <td><strong>Bloodborne</strong></td>
      <td><a href="https://github.com/Supermedo/bloodborne_pc">Supermedo</a></td>
      <td align="center">✓</td>
      <td align="center">✓</td>
      <td align="center">✓*</td>
      <td align="center">✓</td>
      <td align="center">✓</td>
    </tr>
    <tr>
      <td><strong>Demon's Souls</strong></td>
      <td><a href="https://github.com/SulphurS16/Regaliant">Regaliant</a></td>
      <td align="center">✓</td>
      <td align="center">✓</td>
      <td align="center">✓*</td>
      <td align="center">—</td>
      <td align="center">—</td>
    </tr>
  </tbody>
</table>

<sub><em>\* Visuals, clean capture, and world layer toggles are supported; hitbox debug overlay is not available in Bloodborne and Demon's Souls.</em></sub>

## Showcase

<p align="center">
  <img src="docs/media/showcase-elden-ring.jpg" alt="Elden Ring — Free Cam, Freeze World & Mid-Air Staging" width="100%" />
</p>

<p align="center">
  <img src="docs/media/showcase-demons-souls.jpg" alt="Demon's Souls Remake — Free Cam Capture" width="49.5%" />
  <img src="docs/media/showcase-bloodborne.jpg" alt="Bloodborne PC — Freeze Target & Blur Removal" width="49.5%" />
</p>

## Core Features

### Free Cam, Photo Mode & Cinematic Camera
- **Seamless Free Cam Spawn**: Activates directly from the exact position and angle of the player's camera with zero jump or flicker.
- **Camera Modes**: `Keep Position`, `Allow Player Move` (control your character while filming), `360° Rotation` (unclamped pitch/roll), `No Auto-Rotate`, and live **FOV** control.
- **Camera Tracking**: `Follow Player`, `Lock Angle`, `Lock on Target`, and instant `Cam → Player` / `Player → Cam` sync.
- **Cinematic Dolly Paths**: Build smooth multi-node spline camera paths with configurable duration, **Ease In/Out**, **Loop**, and live **Play / Pause / Restart** controls.
- **Camera Feel & Presets**: Adjustable Move / Look / FOV smoothing, handheld **Camera Shake** (amplitude & frequency), full keyboard + mouse + gamepad support, and **3 instant camera slots (`S1–S3` / `L1–L3`)**.

### Time, World Freeze & Video Recording Control
- **Freeze World**: Pause the entire game world mid-attack or mid-effect while freely flying the camera around, with automatic TAA anti-jitter.
- **Frame Step (`Frame +1`)**: Advance frozen action one frame at a time to catch the exact shot.
- **Game Speed**: Smooth slow-motion or fast-forward multiplier for cinematic B-roll and combat analysis.
- **Environment Control** *(where supported)*: Live **Time of Day** slider with presets (Dawn, Noon, Sunset, Night), **Freeze Time**, and **Weather** switcher.

### Enemy Control, Staging & Boss Respawn
- **Target Hook & Live Inspector**: `Track Lock-On` (enabled by default) hooks any locked enemy or boss to monitor live **HP**, **Poise**, and **Status Resistances** (Poison, Toxic, Bleed, Frost, etc.).
- **Target Positioning & Staging**: Teleport any enemy or boss directly to the player (`Target → Player`) — including **mid-air Noclip staging with gravity lock** — and rotate them smoothly across **0°–360°** (`Target Angle` slider + instant `Flip 180°`), working even while frozen.
- **AI & Animation Control**: `Freeze Target` (+ `Frame +1`, with full turn/Look-At lock), `Target Speed`, `Disable AI`, `No Attack`, `Repeat Last Act`, `Loop Last Act` (one-click loop of the last performed attack), and `Loop Specific Act`.
- **Target Camera**: Static and Dynamic **Target Cam** modes that track a locked enemy or boss.
- **Boss Respawn**: Respawn a single selected boss (searchable by name/location) or **all bosses** in the game — cleanly handling post-victory arena bonfires/graces/lamps and companion world events, with a one-click `Reload Area` button.

### Player & Sandbox Utilities
- **Navigation & Survivability**: `Noclip` (with adjustable flight speed), `God Mode`, `No Hit`, `Invisible`, and `One Hit Kill` (player-only).
- **Combat & Stats**: `Player Damage` multiplier (`0.1x – 10x`) and live `Player HP (%)` slider.
- **Saved Positions**: Two quick-save slots (`Pos 1` / `Pos 2`) with optional `Include Stats` to save and restore player HP alongside coordinates.
- **Fast Travel & State**: `Warp Anywhere`, `Unlock All Bonfires / Graces / Idols / Lamps` (toggleable, including DLCs), `Warp to Last Bonfire / Reload Area`, and `Restore Human Form` *(Demon's Souls)*.
- **Nightreign Extras**: `Instant Boss Fight`, `Unlock Everdarks`, `Unlimited Abilities`, and `Return to Roundtable`.

### Visuals, Clean Recording & Debug Overlays
- **Clean Capture**: `Hide HUD`, **`Remove Blur`** (enabled by default across all 7 main titles — disables Motion Blur and Radial Blur VFX on the fly), `Remove Vignette`, `Remove Chromatic Aberration`, `Remove Black Bars (UW)`, `Higher LODs`, and `Unlock FPS`.
- **World Layer Toggles**: Independently hide **Map**, **Characters**, **Objects**, **Grass**, **SFX**, and **Extra Objects**.
- **Debug Visualizers**: `Show Hitboxes`, `Show Ragdoll / Capsules`, `Show Collision / Killplanes`, and `Show Geometry` *(hitbox debug is not available in Bloodborne and Demon's Souls)*.

<p align="center">
  <img src="docs/media/debug-ds3-hitboxes.jpg" alt="Dark Souls III — Projectile Hitbox Visualization" width="100%" />
</p>

<p align="center">
  <img src="docs/media/debug-ds2-hitboxes.jpg" alt="Dark Souls II — Attack Hitbox Visualization" width="49.5%" />
  <img src="docs/media/debug-sekiro-hitboxes.jpg" alt="Sekiro — Weapon Hitbox Visualization" width="49.5%" />
</p>

## Mod & PC Port Compatibility

### Lighting Engine & Graphics Presets
- **DS2 Lighting Engine & Faraam Preset**: Fully supported out of the box — includes **Freeze World** anti-jitter fixes (disabling Halton jitter without breaking DLSS), `Remove Blur` support for DS2LE `MotionBlurMode`, depth-tested Killplanes/Hitboxes/Ragdoll overlays that remain visible with `Hide HUD`, and a `Block Mod Hotkeys` toggle to prevent F-key conflicts.
- **DS3 Lighting Engine**: Compatibility planned for future releases.

### Community PC Ports
- **Bloodborne PC**: Full native integration with [Supermedo/bloodborne_pc](https://github.com/Supermedo/bloodborne_pc), including launcher path detection, Free Cam, Noclip, Enemy Staging & Freeze (with Look-At lock & Motion Blur removal), Boss Respawn (base + Old Hunters), Unlock All Lamps, and capsule overlay.
- **Demon's Souls Remake PC**: Full native integration with [SulphurS16/Regaliant](https://github.com/SulphurS16/Regaliant), including Free Cam, Noclip, Damage/HP controls, and Restore Human Form.

---

<details>
<summary><strong>Secondary & Quality-of-Life Features</strong> (click to expand)</summary>

- **Built-in Game Launcher**: One-click offline / EAC-safe game launch for Steam titles plus direct launch for Supermedo and Regaliant. Launches games unelevated so **Steam Overlay**, **NVIDIA App**, and **MSI Afterburner / RTSS** keep working properly.
- **Flexible Hotkey System**: Per-game or shared hotkeys across all games, full keyboard rebinding, `Game Focus Only` (enabled by default so hotkeys never trigger while alt-tabbed), and `Block Game Inputs` (swallow bound keys so the game doesn't trigger its own actions).
- **Command Palette (`Ctrl+F7`)**: Instant fuzzy search to toggle any feature or action without leaving the keyboard.
- **QoL Tweaks**: `Borderless Window`, `Skip Intros`, `Faster Menu`, `Disable Double Click` *(DS2)*, `Always On Top`, automatic update checks, and multi-language interface (**English**, **Russian**, **Ukrainian**).

</details>

## Quick Start

1. Download the latest `MeoTool.exe` from **Releases** (no installation required — single portable executable).
2. Run `MeoTool.exe` and select your game from the top bar (or launch the game directly via the **Launch Game** button).
3. Load into your save — MeoTool attaches automatically.
4. Default hotkeys: `F1` Noclip · `F2` Free Cam · `F3` Freeze World · `F4` Game Speed · `F5` Cam → Player · `F6` Player → Cam.

> [!IMPORTANT]
> Always use **MeoTool** in **Offline Mode** (especially in Elden Ring, Nightreign, and Dark Souls titles with anti-cheat). MeoTool is strictly for single-player photography, video production, and offline testing. In Dark Souls II: SotFS, MeoTool also automatically redirects the login server host to `0.0.0.0` on attach as an extra anti-ban safeguard.

## Credits & Acknowledgments

All C# application code, hooks, and UI in **MeoTool** were **written from scratch**. For Dark Souls II: SotFS debug rendering, MeoTool bundles the community `DrawScholar.dll` (`SilkyDll`) overlay library. A large amount of technical research, engine knowledge, and memory references would also not have been possible without the work of the Soulsborne modding community:

- **[TarnishedTool](https://github.com/borgCode/TarnishedTool)** by *borgCode*
- **[Dark Souls: Remastered — Debug Menu](https://www.nexusmods.com/darksoulsremastered/mods/266)** by *horkrux*
- **[DebugManager v2.0](https://github.com/LordRadai/DebugManager-v2.0-Release)** by *LordRadai*
- **DrawScholar (`SilkyDll`)** — Dark Souls II: SotFS debug drawing library
- **[Bloodborne PC](https://github.com/Supermedo/bloodborne_pc)** by *Supermedo*
- **[Regaliant (Demon's Souls PC)](https://github.com/SulphurS16/Regaliant)** by *SulphurS16*

### Testing
- **obladaun** — extensive testing, bug reports, and verification across the Soulsborne lineup.
