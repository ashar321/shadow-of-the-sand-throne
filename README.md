# Shadow of the Sand Throne

**A Nova Studio game** — 2D stealth-action built with **Godot 4.3** (GDScript).

Princess Zoya's assassin crosses the palace by night: wall-run the towers,
slip past vision cones, silence guards from behind, spend sand to rewind
time, and defeat the Gate Captain, the Dungeon Warden and the Vizier.

## Features

- NOVA STUDIO splash → loading screen → main menu → mission select (stars + locks)
- 3 missions with bosses, stealth takedowns, 3-hit attack combos, block, traps, coins
- **Wall run**: run at a gold-chevron tower in mid-air to climb it, swipe ▲ to leap off
- **Sand rewind**: hold REWIND to undo the last seconds
- Responsive landscape (stretch `canvas_items`, aspect `expand`, anchored UI, safe-area friendly)
- Parallax palace skyline, flickering torches, embers, drifting sand, procedural SFX + ambient music
- Progress, stars, coins and settings saved on-device (`user://save.cfg`)

## Controls

| Action | Touch | Keyboard |
|---|---|---|
| Run | Swipe / hold-drag (joystick) | A / D or ← / → |
| Jump | Swipe ▲ or JUMP button | Space / W |
| Crouch | Swipe ▼ | S / ↓ |
| Attack | Tap or ⚔ ATTACK button | J |
| Block | Hold 🛡 button | K |
| Rewind | Hold ⏪ button | R |
| Pause | ❚❚ button | Esc / P |

Attacking an unaware guard from behind performs a silent takedown.

## Build (GitHub Actions)

Every push to `main` (or manual **Run workflow**) builds a debug APK in the
cloud with the `barichello/godot-ci:4.3` image — no local Godot or Android SDK
needed, and no license secret (unlike Unity GameCI).

1. Open the repository's **Actions** tab.
2. Open the latest **Build Android APK (Godot)** run.
3. Download the **ShadowOfTheSandThrone-Android-APK** artifact and install the APK.

Package: `com.novastudio.shadowofthesandthrone` · Landscape · Android 8.0+ target via Godot templates.

For a Play Store release build, create a release keystore, add it as GitHub
secrets, fill `keystore/release*` in `export_presets.cfg`, and switch the
workflow to `--export-release`.

## Local development

Open the project in Godot 4.3 and press Play, or:

```bash
godot --headless --editor --quit --path .          # import
godot --headless --path . --script tests/sim_test.gd  # smoke test
```

## Project layout

- `project.godot` — Godot 4.3 project (landscape, responsive stretch)
- `scenes/main.tscn` — entry scene
- `scripts/main.gd` — screens, HUD, gestures, level building, save data
- `scripts/player.gd` — assassin controller (wall run, combat, rewind)
- `scripts/guard.gd` — guard AI (patrol, vision cone, alert, spear combat)
- `scripts/background.gd` — parallax palace skyline
- `scripts/audio.gd` — procedural SFX + ambient pad
- `export_presets.cfg` — Android export preset (committed on purpose for CI)
- `.github/workflows/build.yml` — cloud APK build

© Nova Studio
