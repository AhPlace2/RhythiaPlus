<p align="center">
  <img src="docs/media/icon.png" alt="Rhythia Plus" width="180"/>
</p>

<h1 align="center">Rhythia Plus</h1>

<h3 align="center">A free rhythm game where you move your mouse across a 3×3 grid, now with song previews, a settings preview that plays like the game, custom hit sounds and more.</h3>

<p align="center">
  <a href="https://github.com/AhPlace2/RhythiaPlus/releases/latest"><img src="https://img.shields.io/github/v/release/AhPlace2/RhythiaPlus?label=Download&color=ff2a4a" alt="Latest release"></a>
  <a href="https://ahplace2.github.io/RhythiaPlus/"><img src="https://img.shields.io/badge/Website-ahplace2.github.io-ff2a4a" alt="Website"></a>
  <a href="https://godotengine.org/download"><img src="https://img.shields.io/badge/Godot-4.7-%23478CBF?logo=godot-engine&logoColor=white" alt="Godot 4.7"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-AGPL--3.0-blue" alt="AGPL-3.0"></a>
</p>

<p align="center">
  <img src="docs/media/gameplay.gif" alt="Rhythia Plus gameplay" width="520"/>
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
- [Installation](#installation)
- [Coming from Rhythia](#coming-from-rhythia)
- [User Folder](#user-folder)
- [Getting Maps](#getting-maps)
- [Development](#development)
- [Credits](#credits)
- [License](#license)

---

## What's new in Plus

Made for Rhythia Plus:

- **Song previews in Browse:** click a map from rhythia.com to hear it before you download it. A details panel shows the cover, stats and download button, the list scrolls smoothly and loads more as you go, and the download notification opens the new map straight in Play.
- **A settings preview that plays like the game:** Rhythia already had a settings preview (*Toggle Live Preview*), but it was a still picture of the grid and HUD with the skin's images. In Plus it plays: notes, cursor and camera move, so approach rate and distance, fade in/out, note size and opacity, pushback, FOV, camera parallax and cursor scale show as you change them. The HUD plays along too: score, combo, accuracy, hit and miss popups, the health bar with its easing, and HUD toggles apply instantly. The selected skin now shows like in game, installed skin packs included: its background pictures, video and color, the space under them (like a pack's grid), hit effect, HUD font, text colors and sizes, and its HUD layout, laid out for the shape of your game window.
- **Custom hit and miss sounds:** pick an mp3, ogg or wav with *Choose File* in Settings → Audio, or drag the file onto the Hit Sound File / Miss Sound File setting.
- **Now-playing card** with the song cover on Home (hover the song title to see it again).
- **Sort by Date Added** to find your newest maps.
- **Import maps from Discord links:** copy Discord attachment links (one or many), press **Import** in Play and they are already filled in. Rhythia Plus downloads and installs them. `.zip` map packs are unpacked too, from links, the file picker or drag and drop. Only `cdn.discordapp.com` and `media.discordapp.net` links are downloaded.
- **Quality of life:** settings search, `Ctrl+1…9` / `Ctrl+Tab` menu shortcuts, larger clickable notifications, modifiers laid out in columns of three.
- **Own user folder** and a one-click import from an existing Rhythia install. Discord shows the Rhythia Plus name and icon.
- **Fixes**, including a crash on exit in release builds and several map metadata issues.

Also added: features the open-source Rhythia client did not have, rebuilt to match the Steam version of Rhythia. These are not Rhythia Plus ideas:

- In-game browser for rhythia.com maps (with the difficulty filter and sorts), skin packs (.rhs), notes, colorsets, cursors and borders. Skin packs install as a new skin with their cursor, cursor trail, border, note image or 3D note model (from Steam's Note Builder), hit sound, colors, background and HUD font, plus their HUD style: cursor, trail, border, bar and panel colors and opacities, hidden HUD parts, text and combo colors, a shrinking trail and the background effect. Their gameplay settings (approach rate and distance, FOV, parallax, fade, note and cursor size, pushback, trail, background color) go into a new settings profile named after the pack, along with death slowdown and the replay overlay toggle. Also rebuilt to match the Steam version for these packs: backgrounds made of several pictures, each placed, sized, turned, mirrored and tinted on the screen or in the space, over the pack's background color and mixed like Steam does; mp4 and mov background videos (on Windows, through the video decoder built into Windows), splash and break hit effects, half ghost, chevron and ray backgrounds, the moving grid background drawn over the pictures in the accent color, with the pack's cell size, gap, speed and fade (an approximation on the game's own grid space; line width stays the space's own), panel gap and angle, text and combo sizes, the combo's height, a gradient and shrinking cursor trail, grade and pause counters on the left panel, the fail vignette, and the pack's HUD layout: each HUD part in its own size and color, hidden, or placed anywhere on the screen. Not imported: borders or colorsets built into Steam Rhythia, which are not in the pack file, HUD parts moved to the other side panel (they stay in their own), and the sine wave background, which none of the packs checked uses and whose look is unknown (it shows the waves space), and a few settings with no counterpart (grid parallax, bounded camera spin, the leaderboard toggle, and the points and mods lines of the Steam HUD)
- Sudden Death modifier, pitch lock, rebindable keys, colorset editor, playfield offset and per-map offset
- Map filters and collections
- Replay analysis overlay

The full list is in [NOTICE.md](NOTICE.md) and the git history.

---

## Screenshots

| Home with the now-playing card | Song list and modifiers |
|---|---|
| ![Home with the now-playing card](docs/media/home.jpg) | ![Song list and modifiers](docs/media/play.jpg) |
| **Browse rhythia.com with previews** | **Filters and collections** |
| ![Browse](docs/media/browse.jpg) | ![Filters](docs/media/filters.jpg) |
| **Settings preview playing notes and the HUD** | **The preview playing a skin pack's background video** |
| ![Settings preview playing notes and the HUD](docs/media/settings.jpg) | ![Settings preview with a skin pack](docs/media/settings-skin.jpg) |
| **Your own hit and miss sounds** | |
| ![Hit and miss sound picker](docs/media/sounds.jpg) | |

<p align="center">
  <img src="docs/media/gameplay.jpg" alt="Gameplay" width="640"/>
</p>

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

## Installation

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

The macOS build is not signed. After extracting, right-click the app and choose **Open** the first time.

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

You can also open it from the **User Folder** button in the game, or move it in **Settings → Other → Set User Folder Path**.

---

## Getting Maps

- Open **Browse** in the top bar, search for a map, click it to hear a preview and press **Download**.
  The download notification takes you straight to the map in Play.
- Or drag and drop `.sspm`, `.phxm`, `.rhm` or `.zip` map pack files onto the game window, or use the **Import** button in Play.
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

Then open `project.godot` in **Godot 4.7 (.NET)**.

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
├── tools/           # QA script
└── user/            # Default user data scaffold
```

Contributions are welcome. Open an issue first for large changes, keep pull requests focused, and state any AI usage.

---

## Credits

Rhythia Plus is built on [Rhythia](https://github.com/Rhythia/Client) (formerly *Sound Space Plus*) by the Rhythia Org and
its contributors. All credit for the original game goes to them. Maps in the Browse menu come from
[rhythia.com](https://rhythia.com) and belong to their mappers.

---

## License

Rhythia Plus is licensed under the [GNU Affero General Public License v3.0](LICENSE), the same license as Rhythia.
The source code of every release is available in this repository at that release's tag.
