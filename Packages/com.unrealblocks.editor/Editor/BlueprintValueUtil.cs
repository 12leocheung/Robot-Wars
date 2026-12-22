using System.Globalization;
using System.Text;
using UnityEngine;

namespace UnrealBlocks
{
    /// <summary>Parsing and formatting helpers shared by the editor window and the C# generator.</summary>
    public static class BlueprintValueUtil
    {
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        public static bool TryParseFloat(string value, out float result)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                result = 0f;
                return false;
            }

            string cleaned = value.Trim().TrimEnd('f', 'F');
            return float.TryParse(cleaned, NumberStyles.Float, Invariant, out result);
        }

        public static float ParseFloat(string value, float fallback = 0f)
        {
            float result;
            return TryParseFloat(value, out result) ? result : fallback;
        }

        public static bool TryParseInt(string value, out int result)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                result = 0;
                return false;
            }

            return int.TryParse(value.Trim(), NumberStyles.Integer, Invariant, out result);
        }

        public static int ParseInt(string value, int fallback = 0)
        {
            int result;
            return TryParseInt(value, out result) ? result : fallback;
        }

        public static bool ParseBool(string value, bool fallback = false)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return fallback;
            }

            string cleaned = value.Trim().ToLowerInvariant();
            if (cleaned == "true" || cleaned == "1" || cleaned == "yes" || cleaned == "on")
            {
                return true;
            }

            if (cleaned == "false" || cleaned == "0" || cleaned == "no" || cleaned == "off")
            {
                return false;
            }

            return fallback;
        }

        public static string FloatLiteral(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return "0f";
            }

            string text = value.ToString("R", Invariant);
            if (text.IndexOf('.') < 0 && text.IndexOf('E') < 0 && text.IndexOf('e') < 0)
            {
                text += ".0";
            }

            return text + "f";
        }

        public static string FloatLiteral(string raw)
        {
            return FloatLiteral(ParseFloat(raw, 0f));
        }

        public static string IntLiteral(string raw)
        {
            return ParseInt(raw, 0).ToString(Invariant);
        }

        public static string BoolLiteral(string raw)
        {
            return ParseBool(raw, false) ? "true" : "false";
        }

        public static string Quote(string value)
        {
            if (value == null)
            {
                return "\"\"";
            }

            StringBuilder builder = new StringBuilder(value.Length + 2);
            builder.Append('"');
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                switch (c)
                {
                    case '\\': builder.Append("\\\\"); break;
                    case '"': builder.Append("\\\""); break;
                    case '\n': builder.Append("\\n"); break;
                    case '\r': builder.Append("\\r"); break;
                    case '\t': builder.Append("\\t"); break;
                    case '\0': builder.Append("\\0"); break;
                    default: builder.Append(c); break;
                }
            }

            builder.Append('"');
            return builder.ToString();
        }

        public static Vector3 ParseVector3(string value, Vector3 fallback)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return fallback;
            }

            string[] parts = value.Split(',');
            if (parts.Length < 3)
            {
                return fallback;
            }

            float x, y, z;
            if (!TryParseFloat(parts[0], out x) || !TryParseFloat(parts[1], out y) || !TryParseFloat(parts[2], out z))
            {
                return fallback;
            }

            return new Vector3(x, y, z);
        }

        public static string FormatVector3(Vector3 value)
        {
            return value.x.ToString("0.###", Invariant) + ", " + value.y.ToString("0.###", Invariant) + ", " + value.z.ToString("0.###", Invariant);
        }

        public static string VectorLiteral(string raw)
        {
            Vector3 v = ParseVector3(raw, Vector3.zero);
            return "new Vector3(" + FloatLiteral(v.x) + ", " + FloatLiteral(v.y) + ", " + FloatLiteral(v.z) + ")";
        }

        public static Color ParseColor(string value, Color fallback)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return fallback;
            }

            string cleaned = value.Trim();
            if (cleaned.StartsWith("#"))
            {
                Color parsed;
                return ColorUtility.TryParseHtmlString(cleaned, out parsed) ? parsed : fallback;
            }

            string[] parts = cleaned.Split(',');
            if (parts.Length >= 3)
            {
                float r, g, b;
                float a = 1f;
                if (TryParseFloat(parts[0], out r) && TryParseFloat(parts[1], out g) && TryParseFloat(parts[2], out b))
                {
                    if (parts.Length < 4 || TryParseFloat(parts[3], out a))
                    {
                        return new Color(r, g, b, a);
                    }
                }
            }

            return fallback;
        }

        public static string ColorToHex(Color color)
        {
            return "#" + ColorUtility.ToHtmlStringRGBA(color);
        }

        public static string ColorLiteral(string raw)
        {
            Color c = ParseColor(raw, Color.white);
            return "new Color(" + FloatLiteral(c.r) + ", " + FloatLiteral(c.g) + ", " + FloatLiteral(c.b) + ", " + FloatLiteral(c.a) + ")";
        }

        public static string DefaultValueForType(BlueprintPinType type)
        {
            switch (type)
            {
                case BlueprintPinType.Bool: return "false";
                case BlueprintPinType.Integer: return "0";
                case BlueprintPinType.Float: return "0.0";
                case BlueprintPinType.String: return string.Empty;
                case BlueprintPinType.Vector: return "0, 0, 0";
                case BlueprintPinType.Rotator: return "0, 0, 0";
                case BlueprintPinType.Color: return "#FFFFFFFF";
                case BlueprintPinType.Actor: return "self";
                default: return string.Empty;
            }
        }

        public static string DefaultExpression(BlueprintPinType type)
        {
            switch (type)
            {
                case BlueprintPinType.Bool: return "false";
                case BlueprintPinType.Integer: return "0";
                case BlueprintPinType.Float: return "0f";
                case BlueprintPinType.String: return "\"\"";
                case BlueprintPinType.Vector: return "Vector3.zero";
                case BlueprintPinType.Rotator: return "Vector3.zero";
                case BlueprintPinType.Color: return "Color.white";
                case BlueprintPinType.Actor: return "null";
                case BlueprintPinType.Class: return "null";
                default: return "null";
            }
        }

        public static string DefaultConversionExpression(BlueprintPinType type)
        {
            switch (type)
            {
                case BlueprintPinType.Bool: return "false";
                case BlueprintPinType.Integer: return "0";
                case BlueprintPinType.Float: return "0f";
                case BlueprintPinType.String: return "\"\"";
                case BlueprintPinType.Vector: return "Vector3.zero";
                case BlueprintPinType.Rotator: return "Vector3.zero";
                case BlueprintPinType.Color: return "Color.white";
                case BlueprintPinType.Actor: return "null";
                case BlueprintPinType.Class: return "null";
                default: return "null";
            }
        }

        public static bool IsInlineEditable(BlueprintPinType type)
        {
            return type != BlueprintPinType.Execution;
        }
    }
}
