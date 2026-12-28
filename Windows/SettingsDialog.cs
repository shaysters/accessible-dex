namespace DexForAll;

internal sealed class SettingsDialog : ChoiceDialog
{
    internal readonly ComboBox Look = Combo("System setting", "Light", "Dark"), Words = Combo("Normal", "Large", "Very large");
    internal readonly CheckBox CryOnOpen = Ui.Check("&Play the cry when I stop on a Pokémon"), Classic = Ui.Check("Use the &older cries where there are any");
    internal readonly NumericUpDown Volume = new() { AccessibleName = "Cry volume, percent", Minimum = 0, Maximum = 100, Increment = 10, Width = 80 };

    internal SettingsDialog(Settings now) : base("Settings", new(480, 330))
    {
        Look.AccessibleName = "Colours";
        Words.AccessibleName = "Text size";
        Look.SelectedIndex = (int)now.Appearance;
        Words.SelectedIndex = (int)now.Text;
        CryOnOpen.Checked = now.CryOnOpen;
        Classic.Checked = now.ClassicCries;
        Volume.Value = Math.Clamp(now.CryVolume, 0, 100);
        Fill(Ui.Column(Ui.Label("&Colours:"), Look, Ui.Label("&Text size:"), Words, CryOnOpen, Classic, Ui.Label("Cry &volume, percent:"), Volume));
    }

    internal Settings Result => new((AppearanceMode)Look.SelectedIndex, (TextSize)Words.SelectedIndex, CryOnOpen.Checked, Classic.Checked, (int)Volume.Value);

    private static ComboBox Combo(params string[] items)
    {
        var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
        box.Items.AddRange(items);
        return box;
    }
}
