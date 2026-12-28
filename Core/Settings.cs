namespace AccessibleDex;

internal enum AppearanceMode { System, Light, Dark }
internal enum TextSize { Normal, Large, VeryLarge }

internal sealed record Settings(AppearanceMode Appearance = AppearanceMode.System, TextSize Text = TextSize.Normal, bool CryOnOpen = false, bool ClassicCries = false, int CryVolume = 80,
    bool CheckUpdates = true, bool InstallUpdates = false, bool FindNewPokemon = true);
