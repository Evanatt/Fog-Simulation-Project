#pragma warning disable CS0672
#pragma warning disable CS0618
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace FogSimulation
{
    public partial class FogSimulationPass : ScriptableRenderPass
    {
        #region ConstantsAndStructs
        private const int MAX_SPLATS = 24;
        private const int MAX_OBSTACLES = 24;
        private const int MAX_ZONES = 32;
        private const int MAX_BOUNDARIES = 32;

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
            public float u, v, rUV;
        }

        private struct BoundaryCandidate
        {
            public float distSq;
            public Vector4 data;
            public Vector4 rot;
        }
        #endregion

        #region StateFields
        private readonly Vector4[] _splatPos = new Vector4[MAX_SPLATS];
        private readonly Vector4[] _splatVel = new Vector4[MAX_SPLATS];
        private readonly Vector4[] _obstaclePos = new Vector4[MAX_OBSTACLES];
        private readonly Vector4[] _zonePosRad = new Vector4[MAX_ZONES];
        private readonly Vector4[] _zoneHeights = new Vector4[MAX_ZONES];
        private readonly Vector4[] _boundaryData = new Vector4[MAX_BOUNDARIES];
        private readonly Vector4[] _boundaryRot = new Vector4[MAX_BOUNDARIES];

        private readonly Plane[] _frustumPlanes = new Plane[6];
        private readonly Collider[] _boundaryOverlapBuffer = new Collider[64];

        private readonly List<ColliderCandidate> _obstacleCandidates = new List<ColliderCandidate>(32);
        private readonly List<ColliderCandidate> _splatCandidates = new List<ColliderCandidate>(32);
        private readonly List<ZoneCandidate> _zoneCandidates = new List<ZoneCandidate>(32);
        private readonly List<BoundaryCandidate> _boundaryCandidates = new List<BoundaryCandidate>(32);

        private static readonly Comparison<ColliderCandidate> s_CompareByDist = (a, b) => a.distSq.CompareTo(b.distSq);
        private static readonly Comparison<ZoneCandidate> s_CompareZonesByDist = (a, b) => a.distSq.CompareTo(b.distSq);
        private static readonly Comparison<BoundaryCandidate> s_CompareBoundariesByDist = (a, b) => a.distSq.CompareTo(b.distSq);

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
        private float _jumpWaveProgress = 1f;
        private Vector2 _jumpOriginUV = Vector2.one * 0.5f;
        private float _airTime;
        private bool _wasAirborne;
        private Collider _cachedPlayerCollider;
        private Transform _cachedPlayerTransform;
        private Vector2 _lastGroundedPlayerUV = Vector2.one * 0.5f;
        private float _lastPlayerHeightFactor;

        private int _activeZoneCount;
        private float _zonesMaxY;
        private int _activeBoundaryCount;
        private int _lastBoundaryLayerIndex = -2;
        private bool _boundaryLayerMissing;
        #endregion

        #region DebugAndPublicState
        public Vector2 LastPlayerUV { get; private set; } = Vector2.one * 0.5f;
        public float LastPlayerSpeed => _playerSpeed;
        public float DebugDt { get; private set; }
        public float DebugPlayerSpeed => _playerSpeed;
        public bool DebugGrounded { get; private set; }
        public int ActiveZoneCount => _activeZoneCount;
        public int ActiveBoundaryCount => _activeBoundaryCount;
        public bool IsBoundaryLayerMissing => _boundaryLayerMissing;
        #endregion

        #region SimulationStep
        private void StepSimulationState(Camera cam, float dt)
        {
            DebugDt = dt;

            if (Settings.followPlayer)
            {
                Vector3 anchor = PlayerTransform != null ? PlayerTransform.position : cam.transform.position;
                Vector2 targetCenter = ComputeViewportFocusedCenter(cam, anchor);

                if (!_hasSimCenter)
                {
                    _simCenterXZ = targetCenter;
                    _prevSimCenterXZ = targetCenter;
                    _hasSimCenter = true;
                }
                else
                {
                    _prevSimCenterXZ = _simCenterXZ;
                    _simCenterXZ = targetCenter;
                }

                float half = Mathf.Max(Settings.simulationAreaSize, 10f) * 0.5f;
                _activeWorldMin = _simCenterXZ - new Vector2(half, half);
                _activeWorldMax = _simCenterXZ + new Vector2(half, half);
                if (!Settings.useSimulationBoundsForFog)
                {
                    _activeWorldMin = Settings.fogWorldMin;
                    _activeWorldMax = Settings.fogWorldMax;
                }
            }
            else
            {
                _activeWorldMin = Settings.fogWorldMin;
                _activeWorldMax = Settings.fogWorldMax;
                Vector2 center = (_activeWorldMin + _activeWorldMax) * 0.5f;
                _prevSimCenterXZ = _hasSimCenter ? _simCenterXZ : center;
                _simCenterXZ = center;
                _hasSimCenter = true;
            }

            Vector2 areaSize = Vector2.Max(_activeWorldMax - _activeWorldMin, new Vector2(1f, 1f));
            _simDeltaUV = new Vector2(
                (_simCenterXZ.x - _prevSimCenterXZ.x) / areaSize.x,
                (_simCenterXZ.y - _prevSimCenterXZ.y) / areaSize.y);

            if (cam != null)
                GeometryUtility.CalculateFrustumPlanes(cam, _frustumPlanes);

            UpdatePlayerState(areaSize, dt, out bool grounded);
            DebugGrounded = grounded;

            UpdateColliders(cam, areaSize, grounded);
            UpdateZones(cam, areaSize);
            UpdateBoundaries(areaSize);

            ApplySimulationUniforms(areaSize, dt);
            ApplyAreaMaskUniforms(areaSize);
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
                Mathf.Clamp01((worldPos.x - _activeWorldMin.x) / range.x),
                Mathf.Clamp01((worldPos.z - _activeWorldMin.y) / range.y));
        }
        #endregion

        #region PlayerLogic
        private void UpdatePlayerState(Vector2 areaSize, float dt, out bool grounded)
        {
            grounded = false;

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
                grounded = Physics.Raycast(rayOrigin, Vector3.down, 0.55f);

                if (!grounded)
                {
                    _airTime += dt;
                    if (_airTime > 0.12f) _wasAirborne = true;
                    _landingImpulse = 0f;

                    if (_playerSpeed > 0.25f)
                        _lastAirMoveVelUV = Vector2.Lerp(_lastAirMoveVelUV, _playerVelUV, 0.5f);
                }

                float fogTop = Settings.fogFloorY + Settings.fogHeight;
                WorldToFogUV(current, out Vector2 playerUV);
                LastPlayerUV = playerUV;

                if (grounded && _wasAirborne)
                {
                    _landingImpulse = 1.0f;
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
                float heightFactor = grounded ? (1f - Mathf.Clamp01((feetY - fogTop) / 1.5f)) : 0f;
                _lastPlayerHeightFactor = heightFactor;

                float radiusUV = Mathf.Clamp(Settings.playerRadiusUV, 0.005f, 0.25f);
                _material.SetVector(s_PlayerUV, playerUV);
                _material.SetVector(s_PlayerVelUV, _playerVelUV);
                _material.SetVector(s_JumpInertiaVel, _lastAirMoveVelUV);
                _material.SetFloat(s_PlayerSpeed, _playerSpeed);
                _material.SetFloat(s_PlayerRadius, radiusUV);
                _material.SetFloat(s_PlayerStrength, Settings.playerDisplacementStrength);
                _material.SetFloat(s_PlayerHeightFactor, heightFactor);
                _material.SetVector(s_PlayerGroundUV, _lastGroundedPlayerUV);
            }
            else
            {
                LastPlayerUV = Vector2.one * 0.5f;
                _playerSpeed = 0f;
                _lastPlayerHeightFactor = 0f;
                _material.SetVector(s_PlayerUV, new Vector2(0.5f, 0.5f));
                _material.SetVector(s_PlayerVelUV, Vector2.zero);
                _material.SetVector(s_JumpInertiaVel, Vector2.zero);
                _material.SetFloat(s_PlayerSpeed, 0f);
                _material.SetFloat(s_PlayerRadius, 0.03f);
                _material.SetFloat(s_PlayerStrength, 0f);
                _material.SetFloat(s_PlayerHeightFactor, 0f);
            }

            if (FogController.ConsumePendingSplat(out Vector3 splatWorldPos, out float collisionStrength))
            {
                if (_wasAirborne || collisionStrength > 0.6f)
                {
                    _landingImpulse = Mathf.Max(_landingImpulse, collisionStrength);
                    _jumpWaveProgress = 0.0f;
                    WorldToFogUV(splatWorldPos, out _jumpOriginUV);
                }
            }

            if (_jumpWaveProgress < 1.0f)
            {
                _jumpWaveProgress = Mathf.Min(1.0f, _jumpWaveProgress + dt * 1.85f);
                _landingImpulse = Mathf.Pow(1.0f - _jumpWaveProgress, 1.35f);
            }
            else
            {
                _landingImpulse = 0f;
            }

            float shockMeters = 1.5f * Mathf.Clamp(Settings.jumpImpactStrength, 0.4f, 3.0f);
            float shockMaxUV = Mathf.Clamp(shockMeters / areaSize.x, 0.02f, 0.35f);

            _material.SetFloat(s_JumpShockwave, _landingImpulse * Settings.jumpImpactStrength);
            _material.SetFloat(s_JumpWaveProgress, _jumpWaveProgress);
            _material.SetFloat(s_JumpWaveMaxRadius, shockMaxUV);
            _material.SetVector(s_JumpOriginUV, _jumpOriginUV);
        }
        #endregion

        #region ColliderCulling
        private void UpdateColliders(Camera cam, Vector2 areaSize, bool grounded)
        {
            _obstacleCandidates.Clear();
            _splatCandidates.Clear();
            float fogTopY = Settings.fogFloorY + Settings.fogHeight;

            for (int i = 0; i < FogCollider.Active.Count; i++)
            {
                FogCollider col = FogCollider.Active[i];
                if (col == null || !col.isActiveAndEnabled) continue;
                if (!col.OverlapsFogHeight(Settings.fogFloorY, fogTopY)) continue;

                Vector3 cPos = col.WorldPos;
                float rMeters = col.GetRadiusMeters();

                if (cam != null)
                {
                    Bounds testBounds = new Bounds(cPos, new Vector3(rMeters * 3f, Settings.fogHeight * 2f, rMeters * 3f));
                    if (!GeometryUtility.TestPlanesAABB(_frustumPlanes, testBounds))
                        continue;
                }

                float u = (cPos.x - _activeWorldMin.x) / areaSize.x;
                float v = (cPos.z - _activeWorldMin.y) / areaSize.y;
                float rUV = Mathf.Clamp(rMeters / areaSize.x, 0.004f, 0.25f);
                if (u < -rUV || u > 1f + rUV || v < -rUV || v > 1f + rUV) continue;

                float dx = cPos.x - _simCenterXZ.x;
                float dz = cPos.z - _simCenterXZ.y;
                var cand = new ColliderCandidate { distSq = dx * dx + dz * dz, col = col, u = u, v = v, rUV = rUV };

                if (col.solidObstacle) _obstacleCandidates.Add(cand);
                else _splatCandidates.Add(cand);
            }

            if (_obstacleCandidates.Count > MAX_OBSTACLES) _obstacleCandidates.Sort(s_CompareByDist);
            if (_splatCandidates.Count > MAX_SPLATS - 1) _splatCandidates.Sort(s_CompareByDist);

            int splatCount = 0;
            if (PlayerTransform != null && splatCount < MAX_SPLATS)
            {
                float playerGrounded = grounded ? 1f : 0f;
                float radiusUV = Mathf.Clamp(Settings.playerRadiusUV, 0.005f, 0.25f);
                _splatPos[splatCount] = new Vector4(LastPlayerUV.x, LastPlayerUV.y, radiusUV, Settings.playerDisplacementStrength);
                _splatVel[splatCount] = new Vector4(_playerVelUV.x, _playerVelUV.y, _playerSpeed, playerGrounded);
                splatCount++;
            }

            for (int i = 0; i < _splatCandidates.Count && splatCount < MAX_SPLATS; i++)
            {
                var c = _splatCandidates[i];
                Vector3 wVel = c.col.WorldVel;
                float speedXZ = new Vector2(wVel.x, wVel.z).magnitude;
                float effectiveSpeed = c.col.gateByMotion ? (speedXZ > 0.5f ? speedXZ : 0f) : 0f;
                Vector2 velUV = new Vector2(wVel.x / areaSize.x, wVel.z / areaSize.y);

                _splatPos[splatCount] = new Vector4(c.u, c.v, c.rUV, c.col.strength);
                _splatVel[splatCount] = new Vector4(velUV.x, velUV.y, effectiveSpeed, 1f);
                splatCount++;
            }

            int obstacleCount = Mathf.Min(_obstacleCandidates.Count, MAX_OBSTACLES);
            for (int i = 0; i < obstacleCount; i++)
            {
                var c = _obstacleCandidates[i];
                _obstaclePos[i] = new Vector4(c.u, c.v, c.rUV, c.col.strength);
            }

            _material.SetInt(s_SplatCount, splatCount);
            _material.SetVectorArray(s_SplatPos, _splatPos);
            _material.SetVectorArray(s_SplatVel, _splatVel);
            _material.SetInt(s_ObstacleCount, obstacleCount);
            _material.SetVectorArray(s_ObstaclePos, _obstaclePos);
        }
        #endregion

        #region ZonesAndBoundaries
        private void UpdateZones(Camera cam, Vector2 areaSize)
        {
            _zoneCandidates.Clear();
            _activeZoneCount = 0;

            if (!Settings.useZones) return;

            for (int i = 0; i < FogZone.Active.Count; i++)
            {
                FogZone zone = FogZone.Active[i];
                if (zone == null || !zone.isActiveAndEnabled) continue;

                Vector3 pos = zone.transform.position;
                float r = Mathf.Max(zone.radius, 0.5f);

                if (cam != null)
                {
                    Bounds b = new Bounds(
                        new Vector3(pos.x, (zone.WorldMinY + zone.WorldMaxY) * 0.5f, pos.z),
                        new Vector3(r * 2f, Mathf.Max(zone.Height, 0.5f), r * 2f));
                    if (!GeometryUtility.TestPlanesAABB(_frustumPlanes, b))
                        continue;
                }

                float u = (pos.x - _activeWorldMin.x) / areaSize.x;
                float v = (pos.z - _activeWorldMin.y) / areaSize.y;
                float rUV = r / areaSize.x;
                if (u < -rUV || u > 1f + rUV || v < -rUV || v > 1f + rUV) continue;

                float dx = pos.x - _simCenterXZ.x;
                float dz = pos.z - _simCenterXZ.y;
                _zoneCandidates.Add(new ZoneCandidate { distSq = dx * dx + dz * dz, zone = zone, u = u, v = v, rUV = rUV });
            }

            if (_zoneCandidates.Count > MAX_ZONES)
                _zoneCandidates.Sort(s_CompareZonesByDist);

            _activeZoneCount = Mathf.Min(_zoneCandidates.Count, MAX_ZONES);
            _zonesMaxY = Settings.fogFloorY + Mathf.Max(Settings.fogHeight, 0.05f);
            for (int i = 0; i < _activeZoneCount; i++)
            {
                var c = _zoneCandidates[i];
                float softUV = c.rUV * Mathf.Clamp01(c.zone.edgeSoftness);
                float idNorm = (i + 1f) / MAX_ZONES;

                _zonePosRad[i] = new Vector4(c.u, c.v, c.rUV, c.zone.baseDensity);
                _zoneHeights[i] = new Vector4(c.zone.WorldMinY, c.zone.WorldMaxY, idNorm, softUV);
                if (c.zone.WorldMaxY > _zonesMaxY)
                    _zonesMaxY = c.zone.WorldMaxY;
            }
        }

        private void UpdateBoundaries(Vector2 areaSize)
        {
            _boundaryCandidates.Clear();
            _activeBoundaryCount = 0;
            _boundaryLayerMissing = false;

            if (!Settings.useColliderBounds) return;

            string layerName = string.IsNullOrWhiteSpace(Settings.boundaryLayerName) ? "FogBoundary" : Settings.boundaryLayerName;
            int layerIdx = LayerMask.NameToLayer(layerName);
            _lastBoundaryLayerIndex = layerIdx;

            if (layerIdx < 0)
            {
                _boundaryLayerMissing = true;
                return;
            }

            int mask = 1 << layerIdx;
            float fogMidY = Settings.fogFloorY + Settings.fogHeight * 0.5f;
            Vector3 center = new Vector3(_simCenterXZ.x, fogMidY, _simCenterXZ.y);
            Vector3 halfExt = new Vector3(areaSize.x * 0.55f, Mathf.Max(Settings.fogHeight, 2f) * 1.5f, areaSize.y * 0.55f);

            int hitCount = Physics.OverlapBoxNonAlloc(center, halfExt, _boundaryOverlapBuffer, Quaternion.identity, mask, QueryTriggerInteraction.Collide);
            float falloffUV = Mathf.Clamp(Settings.boundaryFalloffMeters / areaSize.x, 0.002f, 0.5f);

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _boundaryOverlapBuffer[i];
                if (col == null || !col.enabled) continue;

                Vector3 cPos;
                float halfU, halfV, cosY, sinY, isCircle;

                if (col is BoxCollider box)
                {
                    Transform t = box.transform;
                    cPos = t.TransformPoint(box.center);
                    Vector3 lossy = t.lossyScale;
                    halfU = Mathf.Abs(box.size.x * lossy.x) * 0.5f / areaSize.x;
                    halfV = Mathf.Abs(box.size.z * lossy.z) * 0.5f / areaSize.y;
                    Vector3 fwd = t.forward;
                    Vector2 fwdXZ = new Vector2(fwd.x, fwd.z);
                    if (fwdXZ.sqrMagnitude > 1e-5f)
                    {
                        fwdXZ.Normalize();
                        cosY = fwdXZ.y;
                        sinY = fwdXZ.x;
                    }
                    else
                    {
                        cosY = 1f;
                        sinY = 0f;
                    }
                    isCircle = 0f;
                }
                else if (col is SphereCollider sphere)
                {
                    Transform t = sphere.transform;
                    cPos = t.TransformPoint(sphere.center);
                    float maxScale = Mathf.Max(Mathf.Abs(t.lossyScale.x), Mathf.Abs(t.lossyScale.z));
                    float rad = sphere.radius * maxScale;
                    halfU = rad / areaSize.x;
                    halfV = rad / areaSize.y;
                    cosY = 1f;
                    sinY = 0f;
                    isCircle = 1f;
                }
                else if (col is CapsuleCollider capsule)
                {
                    Transform t = capsule.transform;
                    cPos = t.TransformPoint(capsule.center);
                    float maxScale = Mathf.Max(Mathf.Abs(t.lossyScale.x), Mathf.Abs(t.lossyScale.z));
                    float rad = capsule.radius * maxScale;
                    halfU = rad / areaSize.x;
                    halfV = rad / areaSize.y;
                    cosY = 1f;
                    sinY = 0f;
                    isCircle = 1f;
                }
                else
                {
                    Bounds b = col.bounds;
                    cPos = b.center;
                    halfU = b.extents.x / areaSize.x;
                    halfV = b.extents.z / areaSize.y;
                    cosY = 1f;
                    sinY = 0f;
                    isCircle = 0f;
                }

                float u = (cPos.x - _activeWorldMin.x) / areaSize.x;
                float v = (cPos.z - _activeWorldMin.y) / areaSize.y;
                float dx = cPos.x - _simCenterXZ.x;
                float dz = cPos.z - _simCenterXZ.y;

                _boundaryCandidates.Add(new BoundaryCandidate
                {
                    distSq = dx * dx + dz * dz,
                    data = new Vector4(u, v, Mathf.Max(halfU, 0.002f), Mathf.Max(halfV, 0.002f)),
                    rot = new Vector4(cosY, sinY, isCircle, falloffUV)
                });
            }

            if (_boundaryCandidates.Count > MAX_BOUNDARIES)
                _boundaryCandidates.Sort(s_CompareBoundariesByDist);

            _activeBoundaryCount = Mathf.Min(_boundaryCandidates.Count, MAX_BOUNDARIES);
            for (int i = 0; i < _activeBoundaryCount; i++)
            {
                _boundaryData[i] = _boundaryCandidates[i].data;
                _boundaryRot[i] = _boundaryCandidates[i].rot;
            }
        }
        #endregion

        #region UniformBinding
        private void ApplySimulationUniforms(Vector2 areaSize, float dt)
        {
            Vector2 windDir = WindOverride.sqrMagnitude > 0.001f ? WindOverride.normalized : Settings.windDirection.normalized;
            _material.SetFloat(s_TimeFog, Time.time);
            _material.SetVector(s_WindDir, windDir);
            _material.SetFloat(s_WindSpeed, Settings.windSpeed * WindSpeedMultiplier);
            _material.SetFloat(s_RecoveryRate, Settings.trailRecoveryRate);
            _material.SetFloat(s_NoiseScale, Settings.noiseScale);
            _material.SetFloat(s_NoiseScale2, Settings.noiseScale * 2.3f);
            _material.SetFloat(s_NoiseTiling, Settings.noiseTiling);
            _material.SetFloat(s_NoiseDistortion, Settings.noiseDistortion);
            _material.SetFloat(s_CurlStrength, Settings.curlStrength);
            _material.SetFloat(s_CurlEps, 0.01f);
            _material.SetFloat(s_DeltaTime, dt);
            _material.SetVector(s_SimDeltaUV, _simDeltaUV);
            _material.SetFloat(s_FogDensityGlobal, Settings.fogDensity * DensityMultiplier);
            _material.SetTexture(s_FogNoiseTex, Settings.noiseTexture != null ? Settings.noiseTexture : Texture2D.whiteTexture);
            _material.SetVector(s_FogWorldMin, new Vector4(_activeWorldMin.x, _activeWorldMin.y, 0f, 0f));
            _material.SetVector(s_FogWorldMax, new Vector4(_activeWorldMax.x, _activeWorldMax.y, 0f, 0f));
            _material.SetFloat(s_FogFloor, Settings.fogFloorY);
            _material.SetFloat(s_FogHeight, Settings.fogHeight);

            int velRes = Mathf.Clamp(Settings.velocityResolution, 64, 256);
            _material.SetFloat(s_InvVelRes, 1f / velRes);
            _material.SetFloat(s_VorticityStrength, Settings.vorticityStrength);
            _material.SetFloat(s_ResetFrame, _resetPending ? 1f : 0f);
            _resetPending = false;
            _material.SetFloat(s_FogThreshold, Settings.fogThreshold);
        }

        private void ApplyAreaMaskUniforms(Vector2 areaSize)
        {
            _material.SetFloat(s_UseZones, Settings.useZones ? 1f : 0f);
            _material.SetInt(s_ZoneCount, _activeZoneCount);
            _material.SetFloat(s_ZonesMaxY, _zonesMaxY);
            _material.SetVectorArray(s_ZonePosRad, _zonePosRad);
            _material.SetVectorArray(s_ZoneHeights, _zoneHeights);

            _material.SetFloat(s_UseBoundaryMask, Settings.useColliderBounds ? 1f : 0f);
            _material.SetInt(s_BoundaryCount, _activeBoundaryCount);
            _material.SetVectorArray(s_BoundaryData, _boundaryData);
            _material.SetVectorArray(s_BoundaryRot, _boundaryRot);

            bool paintActive = Settings.enablePaintMask && Settings.paintMaskAsset != null;
            _material.SetFloat(s_UsePaintMask, paintActive ? 1f : 0f);
            _material.SetVector(s_PaintWorldMin, new Vector4(Settings.paintWorldMin.x, Settings.paintWorldMin.y, 0f, 0f));
            _material.SetVector(s_PaintWorldMax, new Vector4(Settings.paintWorldMax.x, Settings.paintWorldMax.y, 0f, 0f));

            if (paintActive)
            {
                float invW = 1f / Mathf.Max(Settings.paintMaskAsset.width, 1);
                float invH = 1f / Mathf.Max(Settings.paintMaskAsset.height, 1);
                _material.SetVector(s_PaintTexelSize, new Vector4(invW, invH, 0f, 0f));
                _material.SetFloat(s_PaintSmoothRadius, Settings.paintSmoothRadius);
            }
        }
        #endregion
    }
}
#pragma warning restore CS0618
#pragma warning restore CS0672
