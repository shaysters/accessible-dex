#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace AccessibleDex.Installer
{
    /// <summary>Puts the app in a folder and takes it out again. Only files on the app's own list are ever replaced or deleted.</summary>
    internal static class Work
    {
        internal const string Name = "Accessible Dex", AppFile = "AccessibleDex.exe", ListFile = "files.txt", RemoverFile = "Uninstall.exe";
        private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\AccessibleDex";

        internal static string Usual => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "AccessibleDex");
        internal static string Version => typeof(Work).Assembly.GetName().Version.ToString(3);

        /// <summary>The version in the folder, or null.</summary>
        internal static string Found(string folder)
        {
            string file = Path.Combine(folder, "AccessibleDex.dll");
            return File.Exists(file) && System.Version.TryParse(FileVersionInfo.GetVersionInfo(file).FileVersion, out var version) ? version.ToString(3) : null;
        }

        internal static bool IsOpen(string folder)
        {
            string file = Path.Combine(folder, AppFile);
            foreach (var process in Process.GetProcessesByName("AccessibleDex"))
                using (process)
                    try { if (string.Equals(process.MainModule.FileName, file, StringComparison.OrdinalIgnoreCase)) return true; }
                    catch (Exception error) when (error is System.ComponentModel.Win32Exception || error is InvalidOperationException) { }
            return false;
        }

        internal static void Install(Stream zip, string folder, Action<int> percent)
        {
            string fresh = folder + ".new", old = folder + ".old";
            Directory.CreateDirectory(folder);
            // A setup that was cut off may have left the earlier version there.
            if (Directory.Exists(old)) { foreach (string name in Files(old)) if (!File.Exists(Path.Combine(folder, name))) Move(old, folder, name); Directory.Delete(old, true); }
            if (Directory.Exists(fresh)) Directory.Delete(fresh, true);
            var away = new List<string>();
            var placed = new List<string>();
            try
            {
                using (var archive = new ZipArchive(zip, ZipArchiveMode.Read))
                {
                    long all = archive.Entries.Sum(entry => entry.Length), done = 0;
                    foreach (var entry in archive.Entries.Where(entry => entry.Name != ""))
                    {
                        string to = Inside(fresh, entry.FullName);
                        Directory.CreateDirectory(Path.GetDirectoryName(to));
                        entry.ExtractToFile(to);
                        done += entry.Length;
                        percent((int)(done * 95 / all));
                    }
                }
                var next = Files(fresh);
                foreach (string name in Listed(folder).Concat(next).Distinct(StringComparer.OrdinalIgnoreCase))
                    if (File.Exists(Path.Combine(folder, name))) { Move(folder, old, name); away.Add(name); }
                // What the updater noted about the earlier files no longer counts.
                foreach (string note in Directory.GetFiles(folder, ".onj-update*")) File.Delete(note);
                foreach (string name in next) { Move(fresh, folder, name); placed.Add(name); }
            }
            catch
            {
                foreach (string name in placed) File.Delete(Path.Combine(folder, name));
                foreach (string name in away) Move(old, folder, name);
                Quietly(() => Directory.Delete(fresh, true));
                Quietly(() => Directory.Delete(old, true));
                throw;
            }
            Quietly(() => Directory.Delete(fresh, true));
            Quietly(() => Directory.Delete(old, true));
            DropEmpty(folder);
            percent(100);
        }

        /// <summary>Icons and the entry in Installed apps. The app itself is in place by then, so trouble here is told and undoes nothing.</summary>
        /// <returns>What could not be made.</returns>
        internal static string[] Register(string folder, bool desktop, string shortcuts)
        {
            var missing = new List<string>();
            void Try(string what, Action make)
            {
                try { make(); }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is System.Security.SecurityException || error is COMException || error is InvalidCastException) { missing.Add(what); }
            }
            Try("the entry in Installed apps", () => Enter(folder));
            Try("the Start menu icon", () => Shortcut(StartMenu(shortcuts), folder));
            if (desktop) Try("the desktop icon", () => Shortcut(Desktop(shortcuts), folder));
            return missing.ToArray();
        }

        private static void Enter(string folder)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(Key))
            {
                key.SetValue("DisplayName", Name);
                key.SetValue("DisplayVersion", Version);
                key.SetValue("Publisher", "shaysters");
                key.SetValue("DisplayIcon", Path.Combine(folder, AppFile));
                key.SetValue("InstallLocation", folder);
                key.SetValue("UninstallString", "\"" + Path.Combine(folder, RemoverFile) + "\"");
                key.SetValue("NoModify", 1);
                key.SetValue("NoRepair", 1);
                key.SetValue("EstimatedSize", (int)(new DirectoryInfo(folder).GetFiles("*", SearchOption.AllDirectories).Sum(file => file.Length) / 1024));
            }
        }

        internal static bool IsOurs(string folder) => Listed(folder).Contains(AppFile, StringComparer.OrdinalIgnoreCase);

        internal static void Remove(string folder, bool everything, string shortcuts)
        {
            if (!IsOurs(folder)) throw new InvalidDataException(Name + " is not in this folder: " + folder);
            var names = Listed(folder);
            // The app first: if it cannot go, nothing else has been touched.
            File.Delete(Path.Combine(folder, AppFile));
            // The uninstaller and the list go last, so a second try is still possible and still knows what to remove.
            foreach (string name in names.Where(name => !new[] { ListFile, RemoverFile }.Contains(name, StringComparer.OrdinalIgnoreCase) && File.Exists(Inside(folder, name)))) File.Delete(Inside(folder, name));
            foreach (string note in Directory.GetFiles(folder, ".onj-update*")) File.Delete(note);
            foreach (string own in everything ? new[] { "Cache", "User" } : new[] { "Cache" })
                if (Directory.Exists(Path.Combine(folder, own))) Directory.Delete(Path.Combine(folder, own), true);
            File.Delete(Path.Combine(folder, RemoverFile));
            File.Delete(Path.Combine(folder, ListFile));
            DropEmpty(folder);
            if (!Directory.EnumerateFileSystemEntries(folder).Any()) Quietly(() => Directory.Delete(folder));

            bool registered;
            using (var key = Registry.CurrentUser.OpenSubKey(Key)) registered = string.Equals(key?.GetValue("InstallLocation") as string, folder, StringComparison.OrdinalIgnoreCase);
            // A copy that was only unzipped must not take the installed one's icons away.
            if (!registered) return;
            Registry.CurrentUser.DeleteSubKey(Key, false);
            File.Delete(StartMenu(shortcuts));
            File.Delete(Desktop(shortcuts));
            Quietly(() => Directory.Delete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AccessibleDex"), true));
        }

        private static string StartMenu(string instead) => Path.Combine(instead ?? Environment.GetFolderPath(Environment.SpecialFolder.Programs), Name + ".lnk");
        private static string Desktop(string instead) => Path.Combine(instead == null ? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) : Path.Combine(instead, "Desktop"), Name + ".lnk");

        internal static void Shortcut(string file, string folder)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            // The scripting way to make icons fails for user names with letters from another alphabet.
            var link = (IShellLinkW)new ShellLink();
            link.SetPath(Path.Combine(folder, AppFile));
            link.SetWorkingDirectory(folder);
            link.SetDescription("A Pokédex for blind and sighted people");
            ((System.Runtime.InteropServices.ComTypes.IPersistFile)link).Save(file, true);
            Marshal.ReleaseComObject(link);
        }

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] internal class ShellLink { }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        internal interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder file, int length, IntPtr data, uint flags);
            void GetIDList(out IntPtr list);
            void SetIDList(IntPtr list);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder text, int length);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder folder, int length);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string folder);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder text, int length);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string text);
            void GetHotkey(out short key);
            void SetHotkey(short key);
            void GetShowCmd(out int show);
            void SetShowCmd(int show);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder file, int length, out int index);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string file, int index);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string file, uint reserved);
            void Resolve(IntPtr window, uint flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
        }

        private static string[] Listed(string folder)
        {
            string list = Path.Combine(folder, ListFile);
            // User and Cache are never on the list. Should a damaged list name them, they still stay.
            return File.Exists(list) ? File.ReadAllLines(list).Where(name => name != "" && !IsKept(name)).Select(name => { Inside(folder, name); return name.Replace('/', '\\'); }).ToArray() : new string[0];
        }

        private static bool IsKept(string name) => new[] { "User", "Cache" }.Contains(name.Split('/', '\\')[0], StringComparer.OrdinalIgnoreCase);
        private static string[] Files(string folder) => Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Select(file => file.Substring(folder.Length + 1)).ToArray();

        private static string Inside(string folder, string name)
        {
            string full = Path.GetFullPath(Path.Combine(folder, name));
            return full.StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase) ? full : throw new InvalidDataException("This is not a file of the app: " + name);
        }

        private static void Move(string from, string to, string name)
        {
            string target = Path.Combine(to, name);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            File.Move(Path.Combine(from, name), target);
        }

        private static void DropEmpty(string folder)
        {
            foreach (string inner in Directory.GetDirectories(folder).Where(inner => !IsKept(Path.GetFileName(inner))))
            {
                DropEmpty(inner);
                if (!Directory.EnumerateFileSystemEntries(inner).Any()) Quietly(() => Directory.Delete(inner));
            }
        }

        private static void Quietly(Action action)
        {
            try { action(); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { }
        }
    }
}
