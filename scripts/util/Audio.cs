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
            FileAccess file = FileAccess.Open("res://sounds/quiet.mp3", FileAccess.ModeFlags.Read);
            byte[] quietBuffer = file.GetBuffer((long)file.GetLength());

            file.Close();

            return new AudioStreamMP3() { Data = quietBuffer };
        }

        if (Encoding.UTF8.GetString(buffer[0..4]) == "OggS")
        {
            stream = AudioStreamOggVorbis.LoadFromBuffer(buffer);
        }
        else if (isWav(buffer))
        {
            stream = AudioStreamWav.LoadFromBuffer(buffer);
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

    private static bool isWav(byte[] buffer) =>
        buffer.Length >= 12 && Encoding.UTF8.GetString(buffer[0..4]) == "RIFF" && Encoding.UTF8.GetString(buffer[8..12]) == "WAVE";

    public static AudioStream LoadFromFile(string path)
    {
        AudioStream stream;

        if (!System.IO.File.Exists(path))
        {
            AudioStreamMP3.LoadFromFile("res://sounds/quiet.mp3");
        }

        string ext = System.IO.Path.GetExtension(path);

        stream = ext.ToLower() switch
        {
            ".mp3" => AudioStreamMP3.LoadFromFile(path),
            ".ogg" => AudioStreamOggVorbis.LoadFromFile(path),
            _ => AudioStreamMP3.LoadFromFile("res://sounds/quiet.mp3"),
        };

        return stream;
    }
}
