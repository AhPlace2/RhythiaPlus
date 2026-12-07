using System;
using System.Buffers.Binary;
using System.Text;
using Godot;

namespace util;

public class Audio
{
    public static AudioStream LoadStream(byte[] buffer)
    {
        AudioStream stream;

        if (buffer == null || buffer.Length < 4)
        {
            return Quiet();
        }

        if (Encoding.UTF8.GetString(buffer[0..4]) == "OggS")
        {
            stream = AudioStreamOggVorbis.LoadFromBuffer(buffer);
        }
        else if (isWav(buffer))
        {
            stream = plainWav(buffer) ?? AudioStreamWav.LoadFromBuffer(buffer);
        }
        else
        {
            stream = new AudioStreamMP3() { Data = buffer };
        }

        return stream;
    }

    /// <summary>
    /// Whether <paramref name="buffer"/> holds an mp3, ogg or wav sound the game can play
    /// </summary>
    public static bool CanPlay(byte[] buffer)
    {
        if (buffer == null || buffer.Length < 12)
        {
            return false;
        }

        bool ogg = Encoding.UTF8.GetString(buffer[0..4]) == "OggS";
        bool mp3 = Encoding.UTF8.GetString(buffer[0..3]) == "ID3" || (buffer[0] == 0xFF && (buffer[1] & 0xE0) == 0xE0);

        if (!ogg && !mp3 && !isWav(buffer))
        {
            return false;
        }

        AudioStream stream = LoadStream(buffer);
        return stream != null && stream.GetLength() > 0;
    }

    /// <summary>
    /// A silent stream. Loaded as an imported resource: exported builds only pack the imported
    /// version of res://sounds/quiet.mp3, so opening the raw file returns null there
    /// </summary>
    public static AudioStream Quiet() => (AudioStream)GD.Load<AudioStream>("res://sounds/quiet.mp3").Duplicate();

    private static bool isWav(byte[] buffer) =>
        buffer.Length >= 12 && Encoding.UTF8.GetString(buffer[0..4]) == "RIFF" && Encoding.UTF8.GetString(buffer[8..12]) == "WAVE";

    /// <summary>
    /// Loads an ordinary 16 bit wav, or returns null to leave it to Godot. Godot converts every sample twice, which takes
    /// a fifth of a second for a whole song; these can be used as they are.
    /// </summary>
    private static AudioStreamWav plainWav(byte[] buffer)
    {
        ReadOnlySpan<byte> wav = buffer;
        int channels = 0;
        int rate = 0;
        int at = 12;

        while (at + 8 <= wav.Length)
        {
            ReadOnlySpan<byte> id = wav.Slice(at, 4);
            long size = BinaryPrimitives.ReadUInt32LittleEndian(wav[(at + 4)..]);
            int start = at + 8;

            if (id.SequenceEqual("fmt "u8))
            {
                if (size < 16 || start + size > wav.Length)
                {
                    return null;
                }

                int format = BinaryPrimitives.ReadUInt16LittleEndian(wav[start..]);
                int bits = BinaryPrimitives.ReadUInt16LittleEndian(wav[(start + 14)..]);
                channels = BinaryPrimitives.ReadUInt16LittleEndian(wav[(start + 2)..]);
                rate = BinaryPrimitives.ReadInt32LittleEndian(wav[(start + 4)..]);

                if (format != 1 || bits != 16 || channels is not (1 or 2) || rate <= 0)
                {
                    return null;
                }
            }
            else if (id.SequenceEqual("smpl"u8))
            {
                // Can say where to repeat
                return null;
            }
            else if (id.SequenceEqual("data"u8))
            {
                // What comes after the samples can also say where to repeat
                if (channels == 0 || wav[(int)Math.Min(start + size, wav.Length)..].IndexOf("smpl"u8) >= 0)
                {
                    return null;
                }

                int frame = channels * 2;
                int length = (int)Math.Min(size, wav.Length - start) / frame * frame;

                return length == 0
                    ? null
                    : new AudioStreamWav
                    {
                        Format = AudioStreamWav.FormatEnum.Format16Bits,
                        Stereo = channels == 2,
                        MixRate = rate,
                        Data = buffer[start..(start + length)],
                    };
            }

            long next = start + size + (size & 1);

            if (next > wav.Length)
            {
                return null;
            }

            at = (int)next;
        }

        return null;
    }

    public static AudioStream LoadFromFile(string path)
    {
        AudioStream stream;

        if (!System.IO.File.Exists(path))
        {
            return Quiet();
        }

        string ext = System.IO.Path.GetExtension(path);

        stream = ext.ToLower() switch
        {
            ".mp3" => AudioStreamMP3.LoadFromFile(path),
            ".ogg" => AudioStreamOggVorbis.LoadFromFile(path),
            ".wav" => LoadStream(System.IO.File.ReadAllBytes(path)),
            _ => Quiet(),
        };

        return stream;
    }
}
