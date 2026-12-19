# MAGEBLADE

*Steel feeds the storm.* A 3D arena action-roguelite in Unity 6 (URP). Sword strikes build mana and spells spend it. Survive 10 waves and the Hollow King boss, pick boons between waves, and spend Embers on permanent upgrades in the Sanctum.

**Download the Windows build:** see [Releases](../../releases/latest). Unzip and run `MageBlade.exe`. Keyboard/mouse or gamepad.

| | |
|---|---|
| ![Title](.github/01_title.png) | ![Wave 1](.github/10_wave1_a.png) |
| ![Frost Nova](.github/14_nova.png) | ![Boss](.github/20_boss_a.png) |
| ![Skyfall](.github/15_skyfall.png) | ![Legendary boons](.github/40_boons_legendary.png) |

**Built with AI-assisted development.** I designed the game, directed it, and playtested and tuned it. Claude Code wrote most of the code under my direction. The game started as an HTML5 prototype, and I then ported it to Unity 3D with rigged characters, a Playables animation layer, post-processing, procedural audio and a score composed as code.

The project files live in `Assets/MageBlade` (one empty scene; the game builds itself at runtime). The source FBX files (`SourceArt/`) aren't included because of their size. The extracted animation clips in `Resources/Anim` are all the game needs.

---

## Play

Press **Play** in any scene. The game builds itself at runtime (`Game.Bootstrap`), so no
scene setup is needed. `MageBlade ▸ Open Game Scene` opens the dedicated empty scene, and
`MageBlade ▸ Build Windows Player` makes a standalone build.

| Action | Keyboard / mouse | Gamepad |
|---|---|---|
| Move | `WASD` | Left stick |
| Aim | Mouse | Right stick (rests on the move direction) |
| Sword combo (3rd hit heavy, builds mana) | `LMB` | `X` / `RT` |
| Dash (invulnerable, 2 charges) | `Space` / `Shift` | `A` / `LT` |
| Blade Wave (20 mana) | `RMB` | `RB` |
| Frost Nova (35 mana) | `Q` | `LB` |
| Skyfall (50 mana) | `E` | `Y` |
| Pause | `Esc` / `P` | `Start` |
| Pick a boon / reroll | `1`–`4` / `R` | D-pad + `A` / `Y` |

The game switches to whichever device you touched last; menus are fully navigable with a pad.

## The loop

- **Modes**:
  - **Standard**: 10 waves, then the Hollow King.
  - **Endless**: unlocked by reaching wave 10. Waves are generated from a growing budget, and the King returns stronger every 10th wave.
  - **Daily Rite**: one fixed seed, form and Heat per day, with +50% Embers.
- **Embers** are earned from kills, waves, elites and the boss. They're scaled by Heat, Ember Tithe, Dark Altar bargains and Daily runs, and are paid out even when you die.
- **The Sanctum** sells permanent upgrades with Embers:
  - **Vigor**: +10 max health per rank.
  - **Keen Edge**: +6% sword damage per rank.
  - **Arcana**: +6% spell damage per rank.
  - **Reservoir**: start runs with more mana.
  - **Fleetfoot**: faster dash recharge.
  - **Fortune**: boon rerolls.
  - **Ember Tithe**: more Embers.
  - **Insight**: 4 boon choices.
  - **Second Wind**: survive one fatal blow.
- **Blade Forms** are starting builds bought in the Sanctum:
  - **Arcblade**: the balanced default.
  - **Stormcaller**: starts with Static Edge + Storm Conduit.
  - **Frostwarden**: starts with Winter's Grasp + Shatterpoint.
  - **Cinderdancer**: starts with Cinder Step + Third Step.
  - **Bloodsworn**: starts with Blood Ritual + Siphoning Edge.
- **Heat 1–10**: opt-in rules (tougher, faster, more elites, less healing…) for +20% Embers each. Each win raises the ceiling by one.
- **Boons**: 32 in total. That's the original 20, plus 8 new ones, plus 4 **Legendary** duos that appear only once you own both halves:
  - **Tempest Crown**: Static Edge + Storm Conduit.
  - **Absolute Zero**: Shatterpoint + Winter's Grasp.
  - **Phoenix Rite**: Cinder Step + Blood Ritual.
  - **Bladestorm**: Blade Echo + Twin Wave.
- **Dark Altar** bargains appear after waves 3 and 6 (every 4th wave in Endless).
- **Cursed elites** appear from wave 5, or from wave 1 at Heat 5+:
  - **Hasted**: much faster.
  - **Volatile**: explodes on death.
  - **Splitting**: spawns imps on death.
  - **Warded**: a barrier soaks damage before health.

