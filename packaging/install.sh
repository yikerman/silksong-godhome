#!/usr/bin/env bash
# 织忆圣所 The Loom of Recollection {VERSION} — macOS / Linux（实验性）一键安装 / macOS & Linux (experimental) installer
#
# 在终端里运行：bash install.sh。卸载：bash install.sh --uninstall
# 此分支在 Linux 原生版上验证了离线安装、更新和卸载。SteamOS 尚未验证。
# 做的事（只做这些）：
#   1. 找到《空洞骑士：丝之歌》的游戏文件夹（Steam 自动找；找不到会让你粘贴路径；也可以用 --game-dir 指定）。
#   2. 没装 BepInEx 5 的，从 Thunderstore 下载 BepInExPack_Silksong 装进游戏文件夹（校验 SHA-256，只加当前系统所需文件，不改游戏原文件）。
#   3. 从 Thunderstore 补齐 DataManager 和 I18N，核对 SHA-256。
#   4. 把这个压缩包里的 BepInEx/plugins/Godhome 整个换进游戏：先核对安装包（文件清单 Godhome.files.sha256、版本），
#      复制到暂存区核对后整个换进去，中途失败就换回旧的；别处的旧副本问过以后挪到备份（不删除）；装完再核对一遍。
#      要下载的都先下好再动游戏文件夹。前置插件也是暂存后整个换。
#      挪开的旧文件在 BepInEx/Godhome-backup/<时间>（BepInEx 不读那里，卸载也不删）。装完核对不过就明确说没装好（退出码 1）。
#      macOS 上同时清除新装文件的隔离标记。
# 不碰存档，不改游戏原文件，不改配置文件。游戏开着时不装。
#
# 参数 / Options:
#   --game-dir <path>     游戏文件夹（macOS 含 Hollow Knight Silksong.app；Linux 含 Hollow Knight Silksong）
#   --uninstall           卸载：删已知织忆圣所目录（Godhome / local-Godhome / passionsugar-Godhome）及缓存；其他副本单独询问（绝不删 plugins 根目录）
#   --no-download         不联网：缺什么就停下来告诉你
#   --package-dir <path>  前置插件的 zip 已经下好放在这里（文件名 作者-名字-版本.zip）
#   --yes, -y             不问，直接装（删除非标准目录或散落的旧版 Godhome.dll 仍需手动确认）
#   --help, -h            显示帮助 / show help

set -euo pipefail

MOD_VERSION='{VERSION}'
PROC_NAME='Hollow Knight Silksong'
STEAM_FOLDER='Hollow Knight Silksong'
STEAM_APPID='1030300'
# 这一版要的最低游戏版本：1.1.33339（悲恸之海更新）的 Steam buildid。只用来提醒，不挡安装。
MIN_GAME_BUILD=27278562
MIN_GAME_NAME='1.1.33339'
# 安装包的文件清单（每行“sha256  相对路径”，开头“# Godhome <版本>”）：核对安装包和装好的文件。
FILE_LIST_NAME='Godhome.files.sha256'
# 打包时写进来的文件清单 SHA-256（清单被截短、改过就认得出来）。没换掉（直接在源码里跑）时不查。
FILELIST_SHA256='{FILELIST_SHA256}'
PLUGIN_GUID='local.silksong.godhome'
# 每次运行唯一（时间 + 进程号），暂存区、备份不会和别的运行撞上。
STAMP="$(date +%Y%m%d_%H%M%S)_$$"
LOCK_DIR=''

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)"
if [ "$MOD_VERSION" = '{''VERSION}' ] && [ -f "$SCRIPT_DIR/../src/Godhome/Directory.Build.props" ]; then
    _props_ver="$(sed -nE 's/.*<Version>([^<]+)<\/Version>.*/\1/p' "$SCRIPT_DIR/../src/Godhome/Directory.Build.props" | sed -n '1p')"
    if [ -n "$_props_ver" ]; then
        MOD_VERSION="$_props_ver"
    fi
fi

# 检测操作系统（支持 macOS 与 Linux / SteamOS）
OS_NAME="$(uname -s)"
case "$OS_NAME" in
    Darwin)
        OS_TYPE='macos'
        PLATFORM_LABEL='macOS'
        APP_NAME='Hollow Knight Silksong.app'
        LOADER_NAME='libdoorstop.dylib'
        BEPINEX_SKIP='|winhttp.dll|libdoorstop.so|'
        NATIVE_EXT='dylib'
        ;;
    Linux)
        OS_TYPE='linux'
        PLATFORM_LABEL='Linux'
        APP_NAME='Hollow Knight Silksong'
        LOADER_NAME='libdoorstop.so'
        BEPINEX_SKIP='|winhttp.dll|libdoorstop.dylib|'
        NATIVE_EXT='so'
        ;;
    *)
        printf '不支持的操作系统 / Unsupported OS: %s（本脚本仅支持 macOS 与 Linux）\n' "$OS_NAME" >&2
        exit 1
        ;;
esac

# Thunderstore 作者|名字|版本|主 DLL|官方包 SHA-256
BEPINEX_NS='silksong_modding'
BEPINEX_NAME='BepInExPack_Silksong'
BEPINEX_VER='1.0.3'
BEPINEX_SHA256='a343275c6953ff12233e059d6d406fbdb9faf795fa695f12d5e7ad5c70fb6da7'

DEP_NAMES=(
    'silksong_modding|DataManager|1.2.2|Silksong.DataManager.dll|d196a270b08a9ac2a63d9f07a8d48fcd72adc87a7d348833e234c31cc0eae47c'
    'silksong_modding|I18N|1.1.1|Silksong.I18N.dll|b189681dda159edd8d8cabd5a71bc39ef165efea6f120f8b150a7f5898ce9e20'
)

GAME_DIR_ARG=''
UNINSTALL=0
NO_DOWNLOAD=0
PACKAGE_DIR=''
YES=0

WORK_DIR=''

cleanup() {
    if [ -n "$WORK_DIR" ] && [ -d "$WORK_DIR" ]; then
        rm -rf "$WORK_DIR"
    fi
    # 只放自己的锁（锁里记的进程号是自己的）。
    if [ -n "$LOCK_DIR" ] && [ -d "$LOCK_DIR" ] && [ "$(cat "$LOCK_DIR/pid" 2>/dev/null || true)" = "$$" ]; then
        rm -rf "$LOCK_DIR"
    fi
}
trap cleanup EXIT

# 颜色（非终端时自动关闭）
if [ -t 1 ]; then
    C_RESET=$'\033[0m'
    C_CYAN=$'\033[36m'
    C_GREEN=$'\033[32m'
    C_YELLOW=$'\033[33m'
    C_RED=$'\033[31m'
    C_GRAY=$'\033[90m'
else
    C_RESET='' C_CYAN='' C_GREEN='' C_YELLOW='' C_RED='' C_GRAY=''
fi

say() {
    printf '%s\n' "$1"
    if [ "${2:-}" != "" ]; then
        printf '%s  %s%s\n' "$C_GRAY" "$2" "$C_RESET"
    fi
}
step() { printf '\n%s== %s%s\n' "$C_CYAN" "$1" "$C_RESET"; }
ok()   { printf '%s  [OK] %s%s\n' "$C_GREEN" "$1" "$C_RESET"; }
warn() { printf '%s  [!] %s%s\n' "$C_YELLOW" "$1" "$C_RESET"; }
fail() {
    printf '\n%s出错了 / failed: %s%s\n' "$C_RED" "$1" "$C_RESET" >&2
    if [ "${2:-}" != "" ]; then
        printf '%s  %s%s\n' "$C_RED" "$2" "$C_RESET" >&2
    fi
    printf '%s没装完。织忆圣所要么还是原来那份、要么已经整个换成新版，不会只剩一半；解决上面的问题后重新运行就行。%s\n' "$C_RED" "$C_RESET" >&2
    printf '%s  Not finished. The mod is either the old copy or the complete new one, never half of it; fix the problem above and run it again.%s\n' "$C_RED" "$C_RESET" >&2
    exit 1
}

ask() {
    if [ "$YES" -eq 1 ]; then
        return 0
    fi
    local ans=''
    if ! read -r -p "$1 [Y/n]: " ans; then
        printf '\n' >&2
        return 1
    fi
    ans="$(printf '%s' "$ans" | sed -e 's/^[[:space:]]*//' -e 's/[[:space:]]*$//')"
    case "$ans" in
        [nN]*) return 1 ;;
        *) return 0 ;;
    esac
}

# 默认“否”的问题（降级之类）：--yes 时照做。
ask_no() {
    if [ "$YES" -eq 1 ]; then
        return 0
    fi
    local ans=''
    if ! read -r -p "$1 [y/N]: " ans; then
        printf '\n' >&2
        return 1
    fi
    ans="$(printf '%s' "$ans" | sed -e 's/^[[:space:]]*//' -e 's/[[:space:]]*$//')"
    case "$ans" in
        [yY]*) return 0 ;;
        *) return 1 ;;
    esac
}

# 删别人的文件这种事要玩家亲口说“是”：--yes 时也不删，默认是“否”。
ask_to_delete() {
    if [ "$YES" -eq 1 ]; then
        return 1
    fi
    local ans=''
    if ! read -r -p "$1 [y/N]: " ans; then
        printf '\n' >&2
        return 1
    fi
    ans="$(printf '%s' "$ans" | sed -e 's/^[[:space:]]*//' -e 's/[[:space:]]*$//')"
    case "$ans" in
        [yY]*) return 0 ;;
        *) return 1 ;;
    esac
}

usage() {
    cat <<EOF
织忆圣所 The Loom of Recollection ${MOD_VERSION} — ${PLATFORM_LABEL} 安装脚本 / ${PLATFORM_LABEL} installer

用法 / Usage:
  bash install.sh [选项 / options]

选项 / Options:
  --game-dir <path>     指定游戏目录（包含 ${APP_NAME}）/ game folder
  --uninstall           卸载模组（删已知织忆圣所目录及缓存；其他副本单独询问）/ uninstall mod only
  --no-download         离线模式，不联网下载 / do not download from Thunderstore
  --package-dir <path>  使用本地下载好的前置 zip 目录 / local package zip folder
  --yes, -y             自动确认安装 / non-interactive yes
  --help, -h            显示此帮助 / show this help
EOF
}

while [ $# -gt 0 ]; do
    case "$1" in
        --game-dir)
            [ $# -ge 2 ] || fail "--game-dir 需要提供路径" "--game-dir requires a path"
            GAME_DIR_ARG="$2"
            shift 2
            ;;
        --uninstall)
            UNINSTALL=1
            shift
            ;;
        --no-download)
            NO_DOWNLOAD=1
            shift
            ;;
        --package-dir)
            [ $# -ge 2 ] || fail "--package-dir 需要提供路径" "--package-dir requires a path"
            PACKAGE_DIR="$2"
            shift 2
            ;;
        --yes|-y)
            YES=1
            shift
            ;;
        --help|-h)
            usage
            exit 0
            ;;
        *)
            fail "不认识的参数：$1（用 --help 查看用法）" "unknown option: $1 (use --help)"
            ;;
    esac
done

# ───────────────────────────── 工具函数 ─────────────────────────────

trim_path() {
    local p="$1"
    # 去掉首尾空白、单双引号以及尾斜杠（保留根目录 /），并展开开头 ~/
    p="$(printf '%s' "$p" | sed -e 's/^[[:space:]]*//' -e 's/[[:space:]]*$//')"
    p="${p#\"}"
    p="${p%\"}"
    p="${p#\'}"
    p="${p%\'}"
    if [ -n "${HOME:-}" ]; then
        case "$p" in
            '~') p="$HOME" ;;
            '~/'*) p="$HOME/${p#\~/}" ;;
        esac
    fi
    while [ "$p" != "/" ] && [ "${p%/}" != "$p" ]; do
        p="${p%/}"
    done
    printf '%s' "$p"
}

