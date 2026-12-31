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

        public bool Visible => enabled && strength > 0.001f;
        public bool AddsFog => Visible && mask != null;
        public bool AddsColor => Visible && color != null;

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
