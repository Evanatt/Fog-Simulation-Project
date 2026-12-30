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
            EditorGUI.BeginChangeCheck();

            FogZoneShape shape = (FogZoneShape)EditorGUILayout.EnumPopup("Shape", zone.shape);
            float radius = zone.radius;
            float width = zone.width;
            float depth = zone.depth;

            if (shape == FogZoneShape.Cylinder)
            {
                radius = Mathf.Max(EditorGUILayout.FloatField("Radius (m)", zone.radius), 0.5f);
            }
            else if (shape == FogZoneShape.Box || shape == FogZoneShape.Rectangle)
            {
                width = Mathf.Max(EditorGUILayout.FloatField("Width (m)", zone.width), 0.5f);
                depth = Mathf.Max(EditorGUILayout.FloatField("Depth (m)", zone.depth), 0.5f);
            }
            else
            {
                zone.EnsurePolygonValid();
                EditorGUILayout.LabelField($"Polygon Vertices ({zone.polygonPoints.Count}/{FogZone.MAX_POLYGON_POINTS})", EditorStyles.boldLabel);
                for (int i = 0; i < zone.polygonPoints.Count; i++)
                {
                    Vector2 pt = EditorGUILayout.Vector2Field($"Vertex {i}", zone.polygonPoints[i]);
                    if (pt != zone.polygonPoints[i])
                    {
                        Undo.RecordObject(zone, "Edit Polygon Vertex");
                        zone.polygonPoints[i] = pt;
                        EditorUtility.SetDirty(zone);
                    }
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Add Vertex") && zone.polygonPoints.Count < FogZone.MAX_POLYGON_POINTS)
                    {
                        Undo.RecordObject(zone, "Add Polygon Vertex");
                        Vector2 last = zone.polygonPoints[zone.polygonPoints.Count - 1];
                        Vector2 first = zone.polygonPoints[0];
                        zone.polygonPoints.Add((last + first) * 0.5f);
                        EditorUtility.SetDirty(zone);
                    }
                    if (GUILayout.Button("Remove Last") && zone.polygonPoints.Count > 3)
                    {
                        Undo.RecordObject(zone, "Remove Polygon Vertex");
                        zone.polygonPoints.RemoveAt(zone.polygonPoints.Count - 1);
                        EditorUtility.SetDirty(zone);
                    }
                }
            }

            EditorGUILayout.Space(4);
            float minHeight = EditorGUILayout.FloatField("Min Height", zone.minHeight);
            float maxHeight = Mathf.Max(EditorGUILayout.FloatField("Max Height", zone.maxHeight), minHeight + 0.1f);
            float baseDensity = EditorGUILayout.Slider("Base Density", zone.baseDensity, 0f, 2f);
            float edgeSoftness = EditorGUILayout.Slider("Edge Softness", zone.edgeSoftness, 0f, 1f);

            EditorGUILayout.Space(4);
            FogZoneWindMode windMode = (FogZoneWindMode)EditorGUILayout.EnumPopup("Wind Mode", zone.windMode);
            Vector2 customDir = zone.customWindDirection;
            float customSpeed = zone.customWindSpeed;
            if (windMode == FogZoneWindMode.Custom)
            {
                customDir = EditorGUILayout.Vector2Field("Wind Direction (XZ)", zone.customWindDirection);
                customSpeed = EditorGUILayout.Slider("Wind Speed", zone.customWindSpeed, 0f, 5f);
            }

            EditorGUILayout.Space(4);
            bool useBounds = EditorGUILayout.Toggle("Use Bounds as Collider", zone.useBoundsAsCollider);
            float falloff = zone.boundaryFalloffMeters;
            if (useBounds)
                falloff = EditorGUILayout.Slider("Boundary Falloff (m)", zone.boundaryFalloffMeters, 0.1f, 10f);

            Color gizmoCol = EditorGUILayout.ColorField("Gizmo Color", zone.gizmoColor);

            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(zone, "Edit Fog Zone");
                zone.shape = shape;
                zone.radius = radius;
                zone.width = width;
                zone.depth = depth;
                zone.minHeight = minHeight;
                zone.maxHeight = maxHeight;
                zone.baseDensity = baseDensity;
                zone.edgeSoftness = edgeSoftness;
                zone.windMode = windMode;
                zone.customWindDirection = customDir;
                zone.customWindSpeed = customSpeed;
                zone.useBoundsAsCollider = useBounds;
                zone.boundaryFalloffMeters = falloff;
                zone.gizmoColor = gizmoCol;
                zone.SyncBoundaryCollider();
                EditorUtility.SetDirty(zone);
            }
        }
        #endregion

        #region SceneHandles
        private void OnSceneGUI()
        {
            var zone = (FogZone)target;
            Transform t = zone.transform;
            Vector3 center = t.position;

            EditorGUI.BeginChangeCheck();
            Handles.color = zone.gizmoColor;

            float newRadius = zone.radius;
            float newWidth = zone.width;
            float newDepth = zone.depth;

            if (zone.shape == FogZoneShape.Cylinder)
            {
                Vector3 baseCenter = new Vector3(center.x, center.y + zone.minHeight, center.z);
                newRadius = Mathf.Max(Handles.RadiusHandle(Quaternion.identity, baseCenter, zone.radius), 0.5f);
            }
            else if (zone.shape == FogZoneShape.Box || zone.shape == FogZoneShape.Rectangle)
            {
                float hw = Mathf.Max(zone.width, 0.5f) * 0.5f;
                float hd = Mathf.Max(zone.depth, 0.5f) * 0.5f;
                Vector3 right = zone.TransformLocalXZToWorld(Vector2.right, zone.minHeight) - new Vector3(center.x, center.y + zone.minHeight, center.z);
                Vector3 fwd = zone.TransformLocalXZToWorld(Vector2.up, zone.minHeight) - new Vector3(center.x, center.y + zone.minHeight, center.z);
                right.Normalize();
                fwd.Normalize();

                Vector3 pxPos = zone.TransformLocalXZToWorld(new Vector2(hw, 0f), zone.minHeight);
                Vector3 pzPos = zone.TransformLocalXZToWorld(new Vector2(0f, hd), zone.minHeight);
                float hs = HandleUtility.GetHandleSize(pxPos) * 0.1f;

                Vector3 movedX = Handles.Slider(pxPos, right, hs, Handles.CubeHandleCap, 0.05f);
                Vector3 movedZ = Handles.Slider(pzPos, fwd, hs, Handles.CubeHandleCap, 0.05f);

                newWidth = Mathf.Max(Vector3.Dot(movedX - new Vector3(center.x, center.y + zone.minHeight, center.z), right) * 2f, 0.5f);
                newDepth = Mathf.Max(Vector3.Dot(movedZ - new Vector3(center.x, center.y + zone.minHeight, center.z), fwd) * 2f, 0.5f);
            }
            else
            {
                zone.EnsurePolygonValid();
                for (int i = 0; i < zone.polygonPoints.Count; i++)
                {
                    Vector3 wp = zone.TransformLocalXZToWorld(zone.polygonPoints[i], zone.minHeight);
                    EditorGUI.BeginChangeCheck();
                    Vector3 moved = Handles.PositionHandle(wp, Quaternion.identity);
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(zone, "Move Polygon Vertex");
                        zone.polygonPoints[i] = zone.TransformWorldToLocalXZ(moved);
                        zone.SyncBoundaryCollider();
                        EditorUtility.SetDirty(zone);
                    }
                }
            }

            Vector3 topHandlePos = new Vector3(center.x, center.y + zone.maxHeight, center.z);
            float handleSizeTop = HandleUtility.GetHandleSize(topHandlePos) * 0.12f;
            Vector3 movedTop = Handles.Slider(topHandlePos, Vector3.up, handleSizeTop, Handles.ConeHandleCap, 0.05f);

            Vector3 botHandlePos = new Vector3(center.x, center.y + zone.minHeight, center.z);
            float handleSizeBot = HandleUtility.GetHandleSize(botHandlePos) * 0.12f;
            Vector3 movedBot = Handles.Slider(botHandlePos, Vector3.down, handleSizeBot, Handles.ConeHandleCap, 0.05f);

            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(zone, "Edit Fog Zone");
                zone.radius = newRadius;
                zone.width = newWidth;
                zone.depth = newDepth;
                zone.minHeight = movedBot.y - center.y;
                zone.maxHeight = Mathf.Max(movedTop.y - center.y, zone.minHeight + 0.1f);
                zone.SyncBoundaryCollider();
                EditorUtility.SetDirty(zone);
            }
        }
        #endregion
    }
}
