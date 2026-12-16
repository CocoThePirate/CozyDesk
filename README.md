# CozyDesk

Snow, cherry blossoms, autumn leaves, rain and fireflies, drifting over your Windows or Mac desktop while you keep working. Clicks pass straight through, a few pixel-art friends wander along your taskbar or Dock, and the whole thing uses about 30 MB of memory.

![CozyDesk switching from snow to cherry blossoms while a pixel-art cat sits on the taskbar](docs/demo.gif)

### [⬇ Download for Windows 10/11 (.msi installer)](https://github.com/CocoThePirate/CozyDesk/releases/latest/download/CozyDesk-Setup.msi)

Or get the [portable .zip](https://github.com/CocoThePirate/CozyDesk/releases/latest/download/CozyDesk-portable.zip), which needs no installation. Free and open source, 64-bit only.

> **Seeing "Windows protected your PC"?** CozyDesk is not code-signed, so Windows SmartScreen may warn you the first time. Click **More info**, then **Run anyway**. All of the source code is in this repository, and you can [build it yourself](#build).

### [⬇ Download for Mac (Apple silicon, macOS 14 or later)](https://github.com/CocoThePirate/CozyDesk/releases/latest/download/CozyDesk-Mac.dmg)

New on the Mac, and tested on GitHub's Macs more than on real ones, so [tell us](https://github.com/CocoThePirate/CozyDesk/issues) what you see. It needs a Mac with an M1 chip or later; Intel Macs are not supported. See [installing on a Mac](#on-a-mac) for the one-time step macOS asks for.

## Features

![A friend's cat visiting with a postcard, pets asleep under blankets, a cat with a ball of leaves, and a gust of petals](docs/together.png)

![Snow, sakura, autumn and rain](docs/weather.png)

![A cat on a window, friends under a frog's umbrella, companions at their laptops, and petals when the break begins](docs/living.png)

![A tractor floating down to a window on balloons, and a man raking leaves off a chat box](docs/sweep.png)

![Snow resting on a chat box and a window while cardinals, a bee, a butterfly and a bluebird fly by](docs/windows.png)

![Ice crystals in the top corners of the screen](docs/frost.png)

- **Five kinds of weather**: snow, sakura petals, maple and oak leaves, rain with splash ripples, and fireflies. All of the art is drawn in code and stays crisp at any DPI.
- **Never in the way**: the overlay is click-through and stays out of Alt+Tab and the taskbar.
- **Things settle**: snow, petals and leaves pile up along the top of the taskbar until you clear them, or melt on their own if you prefer.
- **Settles on your windows too** (optional): on low window tops, message boxes, player bars and cards inside apps. Move the window and the snow tumbles off.
- **Matches the weather outside** (optional): rain when it rains, snow when it snows, fireflies on clear nights. Type your town once; there is no account or key.
- **Frosted corners**: ice creeps into the top corners of the screen during a blizzard, and thaws afterwards.
- **Cleanup crew**: press **Clear snow** and a cat drives a tractor along the taskbar, then floats by balloon to each window with snow on it and clears those one at a time. In autumn and spring, someone comes by with a rake.
- **Fairy lights** along the top of the screen.
- **Seasonal visitors**: now and then, animals that suit the weather pass through. Cardinals and penguins in snow, geese and squirrels in autumn, ducklings and dragonflies in rain. Choose their size, how many come together and how often.
- **Desk companions**: up to three at once from a cat, fox, red panda, owl, frog, capybara, gecko, squirrel and a steaming mug, plus a butterfly, a bee and a bird that drift around the part of the screen you choose.
- **They explore**: companions stroll along the taskbar, leap onto low windows, hop between them and scramble down when you move one. The gecko walks up the walls and across the ceiling.
- **They keep you company**: let your first pet follow the window you are working in. Step away, and everyone curls up under a blanket until you are back.
- **Play fetch**: hold `Ctrl+Shift` and drag from the taskbar's top edge to throw a snowball, a ball of leaves or some yarn. Cats, foxes and friends give chase.
- **Cozy window**: link with a friend's CozyDesk, Windows or Mac. Pets go visiting with a postcard and a little gift, stay for a sleepover if you like, and come home with a souvenir. Look over at your friend's desk in a window of its own, call your pet back whenever you want, send each other a gust of weather, or throw a snowball off the edge of your screen and onto theirs.
- **Snowball fights**: challenge a friend, and your companions face off on one of your taskbars or Docks, ducking behind snow forts and snowmen. Drag to aim and let go to throw; three bonks win, and the loser waves a little white flag. With leaves or blossom about, they throw those instead.
- **Friends in a group**: up to eight friends can share one room code. Choose who your pet visits, who you look over at and who you challenge, and the edges of your screen lead to different friends.
- **Focus together**: start a 25 or 50 minute session and everyone linked is asked to join in. All of your pets get out their books at the same time and celebrate together when the break comes.
- **Scrapbook**: a tab in the settings window keeps the postcards and gifts your pets have collected, your snowball fight record against each friend, and a few fun counts: snowflakes fallen, snowballs thrown, hours of focus and how far each pet has walked. When a count reaches a round number, a pet says so in a little bubble. It all stays on your computer.
- **Snowmen**: when the snow has settled, a companion now and then rolls a snowball along and builds a snowman. They drift off when the weather changes, and the tractor pushes them along.
- **They get along**: they nap side by side, play tag, and huddle under the frog's leaf umbrella when it rains.
- **Focus timer**: right-click a companion for 25 or 50 minutes. They get out a book or a laptop and work beside you, then celebrate with bells and petals when it's time for a break.
- **Share your setup**: copy your look and companions as a short `cozy://` code and paste someone else's.
- **Your own art**: add companions, visitors and particles with [a PNG and a small text file](docs/CREATING_COMPANIONS.md).
- **Little habits**: the cat bats at snowflakes and curls up in the rain, the red panda sleeps through everything, and the owl wakes up at night. Every so often one will yawn, stretch, chase a stray leaf, or look up and catch a snowflake on its nose when the snow falls gently. Drag them anywhere and click to pet them. Each has its own size, up to four times bigger and redrawn with more pixels. Small speech bubbles show how they feel.
- **Holiday accents** (optional): a party hat on New Year's Day, hearts on Valentine's Day, pumpkins at Halloween and a Santa hat from the 20th to the 26th of December.
- **Ambient sound**: rain, fireplace and wind, synthesized live. There are no audio files.
- **Live controls**: density, opacity, size, fall speed, wind, gustiness and ramp-up time.
- **Presets**: six built in, plus your own.
- **Every monitor its own way**: pick where the companions live, and give each other screen the same weather, its own preset or nothing.
- **Out of your way**: a reading bubble keeps the space around your mouse pointer clear, and CozyDesk can hide itself from screen sharing, recordings and screenshots while you still see it.
- **Calm on and off**: `Ctrl+Alt+C` fades everything out in just over a second as the wind dies down.
- **Steps aside by itself** for fullscreen apps, battery saver, low battery, a locked PC or a display that is off.

![All twelve companions](docs/companions.png)

![The seasonal visitors](docs/visitors.png)

| Warm Espresso | Frosted Morning |
| --- | --- |
| ![Dark theme](docs/espresso.png) | ![Light theme](docs/frosted.png) |

## Install

1. Download **[`CozyDesk-Setup.msi`](https://github.com/CocoThePirate/CozyDesk/releases/latest/download/CozyDesk-Setup.msi)**.
2. Open it. If SmartScreen says "Windows protected your PC", click **More info**, then **Run anyway**.
3. Accept the license and choose **Install**. It installs for your account only, so there is no administrator prompt.
4. Find CozyDesk in the Start menu. Closing its window leaves it running in the tray.

Needs 64-bit Windows 10 or 11. Older versions are on the [Releases page](https://github.com/CocoThePirate/CozyDesk/releases).

**Update** by running a newer installer. **System → Check for updates** tells you when there is one. It closes CozyDesk for you and keeps your settings.

**Uninstall** from Windows Settings → Apps → Installed apps. Your settings stay in `%APPDATA%\CozyDesk`; delete that folder to remove them too.

### On a Mac

1. Download **[`CozyDesk-Mac.dmg`](https://github.com/CocoThePirate/CozyDesk/releases/latest/download/CozyDesk-Mac.dmg)** and open it.
2. Drag **CozyDesk** onto **Applications**, then open it from Applications.
3. macOS says it can't check CozyDesk for malicious software, because CozyDesk is not registered with Apple. Click **Done**, open **System Settings → Privacy & Security**, scroll down and click **Open Anyway** next to CozyDesk, then confirm. macOS only asks this once.
4. CozyDesk lives in the menu bar, as a ❄︎ at the top right of the screen. It has no icon in the Dock. Open it again from Applications to see its settings.

Needs an Apple silicon Mac (M1 or later) with macOS 14 Sonoma or later. **Update** the same way, by dragging the new version onto the old one; your settings are kept. **Uninstall** by quitting it from the ❄︎ menu and moving it from Applications to the Bin. Your settings are in `~/Library/Application Support/CozyDesk`.

A few things work differently on a Mac:

- **The Dock**: companions live on top of the Dock, and snow gathers there and along the bottom of the screen. macOS only tells apps with the Accessibility permission how wide the Dock is, so CozyDesk works it out from the icons in it and can be a few points out.
- **Settling on windows** uses the tops of windows only. Finding the bars inside them would need the Screen Recording permission, with its purple dot on all the time, so CozyDesk doesn't.
- **Hide from screenshots** asks macOS to leave CozyDesk out of pictures and recordings, but since macOS 15 many recording and meeting apps show it anyway.
- **The shortcut** is ⌃⌥C (Control, Option and C). Throwing a snowball is Control and Shift while dragging from the top of the Dock, and Control-click on a companion opens its menu.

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
| Match the local weather | Control window → Look → Match my local weather |
| Let snow settle on windows | Control window → Look → Settle on windows too |
| Focus timer | Right-click a companion, or Control window → Pets → Focus timer |
| Share or use a code | Control window → Copy code, Paste code |
| Add your own art | Control window → Extras → Your own art |
| Throw something | Hold `Ctrl+Shift` and drag from the taskbar's top edge, or right-click a companion → Play mode |
| Link with a friend | Control window → Extras → Cozy window |
| Hide from screen sharing | Right-click the tray icon, or Control window → System |
| Choose the monitor, or what each one shows | Control window → System → Screen |
| Change the shortcut | Control window → System → Toggle shortcut |
| Delete a saved preset | Right-click it |

On layouts with AltGr (Polish, for example), `Ctrl+Alt+C` is the same as `AltGr+C` and will stop that character from being typed. Choose another shortcut if you need it.

From a terminal: `CozyDesk.exe --background` starts without the window, `--toggle` switches it on or off, `--sweep` clears the snow, `--visit` calls some animals over, `--focus 25` starts a focus session and `--focus 0` ends it, and `--quit` stops it.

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

The optional features cost a little more. A full blizzard with nearly everything on (settling on windows, frost, the reading bubble, three companions and two flyers) measured 37 MB and 8% of one core, and does allocate a little memory. Three companions at 1.5× cost about 4% of one core while they rest and 7% on average while they explore. On a dry day with local weather on and nothing to draw, CozyDesk stops animating and drops to about 0.1% of one core.

**What those numbers leave out.** While anything on screen moves, Windows itself has to keep recompositing the desktop, and that work is charged to the Desktop Window Manager rather than to CozyDesk. No overlay app can avoid it. In the runs above the compositor's GPU use rose from about 4% to somewhere between 8% and 20%. If you are stretching a battery, use Cozy Eco or let the battery rules pause it: when paused the overlay is hidden, so that cost disappears too.

![Snow and three companions on one screen, fireflies on the next](docs/monitors.png)

### Linking with a friend

1. Both of you open **Extras → Cozy window** and switch it on.
2. One of you presses **Copy** next to the room code and sends it to the other, who pastes it in its place.
3. If Windows asks whether to allow CozyDesk on your network, allow it on private networks.

On the same Wi-Fi or network you find each other within a few seconds. Over the internet, home routers block direct connections, so you all need to be on the same VPN, such as [Tailscale](https://tailscale.com/) (free for personal use). Then each of you enters one friend's VPN address under **Friend's address**. In a group, friends pass on the addresses they know, so everyone finds everyone else from there.

A room code works for up to eight people.

Once linked:

- **Send a pet over** from Extras → Cozy window, or from a companion's menu. Write a line on its postcard first and choose a gift, and they pop up in a speech bubble when it arrives. Switch on **Sleepovers** and it stays until you call it back.
- While your pet is away, two buttons wait in the corner of your screen where it left: **Look over** opens a window showing your friend's weather, taskbar or Dock and pets, and **Call back** brings it home. Your friend can also send it home from its menu.
- **Snowball fight** in the same place, or in a companion's menu, asks your friend for a fight. It takes place on the screen of whoever has a visitor, and the other player plays in the look-over window. Press, drag towards where you want to throw, and let go.
- **Throwing through the edge**: hold `Ctrl+Shift` (`Control` and `Shift` on a Mac) and throw something hard at the left or right edge of the screen. It flies onto your friend's screen from the other side, for their pets to chase. In a group, the left edge leads to one friend and the right edge to another.
- **In a group**, a companion's menu lists everyone for visits, sleepovers, look-overs and fights. Pets that come and go by themselves pick a friend at random.
- **Focus together** from a companion's menu, or from Pets → Focus timer. Your friends see an invitation in the corner of the screen and can join in, and the session ends for everyone at the same moment.

Looking over, sleepovers, postcards, snowball fights and throwing through the edge need CozyDesk 2.1 or later. Groups and focusing together need 3.0 for everyone in the room. With an older version you can still visit and send gusts.

## How it works

```
CozyDesk.exe              engine: tray, hotkey, pause rules, overlay, companion, sound
CozyDesk.exe --settings   control window (WPF), a separate process
CozyDesk.app              the Mac version: one process, settings drawn by the Mac's own WebKit
```

- **Rendering**: each monitor gets one `WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_TOOLWINDOW` window with a DirectComposition swap chain. Every particle is a sprite from one pre-rendered atlas, drawn by Direct2D in a single batch. With particles spread over the whole screen, dirty rectangles would cover nearly everything, so CozyDesk caps the frame rate instead.
- **One loop**: a single thread sleeps on a high-resolution timer until the next deadline. Particles live in a fixed pool that is never reallocated.
- **Two GPUs**: on hybrid laptops it renders on the integrated GPU, so the discrete one is not woken up.
- **Pausing**: fullscreen detection works per monitor, so a film on one screen does not stop the snow on the other. If the monitor you chose is unplugged, the Windows main display is used until it returns. After 15 seconds with nothing showing, all GPU memory is released.
- **Finding things to settle on**: Windows says where windows are, but not where the bars inside them are, because apps draw those themselves. With the option on, CozyDesk takes a picture of one window at a time (up to every 1.5 seconds for the one you are working in, every 8 to 12 otherwise), looks for wide boxes and bars in its lower part, and discards the picture straight away. A box only counts if it is in the same place twice, so scrolling text is ignored, and each edge is decided by majority vote, so text passing behind it does no harm. Windows that block screen capture are left alone, and only the lower part of the screen is used.
- **Hiding from screen sharing**: Windows does not tell programs when a meeting app is sharing, so guessing would fail at the worst moment. Instead CozyDesk marks its own windows as not to be captured, which Windows enforces for every recorder. Needs Windows 10 version 2004 or later.
- **Why not a web view?** A transparent browser surface the size of the screen costs several processes and far more memory than the rest of the app put together.
- **On a Mac**: the same simulation, companions and visitors from `CozyDesk.Core`, drawn with Metal in one batch per screen, in see-through windows that sit above the Dock on every desktop. It calls macOS directly rather than through a framework, and is compiled ahead of time into one small program. The settings window is a page shown by WebKit, which macOS already has, and it is closed down with the window.

### Privacy

CozyDesk uses the network for three things only, and for none of them unless you ask. **Check for updates** asks GitHub for the latest version number when you press the button, and never by itself. **Match my local weather** is off until you turn it on. It sends the town name you search for, and then your coordinates rounded to about a kilometer every 15 minutes, to [Open-Meteo](https://open-meteo.com/). Like any website, Open-Meteo also sees your IP address. **Settle on windows too** is also off by default, and what it looks at never leaves the app's memory. Companions that climb windows only ask Windows or macOS where those windows are. **Cozy window** is off until you switch it on. It talks straight to your friend's computer over your own network (UDP port 47624), with no server in between. Everything is encrypted with your room code, and says only which pet is visiting, how large it is, what weather a gust brings, the name you chose and any postcard you write. While your friend looks over, it also describes your weather, the snow on your taskbar or Dock, and where your pets, visitors and snowmen are, a few times a second. It never sends a picture of your screen or anything about your windows. In a group, each CozyDesk also passes on the network addresses of the friends it hears from, so the others can find them, and a focus invitation says how long the session is. Your user name on the computer is never used. Anyone who has the room code can join, so share it privately. The app notices that you are away from how long ago the keyboard or mouse was last used, never from what you type.

Share codes hold your look and companions and nothing else, and custom packs are pictures and settings that cannot run code.

The scrapbook is kept in `scrapbook.json` next to the settings. It is never sent anywhere, and resetting or sharing your settings leaves it alone.

Settings are saved to `%APPDATA%\CozyDesk\config.json`, or on a Mac to `~/Library/Application Support/CozyDesk/config.json`. A damaged file is set aside as `config.corrupt.json` and replaced with defaults. Set `COZYDESK_HOME` to keep settings somewhere else; copies with different homes can run side by side.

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
| `src/CozyDesk.Mac` | The Mac version: AppKit, Metal and the settings page. Build it on an Apple silicon Mac with `tools/make-mac-app.sh` |
| `tests/CozyDesk.Tests` | Unit tests |
| `examples` | Example packs: a ghost, paper planes and a flying saucer |
| `installer` | MSI package, built with [WiX](https://wixtoolset.org) by `tools/publish.ps1` |

## Contributing

Drawings, bug reports and code are all welcome. Start with [CONTRIBUTING.md](CONTRIBUTING.md), or go straight to [making your own companion](docs/CREATING_COMPANIONS.md).

![A ghost and paper planes from the example packs](docs/packs.png)

## License

[MIT](LICENSE). Weather data by [Open-Meteo.com](https://open-meteo.com/) ([CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)); its free service is for non-commercial use. Uses [Vortice.Windows](https://github.com/amerkoleci/Vortice.Windows) (MIT) for the DirectX bindings.
