using UnityEngine;

namespace FogSimulation
{
    [ExecuteAlways]
    [AddComponentMenu("Fog Simulation/Fog Controller")]
    [DisallowMultipleComponent]
    public class FogController : MonoBehaviour
    {
        #region Inspector
        [Header("Player")]
        public Transform playerOverride;

        [Header("Collision Splat")]
        public float minImpactSpeed = 1.5f;

        [Header("Scene")]
        [Tooltip("Zones, walls and paint settings of this scene. They load with the scene.")]
        public FogSceneProfile sceneProfile;
        #endregion

        #region StaticState
        public static Transform PlayerTransform { get; private set; }
        public static FogSceneProfile LoadedProfile { get; private set; }

        private static bool s_HasPendingSplat;
        private static Vector3 s_PendingSplatPos;
        private static float s_PendingSplatStrength;
        private bool _profileLoaded;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            PlayerTransform = null;
            LoadedProfile = null;
            s_HasPendingSplat = false;
        }
        #endregion

        #region Lifecycle
        private void OnEnable()
        {
            _profileLoaded = false;
            ResolvePlayer();
            LoadSceneProfile();
        }

        private void Update()
        {
            ResolvePlayer();
            if (!_profileLoaded) LoadSceneProfile();
        }

        private void LoadSceneProfile()
        {
            if (!Application.isPlaying) return;
            FogSimulationFeature feature = FogSimulationFeature.Instance;
            if (feature == null) return;
            _profileLoaded = true;
            if (sceneProfile != null) UseProfile(sceneProfile);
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
        #endregion

        #region PublicApi
        public static void TriggerSplat(Vector3 worldPos, float strength = 1f)
        {
            if (!s_HasPendingSplat || strength > s_PendingSplatStrength)
            {
                s_HasPendingSplat = true;
                s_PendingSplatPos = worldPos;
                s_PendingSplatStrength = Mathf.Clamp(strength, 0.1f, 3f);
            }
        }

        public static bool ConsumePendingSplat(out Vector3 worldPos, out float strength)
        {
            if (s_HasPendingSplat)
            {
                worldPos = s_PendingSplatPos;
                strength = s_PendingSplatStrength;
                s_HasPendingSplat = false;
                return true;
            }
            worldPos = Vector3.zero;
            strength = 0f;
            return false;
        }

        public static void UseProfile(FogSceneProfile profile)
        {
            FogSimulationFeature feature = FogSimulationFeature.Instance;
            if (feature == null || profile == null) return;
            profile.ApplyTo(feature.settings);
            LoadedProfile = profile;
        }

        public static void SetEnabled(bool value)
        {
            var feature = FogSimulationFeature.Instance;
            if (feature == null) return;
            feature.settings.enabled = value;
        }
        #endregion
    }

    [DisallowMultipleComponent]
    public class FogPlayerCollider : MonoBehaviour
    {
        [HideInInspector] public float MinImpactSpeed = 1.5f;
        private float _lastSplatTime = -10f;

        private void OnCollisionEnter(Collision collision)
        {
            float impact = collision.relativeVelocity.magnitude;
            Vector3 hitPos = transform.position;
            bool sideways = false;
            if (collision.contactCount > 0)
            {
                ContactPoint contact = collision.GetContact(0);
                hitPos = contact.point;
                sideways = Mathf.Abs(contact.normal.y) < 0.5f;
                if (sideways) impact = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, contact.normal));
            }

            if (impact >= MinImpactSpeed && Time.time - _lastSplatTime > 0.12f)
            {
                _lastSplatTime = Time.time;
                FogSimulationFeature feature = FogSimulationFeature.Instance;
                float fullSpeed = sideways && feature != null ? Mathf.Max(feature.settings.wallImpactSpeed, 0.1f) : 6f;
                FogController.TriggerSplat(hitPos, Mathf.Clamp(impact / fullSpeed, sideways ? 0.1f : 0.4f, 2.0f));
            }
        }
    }
}
