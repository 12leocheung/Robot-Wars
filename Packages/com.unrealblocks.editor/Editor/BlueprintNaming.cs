using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace UnrealBlocks
{
    /// <summary>Creates safe C# names for graphs, variables and custom events.</summary>
    public static class BlueprintNaming
    {
        private static readonly HashSet<string> Keywords = new HashSet<string>
        {
            "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class", "const", "continue",
            "decimal", "default", "delegate", "do", "double", "else", "enum", "event", "explicit", "extern", "false", "finally",
            "fixed", "float", "for", "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock", "long",
            "namespace", "new", "null", "object", "operator", "out", "override", "params", "private", "protected", "public",
            "readonly", "ref", "return", "sbyte", "sealed", "short", "sizeof", "stackalloc", "static", "string", "struct", "switch",
            "this", "throw", "true", "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual", "void",
            "volatile", "while"
        };

        public static string SanitizeIdentifier(string raw, string fallback = "Value")
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return fallback;
            }

            StringBuilder builder = new StringBuilder(raw.Length + 1);
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                bool valid = char.IsLetterOrDigit(c) || c == '_';
                if (!valid)
                {
                    continue;
                }

                if (builder.Length == 0 && char.IsDigit(c))
                {
                    builder.Append('_');
                }

                builder.Append(c);
            }

            if (builder.Length == 0)
            {
                return fallback;
            }

            string result = builder.ToString();
            if (Keywords.Contains(result))
            {
                result = "_" + result;
            }

            return result;
        }

        public static string ClassNameFor(BlueprintGraph graph)
        {
            if (graph == null)
            {
                return "UB_Blueprint";
            }

            if (!string.IsNullOrEmpty(graph.className) && IsValidIdentifier(graph.className))
            {
                return graph.className;
            }

            string path = AssetDatabase.GetAssetPath(graph);
            string assetName = string.IsNullOrEmpty(path) ? string.Empty : Path.GetFileNameWithoutExtension(path);
            string baseName = SanitizeIdentifier(assetName, "Blueprint");
            if (baseName.StartsWith("_"))
            {
                baseName = "Blueprint" + baseName;
            }

            string guid = string.IsNullOrEmpty(path) ? string.Empty : AssetDatabase.AssetPathToGUID(path);
            string suffix = string.IsNullOrEmpty(guid) || guid.Length < 6 ? "000000" : guid.Substring(0, 6).ToLowerInvariant();
            return "UB_" + baseName + "_" + suffix;
        }

        public static bool IsValidIdentifier(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }

            if (!(char.IsLetter(value[0]) || value[0] == '_'))
            {
                return false;
            }

            for (int i = 1; i < value.Length; i++)
            {
                if (!(char.IsLetterOrDigit(value[i]) || value[i] == '_'))
                {
                    return false;
                }
            }

            return true;
        }

        public static string EventMethodName(string eventName)
        {
            return "BP_" + SanitizeIdentifier(eventName, "CustomEvent");
        }

        public static string VariableFieldName(BlueprintVariable variable)
        {
            return "__var_" + SanitizeIdentifier(variable != null ? variable.name : string.Empty, "Variable");
        }
    }
}
