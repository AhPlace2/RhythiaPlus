using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

/// <summary>
/// What one server lists for the current search in the Browse menu: how far it is loaded, and loaded maps that wait for
/// their turn in a list shared with another server
/// </summary>
internal sealed class BrowseFeed
{
    // A server slower than this no longer holds up the maps of the other one
    private const ulong patience_ms = 3000;

    public MapSource Source { get; init; }

    /// <summary>
    /// Loads the page after <see cref="Page"/>, for the given request version
    /// </summary>
    public Func<BrowseFeed, int, Task> Load { get; init; }

    /// <summary>
    /// Pages loaded so far
    /// </summary>
    public int Page { get; set; }
    public int TotalPages { get; set; } = 1;

    /// <summary>
    /// Results on the server, or -1 while unknown
    /// </summary>
    public int Total { get; set; } = -1;

    public bool Loading { get; set; }
    public ulong LoadingSince { get; set; }

    /// <summary>
    /// Failed loads in a row
    /// </summary>
    public int FailedLoads { get; set; }
    public ulong RetryAt { get; set; }

    /// <summary>
    /// The list went on without this server while it was slow or unreachable
    /// </summary>
    public bool Passed { get; set; }

    public Queue<OnlineMap> Waiting { get; } = [];

    public bool HasMore => Page < TotalPages;

    /// <summary>
    /// The feed whose map comes next in the list, or null when there is none, or a server has to load more first
    /// </summary>
    /// <param name="byLength">Put maps in order of length. Other orders can't be compared between servers, so they take turns.</param>
    public static BrowseFeed Next(IReadOnlyList<BrowseFeed> feeds, MapSource? previous, bool byLength, bool descending, ulong now)
    {
        if (feeds.Any(feed => feed.holdsUp(now)))
        {
            return null;
        }

        BrowseFeed[] ready = [.. feeds.Where(feed => feed.Waiting.Count > 0)];

        if (!byLength)
        {
            return ready.FirstOrDefault(feed => feed.Source != previous) ?? ready.FirstOrDefault();
        }

        return descending ? ready.MaxBy(feed => feed.Waiting.Peek().Length) : ready.MinBy(feed => feed.Waiting.Peek().Length);
    }

    /// <summary>
    /// Where in a list without this feed's maps its next one belongs, or -1 when that is after the end
    /// </summary>
    /// <param name="start">Where to look from: after the map placed before</param>
    public int PlaceIn(IReadOnlyList<OnlineMap> listed, int start, bool byLength, bool descending)
    {
        if (Waiting.Count == 0)
        {
            return -1;
        }

        double length = Waiting.Peek().Length;

        for (int i = start; i < listed.Count; i++)
        {
            bool here = byLength
                ? (descending ? length > listed[i].Length : length < listed[i].Length)
                : i > 0 && listed[i - 1].Source != Source && listed[i].Source != Source;

            if (here)
            {
                return i;
            }
        }

        return -1;
    }

    private bool holdsUp(ulong now) => Waiting.Count == 0 && HasMore && FailedLoads == 0 && !(Loading && now - LoadingSince > patience_ms);
}
