namespace AccessibleDex;

/// <summary>A type in its well-known colour, always with its name, in black or white, whichever is easier to read.</summary>
internal sealed class TypeBadge : Label
{
    private static readonly Dictionary<string, int> Colors = new()
    {
        ["Normal"] = 0xA8A77A, ["Fire"] = 0xEE8130, ["Water"] = 0x6390F0, ["Electric"] = 0xF7D02C, ["Grass"] = 0x7AC74C, ["Ice"] = 0x96D9D6, ["Fighting"] = 0xC22E28, ["Poison"] = 0xA33EA1, ["Ground"] = 0xE2BF65,
        ["Flying"] = 0xA98FF3, ["Psychic"] = 0xF95587, ["Bug"] = 0xA6B91A, ["Rock"] = 0xB6A136, ["Ghost"] = 0x735797, ["Dragon"] = 0x6F35FC, ["Dark"] = 0x705746, ["Steel"] = 0xB7B7CE, ["Fairy"] = 0xD685AD
    };

    internal TypeBadge(string type)
    {
        Text = type;
        AutoSize = true;
        Padding = new(10, 4, 10, 4);
        Margin = new(3, 3, 6, 3);
        if (SystemInformation.HighContrast) { BorderStyle = BorderStyle.FixedSingle; return; }
        BackColor = Color.FromArgb(255, Color.FromArgb(Colors.GetValueOrDefault(type, 0x777777)));
        ForeColor = Contrast(BackColor, Color.Black) >= Contrast(BackColor, Color.White) ? Color.Black : Color.White;
    }

    internal static double Contrast(Color a, Color b)
    {
        double x = Light(a), y = Light(b);
        return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
        static double Light(Color c) => .2126 * Part(c.R) + .7152 * Part(c.G) + .0722 * Part(c.B);
        static double Part(byte value) { double v = value / 255.0; return v <= .03928 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4); }
    }
}
