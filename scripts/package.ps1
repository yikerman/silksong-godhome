# [Godhome] 打一个能分享给别人的安装包（手动安装用的 zip）。只在本地生成，不上传到任何地方。
# Release 构建到临时文件夹（不碰游戏里装着的插件），按 BepInEx\plugins\Godhome\ 的结构放好，加上安装说明，压成
# builds\Godhome-LoomOfRecollection-<版本>.zip（builds\ 不进 git）。
# 用法：powershell -File scripts\package.ps1
. (Join-Path $PSScriptRoot 'env.ps1')
$ErrorActionPreference = 'Stop'
Set-Location $Godhome.Root

$stage = Join-Path ([IO.Path]::GetTempPath()) ('godhome_pkg_' + [guid]::NewGuid().ToString('N'))
$buildOut = Join-Path $stage 'build'
New-Item -ItemType Directory -Force $buildOut | Out-Null
try {
    "---- Release 构建 / release build"
    $csproj = Join-Path $Godhome.Root 'src/Godhome/Godhome.csproj'
    $log = dotnet build $csproj -c Release "-p:SilksongPluginsFolder=$buildOut" -v:minimal 2>&1
    $log | Select-String -Pattern 'error|个错误' | ForEach-Object { $_.Line }
    if ($LASTEXITCODE -ne 0) { throw "[Godhome] 构建失败 / build failed" }
    $built = Join-Path $buildOut 'local-Godhome'
    $dll = Join-Path $built 'Godhome.dll'
    if (-not (Test-Path $dll)) { throw "[Godhome] 没有构建出 $dll" }
    "---- 检查运行依赖 / check runtime dependencies"
    & (Join-Path $PSScriptRoot 'check-soft-deps.ps1') -Dll $dll
    $ver = (Get-Item $dll).VersionInfo.FileVersion -replace '^(\d+\.\d+\.\d+).*$', '$1'
    $commit = (git rev-parse --short HEAD).Trim()
    $dirty = [bool](git status --porcelain)

    "---- 组装 / assemble"
    $name = "Godhome-LoomOfRecollection-$ver"
    $root = Join-Path $stage $name
    $plug = Join-Path $root 'BepInEx/plugins/Godhome'
    New-Item -ItemType Directory -Force (Join-Path $plug 'data'), (Join-Path $plug 'languages'), (Join-Path $plug 'music') | Out-Null
    Copy-Item $dll $plug
    Copy-Item (Join-Path $built 'data/*.json') (Join-Path $plug 'data')
    Copy-Item (Join-Path $built 'languages/*.json') (Join-Path $plug 'languages')
    # 神居战斗音乐（GodhomeMusic 读 music/godhome.mp3）。
    Copy-Item (Join-Path $built 'music/*.mp3') (Join-Path $plug 'music')
    # 数据表、语言表、音乐和源码里的应该一模一样（构建时复制的就是它们）：两边的文件列表一样、每个文件的 hash 一样
    foreach ($pair in @(@('data', 'data', '*.json'), @('languages', 'src/Godhome/languages', '*.json'), @('music', 'src/Godhome/music', '*.mp3'))) {
        $d, $srcDir, $filter = $pair[0], (Join-Path $Godhome.Root $pair[1]), $pair[2]
        $src = @(Get-ChildItem $srcDir -Filter $filter -File | ForEach-Object Name | Sort-Object)
        $got = @(Get-ChildItem (Join-Path $plug $d) -Filter $filter -File | ForEach-Object Name | Sort-Object)
        if ($src.Count -eq 0) { throw "[Godhome] $srcDir 里没有 $filter" }
        if (($src -join '|') -ne ($got -join '|')) { throw "[Godhome] $d/ 的文件和构建出来的不一样：源码 / source [$($src -join ', ')]，包里 / package [$($got -join ', ')]" }
        foreach ($f in $src) {
            if ((Get-FileHash (Join-Path $srcDir $f)).Hash -ne (Get-FileHash (Join-Path (Join-Path $plug $d) $f)).Hash) { throw "[Godhome] $d/$f 和构建出来的不一样" }
        }
    }
    # 文件清单（0.21.1）：一键安装按它核对安装包和装好的文件。解压到装过旧版的文件夹、有文件没覆盖时，install.bat / install.sh 会停下来，
    # 而不是提示“装好了”却还是旧版（issue #13）。每行“sha256  相对路径”（小写、两个空格、正斜杠），第一行“# Godhome <版本>”。
    $plugFull = (Resolve-Path $plug).Path.TrimEnd('\', '/')
    $listLines = @("# Godhome $ver")
    Get-ChildItem $plugFull -Recurse -File | Sort-Object { $_.FullName.Substring($plugFull.Length + 1).Replace('\', '/') } | ForEach-Object {
        $listLines += ((Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' + $_.FullName.Substring($plugFull.Length + 1).Replace('\', '/'))
    }
    [IO.File]::WriteAllText((Join-Path $plug 'Godhome.files.sha256'), (($listLines -join "`n") + "`n"), (New-Object Text.UTF8Encoding $false))
    # 清单自己的 SHA-256 写进两个安装脚本（{FILELIST_SHA256}）：清单被截短、改过，安装前就认得出来（Codex 审查）。
    $listSha = (Get-FileHash (Join-Path $plug 'Godhome.files.sha256') -Algorithm SHA256).Hash.ToLowerInvariant()
    $readme = [IO.File]::ReadAllText((Join-Path $Godhome.Root 'packaging/安装说明.txt'), [Text.Encoding]::UTF8).Replace('{VERSION}', $ver)
    # 记事本也认 UTF-8 带 BOM；换行用 CRLF。
    [IO.File]::WriteAllText((Join-Path $root 'README.txt'), $readme.Replace("`r`n", "`n").Replace("`n", "`r`n"), (New-Object Text.UTF8Encoding $true))
    # 一键安装脚本（Windows 双击 install.bat / uninstall.bat；macOS 在终端运行 bash install.sh）。
    # .bat 用英文名：文件名和内容都是纯 ASCII，任何代码页的 cmd 和解压工具都不会弄乱。
    # PowerShell 5.1 读没有 BOM 的脚本会按系统代码页解析中文，这里强制写成 UTF-8 带 BOM、CRLF；.bat 用 CRLF、纯 ASCII。
    $inst = [IO.File]::ReadAllText((Join-Path $Godhome.Root 'packaging/install.ps1'), [Text.Encoding]::UTF8).Replace('{VERSION}', $ver).Replace('{FILELIST_SHA256}', $listSha)
    [IO.File]::WriteAllText((Join-Path $root 'install.ps1'), $inst.Replace("`r`n", "`n").Replace("`n", "`r`n"), (New-Object Text.UTF8Encoding $true))
    $bat = [IO.File]::ReadAllText((Join-Path $Godhome.Root 'packaging/install.bat'), [Text.Encoding]::ASCII)
    [IO.File]::WriteAllText((Join-Path $root 'install.bat'), $bat.Replace("`r`n", "`n").Replace("`n", "`r`n"), [Text.Encoding]::ASCII)
    $unbat = [IO.File]::ReadAllText((Join-Path $Godhome.Root 'packaging/uninstall.bat'), [Text.Encoding]::ASCII)
    [IO.File]::WriteAllText((Join-Path $root 'uninstall.bat'), $unbat.Replace("`r`n", "`n").Replace("`n", "`r`n"), [Text.Encoding]::ASCII)
    # macOS 安装脚本必须写成 UTF-8 无 BOM、LF 换行，否则 /bin/bash 会把 \r 或 BOM 当成语法错误。
    $instSh = [IO.File]::ReadAllText((Join-Path $Godhome.Root 'packaging/install.sh'), [Text.Encoding]::UTF8).Replace('{VERSION}', $ver).Replace('{FILELIST_SHA256}', $listSha)
    [IO.File]::WriteAllText((Join-Path $root 'install.sh'), $instSh.Replace("`r`n", "`n"), (New-Object Text.UTF8Encoding $false))
    # 修改记录（0.10.5 起；发布说明里提到它）。和 README.txt 一样写成 UTF-8 带 BOM、CRLF，记事本能直接看。
    $changes = [IO.File]::ReadAllText((Join-Path $Godhome.Root 'CHANGELOG.md'), [Text.Encoding]::UTF8)
    [IO.File]::WriteAllText((Join-Path $root 'CHANGELOG.md'), $changes.Replace("`r`n", "`n").Replace("`n", "`r`n"), (New-Object Text.UTF8Encoding $true))

    "---- 压缩 / zip"
    $outDir = Join-Path $Godhome.Root 'builds'
    New-Item -ItemType Directory -Force $outDir | Out-Null
    $zip = Join-Path $outDir "$name.zip"
    if (Test-Path $zip) { Remove-Item $zip }
    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    # 条目名一律用正斜杠：Windows PowerShell 5.1（.NET Framework）的 ZipFile.CreateFromDirectory 写的是反斜杠，
    # 别的解压工具、模组管理器会把它当成文件名的一部分。
    $rootNorm = (Resolve-Path $root).Path.TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
    $fs = [IO.File]::Open($zip, [IO.FileMode]::CreateNew)
    $za = New-Object IO.Compression.ZipArchive($fs, [IO.Compression.ZipArchiveMode]::Create)
    try {
        Get-ChildItem $rootNorm -Recurse -File | Sort-Object FullName | ForEach-Object {
            $rel = $_.FullName.Substring($rootNorm.Length + 1).Replace('\', '/')
            $entry = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($za, $_.FullName, $rel, [IO.Compression.CompressionLevel]::Optimal)
            if ($rel -eq 'install.sh' -and $entry.PSObject.Properties['ExternalAttributes']) {
                # 写入 Unix 0100755 权限位（高 16 位），macOS / Linux 解压后可直接运行 ./install.sh。
                $entry.ExternalAttributes = ([Convert]::ToInt32('100755', 8) -shl 16)
            }
        }
    }
    finally {
        $za.Dispose()
        $fs.Dispose()
    }

    # Windows 上 .NET ZipArchive 默认把 VersionMadeBy 高字节写成 0 (MS-DOS)，导致 macOS / Linux unzip 忽略 ExternalAttributes 的 Unix 0755 权限位。
    # 这里直接定位 ZIP 中央目录（Central Directory），把带 Unix 模式位（高 16 位非 0）条目的 host OS 字节修正为 3 (Unix)。
    $bytes = [IO.File]::ReadAllBytes($zip)
    $eocd = -1
    $minEocd = [Math]::Max(0, $bytes.Length - 65557)
    for ($pos = $bytes.Length - 22; $pos -ge $minEocd; $pos--) {
        if ($bytes[$pos] -eq 0x50 -and $bytes[$pos + 1] -eq 0x4B -and $bytes[$pos + 2] -eq 0x05 -and $bytes[$pos + 3] -eq 0x06) {
            $eocd = $pos; break
        }
    }
    if ($eocd -lt 0) { throw "[Godhome] ZIP 中央目录定位失败 / EOCD not found: $zip" }
    $entryCount = [BitConverter]::ToUInt16($bytes, $eocd + 10)
    $cdOffset = [BitConverter]::ToUInt32($bytes, $eocd + 16)
    $cur = [int]$cdOffset
    $patchedUnix = 0
    for ($idx = 0; $idx -lt $entryCount; $idx++) {
        if ($cur + 46 -gt $bytes.Length -or $bytes[$cur] -ne 0x50 -or $bytes[$cur + 1] -ne 0x4B -or $bytes[$cur + 2] -ne 0x01 -or $bytes[$cur + 3] -ne 0x02) {
            throw "[Godhome] ZIP 中央目录记录损坏 / invalid CD header at $cur"
        }
        $nameLen = [BitConverter]::ToUInt16($bytes, $cur + 28)
        $extraLen = [BitConverter]::ToUInt16($bytes, $cur + 30)
        $commentLen = [BitConverter]::ToUInt16($bytes, $cur + 32)
        $extAttr = [BitConverter]::ToUInt32($bytes, $cur + 38)
        if (($extAttr -band 0xFFFF0000) -ne 0) {
            $bytes[$cur + 5] = 3
            $patchedUnix++
        }
        $cur += 46 + $nameLen + $extraLen + $commentLen
    }
    if ($patchedUnix -gt 0) {
        [IO.File]::WriteAllBytes($zip, $bytes)
    }

    "zip: $zip"
    "version: $ver  commit: $commit$(if ($dirty) { '（工作区有未提交的改动 / dirty）' })"
    "sha256: " + (Get-FileHash $zip -Algorithm SHA256).Hash
    "size: " + (Get-Item $zip).Length
    "---- 内容 / contents"
    $z = [IO.Compression.ZipFile]::OpenRead($zip)
    try { $z.Entries | ForEach-Object { "{0,-60} {1,8}" -f $_.FullName, $_.Length } } finally { $z.Dispose() }
}
finally {
    Remove-Item -Recurse -Force $stage -ErrorAction SilentlyContinue
}
