#requires -Version 7.0
# Build one plugin against an installed game. Examples:
#   .\build.ps1 XmlConfigFix -Test       compile, then test on the game's Mono (game not started)
#   .\build.ps1 XmlConfigFix -Install    copy the DLL into BepInEx\plugins
#   .\build.ps1 XmlConfigFix -Pack       make dist\XmlConfigFix-<version>.zip for a release
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Name,
    [switch]$Test,
    [switch]$Install,
    [switch]$Pack,
    [string]$GameRoot = $env:COM3D2_ROOT
)
$ErrorActionPreference = 'Stop'
if (!$GameRoot -and (Test-Path -LiteralPath "$PSScriptRoot\game.path")) { $GameRoot = (Get-Content -LiteralPath "$PSScriptRoot\game.path" -Raw).Trim() }
if (!$GameRoot) { throw 'Where is COM3D2? Use -GameRoot, set COM3D2_ROOT, or write the folder into game.path.' }
if (!(Test-Path -LiteralPath "$GameRoot\COM3D2x64_Data\Managed")) { throw "COM3D2 not found at '$GameRoot'" }
$game = (Resolve-Path -LiteralPath $GameRoot).Path
# Patches for other people's plugins have a folder of their own; the name is enough for both
$dir = Join-Path $PSScriptRoot $Name
if (!(Test-Path -LiteralPath "$dir\plugin.psd1")) { $dir = Join-Path $PSScriptRoot "Patches\$Name" }
$spec = Import-PowerShellDataFile -LiteralPath "$dir\plugin.psd1"
# COM3D2.5 runs on Unity 2022, whose engine is split into many files
$new = Test-Path -LiteralPath "$game\COM3D2x64_Data\Managed\netstandard.dll"
$out = $new ? "$dir\build\com3d2.5" : "$dir\build"
$dll = "$out\$($spec.Dll)"
$names = @($spec.Refs)
if ($new) { $names += 'netstandard'; $names += (Get-ChildItem "$game\COM3D2x64_Data\Managed\UnityEngine.*Module.dll").BaseName }
$refs = @($names | ForEach-Object { "/r:$game\COM3D2x64_Data\Managed\$_.dll" }) + "/r:$game\BepinEx\core\BepInEx.dll", "/r:$game\BepinEx\core\0Harmony.dll"
# Another plugin of this folder that this one can talk to; build that one first
$refs += @($spec.Beside | Where-Object { $_ } | ForEach-Object { "/r:$PSScriptRoot\$_" })
New-Item -ItemType Directory -Force $out | Out-Null
if (($Install -or $Pack) -and (Test-Path -LiteralPath "$PSScriptRoot\tools\check.py")) {
    # One plugin's unfinished work does not hold up another; a release looks at everything
    $only = $Pack ? @() : @($Name)
    python -X utf8 "$PSScriptRoot\tools\check.py" @only
    if ($LASTEXITCODE) { throw 'Check failed' }
}

function Compile([string[]]$Options) {
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /noconfig /nostdlib /optimize+ /codepage:65001 /platform:x64 /nowarn:1685 @refs @Options
    if ($LASTEXITCODE) { throw 'Compile failed' }
}
$embed = $spec.Resources ? @($spec.Resources | ForEach-Object { "/resource:$dir\$_,$_" }) : @()
Compile (@('/target:library', "/out:$dll") + $embed + @($spec.Sources | ForEach-Object { "$dir\$_" }))
if ($Test) {
    Compile '/target:exe', "/out:$out\Check.exe", "/r:$dll", "/r:$game\BepinEx\core\Mono.Cecil.dll", "$dir\test\Check.cs"
    python "$PSScriptRoot\tools\mono.py" $Name --game $game --build $out
    if ($LASTEXITCODE) { throw 'Tests failed' }
}
if ($Install) {
    if (Get-Process COM3D2* -ErrorAction SilentlyContinue | Where-Object { !$_.Path -or $_.Path -like "$game\*" }) { throw 'Close COM3D2 first' }
    foreach ($file in $spec.Requires ? @($spec.Requires.Keys) : @()) {
        if ((Get-FileHash -LiteralPath "$game\$file").Hash -notin $spec.Requires[$file]) { throw "Unsupported version: $file" }
    }
    Copy-Item -LiteralPath $dll -Destination "$game\BepinEx\plugins" -Force
    Get-FileHash -LiteralPath "$game\BepinEx\plugins\$($spec.Dll)"
    if (Test-Path -LiteralPath "$PSScriptRoot\tools\versions.ps1") { & "$PSScriptRoot\tools\versions.ps1" -GameRoot $game }
}
if ($Pack) {
    Add-Type -LiteralPath "$game\BepinEx\core\Mono.Cecil.dll"
    $asm = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($dll)
    try {
        $version = $asm.MainModule.GetTypes().CustomAttributes |
            Where-Object { $_.AttributeType.FullName -eq 'BepInEx.BepInPlugin' } |
            ForEach-Object { $_.ConstructorArguments[2].Value } | Select-Object -First 1
    }
    finally { $asm.Dispose() }
    if (!$version) { throw 'No BepInPlugin version found' }
    $stage = "$out\package"
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse }
    New-Item -ItemType Directory -Force "$stage\BepInEx\plugins", "$PSScriptRoot\dist" | Out-Null
    Copy-Item -LiteralPath $dll -Destination "$stage\BepInEx\plugins"
    Copy-Item -LiteralPath "$dir\README.md" -Destination "$stage\$Name-README.md"
    Copy-Item -LiteralPath "$PSScriptRoot\LICENSE" -Destination "$stage\$Name-LICENSE.txt"
    $zip = "$PSScriptRoot\dist\$Name-$version.zip"
    Compress-Archive -Path "$stage\*" -DestinationPath $zip -Force
    Get-FileHash -LiteralPath $zip
}
