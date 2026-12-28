using System.IO.Compression;
using AccessibleDex.Installer;

namespace AccessibleDex;

public class SetupTests : IDisposable
{
    private readonly TempFolder temp = new();
    private string Folder => Path.Combine(temp.Path, "app");
    public void Dispose() => temp.Dispose();

    private static MemoryStream App(string version, params string[] more)
    {
        string[] names = ["AccessibleDex.exe", "Uninstall.exe", "Licences/one.txt", .. more];
        var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
            foreach (string name in (string[])[.. names, "files.txt"])
                using (var writer = new StreamWriter(archive.CreateEntry(name).Open()))
                    writer.Write(name == "files.txt" ? string.Join("\r\n", names.Append(name)).Replace('/', '\\') : version);
        zip.Position = 0;
        return zip;
    }

    private void Put(string name, string text = "mine") { string file = Path.Combine(Folder, name); Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file, text); }
    private string Files() => string.Join(" ", Directory.GetFiles(Folder, "*", SearchOption.AllDirectories).Select(file => file[(Folder.Length + 1)..].Replace('\\', '/') + "=" + (file.EndsWith("files.txt") ? "list" : File.ReadAllText(file))).Order(StringComparer.Ordinal));
    private void Install(Stream zip) => Work.Install(zip, Folder, _ => { });

    [Fact]
    public void ANewVersionReplacesTheOldAndKeepsWhatIsNotOurs()
    {
        Install(App("1", "old/gone.dll"));
        foreach (string name in new[] { "User/Collection.json", "Cache/1.png", "Licences/my note.txt" }) Put(name);
        Install(App("2"));
        Assert.Equal("AccessibleDex.exe=2 Cache/1.png=mine Licences/my note.txt=mine Licences/one.txt=2 Uninstall.exe=2 User/Collection.json=mine files.txt=list", Files());
        Assert.False(Directory.Exists(Path.Combine(Folder, "old")));
        Assert.Single(Directory.GetDirectories(temp.Path));
    }

    [Fact]
    public void AFileInUseLeavesTheOldVersionWhole()
    {
        Install(App("1"));
        Put("User/Collection.json");
        string before = Files();
        using (new FileStream(Path.Combine(Folder, "Uninstall.exe"), FileMode.Open, FileAccess.Read, FileShare.Read)) Assert.ThrowsAny<IOException>(() => Install(App("2")));
        Assert.Equal(before, Files());
        Install(App("2"));
        Assert.Contains("Uninstall.exe=2", Files());
    }

    [Fact]
    public void ADamagedSetupChangesNothing()
    {
        Install(App("1"));
        string before = Files();
        Assert.Throws<InvalidDataException>(() => Install(new MemoryStream(new byte[500])));
        Assert.Throws<InvalidDataException>(() => Install(App("2", "../outside.txt")));
        Assert.Equal(before, Files());
        Assert.Single(Directory.GetFileSystemEntries(temp.Path));
    }

    [Fact]
    public void ACutOffSetupIsPutRight()
    {
        Install(App("1", "User guide.txt"));
        Directory.CreateDirectory(Folder + ".old");
        File.Move(Path.Combine(Folder, "User guide.txt"), Path.Combine(Folder + ".old", "User guide.txt"));
        Directory.CreateDirectory(Folder + ".new");
        Install(App("2", "User guide.txt"));
        Assert.Equal("AccessibleDex.exe=2 Licences/one.txt=2 Uninstall.exe=2 User guide.txt=2 files.txt=list", Files());
    }

    [Theory]
    [InlineData(false, "User/Collection.json=mine my own.txt=mine")]
    [InlineData(true, "my own.txt=mine")]
    public void RemovingTakesOnlyWhatIsOurs(bool everything, string left)
    {
        Install(App("1"));
        foreach (string name in new[] { "User/Collection.json", "Cache/1.png", "my own.txt" }) Put(name);
        Work.Remove(Folder, everything, temp.Path);
        Assert.Equal(left, Files());
    }

    [Fact]
    public void RemovingEverythingTakesTheFolderToo()
    {
        Install(App("1"));
        Work.Remove(Folder, true, temp.Path);
        Assert.False(Directory.Exists(Folder));
    }

    [Fact]
    public void ARemovalThatFailedCanBeTriedAgain()
    {
        Install(App("1"));
        Put("User/Collection.json");
        using (new FileStream(Path.Combine(Folder, "Licences", "one.txt"), FileMode.Open, FileAccess.Read, FileShare.Read)) Assert.ThrowsAny<IOException>(() => Work.Remove(Folder, true, temp.Path));
        Assert.Contains("Uninstall.exe=1 User/Collection.json=mine files.txt=list", Files());
        Work.Remove(Folder, true, temp.Path);
        Assert.False(Directory.Exists(Folder));
    }

    [Fact]
    public void IconsWorkInFoldersWithAnyLetters() => Sta.Run((Desk _) =>
    {
        foreach (string name in new[] { "ピカチュウ の フォルダ", "Пикачу", "Zoë & Søn" })
        {
            string folder = Path.Combine(temp.Path, name), icon = Path.Combine(folder, "icons", "Accessible Dex.lnk");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "AccessibleDex.exe"), "");
            Work.Shortcut(icon, folder);
            var link = (Work.IShellLinkW)new Work.ShellLink();
            ((System.Runtime.InteropServices.ComTypes.IPersistFile)link).Load(icon, 0);
            var target = new System.Text.StringBuilder(500);
            link.GetPath(target, 500, 0, 0);
            Assert.EndsWith(Path.Combine(name, "AccessibleDex.exe"), target.ToString());
        }
    });

    [Fact]
    public void ADamagedListCannotReachOtherFiles()
    {
        Install(App("1"));
        Put("User/Collection.json");
        File.WriteAllText(Path.Combine(temp.Path, "outside.txt"), "mine");
        File.AppendAllText(Path.Combine(Folder, "files.txt"), "\r\nUser\\Collection.json");
        Work.Remove(Folder, false, temp.Path);
        Assert.Equal("User/Collection.json=mine", Files());
        Install(App("1"));
        File.AppendAllText(Path.Combine(Folder, "files.txt"), "\r\n..\\outside.txt");
        Assert.Throws<InvalidDataException>(() => Work.Remove(Folder, true, temp.Path));
        Assert.Contains("AccessibleDex.exe=1", Files());
        Assert.True(File.Exists(Path.Combine(temp.Path, "outside.txt")));
    }

    [Fact]
    public void AFolderWithoutTheAppIsLeftAlone()
    {
        Put("AccessibleDex.exe");
        Assert.Throws<InvalidDataException>(() => Work.Remove(Folder, true, temp.Path));
        Assert.Equal("AccessibleDex.exe=mine", Files());
    }
}
