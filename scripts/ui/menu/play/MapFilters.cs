using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Map list filters (#78) and collection selection (#196), kept for the session
/// </summary>
public static class MapFilters
{
    public enum PlayedFilter
    {
        Any,
        Played,
        Unplayed,
    }

    /// <summary>
    /// Difficulty indices (see <see cref="Constants.DIFFICULTIES"/>) to show, empty shows all
    /// </summary>
    public static HashSet<int> Difficulties { get; } = [];

    /// <summary>
    /// Minimum map length in seconds
    /// </summary>
    public static int MinLength { get; set; } = 0;

    /// <summary>
    /// Maximum map length in seconds, 0 means no limit
    /// </summary>
    public static int MaxLength { get; set; } = 0;

    public static bool FavoritesOnly { get; set; } = false;

    public static bool HideExplicit { get; set; } = false;

    public static PlayedFilter Played { get; set; } = PlayedFilter.Any;

    /// <summary>
    /// Collection to show, null shows every map, empty string shows maps without a collection
    /// </summary>
    public static string Collection { get; set; } = null;

    public static event Action Changed;

    public static bool IsActive =>
        Difficulties.Count > 0 || MinLength > 0 || MaxLength > 0 || FavoritesOnly || HideExplicit || Played != PlayedFilter.Any || Collection != null;

    public static bool Matches(Map map)
    {
        if (Difficulties.Count > 0 && !Difficulties.Contains(map.Difficulty))
        {
            return false;
        }

        double seconds = map.Length / 1000.0;

        if (seconds < MinLength || (MaxLength > 0 && seconds > MaxLength))
        {
            return false;
        }

        if (FavoritesOnly && !map.Favorite)
        {
            return false;
        }

        if (HideExplicit && map.Explicit)
        {
            return false;
        }

        if ((Played == PlayedFilter.Played && map.PlayCount == 0) || (Played == PlayedFilter.Unplayed && map.PlayCount > 0))
        {
            return false;
        }

        if (Collection != null && (map.Collection ?? "") != Collection)
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// Every collection name in use, sorted
    /// </summary>
    public static List<string> GetCollections() =>
        [.. MapManager.Maps.Select(map => map.Collection ?? "").Where(name => name != "").Distinct().Order(StringComparer.CurrentCultureIgnoreCase)];

    /// <summary>
    /// Falls back to every map when the selected collection no longer has any maps
    /// </summary>
    /// <returns>Whether the collection filter was reset</returns>
    public static bool ResetMissingCollection()
    {
        if (string.IsNullOrEmpty(Collection) || MapManager.Maps == null || MapManager.Maps.Any(map => map.Collection == Collection))
        {
            return false;
        }

        Collection = null;
        NotifyChanged();

        return true;
    }

    public static void Reset()
    {
        Difficulties.Clear();
        MinLength = 0;
        MaxLength = 0;
        FavoritesOnly = false;
        HideExplicit = false;
        Played = PlayedFilter.Any;
        Collection = null;

        NotifyChanged();
    }

    public static void NotifyChanged() => Changed?.Invoke();
}