if [ -n "$PACKAGE_DIR" ]; then
    PACKAGE_DIR="$(trim_path "$PACKAGE_DIR")"
fi

abs_dir() {
    (cd "$1" 2>/dev/null && pwd -P)
}

sha256_file() {
    local f="$1"
    if command -v shasum >/dev/null 2>&1; then
        shasum -a 256 "$f" | awk '{print tolower($1)}'
    elif command -v sha256sum >/dev/null 2>&1; then
        sha256sum "$f" | awk '{print tolower($1)}'
    else
        fail "缺少 shasum 或 sha256sum，无法校验文件完整性。" "neither shasum nor sha256sum is available"
    fi
}

check_required_tools() {
    local cmd
    for cmd in awk sed find; do
        command -v "$cmd" >/dev/null 2>&1 || fail "缺少系统命令：${cmd}" "missing required tool: ${cmd}"
    done
    if [ "$UNINSTALL" -eq 0 ]; then
        command -v unzip >/dev/null 2>&1 || fail "缺少 unzip，请先安装 unzip 后重试。" "missing required tool: unzip"
        if ! command -v shasum >/dev/null 2>&1 && ! command -v sha256sum >/dev/null 2>&1; then
            fail "缺少 shasum 或 sha256sum，无法校验文件完整性。" "missing shasum/sha256sum"
        fi
        if [ "$NO_DOWNLOAD" -eq 0 ] && ! command -v curl >/dev/null 2>&1; then
            fail "缺少 curl，无法下载前置插件（或用 --package-dir + --no-download 离线安装）。" "missing required tool: curl"
        fi
    fi
}

# 从 Thunderstore 的 manifest.json 提取字符串字段（去掉 UTF-8 BOM；兼容单行紧凑 JSON，无 SIGPIPE）。
json_field() {
    local file="$1"
    local key="$2"
    sed $'1s/^\xEF\xBB\xBF//' "$file" | awk -v k="$key" '
        BEGIN { found = 0 }
        !found {
            pat = "\"" k "\"[[:space:]]*:[[:space:]]*\"([^\"]*)\""
            if (match($0, pat)) {
                s = substr($0, RSTART, RLENGTH)
                sub(/^"[^"]*"[[:space:]]*:[[:space:]]*"/, "", s)
                sub(/"$/, "", s)
                print s
                found = 1
            }
        }
    '
}

# 比较语义版本 $1 >= $2（Major.Minor.Patch）
ver_ge() {
    local a="$1" b="$2"
    local a1 a2 a3 b1 b2 b3
    IFS='.' read -r a1 a2 a3 <<< "${a%%[-+]*}"
    IFS='.' read -r b1 b2 b3 <<< "${b%%[-+]*}"
    a1="${a1:-0}"; a2="${a2:-0}"; a3="${a3:-0}"
    b1="${b1:-0}"; b2="${b2:-0}"; b3="${b3:-0}"
    case "$a1$a2$a3$b1$b2$b3" in
        *[!0-9]*) return 1 ;;
    esac
    if [ "$a1" -ne "$b1" ]; then [ "$a1" -gt "$b1" ]; return $?; fi
    if [ "$a2" -ne "$b2" ]; then [ "$a2" -gt "$b2" ]; return $?; fi
    [ "$a3" -ge "$b3" ]
}

clear_quarantine() {
    local target="$1"
    if [ "$OS_TYPE" = "macos" ] && command -v xattr >/dev/null 2>&1 && [ -e "$target" ]; then
        xattr -dr com.apple.quarantine "$target" 2>/dev/null || true
    fi
}

# ───────────────────────────── 这个安装包、织忆圣所的版本 ─────────────────────────────

PKG_PLUGIN="$SCRIPT_DIR/BepInEx/plugins/Godhome"

# Godhome.dll 里记的版本（“0.21.0+提交号”取前面的 0.21.0）。读不出来输出空。
dll_version() {
    [ -f "$1" ] || return 0
    local m c rest
    m="$(LC_ALL=C grep -a -o -E '[0-9]+\.[0-9]+\.[0-9]+\+[0-9a-f]{7,40}' "$1" 2>/dev/null | sed -n '1p' || true)"
    [ -n "$m" ] || return 0
    # DLL 里这串字符正前方是它的长度字节；版本号长了以后（0.21.10 这种）长度字节可能正好是个数字、被一起读进来：
    # 第一个字符的编码等于后面字符串的长度时，它就是长度字节，去掉（Opus 复核）。
    c="${m:0:1}"
    rest="${m:1}"
    if [ "$(printf '%d' "'$c")" -eq "${#rest}" ]; then
        m="$rest"
    fi
    printf '%s' "${m%%+*}"
}

# 文件清单开头写的版本。
list_version() {
    [ -f "$1/$FILE_LIST_NAME" ] || return 0
    sed -nE '1s/^#[[:space:]]*Godhome[[:space:]]+([^[:space:]]+).*/\1/p' "$1/$FILE_LIST_NAME" | tr -d '\r'
}

# 按清单核对文件夹 $1（清单 $2）：缺的、内容不一样的，每行一个写到 stdout。
check_file_list() {
    local dir="$1" list="$2" line hash rel actual
    while IFS= read -r line || [ -n "$line" ]; do
        line="${line%$'\r'}"
        case "$line" in ''|'#'*) continue ;; esac
        hash="${line%% *}"
        rel="${line#* }"
        rel="${rel# }"
        rel="${rel#\*}"
        if [ ! -f "$dir/$rel" ]; then
            printf '%s（缺 / missing）\n' "$rel"
            continue
        fi
        actual="$(sha256_file "$dir/$rel")"
        if [ "$actual" != "$(printf '%s' "$hash" | tr 'A-F' 'a-f')" ]; then
            printf '%s（内容不对 / differs）\n' "$rel"
        fi
    done < "$list"
}

# 清单里列的相对路径，每行一个。
list_files() {
    tr -d '\r' < "$1" | sed -nE 's/^[0-9a-fA-F]{64}[[:space:]]+\*?//p'
}

# 文件夹 $1 里清单 $2 没有的文件（清单本身除外），每行一个相对路径。
extra_files() {
    local dir="$1" list="$2" names f rel
    names="$(list_files "$list")"
    while IFS= read -r -d '' f; do
        rel="${f#"$dir"/}"
        [ "$rel" = "$FILE_LIST_NAME" ] && continue
        if ! printf '%s\n' "$names" | grep -Fx -- "$rel" >/dev/null; then
            printf '%s\n' "$rel"
        fi
    done < <(find "$dir" -type f -print0)
}

# 安装包自己对不对：版本一致、每个文件都和打包时一样。不对就停，什么都不改。
verify_package() {
    local again='请重新下载压缩包，解压到一个新的空文件夹，再运行那里的 install.sh（不要解压到装过旧版的文件夹里覆盖）。'
    local again_en='Download the zip again, extract it into a NEW EMPTY folder and run install.sh there.'
    [ -f "$PKG_PLUGIN/$FILE_LIST_NAME" ] || fail "安装包不完整：缺 BepInEx/plugins/Godhome/${FILE_LIST_NAME}（文件清单）。${again}" "The package is incomplete (${FILE_LIST_NAME} missing). ${again_en}"
    # 清单只读一次：复制一份快照，核对、暂存、装完核对都用它；中途有人改了安装包里的清单也不影响（Codex 审查）。
    ensure_work_dir
    PKG_LIST="$WORK_DIR/pkg-files.sha256"
    cp -f "$PKG_PLUGIN/$FILE_LIST_NAME" "$PKG_LIST" || fail "读不了文件清单。${again}" "cannot read the file list"
    local list="$PKG_LIST"
    if [ "$FILELIST_SHA256" != '{''FILELIST_SHA256}' ] && [ "$(sha256_file "$list")" != "$FILELIST_SHA256" ]; then
        fail "文件清单和这个安装脚本对不上（清单被截短、改过，或者是别的版本的）。${again}" "The file list does not match this installer. ${again_en}"
    fi
    local names rel
    names="$(list_files "$list")"
    printf '%s\n' "$names" | grep -Fx 'Godhome.dll' >/dev/null || fail "文件清单里没有 Godhome.dll。${again}" "Godhome.dll is not in the file list. ${again_en}"
    # 路径只能是包里的相对路径：不能是绝对路径、不能有 . 或 ..、不能重复。
    while IFS= read -r rel; do
        [ -n "$rel" ] || continue
        case "/$rel/" in
            //*|*/./*|*/../*|*\\*) fail "文件清单里有不对的路径：${rel}。安装包坏了，请重新下载。" "bad path in the file list: ${rel}" ;;
        esac
    done <<< "$names"
    [ -z "$(printf '%s\n' "$names" | grep . | sort | uniq -d)" ] || fail "文件清单里有重复的路径。安装包坏了，请重新下载。" "duplicate paths in the file list"
    local lv dv
    lv="$(sed -nE '1s/^#[[:space:]]*Godhome[[:space:]]+([^[:space:]]+).*/\1/p' "$list" | tr -d '\r')"
    dv="$(dll_version "$PKG_PLUGIN/Godhome.dll")"
    if [ "$lv" != "$MOD_VERSION" ] || { [ -n "$dv" ] && [ "$dv" != "$MOD_VERSION" ]; }; then
        fail "这个文件夹里的版本对不上：安装脚本是 ${MOD_VERSION}，Godhome.dll 是 ${dv:-读不出}，文件清单是 ${lv:-没有}。多半是解压到了装过别的版本的文件夹、有文件没覆盖。${again}" \
             "Version mismatch in this folder (installer ${MOD_VERSION}, Godhome.dll ${dv:-?}, file list ${lv:-?}). ${again_en}"
    fi
    local bad count
    bad="$(check_file_list "$PKG_PLUGIN" "$list")"
    if [ -n "$bad" ]; then
        count="$(printf '%s\n' "$bad" | grep -c .)"
        fail "这个文件夹里有 ${count} 个文件和 ${MOD_VERSION} 的不一样：$(printf '%s\n' "$bad" | sed -n '1,8p' | awk 'NR > 1 { printf "、" } { printf "%s", $0 }')。${again}" \
             "${count} file(s) differ from ${MOD_VERSION}. ${again_en}"
    fi
}

# 是不是织忆圣所的 DLL：里面有插件 GUID、插件类名 GodhomePlugin，还有自己的模块名 Godhome.dll（编译时写进元数据，文件改名也还在）。
# 只依赖织忆圣所的扩展插件只引用程序集 Godhome（没有 .dll），不会被当成副本（Codex 审查）。
is_godhome_dll() {
    LC_ALL=C grep -a -F -- "$PLUGIN_GUID" "$1" >/dev/null 2>&1 \
        && LC_ALL=C grep -a -F -- 'GodhomePlugin' "$1" >/dev/null 2>&1 \
        && LC_ALL=C grep -a -F -- 'Godhome.dll' "$1" >/dev/null 2>&1
}

# 插件文件夹里所有织忆圣所的 DLL（改过名的也算，BepInEx 按 GUID 认、不看文件名），每行一个。
godhome_copies() {
    [ -d "$1" ] || return 0
    local f
    while IFS= read -r -d '' f; do
        if is_godhome_dll "$f"; then
            printf '%s\n' "$f"
        fi
    done < <(find "$1" -type f -iname '*.dll' -print0 2>/dev/null) | sort
    return 0
}

# 清单 $1 里 $2 这个相对路径记的 hash；没有就输出空。
list_hash_of() {
    # 不用 {64}：老版本 macOS 的 awk 不认这种写法（Opus 复核）。
    tr -d '\r' < "$1" | awk -v r="$2" '/^[0-9a-fA-F]+[ \t]/ && length($1) == 64 { h = $1; sub(/^[0-9a-fA-F]+[ \t]+\*?/, ""); if ($0 == r) { print tolower(h); exit } }'
}

