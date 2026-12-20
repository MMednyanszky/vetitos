# Hymn Projector (Énekvetítő)

*[Magyar változat → README.hu.md](README.hu.md)*

A Windows 10/11 application for projecting hymns (and images and videos) onto a projector. Hymns are loaded from a UTF-8 text file and shown on a black background in white text in a full-screen window. The control window and the projection window are separate, so the operator works on their own screen while the audience sees only the projected content. The goal is speed, even on low-end computers.

## Features

- Load hymns from a text file, split into verses, with configurable separators
- Separate control window and projection window, with display selection (projector, second monitor)
- Full screen on the chosen display; Esc returns to windowed mode
- Text automatically fits the largest possible font size, also when resized
- Adjustable font, maximum font size, text color, background color and light/dark theme
- Previous / next verse buttons and keys
- Playlist: a saved, pre-arranged order of hymns, images and videos
- **Interface languages: English and Hungarian built in; more can be added without recompiling**
- Clear error messages for faulty files; the application does not crash

## Quick start

1. Run `EnekVetito.exe`. On start it loads the last used hymn file, or the sample file in `sample\` (`hymns_en.txt` for English, `enekek.txt` for Hungarian).
2. Click **Open hymn file…** (Ctrl+O) and choose your own hymn file.
3. In the **Projection display** list choose the projector, then click **Start projection**.
4. Use **Full screen** (or the “Full screen on start” checkbox) to fill the display.
5. Pick a hymn from the list and step with **Previous verse** / **Next verse**.

For multiple displays set Windows to “Extend these displays” (Win+P). In duplicate mode the program sees only one display.

## Languages

The interface follows the Windows display language by default (English is used if the language is not available). You can change it in **Settings → Language**; the change takes effect after restarting the application. The choice is saved in `settings.json`.

### Adding a new language (no programming needed)

1. Copy `lang\_template.json` to `lang\<code>.json` next to the exe, e.g. `lang\de.json` for German (use the two-letter ISO 639-1 code, which is what Windows reports for the display language).
2. Translate the **values** (the text on the right). Do **not** change the keys (the text on the left).
3. Set `_name` to the name of the language as it should appear in the list, e.g. `"_name": "Deutsch"`.
4. Keep the placeholders `{0}`, `{1}`, … exactly as they are; they are replaced by numbers or names at run time. You may move them within the sentence.
5. Start the program and pick your language in **Settings → Language**.

Missing keys fall back to English, and a broken language file is ignored, so a partial translation is safe. Pull requests with new `lang\*.json` files are welcome.

For developers: all user-visible text lives in `Services\Strings.En.cs` and `Services\Strings.Hu.cs` (same keys in both). Code uses `I18n.T("Key")` / `I18n.F("Key", args)`, XAML uses `{loc:Loc Key}`.

> The hymn file, the separators, and the `.enekrend` playlist extension are language-independent, so files stay compatible between languages.

## The hymn file format

The hymn file is plain text in **UTF-8** encoding (Notepad → Save As → Encoding: UTF-8). Accented letters and other Unicode characters, including non-Latin scripts, are supported. UTF-16 and invalid UTF-8 files are rejected with a clear message.

### Separators (defaults)

| Element         | Default | Meaning                      |
| --------------- | ------- | ---------------------------- |
| Hymn separator  | `#`     | Start of a new hymn          |
| Verse separator | `\|`    | Boundary between verses      |
| Line separator  | `/`     | Line break within a verse    |

### Rules

- Every hymn starts with a **hymn number** of 1–4 digits (0–9999). The number may be followed by a space or `.`, `:`, `)`. Example: `#12 First line/Second line|New verse`.
- Real line breaks in the file behave like **spaces**, so the file can be wrapped freely, unless a separator contains `\n` (see below).
- Empty lines and empty verses are skipped.
- A faulty hymn block (missing or too long number, no text) is skipped and reported; the other hymns still load. The **View messages…** button shows details.
- Duplicate numbers produce a warning, but both hymns appear in the list.
- There is no title, only a number and the text.

