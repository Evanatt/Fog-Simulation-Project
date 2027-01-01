using System;
using UnityEngine;

namespace FogSimulation.Editor
{
    [CreateAssetMenu(fileName = "NewFogDocumentation", menuName = "Fog Simulation/Documentation", order = 102)]
    public class FogDocumentation : ScriptableObject
    {
        #region Types
        [Serializable]
        public class Section
        {
            public string title;

            [TextArea(2, 6)]
            public string text;

            public bool numbered;

            [TextArea(1, 4)]
            public string[] points = Array.Empty<string>();
        }

        [Serializable]
        public class Link
        {
            public string label;
            public string description;
            public string url;
        }
        #endregion

        #region Content
        public Texture2D banner;
        public Texture2D icon;
        public string title = "Fog Simulation";
        public string version;

        [TextArea(3, 10)]
        public string introduction;

        public UnityEngine.Object manual;
        public Link[] links = Array.Empty<Link>();
        public Section[] sections = Array.Empty<Section>();

        public bool IsEmpty => string.IsNullOrWhiteSpace(introduction) && links.Length == 0 && sections.Length == 0;
        #endregion
    }
}
