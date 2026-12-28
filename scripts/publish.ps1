# Builds a folder that runs without .NET installed, and refuses to finish if the Windows user name is in any file.
# Somebody's marks (User) and downloads (Cache) in the folder are never touched: the build is made beside it, checked, and only then copied in.
param([string]$To = "$PSScriptRoot\..\publish\AccessibleDex", [string[]]$More = @(), [string]$Version)
$ErrorActionPreference = 'Stop'
$root = Resolve-Path "$PSScriptRoot\.."
$number = @(if ($Version) { "-p:Version=$Version" })
$To = [IO.Path]::GetFullPath($To); $Out = "$To-new"
if (Get-Process AccessibleDex -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$To\*" }) { throw 'The app is open. Close it first.' }
if (Test-Path $Out) { Remove-Item $Out -Recurse -Force }
dotnet publish "$root\Windows\AccessibleDex.csproj" -c Release -r win-x64 --self-contained -p:DebugType=none -p:SatelliteResourceLanguages=en -o $Out --nologo -v q @More @number
if ($LASTEXITCODE) { throw 'The build failed.' }
Copy-Item "$root\README.md", "$root\CHANGELOG.md", "$root\LICENSE" $Out
dotnet build "$root\Installer\Installer.csproj" -c Release -o "$Out\setup-part" --nologo -v q @number
if ($LASTEXITCODE) { throw 'The uninstaller could not be built.' }
Move-Item "$Out\setup-part\Uninstall.exe" $Out
Remove-Item "$Out\setup-part" -Recurse -Force
# The setup and the uninstaller only ever touch files on this list.
$names = @(Get-ChildItem $Out -Recurse -File | ForEach-Object { $_.FullName.Substring((Get-Item $Out).FullName.Length + 1) }) + 'files.txt'
[IO.File]::WriteAllLines("$Out\files.txt", $names)
$found = foreach ($file in Get-ChildItem $Out -Recurse -File | Where-Object { $_.Name -like 'AccessibleDex*' -or $_.Name -like 'Onj*' -or $_.Name -eq 'Uninstall.exe' -or $_.Name -eq 'files.txt' -or $_.Extension -in '.json', '.md' }) {
    $bytes = [IO.File]::ReadAllBytes($file.FullName)
    foreach ($text in [Text.Encoding]::GetEncoding(28591).GetString($bytes), [Text.Encoding]::Unicode.GetString($bytes)) { if ($text.Contains($env:USERNAME)) { $file.Name } }
}
if ($found) { throw "The Windows user name is in: $($found -join ', ')" }
robocopy $Out $To /MIR /XD "$To\User" "$To\Cache" /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw 'Copying the new version failed.' }
$global:LASTEXITCODE = 0
'{0} files, {1:0} MB' -f (Get-ChildItem $Out -Recurse -File).Count, ((Get-ChildItem $Out -Recurse -File | Measure-Object Length -Sum).Sum / 1MB)
Remove-Item $Out -Recurse -Force