### Example

```
#1 Amazing grace! How sweet the sound/That saved a wretch like me!/I once was lost, but now am found;/Was blind, but now I see.
|
'Twas grace that taught my heart to fear,/And grace my fears relieved;/How precious did that grace appear/The hour I first believed.

#2 Praise God, from whom all blessings flow;/Praise Him, all creatures here below;/Praise Him above, ye heavenly host;/Praise Father, Son, and Holy Ghost. Amen.
```

The full samples are in `sample\hymns_en.txt` and `sample\enekek.txt`.

### Custom separators

Open the **Settings** section at the bottom of the main window, edit the three separators (line, verse, hymn), and click **Apply and reload**. The program validates the values, re-reads the file and saves the setting. **Default** restores `/`, `|`, `#`.

- A separator can be several characters long (e.g. `###`, `§§`).
- Escape sequences: `\n` (new line), `\t` (tab), `\\` (backslash), `\u00A7` (Unicode character, here `§`).
- It cannot be empty and cannot contain digits.
- A coarser separator (hymn > verse > line) must not be identical to, or part of, a finer one. A finer separator may be part of a coarser one (e.g. line: `\n`, verse: `\n\n`).

Example of a newline-based format (line = `\n`, verse = `\n\n`, hymn = `###`):

```
###12
First line
Second line

First line of the next verse
###13
...
```

## Playlist

On the **Playlist** tab you can prepare the order of the service in advance, for example the day before.

- **Add a hymn:** with the “Add to playlist” button for the selected hymn, or by typing numbers (e.g. `12, 45, 100`).
- **Images and videos:** with the **＋ Image…** and **＋ Video…** buttons, several files at once.
- **Order:** move items with ▲ and ▼; delete with the **Delete** button or the Delete key.
- **Project from here:** with the button or by double-clicking an item.
- **Saving:** to a `.enekrend` file (readable JSON). The last used playlist is opened automatically at start.
- **Advancing:** if “At the end of a hymn, advance to the next playlist item” is on, the Next verse button after the last verse moves to the next item, and backwards it jumps to the last verse of the previous hymn. The **Previous item** / **Next item** buttons always work.
- **Missing items:** if a hymn or file is not found, the item is marked “⚠ missing”; the program does not crash.
- **Unsaved changes:** the program asks when closing or switching.

Images and videos are stored with a **relative path** to the playlist file when possible, so a playlist with its media in one folder (or on a USB drive) stays portable. Hymns are identified by **number**, and the hymn file path is stored as well.

### Blank screen between two hymns

The simplest solution is a black image: create a black PNG (e.g. 1920×1080) and add it to the playlist with **＋ Image…** wherever you need a blank screen. You can add the same image many times.

### Images and videos

- **Images:** stretched proportionally on a black background. Supported: JPG, PNG, BMP, GIF, TIFF. Photos with EXIF orientation (from phones) are not rotated automatically; rotate them beforehand.
- **Videos:** start automatically. The control window shows Play, Pause and Restart buttons. Recommended format: **MP4 (H.264 video, AAC audio)**. Playback uses Windows’ built-in codecs; “Windows N” editions need the Media Feature Pack. Video plays at full volume; adjust sound with the Windows volume. At the end of a video the last frame stays on screen and the program does not advance by itself.

## Keys

**Projection window** (click it first, because focus stays in the control window by default):

| Key                           | Action                 |
| ----------------------------- | ---------------------- |
| →, ↓, PageDown, Space, Enter  | Next verse             |
| ←, ↑, PageUp, Backspace       | Previous verse         |
| Home / End                    | First / last verse     |
| Esc                           | Leave full screen      |

**Control window:**

| Key                            | Action                  |
| ------------------------------ | ----------------------- |
| PageDown / PageUp              | Next / previous verse   |
| Ctrl+O                         | Open hymn file          |
| Delete (in the playlist list)  | Delete selected item    |

The buttons are sufficient on their own; the keys are only shortcuts.

## Building

