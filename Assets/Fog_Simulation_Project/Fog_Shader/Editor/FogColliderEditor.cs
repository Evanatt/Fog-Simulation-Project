using UnityEditor;
using UnityEngine;

namespace FogSimulation.Editor
{
    [CustomEditor(typeof(FogCollider))]
    [CanEditMultipleObjects]
    public class FogColliderEditor : UnityEditor.Editor
    {
        #region Content
        private static readonly GUIContent s_Type = new GUIContent("Type", "How this object acts on the fog.");
        private static readonly GUIContent s_Bounds = new GUIContent("Use Collider Bounds", "Takes the position and size from this object's Collider.");
        private static readonly GUIContent s_Radius = new GUIContent("Radius (m)");
        private static readonly GUIContent s_Strength = new GUIContent("Push Strength", "How strongly the object opens the fog as it moves.");
        private static readonly GUIContent s_Motion = new GUIContent("Only When Moving", "Pushes the fog only while the object is in motion.");
        private static readonly GUIContent s_Speed = new GUIContent("Speed (m/s)");
        private static readonly GUIContent s_Reach = new GUIContent("Radius (m)", "Distance where the effect fades out.");
        private static readonly GUIContent s_Falloff = new GUIContent("Falloff", "Low keeps the force even across the radius. High concentrates it in the center.");
        private static readonly GUIContent s_Clockwise = new GUIContent("Clockwise", "Turn direction seen from above.");
        private static readonly GUIContent s_Inward = new GUIContent("Inward Pull", "Share of the speed that also drags the fog to the center.");
        private static readonly GUIContent s_Eye = new GUIContent("Eye", "How much the center of the vortex opens.");
        private static readonly GUIContent s_Arms = new GUIContent("Arms", "Number of spiral arms. 0 turns them off.");
        private static readonly GUIContent s_ArmDepth = new GUIContent("Arm Depth", "How much the fog opens between the arms.");
        private static readonly GUIContent s_Height = new GUIContent("Rise Height (m)", "How far the fog rises above its normal level. 0 keeps it on the ground.");
        private static readonly GUIContent s_Rate = new GUIContent("Rate", "How fast new fog is created.");
        private static readonly GUIContent s_Spread = new GUIContent("Spread (m/s)", "Speed of the new fog as it leaves the center.");
        private static readonly GUIContent s_Pull = new GUIContent("Strength (m/s)", "Positive pulls the fog in. Negative pushes it away.");
        private static readonly GUIContent s_Clearing = new GUIContent("Clearing", "How much fog disappears inside the effect.");
        private static readonly GUIContent s_Length = new GUIContent("Length (m)");
        private static readonly GUIContent s_Width = new GUIContent("Width (m)");
        private static readonly Color s_GizmoColor = new Color(0.45f, 0.8f, 1f, 0.9f);
        private static readonly Color s_GizmoFaint = new Color(0.45f, 0.8f, 1f, 0.35f);
        #endregion

        #region InspectorGui
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            SerializedProperty type = serializedObject.FindProperty("type");
            EditorGUILayout.PropertyField(type, s_Type);

            if (type.hasMultipleDifferentValues)
            {
                EditorGUILayout.HelpBox("The selected objects have different types.", MessageType.Info);
                serializedObject.ApplyModifiedProperties();
                return;
            }

            FogColliderType current = (FogColliderType)type.intValue;
            EditorGUILayout.HelpBox(Describe(current), MessageType.None);

            switch (current)
            {
                case FogColliderType.Vortex:
                    Field("vortexStrength", s_Speed);
                    Field("vortexRadius", s_Reach);
                    Field("vortexFalloff", s_Falloff);
                    Field("vortexClockwise", s_Clockwise);
                    Field("vortexInwardPull", s_Inward);
                    Field("vortexEye", s_Eye);
                    Field("vortexArms", s_Arms);
                    if (serializedObject.FindProperty("vortexArms").intValue > 0)
                        Field("vortexArmDepth", s_ArmDepth);
                    Field("vortexHeight", s_Height);
                    break;
                case FogColliderType.Emitter:
                    Field("emitterRate", s_Rate);
                    Field("emitterRadius", s_Reach);
                    Field("emitterFalloff", s_Falloff);
                    Field("emitterSpread", s_Spread);
                    Field("emitterHeight", s_Height);
                    break;
                case FogColliderType.Attractor:
                    Field("attractorStrength", s_Pull);
                    Field("attractorRadius", s_Reach);
                    Field("attractorFalloff", s_Falloff);
                    Field("attractorClearing", s_Clearing);
                    break;
                case FogColliderType.Jet:
                    Field("jetSpeed", s_Speed);
                    Field("jetLength", s_Length);
                    Field("jetWidth", s_Width);
                    Field("jetFalloff", s_Falloff);
                    Field("jetClearing", s_Clearing);
                    if (HasVerticalJet())
                        EditorGUILayout.HelpBox("The blue axis points straight up or down, so the jet has no direction on the ground. Rotate the object.", MessageType.Warning);
                    break;
                case FogColliderType.MovingWall:
                    DrawMovingWall();
                    break;
                default:
                    Field("useColliderBounds", s_Bounds);
                    if (!serializedObject.FindProperty("useColliderBounds").boolValue)
                        Field("radiusMeters", s_Radius);
                    Field("strength", s_Strength);
                    Field("gateByMotion", s_Motion);
                    break;
            }

