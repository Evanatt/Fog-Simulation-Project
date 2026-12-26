using System.Collections.Generic;
using UnityEngine;

namespace FogSimulation
{
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public class FogCollider : MonoBehaviour
    {
        [Header("Shape & Bounds")]
        [Tooltip("If true and a Collider is attached, derives XZ radius and Y height bounds automatically from Collider.bounds")]
        public bool useColliderBounds = true;

        [Tooltip("Radius of influence in world meters (used when Use Collider Bounds is OFF or no Collider exists)")]
        public float radiusMeters = 1.0f;

        [Range(0f, 3f)]
        public float strength = 1.0f;

        [Header("Behavior")]
        [Tooltip("If true, this object blocks fog (solid obstacle). If false, it pushes/clears fog dynamically like the player.")]
        public bool solidObstacle = true;

        [Tooltip("Only used when Solid Obstacle is OFF: if true, only pushes fog while moving.")]
        public bool gateByMotion = true;

        public static readonly List<FogCollider> Active = new List<FogCollider>();

        private Rigidbody _rb;
        private Collider _col;
        private Vector3 _prevPos;
        private bool _hasPrev;

        private void OnEnable()
        {
            if (!Active.Contains(this))
                Active.Add(this);
            _rb = GetComponentInParent<Rigidbody>();
            _col = GetComponent<Collider>();
            _hasPrev = false;
        }

        private void OnDisable()
        {
            Active.Remove(this);
        }

        public Vector3 WorldPos
        {
            get
            {
                if (useColliderBounds && _col != null)
                    return _col.bounds.center;
                return transform.position;
            }
        }

        public float GetRadiusMeters()
        {
            if (useColliderBounds && _col != null)
            {
                Vector3 ext = _col.bounds.extents;
                return Mathf.Max(ext.x, ext.z, 0.2f);
            }
            return Mathf.Max(radiusMeters, 0.1f);
        }

        public bool OverlapsFogHeight(float fogFloorY, float fogTopY)
        {
            if (useColliderBounds && _col != null)
            {
                Bounds b = _col.bounds;
                return b.max.y >= fogFloorY && b.min.y <= fogTopY;
            }
            float y = transform.position.y;
            float r = Mathf.Max(radiusMeters, 0.5f);
            return (y + r) >= fogFloorY && (y - r) <= fogTopY;
        }

        public Vector3 WorldVel
        {
            get
            {
                if (_rb != null && !_rb.isKinematic)
                {
                    Vector3 vel = _rb.linearVelocity;
                    // Umbral: si la velocidad es muy baja, considerar quieto
                    if (vel.magnitude < 0.1f)
                        return Vector3.zero;
                    return vel;
                }

                Vector3 v = _hasPrev
                    ? (transform.position - _prevPos) / Mathf.Max(Time.deltaTime, 1e-4f)
                    : Vector3.zero;
                _prevPos = transform.position;
                _hasPrev = true;

                // Umbral: si la velocidad es muy baja, considerar quieto
                if (v.magnitude < 0.1f)
                    return Vector3.zero;

                return v;
            }
        }
    }
}
