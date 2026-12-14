# CozyDesk

Snow, cherry blossoms, autumn leaves, rain and fireflies, drifting over your Windows desktop while you keep working. Clicks pass straight through, a small pixel-art friend naps on your taskbar, and the whole thing uses about 30 MB of memory.

![CozyDesk switching from snow to cherry blossoms while a pixel-art cat sits on the taskbar](docs/demo.gif)

### [⬇ Download for Windows 10/11 (.msi installer)](https://github.com/CocoThePirate/CozyDesk/releases/latest/download/CozyDesk-Setup.msi)

Or get the [portable .zip](https://github.com/CocoThePirate/CozyDesk/releases/latest/download/CozyDesk-portable.zip), which needs no installation. Free and open source, 64-bit only.

> **Seeing "Windows protected your PC"?** CozyDesk is not code-signed, so Windows SmartScreen may warn you the first time. Click **More info**, then **Run anyway**. All of the source code is in this repository, and you can [build it yourself](#build).

## Features

![Snow, sakura, autumn and rain](docs/weather.png)

![A tractor plowing snow past a large cat, and a man raking leaves past a fox](docs/sweep.png)

- **Five kinds of weather**: snow, sakura petals, maple and oak leaves, rain with splash ripples, and fireflies. All of the art is drawn in code and stays crisp at any DPI.
- **Never in the way**: the overlay is click-through and stays out of Alt+Tab and the taskbar.
- **Things settle**: snow, petals and leaves pile up along the top of the taskbar until you clear them, or melt on their own if you prefer.
- **Cleanup crew**: press **Clear snow** and a cat drives a tractor across the screen. In autumn and spring, someone comes by with a rake.
- **Fairy lights** along the top of the screen.
- **Desk companion**: a cat, a fox or a steaming mug. The cat bats at snowflakes and curls up in the rain. Drag it along the taskbar, click to pet it, right-click to hide it. Make it up to four times bigger and it is redrawn with more pixels.
- **Ambient sound**: rain, fireplace and wind, synthesized live. There are no audio files.
- **Live controls**: density, opacity, size, fall speed, wind, gustiness and ramp-up time.
- **Presets**: six built in, plus your own.
- **Your choice of screen**: pick any monitor for the weather and companion, or show weather on all of them.
- **Steps aside by itself** for fullscreen apps, battery saver, low battery, a locked PC or a display that is off.

| Warm Espresso | Frosted Morning |
| --- | --- |
| ![Dark theme](docs/espresso.png) | ![Light theme](docs/frosted.png) |

## Install

1. Download **[`CozyDesk-Setup.msi`](https://github.com/CocoThePirate/CozyDesk/releases/latest/download/CozyDesk-Setup.msi)**.
2. Open it. If SmartScreen says "Windows protected your PC", click **More info**, then **Run anyway**.
3. Accept the license and choose **Install**. It installs for your account only, so there is no administrator prompt.
4. Find CozyDesk in the Start menu. Closing its window leaves it running in the tray.

Needs 64-bit Windows 10 or 11. Older versions are on the [Releases page](https://github.com/CocoThePirate/CozyDesk/releases).

**Update** by running a newer installer. It closes CozyDesk for you and keeps your settings.

**Uninstall** from Windows Settings → Apps → Installed apps. Your settings stay in `%APPDATA%\CozyDesk`; delete that folder to remove them too.

Prefer not to install? Use one of these instead:

| File | Size | Needs |
| --- | --- | --- |
| [`CozyDesk-portable.zip`](https://github.com/CocoThePirate/CozyDesk/releases/latest/download/CozyDesk-portable.zip) | 54 MB | Nothing |
| [`CozyDesk.exe`](https://github.com/CocoThePirate/CozyDesk/releases/latest/download/CozyDesk.exe) | 2 MB | [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) |

## Shortcuts

| Action | How |
| --- | --- |
| Toggle everything | `Ctrl+Alt+C`, or left-click the tray icon |
| Presets, sound, companion, quit | Right-click the tray icon |
| Clear snow, leaves or petals | Button at the top of the control window, or right-click the tray icon |
| Choose the monitor | Control window → System → Screen |
| Change the shortcut | Control window → System → Toggle shortcut |
| Delete a saved preset | Right-click it |

On layouts with AltGr (Polish, for example), `Ctrl+Alt+C` is the same as `AltGr+C` and will stop that character from being typed. Choose another shortcut if you need it.

From a terminal: `CozyDesk.exe --background` starts without the window, `--toggle` switches it on or off, `--sweep` clears the taskbar, and `--quit` stops it.

## Performance

Measured with `tools/benchmark.ps1` on a Ryzen laptop (Radeon 780M, 2880×1800 at 200%), over 20 seconds per row after a warm-up. "All monitors" adds a 3440×1440 screen.

| Setup | FPS | RAM | CPU (as in Task Manager) | CPU (one core) | GPU |
| --- | --- | --- | --- | --- | --- |
| Switched off | 0 | 6.5 MB | 0.0% | 0.1% | 0% |
| Cozy Eco, gentle snow | 24 | 28 MB | 0.3% | 4.4% | 0.8% |
| Balanced, default snow | 30 | 28 MB | 0.2% | 2.5% | 0.9% |
| Smooth, default snow | 60 | 28 MB | 0.4% | 6.5% | 1.7% |
| Balanced, full blizzard | 30 | 28 MB | 0.3% | 4.5% | 1.7% |
| Balanced, all monitors | 30 | 28 MB | 0.3% | 5.1% | 1.5% |
| Balanced, sound on | 30 | 30 MB | 0.2% | 2.9% | 0.7% |

No garbage collections happened during any run. RAM is the private working set, the figure Task Manager shows, and the installed and portable versions, which carry their own runtime, add about 3 MB. The control window is a separate process that uses roughly 75 MB while open and nothing once closed. CPU figures vary by a point or two between runs.

**What those numbers leave out.** While anything on screen moves, Windows itself has to keep recompositing the desktop, and that work is charged to the Desktop Window Manager rather than to CozyDesk. No overlay app can avoid it. In the runs above the compositor's GPU use rose from about 4% to somewhere between 8% and 20%. If you are stretching a battery, use Cozy Eco or let the battery rules pause it: when paused the overlay is hidden, so that cost disappears too.

## How it works

```
CozyDesk.exe              engine: tray, hotkey, pause rules, overlay, companion, sound
CozyDesk.exe --settings   control window (WPF), a separate process
```

- **Rendering**: each monitor gets one `WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_TOOLWINDOW` window with a DirectComposition swap chain. Every particle is a sprite from one pre-rendered atlas, drawn by Direct2D in a single batch. With particles spread over the whole screen, dirty rectangles would cover nearly everything, so CozyDesk caps the frame rate instead.
- **One loop**: a single thread sleeps on a high-resolution timer until the next deadline. Particles live in a fixed pool that is never reallocated.
- **Two GPUs**: on hybrid laptops it renders on the integrated GPU, so the discrete one is not woken up.
- **Pausing**: fullscreen detection works per monitor, so a film on one screen does not stop the snow on the other. If the monitor you chose is unplugged, the Windows main display is used until it returns. After 15 seconds with nothing showing, all GPU memory is released.
- **Why not a web view?** A transparent browser surface the size of the screen costs several processes and far more memory than the rest of the app put together.

Settings are saved to `%APPDATA%\CozyDesk\config.json`. A damaged file is set aside as `config.corrupt.json` and replaced with defaults. Set `COZYDESK_HOME` to keep settings somewhere else; copies with different homes can run side by side.

## Build

Needs the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
dotnet test                                # build everything and run the tests
dotnet run --project src/CozyDesk          # run it
.\tools\publish.ps1                        # make the installer and other downloads in .\dist
.\tools\benchmark.ps1                      # reproduce the table above
```

| Folder | Contents |
| --- | --- |
| `src/CozyDesk.Core` | Simulation, pixel art, sound synthesis, config and pause rules. No Windows dependencies. |
| `src/CozyDesk/Engine` | Win32, Direct2D and the main loop |
| `src/CozyDesk/Settings` | Control window |
| `tests/CozyDesk.Tests` | Unit tests |
| `installer` | MSI package, built with [WiX](https://wixtoolset.org) by `tools/publish.ps1` |

## License

[MIT](LICENSE). Uses [Vortice.Windows](https://github.com/amerkoleci/Vortice.Windows) (MIT) for the DirectX bindings.
