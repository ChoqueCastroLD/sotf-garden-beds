# Garden Beds

Craft a **hoe** and till any grassy ground into a vegetable garden. Water it or let the rain do it, set a rain catcher next to it, build **compost bins** to turn scraps into rich soil, spread the compost with a cooking pot, and put a roof over your beds to keep them growing through winter. You get berries, herbs and mushrooms for your camp, grown the way farming games do it.

Works in single player and multiplayer. Every player needs the mod. Requires [RedLoader](https://github.com/ToniMacaroni/RedLoader) 0.8.6.

![A garden tilled with the hoe](screenshots/1-garden.png)

## Getting started

1. **Hoe.** Craft a **Stone Hoe** from 2 sticks, a rock and rope.
2. **Till.** Swing the hoe at grass, dirt, leaves or mud. Every swing turns over a patch of earth. Hold the attack button to keep working. New patches line up with the ones next to them, so a garden of any shape stays even.
3. **Plant.** Plant seeds in the patches like in any buildable planter. Anything that grows in a planter grows here: berries, herbs, aloe, fireweed, guarana, mushrooms and more.

## Hoes

| | Recipe | Per swing |
|---|---|---|
| **Stone Hoe** | 2 sticks, rock, rope | 1 patch |
| **Steel Hoe** | tech mesh, 2 wire, 2 duct tape | a row of 3 patches |

The hoes never damage your buildings. Where the ground can't be tilled, they swing like a club.

![Tilling with the stone hoe](screenshots/2-till.png)
![The steel hoe tills a row of three](screenshots/4-steel-hoe.png)

## Taking care of the soil

- **Water.** Pour water from a pot or flask over your garden. With a pot, tap the pour button (right click) to splash a little where you're looking, or hold it to throw the whole pot forward over a wide strip. Only water that lands on your garden counts, and the more lands, the more patches get wet. Wet soil turns dark and glossy, and plants in it grow **twice as fast** for a day. You can watch it dry out again over the day.
- **Rain.** Rain waters every patch that is open to the sky.
- **Rain catchers.** A rain catcher within 4.5 m of a patch waters the dry ones by itself while plants are growing, using a little of the catcher's water each time.
- **Well troughs.** With the Water Wells mod (2.0.0 or later), a well trough within 4.5 m waters dry patches the same way, while it has water and is not frozen.
- **Rich soil.** Compost turns soil darker and warmer brown, and it slowly fades back to normal as the compost wears off. Rich soil gives one extra item every harvest. Whole plants give an extra seed, and berry bushes sometimes drop one. That's how a handful of seeds grows into a farm.
- **Winter.** Planters stop growing in winter. A garden patch keeps growing if its soil is rich or it's under a roof. Build a roof over your beds and you have a greenhouse. Rain can't reach it, so water it yourself or set a rain catcher next to it.

![Normal, wet and rich soil](screenshots/3-soil.png)

## Compost bins

Find the **Compost bins** page in your blueprint book.

| | Recipe | Holds | Matures in |
|---|---|---|---|
| **Medium compost bin** | 26 sticks | 100 | about 12 hours |
| **Large compost bin** | 6 sticks, 11 half-log planks | 200 | about 18 hours |

- **Fill it.** Press E at a bin to open a tray with the things you're carrying that can rot: leaves, seeds, herbs, berries, mushrooms, meat, fish, bones, skulls, turtle eggs, oysters, and the remains of enemies and animals. Bigger scraps fill the bin faster. You can watch the pile rise inside.
- **Let it rot.** When the bin is full, the lid closes. Meat and fish break down quickly. Bones, seeds and leaves take longer. The lid opens again when the compost is ready.
- **Collect it.** Hold a cooking pot and press E at an open bin with ready compost. A pot carries 50, so a full medium bin fills it twice and a large one fills it four times. You can see the compost in the pot.
- **Spread it.** Click to toss a handful where you're looking, a few meters ahead. A full pot gives 5 tosses. Hold the button to throw the whole pot forward over a wider area in one longer swing. Every clump that lands on a patch makes it richer, up to 5 days of rich soil.

![A medium bin filling up and a large bin with ready compost](screenshots/5-compost-bins.png)
![Tossing compost from the cooking pot](screenshots/6-compost-pot.png)

## Notes

- The beds are the game's own planters set into the ground. They're saved with your game, plants grow normally and you harvest them as usual. If you uninstall the mod, the beds you already made stay.
- Bins and the compost in them are saved with your game. So is the compost in your pot.
- Dig into an empty patch with the shovel to fill it back in. The shovel never touches a patch with something growing in it.
- The mod never puts text on your screen. What you see is what's happening: wet soil shines, rich soil is darker, a bin fills up, a closed lid means it's still working, and a pot shows how much compost is left in it.
- The hoes and bins are named in your game's language, in all 16 languages the game has, in your inventory and in the blueprint book.

- In multiplayer, every player can till, water, build bins, fill them, collect and spread compost. The host keeps the soil and bin state, and every player sees the same garden.
- Works on dedicated servers: install it on the server and on every player.

## Install

1. Install [RedLoader](https://github.com/ToniMacaroni/RedLoader) 0.8.6.
2. Get the mod from [sotf-mods.com](https://sotf-mods.com/), or build it from this repository.
3. Extract `GardenBeds.zip` into the game folder, so `GardenBeds.dll` and the `GardenBeds` folder (with `manifest.json`) end up in `Mods`.

## Building

Requires the .NET 6 SDK and the game with RedLoader installed, since the project references the game's assemblies.

```
dotnet build -c Release
```

The project expects the game in the default Steam folder. If yours is elsewhere, pass it with `-p:GameDir="<path to Sons Of The Forest>"` or set `GameDir` in a `GardenBeds.csproj.user` file. Every build also copies the mod into the game's `Mods` folder; add `-p:DisableCopyToGame=True` to skip that. A Release build also writes a ready-to-install zip to `ReleaseBuild/`.

## License

MIT. See [LICENSE](LICENSE).
