using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace FogSimulation
{
    public enum FogHeightFalloffMode
    {
        Exponential = 0,
        Bell = 1
    }

    public enum FogWallFilter
    {
        Layers = 0,
        Tags = 1,
        LayersOrTags = 2
    }

    public enum FogLightMode
    {
        Thin = 0,
        Thicken = 1
    }

    public enum FogPaintMode
    {
        Add = 0,
        Erase = 1,
        Smooth = 2,
        Density = 3,
        Color = 4
    }

    public enum FogEraseTarget
    {
        [InspectorName("Fog and Color")] FogAndColor = 0,
        [InspectorName("Only Color")] OnlyColor = 1,
        [InspectorName("Only Fog")] OnlyFog = 2
    }

    public enum FogPaintBlend
    {
        Merge = 0,
        OnlyInsideZones = 1,
        CutFromZones = 2
    }

    [Serializable]
    public class FogSimulationSettings
    {
        #region Global
        [Header("Global")]
        public bool enabled = true;
        public bool simulateInEditMode = false;
        #endregion

        #region Simulation
        [Header("Simulation")]
        [Range(0f, 3f)]
        public float curlStrength = 0.8f;

        [Range(0.02f, 2f)]
        public float trailRecoveryRate = 0.25f;

        [Range(0f, 1f)]
        public float noiseDistortion = 0.45f;

        [Range(0f, 1f)]
        public float fluidPersistence = 0.6f;

        [Range(0f, 3f)]
        public float ambientEddies = 1f;
        #endregion

        #region Noise
        [Header("Noise")]
        public Texture2D noiseTexture;

        [Range(0.5f, 12f)]
        public float noiseScale = 4.0f;

        [Range(0.5f, 15f)]
        public float noiseTiling = 6.0f;

        [Range(0f, 1f)]
        public float billowStrength = 0.7f;

        [Range(0f, 3f)]
        public float turbulenceSpeed = 1f;
        #endregion

        #region Wind
        [Header("Wind")]
        public Vector2 windDirection = new Vector2(1f, 0.3f);

        [Range(0f, 5f)]
        public float windSpeed = 0.6f;
        #endregion

        #region Appearance
        [Header("Fog Appearance")]
        [ColorUsage(false, true)]
        public Color fogColor = new Color(0.45f, 0.65f, 0.95f, 1f);

        [Range(0.1f, 10f)]
        public float windowFadeContrast = 3.0f;

        [Range(0f, 2.5f)]
        public float fogDensity = 1.1f;

        [Range(0f, 0.9f)]
        public float fogThreshold = 0.35f;

        [Range(0.1f, 10f)]
        public float fogContrast = 1.3f;

        [Range(0.05f, 1f)]
        public float fogSoftEdge = 0.45f;

        [Range(0f, 2f)]
        public float wakeRimStrength = 0.85f;
        #endregion

        #region HeightFog
        [Header("Height Fog")]
        public float fogFloorY = 0f;

        [Range(0.2f, 20f)]
        public float fogHeight = 2.5f;

        [Range(0.5f, 8f)]
        public float fogHeightFalloff = 1.8f;
        #endregion

        #region WorldCoverage
        [Header("World Coverage (XZ)")]
        public bool followPlayer = true;

        [Range(5f, 128f)]
        public float simulationAreaSize = 80f;

        [Range(8f, 64f)]
        public float texelsPerMeter = 25f;

        public AnimationCurve fogDensityCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);

        public Vector2 fogWorldMin = new Vector2(-50f, -50f);
        public Vector2 fogWorldMax = new Vector2(50f, 50f);

        [Header("World Coverage")]
        public bool useSimulationBoundsForFog = true;
        #endregion

        #region Zones
        [Header("Fog Zones")]
        public bool useZones = false;

        [Range(20f, 1000f)]
        public float viewDistance = 500f;

        [Range(0f, 10f)]
        public float zoneBlendDistance = 2f;
        #endregion

        #region PaintMask
        [Header("Paint Mask")]
        public bool enablePaintMask = false;

        [SerializeField, HideInInspector, FormerlySerializedAs("paintMaskAsset")]
        private Texture2D singlePaintMask;

        [SerializeField]
        private List<FogPaintLayer> paintLayers = new List<FogPaintLayer>();
        public int activePaintLayer;

        [Range(0f, 5f)]
        public float paintColorSoftness = 0.5f;

        [Range(0.1f, 3f)]
        public float bakedLightStrength = 1f;

        public FogPaintBlend paintBlend = FogPaintBlend.Merge;
        public string paintTargetTag = "ground";
        public int paintResolution = 512;
        public Vector2 paintWorldMin = new Vector2(-50f, -50f);
        public Vector2 paintWorldMax = new Vector2(50f, 50f);
        public bool smoothPaintEdges = false;

        [Range(0.5f, 4f)]
        public float paintSmoothRadius = 1.5f;

        public bool useTerrainFog = true;

        [HideInInspector]
        public Texture2D reliefMapAsset;

        [HideInInspector]
        public Vector2 reliefWorldMin;

        [HideInInspector]
        public Vector2 reliefWorldMax;

        [HideInInspector]
        public float reliefMinY;

        [HideInInspector]
        public float reliefMaxY;

        public List<FogPaintLayer> PaintLayers
        {
            get
            {
                paintLayers = FogPaintLayer.Upgrade(paintLayers, ref singlePaintMask);
                return paintLayers;
            }
            set
            {
                singlePaintMask = null;
                paintLayers = value ?? new List<FogPaintLayer>();
            }
        }

        public FogPaintLayer ActiveLayer
        {
            get
            {
                List<FogPaintLayer> layers = PaintLayers;
                return layers.Count > 0 ? layers[Mathf.Clamp(activePaintLayer, 0, layers.Count - 1)] : null;
            }
        }

        public Texture2D ActivePaintMask
        {
            get => ActiveLayer?.mask;
            set => EnsureActiveLayer().mask = value;
        }

        public bool HasPaintedFog
        {
            get
            {
                List<FogPaintLayer> layers = PaintLayers;
                for (int i = 0; i < layers.Count; i++)
                    if (layers[i].AddsFog) return true;
                return false;
            }
        }

        public bool HasPaintedColor
        {
            get
            {
                List<FogPaintLayer> layers = PaintLayers;
                for (int i = 0; i < layers.Count; i++)
                    if (layers[i].AddsColor || layers[i].AddsZoneColor) return true;
                return false;
            }
        }

        public FogPaintLayer EnsureActiveLayer()
        {
            if (PaintLayers.Count == 0) paintLayers.Add(new FogPaintLayer());
            return ActiveLayer;
        }

        public bool PaintActive => enablePaintMask && HasPaintedFog;

        public bool PaintAddsFog => PaintActive && (!useZones || paintBlend == FogPaintBlend.Merge);

        public bool UsesAreas => useZones || PaintActive;

        public bool ReliefActive => enablePaintMask && useTerrainFog && reliefMapAsset != null;
        #endregion

        #region Walls
        [Header("Walls")]
        public bool enableWalls = false;
        public FogWallFilter wallFilter = FogWallFilter.Layers;
        public LayerMask wallMask = ~0;
        public string[] wallTags = new string[0];

        [Range(0.1f, 3f)]
        public float wallMinHeight = 0.5f;

        [Range(0.1f, 1f)]
        public float wallDetail = 0.25f;

        [Range(0f, 1f)]
        public float wallBounce = 0.35f;

        [Range(0f, 3f)]
        public float wallPileUp = 1f;

        [Range(1f, 20f)]
        public float wallImpactSpeed = 7f;

        public bool enableWallClimb = true;

        [Range(0.1f, 6f)]
        public float wallClimbHeight = 2.5f;

        [Range(0.2f, 4f)]
        public float wallClimbWidth = 1f;

        [Range(0f, 3f)]
        public float wallClimbSpeed = 1f;

        [HideInInspector]
        public Texture2D wallMapAsset;

        [HideInInspector]
        public Vector2 wallWorldMin;

        [HideInInspector]
        public Vector2 wallWorldMax;

        [HideInInspector]
        public float wallCoverage;

        public const float WallMapRange = 4f;
        public const float WallMapHeight = 12f;

        public bool WallsActive => enableWalls && wallMapAsset != null;
        #endregion

        #region LightReaction
        [Header("Light Reaction")]
        public bool enableLightReaction = false;
        public FogLightMode lightMode = FogLightMode.Thin;

        [Range(0f, 1f)]
        public float lightInfluence = 0.8f;

        [Range(0f, 5f)]
        public float lightThreshold = 0.2f;

        [Range(0.05f, 10f)]
        public float lightFull = 1.5f;

        public bool lightUseDirectional = true;
        public bool lightUseShadows = true;

        public bool lightTint = false;

        [Range(0f, 3f)]
        public float lightTintStrength = 1f;

        public bool LightThinsFog => enableLightReaction && lightInfluence > 0.001f;
        public bool LightTintsFog => lightTint && lightTintStrength > 0.001f;
        #endregion

        #region PlayerInteraction
        [Header("Player Interaction")]
        [Range(0.005f, 0.25f)]
        public float playerRadiusUV = 0.012f;

        [Range(0f, 3f)]
        public float playerDisplacementStrength = 1.4f;

        [Range(0f, 5f)]
        public float jumpImpactStrength = 2.5f;
        #endregion

        #region Physics
        [Header("Navier-Stokes Physics")]
        [Range(0f, 5f)]
        public float vorticityStrength = 1.8f;

        [Range(0, 32)]
        public int pressureIterations = 4;

        [Range(0f, 0.6f)]
        public float divergenceStrength = 0.12f;

        [Range(0, 5)]
        public int debugMode = 0;
        #endregion

        #region Optimization
        [Header("Optimization")]
        [Range(0, 240)]
        public int playModeFrameLimit = 60;

        [Range(20, 120)]
        public int simulationRate = 60;

        [Range(64, 256)]
        public int velocityResolution = 128;

        [Range(0f, 0.5f)]
        public float viewportLookAhead = 0.25f;

        public bool useDistanceSampleLOD = true;
        public bool halfResComposite = false;
        public bool adaptiveSimulation = false;

        [Range(8f, 33f)]
        public float frameBudgetMs = 16.6f;

        [Header("Performance / LOD")]
        public float fogNearDistance = 5f;
        public float fogFarDistance = 120f;
        #endregion

        #region VolumeRaymarching
        [Header("Volume Raymarching")]
        [Range(1, 16)]
        public int volumeSamples = 8;

        public FogHeightFalloffMode heightFalloffMode = FogHeightFalloffMode.Exponential;

        [Range(0f, 2f)]
        public float parallaxStrength = 1.0f;

        [Range(0f, 2f)]
        public float heightFromDensity = 1f;

        [Range(0.1f, 2f)]
        public float maxFogStep = 0.8f;

        [Range(0.05f, 3f)]
        public float depthSoftness = 0.35f;

        public bool enableSoftShadow = true;

        [Range(0f, 1f)]
        public float softShadowStrength = 0.35f;
        #endregion

        #region DualLayer
        [Header("Dual Layer")]
        public bool useDualLayer = true;

        [Range(1f, 2f)]
        public float upperLayerShear = 1.35f;

        [Range(0f, 1f)]
        public float upperLayerStrength = 0.85f;

        [Range(0f, 1f)]
        public float layerBlendLow = 0.35f;

        [Range(0f, 1f)]
        public float layerBlendHigh = 0.75f;

        [Range(0.5f, 3f)]
        public float upperRecoveryMul = 1.3f;
        #endregion
    }
}
