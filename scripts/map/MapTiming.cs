using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// The beat of a map. Map files have no timing, so it is the BPM someone entered, or else worked out from the notes.
/// </summary>
public static class MapTiming
{
    /// <summary>
    /// A point in the map from which notes approach at another speed
    /// </summary>
    public readonly record struct ApproachPoint(int Millisecond, float Speed);

    public const double MIN_BPM = 20;
    public const double MAX_BPM = 999;

    private const float min_approach = 0.25f;
    private const float max_approach = 4;

    // Estimates are between these, and an octave apart sounds the same
    private const double slowest = 90;
    private const double fastest = 180;

    // Parts of a beat that snaps are measured in: the smallest that halves, thirds and eighths all fit in
    private const int ticks = 48;

    private static readonly int[] divisors = [1, 2, 3, 4, 6, 8];

    public static double Bpm(Map map) => map.Bpm > 0 ? map.Bpm : EstimateBpm(map.Notes);

    private static readonly ConditionalWeakTable<Map, object> estimates = [];

    /// <summary>
    /// The BPM worked out from the notes, or 0. It takes too long to do while a menu opens.
    /// </summary>
    public static async Task<double> EstimateInBackground(Map map)
    {
        if (estimates.TryGetValue(map, out object known))
        {
            return (double)known;
        }

        Note[] notes = map.Notes;
        double estimate = await Task.Run(() => EstimateBpm(notes));
        estimates.AddOrUpdate(map, estimate);

        return estimate;
    }

    /// <summary>
    /// The BPM whose quarter beats fit the times between notes best, or 0 for maps with too few notes
    /// </summary>
    public static double EstimateBpm(IReadOnlyList<Note> notes)
    {
        Dictionary<int, int> gaps = [];

        for (int i = 1; i < notes.Count; i++)
        {
            int gap = notes[i].Millisecond - notes[i - 1].Millisecond;

            if (gap is >= 30 and <= 2000)
            {
                gaps[gap] = gaps.GetValueOrDefault(gap) + 1;
            }
        }

        if (gaps.Values.Sum() < 8)
        {
            return 0;
        }

        double fit(double bpm)
        {
            double quarter = 60000 / bpm / 4;

            return gaps.Sum(gap => gap.Value * Math.Cos(Math.Tau * gap.Key / quarter));
        }

        double best = slowest;
        double bestFit = double.NegativeInfinity;

        for (double bpm = slowest; bpm < fastest; bpm += 0.25)
        {
            double value = fit(bpm);

            if (value > bestFit)
            {
                (best, bestFit) = (bpm, value);
            }
        }

        // Most songs have a whole number, and the times in maps are rounded
        double whole = Math.Round(best);

        return bestFit > 0 && fit(whole) >= bestFit * 0.98 ? whole : best;
    }

    /// <summary>
    /// Sets <see cref="Note.Snap"/>. Goes from note to note, so small errors of the BPM don't add up over the song.
    /// </summary>
    public static void FindSnaps(IReadOnlyList<Note> notes, double bpm)
    {
        if (bpm <= 0 || notes.Count == 0)
        {
            foreach (Note note in notes)
            {
                note.Snap = 0;
            }

            return;
        }

        double beat = 60000 / bpm;
        int[] positions = new int[notes.Count];
        int[] counts = new int[ticks];
        counts[0]++;

        for (int i = 1; i < notes.Count; i++)
        {
            positions[i] = (positions[i - 1] + nearestTicks((notes[i].Millisecond - notes[i - 1].Millisecond) / beat)) % ticks;
            counts[positions[i]]++;
        }

        // Most maps have more notes on the beat than on any other part of it
        int start = Array.IndexOf(counts, counts.Max());

        for (int i = 0; i < notes.Count; i++)
        {
            int position = (positions[i] - start + ticks) % ticks;
            notes[i].Snap = divisors.FirstOrDefault(divisor => position % (ticks / divisor) == 0, 16);
        }
    }

    /// <summary>
    /// The length in ticks, on the coarsest division that is close enough
    /// </summary>
    private static int nearestTicks(double beats)
    {
        foreach (int divisor in divisors)
        {
            double parts = Math.Round(beats * divisor);

            if (Math.Abs(beats - parts / divisor) <= 0.03)
            {
                return (int)((long)parts * (ticks / divisor) % ticks);
            }
        }

        return (int)((long)Math.Round(beats * ticks) % ticks);
    }

    public static Color SnapColor(int snap) =>
        snap switch
        {
            1 => new(0xff4d4dff),
            2 => new(0x4d88ffff),
            3 => new(0xb266ffff),
            4 => new(0xffe04dff),
            6 => new(0xff80d5ff),
            8 => new(0xff9933ff),
            _ => new(0xb0b0b0ff),
        };

    /// <summary>
    /// Gives each note the speed of the last approach point before it
    /// </summary>
    public static void ApplyApproachSpeeds(Map map)
    {
        int next = 0;
        float speed = 1;

        foreach (Note note in map.Notes)
        {
            while (next < map.ApproachSpeeds.Length && map.ApproachSpeeds[next].Millisecond <= note.Millisecond)
            {
                speed = map.ApproachSpeeds[next++].Speed;
            }

            note.ApproachSpeed = speed;
        }
    }

    /// <summary>
    /// Reads "ApproachSpeeds" from a map's metadata: a list of [millisecond, speed] pairs. Pairs that make no sense are left out.
    /// </summary>
    public static ApproachPoint[] ParseApproachSpeeds(Variant value)
    {
        if (value.VariantType != Variant.Type.Array)
        {
            return [];
        }

        List<ApproachPoint> points = [];

        foreach (Variant entry in value.AsGodotArray())
        {
            if (entry.VariantType != Variant.Type.Array || entry.AsGodotArray() is not { Count: 2 } pair || !isNumber(pair[0]) || !isNumber(pair[1]))
            {
                continue;
            }

            float speed = (float)pair[1].AsDouble();

            if (float.IsFinite(speed) && speed > 0)
            {
                points.Add(new((int)Math.Clamp(pair[0].AsDouble(), 0, int.MaxValue), Math.Clamp(speed, min_approach, max_approach)));
            }
        }

        return [.. points.OrderBy(point => point.Millisecond)];
    }

    private static bool isNumber(Variant value) => value.VariantType is Variant.Type.Float or Variant.Type.Int;
}
