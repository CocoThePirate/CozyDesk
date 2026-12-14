# Creating companions, visitors and particles

There are two ways to add something to CozyDesk:

1. **[Make a pack](#make-a-pack)**: a picture and a small text file in a folder. No programming, and it works in the version you already have.
2. **[Build it in](#build-it-in)**: draw it in C# and send a pull request, so everyone gets it.

Start with a pack either way. It is the quickest way to see whether a drawing works.

## The house style

Everything on screen should look drawn by one hand:

- **20 pixels wide.** Companions fit a 20 × 22 canvas with their feet on the bottom row. The top 6 rows are usually empty, leaving room for hearts, snores and steam. Visitors fit 20 × 16.
- **Dark outline, flat colors.** One pixel of outline all round, in `#3B2A2E`. Two tones for the coat, a cream belly or muzzle, and little else. Most companions use 5 to 8 colors.
- **No soft edges.** Every pixel is fully solid or fully clear, except for steam.
- **Companions face left.** CozyDesk mirrors them when they walk right. Built-in visitors face right.
- **Big eyes, small feet, two frames.** Two frames of walking are enough at this size.

## Make a pack

In CozyDesk, open **Extras → Your own art → Open folder**. It creates three examples whose names start with `_`, which means they are ignored. Copy one, remove the `_`, change it, and press **Reload**.

```
%APPDATA%\CozyDesk\Packs\
    My dragon\
        pack.json     what it is and how it behaves
        sheet.png     every frame, all the same size
```

The same examples are in this repository under [`examples`](../examples).

### The picture

Put the frames side by side, left to right, then top to bottom. Frame 0 is the top left one. Save as PNG with transparency: 8-bit color or a palette, not interlaced. Frames can be up to 96 × 96, a sheet up to 2048 × 2048 and 4 MB, with at most 64 frames (8 for particles).

### pack.json

```jsonc
{
  "name": "My dragon",        // shown under its picture, up to 24 letters
  "type": "companion",        // companion, visitor or particle
  "image": "sheet.png",       // must be in the same folder
  "frameWidth": 20,
  "frameHeight": 22,
  "faces": "left",            // which way the drawing looks: left or right
  "speed": 60,                // pixels a second, 5 to 400
  "animations": {
    "idle":  { "frames": [0, 1], "fps": 2 },
    "walk":  { "frames": [2, 3], "fps": 6 },
    "sleep": [4],             // a bare list plays at 6 frames a second
    "breathe fire": { "frames": [5, 6, 7, 6, 5], "fps": 8 }
  }
}
```

Comments and trailing commas are allowed. Only `name`, the frame size and a picture really matter; everything else has a default.

**Companions**

| Setting | Default | Meaning |
| --- | --- | --- |
| `walks` | `true` | Set to `false` for something that stays where it is put, like a lamp |
| `leaps` | `true` | May jump onto low windows |

| Animation | When |
| --- | --- |
| `idle` | Sitting. Used for anything you leave out |
| `walk` | On the move |
| `jump` | In the air. Falls back to `walk` |
| `sleep` | Napping next to a friend, or while you are away |
| `focus` | During a focus session. Without it, your companion is given a book or a laptop |
| `happy` | Petted. Without it, a heart appears |
| anything else | A **trick**, played once every minute or two |

**Visitors**

| Setting | Default | Meaning |
| --- | --- | --- |
| `flies` | `false` | Crosses the sky instead of the taskbar |
| `seasons` | all | Any of `"Snow"`, `"Sakura"`, `"Autumn"`, `"Rain"`, `"Fireflies"` |

Visitors use `walk` while moving, flying included, and `idle` when they stop to greet a companion.

**Particles** fall instead of snow or leaves. Choose them under **Look → Your own particles**.

| Setting | Default | Meaning |
| --- | --- | --- |
| `size` | twice the frame | Width on screen, 4 to 160 |
| `fall` | `70` | Pixels a second, 5 to 900. Snow is about 65, rain about 975 |
| `drift` | `0` | Steady sideways speed, -900 to 900. Positive goes right |
| `sway` | `20` | How far it wobbles from side to side |
| `spin` | `0.6` | Turning speed. `0` keeps it upright |
| `settles` | `true` | Gathers on the taskbar until it is raked up |
| `pointsAlong` | `false` | Turns to point where it is heading, for shooting stars. Draw it pointing down |

Each frame is a different picture, picked at random. To animate instead, list two or more frames under `idle`.

### If it doesn't show up

Press **Reload** and read the line under **Your own art**. It names the pack and what is wrong with it, for example *"Skipped My dragon: animation "walk" uses a frame that isn't in the picture; they go from 0 to 5"*.

Packs hold pictures and settings only. They cannot run code or read other files, so it is safe to try one from a stranger.

### Share it

Zip the folder and post it anywhere. If you would like it built in, open a [New companion request](https://github.com/CocoThePirate/CozyDesk/issues/new?template=new_companion.yml) and attach it.

## Build it in

All of the art lives in `src/CozyDesk.Core`, which has no Windows code in it. Built-in animals are drawn twice: by hand for normal size, and from shapes for 1.5× and up.

### 1. Small: rows of letters

Small art is an array of strings, one letter per pixel. This is the frog, from [`CompanionArt.cs`](../src/CozyDesk.Core/CompanionArt.cs):

```csharp
static readonly string[] FrogSit =
[
    "", "", "", "",
    "....KKK....KKK",
    "...KGGGK..KGGGK",
    "...KGEGKKKKGEGK",
    "...KGGGGGGGGGGK",
    "..KGGGGGGGGGGGGK",
    ...
```

A dot is clear. `Colour(...)` turns each letter into a color, and the same letter can mean something different for each kind: `G` is grey on the cat and green on the frog. `K` is always the outline. `E` is an open eye, which closes by itself for blinks and yawns.

Walking frames are in [`PetPainter.cs`](../src/CozyDesk.Core/PetPainter.cs), two per animal, aligned to the bottom row. Visitors are in [`VisitorSprites.cs`](../src/CozyDesk.Core/VisitorSprites.cs).

### 2. Large: shapes

Simply enlarging 20 pixels looks coarse at 4×, so large companions are redrawn with more pixels of the same size. [`PixelPainter`](../src/CozyDesk.Core/PixelPainter.cs) does this from a few shapes, with hard edges and no smoothing, so one drawing is real pixel art at any size. You work in the same 20 × 22 space, with fractions allowed:

```csharp
const byte body = 1, ear = 2, head = 3;

p.Ellipse(body, Fur, 12, 16, 6, 4);                        // part, tones, centre, radii
p.Ellipse(0, Cream, 11, 18, 4, 2, 0, body);                // a marking, only where "body" shows
p.Triangle(ear, Fur, 2, 10, 3, 6, 6, 8);
p.Ellipse(head, Fur, 6, 11, 4, 3.5f);
p.Curve(body, Fur, 16, 15, 20, 14, 19, 8, 1.2f, 0.8f);     // a tail: start, bend, end, two thicknesses

p.SeparateParts();                                         // shade where a higher part overlaps a lower one
p.Outline(Ink);                                            // one dark pixel all round
```

| Shape | For |
| --- | --- |
| `Ellipse` | Bodies, heads, eyes. Takes an angle |
| `Curve` | Tails, legs, mouths: anything bent, with a thickness at each end |
| `Line` | Whiskers, wires |
| `Triangle` | Ears, beaks |
| `Box` | Mugs, tractors. Rounded corners if you like |
| `Ring` | Handles |
| `Mist` | Steam. The one shape that may be see-through |

How it works:

- **Parts** are numbers from 1 up. Later shapes cover earlier ones, and `SeparateParts` darkens the seam where a higher number overlaps a lower one. That is what separates a leg from the body behind it.
- **Markings** use part `0` and name the part they sit on as the last argument. They never spill past its edge.
- **`Tones`** holds four shades from shadow to highlight. The painter lights every shape from the upper left and picks a shade for each pixel. Pass a single color for something flat.
- **Movement** is arithmetic: pass in the time and nudge the numbers. `MathF.Sin(time * 0.6f) * 0.12f` on a body's height is breathing.

Sitting art goes in [`DetailedArt.cs`](../src/CozyDesk.Core/DetailedArt.cs), walking in `DetailedWalk` at the end of `PetPainter.cs`, and visitors in [`VisitorArt.cs`](../src/CozyDesk.Core/VisitorArt.cs), which uses a 32 × 26 space and faces right.

### 3. Connect it

For a **companion**:

1. Add it to the **end** of `CompanionKind` in `Config.cs`. Share codes store its number, so the order must never change.
2. Draw it in `CompanionArt` and `DetailedArt`, with a `case` in each `Compose`.
3. Add walking frames to `PetPainter.Frames` and `DetailedWalk`. Without them it waddles, if you add it to the `Waddle` line.
4. Say what it can do in `Talents.Of` in `Troupe.cs`: walk, leap, climb walls, play tag, and how fast.
5. Give its mouth a place in `IdleActs.Yawn` and its face one in `PetPainter.Work`.
6. If its name is two words, add it to `NameOf` in `ControlWindow.xaml.cs`.

For a **visitor**:

1. Add it to `Animal` in `VisitorArt.cs`. Flyers go before `Bat`, walkers after it.
2. Draw two frames in `VisitorSprites` and one shape drawing in `VisitorArt`.
3. Give it a season in `Visitors.Season` and a speed in `Visitors.Pace`.

### 4. Check it

```powershell
dotnet test
dotnet run --project src/CozyDesk
```

The tests draw every companion and visitor in every pose, weather and size. They fail if something is missing, cut off, has soft edges, or looks the same standing as walking. Then look at it yourself at 1×, 1.5× and 4×, over a light window and a dark one.

`dotnet run` uses your real settings. To keep them separate, set a different home first:

```powershell
$env:COZYDESK_HOME = "$env:TEMP\cozy-test"
```
