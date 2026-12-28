# The whole life of an installed copy, on a hidden desktop: setup, a pretend new version, setup again, uninstall.
# Uses its own key, its own folders for the app and the icons, and a folder as the download page. Run it with -Build first, then without.
param([string]$Work = "$env:LOCALAPPDATA\Temp\AccessibleDexSetup", [switch]$Build, [switch]$Inside)
$ErrorActionPreference = 'Stop'
$root = Resolve-Path "$PSScriptRoot\.."
$old = '0.1.0'; $new = '0.1.1'
if ($Build) {
    if (Test-Path $Work) { Remove-Item $Work -Recurse -Force }
    New-Item -ItemType Directory "$Work\feed" | Out-Null
    dotnet build "$root\Tools\Release" -v q --nologo
    $tool = "$root\Tools\Release\bin\Debug\net10.0\Release.dll"
    dotnet $tool key "$Work\key.xml" "$Work\public.xml"
    foreach ($version in $old, $new) {
        & "$PSScriptRoot\publish.ps1" -To "$Work\$version" -Version $version -More '-p:UpdateTest=true', "-p:UpdateKey=$Work\public.xml", '--artifacts-path', "$Work\build"
        dotnet $tool pack "$Work\$version" $version "$Work\key.xml" "$Work\public.xml" "$Work\feed"
        dotnet build "$root\Installer\Installer.csproj" -c Release "-p:Version=$version" "-p:Payload=$Work\feed\AccessibleDex-Windows-x64-$version.zip" -o "$Work\setup-$version" --nologo -v q
        if ($LASTEXITCODE) { throw 'The build failed.' }
    }
    dotnet $tool feed "$Work\feed" $new "## New in this trial`n- **Nothing** at all"
    return
}
if (-not $Inside) {
    . "$PSScriptRoot\hidden-desktop.ps1"
    $env:ACCESSIBLEDEX_TEST_FEED = "$Work\feed"
    Remove-Item "$Work\log.txt", "$Work\app", "$Work\icons" -Recurse -ErrorAction SilentlyContinue
    $problem = [Hidden]::Go("powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -Work `"$Work`" -Inside", 110000)
    if ($problem) { $problem }
    Get-Content "$Work\log.txt" -Encoding utf8
    return
}
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
# The setup runs on the older .NET. Its controls are read the way NVDA reads them.
Add-Type -ReferencedAssemblies Accessibility @'
using System; using System.Collections.Generic; using System.Runtime.InteropServices; using System.Text; using Accessibility;
public static class Msaa {
  delegate bool Each(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, Each each, IntPtr l);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageW(IntPtr h, int m, IntPtr w, StringBuilder t);
  [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(IntPtr h, uint id, ref Guid g, [MarshalAs(UnmanagedType.Interface)] out object o);
  static IAccessible Of(IntPtr h) { var g = new Guid("618736E0-3C3D-11CF-810C-00AA00389B71"); object o; AccessibleObjectFromWindow(h, 0xFFFFFFFC, ref g, out o); return (IAccessible)o; }
  [StructLayout(LayoutKind.Sequential)] struct Info { public int size, flags; public IntPtr active, focus, capture, menu, move, caret; public int l, t, r, b; }
  [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread, ref Info info);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  static string moves = "";
  // Writes down where the keyboard focus goes, which is what makes a screen reader speak.
  public static void Watch(IntPtr window) {
    uint pid, thread = GetWindowThreadProcessId(window, out pid); moves = "";
    var t = new System.Threading.Thread(() => { IntPtr last = IntPtr.Zero; for (int i = 0; i < 800; i++) { var info = new Info(); info.size = Marshal.SizeOf(typeof(Info)); if (GetGUIThreadInfo(thread, ref info) && info.focus != last) { last = info.focus; try { string text = Text(last); moves += " > " + (text.Length > 40 ? text.Substring(0, 40) : text); } catch { } } System.Threading.Thread.Sleep(15); } });
    t.IsBackground = true; t.Start();
  }
  public static string Moves() { System.Threading.Thread.Sleep(700); return moves.Replace("\r\n", " "); }
  static List<IntPtr> All(IntPtr window) { var all = new List<IntPtr>(); EnumChildWindows(window, (h, l) => { if (IsWindowVisible(h)) all.Add(h); return true; }, IntPtr.Zero); return all; }
  public static IntPtr Find(IntPtr window, string name) { return All(window).Find(h => Of(h).get_accName(0) == name); }
  public static string Text(IntPtr h) { var t = new StringBuilder(9000); SendMessageW(h, 0x000D, (IntPtr)9000, t); return t.ToString(); }
  // Roles: 42 text, 43 button, 44 check box, 48 progress bar. State 4 is focus.
  public static string Read(IntPtr window) { var text = ""; foreach (var h in All(window)) { var a = Of(h); if (!string.IsNullOrEmpty(a.get_accName(0))) text += "[" + a.get_accName(0) + ", role " + a.get_accRole(0) + ", key " + a.get_accKeyboardShortcut(0) + (((int)a.get_accState(0) & 4) != 0 ? ", FOCUS" : "") + "] "; } return text; }
}
'@
Add-Type -ReferencedAssemblies System.Drawing @'
using System; using System.Drawing; using System.Runtime.InteropServices;
public static class Win {
  [StructLayout(LayoutKind.Sequential)] struct R { public int L, T, Rr, B; }
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out R r);
  [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
  public static void Take(IntPtr h, string path) { R r; GetWindowRect(h, out r); using (var b = new Bitmap(r.Rr - r.L, r.B - r.T)) { using (var g = Graphics.FromImage(b)) { var dc = g.GetHdc(); PrintWindow(h, dc, 2); g.ReleaseHdc(dc); } b.Save(path); } }
}
'@
$A = [Windows.Automation.AutomationElement]; $T = [Windows.Automation.ControlType]
$watch = [Diagnostics.Stopwatch]::StartNew(); $app = "$Work\app"; $where = "`"/folder=$app`" `"/shortcuts=$Work\icons`""
$key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\AccessibleDex'
function Write-Line($text) { Add-Content "$Work\log.txt" ("{0,5:0.0}s {1}" -f $watch.Elapsed.TotalSeconds, $text) -Encoding utf8 }
function Find-Named($root, $name, $type) { $root.FindFirst('Descendants', (New-Object Windows.Automation.AndCondition (New-Object Windows.Automation.PropertyCondition $A::NameProperty, $name), (New-Object Windows.Automation.PropertyCondition $A::ControlTypeProperty, $type))) }
function Wait-Window($name, $seconds) { foreach ($try in 1..($seconds * 5)) { $found = Find-Named $A::RootElement $name $T::Window; if ($found) { Start-Sleep -Milliseconds 400; return $found }; Start-Sleep -Milliseconds 200 }; throw "No window called $name" }
function Send-Click($window, $name, $type = $T::Button) { $found = Find-Named $window $name $type; if (-not $found) { throw "Nothing called $name" }; [Win]::PostMessage([IntPtr]$found.Current.NativeWindowHandle, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null }
function Get-Value($window, $name) { (Find-Named $window $name $T::Edit).GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value -replace '\s+', ' ' }
function Get-Handle($window) { [IntPtr]$window.Current.NativeWindowHandle }
function Get-Words($window) { [Msaa]::Text([Msaa]::Find((Get-Handle $window), 'Information')) -replace '\s+', ' ' }
function Send-Press($window, $name) { $found = [Msaa]::Find((Get-Handle $window), $name); if ($found -eq [IntPtr]::Zero) { throw "Nothing called $name" }; [Win]::PostMessage($found, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null }
function Wait-Text($window, $text, $seconds) { foreach ($try in 1..($seconds * 5)) { $now = Get-Words $window; if ($now -like "*$text*") { return $now }; Start-Sleep -Milliseconds 200 }; throw "Never said $text, but $now" }
function Get-AppVersion { (Get-Item "$app\AccessibleDex.Core.dll").VersionInfo.FileVersion }
function Write-State($what) { Write-Line "$what. Files: $(@(Get-ChildItem $app -Recurse -File -ErrorAction SilentlyContinue | Where-Object FullName -notmatch '\\(User|Cache)\\').Count), kept: $((Get-ChildItem "$app\User", "$app\Cache" -Filter keep* -ErrorAction SilentlyContinue).Name -join ', '), icons: $((Get-ChildItem "$Work\icons" -Recurse -File -ErrorAction SilentlyContinue).FullName.Count), in Installed apps: $((Get-ItemProperty $key -ErrorAction SilentlyContinue).DisplayVersion)" }
function Close-Window($window) { [Win]::PostMessage((Get-Handle $window), 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null }
try {
    Start-Process "$Work\setup-$old\AccessibleDex-Setup.exe" $where
    $setup = Wait-Window "Set up Accessible Dex $old" 20
    Write-Line "Setup says: $(Get-Words $setup)"
    Write-Line "Controls: $([Msaa]::Read((Get-Handle $setup)))"
    [Win]::Take([IntPtr]$setup.Current.NativeWindowHandle, "$Work\setup.png")
    Send-Press $setup 'Put an icon on the desktop'
    [Msaa]::Watch((Get-Handle $setup))
    Send-Press $setup 'Install'
    Write-Line "Then: $(Wait-Text $setup 'is installed' 30)"
    Write-Line "Controls: $([Msaa]::Read((Get-Handle $setup)))"
    Write-Line "Focus went:$([Msaa]::Moves())"
    Write-State 'Installed'
    Send-Press $setup 'Open Accessible Dex'

    $offer = Wait-Window "Version $new is available" 20
    New-Item -ItemType Directory "$app\User", "$app\Cache" -Force | Out-Null
    Set-Content "$app\User\keep.txt" 'mine'; Set-Content "$app\Cache\keep.png" 'mine'; Set-Content "$app\my own file.txt" 'mine'
    Write-Line "Offered. Notes: $(Get-Value $offer 'What is new') Status: $(Get-Value $offer 'Status') Focus: $($A::FocusedElement.Current.Name)"
    Send-Click $offer 'Install and restart'
    Write-Line "Installing: $(Get-Value (Wait-Window 'Updating Accessible Dex' 30) 'Status')"
    foreach ($try in 1..150) { $main = Find-Named $A::RootElement 'Accessible Dex' $T::Window; if ($main -and (Get-AppVersion) -eq "$new.0") { break }; Start-Sleep -Milliseconds 200 }
    Start-Sleep 1
    Write-Line "Open again: $([bool]$main), version $(Get-AppVersion), said: $(Get-Value $main 'Status')"
    Write-Line "Files that differ from the new version: $(@(Get-ChildItem "$Work\$new" -File | Where-Object { (Get-FileHash $_.FullName).Hash -ne (Get-FileHash "$app\$($_.Name)").Hash }).Count)"
    Write-State 'Updated'
    Start-Process "$app\AccessibleDex.exe"; Start-Sleep 3
    Write-Line "Open copies after opening it twice: $(@(Get-Process AccessibleDex | Where-Object Path -like "$app\*").Count)"

    Start-Process "$Work\setup-$old\AccessibleDex-Setup.exe" $where
    $setup = Wait-Window "Set up Accessible Dex $old" 20
    Write-Line "Older setup says: $((Get-Words $setup).Substring(0, 120))"
    Close-Window $setup
    Start-Process "$Work\setup-$new\AccessibleDex-Setup.exe" $where
    $setup = Wait-Window "Set up Accessible Dex $new" 20
    Send-Press $setup 'Update'
    Write-Line "While the app is open: $(Wait-Text $setup 'is open' 10)"
    Close-Window $main; Start-Sleep 2
    Send-Press $setup 'Update'
    $null = Wait-Text $setup 'is installed' 30
    Close-Window $setup
    Write-State 'Setup again'

    Start-Process "$app\Uninstall.exe" "`"/shortcuts=$Work\icons`""
    $remove = Wait-Window 'Uninstall Accessible Dex' 20
    Write-Line "Uninstaller says: $(Get-Words $remove)"
    [Msaa]::Watch((Get-Handle $remove))
    Send-Press $remove 'Uninstall'
    Write-Line "Then: $(Wait-Text $remove 'has been removed' 20)"
    Write-Line "Focus went:$([Msaa]::Moves())"
    Close-Window $remove
    Write-State 'Removed'
    Write-Line "Left: $((Get-ChildItem $app -Recurse -File | ForEach-Object { $_.FullName.Substring($app.Length + 1) }) -join ', ')"
}
catch { Write-Line "FAILED $_ $($_.ScriptStackTrace)"; foreach ($w in $A::RootElement.FindAll('Children', [Windows.Automation.Condition]::TrueCondition)) { Write-Line "open: $($w.Current.Name)" } }
finally {
    Start-Sleep 1
    foreach ($left in Get-Process AccessibleDex, AccessibleDex-Setup, AccessibleDex-Uninstall -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$Work\*" -or $_.Path -like '*\AccessibleDex\Updates\*' -or $_.Path -like '*\AccessibleDex-Uninstall.exe' }) { Write-Line "Did not close: $($left.Path)"; $left.Kill() }
}
