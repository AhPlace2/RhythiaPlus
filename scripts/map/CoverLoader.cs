using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// Loads map covers on worker threads: decoding one takes long enough to drop frames. Use from the main thread only.
/// </summary>
public static class CoverLoader
{
    private const int max_running = 4;

    private sealed record Request(Map Map, Func<bool> Wanted, Action<Texture2D> Ready);

    private static readonly List<Request> waiting = [];
    private static readonly HashSet<Map> running = [];

    /// <summary>
    /// Calls <paramref name="ready"/> on the main thread with the cover of <paramref name="map"/>, or with
    /// <see cref="Map.DefaultCover"/> if it has none. That is right away when nothing has to be loaded.
    /// </summary>
    /// <param name="wanted">Checked before loading and before calling back, to skip covers that are no longer shown</param>
    public static void Load(Map map, Func<bool> wanted, Action<Texture2D> ready)
    {
        if (!map.CoverNeedsLoading)
        {
            ready(map.LoadedCover);
            return;
        }

        waiting.Add(new(map, wanted, ready));
        startNext();
    }

    private static void startNext()
    {
        waiting.RemoveAll(request => !request.Wanted());

        // Newest first: while scrolling, those are the ones on screen
        for (int i = waiting.Count - 1; i >= 0 && running.Count < max_running; i--)
        {
            Map map = waiting[i].Map;

            if (!running.Add(map))
            {
                continue;
            }

            string path = map.CoverPath;

            Task.Run(() =>
            {
                Map.LoadedImage image = default;

                try
                {
                    image = Map.ReadCover(path);
                }
                catch (Exception exception)
                {
                    Logger.Error(exception);
                }

                Callable.From(() => finish(map, image)).CallDeferred();
            });
        }
    }

    private static void finish(Map map, Map.LoadedImage image)
    {
        running.Remove(map);
        map.KeepCover(image);

        List<Request> finished = waiting.FindAll(request => request.Map == map);
        waiting.RemoveAll(request => request.Map == map);

        foreach (Request request in finished)
        {
            if (request.Wanted())
            {
                request.Ready(map.LoadedCover);
            }
        }

        startNext();
    }
}
