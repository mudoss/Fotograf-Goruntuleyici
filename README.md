# Fotoğraf Görüntüleyici (Windows 10)

The classic **Windows Fotoğraf Görüntüleyici**, rebuilt with a modern dark UI and no menus: just the picture on a dark surface and a Windows-style
control bar at the bottom. Everything else is in the right-click menu.
The UI language follows Windows (Turkish on a Turkish system, English otherwise).

## Download

The built **`FotografGoruntuleyici-Setup.exe`** is included in this repository (and attached to the [latest release](https://github.com/mudoss/Fotograf-Goruntuleyici/releases/latest)). Run it — it needs administrator permission once — and it installs Fotograf Goruntuleyici with `FotografGoruntuleyici.exe`.

## Install

1. Extract the folder and double-click **`Activate Fotograf Goruntuleyici.cmd`** (asks for administrator permission once).
   It compiles the source with the C# compiler that ships with Windows (.NET Framework 4.x); nothing needs to be downloaded.
2. Windows 10 does not allow programs to change your default apps silently, so the last step is yours:
   **Settings > Apps > Default apps > Photo viewer > Fotoğraf Görüntüleyici** (the script opens that page), or right-click an image >
   *Open with* > *Choose another app* > *Fotoğraf Görüntüleyici* > *Always*.
3. To remove it, run **`Revert to Windows Photos.cmd`** (a copy is also placed in the install folder). Switch the default
   photo viewer back in Settings first if you changed it.

## Look: Windows 10 or Windows 11 style, system accent colour

Right-click the picture > **Style** > *Windows 11* or *Windows 10*. The choice is remembered; by default the viewer matches your
Windows version.

- **Windows 11 style:** floating, rounded control bars, rounded hover cells, rounded menus (on Windows 11), Segoe Fluent Icons.
- **Windows 10 style:** a full-width flat bar, square hover cells, square menus, Segoe MDL2 icons.
- **Accent colour:** read automatically from Windows (Settings > Personalization > Colors) and used for the slideshow icon and
  indicator, the *Sharpen* button when on, checkmarks and default dialog buttons. It updates live when you change the colour.
  Windows 11 style uses the light accent shade Windows uses in dark mode, Windows 10 style the accent itself.

## Screenshot

![Fotograf Goruntuleyici](screenshot.png)

## Features

- **Mouse wheel zoom** in and out, centred on the cursor (also + / -, the zoom button, double-click for 100%)
- **Sharpen button** (like the K-Lite / MPC "Sharpen" filter): the sparkle icon at the bottom left, the right-click menu, or the `S` key. It sharpens what is
  on screen after scaling, applies once the view has settled, and is remembered between runs. Not applied to animated GIFs.
- Bottom bar, icons only: in the **middle** previous, **slideshow** (4 s), next, rotate left, rotate right; **delete** on its own at the bottom right;
  the sharpen button at the bottom left. The bar fades out when the mouse is idle in full screen.
- Formats: JPG / JPEG / JFIF, PNG, BMP / DIB, GIF (animated), TIFF, ICO, with EXIF orientation. WebP, HEIC / HEIF and AVIF open
  when Windows has the codec installed (Microsoft Store image extensions).
- Folder browsing in Explorer's name order, drag and drop to open, full screen, print, copy, show in folder, delete to the Recycle Bin

## Smooth zoom and panning

WinForms has no GPU drawing, and GDI+ scaling (`DrawImage`) turned out to take 100-300 ms per frame on some PCs. So the viewer does not use it
for the photo. It has its own renderer:

- **Own resampler.** Every output pixel is computed directly from the photo (nearest neighbour when zoomed in, bilinear when zoomed out),
  spread over all CPU cores. The cost depends only on the size of the window, not on how GDI+ would scale an image.
- **Only what is repainted.** Only the invalidated rectangle is computed, so moving the mouse over the control bar does not redraw the photo.
- **Animated zoom.** The wheel sets a target and the picture glides there, keeping the point under the cursor fixed. While it moves the cheapest
  settings are used (nearest neighbour, no sharpening); the last frame, when it stops, has full quality.
- **Pre-scaled copies.** Photos above 0.3 megapixels get smaller copies (about 1/1.4 steps) built on a background thread, so zooming out samples
  a copy close to the size shown. The picture appears immediately; the copies are used as soon as they are ready.
- **Sharpen runs live** on the visible area, every frame while panning (not while the zoom animation runs).
- **Frame time readout.** Press `I`: the info label ends with how many milliseconds the photo took to draw in the last frame.
- Photos above ~60 megapixels skip the pre-scaled copies to save memory and zoom out more slowly.

## Controls

| Action | Keys / mouse |
|---|---|
| Zoom in / out | Mouse wheel, + / -, Up / Down |
| Fit window / actual size | 0 / 1, or right-click > Zoom; double-click toggles |
| Pan | Drag |
| Previous / next image | Left / Right, PageUp / PageDown, Backspace / Space, pill buttons, mouse back / forward buttons |
| First / last | Home / End |
| Sharpen on / off | S |
| Slideshow | F11 or the play button; Esc stops |
| Full screen | F (the bar and pill hide when the mouse is idle); Esc leaves |
| Rotate right / left (view only) | R / Shift+R |
| Info label | I |
| Style (Windows 10 / 11) | right-click > Style |
| Open / copy / print | Ctrl+O / Ctrl+C / Ctrl+P (also in the right-click menu, with *Open with*) |
| Delete (to Recycle Bin, asks first) | Delete |

## Differences from the original Fotoğraf Görüntüleyici / Photos app

- It is an independent program registered as a selectable default app; it cannot silently replace Photos (a Microsoft Store app).
- No menu bar, and no **E-mail** or **Burn** (they relied on obsolete MAPI and disc-burning features).
- Rotation is not saved to the file; no editing, albums or cloud.
- The *Open* and *Print* windows are Windows common dialogs and cannot be made dark.

## Troubleshooting

The error log is at `%APPDATA%\FotografGoruntuleyici\errors.log`. Independent open-source project, not affiliated with or endorsed by
Microsoft Corporation. License: MIT.
