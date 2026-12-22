using UnityEditor;
using UnityEngine;

namespace UnrealBlocks
{
    /// <summary>Unreal Engine 5 inspired colors and package paths.</summary>
    public static class BlueprintTheme
    {
        public static readonly Color WindowBackground = Hex("#111214");
        public static readonly Color PanelBackground = Hex("#1A1B1E");
        public static readonly Color PanelRaised = Hex("#202226");
        public static readonly Color PanelBorder = Hex("#0C0D0F");
        public static readonly Color GraphBackground = Hex("#16171A");
        public static readonly Color TextPrimary = Hex("#E7E8EA");
        public static readonly Color TextSecondary = Hex("#A7ABB3");
        public static readonly Color TextMuted = Hex("#6F747D");
        public static readonly Color Accent = Hex("#F0A020");
        public static readonly Color AccentBlue = Hex("#2D8CFF");
        public static readonly Color Success = Hex("#58C46B");
        public static readonly Color Error = Hex("#F05A5A");
        public static readonly Color NodeBody = Hex("#1E2024");
        public static readonly Color NodeStroke = Hex("#090A0C");
        public static readonly Color BoolPin = Hex("#B13A3A");

        private static string _packagePath;

        public static string PackagePath
        {
            get
            {
                if (string.IsNullOrEmpty(_packagePath))
                {
                    UnityEditor.PackageManager.PackageInfo info =
                        UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(BlueprintTheme).Assembly);
                    _packagePath = info != null && !string.IsNullOrEmpty(info.assetPath)
                        ? info.assetPath
                        : "Packages/com.unrealblocks.editor";
                }

                return _packagePath;
            }
        }

        public static Color Hex(string hex)
        {
            Color parsed;
            return ColorUtility.TryParseHtmlString(hex, out parsed) ? parsed : Color.magenta;
        }

        public static string Css(Color color)
        {
            return "#" + ColorUtility.ToHtmlStringRGBA(color);
        }

        public static Color PinColor(BlueprintPinType type)
        {
            switch (type)
            {
                case BlueprintPinType.Execution: return Hex("#F3F3F3");
                case BlueprintPinType.Bool: return BoolPin;
                case BlueprintPinType.Integer: return Hex("#20C9B4");
                case BlueprintPinType.Float: return Hex("#90E24C");
                case BlueprintPinType.String: return Hex("#F03AA8");
                case BlueprintPinType.Vector: return Hex("#F4C842");
                case BlueprintPinType.Rotator: return Hex("#4B9BE8");
                case BlueprintPinType.Color: return Hex("#A36BE6");
                case BlueprintPinType.Actor: return Hex("#2F9AE6");
                case BlueprintPinType.Class: return Hex("#9D6BE8");
                default: return Color.white;
            }
        }

        public static Color CategoryColor(BlueprintNodeCategory category)
        {
            switch (category)
            {
                case BlueprintNodeCategory.Event: return Hex("#A72525");
                case BlueprintNodeCategory.Flow: return Hex("#565A60");
                case BlueprintNodeCategory.Function: return Hex("#2D5F9E");
                case BlueprintNodeCategory.Pure: return Hex("#3F7F3F");
                case BlueprintNodeCategory.Math: return Hex("#3F7F3F");
                case BlueprintNodeCategory.Literal: return Hex("#3F7F3F");
                case BlueprintNodeCategory.Variable: return Hex("#4D3A63");
                default: return Hex("#4A4E55");
            }
        }

        public static Color HeaderColor(BlueprintNode node, BlueprintGraph graph)
        {
            if (node == null)
            {
                return CategoryColor(BlueprintNodeCategory.Function);
            }

            BlueprintNodeDefinition definition = BlueprintNodeCatalog.Get(node.type);
            if (definition != null && definition.category == BlueprintNodeCategory.Variable)
            {
                BlueprintVariable variable = BlueprintNodeCatalog.GetVariableForNode(node, graph);
                if (variable != null)
                {
                    Color pin = PinColor(variable.type);
                    return new Color(pin.r * 0.46f, pin.g * 0.46f, pin.b * 0.46f, 1f);
                }

                return CategoryColor(BlueprintNodeCategory.Variable);
            }

            return definition != null ? CategoryColor(definition.category) : CategoryColor(BlueprintNodeCategory.Function);
        }

        public static Texture2D LoadIcon(string iconName)
        {
            if (string.IsNullOrEmpty(iconName))
            {
                return null;
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(PackagePath + "/Editor/Icons/" + iconName + ".png");
        }
    }
}
