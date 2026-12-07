using System.IO;
using Godot;
using util;

/// <summary>
/// What can be done with a map, opened with a right click in the map list
/// </summary>
public partial class MapContextMenu : PopupMenu
{
    public enum Entry
    {
        Play,
        ShowDetails,
        Favorite,
        Edit,
        Replays,
        Export,
        OpenFolder,
        Delete,
    }

    public Map Map { get; private set; }

    public override void _Ready()
    {
        IdPressed += id => Run((Entry)id);
    }

    public void Open(Map map, Vector2 position)
    {
        Map = map;

        Clear();
        AddItem("Play", (int)Entry.Play);

        if (MapList.Instance.Layout == MapList.ListLayout.WideGrid)
        {
            AddItem("Show Details", (int)Entry.ShowDetails);
        }

        AddSeparator();
        AddItem(map.Favorite ? "Unfavorite" : "Favorite", (int)Entry.Favorite);
        AddItem("Edit...", (int)Entry.Edit);
        AddItem("Replays...", (int)Entry.Replays);
        AddItem("Export", (int)Entry.Export);
        AddItem("Open Folder", (int)Entry.OpenFolder);
        AddSeparator();
        AddItem("Delete...", (int)Entry.Delete);

        ResetSize();
        Popup(new((Vector2I)position, Size));
    }

    public void Run(Entry entry)
    {
        Map map = Map;

        // It can be gone by now, such as after an import that reloaded the library
        if (map == null || !MapManager.Maps.Contains(map))
        {
            return;
        }

        switch (entry)
        {
            case Entry.Play:
                MapList.Instance.Select(map, false);
                Game.Play(Lobby.Map, Lobby.Speed, Lobby.StartFrom, Lobby.CameraMode, Lobby.Modifiers);
                break;

            case Entry.ShowDetails:
                MapList.Instance.UpdateLayout(MapList.ListLayout.Grid);
                MapList.Instance.Select(map, false);
                break;

            case Entry.Favorite:
                map.Favorite = !map.Favorite;
                MapManager.Update(map);
                break;

            case Entry.Edit:
                MapEditPopup.Open(map);
                break;

            case Entry.Replays:
                MapList.Instance.Select(map, false);
                ReplayPopup.Open(map);
                break;

            case Entry.Export:
                MapInfoContainer.Export(map);
                break;

            case Entry.OpenFolder:
                OS.ShellShowInFileManager(Path.GetFullPath(MapUtil.ContentFolder(map)));
                break;

            case Entry.Delete:
                string question = I18n.Tr("Delete {0}? This can't be undone.", util.String.SanitizeBBCode(map.PrettyTitle));
                var popup = new OptionPopup(I18n.Tr("Delete Map"), question, true);

                popup.AddOption(I18n.Tr("Delete"), Callable.From(() => MapManager.Delete(map)));
                popup.AddOption(I18n.Tr("Cancel"), Callable.From(popup.Hide));
                Callable.From(() => popup.Show()).CallDeferred();
                break;
        }
    }
}
