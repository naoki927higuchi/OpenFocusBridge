# OpenFocusBridge

[日本語](README.ja.md)

> This is the official English translation. The Japanese version ([README.ja.md](README.ja.md)) is authoritative; if the two differ, the Japanese version prevails.

A Capture One plugin for Windows that focus-stacks the images you select in Capture One with [OpenFocus](https://openfocus.top/) and imports the result back into Capture One.

Capture One exports the selected images as 16-bit TIFF. In the OpenFocusBridge window you choose the method and other options and start stacking; the result is imported into the same collection as the source images.

## Tested environment, warranty and support

The author made this for their own setup. It has been tested only with:

| | Version |
|---|---|
| Windows | Windows 11 Pro (x64) |
| Capture One | 16.9.2.3976 (catalogs; sessions not tested) |
| OpenFocus | Desktop 2.1.7 |
| .NET | .NET 10 Desktop Runtime (x64) |

- **Other versions, including future versions, are not guaranteed to work.** An update to Capture One or OpenFocus may break it.
- The author has no obligation to fix bugs, to support new versions, or to answer questions. Bug reports are welcome, but no response is promised.
- Use at your own risk (it is provided without warranty, as stated in the [License](#license)).

## Requirements (install separately)

The plugin does not include any of the following.

1. **Capture One** for Windows (a version that supports plugins)
2. **OpenFocus desktop**: download and install it from <https://openfocus.top/#download>. The default location is `C:\Program Files\OpenFocus\OpenFocus.exe`.
3. **.NET 10 Desktop Runtime (x64)**: install ".NET Desktop Runtime" for "Windows x64" from <https://dotnet.microsoft.com/download/dotnet/10.0>. Without it the stacking window does not open (Windows shows a message asking you to install .NET).

## Install

1. Download `OpenFocusBridge-<version>.coplugin` (see [Distribution](Distribution/README.md)).
2. (Optional) Check the SHA256: run `Get-FileHash .\OpenFocusBridge-<version>.coplugin` in PowerShell and compare it with the `.sha256` file.
3. In Capture One, open Edit > Preferences > Plugins, click **+**, and select the `.coplugin` file.
4. Check that "OpenFocusBridge" appears in the list and is enabled.

Double-clicking a `.coplugin` file does not install it; use the steps above. Copying the files into the plugin folder by hand is not supported.

## Usage

1. In Capture One, select two or more images taken at different focus distances.
2. From the **Image > Open With** submenu, choose **Focus stack with OpenFocus (OpenFocusBridge)**.
3. Capture One exports the images with its export settings (16-bit TIFF at 100% by default) and the OpenFocusBridge window opens.
4. Choose the options and click **Stack with OpenFocus**.

| Option | Description |
|---|---|
| Method | OpenFocus A / B (depth map) / C (pyramid). OpenFocus `-m` |
| Alignment | None / ECC (default) / Homography / ECC + homography / OpenFocus. OpenFocus `-a` |
| Format | TIFF / PNG / JPEG. BMP and WebP are not offered because Capture One cannot import them (typing .bmp or .webp in the file name also prevents stacking) |
| Save as | The folder is the one Capture One specifies (the folder of the source images). You can change the file name (clicking the box selects the whole name, so typing replaces it). Without an extension, the extension of the selected format is added |
| Delete intermediate files on exit | On: only the result is imported into Capture One. Off: the intermediate TIFF files exported by Capture One are imported too |

- When stacking finishes, the window closes and the result is imported into Capture One. Closing with **Cancel** imports nothing.
- The selected options, the window position and size, and the column widths are remembered.

### OpenFocus location

If OpenFocus is not in the default location, you are asked for it when the window opens. Select `OpenFocus.exe` in the folder where OpenFocus is installed. If OpenFocus is not installed, install it first. You can also change it later in Settings > OpenFocus location.

### Language

Switch between Japanese and English in Settings > 言語 / Language. The first time, the language follows the Windows display language (English unless it is Japanese). The menu item in Capture One changes after Capture One is restarted.

## Update

Without removing the old version, select the new `.coplugin` in the same way as installing (Preferences > Plugins > **+**), and confirm overwriting when asked. Your settings are kept.

## Uninstall

In Capture One, open Edit > Preferences > Plugins, select "OpenFocusBridge", and click **−** to remove it. There is no uninstaller or uninstall script.

Removing it with **−** leaves OpenFocusBridge's settings and other data behind. **To remove the plugin data as well**, quit Capture One and run the following in PowerShell (type "PowerShell" in the Start menu to open it, paste the line, and press Enter).

```powershell
Remove-Item -LiteralPath "$env:LOCALAPPDATA\OpenFocusBridge", "$env:TEMP\OpenFocusBridge", "$env:LOCALAPPDATA\CaptureOne\Logs\Plugins\naoki927higuchi.openfocusbridge.log", "$env:LOCALAPPDATA\CaptureOne\Logs\Plugins\naoki927higuchi.openfocusbridge-Previous.log" -Recurse -Force -ErrorAction SilentlyContinue
```

What is removed:

| Location | Contents |
|---|---|
| `%LOCALAPPDATA%\OpenFocusBridge\` | Settings (`settings.json`: selected options, OpenFocus location, language, window position and column widths) |
| `%TEMP%\OpenFocusBridge\` | Temporary files used to exchange data with Capture One (normally not left behind, but may remain after a crash; leftovers older than 30 days are removed automatically the next time the stacking window opens) |
| `%LOCALAPPDATA%\CaptureOne\Logs\Plugins\naoki927higuchi.openfocusbridge.log` (and `…-Previous.log`) | Plugin log (written by Capture One; when it exceeds 10 MB it is moved to `…-Previous.log`, so it does not grow without limit) |

Stacked results and images imported into Capture One are not removed.

## Troubleshooting

The plugin and OpenFocusBridge.exe are **not digitally signed**. Depending on your setup you may see the following.

| Symptom | What to do |
|---|---|
| The downloaded file is blocked | In File Explorer, right-click the file > Properties > General, tick **Unblock**, and click OK. In PowerShell: `Unblock-File .\OpenFocusBridge-<version>.coplugin` |
| The browser warns that the file "isn't commonly downloaded" | Choose **Keep** in the download list (... > Keep / Show more > Keep anyway). Check the SHA256 if you are unsure |
| Nothing happens, or "cannot start", when you choose the menu item | With Windows 11 **Smart App Control** turned on, unsigned programs are blocked (check it in Windows Security > App & browser control). In that case this plugin cannot be used. Turning Smart App Control off just for this is not recommended |
| Antivirus software detects or quarantines it | New unsigned programs are sometimes falsely detected. Add an exclusion at your own judgment, or stop using it |
| The stacking window does not open and asks you to install .NET | Install the .NET 10 Desktop Runtime (x64) (see Requirements) |
| "OpenFocus not found" | See OpenFocus location |
| Stacking fails | The error message shows the last lines of OpenFocus output. Also check that OpenFocus runs on its own |
| Updating does not work | Remove the old version with **−**, restart Capture One, and then install the new `.coplugin` |

- Plugin log: `%LOCALAPPDATA%\CaptureOne\Logs\Plugins\naoki927higuchi.openfocusbridge.log`
- While stacking, a hidden work folder `.OpenFocusBridge-…` is created next to the exported images (in Capture One's temporary folder) and removed afterwards. It contains hard links to the images; the images themselves are not deleted.

## Source code and building

- `OpenFocusBridge`: the stacking window (WPF / .NET 10). Logic is in `OpenFocusBridge.Core`; checks are in `OpenFocusBridge.Checks` (`dotnet run --project OpenFocusBridge.Checks -c Release`).
- `OpenFocusBridgePlugin`: the Capture One plugin (.NET Framework 4.7.2 / x64). Building it requires `PhaseOne.Plugin.dll` that comes with Capture One (default: `C:\Program Files\Capture One\Capture One\PluginHost\PhaseOne.Plugin.dll`; override with the MSBuild property `PhaseOnePluginDll`). This DLL is included neither in the repository nor in the release files.
- After `dotnet build OpenFocusBridge.sln -c Release`, run `pwsh -File scripts\Build-Coplugin.ps1` to create the `.coplugin` and its SHA256 in `bin\Package-<version>\`.
- The specification and its history are in [設計.md](設計.md), and the change log is [HISTORY.md](HISTORY.md) (both in Japanese only).

## License

[MIT License](LICENSE) (Copyright (c) 2026 af). It covers the source code, documents, icon and release files. The license terms are those of the English original (LICENSE).

- Capture One, OpenFocus and .NET are not included in this plugin. Follow their respective terms of use.
- Capture One, OpenFocus, .NET and Windows are trademarks or registered trademarks of their respective owners. This plugin is unofficial and is not affiliated with those owners.
