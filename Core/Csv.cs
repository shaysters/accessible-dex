using System.Text;

namespace AccessibleDex;

/// <summary>One of PokéAPI's tables, read by column name.</summary>
internal sealed class Table
{
    private readonly Dictionary<string, int> columns;
    internal List<Row> Rows { get; } = [];

    internal Table(string text)
    {
        var lines = Split(text).GetEnumerator();
        if (!lines.MoveNext()) throw new InvalidDataException("An empty table");
        columns = lines.Current.Select((name, index) => (name, index)).ToDictionary(one => one.name.Trim('\uFEFF'), one => one.index);
        while (lines.MoveNext())
        {
            if (lines.Current.Length != columns.Count) throw new InvalidDataException("A table row has the wrong number of columns");
            Rows.Add(new(this, lines.Current));
        }
    }

    internal static IEnumerable<string[]> Split(string text)
    {
        var row = new List<string>();
        var cell = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quoted)
            {
                if (c != '"') cell.Append(c);
                else if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                else quoted = false;
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { row.Add(cell.ToString()); cell.Clear(); }
            else if (c == '\n')
            {
                row.Add(cell.ToString()); cell.Clear();
                if (row.Count > 1 || row[0] != "") yield return [.. row];
                row.Clear();
            }
            else if (c != '\r') cell.Append(c);
        }
        if (quoted) throw new InvalidDataException("A table ends in the middle of a text");
        if (row.Count > 0 || cell.Length > 0) { row.Add(cell.ToString()); yield return [.. row]; }
    }

    internal sealed class Row(Table table, string[] cells)
    {
        internal string this[string name] => cells[table.columns.TryGetValue(name, out int at) ? at : throw new InvalidDataException($"No column {name}")];
        internal int Int(string name) => int.TryParse(this[name], out int value) ? value : 0;
        internal bool Yes(string name) => this[name] == "1";
    }
}
