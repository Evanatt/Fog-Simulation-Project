using System;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace FogSimulation.Editor
{
    [CustomEditor(typeof(FogDocumentation))]
    public class FogDocumentationEditor : UnityEditor.Editor
    {
        #region State
        private const string EditMenu = "CONTEXT/FogDocumentation/Edit Content";
        private const string EditingKey = "FogSimulation.DocumentationEditing";

        private static event Action ModeChanged;

        private VisualElement _root;

        private static bool Editing
        {
            get => SessionState.GetBool(EditingKey, false);
            set
            {
                SessionState.SetBool(EditingKey, value);
                ModeChanged?.Invoke();
            }
        }

        [MenuItem(EditMenu)]
        private static void ToggleEditing() => Editing = !Editing;

        [MenuItem(EditMenu, true)]
        private static bool ValidateEditing()
        {
            Menu.SetChecked(EditMenu, Editing);
            return true;
        }
        #endregion

        #region Lifecycle
        private void OnEnable() => ModeChanged += Rebuild;

        private void OnDisable() => ModeChanged -= Rebuild;

        public override VisualElement CreateInspectorGUI()
        {
            _root = new VisualElement();
            Rebuild();
            return _root;
        }

        private void Rebuild()
        {
            if (_root == null || target == null) return;
            _root.Clear();
            var page = (FogDocumentation)target;
            if (Editing || page.IsEmpty)
            {
                BuildFields();
                return;
            }

            _root.style.paddingTop = 6f;
            _root.style.paddingBottom = 10f;
            if (page.banner != null) _root.Add(BuildBanner(page.banner));
            _root.Add(BuildHeader(page));
            BuildLinks(page);
            BuildTools(page);
            BuildSections(page);
        }
        #endregion

        #region Fields
        private void BuildFields()
        {
            if (Editing)
                _root.Add(new Button(() => Editing = false) { text = "Done Editing" });
            var fields = new VisualElement();
            InspectorElement.FillDefaultInspector(fields, serializedObject, this);
            _root.Add(fields);
            fields.Bind(serializedObject);
        }
        #endregion

        #region Page
        private static VisualElement BuildBanner(Texture2D texture)
        {
            var banner = new VisualElement();
            banner.style.backgroundImage = new StyleBackground(texture);
            banner.style.paddingTop = Length.Percent(100f * texture.height / texture.width);
            banner.style.borderTopLeftRadius = 6f;
            banner.style.borderTopRightRadius = 6f;
            return banner;
        }

        private static VisualElement BuildHeader(FogDocumentation page)
        {
            var header = new VisualElement();
            header.style.flexDirection = FlexDirection.Row;
            header.style.alignItems = Align.Center;
            header.style.backgroundColor = new Color(0.11f, 0.14f, 0.22f);
            header.style.marginBottom = 10f;
            FogSetupWindow.Border(header, 0f, Color.clear, 6f);
            if (page.banner != null)
            {
                header.style.borderTopLeftRadius = 0f;
                header.style.borderTopRightRadius = 0f;
            }
            FogSetupWindow.Pad(header, 14f, 14f);

            if (page.icon != null)
            {
                var icon = new Image { image = page.icon, scaleMode = ScaleMode.ScaleToFit };
                icon.style.width = 64f;
                icon.style.height = 64f;
                icon.style.flexShrink = 0f;
                icon.style.marginRight = 14f;
                header.Add(icon);
            }

            var texts = new VisualElement();
            Fill(texts);
            var title = new Label(page.title);
            title.style.fontSize = 20f;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.color = Color.white;
            title.style.whiteSpace = WhiteSpace.Normal;
            texts.Add(title);

            if (!string.IsNullOrWhiteSpace(page.version))
            {
                var version = new Label("Version " + page.version);
                version.style.color = new Color(0.56f, 0.7f, 1f);
                texts.Add(version);
            }

            if (!string.IsNullOrWhiteSpace(page.introduction))
            {
                var introduction = new Label(page.introduction);
                introduction.style.color = new Color(0.8f, 0.84f, 0.92f);
                introduction.style.whiteSpace = WhiteSpace.Normal;
                introduction.style.marginTop = 6f;
                texts.Add(introduction);
            }

            header.Add(texts);
            return header;
        }

        private void BuildLinks(FogDocumentation page)
        {
            if (page.links.Length == 0) return;
            _root.Add(FogSetupWindow.NewHeading("Help and Links"));
            VisualElement card = FogSetupWindow.NewCard();
            foreach (FogDocumentation.Link link in page.links)
            {
                string url = link.url;
                if (string.IsNullOrWhiteSpace(url)) continue;
                AddRow(card, link.label, link.description, url, () => Application.OpenURL(url));
            }
            _root.Add(card);
        }

        private void BuildTools(FogDocumentation page)
        {
            _root.Add(FogSetupWindow.NewHeading("In This Project"));
            VisualElement card = FogSetupWindow.NewCard();
            if (page.manual != null)
                AddRow(card, "Manual", "The full guide. A PDF included in the package, so it works offline.", null, () => AssetDatabase.OpenAsset(page.manual));
            AddRow(card, "Quick Setup", "Checks the project, does the setup for you and has a guide in English and Spanish.", null, FogSetupWindow.Open);
            AddRow(card, "Fog Settings", "Looks, zones, paint, walls, light and every other option.", null, FogSimulationEditorWindow.Open);
            if (FogSetupActions.HasDemoScene)
                AddRow(card, "Demo Scene", "See the fog, the walls and the player working together.", null, () => EditorApplication.delayCall += FogSetupActions.OpenDemoScene);
            _root.Add(card);
        }

        private void BuildSections(FogDocumentation page)
        {
            foreach (FogDocumentation.Section section in page.sections)
            {
                _root.Add(FogSetupWindow.NewHeading(section.title));
                VisualElement card = FogSetupWindow.NewCard();
                if (!string.IsNullOrWhiteSpace(section.text))
                    card.Add(FogSetupWindow.NewText(section.text));
                for (int i = 0; i < section.points.Length; i++)
                    card.Add(FogSetupWindow.NewMarked(section.numbered ? (i + 1).ToString() : "\u2022", section.points[i]));
                _root.Add(card);
            }
        }

        private static void AddRow(VisualElement card, string title, string description, string tooltip, Action action)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            if (card.childCount > 0)
            {
                row.style.borderTopWidth = 1f;
                row.style.borderTopColor = FogSetupWindow.Line;
                row.style.marginTop = 7f;
                row.style.paddingTop = 7f;
            }

            var texts = new VisualElement();
            Fill(texts);
            var name = new Label(title);
            name.style.unityFontStyleAndWeight = FontStyle.Bold;
            texts.Add(name);
            texts.Add(FogSetupWindow.NewText(description));
            row.Add(texts);

            var button = new Button(action) { text = "Open", tooltip = tooltip };
            button.style.width = 64f;
            button.style.height = 24f;
            button.style.flexShrink = 0f;
            button.style.marginLeft = 10f;
            button.style.marginRight = 0f;
            row.Add(button);
            card.Add(row);
        }

        private static void Fill(VisualElement element)
        {
            element.style.flexGrow = 1f;
            element.style.flexShrink = 1f;
            element.style.flexBasis = 0f;
        }
        #endregion
    }
}
