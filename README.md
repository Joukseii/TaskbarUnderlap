# TaskbarUnderlap

Makes your apps look like they continue underneath a see-through Windows 11 taskbar.

With a clear taskbar (from [TranslucentTB](https://github.com/TranslucentTB/TranslucentTB)), maximized and snapped apps
still stop at the top of the taskbar, so you see a hard line where the app ends and the wallpaper begins.
TaskbarUnderlap fills the space behind the taskbar with the app's own bottom edge, stretched down to the bottom
of the screen, so the app's color carries on behind the clear taskbar.

Apps keep their normal size, so nothing ends up hidden behind the taskbar, and the taskbar gets every click as usual.

## What it does

- **Continues each app's color under the taskbar.** It changes within a frame or two when you switch tabs or apps.
- **Handles split screen.** With 2, 3, 4 or more snapped windows, each window's color continues under the taskbar
  and the split lands exactly on the window edges. It also hides the thin outline snapped windows have at the bottom.
- **Keeps white pages readable.** The taskbar's text and icons are white, so behind white or very bright apps the
  extension is darkened. Dark apps are left as they are.
- **Blends images and text.** Where an image or a line of text crosses the bottom edge, that part becomes a soft
  blend of its colors instead of stretched streaks.
- **Stays out of the way.** Nothing is drawn over the desktop, under menus and link popups, or behind full-screen
  videos and games.

## Requirements

- Windows 11 with the taskbar at the bottom of the screen.
- [TranslucentTB](https://github.com/TranslucentTB/TranslucentTB) from the Microsoft Store, with the taskbar set to
  **Clear**. In TranslucentTB's tray menu, set **Desktop** to **Clear**. Leave the other states (such as
  **Maximized window**) turned off, or set them to **Clear** too. Otherwise TranslucentTB tints the taskbar over
  the extension.

## Install

1. Download `TaskbarUnderlap.zip` from the [latest release](../../releases/latest) and unzip it anywhere.
2. In the unzipped folder, right-click `install.ps1` and choose **Run with PowerShell**, or run:

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\install.ps1
   ```

This copies the program to `%LOCALAPPDATA%\Programs\TaskbarUnderlap`, starts it, and sets it to start with
Windows. If TranslucentTB is installed, it also sets TranslucentTB to start with Windows.

The program isn't signed, so Windows SmartScreen or your antivirus may warn about it the first time. The full
source is in this repository if you'd rather build it yourself (see below).

## Use

A blue icon appears next to the clock (it may be under the `^` arrow). Right-click it for:

- **Extend apps under taskbar**: turn the effect on or off (double-clicking the icon does the same).
- **Start with Windows**: on or off.
- **Exit**.

## Uninstall

Run `uninstall.ps1` from the same folder:

```powershell
powershell -ExecutionPolicy Bypass -File .\uninstall.ps1
```

## How it works

A small transparent window sits directly underneath the taskbar, above the apps. It copies the last few pixel rows of
whatever is just above the taskbar and stretches them down to the bottom of the screen. Clicks pass straight through
it. Nothing is injected into Explorer or other apps, and no system settings are changed.

While you're using the PC it checks once per screen refresh, which uses about 1.5% of one CPU core. After a few
seconds without input it slows down to about 0.1%.

## Build from source

No extra tools are needed: Windows ships with the C# compiler this uses.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

This produces `TaskbarUnderlap.exe` next to the source. Then run `install.ps1` as above.

## Known limits

- It has only been tested on one 1920x1080 screen at 100% scaling. Several monitors and other scaling settings
  should work but haven't been tried.
- Only a taskbar at the bottom of the screen is supported.
- Auto-hide taskbars are left alone, since the app already reaches the bottom of the screen there.