### GitHub Actions (no installation)

`.github/workflows/build.yml` builds the application on every push. Download the `EnekVetito-portable` ZIP, containing `EnekVetito.exe`, from the **Artifacts** section of the finished run on the **Actions** tab.

### On your own machine

Prerequisites: Windows 10/11 and the .NET SDK 10 (`winget install Microsoft.DotNet.SDK.10`). If you only have the .NET 8 SDK, change `TargetFramework` in the `.csproj` to `net8.0-windows`.

```
# build and run
dotnet run -c Release

# standalone exe that runs without installation
dotnet publish -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

The result is `publish\EnekVetito.exe`. Copy the `sample` and `lang` folders next to it (the build copies them automatically).

## Portable use

The exe is self-contained (it includes the .NET runtime) and runs without installation, even from a USB drive. If a file named `portable.txt` is next to the exe, settings (`settings.json`) are stored in the exe’s folder; otherwise in `%AppData%\EnekVetito\`.

On first launch Windows SmartScreen may warn because the exe is not digitally signed: **More info → Run anyway**. For a downloaded ZIP, first right-click the ZIP → Properties → **Unblock**, and only then extract it.

## Project structure

```
EnekVetito.csproj
app.manifest                    (per-monitor DPI awareness)
App.xaml / App.xaml.cs
sample/enekek.txt               (Hungarian sample hymn file)
sample/hymns_en.txt             (English sample hymn file)
lang/_template.json             (template for new interface languages)
Models/
  Hymn.cs                       (hymn, verse)
  ParseResult.cs                (parse result, warnings)
  PlaylistItem.cs               (playlist item)
Services/
  I18n.cs                       (localization: language selection, string lookup, lang\*.json)
  LocExtension.cs               (XAML markup extension {loc:Loc Key})
  Strings.En.cs / Strings.Hu.cs (built-in interface texts)
  HymnFormatException.cs        (user-facing error message)
  SeparatorSet.cs               (separators, escapes, validation)
  HymnFileReader.cs             (file reading, strict UTF-8)
  HymnParser.cs                 (text processing: hymns, verses, lines)
  AppSettings.cs                (saving settings)
  DisplayService.cs             (displays, window placement)
  PlaylistService.cs            (saving and loading playlists)
  PresentationSession.cs        (state shared by the two windows)
Controls/
  FitTextControl.cs             (text renderer that fits the window)
Views/
  MainWindow.xaml(.cs)          (control window)
  ProjectionWindow.xaml(.cs)    (projection window)
```

Both windows observe the same `PresentationSession` object, so a change in either one updates the other immediately.

## Troubleshooting

| Symptom                                           | What to do                                                                                              |
| ------------------------------------------------- | ------------------------------------------------------------------------------------------------------- |
| “The file is not valid UTF-8”                     | Save the file again with UTF-8 encoding.                                                                |
| “No valid hymn found in the file”                 | Check the separators in Settings and that every hymn starts with a number.                              |
| A hymn is missing from the list                   | **View messages…** tells you why it was skipped (missing or too long number, no text).                  |
| The video does not start                          | Convert it to MP4 (H.264 + AAC). The control window shows a message about the error.                    |
| A photo appears rotated                           | Rotate it in an image editor; the program ignores EXIF orientation.                                     |
| Full-screen projection covers the control window  | With one display use Alt+Tab to switch back. With two displays the projection runs on the other one.    |
| The display selection resets                      | If you rearrange monitors in Windows, the program may use the default instead of the saved choice.      |
| The interface is in the wrong language            | Change it in **Settings → Language** and restart.                                                       |

## Known limitations

- A playlist identifies hymns by number. If you renumber hymns in the hymn file later, the playlist will show different hymns.
- A playlist does not store the separators; those are program settings.
- In windowed mode the **Full screen** button always uses the display selected in the list, even if you dragged the projection window elsewhere by hand.
- The Windows file dialogs and message-box buttons (Yes/No/Cancel, Open/Cancel) use the Windows display language, not the language selected in the program.
