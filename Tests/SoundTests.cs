namespace AccessibleDex;

public class SoundTests
{
    /// <summary>Uses the real cries when they are on this computer. They are not ours to keep with the code.</summary>
    [Fact]
    public void Every_real_cry_can_be_read()
    {
        string? root = AppContext.BaseDirectory;
        while (root != null && !File.Exists(Path.Combine(root, "Directory.Build.props"))) root = Path.GetDirectoryName(root);
        string cries = Path.Combine(root!, ".media", "cries", "cries", "pokemon");
        if (!Directory.Exists(cries)) return;
        Parallel.ForEach(Directory.GetFiles(cries, "*.ogg", SearchOption.AllDirectories), new ParallelOptions { MaxDegreeOfParallelism = 4 }, path =>
        {
            byte[] sound = File.ReadAllBytes(path);
            string? ending = Sound.Ending(sound);
            Assert.True(ending != null, path);
            if (ending != ".ogg") return;
            byte[] wav = Sound.WavFromOgg(sound);
            Assert.Equal(".wav", Sound.Ending(wav));
            Assert.True(wav.Skip(44).Any(b => b > 8 && b < 248), path + " is silent");
        });
    }
}
