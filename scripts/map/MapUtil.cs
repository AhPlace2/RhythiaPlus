using System;
using System.IO;

internal static class MapUtil
{
    public static string MapsFolder => $"{Constants.USER_FOLDER}/maps";

    public static string MapsCacheFolder => $"{Constants.USER_FOLDER}/cache/maps";

    /// <summary>
    /// Where the map's own video is, if it has one
    /// </summary>
    public static string VideoPath(Map map) => $"{map.FolderPath}/video.mp4";

    /// <summary>
    /// The folder with the map's files. Maps can be sorted into folders of their own inside the maps folder
    /// </summary>
    public static string ContentFolder(Map map) =>
        !string.IsNullOrEmpty(map.FolderPath) && Path.GetFileName(map.FolderPath) == map.Name ? map.FolderPath : $"{MapsFolder}/{map.Name}";

    /// <summary>
    /// The library folder of the map called <paramref name="name"/>, or null if that name does not give it a folder of
    /// its own: a blank name is the maps folder itself, and deleting that would delete every map
    /// </summary>
    public static string FolderFor(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        // The system drops trailing dots and spaces, so compare where the path really ends up
        string folder = Path.GetFullPath(Path.Combine(MapsFolder, name));
        string parent = Path.GetDirectoryName(folder);

        return parent != null && Path.GetRelativePath(MapsFolder, parent) == "." ? $"{MapsFolder}/{Path.GetFileName(folder)}" : null;
    }

    /// <summary>
    /// Whether <paramref name="path"/> is somewhere below the maps folder, and not the maps folder itself
    /// </summary>
    public static bool IsInsideLibrary(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        string relative = Path.GetRelativePath(MapsFolder, path);

        return relative != "."
            && relative != ".."
            && !relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
            && !Path.IsPathRooted(relative);
    }
}
