// =============================================================================
// FogSimulationSettings.cs
// Serializable settings bag shared between Feature, Pass and Editor
// =============================================================================
using System;
using UnityEngine;

namespace FogSimulation
{
    public enum FogHeightFalloffMode
    {
        Exponential = 0,
        Bell = 1
    }

    [Serializable]
    public class FogSimulationSettings
    {
        [Header("Global")]
        public bool enabled = true;

        [Header("Simulation")]
        [Range(128, 512)]
        [Tooltip("Resolution of the fluid simulation buffer (power of 2 recommended)")]
        public int simulationResolution = 512;

        [Range(0f, 3f)]
        [Tooltip("Curl noise strength – controls how turbulent / swirly the fog is")]
        public float curlStrength = 0.8f;

        [Range(0.02f, 2f)]
        [Tooltip("How fast the disturbed trail fills back in (lower = longer trail)")]
        public float trailRecoveryRate = 0.25f;

        [Range(0f, 1f)]
        [Tooltip("How much the fluid velocity distorts the wispy noise layers")]
        public float noiseDistortion = 0.45f;

        // Kept for compatibility
        [HideInInspector]
        public float dissipationRate = 0.02f;

        [Header("Noise")]
        public Texture2D noiseTexture;

        [Range(0.5f, 12f)]
        [Tooltip("Scale of the procedural FBM detail noise")]
        public float noiseScale = 4.0f;

        [Range(0.5f, 15f)]
        [Tooltip("Tiling of the seamless noise texture")]
        public float noiseTiling = 6.0f;

        [Header("Wind")]
        [Tooltip("Normalized XZ direction of wind")]
        public Vector2 windDirection = new Vector2(1f, 0.3f);

        [Range(0f, 5f)]
        public float windSpeed = 0.6f;

        [Header("Fog Appearance")]
        [ColorUsage(false, true)]
        public Color fogColor = new Color(0.45f, 0.65f, 0.95f, 1f);

        [Range(0.1f, 10f)]
        public float windowFadeContrast = 3.0f;

        [Range(0f, 2.5f)]
        [Tooltip("Global density multiplier")]
        public float fogDensity = 1.1f;

        [Range(0f, 0.9f)]
        [Tooltip("fog threshold")]
        public float fogThreshold = 0.35f;

        [Range(0.1f, 10f)]
        [Tooltip("Contrast / sharpness of fog wisps")]
        public float fogContrast = 1.3f;

        [Range(0.05f, 1f)]
        [Tooltip("Soft blend at fog boundary (smoothstep edge)")]
        public float fogSoftEdge = 0.45f;

        [Range(0f, 2f)]
        [Tooltip("Rim/pile-up brightness around the player's displaced wake")]
        public float wakeRimStrength = 0.85f;

        [Header("Height Fog")]
        [Tooltip("World Y where fog starts (floor)")]
        public float fogFloorY = 0f;

        [Range(0.2f, 20f)]
        [Tooltip("Thickness of fog band above the floor")]
        public float fogHeight = 2.5f;

        [Range(0.5f, 8f)]
        [Tooltip("How sharply fog fades toward the top of the band")]
        public float fogHeightFalloff = 1.8f;

        [Header("World Coverage (XZ)")]
        [Tooltip("Keeps high-res simulation centered around the Player (world-locked)")]
        public bool followPlayer = true;

        [Range(5f, 128f)]
        [Tooltip("Size (meters) of the high-resolution simulation window around the player")]
        public float simulationAreaSize = 80f;
        [Range(8f, 64f)]
        public float texelsPerMeter = 25f;

        public AnimationCurve fogDensityCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);


        [Tooltip("Used only when Follow Player is OFF")]
        public Vector2 fogWorldMin = new Vector2(-50f, -50f);

        [Tooltip("Used only when Follow Player is OFF")]
        public Vector2 fogWorldMax = new Vector2(50f, 50f);

        [Header("Player Interaction")]
        [Range(0.005f, 0.25f)]
        public float playerRadiusUV = 0.012f;
        [Range(0f, 3f)]
        [Tooltip("How strongly the player pushes & clears the fog")]
        public float playerDisplacementStrength = 1.4f;
        [Range(0f, 5f)]
        [Tooltip("Strength of the radial shockwave when landing from a jump")]
        public float jumpImpactStrength = 2.5f;

