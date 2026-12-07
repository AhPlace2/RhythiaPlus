using System.Linq;
using Godot;

public partial class ImportDialog : FileDialog
{
    public override void _Ready()
    {
        FilesSelected += (paths) =>
        {
            string[] replays = [.. paths.Where(ReplayLibrary.IsReplay)];
            string[] maps = [.. paths.Except(replays)];

            if (replays.Length > 0)
            {
                ReplayLibrary.Import(replays);
            }

            if (maps.Length > 0)
            {
                _ = MapLinkImport.ImportFiles(maps);
            }
        };
    }
}
