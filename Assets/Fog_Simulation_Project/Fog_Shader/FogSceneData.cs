using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace FogSimulation
{
    [Serializable]
    public class FogSceneData
    {
        #region Coverage
        public float fogFloorY;
        public Vector2 fogWorldMin = new Vector2(-50f, -50f);
        public Vector2 fogWorldMax = new Vector2(50f, 50f);
        #endregion

        #region Zones
        public bool useZones;
        public float viewDistance = 500f;
        public float zoneBlendDistance = 2f;
        #endregion

        #region Paint
        public bool enablePaintMask;
        [SerializeField, HideInInspector, FormerlySerializedAs("paintMaskAsset")]
        private Texture2D singlePaintMask;
        [SerializeField] private List<FogPaintLayer> paintLayers = new List<FogPaintLayer>();
        public int activePaintLayer;
        public float paintColorSoftness = 0.5f;
        public float bakedLightStrength = 1f;
        public FogPaintBlend paintBlend = FogPaintBlend.Merge;
        public string paintTargetTag = "ground";
        public int paintResolution = 512;
        public Vector2 paintWorldMin = new Vector2(-50f, -50f);
        public Vector2 paintWorldMax = new Vector2(50f, 50f);
        public bool smoothPaintEdges;
        public float paintSmoothRadius = 1.5f;
        public bool useTerrainFog = true;
        public Texture2D reliefMapAsset;
        public Vector2 reliefWorldMin;
        public Vector2 reliefWorldMax;
        public float reliefMinY;
        public float reliefMaxY;
        #endregion

        #region Walls
        public bool enableWalls;
        public FogWallFilter wallFilter = FogWallFilter.Layers;
        public LayerMask wallMask = ~0;
        public string[] wallTags = new string[0];
        public float wallMinHeight = 0.5f;
        public float wallDetail = 0.25f;
        public float wallBounce = 0.35f;
        public float wallPileUp = 1f;
        public float wallImpactSpeed = 7f;
        public bool enableWallClimb = true;
        public float wallClimbHeight = 2.5f;
        public float wallClimbWidth = 1f;
        public float wallClimbSpeed = 1f;
        public Texture2D wallMapAsset;
        public Vector2 wallWorldMin;
        public Vector2 wallWorldMax;
        public float wallCoverage;
        #endregion

        #region Transfer
        public void CaptureFrom(FogSimulationSettings source)
        {
            fogFloorY = source.fogFloorY;
            fogWorldMin = source.fogWorldMin;
            fogWorldMax = source.fogWorldMax;
            useZones = source.useZones;
            viewDistance = source.viewDistance;
            zoneBlendDistance = source.zoneBlendDistance;
            enablePaintMask = source.enablePaintMask;
            singlePaintMask = null;
            paintLayers = FogPaintLayer.CloneAll(source.PaintLayers);
            activePaintLayer = source.activePaintLayer;
            paintColorSoftness = source.paintColorSoftness;
            bakedLightStrength = source.bakedLightStrength;
            paintBlend = source.paintBlend;
            paintTargetTag = source.paintTargetTag;
            paintResolution = source.paintResolution;
            paintWorldMin = source.paintWorldMin;
            paintWorldMax = source.paintWorldMax;
            smoothPaintEdges = source.smoothPaintEdges;
            paintSmoothRadius = source.paintSmoothRadius;
            useTerrainFog = source.useTerrainFog;
            reliefMapAsset = source.reliefMapAsset;
            reliefWorldMin = source.reliefWorldMin;
            reliefWorldMax = source.reliefWorldMax;
            reliefMinY = source.reliefMinY;
            reliefMaxY = source.reliefMaxY;
            enableWalls = source.enableWalls;
            wallFilter = source.wallFilter;
            wallMask = source.wallMask;
            wallTags = CopyTags(source.wallTags);
            wallMinHeight = source.wallMinHeight;
            wallDetail = source.wallDetail;
            wallBounce = source.wallBounce;
            wallPileUp = source.wallPileUp;
            wallImpactSpeed = source.wallImpactSpeed;
            enableWallClimb = source.enableWallClimb;
            wallClimbHeight = source.wallClimbHeight;
            wallClimbWidth = source.wallClimbWidth;
            wallClimbSpeed = source.wallClimbSpeed;
            wallMapAsset = source.wallMapAsset;
            wallWorldMin = source.wallWorldMin;
            wallWorldMax = source.wallWorldMax;
            wallCoverage = source.wallCoverage;
        }

        public void ApplyTo(FogSimulationSettings target)
        {
            target.fogFloorY = fogFloorY;
            target.fogWorldMin = fogWorldMin;
            target.fogWorldMax = fogWorldMax;
            target.useZones = useZones;
            target.viewDistance = viewDistance;
            target.zoneBlendDistance = zoneBlendDistance;
            target.enablePaintMask = enablePaintMask;
            paintLayers = FogPaintLayer.Upgrade(paintLayers, ref singlePaintMask);
            target.PaintLayers = FogPaintLayer.CloneAll(paintLayers);
            target.activePaintLayer = activePaintLayer;
            target.paintColorSoftness = paintColorSoftness;
            target.bakedLightStrength = bakedLightStrength;
            target.paintBlend = paintBlend;
            target.paintTargetTag = paintTargetTag;
            target.paintResolution = paintResolution;
            target.paintWorldMin = paintWorldMin;
            target.paintWorldMax = paintWorldMax;
            target.smoothPaintEdges = smoothPaintEdges;
            target.paintSmoothRadius = paintSmoothRadius;
            target.useTerrainFog = useTerrainFog;
            target.reliefMapAsset = reliefMapAsset;
            target.reliefWorldMin = reliefWorldMin;
            target.reliefWorldMax = reliefWorldMax;
            target.reliefMinY = reliefMinY;
            target.reliefMaxY = reliefMaxY;
            target.enableWalls = enableWalls;
            target.wallFilter = wallFilter;
            target.wallMask = wallMask;
            target.wallTags = CopyTags(wallTags);
            target.wallMinHeight = wallMinHeight;
            target.wallDetail = wallDetail;
            target.wallBounce = wallBounce;
            target.wallPileUp = wallPileUp;
            target.wallImpactSpeed = wallImpactSpeed;
            target.enableWallClimb = enableWallClimb;
            target.wallClimbHeight = wallClimbHeight;
            target.wallClimbWidth = wallClimbWidth;
            target.wallClimbSpeed = wallClimbSpeed;
            target.wallMapAsset = wallMapAsset;
            target.wallWorldMin = wallWorldMin;
            target.wallWorldMax = wallWorldMax;
            target.wallCoverage = wallCoverage;
        }

        private static string[] CopyTags(string[] tags) => tags != null ? (string[])tags.Clone() : new string[0];
        #endregion
    }
}
