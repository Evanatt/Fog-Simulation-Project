using System;

namespace FogSimulation.Editor
{
    public enum FogSetupScenario
    {
        Paint,
        Area,
        Interior,
        Player,
        Everything
    }

    public enum FogSetupTask
    {
        Pipeline,
        RenderGraph,
        Renderer,
        Tag,
        Layer,
        Controller,
        Player,
        Floor,
        Paint,
        Area,
        Walls
    }

    public static class FogSetupGuide
    {
        #region Types
        public sealed class Topic
        {
            public string Title;
            public string Summary;
            public string BestFor;
            public string[] Steps;
        }

        public sealed class Link
        {
            public string Label;
            public string Description;
            public string Url;
            public bool IsReady => !string.IsNullOrWhiteSpace(Url);
        }
        #endregion

        #region Scenarios
        public sealed class Scenario
        {
            public FogSetupScenario Id;
            public string Title;
            public string Description;
            public FogSetupTask[] Tasks;
        }

        public static readonly Scenario[] Scenarios =
        {
            new Scenario
            {
                Id = FogSetupScenario.Paint,
                Title = "Paint fog on the ground",
                Description = "A swamp, a path or a valley. You only need to tag the floor and paint.",
                Tasks = new[] { FogSetupTask.Tag, FogSetupTask.Floor, FogSetupTask.Paint }
            },
            new Scenario
            {
                Id = FogSetupScenario.Area,
                Title = "Fog in one area",
                Description = "A graveyard, a lake or a courtyard. You only need a Fog Zone.",
                Tasks = new[] { FogSetupTask.Area }
            },
            new Scenario
            {
                Id = FogSetupScenario.Interior,
                Title = "Rooms with walls and doors",
                Description = "A dungeon, a castle or a cave. The fog hits the walls and goes through open doors.",
                Tasks = new[] { FogSetupTask.Area, FogSetupTask.Controller, FogSetupTask.Player, FogSetupTask.Walls }
            },
            new Scenario
            {
                Id = FogSetupScenario.Player,
                Title = "Fog the player moves",
                Description = "The fog opens as the player walks, runs and lands. It covers the whole level unless you add an area.",
                Tasks = new[] { FogSetupTask.Controller, FogSetupTask.Player }
            },
            new Scenario
            {
                Id = FogSetupScenario.Everything,
                Title = "Everything",
                Description = "Every step, to try all the features.",
                Tasks = new[] { FogSetupTask.Tag, FogSetupTask.Layer, FogSetupTask.Controller, FogSetupTask.Player, FogSetupTask.Floor, FogSetupTask.Area, FogSetupTask.Walls }
            }
        };

        public static bool Needs(FogSetupScenario scenario, FogSetupTask task)
        {
            if (task <= FogSetupTask.Renderer) return true;
            foreach (Scenario item in Scenarios)
                if (item.Id == scenario) return Array.IndexOf(item.Tasks, task) >= 0;
            return false;
        }
        #endregion

        #region Links
        public static readonly Link[] Links =
        {
            new Link { Label = "Documentation", Description = "Every setting explained.", Url = "" },
            new Link { Label = "Discord", Description = "Ask questions, share your scenes and report problems.", Url = "https://discord.gg/JsKrDKwghr" },
            new Link { Label = "Email", Description = "emanuel.apaza.200325@gmail.com", Url = "mailto:emanuel.apaza.200325@gmail.com?subject=Fog%20Simulation" }
        };
        #endregion

