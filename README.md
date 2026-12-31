# Rogue Minimap

A minimap mod for **Rogue: Genesia**, built on the game's official ModGenesia loader.

It shows what matters in a horde: chests, shrines, altars, objectives, elites, bosses and
breakable crates, plus every regular enemy as a red dot. It remembers the ground you've explored this stage, draws
walls and obstacles from the game's own collision data, and opens a big overview map on a
key press. It's read-only and never changes the game state.

![Preview](mod/ModPreview.png)

| Circle (default) | Square, bottom-left | Zoomed, terrain |
|---|---|---|
| ![](docs/minimap-circle.png) | ![](docs/minimap-square.png) | ![](docs/minimap-terrain-zoomed.png) |

![Big map](docs/bigmap.png)

*These screenshots come from the built-in self-test: a synthetic stage drawn over the main menu.*

## Features

- **Minimap** in any corner, as a circle or a square, with adjustable size, margins, opacity and icon size.
- **Points of interest** use the game's own map sprites: chests (boss chests glow), shrines by god,
  used shrines dimmed, challenge shrines, altars, objective NPCs and items, elites and bosses.
  Magnets, potions, shards and food are optional.
- **Breakables**: crates (brown) and gold cacti (gold) you can break for loot.
- **Enemies**: every regular enemy as a red dot; hordes merge into a brighter, warmer cloud.
  It's drawn into one small texture a few times a second, so a thousand enemies cost about
  the same as ten.
- **Distance rings**: labelled rings at round distances (25 and 50 on the default range),
  so you can read how far anything is at a glance.
- **Pinned edge icons**: bosses, chests and objectives outside the range stay on the rim
  and show their distance. Pinned icons shrink and fade the farther away they are, and
  elites more than twice the range away are left off the rim.
- **Explored area and terrain**: the map remembers where you've been this stage. Rocks,
  walls and buildings come from the game's own 2D collision proxies and are drawn as smooth contours.
- **Big map** (`M`): a large centered overview with a legend that counts everything on it.
- **Zoom** (`=` / `-`, or numpad `+` / `-`) for the minimap or the big map, saved automatically.
- **Orientation**: match the camera (default), rotate with the player, or fixed.
- **Native off-screen arrows** (optional): the game's own edge-of-screen arrows for bosses,
  elites, shrines or challenge shrines it doesn't already point at. It never duplicates an
  arrow the game already shows.
- **Hides itself** while paused, choosing upgrades, in shops, and whenever the game hides its HUD.
- **Every setting is in the game's own Options menu** under the **Minimap** tab. The keys can be
  rebound in the game's Controls menu.

## Install

