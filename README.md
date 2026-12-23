# 织忆圣所 · The Loom of Recollection

**简体中文** | [English](README.en.md)

[![最新版本](https://img.shields.io/github/v/release/passionsugar/silksong-godhome?label=%E6%9C%80%E6%96%B0%E7%89%88%E6%9C%AC)](https://github.com/passionsugar/silksong-godhome/releases/latest)
[![许可](https://img.shields.io/github/license/passionsugar/silksong-godhome?label=%E8%AE%B8%E5%8F%AF)](LICENSE)

给《空洞骑士：丝之歌》加一座神居：在雕像前重温 56 场 Boss 战，去五个万神殿连战，用难度和束缚给自己加码。
装了《空洞骑士》的话，大厅、手办屋和万神殿的门直接用前作神居的场景。

BepInEx 5 插件。非官方粉丝作品，与 Team Cherry 无关。

![第五个万神殿“纺络万神殿”的门（装了前作时的前作神居屋顶）](docs/img/readme/banner-pantheon-of-pharloom.jpg)

## 快速开始

1. 下载[最新版本](https://github.com/passionsugar/silksong-godhome/releases/latest)的压缩包，整个解压出来，关掉游戏。Windows 双击 `install.bat`；macOS、Linux 见下面的[安装](#安装)。
2. 进游戏，主菜单选一个**空的存档槽**，在「模式选择」里选「织忆圣所」。一开始就有全部能力、工具和纹章。
3. 走到雕像前按「上」，选难度开打，打完回到雕像前。想连战就去万神殿的门前。

普通存档不受影响：模组的改动只在这个神居存档里生效。

## 截图

| | |
|:---:|:---:|
| ![手办屋的雕像](docs/img/readme/workshop-statues.jpg) | ![雕像前选难度](docs/img/readme/statue-challenge.jpg) |
| **手办屋**：每尊雕像是一场丝之歌的 Boss 战 | **挑战面板**：在雕像前选难度 |
| ![万神殿挑战](docs/img/readme/pantheon-challenge.jpg) | ![Boss 战](docs/img/readme/boss-fight.jpg) |
| **万神殿**：四种束缚任意组合 | **开打**：直接进 Boss 的原场地，打完回到雕像前 |
| ![总结板](docs/img/readme/boss-board.jpg) | ![织忆圣所的忆像长廊](docs/img/readme/loom-gallery.jpg) |
| **总结板**：全部 Boss 一览，打过的有标记 | **没装前作时**：用丝之歌素材搭的忆像长廊 |

截图来自中文版游戏。除了最后一张，都是装了《空洞骑士》时的前作神居场景。

## 有什么

- **56 场 Boss 战**，包括“悲恸之海”的 6 场。三档难度：
  - **素织**：原版强度。
  - **重织**：受到的伤害翻倍。
  - **断丝**：挨一下就死。
- **雕像战绩**按对手和难度分别记录。选中难度可看胜场和最快用时。回到同一对手的雕像前，默认选中上次挑战的难度。
- **暂停菜单**可以重新挑战当前对手，也可以放弃并回到大厅。单场重试沿用难度和束缚，另算一次尝试。
- **五个万神殿**：针师、伶人、歌者、守望四个万神殿各 12 场，打到第 6 场后有一次休息。前四个都通关后开启第五个“纺络万神殿”：48 场，每 6 场休息一次。打完有结算画面，显示最后一战的纹章、用过的束缚和用时，没挨打会标“无伤”。
- **万神殿中途想练某一战**，暂停后选「重试本战」。血量、灵丝、配装和补给恢复到这场开战时的状态，临时增益清除。这一轮转为练习，打完也不记战绩、不解锁新门或奖励。下次从门前开始连战，照常记录。
- 本次读档期间，门前会显示上次战败的场次和对手。通过该殿后提示消失，练习和主动放弃不影响它。
- **四种束缚**（照前作神居）：
  - **织针**：织针等级封顶。
  - **面具**：面具格数封顶。
  - **工具或纹章**：在游戏的「游戏」设置里二选一。选工具，所有工具都失去作用；选纹章，黄、蓝槽封锁。
  - **灵丝**：灵丝轴格数封顶。

  万神殿的门前可以选；手办屋、忆像长廊进门处的束缚台也能给单场挑战套上。
- **神居战斗音乐**：像前作神居那样，针姬、沙克拉、加蒙德与扎扎在神居里放神居战斗曲。在游戏的「声音」设置里还可以选「全部」，让所有没有专属战斗曲的 Boss 都放神居战斗曲；也可以换回「原版」。在「神居」和「全部」方案下，万神殿相邻两场使用同一首战斗曲时会连续播放，经过休息点时除外。
- **前作神居（可选）**：同一台电脑装了《空洞骑士》时，神居存档会直接用前作神居的场景：大厅、手办屋、万神殿的门、休息点的温泉，还有连战转场的特效和音效。这些场景在运行时从你本机的前作游戏文件里读取。没装前作，就用丝之歌素材搭的织忆圣所；在 Windows 版游戏里，圣所也放前作的连战转场，这一小段素材随模组附带（见[许可](#许可)）。
- **存档安全**：战斗中游戏存的是开战前的状态，打完或死了都回到开战前。神居存档里不解锁 Steam 成就。

## 安装

**一键安装**：下载 [Releases](https://github.com/passionsugar/silksong-godhome/releases) 里的压缩包，整个解压出来，关掉游戏：

- **Windows**：双击 `install.bat`。卸载双击 `uninstall.bat`。游戏装在别处时用 `install.ps1 -GameDir "<游戏文件夹>"`。
- **macOS / Linux**（含 SteamOS；Linux 为实验性支持，尚未实机测试）：在终端进入解压目录，运行 `bash install.sh`。卸载用 `bash install.sh --uninstall`；游戏装在别处用 `bash install.sh --game-dir "<游戏文件夹>"`。装好后在 Steam 的启动选项里填：
  - Intel Mac、Linux 原生版：`./run_bepinex.sh %command%`
  - Apple Silicon（M 系列）：`arch -x86_64 ./run_bepinex.sh %command%`。当前 `BepInExPack_Silksong` 的 `libdoorstop.dylib` 只支持 `x86_64`，必须加 `arch -x86_64`，经 Rosetta 2 启动。
- **r2modman、Gale 等模组管理器**：不要运行一键安装脚本。先在管理器里装好前置，再把压缩包里的 `BepInEx/plugins/Godhome` 复制进对应配置的 `BepInEx/plugins`（见压缩包里 `README.txt` 的手动安装说明）。

安装脚本会自动找到 Steam 里的游戏，缺的 BepInEx 和前置插件从 Thunderstore 下载装好（没装《空洞骑士》也会装 UnitySceneRepacker），再把模组复制进 `BepInEx/plugins/Godhome`。它不碰存档和游戏原文件。**更新**：把新版压缩包解压到一个新的空文件夹，再运行一次安装脚本。

需要（一键安装会自动装好）：

- 正版《空洞骑士：丝之歌》1.1.33339（“悲恸之海”更新）或更新的版本（已在 1.1.33404 上实测）。旧版 1.0.30000 请用 0.14.0。
- BepInEx 5（`silksong_modding-BepInExPack_Silksong` 1.0.3）
- 前置插件（Thunderstore 上有）：`silksong_modding-DataManager` 1.2.2、`silksong_modding-I18N` 1.1.1、`jakobhellermann-UnitySceneRepacker` 0.3.0
- 想用前作神居，还需在同一台电脑安装《空洞骑士》。Steam 版会自动找到；装在别处的，在 `BepInEx\config\local.silksong.godhome.cfg` 的 `Experimental.Hk1GameDir` 里填前作的游戏目录。

## 常见问题

- **主菜单的“模式选择”里没有「织忆圣所」？** 多半是 BepInEx 没启动。装了 MelonLoader 的：它在的时候游戏只启动 MelonLoader，不启动 BepInEx；MelonLoader 0.7 起还会把 BepInEx 的启动文件 `winhttp.dll` 盖掉。Windows 上重新运行一键安装，按提示停用 MelonLoader 就行：它的启动文件挪进 `BepInEx\Godhome-backup`，MelonLoader 文件夹和它的模组不动，想用时挪回来（那时织忆圣所不加载）。没装 MelonLoader 的，请在 [Issues](https://github.com/passionsugar/silksong-godhome/issues) 附上 `BepInEx\LogOutput.log` 和安装记录 `BepInEx\Godhome-install.log`。
- **装了《空洞骑士》，进去还是织忆圣所？** 请先确认已安装 UnitySceneRepacker 0.3.0。前作不在 Steam 默认的位置时，在配置里填 `Experimental.Hk1GameDir`。还不行的话，请在 [Issues](https://github.com/passionsugar/silksong-godhome/issues) 附上 `BepInEx\LogOutput.log`。
- **不想用前作神居？** 把配置里的 `Experimental.Hk1Godhome` 改成 `false`，就用丝之歌素材搭的织忆圣所。
- **会影响普通存档吗？** 不会。模式只在神居存档里生效；普通存档照常玩，模组什么都不改。
- **遇到问题怎么反馈？** 关掉游戏后，在 [Issues](https://github.com/passionsugar/silksong-godhome/issues) 附上 `BepInEx\LogOutput.log`，写清楚用的是哪个版本、打的哪个 Boss、哪一档难度、出事前做了什么（比如是不是刚死、刚打完、刚按了暂停）。有截图更好。

## 从源码构建

- 需要 .NET SDK（开发和测试用的是 10.0；项目用最新的 C# 语言版本，旧的 SDK 可能编不过）。
- 游戏的引用程序集：1.1 版（悲恸之海）还没有对应的 `Silksong.GameLibs`，先从装了 BepInEx 的游戏生成一份：
  `powershell -File scripts/make-reflibs.ps1 -Game <游戏目录> -Out <输出目录>`（macOS / Linux 用 `pwsh`），
  再在 `src/Godhome/SilksongPath.props`（不进 git）里设 `<SilksongRefDir>输出目录</SilksongRefDir>`，或者构建时加 `-p:SilksongRefDir=<输出目录>`。
- `dotnet build src/Godhome/Godhome.csproj -c Release`
- `python3 tools/check_data.py` 可离线核对中英文文本、占位符和战斗数据表，需要 Python 3.9 或更新版本。
- 想构建完直接装进游戏：构建时加 `-p:SilksongPluginsFolder=<游戏目录>\BepInEx\plugins`，或者在 `src/Godhome/` 放一个 `SilksongPath.props`（不进 git）。
- 打安装包：`powershell -File scripts/package.ps1`（macOS / Linux 用 PowerShell 7：`pwsh -File scripts/package.ps1`）。脚本的路径在 `scripts/env.ps1`，和默认值不一样的，写进 `scripts/env.local.ps1`（不进 git）。

## 文档

- [`CHANGELOG.md`](CHANGELOG.md)：每一版改了什么
- `PROGRESS.md`：开发日志（每一步做了什么、怎么实测、代码审查和修复）
- `docs/design.md`、`docs/v2-design.md`、`docs/pantheon-design.md`：设计
- `docs/hk1-port.md`、`docs/hk1-godhome-research.md`：前作神居的移植
- `docs/boss-inventory.md`、`data/bosses.json`：Boss 清单和场地数据

## 许可

MIT，见 [`LICENSE`](LICENSE)。《空洞骑士》《空洞骑士：丝之歌》和它们的素材归 Team Cherry 所有，不在 MIT 许可范围内。模组附带一小段《空洞骑士》的素材：连战转场的特效和音效（`src/Godhome/Hk1/gg_battle_transitions.bundle.gz`，编译后在 `Godhome.dll` 里），用织忆圣所或者读不到前作那一份时用，只支持 Windows 版游戏。除此之外，仓库和安装包不含游戏文件。截图仅用于展示模组效果。
