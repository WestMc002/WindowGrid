# WindowGrid

[Deutsche Fassung](README.md) · **English**

<table>
  <tr>
    <td><img src="Screenshots/hell.png" alt="Settings, light mode"></td>
    <td><img src="Screenshots/dunkel.png" alt="Settings, dark mode"></td>
  </tr>
  <tr>
    <td align="center">Light</td>
    <td align="center">Dark</td>
  </tr>
</table>

Author: Günther Schoder · [www.westmc002.de](https://www.westmc002.de)

Arrange windows on a grid while dragging them – a modern remake of the classic WindowGrid idea for Windows 10 and 11. Drag a window by its title bar, press **Space**, and a grid appears on the monitor. Select the cells the window should cover and release the mouse button – the window fills exactly that area.

The screenshots show the German interface; the program also comes in English and Slovak.

## Features

- **Resize on the grid:** hold Space, move to the start cell, release Space, then drag out the size – the selection is shown in the Windows accent color with its size in pixels and cells. The right mouse button works instead of Space, e.g. in programs that capture the keyboard themselves
- **Move on the grid:** press Ctrl while dragging – the window keeps its size and snaps to the grid lines
- **Free cells to the screen edge:** dashed measuring lines show how many cells are free on each side; equal margins are highlighted
- **Center** with one key (default C)
- **Finer or coarser grid** with the mouse wheel (from 1/16 to 4 ×)
- **Quick zones 1–9:** jump to a stored area with a digit key, Shift+digit saves the current selection; editor with preview
- **Layouts (idea by Vaso73):** set up zones with shared dividers and link them to the quick zones; comes with “Halves” and “Thirds”
- **Quick zones without the mouse:** Ctrl+Win+Alt+1–9 moves the active window to a quick zone
- **Fill the rest of the screen:** when a window fills a whole side, WindowGrid offers the other open windows for the free strip next to it
- **Grid per monitor:** individual columns and rows for each monitor
- **Exceptions:** programs in which WindowGrid stays out of the way
- **Fine-tuning with the arrow keys**
- **Repeat the last selection:** press Space twice quickly
- **All keys freely assignable**
- **Languages:** German, English and Slovak – automatically from the Windows display language or set by hand; more languages when someone contributes them
- Works on **multiple monitors** and with **per-monitor DPI scaling**
- **Tray icon** with a Windows 11 style menu, light/dark mode and Windows accent color
- **Autostart** without administrator rights; when you drag a window of an elevated program, WindowGrid offers to restart with administrator rights each time, or use “Restart as administrator” in the tray menu
- **Updates:** checks GitHub for a new version shortly after every start and updates itself with one click or, optionally, automatically when idle (updates are signed and only installed with a valid signature; a failed automatic update is not repeated until the next program start) – settings are kept
- **Export/import** of the settings, e.g. for a second PC
- **No installation:** extract and start – settings are stored in `%LOCALAPPDATA%\WindowGrid\WindowGrid.ini`

The full manual is in [Manual.txt](Manual.txt) (German: [Anleitung.txt](Anleitung.txt)).

## Installation

1. Download the ZIP `WindowGrid-<version>.zip` from the [Releases](https://github.com/WestMc002/WindowGrid/releases).
2. Extract it into a folder of its own with write access (e.g. `C:\Tools\WindowGrid`) and start `WindowGrid.exe` – no installation required. Settings are stored in `%LOCALAPPDATA%\WindowGrid\WindowGrid.ini`.
3. Optional: enable “Start with Windows” in the settings.

Requirements: Windows 10 or 11 with .NET Framework 4.x (included in Windows).

Tip for Windows 11: turn off the snap layouts at the top of the screen (Settings › System › Multitasking) so they don't overlap the grid. The settings window has a button for this.

## Building from source

Run `Erstellen.bat` in the project folder. It

- compiles with the C# compiler of .NET Framework 4 (no other software needed),
- assigns the version number automatically (Major.Minor.Year.MonthDay),
- keeps the previous EXE and backs up the project to `Backup`,
- finally asks for “1 Nur Testbau” (test build only) or “2 Release” (no answer within 10 seconds = 1). “2 Release” also creates the signed package and starts a test VM; this only works with the publisher's signing key, for your own build “1 Nur Testbau” is enough.

## Screenshots

<table>
  <tr>
    <td><img src="Screenshots/raster-hell.png" alt="Grid while dragging, light"></td>
    <td><img src="Screenshots/raster-dunkel.png" alt="Grid while dragging, dark"></td>
  </tr>
  <tr><td colspan="2" align="center">Resizing on the grid</td></tr>
  <tr>
    <td><img src="Screenshots/zentriert-hell.png" alt="Centered window, light"></td>
    <td><img src="Screenshots/zentriert-dunkel.png" alt="Centered window, dark"></td>
  </tr>
  <tr><td colspan="2" align="center">Centered, equal margins highlighted</td></tr>
  <tr>
    <td><img src="Screenshots/layouts-hell.png" alt="Layouts, light"></td>
    <td><img src="Screenshots/layouts-dunkel.png" alt="Layouts, dark"></td>
  </tr>
  <tr><td colspan="2" align="center">Layouts with shared dividers</td></tr>
  <tr>
    <td><img src="Screenshots/zonen-hell.png" alt="Quick zones, light"></td>
    <td><img src="Screenshots/zonen-dunkel.png" alt="Quick zones, dark"></td>
  </tr>
  <tr><td colspan="2" align="center">Quick zone editor</td></tr>
  <tr>
    <td><img src="Screenshots/menue-hell.png" alt="Tray menu, light"></td>
    <td><img src="Screenshots/menue-dunkel.png" alt="Tray menu, dark"></td>
  </tr>
  <tr><td colspan="2" align="center">Tray menu</td></tr>
  <tr>
    <td><img src="Screenshots/info-hell.png" alt="About, light"></td>
    <td><img src="Screenshots/info-dunkel.png" alt="About, dark"></td>
  </tr>
  <tr><td colspan="2" align="center">About WindowGrid</td></tr>
</table>

## Project structure

| Folder / file | Content |
|---|---|
| `Quellcode` | C# source code and manifest |
| `Resources` | embedded resources (icon, logo) |
| `Screenshots` | images for this page |
| `Release` | signed release package (ZIP and manifest) |
| `Erstellen.bat` | build script |
| `Anleitung.txt` | manual (German) |
| `Manual.txt` | manual (English) |

## Contributors

Thanks to [Vaso73](https://github.com/Vaso73) for the English and Slovak translation of the interface and the window picker for the rest of the screen (pull request #1).

## License

GNU General Public License v3.0 or later – [LICENSE](LICENSE).

© 2026 Günther Schoder

**Exception:** The GS logo (`Resources/GS-Logo.png`) is excluded from the GPL. All rights reserved; it may only be redistributed unchanged together with this program.

This project is an independent remake inspired by the freeware WindowGrid (2016). It contains no code from it and is not affiliated with its author.

This project is not affiliated with or endorsed by Microsoft; Windows is a trademark of Microsoft Corporation.