        [Header("Navier-Stokes Physics")]
        [Range(0f, 5f)]
        [Tooltip("Vorticity confinement: re-injects lost swirls into the wake (Fedkiw 2001)")]
        public float vorticityStrength = 1.8f;
        [Range(0, 32)]
        [Tooltip("Jacobi iterations for the pressure projection (warm-started: 4 is enough!)")]
        public int pressureIterations = 4;
        [Range(0f, 0.6f)] public float divergenceStrength = 0.12f;
        [Range(0, 5)] public int debugMode = 0;

        [Header("Optimization")]
        [Range(64, 256)]
        [Tooltip("Resolution for Velocity & Pressure solver (128 gives 16x speedup over 512)")]
        public int velocityResolution = 128;

        [Range(0f, 0.5f)]
        [Tooltip("Shifts simulation window forward toward camera look target (0 = player center, 0.35 = balanced)")]
        public float viewportLookAhead = 0.25f;

        [Tooltip("Use dynamic sample LOD based on distance (12-16 near, 8 mid, 4 far, 2 horizon)")]
        public bool useDistanceSampleLOD = true;

        [Tooltip("Render raymarching at half screen resolution and upscale (4x faster Composite)")]
        public bool halfResComposite = false;

        [Tooltip("Adaptive frame skipping: lowers simulation update rate when GPU/frame time exceeds budget")]
        public bool adaptiveSimulation = false;

        [Range(8f, 33f)]
        [Tooltip("Target frame time budget in ms before adaptive simulation throttles")]
        public float frameBudgetMs = 16.6f;

        [Header("Height Fog Mode")]
        [Tooltip("On: fog bottom follows terrain height per pixel. Off: flat slab from Floor Y.")]
        public bool useTerrainFog = true;

        [Header("Volume Raymarching (Fake 3D)")]
        [Range(1, 16)]
        [Tooltip("Number of samples along the ray inside the fog slab (4, 8, 16)")]
        public int volumeSamples = 8;

        [Tooltip("Vertical density profile inside the slab: Exponential (dense bottom) or Bell (soft top & bottom)")]
        public FogHeightFalloffMode heightFalloffMode = FogHeightFalloffMode.Exponential;

        [Range(0f, 2f)]
        [Tooltip("Parallax offset multiplier across slab height (1.0 = physically accurate 3D parallax)")]
        public float parallaxStrength = 1.0f;
        [Range(0f, 2f)]
        [Tooltip("How much the height is influenced by density (0 = no effect, 1 = fully influenced)")]
        public float heightFromDensity = 1f;

        
        [Tooltip("Maximum step size for fog raymarching (meters)")]
        [Range(0.1f, 2f)]
        public float maxFogStep = 0.8f;

        [Range(0.05f, 3f)]
        [Tooltip("Depth-aware soft blending distance around static scene objects (meters)")]
        public float depthSoftness = 0.35f;

        [Tooltip("Enable soft self-shadowing inside the fog volume toward the main light")]
        public bool enableSoftShadow = true;

        [Range(0f, 1f)]
        [Tooltip("Strength of the volumetric soft shadow")]
        public float softShadowStrength = 0.35f;

        [Header("Performance / LOD")]
        public float fogNearDistance = 5f;
        public float fogFarDistance = 120f;

        [Header("World Coverage")]
        [Tooltip("If true, fog range follows the simulation window (Follow Player). If false, use fixed World Min/Max.")]
        public bool useSimulationBoundsForFog = true;
        // Legacy
        [HideInInspector]
        public float playerRadiusMeters = 2.0f;
        [HideInInspector]
        public float playerDisplacementRadius = 0.08f;


        [Header("Dual Layer (Stacked Fog)")]
        public bool useDualLayer = true;
        [Range(1f, 2f)] public float upperLayerShear = 1.35f;
        [Range(0f, 1f)] public float upperLayerStrength = 0.85f;
        [Range(0f, 1f)] public float layerBlendLow = 0.35f;
        [Range(0f, 1f)] public float layerBlendHigh = 0.75f;
        [Range(0.5f, 3f)] public float upperRecoveryMul = 1.3f;


    }
}
