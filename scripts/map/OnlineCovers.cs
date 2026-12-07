using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

/// <summary>
/// Remembers the rhythia.com cover URL of maps in the library, so Discord can show a map's cover. Discord only shows
/// images it can download, so maps that never came from rhythia.com use the Rhythia Plus icon instead.
/// </summary>
public static class OnlineCovers
{
    private static Dictionary<string, string> covers;

    public static string FilePath => $"{Constants.USER_FOLDER}/online_covers.json";

    /// <summary>
    /// The cover URL for the library map named <paramref name="mapName"/>, or null when it is not known
    /// </summary>
    public static string Get(string mapName)
    {
        load();

        return mapName != null && covers.TryGetValue(mapName, out string url) && Uri.TryCreate(url, UriKind.Absolute, out Uri uri)
            ? uri.AbsoluteUri
            : null;
    }

    public static void Remember(string mapName, string url)
    {
        if (string.IsNullOrWhiteSpace(mapName) || !Uri.TryCreate(url, UriKind.Absolute, out Uri uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            return;
        }

        load();

        // Some links have spaces in them, which Discord does not accept
        url = uri.AbsoluteUri;

        if (covers.TryGetValue(mapName, out string known) && known == url)
        {
            return;
        }

        covers[mapName] = url;
        save();
    }

    public static void Forget(string mapName)
    {
        load();

        if (mapName != null && covers.Remove(mapName))
        {
            save();
        }
    }

    private static void save()
    {
        try
        {
            FileOperations.WriteSafely(FilePath, JsonSerializer.Serialize(covers));
        }
        catch (Exception exception)
        {
            Logger.Error(exception);
        }
    }

    private static void load()
    {
        if (covers != null)
        {
            return;
        }

        covers = [];

        try
        {
            if (File.Exists(FilePath))
            {
                covers = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(FilePath)) ?? [];
            }
        }
        catch (Exception exception)
        {
            Logger.Error(exception);
        }
    }
}
