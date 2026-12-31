# Fog Simulation for Unity URP

Real-time fog for Unity that behaves like a fluid. It opens as the player walks through it, hits walls, goes through doors and reacts to light. It is drawn with raymarching, so it needs no mesh and no particles.

[Watch the teaser](https://www.youtube.com/watch?v=h2r7t8dCBPk)

## Features

- **Fluid simulation:** 2D Navier-Stokes with swirls, wind and two fog layers that move at different speeds.
- **Player interaction:** footprints, wakes, and shockwaves when the player jumps and lands.
- **Fog Zones:** shapes placed in the scene that keep the fog in one area.
- **Paint Mode:** paint where the fog goes, and how dense it is, directly on the ground.
- **Walls:** the fog stops, piles up and splashes, harder when the player runs than when they walk. Walls are detected for you, filtered by layer, by tag or by both.
- **Doors and moving walls:** a closed door holds the fog, a moving one pushes it, and an open one lets it through.
- **Fog Colliders:** objects that push, spin, create, attract or blow the fog.
- **Light reaction:** the fog gets thinner or thicker where there is more light. Light cookies cut shapes in it.
- **Presets:** save a look and load it in any scene.
- **Performance options:** simulation rate, number of samples, distance quality and half-resolution drawing.
- **Quick Setup window:** checks the project, does the setup for you and includes a guide, in English and Spanish.

## Requirements

- Unity 6 (6000.0) or newer
- Universal Render Pipeline 17 with Render Graph, which is the default in Unity 6
- PC

It is developed and tested with Unity 6000.0.59f2.

## Install

1. Clone this repository and open it with Unity 6, or copy the `Assets/Fog_Simulation_Project` folder into your own URP project.
2. The **Quick Setup** window opens the first time. You can open it again from **Window > Fog Simulation Quick Setup**.
3. Choose what you want to make and press **Set It Up for Me**.
4. Finish any step still marked as needed, then press Play.

All the settings are in **Window > Fog Simulation**.

## What does my scene need?

You do not need every feature. Start with the closest case and add more only if the scene asks for it.

| Scene | What to use |
| --- | --- |
| A swamp, a path or a valley | Tag the floor as `ground` and use Paint Mode |
| A graveyard, a lake or a courtyard | One Fog Zone |
| A dungeon, a castle or a cave | Fog Zones, Fog Controller, and Walls & Collisions |
| Rooms with doors or gates | The same, plus a Moving Wall on each door |
| Fog that reacts to the player | A Fog Controller and an object tagged `Player` |
| Torches, lanterns or windows | Light Reaction |
| Magic, vents, portals or machines | Fog Colliders |

## Walls and doors

1. Give the walls a Collider.
2. In **Walls & Collisions**, turn on **Collide with Walls**.
3. In **Walls Are**, choose which objects count as walls: by layer, by tag, or by either one.
4. Press **Detect Walls**. Detect again after you move or add walls.

Some objects should not stop the fog even though they have a Collider, such as small props or invisible triggers. Put those on the `FogIgnore` layer.

For a door, select the part that moves and press **Make Selected Object a Moving Wall**. It can move with an animation, a script or physics, and it does not need a new detection.

To test it, use **GameObject > Fog Demo > Swing Door** or **Gate**, press **Detect Walls Again** once, press Play and open it with **E**. These use `FogDemoDoor.cs`, a demo script that the fog does not depend on.

## Fog Collider types

| Type | What it does |
| --- | --- |
| Splat | Opens the fog as the object moves |
| Solid | Pushes the fog around an object, such as a character or a prop |
| Vortex | Spins the fog |
| Emitter | Creates fog |
| Attractor | Pulls the fog in or pushes it away |
| Jet | Blows the fog in one direction |
| Moving Wall | Blocks the fog like a wall, and can move |

## Use it from code

```csharp
using FogSimulation;

FogController.TriggerSplat(transform.position, 1f);
FogController.SetEnabled(false);
```

`TriggerSplat` opens a shockwave, such as an explosion. The strength goes from 0.1 to 3. `SetEnabled` turns the fog on or off.

## Contact

- [Discord](https://discord.gg/JsKrDKwghr)
- [emanuel.apaza.200325@gmail.com](mailto:emanuel.apaza.200325@gmail.com)

## Credits

- **For video Teaser: Third Person Controller:** [Third Person Controller - Fly Mode](https://assetstore.unity.com/packages/templates/systems/3rd-person-controller-fly-mode-28647) by Vinicius Marques
- **Terrain textures:** Evanatt (created in Substance Designer and Blender)
- **Noise textures:** Evanatt (created in Substance Designer)
- **Fluid simulation & raymarching system:** Evanatt + Qwen (IA)
