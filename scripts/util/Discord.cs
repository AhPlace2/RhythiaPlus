using System;
using System.Globalization;
using System.Linq;
using System.Text;
using DiscordRPC;

/// <summary>
/// Discord rich presence for Rhythia Plus: "Listening to" the menu song, "Playing" a map, with the map's cover when
/// it came from rhythia.com and the Rhythia Plus icon otherwise.
/// </summary>
public static class Discord
{
    private const string app_id = "1578425431395401870";

    /// <summary>
    /// Art asset uploaded to the Discord application under Rich Presence > Art Assets
    /// </summary>
    private const string icon_key = "rhythia_plus";
    private const string app_name = "Rhythia Plus";

    // Discord refuses presence text longer than this many bytes
    private const int max_text_bytes = 128;
    private const int max_image_key_bytes = 256;

    public const string DOWNLOAD_URL = "https://github.com/AhPlace2/RhythiaPlus/releases/latest";

    public static DiscordRpcClient Client { get; private set; }

    /// <summary>
    /// The presence last sent, for tests and debugging
    /// </summary>
    public static RichPresence Presence { get; private set; }

    static Discord()
    {
        Client = new DiscordRpcClient(app_id);
        Client.OnReady += (_, _) => Logger.Log("Discord rich presence connected");
        Client.OnError += (_, error) => Logger.Log($"Discord rich presence error: {error.Message}");
        Client.Initialize();

        InMenus();
    }

    /// <summary>
    /// Back in the menus with no song playing yet
    /// </summary>
    public static void InMenus() => set(ActivityType.Playing, "In the menus", null, null);

    /// <summary>
    /// The menu jukebox or a song preview started <paramref name="map"/>
    /// </summary>
    public static void ListeningTo(Map map)
    {
        if (map == null)
        {
            return;
        }

        string mappers = string.IsNullOrWhiteSpace(map.PrettyMappers) ? null : $"Mapped by {map.PrettyMappers}";

        set(ActivityType.Listening, map.PrettyTitle, mappers, map);
    }

    /// <summary>
    /// A map started in game
    /// </summary>
    public static void Playing(Attempt attempt)
    {
        Map map = attempt?.Map;

        if (map == null)
        {
            return;
        }

        string difficulty = string.IsNullOrWhiteSpace(map.PrettyDifficultyName)
            ? Constants.DIFFICULTIES[Math.Clamp(map.Difficulty, 0, Constants.DIFFICULTIES.Length - 1)]
            : map.PrettyDifficultyName;
        string speed = Math.Abs(attempt.Speed - 1) > 0.001 ? $" · {attempt.Speed.ToString("0.##", CultureInfo.InvariantCulture)}x" : "";
        string mods = attempt.Modifiers.Count > 0 ? $" · {string.Join(" ", attempt.Modifiers.Select(mod => mod.Name))}" : "";
        string details = attempt.IsReplay ? $"Watching a replay of {map.PrettyTitle}" : map.PrettyTitle;

        set(ActivityType.Playing, details, $"{difficulty}{speed}{mods}", map);
    }

    private static void set(ActivityType type, string details, string state, Map map)
    {
        string cover = map == null ? null : OnlineCovers.Get(map.Name);
        bool hasCover = cover != null && Encoding.UTF8.GetByteCount(cover) <= max_image_key_bytes;

        Presence = new RichPresence
        {
            Type = type,
            StatusDisplay = StatusDisplayType.Name,
            Details = clip(details),
            State = clip(state),
            Timestamps = Timestamps.Now,
            Assets = new Assets
            {
                LargeImageKey = hasCover ? cover : icon_key,
                LargeImageText = hasCover ? clip(map.PrettyTitle) : app_name,
                SmallImageKey = hasCover ? icon_key : null,
                SmallImageText = hasCover ? app_name : null,
            },
            Buttons = [new Button { Label = "Get Rhythia Plus", Url = DOWNLOAD_URL }],
        };

        try
        {
            Client.SetPresence(Presence);
        }
        catch (Exception exception)
        {
            Logger.Error(exception);
        }
    }

    /// <summary>
    /// Shortens <paramref name="text"/> to what Discord accepts, without cutting a character in half
    /// </summary>
    private static string clip(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        text = text.Trim();

        if (Encoding.UTF8.GetByteCount(text) <= max_text_bytes)
        {
            // Discord needs at least two characters
            return text.Length < 2 ? $"{text} " : text;
        }

        var builder = new StringBuilder();

        foreach (var element in text.EnumerateRunes())
        {
            if (Encoding.UTF8.GetByteCount(builder + element.ToString()) > max_text_bytes - 3)
            {
                break;
            }

            builder.Append(element.ToString());
        }

        return builder.Append("...").ToString();
    }
}
