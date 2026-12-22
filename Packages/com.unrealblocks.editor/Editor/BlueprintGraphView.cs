using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace UnrealBlocks
{
    /// <summary>
    /// The center graph canvas. Handles pan, zoom, selection, node dragging and
    /// pin-to-pin wiring, using viewport pixels for the UI and Blueprint units for data.
    /// </summary>
    public sealed class BlueprintGraphView : VisualElement
    {
        public const float MinZoom = 0.35f;
        public const float MaxZoom = 1.45f;

        private enum Interaction
        {
            None,
            DragNode,
            PanCandidate,
            Panning,
            Connection
        }

        public readonly UnrealBlocksWindow Window;
        public BlueprintGraph Graph { get; private set; }
        public float Zoom { get; private set; }
        public Vector2 Pan { get; private set; }

        public string SelectedNodeId { get; private set; }
        public string SelectedEdgeId { get; private set; }
        public string SelectedVariableId { get; private set; }

        public string PendingNodeId { get; private set; }
        public string PendingPinId { get; private set; }
        public Vector2 PendingMousePosition { get; private set; }
        public bool PendingDropInvalid { get; private set; }
        public bool HasPendingConnection { get; private set; }

        private readonly BlueprintGridLayer _grid;
        private readonly BlueprintWireLayer _wires;
        private readonly VisualElement _shadowLayer;
        private readonly VisualElement _nodeLayer;
        private readonly VisualElement _zoomBar;
        private readonly VisualElement _hintBar;
        private readonly VisualElement _welcome;
        private readonly Label _zoomLabel;
        private readonly Dictionary<string, BlueprintNodeView> _nodeViews = new Dictionary<string, BlueprintNodeView>();
        private readonly Dictionary<string, VisualElement> _shadows = new Dictionary<string, VisualElement>();

        private Interaction _interaction;
        private int _pointerId = -1;
        private BlueprintNodeView _dragNodeView;
        private Vector2 _dragOffset;
        private Vector2 _panStartMousePanel;
        private Vector2 _panStart;
        private bool _panMoved;
        private int _panButton;
        private bool _pendingFromInput;
        private BlueprintPinView _dropCandidate;
        private Vector2 _pendingRawMouse;

        public BlueprintGraphView(UnrealBlocksWindow window)
        {
            Window = window;
            Zoom = 1f;
            Pan = new Vector2(40f, 40f);

            focusable = true;
            tabIndex = 0;
            AddToClassList("ub-viewport");
            style.overflow = Overflow.Hidden;

            _grid = new BlueprintGridLayer();
            Add(_grid);

            _wires = new BlueprintWireLayer(this);
            Add(_wires);

            _shadowLayer = new VisualElement { pickingMode = PickingMode.Ignore };
            ConfigureFillLayer(_shadowLayer);
            Add(_shadowLayer);

            _nodeLayer = new VisualElement { pickingMode = PickingMode.Ignore };
            ConfigureFillLayer(_nodeLayer);
            Add(_nodeLayer);

            _hintBar = BuildHintBar();
            Add(_hintBar);

            _zoomBar = BuildZoomBar();
            Add(_zoomBar);
            _zoomLabel = _zoomBar.Q<Label>("ub-zoom-label");

            _welcome = BuildWelcome();
            Add(_welcome);

            RegisterCallback<PointerDownEvent>(OnViewportPointerDown);
            RegisterCallback<PointerMoveEvent>(OnViewportPointerMove);
            RegisterCallback<PointerUpEvent>(OnViewportPointerUp);
            RegisterCallback<PointerCancelEvent>(OnViewportPointerCancel);
            RegisterCallback<WheelEvent>(OnWheel);

            UpdateChromeVisibility();
        }

        private static void ConfigureFillLayer(VisualElement layer)
        {
            layer.style.position = Position.Absolute;
            layer.style.left = 0f;
            layer.style.top = 0f;
            layer.style.right = 0f;
            layer.style.bottom = 0f;
            layer.style.overflow = Overflow.Visible;
        }

        // --------------------------------------------------------------- Building

        private VisualElement BuildHintBar()
        {
            VisualElement bar = new VisualElement { pickingMode = PickingMode.Ignore };
            bar.AddToClassList("ub-hint-bar");
            AddHint(bar, "RMB drag", "Pan");
            AddHint(bar, "Wheel", "Zoom");
            AddHint(bar, "Drag pins", "Connect");
            AddHint(bar, "Del", "Delete");
            return bar;
        }

        private static void AddHint(VisualElement bar, string key, string action)
        {
            Label keyLabel = BlueprintUi.Label(key, "ub-hint-key");
            Label actionLabel = BlueprintUi.Label(action, "ub-hint-action");
            bar.Add(keyLabel);
            bar.Add(actionLabel);
        }

        private VisualElement BuildZoomBar()
        {
            VisualElement bar = new VisualElement();
            bar.AddToClassList("ub-zoom-bar");
            bar.Add(BlueprintUi.IconButton("Zoom out", "\u2212", "ub-zoom-btn", () => StepZoom(-0.1f)));
            Label label = BlueprintUi.Label("100%", "ub-zoom-label");
            label.name = "ub-zoom-label";
            bar.Add(label);
            bar.Add(BlueprintUi.IconButton("Zoom in", "+", "ub-zoom-btn", () => StepZoom(0.1f)));
            bar.Add(BlueprintUi.IconButton("Zoom to fit", "Fit", "ub-zoom-btn ub-zoom-fit", ZoomToFit));
            return bar;
        }

        private VisualElement BuildWelcome()
        {
            VisualElement welcome = new VisualElement();
            welcome.AddToClassList("ub-welcome");
            welcome.pickingMode = PickingMode.Position;

            VisualElement card = new VisualElement { pickingMode = PickingMode.Ignore };
            card.AddToClassList("ub-welcome-card");
            welcome.Add(card);

            Image logo = BlueprintUi.Icon("brand", 92f, "ub-welcome-logo");
            card.Add(logo);

            Label eyebrow = BlueprintUi.Label("UNREAL WORKFLOW  \u2022  UNITY ENGINE", "ub-welcome-eyebrow");
            card.Add(eyebrow);

            Label title = BlueprintUi.Label("Build gameplay with nodes, not code.", "ub-welcome-title");
            card.Add(title);

            Label subtitle = BlueprintUi.Label(
                "Unreal Blocks brings the Blueprint graph you already know into Unity. Place nodes, drag wires, press Compile. Your Blueprint becomes a real Unity component.",
                "ub-welcome-sub");
            card.Add(subtitle);

            VisualElement features = BlueprintUi.Row("ub-feature-row");
            features.Add(BuildFeature("event", "Familiar nodes", "Event BeginPlay, Event Tick, Branch, Delay, Print String and more."));
            features.Add(BuildFeature("flow", "Real game logic", "Compiles to clean C#. Runs as a normal Unity MonoBehaviour."));
            features.Add(BuildFeature("sequence", "No setup", "No packages to download. No settings. Click Compile and press Play."));
            card.Add(features);

            VisualElement actions = BlueprintUi.Row("ub-welcome-actions");
            Button starter = BlueprintUi.Button("Create Starter Blueprint", "ub-btn ub-btn-primary ub-btn-large", () => Window.CreateStarterGraph());
            starter.style.marginLeft = 6f;
            starter.style.marginRight = 6f;
            Button empty = BlueprintUi.Button("Create Empty Blueprint", "ub-btn ub-btn-large", () => Window.CreateEmptyGraph());
            empty.style.marginLeft = 6f;
            empty.style.marginRight = 6f;
            Button open = BlueprintUi.Button("Open Existing", "ub-btn ub-btn-ghost ub-btn-large", () => Window.OpenGraphFromDisk());
            open.style.marginLeft = 6f;
            open.style.marginRight = 6f;
            actions.Add(starter);
            actions.Add(empty);
            actions.Add(open);
            card.Add(actions);

            Label note = BlueprintUi.Label(
                "Starter creates a ready-to-run graph: BeginPlay \u2192 Print String \u2192 Delay \u2192 Print String.",
                "ub-welcome-note");
            card.Add(note);

            return welcome;
        }

        private static VisualElement BuildFeature(string iconName, string title, string description)
        {
            VisualElement feature = new VisualElement { pickingMode = PickingMode.Ignore };
            feature.AddToClassList("ub-feature");
            Image icon = BlueprintUi.Icon(iconName, 24f);
            feature.Add(icon);
            Label titleLabel = BlueprintUi.Label(title, "ub-feature-title");
            feature.Add(titleLabel);
            Label descLabel = BlueprintUi.Label(description, "ub-feature-desc");
            feature.Add(descLabel);
            return feature;
        }

        // ---------------------------------------------------------------- Loading

        public void LoadGraph(BlueprintGraph graph, Vector2 pan, float zoom)
        {
            Graph = graph;
            SelectedNodeId = null;
            SelectedEdgeId = null;
            SelectedVariableId = null;
            HasPendingConnection = false;
            PendingDropInvalid = false;
            _interaction = Interaction.None;
            _dropCandidate = null;
            _dragNodeView = null;

            _nodeLayer.Clear();
            _shadowLayer.Clear();
            _nodeViews.Clear();
            _shadows.Clear();

            Zoom = Mathf.Clamp(zoom, MinZoom, MaxZoom);
            Pan = pan;

            if (graph != null)
            {
                for (int i = 0; i < graph.nodes.Count; i++)
                {
                    BlueprintNode node = graph.nodes[i];
                    if (node != null)
                    {
                        CreateNodeView(node);
                    }
                }

                RefreshPinConnections();
                LayoutCanvas();
            }

            UpdateChromeVisibility();
            UpdateZoomLabel();
        }

        public void ShowWelcome(bool show)
        {
            _welcome.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            UpdateChromeVisibility();
        }

        public void ShowWelcome()
        {
            Graph = null;
            _nodeLayer.Clear();
            _shadowLayer.Clear();
            _nodeViews.Clear();
            _shadows.Clear();
            ClearAllSelectionSilently();
            UpdateChromeVisibility();
        }

        private void UpdateChromeVisibility()
        {
            bool show = Graph != null;
            _welcome.style.display = show ? DisplayStyle.None : DisplayStyle.Flex;
            _hintBar.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            _zoomBar.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            _grid.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            _wires.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (show)
            {
                BringWelcomeToFront();
            }
        }

        private void BringWelcomeToFront()
        {
            _welcome.BringToFront();
        }

        // ------------------------------------------------------------- Node views

        private BlueprintNodeView CreateNodeView(BlueprintNode node)
        {
            BlueprintNodeView view = new BlueprintNodeView(this, Graph, node);
            _nodeLayer.Add(view);

            VisualElement shadow = new VisualElement { pickingMode = PickingMode.Ignore };
            shadow.AddToClassList("ub-node-shadow");
            _shadowLayer.Add(shadow);

            _nodeViews[node.id] = view;
            _shadows[node.id] = shadow;
            view.SetSelected(node.id == SelectedNodeId);
            view.ApplyCanvasTransform(Pan, Zoom);
            LayoutShadow(view, shadow);
            return view;
        }

        public void RefreshNodeView(string nodeId)
        {
            BlueprintNodeView view;
            if (!_nodeViews.TryGetValue(nodeId, out view))
            {
                return;
            }

            BlueprintNode node = Graph != null ? Graph.FindNode(nodeId) : null;
            VisualElement shadow;
            if (node == null)
            {
                RemoveNodeView(nodeId);
                return;
            }

            view.Refresh();
            view.ApplyCanvasTransform(Pan, Zoom);
            if (_shadows.TryGetValue(nodeId, out shadow))
            {
                LayoutShadow(view, shadow);
            }

            RefreshPinConnections();
            _wires.Refresh();
        }

        public void RefreshAllNodeViews()
        {
            foreach (KeyValuePair<string, BlueprintNodeView> pair in _nodeViews)
            {
                pair.Value.Refresh();
                pair.Value.SetSelected(pair.Key == SelectedNodeId);
            }

            RefreshPinConnections();
            LayoutCanvas();
        }

        private void RemoveNodeView(string nodeId)
        {
            BlueprintNodeView view;
            if (_nodeViews.TryGetValue(nodeId, out view))
            {
                if (view.parent != null)
                {
                    view.parent.Remove(view);
                }

                _nodeViews.Remove(nodeId);
            }

            VisualElement shadow;
            if (_shadows.TryGetValue(nodeId, out shadow))
            {
                if (shadow.parent != null)
                {
                    shadow.parent.Remove(shadow);
                }

                _shadows.Remove(nodeId);
            }
        }

        public BlueprintNodeView GetNodeView(string nodeId)
        {
            BlueprintNodeView view;
            return nodeId != null && _nodeViews.TryGetValue(nodeId, out view) ? view : null;
        }

        public void RefreshPinConnections()
        {
            if (Graph == null)
            {
                return;
            }

            foreach (KeyValuePair<string, BlueprintNodeView> pair in _nodeViews)
            {
                BlueprintNodeView view = pair.Value;
                foreach (KeyValuePair<string, BlueprintPinView> pinPair in view.PinViews)
                {
                    bool connected = PinHasWire(view.Node.id, pinPair.Key);
                    pinPair.Value.SetConnected(connected);
                }
            }
        }

        private bool PinHasWire(string nodeId, string pinId)
        {
            if (Graph == null)
            {
                return false;
            }

            for (int i = 0; i < Graph.edges.Count; i++)
            {
                BlueprintEdge edge = Graph.edges[i];
                if ((edge.fromNodeId == nodeId && edge.fromPinId == pinId) || (edge.toNodeId == nodeId && edge.toPinId == pinId))
                {
                    return true;
                }
            }

            return false;
        }

        // ---------------------------------------------------------------- Layout

        public void LayoutCanvas()
        {
            _grid.SetView(Zoom, Pan);
            foreach (KeyValuePair<string, BlueprintNodeView> pair in _nodeViews)
            {
                pair.Value.ApplyCanvasTransform(Pan, Zoom);
                VisualElement shadow;
                if (_shadows.TryGetValue(pair.Key, out shadow))
                {
                    LayoutShadow(pair.Value, shadow);
                }
            }

            _wires.Refresh();
            UpdateZoomLabel();
        }

        private void LayoutShadow(BlueprintNodeView view, VisualElement shadow)
        {
            float zoom = Zoom;
            shadow.style.left = Pan.x + view.Node.position.x * zoom + 4f * zoom;
            shadow.style.top = Pan.y + view.Node.position.y * zoom + 6f * zoom;
            shadow.style.width = view.Layout.Width * zoom;
            shadow.style.height = view.Layout.Height * zoom;
        }

        private void UpdateZoomLabel()
        {
            if (_zoomLabel != null)
            {
                _zoomLabel.text = Mathf.RoundToInt(Zoom * 100f) + "%";
            }
        }

        // ------------------------------------------------------- Coordinates & hit

        public Vector2 PanelToViewport(Vector2 panelPosition)
        {
            return _viewportLocal(panelPosition);
        }

        private Vector2 _viewportLocal(Vector2 panelPosition)
        {
            return this.WorldToLocal(panelPosition);
        }

        public Vector2 PanelToVirtual(Vector2 panelPosition)
        {
            return (this.WorldToLocal(panelPosition) - Pan) / Zoom;
        }

        public Vector2 VirtualToViewport(Vector2 virtualPosition)
        {
            return Pan + virtualPosition * Zoom;
        }

        public Vector2 GetViewportCenterVirtual()
        {
            float width = resolvedStyle.width;
            float height = resolvedStyle.height;
            if (float.IsNaN(width) || width <= 1f)
            {
                width = 900f;
            }

            if (float.IsNaN(height) || height <= 1f)
            {
                height = 500f;
            }

            return (new Vector2(width * 0.5f, height * 0.5f) - Pan) / Zoom;
        }

        public BlueprintPin GetPin(string nodeId, string pinId)
        {
            if (Graph == null)
            {
                return null;
            }

            BlueprintNode node = Graph.FindNode(nodeId);
            return node != null ? node.GetPin(pinId) : null;
        }

        public bool GetPinVirtualPosition(string nodeId, string pinId, out Vector2 position)
        {
            position = Vector2.zero;
            if (Graph == null)
            {
                return false;
            }

            BlueprintNode node = Graph.FindNode(nodeId);
            if (node == null)
            {
                return false;
            }

            BlueprintNodeLayout layout;
            BlueprintNodeView view;
            if (_nodeViews.TryGetValue(nodeId, out view))
            {
                layout = view.Layout;
            }
            else
            {
                layout = BlueprintNodeLayouts.Compute(node, Graph);
            }

            bool found;
            Vector2 anchor = layout.PinAnchor(pinId, out found);
            if (!found)
            {
                return false;
            }

            position = node.position + anchor;
            return true;
        }

        public bool GetPinViewportPosition(string nodeId, string pinId, out Vector2 position)
        {
            Vector2 virtualPosition;
            if (!GetPinVirtualPosition(nodeId, pinId, out virtualPosition))
            {
                position = Vector2.zero;
                return false;
            }

            position = Pan + virtualPosition * Zoom;
            return true;
        }

        private BlueprintPinView FindPinAtVirtual(Vector2 virtualPosition)
        {
            if (Graph == null)
            {
                return null;
            }

            BlueprintPinView best = null;
            float bestDistance = 15f * 15f;
            for (int i = Graph.nodes.Count - 1; i >= 0; i--)
            {
                BlueprintNode node = Graph.nodes[i];
                BlueprintNodeView view;
                if (node == null || !_nodeViews.TryGetValue(node.id, out view))
                {
                    continue;
                }

                foreach (KeyValuePair<string, BlueprintPinView> pair in view.PinViews)
                {
                    bool found;
                    Vector2 anchor = view.Layout.PinAnchor(pair.Key, out found);
                    if (!found)
                    {
                        continue;
                    }

                    Vector2 pinPosition = node.position + anchor;
                    float distance = (pinPosition - virtualPosition).sqrMagnitude;
                    if (distance <= bestDistance)
                    {
                        bestDistance = distance;
                        best = pair.Value;
                    }
                }
            }

            return best;
        }

        private string HitTestEdge(Vector2 panelPosition)
        {
            if (Graph == null)
            {
                return null;
            }

            Vector2 mouse = PanelToVirtual(panelPosition);
            float threshold = Mathf.Clamp(9f / Zoom, 7f, 20f);
            float bestDistance = threshold * threshold;
            string bestEdge = null;

            for (int i = 0; i < Graph.edges.Count; i++)
            {
                BlueprintEdge edge = Graph.edges[i];
                Vector2 from;
                Vector2 to;
                if (!GetPinVirtualPosition(edge.fromNodeId, edge.fromPinId, out from) || !GetPinVirtualPosition(edge.toNodeId, edge.toPinId, out to))
                {
                    continue;
                }

                Vector2 c1;
                Vector2 c2;
                BlueprintWireLayer.ControlPoints(from, to, 1f, out c1, out c2);

                for (int step = 1; step < 24; step++)
                {
                    Vector2 point = BlueprintWireLayer.Evaluate(from, c1, c2, to, step / 24f);
                    float distance = (point - mouse).sqrMagnitude;
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        bestEdge = edge.id;
                    }
                }
            }

            return bestEdge;
        }

        // -------------------------------------------------------------- Selection

        public void SelectNode(BlueprintNode node, bool additive)
        {
            if (Graph == null || node == null)
            {
                return;
            }

            bool changed = SelectedNodeId != node.id || SelectedEdgeId != null || SelectedVariableId != null;
            SelectedNodeId = node.id;
            SelectedEdgeId = null;
            SelectedVariableId = null;

            BlueprintNodeView view;
            if (_nodeViews.TryGetValue(node.id, out view))
            {
                view.BringToFront();
                VisualElement shadow;
                if (_shadows.TryGetValue(node.id, out shadow))
                {
                    shadow.BringToFront();
                }
            }

            UpdateSelectionVisuals();
            Window.OnSelectionChanged();
        }

        public void SelectNodeById(string nodeId)
        {
            if (Graph == null)
            {
                return;
            }

            BlueprintNode node = Graph.FindNode(nodeId);
            if (node != null)
            {
                SelectNode(node, false);
            }
        }

        public void SelectEdge(string edgeId)
        {
            if (Graph == null || string.IsNullOrEmpty(edgeId))
            {
                return;
            }

            SelectedNodeId = null;
            SelectedEdgeId = edgeId;
            SelectedVariableId = null;
            UpdateSelectionVisuals();
            Window.OnSelectionChanged();
        }

        public void SelectVariable(string variableId)
        {
            if (Graph == null)
            {
                return;
            }

            SelectedNodeId = null;
            SelectedEdgeId = null;
            SelectedVariableId = variableId;
            UpdateSelectionVisuals();
            Window.OnSelectionChanged();
        }

        public void ClearSelection()
        {
            bool had = SelectedNodeId != null || SelectedEdgeId != null || SelectedVariableId != null;
            ClearAllSelectionSilently();
            UpdateSelectionVisuals();
            if (had)
            {
                Window.OnSelectionChanged();
            }
        }

        private void ClearAllSelectionSilently()
        {
            SelectedNodeId = null;
            SelectedEdgeId = null;
            SelectedVariableId = null;
        }

        private void UpdateSelectionVisuals()
        {
            foreach (KeyValuePair<string, BlueprintNodeView> pair in _nodeViews)
            {
                pair.Value.SetSelected(pair.Key == SelectedNodeId);
            }

            _wires.Refresh();
        }

        // -------------------------------------------------------------- Undo/help

        public void BeginUndo(string label)
        {
            Window.BeginUndo(label);
        }

        public void Notify(string message, bool success = true)
        {
            Window.SetStatus(message, success ? UnrealBlocksWindow.StatusKind.Success : UnrealBlocksWindow.StatusKind.Warning);
        }

        public void NotifyGraphEdited(string status, bool structureChanged = false)
        {
            if (Graph != null)
            {
                Graph.dirty = true;
            }

            if (structureChanged)
            {
                Window.OnGraphStructureChanged(status);
            }
            else
            {
                Window.OnGraphEdited(status);
            }
        }

        // ------------------------------------------------------------ Pointer flow

        private void OnViewportPointerDown(PointerDownEvent evt)
        {
            if (evt.target != this)
            {
                return;
            }

            FocusViewport();
            if (Graph == null)
            {
                return;
            }

            Vector2 panel = new Vector2(evt.position.x, evt.position.y);
            if (evt.button == 0)
            {
                string edgeId = HitTestEdge(panel);
                if (!string.IsNullOrEmpty(edgeId))
                {
                    SelectEdge(edgeId);
                }
                else
                {
                    ClearSelection();
                }

                evt.StopPropagation();
            }
            else if (evt.button == 1 || evt.button == 2)
            {
                _interaction = Interaction.PanCandidate;
                _pointerId = evt.pointerId;
                _panStartMousePanel = panel;
                _panStart = Pan;
                _panMoved = false;
                _panButton = evt.button;
                this.CapturePointer(evt.pointerId);
                evt.StopPropagation();
            }
        }

        private void OnViewportPointerMove(PointerMoveEvent evt)
        {
            if (_interaction == Interaction.None)
            {
                return;
            }

            Vector2 panel = new Vector2(evt.position.x, evt.position.y);

            if (_interaction == Interaction.DragNode)
            {
                if (_dragNodeView == null)
                {
                    return;
                }

                Vector2 virtualMouse = PanelToVirtual(panel);
                Vector2 newPosition = virtualMouse - _dragOffset;
                newPosition.x = Mathf.Round(newPosition.x);
                newPosition.y = Mathf.Round(newPosition.y);
                if (newPosition != _dragNodeView.Node.position)
                {
                    _dragNodeView.Node.position = newPosition;
                    _dragNodeView.ApplyCanvasTransform(Pan, Zoom);
                    VisualElement shadow;
                    if (_shadows.TryGetValue(_dragNodeView.Node.id, out shadow))
                    {
                        LayoutShadow(_dragNodeView, shadow);
                    }

                    _wires.Refresh();
                }

                evt.StopPropagation();
            }
            else if (_interaction == Interaction.PanCandidate || _interaction == Interaction.Panning)
            {
                Vector2 delta = panel - _panStartMousePanel;
                if (!_panMoved && delta.magnitude > 4f)
                {
                    _panMoved = true;
                    _interaction = Interaction.Panning;
                }

                if (_panMoved)
                {
                    Pan = _panStart + delta;
                    LayoutCanvas();
                    Window.OnViewChanged(Pan, Zoom);
                }

                evt.StopPropagation();
            }
            else if (_interaction == Interaction.Connection)
            {
                UpdatePendingConnection(panel);
                evt.StopPropagation();
            }
        }

        private void OnViewportPointerUp(PointerUpEvent evt)
        {
            if (_interaction == Interaction.None)
            {
                return;
            }

            Vector2 panel = new Vector2(evt.position.x, evt.position.y);
            Interaction finished = _interaction;
            _interaction = Interaction.None;

            if (this.HasPointerCapture(evt.pointerId))
            {
                this.ReleasePointer(evt.pointerId);
            }

            _pointerId = -1;

            if (finished == Interaction.DragNode)
            {
                BlueprintNodeView view = _dragNodeView;
                _dragNodeView = null;
                if (view != null)
                {
                    NotifyGraphEdited("Moved " + BlueprintNodeCatalog.GetNodeTitle(view.Node, Graph));
                }
            }
            else if (finished == Interaction.Connection)
            {
                BlueprintPinView candidate = FindPinAtVirtual(PanelToVirtual(panel));
                CompleteConnection(candidate);
            }
            else if (finished == Interaction.PanCandidate)
            {
                if (!_panMoved && _panButton == 1)
                {
                    Vector2 virtualPosition = PanelToVirtual(panel);
                    Window.ShowNodePalette(panel, virtualPosition);
                }
            }

            evt.StopPropagation();
        }

        private void OnViewportPointerCancel(PointerCancelEvent evt)
        {
            if (_interaction == Interaction.None)
            {
                return;
            }

            if (this.HasPointerCapture(evt.pointerId))
            {
                this.ReleasePointer(evt.pointerId);
            }

            _interaction = Interaction.None;
            _pointerId = -1;
            _dragNodeView = null;
            ClearDropCandidate();
            HasPendingConnection = false;
            PendingDropInvalid = false;
            _wires.Refresh();
        }

        private void OnWheel(WheelEvent evt)
        {
            if (Graph == null)
            {
                return;
            }

            float steps = Mathf.Clamp(evt.delta.y, -4f, 4f);
            if (Mathf.Abs(steps) < 0.001f)
            {
                return;
            }

            float factor = Mathf.Pow(1.12f, steps);
            Vector2 localPivot = evt.localMousePosition;
            if (float.IsNaN(localPivot.x) || float.IsNaN(localPivot.y))
            {
                localPivot = new Vector2(resolvedStyle.width * 0.5f, resolvedStyle.height * 0.5f);
            }

            ZoomAt(Zoom * factor, localPivot);
            evt.StopPropagation();
            
        }

        public void BeginNodeDrag(BlueprintNodeView view, PointerDownEvent evt)
        {
            if (Graph == null || view == null)
            {
                return;
            }

            SelectNode(view.Node, false);
            FocusViewport();
            _dragNodeView = view;
            _dragOffset = PanelToVirtual(new Vector2(evt.position.x, evt.position.y)) - view.Node.position;
            _interaction = Interaction.DragNode;
            _pointerId = evt.pointerId;
            BeginUndo("Move " + BlueprintNodeCatalog.GetNodeTitle(view.Node, Graph));
            this.CapturePointer(evt.pointerId);
        }

        public void BeginConnection(BlueprintPinView pinView, PointerDownEvent evt)
        {
            if (Graph == null || pinView == null)
            {
                return;
            }

            FocusViewport();
            _interaction = Interaction.Connection;
            _pointerId = evt.pointerId;
            PendingNodeId = pinView.NodeView.Node.id;
            PendingPinId = pinView.Pin.id;
            _pendingFromInput = pinView.Pin.direction == BlueprintPinDirection.Input;
            HasPendingConnection = true;
            PendingDropInvalid = false;
            this.CapturePointer(evt.pointerId);
            UpdatePendingConnection(new Vector2(evt.position.x, evt.position.y));
        }

        private void UpdatePendingConnection(Vector2 panel)
        {
            Vector2 viewportLocal = this.WorldToLocal(panel);
            _pendingRawMouse = viewportLocal;
            Vector2 virtualMouse = (viewportLocal - Pan) / Zoom;
            BlueprintPinView candidate = FindPinAtVirtual(virtualMouse);
            BlueprintPin originPin = GetPin(PendingNodeId, PendingPinId);

            bool valid = false;
            if (candidate != null && originPin != null)
            {
                BlueprintPin candidatePin = candidate.Pin;
                valid = candidate.NodeView.Node.id != PendingNodeId
                    && candidatePin.direction != originPin.direction
                    && candidatePin.type == originPin.type;
            }

            if (_dropCandidate != candidate)
            {
                if (_dropCandidate != null)
                {
                    _dropCandidate.SetCandidate(0);
                }

                _dropCandidate = candidate;
                if (_dropCandidate != null)
                {
                    _dropCandidate.SetCandidate(valid ? 1 : 2);
                }
            }
            else if (_dropCandidate != null)
            {
                _dropCandidate.SetCandidate(valid ? 1 : 2);
            }

            PendingDropInvalid = candidate != null && !valid;
            if (candidate != null && valid)
            {
                Vector2 pinPosition;
                bool found = GetPinViewportPosition(candidate.NodeView.Node.id, candidate.Pin.id, out pinPosition);
                PendingMousePosition = found ? pinPosition : viewportLocal;
            }
            else
            {
                PendingMousePosition = viewportLocal;
            }

            _wires.Refresh();
        }

        private void ClearDropCandidate()
        {
            if (_dropCandidate != null)
            {
                _dropCandidate.SetCandidate(0);
                _dropCandidate = null;
            }
        }

        private void CompleteConnection(BlueprintPinView candidate)
        {
            ClearDropCandidate();
            HasPendingConnection = false;
            PendingDropInvalid = false;

            if (candidate == null)
            {
                _wires.Refresh();
                return;
            }

            BlueprintPin originPin = GetPin(PendingNodeId, PendingPinId);
            BlueprintPin targetPin = candidate.Pin;
            BlueprintNode originNode = Graph != null ? Graph.FindNode(PendingNodeId) : null;
            BlueprintNode targetNode = candidate.NodeView.Node;

            if (originPin == null || targetPin == null || originNode == null || targetNode == null || originNode.id == targetNode.id)
            {
                _wires.Refresh();
                return;
            }

            if (originPin.type != targetPin.type)
            {
                Notify("Those pins are different types. " + BlueprintGraph.BlueprintPinTypeLabel(originPin.type) + " cannot connect to " + BlueprintGraph.BlueprintPinTypeLabel(targetPin.type) + ".", false);
                _wires.Refresh();
                return;
            }

            if (originPin.direction == targetPin.direction)
            {
                Notify("Connect an output pin on the right to an input pin on the left.", false);
                _wires.Refresh();
                return;
            }

            BeginUndo("Connect Pins");
            string error;
            bool connected;
            if (originPin.direction == BlueprintPinDirection.Output)
            {
                connected = Graph.TryConnect(originNode.id, originPin.id, targetNode.id, targetPin.id, out error);
            }
            else
            {
                connected = Graph.TryConnect(targetNode.id, targetPin.id, originNode.id, originPin.id, out error);
            }

            if (!connected)
            {
                Notify(error, false);
                _wires.Refresh();
                return;
            }

            RefreshNodeView(originNode.id);
            RefreshNodeView(targetNode.id);
            Graph.dirty = true;
            Window.OnGraphStructureChanged("Connected " + originPin.label + " to " + targetPin.label);
        }

        // ------------------------------------------------------------- Commands

        public BlueprintNodeView AddNode(string type, Vector2 virtualPosition, Action<BlueprintNode> configure = null)
        {
            if (Graph == null)
            {
                return null;
            }

            BlueprintNodeDefinition definition = BlueprintNodeCatalog.Get(type);
            if (definition == null)
            {
                return null;
            }

            BeginUndo("Add " + definition.title);
            BlueprintNode node = Graph.AddNode(type, virtualPosition);
            if (node == null)
            {
                return null;
            }

            if (configure != null)
            {
                configure(node);
            }

            BlueprintNodeView view = CreateNodeView(node);
            RefreshPinConnections();
            _wires.Refresh();
            SelectedNodeId = node.id;
            SelectedEdgeId = null;
            SelectedVariableId = null;
            view.SetSelected(true);
            view.BringToFront();
            VisualElement shadow;
            if (_shadows.TryGetValue(node.id, out shadow))
            {
                shadow.BringToFront();
            }

            Window.OnGraphStructureChanged("Added " + BlueprintNodeCatalog.GetNodeTitle(node, Graph));
            return view;
        }

        public void DuplicateNode(string nodeId)
        {
            if (Graph == null)
            {
                return;
            }

            BlueprintNode source = Graph.FindNode(nodeId);
            if (source == null)
            {
                return;
            }

            BlueprintNodeDefinition definition = BlueprintNodeCatalog.Get(source.type);
            BeginUndo("Duplicate " + (definition != null ? definition.title : "Node"));
            BlueprintNode clone = Graph.AddNode(source.type, source.position + new Vector2(34f, 34f));
            if (clone == null)
            {
                return;
            }

            clone.text = source.text;
            clone.variableId = source.variableId;
            clone.prefab = source.prefab;
            for (int i = 0; i < source.pins.Count; i++)
            {
                BlueprintPin targetPin = clone.GetPin(source.pins[i].id);
                if (targetPin != null)
                {
                    targetPin.defaultValue = source.pins[i].defaultValue;
                }
            }

            if (source.type == BlueprintNodeCatalog.GetVariable || source.type == BlueprintNodeCatalog.SetVariable)
            {
                BlueprintNodeCatalog.RefreshVariableNode(Graph, clone);
            }

            CreateNodeView(clone);
            RefreshPinConnections();
            _wires.Refresh();
            SelectNode(clone, false);
            Window.OnGraphStructureChanged("Duplicated " + (definition != null ? definition.title : "Node"));
        }

        public void DeleteNode(string nodeId)
        {
            if (Graph == null)
            {
                return;
            }

            BlueprintNode node = Graph.FindNode(nodeId);
            if (node == null)
            {
                return;
            }

            BeginUndo("Delete " + BlueprintNodeCatalog.GetNodeTitle(node, Graph));
            string title = BlueprintNodeCatalog.GetNodeTitle(node, Graph);
            RemoveNodeView(nodeId);
            Graph.RemoveNode(nodeId);
            if (SelectedNodeId == nodeId)
            {
                SelectedNodeId = null;
            }

            RefreshPinConnections();
            _wires.Refresh();
            Window.OnGraphStructureChanged("Deleted " + title);
        }

        public void DeleteEdge(string edgeId)
        {
            if (Graph == null)
            {
                return;
            }

            BlueprintEdge edge = null;
            for (int i = 0; i < Graph.edges.Count; i++)
            {
                if (Graph.edges[i].id == edgeId)
                {
                    edge = Graph.edges[i];
                    break;
                }
            }

            if (edge == null)
            {
                return;
            }

            BeginUndo("Delete Wire");
            string fromNodeId = edge.fromNodeId;
            string toNodeId = edge.toNodeId;
            Graph.Disconnect(edgeId);
            if (SelectedEdgeId == edgeId)
            {
                SelectedEdgeId = null;
            }

            RefreshNodeView(fromNodeId);
            if (toNodeId != fromNodeId)
            {
                RefreshNodeView(toNodeId);
            }

            Window.OnGraphStructureChanged("Deleted wire");
        }

        public void DisconnectNode(string nodeId)
        {
            if (Graph == null)
            {
                return;
            }

            BlueprintNode node = Graph.FindNode(nodeId);
            if (node == null)
            {
                return;
            }

            BeginUndo("Disconnect " + BlueprintNodeCatalog.GetNodeTitle(node, Graph));
            HashSet<string> affected = new HashSet<string>();
            for (int i = Graph.edges.Count - 1; i >= 0; i--)
            {
                BlueprintEdge edge = Graph.edges[i];
                if (edge.fromNodeId == nodeId || edge.toNodeId == nodeId)
                {
                    affected.Add(edge.fromNodeId);
                    affected.Add(edge.toNodeId);
                    if (SelectedEdgeId == edge.id)
                    {
                        SelectedEdgeId = null;
                    }

                    Graph.edges.RemoveAt(i);
                }
            }

            Graph.dirty = true;
            foreach (string id in affected)
            {
                RefreshNodeView(id);
            }

            _wires.Refresh();
            Window.OnGraphStructureChanged("Disconnected " + BlueprintNodeCatalog.GetNodeTitle(node, Graph));
        }

        public void DeleteSelection()
        {
            if (SelectedNodeId != null)
            {
                DeleteNode(SelectedNodeId);
            }
            else if (SelectedEdgeId != null)
            {
                DeleteEdge(SelectedEdgeId);
            }
        }

        // ------------------------------------------------------------- View/zoom

        public void FocusViewport()
        {
            Focus();
        }

        public void SetViewState(Vector2 pan, float zoom)
        {
            Pan = pan;
            Zoom = Mathf.Clamp(zoom, MinZoom, MaxZoom);
            LayoutCanvas();
        }

        public void StepZoom(float delta)
        {
            float width = resolvedStyle.width;
            float height = resolvedStyle.height;
            Vector2 pivot = new Vector2(float.IsNaN(width) ? 450f : width * 0.5f, float.IsNaN(height) ? 260f : height * 0.5f);
            ZoomAt(Zoom + delta, pivot);
            FocusViewport();
        }

        public void ZoomAt(float targetZoom, Vector2 localPivot)
        {
            if (Graph == null)
            {
                return;
            }

            float newZoom = Mathf.Clamp(targetZoom, MinZoom, MaxZoom);
            if (Mathf.Approximately(newZoom, Zoom))
            {
                return;
            }

            Vector2 virtualPivot = (localPivot - Pan) / Zoom;
            Pan = localPivot - virtualPivot * newZoom;
            Zoom = newZoom;
            LayoutCanvas();
            Window.OnViewChanged(Pan, Zoom);
        }

        public void ZoomToFit()
        {
            if (Graph == null || Graph.nodes.Count == 0)
            {
                Pan = new Vector2(40f, 40f);
                Zoom = 1f;
                LayoutCanvas();
                Window.OnViewChanged(Pan, Zoom);
                return;
            }

            float viewWidth = resolvedStyle.width;
            float viewHeight = resolvedStyle.height;
            if (float.IsNaN(viewWidth) || viewWidth <= 20f || float.IsNaN(viewHeight) || viewHeight <= 20f)
            {
                return;
            }

            float minX = float.MaxValue;
            float minY = float.MaxValue;
            float maxX = float.MinValue;
            float maxY = float.MinValue;
            for (int i = 0; i < Graph.nodes.Count; i++)
            {
                BlueprintNode node = Graph.nodes[i];
                if (node == null)
                {
                    continue;
                }

                BlueprintNodeLayout layout = BlueprintNodeLayouts.Compute(node, Graph);
                minX = Mathf.Min(minX, node.position.x);
                minY = Mathf.Min(minY, node.position.y);
                maxX = Mathf.Max(maxX, node.position.x + layout.Width);
                maxY = Mathf.Max(maxY, node.position.y + layout.Height);
            }

            if (minX > maxX || minY > maxY)
            {
                return;
            }

            float contentWidth = Mathf.Max(1f, maxX - minX);
            float contentHeight = Mathf.Max(1f, maxY - minY);
            float paddingX = 48f;
            float paddingY = 76f;
            float fitZoom = Mathf.Min((viewWidth - paddingX * 2f) / contentWidth, (viewHeight - paddingY * 2f) / contentHeight);
            fitZoom = Mathf.Clamp(fitZoom, MinZoom, 1.1f);

            Zoom = fitZoom;
            Vector2 contentSize = new Vector2(contentWidth, contentHeight) * Zoom;
            Vector2 topLeft = new Vector2((viewWidth - contentSize.x) * 0.5f, (viewHeight - contentSize.y) * 0.5f);
            Pan = topLeft - new Vector2(minX, minY) * Zoom;
            LayoutCanvas();
            Window.OnViewChanged(Pan, Zoom);
        }
    }
}
