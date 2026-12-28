# Makes the signed files for a new version, ready to be added to a GitHub release. It puts nothing online.
# Before a release: raise Version in Directory.Build.props, update CHANGELOG.md, and set Repository in Core/Models.cs.
# The release needs the tag v<version>, all four files, and must not be marked as a pre-release, or nobody is offered it.
param([string]$Key = "$PSScriptRoot\..\..\AccessibleDex-signing-key\private-key.xml", [string]$Out = "$PSScriptRoot\..\publish\release")
$ErrorActionPreference = 'Stop'
$root = Resolve-Path "$PSScriptRoot\.."
if (-not (Test-Path $Key)) { throw "The signing key is not at $Key. Without it, nobody can be sent an update." }
$version = ([xml](Get-Content "$root\Directory.Build.props")).Project.PropertyGroup.Version
if (Test-Path $Out) { Remove-Item $Out -Recurse -Force }
& "$PSScriptRoot\publish.ps1" -To "$Out\app"
$core = [Text.Encoding]::Unicode.GetString([IO.File]::ReadAllBytes("$Out\app\AccessibleDex.Core.dll")) + [Text.Encoding]::Unicode.GetString([IO.File]::ReadAllBytes("$Out\app\AccessibleDex.Core.dll"), 1, (Get-Item "$Out\app\AccessibleDex.Core.dll").Length - 1)
if ($core.Contains('ACCESSIBLEDEX_TEST_FEED')) { throw 'This is a trial build. It must not be published.' }
dotnet run --project "$root\Tools\Release" -- pack "$Out\app" $version $Key "$root\Core\UpdatePublicKey.xml" $Out
if ($LASTEXITCODE) { throw 'Signing failed.' }
dotnet build "$root\Installer\Installer.csproj" -c Release "-p:Payload=$((Get-Item "$Out\*.zip").FullName)" -o "$Out\setup-part" --nologo -v q
if ($LASTEXITCODE) { throw 'The setup could not be built.' }
Move-Item "$Out\setup-part\AccessibleDex-Setup.exe" $Out
Remove-Item "$Out\setup-part", "$Out\app" -Recurse -Force
Get-ChildItem $Out | Select-Object Name, Length
