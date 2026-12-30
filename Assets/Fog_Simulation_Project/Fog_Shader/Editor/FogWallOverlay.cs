using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace FogSimulation.Editor
{
    [InitializeOnLoad]
    public static class FogWallOverlay
    {
        #region State
        private const string VisibleKey = "FogSimulation.ShowWalls";
        private const int MaxPoints = 120000;
        private const float MaxDrawnHeight = 3f;
        private const int PostSpacing = 6;

        private static readonly Color s_BaseColor = new Color(1f, 0.62f, 0.18f, 1f);
        private static readonly Color s_TopColor = new Color(1f, 0.62f, 0.18f, 0.45f);
        private static Texture2D _source;
        private static Vector3[] _base;
        private static Vector3[] _upper;
        #endregion

        #region Api
        public static bool Visible
        {
            get => SessionState.GetBool(VisibleKey, false);
            set
            {
                if (value == Visible) return;
                SessionState.SetBool(VisibleKey, value);
                SceneView.RepaintAll();
            }
        }

        static FogWallOverlay()
        {
            SceneView.duringSceneGui += Draw;
        }

        public static void Invalidate()
        {
            _source = null;
            _base = null;
            _upper = null;
        }
        #endregion

        #region Drawing
        private static void Draw(SceneView view)
        {
            if (!Visible || Event.current.type != EventType.Repaint) return;
            FogSimulationFeature feature = FogSimulationFeature.Instance;
            if (feature == null || feature.settings.wallMapAsset == null) return;

            if (_source != feature.settings.wallMapAsset || _base == null)
                Build(feature.settings);
            if (_base.Length == 0) return;

            CompareFunction previous = Handles.zTest;
            Handles.zTest = CompareFunction.Always;
            Handles.color = s_TopColor;
            Handles.DrawLines(_upper);
            Handles.color = s_BaseColor;
            Handles.DrawLines(_base);
            Handles.zTest = previous;
        }

        private static void Build(FogSimulationSettings s)
        {
            _source = s.wallMapAsset;
            _base = new Vector3[0];
            _upper = new Vector3[0];
            if (!_source.isReadable) return;

            ushort[] data = _source.GetPixelData<ushort>(0).ToArray();
            int res = _source.width;
            Vector2 min = s.wallWorldMin;
            float texel = (s.wallWorldMax.x - min.x) / res;
            var points = new List<Vector2>();
            var heights = new List<float>();
            var corner = new float[4];
            var crossing = new Vector2[4];

            for (int z = 0; z < res - 1 && points.Count < MaxPoints; z++)
            {
                for (int x = 0; x < res - 1; x++)
                {
                    int i = z * res + x;
                    corner[0] = data[i * 2] - 32767.5f;
                    corner[1] = data[(i + 1) * 2] - 32767.5f;
                    corner[2] = data[(i + res + 1) * 2] - 32767.5f;
                    corner[3] = data[(i + res) * 2] - 32767.5f;

                    int count = 0;
                    for (int e = 0; e < 4; e++)
                    {
                        float a = corner[e];
                        float b = corner[(e + 1) % 4];
                        if (a < 0f == b < 0f) continue;
                        crossing[count++] = Vector2.Lerp(CornerOffset(e), CornerOffset((e + 1) % 4), a / (a - b));
                    }

                    float height = data[i * 2 + 1] / 65535f * FogSimulationSettings.WallMapHeight;
                    for (int c = 0; c + 1 < count; c += 2)
                    {
                        points.Add(min + (new Vector2(x + 0.5f, z + 0.5f) + crossing[c]) * texel);
                        points.Add(min + (new Vector2(x + 0.5f, z + 0.5f) + crossing[c + 1]) * texel);
                        heights.Add(Mathf.Min(height, MaxDrawnHeight));
                    }
                }
            }

            Compose(s, points.ToArray(), heights);
        }

        private static void Compose(FogSimulationSettings s, Vector2[] points, List<float> heights)
        {
            float[] floors = FogWallBaker.FloorAt(s, points);
            _base = new Vector3[points.Length];
            var upper = new List<Vector3>(points.Length + points.Length / PostSpacing);
            for (int i = 0; i < points.Length; i++)
            {
                _base[i] = new Vector3(points[i].x, floors[i] + 0.05f, points[i].y);
                Vector3 top = _base[i] + Vector3.up * heights[i / 2];
                upper.Add(top);
            }
            for (int i = 0; i < points.Length; i += PostSpacing * 2)
            {
                upper.Add(_base[i]);
                upper.Add(upper[i]);
            }
            _upper = upper.ToArray();
        }

        private static Vector2 CornerOffset(int corner)
        {
            return new Vector2(corner == 1 || corner == 2 ? 1f : 0f, corner >= 2 ? 1f : 0f);
        }
        #endregion
    }
}
