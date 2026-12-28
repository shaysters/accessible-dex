using System.Reflection;

namespace AccessibleDex;

internal sealed record Description(string Short, string Full);

/// <summary>
/// Our own words for what each picture shows. A block starts with "#25" and the short description; the lines under it are the fuller one.
/// "same.txt" lists forms whose picture is exactly the same as another one: "#10093 = 10092".
/// </summary>
internal static class Descriptions
{
    /// <summary>Special modes of Koraidon and Miraidon that nobody has published a picture of.</summary>
    internal static readonly int[] NoPicture = [10264, 10266, 10268, 10270];

    internal static Dictionary<int, Description> Load()
    {
        var all = new Dictionary<int, Description>();
        string same = "";
        var assembly = Assembly.GetExecutingAssembly();
        foreach (string name in assembly.GetManifestResourceNames().Where(name => name.StartsWith("Descriptions.")))
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!);
            if (name == "Descriptions.same") same = reader.ReadToEnd();
            else foreach (var (id, text) in Read(reader.ReadToEnd())) all.Add(id, text);
        }
        foreach (string line in same.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] pair = line.TrimStart('#').Split(" = ");
            if (all.TryGetValue(int.Parse(pair[1]), out var text)) all.Add(int.Parse(pair[0]), text);
        }
        return all;
    }

    internal static IEnumerable<(int Id, Description Text)> Read(string file)
    {
        foreach (string block in ("\n" + file.Replace("\r", "")).Split("\n#", StringSplitOptions.RemoveEmptyEntries).Where(block => !string.IsNullOrWhiteSpace(block)))
        {
            string[] lines = [.. block.Split('\n').Select(line => line.Trim()).Where(line => line != "")];
            int space = lines[0].IndexOf(' ');
            if (space < 1 || !int.TryParse(lines[0][..space], out int id) || lines.Length < 2) throw new InvalidDataException($"This description is not complete: {lines[0]}");
            yield return (id, new(lines[0][(space + 1)..], string.Join(' ', lines[1..])));
        }
    }
}
