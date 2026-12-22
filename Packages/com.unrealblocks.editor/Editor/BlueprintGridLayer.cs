using UnityEngine;
using UnityEngine.UIElements;

namespace UnrealBlocks
{
    /// <summary>Draws the Blueprint grid. The grid follows pan and zoom.</summary>
    public sealed class BlueprintGridLayer : VisualElement
    {
        private float _zoom = 1f;
        private Vector2 _pan;

        public BlueprintGridLayer()
        {
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = 0f;
            style.top = 0f;
            style.right = 0f;
            style.bottom = 0f;
            generateVisualContent += Draw;
        }

        public void SetView(float zoom, Vector2 pan)
        {
            _zoom = Mathf.Max(0.1f, zoom);
            _pan = pan;
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext context)
        {
            float width = resolvedStyle.width;
            float height = resolvedStyle.height;
            if (width <= 1f || height <= 1f || float.IsNaN(width) || float.IsNaN(height))
            {
                return;
            }

            Painter2D painter = context.painter2D;
            float step = 24f * _zoom;
            if (step < 1f)
            {
                return;
            }

            Color minor = new Color(1f, 1f, 1f, 0.022f);
            Color major = new Color(1f, 1f, 1f, 0.055f);
            int drawEvery = step < 10f ? 4 : 1;

            float startX = _pan.x % step;
            if (startX > 0f)
            {
                startX -= step;
            }

            int xIndex = Mathf.FloorToInt((0f - _pan.x) / step);
            for (float x = startX; x < width + step; x += step)
            {
                bool isMajor = Mod(xIndex, 4) == 0;
                if (isMajor || drawEvery == 1)
                {
                    painter.strokeColor = isMajor ? major : minor;
                    painter.lineWidth = 1f;
                    painter.BeginPath();
                    painter.MoveTo(new Vector2(Mathf.Round(x) + 0.5f, 0f));
                    painter.LineTo(new Vector2(Mathf.Round(x) + 0.5f, height));
                    painter.Stroke();
                }

                xIndex++;
            }

            float startY = _pan.y % step;
            if (startY > 0f)
            {
                startY -= step;
            }

            int yIndex = Mathf.FloorToInt((0f - _pan.y) / step);
            for (float y = startY; y < height + step; y += step)
            {
                bool isMajor = Mod(yIndex, 4) == 0;
                if (isMajor || drawEvery == 1)
                {
                    painter.strokeColor = isMajor ? major : minor;
                    painter.lineWidth = 1f;
                    painter.BeginPath();
                    painter.MoveTo(new Vector2(0f, Mathf.Round(y) + 0.5f));
                    painter.LineTo(new Vector2(width, Mathf.Round(y) + 0.5f));
                    painter.Stroke();
                }

                yIndex++;
            }

            // Soft vignette edges, like the Unreal graph background.
            Color edge = new Color(0f, 0f, 0f, 0.25f);
            painter.strokeColor = edge;
            painter.lineWidth = 2f;
            painter.BeginPath();
            painter.MoveTo(new Vector2(0f, 0f));
            painter.LineTo(new Vector2(width, 0f));
            painter.MoveTo(new Vector2(0f, 0f));
            painter.LineTo(new Vector2(0f, height));
            painter.Stroke();
        }

        private static int Mod(int value, int modulo)
        {
            int result = value % modulo;
            return result < 0 ? result + modulo : result;
        }
    }
}
