using System;

namespace FogSimulation.Editor
{
    public static class FogSetupGuide
    {
        #region Types
        public sealed class Topic
        {
            public string Title;
            public string Summary;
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

        #region Links
        public static readonly Link[] Links =
        {
            new Link { Label = "Documentation", Description = "Every setting explained.", Url = "" },
            new Link { Label = "Video tutorial", Description = "The setup from start to finish.", Url = "" },
            new Link { Label = "Support", Description = "Ask a question or report a problem.", Url = "" }
        };

        public static bool HasLinks => Array.Exists(Links, link => link.IsReady);
        #endregion

        #region Topics
        public static readonly Topic[] Topics =
        {
            new Topic
            {
                Title = "Choose where the fog is",
                Summary = "Use Fog Zones for clear areas, or paint the fog by hand.",
                Steps = new[]
                {
                    "Open Window > Fog Simulation and go to Fog Zones.",
                    "Pick a shape and press Add Fog Zone. Move it like any other object.",
                    "Set its height and density in the Inspector.",
                    "To paint, press Enable Paint Mode and draw on objects with the ground tag in the Scene view."
                }
            },
            new Topic
            {
                Title = "Choose a look",
                Summary = "Start from a preset and change what you need.",
                Steps = new[]
                {
                    "In Presets, pick one and press Load.",
                    "Change the color, density and contrast in Fog Appearance.",
                    "Change how much the fog moves in Simulation and Wind.",
                    "Press Save New to keep your own look."
                }
            },
            new Topic
            {
                Title = "Make the fog hit walls",
                Summary = "The fog stops at walls, piles up and splashes against them.",
                Steps = new[]
                {
                    "Give your walls a Collider.",
                    "In Walls & Collisions, turn on Collide with Walls and press Detect Walls.",
                    "Turn on Show in Scene View to see what was detected.",
                    "Put anything that should not stop the fog on the FogIgnore layer and detect again.",
                    "Set Full Splash Speed a little below your running speed, so walking gives a softer splash."
                }
            },
            new Topic
            {
                Title = "Add doors and moving walls",
                Summary = "Doors stop the fog when closed, push it as they move and let it through when open.",
                Steps = new[]
                {
                    "Select the part of the door that moves. It needs a Collider.",
                    "In Walls & Collisions, step 5, press Make Selected Object a Moving Wall.",
                    "Move it with an animation, a script or physics. Turning the object off opens the way too."
                }
            },
            new Topic
            {
                Title = "Add effects with Fog Collider",
                Summary = "One component with several ways to act on the fog.",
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
                Steps = new[]
                {
                    "In Light Reaction, turn on React to Light.",
                    "Choose Thin or Thicken and set the Strength.",
                    "Use a light with a cookie to cut shapes in the fog."
                }
            },
            new Topic
            {
                Title = "Use it from code",
                Summary = "The effects most games need are one line away.",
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
                Steps = new[]
                {
                    "Turn on Half-Res Composite in Optimization.",
                    "Lower Samples in Height Fog to 4.",
                    "Lower Texels per Meter, or make Area Size smaller, in World Coverage.",
                    "Lower Simulation Rate to 30."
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
                    "Fog in the Editor but not in the build: the quality level of the build uses a renderer without fog.",
                    "The player does not move the fog: check that it is tagged Player and that it is inside the fog's height.",
                    "The fog stops where there is no wall: turn on Show in Scene View, then use the FogIgnore layer or raise Ignore Below."
                }
            }
        };
        #endregion
    }
}
