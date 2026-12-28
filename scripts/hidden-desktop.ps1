# Lets a script run on its own desktop, where nothing comes to the front or gets the keyboard.
Add-Type @'
using System; using System.Runtime.InteropServices;
public class Hidden {
  [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)] public struct SI { public int cb; public string r; public string desktop; public string title; public int x,y,w,h,cx,cy,fill,flags; public short show, r2; public IntPtr r3, i, o, e; }
  [StructLayout(LayoutKind.Sequential)] public struct PI { public IntPtr p, t; public int pid, tid; }
  [DllImport("user32.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern IntPtr CreateDesktopW(string n, IntPtr a, IntPtr b, int f, uint access, IntPtr s);
  [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern bool CreateProcessW(string a, System.Text.StringBuilder c, IntPtr pa, IntPtr ta, bool inh, uint fl, IntPtr env, string dir, ref SI si, out PI pi);
  [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
  public static string Go(string cmd, uint ms) {
    if (CreateDesktopW("accessibledex_test", IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero) == IntPtr.Zero) return "no desktop " + Marshal.GetLastWin32Error();
    SI si = new SI(); si.cb = Marshal.SizeOf(typeof(SI)); si.desktop = "WinSta0\\accessibledex_test"; PI pi;
    if (!CreateProcessW(null, new System.Text.StringBuilder(cmd), IntPtr.Zero, IntPtr.Zero, false, 0x08000000, IntPtr.Zero, null, ref si, out pi)) return "not started " + Marshal.GetLastWin32Error();
    return WaitForSingleObject(pi.p, ms) == 0 ? "" : "still running";
  }
}
'@
