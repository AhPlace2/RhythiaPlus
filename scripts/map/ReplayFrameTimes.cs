using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// How much time there was between the recorded cursor positions of a replay, in real milliseconds
/// </summary>
public class ReplayFrameTimes
{
    /// <summary>
    /// The game records a position at most this often
    /// </summary>
    public const double SHORTEST = 1000 / 60.0;

    /// <summary>
    /// The milliseconds each bar of <see cref="Bars"/> stands for. The last one also has everything longer.
    /// </summary>
    public const int BAR_TIME = 2;
    public const int BAR_COUNT = 25;

    public const double LONG = SHORTEST * 2;

    public double Average { get; }
    public double Longest { get; }

    /// <summary>
    /// The share of intervals that are clearly shorter than the game records them, from 0 to 1
    /// </summary>
    public double ShortShare { get; }

    /// <summary>
    /// The share of intervals longer than <see cref="LONG"/>
    /// </summary>
    public double LongShare { get; }
    public int[] Bars { get; } = new int[BAR_COUNT];

    public ReplayFrameTimes(Replay replay)
    {
        List<double> times = [];

        for (int i = 1; i < replay.Frames.Length; i++)
        {
            (float from, float to) = (replay.Frames[i - 1].Progress, replay.Frames[i].Progress);

            // A skipped part of the map is not a long frame
            if (to > from && !replay.Skips.Any(skip => skip >= from && skip <= to))
            {
                times.Add((to - from) / replay.Speed);
            }
        }

        if (times.Count == 0)
        {
            return;
        }

        Average = times.Average();
        Longest = times.Max();

        // Progress is stored with a precision of some hundredths of a millisecond late in long maps
        ShortShare = times.Count(time => time < SHORTEST - 0.5) / (double)times.Count;
        LongShare = times.Count(time => time > LONG) / (double)times.Count;

        foreach (double time in times)
        {
            Bars[Math.Min((int)(time / BAR_TIME), BAR_COUNT - 1)]++;
        }
    }
}
