using System.Collections.Generic;
using UnityEngine;

namespace FogSimulation
{
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public class FogCollider : MonoBehaviour
    {
        #region Inspector
        [Header("Shape & Bounds")]
        public bool useColliderBounds = true;
        public float radiusMeters = 1.0f;

        [Range(0f, 3f)]
        public float strength = 1.0f;

        [Header("Behavior")]
        public bool solidObstacle = true;
        public bool gateByMotion = true;
        #endregion

        #region StaticRegistry
        public static readonly List<FogCollider> Active = new List<FogCollider>();
        #endregion

        #region Internal
        private Rigidbody _rb;
        private Collider _col;
        private Vector3 _prevPos;
        private bool _hasPrev;
        #endregion

        #region Lifecycle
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
        #endregion

        #region Queries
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
                    if (vel.magnitude < 0.1f)
                        return Vector3.zero;
                    return vel;
                }

                Vector3 v = _hasPrev
                    ? (transform.position - _prevPos) / Mathf.Max(Time.deltaTime, 1e-4f)
                    : Vector3.zero;
                _prevPos = transform.position;
                _hasPrev = true;

                if (v.magnitude < 0.1f)
                    return Vector3.zero;

                return v;
            }
        }
        #endregion
    }
}