            serializedObject.ApplyModifiedProperties();
        }

        private void DrawMovingWall()
        {
            bool missing = false;
            foreach (Object item in targets)
                missing |= !((FogCollider)item).HasWallShape;
            if (missing)
                EditorGUILayout.HelpBox("Add a Collider that is not a trigger: its size is the size of the wall.", MessageType.Warning);

            Field("strength", s_Strength);

            FogSimulationFeature feature = FogSimulationFeature.Instance;
            if (feature != null && !feature.settings.enableWalls)
                EditorGUILayout.HelpBox("Collide with Walls is off, so this wall does nothing. Turn it on in Window > Fog Simulation > Walls & Collisions.", MessageType.Warning);
        }

        private void Field(string name, GUIContent label)
        {
            EditorGUILayout.PropertyField(serializedObject.FindProperty(name), label);
        }

        private bool HasVerticalJet()
        {
            foreach (Object item in targets)
                if (((FogCollider)item).JetDirection == Vector2.zero) return true;
            return false;
        }

        private static string Describe(FogColliderType type)
        {
            switch (type)
            {
                case FogColliderType.Splat: return "Pushes the fog and leaves a trail when it moves.";
                case FogColliderType.Solid: return "Blocks the fog while still and pushes it when it moves.";
                case FogColliderType.Vortex: return "Spins the fog around the object.";
                case FogColliderType.Emitter: return "Creates fog. It only shows inside an area that has fog.";
                case FogColliderType.Attractor: return "Pulls the fog in, or pushes it away with a negative strength.";
                case FogColliderType.MovingWall: return "A wall that can move, such as a door or a gate. It blocks the fog where it stands and pushes it as it moves. Put this on the part that moves.";
                default: return "Blows the fog along the blue axis of the object.";
            }
        }
        #endregion

        #region Gizmos
        [DrawGizmo(GizmoType.Selected | GizmoType.Active, typeof(FogCollider))]
        private static void DrawGizmo(FogCollider item, GizmoType gizmoType)
        {
            Vector3 center = item.WorldPos;
            Handles.color = s_GizmoColor;

            if (item.type == FogColliderType.MovingWall)
            {
                DrawWallBox(item);
                return;
            }

            if (item.type == FogColliderType.Jet)
            {
                DrawJet(item, center);
                return;
            }

            float radius = item.GetRadiusMeters();
            Handles.DrawWireDisc(center, Vector3.up, radius);

            if (item.type == FogColliderType.Vortex)
            {
                float side = item.vortexClockwise ? 1f : -1f;
                for (int i = 0; i < 4; i++)
                {
                    Vector3 spoke = Quaternion.Euler(0f, i * 90f, 0f) * Vector3.forward;
                    DrawArrow(center + spoke * radius * 0.6f, Vector3.Cross(Vector3.up, spoke) * side, radius * 0.35f);
                }
            }
            else if (item.type == FogColliderType.Emitter || item.type == FogColliderType.Attractor)
            {
                float side = item.type == FogColliderType.Emitter || item.attractorStrength < 0f ? 1f : -1f;
                for (int i = 0; i < 6; i++)
                {
                    Vector3 spoke = Quaternion.Euler(0f, i * 60f, 0f) * Vector3.forward;
                    DrawArrow(center + spoke * radius * (side > 0f ? 0.45f : 0.85f), spoke * side, radius * 0.35f);
                }
            }
        }

        private static void DrawWallBox(FogCollider item)
        {
            if (!item.GetWallBox(out Vector3 center, out Vector2 axis, out Vector3 half)) return;
            Matrix4x4 previous = Handles.matrix;
            Quaternion turn = Quaternion.LookRotation(new Vector3(-axis.y, 0f, axis.x), Vector3.up);
            Handles.matrix = Matrix4x4.TRS(center, turn, Vector3.one);
            Handles.color = new Color(1f, 0.62f, 0.18f, 1f);
            Handles.DrawWireCube(Vector3.zero, half * 2f);
            Handles.matrix = previous;
        }

        private static void DrawJet(FogCollider item, Vector3 center)
        {
            Vector2 flat = item.JetDirection;
            if (flat == Vector2.zero) return;
            Vector3 forward = new Vector3(flat.x, 0f, flat.y);
            Vector3 right = new Vector3(flat.y, 0f, -flat.x);
            float near = item.jetWidth * 0.6f;
            float far = item.jetWidth * 1.5f;
            Vector3 end = center + forward * item.jetLength;
            Handles.DrawLine(center - right * near, end - right * far);
            Handles.DrawLine(center + right * near, end + right * far);
            DrawArrow(center, forward, item.jetLength * 0.8f);
            Handles.color = s_GizmoFaint;
            Handles.DrawLine(end - right * far, end + right * far);
        }

        private static void DrawArrow(Vector3 from, Vector3 direction, float length)
        {
            Vector3 tip = from + direction * length;
            Vector3 side = Vector3.Cross(Vector3.up, direction) * length * 0.18f;
            Handles.DrawLine(from, tip);
            Handles.DrawLine(tip, tip - direction * length * 0.28f + side);
            Handles.DrawLine(tip, tip - direction * length * 0.28f - side);
        }
        #endregion
    }
}
