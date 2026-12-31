using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace FogSimulation.Editor
{
    public static class FogZoneActions
    {
        #region Toggle
        public static int PausedCount
        {
            get
            {
                int count = 0;
                foreach (FogZone zone in FindAll())
                    if (zone.PausedWithZones && !zone.gameObject.activeSelf) count++;
                return count;
            }
        }

        public static void SetEnabled(FogSimulationFeature feature, bool enabled)
        {
            if (feature == null) return;
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName(enabled ? "Turn On Fog Zones" : "Turn Off Fog Zones");
            int group = Undo.GetCurrentGroup();

            Undo.RecordObject(feature, "Fog Zones");
            feature.settings.useZones = enabled;
            EditorUtility.SetDirty(feature);

            foreach (FogZone zone in FindAll())
            {
                GameObject go = zone.gameObject;
                bool change = enabled ? zone.PausedWithZones : go.activeSelf;
                if (!change) continue;
                Undo.RecordObject(zone, "Fog Zones");
                Undo.RecordObject(go, "Fog Zones");
                zone.PausedWithZones = !enabled;
                go.SetActive(enabled);
                EditorUtility.SetDirty(zone);
                EditorUtility.SetDirty(go);
                PrefabUtility.RecordPrefabInstancePropertyModifications(zone);
                PrefabUtility.RecordPrefabInstancePropertyModifications(go);
            }

            Undo.CollapseUndoOperations(group);
            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
        }

        public static List<FogZone> FindAll()
        {
            var result = new List<FogZone>();
            foreach (FogZone zone in Resources.FindObjectsOfTypeAll<FogZone>())
            {
                if (EditorUtility.IsPersistent(zone) || !zone.gameObject.scene.IsValid()) continue;
                if ((zone.hideFlags & HideFlags.HideAndDontSave) != 0) continue;
                result.Add(zone);
            }
            return result;
        }
        #endregion

        #region Wind
        public static int CountMixedWind(FogSimulationSettings s)
        {
            int count = 0;
            for (int i = 0; i < FogZone.Active.Count; i++)
                if (HasMixedWind(s, FogZone.Active[i])) count++;
            return count;
        }

        public static void UseGlobalWind(FogSimulationSettings s)
        {
            var mixed = new List<FogZone>();
            for (int i = 0; i < FogZone.Active.Count; i++)
                if (HasMixedWind(s, FogZone.Active[i])) mixed.Add(FogZone.Active[i]);

            foreach (FogZone zone in mixed)
            {
                Undo.RecordObject(zone, "Use Global Wind");
                zone.windMode = FogZoneWindMode.Global;
                EditorUtility.SetDirty(zone);
                PrefabUtility.RecordPrefabInstancePropertyModifications(zone);
            }
            SceneView.RepaintAll();
        }

        private static bool HasMixedWind(FogSimulationSettings s, FogZone zone)
        {
            if (zone == null || zone.windMode == FogZoneWindMode.Global) return false;
            Bounds bounds = zone.GetWorldBounds();
            float reach = Mathf.Max(s.zoneBlendDistance, 0.5f);
            if (s.PaintJoinsZones && FogSimulationPass.TryGetPaintedArea(s, out Vector4 paint)
                && bounds.min.x - reach < paint.z && bounds.max.x + reach > paint.x
                && bounds.min.z - reach < paint.w && bounds.max.z + reach > paint.y) return true;

            for (int i = 0; i < FogZone.Active.Count; i++)
            {
                FogZone other = FogZone.Active[i];
                if (other == null || other == zone) continue;
                Bounds b = other.GetWorldBounds();
                if (bounds.min.x - reach < b.max.x && bounds.max.x + reach > b.min.x
                    && bounds.min.z - reach < b.max.z && bounds.max.z + reach > b.min.z) return true;
            }
            return false;
        }
        #endregion

        #region Lookup
        public static bool AnyContains(Vector3 point)
        {
            var p = new Vector2(point.x, point.z);
            for (int i = 0; i < FogZone.Active.Count; i++)
                if (FogZone.Active[i] != null && FogZone.Active[i].ContainsXZ(p)) return true;
            return false;
        }

        public static bool PaintCoversZones(FogSimulationSettings s)
        {
            for (int i = 0; i < FogZone.Active.Count; i++)
            {
                if (FogZone.Active[i] == null) continue;
                Bounds b = FogZone.Active[i].GetWorldBounds();
                if (b.min.x < s.paintWorldMin.x || b.min.z < s.paintWorldMin.y || b.max.x > s.paintWorldMax.x || b.max.z > s.paintWorldMax.y) return false;
            }
            return true;
        }
        #endregion
    }
}
