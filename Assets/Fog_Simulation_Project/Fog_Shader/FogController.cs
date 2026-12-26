// =============================================================================
// FogController.cs
// Scene-level MonoBehaviour for the Fog Simulation system
//
// Drag onto any empty GameObject in the scene.
// Only handles Player detection and landing collision splats — all visual and
// simulation parameters are controlled directly from Window > Fog Simulation.
// =============================================================================
using UnityEngine;

namespace FogSimulation
{
    [ExecuteAlways]
    [AddComponentMenu("Fog Simulation/Fog Controller")]
    [DisallowMultipleComponent]
    public class FogController : MonoBehaviour
    {
        [Header("Player")]
        [Tooltip("Leave empty – auto-finds object tagged 'Player'")]
        public Transform playerOverride;

        [Header("Collision Splat")]
        [Tooltip("Minimum vertical impact speed to trigger a landing splat")]
        public float minImpactSpeed = 1.5f;

        // Read by FogSimulationFeature (no parameter overrides)
        public static Transform PlayerTransform { get; private set; }

        // Pending collision splat queue (single slot, strongest impulse wins per frame)
        private static bool    s_HasPendingSplat;
        private static Vector3 s_PendingSplatPos;
        private static float   s_PendingSplatStrength;

        private void OnEnable()
        {
            ResolvePlayer();
        }

        private void Update()
        {
            ResolvePlayer();
        }

        private void ResolvePlayer()
        {
            if (playerOverride != null)
            {
                PlayerTransform = playerOverride;
            }
            else
            {
                GameObject go = GameObject.FindGameObjectWithTag("Player");
                if (go != null)
                    PlayerTransform = go.transform;
            }

            if (Application.isPlaying && PlayerTransform != null)
            {
                var listener = PlayerTransform.GetComponent<FogPlayerCollider>();
                if (listener == null)
                    listener = PlayerTransform.gameObject.AddComponent<FogPlayerCollider>();
                listener.MinImpactSpeed = minImpactSpeed;
            }
        }

        // ----------------------------------------------------------------
        // Public API for game code
        // ----------------------------------------------------------------

        /// <summary>Triggers a radial fluid splat at a world position (e.g. jump landing).</summary>
        public static void TriggerSplat(Vector3 worldPos, float strength = 1f)
        {
            if (!s_HasPendingSplat || strength > s_PendingSplatStrength)
            {
                s_HasPendingSplat      = true;
                s_PendingSplatPos      = worldPos;
                s_PendingSplatStrength = Mathf.Clamp(strength, 0.1f, 3f);
            }
        }

        public static bool ConsumePendingSplat(out Vector3 worldPos, out float strength)
        {
            if (s_HasPendingSplat)
            {
                worldPos          = s_PendingSplatPos;
                strength          = s_PendingSplatStrength;
                s_HasPendingSplat = false;
                return true;
            }
            worldPos = Vector3.zero;
            strength = 0f;
            return false;
        }

        /// <summary>Enable or disable fog globally.</summary>
        public static void SetEnabled(bool value)
        {
            var feature = FogSimulationFeature.Instance;
            if (feature == null) return;
            feature.settings.enabled = value;
        }
    }

    /// <summary>
    /// Automatically attached to the Player GameObject in Play mode to detect
    /// capsule collisions with the terrain or other colliders and trigger fog splats.
    /// </summary>
    [DisallowMultipleComponent]
    public class FogPlayerCollider : MonoBehaviour
    {
        [HideInInspector] public float MinImpactSpeed = 1.5f;
        private float _lastSplatTime = -10f;

        private void OnCollisionEnter(Collision collision)
        {
            float impact = collision.relativeVelocity.magnitude;
            if (impact >= MinImpactSpeed && Time.time - _lastSplatTime > 0.12f)
            {
                _lastSplatTime = Time.time;
                Vector3 hitPos = collision.contactCount > 0
                    ? collision.GetContact(0).point
                    : transform.position;
                float normalized = Mathf.Clamp(impact / 6f, 0.4f, 2.0f);
                FogController.TriggerSplat(hitPos, normalized);
            }
        }
    }
}
