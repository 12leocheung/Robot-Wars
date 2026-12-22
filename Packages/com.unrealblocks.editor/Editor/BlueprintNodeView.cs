using System.Collections.Generic;
using System.Globalization;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace UnrealBlocks
{
    /// <summary>
    /// One Unreal-style node card: colored header, bold title, icon, pins and
    /// inline value editors on unconnected input pins.
    /// </summary>
    public sealed class BlueprintNodeView : VisualElement
    {
        public readonly BlueprintGraphView GraphView;
        public readonly BlueprintGraph Graph;
        public readonly BlueprintNode Node;
        public readonly Dictionary<string, BlueprintPinView> PinViews = new Dictionary<string, BlueprintPinView>();

        public BlueprintNodeLayout Layout { get; private set; }
        public bool IsSelected { get; private set; }

        private bool _building;
        private VisualElement _header;

        public BlueprintNodeView(BlueprintGraphView graphView, BlueprintGraph graph, BlueprintNode node)
        {
            GraphView = graphView;
            Graph = graph;
            Node = node;

            focusable = false;
            pickingMode = PickingMode.Position;
            AddToClassList("ub-node");
            style.transformOrigin = new StyleTransformOrigin(new TransformOrigin(0f, 0f, 0f));

            BlueprintNodeDefinition definition = BlueprintNodeCatalog.Get(node.type);
            tooltip = definition != null ? definition.description : string.Empty;

            RegisterCallback<PointerDownEvent>(OnRootPointerDown);
            this.AddManipulator(new ContextualMenuManipulator(PopulateContextMenu));

            Build();
        }

        public void Refresh()
        {
            Build();
        }

        public void SetSelected(bool selected)
        {
            IsSelected = selected;
            EnableInClassList("ub-node-selected", selected);
        }

        public void ApplyCanvasTransform(Vector2 pan, float zoom)
        {
            style.left = pan.x + Node.position.x * zoom;
            style.top = pan.y + Node.position.y * zoom;
            style.scale = new StyleScale(new Scale(new Vector3(zoom, zoom, 1f)));
        }

        private void OnRootPointerDown(PointerDownEvent evt)
        {
            if (evt.button != 0 && evt.button != 1)
            {
                return;
            }

            if (evt.button == 0)
            {
                GraphView.SelectNode(Node, false);
                GraphView.FocusViewport();
            }
            else
            {
                GraphView.SelectNode(Node, false);
            }

            // Keep clicks on the node from deselecting it or starting a canvas pan.
            evt.StopPropagation();
        }

        private void OnHeaderPointerDown(PointerDownEvent evt)
        {
            if (evt.button == 0)
            {
                evt.StopPropagation();
                GraphView.BeginNodeDrag(this, evt);
            }
        }

        private void PopulateContextMenu(ContextualMenuPopulateEvent evt)
        {
            GraphView.SelectNode(Node, false);
            evt.menu.AppendAction("Duplicate", action => GraphView.DuplicateNode(Node.id));
            evt.menu.AppendAction("Disconnect All Wires", action => GraphView.DisconnectNode(Node.id));
            evt.menu.AppendSeparator();
            evt.menu.AppendAction("Delete", action => GraphView.DeleteNode(Node.id));
        }

        private void Build()
        {
            _building = true;
            Clear();
            PinViews.Clear();

            Layout = BlueprintNodeLayouts.Compute(Node, Graph);
            style.width = Layout.Width;
            style.height = Layout.Height;

            BuildHeader();
            BuildPrimaryExecRow();
            BuildRemainingRows();

            EnableInClassList("ub-node-selected", IsSelected);
            _building = false;
        }

        private void BuildHeader()
        {
            BlueprintNodeDefinition definition = BlueprintNodeCatalog.Get(Node.type);
            _header = new VisualElement();
            _header.AddToClassList("ub-node-header");
            _header.style.backgroundColor = BlueprintTheme.HeaderColor(Node, Graph);
            _header.RegisterCallback<PointerDownEvent>(OnHeaderPointerDown);

            Image icon = BlueprintUi.Icon(definition != null ? definition.icon : "function", 16f, "ub-node-icon");
            _header.Add(icon);

            Label title = BlueprintUi.Label(BlueprintNodeCatalog.GetNodeTitle(Node, Graph), "ub-node-title");
            _header.Add(title);

            Add(_header);
        }

        private BlueprintPinView AddPin(BlueprintPin pin, float centerY)
        {
            BlueprintPinView view = new BlueprintPinView(this, pin, centerY);
            PinViews[pin.id] = view;
            Add(view);
            return view;
        }

        private void BuildPrimaryExecRow()
        {
            if (!Layout.HasExecRow)
            {
                return;
            }

            BlueprintPin input = Layout.PrimaryExecInput;
            BlueprintPin output = Layout.PrimaryExecOutput;
            VisualElement row = new VisualElement();
            row.AddToClassList("ub-pin-row");
            row.style.top = Layout.ExecCenterY - BlueprintNodeLayout.RowHeight * 0.5f;
            row.style.justifyContent = input == null ? Justify.FlexEnd : Justify.SpaceBetween;

            if (input != null)
            {
                Label label = BlueprintUi.Label(input.label, "ub-pin-label");
                label.style.color = Color.white;
                row.Add(label);
                AddPin(input, Layout.ExecCenterY);
            }

            if (output != null)
            {
                Label label = BlueprintUi.Label(output.label, "ub-pin-label");
                label.style.color = Color.white;
                label.style.unityTextAlign = TextAnchor.MiddleRight;
                if (input != null)
                {
                    label.style.marginLeft = 10f;
                }

                row.Add(label);
                AddPin(output, Layout.ExecCenterY);
            }

            Add(row);
        }

        private void BuildRemainingRows()
        {
            for (int i = 0; i < Layout.Rows.Count; i++)
            {
                BlueprintNodeRow layoutRow = Layout.Rows[i];
                BlueprintPin pin = layoutRow.Pin;
                if (pin == Layout.PrimaryExecInput || pin == Layout.PrimaryExecOutput)
                {
                    continue;
                }

                bool isInput = pin.direction == BlueprintPinDirection.Input;
                VisualElement row = new VisualElement();
                row.AddToClassList("ub-pin-row");
                row.style.top = layoutRow.CenterY - BlueprintNodeLayout.RowHeight * 0.5f;
                row.style.justifyContent = isInput ? Justify.FlexStart : Justify.FlexEnd;

                Label label = BlueprintUi.Label(pin.label, "ub-pin-label");
                if (!isInput)
                {
                    label.style.unityTextAlign = TextAnchor.MiddleRight;
                }
                else if (layoutRow.IsExec)
                {
                    label.style.color = Color.white;
                }

                row.Add(label);

                if (isInput && !layoutRow.IsExec)
                {
                    BuildInlineEditor(row, pin);
                }

                Add(row);
                AddPin(pin, layoutRow.CenterY);
            }
        }

        private void BuildInlineEditor(VisualElement row, BlueprintPin pin)
        {
            // Connected inputs take their value from the wire. Do not show a value box.
            if (Graph.FindEdgeInto(Node.id, pin.id) != null)
            {
                return;
            }

            switch (pin.type)
            {
                case BlueprintPinType.Bool:
                    BuildBoolEditor(row, pin);
                    break;
                case BlueprintPinType.Integer:
                    BuildNumberEditor(row, pin, true);
                    break;
                case BlueprintPinType.Float:
                    BuildNumberEditor(row, pin, false);
                    break;
                case BlueprintPinType.String:
                    BuildStringEditor(row, pin);
                    break;
                case BlueprintPinType.Vector:
                case BlueprintPinType.Rotator:
                    BuildVectorEditor(row, pin);
                    break;
                case BlueprintPinType.Color:
                    BuildColorEditor(row, pin);
                    break;
                case BlueprintPinType.Class:
                    BuildClassEditor(row, pin);
                    break;
                case BlueprintPinType.Actor:
                    BuildActorDefault(row, pin);
                    break;
            }
        }

        private void BuildBoolEditor(VisualElement row, BlueprintPin pin)
        {
            bool initial = BlueprintValueUtil.ParseBool(pin.defaultValue, false);
            Toggle toggle = new Toggle { value = initial, focusable = false };
            toggle.AddToClassList("ub-pin-field-bool");
            toggle.style.marginLeft = 5f;
            toggle.style.marginTop = 0f;
            toggle.style.marginBottom = 0f;
            toggle.style.marginRight = 0f;
            toggle.RegisterValueChangedCallback(evt =>
            {
                if (_building)
                {
                    return;
                }

                GraphView.BeginUndo("Edit " + pin.label);
                pin.defaultValue = evt.newValue ? "true" : "false";
                GraphView.NotifyGraphEdited("Set " + pin.label + " to " + pin.defaultValue);
            });
            row.Add(toggle);
        }

        private void BuildNumberEditor(VisualElement row, BlueprintPin pin, bool integer)
        {
            TextField field = new TextField { value = pin.defaultValue, isDelayed = true, focusable = true };
            field.AddToClassList("ub-pin-field");
            field.style.width = 68f;
            field.RegisterCallback<ChangeEvent<string>>(evt =>
            {
                if (_building)
                {
                    return;
                }

                if (integer)
                {
                    int parsed;
                    if (!BlueprintValueUtil.TryParseInt(evt.newValue, out parsed))
                    {
                        field.SetValueWithoutNotify(pin.defaultValue);
                        GraphView.Notify("Enter a whole number for " + pin.label + ".", false);
                        return;
                    }

                    GraphView.BeginUndo("Edit " + pin.label);
                    pin.defaultValue = parsed.ToString(CultureInfo.InvariantCulture);
                }
                else
                {
                    float parsed;
                    if (!BlueprintValueUtil.TryParseFloat(evt.newValue, out parsed))
                    {
                        field.SetValueWithoutNotify(pin.defaultValue);
                        GraphView.Notify("Enter a number for " + pin.label + ".", false);
                        return;
                    }

                    GraphView.BeginUndo("Edit " + pin.label);
                    pin.defaultValue = parsed.ToString("0.######", CultureInfo.InvariantCulture);
                }

                GraphView.NotifyGraphEdited("Set " + pin.label + " to " + pin.defaultValue);
            });
            row.Add(field);
        }

        private void BuildStringEditor(VisualElement row, BlueprintPin pin)
        {
            TextField field = new TextField { value = pin.defaultValue, isDelayed = true, focusable = true };
            field.AddToClassList("ub-pin-field");
            field.AddToClassList("ub-pin-field-string");
            field.style.flexGrow = 1f;
            field.style.minWidth = 40f;
            field.RegisterCallback<ChangeEvent<string>>(evt =>
            {
                if (_building)
                {
                    return;
                }

                GraphView.BeginUndo("Edit " + pin.label);
                pin.defaultValue = evt.newValue ?? string.Empty;
                GraphView.NotifyGraphEdited("Edit " + pin.label);
            });
            row.Add(field);
        }

        private void BuildVectorEditor(VisualElement row, BlueprintPin pin)
        {
            Vector3 value = BlueprintValueUtil.ParseVector3(pin.defaultValue, Vector3.zero);
            VisualElement group = new VisualElement();
            group.AddToClassList("ub-vector-fields");

            string[] axisNames = { "X", "Y", "Z" };
            for (int axis = 0; axis < 3; axis++)
            {
                int capturedAxis = axis;
                float axisValue = axis == 0 ? value.x : (axis == 1 ? value.y : value.z);
                TextField field = new TextField { value = axisValue.ToString("0.###", CultureInfo.InvariantCulture), isDelayed = true, focusable = true };
                field.AddToClassList("ub-pin-field");
                field.AddToClassList("ub-vector-field");
                field.RegisterCallback<ChangeEvent<string>>(evt =>
                {
                    if (_building)
                    {
                        return;
                    }

                    float parsed;
                    if (!BlueprintValueUtil.TryParseFloat(evt.newValue, out parsed))
                    {
                        Vector3 current = BlueprintValueUtil.ParseVector3(pin.defaultValue, Vector3.zero);
                        float fallback = capturedAxis == 0 ? current.x : (capturedAxis == 1 ? current.y : current.z);
                        field.SetValueWithoutNotify(fallback.ToString("0.###", CultureInfo.InvariantCulture));
                        GraphView.Notify("Enter a number for " + axisNames[capturedAxis] + ".", false);
                        return;
                    }

                    Vector3 updated = BlueprintValueUtil.ParseVector3(pin.defaultValue, Vector3.zero);
                    if (capturedAxis == 0)
                    {
                        updated.x = parsed;
                    }
                    else if (capturedAxis == 1)
                    {
                        updated.y = parsed;
                    }
                    else
                    {
                        updated.z = parsed;
                    }

                    GraphView.BeginUndo("Edit " + pin.label);
                    pin.defaultValue = BlueprintValueUtil.FormatVector3(updated);
                    GraphView.NotifyGraphEdited("Set " + pin.label + " to " + pin.defaultValue);
                });
                group.Add(field);
            }

            row.Add(group);
        }

        private void BuildColorEditor(VisualElement row, BlueprintPin pin)
        {
            Color initial = BlueprintValueUtil.ParseColor(pin.defaultValue, Color.white);
            ColorField field = new ColorField { value = initial, showAlpha = true, focusable = true };
            field.AddToClassList("ub-pin-field-color");
            field.style.flexGrow = 1f;
            field.style.marginLeft = 5f;
            field.RegisterCallback<ChangeEvent<Color>>(evt =>
            {
                if (_building)
                {
                    return;
                }

                GraphView.BeginUndo("Edit " + pin.label);
                pin.defaultValue = BlueprintValueUtil.ColorToHex(evt.newValue);
                GraphView.NotifyGraphEdited("Set " + pin.label + " to " + pin.defaultValue);
            });
            row.Add(field);
        }

        private void BuildClassEditor(VisualElement row, BlueprintPin pin)
        {
            ObjectField field = new ObjectField
            {
                objectType = typeof(GameObject),
                allowSceneObjects = false,
                value = Node.prefab,
                focusable = true
            };
            field.AddToClassList("ub-pin-field");
            field.AddToClassList("ub-pin-field-object");
            field.style.flexGrow = 1f;
            field.style.minWidth = 60f;
            field.RegisterCallback<ChangeEvent<UnityEngine.Object>>(evt =>
            {
                if (_building)
                {
                    return;
                }

                GraphView.BeginUndo("Set Spawn Class");
                Node.prefab = evt.newValue as GameObject;
                GraphView.NotifyGraphEdited(Node.prefab != null ? "Spawn Class set to " + Node.prefab.name : "Cleared Spawn Class");
            });
            row.Add(field);
        }

        private void BuildActorDefault(VisualElement row, BlueprintPin pin)
        {
            Label self = BlueprintUi.Label("self", "ub-default-text");
            self.style.flexGrow = 0f;
            row.Add(self);
        }
    }
}
