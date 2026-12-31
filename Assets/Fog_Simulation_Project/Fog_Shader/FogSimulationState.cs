#pragma warning disable CS0672
#pragma warning disable CS0618
using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FogSimulation
{
    public partial class FogSimulationPass : ScriptableRenderPass
    {
        #region ConstantsAndStructs
        private const int MAX_SPLATS = 24;
        private const int MAX_OBSTACLES = 24;
        private const int MAX_FORCES = 16;
        private const int MAX_MOVING_WALLS = 16;
        private const float LIFT_FADE_SECONDS = 10f;
        private const int FAR_BAKE_INTERVAL = 3;
        private const int MAX_ZONES = 32;
        private const int MAX_ZONE_SEGMENTS = 256;
        private const float NoFixedZone = 1e9f;

        private struct ColliderCandidate
        {
            public float distSq;
            public FogCollider col;
            public float u, v, rUV;
        }

        private struct ZoneCandidate
        {
            public float distSq;
            public FogZone zone;
            public Bounds bounds;
        }
        #endregion

        #region StateFields
        private readonly Vector4[] _splatPos = new Vector4[MAX_SPLATS];
        private readonly Vector4[] _splatVel = new Vector4[MAX_SPLATS];
        private readonly Vector4[] _obstaclePos = new Vector4[MAX_OBSTACLES];
        private readonly Vector4[] _forcePos = new Vector4[MAX_FORCES];
        private readonly Vector4[] _forceShape = new Vector4[MAX_FORCES];
        private readonly Vector4[] _forcePower = new Vector4[MAX_FORCES];
        private readonly Vector4[] _movingWallPos = new Vector4[MAX_MOVING_WALLS];
        private readonly Vector4[] _movingWallSize = new Vector4[MAX_MOVING_WALLS];
        private readonly Vector4[] _movingWallMotion = new Vector4[MAX_MOVING_WALLS];
        private readonly Vector4[] _zoneShape = new Vector4[MAX_ZONES];
        private readonly Vector4[] _zoneExtent = new Vector4[MAX_ZONES];
        private readonly Vector4[] _zoneHeights = new Vector4[MAX_ZONES];
        private readonly Vector4[] _zoneWind = new Vector4[MAX_ZONES];
        private readonly Vector4[] _zoneScroll = new Vector4[MAX_ZONES];
        private readonly Vector4[] _zoneBoundsMin = new Vector4[MAX_ZONES];
        private readonly Vector4[] _zoneBoundsMax = new Vector4[MAX_ZONES];
        private readonly Vector4[] _zoneSegments = new Vector4[MAX_ZONE_SEGMENTS];

        private readonly Plane[] _frustumPlanes = new Plane[6];

        private readonly List<ColliderCandidate> _obstacleCandidates = new List<ColliderCandidate>(32);
        private readonly List<ColliderCandidate> _splatCandidates = new List<ColliderCandidate>(32);
        private readonly List<ColliderCandidate> _forceCandidates = new List<ColliderCandidate>(32);
        private readonly List<ColliderCandidate> _movingWallCandidates = new List<ColliderCandidate>(16);
        private readonly List<ZoneCandidate> _zoneCandidates = new List<ZoneCandidate>(32);

        private static readonly Comparison<ColliderCandidate> s_CompareByDist = (a, b) => a.distSq.CompareTo(b.distSq);
        private static readonly Comparison<ZoneCandidate> s_CompareZonesByDist = (a, b) => a.distSq.CompareTo(b.distSq);

        private float _lastSimRealtime = -1f;
        private Vector2 _simCenterXZ;
        private Vector2 _prevSimCenterXZ;
        private bool _hasSimCenter;
        private Vector2 _activeWorldMin;
        private Vector2 _activeWorldMax;
        private Vector2 _simDeltaUV;

        private Vector3 _prevPlayerPos;
        private bool _hasPrevPlayer;
        private float _prevVertVel;
        private float _playerSpeed;
        private Vector2 _playerVelUV;
        private Vector2 _lastAirMoveVelUV;
        private float _landingImpulse;
        private float _impactStrength = 1f;
        private float _jumpWaveProgress = 1f;
        private Vector2 _jumpOriginUV = Vector2.one * 0.5f;
        private float _airTime;
        private bool _wasAirborne;
        private Collider _cachedPlayerCollider;
        private Transform _cachedPlayerTransform;
        private Vector2 _lastGroundedPlayerUV = Vector2.one * 0.5f;
        private float _lastPlayerHeightFactor;

        private int _activeZoneCount;
        private int _areaCount;
        private bool _paintIsArea;
        private static int s_PaintAreaHash;
        private static Vector4 s_PaintAreaUV;
        private float _zonesMaxY;
        private float _zonesMinY;
        private float _fixedZonesMinY = NoFixedZone;
        private float _fixedZonesMaxY = -NoFixedZone;
        private Vector2 _windScroll;
        private float _lastWindTime = -1f;
        private float _turbulenceScroll;
        private float _eddyTime;
        private float _wallClimbTime;
        private float _wallClimbDelta;
        private float _wallClimbStep;
        private float _liftHeight;
        private float _liftHold;
        private Vector2 _wallClimbOrigin;
        private int _zoneHash;
        private int _areaHash;
        private int _bakedFarHash;
        private bool _useTint;
        private readonly Vector4[] _zoneTint = new Vector4[MAX_ZONES];
        private int _obstacleCount;
        private int _movingWallCount;
        private int _bakedZoneHash;
        private bool _shapeDirty = true;
        private Camera _farBakeCamera;
        private int _farBakeSteps;
        private Vector4 _shapeFarMin;
        private Vector4 _shapeFarMax;
        private Vector4 _zoneFarMin;
        private Vector4 _zoneFarMax = new Vector4(1f, 1f, 0f, 0f);

        private Camera _driverCamera;
        private int _driverPriority;
        private float _driverLastSeen = -10f;
        #endregion

        #region DebugAndPublicState
        public Vector2 LastPlayerUV { get; private set; } = Vector2.one * 0.5f;
        public float LastPlayerSpeed => _playerSpeed;
        public float DebugDt { get; private set; }
        public bool DebugGrounded { get; private set; }
        public int ActiveZoneCount => _activeZoneCount;
        #endregion

        #region SimulationStep
        private bool ClaimSimulationDriver(Camera cam, float now)
        {
            if (cam == null) return false;

            int priority = cam.cameraType != CameraType.Game ? 0 : (cam == Camera.main ? 2 : 1);
            bool driverAlive = _driverCamera != null && now - _driverLastSeen < 0.5f;
            if (driverAlive && _driverCamera != cam && _driverPriority >= priority) return false;

            _driverCamera = cam;
            _driverPriority = priority;
            _driverLastSeen = now;
            return true;
        }

        private void StepSimulationState(Camera cam, float dt)
        {
            DebugDt = dt;

            Vector3 anchor = PlayerTransform != null ? PlayerTransform.position : cam.transform.position;
            Vector2 focus = ComputeViewportFocusedCenter(cam, anchor);
            CollectZones(focus);
            UpdateSimulationWindow(focus);

            Vector2 areaSize = Vector2.Max(_activeWorldMax - _activeWorldMin, new Vector2(1f, 1f));
            _simDeltaUV = new Vector2(
                (_simCenterXZ.x - _prevSimCenterXZ.x) / areaSize.x,
                (_simCenterXZ.y - _prevSimCenterXZ.y) / areaSize.y);
            if (Mathf.Abs(_simDeltaUV.x) > 0.9f || Mathf.Abs(_simDeltaUV.y) > 0.9f)
                _resetPending = true;

            if (cam != null)
                GeometryUtility.CalculateFrustumPlanes(cam, _frustumPlanes);

            _jumpOriginUV -= _simDeltaUV;
            UpdatePlayerState(areaSize, dt);
            UpdateColliders(cam, areaSize);

            ApplySimulationUniforms(areaSize, dt);
            _areaHash = HashAreas();
            _zoneHash = HashZoneInputs();
        }

        private void UpdateSimulationWindow(Vector2 focus)
        {
            Vector2 center;
            if (Settings.followPlayer && Settings.useSimulationBoundsForFog)
            {
                float size = Mathf.Max(Settings.simulationAreaSize, 10f);
                float half = size * 0.5f;
                center = CoverNearestZone(focus, half);

                float cell = size / Mathf.Clamp(Settings.velocityResolution, 64, 256);
                center.x = Mathf.Round(center.x / cell) * cell;
                center.y = Mathf.Round(center.y / cell) * cell;
                _activeWorldMin = center - new Vector2(half, half);
                _activeWorldMax = center + new Vector2(half, half);
            }
            else
            {
                _activeWorldMin = Settings.fogWorldMin;
                _activeWorldMax = Settings.fogWorldMax;
                center = (_activeWorldMin + _activeWorldMax) * 0.5f;
            }

            _prevSimCenterXZ = _hasSimCenter ? _simCenterXZ : center;
            _simCenterXZ = center;
            _hasSimCenter = true;
        }

        private Vector2 CoverNearestZone(Vector2 focus, float half)
        {
            if (_activeZoneCount == 0) return focus;

            int nearest = 0;
            for (int i = 0; i < _areaCount; i++)
            {
                Vector4 bMin = _zoneBoundsMin[i];
                Vector4 bMax = _zoneBoundsMax[i];
                bool touches = bMin.x < focus.x + half && bMax.x > focus.x - half
                    && bMin.z < focus.y + half && bMax.z > focus.y - half;
                if (touches) return focus;
                if (i < _activeZoneCount && _zoneCandidates[i].distSq < _zoneCandidates[nearest].distSq) nearest = i;
            }

            Vector4 nMin = _zoneBoundsMin[nearest];
            Vector4 nMax = _zoneBoundsMax[nearest];
            return new Vector2(
                CoverAxis(focus.x, nMin.x, nMax.x, half),
                CoverAxis(focus.y, nMin.z, nMax.z, half));
        }

        private static float CoverAxis(float focus, float min, float max, float half)
        {
            if (max - min <= half * 2f) return (min + max) * 0.5f;
            return Mathf.Clamp(focus, min + half, max - half);
        }

        private Vector2 ComputeViewportFocusedCenter(Camera cam, Vector3 anchor)
        {
            Vector2 playerXZ = new Vector2(anchor.x, anchor.z);
            if (Settings.viewportLookAhead <= 0.001f || cam == null)
                return playerXZ;

            Vector3 camPos = cam.transform.position;
            Vector3 camFwd = cam.transform.forward;
            Vector2 lookXZ = playerXZ;

            if (camFwd.y < -0.05f)
            {
                float t = (Settings.fogFloorY - camPos.y) / camFwd.y;
                if (t > 0f)
                {
                    Vector3 hit = camPos + camFwd * Mathf.Min(t, Settings.simulationAreaSize);
                    lookXZ = new Vector2(hit.x, hit.z);
                }
            }
            else
            {
                Vector2 fwdXZ = new Vector2(camFwd.x, camFwd.z);
                if (fwdXZ.sqrMagnitude > 0.001f)
                    lookXZ = playerXZ + fwdXZ.normalized * (Settings.simulationAreaSize * 0.35f);
            }

            float maxOffset = Settings.simulationAreaSize * 0.35f;
            Vector2 offset = Vector2.ClampMagnitude(lookXZ - playerXZ, maxOffset);
            return playerXZ + offset * Settings.viewportLookAhead;
        }

        private void WorldToFogUV(Vector3 worldPos, out Vector2 uv)
        {
            Vector2 range = Vector2.Max(_activeWorldMax - _activeWorldMin, new Vector2(0.001f, 0.001f));
            uv = new Vector2(
                (worldPos.x - _activeWorldMin.x) / range.x,
                (worldPos.z - _activeWorldMin.y) / range.y);
        }
        #endregion

        #region PlayerLogic
        private void UpdatePlayerState(Vector2 areaSize, float dt)
        {
            bool grounded = false;

            if (PlayerTransform != null)
            {
                if (_cachedPlayerTransform != PlayerTransform)
                {
                    _cachedPlayerTransform = PlayerTransform;
                    _cachedPlayerCollider = PlayerTransform.GetComponentInChildren<Collider>();
                }

                Vector3 current = PlayerTransform.position;
                if (!_hasPrevPlayer)
                {
                    _prevPlayerPos = current;
                    _hasPrevPlayer = true;
                    _prevVertVel = 0f;
                }

                Vector3 delta = current - _prevPlayerPos;
                float vx = delta.x / dt;
                float vz = delta.z / dt;
                float vy = delta.y / dt;
                _playerSpeed = new Vector2(vx, vz).magnitude;
                _playerVelUV = new Vector2(vx / areaSize.x, vz / areaSize.y);

                float feetY = _cachedPlayerCollider != null ? _cachedPlayerCollider.bounds.min.y : current.y;
                Vector3 rayOrigin = new Vector3(current.x, feetY + 0.35f, current.z);
                grounded = Physics.Raycast(rayOrigin, Vector3.down, 0.55f, ~0, QueryTriggerInteraction.Ignore);

                if (!grounded)
                {
                    _airTime += dt;
                    if (_airTime > 0.12f) _wasAirborne = true;
                    _landingImpulse = 0f;

                    if (_playerSpeed > 0.25f)
                        _lastAirMoveVelUV = Vector2.Lerp(_lastAirMoveVelUV, _playerVelUV, 0.5f);
                }

                GetFogHeightRange(current, out _, out float fogTop);
                WorldToFogUV(current, out Vector2 playerUV);
                LastPlayerUV = playerUV;

                if (grounded && _wasAirborne)
                {
                    _landingImpulse = 1.0f;
                    _impactStrength = 1f;
                    _jumpWaveProgress = 0.0f;
                    _jumpOriginUV = playerUV;
                }

                if (grounded)
                {
                    _airTime = 0f;
                    _wasAirborne = false;
                    _lastGroundedPlayerUV = playerUV;
                    if (_jumpWaveProgress >= 1.0f && _playerSpeed > 0.1f)
                        _lastAirMoveVelUV = Vector2.Lerp(_lastAirMoveVelUV, _playerVelUV, dt * 6f);
                }

                _prevVertVel = vy;
                _prevPlayerPos = current;
                float heightTarget = grounded ? (1f - Mathf.Clamp01((feetY - fogTop) / 1.5f)) : 0f;
                float heightFactor = Mathf.MoveTowards(_lastPlayerHeightFactor, heightTarget, dt * 8f);
                _lastPlayerHeightFactor = heightFactor;

                float radiusUV = Mathf.Clamp(Settings.playerRadiusUV, 0.005f, 0.25f);
                _material.SetVector(s_PlayerUV, playerUV);
                _material.SetVector(s_JumpInertiaVel, _lastAirMoveVelUV);
                _material.SetFloat(s_PlayerSpeed, _playerSpeed);
                _material.SetFloat(s_PlayerRadius, radiusUV);
                _material.SetFloat(s_PlayerHeightFactor, heightFactor);
            }
            else
            {
                LastPlayerUV = Vector2.one * 0.5f;
                _playerSpeed = 0f;
                _lastPlayerHeightFactor = 0f;
                _hasPrevPlayer = false;
                _wasAirborne = false;
                _airTime = 0f;
                _material.SetVector(s_PlayerUV, s_NoPlayerUV);
                _material.SetVector(s_JumpInertiaVel, Vector2.zero);
                _material.SetFloat(s_PlayerSpeed, 0f);
                _material.SetFloat(s_PlayerRadius, 0.03f);
                _material.SetFloat(s_PlayerHeightFactor, 0f);
            }

            if (FogController.ConsumePendingSplat(out Vector3 splatWorldPos, out float collisionStrength))
            {
                bool waveJustStarted = _jumpWaveProgress < 0.35f;
                if (!waveJustStarted && (_wasAirborne || collisionStrength > 0.6f))
                {
                    _landingImpulse = Mathf.Max(_landingImpulse, collisionStrength);
                    _impactStrength = Mathf.Min(collisionStrength, 1f);
                    _jumpWaveProgress = 0.0f;
                    WorldToFogUV(splatWorldPos, out _jumpOriginUV);
                }
            }

            if (_jumpWaveProgress < 1.0f)
            {
                _jumpWaveProgress = Mathf.Min(1.0f, _jumpWaveProgress + dt * 1.85f);
                _landingImpulse = Mathf.Pow(1.0f - _jumpWaveProgress, 1.35f) * _impactStrength;
            }
            else
            {
                _landingImpulse = 0f;
            }

            DebugGrounded = grounded;

            float shockMeters = 1.5f * Mathf.Clamp(Settings.jumpImpactStrength, 0.4f, 3.0f);
            float shockMaxUV = Mathf.Clamp(shockMeters / areaSize.x, 0.02f, 0.35f);

            _material.SetFloat(s_JumpShockwave, _landingImpulse * Settings.jumpImpactStrength);
            _material.SetFloat(s_JumpWaveProgress, _jumpWaveProgress);
            _material.SetFloat(s_JumpWaveMaxRadius, shockMaxUV);
            _material.SetVector(s_JumpOriginUV, _jumpOriginUV);
        }
        #endregion

        #region ColliderCulling
        private void UpdateColliders(Camera cam, Vector2 areaSize)
        {
            _obstacleCandidates.Clear();
            _splatCandidates.Clear();
            _forceCandidates.Clear();
            _movingWallCandidates.Clear();

            for (int i = 0; i < FogCollider.Active.Count; i++)
            {
                FogCollider col = FogCollider.Active[i];
                if (col == null || !col.isActiveAndEnabled) continue;
                if (col.type == FogColliderType.MovingWall)
                {
                    AddMovingWall(col);
                    continue;
                }
                Vector3 cPos = col.WorldPos;
                GetFogHeightRange(cPos, out float fogMinY, out float fogMaxY);
                if (!col.OverlapsFogHeight(fogMinY, fogMaxY)) continue;

                float rMeters = col.GetRadiusMeters();

                float u = (cPos.x - _activeWorldMin.x) / areaSize.x;
                float v = (cPos.z - _activeWorldMin.y) / areaSize.y;
                float rUV = Mathf.Clamp(rMeters / areaSize.x, 0.004f, 0.25f);
                if (col.IsForce) rUV = rMeters / areaSize.x;
                if (u < -rUV || u > 1f + rUV || v < -rUV || v > 1f + rUV) continue;

                float dx = cPos.x - _simCenterXZ.x;
                float dz = cPos.z - _simCenterXZ.y;
                float priority = dx * dx + dz * dz;
                Bounds testBounds = new Bounds(cPos, new Vector3(rMeters * 3f, Settings.fogHeight * 2f, rMeters * 3f));
                if (cam != null && !GeometryUtility.TestPlanesAABB(_frustumPlanes, testBounds))
                    priority += 1e6f;
                var cand = new ColliderCandidate { distSq = priority, col = col, u = u, v = v, rUV = rUV };

                if (col.IsForce)
                {
                    _forceCandidates.Add(cand);
                    continue;
                }

                bool solid = col.type == FogColliderType.Solid;
                if (solid) _obstacleCandidates.Add(cand);
                bool pushes = col.gateByMotion ? HorizontalSpeed(col.WorldVel) > 0.5f : !solid;
                if (pushes) _splatCandidates.Add(cand);
            }

            if (_obstacleCandidates.Count > MAX_OBSTACLES) _obstacleCandidates.Sort(s_CompareByDist);
            if (_splatCandidates.Count > MAX_SPLATS - 1) _splatCandidates.Sort(s_CompareByDist);

            int splatCount = 0;
            if (PlayerTransform != null && splatCount < MAX_SPLATS)
            {
                float radiusUV = Mathf.Clamp(Settings.playerRadiusUV, 0.005f, 0.25f);
                _splatPos[splatCount] = new Vector4(LastPlayerUV.x, LastPlayerUV.y, radiusUV, Settings.playerDisplacementStrength);
                _splatVel[splatCount] = new Vector4(_playerVelUV.x, _playerVelUV.y, _playerSpeed, _lastPlayerHeightFactor);
                splatCount++;
            }

            for (int i = 0; i < _splatCandidates.Count && splatCount < MAX_SPLATS; i++)
            {
                var c = _splatCandidates[i];
                Vector3 wVel = c.col.WorldVel;
                float effectiveSpeed = c.col.gateByMotion ? HorizontalSpeed(wVel) : 0f;
                Vector2 velUV = new Vector2(wVel.x / areaSize.x, wVel.z / areaSize.y);

                _splatPos[splatCount] = new Vector4(c.u, c.v, c.rUV, c.col.strength);
                _splatVel[splatCount] = new Vector4(velUV.x, velUV.y, effectiveSpeed, 1f);
                splatCount++;
            }

            int obstacleCount = Mathf.Min(_obstacleCandidates.Count, MAX_OBSTACLES);
            _obstacleCount = obstacleCount;
            for (int i = 0; i < obstacleCount; i++)
            {
                var c = _obstacleCandidates[i];
                _obstaclePos[i] = new Vector4(c.u, c.v, c.rUV, 1f - Mathf.Clamp01(HorizontalSpeed(c.col.WorldVel) * 2f));
            }

            _material.SetInt(s_SplatCount, splatCount);
            _material.SetVectorArray(s_SplatPos, _splatPos);
            _material.SetVectorArray(s_SplatVel, _splatVel);
            _material.SetInt(s_ObstacleCount, obstacleCount);
            _material.SetVectorArray(s_ObstaclePos, _obstaclePos);
            UploadForces();
            UploadMovingWalls(areaSize);
        }

        private bool WallsRunning => Settings.WallsActive || (Settings.enableWalls && _movingWallCount > 0);

        private bool ClimbRunning => WallsRunning && Settings.enableWallClimb && Settings.wallClimbHeight > 0.01f;

        private float SplashHeight => Mathf.Max(ClimbRunning ? Settings.wallClimbHeight : 0f, _liftHold > 0f ? _liftHeight : 0f);

        private void UploadForces()
        {
            if (_forceCandidates.Count > MAX_FORCES) _forceCandidates.Sort(s_CompareByDist);

            int count = 0;
            float lift = 0f;
            for (int i = 0; i < _forceCandidates.Count && count < MAX_FORCES; i++)
            {
                var c = _forceCandidates[i];
                if (!c.col.GetForce(out Vector4 shape, out Vector4 power)) continue;
                float radius = c.col.type == FogColliderType.Jet ? Mathf.Max(c.col.jetWidth, 0.1f) : c.col.GetForceReach();
                _forcePos[count] = new Vector4(c.u, c.v, radius, (float)c.col.type);
                _forceShape[count] = shape;
                _forcePower[count] = power;
                if (c.col.type != FogColliderType.Jet) lift = Mathf.Max(lift, shape.y);
                count++;
            }

            if (lift > 0.01f)
            {
                _liftHeight = _liftHold > 0f ? Mathf.Max(_liftHeight, lift) : lift;
                _liftHold = LIFT_FADE_SECONDS;
            }

            _material.SetInt(s_ForceCount, count);
            _material.SetVectorArray(s_ForcePos, _forcePos);
            _material.SetVectorArray(s_ForceShape, _forceShape);
            _material.SetVectorArray(s_ForcePower, _forcePower);
        }

        private void AddMovingWall(FogCollider col)
        {
            if (!Settings.enableWalls || !col.GetWallBox(out Vector3 center, out _, out Vector3 half)) return;

            float reach = new Vector2(half.x, half.z).magnitude + FogSimulationSettings.WallMapRange;
            if (center.x + reach < _activeWorldMin.x || center.x - reach > _activeWorldMax.x) return;
            if (center.z + reach < _activeWorldMin.y || center.z - reach > _activeWorldMax.y) return;

            float dx = center.x - _simCenterXZ.x;
            float dz = center.z - _simCenterXZ.y;
            _movingWallCandidates.Add(new ColliderCandidate { distSq = dx * dx + dz * dz, col = col });
        }

        private void UploadMovingWalls(Vector2 areaSize)
        {
            if (_movingWallCandidates.Count > MAX_MOVING_WALLS) _movingWallCandidates.Sort(s_CompareByDist);

            float thinnest = areaSize.x / Mathf.Clamp(Settings.velocityResolution, 64, 256) * 0.6f - WallInflate(areaSize.x);
            int count = 0;
            for (int i = 0; i < _movingWallCandidates.Count && count < MAX_MOVING_WALLS; i++)
            {
                FogCollider col = _movingWallCandidates[i].col;
                if (!col.GetWallBox(out Vector3 center, out Vector2 axis, out Vector3 half)) continue;
                if (!FindWallFloor(center, half, out float floor)) continue;

                float passage = floor + Settings.wallMinHeight;
                if (center.y - half.y > passage || center.y + half.y < passage) continue;

                float top = Mathf.Clamp(center.y + half.y - floor, 0f, FogSimulationSettings.WallMapHeight);
                _movingWallPos[count] = new Vector4(center.x, center.z, axis.x, axis.y);
                _movingWallSize[count] = new Vector4(Mathf.Max(half.x, thinnest), Mathf.Max(half.z, thinnest), top, 0f);
                _movingWallMotion[count] = col.WallMotion * col.strength;
                count++;
            }

            _movingWallCount = count;
            _material.SetInt(s_MovingWallCount, count);
            _material.SetVectorArray(s_MovingWallPos, _movingWallPos);
            _material.SetVectorArray(s_MovingWallSize, _movingWallSize);
            _material.SetVectorArray(s_MovingWallMotion, _movingWallMotion);
        }

        private bool FindWallFloor(Vector3 center, Vector3 half, out float floor)
        {
            float shift = ReliefShiftAt(center.x, center.z);
            floor = Settings.fogFloorY + shift;
            if (!Settings.UsesAreas) return true;

            const float margin = 2f;
            float bottom = center.y - half.y;
            float nearest = float.MaxValue;
            for (int i = 0; i < _areaCount; i++)
            {
                Vector4 min = _zoneBoundsMin[i];
                Vector4 max = _zoneBoundsMax[i];
                if (center.x < min.x - margin || center.x > max.x + margin || center.z < min.z - margin || center.z > max.z + margin) continue;

                float lift = min.w > 0.5f ? shift : 0f;
                float zoneFloor = _zoneHeights[i].x + lift;
                if (center.y + half.y < zoneFloor || bottom > _zoneHeights[i].y + lift) continue;

                float gap = Mathf.Abs(bottom - zoneFloor);
                if (gap >= nearest) continue;
                nearest = gap;
                floor = zoneFloor;
            }
            return nearest < float.MaxValue;
        }

        private static float HorizontalSpeed(Vector3 velocity)
        {
            return Mathf.Sqrt(velocity.x * velocity.x + velocity.z * velocity.z);
        }
        #endregion

        #region Zones
        private void CollectZones(Vector2 focus)
        {
            _zoneCandidates.Clear();
            _activeZoneCount = 0;
            _areaCount = 0;
            _paintIsArea = false;
            _useTint = Settings.enablePaintMask && Settings.HasPaintedColor;
            _zonesMinY = Settings.fogFloorY;
            _zonesMaxY = Settings.fogFloorY + Mathf.Max(Settings.fogHeight, 0.05f);
            _fixedZonesMinY = NoFixedZone;
            _fixedZonesMaxY = -NoFixedZone;
            if (!Settings.UsesAreas) return;

            int sceneZones = Settings.useZones ? FogZone.Active.Count : 0;
            for (int i = 0; i < sceneZones; i++)
            {
                FogZone zone = FogZone.Active[i];
                if (zone == null || !zone.isActiveAndEnabled) continue;

                Bounds bounds = zone.GetWorldBounds();
                float distSq = bounds.SqrDistance(new Vector3(focus.x, bounds.center.y, focus.y));
                _zoneCandidates.Add(new ZoneCandidate { distSq = distSq, zone = zone, bounds = bounds });
            }

            Vector4 paintArea = default;
            _paintIsArea = Settings.PaintAddsFog && TryGetPaintedArea(Settings, out paintArea);
            int limit = _paintIsArea ? MAX_ZONES - 1 : MAX_ZONES;
            if (_zoneCandidates.Count > limit)
                _zoneCandidates.Sort(s_CompareZonesByDist);

            _activeZoneCount = Mathf.Min(_zoneCandidates.Count, limit);
            _areaCount = _activeZoneCount + (_paintIsArea ? 1 : 0);
            if (_areaCount == 0) return;

            _zonesMinY = float.MaxValue;
            _zonesMaxY = float.MinValue;
            int segmentCount = 0;
            Vector2 globalDir = ResolveGlobalWind(out float globalSpeed);
            for (int i = 0; i < _activeZoneCount; i++)
                WriteZone(i, globalDir, globalSpeed, ref segmentCount);
            if (_paintIsArea) WritePaintArea(_activeZoneCount, paintArea);
            WidenJoinedAreas();

            if (_zonesMinY > _zonesMaxY)
            {
                _zonesMinY = _fixedZonesMinY;
                _zonesMaxY = _fixedZonesMaxY;
            }
        }

        private void WriteZone(int index, Vector2 globalDir, float globalSpeed, ref int segmentCount)
        {
            FogZone zone = _zoneCandidates[index].zone;
            Bounds bounds = _zoneCandidates[index].bounds;

            zone.GetYawCosSin(out float cos, out float sin);
            Vector2 center = zone.CenterXZ;
            float softness = zone.Inradius * Mathf.Clamp(zone.edgeSoftness, 0.04f, 1f);

            Vector4 extent;
            if (zone.shape == FogZoneShape.Cylinder)
            {
                extent = new Vector4(Mathf.Max(zone.radius, 0.5f), 0f, 0f, softness);
            }
            else if (zone.shape == FogZoneShape.Polygon && segmentCount + zone.polygonPoints.Count <= MAX_ZONE_SEGMENTS)
            {
                int count = zone.polygonPoints.Count;
                extent = new Vector4(segmentCount, count, 3f, softness);
                for (int i = 0; i < count; i++)
                {
                    Vector2 a = zone.polygonPoints[i];
                    Vector2 b = zone.polygonPoints[(i + 1) % count];
                    _zoneSegments[segmentCount++] = new Vector4(a.x, a.y, b.x, b.y);
                }
            }
            else if (zone.shape == FogZoneShape.Polygon)
            {
                extent = new Vector4(bounds.extents.x, bounds.extents.z, 1f, softness);
                center = new Vector2(bounds.center.x, bounds.center.z);
                cos = 1f;
                sin = 0f;
            }
            else
            {
                extent = new Vector4(Mathf.Max(zone.width, 0.5f) * 0.5f, Mathf.Max(zone.depth, 0.5f) * 0.5f, 1f, softness);
            }

            float wall = zone.useBoundsAsCollider ? Mathf.Max(zone.boundaryFalloffMeters, 0.1f) : 0f;
            Vector2 wind = zone.GetResolvedWind(globalDir, globalSpeed);
            float windSpeed = wind.magnitude;
            Vector2 windDir = windSpeed > 1e-4f ? wind / windSpeed : globalDir;

            _zoneShape[index] = new Vector4(center.x, center.y, cos, sin);
            _zoneExtent[index] = extent;
            bool warped = Settings.ReliefActive && zone.followRelief;
            float minY = warped ? Settings.fogFloorY + zone.minHeight : zone.WorldMinY;
            float maxY = warped ? minY + zone.Height : zone.WorldMaxY;

            _zoneHeights[index] = new Vector4(minY, maxY, zone.baseDensity, wall);
            _zoneWind[index] = new Vector4(windDir.x, windDir.y, windSpeed, 0f);
            Color tint = QualitySettings.activeColorSpace == ColorSpace.Linear ? zone.customColor.linear : zone.customColor;
            _zoneTint[index] = zone.useCustomColor ? new Vector4(tint.r, tint.g, tint.b, 1f) : Vector4.zero;
            _useTint |= zone.useCustomColor;

            Vector4 boundsMin = bounds.min;
            Vector4 boundsMax = bounds.max;
            if (warped)
            {
                boundsMin.y = minY + Mathf.Min(Settings.reliefMinY - Settings.fogFloorY, 0f) - ReliefTolerance;
                boundsMax.y = maxY + Mathf.Max(Settings.reliefMaxY - Settings.fogFloorY, 0f);
                boundsMin.w = 1f;
            }
            _zoneBoundsMin[index] = boundsMin;
            _zoneBoundsMax[index] = boundsMax;

            if (warped || !Settings.ReliefActive)
            {
                _zonesMinY = Mathf.Min(_zonesMinY, minY);
                _zonesMaxY = Mathf.Max(_zonesMaxY, maxY);
            }
            else
            {
                _fixedZonesMinY = Mathf.Min(_fixedZonesMinY, minY);
                _fixedZonesMaxY = Mathf.Max(_fixedZonesMaxY, maxY);
            }
        }

        private void WritePaintArea(int index, Vector4 area)
        {
            bool warped = Settings.ReliefActive;
            float minY = Settings.fogFloorY;
            float maxY = minY + Mathf.Max(Settings.fogHeight, 0.05f);
            _zoneShape[index] = new Vector4((area.x + area.z) * 0.5f, (area.y + area.w) * 0.5f, 1f, 0f);
            _zoneExtent[index] = new Vector4((area.z - area.x) * 0.5f, (area.w - area.y) * 0.5f, 1f, 0.02f);
            _zoneHeights[index] = new Vector4(minY, maxY, 1f, 0f);
            _zoneWind[index] = Vector4.zero;

            float low = warped ? minY + Mathf.Min(Settings.reliefMinY - minY, 0f) - ReliefTolerance : minY;
            float high = warped ? maxY + Mathf.Max(Settings.reliefMaxY - minY, 0f) : maxY;
            _zoneBoundsMin[index] = new Vector4(area.x, low, area.y, warped ? 1f : 0f);
            _zoneBoundsMax[index] = new Vector4(area.z, high, area.w, 0f);
            _zonesMinY = Mathf.Min(_zonesMinY, minY);
            _zonesMaxY = Mathf.Max(_zonesMaxY, maxY);
        }

        private void WidenJoinedAreas()
        {
            float reach = Settings.zoneBlendDistance;
            if (reach < 0.01f || _areaCount < 2) return;

            uint joined = 0;
            for (int i = 0; i < _areaCount; i++)
            {
                for (int k = i + 1; k < _areaCount; k++)
                {
                    if (_zoneBoundsMin[i].x - reach > _zoneBoundsMax[k].x || _zoneBoundsMax[i].x + reach < _zoneBoundsMin[k].x) continue;
                    if (_zoneBoundsMin[i].z - reach > _zoneBoundsMax[k].z || _zoneBoundsMax[i].z + reach < _zoneBoundsMin[k].z) continue;
                    joined |= (1u << i) | (1u << k);
                }
            }

            Vector4 margin = new Vector4(reach, 0f, reach, 0f);
            for (int i = 0; i < _areaCount; i++)
            {
                if ((joined & (1u << i)) == 0) continue;
                _zoneBoundsMin[i] -= margin;
                _zoneBoundsMax[i] += margin;
            }
        }

        public static bool TryGetPaintedArea(FogSimulationSettings settings, out Vector4 area)
        {
            area = default;
            int hash = HashPaint(settings);
            if (s_PaintAreaHash != hash)
            {
                s_PaintAreaHash = hash;
                s_PaintAreaUV = MeasureLayers(settings.PaintLayers);
            }

            Vector2 origin = settings.paintWorldMin;
            Vector2 size = settings.paintWorldMax - origin;
            float margin = settings.smoothPaintEdges ? settings.paintSmoothRadius * 3f / 512f : 0f;
            area = new Vector4(
                origin.x + (s_PaintAreaUV.x - margin) * size.x,
                origin.y + (s_PaintAreaUV.y - margin) * size.y,
                origin.x + (s_PaintAreaUV.z + margin) * size.x,
                origin.y + (s_PaintAreaUV.w + margin) * size.y);
            return s_PaintAreaUV.z > s_PaintAreaUV.x;
        }

        private static Vector4 MeasureLayers(List<FogPaintLayer> layers)
        {
            Vector4 total = Vector4.zero;
            for (int i = 0; i < layers.Count; i++)
            {
                if (!layers[i].AddsFog) continue;
                Vector4 area = MeasurePaint(layers[i].mask);
                if (area.z <= area.x) continue;
                total = total.z > total.x
                    ? new Vector4(Mathf.Min(total.x, area.x), Mathf.Min(total.y, area.y), Mathf.Max(total.z, area.z), Mathf.Max(total.w, area.w))
                    : area;
            }
            return total;
        }

        private static Vector4 MeasurePaint(Texture2D mask)
        {
            if (!mask.isReadable || mask.format != TextureFormat.RGBA32) return new Vector4(0f, 0f, 1f, 1f);

            NativeArray<Color32> pixels = mask.GetPixelData<Color32>(0);
            int width = mask.width;
            int height = mask.height;
            int minX = width;
            int maxX = -1;
            int minY = height;
            int maxY = -1;
            for (int y = 0; y < height; y++)
            {
                int row = y * width;
                int left = 0;
                while (left < width && pixels[row + left].r < 2) left++;
                if (left == width) continue;
                int right = width - 1;
                while (pixels[row + right].r < 2) right--;
                minX = Mathf.Min(minX, left);
                maxX = Mathf.Max(maxX, right);
                minY = Mathf.Min(minY, y);
                maxY = y;
            }
            if (maxX < 0) return Vector4.zero;
            return new Vector4((minX - 1f) / width, (minY - 1f) / height, (maxX + 2f) / width, (maxY + 2f) / height);
        }

        private int HashAreas()
        {
            int hash = 17;
            hash = hash * 31 + Settings.fogFloorY.GetHashCode();
            hash = hash * 31 + Settings.fogHeight.GetHashCode();
            hash = hash * 31 + (Settings.UsesAreas ? _activeZoneCount + 1 : 0);
            hash = hash * 31 + Settings.zoneBlendDistance.GetHashCode();
            hash = hash * 31 + (_useTint ? 1 : 0);
            if (Settings.enablePaintMask)
            {
                hash = hash * 31 + HashPaint(Settings);
                hash = hash * 31 + (_paintIsArea ? 1 : 0);
                hash = hash * 31 + Settings.paintWorldMin.GetHashCode();
                hash = hash * 31 + Settings.paintWorldMax.GetHashCode();
                hash = hash * 31 + Settings.paintColorSoftness.GetHashCode();
                hash = hash * 31 + (Settings.smoothPaintEdges ? Settings.paintSmoothRadius.GetHashCode() : 1);
            }
            int segments = 0;
            for (int i = 0; i < _activeZoneCount; i++)
            {
                hash = hash * 31 + _zoneShape[i].GetHashCode();
                hash = hash * 31 + _zoneExtent[i].GetHashCode();
                hash = hash * 31 + _zoneHeights[i].GetHashCode();
                hash = hash * 31 + _zoneTint[i].GetHashCode();
                if (_zoneExtent[i].z > 2.5f)
                    segments = Mathf.Max(segments, (int)(_zoneExtent[i].x + _zoneExtent[i].y + 0.5f));
            }
            for (int i = 0; i < segments; i++)
                hash = hash * 31 + _zoneSegments[i].GetHashCode();
            return hash;
        }

        private int HashZoneInputs()
        {
            Vector2 windDir = ResolveGlobalWind(out float windSpeed);
            int hash = _areaHash;
            hash = hash * 31 + _activeWorldMin.GetHashCode();
            hash = hash * 31 + _activeWorldMax.GetHashCode();
            hash = hash * 31 + windDir.GetHashCode();
            hash = hash * 31 + windSpeed.GetHashCode();
            hash = hash * 31 + (Settings.WallsActive ? s_WallMapVersion + 1 : 0);
            hash = hash * 31 + (Settings.WallsActive ? Settings.wallMapAsset.GetInstanceID() : 0);
            hash = hash * 31 + (WallsRunning ? 1 : 0);
            hash = hash * 31 + _movingWallCount;
            for (int i = 0; i < _movingWallCount; i++)
            {
                hash = hash * 31 + _movingWallPos[i].GetHashCode();
                hash = hash * 31 + _movingWallSize[i].GetHashCode();
                hash = hash * 31 + _movingWallMotion[i].GetHashCode();
            }
            for (int i = 0; i < _activeZoneCount; i++)
                hash = hash * 31 + _zoneWind[i].GetHashCode();

            for (int i = 0; i < _obstacleCount; i++)
                hash = hash * 31 + _obstaclePos[i].GetHashCode();
            return hash == 0 ? 1 : hash;
        }

        private void UpdateShapeFarWindow(Camera cam)
        {
            if (Settings.UsesAreas)
            {
                UpdateZoneFarWindow(cam);
                _shapeFarMin = _zoneFarMin;
                _shapeFarMax = _zoneFarMax;
            }
            else
            {
                const float snap = 8f;
                float reach = (Settings.fogFarDistance > 0f ? Mathf.Min(Settings.fogFarDistance, 300f) : 300f) + snap;
                Vector3 camPos = cam.transform.position;
                float camX = Mathf.Round(camPos.x / snap) * snap;
                float camZ = Mathf.Round(camPos.z / snap) * snap;
                _shapeFarMin = new Vector4(camX - reach, camZ - reach, 0f, 0f);
                _shapeFarMax = new Vector4(camX + reach, camZ + reach, 0f, 0f);
            }

            _material.SetVector(s_ShapeFarRect, new Vector4(
                _shapeFarMin.x,
                _shapeFarMin.y,
                1f / Mathf.Max(_shapeFarMax.x - _shapeFarMin.x, 0.001f),
                1f / Mathf.Max(_shapeFarMax.y - _shapeFarMin.y, 0.001f)));
        }

        private void UpdateZoneFarWindow(Camera cam)
        {
            const float snap = 8f;
            float view = Mathf.Max(Settings.viewDistance, 20f) + snap;
            Vector3 camPos = cam.transform.position;
            float camX = Mathf.Round(camPos.x / snap) * snap;
            float camZ = Mathf.Round(camPos.z / snap) * snap;

            Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);
            for (int i = 0; i < _areaCount; i++)
            {
                Vector4 bMin = _zoneBoundsMin[i];
                Vector4 bMax = _zoneBoundsMax[i];
                if (bMax.x < camX - view || bMin.x > camX + view || bMax.z < camZ - view || bMin.z > camZ + view) continue;
                min = Vector2.Min(min, new Vector2(bMin.x, bMin.z));
                max = Vector2.Max(max, new Vector2(bMax.x, bMax.z));
            }

            if (min.x > max.x)
            {
                min = new Vector2(camX, camZ);
                max = min;
            }

            min = Vector2.Max(min, new Vector2(camX - view, camZ - view)) - Vector2.one * 2f;
            max = Vector2.Min(max, new Vector2(camX + view, camZ + view)) + Vector2.one * 2f;
            _zoneFarMin = new Vector4(min.x, min.y, 0f, 0f);
            _zoneFarMax = new Vector4(max.x, max.y, 0f, 0f);
            _material.SetVector(s_ZoneFarMin, _zoneFarMin);
            _material.SetVector(s_ZoneFarMax, _zoneFarMax);
        }

        private Vector2 ResolveGlobalWind(out float speed)
        {
            speed = Settings.windSpeed * WindSpeedMultiplier;
            return WindOverride.sqrMagnitude > 0.001f ? WindOverride.normalized : Settings.windDirection.normalized;
        }
        #endregion

        #region WindScroll
        private float WindMetersPerUnit => 1.6f / (Mathf.Max(Settings.noiseTiling, 0.1f) * (1f + Settings.noiseScale * 0.5f));

        private void AdvanceWindScroll()
        {
            float now = Application.isPlaying ? Time.time : Time.realtimeSinceStartup;
            float dt = _lastWindTime < 0f ? 0f : Mathf.Clamp(now - _lastWindTime, 0f, 0.1f);
            _lastWindTime = now;

            float metersPerUnit = WindMetersPerUnit * dt;
            _turbulenceScroll += Settings.turbulenceSpeed * 0.45f * dt;
            _eddyTime += Settings.turbulenceSpeed * 0.12f * dt;
            float climbSpeed = ClimbRunning ? Settings.wallClimbSpeed : 1f;
            _wallClimbTime += climbSpeed * dt;
            _wallClimbDelta = Mathf.Min(_wallClimbDelta + climbSpeed * dt, 0.2f);
            _liftHold = Mathf.Max(_liftHold - dt, 0f);
            _wallClimbStep = Mathf.Min(_wallClimbStep + dt, 0.1f);
            _material.SetFloat(s_WallClimbTime, _wallClimbTime);
            Vector2 globalDir = ResolveGlobalWind(out float globalSpeed);
            _windScroll += globalDir * (globalSpeed * metersPerUnit);

            for (int i = 0; i < _activeZoneCount; i++)
            {
                FogZone zone = _zoneCandidates[i].zone;
                if (zone == null) continue;
                zone.WindScroll = zone.windMode == FogZoneWindMode.Global
                    ? _windScroll
                    : zone.WindScroll + zone.GetResolvedWind(globalDir, globalSpeed) * metersPerUnit;
                _zoneScroll[i] = zone.WindScroll;
            }

            if (_paintIsArea) _zoneScroll[_activeZoneCount] = _windScroll;

            _material.SetFloat(s_TurbulenceScroll, _turbulenceScroll);
            _material.SetFloat(s_EddyTime, _eddyTime);
            _material.SetVector(s_WindScroll, _windScroll);
            _material.SetVectorArray(s_ZoneScroll, _zoneScroll);
        }
        #endregion

        #region Relief
        private float ReliefTolerance
        {
            get
            {
                if (!Settings.ReliefActive) return 0f;
                float texel = (Settings.reliefWorldMax.x - Settings.reliefWorldMin.x) / Mathf.Max(Settings.reliefMapAsset.width, 1);
                return Mathf.Clamp(texel, 0.25f, 2f);
            }
        }

        private float ReliefShiftAt(float x, float z) => ReliefShift(Settings, x, z);

        public static float ReliefShift(FogSimulationSettings settings, float x, float z)
        {
            if (!settings.ReliefActive || !settings.reliefMapAsset.isReadable) return 0f;

            Vector2 size = Vector2.Max(settings.reliefWorldMax - settings.reliefWorldMin, new Vector2(1f, 1f));
            float u = (x - settings.reliefWorldMin.x) / size.x;
            float v = (z - settings.reliefWorldMin.y) / size.y;
            if (u <= 0f || u >= 1f || v <= 0f || v >= 1f) return 0f;

            NativeArray<ushort> data = settings.reliefMapAsset.GetPixelData<ushort>(0);
            int width = settings.reliefMapAsset.width;
            int height = settings.reliefMapAsset.height;
            int px = Mathf.Min((int)(u * width), width - 1);
            int py = Mathf.Min((int)(v * height), height - 1);
            int index = (py * width + px) * 2;
            if (index + 1 >= data.Length || data[index + 1] < 32768) return 0f;
            return Mathf.Lerp(settings.reliefMinY, settings.reliefMaxY, data[index] / 65535f) - settings.fogFloorY;
        }

        private void GetFogHeightRange(Vector3 position, out float minY, out float maxY)
        {
            float shift = ReliefShiftAt(position.x, position.z);
            minY = Mathf.Min(_zonesMinY + shift, _fixedZonesMinY);
            maxY = Mathf.Max(_zonesMaxY + shift, _fixedZonesMaxY);
        }

        private void ApplyReliefUniforms()
        {
            bool active = Settings.ReliefActive;
            _material.SetFloat(s_UseRelief, active ? 1f : 0f);
            _material.SetFloat(s_UseTerrainFog, Settings.useTerrainFog && !active ? 1f : 0f);
            _material.SetTexture(s_ReliefTex, active ? Settings.reliefMapAsset : Texture2D.blackTexture);
            _material.SetVector(s_FixedZonesY, new Vector4(_fixedZonesMinY, _fixedZonesMaxY, 0f, 0f));
            if (!active) return;

            Vector2 size = Vector2.Max(Settings.reliefWorldMax - Settings.reliefWorldMin, new Vector2(1f, 1f));
            _material.SetVector(s_ReliefRect, new Vector4(Settings.reliefWorldMin.x, Settings.reliefWorldMin.y, 1f / size.x, 1f / size.y));
            _material.SetVector(s_ReliefRange, new Vector4(Settings.reliefMinY - Settings.fogFloorY, Settings.reliefMaxY - Settings.reliefMinY, 0f, 0f));
            _material.SetFloat(s_ReliefTolerance, ReliefTolerance);
        }
        #endregion

        #region Walls
        private void ApplyWallUniforms()
        {
            bool hasMap = Settings.WallsActive;
            bool active = WallsRunning;
            bool merged = _movingWallCount > 0;
            Texture map = hasMap ? Settings.wallMapAsset : Texture2D.blackTexture;
            _material.SetFloat(s_UseWalls, active ? 1f : 0f);
            _material.SetFloat(s_UseWallBase, hasMap ? 1f : 0f);
            _material.SetTexture(s_WallBaseTex, map);
            _material.SetTexture(s_WallTex, merged ? _wallMergeHandle.rt : map);
            _material.SetFloat(s_WallImpactSpeed, Settings.wallImpactSpeed);
            _material.SetFloat(s_WallBounce, Settings.wallBounce);
            _material.SetFloat(s_WallPileUp, Settings.wallPileUp);
            _material.SetFloat(s_WallClimbHeight, ClimbRunning ? Settings.wallClimbHeight : 0f);
            _material.SetFloat(s_SplashHeight, SplashHeight);
            _material.SetFloat(s_WallClimbWidth, Settings.wallClimbWidth);
            float areaSize = _activeWorldMax.x - _activeWorldMin.x;
            _material.SetVector(s_WallDecode, new Vector4(FogSimulationSettings.WallMapRange, FogSimulationSettings.WallMapHeight, active ? WallInflate(areaSize) : 0f, merged ? 1f : 0f));
            if (!active) return;

            Vector4 mapRect = RectOf(Settings.wallWorldMin, Settings.wallWorldMax);
            _material.SetVector(s_WallBaseRect, mapRect);
            _material.SetVector(s_WallRect, merged ? RectOf(_activeWorldMin, _activeWorldMax) : mapRect);
        }

        private float WallInflate(float areaSize)
        {
            float texel = Settings.WallsActive
                ? Mathf.Max(Settings.wallWorldMax.x - Settings.wallWorldMin.x, 1f) / Mathf.Max(Settings.wallMapAsset.width, 1)
                : areaSize / ZONE_MAP_RES;
            float cell = areaSize / Mathf.Clamp(Settings.velocityResolution, 64, 256);
            return Mathf.Clamp(cell * 0.55f - texel * 0.5f, 0f, 0.5f);
        }

        private static Vector4 RectOf(Vector2 min, Vector2 max)
        {
            Vector2 size = Vector2.Max(max - min, new Vector2(1f, 1f));
            return new Vector4(min.x, min.y, 1f / size.x, 1f / size.y);
        }
        #endregion

        #region UniformBinding
        private void ApplySimulationUniforms(Vector2 areaSize, float dt)
        {
            Vector2 windDir = ResolveGlobalWind(out float windSpeed);
            _material.SetVector(s_WindDir, windDir);
            _material.SetFloat(s_WindSpeed, windSpeed);
            _material.SetFloat(s_RecoveryRate, Settings.trailRecoveryRate);
            _material.SetFloat(s_NoiseScale, Settings.noiseScale);
            _material.SetFloat(s_NoiseTiling, Settings.noiseTiling);
            _material.SetFloat(s_NoiseDistortion, Settings.noiseDistortion);
            _material.SetFloat(s_DeltaTime, dt);
            _material.SetVector(s_SimDeltaUV, _simDeltaUV);
            _material.SetFloat(s_FogDensityGlobal, Settings.fogDensity * DensityMultiplier);
            _material.SetVector(s_FogWorldMin, new Vector4(_activeWorldMin.x, _activeWorldMin.y, 0f, 0f));
            _material.SetVector(s_FogWorldMax, new Vector4(_activeWorldMax.x, _activeWorldMax.y, 0f, 0f));
            _material.SetFloat(s_FogFloor, Settings.fogFloorY);
            _material.SetFloat(s_FogHeight, Settings.fogHeight);

            int velRes = Mathf.Clamp(Settings.velocityResolution, 64, 256);
            _material.SetFloat(s_InvVelRes, 1f / velRes);
            _material.SetFloat(s_WindToUV, WindMetersPerUnit / areaSize.x);
            _material.SetFloat(s_FluidDamping, Mathf.Lerp(2.8f, 0.35f, Settings.fluidPersistence));
            _material.SetFloat(s_AmbientEddies, Settings.ambientEddies);
            _material.SetVector(s_DensityTexel, TexelSize(_densityHandleA));
            _material.SetVector(s_UpperTexel, TexelSize(_upperHandleA));
            _material.SetFloat(s_VorticityStrength, Settings.vorticityStrength);
            _material.SetFloat(s_ResetFrame, _resetPending ? 1f : 0f);
            _resetPending = false;
        }

        private static Vector4 TexelSize(RTHandle handle)
        {
            int width = handle.rt.width;
            int height = handle.rt.height;
            return new Vector4(1f / width, 1f / height, width, height);
        }

        private void ApplyAreaMaskUniforms()
        {
            _material.SetFloat(s_UseZones, Settings.UsesAreas ? 1f : 0f);
            _material.SetInt(s_ZoneCount, _activeZoneCount);
            _material.SetInt(s_AreaCount, _areaCount);
            _material.SetFloat(s_PaintZone, _paintIsArea ? 1f : 0f);
            _material.SetFloat(s_ZoneBlend, Settings.zoneBlendDistance);
            _material.SetFloat(s_PaintBlend, Settings.PaintAddsFog ? 1f : Settings.paintBlend == FogPaintBlend.CutFromZones ? 2f : 0f);
            _material.SetFloat(s_ZonesMinY, _zonesMinY);
            _material.SetFloat(s_ZonesMaxY, _zonesMaxY);
            _material.SetFloat(s_ZoneViewDistance, Mathf.Max(Settings.viewDistance, 20f));
            _material.SetVectorArray(s_ZoneShape, _zoneShape);
            _material.SetVectorArray(s_ZoneExtent, _zoneExtent);
            _material.SetVectorArray(s_ZoneHeights, _zoneHeights);
            _material.SetVectorArray(s_ZoneWind, _zoneWind);
            _material.SetVectorArray(s_ZoneTint, _zoneTint);
            _material.SetFloat(s_UseTint, _useTint ? 1f : 0f);
            _material.SetFloat(s_PaintColorSoftness, Settings.paintColorSoftness);
            _material.SetVectorArray(s_ZoneSegments, _zoneSegments);
            _material.SetVectorArray(s_ZoneBoundsMin, _zoneBoundsMin);
            _material.SetVectorArray(s_ZoneBoundsMax, _zoneBoundsMax);

            bool paintActive = Settings.PaintActive;
            _material.SetFloat(s_UsePaintMask, paintActive ? 1f : 0f);
            _material.SetVector(s_PaintWorldMin, new Vector4(Settings.paintWorldMin.x, Settings.paintWorldMin.y, 0f, 0f));
            _material.SetVector(s_PaintWorldMax, new Vector4(Settings.paintWorldMax.x, Settings.paintWorldMax.y, 0f, 0f));

            if (paintActive)
            {
                float texel = !IsLost(_paintMergeHandle) ? 1f / _paintMergeHandle.rt.width : 1f / 512f;
                _material.SetVector(s_PaintTexelSize, new Vector4(texel, texel, 0f, 0f));
                _material.SetFloat(s_PaintSmoothRadius, Settings.paintSmoothRadius);
            }
        }
        #endregion
    }
}
#pragma warning restore CS0618
#pragma warning restore CS0672