Download **`RogueMinimap-<version>.zip`** and its **`.zip.sha256`** from
[GitHub Releases](https://github.com/tzii/RogueMinimap/releases). Check the game version
in the release notes. GitHub's automatic source archives lack the DLL. Until the first ZIP
is published, [build from source](#build-from-source).

1. Use the **Modded** build (Mono, with `Rogue Genesia_Data\Managed\ModGenesia.dll`).
   The Vanilla IL2CPP build can't load this mod.
2. Compare `Get-FileHash .\RogueMinimap-1.1.0.zip -Algorithm SHA256` with the first
   field of the checksum file, substituting your version. If they match, extract the ZIP
   **into `<game>\Modded\Mods\`**. Check that `RogueMinimap.dll` and
   `RogueMinimap.rgmod` sit together in `Mods\RogueMinimap\`, one folder deep.
3. Start the Modded build, open **Mods** in the main menu and enable **Rogue Minimap**.
4. Adjust it under **Options → Minimap**.

> **Leaderboards:** the game turns off leaderboard submission for any session where a mod
> registers options or keybinds. This mod does, so runs played with it don't go to the Steam
> leaderboards. That's the developers' rule for modded play, and a minimap is an advantage.

## Default keys

| Action          | Key                      |
|-----------------|--------------------------|
| Open map (big map) | `M`                   |
| Toggle minimap  | `N`                      |
| Zoom in / out   | `=` / `-` (numpad `+`/`-`) |

## Settings

| Group | Setting | Default |
|---|---|---|
| Minimap | Show minimap · Shape · Orientation · Range · Map detail · Hide in menus | on · Circle · Match camera · 60 · Explored area and terrain · on |
| Minimap layout | Position · Size · Horizontal/vertical margin · Opacity · Icon size | Top right · 240 · 24/24 · 90% · 100% |
| Minimap icons | Chests · Shrines · Used shrines · Challenge shrines · Objectives and altars · Bosses · Elites · Magnets/potions/shards · Food · Breakables · Enemies · Distance rings · Pin to edge · Distance on pinned icons | all on except Food |
| Big map | Range · Opacity · Legend | 180 · 92% · on |
| Off-screen arrows | Bosses · Elites · All unused shrines · Challenge shrines | Bosses only |

"All unused shrines" gives you for free what the game sells as a Soul Shop upgrade
(tracking the closest shrine), so it's off by default.

## Build from source

Requirements: the .NET SDK (any version that can target `netstandard2.1`) and the game's
Modded build.

```powershell
dotnet build -c Release
# custom install location:
dotnet build -c Release -p:GameDir="D:\SteamLibrary\steamapps\common\Rogue Genesia\Modded"
```

The build compiles against the game's own DLLs and copies the mod straight into
`<GameDir>\Mods\RogueMinimap`. Pass `-p:DeployMod=false` to only build.

Other tools:

- `tools\package.ps1` builds and verifies a ZIP without deploying (see below).
- `tools\selftest.ps1` starts the game with `-rogueminimap-selftest <folder>`. The mod draws
  itself over the main menu with a synthetic stage, saves a screenshot of each layout,
  and quits. Audio is muted and no options are written.
- `tools\make-art.ps1` regenerates `ModIcon.png` and `ModPreview.png`.

## Packaging a release

Use PowerShell 7 and the .NET SDK. The first command builds with `DeployMod=false`,
then checks every zipped file against the build or checkout and writes the ZIP and
SHA-256 file in `dist\`. The second repeats verification without rebuilding.

```powershell
./tools/package.ps1 -GameDir "D:\SteamLibrary\steamapps\common\Rogue Genesia\Modded" -Tag v1.1.0
./tools/verify-package.ps1 -Zip dist/RogueMinimap-1.1.0.zip -Tag v1.1.0
```

Pull requests run `./tools/test-package.ps1` with a disposable DLL. On tag pushes the
same read-only job checks the exact tag before the draft job can access private
game references. Packaging checks the compiled mod entry point version as well as
the assembly and manifest. Configure the GitHub **release** environment
for trusted version tags only. Set the secret `GAME_REFS_URL` to a private HTTPS download
of a ZIP containing the project's `GameReference` DLLs at its root, from the Modded
`Managed` directory. Set `GAME_REFS_SHA256` to its SHA-256 hex digest and `GAME_VERSION`
to the matching game version (e.g. `1.1.0.3`) as environment variables in GitHub Actions.
Keep the reference ZIP out of the repository and release assets.

1. Match the project, mod entry point and manifest versions. Push the corresponding
   `v<major>.<minor>.<patch>` tag to create a **draft** with the verified ZIP and checksum.
2. Before publishing, download the draft assets and follow the install steps on a
   clean Modded install. Confirm the game version, enable the mod, check Options →
   Minimap, and try `M`, `N` and zoom in a stage. Record the tested version in the notes.

## How it works

| What | Source in the game (`RogueGenesia.dll`) |
|---|---|
| Shrines | `ShrineEntity.ActiveShrine` (live list), `Used`, `Blessing` |
| Challenge shrines, altars | `ShrineChallengeEntity`, `AltarEntity`, found about once a second |
| Objective NPCs / items | `ObjectiveNPC`, `ObjectiveCollectible` |
| Elites and bosses | `EnemyManager.GetElitesMonsters` (tier ≥ Elite), `Monster.Boss` |
| Chests and pickups | `CollectibleManager.CollectibleList`, scanning only the loot lists it draws |
| Breakables | `CrateCollisionDetection` (and its `GoldCactus` subclass), found every 2.5 s, only while shown |
| Enemies | `EnemyManager.GetMonsters`, splatted into one 128–512px texture about 7 times a second |
| Terrain | `EnemyManager.BlockColliders`, sampled with `Physics2D.OverlapPoint`, once per 1.5-unit cell as it is revealed |
| Off-screen arrows | `GlobalIndicatorHelper` |
| Settings and keys | `ModGenesia.ModOption` |

There are no Harmony patches and no per-frame scene searches. The mod polls game state
instead of subscribing to events, because the game clears every event listener whenever
mods are reloaded.

## Compatibility

Built and tested against Rogue: Genesia **1.1.0.3 (Worlds Ascension)**, Unity 6000.3.11.
If a game update renames something the mod relies on, the affected feature turns itself off
with a line in `Player.log` (prefixed `[RogueMinimap]`), and the rest keeps working.