# 旧文件夹里不是“已知的织忆圣所文件”的（每行一个）：既不在 $2（已知名字，每行一个）里、也不在它自己的旧清单里，
# 或者和旧清单比被改过（玩家自己放的、改的）。有这样的文件时旧文件夹整个留在备份里，不删（Codex 审查）。$3 是另外可以有的一个文件名。
unknown_files() {
    local dir="$1" known="$2" also="${3:-}" f rel own='' h
    [ -f "$dir/$FILE_LIST_NAME" ] && own="$dir/$FILE_LIST_NAME"
    while IFS= read -r -d '' f; do
        rel="${f#"$dir"/}"
        [ "$rel" = "$FILE_LIST_NAME" ] && continue
        [ -n "$also" ] && [ "$rel" = "$also" ] && continue
        if [ -n "$own" ] && h="$(list_hash_of "$own" "$rel")" && [ -n "$h" ]; then
            [ "$(sha256_file "$f")" = "$h" ] || printf '%s（改过 / modified）\n' "$rel"
            continue
        fi
        printf '%s\n' "$known" | grep -Fx -- "$rel" >/dev/null || printf '%s\n' "$rel"
    done < <(find "$dir" -type f -print0)
    return 0
}

# 游戏里现在装的织忆圣所：“版本|所在文件夹”（版本最高的那份；一样时标准位置优先）。没有就输出空。
installed_godhome() {
    local game="$1" f v best_v='' best_d=''
    while IFS= read -r f; do
        [ -n "$f" ] || continue
        v="$(dll_version "$f")"
        [ -n "$v" ] || v='0.0.0'
        if [ -z "$best_d" ] || ! ver_ge "$best_v" "$v" || { ver_ge "$v" "$best_v" && [ "$(dirname "$f")" = "$game/BepInEx/plugins/Godhome" ]; }; then
            best_v="$v"
            best_d="$(dirname "$f")"
        fi
    done <<< "$(godhome_copies "$game/BepInEx/plugins")"
    [ -n "$best_d" ] && printf '%s|%s' "$best_v" "$best_d"
    return 0
}

# 织忆圣所自己的文件（相对插件文件夹）：Godhome.dll 等、data/*.json、languages/*.json、music/*.mp3。
is_godhome_file() {
    printf '%s\n' "$1" | grep -E '^(Godhome\.(dll|pdb|xml|files\.sha256)|manifest\.json|icon\.png|README\.(md|txt)|CHANGELOG\.md|data/[^/]+\.json|languages/[^/]+\.json|music/[^/]+\.mp3)$' >/dev/null
}


# 挪到备份文件夹（游戏的 BepInEx/Godhome-backup/<时间>/...，BepInEx 不读那里，卸载也不删），保持原来的相对路径。
# 挪好了才输出新位置；失败返回 1（在 $(...) 里 set -e 不管用，自己判断，Codex 审查）。
move_aside() {
    local game="$1" path="$2" backup="$3"
    local rel="${path#"$game"/}"
    local dest="$backup/$rel"
    mkdir -p "$(dirname "$dest")" || return 1
    [ ! -e "$dest" ] || return 1
    mv "$path" "$dest" || return 1
    [ -e "$dest" ] || return 1
    printf '%s' "$dest"
}

# 把文件夹 $2 整个换到 $3：旧的先挪到 $4，新的挪进去，失败就换回旧的；换回也失败时说清楚旧的在哪。
# 原来有旧的时 SWITCH_HAD_OLD=1。
SWITCH_HAD_OLD=0
switch_folder() {
    local game="$1" new="$2" dst="$3" old="$4" what="$5"
    SWITCH_HAD_OLD=0
    # 全新安装时 BepInEx/plugins 可能还不存在（BepInExPack 里没有这个空文件夹）：先建好，不然挪不进去。
    mkdir -p "$(dirname "$dst")" || { rm -rf "$new"; fail "建不了 ${dst%/*}（权限？）。${what} 没有改。" "cannot create the parent folder"; }
    if [ -d "$dst" ]; then
        if [ -e "$old" ] || ! mv "$dst" "$old" 2>/dev/null; then
            rm -rf "$new"
            fail "旧的 ${dst#"$game"/} 挪不开（权限？）。${what} 没有改。" "Could not move the old ${dst#"$game"/}. ${what} was not changed."
        fi
        SWITCH_HAD_OLD=1
    fi
    # 目标这时候必须不在（Unix 的 mv 碰到已有的文件夹会把新的塞进去）。
    if [ ! -e "$dst" ] && mv "$new" "$dst" 2>/dev/null && [ -d "$dst" ]; then
        return 0
    fi
    if [ "$SWITCH_HAD_OLD" -eq 1 ]; then
        if [ ! -e "$dst" ] && mv "$old" "$dst" 2>/dev/null; then
            fail "新版本挪不进 ${dst#"$game"/}，已经换回原来的。" "Could not move the new version in; the old one was put back."
        fi
        fail "新版本挪不进 ${dst#"$game"/}，旧版本也挪不回去了：旧版本完整地放在 ${old}，请手动把它挪回 ${dst}。" \
             "Could not move the new version in, and could not put the old one back. The old version is complete at ${old}; move it back to ${dst} by hand."
    fi
    fail "新版本挪不进 ${dst#"$game"/}。" "Could not move the new version in."
}

# 同一份游戏同一时间只让一个安装在改（开了两个终端、两个版本的安装同时在跑）。锁是一个文件夹，里面记着进程号。
acquire_lock() {
    local game="$1" l pid
    mkdir -p "$game/BepInEx" || fail "没法在游戏文件夹里建 BepInEx 文件夹（权限？）。什么都没改。" "Cannot create the BepInEx folder. Nothing changed."
    l="$game/BepInEx/Godhome-install.lock.d"
    if ! mkdir "$l" 2>/dev/null; then
        pid="$(cat "$l/pid" 2>/dev/null || true)"
        if [ -n "$pid" ] && kill -0 "$pid" 2>/dev/null; then
            fail "另一个织忆圣所的安装（或卸载）正在改这份游戏（进程 ${pid}）：等它结束再试。什么都没改。" "Another installer (pid ${pid}) is working on this game. Nothing changed."
        fi
        # 进程号还没写进去（别的安装刚建好锁）：一分钟以内的当成正在用（Codex 审查）。
        if [ -z "$pid" ] && [ -z "$(find "$l" -maxdepth 0 -mmin +1 2>/dev/null || true)" ]; then
            fail "另一个织忆圣所的安装正在改这份游戏：等它结束再试。什么都没改。" "Another installer is working on this game. Nothing changed."
        fi
        # 上次的安装中途被关掉了，锁是剩下的：先改名挪开（两个进程同时接管时只有一个挪得成），再重新建。
        local stale="$l.stale.$$"
        if mv "$l" "$stale" 2>/dev/null; then rm -rf "$stale"; fi
        mkdir "$l" 2>/dev/null || fail "另一个织忆圣所的安装正在改这份游戏：等它结束再试。什么都没改。" "Another installer is working on this game. Nothing changed."
    fi
    LOCK_DIR="$l"
    printf '%s' "$$" > "$l/pid"
}