        #region Topics
        public static readonly Topic[] Topics =
        {
            new Topic
            {
                Title = "What do I really need?",
                Summary = "Less than it seems. The Setup tab marks only what your kind of scene needs, and the rest is optional.",
                Steps = new[]
                {
                    "Always: the fog in the renderer. It is one button and once per project.",
                    "To place the fog: a Fog Zone or some paint. One of them is enough, and you can also use both.",
                    "For the player to move it: a Fog Controller and an object tagged Player.",
                    "Walls, doors, light and Fog Colliders are extras. Add them only where the scene asks for them."
                }
            },
            new Topic
            {
                Title = "Choose where the fog is",
                Summary = "Use Fog Zones for clear areas, or paint the fog by hand.",
                BestFor = "Every scene. Zones suit rooms, lakes and courtyards. Painting suits paths, swamps and uneven ground.",
                Steps = new[]
                {
                    "Open Window > Fog Simulation and go to Fog Zones.",
                    "Pick a shape and press Add Fog Zone. Move it like any other object.",
                    "Set its height and density in the Inspector.",
                    "To paint, press Enable Paint Mode and draw on objects with the ground tag in the Scene view.",
                    "View Distance, in Paint Mask, sets how far away you can see zones and painted fog."
                }
            },
            new Topic
            {
                Title = "Join zones and paint",
                Summary = "Zones can overlap each other and share the scene with painted fog.",
                BestFor = "Large scenes that need clear areas and also details made by hand.",
                Steps = new[]
                {
                    "In Paint Mask, With Fog Zones sets how they mix: merge both, keep the paint only inside the zones, or cut the zones with it.",
                    "Raise Blend Distance if the height or density changes too sharply where they meet.",
                    "Turn on Paint Only in Zones and use the Density brush to thicken or thin parts of a zone without going past its edge.",
                    "Keep every zone that touches other fog on the global wind. If one is not, Fog Zones shows a button to fix it."
                }
            },
            new Topic
            {
                Title = "Paint in layers",
                Summary = "Keep different parts of the painted fog apart and turn each one on or off.",
                BestFor = "Trying versions of a scene, or keeping the base fog apart from the details.",
                Steps = new[]
                {
                    "In Paint Mask, press Add Layer. The brush paints on the selected layer.",
                    "Use the checkbox next to its name to show or hide the layer, and the slider to make it weaker.",
                    "Where two layers overlap, the strongest fog stays and their densities multiply.",
                    "Move a layer up if its colors should cover the ones below."
                }
            },
            new Topic
            {
                Title = "Use more than one color",
                Summary = "Each Fog Zone can have its own color, and a brush paints color by hand.",
                BestFor = "Toxic swamps, magic areas and scenes where two kinds of fog meet.",
                Steps = new[]
                {
                    "In a Fog Zone, turn on Own Color and choose it. Where two zones meet, the colors blend over the Blend Distance.",
                    "To paint it, turn on Paint Mode and choose the Color brush. It works over zones and over painted fog.",
                    "To remove color and keep the fog, choose the Erase brush and set Erases to Only Color. With the Color brush, Shift does the same.",
                    "Color Softness, in Paint Mask, sets how gradually painted colors mix."
                }
            },
            new Topic
            {
                Title = "Use different fog in each scene",
                Summary = "Look Presets store how the fog looks. A Scene Profile stores where it is: zones, walls and paint.",
                BestFor = "Projects with more than one scene with fog.",
                Steps = new[]
                {
                    "Set up the zones, walls and paint of the scene.",
                    "In This Scene, press Save New. The profile stays linked to the scene.",
                    "It updates when you save the scene, and loads with it in the Editor and in the build.",
                    "Look Presets work in any scene and never change its zones, walls or paint."
                }
            },
            new Topic
            {
                Title = "Choose a look",
                Summary = "Start from a preset and change what you need.",
                BestFor = "Every scene.",
                Steps = new[]
                {
                    "In Look Presets, click the picture of the one you want. Undo brings back the previous look.",
                    "Change the color, density and contrast in Fog Appearance.",
                    "Change how much the fog moves in Simulation and Wind.",
                    "Press Save New to keep your own look."
                }
            },
            new Topic
            {
                Title = "Blend zone colors with the paint",
                Summary = "A paint layer can take the colors of the Fog Zones, so the brush mixes them with yours.",
                BestFor = "Soft borders between zones and painted fog.",
                Steps = new[]
                {
                    "Turn on Own Color in the zones, select a layer in Paint Mask and turn on Include Fog Zone Colors.",
                    "Zone Color Reach sets how far each color spreads into the painted fog around the zone.",
                    "Choose the Smooth brush with Smooth Color Too on, and go over the border between two colors.",
                    "With the Color brush, press C to pick the color of the fog under the brush.",
                    "If you turn the zones off, the layer keeps their colors until you press Clear Color of This Layer."
                }
            },
            new Topic
            {
                Title = "Bake the color of still lights",
                Summary = "Save the color of static lights in a paint layer. It is optional: a few lights cost very little in real time.",
                BestFor = "Scenes with many Point or Spot lights that never move.",
                Steps = new[]
                {
                    "Select the lights that never move and turn on Static at the top of the Inspector. It is not the Mode setting of the light.",
                    "In Paint Mask, turn on Use Paint Mask and press Bake Light Colors.",
                    "The color goes to its own layer, called Baked Lights. Those lights no longer add color in real time.",
                    "If you move a light or change its color, press Rebake Light Colors."
                }
            },
            new Topic
            {
                Title = "Build your own gallery of looks",
                Summary = "Look Presets are grouped by folder and shown with a picture.",
                BestFor = "Teams and artists who reuse the same looks in several scenes.",
                Steps = new[]
                {
                    "Create a folder for the look and choose it in Save In.",
                    "Type a name and press Save New.",
                    "Frame the fog in the Scene view, or in the Game view while playing, and press Capture Thumbnail.",
                    "Save a sample scene in the same folder and the gallery shows a button to open it."
                }
            },
            new Topic
            {
                Title = "Make the fog hit walls",
                Summary = "The fog stops at walls, piles up and splashes against them.",
                BestFor = "Dungeons, castles, caves and streets. Open fields do not need it.",
                Steps = new[]
                {
                    "Give your walls a Collider.",
                    "In Walls & Collisions, turn on Collide with Walls.",
                    "In Walls Are, choose if your project marks walls by layer or by tag. If it does neither, keep On These Layers with every layer.",
                    "Press Detect Walls.",
                    "Turn on Show in Scene View to see what was detected.",
                    "Put anything that should not stop the fog on the FogIgnore layer and detect again.",
                    "Set Full Splash Speed a little below your running speed, so walking gives a softer splash."
                }
            },
            new Topic
            {
                Title = "Add doors and moving walls",
                Summary = "Doors stop the fog when closed, push it as they move and let it through when open.",
                BestFor = "Interiors where a door, a gate or a sliding wall opens during the game.",
                Steps = new[]
                {
                    "Select the part of the door that moves. It needs a Collider.",
                    "In Walls & Collisions, step 5, press Make Selected Object a Moving Wall.",
                    "To try it, press Add Test Door next to its name, then press Play and E near the door.",
                    "Move it with an animation, a script or physics. Turning the object off opens the way too."
                }
            },
            new Topic
            {
                Title = "Add effects with Fog Collider",
                Summary = "One component with several ways to act on the fog.",
                BestFor = "Magic, vents, portals, machines and objects that cross the fog.",
                Steps = new[]
                {
                    "Add the Fog Collider component to any object and choose a Type.",
                    "Splat and Solid react to moving objects.",
                    "Vortex spins the fog. Emitter creates it. Attractor pulls it in or pushes it away. Jet blows it in one direction."
                }
            },
            new Topic
            {
                Title = "Make the fog react to light",
                Summary = "The fog gets thinner, or thicker, where there is more light.",
                BestFor = "Torches, lanterns and windows. Outdoors at night it stands out more than in full sun.",
                Steps = new[]
                {
                    "In Light Reaction, turn on React to Light.",
                    "Choose Thin or Thicken and set the Strength.",
                    "Use a light with a cookie to cut shapes in the fog.",
                    "To color the fog with your lights, turn on Color from Point and Spot Lights. It uses the color, intensity and range of each one."
                }
            },
            new Topic
            {
                Title = "Use it from code",
                Summary = "The effects most games need are one line away.",
                BestFor = "Explosions, abilities and cutscenes.",
                Steps = new[]
                {
                    "FogController.TriggerSplat(position, 1f) opens a shockwave, such as an explosion.",
                    "FogController.SetEnabled(false) turns the fog off.",
                    "Set Player Override on the FogController to follow an object that is not tagged Player."
                }
            },
            new Topic
            {
                Title = "Make it faster",
                Summary = "Try these in order, from the least to the most visible.",
                BestFor = "Large levels or modest PCs.",
                Steps = new[]
                {
                    "Turn on Half-Res Composite in Optimization.",
                    "Lower Samples in Height Fog to 4.",
                    "Lower Texels per Meter to 8 in World Coverage.",
                    "Lower Simulation Rate to 30."
                }
            },
            new Topic
            {
                Title = "Recommended quality values",
                Summary = "Three starting points. The Default preset uses the medium values.",
                BestFor = "Choosing between more detail and more frames per second.",
                Steps = new[]
                {
                    "Low: Samples 4, Half-Res Composite on, Simulation Rate 30, Texels per Meter 8, Vel/Pressure Res 128, Pressure Iterations 8, Max Fog Step 1.8 and Soft Shadow off.",
                    "Medium: Samples 8, Half-Res Composite on, Simulation Rate 60, Area Size 55, Vel/Pressure Res 256, Pressure Iterations 14, Max Fog Step 1.3 and Soft Shadow on.",
                    "High: like Medium, but with Samples 14, Half-Res Composite off, Area Size 40, Pressure Iterations 20 and Max Fog Step 0.8.",
                    "The fluid map has a limit of 768 pixels. For finer swirls, make Area Size smaller instead of raising Texels per Meter."
                }
            },
            new Topic
            {
                Title = "If something is wrong",
                Summary = "The most common problems and what to check.",
                Steps = new[]
                {
                    "No fog at all: the Setup tab shows what is missing.",
                    "No fog in the Scene view: turn on Simulate in Edit Mode.",
                    "The fog fades when you move away: raise View Distance in Paint Mask. If the fog covers the whole level, raise Far Cutoff in Height Fog.",
                    "Fog in the Editor but not in the build: the quality level of the build uses a renderer without fog.",
                    "The player does not move the fog: check that it is tagged Player and that it is inside the fog's height.",
                    "The fog stops where there is no wall: turn on Show in Scene View, then change Walls Are, use the FogIgnore layer or raise Ignore Below."
                }
            }
        };
        #endregion
    }
}
