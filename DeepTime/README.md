# Deep Time

A RimWorld 1.7 mod that shapes your planet with moving plates. Watch continents drift, collide and tear apart over millions of years, then settle on the world they leave behind.

It only affects new worlds. The game still picks the biomes, so biomes from other mods work.

## Features

- **Moving plates.** Collisions fold up mountains, sea floor sinks into trenches with volcanoes behind them, and hot spots leave chains of islands.
- **Mountains you can cross.** Ranges rise along coasts and deep inland. Passes lead through them, and no valley is ever walled in.
- **Rain and rivers.** Rain blows in from the sea. Rivers carve valleys and always reach the coast.
- **A planet simulator.** Play the ages back on a globe or a flat map before you make the world.
- **Plates you can paint.** Draw your own continents and choose which way they drift.

## Requirements

- RimWorld 1.7
- [Harmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2009463077)

## Installation

1. Download this repository and put it in your `RimWorld/Mods` folder, in a folder called `DeepTime`.
2. Turn on Harmony and Deep Time in the mod list, with Harmony first.

## How to use it

1. Start a new world and set the seed and world size as usual.
2. Click **Planet simulator**. It also opens by itself when you go on to make the world.
3. Move the sliders, or click **Another planet** for a new seed.
4. Click **Commit to this planet**. The world is made from exactly what you saw.

Drag the bottom right corner to make the window larger, or click **Fill the screen**.

For a world smaller than the whole planet, click the flat map to pick which side of the globe to use.

### Sliders

| Slider | What it does |
| --- | --- |
| Simulated time | How long the plates move, from 40 to 400 million years. Longer takes longer to work out. |
| Plate speed | How strongly the plates are driven. |
| Pieces the great continent breaks into | Few make large continents, many make small ones. |
| Smaller lands out at sea | Lands that start apart from the great continent. |
| Ocean plates | Plates of nothing but sea floor. They build coastal mountains and rows of islands. |
| Land | How much of the globe is land. |
| Mountains | How much of the land is mountain. |
| Mountains inland | 0% keeps ranges on the coasts. Higher moves more of them deep inland. |
| Erosion | How fast old mountains wear down. |
| Ragged coasts | Low gives smooth coasts, high gives bays and capes. |
| Volcanoes | More means more and larger islands. |
| Hot spots | Places where islands rise far from any coast. |
| Islands move with their plate | All the way is how it really works. Not at all leaves them where they rose. |
| Islands last | How long an island stands before the sea takes it. |
| Rain | How much rain falls. It changes biomes and rivers. |
| Rivers | How many streams are large enough to be rivers. |
| River valleys | How deep rivers cut into the land. |

### Painting your own plates

Click **Paint the plates** in the simulator. You paint the world as it was at the very start, and the plates move from there.

| Tool | What it does |
| --- | --- |
| Plate | Paints with the chosen plate. Right-click the map to pick up the plate under the mouse. |
| Land | Paints continents. |
| Sea | Paints sea floor. |
| Direction | Drag on a plate to send it that way. A longer arrow is faster. Right-click lets it drift by itself again. |
| Hot spot | Click to add one, or click one to remove it. |

**Add ocean plates** cuts new plates out of open sea. Click **Set it moving** when you are done.

## Settings

Find these under **Options > Mod settings > Deep Time**:

- Turn off moving plates, so the game makes the land itself.
- Stop the simulator from opening by itself.
- Play the plates again on the finished planet.

## Works with

All of these are optional.

- **World Chronicle:** drag each faction to where it should begin, and the great upheavals become the first pages of the history.
- **Dynamic Planets:** a tilted planet moves the warm and cold belts here too.
- **UI Rethemed:** the windows use your theme.

Do not use it with another mod that reshapes the continents.

## Building from source

You need the .NET 10 SDK, RimWorld 1.7 and the Steam version of Harmony.

```
cd Source
dotnet build -c Release
```

If RimWorld is not in the default Steam folder, add its path:

```
dotnet build -c Release -p:RimWorldDir="D:\Games\RimWorld"
```

Harmony is looked for in the Steam Workshop folder next to the game. If yours is somewhere else, change its path in `DeepTime.csproj`.

The World Chronicle part is in `SourceChronicle`. Build `Source` first, and keep World Chronicle in the folder next to this one.

### Folders

| Folder | What is in it |
| --- | --- |
| `1.7` | The mod itself |
| `Chronicle` | The part that only loads with World Chronicle |
| `Source` | Code for the mod |
| `SourceChronicle` | Code for the World Chronicle part |

## Credits

Made by moss. Uses [Harmony](https://github.com/pardeike/Harmony) by Andreas Pardeike.
