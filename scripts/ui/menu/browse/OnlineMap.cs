using System;

/// <summary>
/// Where the Browse menu lists maps from
/// </summary>
public enum MapSource
{
    Rhythia,
    Community,
}

/// <summary>
/// A map listed in the Browse menu
/// </summary>
public sealed class OnlineMap
{
    public MapSource Source;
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
