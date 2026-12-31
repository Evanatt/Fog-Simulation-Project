using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace FogSimulation
{
    public enum FogColliderType
    {
        Splat = 0,
        Solid = 1,
        Vortex = 2,
        Emitter = 3,
        Attractor = 4,
        Jet = 5,
        MovingWall = 6
    }

    [ExecuteAlways]
    [DisallowMultipleComponent]
    public class FogCollider : MonoBehaviour
    {
        #region Inspector
        [FormerlySerializedAs("solidObstacle")]
        public FogColliderType type = FogColliderType.Solid;

        public bool useColliderBounds = true;
        public float radiusMeters = 1.0f;

        [Range(0f, 3f)]
        public float strength = 1.0f;

        public bool gateByMotion = true;
        #endregion

        #region Vortex
        [Range(0f, 12f)]
        public float vortexStrength = 4f;

        [Range(0.5f, 20f)]
        public float vortexRadius = 4f;

        [Range(0.2f, 4f)]
        public float vortexFalloff = 1f;

        public bool vortexClockwise = false;

        [Range(0f, 1f)]
        public float vortexInwardPull = 0.2f;

        [Range(0f, 1f)]
        public float vortexEye = 0.6f;

        [Range(0, 6)]
        public int vortexArms = 2;

        [Range(0f, 1f)]
        public float vortexArmDepth = 0.7f;

        [Range(0f, 6f)]
        public float vortexHeight = 0f;
        #endregion

        #region Emitter
        [Range(0f, 3f)]
        public float emitterRate = 1f;

        [Range(0.3f, 15f)]
        public float emitterRadius = 2f;

        [Range(0.2f, 4f)]
        public float emitterFalloff = 1f;

        [Range(0f, 6f)]
        public float emitterSpread = 1.2f;

        [Range(0f, 6f)]
        public float emitterHeight = 1.5f;
        #endregion

        #region Attractor
        [Range(-10f, 10f)]
        public float attractorStrength = 3f;

        [Range(0.5f, 20f)]
        public float attractorRadius = 4f;

        [Range(0.2f, 4f)]
        public float attractorFalloff = 1f;

        [Range(0f, 1f)]
        public float attractorClearing = 0.6f;
        #endregion

        #region Jet
        [Range(0f, 15f)]
        public float jetSpeed = 6f;

        [Range(0.5f, 20f)]
        public float jetLength = 6f;

        [Range(0.2f, 6f)]
        public float jetWidth = 0.8f;

        [Range(0.2f, 4f)]
        public float jetFalloff = 1f;

        [Range(0f, 1f)]
        public float jetClearing = 0.4f;
        #endregion

        #region StaticRegistry
        public static readonly List<FogCollider> Active = new List<FogCollider>();
        #endregion

        #region Internal
        private Rigidbody _rb;
        private Collider _col;
        private Vector3 _prevPos;
        private bool _hasPrev;
        private Vector3 _velocity;
        private float _vortexPhase;
        private Collider _wallCol;
        private bool _wallSearched;
        private Vector3 _wallCenter;
        private Vector2 _wallAxis;
        private Vector3 _wallMotion;
        private bool _hasWallPose;
        private const float MaxWallSpeed = 6f;
        private const float WallMotionBlend = 20f;
        #endregion

        #region Lifecycle
        private void OnEnable()
        {
            if (!Active.Contains(this))
                Active.Add(this);
            _rb = GetComponentInParent<Rigidbody>();
            _col = GetComponent<Collider>();
            _wallCol = null;
            _wallSearched = false;
            _hasPrev = false;
            _hasWallPose = false;
            _wallMotion = Vector3.zero;
            _velocity = Vector3.zero;
        }

        private void LateUpdate()
        {
            Vector3 pos = transform.position;
            float dt = Time.deltaTime;
            Vector3 v = Vector3.zero;

            if (_rb != null && !_rb.isKinematic)
                v = _rb.linearVelocity;
            else if (_hasPrev && dt > 1e-5f)
                v = (pos - _prevPos) / dt;

            _prevPos = pos;
            _hasPrev = true;
            _velocity = v.sqrMagnitude < 0.01f ? Vector3.zero : v;

            if (type == FogColliderType.Vortex)
            {
                float turn = vortexStrength * Mathf.Pow(0.5f, vortexFalloff) / Mathf.Max(vortexRadius * 0.5f, 0.1f);
                _vortexPhase = Mathf.Repeat(_vortexPhase + turn * dt, Mathf.PI * 2f);
            }
            else if (type == FogColliderType.MovingWall)
            {
                TrackWallMotion(dt);
            }
        }

        private void OnDisable()
        {
            Active.Remove(this);
        }
        #endregion

        #region Queries
        public bool solidObstacle
        {
            get => type == FogColliderType.Solid;
            set => type = value ? FogColliderType.Solid : FogColliderType.Splat;
        }

        public bool IsForce => type >= FogColliderType.Vortex && type <= FogColliderType.Jet;

        public Vector3 WorldPos
        {
            get
            {
                if (useColliderBounds && _col != null && !IsForce)
                    return _col.bounds.center;
                return transform.position;
            }
        }

        public float GetRadiusMeters()
        {
            if (IsForce) return GetForceReach();
            if (useColliderBounds && _col != null)
            {
                Vector3 ext = _col.bounds.extents;
                return Mathf.Max(ext.x, ext.z, 0.2f);
            }
            return Mathf.Max(radiusMeters, 0.1f);
        }

        public float GetForceReach()
        {
            switch (type)
            {
                case FogColliderType.Vortex: return Mathf.Max(vortexRadius, 0.1f);
                case FogColliderType.Emitter: return Mathf.Max(emitterRadius, 0.1f);
                case FogColliderType.Attractor: return Mathf.Max(attractorRadius, 0.1f);
                default: return Mathf.Max(jetLength + jetWidth, 0.1f);
            }
        }

        public Vector2 JetDirection
        {
            get
            {
                Vector3 forward = transform.forward;
                Vector2 flat = new Vector2(forward.x, forward.z);
                return flat.sqrMagnitude > 1e-4f ? flat.normalized : Vector2.zero;
            }
        }

        public bool GetForce(out Vector4 shape, out Vector4 power)
        {
            switch (type)
            {
                case FogColliderType.Vortex:
                    shape = new Vector4(_vortexPhase, vortexHeight, vortexFalloff, 0.35f);
                    power = new Vector4(vortexClockwise ? -vortexStrength : vortexStrength, -vortexInwardPull * vortexStrength, vortexEye, vortexArms + Mathf.Min(vortexArmDepth, 0.99f));
                    return vortexStrength > 0.001f;
                case FogColliderType.Emitter:
                    shape = new Vector4(0f, emitterHeight, emitterFalloff, 0f);
                    power = new Vector4(0f, emitterSpread, 0f, emitterRate);
                    return emitterRate > 0.001f || emitterSpread > 0.001f;
                case FogColliderType.Attractor:
                    shape = new Vector4(0f, 0f, attractorFalloff, attractorStrength >= 0f ? 0.55f : 0.8f);
                    power = new Vector4(0f, -attractorStrength, attractorClearing, 0f);
                    return Mathf.Abs(attractorStrength) > 0.001f || attractorClearing > 0.001f;
                case FogColliderType.Jet:
                    Vector2 direction = JetDirection;
                    shape = new Vector4(direction.x, direction.y, jetFalloff, Mathf.Max(jetLength, 0.1f));
                    power = new Vector4(jetSpeed, 0f, jetClearing, 0f);
                    return jetSpeed > 0.001f && direction != Vector2.zero;
                default:
                    shape = Vector4.zero;
                    power = Vector4.zero;
                    return false;
            }
        }

        public bool OverlapsFogHeight(float fogFloorY, float fogTopY)
        {
            if (IsForce)
            {
                float reach = type == FogColliderType.Jet ? Mathf.Max(jetWidth, 0.5f) : Mathf.Max(GetForceReach() * 0.5f, 0.5f);
                float height = transform.position.y;
                return height + reach >= fogFloorY && height - reach <= fogTopY;
            }
            if (useColliderBounds && _col != null)
            {
                Bounds b = _col.bounds;
                return b.max.y >= fogFloorY && b.min.y <= fogTopY;
            }
            float y = transform.position.y;
            float r = Mathf.Max(radiusMeters, 0.5f);
            return (y + r) >= fogFloorY && (y - r) <= fogTopY;
        }

        public Vector3 WorldVel => _velocity;
        #endregion

        #region MovingWall
        public Vector3 WallMotion => _wallMotion;

        public bool HasWallShape => WallCollider != null;

        private Collider WallCollider
        {
            get
            {
                if (_wallCol == null && (!_wallSearched || !Application.isPlaying))
                {
                    _wallCol = FindSolidCollider(gameObject);
                    _wallSearched = true;
                }
                return _wallCol != null && _wallCol.enabled && _wallCol.gameObject.activeInHierarchy ? _wallCol : null;
            }
        }

        public static Collider FindSolidCollider(GameObject root)
        {
            Collider[] all = root.GetComponentsInChildren<Collider>();
            for (int i = 0; i < all.Length; i++)
                if (!all[i].isTrigger && !(all[i] is TerrainCollider)) return all[i];
            return null;
        }

        public bool GetWallBox(out Vector3 center, out Vector2 axis, out Vector3 half)
        {
            center = Vector3.zero;
            axis = Vector2.right;
            half = Vector3.zero;
            Collider source = WallCollider;
            if (source == null) return false;

            Vector3 localCenter;
            Vector3 localHalf;
            if (source is BoxCollider box)
            {
                localCenter = box.center;
                localHalf = box.size * 0.5f;
            }
            else if (source is MeshCollider mesh && mesh.sharedMesh != null)
            {
                Bounds local = mesh.sharedMesh.bounds;
                localCenter = local.center;
                localHalf = local.extents;
            }
            else
            {
                Bounds world = source.bounds;
                center = world.center;
                half = world.extents;
                return true;
            }

            Transform space = source.transform;
            center = space.TransformPoint(localCenter);
            Vector3 x = space.TransformVector(new Vector3(localHalf.x, 0f, 0f));
            Vector3 y = space.TransformVector(new Vector3(0f, localHalf.y, 0f));
            Vector3 z = space.TransformVector(new Vector3(0f, 0f, localHalf.z));

            Vector2 longest = Longer(Longer(Flat(x), Flat(y)), Flat(z));
            axis = longest.sqrMagnitude > 1e-6f ? longest.normalized : Vector2.right;
            Vector2 side = new Vector2(-axis.y, axis.x);
            half = new Vector3(
                Spread(x, y, z, axis),
                Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y),
                Spread(x, y, z, side));
            return true;
        }

        private void TrackWallMotion(float dt)
        {
            if (!GetWallBox(out Vector3 center, out Vector2 axis, out _))
            {
                _hasWallPose = false;
                _wallMotion = Vector3.zero;
                return;
            }

            Vector3 target = Vector3.zero;
            if (_hasWallPose && dt > 1e-5f && Application.isPlaying)
            {
                float turn = axis.y * _wallAxis.x - axis.x * _wallAxis.y;
                float along = Vector2.Dot(axis, _wallAxis);
                float angle = Mathf.Abs(along) > 0.7f ? Mathf.Asin(Mathf.Clamp(turn * Mathf.Sign(along), -1f, 1f)) : 0f;
                Vector2 move = new Vector2(center.x - _wallCenter.x, center.z - _wallCenter.z) / dt;
                move = Vector2.ClampMagnitude(move, MaxWallSpeed);
                target = new Vector3(move.x, move.y, Mathf.Clamp(-angle / dt, -MaxWallSpeed, MaxWallSpeed));
            }

            _wallCenter = center;
            _wallAxis = axis;
            _hasWallPose = true;
            _wallMotion = Vector3.Lerp(_wallMotion, target, 1f - Mathf.Exp(-dt * WallMotionBlend));
            if (!Application.isPlaying || (target == Vector3.zero && _wallMotion.sqrMagnitude < 0.01f)) _wallMotion = Vector3.zero;
        }

        private static Vector2 Flat(Vector3 v)
        {
            return new Vector2(v.x, v.z);
        }

        private static Vector2 Longer(Vector2 a, Vector2 b)
        {
            return b.sqrMagnitude > a.sqrMagnitude * 1.0001f ? b : a;
        }

        private static float Spread(Vector3 x, Vector3 y, Vector3 z, Vector2 direction)
        {
            return Mathf.Abs(Vector2.Dot(Flat(x), direction)) + Mathf.Abs(Vector2.Dot(Flat(y), direction)) + Mathf.Abs(Vector2.Dot(Flat(z), direction));
        }
        #endregion
    }
}