# Steam 的登记（appmanifest）里这份游戏的 buildid；不是 Steam 登记的那份返回 1。
steam_buildid() {
    local game="$1" steamapps acf dir b
    steamapps="$(dirname "$(dirname "$game")")"
    acf="$steamapps/appmanifest_${STEAM_APPID}.acf"
    [ -f "$acf" ] || return 1
    dir="$(sed -nE 's/.*"installdir"[[:space:]]+"([^"]+)".*/\1/p' "$acf" | sed -n '1p')"
    if [ -n "$dir" ] && [ "$dir" != "$(basename "$game")" ]; then
        return 1
    fi
    b="$(sed -nE 's/.*"buildid"[[:space:]]+"([0-9]+)".*/\1/p' "$acf" | sed -n '1p')"
    printf '%s' "$b"
    return 0
}

describe_game() {
    local game="$1" parts cur
    if steam_buildid "$game" >/dev/null; then parts='Steam 登记的 / registered in Steam'; else parts='没有 Steam 登记 / not registered in Steam'; fi
    if [ -f "$game/BepInEx/core/BepInEx.dll" ]; then parts="${parts}，有 BepInEx"; else parts="${parts}，没有 BepInEx"; fi
    cur="$(installed_godhome "$game")"
    if [ -n "$cur" ]; then parts="${parts}，织忆圣所 ${cur%%|*}"; else parts="${parts}，没装织忆圣所"; fi
    printf '%s' "$parts"
}

# 模组管理器（r2modman、Gale）的配置里也装着织忆圣所：从模组管理器启动游戏时用的是那一份。每行一个 Godhome.dll。
find_manager_copies() {
    [ -n "${HOME:-}" ] || return 0
    local root
    for root in "$HOME/.config/r2modmanPlus-local" "$HOME/Library/Application Support/r2modmanPlus-local" \
        "$HOME/.local/share/com.kesomannen.gale" "$HOME/Library/Application Support/com.kesomannen.gale"; do
        [ -d "$root" ] || continue
        find "$root" -maxdepth 9 -type f -name 'Godhome.dll' 2>/dev/null | grep -i 'silksong' || true
    done
}

# ───────────────────────────── 找游戏 ─────────────────────────────

is_game_dir() {
    local d="$1"
    [ -n "$d" ] && [ -d "$d" ] || return 1
    if [ "$OS_TYPE" = "macos" ]; then
        [ -d "$d/$APP_NAME" ]
    else
        # 有 Hollow Knight Silksong.exe 的是 Windows 版（Proton 跑的）：装 Linux 的 BepInEx 没用，不算（Codex 审查）。
        [ -f "$d/$APP_NAME.exe" ] && return 1
        [ -f "$d/$APP_NAME" ] || [ -f "$d/$APP_NAME.x86_64" ] || [ -d "$d/${APP_NAME}_Data" ]
    fi
}

# Linux 上这个文件夹是不是 Windows 版的游戏（Proton）。
is_windows_build() {
    [ "$OS_TYPE" = "linux" ] && [ -f "$1/$APP_NAME.exe" ]
}

proton_fail() {
    fail "${1} 是 Windows 版的游戏（用 Proton 运行）：这个 Linux 安装脚本装的 BepInEx 对它不起作用。请把压缩包里 BepInEx/plugins 下的文件按 Windows 的方式装（先装 Windows 版 BepInExPack_Silksong），Steam 启动选项填 WINEDLLOVERRIDES=\"winhttp=n,b\" %command%。什么都没改。" \
         "${1} is the Windows build (run through Proton); the Linux BepInEx does not work with it. Install the Windows BepInExPack and the mod by hand and set the launch option WINEDLLOVERRIDES=\"winhttp=n,b\" %command%. Nothing changed."
}

normalize_game_dir() {
    local p
    p="$(trim_path "$1")"
    if [ "$OS_TYPE" = "macos" ]; then
        if [ -d "$p" ] && [ "$(basename "$p")" = "$APP_NAME" ]; then
            p="$(dirname "$p")"
        fi
    else
        if [ -f "$p" ] && [ "$(basename "$p")" = "$APP_NAME" ]; then
            p="$(dirname "$p")"
        fi
    fi
    if is_game_dir "$p"; then
        abs_dir "$p"
        return 0
    fi
    return 1
}

get_steam_libraries() {
    local roots=()
    if [ -n "${HOME:-}" ]; then
        if [ "$OS_TYPE" = "macos" ]; then
            roots+=("$HOME/Library/Application Support/Steam")
        else
            roots+=(
                "$HOME/.local/share/Steam"
                "$HOME/.steam/steam"
                "$HOME/.steam/root"
                "$HOME/.var/app/com.valvesoftware.Steam/.local/share/Steam"
                "$HOME/snap/steam/common/.local/share/Steam"
            )
        fi
    fi
    local seen='|'
    local r sub vdf vdf_libs lib r_abs lib_abs
    if [ "${#roots[@]}" -eq 0 ]; then
        return 0
    fi
    for r in "${roots[@]}"; do
        [ -d "$r" ] || continue
        r_abs="$(abs_dir "$r" || printf '%s' "$r")"
        for sub in steamapps SteamApps; do
            if [ -d "$r_abs/$sub" ]; then
                if [[ "$seen" != *"|$r_abs|"* ]]; then
                    seen="${seen}${r_abs}|"
                    printf '%s\n' "$r_abs"
                fi
                vdf="$r_abs/$sub/libraryfolders.vdf"
                if [ -f "$vdf" ]; then
                    vdf_libs="$(sed -nE 's/.*"(path|[0-9]+)"[[:space:]]+"(\/[^"]+)".*/\2/p' "$vdf" | sed 's/\\\\/\\/g' || true)"
                    if [ -n "$vdf_libs" ]; then
                        while IFS= read -r lib; do
                            [ -n "$lib" ] || continue
                            [ -d "$lib" ] || continue
                            lib_abs="$(abs_dir "$lib" || printf '%s' "$lib")"
                            if { [ -d "$lib_abs/steamapps" ] || [ -d "$lib_abs/SteamApps" ]; } && [[ "$seen" != *"|$lib_abs|"* ]]; then
                                seen="${seen}${lib_abs}|"
                                printf '%s\n' "$lib_abs"
                            fi
                        done <<< "$vdf_libs"
                    fi
                fi
                break
            fi
        done
    done
}

find_game() {
    local g=''
    if [ -n "$GAME_DIR_ARG" ]; then
        if g="$(normalize_game_dir "$GAME_DIR_ARG")"; then
            printf '%s' "$g"
            return 0
        fi
        is_windows_build "$(trim_path "$GAME_DIR_ARG")" && proton_fail "$GAME_DIR_ARG"
        fail "--game-dir 指的文件夹里没有 ${APP_NAME}：$GAME_DIR_ARG" "--game-dir does not contain ${APP_NAME}"
    fi
    # 压缩包解压在某个游戏文件夹里面（游戏根目录，或者误解压进了 BepInEx/plugins）：就是这份游戏。
    local d="$SCRIPT_DIR"
    while [ -n "$d" ]; do
        # 安装包在一份 Windows 版（Proton）游戏文件夹里：说清楚，不要转去装别的游戏（Codex 审查）。
        if is_windows_build "$d"; then proton_fail "$d"; fi
        if g="$(normalize_game_dir "$d")"; then
            say "安装包就在这份游戏的文件夹里，装到这里 / the package sits inside this game folder: $g" >&2
            printf '%s' "$g"
            return 0
        fi
        [ "$d" = "/" ] && break
        d="$(dirname "$d")"
    done
    # 所有找得到的游戏（去重；Steam 登记的排前面）。
    local libs lib sub cand acf idir
    local cands=() seen='|'
    local raw=()
    libs="$(get_steam_libraries || true)"
    if [ -n "$libs" ]; then
        while IFS= read -r lib; do
            [ -n "$lib" ] || continue
            for sub in steamapps SteamApps; do
                acf="$lib/$sub/appmanifest_${STEAM_APPID}.acf"
                if [ -f "$acf" ]; then
                    idir="$(sed -nE 's/.*"installdir"[[:space:]]+"([^"]+)".*/\1/p' "$acf" | sed -n '1p')"
                    if [ -n "$idir" ]; then raw+=("$lib/$sub/common/$idir"); fi
                fi
                raw+=("$lib/$sub/common/$STEAM_FOLDER")
            done
        done <<< "$libs"
    fi
    if [ "$OS_TYPE" = "macos" ]; then
        raw+=("/Applications/$STEAM_FOLDER" "${HOME:-}/Applications/$STEAM_FOLDER")
    else
        raw+=("${HOME:-}/Games/$STEAM_FOLDER" "${HOME:-}/GOG Games/$STEAM_FOLDER" "${HOME:-}/GOG Games/$STEAM_FOLDER/game")
    fi
    local reg_list='' unreg_list=''
    for cand in "${raw[@]}"; do
        [ -n "$cand" ] || continue
        g="$(normalize_game_dir "$cand")" || continue
        [[ "$seen" == *"|$g|"* ]] && continue
        seen="${seen}${g}|"
        if steam_buildid "$g" >/dev/null; then reg_list="${reg_list}${g}"$'\n'; else unreg_list="${unreg_list}${g}"$'\n'; fi
    done
    while IFS= read -r cand; do
        if [ -n "$cand" ]; then cands+=("$cand"); fi
    done <<< "${reg_list}${unreg_list}"
    local reg_count=0
    [ -n "$reg_list" ] && reg_count="$(printf '%s' "$reg_list" | grep -c .)"
    if [ "${#cands[@]}" -eq 1 ]; then
        printf '%s' "${cands[0]}"
        return 0
    fi
    if [ "${#cands[@]}" -gt 1 ]; then
        say "找到了不止一份游戏 / found more than one game folder:" >&2
        local i=1
        for cand in "${cands[@]}"; do
            printf '  %s. %s（%s）\n' "$i" "$cand" "$(describe_game "$cand")" >&2
            i=$((i + 1))
        done
        if [ "$YES" -eq 1 ]; then
            if [ "$reg_count" -eq 1 ]; then
                warn "装到 Steam 登记的那份：${cands[0]}（要装别的用 --game-dir 指定）" >&2
                printf '%s' "${cands[0]}"
                return 0
            fi
            fail "找到了不止一份游戏，不知道装哪一份。用 --game-dir 指定。什么都没改。" "More than one game folder found; pass --game-dir. Nothing changed."
        fi
        say "Steam 启动的是“Steam 登记的”那份（Steam 里右键游戏 → 管理 → 浏览本地文件可以确认）。" \
            "Steam launches the one \"registered in Steam\" (check with Steam: right click → Manage → Browse local files)." >&2
        local a='' n=0 t
        for t in 1 2 3; do
            if ! read -r -p "装到哪一份？输入编号（直接回车 = 1；输入 0 自己粘贴路径）/ which one? number (Enter = 1, 0 = paste a path): " a; then
                printf '\n' >&2
                break
            fi
            a="$(printf '%s' "$a" | tr -d '[:space:]')"
            if [ -z "$a" ]; then printf '%s' "${cands[0]}"; return 0; fi
            if [ "$a" = "0" ]; then break; fi
            case "$a" in
                *[!0-9]*) ;;
                *)
                    n=$((10#$a))
                    if [ "$n" -ge 1 ] && [ "$n" -le "${#cands[@]}" ]; then
                        printf '%s' "${cands[$((n - 1))]}"
                        return 0
                    fi
                    ;;
            esac
            warn "没有这个编号 / no such number" >&2
        done
        [ "$a" = "0" ] || fail "没选游戏文件夹，什么都没改。" "No game folder chosen, nothing changed."
    else
        # Steam 库里只有 Windows 版（Proton）：说清楚，不让玩家以为是没找到。
        for cand in "${raw[@]}"; do
            [ -n "$cand" ] || continue
            if is_windows_build "$cand"; then proton_fail "$cand"; fi
        done
        if [ "$YES" -eq 1 ]; then
            fail "没找到游戏文件夹，请用 --game-dir 指定" "game folder not found; pass --game-dir"
        fi
        say "没自动找到游戏。" "Could not find the game." >&2
    fi
    say "请把游戏文件夹拖进终端或粘贴路径（Steam 里右键游戏 → 管理 → 浏览本地文件）：" \
        "Drag the game folder here or paste its path (Steam: right click → Manage → Browse local files):" >&2
    local i input
    for i in 1 2 3; do
        # 不加 -r：终端拖入路径时空格会转义成 \ ，让 bash 自动还原转义。
        if ! read -p "游戏文件夹 / game folder: " input; then
            printf '\n' >&2
            break
        fi
        if g="$(normalize_game_dir "$input")"; then
            printf '%s' "$g"
            return 0
        fi
        warn "这里没有 ${APP_NAME}，再试一次 / ${APP_NAME} not found there" >&2
    done
    fail "没有可用的游戏文件夹，什么都没改。" "No game folder, nothing changed."
}

# ───────────────────────────── 下载和解包 ─────────────────────────────

ensure_work_dir() {
    if [ -z "$WORK_DIR" ]; then
        WORK_DIR="$(mktemp -d "${TMPDIR:-/tmp}/godhome-install.XXXXXX")"
    fi
}

verify_package_sha256() {
    local name="$1" ver="$2" zip="$3" expected="$4"
    [ -n "$expected" ] || return 0
    local actual
    actual="$(sha256_file "$zip")"
    if [ "$actual" != "$expected" ]; then
        fail "${name} ${ver} 校验失败（SHA-256 不匹配）：期望 ${expected}，实际 ${actual}。文件可能损坏或被篡改。" \
             "SHA-256 mismatch for ${name} ${ver}: expected ${expected}, got ${actual}"
    fi
}

get_package_zip() {
    local ns="$1" name="$2" ver="$3" expected_sha="$4"
    local file="${ns}-${name}-${ver}.zip"
    # 先看玩家自己下好的：--package-dir，或者放在安装脚本旁边（含 deps 子文件夹）。
    local local_dir local_zip
    for local_dir in "$PACKAGE_DIR" "$SCRIPT_DIR" "$SCRIPT_DIR/deps"; do
        [ -n "$local_dir" ] || continue
        local_zip="${local_dir%/}/${file}"
        if [ -f "$local_zip" ]; then
            verify_package_sha256 "$name" "$ver" "$local_zip" "$expected_sha"
            ok "用本地的 / using local ${file} (SHA-256 OK)" >&2
            printf '%s' "$local_zip"
            return 0
        fi
    done
    local url="https://thunderstore.io/package/download/${ns}/${name}/${ver}/"
    if [ "$NO_DOWNLOAD" -eq 1 ]; then
        fail "缺 ${file}（加了 --no-download，不联网）。去 ${url} 下载，放进 --package-dir 指的文件夹或 install.sh 旁边。" \
             "missing ${file} (--no-download)"
    fi
    ensure_work_dir
    local out="${WORK_DIR}/${file}"
    local part="${out}.part"
    printf '  下载 / downloading %s\n' "$url" >&2
    local attempt actual
    for attempt in 1 2 3; do
        rm -f "$part"
        if curl -fsSL --connect-timeout 30 --max-time 600 -o "$part" "$url"; then
            if [ -n "$expected_sha" ]; then
                actual="$(sha256_file "$part")"
                if [ "$actual" != "$expected_sha" ]; then
                    rm -f "$part"
                    warn "第 ${attempt} 次下载校验失败（SHA-256 不匹配）/ download attempt ${attempt} SHA-256 mismatch" >&2
                    sleep $((2 * attempt))
                    continue
                fi
            fi
            mv -f "$part" "$out" || fail "下载好的文件改不了名（${out}）。" "cannot rename the downloaded file"
            printf '%s' "$out"
            return 0
        fi
        rm -f "$part"
        warn "第 ${attempt} 次下载失败 / download attempt ${attempt} failed" >&2
        sleep $((2 * attempt))
    done
    fail "下载失败：${url}。可以用浏览器下载这个文件，放在 install.sh 旁边再运行。" "download failed; download it in a browser and put it next to install.sh"
}

expand_package() {
    local name="$1" ver="$2" zip="$3"
    ensure_work_dir
    local dir
    dir="$(mktemp -d "${WORK_DIR}/${name}.XXXXXX")" || fail "建不了临时文件夹（磁盘满了？）。" "cannot create a temp folder"
    # 解压前先查符号链接与路径穿越（Zip-Slip）。
    local detail_listing entries entry
    detail_listing="$(unzip -Z -l "$zip")" \
        || fail "无法读取压缩包：${zip}" "failed to inspect zip: ${zip}"
    if printf '%s\n' "$detail_listing" | grep '^l' >/dev/null; then
        fail "压缩包里包含符号链接，拒绝解压：${zip}" "zip contains symlink entries, refusing to extract"
    fi
    entries="$(unzip -Z1 "$zip")" \
        || fail "无法列出压缩包内容：${zip}" "failed to list zip entries: ${zip}"
    while IFS= read -r entry; do
        [ -n "$entry" ] || continue
        case "$entry" in
            /*|*\\*|..|../*|*/..|*/../*)
                fail "压缩包里有不安全的路径：${entry}" "unsafe path in zip: ${entry}"
                ;;
        esac
    done <<< "$entries"

    unzip -qo "$zip" -d "$dir" || fail "解压失败：${zip}（磁盘满了？）" "failed to extract ${zip}"
    local symlinks
    symlinks="$(find "$dir" -type l 2>/dev/null || true)"
    if [ -n "$symlinks" ]; then
        fail "解压后发现符号链接，拒绝继续：${zip}" "symlink found after extracting zip"
    fi

    local mf="$dir/manifest.json"
    if [ ! -f "$mf" ]; then
        fail "${zip} 里没有 manifest.json，不像 Thunderstore 的包" "no manifest.json in the package"
    fi
    local got_name got_ver
    got_name="$(json_field "$mf" 'name')"
    got_ver="$(json_field "$mf" 'version_number')"
    if [ "$got_name" != "$name" ] || [ "$got_ver" != "$ver" ]; then
        fail "下载到的包不对：要 ${name} ${ver}，拿到 ${got_name} ${got_ver}" "unexpected package"
    fi
    printf '%s' "$dir"
}

# 把 $1 里的文件复制到 $2（保持子目录）。
# $3 = 1 时不覆盖已有文件，把跳过的相对路径写到 stdout。
# $4 = 以 | 分隔要跳过的顶层相对路径（如 |winhttp.dll|libdoorstop.so|）。
copy_tree() {
    local src="$1" dst="$2" no_overwrite="${3:-0}" skip_names="${4:-}"
    local base
    base="$(abs_dir "$src")"
    local f rel target
    while IFS= read -r -d '' f; do
        rel="${f#"$base"/}"
        if [ -n "$skip_names" ] && [[ "$skip_names" == *"|$rel|"* ]]; then
            continue
        fi
        target="$dst/$rel"
        if [ "$no_overwrite" -eq 1 ] && [ -e "$target" ]; then
            printf '%s\n' "$rel"
            continue
        fi
        # 在 $(...) 里调用时 set -e 不管用：失败要自己返回（Codex 审查）。
        mkdir -p "$(dirname "$target")" || return 1
        cp -f "$f" "$target" || return 1
    done < <(find "$base" -type f -print0)
    return 0
}

# ───────────────────────────── 已经装了什么 ─────────────────────────────

find_installed() {
    local plugins="$1" dll="$2"
    [ -d "$plugins" ] || return 0
    find "$plugins" -type f -name "$dll" 2>/dev/null | sort
}

# 前置 DLL 的版本：同一个文件夹里有这个包自己的 manifest.json（名字对得上）就信它；不然看 DLL 里记的版本。
get_installed_version() {
    local dll_path="$1" pkg_name="${2:-}"
    local mf
    mf="$(dirname "$dll_path")/manifest.json"
    if [ -f "$mf" ] && { [ -z "$pkg_name" ] || [ "$(json_field "$mf" 'name')" = "$pkg_name" ]; }; then
        json_field "$mf" 'version_number'
        return 0
    fi
    dll_version "$dll_path"
}

check_doorstop_config() {
    local game="$1"
    local cfg="$game/doorstop_config.ini"
    if [ ! -f "$cfg" ]; then
        warn "缺少 doorstop_config.ini，BepInEx 可能无法随游戏启动 / doorstop_config.ini is missing; BepInEx may not load"
        return 0
    fi
    if grep -qiE '^[[:space:]]*enabled[[:space:]]*=[[:space:]]*false([[:space:]]|$|#)' "$cfg"; then
        warn "doorstop_config.ini 中 enabled = false，BepInEx 已被禁用；请改成 enabled = true / doorstop_config.ini has enabled=false"
    fi
    if ! grep -qi 'BepInEx\.Preloader\.dll' "$cfg"; then
        warn "doorstop_config.ini 的 target_assembly 未指向 BepInEx.Preloader.dll，请检查是否有其他加载器冲突 / doorstop_config.ini target_assembly does not point to BepInEx.Preloader.dll"
    fi
}

# 游戏里有 MelonLoader 时提醒：Windows 上实测（MelonLoader 0.7.4）它在的时候游戏只启动 MelonLoader，BepInEx 和织忆圣所都不加载。
# 这里只提醒，不动它的文件（macOS / Linux 上没实测过）。
check_melonloader() {
    local game="$1"
    if [ -d "$game/MelonLoader" ]; then
        warn "游戏文件夹里有 MelonLoader。Windows 上实测它在的时候游戏不启动 BepInEx，织忆圣所也不会出现；如果标题菜单里没有「织忆圣所」，先停用 MelonLoader（去掉它的启动项或启动文件）。"
        warn "MelonLoader found in the game folder. On Windows the game does not start BepInEx while it is there; if the mode is missing from the menu, disable MelonLoader first."
    fi
}

# ───────────────────────────── 安装 / 卸载 ─────────────────────────────

# BepInEx 5 已经装好了吗（装的是 6 直接停，什么都没改）。
bepinex_ok() {
    local game="$1"
    if [ -f "$game/BepInEx/core/BepInEx.Core.dll" ]; then
        fail "检测到 BepInEx 6（BepInEx/core/BepInEx.Core.dll），这个模组需要纯净的 BepInEx 5。请先清理 BepInEx 6 文件后再运行安装。" \
             "BepInEx 6 detected (BepInEx/core/BepInEx.Core.dll); this mod requires clean BepInEx 5."
    fi
    [ -f "$game/BepInEx/core/BepInEx.dll" ] && [ -f "$game/$LOADER_NAME" ] && [ -f "$game/run_bepinex.sh" ]
}

install_bepinex() {
    local game="$1"
    step 'BepInEx 5'
    local core="$game/BepInEx/core/BepInEx.dll"
    local core6="$game/BepInEx/core/BepInEx.Core.dll"
    local loader="$game/$LOADER_NAME"
    local runner="$game/run_bepinex.sh"

    # 无条件拦截 BepInEx 6（包括同时残留 BepInEx.dll 的混合损坏目录）。
    if [ -f "$core6" ]; then
        fail "检测到 BepInEx 6（BepInEx/core/BepInEx.Core.dll），这个模组需要纯净的 BepInEx 5。请先清理 BepInEx 6 文件后再运行安装。" \
             "BepInEx 6 detected (BepInEx/core/BepInEx.Core.dll); this mod requires clean BepInEx 5."
    fi
    if [ -f "$core" ] && [ -f "$loader" ] && [ -f "$runner" ]; then
        chmod +x "$runner" 2>/dev/null || true
        ok "已经装了 / already installed (BepInEx 5 + ${LOADER_NAME})"
        check_doorstop_config "$game"
        return 0
    fi

    local zip="${2:-}" dir src
    [ -n "$zip" ] || zip="$(get_package_zip "$BEPINEX_NS" "$BEPINEX_NAME" "$BEPINEX_VER" "$BEPINEX_SHA256")"
    dir="$(expand_package "$BEPINEX_NAME" "$BEPINEX_VER" "$zip")"
    src="$(find "$dir" -type f -name 'run_bepinex.sh' | sed -n '1p')"
    if [ -n "$src" ]; then
        src="$(dirname "$src")"
    fi
    if [ -z "$src" ] || [ ! -d "$src/BepInEx" ] || [ ! -f "$src/$LOADER_NAME" ]; then
        fail "BepInExPack 的结构和预想的不一样，没装。" "unexpected BepInExPack layout, nothing installed"
    fi

    # 只装当前系统所需文件；跳过其他平台的启动器。不覆盖已有文件。
    local skipped_list skipped
    skipped_list="$(copy_tree "$src" "$game" 1 "$BEPINEX_SKIP")" \
        || fail "BepInEx 复制到游戏文件夹时出错（权限？磁盘满了？）。没装上，织忆圣所也没有改；解决后再运行。" "copying BepInEx into the game folder failed"
    if [ -n "$skipped_list" ]; then
        while IFS= read -r skipped; do
            [ -n "$skipped" ] || continue
            warn "已经有了，没覆盖 / kept existing: ${skipped}"
        done <<< "$skipped_list"
    fi

    [ -f "$core" ] && [ -f "$loader" ] && [ -f "$runner" ] \
        || fail "BepInEx 没装上（缺少 BepInEx/core/BepInEx.dll、${LOADER_NAME} 或 run_bepinex.sh）。" "BepInEx install failed"

    chmod +x "$runner"
    clear_quarantine "$loader"
    clear_quarantine "$runner"
    clear_quarantine "$game/BepInEx"
    check_doorstop_config "$game"
    ok "装好了 / installed ${BEPINEX_NAME} ${BEPINEX_VER}（第一次启动游戏会慢一点 / the first launch takes longer）"
}

REPLACING_GODHOME=1
# 前置插件已经有 ≥ 要的版本了吗（哪一份都行，BepInEx 加载版本最高的）。有就输出“相对路径|版本”。
plugin_ok() {
    local game="$1" spec="$2"
    local ns name ver dll sha256
    IFS='|' read -r ns name ver dll sha256 <<< "$spec"
    local f v
    while IFS= read -r f; do
        [ -n "$f" ] || continue
        # plugins/Godhome 要整个换掉时（不是直接解压在游戏里），里面的不算（Codex 审查）。
        if [ "$REPLACING_GODHOME" -eq 1 ]; then
            case "$f" in "$game/BepInEx/plugins/Godhome/"*) continue ;; esac
        fi
        v="$(get_installed_version "$f" "$name")"
        if [ -n "$v" ] && ver_ge "$v" "$ver"; then
            printf '%s|%s' "${f#"$game"/}" "$v"
            return 0
        fi
    done <<< "$(find_installed "$game/BepInEx/plugins" "$dll")"
    return 1
}

# 装前置：zip 为空表示已经有了。先在暂存区装好、核对，再整个换进去（失败换回旧的）。
# 别处的旧副本留着不动（BepInEx 同一个插件只加载版本最高的，就是新装的这份）。
install_plugin() {
    local game="$1" spec="$2" zip="${3:-}" backup="${4:-}"
    local ns name ver dll sha256
    IFS='|' read -r ns name ver dll sha256 <<< "$spec"
    step "${name} ${ver}"
    local plugins="$game/BepInEx/plugins"
    local mine="$plugins/${ns}-${name}"
    if [ -z "$zip" ]; then
        local st
        st="$(plugin_ok "$game" "$spec" || true)"
        ok "已经装了 / already installed: ${st%%|*} (${st##*|})"
        return 0
    fi
    local dir
    dir="$(expand_package "$name" "$ver" "$zip")" || exit 1
    local new="$backup/new-${ns}-${name}" old="$backup/old-${ns}-${name}"
    mkdir -p "$new" || fail "建不了暂存文件夹 ${new}（权限？磁盘满了？）。${name} 没有改。" "cannot create the staging folder"

    local copied=0 patchers=''
    if [ -d "$dir/BepInEx/plugins" ]; then
        copy_tree "$dir/BepInEx/plugins" "$new" 0 '' >/dev/null || fail "${name} 复制到暂存区失败（磁盘满了？）。${name} 没有改。" "copy to staging failed"
        copied=1
    fi
    if [ -d "$dir/BepInEx/patchers" ]; then
        patchers="$dir/BepInEx/patchers"
        copied=1
    fi
    if [ -d "$dir/plugins" ]; then
        copy_tree "$dir/plugins" "$new" 0 '' >/dev/null || fail "${name} 复制到暂存区失败（磁盘满了？）。${name} 没有改。" "copy to staging failed"
        copied=1
    fi
    if [ -d "$dir/patchers" ]; then
        patchers="$dir/patchers"
        copied=1
    fi
    # 根目录的 *.dll 与当前平台原生库（*.dylib / *.so）都要复制。
    local root_f
    for root_f in "$dir"/*.dll "$dir"/*."$NATIVE_EXT"; do
        if [ -f "$root_f" ]; then
            cp -f "$root_f" "$new/" || fail "${name} 复制到暂存区失败。${name} 没有改。" "copy to staging failed"
            copied=1
        fi
    done
    [ "$copied" -eq 1 ] || fail "${name} 的包里没找到插件文件。" "no plugin files in the package"
    cp -f "$dir/manifest.json" "$new/manifest.json" || fail "${name} 复制到暂存区失败。${name} 没有改。" "copy to staging failed"
    [ -n "$(find_installed "$new" "$dll")" ] || fail "${name} 没装上（找不到 ${dll}）。" "install failed (${dll} missing)"

    switch_folder "$game" "$new" "$mine" "$old" "$name"
    if [ -n "$patchers" ]; then
        copy_tree "$patchers" "$game/BepInEx/patchers/${ns}-${name}" 0 '' >/dev/null || warn "${name} 的预加载补丁没复制全 / patchers not fully copied"
    fi
    if [ "$SWITCH_HAD_OLD" -eq 1 ]; then
        # 旧文件夹里有新包没有的文件（别的东西放在这里）：整个留在备份里，不删（Codex 审查）。
        local known unknown
        known="$(cd "$mine" && find . -type f | sed 's|^\./||')"
        unknown="$(unknown_files "$old" "$known")"
        if [ -n "$unknown" ]; then
            warn "旧的 ${mine#"$game"/} 里有新版本没有的文件（$(printf '%s\n' "$unknown" | sed -n '1,5p' | awk 'NR > 1 { printf "、" } { printf "%s", $0 }')），整个旧文件夹留在备份里：${old#"$game"/}"
        elif ! rm -rf "$old" 2>/dev/null; then
            warn "旧版本留在备份里（不影响游戏）/ the old version stays in the backup folder: ${old#"$game"/}"
        fi
    fi
    clear_quarantine "$mine"
    ok "装好了 / installed: BepInEx/plugins/${ns}-${name}"
    local f v
    while IFS= read -r f; do
        [ -n "$f" ] || continue
        [ "$(dirname "$f")" = "$mine" ] && continue
        v="$(get_installed_version "$f" "$name")"
        warn "别处还有一份旧的 / an older copy elsewhere: ${f#"$game"/}（${v:-版本不明 / unknown version}；没动，BepInEx 会用新装的这份 / left alone, BepInEx loads the newer one）"
    done <<< "$(find_installed "$plugins" "$dll")"
    return 0
}

# 把包里的织忆圣所整个换进游戏：复制到暂存区并核对 → 旧的整个挪开 → 新的挪进去；中途失败就换回旧的。
install_godhome() {
    local game="$1" backup="$2"
    step "织忆圣所 / The Loom of Recollection ${MOD_VERSION}"
    local plugins="$game/BepInEx/plugins"
    local dst="$plugins/Godhome"
    local list="$PKG_LIST"
    mkdir -p "$plugins" || fail "建不了 BepInEx/plugins（权限？）。" "cannot create BepInEx/plugins"

    local src_abs dst_abs=''
    src_abs="$(abs_dir "$PKG_PLUGIN")"
    [ -d "$dst" ] && dst_abs="$(abs_dir "$dst")"
    if [ -n "$dst_abs" ] && [ "$src_abs" = "$dst_abs" ]; then
        # 压缩包直接解压在游戏文件夹里：文件已经按清单核对过（verify_package）。清单外多出来的：是织忆圣所的旧文件就挪到备份，
        # 不认识的（别的东西放在这里）留着并提醒。
        local x
        while IFS= read -r x <&3; do
            [ -n "$x" ] || continue
            # 文件夹里另一份织忆圣所 DLL（改了名的）：后面 move_other_copies 处理。
            case "$x" in *.dll|*.DLL) if is_godhome_dll "$dst/$x"; then continue; fi ;; esac
            if is_godhome_file "$x"; then
                if move_aside "$game" "$dst/$x" "$backup" >/dev/null; then
                    warn "旧版本留下的文件挪到了备份 / leftover from an older version moved to the backup: ${x}"
                else
                    warn "旧版本留下的文件挪不动，请自己删掉 / could not move a leftover file, please remove it: ${x}"
                fi
            else
                warn "BepInEx/plugins/Godhome 里有不是织忆圣所的文件，留着没动 / a file that is not part of the mod was left alone: ${x}"
            fi
        done 3<<< "$(extra_files "$dst" "$list")"
        clear_quarantine "$dst"
        ok "已经在游戏文件夹里了，文件和 ${MOD_VERSION} 的清单一致 / already in place and matches the ${MOD_VERSION} file list"
        return 0
    fi

    local new="$backup/new-Godhome" old="$backup/old-Godhome" rel bad
    mkdir -p "$new" || fail "建不了暂存文件夹 ${new}（权限？磁盘满了？）。什么都没改。" "cannot create the staging folder"
    # 只复制清单里的文件（和清单本身）。路径都在 verify_package 里查过。
    while IFS= read -r rel; do
        [ -n "$rel" ] || continue
        mkdir -p "$(dirname "$new/$rel")" && cp -f "$PKG_PLUGIN/$rel" "$new/$rel" \
            || { rm -rf "$new"; fail "复制到暂存区失败（磁盘满了？）：${rel}。没动游戏里的旧版本。" "copy to staging failed"; }
    done <<< "$(list_files "$list")"
    cp -f "$list" "$new/$FILE_LIST_NAME" || { rm -rf "$new"; fail "复制到暂存区失败。没动游戏里的旧版本。" "copy to staging failed"; }
    bad="$(check_file_list "$new" "$list")"
    if [ -n "$bad" ]; then
        rm -rf "$new"
        fail "复制到暂存区以后文件不对（$(printf '%s\n' "$bad" | awk 'NR > 1 { printf "、" } { printf "%s", $0 }')），没动游戏里的旧版本。磁盘满了？" "copy verification failed; the old version was not touched"
    fi
    switch_folder "$game" "$new" "$dst" "$old" '织忆圣所'
    if [ "$SWITCH_HAD_OLD" -eq 1 ]; then
        # 旧文件夹里有不认识的文件（玩家自己放的、改过的）：整个旧文件夹留在备份里，不删（Codex 审查）。
        local foreign
        foreign="$(unknown_files "$old" "$(list_files "$list")")"
        if [ -n "$foreign" ]; then
            warn "旧的 BepInEx/plugins/Godhome 里有不是这一版织忆圣所的文件（$(printf '%s\n' "$foreign" | sed -n '1,5p' | awk 'NR > 1 { printf "、" } { printf "%s", $0 }')），整个旧文件夹留在备份里：${old#"$game"/}"
        elif ! rm -rf "$old" 2>/dev/null; then
            warn "旧版本没删掉，留在备份里（BepInEx 不读那里，不影响游戏）/ the old version stays in the backup folder: ${old#"$game"/}"
        fi
    fi
    clear_quarantine "$dst"
    ok "装好了 / installed: BepInEx/plugins/Godhome"
}

# 游戏里别处的织忆圣所副本：问了以后挪到备份（不删除）。只有织忆圣所文件的文件夹整个挪，混着别的东西的只挪那个 DLL。
move_other_copies() {
    local game="$1" backup="$2"
    local plugins="$game/BepInEx/plugins"
    local dst_abs plugins_abs f odir odir_abs target v to known
    dst_abs="$(abs_dir "$plugins/Godhome" || true)"
    plugins_abs="$(abs_dir "$plugins")"
    known="$(list_files "$PKG_LIST")"$'\n'"manifest.json"$'\n'"icon.png"$'\n'"README.md"$'\n'"README.txt"$'\n'"CHANGELOG.md"
    # 副本清单从 3 号描述符读：标准输入留给 ask 读玩家的回答（不然 ask 会把下一条路径当成回答，Codex 审查）。
    while IFS= read -r f <&3; do
        [ -n "$f" ] || continue
        [ -f "$f" ] || continue
        odir="$(dirname "$f")"
        odir_abs="$(abs_dir "$odir")"
        # 只豁免标准位置的 Godhome.dll 这一个文件：同一个文件夹里改了名的另一份也要处理（Codex 审查）。
        if [ "$odir_abs" = "$dst_abs" ] && [ "$(basename "$f")" = 'Godhome.dll' ]; then continue; fi
        v="$(dll_version "$f")"
        # 整个文件夹挪：里面只有这一份织忆圣所自己的文件（新清单里的名字、它自己的清单、说明文件、它的 DLL）。
        if [ "$odir_abs" != "$plugins_abs" ] && [ "$odir_abs" != "$dst_abs" ] && [ -z "$(unknown_files "$odir" "$known" "$(basename "$f")")" ]; then
            target="$odir"
        else
            target="$f"
        fi
        warn "游戏里别处还有一份织忆圣所 ${v:-（版本读不出）} / another copy: ${target#"$game"/}"
        if [ "$target" = "$f" ]; then
            warn "  它和别的文件放在一起，只挪 $(basename "$f") 这一个文件 / it shares the folder with other files: only $(basename "$f") will be moved"
        fi
        if ask "  挪到备份文件夹（不删除；两份同时在，游戏可能加载旧的）？/ move it to the backup folder (not deleted)?"; then
            if to="$(move_aside "$game" "$target" "$backup")"; then
                ok "挪到了 / moved to ${to#"$game"/}"
            else
                warn "挪不动，请自己删掉或挪走 / could not move it; please remove it yourself"
            fi
        else
            warn "留着了；请自己删掉旧的那份 / kept; please remove the old copy yourself"
        fi
    done 3<<< "$(godhome_copies "$plugins")"
    return 0
}

# 装完核对：Godhome 文件夹和清单一样；BepInEx 实际会加载的就是这个版本；前置都在。没装好的原因记在 PROBLEMS 里（空 = 都好）。
PROBLEMS=''
verify_result() {
    local game="$1"
    step '核对 / verify'
    PROBLEMS=''
    local plugins="$game/BepInEx/plugins"
    local dst="$plugins/Godhome"
    local bad extra
    bad="$(check_file_list "$dst" "$PKG_LIST")"
    if [ -n "$bad" ]; then
        PROBLEMS="${PROBLEMS}BepInEx/plugins/Godhome 的文件和清单对不上：$(printf '%s\n' "$bad" | awk 'NR > 1 { printf "、" } { printf "%s", $0 }')"$'\n'
    fi
    extra="$(extra_files "$dst" "$PKG_LIST")"
    [ -z "$extra" ] || warn "BepInEx/plugins/Godhome 里有清单外的文件 / extra files: $(printf '%s\n' "$extra" | awk 'NR > 1 { printf ", " } { printf "%s", $0 }')"
    if [ ! -f "$dst/$FILE_LIST_NAME" ] || [ "$(sha256_file "$dst/$FILE_LIST_NAME")" != "$(sha256_file "$PKG_LIST")" ]; then
        PROBLEMS="${PROBLEMS}BepInEx/plugins/Godhome/${FILE_LIST_NAME} 和安装包的清单不一样"$'\n'
    fi
    # DLL 已经按清单的 hash 核对过；版本号读得出来时再对一次（读不出不算错：同一个文件前后判断一致，Codex 审查）。
    local dv
    dv="$(dll_version "$dst/Godhome.dll")"
    if [ -n "$dv" ] && [ "$dv" != "$MOD_VERSION" ]; then
        PROBLEMS="${PROBLEMS}BepInEx/plugins/Godhome 里的织忆圣所版本是 ${dv}，要 ${MOD_VERSION}"$'\n'
    fi
    local f v dst_abs
    dst_abs="$(abs_dir "$dst")"
    while IFS= read -r f; do
        [ -n "$f" ] || continue
        if [ "$(abs_dir "$(dirname "$f")")" = "$dst_abs" ] && [ "$(basename "$f")" = 'Godhome.dll' ]; then continue; fi
        v="$(dll_version "$f")"
        if [ -z "$v" ]; then
            PROBLEMS="${PROBLEMS}${f#"$game"/} 也是织忆圣所，但读不出版本：游戏实际加载哪一份确定不了，请删掉或挪走它"$'\n'
        elif ver_ge "$v" "$MOD_VERSION"; then
            PROBLEMS="${PROBLEMS}${f#"$game"/} 也是织忆圣所（${v}，同样新或更新）：游戏可能加载那一份，请删掉或挪走它"$'\n'
        else
            warn "旧副本还在（BepInEx 会跳过它，用 ${MOD_VERSION}）/ an older copy is still there and will be skipped: ${f#"$game"/}（${v}）"
        fi
    done <<< "$(godhome_copies "$plugins")"
    local spec st
    for spec in "${DEP_NAMES[@]}"; do
        if st="$(plugin_ok "$game" "$spec")"; then
            ok "$(printf '%s' "$spec" | cut -d'|' -f2) ${st##*|}"
        else
            PROBLEMS="${PROBLEMS}$(printf '%s' "$spec" | cut -d'|' -f2) 缺失、文件不全或版本太旧（要 $(printf '%s' "$spec" | cut -d'|' -f3)）"$'\n'
        fi
    done
    if [ -z "$PROBLEMS" ]; then
        ok "游戏会加载的织忆圣所 / the game will load: ${MOD_VERSION}（BepInEx/plugins/Godhome，$(list_files "$PKG_LIST" | grep -c .) 个文件都核对过 / files verified）"
    fi
}

is_game_running() {
    local game="$1"
    if ! command -v pgrep >/dev/null 2>&1; then
        return 1
    fi
    if [ "$OS_TYPE" = "macos" ]; then
        pgrep -x "$PROC_NAME" >/dev/null 2>&1 || pgrep -f -- "$game/$APP_NAME" >/dev/null 2>&1
    else
        # Linux /proc/pid/comm 限制 15 字符，pgrep -x 需匹配前缀或用 -f 匹配完整路径。
        # -f 也会匹配到这个脚本自己（--game-dir 后面写的是游戏程序的路径时）：命令行里带 --game-dir 的不是游戏。
        local pid cmd
        for pid in $(pgrep -f -- "$game/$APP_NAME" 2>/dev/null || true); do
            cmd="$(ps -o args= -p "$pid" 2>/dev/null || true)"
            case "$cmd" in
                ''|*--game-dir*) ;;
                *) return 0 ;;
            esac
        done
        pgrep -x 'Hollow Knight S' >/dev/null 2>&1
    fi
}

print_launch_notes() {
    local game="$1"
    printf '\n'
    if [ "$OS_TYPE" = "macos" ]; then
        say "macOS 启动说明（非常重要）：" "macOS launch notes (important):"
        say "  1. 用 Steam 启动时，右键游戏 → 属性 → 通用 → 启动选项，填：" \
            "  1. In Steam: right click the game → Properties → General → Launch Options, set:"
        if [ "$(uname -m)" = "arm64" ] && ! file "$game/libdoorstop.dylib" 2>/dev/null | grep -q 'arm64'; then
            printf '     %sarch -x86_64 ./run_bepinex.sh %%command%%%s\n' "$C_CYAN" "$C_RESET"
            warn "检测到 Apple Silicon (arm64)，但当前 libdoorstop.dylib 仅支持 x86_64："
            say "     必须通过上面的 arch -x86_64 启动命令（Rosetta 2）运行，不能省略 arch -x86_64。" \
                "     Apple Silicon with x86_64-only libdoorstop.dylib requires 'arch -x86_64 ./run_bepinex.sh %command%' (Rosetta 2)."
            say "  2. 终端直接启动时请先 cd 到游戏目录再执行：" \
                "  2. To launch directly from Terminal, cd into the game folder first:"
            printf '     %scd "%s" && arch -x86_64 ./run_bepinex.sh%s\n' "$C_CYAN" "$game" "$C_RESET"
        else
            printf '     %s./run_bepinex.sh %%command%%%s\n' "$C_CYAN" "$C_RESET"
            say "  2. 终端直接启动时请先 cd 到游戏目录再执行：" \
                "  2. To launch directly from Terminal, cd into the game folder first:"
            printf '     %scd "%s" && ./run_bepinex.sh%s\n' "$C_CYAN" "$game" "$C_RESET"
        fi
    else
        say "Linux / SteamOS 启动说明（SteamOS 未验证）" "Launch notes for Linux and SteamOS (SteamOS unverified)"
        say "  1. 用 Steam（Linux 原生版）启动时，右键游戏 → 属性 → 通用 → 启动选项，填：" \
            "  1. In Steam (Linux native build): right click the game → Properties → General → Launch Options, set:"
        printf '     %s./run_bepinex.sh %%command%%%s\n' "$C_CYAN" "$C_RESET"
        say "     （若强制改用 Proton 跑 Windows 版，请改用 Windows 安装包和 WINEDLLOVERRIDES=\"winhttp=n,b\" %command%。）" \
            "     (If running the Windows build via Proton instead of Linux native, use the Windows installer with WINEDLLOVERRIDES=\"winhttp=n,b\" %command%.)"
        say "  2. 终端直接启动时请先 cd 到游戏目录再执行：" \
            "  2. To launch directly from Terminal, cd into the game folder first:"
        printf '     %scd "%s" && ./run_bepinex.sh%s\n' "$C_CYAN" "$game" "$C_RESET"
    fi
}

# ───────────────────────────── 主流程 ─────────────────────────────

check_required_tools

if [ "$UNINSTALL" -eq 1 ]; then
    printf '%s织忆圣所 The Loom of Recollection %s — 卸载 / uninstall%s\n' "$C_CYAN" "$MOD_VERSION" "$C_RESET"
else
    printf '%s织忆圣所 The Loom of Recollection %s — %s 一键安装 / %s installer%s\n' \
        "$C_CYAN" "$MOD_VERSION" "$PLATFORM_LABEL" "$PLATFORM_LABEL" "$C_RESET"
fi

if [ "$UNINSTALL" -eq 0 ] && [ ! -f "$SCRIPT_DIR/BepInEx/plugins/Godhome/Godhome.dll" ]; then
    fail "这个文件夹里没有 BepInEx/plugins/Godhome/Godhome.dll。请先把整个压缩包解压出来，再运行 install.sh。" \
         "BepInEx/plugins/Godhome/Godhome.dll is missing next to this script. Extract the whole zip first."
fi
if [ "$UNINSTALL" -eq 0 ]; then
    verify_package
    ok "安装包完整 / package verified: ${MOD_VERSION}（$(list_files "$PKG_LIST" | grep -c .) 个文件 / files）"
fi

GAME_DIR="$(find_game)"
say "游戏文件夹 / game folder: ${GAME_DIR}"

if is_game_running "$GAME_DIR"; then
    fail "游戏正开着，先关掉游戏再运行。" "The game is running. Close it first."
fi

if [ "$UNINSTALL" -eq 1 ]; then
    # 卸载的每条删除路径都在锁里（Codex 审查）；拿到锁以后再看一次游戏开没开。没有 BepInEx 文件夹就没什么可卸的，不建。
    if [ -d "$GAME_DIR/BepInEx" ]; then
        acquire_lock "$GAME_DIR"
        if is_game_running "$GAME_DIR"; then
            fail "游戏正开着，先关掉游戏再运行。" "The game is running. Close it first."
        fi
    fi
    PLUGINS_DIR="$GAME_DIR/BepInEx/plugins"
    CACHE_DIR="$GAME_DIR/BepInEx/cache/Godhome"
    AUTO_DIRS=()
    AUTO_ABS=()
    for kn in 'Godhome' 'local-Godhome' 'passionsugar-Godhome'; do
        kd="$PLUGINS_DIR/$kn"
        if [ -d "$kd" ]; then
            AUTO_DIRS+=("$kd")
            AUTO_ABS+=("$(abs_dir "$kd")")
        fi
    done
    LOOSE_FILES=()
    OTHER_DIRS=()
    SEEN_OTHER='|'
    if [ -d "$PLUGINS_DIR" ]; then
        PLUGINS_ABS="$(abs_dir "$PLUGINS_DIR")"
        FOUND_GODHOME="$(find_installed "$PLUGINS_DIR" 'Godhome.dll')"
        if [ -n "$FOUND_GODHOME" ]; then
            while IFS= read -r gf; do
                [ -n "$gf" ] || continue
                gd="$(dirname "$gf")"
                gd_abs="$(abs_dir "$gd")"
                in_auto=0
                if [ "${#AUTO_ABS[@]}" -gt 0 ]; then
                    for af in "${AUTO_ABS[@]}"; do
                        if [ "$gd_abs" = "$af" ] || [[ "$gd_abs" == "$af/"* ]]; then
                            in_auto=1
                            break
                        fi
                    done
                fi
                if [ "$in_auto" -eq 1 ]; then
                    continue
                fi
                if [ "$gd_abs" = "$PLUGINS_ABS" ]; then
                    LOOSE_FILES+=("$gf")
                elif [[ "$SEEN_OTHER" != *"|$gd_abs|"* ]]; then
                    OTHER_DIRS+=("$gd")
                    SEEN_OTHER="${SEEN_OTHER}${gd_abs}|"
                fi
            done <<< "$FOUND_GODHOME"
        fi
    fi
    HAS_CACHE=0
    [ -d "$CACHE_DIR" ] && HAS_CACHE=1
    if [ "${#AUTO_DIRS[@]}" -eq 0 ] && [ "$HAS_CACHE" -eq 0 ] && [ "${#LOOSE_FILES[@]}" -eq 0 ] && [ "${#OTHER_DIRS[@]}" -eq 0 ]; then
        say "没装织忆圣所，不用卸载。" "Not installed."
    else
        CANCELLED=0
        REMOVED_ANY=0
        if [ "${#AUTO_DIRS[@]}" -gt 0 ] || [ "$HAS_CACHE" -eq 1 ]; then
            say "将删除以下目录（存档不受影响）/ will remove (saves are not touched):"
            if [ "${#AUTO_DIRS[@]}" -gt 0 ]; then
                for t in "${AUTO_DIRS[@]}"; do
                    printf '  - %s\n' "$t"
                done
            fi
            if [ "$HAS_CACHE" -eq 1 ]; then
                printf '  - %s（缓存 / cache）\n' "$CACHE_DIR"
            fi
            if ask "确认卸载？/ uninstall now?"; then
                # 先把整个文件夹挪开再删：删不干净时，留下的也不在 plugins 里，不会被加载成半个模组。
                TRASH_DIR="$GAME_DIR/BepInEx/Godhome-backup/uninstall-$STAMP"
                if [ "${#AUTO_DIRS[@]}" -gt 0 ]; then
                    for t in "${AUTO_DIRS[@]}"; do
                        [ -d "$t" ] || continue
                        if moved="$(move_aside "$GAME_DIR" "$t" "$TRASH_DIR")"; then
                            rm -rf "$moved" 2>/dev/null || warn "没删干净，剩下的在 ${moved#"$GAME_DIR"/}（已经不在 plugins 里，不会被加载）"
                        else
                            fail "${t#"$GAME_DIR"/} 挪不开（权限？），没删。" "could not move ${t#"$GAME_DIR"/}; nothing was removed from it"
                        fi
                    done
                fi
                if [ "$HAS_CACHE" -eq 1 ]; then
                    rm -rf "$CACHE_DIR" 2>/dev/null || warn "缓存没删干净（不影响游戏）：${CACHE_DIR#"$GAME_DIR"/}"
                fi
                if [ -d "$TRASH_DIR" ] && [ -z "$(find "$TRASH_DIR" -type f 2>/dev/null | sed -n '1p')" ]; then
                    rm -rf "$TRASH_DIR"
                fi
                REMOVED_ANY=1
            else
                CANCELLED=1
                say "取消了，什么都没改。" "Cancelled, nothing changed."
            fi
        fi
        if [ "$CANCELLED" -eq 0 ]; then
            if [ "${#LOOSE_FILES[@]}" -gt 0 ]; then
                for lf in "${LOOSE_FILES[@]}"; do
                    rel_file="${lf#"$GAME_DIR"/}"
                    warn "在 BepInEx/plugins 根目录发现散落的 ${rel_file}（不会删除 plugins 目录）/ loose ${rel_file} in BepInEx/plugins (will never delete plugins folder)"
                    if ask_to_delete "  仅删掉这一个文件（${rel_file}）？/ delete only this file?"; then
                        rm -f "$lf"
                        ok "删掉了 / removed ${rel_file}"
                        REMOVED_ANY=1
                        warn "若 BepInEx/plugins 根目录还有散落的 data / languages / music，请按需自行清理 / check for any loose data/languages/music files in BepInEx/plugins"
                    else
                        warn "留着了：${rel_file}；不用请自己删掉 / kept: ${rel_file}"
                    fi
                done
            fi
            if [ "${#OTHER_DIRS[@]}" -gt 0 ]; then
                for od in "${OTHER_DIRS[@]}"; do
                    rel_dir="${od#"$GAME_DIR"/}"
                    warn "在非标准目录发现另一份 Godhome.dll：${rel_dir}（可能混有其他文件，未自动删除）/ found Godhome.dll in non-standard folder: ${rel_dir}"
                    if ask_to_delete "  删掉这个目录（${rel_dir}）？/ delete this folder?"; then
                        rm -rf "$od"
                        ok "删掉了 / removed ${rel_dir}"
                        REMOVED_ANY=1
                    else
                        warn "留着了：${rel_dir}；确认无其他模组后再自行删掉 / kept: ${rel_dir}"
                    fi
                done
            fi
            if [ "$REMOVED_ANY" -eq 1 ]; then
                ok "卸载了 / uninstalled"
                say "前置插件（DataManager 和 I18N）和 BepInEx 留着了，别的模组可能也在用；不要了可以删 BepInEx/plugins 里对应的文件夹。如果连 BepInEx 也一并删掉，记得把 Steam 启动选项里的 run_bepinex.sh 清空。神居存档还在原来的槽里，不要了在游戏里删。" \
                    "Dependencies and BepInEx were kept. If you also remove BepInEx, remember to clear Steam Launch Options. The Godhome save stays in its slot; delete it in game if you like."
                if [ -d "$GAME_DIR/BepInEx/Godhome-backup" ]; then
                    say "以前安装时挪开的旧文件还在 BepInEx/Godhome-backup（不要了可以删）。" "Files moved aside by earlier installs are kept in BepInEx/Godhome-backup."
                fi
            fi
        fi
    fi
    exit 0
fi

# ── 1. 先只看，不改 ──
# 压缩包直接解压在游戏里时 plugins/Godhome 不换，里面的前置照样算数。
if [ -d "$GAME_DIR/BepInEx/plugins/Godhome" ] && [ "$(abs_dir "$PKG_PLUGIN")" = "$(abs_dir "$GAME_DIR/BepInEx/plugins/Godhome")" ]; then
    REPLACING_GODHOME=0
fi
BUILD_ID="$(steam_buildid "$GAME_DIR" || true)"
if [ -n "$BUILD_ID" ] && [ "$BUILD_ID" -lt "$MIN_GAME_BUILD" ] 2>/dev/null; then
    warn "这份游戏的 Steam 版本（buildid ${BUILD_ID}）比 ${MIN_GAME_NAME} 旧：这一版织忆圣所在旧游戏上加载不了。先在 Steam 里更新游戏；还在玩 1.0.30000 的请用织忆圣所 0.14.0。"
fi
# 写得进去吗（权限）。写不进去就停，什么都没改。
WRITE_TEST_DIR="$GAME_DIR/BepInEx"
[ -d "$WRITE_TEST_DIR" ] || WRITE_TEST_DIR="$GAME_DIR"
if ! ( : > "$WRITE_TEST_DIR/.godhome-write-test.$$" ) 2>/dev/null; then
    fail "没法往游戏文件夹里写文件（${WRITE_TEST_DIR}）。检查这个文件夹的权限后再试。什么都没改。" "Cannot write into the game folder. Nothing changed."
fi
rm -f "$WRITE_TEST_DIR/.godhome-write-test.$$"

BEPINEX_OK=0
bepinex_ok "$GAME_DIR" && BEPINEX_OK=1
CURRENT="$(installed_godhome "$GAME_DIR")"

say "要做的 / plan:"
if [ "$BEPINEX_OK" -eq 1 ]; then
    printf '  - BepInEx 5：已经装了 / already installed\n'
else
    printf '  - BepInEx 5：要装 %s %s / will install\n' "$BEPINEX_NAME" "$BEPINEX_VER"
fi
for spec in "${DEP_NAMES[@]}"; do
    IFS='|' read -r d_ns d_name d_ver d_dll d_sha <<< "$spec"
    if st="$(plugin_ok "$GAME_DIR" "$spec")"; then
        printf '  - %s：已经有 %s / already installed\n' "$d_name" "${st##*|}"
    else
        printf '  - %s：要装 %s / will install\n' "$d_name" "$d_ver"
    fi
done
if [ -n "$CURRENT" ]; then
    CURRENT_DIR="${CURRENT#*|}"
    printf '  - 织忆圣所：%s → %s（%s）\n' "${CURRENT%%|*}" "$MOD_VERSION" "${CURRENT_DIR#"$GAME_DIR"/}"
else
    printf '  - 织忆圣所：新装 %s / fresh install\n' "$MOD_VERSION"
fi
MANAGER_COPIES="$(find_manager_copies || true)"
if [ -n "$MANAGER_COPIES" ]; then
    while IFS= read -r mc; do
        [ -n "$mc" ] || continue
        warn "模组管理器的配置里也有一份织忆圣所 $(dll_version "$mc")：$(dirname "$mc")。从模组管理器启动游戏时用的是那一份，这里不会更新它，请在模组管理器里更新。"
    done <<< "$MANAGER_COPIES"
fi
DOWNGRADE_OK=0
if [ -n "$CURRENT" ] && ! ver_ge "$MOD_VERSION" "${CURRENT%%|*}"; then
    warn "游戏里的织忆圣所（${CURRENT%%|*}）比这个安装包（${MOD_VERSION}）新：继续就是降级。是不是运行了旧压缩包里的 install.sh？"
    if ! ask_no "  确定要换成 ${MOD_VERSION}？/ downgrade to ${MOD_VERSION}?"; then
        say "取消了，什么都没改。" "Cancelled, nothing changed."
        exit 0
    fi
    DOWNGRADE_OK=1
fi

if ! ask "开始安装？/ install now?"; then
    say "取消了，什么都没改。" "Cancelled, nothing changed."
    exit 0
fi

# 在主进程里提前建立临时目录，让子 shell 继承 WORK_DIR，退出时 trap cleanup 才能彻底清理。
# （文件清单的快照 PKG_LIST 在 verify_package 里已经存好，之后一直用它。）
ensure_work_dir

# ── 2. 先把要下载的都下好：必需的拿不到就停，游戏文件夹还没动 ──
BEPINEX_ZIP=''
if [ "$BEPINEX_OK" -eq 0 ]; then
    BEPINEX_ZIP="$(get_package_zip "$BEPINEX_NS" "$BEPINEX_NAME" "$BEPINEX_VER" "$BEPINEX_SHA256")"
fi
DEP_ZIPS=()
for spec in "${DEP_NAMES[@]}"; do
    z=''
    if ! plugin_ok "$GAME_DIR" "$spec" >/dev/null; then
        IFS='|' read -r d_ns d_name d_ver d_dll d_sha <<< "$spec"
        z="$(get_package_zip "$d_ns" "$d_name" "$d_ver" "$d_sha")"
    fi
    DEP_ZIPS+=("$z")
done

# ── 3. 动手（同一份游戏同时只让一个安装在改；下载期间游戏可能被打开，再看一次）──
acquire_lock "$GAME_DIR"
if is_game_running "$GAME_DIR"; then
    fail "游戏正开着，先关掉游戏再运行。什么都没改。" "The game is running. Close it first. Nothing changed."
fi
# 等锁、下载期间别的安装可能已经装了更新的版本：再看一次，变成降级就再问（Codex 审查）。
NOW="$(installed_godhome "$GAME_DIR")"
if [ "$DOWNGRADE_OK" -eq 0 ] && [ -n "$NOW" ] && ! ver_ge "$MOD_VERSION" "${NOW%%|*}"; then
    warn "刚才这段时间游戏里的织忆圣所变成了 ${NOW%%|*}（比这个安装包 ${MOD_VERSION} 新）：继续就是降级。"
    if ! ask_no "  确定要换成 ${MOD_VERSION}？/ downgrade to ${MOD_VERSION}?"; then
        say "取消了，什么都没改。" "Cancelled, nothing changed."
        exit 0
    fi
fi
BACKUP_DIR="$GAME_DIR/BepInEx/Godhome-backup/$STAMP"
if [ "$BEPINEX_OK" -eq 1 ]; then
    step 'BepInEx 5'
    ok "已经装了 / already installed (BepInEx 5 + ${LOADER_NAME})"
    chmod +x "$GAME_DIR/run_bepinex.sh" 2>/dev/null || true
    check_doorstop_config "$GAME_DIR"
else
    install_bepinex "$GAME_DIR" "$BEPINEX_ZIP"
fi
check_melonloader "$GAME_DIR"
i=0
for spec in "${DEP_NAMES[@]}"; do
    install_plugin "$GAME_DIR" "$spec" "${DEP_ZIPS[$i]}" "$BACKUP_DIR"
    i=$((i + 1))
done
install_godhome "$GAME_DIR" "$BACKUP_DIR"
move_other_copies "$GAME_DIR" "$BACKUP_DIR"
# 备份文件夹是空的就删掉（连同空了的上一级 Godhome-backup）。
for bd in "$BACKUP_DIR" "$(dirname "$BACKUP_DIR")"; do
    if [ -d "$bd" ] && [ -z "$(find "$bd" -type f 2>/dev/null | sed -n '1p')" ]; then
        rm -rf "$bd"
    fi
done
verify_result "$GAME_DIR"
if [ -d "$BACKUP_DIR" ]; then
    say "挪开的旧文件在 / moved files are kept in: ${BACKUP_DIR}（确认没问题以后可以删掉 / delete it when you are happy）"
fi

if [ -n "$PROBLEMS" ]; then
    printf '\n%s没装好：游戏现在不会加载织忆圣所 %s。/ Not ready: the game will not load %s.%s\n' "$C_RED" "$MOD_VERSION" "$MOD_VERSION" "$C_RESET"
    while IFS= read -r pr; do
        [ -n "$pr" ] || continue
        printf '%s  - %s%s\n' "$C_RED" "$pr" "$C_RESET"
    done <<< "$PROBLEMS"
    printf '%s  处理完上面这些以后再运行一次。/ Fix the above and run it again.%s\n' "$C_RED" "$C_RESET"
    exit 1
fi
printf '\n%s全部装好了：%s。/ All done: %s.%s\n' "$C_GREEN" "$MOD_VERSION" "$MOD_VERSION" "$C_RESET"
print_launch_notes "$GAME_DIR"
printf '\n'
say "启动游戏 → 主菜单选一个空的存档槽 → “模式选择”里选「织忆圣所」。" \
    "Start the game → pick an empty save slot → choose \"The Loom of Recollection\"."
