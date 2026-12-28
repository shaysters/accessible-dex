namespace AccessibleDex;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if (UpdateWorker.Run(args)) return;
        // Two open copies would write over each other's marks.
        using var instance = SingleInstance.Open();
        if (instance == null) { MessageBox.Show($"{AppInfo.Name} is already open as administrator. Use that window, or close it first.", AppInfo.Name); return; }
        if (!instance.BecomePrimary()) return;
        var updates = AppUpdate.ForThisApp();
        if (!UpdateWorker.MayOpen(updates, Reopen.Normal)) return;
        var updated = updates.TakeResult();
        // The part that replaced the files may still be closing.
        _ = Task.Run(async () => { for (int turn = 0; turn < 20 && !updates.Clean(); turn++) await Task.Delay(500); });
        Installed.TellWindows();
        string user = Path.Combine(AppContext.BaseDirectory, "User");
        var settings = new JsonStore<Settings>(user, "Settings.json", new(), disposable: true);
        WindowsAppearance.Initialize(settings.Value.Appearance);
        var dex = DexUpdate.Load(user);
        using var player = new CryPlayer();
        using var window = new MainForm(new(dex, Descriptions.Load(), new Collection(user), settings, new Media(Path.Combine(AppContext.BaseDirectory, "Cache"), dex), player, Random.Shared, user, updates));
        instance.Listen(window);
        window.Start(updated);
        Application.Run(window);
    }
}
