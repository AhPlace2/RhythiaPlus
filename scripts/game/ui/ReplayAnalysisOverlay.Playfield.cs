using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// What the overlay draws on the playfield: hitboxes, the cursor's path and the cursor of a compared replay
/// </summary>
public partial class ReplayAnalysisOverlay
{
    // In milliseconds of real time
    private const double box_before = 350;
    private const double box_after = 200;
    private const double path_before = 600;
    private const double path_after = 300;

    /// <summary>
    /// How far the middle of the cursor can be from the middle of a note to hit it
    /// </summary>
    public static readonly float HITBOX = 0.5f + (float)Constants.HIT_BOX_SIZE;

    /// <summary>
    /// Where a point of the playfield is on the screen
    /// </summary>
    public Vector2 ToScreen(Vector2 point)
    {
        Runner runner = ReplayManager.Runner;

        return runner.Camera.UnprojectPosition(runner.Grid.ToGlobal(new(point.X, point.Y, 0)));
    }

    private void drawPlayfield(Attempt attempt, Replay replay)
    {
        var settings = SettingsManager.Instance.Settings;
        ReplayRun other = ReplayManager.Comparison;

        if (settings.ReplayHitboxes)
        {
            drawHitboxes(attempt, replay);
        }

        if (settings.ReplayCursorPath)
        {
            if (other != null)
            {
                drawPath(attempt, other.Replay, OTHER_COLOR);
            }

            drawPath(attempt, replay, Colors.White);
        }

        if (other != null)
        {
            Vector2 position = other.Replay.PositionAt(ReplayManager.CursorTime);
            Vector2 center = ToScreen(position);
            float radius = center.DistanceTo(ToScreen(position + new Vector2(0.14f, 0)));

            DrawCircle(center, radius, new(OTHER_COLOR, 0.35f));
            DrawArc(center, radius, 0, Mathf.Tau, 32, OTHER_COLOR, 2, true);
        }

        if (settings.ReplayHitboxes)
        {
            Vector2 center = ToScreen(replay.PositionAt(ReplayManager.CursorTime));
            DrawCircle(center, 5, Colors.Black);
            DrawCircle(center, 3.5f, Colors.White);
        }
    }

    private void drawHitboxes(Attempt attempt, Replay replay)
    {
        Note[] notes = attempt.Map.Notes;
        (int first, int last) = replay.PlayedRange(notes.Length);

        for (int i = first; i < last; i++)
        {
            Note note = notes[i];
            double until = (note.Millisecond - ReplayManager.CursorTime) / replay.Speed;

            if (until > box_before)
            {
                break;
            }

            double since = (ReplayManager.CursorTime - ReplayRun.JudgedAt(replay, note)) / replay.Speed;

            if (since > box_after)
            {
                continue;
            }

            Color color =
                since < 0 ? Colors.White
                : replay.Notes[i] == -1 ? MISS_COLOR
                : HIT_COLOR;
            color.A =
                since >= 0 ? (float)(1 - since / box_after)
                : until > 0 ? (float)(1 - until / box_before) * 0.8f
                : 1;

            Vector2 center = new(note.X, note.Y);
            Vector2[] corners =
            [
                ToScreen(center + new Vector2(-HITBOX, -HITBOX)),
                ToScreen(center + new Vector2(HITBOX, -HITBOX)),
                ToScreen(center + new Vector2(HITBOX, HITBOX)),
                ToScreen(center + new Vector2(-HITBOX, HITBOX)),
                ToScreen(center + new Vector2(-HITBOX, -HITBOX)),
            ];
            DrawPolyline(corners, color, 2, true);
        }
    }

    private void drawPath(Attempt attempt, Replay replay, Color color)
    {
        double progress = ReplayManager.CursorTime;
        double from = progress - path_before * replay.Speed;
        double to = progress + path_after * replay.Speed;

        List<Vector2> points = [];
        List<Color> colors = [];

        void add(double time, Vector2 position)
        {
            // Bright now, gone at the start, and only a hint of what comes next
            float alpha = time <= progress ? (float)((time - from) / (progress - from)) * 0.9f : (float)((to - time) / (to - progress)) * 0.35f;

            points.Add(ToScreen(position));
            colors.Add(new(color, Math.Clamp(alpha, 0, 1)));
        }

        add(from, replay.PositionAt(from));
        bool passedNow = false;

        for (int i = replay.FrameAt(from); i < replay.Frames.Length && replay.Frames[i].Progress < to; i++)
        {
            Replay.Frame frame = replay.Frames[i];

            if (frame.Progress <= from)
            {
                continue;
            }

            if (!passedNow && frame.Progress > progress)
            {
                passedNow = true;
                add(progress, replay.PositionAt(progress));
            }

            add(frame.Progress, frame.CursorPosition);
        }

        add(to, replay.PositionAt(to));
        DrawPolylineColors([.. points], [.. colors], 2, true);

        // Where the cursor was at each hit and miss

        Note[] notes = attempt.Map.Notes;
        (int first, int last) = replay.PlayedRange(notes.Length);

        for (int i = first; i < last && notes[i].Millisecond <= progress; i++)
        {
            double time = ReplayRun.JudgedAt(replay, notes[i]);

            if (time < from || time > progress)
            {
                continue;
            }

            float alpha = (float)((time - from) / (progress - from));
            Vector2 point = ToScreen(replay.PositionAt(time));

            if (replay.Notes[i] == -1)
            {
                Color miss = new(MISS_COLOR, alpha);
                DrawLine(point + new Vector2(-6, -6), point + new Vector2(6, 6), miss, 3, true);
                DrawLine(point + new Vector2(-6, 6), point + new Vector2(6, -6), miss, 3, true);
            }
            else
            {
                DrawCircle(point, 4, new(color == Colors.White ? HIT_COLOR : color, alpha));
            }
        }
    }
}
