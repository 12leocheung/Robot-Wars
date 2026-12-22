using UnityEngine;
using UnityEngine.UIElements;

namespace UnrealBlocks
{
    /// <summary>Draws all wires behind the nodes as smooth bezier curves, Unreal style.</summary>
    public sealed class BlueprintWireLayer : VisualElement
    {
        private readonly BlueprintGraphView _graphView;

        public BlueprintWireLayer(BlueprintGraphView graphView)
        {
            _graphView = graphView;
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = 0f;
            style.top = 0f;
            style.right = 0f;
            style.bottom = 0f;
            generateVisualContent += Draw;
        }

        public void Refresh()
        {
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext context)
        {
            BlueprintGraph graph = _graphView.Graph;
            if (graph == null)
            {
                return;
            }

            Painter2D painter = context.painter2D;
            float zoom = _graphView.Zoom;
            for (int i = 0; i < graph.edges.Count; i++)
            {
                BlueprintEdge edge = graph.edges[i];
                Vector2 from;
                Vector2 to;
                bool fromFound = _graphView.GetPinViewportPosition(edge.fromNodeId, edge.fromPinId, out from);
                bool toFound = _graphView.GetPinViewportPosition(edge.toNodeId, edge.toPinId, out to);
                if (!fromFound || !toFound)
                {
                    continue;
                }

                BlueprintPin fromPin = _graphView.GetPin(edge.fromNodeId, edge.fromPinId);
                bool isExec = fromPin != null && fromPin.type == BlueprintPinType.Execution;
                Color color = isExec ? BlueprintTheme.Hex("#F1F1F1") : BlueprintTheme.PinColor(fromPin != null ? fromPin.type : BlueprintPinType.Float);
                bool selected = edge.id == _graphView.SelectedEdgeId;
                float thickness = isExec ? 3.1f : 2.7f;
                DrawWire(painter, from, to, color, thickness, zoom, selected, 1f);
            }

            if (_graphView.HasPendingConnection)
            {
                Vector2 from;
                _graphView.GetPinViewportPosition(_graphView.PendingNodeId, _graphView.PendingPinId, out from);
                Vector2 to = _graphView.PendingMousePosition;
                BlueprintPin fromPin = _graphView.GetPin(_graphView.PendingNodeId, _graphView.PendingPinId);
                Color color = fromPin != null && fromPin.type != BlueprintPinType.Execution
                    ? BlueprintTheme.PinColor(fromPin.type)
                    : BlueprintTheme.Hex("#F1F1F1");
                if (_graphView.PendingDropInvalid)
                {
                    color = BlueprintTheme.Error;
                }

                DrawWire(painter, from, to, color, 2.8f, zoom, false, 0.95f);
            }
        }

        private static void DrawWire(Painter2D painter, Vector2 from, Vector2 to, Color color, float thickness, float zoom, bool selected, float alpha)
        {
            Vector2 control1;
            Vector2 control2;
            ControlPoints(from, to, zoom, out control1, out control2);

            float core = Mathf.Max(1.25f, thickness * zoom);
            Color outline = new Color(0.02f, 0.02f, 0.025f, 0.72f * alpha);

            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;

            // Soft drop shadow.
            StrokeBezier(painter, from + new Vector2(0f, 1.5f), control1 + new Vector2(0f, 1.5f), control2 + new Vector2(0f, 1.5f), to + new Vector2(0f, 1.5f), new Color(0f, 0f, 0f, 0.35f * alpha), core + 4f);

            if (selected)
            {
                StrokeBezier(painter, from, control1, control2, to, BlueprintUi.WithAlpha(BlueprintTheme.Accent, 0.55f * alpha), core + 7f);
            }

            StrokeBezier(painter, from, control1, control2, to, outline, core + 2.6f);
            StrokeBezier(painter, from, control1, control2, to, BlueprintUi.WithAlpha(color, alpha), core);
        }

        public static void ControlPoints(Vector2 from, Vector2 to, float zoom, out Vector2 control1, out Vector2 control2)
        {
            float dx = to.x - from.x;
            if (dx < -8f * zoom)
            {
                // Backward wire: make a wide loop to the right, like an Unreal wire
                // that returns to a node on a lower row. The arc stays outside the
                // source node so it does not look like it starts at a lower pin.
                float loop = Mathf.Clamp(Mathf.Abs(dx) * 0.42f + 70f * zoom, 120f * zoom, 260f * zoom);
                control1 = new Vector2(from.x + loop, from.y + 150f * zoom);
                control2 = new Vector2(to.x - loop * 0.7f, to.y + 40f * zoom);
                return;
            }

            float distance = Mathf.Clamp(dx * 0.5f, 46f * zoom, 170f * zoom);
            // Keep the curve readable even when pins are close together.
            distance = Mathf.Max(distance, 26f * zoom);
            control1 = new Vector2(from.x + distance, from.y);
            control2 = new Vector2(to.x - distance, to.y);
        }

        private static void StrokeBezier(Painter2D painter, Vector2 from, Vector2 c1, Vector2 c2, Vector2 to, Color color, float width)
        {
            painter.strokeColor = color;
            painter.lineWidth = width;
            painter.BeginPath();
            painter.MoveTo(from);
            painter.BezierCurveTo(c1, c2, to);
            painter.Stroke();
        }

        public static Vector2 Evaluate(Vector2 from, Vector2 c1, Vector2 c2, Vector2 to, float t)
        {
            float u = 1f - t;
            float tt = t * t;
            float uu = u * u;
            float uuu = uu * u;
            float ttt = tt * t;
            return uuu * from + 3f * uu * t * c1 + 3f * u * tt * c2 + ttt * to;
        }
    }
}
