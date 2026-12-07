<p align="center">
  <img src="docs/media/icon.png" alt="Rhythia Plus" width="180"/>
</p>

<h1 align="center">Rhythia Plus</h1>

<h3 align="center">A free rhythm game where you move your mouse across a 3×3 grid, now with replay analysis, two map sources with song previews, map editing, new modifiers and more.</h3>

<p align="center">
  <a href="https://github.com/AhPlace2/RhythiaPlus/releases/latest"><img src="https://img.shields.io/github/v/release/AhPlace2/RhythiaPlus?label=Download&color=ff2a4a" alt="Latest release"></a>
  <a href="https://ahplace2.github.io/RhythiaPlus/"><img src="https://img.shields.io/badge/Website-ahplace2.github.io-ff2a4a" alt="Website"></a>
  <a href="https://godotengine.org/download"><img src="https://img.shields.io/badge/Godot-4.7-%23478CBF?logo=godot-engine&logoColor=white" alt="Godot 4.7"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-AGPL--3.0-blue" alt="AGPL-3.0"></a>
</p>

<p align="center">
  <img src="docs/media/gameplay.gif" alt="Rhythia Plus gameplay" width="640"/>
</p>

> [!NOTE]
> **Rhythia Plus is a community fork of [Rhythia](https://github.com/Rhythia/Client)**, made by AhPlace2. It is not made by,
> affiliated with, or endorsed by the Rhythia Org, CAPO Games, Steam Rhythia or rhythia.com. Please report Rhythia Plus bugs
> **[here](https://github.com/AhPlace2/RhythiaPlus/issues)**, not to the Rhythia team. See [NOTICE.md](NOTICE.md) for what changed.

---

## Table of Contents

- [What's new in Plus](#whats-new-in-plus)
- [Screenshots](#screenshots)
- [Download](#download)
- [Setup](#setup)
- [Coming from Rhythia](#coming-from-rhythia)
- [User Folder](#user-folder)
- [Getting Maps](#getting-maps)
- [Development](#development)
- [Credits](#credits)
- [License](#license)

---

## What's new in Plus

**Replays**
- ⏪ **Speed and misses:** play them from 0.1x to 4x and jump from miss to miss
- 🔍 **Analysis:** hitboxes, the cursor's path, hit timings, a difficulty graph and frame times, each with its own switch
- 🆚 **Compare** a run with your best or any other replay of the map, with both cursors and scores at once
- 📤 **Share:** export and import replays, and choose which runs are kept

**Maps**
- 🌍 **Two map sources:** search rhythia.com and the Community library in Browse, one of them or both at once
- 🎵 **Song previews:** hear a map before you download it
- 🗂️ **Right-click a map** to play, favorite, export or delete it, or to edit its difficulty, BPM, tags and cover
- 📅 **Find them again:** sort by date added or note count, search tags, or show the covers in a wide grid
- 💬 **Import from Discord:** copy map links, press **Import**, done. `.zip` map packs work too
- 🎬 **Map videos:** a map's own video plays behind the notes, in time with the song. Dim it or turn it off in **Settings → Spaces**, or per map in Play

**Playing**
- 🏆 **New scoring:** a perfect run is 1,000,000 on every map, with grades and hit timings. Your old scores are converted
- 🧩 **New modifiers:** Perfection, Reverse, Spin Notes and Click
- 🔖 **Bookmarks:** mark a spot with `B` while playing and start there next time
- ✨ **More looks:** combo numbers on notes, colors by snap, next and first note markers, hit and miss animations

**Everything else**
- 🎮 **Live settings preview:** notes, cursor, camera and HUD move as you change settings
- 🔊 **Your own sounds and font:** pick a file or drag it onto the sound's setting, and choose the menu font
- 🖼️ **Now-playing card** with the song cover on Home
- ⌨️ **Quality of life:** settings search, `Ctrl+1…9` menu shortcuts, a countdown after a pause, mute when tabbed out
- 📁 **Own user folder** with one-click import from Rhythia

What changed in each version is on the [releases page](https://github.com/AhPlace2/RhythiaPlus/releases).

Also rebuilt from the Steam version of Rhythia: the rhythia.com browser, skin packs (`.rhs`) with
backgrounds, videos and HUD layouts, Sudden Death, pitch lock, rebindable keys, colorset editor, offsets,
map filters and collections, and replay analysis. Details in [NOTICE.md](NOTICE.md).

---

## Screenshots

**Replays with hitboxes, cursor path and a comparison with your best**

<img src="docs/media/replay.jpg" alt="A replay with hitboxes, the cursor's path and a second cursor of the best run" width="100%"/>

**Browse both map sources with previews**

<img src="docs/media/browse.jpg" alt="Browsing maps of rhythia.com and Community" width="100%"/>

**Your maps as a wide grid**

<img src="docs/media/grid.jpg" alt="The map list as a grid of covers" width="100%"/>

**Edit a map**

<img src="docs/media/edit.jpg" alt="Editing difficulty, BPM, tags and cover" width="100%"/>

**Combo numbers and colors by snap**

<img src="docs/media/looks.jpg" alt="Gameplay with numbered, colored notes" width="100%"/>

**Live settings preview**

<img src="docs/media/settings.jpg" alt="Settings preview playing notes and the HUD" width="100%"/>

**Skins show like in game**

<img src="docs/media/settings-skin.jpg" alt="Settings preview with a skin pack" width="100%"/>

**Now playing on Home**

<img src="docs/media/home.jpg" alt="Home with the now-playing card" width="100%"/>

**Gameplay**

<img src="docs/media/gameplay.jpg" alt="Gameplay" width="100%"/>

A short gameplay video is on the [website](https://ahplace2.github.io/RhythiaPlus/).

---

## Download

> [!IMPORTANT]
> **Do not** clone this repository to play the game. Use the download links below instead.

| Platform | Direct Download |
|---|---|
| **Windows** | [windows.zip](https://github.com/AhPlace2/RhythiaPlus/releases/latest/download/windows.zip) or the installer from the [latest release](https://github.com/AhPlace2/RhythiaPlus/releases/latest) |
| **Linux** | [linux.zip](https://github.com/AhPlace2/RhythiaPlus/releases/latest/download/linux.zip) |
| **macOS** | [macos.zip](https://github.com/AhPlace2/RhythiaPlus/releases/latest/download/macos.zip) (unsigned) |

All versions are on the [releases page](https://github.com/AhPlace2/RhythiaPlus/releases).

---

## Setup

### Windows

1. Download `windows.zip` (or run the installer).
2. Extract the `.zip` file to a folder of your choice.
3. Run `RhythiaPlus.exe`.

> [!WARNING]
> You **must** have the [Visual C++ Redistributable](https://aka.ms/vs/17/release/vc_redist.x64.exe) installed to run the game on Windows!

### Linux

1. Download `linux.zip`.
2. Extract it, for example:
   ```bash
   cd $HOME/Downloads
   unzip -d RhythiaPlus linux.zip
   ```
3. Run the game:
   ```bash
   cd RhythiaPlus
   chmod +x RhythiaPlus.x86_64
   ./RhythiaPlus.x86_64
   ```

### macOS

The macOS build is not signed, so macOS blocks it the first time:

1. Extract `macos.zip` and open the app. macOS says it cannot check it; close the message.
2. Open **System Settings → Privacy & Security**, scroll down and click **Open Anyway** next to the app's name.

On macOS 14 and older you can also right-click the app and choose **Open**.

### Invisible notes or a flickering picture?

Some graphics cards, mostly older Intel ones, have trouble with the normal renderer. Compatibility mode draws with OpenGL instead:

- **Windows:** run `RhythiaPlus (Compatibility mode).bat` next to the game, or the Start Menu shortcut of the same name if you used the installer.
- **Linux:** run `./compatibility-mode.sh` next to the game.
- **macOS:** start the app in Terminal with `open "Rhythia Plus.app" --args --rendering-method gl_compatibility --rendering-driver opengl3`.

---

## Coming from Rhythia

Rhythia Plus keeps its data separate from Rhythia, so both can be installed side by side.

On the first start, Rhythia Plus finds an existing Rhythia install and offers to copy your **maps, scores, replays, skins
and settings**. The game restarts once and your Rhythia folder is left untouched. You can run the import later from
**Settings → Other → Import from Rhythia**.

---

## User Folder

Your maps, replays, skins, and settings are stored separately from the game installation:

| Platform | Path |
|---|---|
| **Windows** | `%appdata%\RhythiaPlus` |
| **Linux** | `~/.local/share/RhythiaPlus` |

Scores are in `pbs`. If they were made before the new scoring, the originals are kept in `pbs_old_scoring`.

You can also open it from the **User Folder** button in the game, or move it in **Settings → Other → Set User Folder Path**.

---

## Getting Maps

- Open **Browse** in the top bar (`Ctrl+B`), turn **rhythia.com** and **Community** on or off (with both on, every map shows where it is from), search for a map, click it to hear a preview and press **Download**.
  The download notification takes you straight to the map in Play.
- Or drag and drop `.sspm`, `.phxm`, `.rhm` or `.zip` map pack files onto the game window, or use the **Import** button in Play.
- To change a map's difficulty, BPM, tags or cover, right-click it in Play and choose **Edit**.
- To give a map a video, put it in the map's folder (`maps` in the [user folder](#user-folder)) as `video.mp4`.
- Got a replay (`.phxr`) from someone? Drop it onto the window to watch it, or use **Replays → Import** in Play. You need the same map.
- Found maps on Discord? Copy the attachment links, then press **Import** in Play: links on the clipboard are filled in for you (or press **Paste**). Press **Import** in the popup and the maps download and install.

---

## Development

### Prerequisites

| Tool | Version | Notes |
|---|---|---|
| [Godot Engine](https://godotengine.org/download) | **4.7** | .NET (C#) build required |
| [.NET SDK](https://dotnet.microsoft.com/download) | **10.0** | |
| [Git LFS](https://git-lfs.github.com/) | Latest | Required for large binary assets |

### Getting started

```bash
git clone https://github.com/AhPlace2/RhythiaPlus.git
cd RhythiaPlus
git lfs pull
dotnet tool restore
```

Then build once, before opening `project.godot` in **Godot 4.7 (.NET)**:

```bash
dotnet build
```

The first build downloads the video decoder for your system (25-50 MB, see `tools/VideoDecoder.targets`). Without a
connection the game still builds and runs, only without videos. To export for other systems, get all of them with
`dotnet build -p:VideoDecoderFor=all`.

### Checks

`tools/qa.ps1` builds the project, checks formatting and runs the in-game smoke tests, which click through the real UI and
play maps on autoplay:

```powershell
./tools/qa.ps1
```

Format before committing:

```bash
dotnet format Rhythia.csproj
dotnet csharpier format .
```

### Project Structure

```
├── addons/          # Video decoder
├── docs/            # Website (GitHub Pages) and README media
├── fonts/           # Font assets
├── installer/       # Inno Setup installer script
├── meshes/          # 3D mesh assets
├── prefabs/         # Reusable scene prefabs (UI elements, etc.)
├── scenes/          # Main game scenes (menu, game, results, etc.)
├── scripts/         # C# source code
│   ├── database/    # Database / persistence layer
│   ├── game/        # Core gameplay (attempts, renderers, mods, judgments)
│   ├── map/         # Map parsing and management
│   ├── tests/       # In-game smoke tests
│   ├── ui/          # UI components and notifications
│   └── util/        # Utility / helper classes
├── sounds/          # Audio assets
├── textures/        # Texture and image assets
├── themes/          # Godot UI themes
├── tools/           # QA script, test data and the video decoder download
└── user/            # Default user data scaffold
```

Contributions are welcome. Open an issue first for large changes, keep pull requests focused, and state any AI usage.

---

## Credits

Rhythia Plus is built on [Rhythia](https://github.com/Rhythia/Client) (formerly *Sound Space Plus*) by the Rhythia Org and
its contributors. All credit for the original game goes to them. Maps in the Browse menu come from
[rhythia.com](https://rhythia.com) and the community library at `rhythia-api.nyarw.moe`, and belong to their mappers.

Videos are decoded by [GDE GoZen](https://github.com/Rhythia/gde_gozen) and [FFmpeg](https://ffmpeg.org).

---

## License

Rhythia Plus is licensed under the [GNU Affero General Public License v3.0](LICENSE), the same license as Rhythia.
The source code of every release is available in this repository at that release's tag.
