using System.Buffers.Binary;
using NVorbis;

namespace AccessibleDex;

/// <summary>Cries come as Ogg Vorbis, MP3 or WAV. Windows cannot play the first on every computer, so it is turned into WAV.</summary>
internal static class Sound
{
    internal static string? Ending(ReadOnlySpan<byte> sound) =>
        sound.StartsWith("OggS"u8) ? ".ogg" : sound.StartsWith("RIFF"u8) ? ".wav" : sound.StartsWith("ID3"u8) || sound.Length > 1 && sound[0] == 0xFF && (sound[1] & 0xE0) == 0xE0 ? ".mp3" : null;

    internal static byte[] WavFromOgg(byte[] ogg)
    {
        using var reader = new VorbisReader(new MemoryStream(ogg));
        var samples = new List<float>();
        var buffer = new float[4096 * reader.Channels];
        for (int read; (read = reader.ReadSamples(buffer, 0, buffer.Length)) > 0;) samples.AddRange(buffer.AsSpan(0, read));
        var wav = new byte[44 + samples.Count * 2];
        void Text(int at, ReadOnlySpan<byte> text) => text.CopyTo(wav.AsSpan(at));
        void Int(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(at), value);
        void Short(int at, int value) => BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(at), (short)value);
        Text(0, "RIFF"u8); Int(4, wav.Length - 8); Text(8, "WAVEfmt "u8); Int(16, 16); Short(20, 1); Short(22, reader.Channels);
        Int(24, reader.SampleRate); Int(28, reader.SampleRate * reader.Channels * 2); Short(32, reader.Channels * 2); Short(34, 16); Text(36, "data"u8); Int(40, samples.Count * 2);
        for (int i = 0; i < samples.Count; i++) Short(44 + i * 2, (int)(Math.Clamp(samples[i], -1f, 1f) * short.MaxValue));
        return wav;
    }
}
