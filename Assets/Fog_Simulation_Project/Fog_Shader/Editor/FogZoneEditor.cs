using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace FogSimulation.Editor
{
    [CustomEditor(typeof(FogZone))]
    public class FogZoneEditor : UnityEditor.Editor
    {
        #region InspectorGui
        public override void OnInspectorGUI()
        {
            var zone = (FogZone)target;
            FogSimulationFeature feature = FogSimulationFeature.Instance;
            if (feature != null && !feature.settings.useZones)
            {
                EditorGUILayout.HelpBox("Use Fog Zones is off, so this zone will not show in Play mode.", MessageType.Warning);
                if (GUILayout.Button("Turn On Fog Zones"))
                {
                    FogZoneActions.SetEnabled(feature, true);
                }
            }
            DrawZoneFields(zone, true);
        }

        public static void DrawZoneFields(FogZone zone, bool detailed)
        {
            EditorGUI.BeginChangeCheck();

            FogZoneShape shape = (FogZoneShape)EditorGUILayout.EnumPopup("Shape", zone.shape);
            float radius = zone.radius;
            float width = zone.width;
            float depth = zone.depth;

            if (zone.shape == FogZoneShape.Cylinder)
            {
                radius = Mathf.Max(EditorGUILayout.FloatField("Radius (m)", zone.radius), 0.5f);
            }
            else if (zone.shape != FogZoneShape.Polygon)
            {
                width = Mathf.Max(EditorGUILayout.FloatField("Width (m)", zone.width), 0.5f);
                depth = Mathf.Max(EditorGUILayout.FloatField("Depth (m)", zone.depth), 0.5f);
            }
            else
            {
                EditorGUILayout.LabelField("Vertices", $"{zone.polygonPoints.Count} / {FogZone.MAX_POLYGON_POINTS}");
                if (detailed)
                    EditorGUILayout.HelpBox("In the Scene view: drag a vertex to move it, click a + to insert one, Ctrl+click a vertex to delete it.", MessageType.None);
            }

            float minHeight = EditorGUILayout.FloatField("Min Height", zone.minHeight);
            float maxHeight = Mathf.Max(EditorGUILayout.FloatField("Max Height", zone.maxHeight), minHeight + 0.1f);
            float baseDensity = EditorGUILayout.Slider("Base Density", zone.baseDensity, 0f, 2f);
            float edgeSoftness = zone.edgeSoftness;
            if (!zone.useBoundsAsCollider)
                edgeSoftness = EditorGUILayout.Slider("Edge Softness", zone.edgeSoftness, 0f, 1f);

            bool useColor = EditorGUILayout.Toggle(new GUIContent("Own Color", "This zone uses its own color instead of the one in Fog Appearance. It blends with the fog next to it over the Blend Distance."), zone.useCustomColor);
            Color zoneColor = zone.customColor;
            if (zone.useCustomColor)
                zoneColor = EditorGUILayout.ColorField(new GUIContent("Color"), zone.customColor, true, false, true);

            FogZoneWindMode windMode = (FogZoneWindMode)EditorGUILayout.EnumPopup("Wind Mode", zone.windMode);
            Vector2 windDirection = zone.customWindDirection;
            float windSpeed = zone.customWindSpeed;
            if (zone.windMode == FogZoneWindMode.Custom)
            {
                windDirection = EditorGUILayout.Vector2Field("Wind Direction (XZ)", zone.customWindDirection);
                windSpeed = EditorGUILayout.Slider("Wind Speed", zone.customWindSpeed, 0f, 5f);
            }

            bool followRelief = EditorGUILayout.Toggle(new GUIContent("Follow Relief", "Uses the ground height as this zone's base while Follow Terrain is on in Paint Mask."), zone.followRelief);

            bool useBounds = EditorGUILayout.Toggle("Use Bounds as Collider", zone.useBoundsAsCollider);
            float falloff = zone.boundaryFalloffMeters;
            if (zone.useBoundsAsCollider)
                falloff = EditorGUILayout.Slider("Boundary Falloff (m)", zone.boundaryFalloffMeters, 0.1f, 10f);

            Color gizmoColor = zone.gizmoColor;
            if (detailed)
                gizmoColor = EditorGUILayout.ColorField("Gizmo Color", zone.gizmoColor);

            if (!EditorGUI.EndChangeCheck()) return;

            Undo.RecordObject(zone, "Edit Fog Zone");
            zone.radius = radius;
            zone.width = width;
            zone.depth = depth;
            zone.minHeight = minHeight;
            zone.maxHeight = maxHeight;
            zone.baseDensity = baseDensity;
            zone.edgeSoftness = edgeSoftness;
            zone.useCustomColor = useColor;
            zone.customColor = zoneColor;
            zone.windMode = windMode;
            zone.customWindDirection = windDirection;
            zone.customWindSpeed = windSpeed;
            zone.followRelief = followRelief;
            zone.useBoundsAsCollider = useBounds;
            zone.boundaryFalloffMeters = falloff;
            zone.gizmoColor = gizmoColor;
            zone.SetShape(shape);
            MarkEdited(zone);
        }

        private static void MarkEdited(FogZone zone)
        {
            EditorUtility.SetDirty(zone);
            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
        }
        #endregion

        #region SceneHandles
        private void OnSceneGUI()
        {
            if (FogPaintTool.Enabled) return;

            var zone = (FogZone)target;
            Handles.color = zone.useBoundsAsCollider ? new Color(1f, 0.72f, 0.22f, 1f) : new Color(0.45f, 0.85f, 1f, 1f);

            if (zone.shape == FogZoneShape.Cylinder) DrawCylinderHandles(zone);
            else if (zone.shape == FogZoneShape.Polygon) DrawPolygonHandles(zone);
            else DrawBoxHandles(zone);

            DrawHeightHandles(zone);
        }

        private static void DrawCylinderHandles(FogZone zone)
        {
            Vector3 center = zone.TransformLocalXZToWorld(Vector2.zero, zone.minHeight);
            EditorGUI.BeginChangeCheck();
            float radius = Handles.RadiusHandle(Quaternion.identity, center, zone.radius, true);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(zone, "Resize Fog Zone");
                zone.radius = Mathf.Max(radius, 0.5f);
                MarkEdited(zone);
            }
            Handles.Label(center + Vector3.right * zone.radius, $"  R {zone.radius:F1} m");
        }

        private static void DrawBoxHandles(FogZone zone)
        {
            DrawSideHandle(zone, Vector2.right, true);
            DrawSideHandle(zone, Vector2.left, true);
            DrawSideHandle(zone, Vector2.up, false);
            DrawSideHandle(zone, Vector2.down, false);
            Handles.Label(
                zone.TransformLocalXZToWorld(new Vector2(zone.width, zone.depth) * 0.5f, zone.minHeight),
                $"  {zone.width:F1} x {zone.depth:F1} m");
        }

        private static void DrawSideHandle(FogZone zone, Vector2 side, bool alongWidth)
        {
            float half = (alongWidth ? zone.width : zone.depth) * 0.5f;
            Vector3 center = zone.TransformLocalXZToWorld(Vector2.zero, zone.minHeight);
            Vector3 pos = zone.TransformLocalXZToWorld(side * half, zone.minHeight);
            Vector3 dir = (zone.TransformLocalXZToWorld(side, zone.minHeight) - center).normalized;

            EditorGUI.BeginChangeCheck();
            Vector3 moved = Handles.Slider(pos, dir, HandleUtility.GetHandleSize(pos) * 0.09f, Handles.DotHandleCap, 0f);
            if (!EditorGUI.EndChangeCheck()) return;

            Undo.RecordObject(zone, "Resize Fog Zone");
            float size = Mathf.Max(Vector3.Dot(moved - center, dir) * 2f, 0.5f);
            if (alongWidth) zone.width = size;
            else zone.depth = size;
            MarkEdited(zone);
        }

        private static void DrawPolygonHandles(FogZone zone)
        {
            zone.EnsurePolygonValid();
            List<Vector2> points = zone.polygonPoints;
            bool deleting = Event.current.control && points.Count > 3;
            Color baseColor = Handles.color;

            for (int i = 0; i < points.Count; i++)
            {
                Vector3 pos = zone.TransformLocalXZToWorld(points[i], zone.minHeight);
                float size = HandleUtility.GetHandleSize(pos) * 0.09f;

                if (deleting)
                {
                    Handles.color = new Color(1f, 0.3f, 0.25f, 1f);
                    if (Handles.Button(pos, Quaternion.identity, size, size * 1.4f, Handles.DotHandleCap))
                    {
                        Undo.RecordObject(zone, "Delete Zone Vertex");
                        points.RemoveAt(i);
                        MarkEdited(zone);
                        return;
                    }
                    Handles.color = baseColor;
                    continue;
                }

                EditorGUI.BeginChangeCheck();
                Vector3 moved = Handles.Slider2D(pos, Vector3.up, Vector3.right, Vector3.forward, size, Handles.DotHandleCap, 0f);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(zone, "Move Zone Vertex");
                    points[i] = zone.TransformWorldToLocalXZ(moved);
                    MarkEdited(zone);
                }
            }

            if (deleting || points.Count >= FogZone.MAX_POLYGON_POINTS) return;

            for (int i = 0; i < points.Count; i++)
            {
                Vector2 mid = (points[i] + points[(i + 1) % points.Count]) * 0.5f;
                Vector3 pos = zone.TransformLocalXZToWorld(mid, zone.minHeight);
                float size = HandleUtility.GetHandleSize(pos) * 0.07f;
                Handles.Label(pos, " +", EditorStyles.boldLabel);
                if (Handles.Button(pos, Quaternion.Euler(90f, 0f, 0f), size, size * 1.6f, Handles.CircleHandleCap))
                {
                    Undo.RecordObject(zone, "Insert Zone Vertex");
                    points.Insert(i + 1, mid);
                    MarkEdited(zone);
                    return;
                }
            }
        }

        private static void DrawHeightHandles(FogZone zone)
        {
            Vector3 origin = zone.transform.position;
            Vector3 top = origin + Vector3.up * zone.maxHeight;
            Vector3 bottom = origin + Vector3.up * zone.minHeight;

            EditorGUI.BeginChangeCheck();
            Vector3 movedTop = Handles.Slider(top, Vector3.up, HandleUtility.GetHandleSize(top) * 0.18f, Handles.ConeHandleCap, 0f);
            Vector3 movedBottom = Handles.Slider(bottom, Vector3.down, HandleUtility.GetHandleSize(bottom) * 0.18f, Handles.ConeHandleCap, 0f);
            if (!EditorGUI.EndChangeCheck()) return;

            Undo.RecordObject(zone, "Change Fog Zone Height");
            zone.minHeight = movedBottom.y - origin.y;
            zone.maxHeight = Mathf.Max(movedTop.y - origin.y, zone.minHeight + 0.1f);
            MarkEdited(zone);
        }
        #endregion
    }
}
