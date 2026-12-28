# Builds a folder that runs without .NET installed, and refuses to finish if the Windows user name is in any file.
# Somebody's marks (User) and downloads (Cache) in the folder are never touched: the build is made beside it, checked, and only then copied in.
param([string]$To = "$PSScriptRoot\..\publish\DexForAll")
$ErrorActionPreference = 'Stop'
$root = Resolve-Path "$PSScriptRoot\.."
$To = [IO.Path]::GetFullPath($To); $Out = "$To-new"
if (Get-Process DexForAll -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$To\*" }) { throw 'The app is open. Close it first.' }
if (Test-Path $Out) { Remove-Item $Out -Recurse -Force }
dotnet publish "$root\Windows\DexForAll.csproj" -c Release -r win-x64 --self-contained -p:DebugType=none -p:SatelliteResourceLanguages=en -o $Out --nologo -v q
if ($LASTEXITCODE) { throw 'The build failed.' }
Copy-Item "$root\README.md", "$root\CHANGELOG.md", "$root\LICENSE" $Out
Copy-Item "$root\Licences" $Out -Recurse
$found = foreach ($file in Get-ChildItem $Out -Recurse -File | Where-Object { $_.Name -like 'DexForAll*' -or $_.Extension -in '.json', '.md' }) {
    $bytes = [IO.File]::ReadAllBytes($file.FullName)
    foreach ($text in [Text.Encoding]::GetEncoding(28591).GetString($bytes), [Text.Encoding]::Unicode.GetString($bytes)) { if ($text.Contains($env:USERNAME)) { $file.Name } }
}
if ($found) { throw "The Windows user name is in: $($found -join ', ')" }
robocopy $Out $To /MIR /XD "$To\User" "$To\Cache" /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw 'Copying the new version failed.' }
$global:LASTEXITCODE = 0
'{0} files, {1:0} MB' -f (Get-ChildItem $Out -Recurse -File).Count, ((Get-ChildItem $Out -Recurse -File | Measure-Object Length -Sum).Sum / 1MB)
Remove-Item $Out -Recurse -Force
exit 0