## How it's built

Gameplay is a line-by-line port of the original JavaScript. It still runs in the original
2D "pixel" plane, so every tuning number (speeds, ranges, cooldowns, damage) is unchanged.
The view layer maps that plane into 3D at 1 m = 40 px (`M.W`, `M.Dir`, `M.Yaw`).
Run structure (wave composition, boon offers, altars, curses) uses a seeded RNG (`Run.Rng`),
which is what makes the Daily Rite identical for everyone.

```
Scripts/Game.cs                state machine, run lifecycle (waves, boons, altars, results), frame loop
Scripts/Gameplay/Player.cs     movement, dash, combo, mana, spells, revives, orbit   (+ 3D view region)
Scripts/Gameplay/Enemies.cs    5 AIs, the boss, elite curses, damage pipeline        (+ 3D view region)
Scripts/Gameplay/Projectiles.cs  crescents, nova, skyfall, shots, pickups, ice spikes
Scripts/Gameplay/Upgrades.cs   boon pool, legendary duos, Dark Altar bargains
Scripts/Gameplay/Waves.cs      authored + generated waves, Heat scaling, spawn portals
Scripts/Gameplay/Meta.cs       Sanctum upgrades, Blade Forms, Heat, per-run state + Ember payout
Scripts/Core/Profile.cs        persistent progress (PlayerPrefs JSON)
Scripts/Core/Settings.cs       options (audio, shake, flashes, damage numbers, display)
Scripts/Core/GameInput.cs      keyboard/mouse + gamepad, auto device switching
Scripts/Core/Audio.cs          procedural SFX layered with CC0 samples + generative music
Scripts/View/CharacterView.cs  rigged character: Playables crossfades, weapon sockets, fresnel overlay
Scripts/View/FX.cs, Gfx.cs     particles, rings, lightning, afterimages, ground decals and lines
Scripts/View/World.cs          colosseum, barrier, braziers, lighting, fog
Scripts/View/PostFX.cs         bloom / ACES / grading / hit + low-HP pulses
Scripts/UI/UI.cs, Menus.cs     HUD + boon cards; main menu, run setup, Sanctum, settings, pause, results
Scripts/Editor/                FBX/texture import rules, material + clip extraction, scene + build helpers
Scripts/Autotest.cs            only active with "-mbauto <dir>": scripted screenshot run (own save slot)
```

Animation clips live in `Resources/Anim` as standalone `.anim` files. The source FBXs they
came from are in `SourceArt/` (outside `Resources`, so they don't ship); rerun
`MageBlade ▸ Extract Animation Clips` after adding new ones. A Windows build is about 180 MB.

## Assets

- **Characters & props** (`Resources/Characters`, `Resources/Props`): generated with Meshy AI
  (text-to-3D, PBR textures, auto-rigging, animation library). Every character design is original.
- **Arena** (`Resources/Models/Arena`): modelled in Blender: floor, rune circle, walls, gates, stands.
- **Textures** (`Resources/Textures`): Poly Haven, CC0. Used here: `stone_tiles_02`, `castle_wall_slates`, `castle_brick_07`.
- **Sound effects** (`Resources/Audio`): Kenney "Impact Sounds" and "RPG Audio", CC0 (license files
  included), layered under the synthesized sounds.
- **Music** (`Resources/Music`): an original score composed as code in `Tools/Music/compose.py`:
  - "Embers of the Arena": the menu theme.
  - "Steel Feeds the Storm": the combat theme, as three in-sync layers (base, drums, heroic) that build with wave intensity.
  - "The Hollow King": the boss theme.
  - Victory and defeat stings.

  It's rendered with [FluidSynth](https://www.fluidsynth.org/) and the MuseScore_General soundfont (MIT):
  FluidR3 © 2000–2002 Frank Wen; FluidR3Mono © 2014–17 Michael Cowgill; MuseScore_General adaptation © 2018–19
  S. Christian Collins; Temple Blocks © 2002 Ethan Winer; Drumline Cymbals © 2016 Michael Schorsch.
  To change the music, edit `compose.py` and run `python Tools/Music/compose.py` (needs `mido`, `numpy`,
  `scipy`, `ffmpeg`, plus FluidSynth and the MuseScore_General soundfont). Loops are rendered
  three passes deep and crossfaded at the seam so they repeat without a click.
- **Fonts** (`Resources/Fonts`): Cinzel and Rajdhani, SIL Open Font License (license files included).
