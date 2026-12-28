namespace AccessibleDex;

/// <summary>Prints pages and every wording for how a Pokémon evolves, to be read through.</summary>
internal static class Show
{
    internal static void Print(string[] names)
    {
        var dex = Dex.Packed();
        foreach (string how in dex.Data.Evolutions.Select(one => $"{dex.Find(one.From)!.Name} -> {dex.Find(one.To)!.Name}: {one.How}").Where(line => !System.Text.RegularExpressions.Regex.IsMatch(line, @": at level \d+$"))) Console.WriteLine(how);
        foreach (string name in names)
        {
            var entry = dex.Data.Entries.Single(entry => entry.Name == name);
            Console.WriteLine("==========\n" + PageText.About(dex, entry, Descriptions.Load().GetValueOrDefault(entry.Id)));
            foreach (var link in PageText.Links(dex, entry)) Console.WriteLine("> " + link);
        }
    }
}
