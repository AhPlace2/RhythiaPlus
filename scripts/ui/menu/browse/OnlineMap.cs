using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Where the Browse menu lists maps from, one or both
/// </summary>
[Flags]
public enum MapSource
{
    None = 0,
    Rhythia = 1,
    Community = 2,
}

public static class MapSources
{
    public static readonly IReadOnlyList<MapSource> ALL = [MapSource.Rhythia, MapSource.Community];

    /// <summary>
    /// Color of the source's button and of the badge on its maps
    /// </summary>
    public static Color ColorOf(MapSource source) => new(source == MapSource.Community ? 0xffb454ff : 0xc7a6ffff);

    public static string NameOf(MapSource source) => source == MapSource.Community ? "Community" : "rhythia.com";
}

/// <summary>
/// A map listed in the Browse menu
/// </summary>
public sealed class OnlineMap
{
    /// <summary>
    /// The server the details and files are from
    /// </summary>
    public MapSource Source;

    /// <summary>
    /// The other server, when it lists the same map
    /// </summary>
    public MapSource AlsoOn;
    public string Id = "";
    public string Title = "";
    public string Owner = "";

    /// <summary>
    /// Mapper the installed copy is looked up by
    /// </summary>
    public string FirstMapper = "";

    /// <summary>
    /// At least one mapper is marked as notable on the Community server
    /// </summary>
    public bool Notable;

    /// <summary>
    /// Folder name of the installed copy
    /// </summary>
    public string LibraryName = "";

    public string File = "";

    /// <summary>
    /// The song on its own, when the server has it. Otherwise previews take it from the map file.
    /// </summary>
    public string Audio = "";
    public string Status = "";
    public string Cover = "";
    public string LargeCover = "";

    /// <summary>
    /// Full cover image on the server, remembered for Discord rich presence
    /// </summary>
    public string Image = "";
    public DateTime? Created;
    public bool Explicit;
    public double Length;
    public int Difficulty;
    public string DifficultyName = "";

    /// <summary>
    /// Null when the server has no star ratings
    /// </summary>
    public double? Stars;

    /// <summary>
    /// Null when the server doesn't count plays
    /// </summary>
    public int? Plays;

    /// <summary>
    /// Null when the server doesn't list it
    /// </summary>
    public int? Notes;

    /// <summary>
    /// SHA-256 of the map's objects.phxmo, only known for Community maps
    /// </summary>
    public string NoteHash = "";

    /// <summary>
    /// The installed copy, once the map is in the library
    /// </summary>
    public Map LibraryMap;

    public MapCard Card;
}
