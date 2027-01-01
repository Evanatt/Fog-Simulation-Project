# Fog Simulation Manual

Version 1.2.0

Real-time fog for Unity that behaves like a fluid. It opens as the player walks through it, hits walls, goes through doors and reacts to light. It is drawn with raymarching, so it needs no mesh and no particles.

## Contents

1. [Features](#1-features)
2. [Requirements](#2-requirements)
3. [Install](#3-install)
4. [What does my scene need?](#4-what-does-my-scene-need)
5. [Zones and paint together](#5-zones-and-paint-together)
6. [Paint layers](#6-paint-layers)
7. [Color](#7-color)
8. [Look Presets and Scene Profiles](#8-look-presets-and-scene-profiles)
9. [Walls and doors](#9-walls-and-doors)
10. [Fog Collider types](#10-fog-collider-types)
11. [Recommended quality values](#11-recommended-quality-values)
12. [Use it from code](#12-use-it-from-code)
13. [If something is wrong](#13-if-something-is-wrong)
14. [Contact](#14-contact)

## 1. Features

- **Fluid simulation:** 2D Navier-Stokes with swirls, wind and two fog layers that move at different speeds.
- **Player interaction:** footprints, wakes, and shockwaves when the player jumps and lands.
- **Fog Zones:** shapes placed in the scene that keep the fog in one area.
- **Paint Mode:** paint where the fog goes, how dense it is and what color it has, directly on the ground.
- **Paint layers:** keep parts of the painted fog apart, and turn each one on or off.
- **Color:** give each Fog Zone its own color, or paint it with a brush. Colors blend where they meet.
- **Zones and paint together:** zones can overlap each other and mix with painted fog.
- **Walls:** the fog stops, piles up and splashes, harder when the player runs than when they walk. Walls are detected for you, filtered by layer, by tag or by both.
- **Doors and moving walls:** a closed door holds the fog, a moving one pushes it, and an open one lets it through.
- **Fog Colliders:** objects that push, spin, create, attract or blow the fog.
- **Light reaction:** the fog gets thinner or thicker where there is more light. Light cookies cut shapes in it. Point and Spot lights can also color the top of the fog.
- **Look gallery:** save looks as presets, group them in folders and apply them from a picture.
- **Scene Profiles:** each scene keeps its own zones, walls and paint, and loads them by itself.
- **Performance options:** simulation rate, number of samples, distance quality and half-resolution drawing.
- **Quick Setup window:** checks the project, does the setup for you and includes a guide, in English and Spanish.

## 2. Requirements

- Unity 6 (6000.0) or newer
- Universal Render Pipeline 17 with Render Graph, which is the default in Unity 6
- Windows PC with DirectX 11. Mobile is not supported

It is developed and tested with Unity 6000.0.59f2.

## 3. Install

1. Import the package into a URP project.
2. The **Quick Setup** window opens the first time. You can open it again from **Window > Fog Simulation Quick Setup**.
3. Choose what you want to make and press **Set It Up for Me**.
4. Finish any step still marked as needed, then press Play.

All the settings are in **Window > Fog Simulation**.

## 4. What does my scene need?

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

## 5. Zones and paint together

Fog Zones and Paint Mode work at the same time. In **Paint Mask**, **With Fog Zones** sets how they mix:

| Option | Result |
| --- | --- |
| Merge with Zones | Fog in the zones and also where you paint |
| Only Inside Zones | Fog only where a zone and the paint overlap |
| Cut Out of Zones | The paint removes fog from the zones, for example to open a path |

- **Blend Distance** sets how gradually the height and the density change where two areas meet.
- **Paint Only in Zones** keeps the brush inside the edges of the zones. Use it with the **Density** brush to thicken or thin parts of a zone.
- **View Distance** sets how far away you can see zones and painted fog. The default is 500 m.
- Zones that touch other fog look best with the global wind. If one of them does not use it, **Fog Zones** shows a button to fix it.

## 6. Paint layers

The brush paints on the layer selected in **Paint Mask > Layers**. Each layer has a checkbox to show or hide it and a slider for its strength.

- Where layers overlap, the strongest fog stays and their densities multiply.
- Colors on upper layers cover the ones below.
- **Remove** takes a layer out of the list but keeps its texture files in the project.

## 7. Color

There are three ways to color the fog, and they work together:

1. **One zone:** turn on **Own Color** in a Fog Zone. Where it meets other fog, the colors blend over the **Blend Distance**.
2. **By hand:** in Paint Mode, choose the **Color** brush. It goes on top of the color of the zones. To remove color and keep the fog, choose the **Erase** brush and set **Erases** to **Only Color**. With the Color brush, Shift does the same and Ctrl smooths the color. **Color Softness** sets how gradually painted colors mix. Press C to pick the color under the brush.
3. **From lights:** in **Light Reaction**, turn on **Color from Point and Spot Lights**. The top of the fog takes the color of each light within its range. Density and brightness stay the same.

### Blend zones and paint

- **Smooth Color Too:** the Smooth brush also mixes the colors, not only the fog.
- **Include Fog Zone Colors:** a paint layer takes the color of the zones that have **Own Color**. The preview in Paint Mask shows them under your paint, and the Smooth brush mixes both. **Zone Color Reach** sets how far they spread into the painted fog.
- The layer follows the zones when you move or recolor them in the Editor. If you turn the zones off, it keeps their colors until you press **Clear Color of This Layer**.
- If you turn Paint Mask off, each zone shows only its own color.

### Bake light colors (optional)

**Bake Light Colors**, in Paint Mask, saves the color of static Point and Spot lights in a layer called **Baked Lights**. First select the lights that never move and turn on **Static** at the top of the Inspector. It is not the **Mode** setting of the light. The bake and its strength belong to the scene, not to the Look Preset. Baked lights no longer add color in real time, so the color is not counted twice. Lights with a cookie are not baked. Rebaking replaces only that layer. A few lights cost very little in real time, so most scenes do not need it.

## 8. Look Presets and Scene Profiles

There are two kinds of files, because they answer different questions.

| File | What it stores | Where it works |
| --- | --- | --- |
| Look Preset | How the fog looks: simulation, noise, wind, color, height, light reaction and performance | Any scene |
| Scene Profile | Where the fog is: Fog Zones, Walls & Collisions, Paint Mask, floor height and world limits | The scene it was made for |

To save the fog of a scene:

1. Set up its zones, walls and paint.
2. Go to **This Scene**, type a name in **New Profile** and press **Save New**.

The profile stays linked to the scene through its Fog Controller. It updates when you save the scene, and loads with it in the Editor and in the build. Loading a Look Preset never changes the zones, the walls or the paint.

Without a profile, all your scenes share the same zones, walls and paint settings.

### Build your own gallery

Look Presets are grouped by folder. To add a look:

1. Create a folder and choose it in **Save In**.
2. Type a name and press **Save New**.
3. Frame the fog and press **Capture Thumbnail**. The fog must be visible, so press Play or turn on **Simulate in Edit Mode**.
4. If you save a sample scene in the same folder, the gallery shows a button to open it.

## 9. Walls and doors

1. Give the walls a Collider.
2. In **Walls & Collisions**, turn on **Collide with Walls**.
3. In **Walls Are**, choose which objects count as walls: by layer, by tag, or by either one.
4. Press **Detect Walls**. Detect again after you move or add walls.

Some objects should not stop the fog even though they have a Collider, such as small props or invisible triggers. Put those on the `FogIgnore` layer.

For a door, select the part that moves and press **Make Selected Object a Moving Wall**. It can move with an animation, a script or physics, and it does not need a new detection.

To test a door of your own, press **Add Test Door** next to its name in the list of moving walls, press Play and open it with **E**. To start from one already made, use **GameObject > Fog Demo > Swing Door** or **Gate**, press **Detect Walls Again** once, press Play and open it with **E**. These use `FogDemoDoor.cs`, a demo script that the fog does not depend on.

## 10. Fog Collider types

| Type | What it does |
| --- | --- |
| Splat | Opens the fog as the object moves |
| Solid | Pushes the fog around an object, such as a character or a prop |
| Vortex | Spins the fog |
| Emitter | Creates fog |
| Attractor | Pulls the fog in or pushes it away |
| Jet | Blows the fog in one direction |
| Moving Wall | Blocks the fog like a wall, and can move |

## 11. Recommended quality values

The `Default` preset uses the medium values.

| Setting | Low | Medium | High |
| --- | --- | --- | --- |
| Samples | 4 | 8 | 14 |
| Half-Res Composite | On | On | Off |
| Simulation Rate (Hz) | 30 | 60 | 60 |
| Area Size (m) | 55 | 55 | 40 |
| Texels per Meter | 8 | 32 | 32 |
| Vel/Pressure Res | 128 | 256 | 256 |
| Pressure Iterations | 8 | 14 | 20 |
| Max Fog Step (m) | 1.8 | 1.3 | 0.8 |
| Soft Shadow | Off | On | On |

The fluid map has a limit of 768 pixels. For finer swirls, make **Area Size** smaller instead of raising **Texels per Meter**.

### Frame rate limit

**Play Mode FPS Limit**, in **Optimization**, is 60 by default. It keeps the GPU from drawing more frames than needed, which lowers its load and heat. It applies to the whole game while the fog is on, in the Editor and in builds. Set it to 0 to remove the limit. If your game already sets `Application.targetFrameRate`, that value is kept.

## 12. Use it from code

```csharp
using FogSimulation;

FogController.TriggerSplat(transform.position, 1f);
FogController.SetEnabled(false);
```

`TriggerSplat` opens a shockwave, such as an explosion. The strength goes from 0.1 to 3. `SetEnabled` turns the fog on or off.

## 13. If something is wrong

- **No fog at all:** the **Setup** tab of the Quick Setup window shows what is missing.
- **No fog in the Scene view:** turn on **Simulate in Edit Mode**.
- **The fog fades when you move away:** raise **View Distance** in Paint Mask. If the fog covers the whole level, raise **Far Cutoff** in Height Fog.
- **Fog in the Editor but not in the build:** the quality level of the build uses a renderer without fog.
- **The player does not move the fog:** check that it is tagged `Player` and that it is inside the fog's height.
- **The fog stops where there is no wall:** turn on **Show in Scene View**, then change **Walls Are**, use the `FogIgnore` layer or raise **Ignore Below**.

## 14. Contact

- [Discord](https://discord.gg/JsKrDKwghr)
- [emanuel.apaza.200325@gmail.com](mailto:emanuel.apaza.200325@gmail.com)
- [GitHub](https://github.com/Evanatt/Fog-Simulation-Project)
