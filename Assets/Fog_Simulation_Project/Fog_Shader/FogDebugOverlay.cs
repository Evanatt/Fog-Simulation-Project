using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace FogSimulation
{
    public class FogDebugOverlay : MonoBehaviour
    {
        [Header("Config")]
        public KeyCode toggleKey = KeyCode.F3;
        public string logFilePath = @"D:\emanu\JUEGOS\Fog_Simulation\Build\debug_log.txt";
        public int sampleEveryNFrames = 5;

        [Header("Display")]
        public Rect windowRect = new Rect(10, 10, 420, 480);
        public int visibleHistory = 30;

        private bool _visible;
        private readonly List<string> _logLines = new List<string>(4096);
        private readonly StringBuilder _sb = new StringBuilder(512);
        private int _frameCounter;
        private float _lastDt;

        void Update()
        {
            if (Input.GetKeyDown(toggleKey))
                _visible = !_visible;

            _frameCounter++;
            if (_frameCounter % sampleEveryNFrames != 0) return;

            _lastDt = Time.deltaTime;

            _sb.Clear();
            _sb.Append($"[SET:{FogSimulationPass.DebugSettingsInfo}] | ");
            _sb.Append($"[F{Time.frameCount}] dt={FogSimulationPass.DebugDt:F4} | ");
            _sb.Append($"pSpeed={FogSimulationPass.DebugPlayerSpeed:F2} | ");
            _sb.Append($"simDelta=({FogSimulationPass.DebugSimDelta.x:F5},{FogSimulationPass.DebugSimDelta.y:F5}) | ");
            _sb.Append($"grounded={FogSimulationPass.DebugGrounded} | ");
            _sb.Append($"splats={FogSimulationPass.DebugSplatCount} | ");
            _sb.Append($"obs={FogSimulationPass.DebugObstacleCount} | ");
            _sb.Append($"vort={FogSimulationPass.DebugVorticity:F2} | ");
            _sb.Append($"div={FogSimulationPass.DebugDivergence:F3}");

            if (!string.IsNullOrEmpty(FogSimulationPass.DebugObstacleInfo))
                _sb.Append($" | OBS:{FogSimulationPass.DebugObstacleInfo}");

            string line = _sb.ToString();
            _logLines.Add(line);

            if (_logLines.Count > 2000)
                _logLines.RemoveRange(0, _logLines.Count - 2000);
        }

        void OnGUI()
        {
            if (!_visible) return;
            windowRect = GUILayout.Window(987654, windowRect, DrawWindow, "Fog Debug (F3 to toggle)");
        }

        void DrawWindow(int id)
        {
            GUILayout.Label($"Frame: {Time.frameCount} | dt: {_lastDt:F4}");
            GUILayout.Label($"Log lines: {_logLines.Count}");
            GUILayout.Space(8);
            GUILayout.Label("— Últimas muestras —");

            int start = Math.Max(0, _logLines.Count - visibleHistory);
            for (int i = start; i < _logLines.Count; i++)
            {
                GUILayout.Label(_logLines[i], new GUIStyle(GUI.skin.label)
                {
                    fontSize = 10,
                    wordWrap = true
                });
            }

            GUILayout.Space(8);
            if (GUILayout.Button("Clear log"))
                _logLines.Clear();

            if (GUILayout.Button("Force write to file"))
                WriteLogToFile();

            GUI.DragWindow(new Rect(0, 0, 10000, 20));
        }

        void WriteLogToFile()
        {
            try
            {
                string dir = Path.GetDirectoryName(logFilePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                var sb = new StringBuilder(_logLines.Count * 120);
                sb.AppendLine($"# Fog Debug Log - {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
                sb.AppendLine($"# Unity {Application.unityVersion} | Build: {(Application.isEditor ? "Editor" : "Player")}");
                sb.AppendLine($"# Platform: {Application.platform}");
                sb.AppendLine();
                foreach (var line in _logLines)
                    sb.AppendLine(line);

                File.WriteAllText(logFilePath, sb.ToString());
                Debug.Log($"[FogDebug] Log written to {logFilePath} ({_logLines.Count} lines)");
            }
            catch (Exception e)
            {
                Debug.LogError($"[FogDebug] Failed to write log: {e.Message}");
            }
        }

        void OnApplicationQuit()
        {
            WriteLogToFile();
        }

        void OnDestroy()
        {
            WriteLogToFile();
        }
    }
}