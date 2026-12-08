#requires -Version 7.4
param(
    [Parameter(Mandatory)][string]$MoreWeaponsPath,
    [Parameter(Mandatory)][string]$GamePath,
    [Parameter(Mandatory)][string]$SmithboxPath,
    [string]$Destination = (Join-Path $PSScriptRoot 'MoreWeapons-Ready'),
    [string]$SeamlessDll,
    [string]$Savefile
)

$ErrorActionPreference = 'Stop'
$iroa = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot 'IroneyeRunOutofArrows')).Path
$weapons = (Resolve-Path -LiteralPath $MoreWeaponsPath).Path
$game = (Resolve-Path -LiteralPath $GamePath).Path
$smith = (Resolve-Path -LiteralPath $SmithboxPath).Path
$destinationFull = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
if (Test-Path -LiteralPath $destinationFull) { throw "Output already exists: $destinationFull" }
foreach ($source in $iroa, $weapons, $game, $smith) {
    if ($destinationFull.StartsWith($source.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw "Choose an output folder outside the input folders: $destinationFull"
    }
}
if ($SeamlessDll) {
    $SeamlessDll = (Resolve-Path -LiteralPath $SeamlessDll).Path
    if (!(Test-Path -LiteralPath $SeamlessDll -PathType Leaf)) { throw 'Select the Seamless Co-op DLL file.' }
}
$weaponsDll = Join-Path $weapons 'dll/custom_drop_fxrs.dll'
if (!(Test-Path -LiteralPath $weaponsDll -PathType Leaf)) { throw 'Select the MoreWeapons folder containing regulation.bin and dll/custom_drop_fxrs.dll.' }

function Assert-Hash([string]$path, [string]$expected, [string]$description) {
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $expected) {
        throw "Unexpected $description regulation.bin. This builder supports the unmodified 1.03.5 game data and the tested MoreWeapons v1.02 release."
    }
}
Assert-Hash (Join-Path $game 'regulation.bin') '876A3CA279A4561D0C69F81FE5E510C75C59AB9A8A201694F8CF4A42C91E0268' 'base game'
Assert-Hash (Join-Path $weapons 'regulation.bin') '8BF1356089B8A2252CA3D2DE1EB19749834D48175D079F161A71AAF647178EB5' 'MoreWeapons'

$shared = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($file in 'regulation.bin',
    'msg/engus/item_dlc01.msgbnd.dcx','msg/engus/menu_dlc01.msgbnd.dcx',
    'msg/thath/item_dlc01.msgbnd.dcx','msg/thath/menu_dlc01.msgbnd.dcx') {
    $null = $shared.Add($file)
}
$weaponsFiles = @(Get-ChildItem -LiteralPath $weapons -File -Recurse)
foreach ($file in $weaponsFiles) {
    $relative = [IO.Path]::GetRelativePath($weapons, $file.FullName).Replace('\', '/')
    if (!$shared.Contains($relative) -and (Test-Path -LiteralPath (Join-Path $iroa $relative))) {
        throw "Unexpected overlapping asset: $relative"
    }
}

$env:Path = "$game;$smith/x64;$smith;$env:Path"
$null = [Reflection.Assembly]::LoadFrom((Join-Path $smith 'ZstdNet.dll'))
$null = [Reflection.Assembly]::LoadFrom((Join-Path $smith 'Andre.SoulsFormats.dll'))
foreach ($helper in 'IroneyeFmg.cs','IroneyeParamMerge.cs') {
    Add-Type -Path (Join-Path $PSScriptRoot "compatibility/$helper")
}
$oodle = (Resolve-Path -LiteralPath (Join-Path $game 'oo2core_9_win64.dll')).Path
$oodleSource = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'compatibility/IroneyeOodle.cs') -Raw
Add-Type -TypeDefinition ($oodleSource.Replace('__IRONEYE_OODLE_DLL__', $oodle.Replace('"','""')))

function Get-ParamIndex($binder) {
    $index = @{}
    foreach ($entry in $binder.Files) { $index[[IO.Path]::GetFileNameWithoutExtension($entry.Name)] = $entry }
    $index
}

$base = [SoulsFormats.SFUtil]::DecryptNightreignRegulation((Join-Path $game 'regulation.bin'))
$ironParams = [SoulsFormats.SFUtil]::DecryptNightreignRegulation((Join-Path $iroa 'regulation.bin'))
$weaponsParams = [SoulsFormats.SFUtil]::DecryptNightreignRegulation((Join-Path $weapons 'regulation.bin'))
if ($base.Version -ne '10350000' -or $ironParams.Version -ne $base.Version -or $weaponsParams.Version -ne $base.Version) {
    throw 'The game, IROA, and MoreWeapons regulation versions differ.'
}
$baseIndex = Get-ParamIndex $base
$weaponsIndex = Get-ParamIndex $weaponsParams
foreach ($entry in $ironParams.Files) {
    $name = [IO.Path]::GetFileNameWithoutExtension($entry.Name)
    $original = $baseIndex[$name].Bytes.ToArray()
    $edited = $entry.Bytes.ToArray()
    if ([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($original)) -eq
        [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($edited))) { continue }
    $target = $weaponsIndex[$name]
    $target.Bytes = [Memory[byte]]::new([IroneyeParamMerge]::Merge($name, $original, $edited, $target.Bytes.ToArray()))
}
# MoreWeapons fires Fan Shot as two groups of four arrows. Use IROA's normal
# ammunition and Wound tags so the runtime follows the same projectile path.
$fanShotBullets = $weaponsIndex['Bullet']
$bulletBytes = $fanShotBullets.Bytes.ToArray()
foreach ($id in 20000080, 20000081) {
    [IroneyeParamMerge]::ReplaceInt32($bulletBytes, $id, 0x60, 0, 987610004)
}
$fanShotBullets.Bytes = [Memory[byte]]::new($bulletBytes)
$fanShotAttack = $weaponsIndex['AtkParam_Pc']
$attackBytes = $fanShotAttack.Bytes.ToArray()
[IroneyeParamMerge]::ReplaceInt32($attackBytes, 5000881, 0x18, -1, 987610050)
$fanShotAttack.Bytes = [Memory[byte]]::new($attackBytes)

