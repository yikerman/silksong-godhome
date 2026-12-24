# The Loom of Recollection · 织忆圣所

[简体中文](README.md) | **English**

Revisit 56 boss fights and take on five pantheons in *Hollow Knight: Silksong*. The Loom uses Silksong’s own Weaver lifts and scenery.

This branch builds on the [original Godhome mod](https://github.com/passionsugar/silksong-godhome).

A BepInEx 5 plugin. Unofficial fan work, not affiliated with Team Cherry.

![The cocoon above the bench](docs/img/readme/loom-sanctum.jpg)

## Quick start

1. [Build the archive](#build-from-source) for this branch or use a packaged development build. Close the game and follow the [install instructions](#install).
2. Start the game, pick an **empty save slot** on the main menu and choose "The Loom of Recollection" in the play mode menu. You start with every ability, tool and crest.
3. From the bench, go left for the pantheons or right for the Hall of Statues. Press Up at a gate or lift. Both ends of the hall and the west side of each pantheon floor have a gate back to the sanctum.

Your normal saves are not touched: the mod only changes things inside this save.

## Screenshots

| | |
|:---:|:---:|
| ![Statues of different sizes](docs/img/readme/loom-gallery.jpg) | ![The lift at the entrance](docs/img/readme/loom-lift.jpg) |
| Press Up at a statue to choose a difficulty. Strike the lever to switch forms. The light above it marks the selected form. | Press Up to ride the lift. Release the key before riding back. |
| ![Choosing a difficulty](docs/img/readme/statue-challenge.jpg) | ![A boss fight](docs/img/readme/boss-fight.jpg) |
| Check your bindings before you pick a tier. | Return to the statue or pantheon door after the challenge. |
| ![Challenge Records at the scroll rack](docs/img/readme/loom-records.jpg) | ![The Pantheon of Pharloom](docs/img/readme/loom-summit.jpg) |
| Choose a portrait to see wins and best times for that form. | Look for the gold gate between the silk curtains on the top floor. |

## Features

- **56 boss fights**, including six from Sea of Sorrow. Three difficulty tiers:
  - **Plain Weave**: the original difficulty.
  - **Double Weave**: you take double damage.
  - **Severed Thread**: one hit and you die.
- **Challenge Records** are on the scroll rack at the west end of the lower gallery. Use the directional controls or mouse to browse 56 forms and their wins and best times per tier. After a first victory or a new best time, the board opens on the updated entry once.
- **Statues** light a lamp the first time you beat a tier. Each fight shows active bindings before you start. Reopening the same fight selects the last tier you played. Three threads on the cocoon above the bench trace your progress through the tiers.
- From the **pause menu**, retry the current fight or end the challenge and return to the lobby. A statue retry counts as a new attempt with the same tier and bindings.
- **Five pantheons**: the Needle, the Performer, the Singer and the Watcher have 12 fights each, with a rest stop after the sixth. Clear all four to open the fifth, the Pantheon of Pharloom: 48 fights with a rest stop every six. A results screen at the end shows the crest from your last fight, the bindings you used and your time, with a mark for a hitless run.
- Check **run progress** on the pause menu. A knot beside the bench at each rest stop lights up for each section cleared. Newly earned seals light up above the door after the results screen. Clear the first four pantheons and approach the fifth door to see its seal lift.
- To practise one fight in a pantheon, choose **Retry Battle** while paused. You start that fight again with the same health, Silk, gear and supplies you had when you entered. Temporary buffs expire. The entire run becomes practice and cannot set records or unlock doors or rewards. Start a fresh run at the gate to compete again.
- Each gate shows where you last fell during this session. Clearing that pantheon removes the note. Practice runs and voluntary exits leave it unchanged.
- **After a win** you usually have three seconds to Bind if you have enough Silk. A Bind in progress gets up to 1.5 more seconds. The pantheon clock skips this interval and rest stops, resuming on entry to the next fight.
- **Four bindings**
  - **Needle**: the needle's level is capped.
  - **Masks**: your masks are capped.
  - **Tools or crest**: pick one in the game's Game settings. With tools, every tool stops working; with crest, the yellow and blue slots are sealed.
  - **Silk**: your silk spool is capped.

  Choose bindings at the pantheon door. For a single fight, use the stand just inside the lower gallery. These bindings clear when you leave the hall.
- **Godhome battle music** plays by default for Pinstress, Shakra, and Garmond & Zaza. In Sound settings, choose All to include bosses without a theme of their own or Original to use the game's music.
- **Safe saves**: during a fight the game saves your state from before the fight, and you return to it whether you win or die. No Steam achievements are unlocked in this save.

## Install

Extract the development archive for this branch into an empty folder and close the game.

- **Windows**: double-click `install.bat`. To uninstall, double-click `uninstall.bat`. For a game installed elsewhere, run `install.ps1 -GameDir "<game folder>"`.
- **macOS / Linux** (including SteamOS): open Terminal in the extracted folder and run `bash install.sh`. Uninstall with `bash install.sh --uninstall`; pass `--game-dir "<game folder>"` if the game is installed elsewhere. Then set Steam's Launch Options to:
  - Intel Mac, Linux native: `./run_bepinex.sh %command%`
  - Apple Silicon (M-series): `arch -x86_64 ./run_bepinex.sh %command%`. `BepInExPack_Silksong`'s `libdoorstop.dylib` is `x86_64`-only, so the game has to run through Rosetta 2 with `arch -x86_64`.
- **r2modman, Gale and other mod managers**: do not run the one-click installer. Install the dependencies in your manager, then copy `BepInEx/plugins/Godhome` from the archive into that profile's `BepInEx/plugins` (see Manual install in the archive's `README.txt`).

The installer finds your Steam game, installs missing dependencies from Thunderstore, and copies the mod to `BepInEx/plugins/Godhome`. For updates, extract each new archive into an empty folder first.

You need (the installer sets these up):

- *Hollow Knight: Silksong* 1.1.33339 (the Sea of Sorrow update) or later (this branch was tested on Linux with 1.1.33502). For the old game version 1.0.30000, use 0.14.0.
- BepInEx 5 (`silksong_modding-BepInExPack_Silksong` 1.0.3)
- `silksong_modding-DataManager` 1.2.2 and `silksong_modding-I18N` 1.1.1.

## FAQ

- **"The Loom of Recollection" is missing from the play mode menu.** BepInEx is most likely not starting. If MelonLoader is installed, the game starts only MelonLoader while it is there, and MelonLoader 0.7 and later also overwrite BepInEx's loader `winhttp.dll`. On Windows, run the one-click installer again and let it disable MelonLoader: its loader file is moved into `BepInEx\Godhome-backup`, while the MelonLoader folder and its mods stay. Move the file back to use MelonLoader again (this mod will then not load). Without MelonLoader, open an [issue](https://github.com/yikerman/silksong-godhome/issues) with `BepInEx\LogOutput.log` and the install log `BepInEx\Godhome-install.log`.
- **Can I keep my old Godhome save?** Yes. You will wake up at the Loom's bench with your statue records, selected forms and pantheon progress intact.
- **Does it affect my normal saves?** No. The mode only works inside its own save; in your normal saves the mod changes nothing.
- **How do I report a problem?** Close the game and open an [issue](https://github.com/yikerman/silksong-godhome/issues) with `BepInEx\LogOutput.log` attached. Say which version you use, which boss and difficulty, and what happened right before (for example, you had just died, just won, or just paused). Screenshots help.

## Build from source

- You need the .NET SDK (developed and tested with 10.0; the project uses the latest C# language version, so older SDKs may fail).
- Game references: there is no `Silksong.GameLibs` for game 1.1 (Sea of Sorrow) yet, so generate them from a game with BepInEx installed:
  `powershell -File scripts/make-reflibs.ps1 -Game <game folder> -Out <output folder>` (`pwsh` on macOS/Linux),
  then set `<SilksongRefDir>output folder</SilksongRefDir>` in `src/Godhome/SilksongPath.props` (not tracked by git), or pass `-p:SilksongRefDir=<output folder>`.
- `dotnet build src/Godhome/Godhome.csproj -c Release`
- `python3 tools/check_data.py` checks translation keys, placeholders and battle data offline with Python 3.9 or newer.
- To install into the game right after building, add `-p:SilksongPluginsFolder=<game folder>\BepInEx\plugins`, or put a `SilksongPath.props` (not tracked by git) in `src/Godhome/`.
- To build the release archive: `powershell -File scripts/package.ps1` (or `pwsh -File scripts/package.ps1` on macOS/Linux). The script's paths are in `scripts/env.ps1`; put anything that differs on your machine in `scripts/env.local.ps1` (not tracked by git).

## Documentation

- [`CHANGELOG.md`](CHANGELOG.md): what changed in each version (English and Chinese)
- The rest is in Chinese:
  - `PROGRESS.md`: development log (what was done at each step, how it was tested, code reviews and fixes)
  - `docs/design.md`, `docs/v2-design.md`, `docs/pantheon-design.md`: design
  - `docs/boss-inventory.md`, `data/bosses.json`: boss list and arena data

## License

Code is available under the [MIT license](LICENSE). *Hollow Knight: Silksong* and its assets belong to Team Cherry. Screenshots illustrate the mod.
