using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace UnrealBlocks
{
    /// <summary>Small helpers for building UI Toolkit elements in code.</summary>
    public static class BlueprintUi
    {
        /// <summary>Adds every space-separated class name. UI Toolkit does not split them for us.</summary>
        public static void AddClasses(VisualElement element, string classes)
        {
            if (element == null || string.IsNullOrEmpty(classes))
            {
                return;
            }

            string[] parts = classes.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                element.AddToClassList(parts[i]);
            }
        }

        public static Label Label(string text, string ussClass)
        {
            Label label = new Label(text);
            AddClasses(label, ussClass);
            return label;
        }

        public static Button Button(string text, string ussClass, Action onClick)
        {
            Button button = new Button(onClick) { text = text, focusable = false };
            AddClasses(button, ussClass);
            return button;
        }

        public static Button IconButton(string tooltip, string text, string ussClass, Action onClick)
        {
            Button button = new Button(onClick) { text = text, tooltip = tooltip, focusable = false };
            AddClasses(button, ussClass);
            return button;
        }

        public static Image Icon(string iconName, float size, string ussClass = null)
        {
            Image image = new Image
            {
                image = BlueprintTheme.LoadIcon(iconName),
                scaleMode = ScaleMode.ScaleToFit,
                pickingMode = PickingMode.Ignore
            };
            image.style.width = size;
            image.style.height = size;
            AddClasses(image, ussClass);
            return image;
        }

        public static VisualElement Row(string ussClass = null)
        {
            VisualElement row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            AddClasses(row, ussClass);
            return row;
        }

        public static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        public static void SetBorder(VisualElement element, Color color, float width = 1f)
        {
            element.style.borderLeftWidth = width;
            element.style.borderRightWidth = width;
            element.style.borderTopWidth = width;
            element.style.borderBottomWidth = width;
            element.style.borderLeftColor = color;
            element.style.borderRightColor = color;
            element.style.borderTopColor = color;
            element.style.borderBottomColor = color;
        }

        public static void SetPickingIgnore(VisualElement element)
        {
            element.pickingMode = PickingMode.Ignore;
        }
    }
}
