#requires -Version 7.0
# Builds build\VmdToAnm.exe (converter), build\Measure.exe (contact check) and build\Songs.exe (song detection check). Needs only Windows' own C# compiler.
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force "$PSScriptRoot\build" | Out-Null
$core = 'Maths.cs', 'Vmd.cs', 'Rig.cs', 'Dancer.cs', 'Body.cs', 'Maid.cs'
foreach ($exe in @{ Name = 'VmdToAnm'; Src = 'Anm.cs', 'Program.cs' }, @{ Name = 'Measure'; Src = , 'test\Measure.cs' }, @{ Name = 'Songs'; Src = 'Library.cs', 'test\Songs.cs' }) {
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize+ /codepage:65001 /r:System.Xml.dll /r:System.Xml.Linq.dll "/out:$PSScriptRoot\build\$($exe.Name).exe" "/resource:$PSScriptRoot\Rig.txt,Rig.txt" @(($core + $exe.Src) | ForEach-Object { "$PSScriptRoot\$_" })
    if ($LASTEXITCODE) { throw 'Compile failed' }
}
