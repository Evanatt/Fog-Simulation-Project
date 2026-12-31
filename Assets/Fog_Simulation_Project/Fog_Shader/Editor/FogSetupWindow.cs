using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace FogSimulation.Editor
{
    public class FogSetupWindow : EditorWindow
    {
        #region Types
        private enum Tab
        {
            Setup,
            Guide,
            Help
        }

        private sealed class Step
        {
            public string Title;
            public Func<FogSetupResult> Check;
            public Action Fix;
            public Label Icon;
            public Label Message;
            public Button Button;
        }
        #endregion

        #region State
        private const string SeenKey = "FogSimulation.SetupSeen";
        private const string AlwaysKey = "FogSimulation.SetupAlways";
        private const string OpenedKey = "FogSimulation.SetupOpened";
        private const string SetupVersion = "1";
        private const long RefreshMs = 1000;

        [SerializeField] private Tab _tab = Tab.Setup;

        private readonly List<Step> _steps = new List<Step>();
        private readonly Dictionary<Tab, Button> _tabButtons = new Dictionary<Tab, Button>();
        private readonly StringBuilder _signature = new StringBuilder();
        private string _shownSignature;
        private ScrollView _content;
        private Label _headline;
        private Label _detail;
        private VisualElement _bar;
        private Button _setUp;

        private static bool Dark => EditorGUIUtility.isProSkin;
        private static Color Accent => new Color(0.36f, 0.56f, 0.95f);
        private static Color AccentSoft => new Color(0.36f, 0.56f, 0.95f, 0.18f);
        private static Color Card => Dark ? new Color(1f, 1f, 1f, 0.045f) : new Color(1f, 1f, 1f, 0.5f);
        private static Color Line => Dark ? new Color(1f, 1f, 1f, 0.08f) : new Color(0f, 0f, 0f, 0.12f);
        private static Color Faint => Dark ? new Color(0.68f, 0.7f, 0.75f) : new Color(0.3f, 0.32f, 0.36f);
        private static Color Good => Dark ? new Color(0.42f, 0.82f, 0.52f) : new Color(0.13f, 0.52f, 0.24f);
        private static Color Pending => Dark ? new Color(1f, 0.72f, 0.3f) : new Color(0.72f, 0.42f, 0f);
        #endregion

        #region Opening
        [InitializeOnLoadMethod]
        private static void OpenOnInstall()
        {
            if (Application.isBatchMode || SessionState.GetBool(OpenedKey, false)) return;
            EditorApplication.delayCall += OpenIfNeeded;
        }

        private static void OpenIfNeeded()
        {
            if (SessionState.GetBool(OpenedKey, false)) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += OpenIfNeeded;
                return;
            }

            SessionState.SetBool(OpenedKey, true);
            bool seen = EditorUserSettings.GetConfigValue(SeenKey) == SetupVersion;
            if (seen && !OpensEveryTime) return;
            EditorUserSettings.SetConfigValue(SeenKey, SetupVersion);
            Open();
        }

        private static bool OpensEveryTime
        {
            get => EditorUserSettings.GetConfigValue(AlwaysKey) == "1";
            set => EditorUserSettings.SetConfigValue(AlwaysKey, value ? "1" : "0");
        }

        [MenuItem("Window/Fog Simulation Quick Setup")]
        public static void Open()
        {
            var window = GetWindow<FogSetupWindow>(false, "Fog Quick Setup", true);
            window.minSize = new Vector2(440f, 480f);
            window.Show();
        }
        #endregion

        #region Lifecycle
        private void CreateGUI()
        {
            VisualElement root = rootVisualElement;
            root.Clear();
            _tabButtons.Clear();
            root.Add(BuildHeader());
            root.Add(BuildTabs());
            _content = new ScrollView(ScrollViewMode.Vertical);
            _content.style.flexGrow = 1f;
            Pad(_content.contentContainer, 14f, 16f);
            root.Add(_content);
            root.Add(BuildFooter());
            ShowTab(_tab);
            root.schedule.Execute(() => Refresh(false)).Every(RefreshMs);
        }

        private void OnFocus() => Refresh(false);

        private void OnHierarchyChange() => Refresh(false);

        private void OnSelectionChange() => Refresh(false);
        #endregion

        #region Frame
        private static VisualElement BuildHeader()
        {
            var header = new VisualElement();
            header.style.backgroundColor = new Color(0.11f, 0.14f, 0.22f);
            header.style.borderBottomWidth = 2f;
            header.style.borderBottomColor = Accent;
            header.style.flexShrink = 0f;
            Pad(header, 14f, 16f);

            var title = new Label("Fog Simulation");
            title.style.fontSize = 20f;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.color = Color.white;
            header.Add(title);

            var subtitle = new Label("Get the fog working in this project and scene.");
            subtitle.style.color = new Color(0.72f, 0.78f, 0.9f);
            subtitle.style.marginTop = 2f;
            subtitle.style.whiteSpace = WhiteSpace.Normal;
            header.Add(subtitle);
            return header;
        }

        private VisualElement BuildTabs()
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.flexShrink = 0f;
            row.style.borderBottomWidth = 1f;
            row.style.borderBottomColor = Line;
            row.style.paddingLeft = 10f;
            AddTab(row, Tab.Setup, "Setup");
            AddTab(row, Tab.Guide, "Guide");
            AddTab(row, Tab.Help, "Help");
            return row;
        }

        private void AddTab(VisualElement row, Tab tab, string text)
        {
            var button = new Button(() => ShowTab(tab)) { text = text };
            button.style.backgroundColor = Color.clear;
            Border(button, 0f, Color.clear, 0f);
            button.style.borderBottomWidth = 2f;
            button.style.marginLeft = 0f;
            button.style.marginRight = 4f;
            button.style.marginTop = 0f;
            button.style.marginBottom = 0f;
            Pad(button, 7f, 12f);
            _tabButtons[tab] = button;
            row.Add(button);
        }

        private static VisualElement BuildFooter()
        {
            var footer = new VisualElement();
            footer.style.flexDirection = FlexDirection.Row;
            footer.style.justifyContent = Justify.SpaceBetween;
            footer.style.alignItems = Align.Center;
            footer.style.flexShrink = 0f;
            footer.style.borderTopWidth = 1f;
            footer.style.borderTopColor = Line;
            Pad(footer, 6f, 12f);

            var toggle = new Toggle { text = "Open when the project starts", value = OpensEveryTime };
            toggle.RegisterValueChangedCallback(change => OpensEveryTime = change.newValue);
            footer.Add(toggle);
            footer.Add(new Button(FogSimulationEditorWindow.Open) { text = "Open Fog Settings" });
            return footer;
        }

        private void ShowTab(Tab tab)
        {
            _tab = tab;
            foreach (KeyValuePair<Tab, Button> pair in _tabButtons)
            {
                bool active = pair.Key == tab;
                pair.Value.style.borderBottomColor = active ? Accent : Color.clear;
                pair.Value.style.unityFontStyleAndWeight = active ? FontStyle.Bold : FontStyle.Normal;
            }

            _content.Clear();
            _content.scrollOffset = Vector2.zero;
            _steps.Clear();
            if (tab == Tab.Setup) BuildSetup();
            else if (tab == Tab.Guide) BuildGuide();
            else BuildHelp();
            Refresh(true);
        }
        #endregion

        #region SetupTab
        private void BuildSetup()
        {
            VisualElement summary = NewCard();
            summary.style.backgroundColor = AccentSoft;
            _headline = new Label();
            _headline.style.fontSize = 14f;
            _headline.style.unityFontStyleAndWeight = FontStyle.Bold;
            _headline.style.whiteSpace = WhiteSpace.Normal;
            summary.Add(_headline);
            _detail = NewText(string.Empty);
            summary.Add(_detail);

            var track = new VisualElement();
            track.style.height = 5f;
            track.style.marginTop = 8f;
            track.style.backgroundColor = Line;
            Round(track, 3f);
            _bar = new VisualElement();
            _bar.style.height = 5f;
            _bar.style.backgroundColor = Accent;
            Round(_bar, 3f);
            track.Add(_bar);
            summary.Add(track);

            _setUp = new Button(() => Run(FogSetupActions.SetUpEverything)) { text = "Set Up Everything" };
            _setUp.tooltip = "Does every step that needs no choice from you. You can undo the scene changes.";
            _setUp.style.height = 32f;
            _setUp.style.marginTop = 10f;
            _setUp.style.marginLeft = 0f;
            _setUp.style.marginRight = 0f;
            _setUp.style.unityFontStyleAndWeight = FontStyle.Bold;
            _setUp.style.backgroundColor = Accent;
            _setUp.style.color = Color.white;
            Round(_setUp, 5f);
            summary.Add(_setUp);
            _content.Add(summary);

            VisualElement project = NewSection("This project", "Only once per project.");
            AddStep(project, "Universal Render Pipeline", FogSetupActions.CheckPipeline, FogSetupActions.FixPipeline);
            AddStep(project, "Render Graph", FogSetupActions.CheckRenderGraph, FogSetupActions.FixRenderGraph);
            AddStep(project, "Fog in the renderer", FogSetupActions.CheckFeature, FogSetupActions.FixFeature);
            AddStep(project, "Ground tag", FogSetupActions.CheckTag, FogSetupActions.FixTag);
            AddStep(project, "Layer for objects the fog ignores", FogSetupActions.CheckLayer, FogSetupActions.FixLayer);

            VisualElement scene = NewSection("This scene", "Repeat it in each scene that has fog.");
            AddStep(scene, "Fog Controller", FogSetupActions.CheckController, FogSetupActions.FixController);
            AddStep(scene, "Player", FogSetupActions.CheckPlayer, FogSetupActions.FixPlayer);
            AddStep(scene, "Floor", FogSetupActions.CheckGround, FogSetupActions.FixGround);
            AddStep(scene, "Fog area", FogSetupActions.CheckArea, FogSetupActions.FixArea);
            AddStep(scene, "Walls", FogSetupActions.CheckWalls, FogSetupActions.FixWalls);
        }

        private VisualElement NewSection(string title, string note)
        {
            _content.Add(NewHeading(title));
            Label text = NewText(note);
            text.style.marginBottom = 6f;
            _content.Add(text);
            VisualElement card = NewCard();
            card.style.paddingTop = 2f;
            card.style.paddingBottom = 2f;
            _content.Add(card);
            return card;
        }

        private void AddStep(VisualElement parent, string title, Func<FogSetupResult> check, Action fix)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.paddingTop = 8f;
            row.style.paddingBottom = 8f;
            if (parent.childCount > 0)
            {
                row.style.borderTopWidth = 1f;
                row.style.borderTopColor = Line;
            }

            var icon = new Label();
            icon.style.width = 22f;
            icon.style.fontSize = 14f;
            icon.style.flexShrink = 0f;
            icon.style.unityFontStyleAndWeight = FontStyle.Bold;
            row.Add(icon);

            var texts = new VisualElement();
            texts.style.flexGrow = 1f;
            texts.style.flexShrink = 1f;
            texts.style.flexBasis = 0f;
            var name = new Label(title);
            name.style.unityFontStyleAndWeight = FontStyle.Bold;
            name.style.whiteSpace = WhiteSpace.Normal;
            texts.Add(name);
            Label message = NewText(string.Empty);
            texts.Add(message);
            row.Add(texts);

            var button = new Button(() => Run(fix));
            button.style.flexShrink = 0f;
            button.style.maxWidth = 170f;
            button.style.height = 24f;
            button.style.marginLeft = 10f;
            button.style.overflow = Overflow.Hidden;
            row.Add(button);
            parent.Add(row);
            _steps.Add(new Step { Title = title, Check = check, Fix = fix, Icon = icon, Message = message, Button = button });
        }

        private void Run(Action action)
        {
            EditorApplication.delayCall += () =>
            {
                action();
                if (this == null) return;
                Refresh(true);
                SceneView.RepaintAll();
            };
        }

        private void Refresh(bool force)
        {
            if (_steps.Count == 0 || _content == null) return;

            var results = new FogSetupResult[_steps.Count];
            _signature.Clear();
            for (int i = 0; i < results.Length; i++)
            {
                results[i] = _steps[i].Check();
                _signature.Append((int)results[i].State).Append(results[i].Message).Append('|').Append(results[i].Button).Append('|');
            }

            string signature = _signature.ToString();
            if (!force && signature == _shownSignature) return;
            _shownSignature = signature;

            int missing = 0;
            for (int i = 0; i < results.Length; i++)
            {
                if (results[i].State == FogSetupState.Missing) missing++;
                Show(_steps[i], results[i]);
            }

            bool ready = missing == 0;
            _headline.text = ready ? "The fog is ready" : missing == 1 ? "1 step left" : $"{missing} steps left";
            _detail.text = ready
                ? "Press Play and walk through it. Pick a look in Fog Settings, or read the Guide to add walls, doors and effects."
                : "Set up everything at once, or go step by step below.";
            _bar.style.width = Length.Percent(100f * (results.Length - missing) / results.Length);
            _setUp.style.display = ready ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private static void Show(Step step, FogSetupResult result)
        {
            bool done = result.State == FogSetupState.Done;
            bool missing = result.State == FogSetupState.Missing;
            step.Icon.text = done ? "\u2713" : missing ? "!" : "\u2022";
            step.Icon.style.color = done ? Good : missing ? Pending : Faint;
            step.Message.text = result.Message;
            step.Button.text = result.Button ?? string.Empty;
            step.Button.tooltip = result.Button ?? string.Empty;
            step.Button.style.display = result.Button != null ? DisplayStyle.Flex : DisplayStyle.None;
        }
        #endregion

        #region GuideTab
        private void BuildGuide()
        {
            for (int i = 0; i < FogSetupGuide.Topics.Length; i++)
            {
                FogSetupGuide.Topic topic = FogSetupGuide.Topics[i];
                VisualElement card = NewCard();
                var foldout = new Foldout { text = topic.Title, value = i == 0 };
                Label header = foldout.Q<Toggle>().Q<Label>();
                if (header != null) header.style.unityFontStyleAndWeight = FontStyle.Bold;

                Label summary = NewText(topic.Summary);
                summary.style.marginBottom = 4f;
                foldout.Add(summary);
                for (int s = 0; s < topic.Steps.Length; s++)
                    foldout.Add(NewNumbered(s + 1, topic.Steps[s]));
                card.Add(foldout);
                _content.Add(card);
            }
        }

        private static VisualElement NewNumbered(int number, string text)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.marginTop = 4f;
            var index = new Label(number.ToString());
            index.style.width = 18f;
            index.style.flexShrink = 0f;
            index.style.color = Accent;
            index.style.unityFontStyleAndWeight = FontStyle.Bold;
            row.Add(index);
            var body = new Label(text);
            body.style.whiteSpace = WhiteSpace.Normal;
            body.style.flexShrink = 1f;
            body.style.flexGrow = 1f;
            body.style.flexBasis = 0f;
            row.Add(body);
            return row;
        }
        #endregion

        #region HelpTab
        private void BuildHelp()
        {
            if (FogSetupActions.HasDemoScene)
                AddAction("Demo scene", "See the fog, the walls and the player working together.", "Open", () => Run(FogSetupActions.OpenDemoScene));
            AddAction("Fog settings", "Presets, zones, walls, light and every other option.", "Open", FogSimulationEditorWindow.Open);
            AddAction("Setup report", "Copies the state of each step and your Unity version, to paste in a support message.", "Copy", CopyReport);

            if (!FogSetupGuide.HasLinks) return;
            _content.Add(NewHeading("Online"));
            foreach (FogSetupGuide.Link link in FogSetupGuide.Links)
            {
                if (!link.IsReady) continue;
                string url = link.Url;
                AddAction(link.Label, link.Description, "Open", () => Application.OpenURL(url));
            }
        }

        private void AddAction(string title, string description, string label, Action action)
        {
            VisualElement card = NewCard();
            card.style.flexDirection = FlexDirection.Row;
            card.style.alignItems = Align.Center;
            var texts = new VisualElement();
            texts.style.flexGrow = 1f;
            texts.style.flexShrink = 1f;
            texts.style.flexBasis = 0f;
            var name = new Label(title);
            name.style.unityFontStyleAndWeight = FontStyle.Bold;
            texts.Add(name);
            texts.Add(NewText(description));
            card.Add(texts);
            var button = new Button(action) { text = label };
            button.style.height = 24f;
            button.style.width = 70f;
            button.style.flexShrink = 0f;
            button.style.marginLeft = 10f;
            card.Add(button);
            _content.Add(card);
        }

        private void CopyReport()
        {
            var report = new StringBuilder();
            report.AppendLine($"Unity {Application.unityVersion}, {SystemInfo.graphicsDeviceType}, {SystemInfo.graphicsDeviceName}");
            Append(report, "Universal Render Pipeline", FogSetupActions.CheckPipeline());
            Append(report, "Render Graph", FogSetupActions.CheckRenderGraph());
            Append(report, "Renderer", FogSetupActions.CheckFeature());
            Append(report, "Ground tag", FogSetupActions.CheckTag());
            Append(report, "Ignore layer", FogSetupActions.CheckLayer());
            Append(report, "Fog Controller", FogSetupActions.CheckController());
            Append(report, "Player", FogSetupActions.CheckPlayer());
            Append(report, "Floor", FogSetupActions.CheckGround());
            Append(report, "Fog area", FogSetupActions.CheckArea());
            Append(report, "Walls", FogSetupActions.CheckWalls());
            EditorGUIUtility.systemCopyBuffer = report.ToString();
            ShowNotification(new GUIContent("Report copied"));
        }

        private static void Append(StringBuilder report, string title, FogSetupResult result)
        {
            report.AppendLine($"{title}: {result.State}. {result.Message}");
        }
        #endregion

        #region Styles
        private static VisualElement NewCard()
        {
            var card = new VisualElement();
            card.style.backgroundColor = Card;
            card.style.marginBottom = 8f;
            Border(card, 1f, Line, 6f);
            Pad(card, 10f, 12f);
            return card;
        }

        private static Label NewHeading(string text)
        {
            var label = new Label(text);
            label.style.fontSize = 13f;
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            label.style.marginTop = 10f;
            label.style.marginBottom = 2f;
            return label;
        }

        private static Label NewText(string text)
        {
            var label = new Label(text);
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.color = Faint;
            return label;
        }

        private static void Pad(VisualElement element, float vertical, float horizontal)
        {
            element.style.paddingTop = vertical;
            element.style.paddingBottom = vertical;
            element.style.paddingLeft = horizontal;
            element.style.paddingRight = horizontal;
        }

        private static void Round(VisualElement element, float radius)
        {
            element.style.borderTopLeftRadius = radius;
            element.style.borderTopRightRadius = radius;
            element.style.borderBottomLeftRadius = radius;
            element.style.borderBottomRightRadius = radius;
        }

        private static void Border(VisualElement element, float width, Color color, float radius)
        {
            element.style.borderTopWidth = width;
            element.style.borderBottomWidth = width;
            element.style.borderLeftWidth = width;
            element.style.borderRightWidth = width;
            element.style.borderTopColor = color;
            element.style.borderBottomColor = color;
            element.style.borderLeftColor = color;
            element.style.borderRightColor = color;
            Round(element, radius);
        }
        #endregion
    }
}
