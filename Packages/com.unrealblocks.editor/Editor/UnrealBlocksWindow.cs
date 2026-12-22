using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace UnrealBlocks
{
    /// <summary>
    /// The Unreal Blocks editor window. Styled after Unreal Engine 5's Blueprint
    /// editor: a dark toolbar, Components and My Blueprint panels, graph, Details
    /// panel and status bar.
    /// </summary>
    public sealed class UnrealBlocksWindow : EditorWindow
    {
        public enum StatusKind
        {
            Ready,
            Success,
            Warning,
            Error,
            Busy
        }

        private const string SessionGraphKey = "UnrealBlocks.CurrentGraphPath";
        private const string PrefLastGraphKey = "UnrealBlocks.LastGraph";
        private const string PrefWindowSizedKey = "UnrealBlocks.WindowSized";
        private const float PaletteWidth = 388f;
        private const float PaletteHeight = 486f;

        private static readonly string[] VariableTypeNames = { "Boolean", "Integer", "Float", "String", "Vector", "Rotator", "Color", "Actor" };
        private static readonly BlueprintPinType[] VariableTypes =
        {
            BlueprintPinType.Bool, BlueprintPinType.Integer, BlueprintPinType.Float, BlueprintPinType.String,
            BlueprintPinType.Vector, BlueprintPinType.Rotator, BlueprintPinType.Color, BlueprintPinType.Actor
        };

        private BlueprintGraph _graph;
        private BlueprintGraphView _graphView;
        private string _graphPath = string.Empty;
        private string _graphAssetName = string.Empty;
        private Vector2 _pan = new Vector2(50f, 70f);
        private float _zoom = 1f;

        private VisualElement _root;
        private VisualElement _center;
        private VisualElement _banner;
        private Label _bannerText;
        private VisualElement _palette;
        private VisualElement _paletteList;
        private ScrollView _paletteScroll;
        private TextField _paletteSearch;
        private bool _paletteOpen;
        private bool _paletteUseCascade;
        private Vector2 _paletteSpawnVirtual;
        private int _spawnCascade;
        private string _paletteFirstType;

        private VisualElement _componentsList;
        private VisualElement _blueprintList;
        private ScrollView _componentsScroll;
        private ScrollView _blueprintScroll;
        private TextField _nodeSearch;

        private Label _targetActorLabel;
        private Label _targetHintLabel;
        private VisualElement _targetDot;

        private VisualElement _inspectorContent;
        private ScrollView _inspectorScroll;

        private Label _tabTitle;
        private Label _statusText;
        private Label _statusRight;
        private VisualElement _statusDot;
        private Button _addNodeButton;

        private bool _built;
        private bool _buildingInspector;
        private StatusKind _statusKind = StatusKind.Ready;
        private string _statusMessage = string.Empty;
        private double _statusExpireTime = -1;

        private bool _hasPendingFinish;
        private string _pendingFinishMessage = string.Empty;
        private bool _pendingFinishSuccess;
        private string _pendingFinishGraphPath = string.Empty;

        public static UnrealBlocksWindow OpenWindow()
        {
            UnrealBlocksWindow window = GetWindow<UnrealBlocksWindow>();
            float scale = Mathf.Max(1f, EditorGUIUtility.pixelsPerPoint);
            float screenWidth = Display.main.systemWidth > 0 ? Display.main.systemWidth / scale : 1440f;
            float screenHeight = Display.main.systemHeight > 0 ? Display.main.systemHeight / scale : 900f;
            float width = Mathf.Min(1360f, Mathf.Max(1180f, screenWidth - 24f));
            float height = Mathf.Min(840f, Mathf.Max(680f, screenHeight - 84f));
            window.minSize = new Vector2(1120f, 680f);
            window.titleContent = new GUIContent("Unreal Blocks");

            if (!EditorPrefs.GetBool(PrefWindowSizedKey, false))
            {
                window.position = new Rect(24f, 28f, width, height);
                EditorPrefs.SetBool(PrefWindowSizedKey, true);
            }
            else
            {
                Rect current = window.position;
                if (current.width > width + 1f || current.height > height + 1f)
                {
                    float clampedWidth = Mathf.Min(current.width, width);
                    float clampedHeight = Mathf.Min(current.height, height);
                    window.position = new Rect(Mathf.Min(current.x, 24f), Mathf.Min(current.y, 28f), clampedWidth, clampedHeight);
                }
            }

            window.Show();
            window.Focus();
            return window;
        }

        private void OnEnable()
        {
            minSize = new Vector2(1120f, 680f);
            EditorApplication.update += OnEditorUpdate;
            Undo.undoRedoPerformed += OnUndoRedoPerformed;
        }

        private void OnDisable()
        {
            EditorApplication.update -= OnEditorUpdate;
            Undo.undoRedoPerformed -= OnUndoRedoPerformed;
            SaveViewState();
        }

        private void CreateGUI()
        {
            VisualElement root = rootVisualElement;
            root.Clear();
            root.style.marginLeft = 0f;
            root.style.marginRight = 0f;
            root.style.marginTop = 0f;
            root.style.marginBottom = 0f;
            root.style.paddingLeft = 0f;
            root.style.paddingRight = 0f;
            root.style.paddingTop = 0f;
            root.style.paddingBottom = 0f;

            StyleSheet sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(BlueprintTheme.PackagePath + "/Editor/Styles/UnrealBlocks.uss");
            if (sheet != null)
            {
                root.styleSheets.Add(sheet);
            }

            _root = new VisualElement();
            _root.AddToClassList("ub-root");
            root.Add(_root);

            BuildToolbar();
            BuildBody();
            BuildStatusBar();
            BuildBanner();
            BuildPalette();

            _root.RegisterCallback<KeyDownEvent>(OnKeyDown);
            _root.RegisterCallback<PointerDownEvent>(OnRootPointerDown, TrickleDown.TrickleDown);

            _built = true;
            RestoreCurrentGraph();

            if (_hasPendingFinish)
            {
                _hasPendingFinish = false;
                OnCompileFinished(_pendingFinishMessage, _pendingFinishSuccess, _pendingFinishGraphPath);
            }
        }

        // --------------------------------------------------------------- Toolbar

        private void BuildToolbar()
        {
            VisualElement bar = new VisualElement();
            bar.AddToClassList("ub-topbar");
            _root.Add(bar);

            VisualElement brand = BlueprintUi.Row("ub-brand");
            brand.Add(BlueprintUi.Icon("brand", 36f, "ub-brand-logo"));

            VisualElement brandText = new VisualElement();
            brandText.style.flexDirection = FlexDirection.Column;
            brandText.style.justifyContent = Justify.Center;
            VisualElement titleRow = BlueprintUi.Row();
            titleRow.style.alignItems = Align.Center;
            titleRow.Add(BlueprintUi.Label("UNREAL", "ub-brand-title"));
            Label blocks = BlueprintUi.Label("BLOCKS", "ub-brand-accent");
            blocks.style.marginLeft = 4f;
            titleRow.Add(blocks);
            titleRow.Add(BlueprintUi.Label("PRO", "ub-pro-pill"));
            brandText.Add(titleRow);
            brandText.Add(BlueprintUi.Label("FOR UNITY", "ub-brand-sub"));
            brand.Add(brandText);
            bar.Add(brand);

            VisualElement divider = new VisualElement();
            divider.AddToClassList("ub-divider-v");
            bar.Add(divider);

            VisualElement tab = BlueprintUi.Row("ub-graph-tab");
            tab.Add(BlueprintUi.Icon("sequence", 15f));
            _tabTitle = BlueprintUi.Label("No Blueprint open", "ub-tab-title");
            tab.Add(_tabTitle);
            bar.Add(tab);

            VisualElement spacer = new VisualElement();
            spacer.AddToClassList("ub-spacer");
            bar.Add(spacer);

            _addNodeButton = BlueprintUi.Button("+  Add Node", "ub-btn", ShowNodePaletteAtCenter);
            _addNodeButton.tooltip = "Add a node to the graph. You can also right-click on empty graph space.";
            bar.Add(_addNodeButton);

            Button saveButton = BlueprintUi.Button("Save", "ub-btn", () => SaveGraph());
            saveButton.tooltip = "Save this Blueprint asset (Ctrl+S).";
            bar.Add(saveButton);

            Button compileButton = BlueprintUi.Button("Compile", "ub-btn ub-btn-primary", CompileGraph);
            compileButton.tooltip = "Compile this Blueprint to C# and attach it to the target GameObject (F7).";
            compileButton.style.minWidth = 88f;
            bar.Add(compileButton);

            Button fitButton = BlueprintUi.Button("Fit", "ub-btn ub-btn-ghost", () => _graphView.ZoomToFit());
            fitButton.tooltip = "Zoom to fit all nodes.";
            bar.Add(fitButton);

            Button helpButton = BlueprintUi.IconButton("Help and quick start", "?", "ub-btn ub-help-btn", ShowHelpDialog);
            bar.Add(helpButton);
        }

        // ------------------------------------------------------------------ Body

        private void BuildBody()
        {
            VisualElement body = BlueprintUi.Row("ub-body");
            _root.Add(body);

            body.Add(BuildLeftPanel());

            _center = new VisualElement();
            _center.AddToClassList("ub-center");
            _center.Add(BuildGraphTabs());
            _graphView = new BlueprintGraphView(this);
            _center.Add(_graphView);
            body.Add(_center);

            body.Add(BuildRightPanel());
        }

        private VisualElement BuildGraphTabs()
        {
            VisualElement tabs = BlueprintUi.Row("ub-graph-tabs");
            VisualElement active = BlueprintUi.Row("ub-graph-tab-active");
            active.Add(BlueprintUi.Icon("sequence", 14f));
            Label label = BlueprintUi.Label("Event Graph", "ub-graph-tab-label");
            active.Add(label);
            tabs.Add(active);
            VisualElement spacer = new VisualElement();
            spacer.AddToClassList("ub-spacer");
            tabs.Add(spacer);
            tabs.Add(BlueprintUi.Label("BLUEPRINT GRAPH", "ub-graph-kind"));
            return tabs;
        }

        private VisualElement BuildLeftPanel()
        {
            VisualElement panel = new VisualElement();
            panel.AddToClassList("ub-panel");

            panel.Add(BuildSectionHeader("Components", null, null));
            _componentsScroll = new ScrollView(ScrollViewMode.Vertical);
            _componentsScroll.AddToClassList("ub-left-scroll");
            _componentsScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            _componentsScroll.style.height = 196f;
            _componentsList = new VisualElement();
            _componentsScroll.Add(_componentsList);
            panel.Add(_componentsScroll);

            panel.Add(BuildSectionHeader("My Blueprint", "Add a variable", AddVariable));
            _nodeSearch = new TextField();
            _nodeSearch.AddToClassList("ub-search");
            _nodeSearch.textEdition.placeholder = "Search variables and events";
            _nodeSearch.RegisterCallback<ChangeEvent<string>>(evt => RefreshBlueprintList());
            panel.Add(_nodeSearch);

            _blueprintScroll = new ScrollView(ScrollViewMode.Vertical);
            _blueprintScroll.AddToClassList("ub-left-scroll");
            _blueprintScroll.AddToClassList("ub-blueprint-scroll");
            _blueprintScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            _blueprintScroll.style.flexGrow = 1f;
            _blueprintList = new VisualElement();
            _blueprintScroll.Add(_blueprintList);
            panel.Add(_blueprintScroll);

            VisualElement footer = new VisualElement();
            footer.AddToClassList("ub-sidebar-footer");
            footer.Add(BlueprintUi.Label("TARGET GAME OBJECT", "ub-footer-title"));

            VisualElement actorRow = BlueprintUi.Row();
            actorRow.style.alignItems = Align.Center;
            actorRow.style.marginTop = 4f;
            _targetDot = new VisualElement();
            _targetDot.AddToClassList("ub-pin-dot");
            _targetDot.style.marginRight = 6f;
            actorRow.Add(_targetDot);
            _targetActorLabel = BlueprintUi.Label("None", "ub-footer-value");
            actorRow.Add(_targetActorLabel);
            footer.Add(actorRow);

            _targetHintLabel = BlueprintUi.Label(string.Empty, "ub-footer-hint");
            footer.Add(_targetHintLabel);

            Button useSelected = BlueprintUi.Button("Use Selected GameObject", "ub-btn ub-btn-small ub-footer-btn", UseSelectedGameObject);
            useSelected.tooltip = "Use the GameObject selected in the Hierarchy as the owner of this Blueprint.";
            footer.Add(useSelected);
            panel.Add(footer);

            return panel;
        }

        private static VisualElement BuildSectionHeader(string title, string addTooltip, Action addAction)
        {
            VisualElement header = BlueprintUi.Row("ub-section-header");
            Label arrow = BlueprintUi.Label("\u25BE", "ub-section-caret");
            header.Add(arrow);
            Label titleLabel = BlueprintUi.Label(title, "ub-section-title");
            header.Add(titleLabel);
            if (addAction != null)
            {
                Button add = BlueprintUi.IconButton(addTooltip, "+", "ub-add-btn", addAction);
                header.Add(add);
            }

            return header;
        }

        private VisualElement BuildRightPanel()
        {
            VisualElement panel = new VisualElement();
            panel.AddToClassList("ub-panel");
            panel.AddToClassList("ub-panel-right");

            VisualElement header = BlueprintUi.Row("ub-details-header");
            header.Add(BlueprintUi.Label("Details", "ub-details-title"));
            VisualElement spacer = new VisualElement();
            spacer.AddToClassList("ub-spacer");
            header.Add(spacer);
            header.Add(BlueprintUi.Label("LIVE", "ub-live-pill"));
            panel.Add(header);

            _inspectorScroll = new ScrollView(ScrollViewMode.Vertical);
            _inspectorScroll.AddToClassList("ub-inspector-scroll");
            _inspectorScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            _inspectorContent = new VisualElement();
            _inspectorContent.AddToClassList("ub-inspector");
            _inspectorScroll.Add(_inspectorContent);
            panel.Add(_inspectorScroll);

            return panel;
        }

        private void BuildStatusBar()
        {
            VisualElement bar = BlueprintUi.Row("ub-statusbar");
            _statusDot = new VisualElement();
            _statusDot.AddToClassList("ub-status-dot");
            bar.Add(_statusDot);
            _statusText = BlueprintUi.Label(string.Empty, "ub-status-text");
            bar.Add(_statusText);
            VisualElement spacer = new VisualElement();
            spacer.AddToClassList("ub-spacer");
            bar.Add(spacer);
            _statusRight = BlueprintUi.Label(string.Empty, "ub-status-text ub-status-right");
            bar.Add(_statusRight);
            _root.Add(bar);
            UpdateStatusBar();
        }

        private void BuildBanner()
        {
            _banner = new VisualElement { pickingMode = PickingMode.Ignore };
            _banner.AddToClassList("ub-banner");
            VisualElement card = BlueprintUi.Row("ub-banner-card");
            card.pickingMode = PickingMode.Ignore;
            Label icon = BlueprintUi.Label("!", "ub-banner-icon");
            icon.pickingMode = PickingMode.Ignore;
            card.Add(icon);
            _bannerText = BlueprintUi.Label(string.Empty, "ub-banner-text");
            _bannerText.pickingMode = PickingMode.Ignore;
            card.Add(_bannerText);
            _banner.Add(card);
            _banner.style.display = DisplayStyle.None;
            _root.Add(_banner);
        }

        private void BuildPalette()
        {
            _palette = new VisualElement();
            _palette.AddToClassList("ub-palette");
            _palette.style.display = DisplayStyle.None;

            VisualElement header = BlueprintUi.Row("ub-palette-header");
            header.Add(BlueprintUi.Label("Add Node", "ub-palette-heading"));
            VisualElement spacer = new VisualElement();
            spacer.AddToClassList("ub-spacer");
            header.Add(spacer);
            header.Add(BlueprintUi.Label("Unreal Blocks Library", "ub-palette-subtitle"));
            _palette.Add(header);

            _paletteSearch = new TextField();
            _paletteSearch.AddToClassList("ub-search");
            _paletteSearch.AddToClassList("ub-palette-search");
            _paletteSearch.textEdition.placeholder = "Search nodes, for example: delay, branch, print";
            _paletteSearch.RegisterCallback<ChangeEvent<string>>(evt => RebuildPaletteList(evt.newValue));
            _paletteSearch.RegisterCallback<KeyDownEvent>(OnPaletteKeyDown, TrickleDown.TrickleDown);
            _palette.Add(_paletteSearch);

            _paletteScroll = new ScrollView(ScrollViewMode.Vertical);
            _paletteScroll.AddToClassList("ub-palette-scroll");
            _paletteScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            _paletteList = new VisualElement();
            _paletteScroll.Add(_paletteList);
            _palette.Add(_paletteScroll);

            _root.Add(_palette);
        }

        // ------------------------------------------------------------ Graph load

        private void RestoreCurrentGraph()
        {
            string path = SessionState.GetString(SessionGraphKey, string.Empty);
            if (string.IsNullOrEmpty(path) || AssetDatabase.LoadAssetAtPath<BlueprintGraph>(path) == null)
            {
                path = EditorPrefs.GetString(PrefLastGraphKey, string.Empty);
            }

            if (!string.IsNullOrEmpty(path) && AssetDatabase.LoadAssetAtPath<BlueprintGraph>(path) != null)
            {
                LoadGraphByPath(path, true, false);
                return;
            }

            string[] guids = AssetDatabase.FindAssets("t:BlueprintGraph");
            for (int i = 0; i < guids.Length; i++)
            {
                string candidate = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (AssetDatabase.LoadAssetAtPath<BlueprintGraph>(candidate) != null)
                {
                    LoadGraphByPath(candidate, true, false);
                    return;
                }
            }

            ShowWelcomeState();
        }

        private void ShowWelcomeState()
        {
            _graph = null;
            _graphPath = string.Empty;
            _graphAssetName = string.Empty;
            SessionState.EraseString(SessionGraphKey);
            ClosePalette();
            HideBanner();
            _graphView.ShowWelcome();
            UpdateTabTitle();
            RefreshBlueprintPanel();
            RefreshComponentsPanel();
            RefreshInspector();
            SetStatus(string.Empty, StatusKind.Ready);
        }

        private bool LoadGraphByPath(string path, bool fitIfNoSavedView, bool announce)
        {
            BlueprintGraph graph = AssetDatabase.LoadAssetAtPath<BlueprintGraph>(path);
            if (graph == null)
            {
                SetStatus("Could not open the Blueprint asset. It may have been deleted or moved.", StatusKind.Error);
                return false;
            }

            SaveViewState();

            _graph = graph;
            _graphPath = path;
            _graphAssetName = Path.GetFileNameWithoutExtension(path);
            graph.dirty = false;

            SessionState.SetString(SessionGraphKey, path);
            EditorPrefs.SetString(PrefLastGraphKey, path);

            bool hadSavedView = LoadViewState(path, out _pan, out _zoom);
            if (!hadSavedView)
            {
                _pan = new Vector2(56f, 84f);
                _zoom = 1f;
            }

            ClosePalette();
            HideBanner();
            _graphView.LoadGraph(_graph, _pan, _zoom);
            UpdateTabTitle();
            RefreshBlueprintPanel();
            RefreshComponentsPanel();
            RefreshInspector();

            if (fitIfNoSavedView && !hadSavedView)
            {
                _root.schedule.Execute(FitAfterLoad).StartingIn(60);
            }

            if (announce)
            {
                SetStatus("Opened " + _graphAssetName + ".", StatusKind.Success);
            }
            else
            {
                SetStatus(string.Empty, StatusKind.Ready);
            }

            return true;
        }

        private void FitAfterLoad()
        {
            if (_graph != null && _graphView != null)
            {
                _graphView.ZoomToFit();
            }
        }

        private string ViewKey(string graphPath, string suffix)
        {
            string guid = AssetDatabase.AssetPathToGUID(graphPath);
            if (string.IsNullOrEmpty(guid))
            {
                guid = graphPath.GetHashCode().ToString("X8");
            }

            return "UnrealBlocks.View." + guid + "." + suffix;
        }

        private bool LoadViewState(string path, out Vector2 pan, out float zoom)
        {
            string key = ViewKey(path, "z");
            if (!EditorPrefs.HasKey(key))
            {
                pan = new Vector2(50f, 70f);
                zoom = 1f;
                return false;
            }

            pan = new Vector2(EditorPrefs.GetFloat(ViewKey(path, "x"), 50f), EditorPrefs.GetFloat(ViewKey(path, "y"), 70f));
            zoom = Mathf.Clamp(EditorPrefs.GetFloat(key, 1f), BlueprintGraphView.MinZoom, BlueprintGraphView.MaxZoom);
            return true;
        }

        private void SaveViewState()
        {
            if (_graph == null || string.IsNullOrEmpty(_graphPath))
            {
                return;
            }

            EditorPrefs.SetFloat(ViewKey(_graphPath, "x"), _pan.x);
            EditorPrefs.SetFloat(ViewKey(_graphPath, "y"), _pan.y);
            EditorPrefs.SetFloat(ViewKey(_graphPath, "z"), _zoom);
        }

        public void OnViewChanged(Vector2 pan, float zoom)
        {
            _pan = pan;
            _zoom = zoom;
            UpdateStatusBar();
        }

        // ---------------------------------------------------------- Graph commands

        public void CreateStarterGraph()
        {
            CreateGraphInternal(true);
        }

        public void CreateEmptyGraph()
        {
            CreateGraphInternal(false);
        }

        private void CreateGraphInternal(bool starter)
        {
            BlueprintCompiler.EnsureAssetFolder("Assets/UnrealBlocks/Blueprints");
            string baseName = starter ? "StarterBlueprint" : "NewBlueprint";
            string path = AssetDatabase.GenerateUniqueAssetPath("Assets/UnrealBlocks/Blueprints/" + baseName + ".asset");

            BlueprintGraph graph = ScriptableObject.CreateInstance<BlueprintGraph>();
            graph.graphName = "Event Graph";
            graph.className = string.Empty;
            graph.targetActor = Selection.activeGameObject != null && Selection.activeGameObject.scene.IsValid() ? Selection.activeGameObject : null;

            if (starter)
            {
                PopulateStarterGraph(graph);
            }

            AssetDatabase.CreateAsset(graph, path);
            Undo.RegisterCreatedObjectUndo(graph, "Create " + (starter ? "Starter Blueprint" : "Blueprint"));
            EditorUtility.SetDirty(graph);
            AssetDatabase.SaveAssets();

            if (LoadGraphByPath(path, true, false))
            {
                if (starter)
                {
                    SetStatus("Starter Blueprint created. Press Compile, then Play.", StatusKind.Success);
                }
                else
                {
                    SetStatus("New Blueprint created. Add nodes from + Add Node.", StatusKind.Success);
                }
            }
        }

        private static void PopulateStarterGraph(BlueprintGraph graph)
        {
            graph.nodes.Clear();
            graph.edges.Clear();

            BlueprintNode beginPlay = graph.AddNode(BlueprintNodeCatalog.EventBeginPlay, new Vector2(20f, 30f));
            BlueprintNode printHello = graph.AddNode(BlueprintNodeCatalog.PrintString, new Vector2(272f, 30f));
            BlueprintNode delay = graph.AddNode(BlueprintNodeCatalog.Delay, new Vector2(20f, 270f));
            BlueprintNode printDone = graph.AddNode(BlueprintNodeCatalog.PrintString, new Vector2(272f, 270f));

            BlueprintPin helloText = printHello.GetPin("string");
            helloText.defaultValue = "Hello from Unreal Blocks!";
            printHello.GetPin("duration").defaultValue = "2.5";

            delay.GetPin("duration").defaultValue = "1.0";

            printDone.GetPin("string").defaultValue = "Delay complete. Your Blueprint is running.";
            printDone.GetPin("color").defaultValue = "#90E24C";
            printDone.GetPin("duration").defaultValue = "3.0";

            string error;
            graph.TryConnect(beginPlay.id, "then", printHello.id, "exec", out error);
            graph.TryConnect(printHello.id, "then", delay.id, "exec", out error);
            graph.TryConnect(delay.id, "completed", printDone.id, "exec", out error);
            graph.dirty = true;
        }

        public void OpenGraphFromDisk()
        {
            string[] guids = AssetDatabase.FindAssets("t:BlueprintGraph");
            if (guids.Length == 0)
            {
                SetStatus("No Blueprint assets found in this project. Create one first.", StatusKind.Warning);
                return;
            }

            GenericMenu menu = new GenericMenu();
            for (int i = 0; i < guids.Length; i++)
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (AssetDatabase.LoadAssetAtPath<BlueprintGraph>(assetPath) == null)
                {
                    continue;
                }

                string localPath = assetPath;
                string display = assetPath.StartsWith("Assets/") ? assetPath.Substring("Assets/".Length) : assetPath;
                menu.AddItem(new GUIContent(display), assetPath == _graphPath, () => LoadGraphByPath(localPath, true, true));
            }

            menu.ShowAsContext();
        }

        public bool SaveGraph()
        {
            if (_graph == null)
            {
                SetStatus("There is no Blueprint to save. Create or open one first.", StatusKind.Warning);
                return false;
            }

            _graph.dirty = false;
            EditorUtility.SetDirty(_graph);
            AssetDatabase.SaveAssets();
            SaveViewState();
            UpdateTabTitle();
            SetStatus("Blueprint saved.", StatusKind.Success);
            return true;
        }

        public void CompileGraph()
        {
            if (_graph == null)
            {
                SetStatus("Create or open a Blueprint before compiling.", StatusKind.Warning);
                return;
            }

            ClosePalette();
            SaveViewState();

            BlueprintCompileReport report = BlueprintCompiler.Compile(_graph);
            if (!report.Success)
            {
                UpdateTabTitle();
                SetStatus(report.Summary, StatusKind.Error);
                ShowCompileErrors(report);
                if (report.Errors.Count > 0)
                {
                    ShowBanner(report.Errors[0]);
                }

                return;
            }

            HideBanner();
            UpdateTabTitle();
            SetStatus("Compiling " + report.ClassName + " to C#...", StatusKind.Busy);
            bool attach = _graph.targetActor != null;
            BlueprintEditorScheduler.QueueCompileFinish(_graphPath, report.ClassName, report.Summary + " Press Play to run it.", attach);
            // If the generated code did not change, Unity does not reload the domain.
            // The scheduler still runs and attaches the component on the next editor tick.
            if (!report.DidWrite)
            {
                _graph.dirty = false;
                UpdateTabTitle();
            }
        }

        public void OnCompileFinished(string message, bool success, string graphPath)
        {
            if (!_built)
            {
                _hasPendingFinish = true;
                _pendingFinishMessage = message;
                _pendingFinishSuccess = success;
                _pendingFinishGraphPath = graphPath;
                return;
            }

            SetStatus(message, success ? StatusKind.Success : StatusKind.Error);
            if (_graph != null && graphPath == _graphPath)
            {
                _graph.dirty = false;
                UpdateTabTitle();
                RefreshComponentsPanel();
                RefreshInspector();
                _graphView.RefreshPinConnections();
            }

            if (!success)
            {
                ShowBanner(message);
            }
            else
            {
                HideBanner();
            }
        }

        private void ShowCompileErrors(BlueprintCompileReport report)
        {
            _buildingInspector = true;
            _inspectorContent.Clear();
            _inspectorScroll.scrollOffset = Vector2.zero;

            _inspectorContent.Add(BlueprintUi.Label("Compile Failed", "ub-inspector-title ub-error-title"));
            _inspectorContent.Add(BlueprintUi.Label(report.Errors.Count + (report.Errors.Count == 1 ? " error needs attention before this Blueprint can run." : " errors need attention before this Blueprint can run."), "ub-inspector-subtitle"));

            for (int i = 0; i < report.Errors.Count; i++)
            {
                VisualElement box = new VisualElement();
                box.AddToClassList("ub-error-box");
                box.Add(BlueprintUi.Label((i + 1).ToString() + ".  " + report.Errors[i], "ub-error-text"));
                _inspectorContent.Add(box);
            }

            AddInspectorButton(_inspectorContent, "Back to Details", "ub-btn", RefreshInspector);
            _inspectorContent.Add(BlueprintUi.Label("Fix the items above, then press Compile again. The error banner clears when you edit the graph.", "ub-inspector-note"));
            _buildingInspector = false;
        }

        private void ShowBanner(string text)
        {
            if (_bannerText == null)
            {
                return;
            }

            _bannerText.text = text;
            _banner.style.display = DisplayStyle.Flex;
        }

        private void HideBanner()
        {
            if (_banner != null)
            {
                _banner.style.display = DisplayStyle.None;
            }
        }

        // -------------------------------------------------------- Window events

        public void BeginUndo(string label)
        {
            if (_graph != null)
            {
                Undo.RegisterCompleteObjectUndo(_graph, "Unreal Blocks - " + label);
            }
        }

        public void OnGraphEdited(string status)
        {
            if (_graph != null)
            {
                _graph.dirty = true;
            }

            HideBanner();
            UpdateTabTitle();
            if (!string.IsNullOrEmpty(status))
            {
                SetStatus(status, StatusKind.Success);
            }
        }

        public void OnGraphStructureChanged(string status)
        {
            if (_graph != null)
            {
                _graph.dirty = true;
            }

            HideBanner();
            UpdateTabTitle();
            RefreshBlueprintPanel();
            RefreshComponentsPanel();
            RefreshInspector();
            if (!string.IsNullOrEmpty(status))
            {
                SetStatus(status, StatusKind.Success);
            }
        }

        public void OnSelectionChanged()
        {
            RefreshBlueprintPanel();
            RefreshInspector();
        }

        private void OnUndoRedoPerformed()
        {
            if (_graph == null || _graphView == null)
            {
                return;
            }

            _graph.dirty = true;
            _graphView.LoadGraph(_graph, _pan, _zoom);
            UpdateTabTitle();
            RefreshBlueprintPanel();
            RefreshComponentsPanel();
            RefreshInspector();
            SetStatus("Undo / Redo applied.", StatusKind.Success);
        }

        private void OnRootPointerDown(PointerDownEvent evt)
        {
            if (!_paletteOpen)
            {
                return;
            }

            Vector2 point = new Vector2(evt.position.x, evt.position.y);
            if (!_palette.worldBound.Contains(point))
            {
                ClosePalette();
            }
        }

        private bool IsTextInputFocused()
        {
            if (_root == null)
            {
                return false;
            }

            VisualElement focused = _root.focusController != null ? _root.focusController.focusedElement as VisualElement : null;
            if (focused == null)
            {
                return false;
            }

            string typeName = focused.GetType().Name;
            return typeName.IndexOf("Text", StringComparison.OrdinalIgnoreCase) >= 0
                || focused.ClassListContains("unity-base-text-field__input")
                || focused.ClassListContains("unity-text-element");
        }

        private void OnKeyDown(KeyDownEvent evt)
        {
            if (_graph == null)
            {
                if (evt.keyCode == KeyCode.Escape && _paletteOpen)
                {
                    ClosePalette();
                    evt.StopPropagation();
                }

                return;
            }

            if (IsTextInputFocused())
            {
                return;
            }

            if (evt.keyCode == KeyCode.F7)
            {
                CompileGraph();
                evt.StopPropagation();
                
            }
            else if (evt.keyCode == KeyCode.S && (evt.ctrlKey || evt.commandKey))
            {
                SaveGraph();
                evt.StopPropagation();
                
            }
            else if (evt.keyCode == KeyCode.Delete || evt.keyCode == KeyCode.Backspace)
            {
                if (_graphView.SelectedNodeId != null || _graphView.SelectedEdgeId != null)
                {
                    _graphView.DeleteSelection();
                    evt.StopPropagation();
                    
                }
                else if (_graphView.SelectedVariableId != null)
                {
                    BlueprintVariable variable = _graph.FindVariable(_graphView.SelectedVariableId);
                    if (variable != null)
                    {
                        DeleteVariable(variable);
                        evt.StopPropagation();
                        
                    }
                }
            }
            else if (evt.keyCode == KeyCode.Escape)
            {
                if (_paletteOpen)
                {
                    ClosePalette();
                }
                else
                {
                    _graphView.ClearSelection();
                }

                evt.StopPropagation();
            }
        }

        private void ShowHelpDialog()
        {
            EditorUtility.DisplayDialog(
                "Unreal Blocks for Unity",
                "QUICK START\n\n" +
                "1. Press + Add Node (or right-click empty graph space).\n" +
                "2. Click a node to add it. Its values can be edited inside the node.\n" +
                "3. Drag from a pin on the right of a node to a matching pin on the left of another node.\n" +
                "4. Press Compile (F7).\n" +
                "5. Press Play.\n\n" +
                "NAVIGATION\n\n" +
                "Right mouse drag: pan the graph.\n" +
                "Mouse wheel: zoom.\n" +
                "Delete: remove the selected node or wire.\n" +
                "Drag a node header: move the node.\n\n" +
                "TARGET GAME OBJECT\n\n" +
                "Select an object in the Hierarchy, then click 'Use Selected GameObject' in My Blueprint. Compile & Apply adds the generated component to that object. You can also add it by hand from Add Component > Unreal Blocks > Generated.",
                "Got it");
        }

        // -------------------------------------------------------- Status bar

        private void OnEditorUpdate()
        {
            if (_statusKind != StatusKind.Ready && _statusKind != StatusKind.Error && _statusExpireTime > 0 && EditorApplication.timeSinceStartup > _statusExpireTime)
            {
                _statusKind = StatusKind.Ready;
                _statusMessage = string.Empty;
                _statusExpireTime = -1;
                UpdateStatusBar();
            }
        }

        public void SetStatus(string message, StatusKind kind)
        {
            _statusMessage = message ?? string.Empty;
            _statusKind = kind;
            double now = EditorApplication.timeSinceStartup;
            if (kind == StatusKind.Success || kind == StatusKind.Warning)
            {
                _statusExpireTime = now + 5.0;
            }
            else if (kind == StatusKind.Busy)
            {
                _statusExpireTime = now + 20.0;
            }
            else
            {
                _statusExpireTime = -1;
            }

            UpdateStatusBar();
        }

        private void UpdateStatusBar()
        {
            if (_statusText == null)
            {
                return;
            }

            Color color;
            string prefix;
            switch (_statusKind)
            {
                case StatusKind.Success:
                    color = BlueprintTheme.Success;
                    prefix = "Done";
                    break;
                case StatusKind.Warning:
                    color = BlueprintTheme.Accent;
                    prefix = "Note";
                    break;
                case StatusKind.Error:
                    color = BlueprintTheme.Error;
                    prefix = "Error";
                    break;
                case StatusKind.Busy:
                    color = BlueprintTheme.AccentBlue;
                    prefix = "Working";
                    break;
                default:
                    color = BlueprintTheme.Hex("#7F8794");
                    prefix = string.Empty;
                    break;
            }

            _statusDot.style.backgroundColor = color;
            _statusText.style.color = _statusKind == StatusKind.Ready ? BlueprintTheme.TextSecondary : color;
            _statusText.text = _statusKind == StatusKind.Ready
                ? "Unreal Blocks 1.0.0   \u2022   Ready"
                : prefix + "   \u2022   " + _statusMessage;
            _statusRight.text = _graph != null
                ? "Zoom " + Mathf.RoundToInt(_zoom * 100f) + "%   \u2022   " + _graphAssetName + "   \u2022   No code required"
                : "Unreal Blocks for Unity   \u2022   UE5 style";
        }

        private void UpdateTabTitle()
        {
            if (_tabTitle == null)
            {
                return;
            }

            if (_graph == null)
            {
                _tabTitle.text = "No Blueprint open";
                titleContent = new GUIContent("Unreal Blocks");
                return;
            }

            _tabTitle.text = _graphAssetName + (_graph.dirty ? " *" : string.Empty);
            titleContent = new GUIContent("Unreal Blocks - " + _graphAssetName + (_graph.dirty ? " *" : string.Empty));
            UpdateStatusBar();
        }

        // ------------------------------------------------------ Left: components

        private void RefreshComponentsPanel()
        {
            if (_componentsList == null)
            {
                return;
            }

            _componentsList.Clear();
            RefreshTargetFooter();

            if (_graph == null)
            {
                _componentsList.Add(BlueprintUi.Label("Open a Blueprint to see its components.", "ub-empty-list"));
                return;
            }

            GameObject actor = _graph.targetActor;
            if (actor == null)
            {
                _componentsList.Add(BlueprintUi.Label("No target GameObject yet.\n\nSelect an object in the Hierarchy and click Use Selected GameObject below. Compile & Apply will add the generated component to it.", "ub-empty-list"));
                return;
            }

            Button actorRow = BuildComponentRow(BlueprintTheme.AccentBlue, actor.name, "Actor", true, () => PingActor(actor));
            actorRow.tooltip = "Target GameObject. Click to select it in the Hierarchy.";
            _componentsList.Add(actorRow);

            Component[] components = actor.GetComponents<Component>();
            for (int i = 0; i < components.Length; i++)
            {
                Component component = components[i];
                if (component == null)
                {
                    continue;
                }

                Type type = component.GetType();
                bool isBlueprint = type.Namespace == "UnrealBlocks.Generated";
                string display = isBlueprint ? "Blueprint (" + type.Name + ")" : ObjectNames.NicifyVariableName(type.Name);
                GameObject capturedActor = actor;
                Button row = BuildComponentRow(isBlueprint ? BlueprintTheme.Success : BlueprintTheme.Hex("#7D8592"), display, isBlueprint ? "Blueprint" : string.Empty, false, () => PingActor(capturedActor));
                row.tooltip = type.FullName;
                _componentsList.Add(row);
            }
        }

        private Button BuildComponentRow(Color dotColor, string text, string badge, bool bold, Action onClick)
        {
            Button row = new Button(onClick) { focusable = false };
            row.AddToClassList("ub-row-item");
            row.AddToClassList("ub-component-row");

            VisualElement dot = new VisualElement();
            dot.AddToClassList("ub-pin-dot");
            dot.style.backgroundColor = dotColor;
            dot.pickingMode = PickingMode.Ignore;
            row.Add(dot);

            Label label = BlueprintUi.Label(text, bold ? "ub-item-text ub-item-strong" : "ub-item-text");
            label.pickingMode = PickingMode.Ignore;
            row.Add(label);

            if (!string.IsNullOrEmpty(badge))
            {
                Label badgeLabel = BlueprintUi.Label(badge, "ub-badge");
                badgeLabel.pickingMode = PickingMode.Ignore;
                row.Add(badgeLabel);
            }

            return row;
        }

        private void PingActor(GameObject actor)
        {
            if (actor == null)
            {
                return;
            }

            Selection.activeGameObject = actor;
            EditorGUIUtility.PingObject(actor);
        }

        private void RefreshTargetFooter()
        {
            if (_targetActorLabel == null)
            {
                return;
            }

            GameObject actor = _graph != null ? _graph.targetActor : null;
            if (_graph == null)
            {
                _targetDot.style.backgroundColor = BlueprintTheme.TextMuted;
                _targetActorLabel.text = "No Blueprint open";
                _targetActorLabel.tooltip = string.Empty;
                _targetHintLabel.text = "Create or open a Blueprint to set its owner.";
                return;
            }

            if (actor == null)
            {
                _targetDot.style.backgroundColor = BlueprintTheme.Error;
                _targetActorLabel.text = "None selected";
                _targetActorLabel.tooltip = string.Empty;
                _targetHintLabel.text = "The Blueprint still compiles as a component. Set a target to attach it automatically.";
                return;
            }

            _targetDot.style.backgroundColor = BlueprintTheme.Success;
            _targetActorLabel.text = actor.name + (actor.scene.IsValid() ? string.Empty : "  (prefab asset)");
            _targetActorLabel.tooltip = AssetDatabase.GetAssetPath(actor);
            _targetHintLabel.text = actor.scene.IsValid()
                ? "Compile & Apply adds the generated component to this object."
                : "Prefab target: add the generated component to the prefab manually.";
        }

        private void UseSelectedGameObject()
        {
            if (_graph == null)
            {
                SetStatus("Create or open a Blueprint first.", StatusKind.Warning);
                return;
            }

            GameObject selected = Selection.activeGameObject;
            if (selected == null || !selected.scene.IsValid())
            {
                SetStatus("Select a GameObject in the Hierarchy first.", StatusKind.Warning);
                return;
            }

            BeginUndo("Set Target GameObject");
            _graph.targetActor = selected;
            _graphView.NotifyGraphEdited("Target GameObject set to " + selected.name + ".", true);
        }

        // ------------------------------------------------------ Left: My Blueprint

        private void RefreshBlueprintPanel()
        {
            if (_blueprintList == null)
            {
                return;
            }

            RefreshBlueprintList();
            RefreshTargetFooter();
        }

        private void RefreshBlueprintList()
        {
            if (_blueprintList == null)
            {
                return;
            }

            _blueprintList.Clear();
            if (_graph == null)
            {
                _blueprintList.Add(BlueprintUi.Label("No Blueprint open.", "ub-empty-list"));
                return;
            }

            string query = _nodeSearch != null ? (_nodeSearch.value ?? string.Empty).Trim() : string.Empty;
            string lower = query.ToLowerInvariant();

            // Graphs
            AddBlueprintGroup("GRAPHS");
            VisualElement graphRow = new Button(() => _graphView.ClearSelection()) { focusable = false };
            graphRow.AddToClassList("ub-row-item");
            if (_graphView.SelectedNodeId == null && _graphView.SelectedEdgeId == null && _graphView.SelectedVariableId == null)
            {
                graphRow.AddToClassList("ub-row-active");
            }

            Image graphIcon = BlueprintUi.Icon("sequence", 14f);
            graphIcon.style.marginRight = 7f;
            graphRow.Add(graphIcon);
            Label graphLabel = BlueprintUi.Label("Event Graph", "ub-item-text");
            graphLabel.pickingMode = PickingMode.Ignore;
            graphRow.Add(graphLabel);
            _blueprintList.Add(graphRow);

            // Variables
            AddBlueprintGroup("VARIABLES");
            int variableCount = 0;
            for (int i = 0; i < _graph.variables.Count; i++)
            {
                BlueprintVariable variable = _graph.variables[i];
                if (variable == null)
                {
                    continue;
                }

                if (lower.Length > 0 && (variable.name ?? string.Empty).ToLowerInvariant().IndexOf(lower, StringComparison.Ordinal) < 0)
                {
                    continue;
                }

                variableCount++;
                _blueprintList.Add(BuildVariableListRow(variable));
            }

            if (variableCount == 0)
            {
                string empty = lower.Length > 0 ? "No variables match your search." : "No variables yet. Click + to add one.";
                _blueprintList.Add(BlueprintUi.Label(empty, "ub-empty-list"));
            }

            // Custom events
            AddBlueprintGroup("CUSTOM EVENTS");
            int eventCount = 0;
            for (int i = 0; i < _graph.nodes.Count; i++)
            {
                BlueprintNode node = _graph.nodes[i];
                if (node == null || node.type != BlueprintNodeCatalog.EventCustom)
                {
                    continue;
                }

                string name = BlueprintNodeCatalog.GetNodeTitle(node, _graph);
                if (lower.Length > 0 && name.ToLowerInvariant().IndexOf(lower, StringComparison.Ordinal) < 0)
                {
                    continue;
                }

                eventCount++;
                BlueprintNode captured = node;
                Button eventRow = new Button(() => _graphView.SelectNode(captured, false)) { focusable = false };
                eventRow.AddToClassList("ub-row-item");
                if (_graphView.SelectedNodeId == node.id)
                {
                    eventRow.AddToClassList("ub-row-active");
                }

                Image eventIcon = BlueprintUi.Icon("event", 13f);
                eventIcon.style.marginRight = 7f;
                eventRow.Add(eventIcon);
                Label eventLabel = BlueprintUi.Label(name, "ub-item-text");
                eventLabel.pickingMode = PickingMode.Ignore;
                eventRow.Add(eventLabel);
                Label kind = BlueprintUi.Label("Event", "ub-item-kind");
                kind.pickingMode = PickingMode.Ignore;
                eventRow.Add(kind);
                _blueprintList.Add(eventRow);
            }

            if (eventCount == 0)
            {
                string empty = lower.Length > 0 ? "No events match your search." : "No custom events yet. Add a Custom Event node.";
                _blueprintList.Add(BlueprintUi.Label(empty, "ub-empty-list"));
            }
        }

        private void AddBlueprintGroup(string label)
        {
            Label group = BlueprintUi.Label(label, "ub-group-label");
            _blueprintList.Add(group);
        }

        private VisualElement BuildVariableListRow(BlueprintVariable variable)
        {
            VisualElement row = BlueprintUi.Row("ub-row-item");
            row.style.paddingLeft = 0f;
            row.style.paddingRight = 4f;
            if (_graphView.SelectedVariableId == variable.id)
            {
                row.AddToClassList("ub-row-active");
            }

            BlueprintVariable captured = variable;
            Button nameButton = new Button(() => _graphView.SelectVariable(captured.id)) { focusable = false };
            nameButton.AddToClassList("ub-var-name-btn");
            VisualElement dot = new VisualElement();
            dot.AddToClassList("ub-pin-dot");
            dot.style.backgroundColor = BlueprintTheme.PinColor(variable.type);
            dot.pickingMode = PickingMode.Ignore;
            nameButton.Add(dot);
            Label label = BlueprintUi.Label(string.IsNullOrEmpty(variable.name) ? "(unnamed)" : variable.name, "ub-item-text");
            label.pickingMode = PickingMode.Ignore;
            nameButton.Add(label);
            nameButton.tooltip = BlueprintGraph.BlueprintPinTypeLabel(variable.type) + " variable";
            row.Add(nameButton);

            Button getButton = BlueprintUi.IconButton("Add a Get " + variable.name + " node", "Get", "ub-mini-btn", () => AddVariableNode(captured, false));
            row.Add(getButton);
            Button setButton = BlueprintUi.IconButton("Add a Set " + variable.name + " node", "Set", "ub-mini-btn", () => AddVariableNode(captured, true));
            row.Add(setButton);
            return row;
        }

        private void AddVariable()
        {
            if (_graph == null)
            {
                SetStatus("Create or open a Blueprint first.", StatusKind.Warning);
                return;
            }

            BeginUndo("Add Variable");
            string name = "NewVariable";
            int suffix = 1;
            while (_graph.FindVariableByName(name) != null)
            {
                name = "NewVariable" + suffix;
                suffix++;
            }

            BlueprintVariable variable = new BlueprintVariable
            {
                id = BlueprintNodeCatalog.NewId(),
                name = name,
                type = BlueprintPinType.Float,
                defaultValue = "0.0"
            };
            _graph.variables.Add(variable);
            _graph.dirty = true;
            _graphView.SelectVariable(variable.id);
            _graphView.NotifyGraphEdited("Added variable " + name + ".", true);
        }

        private void AddVariableNode(BlueprintVariable variable, bool setNode)
        {
            if (_graph == null || variable == null)
            {
                return;
            }

            Vector2 position = NextSpawnPosition();
            BlueprintVariable captured = variable;
            _graphView.AddNode(setNode ? BlueprintNodeCatalog.SetVariable : BlueprintNodeCatalog.GetVariable, position, node =>
            {
                node.variableId = captured.id;
                BlueprintNodeCatalog.RefreshVariableNode(_graph, node);
            });
        }

        private Vector2 NextSpawnPosition()
        {
            Vector2 center = _graphView.GetViewportCenterVirtual();
            Vector2 offset = new Vector2(_spawnCascade - 130f, _spawnCascade - 80f);
            _spawnCascade = (_spawnCascade + 28) % 140;
            return center + offset;
        }

        private void DeleteVariable(BlueprintVariable variable)
        {
            if (_graph == null || variable == null)
            {
                return;
            }

            int usedBy = 0;
            for (int i = 0; i < _graph.nodes.Count; i++)
            {
                BlueprintNode node = _graph.nodes[i];
                if (node != null && (node.type == BlueprintNodeCatalog.GetVariable || node.type == BlueprintNodeCatalog.SetVariable) && node.variableId == variable.id)
                {
                    usedBy++;
                }
            }

            if (usedBy > 0)
            {
                bool confirmed = EditorUtility.DisplayDialog(
                    "Delete Variable",
                    "The variable '" + variable.name + "' is used by " + usedBy + (usedBy == 1 ? " node" : " nodes") + ". Deleting it also removes those nodes and their wires.",
                    "Delete",
                    "Cancel");
                if (!confirmed)
                {
                    return;
                }
            }

            BeginUndo("Delete Variable " + variable.name);
            string variableName = variable.name;
            for (int i = _graph.nodes.Count - 1; i >= 0; i--)
            {
                BlueprintNode node = _graph.nodes[i];
                if (node != null && (node.type == BlueprintNodeCatalog.GetVariable || node.type == BlueprintNodeCatalog.SetVariable) && node.variableId == variable.id)
                {
                    _graph.RemoveNode(node.id);
                }
            }

            _graph.variables.Remove(variable);
            _graph.dirty = true;
            _graphView.LoadGraph(_graph, _pan, _zoom);
            OnGraphStructureChanged("Deleted variable " + variableName + ".");
        }

        // ------------------------------------------------------- Right: Details

        private void RefreshInspector()
        {
            if (_inspectorContent == null)
            {
                return;
            }

            _buildingInspector = true;
            _inspectorContent.Clear();
            _inspectorScroll.scrollOffset = Vector2.zero;

            try
            {
                if (_graph == null)
                {
                    BuildNoGraphInspector();
                }
                else if (_graphView.SelectedVariableId != null)
                {
                    BlueprintVariable variable = _graph.FindVariable(_graphView.SelectedVariableId);
                    if (variable != null)
                    {
                        BuildVariableInspector(variable);
                    }
                    else
                    {
                        BuildGraphInspector();
                    }
                }
                else if (_graphView.SelectedNodeId != null)
                {
                    BlueprintNode node = _graph.FindNode(_graphView.SelectedNodeId);
                    if (node != null)
                    {
                        BuildNodeInspector(node);
                    }
                    else
                    {
                        BuildGraphInspector();
                    }
                }
                else if (_graphView.SelectedEdgeId != null)
                {
                    BuildEdgeInspector(_graphView.SelectedEdgeId);
                }
                else
                {
                    BuildGraphInspector();
                }
            }
            finally
            {
                _buildingInspector = false;
            }
        }

        private static void AddInspectorHeader(VisualElement parent, string title, string subtitle)
        {
            parent.Add(BlueprintUi.Label(title, "ub-inspector-title"));
            if (!string.IsNullOrEmpty(subtitle))
            {
                parent.Add(BlueprintUi.Label(subtitle, "ub-inspector-subtitle"));
            }
        }

        private static void AddDescription(VisualElement parent, string text)
        {
            parent.Add(BlueprintUi.Label(text, "ub-inspector-description"));
        }

        private static void AddFieldLabel(VisualElement parent, string text)
        {
            parent.Add(BlueprintUi.Label(text, "ub-field-label"));
        }

        private static void AddSeparator(VisualElement parent)
        {
            VisualElement separator = new VisualElement();
            separator.AddToClassList("ub-separator");
            parent.Add(separator);
        }

        private static void AddInfoBox(VisualElement parent, string text, string ussClass = "ub-info-box")
        {
            Label box = BlueprintUi.Label(text, ussClass);
            parent.Add(box);
        }

        private TextField AddTextField(VisualElement parent, string label, string value, Action<string> onCommit)
        {
            if (!string.IsNullOrEmpty(label))
            {
                AddFieldLabel(parent, label);
            }

            TextField field = new TextField { value = value ?? string.Empty, isDelayed = true };
            field.AddToClassList("ub-inspector-field");
            field.RegisterCallback<ChangeEvent<string>>(evt =>
            {
                if (_buildingInspector)
                {
                    return;
                }

                onCommit(evt.newValue ?? string.Empty);
            });
            parent.Add(field);
            return field;
        }

        private Toggle AddToggle(VisualElement parent, string label, bool value, Action<bool> onChanged)
        {
            Toggle toggle = new Toggle(label) { value = value };
            toggle.AddToClassList("ub-inspector-toggle");
            toggle.RegisterValueChangedCallback(evt =>
            {
                if (_buildingInspector)
                {
                    return;
                }

                onChanged(evt.newValue);
            });
            parent.Add(toggle);
            return toggle;
        }

        private PopupField<string> AddPopup(VisualElement parent, string label, IList<string> choices, int index, Action<int> onChanged)
        {
            AddFieldLabel(parent, label);
            List<string> list = new List<string>(choices);
            PopupField<string> popup = new PopupField<string>(list, Mathf.Clamp(index, 0, Mathf.Max(0, list.Count - 1)));
            popup.AddToClassList("ub-inspector-popup");
            popup.RegisterValueChangedCallback(evt =>
            {
                if (_buildingInspector)
                {
                    return;
                }

                onChanged(popup.index);
            });
            parent.Add(popup);
            return popup;
        }

        private ObjectField AddObjectField(VisualElement parent, string label, UnityEngine.Object value, Type type, bool allowSceneObjects, Action<UnityEngine.Object> onChanged)
        {
            if (!string.IsNullOrEmpty(label))
            {
                AddFieldLabel(parent, label);
            }
            ObjectField field = new ObjectField
            {
                objectType = type,
                allowSceneObjects = allowSceneObjects,
                value = value
            };
            field.AddToClassList("ub-inspector-object");
            field.RegisterCallback<ChangeEvent<UnityEngine.Object>>(evt =>
            {
                if (_buildingInspector)
                {
                    return;
                }

                onChanged(evt.newValue);
            });
            parent.Add(field);
            return field;
        }

        private static Button AddInspectorButton(VisualElement parent, string text, string ussClass, Action onClick)
        {
            Button button = BlueprintUi.Button(text, ussClass + " ub-inspector-btn", onClick);
            parent.Add(button);
            return button;
        }

        private static VisualElement BuildStatCard(string number, string caption)
        {
            VisualElement card = new VisualElement();
            card.AddToClassList("ub-stat-card");
            card.Add(BlueprintUi.Label(number, "ub-stat-number"));
            card.Add(BlueprintUi.Label(caption, "ub-stat-caption"));
            return card;
        }

        private void BuildNoGraphInspector()
        {
            AddInspectorHeader(_inspectorContent, "No Blueprint open", "Start here");
            AddDescription(_inspectorContent, "A Blueprint is a graph asset that compiles into a Unity component. Create one and the editor opens it for you.");
            AddInspectorButton(_inspectorContent, "Create Starter Blueprint", "ub-btn ub-btn-primary", CreateStarterGraph);
            AddInspectorButton(_inspectorContent, "Create Empty Blueprint", "ub-btn", CreateEmptyGraph);
            AddSeparator(_inspectorContent);
            AddFieldLabel(_inspectorContent, "WHAT YOU GET");
            AddInfoBox(_inspectorContent, "Familiar Unreal nodes: Event BeginPlay, Event Tick, Branch, Sequence, Delay, Do Once, Print String, variables, math and more.\n\nCompiled C# runs as a normal component. No runtime package or setup is needed in your scene.", "ub-info-box");
        }

        private void BuildGraphInspector()
        {
            AddInspectorHeader(_inspectorContent, _graphAssetName, "Blueprint Graph  \u2022  " + (_graphPath ?? string.Empty));
            AddDescription(_inspectorContent, "This graph compiles into a Unity C# component. Click Compile & Apply to build it and add it to the target GameObject.");

            TextField nameField = null;
            nameField = AddTextField(_inspectorContent, "GRAPH NAME", _graph.graphName, value =>
            {
                string trimmed = (value ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(trimmed))
                {
                    nameField.SetValueWithoutNotify(_graph.graphName);
                    SetStatus("Graph name cannot be empty.", StatusKind.Warning);
                    return;
                }

                BeginUndo("Rename Graph");
                _graph.graphName = trimmed;
                _graphView.NotifyGraphEdited("Graph renamed to " + trimmed + ".");
                nameField.SetValueWithoutNotify(trimmed);
            });

            AddSeparator(_inspectorContent);
            AddFieldLabel(_inspectorContent, "OVERVIEW");
            VisualElement stats = BlueprintUi.Row("ub-stat-row");
            stats.Add(BuildStatCard(_graph.nodes.Count.ToString(), "NODES"));
            stats.Add(BuildStatCard(_graph.edges.Count.ToString(), "WIRES"));
            stats.Add(BuildStatCard(_graph.variables.Count.ToString(), "VARIABLES"));
            _inspectorContent.Add(stats);

            AddFieldLabel(_inspectorContent, "TARGET GAME OBJECT");
            AddObjectField(_inspectorContent, string.Empty, _graph.targetActor, typeof(GameObject), true, value =>
            {
                BeginUndo("Set Target GameObject");
                _graph.targetActor = value as GameObject;
                string targetName = _graph.targetActor != null ? _graph.targetActor.name : "None";
                _graphView.NotifyGraphEdited("Target GameObject set to " + targetName + ".", true);
            });
            AddInfoBox(_inspectorContent, "Compile & Apply adds the generated component to this object. Leave it empty to add the component by hand. Prefab assets are not changed automatically.", "ub-info-box ub-info-box-small");

            AddFieldLabel(_inspectorContent, "GENERATED C#");
            AddInfoBox(_inspectorContent, "Class: " + BlueprintNaming.ClassNameFor(_graph) + "\n" + (string.IsNullOrEmpty(_graph.generatedScriptPath) ? "Not compiled yet." : _graph.generatedScriptPath), "ub-code-box");

            AddSeparator(_inspectorContent);
            AddInspectorButton(_inspectorContent, "Compile & Apply   (F7)", "ub-btn ub-btn-primary", CompileGraph);
            Button saveButton = AddInspectorButton(_inspectorContent, "Save Blueprint", "ub-btn", () => SaveGraph());
            saveButton.style.marginTop = 6f;
            if (!string.IsNullOrEmpty(_graph.generatedScriptPath) && File.Exists(_graph.generatedScriptPath))
            {
                Button openScript = AddInspectorButton(_inspectorContent, "Open Generated Script", "ub-btn ub-btn-ghost", OpenGeneratedScript);
                openScript.style.marginTop = 6f;
            }

            AddSeparator(_inspectorContent);
            AddFieldLabel(_inspectorContent, "QUICK START");
            AddInfoBox(_inspectorContent, "1.  Add nodes from + Add Node, or right-click empty graph space.\n2.  Drag from an output pin on the right to an input pin on the left.\n3.  Press Compile (F7).\n4.  Press Play in Unity.", "ub-info-box");
        }

        private void OpenGeneratedScript()
        {
            if (_graph == null || string.IsNullOrEmpty(_graph.generatedScriptPath) || !File.Exists(_graph.generatedScriptPath))
            {
                SetStatus("Compile the Blueprint first. There is no generated script yet.", StatusKind.Warning);
                return;
            }

            MonoScript script = AssetDatabase.LoadAssetAtPath<MonoScript>(_graph.generatedScriptPath);
            if (script != null)
            {
                AssetDatabase.OpenAsset(script);
            }
            else
            {
                EditorUtility.RevealInFinder(_graph.generatedScriptPath);
            }
        }

        private void BuildNodeInspector(BlueprintNode node)
        {
            BlueprintNodeDefinition definition = BlueprintNodeCatalog.Get(node.type);
            string title = BlueprintNodeCatalog.GetNodeTitle(node, _graph);
            string subtitle = (definition != null ? definition.group : "Node") + "   \u2022   " + CategoryTitle(definition != null ? definition.category : BlueprintNodeCategory.Function);
            AddInspectorHeader(_inspectorContent, title, subtitle);
            AddDescription(_inspectorContent, definition != null ? definition.description : string.Empty);

            if (node.type == BlueprintNodeCatalog.EventCustom || node.type == BlueprintNodeCatalog.CallCustomEvent)
            {
                AddSeparator(_inspectorContent);
                TextField eventField = null;
                eventField = AddTextField(_inspectorContent, "EVENT NAME", node.text, value =>
                {
                    string trimmed = (value ?? string.Empty).Trim();
                    if (string.IsNullOrEmpty(trimmed))
                    {
                        eventField.SetValueWithoutNotify(node.text);
                        SetStatus("Event name cannot be empty.", StatusKind.Warning);
                        return;
                    }

                    BeginUndo("Rename Event");
                    node.text = trimmed;
                    _graphView.RefreshNodeView(node.id);
                    _graphView.NotifyGraphEdited("Renamed event to " + trimmed + ".", true);
                });
                AddInfoBox(_inspectorContent, node.type == BlueprintNodeCatalog.EventCustom
                    ? "This creates a callable event. Add a Call Custom Event node and use the same name to run it."
                    : "The name must match a Custom Event node in this graph. The generated Unity method is named BP_<EventName>.");
            }
            else if (node.type == BlueprintNodeCatalog.GetVariable || node.type == BlueprintNodeCatalog.SetVariable)
            {
                AddSeparator(_inspectorContent);
                List<string> names = new List<string>();
                int index = 0;
                for (int i = 0; i < _graph.variables.Count; i++)
                {
                    BlueprintVariable variable = _graph.variables[i];
                    if (variable == null)
                    {
                        continue;
                    }

                    if (variable.id == node.variableId)
                    {
                        index = names.Count;
                    }

                    names.Add(variable.name);
                }

                if (names.Count > 0)
                {
                    AddPopup(_inspectorContent, "VARIABLE", names, index, selectedIndex =>
                    {
                        if (selectedIndex < 0 || selectedIndex >= _graph.variables.Count)
                        {
                            return;
                        }

                        BlueprintVariable chosen = _graph.variables[selectedIndex];
                        if (chosen == null || chosen.id == node.variableId)
                        {
                            return;
                        }

                        BeginUndo("Change Variable");
                        node.variableId = chosen.id;
                        BlueprintNodeCatalog.RefreshVariableNode(_graph, node);
                        _graphView.RefreshNodeView(node.id);
                        _graphView.NotifyGraphEdited("Changed variable to " + chosen.name + ".", true);
                    });
                }
                else
                {
                    AddInfoBox(_inspectorContent, "No variables exist yet. Add one in My Blueprint, then choose it here.", "ub-warning-box");
                }
            }
            else if (node.type == BlueprintNodeCatalog.SpawnActor)
            {
                AddSeparator(_inspectorContent);
                AddObjectField(_inspectorContent, "CLASS  (PREFAB)", node.prefab, typeof(GameObject), false, value =>
                {
                    BeginUndo("Set Spawn Class");
                    node.prefab = value as GameObject;
                    _graphView.RefreshNodeView(node.id);
                    _graphView.NotifyGraphEdited(node.prefab != null ? "Spawn Class set to " + node.prefab.name + "." : "Cleared Spawn Class.", true);
                });
                AddInfoBox(_inspectorContent, "The prefab is registered automatically in Assets/UnrealBlocks/Resources when you compile. Spawn Actor works in player builds too.", "ub-info-box ub-info-box-small");
            }
            else if (definition != null && (definition.category == BlueprintNodeCategory.Literal || definition.category == BlueprintNodeCategory.Math))
            {
                AddInfoBox(_inspectorContent, "Edit the values directly inside the node. To use a variable or another node's result, drag a matching wire onto a Value pin.", "ub-info-box ub-info-box-small");
            }

            AddSeparator(_inspectorContent);
            AddFieldLabel(_inspectorContent, "PINS");
            for (int i = 0; i < node.pins.Count; i++)
            {
                BlueprintPin pin = node.pins[i];
                if (pin == null)
                {
                    continue;
                }

                VisualElement row = BlueprintUi.Row("ub-pin-summary");
                VisualElement dot = new VisualElement();
                dot.AddToClassList("ub-pin-summary-dot");
                dot.style.backgroundColor = pin.type == BlueprintPinType.Execution ? Color.white : BlueprintTheme.PinColor(pin.type);
                row.Add(dot);
                Label pinName = BlueprintUi.Label(pin.label, "ub-pin-summary-name");
                row.Add(pinName);
                Label pinType = BlueprintUi.Label(BlueprintGraph.BlueprintPinTypeLabel(pin.type) + (pin.direction == BlueprintPinDirection.Input ? "  IN" : "  OUT"), "ub-pin-summary-type");
                row.Add(pinType);
                _inspectorContent.Add(row);
            }

            AddSeparator(_inspectorContent);
            VisualElement buttons = BlueprintUi.Row("ub-inspector-button-row");
            BlueprintNode captured = node;
            buttons.Add(BlueprintUi.Button("Duplicate", "ub-btn ub-inspector-btn", () => _graphView.DuplicateNode(captured.id)));
            Button deleteButton = BlueprintUi.Button("Delete", "ub-btn ub-btn-danger ub-inspector-btn", () => _graphView.DeleteNode(captured.id));
            deleteButton.style.marginLeft = 6f;
            buttons.Add(deleteButton);
            _inspectorContent.Add(buttons);
        }

        private void BuildVariableInspector(BlueprintVariable variable)
        {
            AddInspectorHeader(_inspectorContent, string.IsNullOrEmpty(variable.name) ? "Variable" : variable.name, "Blueprint Variable");
            AddDescription(_inspectorContent, "Variables store a value for each object that runs this Blueprint. Use Get nodes to read them and Set nodes to change them.");

            TextField nameField = null;
            string originalName = variable.name;
            nameField = AddTextField(_inspectorContent, "VARIABLE NAME", variable.name, value =>
            {
                string trimmed = (value ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(trimmed))
                {
                    nameField.SetValueWithoutNotify(originalName);
                    SetStatus("A variable needs a name.", StatusKind.Warning);
                    return;
                }

                for (int i = 0; i < _graph.variables.Count; i++)
                {
                    BlueprintVariable other = _graph.variables[i];
                    if (other != null && other != variable && other.name == trimmed)
                    {
                        nameField.SetValueWithoutNotify(originalName);
                        SetStatus("A variable named '" + trimmed + "' already exists.", StatusKind.Warning);
                        return;
                    }
                }

                if (trimmed == originalName)
                {
                    return;
                }

                BeginUndo("Rename Variable");
                variable.name = trimmed;
                originalName = trimmed;
                _graphView.RefreshAllNodeViews();
                _graphView.NotifyGraphEdited("Renamed variable to " + trimmed + ".", true);
            });

            int typeIndex = Array.IndexOf(VariableTypes, variable.type);
            if (typeIndex < 0)
            {
                typeIndex = 2;
            }

            AddPopup(_inspectorContent, "VARIABLE TYPE", VariableTypeNames, typeIndex, selectedIndex =>
            {
                if (selectedIndex < 0 || selectedIndex >= VariableTypes.Length)
                {
                    return;
                }

                BlueprintPinType newType = VariableTypes[selectedIndex];
                if (newType == variable.type)
                {
                    return;
                }

                BeginUndo("Change Variable Type");
                variable.type = newType;
                variable.defaultValue = BlueprintValueUtil.DefaultValueForType(newType);
                for (int i = 0; i < _graph.nodes.Count; i++)
                {
                    BlueprintNode node = _graph.nodes[i];
                    if (node != null && (node.type == BlueprintNodeCatalog.GetVariable || node.type == BlueprintNodeCatalog.SetVariable) && node.variableId == variable.id)
                    {
                        BlueprintNodeCatalog.RefreshVariableNode(_graph, node);
                    }
                }

                _graphView.RefreshAllNodeViews();
                _graphView.NotifyGraphEdited("Changed " + variable.name + " to " + BlueprintGraph.BlueprintPinTypeLabel(newType) + ".", true);
            });

            AddFieldLabel(_inspectorContent, "DEFAULT VALUE");
            BlueprintVariable captured = variable;
            switch (variable.type)
            {
                case BlueprintPinType.Bool:
                    AddToggle(_inspectorContent, "True", BlueprintValueUtil.ParseBool(variable.defaultValue, false), value => SetVariableDefault(captured, value ? "true" : "false"));
                    break;
                case BlueprintPinType.Integer:
                {
                    TextField intField = null;
                    intField = AddTextField(_inspectorContent, string.Empty, variable.defaultValue, value =>
                    {
                        int parsed;
                        if (!BlueprintValueUtil.TryParseInt(value, out parsed))
                        {
                            intField.SetValueWithoutNotify(variable.defaultValue);
                            SetStatus("Enter a whole number for " + variable.name + ".", StatusKind.Warning);
                            return;
                        }

                        SetVariableDefault(captured, parsed.ToString());
                    });
                    break;
                }
                case BlueprintPinType.Float:
                {
                    TextField floatField = null;
                    floatField = AddTextField(_inspectorContent, string.Empty, variable.defaultValue, value =>
                    {
                        float parsed;
                        if (!BlueprintValueUtil.TryParseFloat(value, out parsed))
                        {
                            floatField.SetValueWithoutNotify(variable.defaultValue);
                            SetStatus("Enter a number for " + variable.name + ".", StatusKind.Warning);
                            return;
                        }

                        SetVariableDefault(captured, parsed.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture));
                    });
                    break;
                }
                case BlueprintPinType.String:
                    AddTextField(_inspectorContent, string.Empty, variable.defaultValue, value => SetVariableDefault(captured, value ?? string.Empty));
                    break;
                case BlueprintPinType.Vector:
                case BlueprintPinType.Rotator:
                {
                    TextField vectorField = null;
                    vectorField = AddTextField(_inspectorContent, string.Empty, variable.defaultValue, value =>
                    {
                        if (!IsValidVectorText(value))
                        {
                            vectorField.SetValueWithoutNotify(variable.defaultValue);
                            SetStatus("Enter three numbers separated by commas, for example: 1, 2, 3", StatusKind.Warning);
                            return;
                        }

                        SetVariableDefault(captured, BlueprintValueUtil.FormatVector3(BlueprintValueUtil.ParseVector3(value, Vector3.zero)));
                    });
                    AddInfoBox(_inspectorContent, "X, Y, Z  \u2014  separate values with commas.", "ub-info-box ub-info-box-small");
                    break;
                }
                case BlueprintPinType.Color:
                {
                    ColorField colorField = new ColorField { value = BlueprintValueUtil.ParseColor(variable.defaultValue, Color.white), showAlpha = true };
                    colorField.AddToClassList("ub-inspector-field");
                    colorField.RegisterCallback<ChangeEvent<Color>>(evt =>
                    {
                        if (!_buildingInspector)
                        {
                            SetVariableDefault(captured, BlueprintValueUtil.ColorToHex(evt.newValue));
                        }
                    });
                    _inspectorContent.Add(colorField);
                    break;
                }
                default:
                    AddInfoBox(_inspectorContent, "Actor variables start empty. Set them with a Set Variable node.", "ub-info-box ub-info-box-small");
                    break;
            }

            AddInfoBox(_inspectorContent, "Unconnected Value pins on Set nodes use this default value.", "ub-info-box ub-info-box-small");

            AddSeparator(_inspectorContent);
            VisualElement addRow = BlueprintUi.Row("ub-inspector-button-row");
            addRow.Add(BlueprintUi.Button("Add Get Node", "ub-btn ub-inspector-btn", () => AddVariableNode(captured, false)));
            Button addSet = BlueprintUi.Button("Add Set Node", "ub-btn ub-inspector-btn", () => AddVariableNode(captured, true));
            addSet.style.marginLeft = 6f;
            addRow.Add(addSet);
            _inspectorContent.Add(addRow);

            AddSeparator(_inspectorContent);
            AddInspectorButton(_inspectorContent, "Delete Variable", "ub-btn ub-btn-danger", () => DeleteVariable(captured));
        }

        private static bool IsValidVectorText(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            string[] parts = text.Split(',');
            if (parts.Length != 3)
            {
                return false;
            }

            for (int i = 0; i < 3; i++)
            {
                float value;
                if (!BlueprintValueUtil.TryParseFloat(parts[i], out value))
                {
                    return false;
                }
            }

            return true;
        }

        private void SetVariableDefault(BlueprintVariable variable, string value)
        {
            if (_graph == null || variable == null)
            {
                return;
            }

            BeginUndo("Edit Default Value");
            variable.defaultValue = value ?? string.Empty;
            for (int i = 0; i < _graph.nodes.Count; i++)
            {
                BlueprintNode node = _graph.nodes[i];
                if (node != null && node.type == BlueprintNodeCatalog.SetVariable && node.variableId == variable.id)
                {
                    BlueprintPin valuePin = node.GetPin("value");
                    if (valuePin != null)
                    {
                        valuePin.defaultValue = variable.defaultValue;
                    }
                }
            }

            _graphView.RefreshAllNodeViews();
            _graphView.NotifyGraphEdited("Default value of " + variable.name + " set to " + variable.defaultValue + ".");
        }

        private void BuildEdgeInspector(string edgeId)
        {
            BlueprintEdge edge = null;
            for (int i = 0; i < _graph.edges.Count; i++)
            {
                if (_graph.edges[i].id == edgeId)
                {
                    edge = _graph.edges[i];
                    break;
                }
            }

            AddInspectorHeader(_inspectorContent, "Wire", "Connection");
            if (edge == null)
            {
                AddDescription(_inspectorContent, "This wire no longer exists.");
                return;
            }

            BlueprintNode fromNode = _graph.FindNode(edge.fromNodeId);
            BlueprintNode toNode = _graph.FindNode(edge.toNodeId);
            BlueprintPin fromPin = fromNode != null ? fromNode.GetPin(edge.fromPinId) : null;
            BlueprintPin toPin = toNode != null ? toNode.GetPin(edge.toPinId) : null;
            AddDescription(_inspectorContent, "This wire sends " + (fromPin != null && fromPin.type == BlueprintPinType.Execution ? "execution flow" : "a value") + " from one pin to another.");

            AddSeparator(_inspectorContent);
            AddConnectionCard("FROM", BlueprintNodeCatalog.GetNodeTitle(fromNode, _graph), fromPin != null ? fromPin.label : "?");
            AddConnectionCard("TO", BlueprintNodeCatalog.GetNodeTitle(toNode, _graph), toPin != null ? toPin.label : "?");

            AddSeparator(_inspectorContent);
            AddInspectorButton(_inspectorContent, "Delete Wire", "ub-btn ub-btn-danger", () => _graphView.DeleteEdge(edgeId));
        }

        private void AddConnectionCard(string caption, string nodeTitle, string pinLabel)
        {
            VisualElement card = new VisualElement();
            card.AddToClassList("ub-connection-card");
            card.Add(BlueprintUi.Label(caption, "ub-connection-caption"));
            card.Add(BlueprintUi.Label(nodeTitle, "ub-connection-node"));
            card.Add(BlueprintUi.Label(pinLabel, "ub-connection-pin"));
            _inspectorContent.Add(card);
        }

        private static string CategoryTitle(BlueprintNodeCategory category)
        {
            switch (category)
            {
                case BlueprintNodeCategory.Event: return "Event";
                case BlueprintNodeCategory.Flow: return "Flow Control";
                case BlueprintNodeCategory.Function: return "Action";
                case BlueprintNodeCategory.Pure: return "Pure";
                case BlueprintNodeCategory.Math: return "Math";
                case BlueprintNodeCategory.Literal: return "Literal";
                case BlueprintNodeCategory.Variable: return "Variable";
                default: return "Node";
            }
        }

        // ----------------------------------------------------------------- Palette

        public void ShowNodePaletteAtCenter()
        {
            if (_graph == null)
            {
                SetStatus("Create or open a Blueprint first.", StatusKind.Warning);
                return;
            }

            Vector2 anchor = new Vector2(600f, 58f);
            if (_addNodeButton != null)
            {
                Rect bounds = _addNodeButton.worldBound;
                if (bounds.width > 1f)
                {
                    anchor = new Vector2(bounds.xMin, bounds.yMax + 2f);
                }
            }

            Vector2 virtualSpawn = _graphView.GetViewportCenterVirtual() + new Vector2(-150f, -110f);
            ShowNodePaletteInternal(anchor, virtualSpawn, true);
        }

        public void ShowNodePalette(Vector2 panelPosition, Vector2 virtualPosition)
        {
            if (_graph == null)
            {
                return;
            }

            ShowNodePaletteInternal(panelPosition, virtualPosition, false);
        }

        private void ShowNodePaletteInternal(Vector2 panelPosition, Vector2 virtualPosition, bool cascade)
        {
            _paletteSpawnVirtual = virtualPosition;
            _paletteUseCascade = cascade;
            _paletteOpen = true;
            RebuildPaletteList(string.Empty);
            _paletteSearch.SetValueWithoutNotify(string.Empty);

            float rootWidth = _root.resolvedStyle.width;
            float rootHeight = _root.resolvedStyle.height;
            if (float.IsNaN(rootWidth) || rootWidth <= 1f)
            {
                rootWidth = 1400f;
            }

            if (float.IsNaN(rootHeight) || rootHeight <= 1f)
            {
                rootHeight = 860f;
            }

            Vector2 local = _root.WorldToLocal(panelPosition);
            float left = Mathf.Clamp(local.x + 4f, 8f, Mathf.Max(8f, rootWidth - PaletteWidth - 8f));
            float top = Mathf.Clamp(local.y + 4f, 58f, Mathf.Max(58f, rootHeight - PaletteHeight - 34f));
            _palette.style.left = left;
            _palette.style.top = top;
            _palette.style.display = DisplayStyle.Flex;
            _palette.BringToFront();
            _banner.BringToFront();
            _root.schedule.Execute(() =>
            {
                if (_paletteOpen && _paletteSearch != null)
                {
                    _paletteSearch.Focus();
                }
            }).StartingIn(20);
        }

        private void ClosePalette()
        {
            _paletteOpen = false;
            if (_palette != null)
            {
                _palette.style.display = DisplayStyle.None;
            }
        }

        private void OnPaletteKeyDown(KeyDownEvent evt)
        {
            if (!_paletteOpen)
            {
                return;
            }

            if (evt.keyCode == KeyCode.Escape)
            {
                ClosePalette();
                _graphView.FocusViewport();
                evt.StopPropagation();
                
            }
            else if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
            {
                if (!string.IsNullOrEmpty(_paletteFirstType))
                {
                    AddNodeFromPalette(_paletteFirstType);
                    evt.StopPropagation();
                    
                }
            }
        }

        private void RebuildPaletteList(string query)
        {
            if (_paletteList == null)
            {
                return;
            }

            _paletteList.Clear();
            _paletteFirstType = null;
            string lower = (query ?? string.Empty).Trim().ToLowerInvariant();
            int shown = 0;

            IList<string> groups = BlueprintNodeCatalog.Groups;
            for (int g = 0; g < groups.Count; g++)
            {
                string group = groups[g];
                List<BlueprintNodeDefinition> nodes = BlueprintNodeCatalog.GetPaletteNodes(group);
                List<BlueprintNodeDefinition> matches = new List<BlueprintNodeDefinition>();
                for (int i = 0; i < nodes.Count; i++)
                {
                    BlueprintNodeDefinition def = nodes[i];
                    if (lower.Length == 0
                        || def.title.ToLowerInvariant().IndexOf(lower, StringComparison.Ordinal) >= 0
                        || def.description.ToLowerInvariant().IndexOf(lower, StringComparison.Ordinal) >= 0
                        || def.group.ToLowerInvariant().IndexOf(lower, StringComparison.Ordinal) >= 0
                        || def.type.ToLowerInvariant().IndexOf(lower, StringComparison.Ordinal) >= 0)
                    {
                        matches.Add(def);
                    }
                }

                if (matches.Count == 0)
                {
                    continue;
                }

                _paletteList.Add(BlueprintUi.Label(group.ToUpperInvariant(), "ub-palette-group"));
                for (int i = 0; i < matches.Count; i++)
                {
                    BlueprintNodeDefinition def = matches[i];
                    if (_paletteFirstType == null)
                    {
                        _paletteFirstType = def.type;
                    }

                    shown++;
                    BlueprintNodeDefinition capturedDef = def;
                    Button item = new Button(() => AddNodeFromPalette(capturedDef.type)) { focusable = false };
                    item.AddToClassList("ub-palette-item");
                    item.tooltip = def.description;

                    VisualElement tile = new VisualElement { pickingMode = PickingMode.Ignore };
                    tile.AddToClassList("ub-palette-tile");
                    tile.style.backgroundColor = BlueprintTheme.CategoryColor(def.category);
                    Image icon = BlueprintUi.Icon(def.icon, 16f);
                    tile.Add(icon);
                    item.Add(tile);

                    VisualElement texts = new VisualElement { pickingMode = PickingMode.Ignore };
                    texts.style.flexGrow = 1f;
                    texts.style.flexShrink = 1f;
                    texts.style.overflow = Overflow.Hidden;
                    Label title = BlueprintUi.Label(def.title, "ub-palette-title");
                    title.pickingMode = PickingMode.Ignore;
                    texts.Add(title);
                    Label desc = BlueprintUi.Label(def.description, "ub-palette-desc");
                    desc.pickingMode = PickingMode.Ignore;
                    texts.Add(desc);
                    item.Add(texts);

                    _paletteList.Add(item);
                }
            }

            if (shown == 0)
            {
                _paletteList.Add(BlueprintUi.Label("No nodes match \"" + query + "\".\nTry: delay, branch, print, variable, spawn.", "ub-palette-empty"));
            }
        }

        private void AddNodeFromPalette(string type)
        {
            if (_graphView == null || _graphView.Graph == null)
            {
                return;
            }

            Vector2 spawn = _paletteSpawnVirtual;
            if (_paletteUseCascade)
            {
                spawn += new Vector2(_spawnCascade - 60f, _spawnCascade - 50f);
                _spawnCascade = (_spawnCascade + 28) % 140;
            }

            ClosePalette();
            _graphView.AddNode(type, spawn);
            _graphView.FocusViewport();
        }
    }
}
