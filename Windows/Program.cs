namespace DexForAll;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        string user = Path.Combine(AppContext.BaseDirectory, "User");
        var settings = new JsonStore<Settings>(user, "Settings.json", new(), disposable: true);
        WindowsAppearance.Initialize(settings.Value.Appearance);
        var dex = DexUpdate.Load(user);
        using var player = new CryPlayer();
        using var window = new MainForm(new(dex, Descriptions.Load(), new Collection(user), settings, new Media(Path.Combine(AppContext.BaseDirectory, "Cache"), dex), player, Random.Shared, user));
        Application.Run(window);
    }
}
