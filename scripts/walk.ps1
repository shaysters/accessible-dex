# Opens the built app on its own hidden desktop with a fresh copy, writes down what a screen reader would be told and takes pictures of the window.
# It never comes to the front, never gets the keyboard, never makes a sound and is always closed at the end.
param([string]$App = "$PSScriptRoot\..\publish\AccessibleDex", [string]$Work = "$env:LOCALAPPDATA\Temp\AccessibleDexWalk", [int]$Look = 1, [int]$Text = 0, [string]$Start = 'Bulbasaur', [switch]$Inside)
if (-not $Inside) {
    . "$PSScriptRoot\hidden-desktop.ps1"
    if (Test-Path $Work) { Remove-Item $Work -Recurse -Force -ErrorAction Stop }
    New-Item -ItemType Directory "$Work\User" | Out-Null
    Copy-Item "$App\*" $Work -Recurse -Exclude User, Cache
    $looks = 'System', 'Light', 'Dark'; $texts = 'Normal', 'Large', 'VeryLarge'
    [IO.File]::WriteAllText("$Work\User\Settings.json", "{`"Appearance`":`"$($looks[$Look])`",`"Text`":`"$($texts[$Text])`",`"CryOnOpen`":false,`"ClassicCries`":false,`"CryVolume`":0}")
    $problem = [Hidden]::Go("powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -Work `"$Work`" -Start `"$Start`" -Inside", 80000)
    if ($problem) { $problem }
    Get-Content "$Work\walk.txt" -Encoding utf8
    return
}
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type -ReferencedAssemblies System.Drawing @'
using System; using System.Drawing; using System.Runtime.InteropServices;
public static class Shot {
  [StructLayout(LayoutKind.Sequential)] struct R { public int L, T, Rr, B; }
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out R r);
  [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
  [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
  public static void Take(IntPtr h, string path) { R r; GetWindowRect(h, out r); using (var b = new Bitmap(r.Rr - r.L, r.B - r.T)) { using (var g = Graphics.FromImage(b)) { var dc = g.GetHdc(); PrintWindow(h, dc, 2); g.ReleaseHdc(dc); } b.Save(path); } }
}
'@
$A = [Windows.Automation.AutomationElement]; $log = "$Work\walk.txt"
function Write-Line($text) { Add-Content $log $text -Encoding utf8 }
function Get-Value($element) { $p = $null; if ($element.TryGetCurrentPattern([Windows.Automation.ValuePattern]::Pattern, [ref]$p)) { $p.Current.Value } }
function Write-Tree($element, $depth) {
    $now = $element.Current
    Write-Line ("{0}{1}: {2} [{3}{4}]" -f ('  ' * $depth), ($now.ControlType.ProgrammaticName -replace 'ControlType.'), $now.Name, $(if ($now.IsKeyboardFocusable) { 'focusable ' }), (Get-Value $element))
    $count = 0
    foreach ($child in $element.FindAll('Children', [Windows.Automation.Condition]::TrueCondition)) {
        if ($child.Current.ControlType.ProgrammaticName -match 'TitleBar|ScrollBar') { continue }
        if (++$count -gt 12) { Write-Line ('  ' * ($depth + 1) + '...'); break }
        Write-Tree $child ($depth + 1)
    }
}
function Get-Named($root, $name, $type) { $root.FindFirst('Descendants', (New-Object Windows.Automation.AndCondition (New-Object Windows.Automation.PropertyCondition $A::NameProperty, $name), (New-Object Windows.Automation.PropertyCondition $A::ControlTypeProperty, $type))) }
$running = Start-Process "$Work\AccessibleDex.exe" -PassThru
try {
    foreach ($try in 1..60) { $main = $A::RootElement.FindFirst('Children', (New-Object Windows.Automation.PropertyCondition $A::NameProperty, 'Accessible Dex')); if ($main) { break }; Start-Sleep -Milliseconds 250 }
    if (-not $main) { throw 'The window did not open' }
    $T = [Windows.Automation.ControlType]
    (Get-Named $main 'Search by name or number' $T::Edit).GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($Start)
    Start-Sleep 5
    Write-Tree $main 0
    [Shot]::Take([IntPtr]$main.Current.NativeWindowHandle, "$Work\main.png")
    # Asks for the cry at volume 0, so the way from download to player is really used.
    $cry = Get-Named $main 'Play cry' $T::Button
    [Shot]::PostMessage([IntPtr]$cry.Current.NativeWindowHandle, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
    Start-Sleep 4
    Write-Line "After the cry: $(Get-Value (Get-Named $main 'Status' $T::Edit)); kept: $((Get-ChildItem "$Work\Cache" -Recurse -File | ForEach-Object { $_.Directory.Name + '/' + $_.Name }) -join ', ')"
    $caught = Get-Named $main 'Caught' $T::CheckBox
    [Shot]::PostMessage([IntPtr]$caught.Current.NativeWindowHandle, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
    Start-Sleep 1
    Write-Line "After Caught: $(Get-Value (Get-Named $main 'Status' $T::Edit)); file: $(Get-Content "$Work\User\Collection.json")"
    Write-Line "Memory: $([int]((Get-Process -Id $running.Id).WorkingSet64 / 1MB)) MB"
}
catch { Write-Line "FAILED $_ $($_.ScriptStackTrace)" }
finally { if (-not $running.HasExited) { try { $main.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close() } catch { Write-Line "Close failed: $_" }; if (-not $running.WaitForExit(5000)) { Write-Line 'Did not close by itself'; $running.Kill() } else { Write-Line "Closed, code $($running.ExitCode)" } } }
