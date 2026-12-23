# 织忆圣所 The Loom of Recollection {VERSION} — 一键安装 / one-click installer
#
# 双击同一个文件夹里的 install.bat 就行（它用 PowerShell 跑这个脚本）。卸载双击 uninstall.bat。
# 做的事（只做这些）：
#   1. 核对这个安装包：文件清单（BepInEx\plugins\Godhome\Godhome.files.sha256）本身没被改过，每个文件都和清单一样、版本对得上。
#      解压时有文件没覆盖、混进了旧版本，就停下来，不会“装好了”却还是旧版。
#   2. 找到《空洞骑士：丝之歌》的游戏文件夹（Steam 自动找；找到不止一份会列出来让你选；找不到会让你粘贴路径；也可以用 -GameDir 指定）。
#   3. 先检查完、把要下载的都下好，再动游戏文件夹：
#      没装 BepInEx 5 的，从 Thunderstore 下载 BepInExPack_Silksong 装进游戏文件夹（只加 BepInEx 自己的文件，不改游戏原文件）；
#      从 Thunderstore 补齐 DataManager 和 I18N，放进 BepInEx\plugins。
#   4. 织忆圣所和前置插件都是整个文件夹换：先复制到暂存区、核对，再把旧的整个挪开、新的挪进去；中途失败就换回旧的，不会留下半个。
#      旧版本留下的多余文件一起清掉；旧文件夹里有不认识的文件（别的东西放在这里）时，旧文件夹整个留在备份里。
#   5. 游戏里别处还有织忆圣所的旧副本（以前手动装的、把压缩包解压进了 plugins 的），问你以后挪到备份文件夹（不删除）。
#   6. 装完再核对一遍：BepInEx 实际会加载的就是这个版本，前置都在；不是的话明确说没装好。
#   7. 游戏里装了 MelonLoader 时说清楚：它在的时候游戏不启动 BepInEx（MelonLoader 0.7 起还会盖掉 BepInEx 的 winhttp.dll）。
#      问你以后只把它的启动文件挪到备份文件夹（MelonLoader 文件夹和它的模组不动，挪回来就能再用），需要时放回 BepInEx 的 winhttp.dll。
# 不碰存档，不改游戏原文件，不改配置文件。游戏开着时不装。安装记录写在游戏的 BepInEx\Godhome-install.log，
# 挪开的旧文件在 BepInEx\Godhome-backup\<时间>（BepInEx 不读那里；卸载也不删，确认没问题后可以自己删）。
#
# 参数：
#   -GameDir <路径>   游戏文件夹（有 Hollow Knight Silksong.exe 的那个）
#   -Uninstall        卸载：删已知的织忆圣所目录（Godhome / local-Godhome / passionsugar-Godhome）及缓存；其他位置的副本单独询问（绝不删 plugins 根目录）
#   -NoDownload       不联网：必需的东西缺了就停下来告诉你（什么都不改）
#   -PackageDir <路径> 前置插件的 zip 已经下好放在这里（文件名 作者-名字-版本.zip，和 Thunderstore 下载的一样）；
#                     不指定时也会看安装脚本旁边有没有
#   -Yes              不问，直接装（找到不止一份游戏时要用 -GameDir 指定；卸载时删除非标准目录或散落的 Godhome.dll 仍需手动确认；
#                     也不替你停用 MelonLoader）
param(
    [string]$GameDir,
    [switch]$Uninstall,
    [switch]$NoDownload,
    [string]$PackageDir,
    [switch]$Yes
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem

$ModVersion = '{VERSION}'
if ($ModVersion -eq '{' + 'VERSION}') {
    $propsPath = Join-Path $PSScriptRoot '..\src\Godhome\Directory.Build.props'
    if (Test-Path -LiteralPath $propsPath) {
        $pm = [regex]::Match([IO.File]::ReadAllText($propsPath, [Text.Encoding]::UTF8), '<Version>([^<]+)</Version>')
        if ($pm.Success) { $ModVersion = $pm.Groups[1].Value.Trim() }
    }
}
# 打包时写进来的文件清单 SHA-256（清单被截短、改过就认得出来）。没换掉（直接在源码里跑）时不查。
$FileListSha = '{FILELIST_SHA256}'
$ExeName = 'Hollow Knight Silksong.exe'
$ProcName = 'Hollow Knight Silksong'
$SteamFolder = 'Hollow Knight Silksong'
$SteamAppId = '1030300'
$PluginGuid = 'local.silksong.godhome'
# 这一版要的最低游戏版本：1.1.33339（悲恸之海更新）的 Steam buildid。只用来提醒，不挡安装。
$MinGameBuild = 27278562
$MinGameName = '1.1.33339'
$FileListName = 'Godhome.files.sha256'
$PkgPlugin = Join-Path $PSScriptRoot 'BepInEx\plugins\Godhome'
# 每次运行唯一（时间 + 随机），暂存区、备份不会和别的运行撞上。
$Stamp = (Get-Date -Format 'yyyyMMdd_HHmmss') + '_' + [guid]::NewGuid().ToString('N').Substring(0, 6)

# 要装的前置（Thunderstore 上的作者、名字、版本、官方包 SHA-256；Dll 用来认出已经装了的）。
$BepInExPack = @{
    Ns = 'silksong_modding'; Name = 'BepInExPack_Silksong'; Version = '1.0.3'
    Sha256 = 'a343275c6953ff12233e059d6d406fbdb9faf795fa695f12d5e7ad5c70fb6da7'
}
$Deps = @(
    @{
        Ns = 'silksong_modding'; Name = 'DataManager'; Version = '1.2.2'; Dll = 'Silksong.DataManager.dll'
        Sha256 = 'd196a270b08a9ac2a63d9f07a8d48fcd72adc87a7d348833e234c31cc0eae47c'
    },
    @{
        Ns = 'silksong_modding'; Name = 'I18N'; Version = '1.1.1'; Dll = 'Silksong.I18N.dll'
        Sha256 = 'b189681dda159edd8d8cabd5a71bc39ef165efea6f120f8b150a7f5898ce9e20'
    }
)

function Say([string]$zh, [string]$en) { Write-Host $zh; if ($en) { Write-Host "  $en" -ForegroundColor DarkGray } }
function Step([string]$text) { Write-Host ''; Write-Host "== $text" -ForegroundColor Cyan }
function Ok([string]$text) { Write-Host "  [OK] $text" -ForegroundColor Green }
function Warn([string]$text) { Write-Host "  [!] $text" -ForegroundColor Yellow }
function Fail([string]$zh, [string]$en) { throw "$zh`n  $en" }

# 读玩家的回答。输入流已经结束（被别的程序调用、没人回答）时返回 $null：一律按“否 / 取消”处理，不能当成同意。
function Read-Answer([string]$prompt) {
    try { return Read-Host $prompt } catch { return $null }
}

function Ask([string]$question) {
    if ($Yes) { return $true }
    $a = Read-Answer "$question [Y/n]"
    if ($null -eq $a) { return $false }
    return -not ($a -match '^\s*[nN]')
}

# 默认“否”的问题（降级之类）：-Yes 时照做。
function AskNo([string]$question) {
    if ($Yes) { return $true }
    $a = Read-Answer "$question [y/N]"
    if ($null -eq $a) { return $false }
    return $a -match '^\s*[yY]'
}

# 删别人的文件这种事要玩家亲口说“是”：-Yes 时也不删，默认是“否”。
function AskToDelete([string]$question) {
    if ($Yes) { return $false }
    $a = Read-Answer "$question [y/N]"
    if ($null -eq $a) { return $false }
    return $a -match '^\s*[yY]'
}

# 挪开别的加载器的文件（停用 MelonLoader）：挪进备份、能挪回来，默认“是”（运行安装就是要用织忆圣所）；
# 但 -Yes 时不替玩家决定；没人回答、答的不是“是”也不挪。
function AskToMoveOther([string]$question) {
    if ($Yes) { return $false }
    $a = Read-Answer "$question [Y/n]"
    if ($null -eq $a) { return $false }
    return $a -match '^\s*(y|yes|是)?\s*$'
}

# 游戏里的相对路径（显示用）。
function Rel([string]$game, [string]$path) {
    $g = [IO.Path]::GetFullPath($game).TrimEnd('\')
    $p = [IO.Path]::GetFullPath($path)
    if ($p.StartsWith($g + '\', [StringComparison]::OrdinalIgnoreCase)) { return $p.Substring($g.Length + 1) }
    return $p
}

function Same-Path([string]$a, [string]$b) {
    return [IO.Path]::GetFullPath($a).TrimEnd('\') -ieq [IO.Path]::GetFullPath($b).TrimEnd('\')
}

# $path 在 $root 里面（或就是它）。
function Test-Under([string]$path, [string]$root) {
    $p = [IO.Path]::GetFullPath($path).TrimEnd('\')
    $r = [IO.Path]::GetFullPath($root).TrimEnd('\')
    return ($p -ieq $r) -or $p.StartsWith($r + '\', [StringComparison]::OrdinalIgnoreCase)
}

# 杀毒软件刚扫到的文件会被占用一小会儿：移动、删除失败时等一下再试。
function Invoke-Retry([scriptblock]$action, [int]$tries = 6) {
    for ($i = 1; ; $i++) {
        try { & $action; return } catch {
            if ($i -ge $tries) { throw }
            Start-Sleep -Milliseconds (300 * $i)
        }
    }
}

# 看着像织忆圣所自己的文件（相对插件文件夹）：Godhome.dll 等、data\*.json、languages\*.json、music\*.mp3。
# 只用在“压缩包直接解压在游戏里、清单外多出来的文件”上：像的挪到备份（不删），不像的留着。
function Test-GodhomeFileName([string]$rel) {
    return $rel -match '^(Godhome\.(dll|pdb|xml|files\.sha256)|manifest\.json|icon\.png|README\.(md|txt)|CHANGELOG\.md|data\\[^\\]+\.json|languages\\[^\\]+\.json|music\\[^\\]+\.mp3)$'
}

# ───────────────────────────── 这个安装包 ─────────────────────────────

# Godhome.dll 的版本（“0.21.0+提交号” 取前面的 0.21.0）。读不出来返回 $null。
function Get-GodhomeVersion([string]$dll) {
    try {
        $v = (Get-Item -LiteralPath $dll).VersionInfo
        foreach ($s in $v.ProductVersion, $v.FileVersion) {
            if ($s -match '^(\d+\.\d+\.\d+)') { return [version]$Matches[1] }
        }
    } catch { }
    return $null
}

# 读文件清单：每行“sha256  相对路径”，开头“# Godhome <版本>”。路径不对（绝对路径、..、重复）直接停。
# 只读一次：之后核对、暂存、装完核对都用这一次读到的内容（Bytes / Sha），中途有人改了文件夹里的清单也不影响（Codex 审查）。
function Read-FileList([string]$dir) {
    $p = Join-Path $dir $FileListName
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { return $null }
    $bytes = [IO.File]::ReadAllBytes($p)
    $sha = -join ([Security.Cryptography.SHA256]::Create().ComputeHash($bytes) | ForEach-Object { $_.ToString('x2') })
    $files = [ordered]@{}
    $ver = $null
    foreach ($line in ([Text.Encoding]::UTF8.GetString($bytes) -split "`r?`n")) {
        if ($line -match '^#\s*Godhome\s+(\S+)') { $ver = $Matches[1]; continue }
        if ($line -notmatch '^([0-9a-fA-F]{64})\s+\*?(.+?)\s*$') { continue }
        $hash = $Matches[1].ToLowerInvariant()
        $rel = $Matches[2]
        if ($rel -match '(^[/\\])|:|\\|(^|/)\.\.?(/|$)') { Fail "文件清单里有不对的路径：$rel。安装包坏了，请重新下载。" "bad path in the file list: $rel" }
        if ($files.Contains($rel)) { Fail "文件清单里有重复的路径：$rel。安装包坏了，请重新下载。" "duplicate path in the file list: $rel" }
        $files[$rel] = $hash
    }
    return @{ Version = $ver; Files = $files; Path = $p; Bytes = $bytes; Sha = $sha }
}

# 读一个已经装着的文件夹自己的清单（旧版本有的话）；读不了、格式不对都当没有，不停。
function Read-FileListQuiet([string]$dir) {
    try { return Read-FileList $dir } catch { return $null }
}

# 旧文件夹里哪些文件不是“已知的织忆圣所文件”：既不在新清单里、也不在它自己的旧清单里，或者和旧清单比被改过（玩家自己放的、改的）。
# 有这样的文件时，旧文件夹整个留在备份里，不删（Codex 审查）。
function Get-UnknownFiles([string]$dir, $knownNames, [string[]]$alsoOk = @()) {
    $own = Read-FileListQuiet $dir
    $base = [IO.Path]::GetFullPath($dir).TrimEnd('\')
    $out = @()
    foreach ($f in Get-ChildItem -LiteralPath $dir -Recurse -File -Force -ErrorAction SilentlyContinue) {
        $rel = $f.FullName.Substring($base.Length + 1).Replace('\', '/')
        if ($rel -eq $FileListName -or $alsoOk -contains $rel) { continue }
        $inOwn = $own -and $own.Files.Contains($rel)
        if ($inOwn) {
            if ((Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash.ToLowerInvariant() -ne $own.Files[$rel]) { $out += "$rel（改过 / modified）" }
            continue
        }
        if (-not ($knownNames -contains $rel)) { $out += $rel }
    }
    return $out
}

# 按清单核对一个文件夹：Bad = 缺的、内容不一样的；Extra = 清单里没有、多出来的。
function Compare-FileList([string]$dir, $list) {
    $bad = @()
    $extra = @()
    foreach ($rel in $list.Files.Keys) {
        $p = Join-Path $dir ($rel -replace '/', '\')
        if (-not (Test-Under $p $dir)) { $bad += "$rel（路径不对 / bad path）"; continue }
        if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { $bad += "$rel（缺 / missing）"; continue }
        if ((Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLowerInvariant() -ne $list.Files[$rel]) { $bad += "$rel（内容不对 / differs）" }
    }
    $base = [IO.Path]::GetFullPath($dir).TrimEnd('\')
    foreach ($f in Get-ChildItem -LiteralPath $dir -Recurse -File -Force -ErrorAction SilentlyContinue) {
        $rel = $f.FullName.Substring($base.Length + 1).Replace('\', '/')
        if ($rel -ne $FileListName -and -not $list.Files.Contains($rel)) { $extra += $rel }
    }
    return @{ Bad = $bad; Extra = $extra }
}

# 安装包自己对不对：清单本身没被改过，版本一致，每个文件都和打包时一样。不对就停，什么都不改。
function Assert-Package {
    $again = '请重新下载压缩包，解压到一个新的空文件夹，再运行那里的 install.bat（不要解压到装过旧版的文件夹里覆盖）。'
    $againEn = 'Download the zip again, extract it into a NEW EMPTY folder and run install.bat there.'
    $dll = Join-Path $PkgPlugin 'Godhome.dll'
    $list = Read-FileList $PkgPlugin
    if (-not $list -or -not $list.Version -or $list.Files.Count -eq 0 -or -not $list.Files.Contains('Godhome.dll')) {
        Fail "安装包不完整：缺 BepInEx\plugins\Godhome\$FileListName（文件清单）或者清单是空的。$again" "The package is incomplete ($FileListName missing or empty). $againEn"
    }
    if ($FileListSha -ne ('{' + 'FILELIST_SHA256}')) {
        if ($list.Sha -ne $FileListSha.ToLowerInvariant()) {
            Fail "文件清单和这个安装脚本对不上（清单被截短、改过，或者是别的版本的）。$again" "The file list does not match this installer. $againEn"
        }
    }
    $dllVer = Get-GodhomeVersion $dll
    if ($list.Version -ne $ModVersion -or "$dllVer" -ne $ModVersion) {
        Fail "这个文件夹里的版本对不上：安装脚本是 $ModVersion，Godhome.dll 是 $(if ($dllVer) { $dllVer } else { '读不出' })，文件清单是 $($list.Version)。多半是解压到了装过别的版本的文件夹、有文件没覆盖。$again" `
            "Version mismatch in this folder (installer $ModVersion, Godhome.dll $dllVer, file list $($list.Version)). $againEn"
    }
    $cmp = Compare-FileList $PkgPlugin $list
    if ($cmp.Bad.Count -gt 0) {
        $show = ($cmp.Bad | Select-Object -First 8) -join '、'
        Fail "这个文件夹里有 $($cmp.Bad.Count) 个文件和 $ModVersion 的不一样：$show。$again" "$($cmp.Bad.Count) file(s) differ from $ModVersion. $againEn"
    }
    return @{ List = $list; Extra = $cmp.Extra }
}

# ───────────────────────────── 找游戏 ─────────────────────────────

# 注册表、libraryfolders.vdf、玩家粘贴的路径可能在不存在的盘上（拔掉的移动硬盘）：Join-Path 碰到不存在的盘会直接抛错，
# 整个安装就停了（0.21.0 及以前也有这个问题）。这类路径一律用 [IO.Path]::Combine 拼、用 [IO.File]/[IO.Directory]::Exists 判断。
function Test-GameDir([string]$dir) {
    if (-not $dir) { return $false }
    try { return [IO.File]::Exists([IO.Path]::Combine($dir, $ExeName)) } catch { return $false }
}

function Get-SteamLibraries {
    $roots = @()
    foreach ($key in 'HKCU:\Software\Valve\Steam', 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam', 'HKLM:\SOFTWARE\Valve\Steam') {
        try {
            $p = Get-ItemProperty -Path $key -ErrorAction Stop
            foreach ($v in $p.SteamPath, $p.InstallPath) { if ($v) { $roots += ($v -replace '/', '\') } }
        } catch { }
    }
    foreach ($d in [IO.DriveInfo]::GetDrives()) {
        if ($d.DriveType -ne 'Fixed' -or -not $d.IsReady) { continue }
        foreach ($sub in 'SteamLibrary', 'Steam', 'Program Files (x86)\Steam', 'Program Files\Steam', 'Games\Steam', 'Games\SteamLibrary') {
            $roots += [IO.Path]::Combine($d.RootDirectory.FullName, $sub)
        }
    }
    $libs = @()
    foreach ($r in $roots | Select-Object -Unique) {
        try {
            if (-not [IO.Directory]::Exists([IO.Path]::Combine($r, 'steamapps'))) { continue }
            $libs += $r
            $vdf = [IO.Path]::Combine($r, 'steamapps\libraryfolders.vdf')
            if ([IO.File]::Exists($vdf)) {
                $vdfText = [IO.File]::ReadAllText($vdf)
                foreach ($m in [regex]::Matches($vdfText, '"(?:path|\d+)"\s+"([^"]+)"')) {
                    $val = $m.Groups[1].Value.Replace('\\', '\')
                    # 只要现在还在的库（拔掉的移动硬盘上的库跳过）。
                    if ($val -match '^[A-Za-z]:\\' -and [IO.Directory]::Exists([IO.Path]::Combine($val, 'steamapps'))) { $libs += $val }
                }
            }
        } catch { }
    }
    $seen = @{}
    $out = @()
    foreach ($l in $libs) {
        try { $k = [IO.Path]::GetFullPath($l).TrimEnd('\').ToLowerInvariant() } catch { continue }
        if (-not $seen.ContainsKey($k)) { $seen[$k] = $true; $out += $l }
    }
    return $out
}

# Steam 的登记（appmanifest）：这个库里是不是 Steam 真正在用的那份，buildid 是多少。
function Get-SteamManifest([string]$game) {
    try {
        $steamapps = [IO.Path]::GetDirectoryName([IO.Path]::GetDirectoryName($game.TrimEnd('\')))
        $acf = [IO.Path]::Combine($steamapps, "appmanifest_$SteamAppId.acf")
        if (-not [IO.File]::Exists($acf)) { return $null }
        $t = [IO.File]::ReadAllText($acf)
        $dir = [regex]::Match($t, '"installdir"\s+"([^"]+)"').Groups[1].Value
        if ($dir -and -not ([IO.Path]::GetFileName($game.TrimEnd('\')) -ieq $dir)) { return $null }
        $b = [regex]::Match($t, '"buildid"\s+"(\d+)"').Groups[1].Value
        return @{ BuildId = $(if ($b) { [long]$b } else { $null }) }
    } catch { return $null }
}

# 游戏里现在装的织忆圣所（BepInEx 会加载的那份：版本最高的；一样时先说标准位置那份）。
function Get-InstalledGodhome([string]$game) {
    $dst = [IO.Path]::Combine($game, 'BepInEx\plugins\Godhome')
    $copies = @(Get-GodhomeCopies ([IO.Path]::Combine($game, 'BepInEx\plugins')))
    if ($copies.Count -eq 0) { return $null }
    return $copies | Sort-Object @{ Expression = 'Version'; Descending = $true }, @{ Expression = { if (Same-Path $_.Dir $dst) { 0 } else { 1 } } } | Select-Object -First 1
}

function Describe-Game([string]$game) {
    try {
        $parts = @()
        $m = Get-SteamManifest $game
        $parts += $(if ($m) { 'Steam 登记的 / registered in Steam' } else { '没有 Steam 登记 / not registered in Steam' })
        $parts += $(if ([IO.File]::Exists([IO.Path]::Combine($game, 'BepInEx\core\BepInEx.dll'))) { '有 BepInEx' } else { '没有 BepInEx' })
        $cur = Get-InstalledGodhome $game
        $parts += $(if ($cur) { "织忆圣所 $($cur.Version)" } else { '没装织忆圣所' })
        return $parts -join '，'
    } catch { return "读不了 / cannot read: $($_.Exception.Message)" }
}

# 系统认得、但这个 PowerShell 还没有驱动器的盘（开着窗口时插上、映射的盘）：补上，不然 Join-Path、Get-ChildItem 碰到就抛错。
function Add-MissingDrives {
    foreach ($d in [IO.DriveInfo]::GetDrives()) {
        try {
            $n = $d.Name.Substring(0, 1)
            if (-not (Get-PSDrive -Name $n -PSProvider FileSystem -ErrorAction SilentlyContinue)) {
                New-PSDrive -Name $n -PSProvider FileSystem -Root $d.RootDirectory.FullName -Scope Global -ErrorAction Stop | Out-Null
            }
        } catch { }
    }
}

function Get-GameCandidates {
    $list = New-Object System.Collections.Generic.List[string]
    $seen = @{}
    $add = {
        param([string]$dir)
        if (-not (Test-GameDir $dir)) { return }
        $full = [IO.Path]::GetFullPath($dir).TrimEnd('\')
        $k = $full.ToLowerInvariant()
        if ($seen.ContainsKey($k)) { return }
        $seen[$k] = $true
        $list.Add($full)
    }
    foreach ($lib in Get-SteamLibraries) {
        try {
            $steamapps = [IO.Path]::Combine($lib, 'steamapps')
            $acf = [IO.Path]::Combine($steamapps, "appmanifest_$SteamAppId.acf")
            if ([IO.File]::Exists($acf)) {
                $dir = [regex]::Match([IO.File]::ReadAllText($acf), '"installdir"\s+"([^"]+)"').Groups[1].Value
                if ($dir) { & $add ([IO.Path]::Combine($steamapps, "common\$dir")) }
            }
            & $add ([IO.Path]::Combine($steamapps, "common\$SteamFolder"))
        } catch { }
    }
    foreach ($d in [IO.DriveInfo]::GetDrives()) {
        if ($d.DriveType -ne 'Fixed' -or -not $d.IsReady) { continue }
        foreach ($sub in 'GOG Galaxy\Games\Hollow Knight Silksong', 'Program Files (x86)\GOG Galaxy\Games\Hollow Knight Silksong',
            'Program Files\GOG Galaxy\Games\Hollow Knight Silksong', 'Games\Hollow Knight Silksong') {
            try { & $add ([IO.Path]::Combine($d.RootDirectory.FullName, $sub)) } catch { }
        }
    }
    # Steam 登记的排前面。
    return @($list | Sort-Object { if (Get-SteamManifest $_) { 0 } else { 1 } })
}

function Read-GameDir {
    Say '请把游戏文件夹的路径粘贴到下面（Steam 里右键游戏 → 管理 → 浏览本地文件，复制地址栏）：' `
        'Paste the game folder path (Steam: right click the game → Manage → Browse local files):'
    for ($i = 0; $i -lt 3; $i++) {
        $a = Read-Answer '游戏文件夹 / game folder'
        if ($null -eq $a) { break }
        $g = $a.Trim().Trim('"')
        try { if ([IO.File]::Exists($g) -and [IO.Path]::GetFileName($g) -eq $ExeName) { $g = [IO.Path]::GetDirectoryName($g) } } catch { }
        if (Test-GameDir $g) { return [IO.Path]::GetFullPath($g).TrimEnd('\') }
        Warn "这里没有 $ExeName，再试一次 / $ExeName not found there"
    }
    Fail '没有可用的游戏文件夹，什么都没改。' 'No game folder, nothing changed.'
}

function Find-Game {
    if ($GameDir) {
        $g = $GameDir.Trim().Trim('"')
        try { if ([IO.File]::Exists($g) -and [IO.Path]::GetFileName($g) -eq $ExeName) { $g = [IO.Path]::GetDirectoryName($g) } } catch { }
        if (Test-GameDir $g) { return [IO.Path]::GetFullPath($g).TrimEnd('\') }
        Fail "-GameDir 指的文件夹里没有 $ExeName：$g" "-GameDir does not contain $ExeName"
    }
    # 压缩包解压在某个游戏文件夹里面（游戏根目录，或者误解压进了 BepInEx\plugins）：就是这份游戏。
    $d = $PSScriptRoot
    while ($d) {
        if (Test-GameDir $d) {
            Say "安装包就在这份游戏的文件夹里，装到这里 / the package sits inside this game folder: $d" ''
            return [IO.Path]::GetFullPath($d).TrimEnd('\')
        }
        $parent = [IO.Path]::GetDirectoryName($d)
        if (-not $parent -or $parent -eq $d) { break }
        $d = $parent
    }
    $cands = @(Get-GameCandidates)
    if ($cands.Count -eq 1) { return $cands[0] }
    if ($cands.Count -eq 0) {
        if ($Yes) { Fail '没找到游戏文件夹，用 -GameDir 指定' 'game folder not found, pass -GameDir' }
        Say '没自动找到游戏。' 'Could not find the game.'
        return Read-GameDir
    }
    # 不止一份：列出来。Steam 登记的只有一份时，-Yes 就用它；要问的时候它是默认。
    $registered = @($cands | Where-Object { Get-SteamManifest $_ })
    Say '找到了不止一份游戏 / found more than one game folder:' ''
    for ($i = 0; $i -lt $cands.Count; $i++) { Write-Host ("  {0}. {1}（{2}）" -f ($i + 1), $cands[$i], (Describe-Game $cands[$i])) }
    if ($Yes) {
        if ($registered.Count -eq 1) {
            Warn "装到 Steam 登记的那份：$($registered[0])（要装别的用 -GameDir 指定）"
            return $registered[0]
        }
        Fail '找到了不止一份游戏，不知道装哪一份。用 -GameDir 指定。什么都没改。' 'More than one game folder found; pass -GameDir. Nothing changed.'
    }
    Say 'Steam 启动的是“Steam 登记的”那份（Steam 里右键游戏 → 管理 → 浏览本地文件可以确认）。' `
        'Steam launches the one "registered in Steam" (check with Steam: right click the game → Manage → Browse local files).'
    for ($t = 0; $t -lt 3; $t++) {
        $a = Read-Answer "装到哪一份？输入编号（直接回车 = 1；输入 0 自己粘贴路径）/ which one? number (Enter = 1, 0 = paste a path)"
        if ($null -eq $a) { break }
        $a = $a.Trim()
        if ($a -eq '') { return $cands[0] }
        if ($a -eq '0') { return Read-GameDir }
        $n = 0
        if ([int]::TryParse($a, [ref]$n) -and $n -ge 1 -and $n -le $cands.Count) { return $cands[$n - 1] }
        Warn '没有这个编号 / no such number'
    }
    Fail '没选游戏文件夹，什么都没改。' 'No game folder chosen, nothing changed.'
}

# ───────────────────────────── 下载和解包 ─────────────────────────────

$Work = Join-Path ([IO.Path]::GetTempPath()) ('godhome-install-' + [guid]::NewGuid().ToString('N'))

function Assert-PackageHash($pkg, [string]$zip) {
    if (-not $pkg.Sha256) { return }
    $actual = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    $expected = $pkg.Sha256.ToLowerInvariant()
    if ($actual -ne $expected) {
        Fail "$($pkg.Name) $($pkg.Version) 校验失败（SHA-256 不匹配）：期望 $expected，实际 $actual。文件可能损坏或被篡改。" `
             "SHA-256 mismatch for $($pkg.Name) $($pkg.Version): expected $expected, got $actual"
    }
}

function Get-PackageZip($pkg) {
    $file = "$($pkg.Ns)-$($pkg.Name)-$($pkg.Version).zip"
    # 先看玩家自己下好的：-PackageDir，或者放在安装脚本旁边（含 deps 子文件夹）。
    foreach ($dir in @($PackageDir, $PSScriptRoot, (Join-Path $PSScriptRoot 'deps')) | Where-Object { $_ }) {
        try { $p = [IO.Path]::Combine($dir, $file) } catch { continue }
        if ([IO.File]::Exists($p)) {
            Assert-PackageHash $pkg $p
            Ok "用本地的 / using local $file (SHA-256 OK)"
            return $p
        }
    }
    $url = "https://thunderstore.io/package/download/$($pkg.Ns)/$($pkg.Name)/$($pkg.Version)/"
    if ($NoDownload) { Fail "缺 $file（加了 -NoDownload，不联网）。去 $url 下载，放进 -PackageDir 指的文件夹或安装脚本旁边。" "missing $file (-NoDownload)" }
    New-Item -ItemType Directory -Force $Work | Out-Null
    $out = Join-Path $Work $file
    $part = "$out.part"
    Write-Host "  下载 / downloading $url"
    try { [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12 } catch { }
    $last = $null
    for ($try = 1; $try -le 3; $try++) {
        try {
            if (Test-Path -LiteralPath $part) { Remove-Item -LiteralPath $part -Force -ErrorAction SilentlyContinue }
            Invoke-WebRequest -Uri $url -OutFile $part -UseBasicParsing -TimeoutSec 600
            Assert-PackageHash $pkg $part
            Move-Item -LiteralPath $part -Destination $out -Force
            $last = $null
            break
        } catch {
            $last = $_.Exception.Message
            if (Test-Path -LiteralPath $part) { Remove-Item -LiteralPath $part -Force -ErrorAction SilentlyContinue }
            Warn "第 $try 次下载或校验失败 / download/verify attempt $try failed: $last"
            Start-Sleep -Seconds (2 * $try)
        }
    }
    if ($last) { Fail "下载失败：$url（$last）。可以用浏览器下载这个文件，放在安装脚本旁边再运行。" "download failed; download it in a browser and put it next to install.bat" }
    return $out
}

# 解包到临时文件夹，并核对 Thunderstore 的 manifest.json 是不是要的那个包、那个版本。
function Expand-Package($pkg, [string]$zip) {
    $dir = Join-Path $Work ("$($pkg.Name)-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
    New-Item -ItemType Directory -Force $dir | Out-Null
    $za = [IO.Compression.ZipFile]::OpenRead($zip)
    try {
        $root = [IO.Path]::GetFullPath($dir + '\')
        foreach ($e in $za.Entries) {
            $dst = [IO.Path]::GetFullPath((Join-Path $dir ($e.FullName -replace '/', '\')))
            if (-not $dst.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) { Fail "压缩包里有不安全的路径：$($e.FullName)" "unsafe path in zip" }
            if ($e.FullName.EndsWith('/') -or $e.FullName.EndsWith('\')) { New-Item -ItemType Directory -Force $dst | Out-Null; continue }
            New-Item -ItemType Directory -Force (Split-Path $dst) | Out-Null
            [IO.Compression.ZipFileExtensions]::ExtractToFile($e, $dst, $true)
        }
    } finally { $za.Dispose() }
    $mf = Join-Path $dir 'manifest.json'
    if (Test-Path -LiteralPath $mf) {
        $m = [IO.File]::ReadAllText($mf, [Text.Encoding]::UTF8) | ConvertFrom-Json
        if ($m.name -ne $pkg.Name -or $m.version_number -ne $pkg.Version) {
            Fail "下载到的包不对：要 $($pkg.Name) $($pkg.Version)，拿到 $($m.name) $($m.version_number)" "unexpected package"
        }
    } else {
        Fail "$zip 里没有 manifest.json，不像 Thunderstore 的包" "no manifest.json in the package"
    }
    return $dir
}

# 把 from 里的文件复制到 to（保持子文件夹）。-NoOverwrite 时已经有的文件不动，返回跳过的列表。
function Copy-Tree([string]$from, [string]$to, [switch]$NoOverwrite) {
    $skipped = @()
    $base = (Resolve-Path -LiteralPath $from).Path.TrimEnd('\')
    foreach ($f in Get-ChildItem -LiteralPath $from -Recurse -File -Force) {
        $rel = $f.FullName.Substring($base.Length + 1)
        $dst = Join-Path $to $rel
        if ($NoOverwrite -and (Test-Path -LiteralPath $dst)) { $skipped += $rel; continue }
        New-Item -ItemType Directory -Force (Split-Path $dst) | Out-Null
        Copy-Item -LiteralPath $f.FullName -Destination $dst -Force
    }
    return , $skipped
}

# ───────────────────────────── 已经装了什么 ─────────────────────────────

# 前置 DLL 的版本：同一个文件夹里有这个包自己的 Thunderstore manifest.json（名字对得上）就信它；不然看 DLL 的版本信息。
function Get-DllVersion([IO.FileInfo]$dll, [string]$pkgName) {
    $mf = Join-Path $dll.DirectoryName 'manifest.json'
    if (Test-Path -LiteralPath $mf) {
        try {
            $m = Get-Content -LiteralPath $mf -Raw -Encoding UTF8 | ConvertFrom-Json
            if ($m.name -eq $pkgName) { return [version]$m.version_number }
        } catch { }
    }
    foreach ($v in $dll.VersionInfo.ProductVersion, $dll.VersionInfo.FileVersion) {
        if ($v -match '^(\d+\.\d+\.\d+)') { try { return [version]$Matches[1] } catch { } }
    }
    return $null
}

function Find-Installed([string]$plugins, $pkg) {
    if (-not (Test-Path -LiteralPath $plugins)) { return @() }
    return @(Get-ChildItem -LiteralPath $plugins -Recurse -File -Filter $pkg.Dll -ErrorAction SilentlyContinue)
}

# 文件里有没有这串 ASCII（插件 GUID）。太大的文件不读。
function Test-FileHasAscii([string]$path, [string]$text) {
    try {
        if ((Get-Item -LiteralPath $path).Length -gt 64MB) { return $false }
        return [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($path)).Contains($text)
    } catch { return $false }
}

# 插件文件夹里所有织忆圣所：程序集名是 Godhome、里面有插件 GUID 的 DLL（改了文件名也认得；BepInEx 按插件 GUID 认，不看文件名）。
# 两样都要对上：只依赖织忆圣所的扩展插件（GUID 只出现在依赖声明里、程序集名不同）不会被当成副本（Codex 审查）。
function Get-GodhomeCopies([string]$plugins) {
    if (-not (Test-Path -LiteralPath $plugins)) { return @() }
    $out = @()
    foreach ($f in Get-ChildItem -LiteralPath $plugins -Recurse -File -Filter '*.dll' -Force -ErrorAction SilentlyContinue) {
        $name = $null
        try { $name = [Reflection.AssemblyName]::GetAssemblyName($f.FullName).Name } catch { }
        if ($name -ne 'Godhome') { continue }
        if (-not (Test-FileHasAscii $f.FullName $PluginGuid)) { continue }
        $out += [pscustomobject]@{ File = $f.FullName; Dir = $f.DirectoryName; Name = $f.Name; Version = (Get-GodhomeVersion $f.FullName) }
    }
    return $out
}

# 挪到备份文件夹（游戏的 BepInEx\Godhome-backup\<时间>\...，BepInEx 不读那里，卸载也不删），保持原来的相对路径。
function Move-Aside([string]$game, [string]$path, [string]$backup) {
    $dest = Join-Path $backup (Rel $game $path)
    New-Item -ItemType Directory -Force (Split-Path $dest) | Out-Null
    if (Test-Path -LiteralPath $path -PathType Container) {
        Invoke-Retry { [IO.Directory]::Move($path, $dest) }
    } else {
        Invoke-Retry { [IO.File]::Move($path, $dest) }
    }
    return $dest
}

# 模组管理器（r2modman、Thunderstore Mod Manager、Gale）的配置里也装着织忆圣所：从模组管理器启动游戏时用的是那一份。
function Find-ManagerCopies {
    $out = @()
    if (-not $env:APPDATA) { return $out }
    $patterns = @(
        (Join-Path $env:APPDATA 'r2modmanPlus-local\*\profiles\*\BepInEx\plugins'),
        (Join-Path $env:APPDATA 'Thunderstore Mod Manager\DataFolder\*\profiles\*\BepInEx\plugins'),
        (Join-Path $env:APPDATA 'com.kesomannen.gale\*\profiles\*\BepInEx\plugins')
    )
    foreach ($pat in $patterns) {
        foreach ($p in @(Get-Item -Path $pat -ErrorAction SilentlyContinue)) {
            if ($p.FullName -notmatch '(?i)silksong') { continue }
            foreach ($c in @(Get-GodhomeCopies $p.FullName)) { $out += $c }
        }
    }
    return $out
}

# ───────────────────────────── 安装 / 卸载 ─────────────────────────────

function Test-DoorstopConfig([string]$game) {
    $cfg = Join-Path $game 'doorstop_config.ini'
    if (-not (Test-Path -LiteralPath $cfg)) {
        Warn '缺少 doorstop_config.ini，BepInEx 可能无法随游戏启动 / doorstop_config.ini is missing; BepInEx may not load'
        return
    }
    $text = [IO.File]::ReadAllText($cfg, [Text.Encoding]::UTF8)
    if ($text -match '(?im)^\s*enabled\s*=\s*false\b') {
        Warn 'doorstop_config.ini 中 enabled = false，BepInEx 已被禁用；请改成 enabled = true / doorstop_config.ini has enabled=false'
    }
    if ($text -notmatch '(?i)BepInEx\.Preloader\.dll') {
        Warn 'doorstop_config.ini 的 target_assembly 未指向 BepInEx.Preloader.dll，请检查是否有其他加载器冲突 / doorstop_config.ini target_assembly does not point to BepInEx.Preloader.dll'
    }
}

# MelonLoader 的启动文件能用的名字（它自己的说明里列的）。
$MelonNames = @('version.dll', 'winhttp.dll', 'winmm.dll', 'dinput.dll', 'dinput8.dll', 'dsound.dll', 'd3d8.dll', 'd3d9.dll',
    'd3d10.dll', 'd3d11.dll', 'd3d12.dll', 'ddraw.dll', 'msacm32.dll')

# 文件里有没有这段文字（ASCII 或 UTF-16，不分大小写）。太大的不读。
function Test-FileHasText([string]$path, [string]$text) {
    try {
        if ((Get-Item -LiteralPath $path).Length -gt 64MB) { return $false }
        $b = [IO.File]::ReadAllBytes($path)
        $cmp = [StringComparison]::OrdinalIgnoreCase
        if ([Text.Encoding]::ASCII.GetString($b).IndexOf($text, $cmp) -ge 0) { return $true }
        if ([Text.Encoding]::Unicode.GetString($b).IndexOf($text, $cmp) -ge 0) { return $true }
        return ($b.Length -gt 1 -and [Text.Encoding]::Unicode.GetString($b, 1, $b.Length - 1).IndexOf($text, $cmp) -ge 0)
    } catch { return $false }
}

# 游戏文件夹里这个启动文件是谁的：melon = MelonLoader，doorstop = BepInEx 的（Unity Doorstop），other = 别的东西，unknown = 认不出来，none = 没有。
# 先看版本信息；没写版本信息的看文件里的文字。
function Get-ProxyOwner([string]$path) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { return 'none' }
    $v = (Get-Item -LiteralPath $path).VersionInfo
    $tag = "$($v.CompanyName) $($v.ProductName) $($v.FileDescription) $($v.InternalName) $($v.LegalCopyright)".Trim()
    if ($tag -match '(?i)MelonLoader|Lava Gang') { return 'melon' }
    if ($tag -match '(?i)doorstop|NeighTools|preloader for Unity') { return 'doorstop' }
    if (-not $tag -and (Test-FileHasText $path 'MelonLoader')) { return 'melon' }
    if (Test-FileHasText $path 'doorstop') { return 'doorstop' }
    if ($tag) { return 'other' }
    return 'unknown'
}

# 显示用：DLL 的产品名和版本。
function Get-DllLabel([string]$path) {
    $v = (Get-Item -LiteralPath $path).VersionInfo
    $label = "$($v.ProductName) $($v.FileVersion)".Trim()
    if (-not $label) { return '认不出是什么 / unknown' }
    return $label
}

# BepInEx 的启动文件在不在（winhttp.dll，也有人改名成 version.dll、winmm.dll）。MelonLoader 0.7 起也叫 winhttp.dll，解压进游戏时会把它盖掉。
# winhttp.dll 认不出是谁的时照旧当成 BepInEx 的：不把能用的说成没装好。
function Test-Loader([string]$game) {
    foreach ($n in 'winhttp.dll', 'version.dll', 'winmm.dll') {
        if ((Get-ProxyOwner (Join-Path $game $n)) -eq 'doorstop') { return $true }
    }
    return (Get-ProxyOwner (Join-Path $game 'winhttp.dll')) -eq 'unknown'
}

# 游戏文件夹里 MelonLoader 的启动文件。实测（MelonLoader 0.7.4，丝之歌 1.1.33404）：只要它在，不管叫 winhttp.dll、version.dll
# 还是 winmm.dll，也不管 BepInEx 的启动文件在不在，游戏都只启动 MelonLoader，BepInEx 和织忆圣所都不加载。
# 只认文件里确实写着 MelonLoader 的；别的工具（ReShade 的 dxgi.dll 之类）、只剩一个 MelonLoader 文件夹的都不算。
function Find-MelonLoader([string]$game) {
    $out = @()
    foreach ($n in $MelonNames) {
        $p = Join-Path $game $n
        if ((Get-ProxyOwner $p) -eq 'melon') { $out += Get-Item -LiteralPath $p -Force }
    }
    return $out
}
# BepInEx 5 已经装好了返回 $true，没装（或者启动文件 winhttp.dll 不是 BepInEx 的）返回 $false；装的是 6 或别的版本直接停（什么都没改）。
function Test-BepInEx([string]$game) {
    $core = Join-Path $game 'BepInEx\core\BepInEx.dll'
    $core6 = Join-Path $game 'BepInEx\core\BepInEx.Core.dll'
    $loader = Join-Path $game 'winhttp.dll'
    if (Test-Path -LiteralPath $core6) {
        Fail '检测到 BepInEx 6（BepInEx\core\BepInEx.Core.dll），这个模组需要纯净的 BepInEx 5。请先清理 BepInEx 6 文件后再运行安装。' `
             'BepInEx 6 detected (BepInEx\core\BepInEx.Core.dll); this mod requires clean BepInEx 5.'
    }
    if ((Test-Path -LiteralPath $core) -and (Test-Path -LiteralPath $loader)) {
        $v = (Get-Item -LiteralPath $core).VersionInfo.FileVersion
        if ($v -and -not $v.StartsWith('5.')) { Fail "游戏里装的是 BepInEx $v，这个模组要 BepInEx 5。" "BepInEx $v found, this mod needs BepInEx 5." }
        return (Test-Loader $game)
    }
    return $false
}

function Install-BepInEx([string]$game, [string]$zip) {
    Step 'BepInEx 5'
    $core = Join-Path $game 'BepInEx\core\BepInEx.dll'
    $loader = Join-Path $game 'winhttp.dll'
    if (-not $zip) {
        Ok "已经装了 / already installed (BepInEx $((Get-Item -LiteralPath $core).VersionInfo.FileVersion))"
        if ((Test-Path -LiteralPath $loader) -and -not (Test-Loader $game)) {
            Warn "但游戏文件夹里的 winhttp.dll 不是 BepInEx 的启动文件（$(Get-DllLabel $loader)），没换它：BepInEx 不会启动 / winhttp.dll is not BepInEx's loader; left as is"
        }
        Test-DoorstopConfig $game
        return
    }
    $dir = Expand-Package $BepInExPack $zip
    # 包里放游戏文件夹内容的那一层：有 winhttp.dll 和 BepInEx 文件夹的那个。
    $src = Get-ChildItem -LiteralPath $dir -Recurse -Filter 'winhttp.dll' -File | Select-Object -First 1 | ForEach-Object { $_.DirectoryName }
    if (-not $src -or -not (Test-Path -LiteralPath (Join-Path $src 'BepInEx'))) { Fail 'BepInExPack 的结构和预想的不一样，没装。' 'unexpected BepInExPack layout, nothing installed' }
    # 只加文件：已经有的不覆盖（例如别的工具留下的 winhttp.dll），并列出来。BepInEx 本来就在、只是启动文件没了的（被 MelonLoader 盖掉过），
    # 那二十来个原样留着的文件不用一个个列。
    $onlyLoader = (Test-Path -LiteralPath $core) -and -not (Test-Path -LiteralPath $loader)
    $skipped = Copy-Tree $src $game -NoOverwrite
    if ($onlyLoader -and (Test-Loader $game)) {
        Test-DoorstopConfig $game
        Ok "放回了 BepInEx 的启动文件 winhttp.dll，缺的别的文件也补上了，原有的没动 / restored BepInEx's loader winhttp.dll and any missing files; existing files kept (BepInEx $((Get-Item -LiteralPath $core).VersionInfo.FileVersion))"
        return
    }
    foreach ($s in $skipped) { Warn "已经有了，没覆盖 / kept existing: $s" }
    if (-not (Test-Path -LiteralPath $core)) { Fail 'BepInEx 没装上（BepInEx\core\BepInEx.dll 不在）。' 'BepInEx install failed' }
    Test-DoorstopConfig $game
    if (-not (Test-Loader $game)) {
        Warn "游戏文件夹里的 winhttp.dll 不是 BepInEx 的启动文件（$(Get-DllLabel $loader)），没换它：BepInEx 不会启动 / winhttp.dll is not BepInEx's loader; left as is"
        return
    }
    Ok "装好了 / installed BepInExPack_Silksong $($BepInExPack.Version)（第一次启动游戏会慢一点 / the first launch takes longer）"
}

# 前置插件现在怎样：已经有 ≥ 要的版本（哪一份都行，BepInEx 加载版本最高的）就不用装。
# plugins\Godhome 要整个换掉时（不是直接解压在游戏里），里面的不算（Codex 审查）。
$script:ReplacingGodhome = $true
function Get-PluginState([string]$game, $pkg) {
    $plugins = Join-Path $game 'BepInEx\plugins'
    $godhomeDir = Join-Path $plugins 'Godhome'
    $need = [version]$pkg.Version
    $old = @()
    foreach ($f in Find-Installed $plugins $pkg) {
        if ($script:ReplacingGodhome -and (Test-Under $f.FullName $godhomeDir)) { continue }
        $v = Get-DllVersion $f $pkg.Name
        $rel = Rel $game $f.FullName
        if ($v -and $v -ge $need) {
            return @{ Ok = $true; Where = $rel; Version = $v; Old = @() }
        }
        $old += "$rel（$(if ($v) { $v } else { '版本不明 / unknown version' })）"
    }
    return @{ Ok = $false; Old = $old }
}

# 把文件夹 $new 整个换到 $dst：旧的先挪到 $old，新的挪进去，失败就换回旧的。换回也失败时说清楚旧的在哪。
function Switch-Folder([string]$game, [string]$new, [string]$dst, [string]$old, [string]$what) {
    # 全新安装时 BepInEx\plugins 可能还不存在（BepInExPack 里没有这个空文件夹）：先建好，不然挪不进去。
    New-Item -ItemType Directory -Force (Split-Path $dst) | Out-Null
    $hadOld = Test-Path -LiteralPath $dst
    if ($hadOld) {
        try { Invoke-Retry { [IO.Directory]::Move($dst, $old) } }
        catch {
            Remove-Item -LiteralPath $new -Recurse -Force -ErrorAction SilentlyContinue
            Fail "旧的 $(Rel $game $dst) 挪不开：里面有文件被占用（游戏、资源管理器开着这个文件夹或在预览、杀毒软件正在扫描）。$what 没有改；关掉这些稍后再运行。（$($_.Exception.Message)）" `
                "Could not move the old $(Rel $game $dst) (a file in it is in use). $what was not changed; close what uses it and try again."
        }
    }
    try { Invoke-Retry { [IO.Directory]::Move($new, $dst) } }
    catch {
        $msg = $_.Exception.Message
        if ($hadOld) {
            try { Invoke-Retry { [IO.Directory]::Move($old, $dst) } }
            catch {
                Fail "新版本挪不进 $(Rel $game $dst)（$msg），旧版本也挪不回去了：旧版本完整地放在 $old，请手动把它挪回 $dst（文件夹名改回原来的）。" `
                    "Could not move the new version in, and could not put the old one back. The old version is complete at $old; move it back to $dst by hand."
            }
        }
        Fail "新版本挪不进 $(Rel $game $dst)（$msg），已经换回原来的。" "Could not move the new version in ($msg); the old one was put back."
    }
    return $hadOld
}

# 装前置：先在暂存区装好、核对，再整个换进去（失败换回旧的）。别处的旧副本留着不动（BepInEx 同一个插件只加载版本最高的，就是新装的这份）。
function Install-Plugin([string]$game, $pkg, $state, [string]$zip, [string]$backup) {
    Step "$($pkg.Name) $($pkg.Version)"
    if ($state.Ok) { Ok "已经装了 / already installed: $($state.Where) ($($state.Version))"; return }
    $plugins = Join-Path $game 'BepInEx\plugins'
    $name = "$($pkg.Ns)-$($pkg.Name)"
    $mine = Join-Path $plugins $name
    $dir = Expand-Package $pkg $zip
    $new = Join-Path $backup "new-$name"
    New-Item -ItemType Directory -Force $new | Out-Null
    # Thunderstore 包的常见结构：plugins\ 里是插件文件，patchers\ 是预加载补丁，BepInEx\ 是整个合并；根目录里的 dll 也是插件。
    # 模组管理器把根目录的 dll 和 plugins\ 里的东西装进同一个文件夹，这里照做。
    $copied = $false
    $patchers = @()
    if (Test-Path -LiteralPath (Join-Path $dir 'BepInEx')) {
        $sub = Join-Path $dir 'BepInEx\plugins'
        if (Test-Path -LiteralPath $sub) { [void](Copy-Tree $sub $new); $copied = $true }
        $sub = Join-Path $dir 'BepInEx\patchers'
        if (Test-Path -LiteralPath $sub) { $patchers += $sub; $copied = $true }
    }
    if (Test-Path -LiteralPath (Join-Path $dir 'plugins')) { [void](Copy-Tree (Join-Path $dir 'plugins') $new); $copied = $true }
    if (Test-Path -LiteralPath (Join-Path $dir 'patchers')) { $patchers += (Join-Path $dir 'patchers'); $copied = $true }
    # 根目录的 dll 不管有没有 plugins\ 都要复制：DataManager 1.2.2 的 dll 就在根目录，plugins\ 里只有 languages 语言文件。
    # 0.10.4–0.10.8 只在没有 plugins\ 时才复制根目录的 dll，全新安装时 DataManager 装不上（0.10.9 修好）。
    foreach ($f in Get-ChildItem -LiteralPath $dir -File -Filter *.dll) { Copy-Item -LiteralPath $f.FullName -Destination $new -Force; $copied = $true }
    if (-not $copied) { Fail "$($pkg.Name) 的包里没找到插件文件。" "no plugin files in the package" }
    # 留一份 manifest.json，下次运行认得出版本（和模组管理器的做法一样）。
    Copy-Item -LiteralPath (Join-Path $dir 'manifest.json') -Destination $new -Force
    if (-not (Test-Path -LiteralPath (Join-Path $new $pkg.Dll) -PathType Leaf)) {
        Fail "$($pkg.Name) 的插件文件不完整。" "incomplete plugin files for $($pkg.Name)"
    }
    $oldDir = Join-Path $backup "old-$name"
    $hadOld = Switch-Folder $game $new $mine $oldDir $pkg.Name
    foreach ($p in $patchers) { [void](Copy-Tree $p (Join-Path $game "BepInEx\patchers\$name")) }
    if ($hadOld) {
        # 旧文件夹里有新包没有的文件（别的东西放在这里）：整个留在备份里，不删（Codex 审查）。
        $mineBase = [IO.Path]::GetFullPath($mine).TrimEnd('\')
        $known = @(Get-ChildItem -LiteralPath $mine -Recurse -File -Force | ForEach-Object { $_.FullName.Substring($mineBase.Length + 1).Replace('\', '/') })
        $unknown = @(Get-UnknownFiles $oldDir $known)
        if ($unknown.Count -gt 0) {
            Warn "旧的 $(Rel $game $mine) 里有新版本没有的文件（$(($unknown | Select-Object -First 5) -join '、')），整个旧文件夹留在备份里：$(Rel $game $oldDir)"
        } else {
            try { Invoke-Retry { Remove-Item -LiteralPath $oldDir -Recurse -Force } }
            catch { Warn "旧版本留在备份里（不影响游戏）/ the old version stays in the backup folder: $(Rel $game $oldDir)" }
        }
    }
    Ok "装好了 / installed: BepInEx\plugins\$name"
    foreach ($o in $state.Old) {
        if (-not $o.StartsWith((Rel $game $mine) + '\', [StringComparison]::OrdinalIgnoreCase)) {
            Warn "别处还有一份旧的 / an older copy elsewhere: $o（没动；BepInEx 会用新装的这份 / left alone, BepInEx loads the newer one）"
        }
    }
}

# 把包里的织忆圣所整个换进游戏：复制到暂存区并核对 → 旧的整个挪开 → 新的挪进去；中途失败就换回旧的。
function Install-Godhome([string]$game, $pkg, [string]$backup) {
    Step "织忆圣所 / The Loom of Recollection $ModVersion"
    $plugins = Join-Path $game 'BepInEx\plugins'
    $dst = Join-Path $plugins 'Godhome'
    New-Item -ItemType Directory -Force $plugins | Out-Null
    if (Same-Path $PkgPlugin $dst) {
        # 压缩包直接解压在游戏文件夹里：文件已经按清单核对过（Assert-Package）。清单外多出来的：是织忆圣所的旧文件就挪到备份，
        # 不认识的（别的东西放在这里）留着并提醒。
        foreach ($x in $pkg.Extra) {
            # 文件夹里另一份织忆圣所 DLL（改了名的）：后面 Move-OtherCopies 处理。
            if (@(Get-GodhomeCopies $dst | Where-Object { Same-Path $_.File (Join-Path $dst ($x -replace '/', '\')) }).Count -gt 0) { continue }
            if (Test-GodhomeFileName ($x -replace '/', '\')) {
                [void](Move-Aside $game (Join-Path $dst ($x -replace '/', '\')) $backup)
                Warn "旧版本留下的文件挪到了备份 / leftover from an older version moved to the backup: $x"
            } else {
                Warn "BepInEx\plugins\Godhome 里有不是织忆圣所的文件，留着没动 / a file that is not part of the mod was left alone: $x"
            }
        }
        Ok "已经在游戏文件夹里了，文件和 $ModVersion 的清单一致 / already in place and matches the $ModVersion file list"
        return
    }
    $new = Join-Path $backup 'new-Godhome'
    $old = Join-Path $backup 'old-Godhome'
    New-Item -ItemType Directory -Force $new | Out-Null
    # 只复制清单里的文件。路径都在 Read-FileList 里查过；清单本身写一开始读到、核对过的那份（不重新从安装包里拷）。
    foreach ($rel in @($pkg.List.Files.Keys)) {
        $from = Join-Path $PkgPlugin ($rel -replace '/', '\')
        $to = Join-Path $new ($rel -replace '/', '\')
        if (-not (Test-Under $to $new) -or -not (Test-Under $from $PkgPlugin)) { Fail "文件清单里有不对的路径：$rel" "bad path in the file list: $rel" }
        New-Item -ItemType Directory -Force (Split-Path $to) | Out-Null
        Copy-Item -LiteralPath $from -Destination $to -Force
    }
    [IO.File]::WriteAllBytes((Join-Path $new $FileListName), $pkg.List.Bytes)
    $cmp = Compare-FileList $new $pkg.List
    if ($cmp.Bad.Count -gt 0) {
        Remove-Item -LiteralPath $new -Recurse -Force -ErrorAction SilentlyContinue
        Fail "复制到暂存区以后文件不对（$($cmp.Bad -join '、')），没动游戏里的旧版本。磁盘满了或者杀毒软件拦了？" 'copy verification failed; the old version was not touched'
    }
    $hadOld = Switch-Folder $game $new $dst $old '织忆圣所'
    if ($hadOld) {
        # 旧文件夹里有不认识的文件（玩家自己放的、改过的）：整个旧文件夹留在备份里，不删（Codex 审查）。
        $foreign = @(Get-UnknownFiles $old @($pkg.List.Files.Keys))
        if ($foreign.Count -gt 0) {
            Warn "旧的 BepInEx\plugins\Godhome 里有不是这一版织忆圣所的文件（$(($foreign | Select-Object -First 5) -join '、')），整个旧文件夹留在备份里：$(Rel $game $old)"
        } else {
            try { Invoke-Retry { Remove-Item -LiteralPath $old -Recurse -Force } }
            catch { Warn "旧版本没删掉，留在备份里（BepInEx 不读那里，不影响游戏）/ the old version stays in the backup folder: $(Rel $game $old)" }
        }
    }
    Ok "装好了 / installed: BepInEx\plugins\Godhome"
}

# 游戏里别处的织忆圣所副本：问了以后挪到备份（不删除）。只有织忆圣所文件的文件夹整个挪，混着别的东西的只挪那个 DLL。
function Move-OtherCopies([string]$game, [string]$backup, $pkg) {
    $plugins = Join-Path $game 'BepInEx\plugins'
    $dst = Join-Path $plugins 'Godhome'
    $mainDll = Join-Path $dst 'Godhome.dll'
    $meta = @('manifest.json', 'icon.png', 'README.md', 'README.txt', 'CHANGELOG.md')
    # 只豁免标准位置的 Godhome.dll 这一个文件：同一个文件夹里改了名的另一份也要处理（Codex 审查）。
    foreach ($c in @(Get-GodhomeCopies $plugins | Where-Object { -not (Same-Path $_.File $mainDll) })) {
        if (-not (Test-Path -LiteralPath $c.File)) { continue }
        $loose = (Same-Path $c.Dir $plugins) -or (Same-Path $c.Dir $dst)
        # 整个文件夹挪：里面只有这一份织忆圣所自己的文件（新清单里的名字、它自己的清单、说明文件、它的 DLL）。
        $whole = (-not $loose) -and (@(Get-UnknownFiles $c.Dir (@($pkg.List.Files.Keys) + $meta) @($c.Name)).Count -eq 0)
        $target = if ($whole) { $c.Dir } else { $c.File }
        Warn "游戏里别处还有一份织忆圣所 $(if ($c.Version) { $c.Version } else { '（版本读不出）' }) / another copy: $(Rel $game $target)"
        if (-not $whole) { Warn "  它和别的文件放在一起，只挪 $($c.Name) 这一个文件 / it shares the folder with other files: only $($c.Name) will be moved" }
        if (Ask '  挪到备份文件夹（不删除；两份同时在，游戏可能加载旧的）？/ move it to the backup folder (not deleted)?') {
            try {
                $to = Move-Aside $game $target $backup
                Ok "挪到了 / moved to $(Rel $game $to)"
            } catch {
                Warn "挪不动（$($_.Exception.Message)），请自己删掉或挪走 / could not move it; please remove it yourself"
            }
        } else {
            Warn '留着了；请自己删掉旧的那份 / kept; please remove the old copy yourself'
        }
    }
}

# 装完核对：Godhome 文件夹和清单一样；BepInEx 实际会加载的就是这个版本；前置都在。返回没装好的原因（空 = 都好）。
function Test-Result([string]$game, $pkg) {
    Step '核对 / verify'
    $problems = @()
    # BepInEx 自己得能启动：启动文件是它的，MelonLoader 不在（在的话游戏只启动 MelonLoader）。
    $loader = Join-Path $game 'winhttp.dll'
    if (-not (Test-Path -LiteralPath $loader)) {
        $problems += '游戏文件夹里没有 winhttp.dll（BepInEx 的启动文件）：BepInEx 不会启动'
    } elseif (-not (Test-Loader $game)) {
        $problems += "游戏文件夹里的 winhttp.dll 不是 BepInEx 的启动文件（$(Get-DllLabel $loader)）：BepInEx 不会启动，多半是装别的加载器时被盖掉了"
    }
    $cfg = Join-Path $game 'doorstop_config.ini'
    if ((Test-Path -LiteralPath $cfg) -and [IO.File]::ReadAllText($cfg, [Text.Encoding]::UTF8) -match '(?im)^\s*enabled\s*=\s*false\b') {
        $problems += 'doorstop_config.ini 里 enabled = false：BepInEx 被关掉了，不会启动。用记事本打开它，改成 enabled = true'
    }
    $melon = @(Find-MelonLoader $game)
    if ($melon.Count -gt 0) {
        $problems += "MelonLoader 还在（$(($melon | ForEach-Object Name) -join '、')）：它在的时候游戏不启动 BepInEx。再运行一次安装、选停用它，或者自己把这些文件挪出游戏文件夹"
    }
    $plugins = Join-Path $game 'BepInEx\plugins'
    $dst = Join-Path $plugins 'Godhome'
    $cmp = Compare-FileList $dst $pkg.List
    if ($cmp.Bad.Count -gt 0) { $problems += "BepInEx\plugins\Godhome 的文件和清单对不上：$($cmp.Bad -join '、')" }
    if ($cmp.Extra.Count -gt 0) { Warn "BepInEx\plugins\Godhome 里有清单外的文件 / extra files: $($cmp.Extra -join ', ')" }
    $want = [version]$ModVersion
    $mainDll = Join-Path $dst 'Godhome.dll'
    $listOnDisk = Join-Path $dst $FileListName
    if (-not (Test-Path -LiteralPath $listOnDisk) -or (Get-FileHash -LiteralPath $listOnDisk -Algorithm SHA256).Hash.ToLowerInvariant() -ne $pkg.List.Sha) {
        $problems += "BepInEx\plugins\Godhome\$FileListName 和安装包的清单不一样"
    }
    $copies = @(Get-GodhomeCopies $plugins)
    $mine = $copies | Where-Object { Same-Path $_.File $mainDll } | Select-Object -First 1
    if (-not $mine -or $mine.Version -ne $want) { $problems += "BepInEx\plugins\Godhome 里的织忆圣所版本是 $($mine.Version)，要 $ModVersion" }
    foreach ($c in $copies | Where-Object { -not (Same-Path $_.File $mainDll) }) {
        if (-not $c.Version) {
            $problems += "$(Rel $game $c.File) 也是织忆圣所，但读不出版本：游戏实际加载哪一份确定不了，请删掉或挪走它"
        } elseif ($c.Version -ge $want) {
            $problems += "$(Rel $game $c.File) 也是织忆圣所（$($c.Version)，同样新或更新）：游戏可能加载那一份，请删掉或挪走它"
        } else {
            Warn "旧副本还在（BepInEx 会跳过它，用 $ModVersion）/ an older copy is still there and will be skipped: $(Rel $game $c.File)（$($c.Version)）"
        }
    }
    foreach ($d in $Deps) {
        $s = Get-PluginState $game $d
        if ($s.Ok) { Ok "$($d.Name) $($s.Version)" } else { $problems += "$($d.Name) 缺失、文件不全或版本太旧（要 $($d.Version)）" }
    }
    if ($problems.Count -eq 0) {
        Ok "游戏会加载的织忆圣所 / the game will load: $ModVersion（BepInEx\plugins\Godhome，$($pkg.List.Files.Count) 个文件都核对过 / files verified）"
    }
    # 调用的地方套 @()（都好的时候什么都不输出）。
    return $problems
}

# 往游戏文件夹写得进去吗（Program Files 权限、Windows 安全中心的“受控文件夹访问”）。写不进去就停，什么都没改。
function Assert-Writable([string]$game) {
    $dir = Join-Path $game 'BepInEx'
    if (-not (Test-Path -LiteralPath $dir)) { $dir = $game }
    $t = Join-Path $dir ('.godhome-write-test-' + [guid]::NewGuid().ToString('N'))
    try {
        [IO.File]::WriteAllText($t, 'x')
        Remove-Item -LiteralPath $t -Force
    } catch {
        Fail "没法往游戏文件夹里写文件（$($_.Exception.Message)）。游戏装在 Program Files 里，或者 Windows 安全中心的“受控文件夹访问”拦住了 PowerShell。右键 install.bat →“以管理员身份运行”，或者在安全中心允许 PowerShell，再试一次。什么都没改。" `
            'Cannot write into the game folder. Run install.bat as administrator, or allow PowerShell in Windows Security (Controlled folder access). Nothing changed.'
    }
}

# 同一份游戏同一时间只让一个安装在改（双击了两次、两个版本的安装同时开着）。锁文件一直开着，进程结束（哪怕被关掉）系统就放开。
$script:LockStream = $null
$script:LockPath = $null
function Enter-InstallLock([string]$game) {
    $dir = Join-Path $game 'BepInEx'
    New-Item -ItemType Directory -Force $dir | Out-Null
    $script:LockPath = Join-Path $dir 'Godhome-install.lock'
    try {
        $script:LockStream = [IO.File]::Open($script:LockPath, [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
    } catch {
        $script:LockPath = $null
        Fail '另一个织忆圣所的安装（或卸载）正在改这份游戏：等它结束、关掉别的安装窗口再试。什么都没改。' 'Another Loom of Recollection installer is working on this game. Wait for it or close it, then try again. Nothing changed.'
    }
}
function Exit-InstallLock {
    if ($script:LockStream) {
        try { $script:LockStream.Dispose() } catch { }
        $script:LockStream = $null
        if ($script:LockPath) { Remove-Item -LiteralPath $script:LockPath -Force -ErrorAction SilentlyContinue }
    }
}

# ───────────────────────────── 主流程 ─────────────────────────────

$code = 0
$game = $null
$logTemp = Join-Path ([IO.Path]::GetTempPath()) "godhome-install-$Stamp.log"
$transcribing = $false
try { Start-Transcript -LiteralPath $logTemp -Force | Out-Null; $transcribing = $true } catch { }
try { $Host.UI.RawUI.WindowTitle = "织忆圣所 The Loom of Recollection $ModVersion" } catch { }
try {
    Write-Host "织忆圣所 The Loom of Recollection $ModVersion — $(if ($Uninstall) { '卸载 / uninstall' } else { '一键安装 / installer' })" -ForegroundColor Cyan
    Add-MissingDrives
    $pkg = $null
    if (-not $Uninstall) {
        if (-not (Test-Path -LiteralPath (Join-Path $PkgPlugin 'Godhome.dll'))) {
            Fail '这个文件夹里没有 BepInEx\plugins\Godhome\Godhome.dll。请先把整个压缩包解压出来，再运行 install.bat。' `
                'BepInEx\plugins\Godhome\Godhome.dll is missing next to this script. Extract the whole zip first.'
        }
        $pkg = Assert-Package
        Ok "安装包完整 / package verified: $ModVersion（$($pkg.List.Files.Count) 个文件 / files）"
    }
    $game = Find-Game
    Say "游戏文件夹 / game folder: $game" ''
    if (Get-Process -Name $ProcName -ErrorAction SilentlyContinue) {
        Fail '游戏正开着，先关掉游戏再运行。' 'The game is running. Close it first.'
    }

    if ($Uninstall) {
        # 卸载的每条删除路径都在锁里（Codex 审查）；拿到锁以后再看一次游戏开没开。没有 BepInEx 文件夹就没什么可卸的，不建。
        if (Test-Path -LiteralPath (Join-Path $game 'BepInEx')) { Enter-InstallLock $game }
        if (Get-Process -Name $ProcName -ErrorAction SilentlyContinue) { Fail '游戏正开着，先关掉游戏再运行。' 'The game is running. Close it first.' }
        $plugins = Join-Path $game 'BepInEx\plugins'
        $knownNames = @('Godhome', 'local-Godhome', 'passionsugar-Godhome')
        $autoDirs = @()
        $autoFull = @()
        foreach ($kn in $knownNames) {
            $kd = Join-Path $plugins $kn
            if (Test-Path -LiteralPath $kd) {
                $autoDirs += $kd
                $autoFull += [IO.Path]::GetFullPath($kd).TrimEnd('\')
            }
        }
        $looseFiles = @()
        $otherDirs = @()
        if (Test-Path -LiteralPath $plugins) {
            $pluginsFull = [IO.Path]::GetFullPath($plugins).TrimEnd('\')
            foreach ($f in Get-ChildItem -LiteralPath $plugins -Recurse -File -Filter 'Godhome.dll' -ErrorAction SilentlyContinue) {
                $d = $f.DirectoryName
                $dFull = [IO.Path]::GetFullPath($d).TrimEnd('\')
                $inAuto = $false
                foreach ($af in $autoFull) {
                    if ($dFull -ieq $af -or $dFull.StartsWith($af + '\', [StringComparison]::OrdinalIgnoreCase)) {
                        $inAuto = $true
                        break
                    }
                }
                if ($inAuto) { continue }
                if ($dFull -ieq $pluginsFull) {
                    $looseFiles += $f.FullName
                } elseif (-not ($otherDirs | Where-Object { ([IO.Path]::GetFullPath($_).TrimEnd('\')) -ieq $dFull })) {
                    $otherDirs += $d
                }
            }
        }
        $cacheDir = Join-Path $game 'BepInEx\cache\Godhome'
        $hasCache = Test-Path -LiteralPath $cacheDir
        if ($autoDirs.Count -eq 0 -and -not $hasCache -and $looseFiles.Count -eq 0 -and $otherDirs.Count -eq 0) {
            Say '没装织忆圣所，不用卸载。' 'Not installed.'
        } else {
            $cancelled = $false
            $removedAny = $false
            if ($autoDirs.Count -gt 0 -or $hasCache) {
                Say '将删除以下目录（存档不受影响）/ will remove (saves are not touched):' ''
                foreach ($t in $autoDirs) { Write-Host "  - $t" }
                if ($hasCache) { Write-Host "  - $cacheDir（缓存 / cache）" }
                if (Ask '确认卸载？/ uninstall now?') {
                    # 先把整个文件夹挪开再删：删不干净时，留下的也不在 plugins 里，不会被加载成半个模组。
                    $trash = Join-Path $game "BepInEx\Godhome-backup\uninstall-$Stamp"
                    foreach ($t in $autoDirs) {
                        if (-not (Test-Path -LiteralPath $t)) { continue }
                        $moved = $null
                        try { $moved = Move-Aside $game $t $trash } catch {
                            Fail "$(Rel $game $t) 挪不开（有文件被占用？），没删。关掉占用它的程序再试。（$($_.Exception.Message)）" 'a folder is in use; nothing was removed from it'
                        }
                        try { Invoke-Retry { Remove-Item -LiteralPath $moved -Recurse -Force } }
                        catch { Warn "没删干净，剩下的在 $(Rel $game $moved)（已经不在 plugins 里，不会被加载）" }
                    }
                    if ($hasCache) {
                        try { Invoke-Retry { Remove-Item -LiteralPath $cacheDir -Recurse -Force } }
                        catch { Warn "缓存没删干净（不影响游戏）：$(Rel $game $cacheDir)" }
                    }
                    if ((Test-Path -LiteralPath $trash) -and -not (Get-ChildItem -LiteralPath $trash -Recurse -File -Force -ErrorAction SilentlyContinue)) {
                        Remove-Item -LiteralPath $trash -Recurse -Force -ErrorAction SilentlyContinue
                    }
                    $removedAny = $true
                } else {
                    $cancelled = $true
                    Say '取消了，什么都没改。' 'Cancelled, nothing changed.'
                }
            }
            if (-not $cancelled) {
                foreach ($lf in $looseFiles) {
                    $relFile = $lf.Substring($game.Length).TrimStart('\')
                    Warn "在 BepInEx\plugins 根目录发现散落的 $relFile（不会删除 plugins 目录）/ loose $relFile in BepInEx\plugins (will never delete plugins folder)"
                    if (AskToDelete "  仅删掉这一个文件（$relFile）？/ delete only this file?") {
                        Remove-Item -LiteralPath $lf -Force
                        Ok "删掉了 / removed $relFile"
                        $removedAny = $true
                        Warn '若 BepInEx\plugins 根目录还有散落的 data / languages / music，请按需自行清理 / check for any loose data/languages/music files in BepInEx\plugins'
                    } else {
                        Warn "留着了：$relFile；不用请自己删掉 / kept: $relFile"
                    }
                }
                foreach ($od in $otherDirs) {
                    $relDir = $od.Substring($game.Length).TrimStart('\')
                    Warn "在非标准目录发现另一份 Godhome.dll：$relDir（可能混有其他文件，未自动删除）/ found Godhome.dll in non-standard folder: $relDir"
                    if (AskToDelete "  删掉这个目录（$relDir）？/ delete this folder?") {
                        Remove-Item -LiteralPath $od -Recurse -Force
                        Ok "删掉了 / removed $relDir"
                        $removedAny = $true
                    } else {
                        Warn "留着了：$relDir；确认无其他模组后再自行删掉 / kept: $relDir"
                    }
                }
                if ($removedAny) {
                    Ok '卸载了 / uninstalled'
                    Say '前置插件（DataManager 和 I18N）和 BepInEx 留着了，别的模组可能也在用；不要了可以删 BepInEx\plugins 里对应的文件夹。神居存档还在原来的槽里，不要了在游戏里删。' `
                        'Dependencies and BepInEx were kept. The Godhome save stays in its slot; delete it in game if you like.'
                    if (Test-Path -LiteralPath (Join-Path $game 'BepInEx\Godhome-backup')) {
                        Say "以前安装时挪开的旧文件还在 BepInEx\Godhome-backup（不要了可以删）。" 'Files moved aside by earlier installs are kept in BepInEx\Godhome-backup.'
                        foreach ($m in @(Get-ChildItem -LiteralPath (Join-Path $game 'BepInEx\Godhome-backup') -Directory -Filter 'MelonLoader-disabled' -Recurse -ErrorAction SilentlyContinue)) {
                            Say "  其中 $(Rel $game $m.FullName) 是安装时停用的 MelonLoader 启动文件：想再用 MelonLoader，把里面的文件挪回游戏文件夹。" `
                                "  $(Rel $game $m.FullName) holds the MelonLoader file(s) disabled by an install; move them back to use MelonLoader."
                        }
                    }
                }
            }
        }
    } else {
        # ── 1. 先只看，不改 ──
        $plugins = Join-Path $game 'BepInEx\plugins'
        # 压缩包直接解压在游戏里时 plugins\Godhome 不换，里面的前置照样算数。
        $script:ReplacingGodhome = -not (Same-Path $PkgPlugin (Join-Path $plugins 'Godhome'))
        $manifest = Get-SteamManifest $game
        if ($manifest -and $manifest.BuildId -and $manifest.BuildId -lt $MinGameBuild) {
            Warn "这份游戏的 Steam 版本（buildid $($manifest.BuildId)）比 $MinGameName 旧：这一版织忆圣所在旧游戏上加载不了。先在 Steam 里更新游戏；还在玩 1.0.30000 的请用织忆圣所 0.14.0。"
        }
        Assert-Writable $game
        $bepOk = Test-BepInEx $game
        $loader = Join-Path $game 'winhttp.dll'
        # BepInEx 装着，启动文件却被别的东西占了（多半是 MelonLoader 0.7 起的 winhttp.dll）。
        $loaderTaken = (-not $bepOk) -and (Test-Path -LiteralPath (Join-Path $game 'BepInEx\core\BepInEx.dll')) -and (Test-Path -LiteralPath $loader)
        $melon = @(Find-MelonLoader $game)
        $depStates = @{}
        foreach ($d in $Deps) { $depStates[$d.Name] = Get-PluginState $game $d }
        $current = Get-InstalledGodhome $game
        $want = [version]$ModVersion

        $plan = @()
        $plan += $(if ($bepOk) { 'BepInEx 5：已经装了 / already installed' }
            elseif ($loaderTaken) { "BepInEx 5：装了，但启动文件 winhttp.dll 不是它的（$(Get-DllLabel $loader)）/ installed, but winhttp.dll is not its loader" }
            else { "BepInEx 5：要装 BepInExPack_Silksong $($BepInExPack.Version) / will install" })
        foreach ($d in $Deps) {
            $s = $depStates[$d.Name]
            $plan += $(if ($s.Ok) { "$($d.Name)：已经有 $($s.Version) / already installed" } else { "$($d.Name)：要装 $($d.Version) / will install" })
        }
        $plan += $(if ($current) { "织忆圣所：$(if ($current.Version) { $current.Version } else { '版本读不出' }) → $ModVersion（$(Rel $game $current.Dir)）" } else { "织忆圣所：新装 $ModVersion / fresh install" })
        Say '' ''
        Say '要做的 / plan:' ''
        foreach ($p in $plan) { Write-Host "  - $p" }
        foreach ($m in @(Find-ManagerCopies)) {
            Warn "模组管理器的配置里也有一份织忆圣所 $($m.Version)：$($m.Dir)。从模组管理器启动游戏时用的是那一份，这里不会更新它，请在模组管理器里更新。"
        }
        # MelonLoader 在就加载不了：说清楚，问要不要停用（只挪它的启动文件，能挪回来）。
        $disableMelon = $false
        if ($melon.Count -gt 0) {
            $names = ($melon | ForEach-Object Name) -join '、'
            Write-Host ''
            Warn "这份游戏装了 MelonLoader（$names）。它和 BepInEx 不能同时用：只要它在，游戏就不启动 BepInEx，织忆圣所也不会出现（标题菜单里没有新模式）。"
            Warn "MelonLoader is installed ($names). While it is there the game does not start BepInEx, so this mod never loads."
            Say '  停用 = 只把上面的文件挪进备份文件夹；MelonLoader 文件夹和它的模组都不动。以后想用 MelonLoader，把文件挪回游戏文件夹就行（那时织忆圣所不加载）。' `
                '  Disabling only moves the file(s) above into the backup folder; MelonLoader and its mods stay. Move them back to use MelonLoader again.'
            $disableMelon = AskToMoveOther '  停用 MelonLoader？/ disable MelonLoader?'
            if (-not $disableMelon) {
                if ($Yes) { Warn '加了 -Yes，不替你停用 MelonLoader：照样装，但游戏不会加载织忆圣所。去掉 -Yes 再运行一次就会问你。/ MelonLoader is not disabled with -Yes; run again without it to be asked' }
                else { Warn '不停用：照样装，但游戏不会加载织忆圣所，最后会说没装好。/ kept: the mod will not load' }
            }
        }
        $downgradeOk = $false
        if ($current -and $current.Version -and $current.Version -gt $want) {
            Warn "游戏里的织忆圣所（$($current.Version)）比这个安装包（$ModVersion）新：继续就是降级。是不是运行了旧压缩包里的 install.bat？"
            if (-not (AskNo "  确定要换成 $ModVersion？/ downgrade to $ModVersion?")) { Say '取消了，什么都没改。' 'Cancelled, nothing changed.'; return }
            $downgradeOk = $true
        }
        if (-not (Ask '开始安装？/ install now?')) { Say '取消了，什么都没改。' 'Cancelled, nothing changed.'; return }

        # ── 2. 先把要下载的都下好：必需的拿不到就停，游戏文件夹还没动 ──
        $bepZip = $null
        # 启动文件被占时，只有那个文件是要停用的 MelonLoader 时才用得上 BepInExPack（别的东西的不动，也就不用下）。
        $freesLoader = $disableMelon -and @($melon | Where-Object { $_.Name -ieq 'winhttp.dll' }).Count -gt 0
        if (-not $bepOk -and (-not $loaderTaken -or $freesLoader)) { $bepZip = Get-PackageZip $BepInExPack }
        $depZips = @{}
        foreach ($d in $Deps) { if (-not $depStates[$d.Name].Ok) { $depZips[$d.Name] = Get-PackageZip $d } }

        # ── 3. 动手（同一份游戏同时只让一个安装在改；下载期间游戏可能被打开，再看一次）──
        Enter-InstallLock $game
        if (Get-Process -Name $ProcName -ErrorAction SilentlyContinue) {
            Fail '游戏正开着，先关掉游戏再运行。什么都没改。' 'The game is running. Close it first. Nothing changed.'
        }
        # 等锁、下载期间别的安装可能已经装了更新的版本：再看一次，变成降级就再问（Codex 审查）。
        $now = Get-InstalledGodhome $game
        if (-not $downgradeOk -and $now -and $now.Version -and $now.Version -gt $want) {
            Warn "刚才这段时间游戏里的织忆圣所变成了 $($now.Version)（比这个安装包 $ModVersion 新）：继续就是降级。"
            if (-not (AskNo "  确定要换成 $ModVersion？/ downgrade to $ModVersion?")) { Say '取消了，什么都没改。' 'Cancelled, nothing changed.'; return }
        }
        $backup = Join-Path $game "BepInEx\Godhome-backup\$Stamp"
        $melonMoved = @()
        try {
            if ($disableMelon) {
                Step 'MelonLoader'
                # 下载、等锁期间文件可能换过：动手前再认一次，只挪刚才问过、现在还是 MelonLoader 的。
                $asked = @($melon | ForEach-Object Name)
                foreach ($f in @(Find-MelonLoader $game | Where-Object { $asked -contains $_.Name })) {
                    $dest = Join-Path $backup "MelonLoader-disabled\$($f.Name)"
                    New-Item -ItemType Directory -Force (Split-Path $dest) | Out-Null
                    Invoke-Retry { [IO.File]::Move($f.FullName, $dest) }
                    $melonMoved += $dest
                    Ok "停用了 / disabled: $($f.Name) → $(Rel $game $dest)"
                }
            }
            Install-BepInEx $game $bepZip
        } catch {
            # BepInEx 没装上：把 MelonLoader 挪回去，不留下两个加载器都没有的游戏。
            foreach ($m in $melonMoved) {
                $back = Join-Path $game (Split-Path $m -Leaf)
                try {
                    if (Test-Path -LiteralPath $back) { Warn "MelonLoader 的 $(Split-Path $m -Leaf) 留在 $m / kept there"; continue }
                    [IO.File]::Move($m, $back)
                    Warn "没装完，MelonLoader 的 $(Split-Path $m -Leaf) 挪回去了 / moved back"
                } catch { Warn "MelonLoader 的 $(Split-Path $m -Leaf) 没能挪回去，它在 $m / could not be moved back" }
            }
            throw
        }
        foreach ($d in $Deps) { Install-Plugin $game $d $depStates[$d.Name] $depZips[$d.Name] $backup }
        Install-Godhome $game $pkg $backup
        Move-OtherCopies $game $backup $pkg
        # 备份文件夹是空的就删掉（连同空了的上一级 Godhome-backup）。
        foreach ($dir in $backup, (Split-Path $backup -Parent)) {
            if ((Test-Path -LiteralPath $dir) -and -not (Get-ChildItem -LiteralPath $dir -Recurse -File -Force -ErrorAction SilentlyContinue)) {
                Remove-Item -LiteralPath $dir -Recurse -Force -ErrorAction SilentlyContinue
            }
        }
        $problems = @(Test-Result $game $pkg)
        if (Test-Path -LiteralPath $backup) { Say "挪开的旧文件在 / moved files are kept in: $backup（确认没问题以后可以删掉 / delete it when you are happy）" '' }
        if ($problems.Count -gt 0) {
            Write-Host ''
            Write-Host "没装好：游戏现在不会加载织忆圣所 $ModVersion。/ Not ready: the game will not load $ModVersion." -ForegroundColor Red
            foreach ($p in $problems) { Write-Host "  - $p" -ForegroundColor Red }
            Write-Host '  处理完上面这些以后再运行一次。/ Fix the above and run it again.' -ForegroundColor Red
            $code = 1
        } else {
            Write-Host ''
            Write-Host "全部装好了：$ModVersion。/ All done: $ModVersion." -ForegroundColor Green
            Say '启动游戏 → 主菜单选一个空的存档槽 → “模式选择”里选「织忆圣所」。' 'Start the game → pick an empty save slot → choose "The Loom of Recollection".'
        }
        if ($melonMoved.Count -gt 0) {
            Say "MelonLoader 停用了：想再用它，把 $($melonMoved -join '、') 挪回游戏文件夹（那时织忆圣所不加载）。" `
                'MelonLoader is disabled; move the file(s) back into the game folder to use it again (this mod will then not load).'
        }
    }
}
catch {
    Write-Host ''
    Write-Host "出错了 / failed: $($_.Exception.Message)" -ForegroundColor Red
    Write-Host '没装完。织忆圣所要么还是原来那份、要么已经整个换成新版，不会只剩一半；解决上面的问题后重新运行就行。' -ForegroundColor Red
    Write-Host '  Not finished. The mod is either the old copy or the complete new one, never half of it; fix the problem above and run it again.' -ForegroundColor Red
    if ($game) { Write-Host "  安装记录 / log: $(Join-Path $game 'BepInEx\Godhome-install.log')" -ForegroundColor DarkGray }
    $code = 1
}
finally {
    Exit-InstallLock
    if (Test-Path -LiteralPath $Work) { Remove-Item -LiteralPath $Work -Recurse -Force -ErrorAction SilentlyContinue }
    if ($transcribing) {
        try { Stop-Transcript | Out-Null } catch { }
        # 安装记录放进游戏的 BepInEx 文件夹，报问题时可以附上。
        if ($game -and (Test-Path -LiteralPath (Join-Path $game 'BepInEx'))) {
            try { Copy-Item -LiteralPath $logTemp -Destination (Join-Path $game 'BepInEx\Godhome-install.log') -Force } catch { }
        }
    }
}
exit $code
