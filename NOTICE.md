# Notice

**Rhythia Plus** is a modified version of [Rhythia](https://github.com/Rhythia/Client)
(formerly *Sound Space Plus*), created by the Rhythia Org and its contributors.

It is distributed under the same license, the
[GNU Affero General Public License v3.0](LICENSE). The complete source code of every
release is available from this repository at that release's tag.

Rhythia Plus is not made by, affiliated with, or endorsed by the Rhythia Org,
CAPO Games, Steam Rhythia or rhythia.com. Maps shown in the in-game Browse menu are
downloaded from rhythia.com or the community library at rhythia-api.nyarw.moe and belong
to their respective mappers.

## Video decoder

Builds come with [GDE GoZen](https://github.com/Rhythia/gde_gozen) v0.1.0, unchanged: the Rhythia Org's version of
[GDE GoZen](https://github.com/VoylinsGamedevJourney/gde_gozen) by Voylin's Gamedev Journey. It contains libraries from the
[FFmpeg](https://ffmpeg.org) project. Both are under the
[GNU Lesser General Public License v2.1](addons/gde_gozen/LICENSE).

It is a separate library file, `libgozen`, which you can replace with your own build. Its source code and how to build
it: <https://github.com/Rhythia/gde_gozen/tree/v0.1.0>.

## Modifications

Modified by AhPlace2, starting 2026-12-04. Changes compared to the upstream `indev` branch:

- Renamed to Rhythia Plus, with its own user folder, installer ID and update channel,
  and a one-time import of maps, scores and settings from an existing Rhythia install
- In-game browser for rhythia.com maps, skin packs (.rhs), notes, colorsets, cursors and borders (as in the
  Steam version of Rhythia), with the difficulty filter; skin packs and note images are converted to Rhythia Plus skins, plus song previews, a details panel and one-click download that opens the map in Play
- Community maps as a second source in the browser, with the card layout, both based on the upstream `map-browser` branch
- Scoring based on the upstream `score-overhaul` branch: a perfect run is worth 1,000,000, with hit timings and grades;
  scores from before are converted, from their replay where there is one
- Map videos behind the notes, in time with the song, with a dim setting and switches for all maps or one; based on the
  idea and decoder of the upstream `map-browser` branch, with its own player
- Play menu: map filters and collections popup, Date Added and Note Count sort, per-map offset, wide grid, right-click menu,
  map editing (difficulty, BPM, tags, cover), bookmarks
- Modifiers: Perfection, Reverse, Spin Notes, Click
- Note looks (combo numbers, snap colors, next note highlight, hit and miss animations), own menu font, song pitch,
  countdown after a pause
- Gameplay: Sudden Death modifier, pitch lock, incompatible-modifier handling,
  rebindable keys, colorset editor, playfield offset, skinnable cursor trail
  (rebuilt to match the Steam version of Rhythia)
- Replay analysis overlay (hit timing bar, miss markers, difficulty graph, hitboxes, cursor path, frame times), comparing
  two runs, playback speed, jumping between misses, a list of replays with import and export, and a choice of which to keep
- Settings search, top bar keyboard shortcuts, larger clickable notifications, a "now playing" card with the song cover on the Home tab
- The settings preview (a still picture in Rhythia) now plays: moving notes, camera, cursor and HUD
  (popups, health bar, counters), and it shows the selected skin like in game (background, video, hit effect,
  HUD style and layout)
- Custom hit and miss sounds chosen in game (file picker or drag and drop)
- Discord status (already in Rhythia) now uses the Rhythia Plus name and icon, with map covers and a download button
- Modifiers in columns of three; Rhythia Plus credits, its own issue tracker for feedback
- Bug fixes, including a crash on exit in release builds and several map metadata issues
- In-game smoke tests and a QA script (`tools/qa.ps1`)
- Several open upstream pull requests merged early (#156, #184, #189, #190, #191,
  #205, #206, #207, #210)

The full list of changes is the git history of this repository.
