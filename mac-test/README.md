# CozyDesk on a Mac: an experiment

This is a small test, not a Mac version of CozyDesk. It has snow, one cat that lives on the Dock, and a menu bar icon.
If it works well on real Macs, a full version may follow.

**You need** a Mac with Apple silicon (M1 or later) and macOS 14 or later.

## [⬇ Download CozyDesk-Mac-Test.zip](https://github.com/CocoThePirate/CozyDesk/raw/mac-test/mac-test/CozyDesk-Mac-Test.zip)

## Opening it

The app is not registered with Apple, so macOS blocks it the first time. Only go past that warning if you trust where you got it;
everything it is made from is in this repository.

1. Open the zip, then double-click **CozyDesk Mac Test**. macOS says it cannot check the app. Click **Done** (not *Move to Trash*).
2. Open **System Settings → Privacy & Security** and scroll down to the message about CozyDesk Mac Test.
3. Click **Open Anyway** and confirm with your password or Touch ID.

There is no window. Look for the **❄︎** in the menu bar at the top right.

**To stop it:** ❄︎ → **Quit CozyDesk**. If a notch hides the ❄︎, open the app a second time and choose **Quit CozyDesk** there.
**To remove it:** quit, then drag it to the Trash. It does not start by itself, save any files, go online or ask for permissions.

## What to try

| Try this | It should |
|---|---|
| Leave it running for a few minutes while you work | Snow drifts down, and gathers on the Dock and along the bottom of the screen |
| Click icons, links and Dock apps right through the snow and the cat | Work as if CozyDesk were not there |
| Watch the cat | Sit on top of the Dock, not above it or sunk into it; now and then it strolls, yawns or stretches |
| See if snow runs past the ends of the Dock, or stops short | Match it. If not, use **The Dock is wider / narrower than that** in the menu |
| Make a video or app full screen | Snow and cat disappear, and come back afterwards |
| Switch desktops, and turn on Dock hiding | Snow follows; with the Dock hidden, the cat uses the bottom of the screen |
| ❄︎ → **Heavy snow** for a minute | Still look smooth |

## Telling us how it went

After a few minutes, choose ❄︎ → **Copy test report** and paste it to whoever sent you here, with anything that looked wrong.
The report has your macOS version, screen size, Dock size and icon count, and how fast the app ran. Nothing is sent anywhere by itself.
Screenshots help too, but check what else is in them first.

## Known gaps

Only the main screen, one cat, and snow. No settings window, no snow on app windows, and you cannot pet or drag the cat yet.

Built by [GitHub's Macs](https://github.com/CocoThePirate/CozyDesk/actions/workflows/mac-test.yml) from [`src/CozyDesk.Mac`](../src/CozyDesk.Mac) and the simulation shared with the Windows version.
To build it yourself: `bash tools/make-mac-app.sh`.
