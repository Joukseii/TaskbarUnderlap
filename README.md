# TaskbarUnderlap

Makes your apps look like they continue underneath a see-through Windows 11 taskbar.

With a clear taskbar (from [TranslucentTB](https://github.com/TranslucentTB/TranslucentTB)), maximized and snapped apps
still stop at the top of the taskbar, so you see a hard line where the app ends and the wallpaper begins.
TaskbarUnderlap fills that space in one of two ways:

- **Web browsers show the page itself under the taskbar.** A maximized browser window is made exactly as big as the
  screen, so the page carries on behind the clear taskbar, as if you were looking at it through a window. Pages
  scroll, so nothing stays stuck behind the taskbar.
- **Other apps keep their normal size** and stop above the taskbar, so none of their buttons end up hidden behind
  it. The space behind the taskbar is filled with the app's own background color, continued down from its bottom
  edge.

Either way, the taskbar stays on top and gets every click as usual.

## What it does

- **Shows the real page under the taskbar** in Chrome, Edge, Firefox, Brave, Opera, Vivaldi, Arc, Zen and other
  browsers, and in any other app you pick from the tray menu. Snapped browser windows that end at the taskbar are
  made taller in the same way.
- **Continues every other app's color under the taskbar.** It changes within a frame or two when you switch apps.
- **Handles split screen.** With 2, 3, 4 or more snapped windows, each window continues under the taskbar and the
  split lands exactly on the window edges. It also hides the thin outline snapped windows have at the bottom.
- **Keeps white pages readable.** The taskbar's text and icons are white, so behind white or very bright apps and
  pages, the part under the taskbar is darkened. Over a real page this is a see-through tint, so the page still
  shows. Dark apps are left as they are.
- **Continues the background, not the content.** Where an app's color is continued, text, photos, buttons and box
  borders crossing its bottom edge aren't stretched into streaks or blocks. The background continues behind them
  instead, as one flat color.
- **Doesn't flicker while you scroll.** A continued color only shows once it has lasted a tenth of a second, so bits
  of photos and text scrolling past don't flash under the taskbar. Switching apps or browser tabs still changes it
  at once.
- **Stays out of the way.** Nothing is drawn over the desktop, under menus and link popups, or behind full-screen
  videos and games. Full screen in a browser (a video's full-screen button, or F11) works as usual.

## Full-size browser windows

A full-size browser window looks maximized, but to Windows it's a normal window the size of the screen. A few things
work a little differently from a maximized window:

- Its maximize button shows a single square instead of the restore icon. Clicking it gives the window its normal
  size back, the same as restore would. **Win+Down** does the same, and **Win+Up** keeps it full size.
- Dragging the tab strip moves the whole window. When you let go, it takes its normal size where you dropped it.
  A tiny drag leaves it full size.
- The top few pixels of the screen are the window's resize edge, so clicking at the very top edge resizes the
  window instead of picking a tab. Aim a little lower for tabs.
- Anything a web page keeps pinned to the bottom of the window (some chat boxes, cookie banners, and the link
  address that shows in the bottom corner) sits behind the taskbar. When a site needs it, restore the window, or
  untick the browser in the tray menu.
- The one-pixel line along the very top of the screen is a shade lighter than in a maximized window.

When TaskbarUnderlap exits or is turned off, full-size windows are maximized again, with their normal size kept.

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

This copies the program to `%LOCALAPPDATA%\Programs\TaskbarUnderlap`, adds **Taskbar Underlap** shortcuts to
the Start menu and the desktop, starts it, and sets it to start with Windows. If TranslucentTB is installed, it
also sets TranslucentTB to start with Windows.

If you exit it, start it again from the Start menu (search for "Taskbar Underlap") or the desktop shortcut.

The program isn't signed, so Windows SmartScreen or your antivirus may warn about it the first time. The full
source is in this repository if you'd rather build it yourself (see below).

## Use

A blue icon appears next to the clock (it may be under the `^` arrow). Right-click it for:

- **Extend apps under taskbar**: turn the effect on or off (double-clicking the icon does the same).
- **Apps shown under the taskbar**: the apps along the bottom of the screen right now, and any you've picked before.
  Ticked apps show under the taskbar for real, like browsers do. Untick a browser to have it stop above the taskbar
  and get the continued color instead.
- **Start with Windows**: on or off.
- **Exit**.

## Uninstall

Run `uninstall.ps1` from the same folder:

```powershell
powershell -ExecutionPolicy Bypass -File .\uninstall.ps1
```

This also removes its settings from the registry (`HKCU\Software\TaskbarUnderlap`).

## How it works

**Full-size windows.** When a browser window is maximized, TaskbarUnderlap restores it at once to a normal window
exactly the size of the screen, with square corners and no border, so it looks maximized but also covers the space
behind the taskbar. Windows doesn't treat it as a full-screen app: the taskbar stays on top of it and notifications
still show. A snapped window that ends at the taskbar is made taller by the taskbar's height. Only the windows' size
and position are changed, the same way you could by dragging their edges. Nothing is injected into the browser,
and no system settings are changed. Each browser's normal size is remembered in the registry, under
`HKCU\Software\TaskbarUnderlap`, so restore gives it back.

**Continued colors.** A small transparent window sits directly underneath the taskbar, above the apps. It copies the
last few pixel rows of whatever is just above the taskbar and stretches them down to the bottom of the screen.
Clicks pass straight through it. Over a full-size browser window it draws nothing but the tint on white pages.

Only plain parts of that row are stretched: flat colors and smooth gradients without the grain photos have. Narrow
or busy parts (text, photo detail, borders) are covered with the flat background color around them. When a window
shows no plain background at all (a row of photos across it), the last background it showed is used.

Two tests check this offline, on a folder of full-page screenshots, running the same code as the app:
`tests\run-edge-test.ps1` treats every few pixels down each page as the taskbar's edge and saves sheets of the
results, and `tests\run-scroll-test.ps1` scrolls each page past the taskbar and measures how much it flickers.

While you're using the PC it checks once per screen refresh, which uses about 0.3% of one CPU core. After a few
seconds without input it slows down to about 0.1%.

## Build from source

No extra tools are needed: Windows ships with the C# compiler this uses.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

This produces `TaskbarUnderlap.exe` next to the source. Then run `install.ps1` as above.

## Known limits

- It has only been tested on one 1920x1080 screen at 125% scaling, with Chrome. Several monitors, other scaling
  settings and other browsers should work but haven't been tried.
- Only a taskbar at the bottom of the screen is supported.
- Auto-hide taskbars are left alone, since the app already reaches the bottom of the screen there.
- Full-size browser windows behave a little differently from maximized ones (see above).
