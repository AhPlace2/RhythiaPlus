using Godot;

public partial class ReplaysButton : Button
{
    public override void _Pressed()
    {
        ReplayPopup.Open();
    }
}
