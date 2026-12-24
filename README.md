# 织忆圣所 · The Loom of Recollection

**简体中文** | [English](README.en.md)

在《空洞骑士：丝之歌》里重温 56 场 Boss 战，或挑战五座万神殿。圣所建在织巢，使用《丝之歌》自己的升降台和场景素材。
本分支基于[原项目](https://github.com/passionsugar/silksong-godhome)开发。

BepInEx 5 插件。非官方粉丝作品，与 Team Cherry 无关。

![织忆圣所的悬茧和长椅](docs/img/readme/loom-sanctum.jpg)

## 快速开始

1. 按[源码构建](#从源码构建)生成本分支的安装包，或使用已经打好的开发版压缩包。关掉游戏，按[安装说明](#安装)安装。
2. 进游戏，主菜单选一个**空的存档槽**，在「模式选择」里选「织忆圣所」。一开始就有全部能力、工具和纹章。
3. 从长椅向左去万神殿，向右去忆像长廊。靠近门或升降台时按「上」。长廊两端都能换层或回圣所，万神殿每层西侧都有回程门。

普通存档不受影响：模组的改动只在这个神居存档里生效。

## 截图

| | |
|:---:|:---:|
| ![体型各异的石像](docs/img/readme/loom-gallery.jpg) | ![站在长廊入口](docs/img/readme/loom-lift.jpg) |
| 在雕像前按「上」选难度。敲杆换形态，杆上方的亮点标出当前选择。 | 在升降台上按「上」换层，松开后可再次搭乘。 |
| ![选择难度](docs/img/readme/statue-challenge.jpg) | ![战斗场地](docs/img/readme/boss-fight.jpg) |
| 面板显示本场束缚。三档难度各自记录胜场和最佳用时。 | 结束后回到原来的雕像或万神殿门前。 |
| ![卷轴架上的挑战记录](docs/img/readme/loom-records.jpg) | ![顶层的纺络万神殿](docs/img/readme/loom-summit.jpg) |
| 选中头像，查看这一形态的战绩。 | 见到丝幕间的金色大门，就到顶层了。 |

## 有什么

- **56 场 Boss 战**，包括“悲恸之海”的 6 场。三档难度：
  - **素织**：原版强度。
  - **重织**：受到的伤害翻倍。
  - **断丝**：挨一下就死。
- **挑战记录**在长廊下层西侧的卷轴架上。用方向键、摇杆或鼠标浏览 56 种形态，可查看各档胜场和最快用时。首次通过某档或刷新纪录后，下次查看时会选中刚挑战的形态。
- **雕像**初次点灯时有一缕光落在座前。上次挑战的难度会在同一对手的面板中保留，确认前也能看到本场束缚。主厅悬茧上的三道丝线分别随三档通关进度延伸。
- **暂停菜单**可以重新挑战当前对手，也可以放弃并回到大厅。单场重试沿用难度和束缚，另算一次尝试。
- **五个万神殿**：针师、伶人、歌者、守望四个万神殿各 12 场，打到第 6 场后有一次休息。前四个都通关后开启第五个“纺络万神殿”：48 场，每 6 场休息一次。打完有结算画面，显示最后一战的纹章、用过的束缚和用时，没挨打会标“无伤”。
- **连战进度**可在暂停菜单里查看。休息点的长椅旁，每一段连战对应一枚丝结，已经打完的段落会亮起。新获得的束缚徽记会在结算后点亮。四殿通过后，第一次走近顶层时能看到第五门的解封演出。
- **万神殿中途想练某一战**，暂停后选「重试本战」。血量、灵丝、配装和补给恢复到这场开战时的状态，临时增益清除。这一轮转为练习，打完也不记战绩、不解锁新门或奖励。下次从门前开始连战，照常记录。
- 门前会显示本次读档期间上次战败的场次和对手。通过该殿后提示消失，练习和主动放弃不影响它。
- **战后缚丝**　通常在判胜后停留 3 秒。有足够灵丝时可以手动缚丝，已经开始的缚丝最多再等 1.5 秒。连战计时跳过战后停留和休息点，下一战进场时继续。
- **四种束缚**
  - **织针**：织针等级封顶。
  - **面具**：面具格数封顶。
  - **工具或纹章**：在游戏的「游戏」设置里二选一。选工具，所有工具都失去作用；选纹章，黄、蓝槽封锁。
  - **灵丝**：灵丝轴格数封顶。

  在万神殿门前选择连战束缚。忆像长廊下层入口的束缚台用于单场挑战，离开长廊即解除。
- **神居战斗音乐**　针姬、沙克拉、加蒙德与扎扎默认使用神居战斗曲。在「声音」设置中选择「全部」可为没有专属战斗曲的 Boss 使用这首曲子，选择「原版」则恢复游戏配乐。
- **存档安全**：战斗中游戏存的是开战前的状态，打完或死了都回到开战前。神居存档里不解锁 Steam 成就。

## 安装

解压当前分支的完整安装包，关闭游戏。

- **Windows**：双击 `install.bat`。卸载双击 `uninstall.bat`。游戏装在别处时用 `install.ps1 -GameDir "<游戏文件夹>"`。
- **macOS / Linux**（含 SteamOS）：在终端进入解压目录，运行 `bash install.sh`。卸载用 `bash install.sh --uninstall`；游戏装在别处用 `bash install.sh --game-dir "<游戏文件夹>"`。装好后在 Steam 的启动选项里填：
  - Intel Mac、Linux 原生版：`./run_bepinex.sh %command%`
  - Apple Silicon（M 系列）：`arch -x86_64 ./run_bepinex.sh %command%`。当前 `BepInExPack_Silksong` 的 `libdoorstop.dylib` 只支持 `x86_64`，必须加 `arch -x86_64`，经 Rosetta 2 启动。
- **r2modman、Gale 等模组管理器**：不要运行一键安装脚本。先在管理器里装好前置，再把压缩包里的 `BepInEx/plugins/Godhome` 复制进对应配置的 `BepInEx/plugins`（见压缩包里 `README.txt` 的手动安装说明）。

安装器会查找 Steam 游戏目录并补齐下列依赖，将插件放入 `BepInEx/plugins/Godhome`。更新时请把新压缩包解压到空目录再运行安装器。

需要（一键安装会自动装好）：

- 正版《空洞骑士：丝之歌》1.1.33339（“悲恸之海”更新）或更新的版本（本分支在 Linux 原生版 1.1.33502 上测试）。旧版 1.0.30000 请用 0.14.0。
- BepInEx 5（`silksong_modding-BepInExPack_Silksong` 1.0.3）
- `silksong_modding-DataManager` 1.2.2 和 `silksong_modding-I18N` 1.1.1。

## 常见问题

- **主菜单的“模式选择”里没有「织忆圣所」？** 多半是 BepInEx 没启动。装了 MelonLoader 的：它在的时候游戏只启动 MelonLoader，不启动 BepInEx；MelonLoader 0.7 起还会把 BepInEx 的启动文件 `winhttp.dll` 盖掉。Windows 上重新运行一键安装，按提示停用 MelonLoader 就行：它的启动文件挪进 `BepInEx\Godhome-backup`，MelonLoader 文件夹和它的模组不动，想用时挪回来（那时织忆圣所不加载）。没装 MelonLoader 的，请在 [Issues](https://github.com/yikerman/silksong-godhome/issues) 附上 `BepInEx\LogOutput.log` 和安装记录 `BepInEx\Godhome-install.log`。
- **旧的神居存档还能用吗？** 可以。旧档会回到织忆圣所的长椅，保留雕像战绩、拉杆选择和万神殿记录。
- **会影响普通存档吗？** 不会。模式只在神居存档里生效；普通存档照常玩，模组什么都不改。
- **遇到问题怎么反馈？** 关掉游戏后，在 [Issues](https://github.com/yikerman/silksong-godhome/issues) 附上 `BepInEx\LogOutput.log`，写清楚用的是哪个版本、打的哪个 Boss、哪一档难度、出事前做了什么（比如是不是刚死、刚打完、刚按了暂停）。有截图更好。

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
- `docs/boss-inventory.md`、`data/bosses.json`：Boss 清单和场地数据

## 许可

代码采用 [MIT 许可](LICENSE)。《空洞骑士：丝之歌》及其素材归 Team Cherry 所有。游戏截图用于展示模组效果。
