using System;
using Godot;

/// <summary>
/// Notes turn around themselves while they approach and arrive straight
/// </summary>
public class SpinNotesModifier : Modifier, IObjectRenderModifier<Note>
{
    // "Spin" alone is the camera mode's name in replays
    public override string Name => "SpinNotes";

    public override Color Color => new(0xff8ad8ff);

    public override bool Rankable => true;

    public void ModifyRenderObject(Note note, Attempt attempt)
    {
        float depth = Math.Max(0, -note.Transform.Origin.Z) / (float)(double)attempt.Settings.ApproachDistance;
        float angle = depth * Mathf.Tau * (note.Index % 2 == 0 ? 1 : -1);

        note.Transform.Basis = new Basis(Vector3.Back, angle) * note.Transform.Basis;
    }
}
