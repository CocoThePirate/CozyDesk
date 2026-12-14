# Contributing to CozyDesk

Thank you for wanting to make it cozier. Bug reports, drawings and code are all welcome, and you don't need to be a programmer to help.

## Ways to help

- **Found a bug?** Open a [bug report](https://github.com/CocoThePirate/CozyDesk/issues/new?template=bug_report.yml). A screenshot helps a lot, especially if snow lands somewhere odd.
- **Want a new animal?** Open a [new companion request](https://github.com/CocoThePirate/CozyDesk/issues/new?template=new_companion.yml).
- **Can draw?** Make a pack with a PNG and a text file, no code needed. See [Creating companions](docs/CREATING_COMPANIONS.md).
- **Can code?** Read on. For anything large, open an issue first so we can agree on it before you spend your evening.

## Getting started

You need Windows 10 or 11 (64-bit) and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
git clone https://github.com/CocoThePirate/CozyDesk.git
cd CozyDesk
dotnet test
$env:COZYDESK_HOME = "$env:TEMP\cozy-test"   # keeps your own settings out of it
dotnet run --project src/CozyDesk
```

With its own `COZYDESK_HOME`, your copy runs next to an installed one. Change the toggle shortcut in one of them, since only one can have it.

## Where things are

| Folder | What's inside |
| --- | --- |
| `src/CozyDesk.Core` | Everything that can be tested without a screen: weather, movement, pixel art, sound, settings, packs |
| `src/CozyDesk/Engine` | The running app: windows, Direct2D, tray, timers. Never loads WPF |
| `src/CozyDesk/Settings` | The control window, a separate WPF process |
| `tests/CozyDesk.Tests` | Unit tests for Core |
| `examples` | Example packs, also built into the app |

Good first files to read: `ParticleField.cs` (how weather falls), `Troupe.cs` (how companions move) and `EngineApp.cs` (the main loop).

## What makes a change easy to accept

- **It stays light.** CozyDesk should use about 30 MB of memory and a few percent of one CPU core. Nothing in the per-frame path may allocate memory; there are tests for that. `tools\benchmark.ps1` measures the rest.
- **It stays out of the way.** Anything that looks at windows, goes online or makes a sound is off until the user turns it on, or happens only when they press something.
- **Logic goes in Core, with a test.** If it can be tested without a window, it should be.
- **It looks like the rest.** Chunky pixels on the 20-wide grid, dark outline, flat colors. The [style notes](docs/CREATING_COMPANIONS.md#the-house-style) are short.
- **Old settings keep working.** New settings need a sensible default. If you change the shape of an old one, add a step to `ConfigMigrations`.
- **One thing at a time.** Small pull requests are reviewed sooner.

Warnings count as errors, so if it builds, the style is mostly right. Comments should say why, not what.

## Sending a pull request

1. Fork the repository and make a branch.
2. Make your change and run `dotnet test`.
3. Open the pull request and say what it does. For anything visible, add a screenshot or a short recording.

By contributing, you agree that your work is shared under the [MIT License](LICENSE). Only send art you made yourself or have the right to share.

Please be kind. This is a small project about snow and cats.
