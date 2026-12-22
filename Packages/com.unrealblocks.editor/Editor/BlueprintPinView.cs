using UnityEngine;
using UnityEngine.UIElements;

namespace UnrealBlocks
{
    /// <summary>
    /// The small round pin on a node edge. Data pins are colored circles; execution
    /// pins are white arrows, like Unreal Engine 5.
    /// </summary>
    public sealed class BlueprintPinView : VisualElement
    {
        public readonly BlueprintNodeView NodeView;
        public readonly BlueprintPin Pin;

        private bool _connected;
        private bool _hover;
        private int _candidate; // 0 = none, 1 = valid drop, 2 = invalid drop

        public BlueprintPinView(BlueprintNodeView nodeView, BlueprintPin pin, float centerY)
        {
            NodeView = nodeView;
            Pin = pin;
            pickingMode = PickingMode.Position;
            focusable = false;
            tooltip = pin.label + "  (" + BlueprintGraph.BlueprintPinTypeLabel(pin.type) + ")";

            float size = BlueprintNodeLayout.PinSize;
            style.position = Position.Absolute;
            style.width = size;
            style.height = size;
            style.top = centerY - size * 0.5f;
            if (pin.direction == BlueprintPinDirection.Input)
            {
                style.left = -size * 0.5f;
            }
            else
            {
                style.right = -size * 0.5f;
            }

            generateVisualContent += Draw;

            RegisterCallback<PointerDownEvent>(OnPointerDown);
            RegisterCallback<PointerEnterEvent>(OnPointerEnter);
            RegisterCallback<PointerLeaveEvent>(OnPointerLeave);
        }

        private void OnPointerDown(PointerDownEvent evt)
        {
            evt.StopPropagation();
            if (evt.button == 0)
            {
                NodeView.GraphView.BeginConnection(this, evt);
            }
        }

        private void OnPointerEnter(PointerEnterEvent evt)
        {
            _hover = true;
            MarkDirtyRepaint();
        }

        private void OnPointerLeave(PointerLeaveEvent evt)
        {
            _hover = false;
            MarkDirtyRepaint();
        }

        public void SetConnected(bool connected)
        {
            if (_connected != connected)
            {
                _connected = connected;
                MarkDirtyRepaint();
            }
        }

        public void SetCandidate(int candidate)
        {
            if (_candidate != candidate)
            {
                _candidate = candidate;
                MarkDirtyRepaint();
            }
        }

        public void Refresh()
        {
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext context)
        {
            Painter2D painter = context.painter2D;
            const float size = BlueprintNodeLayout.PinSize;
            Vector2 center = new Vector2(size * 0.5f, size * 0.5f);

            if (Pin.type == BlueprintPinType.Execution)
            {
                DrawExecPin(painter, center);
            }
            else
            {
                DrawDataPin(painter, center);
            }

            if (_candidate != 0)
            {
                Color ring = _candidate == 1 ? BlueprintTheme.Success : BlueprintTheme.Error;
                StrokeCircle(painter, center, 8f, ring, 2f);
            }
            else if (_hover)
            {
                StrokeCircle(painter, center, 8f, new Color(1f, 1f, 1f, 0.55f), 1.4f);
            }
        }

        private void DrawExecPin(Painter2D painter, Vector2 center)
        {
            Color fill = _connected ? Color.white : BlueprintTheme.Hex("#DCDCDC");
            Color stroke = BlueprintTheme.Hex("#0A0A0B");

            // Right-pointing chevron arrow, the Unreal execution pin shape.
            Vector2[] points =
            {
                center + new Vector2(-5.6f, -4.6f),
                center + new Vector2(-0.6f, -4.6f),
                center + new Vector2(5.8f, 0f),
                center + new Vector2(-0.6f, 4.6f),
                center + new Vector2(-5.6f, 4.6f),
                center + new Vector2(-0.4f, 0f)
            };

            FillPolygon(painter, points, fill);
            StrokePolygon(painter, points, stroke, 1.5f, true);
        }

        private void DrawDataPin(Painter2D painter, Vector2 center)
        {
            Color pinColor = BlueprintTheme.PinColor(Pin.type);
            if (_connected)
            {
                FillCircle(painter, center, 5.4f, pinColor);
                StrokeCircle(painter, center, 5.4f, BlueprintTheme.Hex("#08090A"), 1.5f);
            }
            else
            {
                FillCircle(painter, center, 4.8f, BlueprintTheme.Hex("#16171A"));
                StrokeCircle(painter, center, 4.8f, pinColor, 2.1f);
            }

            // Small highlight for a premium, glassy look.
            FillCircle(painter, center + new Vector2(-1.4f, -1.6f), 1.4f, new Color(1f, 1f, 1f, _connected ? 0.28f : 0.12f));
        }

        private static void FillCircle(Painter2D painter, Vector2 center, float radius, Color color)
        {
            painter.fillColor = color;
            painter.BeginPath();
            painter.Arc(center, radius, new Angle(0f, AngleUnit.Degree), new Angle(360f, AngleUnit.Degree), ArcDirection.Clockwise);
            painter.ClosePath();
            painter.Fill();
        }

        private static void StrokeCircle(Painter2D painter, Vector2 center, float radius, Color color, float width)
        {
            painter.strokeColor = color;
            painter.lineWidth = width;
            painter.BeginPath();
            painter.Arc(center, radius, new Angle(0f, AngleUnit.Degree), new Angle(360f, AngleUnit.Degree), ArcDirection.Clockwise);
            painter.ClosePath();
            painter.Stroke();
        }

        private static void FillPolygon(Painter2D painter, Vector2[] points, Color color)
        {
            painter.fillColor = color;
            painter.BeginPath();
            painter.MoveTo(points[0]);
            for (int i = 1; i < points.Length; i++)
            {
                painter.LineTo(points[i]);
            }

            painter.ClosePath();
            painter.Fill();
        }

        private static void StrokePolygon(Painter2D painter, Vector2[] points, Color color, float width, bool closed)
        {
            painter.strokeColor = color;
            painter.lineWidth = width;
            painter.lineJoin = LineJoin.Round;
            painter.BeginPath();
            painter.MoveTo(points[0]);
            for (int i = 1; i < points.Length; i++)
            {
                painter.LineTo(points[i]);
            }

            if (closed)
            {
                painter.ClosePath();
            }

            painter.Stroke();
        }
    }
}
