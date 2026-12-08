# ToolRow

**The quick-launch toolbar Windows 11 took away – back, and better.**

[Deutsch](README.de.md) · [Download](https://github.com/madmus2025/ToolRow/releases/latest)

In Windows 10 you could put a folder of shortcuts on the taskbar as a toolbar. Windows 11 dropped that.
ToolRow brings it back as a slim icon bar right next to the taskbar. It reserves its space like the taskbar does,
so maximized windows stay clear of it, and it fits in with the glass look of Windows 11.

![ToolRow above the Windows 11 taskbar](docs/screenshots/hero.png)

- One small `.exe`, no installation. Needs only the .NET Framework 4.8, which ships with Windows 10 and 11.
- Imports your old Windows 10 toolbar on the first start, in the order you had it.
- Interface in English and German, switchable in the settings.

## What goes on the bar

Not just programs. Anything you can open in Windows fits on the bar:

![A drive, a folder, a spreadsheet and a website next to the apps](docs/screenshots/kinds.png)

- **Programs** and **Store apps**.
- **Files** and documents. They open in their usual app.
- **Folders** and **whole drives**. They open in Explorer, and files dropped onto them are copied there.
- **Websites (URLs):** drag a link or the address from the browser onto the bar, or right-click → *Add* → *Website (URL) …*
- **Shortcuts** (`.lnk`, `.url`), including the ones from your old toolbar. ToolRow keeps its own copy, so the icon still works after the original is deleted.
- **Groups** and **separators** to keep a long bar tidy.

## Any edge, any screen

Put the bar where it suits you: **bottom, top, left or right** of any monitor, or let it **float** freely.
On the left and right it becomes a vertical column. If the icons don't fit in one row, the bar adds a second one.
The icons sit at the start, in the center or at the end of the bar: left, center or right, and on a vertical bar top, middle or bottom.

<table>
  <tr>
    <td><img src="docs/screenshots/pos-top.png" alt="ToolRow at the top of the screen"><br><sub>Top, centered, dark</sub></td>
    <td><img src="docs/screenshots/pos-left.png" alt="ToolRow as a vertical bar on the left"><br><sub>Left, vertical</sub></td>
  </tr>
  <tr>
    <td><img src="docs/screenshots/pos-right.png" alt="ToolRow as a vertical bar on the right, light theme"><br><sub>Right, light</sub></td>
    <td><img src="docs/screenshots/pos-float.png" alt="ToolRow as a floating bar"><br><sub>Floating, drag it by its grip</sub></td>
  </tr>
</table>

With several monitors you choose the screen, for example a vertical bar on the left of your second monitor
while the main screen stays untouched:

![ToolRow on the left edge of the left monitor in a three-monitor setup](docs/screenshots/multi-monitor.png)

## Drag & drop

![Dropping a folder between two icons](docs/screenshots/drag-drop.png)

- **Add:** drop a program, file, folder, drive or link (from Explorer, the Start menu or the browser) **between** two icons.
  A line shows where it will land. Or right-click → *Add* → program or file, folder or drive, website or installed app.
- **Sort:** grab an icon and move it.
- **Open with:** drop a file **onto** a program icon and the program opens it.
- **Copy to:** drop files **onto** a folder icon and they are copied there.
- **Group:** drag an icon onto another and hold it there for a moment.
- **Remove:** right-click → *Remove from the bar*. Changed your mind? Right-click → *Undo*.

Removing only takes the entry off the bar, never the program or the original file.
To avoid moving icons by accident: right-click → *Lock the bar*.

## Groups

Keep the bar short: a group opens as a list. *Launch all* starts everything in it at once,
for example your whole set of tools for one project. Drag something onto a group, wait a moment and it opens.

![An open group with four apps](docs/screenshots/group.png)

## Quick search

**Ctrl+Alt+Space** (or a click on the tray icon) opens a search in the middle of the screen.

![The quick search](docs/screenshots/search.png)

- Finds every icon on the bar and, if you like, every installed app, including Store apps.
  Word beginnings and initials are enough: `vsc` or `vis co` finds Visual Studio Code.
- With an empty search field, the programs you used last are at the top.
- Calculates: type `17*23+4`, Enter copies the result.
- Opens web addresses and paths directly (`www.example.com`, `https://…`, `C:\Temp`).
- Enter launches, Shift+Enter runs as administrator, **Ctrl+Enter adds the app to the bar**,
  Alt+Enter opens its location, Esc closes.

## Mouse and keyboard

| Action | Result |
|---|---|
| Click | Open the program, file, folder, drive or website |
| Shift + click | Run as administrator |
| Ctrl + click | Open the location in Explorer |
| Middle click | Open (on a group: launch all) |
| Right-click | Menu: rename, edit, remove, group, separator, settings … |
| Hover | Shows the name |

## Settings

Right-click → *Settings …*

![The settings window](docs/screenshots/settings.png)

Language, position, icon alignment, screen, icon size (16 to 48 px), light or dark (or following Windows), glass effect,
the search hotkey, whether the search includes all installed apps, lock, start with Windows and the data folder.
The language starts on *Automatic* and follows the Windows display language.

## Your data, backup and sync

- Everything is stored in `%APPDATA%\ToolRow`: `items.json` plus copies of the shortcuts in `Links`.
  After the import the bar no longer depends on the old toolbar folder.
- Every save keeps the previous version as `items.json.bak`. If `items.json` is busy at logon (a virus scanner or sync program holding it),
  ToolRow waits and tries again instead of showing an empty bar, and it saves nothing until the bar is loaded.
- **Export / import a backup** (right-click → *More*) writes or reads a ZIP file.
- **Sync:** point the data folder to OneDrive, Dropbox or any synced folder and every PC gets the same bar.
  Changes from another PC show up automatically. Position, size and colors stay separate per PC.
- **Portable:** put an empty file `portable.txt` next to `ToolRow.exe` and the data goes to the `Data` folder beside it.

## Moving from Windows 10

1. Start `ToolRow.exe` while the old toolbar is still on the taskbar. ToolRow finds it and takes over the icons
   in the same order. (Later: right-click → *More* → *Import folder …*)
2. When everything looks right, remove the old toolbar: right-click the taskbar → *Toolbars* → untick it.
3. Moving to a new PC: export a backup and import it there, or share the data folder via sync.
   Turn on *Start with Windows* in the settings.

## Command line

- `ToolRow.exe /search` opens the search (starting ToolRow if needed), handy for a mouse button or a launcher.
- `ToolRow.exe /exit` closes ToolRow cleanly.

## Download and first start

Get `ToolRow.exe` from the [releases](https://github.com/madmus2025/ToolRow/releases/latest) and put it in a folder of your choice.
The exe is not code-signed, so Windows SmartScreen may warn on the first start: *More info* → *Run anyway*.
If you prefer, build it yourself from the source (see below), it takes a few seconds.
You can move or rename the folder later, even while ToolRow is running: *Start with Windows* follows it to the new place.

## Building

No Visual Studio needed: the C# compiler that comes with the .NET Framework is enough. In PowerShell:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

This creates `ToolRow.exe` and closes a running instance first. The source is in `src\`.
The README screenshots are rendered by `tools\make-screenshots.ps1` with demo icons, using ToolRow's real drawing code.
If something goes wrong at runtime, the details are in `%APPDATA%\ToolRow\error.log`.

## License

MIT, see [LICENSE](LICENSE).
