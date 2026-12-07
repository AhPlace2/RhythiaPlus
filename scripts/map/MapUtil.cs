internal static class MapUtil
{
    public static string MapsFolder => $"{Constants.USER_FOLDER}/maps";

    public static string MapsCacheFolder => $"{Constants.USER_FOLDER}/cache/maps";

    /// <summary>
    /// Where the map's own video is, if it has one
    /// </summary>
    public static string VideoPath(Map map) => $"{map.FolderPath}/video.mp4";
}