$mergedMessages = @{}
foreach ($relative in $shared | Where-Object {$_ -like 'msg/*'}) {
    $source = [SoulsFormats.BND4]::Read([IroneyeOodle]::Unwrap([IO.File]::ReadAllBytes((Join-Path $iroa $relative))))
    $template = [IO.File]::ReadAllBytes((Join-Path $weapons $relative))
    $target = [SoulsFormats.BND4]::Read([IroneyeOodle]::Unwrap($template))
    $groups = if ($relative -like '*/item_*') { 10, 20, 24 } else { 32, 204 }
    foreach ($group in $groups) {
        $from = $source.Files | Where-Object ID -eq $group
        $to = $target.Files | Where-Object ID -eq $group
        if (!$from -or !$to -or $from.Name -ne $to.Name) { throw "Missing message table $relative group $group" }
        $additions = [IroneyeFmg]::Read($from.Bytes.ToArray())
        $messages = [IroneyeFmg]::Read($to.Bytes.ToArray())
        $ids = switch ($group) {
            32 { @(98763) + @(987610101..987610200) }
            204 { 98766 }
            default { 98762, 98764 }
        }
        foreach ($id in $ids) {
            if (!$additions.ContainsKey($id)) { throw "Missing IROA text $id in $relative" }
            if ($messages.ContainsKey($id) -and $messages[$id] -ne $additions[$id]) {
                throw "Overlapping text $id in $relative"
            }
            $messages[$id] = $additions[$id]
        }
        $to.Bytes = [Memory[byte]]::new([IroneyeFmg]::Write($to.Bytes.ToArray(), $messages))
    }
    $mergedMessages[$relative] = [IroneyeOodle]::Pack($target.Write([SoulsFormats.DCX+Type]::None), $template)
}

$null = New-Item -ItemType Directory -Path $destinationFull
$ironOutput = Join-Path $destinationFull 'IroneyeRunOutofArrows'
$view = Join-Path $destinationFull 'MoreWeapons-Assets'
Copy-Item -LiteralPath $iroa -Destination $ironOutput -Recurse
$null = New-Item -ItemType Directory -Path $view
$regulation = Join-Path $ironOutput 'regulation.bin'
[SoulsFormats.SFUtil]::EncryptNightreignRegulation($regulation, $weaponsParams, $weaponsParams.Compression)
$check = [SoulsFormats.SFUtil]::DecryptNightreignRegulation($regulation)
if ($check.Version -ne $weaponsParams.Version -or $check.Files.Count -ne $weaponsParams.Files.Count) {
    throw 'Merged regulation did not round-trip.'
}
foreach ($relative in $mergedMessages.Keys) {
    [IO.File]::WriteAllBytes((Join-Path $ironOutput $relative), $mergedMessages[$relative])
}
$linked = 0
$copied = 0
foreach ($file in $weaponsFiles) {
    $relative = [IO.Path]::GetRelativePath($weapons, $file.FullName).Replace('\', '/')
    if ($shared.Contains($relative)) { continue }
    $out = Join-Path $view $relative
    $null = New-Item -ItemType Directory -Force -Path (Split-Path -Parent $out)
    try {
        $null = New-Item -ItemType HardLink -Path $out -Target $file.FullName
        $linked++
    } catch {
        Copy-Item -LiteralPath $file.FullName -Destination $out
        $copied++
    }
}

function TomlString([string]$value) {
    ConvertTo-Json -InputObject ($value.Replace('\','/')) -Compress
}
$profile = @('profileVersion = "v1"', 'start_online = false')
if ($Savefile) {
    if ($Savefile -match '[/\\]' -or $Savefile -eq '.' -or $Savefile -eq '..') { throw 'Savefile must be a filename.' }
    $profile += "savefile = $(TomlString $Savefile)"
}
$profile += @'

[[supports]]
game = "nightreign"

[[packages]]
id = "MoreWeapons"
path = "MoreWeapons-Assets"

[[packages]]
id = "IroneyeRunOutofArrows"
path = "IroneyeRunOutofArrows"
'@
$natives = @'

[[natives]]
path = "IroneyeRunOutofArrows/natives/IroneyeNativeHudRenderer.dll"
load_early = true

[[natives]]
path = "MoreWeapons-Assets/dll/custom_drop_fxrs.dll"

[[natives]]
path = "IroneyeRunOutofArrows/natives/IroneyeRework.dll"
'@
$me3 = Join-Path $destinationFull 'IroneyeRunOutofArrows-MoreWeapons.me3'
($profile + $natives) | Set-Content -LiteralPath $me3 -Encoding utf8
Write-Host "Ready: $me3"
if ($SeamlessDll) {
    $coop = $profile + @('', '[[natives]]', "path = $(TomlString $SeamlessDll)", 'load_early = true') + $natives
    $coopProfile = Join-Path $destinationFull 'IroneyeRunOutofArrows-MoreWeapons-SeamlessCoop.me3'
    $coop | Set-Content -LiteralPath $coopProfile -Encoding utf8
    Write-Host "Ready: $coopProfile"
}
Write-Host "MoreWeapons assets reused locally: $linked linked, $copied copied."
