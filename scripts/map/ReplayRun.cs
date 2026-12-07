using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// The score of a replay at any time of the map, counted again from its hits and misses
/// </summary>
public class ReplayRun
{
    private readonly (double Time, float Timing)[] judgements;
    private int next;
    private double timingSum;

    public Replay Replay { get; }
    public ScoreCounter Counter { get; }

    /// <summary>
    /// How late the hits were on average, in milliseconds
    /// </summary>
    public double AverageTiming => Counter.Hits == 0 ? 0 : timingSum / Counter.Hits;

    /// <param name="notes">The map's notes, with the modifiers applied</param>
    /// <param name="from">The first note to count</param>
    public ReplayRun(Replay replay, Note[] notes, int from)
    {
        (int first, int last) = replay.PlayedRange(notes.Length);
        double bonus = replay.Modifiers.Aggregate(Scoring.SpeedBonus(replay.Speed), (bonus, mod) => bonus * mod.ScoreMultiplier);

        Replay = replay;
        Counter = new(notes.Length - from, Scoring.MultiplierIncrement(notes.Length), bonus);

        List<(double Time, float Timing)> list = [];

        for (int i = Math.Max(first, from); i < last; i++)
        {
            list.Add((JudgedAt(replay, notes[i]), replay.Notes[i]));
        }

        // A note can be hit while the one before it is still in its hit window
        judgements = [.. list.OrderBy(judgement => judgement.Time)];
    }

    /// <summary>
    /// When the note was hit, or too late to be hit, in milliseconds of the map
    /// </summary>
    public static double JudgedAt(Replay replay, Note note)
    {
        float timing = replay.Notes[note.Index];

        return note.Millisecond + (timing == -1 ? note.HitWindow : timing) * replay.Speed;
    }

    /// <summary>
    /// Counts everything up to this time of the map
    /// </summary>
    public void Update(double time)
    {
        if (next > 0 && judgements[next - 1].Time > time)
        {
            next = 0;
            timingSum = 0;
            Counter.Reset();
        }

        for (; next < judgements.Length && judgements[next].Time <= time; next++)
        {
            float timing = judgements[next].Timing;

            if (timing == -1)
            {
                Counter.Miss();
            }
            else
            {
                Counter.Hit(Scoring.Judge(timing));
                timingSum += timing;
            }
        }
    }
}
