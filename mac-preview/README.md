# CozyDesk 2.1 for Mac: preview

This is the full Mac version of CozyDesk before its release, for trying out. It has everything the Windows version has, apart from the few things macOS doesn't allow (listed at the end).

It needs a Mac with Apple silicon (M1 or later) and macOS 14 Sonoma or later.

## Install it

1. Download **[CozyDesk-Mac.dmg](https://github.com/CocoThePirate/CozyDesk/raw/multiplayer/mac-preview/CozyDesk-Mac.dmg)** and open it.
2. Drag **CozyDesk** onto **Applications**, replacing the older preview if you have it. If you tried the very first test, quit that one first from its ❄︎ menu and move **CozyDesk Mac Test** from Applications to the Bin.
3. Open CozyDesk from Applications. macOS says it can't check it for malicious software, because CozyDesk isn't registered with Apple. Click **Done**.
4. Open **System Settings → Privacy & Security**, scroll down and click **Open Anyway** next to CozyDesk, then confirm with your password or Touch ID. macOS only asks once.

CozyDesk opens its settings the first time. After that it lives in the menu bar as a ❄︎, with no icon in the Dock. Open it from Applications again to see its settings.

## Things to try

| Try | What should happen |
| --- | --- |
| Look tab: pick each kind of weather | Snow, petals, leaves, rain with splashes, and fireflies |
| Leave it snowing for a few minutes | Snow piles up on the Dock and along the bottom of the screen |
| ❄︎ → Clear snow | A cat on a tractor clears it, then floats by balloon to anything else with snow on it |
| Pets tab: choose up to three companions | They live on the Dock. Drag them about, click to pet them |
| Control-click a companion | Its menu: focus timer, nap together, play tag |
| Look tab: Settle on windows too | Snow settles on the tops of low windows. Move a window and it tumbles off |
| Hold Control and Shift, drag up from the top of the Dock | A snowball to throw. The cat and the fox chase it |
| Press ⌃⌥C (Control, Option, C) | Everything fades out, and back in |
| Extras tab: Ambient sound | Rain, fire and wind, made up as it plays |
| Put a video in full screen | CozyDesk steps aside until you leave full screen |

## Playing together

This version can play with a friend's CozyDesk 2.1, on Windows or Mac. You need to be on the same Wi-Fi, or both on a VPN such as Tailscale.

1. Both of you open CozyDesk's settings, go to **Extras** and switch on **Cozy window**.
2. One of you presses **Copy** next to the room code and sends it to the other, who pastes it in. Allow CozyDesk when macOS asks about your local network.
3. Within a few seconds the card says you're connected.

| Try | What should happen |
| --- | --- |
| Write a postcard, pick a gift, then **Send a pet over** | It walks off your Dock and arrives on theirs with your note in a speech bubble |
| While it's away, look in the corner where it left | **Look over** shows their desk in a window; **Call back** brings your pet home |
| Switch on **Sleepovers** and send a pet | It stays until you call it back, and comes home with a souvenir |
| **Snowball fight** | You face off on one of your Docks or taskbars. Drag and let go to throw; three bonks win |
| Hold Control and Shift, throw hard at the left or right edge | It flies onto your friend's screen for their pets to chase |
| Leave it snowing for a while | Now and then a pet rolls a snowball and builds a snowman |

## If something is wrong

Tell us what you did and what you saw: [open an issue](https://github.com/CocoThePirate/CozyDesk/issues), or send it to whoever sent you this link. A screenshot helps a lot, and so do the numbers at the top right of the settings window (FPS, MB and CPU), which say how hard it is working.

## What's different from Windows

- macOS only tells apps with the Accessibility permission how wide the Dock is, so CozyDesk works it out from the icons in it. It can be a few points out.
- Snow settles on the tops of windows only. Finding the bars inside them would need the Screen Recording permission.
- Hide from screenshots asks macOS to leave CozyDesk out, but since macOS 15 many recording and meeting apps show it anyway.

## Remove it

Quit it from the ❄︎ menu, then move CozyDesk from Applications to the Bin. Its settings are in `~/Library/Application Support/CozyDesk`.
