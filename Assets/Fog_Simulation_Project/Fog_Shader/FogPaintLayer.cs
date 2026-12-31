using System;
using System.Collections.Generic;
using UnityEngine;

namespace FogSimulation
{
    [Serializable]
    public class FogPaintLayer
    {
        public const int MaxLayers = 16;

        public string name = "Layer 1";
        public bool enabled = true;

        [Range(0f, 1f)]
        public float strength = 1f;

        public Texture2D mask;
        public Texture2D color;

        public bool useZoneColors;
        public float zoneColorReach = 3f;
        public Texture2D zoneColor;
        [HideInInspector] public int[] zoneKeys = new int[0];
        [HideInInspector] public int zoneHash;

        [HideInInspector] public bool fromLights;
        [HideInInspector] public Vector4[] bakedLights = new Vector4[0];

        public bool Visible => enabled && strength > 0.001f;
        public bool AddsFog => Visible && mask != null;
        public bool AddsColor => Visible && color != null;
        public bool AddsZoneColor => Visible && useZoneColors && zoneColor != null;
        public bool ReplacesLights => Visible && fromLights && color != null && bakedLights != null && bakedLights.Length > 0;

        public bool HasBaked(Vector3 position, float range)
        {
            if (bakedLights == null) return false;
            for (int i = 0; i < bakedLights.Length; i++)
            {
                Vector4 light = bakedLights[i];
                float x = light.x - position.x;
                float y = light.y - position.y;
                float z = light.z - position.z;
                if (x * x + y * y + z * z < 0.0025f && Mathf.Abs(light.w - range) < 0.05f) return true;
            }
            return false;
        }

        public FogPaintLayer Clone() => (FogPaintLayer)MemberwiseClone();

        public static List<FogPaintLayer> CloneAll(List<FogPaintLayer> source)
        {
            var copy = new List<FogPaintLayer>();
            if (source == null) return copy;
            for (int i = 0; i < source.Count; i++)
                if (source[i] != null) copy.Add(source[i].Clone());
            return copy;
        }

        public static List<FogPaintLayer> Upgrade(List<FogPaintLayer> layers, ref Texture2D oldMask)
        {
            if (layers == null) layers = new List<FogPaintLayer>();
            if (ReferenceEquals(oldMask, null)) return layers;
            if (oldMask != null && layers.Count == 0) layers.Add(new FogPaintLayer { mask = oldMask });
            oldMask = null;
            return layers;
        }
    }
}
