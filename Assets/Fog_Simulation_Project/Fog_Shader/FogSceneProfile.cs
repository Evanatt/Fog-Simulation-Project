using System;
using System.Collections.Generic;
using UnityEngine;

namespace FogSimulation
{
    [CreateAssetMenu(fileName = "NewFogSceneProfile", menuName = "Fog Simulation/Scene Profile", order = 101)]
    public class FogSceneProfile : ScriptableObject
    {
        [Serializable]
        public class SavedZone
        {
            public string name;
            public bool active;
            public Vector3 position;
            public Quaternion rotation = Quaternion.identity;
            [HideInInspector] public string values;
        }

        [TextArea(1, 3)]
        public string description;

        public FogSceneData data = new FogSceneData();
        public List<SavedZone> zones = new List<SavedZone>();

        public void ApplyTo(FogSimulationSettings target)
        {
            if (target == null || data == null) return;
            data.ApplyTo(target);
            FogSimulationPass.MarkPaintMaskDirty();
            FogSimulationPass.MarkWallMapDirty();
        }

        public void CaptureFrom(FogSimulationSettings source)
        {
            if (source == null) return;
            if (data == null) data = new FogSceneData();
            data.CaptureFrom(source);
        }
    }
}
