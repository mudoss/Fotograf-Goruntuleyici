# Fotograf Goruntuleyici

A dark, modern rebuild of the classic Windows 10 photo viewer: the picture on a dark surface, a Windows-style control
bar at the bottom, and everything else in the right-click menu. The UI language follows Windows (Turkish or English).

![Fotograf Goruntuleyici](screenshot.png)

## Features

- Mouse-wheel zoom centred on the cursor, drag to pan, animated zoom with its own multithreaded resampler
- Sharpen button (`S`) like the K-Lite / MPC "Sharpen" filter
- Icon-only bottom bar: previous, slideshow (4 s), next, rotate left/right, delete, sharpen
- JPG, PNG, BMP, GIF (animated), TIFF, ICO with EXIF orientation; WebP / HEIC / AVIF when the codec is installed
- Folder browsing, drag and drop, full screen, print, copy, show in folder, delete to the Recycle Bin
- Windows 10 or Windows 11 style, accent colour from Windows, light/dark theme

## Download

**`FotografGoruntuleyici-Setup.exe`** is in this repository and on the [Releases](https://github.com/mudoss/Fotograf-Goruntuleyici/releases/latest) page.
Run it (administrator once), then pick *Fotograf Goruntuleyici* as the default photo viewer in Windows Settings.
`Revert to Windows Photos.cmd` restores the original viewer.

## Build

```bat
build.bat
```

compiles `src\*.cs` with the .NET Framework 4.x `csc.exe`; `setup-olustur.bat` also builds the setup.

## License

[MIT](LICENSE)
