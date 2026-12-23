# 核对成品不依赖前作场景加载器，也没有内嵌前作场景资源。
# 用法：powershell -File scripts\check-soft-deps.ps1 -Dll <Godhome.dll> [-Cecil <Mono.Cecil.dll>]
param(
    [Parameter(Mandatory = $true)][string]$Dll,
    [string]$Cecil = ''
)
$ErrorActionPreference = 'Stop'

function Resolve-MonoCecil([string]$explicit) {
    if ($explicit) { return $explicit }
    . (Join-Path $PSScriptRoot 'env.ps1')
    $gameCecil = Join-Path $Godhome.Game 'BepInEx/core/Mono.Cecil.dll'
    if (Test-Path -LiteralPath $gameCecil) { return $gameCecil }

    # 没有安装游戏目录（如 CI 或无游戏环境）时，自动从 NuGet 全局包缓存找 Mono.Cecil.dll。
    $cache = $null
    try {
        $line = dotnet nuget locals global-packages --list 2>$null | Select-Object -First 1
        if ($LASTEXITCODE -eq 0 -and $line -match '^[^:]+:\s*(.+)$') { $cache = $Matches[1].Trim() }
    } catch { }
    $homeDir = if ($env:USERPROFILE) { $env:USERPROFILE } else { $HOME }
    if (-not $cache) { $cache = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $homeDir '.nuget/packages' } }

    $cecilRoot = Join-Path $cache 'mono.cecil'
    if (Test-Path -LiteralPath $cecilRoot) {
        $tfms = if ($PSVersionTable.PSEdition -eq 'Desktop') { @('net40', 'netstandard2.0') } else { @('netstandard2.0', 'net40') }
        $vers = Get-ChildItem -LiteralPath $cecilRoot -Directory | Sort-Object Name -Descending
        foreach ($v in $vers) {
            foreach ($tfm in $tfms) {
                $cand = Join-Path $v.FullName "lib/$tfm/Mono.Cecil.dll"
                if (Test-Path -LiteralPath $cand) { return $cand }
            }
        }
    }
    return $gameCecil
}

$Cecil = Resolve-MonoCecil $Cecil
if (-not (Test-Path -LiteralPath $Cecil)) { throw "[Godhome] 找不到 Mono.Cecil：$Cecil（请传 -Cecil 或先执行 dotnet restore）" }
Add-Type -Path $Cecil
$mod = [Mono.Cecil.ModuleDefinition]::ReadModule((Resolve-Path -LiteralPath $Dll).Path)
try {
    $legacy = @($mod.AssemblyReferences | Where-Object { $_.Name -match 'UnitySceneRepacker' })
    $bundles = @($mod.Resources | Where-Object { $_.Name -match '\.bundle(\.gz)?$' })
    if ($legacy.Count -or $bundles.Count) {
        throw "[Godhome] Unexpected scene dependencies or assets in $Dll / $($legacy.Name) $($bundles.Name)"
    }
    "Checked $($mod.AssemblyReferences.Count) assembly references and $($mod.Resources.Count) embedded resources."
} finally {
    $mod.Dispose()
}
