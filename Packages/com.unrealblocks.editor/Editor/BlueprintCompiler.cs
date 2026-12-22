using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace UnrealBlocks
{
    public sealed class BlueprintCompileReport
    {
        public bool Success;
        public bool DidWrite;
        public string ScriptPath = string.Empty;
        public string ClassName = string.Empty;
        public string Summary = string.Empty;
        public readonly List<string> Errors = new List<string>();
        public readonly List<string> Warnings = new List<string>();
    }

    /// <summary>
    /// Compiles a Blueprint graph asset into a Unity C# component and binds prefabs
    /// used by Spawn Actor nodes.
    /// </summary>
    public static class BlueprintCompiler
    {
        public const string GeneratedFolder = "Assets/UnrealBlocks/Generated";
        public const string ResourceFolder = "Assets/UnrealBlocks/Resources";
        public const string PrefabLibraryPath = ResourceFolder + "/UnrealBlocksPrefabLibrary.asset";
        public const string ToolVersion = "1.0.0";

        public static BlueprintCompileReport Compile(BlueprintGraph graph)
        {
            BlueprintCompileReport report = new BlueprintCompileReport();
            if (graph == null)
            {
                report.Errors.Add("There is no Blueprint graph to compile.");
                report.Summary = "Compile failed.";
                return report;
            }

            Validate(graph, report);
            if (report.Errors.Count > 0)
            {
                report.Summary = "Compile failed with " + report.Errors.Count + (report.Errors.Count == 1 ? " error." : " errors.");
                return report;
            }

            string className = BlueprintNaming.ClassNameFor(graph);
            string source = new SourceBuilder(graph, className, report).Build();
            if (report.Errors.Count > 0)
            {
                report.Summary = "Compile failed with " + report.Errors.Count + (report.Errors.Count == 1 ? " error." : " errors.");
                return report;
            }

            string scriptPath = GeneratedFolder + "/" + className + ".cs";
            EnsureAssetFolder(GeneratedFolder);
            UpdatePrefabLibrary(graph, className);

            bool didWrite = true;
            if (File.Exists(scriptPath))
            {
                string existing = File.ReadAllText(scriptPath);
                didWrite = !string.Equals(existing, source, StringComparison.Ordinal);
            }

            if (didWrite)
            {
                File.WriteAllText(scriptPath, source, new UTF8Encoding(false));
            }

            graph.className = className;
            graph.generatedScriptPath = scriptPath;
            graph.dirty = false;
            EditorUtility.SetDirty(graph);
            AssetDatabase.SaveAssets();

            if (didWrite)
            {
                AssetDatabase.ImportAsset(scriptPath, ImportAssetOptions.ForceUpdate);
            }

            report.Success = true;
            report.DidWrite = didWrite;
            report.ScriptPath = scriptPath;
            report.ClassName = className;
            report.Summary = didWrite
                ? "Compiled successfully to " + className + ".cs"
                : "Blueprint is up to date. Generated code did not change.";
            return report;
        }

        public static void EnsureAssetFolder(string assetFolder)
        {
            if (string.IsNullOrEmpty(assetFolder) || AssetDatabase.IsValidFolder(assetFolder))
            {
                return;
            }

            string[] parts = assetFolder.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }

                current = next;
            }
        }

        private static void UpdatePrefabLibrary(BlueprintGraph graph, string className)
        {
            string prefix = className + ":";
            HashSet<string> validKeys = new HashSet<string>();
            bool hasSpawn = false;
            for (int i = 0; i < graph.nodes.Count; i++)
            {
                BlueprintNode node = graph.nodes[i];
                if (node != null && node.type == BlueprintNodeCatalog.SpawnActor)
                {
                    hasSpawn = true;
                    validKeys.Add(prefix + node.id);
                }
            }

            BlueprintPrefabLibrary library = AssetDatabase.LoadAssetAtPath<BlueprintPrefabLibrary>(PrefabLibraryPath);
            if (!hasSpawn && library == null)
            {
                return;
            }

            if (library == null)
            {
                EnsureAssetFolder(ResourceFolder);
                library = ScriptableObject.CreateInstance<BlueprintPrefabLibrary>();
                AssetDatabase.CreateAsset(library, PrefabLibraryPath);
            }

            library.RemoveStaleKeys(prefix, validKeys);
            for (int i = 0; i < graph.nodes.Count; i++)
            {
                BlueprintNode node = graph.nodes[i];
                if (node != null && node.type == BlueprintNodeCatalog.SpawnActor)
                {
                    library.Set(prefix + node.id, node.prefab);
                }
            }

            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
        }

        private static void Validate(BlueprintGraph graph, BlueprintCompileReport report)
        {
            if (graph.nodes == null)
            {
                graph.nodes = new List<BlueprintNode>();
            }

            if (graph.edges == null)
            {
                graph.edges = new List<BlueprintEdge>();
            }

            if (graph.variables == null)
            {
                graph.variables = new List<BlueprintVariable>();
            }

            HashSet<string> nodeIds = new HashSet<string>();
            Dictionary<string, string> customEvents = new Dictionary<string, string>();
            HashSet<string> variableNames = new HashSet<string>();
            HashSet<string> variableFields = new HashSet<string>();

            for (int i = 0; i < graph.variables.Count; i++)
            {
                BlueprintVariable variable = graph.variables[i];
                if (variable == null)
                {
                    continue;
                }

                if (string.IsNullOrWhiteSpace(variable.name))
                {
                    report.Errors.Add("A variable has an empty name. Give it a name in My Blueprint.");
                    continue;
                }

                if (!variableNames.Add(variable.name.Trim()))
                {
                    report.Errors.Add("The variable name '" + variable.name + "' is used more than once.");
                }

                string field = BlueprintNaming.VariableFieldName(variable);
                if (!variableFields.Add(field))
                {
                    report.Errors.Add("The variable '" + variable.name + "' is too similar to another variable name. Use different letters or numbers.");
                }
            }

            for (int i = 0; i < graph.nodes.Count; i++)
            {
                BlueprintNode node = graph.nodes[i];
                if (node == null)
                {
                    continue;
                }

                if (string.IsNullOrEmpty(node.id) || !nodeIds.Add(node.id))
                {
                    report.Errors.Add("A node has a missing or duplicate ID. Delete that node and add it again.");
                }

                BlueprintNodeDefinition definition = BlueprintNodeCatalog.Get(node.type);
                if (definition == null)
                {
                    report.Errors.Add("Unknown node type '" + node.type + "'. Delete that node and add a new one from Add Node.");
                    continue;
                }

                for (int p = 0; p < definition.pins.Count; p++)
                {
                    if (node.GetPin(definition.pins[p].id) == null)
                    {
                        report.Errors.Add("The node '" + BlueprintNodeCatalog.GetNodeTitle(node, graph) + "' is missing pin '" + definition.pins[p].label + "'. Delete the node and add it again.");
                    }
                }

                if (node.type == BlueprintNodeCatalog.EventCustom)
                {
                    if (string.IsNullOrWhiteSpace(node.text))
                    {
                        report.Errors.Add("A Custom Event node needs a name. Select it and edit Event Name in Details.");
                    }
                    else
                    {
                        string method = BlueprintNaming.EventMethodName(node.text);
                        if (customEvents.ContainsKey(method))
                        {
                            report.Errors.Add("Two Custom Event nodes use the same name: '" + node.text + "'. Give each a different Event Name.");
                        }
                        else
                        {
                            customEvents[method] = node.text;
                        }
                    }
                }

                if (node.type == BlueprintNodeCatalog.GetVariable || node.type == BlueprintNodeCatalog.SetVariable)
                {
                    if (graph.FindVariable(node.variableId) == null)
                    {
                        report.Errors.Add("A " + (node.type == BlueprintNodeCatalog.GetVariable ? "Get" : "Set") + " variable node has no variable. Select it and choose a variable in Details.");
                    }
                }

                if (node.type == BlueprintNodeCatalog.SpawnActor && node.prefab == null)
                {
                    report.Errors.Add("The Spawn Actor node has no prefab. Select it and choose a prefab in Class.");
                }
            }

            // Call nodes are checked after all Custom Event nodes are collected, so node order does not matter.
            for (int i = 0; i < graph.nodes.Count; i++)
            {
                BlueprintNode node = graph.nodes[i];
                if (node == null || node.type != BlueprintNodeCatalog.CallCustomEvent)
                {
                    continue;
                }

                if (string.IsNullOrWhiteSpace(node.text))
                {
                    report.Errors.Add("A Call Custom Event node needs an event name. Select it and edit Event Name in Details.");
                }
                else
                {
                    string method = BlueprintNaming.EventMethodName(node.text);
                    if (!customEvents.ContainsKey(method))
                    {
                        report.Errors.Add("Call Custom Event '" + node.text + "' has no matching Custom Event node. Add a Custom Event with the same name.");
                    }
                }
            }

            // Check wire endpoints and direction.
            for (int i = 0; i < graph.edges.Count; i++)
            {
                BlueprintEdge edge = graph.edges[i];
                BlueprintNode fromNode = graph.FindNode(edge.fromNodeId);
                BlueprintNode toNode = graph.FindNode(edge.toNodeId);
                BlueprintPin fromPin = fromNode != null ? fromNode.GetPin(edge.fromPinId) : null;
                BlueprintPin toPin = toNode != null ? toNode.GetPin(edge.toPinId) : null;
                if (fromNode == null || toNode == null || fromPin == null || toPin == null)
                {
                    report.Errors.Add("A wire is connected to a missing pin. Delete that wire and connect it again.");
                    continue;
                }

                if (fromPin.direction != BlueprintPinDirection.Output || toPin.direction != BlueprintPinDirection.Input || fromPin.type != toPin.type)
                {
                    report.Errors.Add("A wire has incompatible pins. Delete that wire and connect it again.");
                }
            }

            // Execution loops are not supported yet. Detect them before generating code.
            Dictionary<string, List<string>> execAdjacency = new Dictionary<string, List<string>>();
            for (int i = 0; i < graph.nodes.Count; i++)
            {
                BlueprintNode node = graph.nodes[i];
                if (node != null && !string.IsNullOrEmpty(node.id))
                {
                    execAdjacency[node.id] = new List<string>();
                }
            }

            for (int i = 0; i < graph.edges.Count; i++)
            {
                BlueprintEdge edge = graph.edges[i];
                BlueprintNode fromNode = graph.FindNode(edge.fromNodeId);
                BlueprintPin fromPin = fromNode != null ? fromNode.GetPin(edge.fromPinId) : null;
                if (fromNode != null && fromPin != null && fromPin.type == BlueprintPinType.Execution && execAdjacency.ContainsKey(edge.fromNodeId) && execAdjacency.ContainsKey(edge.toNodeId))
                {
                    execAdjacency[edge.fromNodeId].Add(edge.toNodeId);
                }
            }

            Dictionary<string, int> state = new Dictionary<string, int>();
            HashSet<string> reportedLoopNodes = new HashSet<string>();
            foreach (string nodeId in execAdjacency.Keys)
            {
                DetectExecutionLoop(nodeId, execAdjacency, state, graph, report, reportedLoopNodes);
            }
        }

        private static void DetectExecutionLoop(string nodeId, Dictionary<string, List<string>> adjacency, Dictionary<string, int> state, BlueprintGraph graph, BlueprintCompileReport report, HashSet<string> reportedLoopNodes)
        {
            int currentState;
            if (state.TryGetValue(nodeId, out currentState))
            {
                return;
            }

            state[nodeId] = 1;
            List<string> targets;
            if (adjacency.TryGetValue(nodeId, out targets))
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    string target = targets[i];
                    int targetState;
                    if (!state.TryGetValue(target, out targetState))
                    {
                        DetectExecutionLoop(target, adjacency, state, graph, report, reportedLoopNodes);
                    }
                    else if (targetState == 1 && reportedLoopNodes.Add(target))
                    {
                        BlueprintNode node = graph.FindNode(target);
                        report.Errors.Add("Execution loops are not supported yet. The wire into '" + BlueprintNodeCatalog.GetNodeTitle(node, graph) + "' creates a loop. Use Event Tick for repeated work, or remove one wire.");
                    }
                }
            }

            state[nodeId] = 2;
        }

        private static string CSharpType(BlueprintPinType type)
        {
            switch (type)
            {
                case BlueprintPinType.Bool: return "bool";
                case BlueprintPinType.Integer: return "int";
                case BlueprintPinType.Float: return "float";
                case BlueprintPinType.String: return "string";
                case BlueprintPinType.Vector: return "Vector3";
                case BlueprintPinType.Rotator: return "Vector3";
                case BlueprintPinType.Color: return "Color";
                case BlueprintPinType.Actor: return "GameObject";
                case BlueprintPinType.Class: return "GameObject";
                default: return "object";
            }
        }

        private static string VariableDefaultExpression(BlueprintVariable variable)
        {
            switch (variable.type)
            {
                case BlueprintPinType.Bool: return BlueprintValueUtil.BoolLiteral(variable.defaultValue);
                case BlueprintPinType.Integer: return BlueprintValueUtil.IntLiteral(variable.defaultValue);
                case BlueprintPinType.Float: return BlueprintValueUtil.FloatLiteral(variable.defaultValue);
                case BlueprintPinType.String: return BlueprintValueUtil.Quote(variable.defaultValue);
                case BlueprintPinType.Vector:
                case BlueprintPinType.Rotator: return BlueprintValueUtil.VectorLiteral(variable.defaultValue);
                case BlueprintPinType.Color: return BlueprintValueUtil.ColorLiteral(variable.defaultValue);
                case BlueprintPinType.Actor:
                case BlueprintPinType.Class: return "null";
                default: return "null";
            }
        }

        private sealed class SourceBuilder
        {
            private readonly BlueprintGraph _graph;
            private readonly string _className;
            private readonly BlueprintCompileReport _report;
            private readonly StringBuilder _fields = new StringBuilder();
            private readonly StringBuilder _methods = new StringBuilder();
            private readonly StringBuilder _coroutines = new StringBuilder();
            private readonly HashSet<string> _declaredFields = new HashSet<string>();
            private readonly HashSet<string> _coroutineNames = new HashSet<string>();
            private readonly HashSet<string> _evalStack = new HashSet<string>();
            private readonly HashSet<string> _reportedDataLoops = new HashSet<string>();

            public SourceBuilder(BlueprintGraph graph, string className, BlueprintCompileReport report)
            {
                _graph = graph;
                _className = className;
                _report = report;
            }

            public string Build()
            {
                BuildVariableFields();

                for (int i = 0; i < _graph.nodes.Count; i++)
                {
                    BlueprintNode node = _graph.nodes[i];
                    if (node == null || node.type != BlueprintNodeCatalog.EventBeginPlay)
                    {
                        continue;
                    }

                    EmitTopLevelMethod("protected override void OnBlueprintBeginPlay()", node, "then");
                }

                for (int i = 0; i < _graph.nodes.Count; i++)
                {
                    BlueprintNode node = _graph.nodes[i];
                    if (node == null || node.type != BlueprintNodeCatalog.EventTick)
                    {
                        continue;
                    }

                    EmitTopLevelMethod("protected override void OnBlueprintTick(float deltaSeconds)", node, "then");
                }

                HashSet<string> emittedCustomEvents = new HashSet<string>();
                for (int i = 0; i < _graph.nodes.Count; i++)
                {
                    BlueprintNode node = _graph.nodes[i];
                    if (node == null || node.type != BlueprintNodeCatalog.EventCustom)
                    {
                        continue;
                    }

                    string method = BlueprintNaming.EventMethodName(node.text);
                    if (!emittedCustomEvents.Add(method))
                    {
                        continue;
                    }

                    EmitTopLevelMethod("public void " + method + "()", node, "then");
                }

                StringBuilder source = new StringBuilder();
                source.AppendLine("// <auto-generated>");
                source.AppendLine("//     Generated by Unreal Blocks for Unity " + ToolVersion + ".");
                source.AppendLine("//     Do not edit this file. Edit the Blueprint asset and press Compile.");
                source.AppendLine("//     Source graph: " + AssetDatabase.GetAssetPath(_graph));
                source.AppendLine("// </auto-generated>");
                source.AppendLine("using UnityEngine;");
                source.AppendLine("using UnrealBlocks;");
                source.AppendLine();
                source.AppendLine("namespace UnrealBlocks.Generated");
                source.AppendLine("{");
                source.AppendLine("    [AddComponentMenu(\"Unreal Blocks/Generated/" + _className + "\")]");
                source.AppendLine("    [DisallowMultipleComponent]");
                source.AppendLine("    public sealed class " + _className + " : BlueprintRuntimeBehaviour");
                source.AppendLine("    {");

                string fields = _fields.ToString();
                if (fields.Length > 0)
                {
                    source.Append(fields);
                    if (!fields.EndsWith("\n", StringComparison.Ordinal))
                    {
                        source.AppendLine();
                    }

                    source.AppendLine();
                }

                string methods = _methods.ToString();
                if (methods.Length > 0)
                {
                    source.Append(methods);
                }
                else
                {
                    source.AppendLine("        // Connect Event BeginPlay, Event Tick or a Custom Event node to add behavior.");
                }

                string coroutines = _coroutines.ToString();
                if (coroutines.Length > 0)
                {
                    source.AppendLine();
                    source.Append(coroutines);
                }

                source.AppendLine("    }");
                source.AppendLine("}");
                return source.ToString();
            }

            private void BuildVariableFields()
            {
                if (_graph.variables.Count == 0)
                {
                    return;
                }

                _fields.AppendLine("        // Blueprint variables");
                for (int i = 0; i < _graph.variables.Count; i++)
                {
                    BlueprintVariable variable = _graph.variables[i];
                    if (variable == null)
                    {
                        continue;
                    }

                    string typeName = CSharpType(variable.type);
                    if (typeName == "object")
                    {
                        continue;
                    }

                    _fields.AppendLine("        private " + typeName + " " + BlueprintNaming.VariableFieldName(variable) + " = " + VariableDefaultExpression(variable) + ";");
                }
            }

            private void EmitTopLevelMethod(string signature, BlueprintNode eventNode, string outputPinId)
            {
                StringBuilder body = new StringBuilder();
                EmitExecChain(eventNode.id, outputPinId, "            ", body);

                _methods.AppendLine("        " + signature);
                _methods.AppendLine("        {");
                if (body.Length == 0)
                {
                    _methods.AppendLine("            // Nothing is connected yet.");
                }
                else
                {
                    _methods.Append(body);
                }

                _methods.AppendLine("        }");
                _methods.AppendLine();
            }

            private string SafeId(string id)
            {
                return BlueprintNaming.SanitizeIdentifier(id, "Node");
            }

            private BlueprintPin Pin(BlueprintNode node, string pinId)
            {
                BlueprintPin pin = node != null ? node.GetPin(pinId) : null;
                if (pin == null)
                {
                    _report.Errors.Add("The node '" + BlueprintNodeCatalog.GetNodeTitle(node, _graph) + "' is missing pin '" + pinId + "'. Delete the node and add it again.");
                }

                return pin;
            }

            private void EmitExecChain(string nodeId, string outputPinId, string indent, StringBuilder body)
            {
                List<BlueprintEdge> edges = _graph.FindEdgesFrom(nodeId, outputPinId);
                if (edges.Count == 0)
                {
                    body.AppendLine(indent + "// (nothing connected)");
                    return;
                }

                for (int i = 0; i < edges.Count; i++)
                {
                    BlueprintNode target = _graph.FindNode(edges[i].toNodeId);
                    if (target != null)
                    {
                        EmitNode(target, indent, body);
                    }
                }
            }

            private void EmitNode(BlueprintNode node, string indent, StringBuilder body)
            {
                switch (node.type)
                {
                    case BlueprintNodeCatalog.Branch:
                        body.AppendLine(indent + "if (" + EvalInput(node, "condition") + ")");
                        body.AppendLine(indent + "{");
                        EmitExecChain(node.id, "true", indent + "    ", body);
                        body.AppendLine(indent + "}");
                        body.AppendLine(indent + "else");
                        body.AppendLine(indent + "{");
                        EmitExecChain(node.id, "false", indent + "    ", body);
                        body.AppendLine(indent + "}");
                        break;

                    case BlueprintNodeCatalog.Sequence:
                        body.AppendLine(indent + "{");
                        EmitExecChain(node.id, "then_0", indent + "    ", body);
                        EmitExecChain(node.id, "then_1", indent + "    ", body);
                        body.AppendLine(indent + "}");
                        break;

                    case BlueprintNodeCatalog.DoOnce:
                    {
                        string id = SafeId(node.id);
                        string onceField = "__doOnce_" + id;
                        string readyField = "__doOnceReady_" + id;
                        DeclareField("doOnce:" + id, "        private bool " + onceField + ";");
                        DeclareField("doOnceReady:" + id, "        private bool " + readyField + ";");
                        body.AppendLine(indent + "if (!" + readyField + ")");
                        body.AppendLine(indent + "{");
                        body.AppendLine(indent + "    " + readyField + " = true;");
                        body.AppendLine(indent + "    " + onceField + " = " + EvalInput(node, "start_closed") + ";");
                        body.AppendLine(indent + "}");
                        body.AppendLine(indent + "if (!" + onceField + ")");
                        body.AppendLine(indent + "{");
                        body.AppendLine(indent + "    " + onceField + " = true;");
                        EmitExecChain(node.id, "completed", indent + "    ", body);
                        body.AppendLine(indent + "}");
                        break;
                    }

                    case BlueprintNodeCatalog.FlipFlop:
                    {
                        string field = "__flipFlop_" + SafeId(node.id);
                        DeclareField("flipFlop:" + node.id, "        private bool " + field + ";");
                        body.AppendLine(indent + "if (!" + field + ")");
                        body.AppendLine(indent + "{");
                        body.AppendLine(indent + "    " + field + " = true;");
                        EmitExecChain(node.id, "a", indent + "    ", body);
                        body.AppendLine(indent + "}");
                        body.AppendLine(indent + "else");
                        body.AppendLine(indent + "{");
                        body.AppendLine(indent + "    " + field + " = false;");
                        EmitExecChain(node.id, "b", indent + "    ", body);
                        body.AppendLine(indent + "}");
                        break;
                    }

                    case BlueprintNodeCatalog.Delay:
                    {
                        string methodName = "__DelayRoutine_" + SafeId(node.id);
                        body.AppendLine(indent + "StartCoroutine(" + methodName + "(" + EvalInput(node, "duration") + "));");
                        if (_coroutineNames.Add(methodName))
                        {
                            StringBuilder routine = new StringBuilder();
                            EmitExecChain(node.id, "completed", "            ", routine);
                            _coroutines.AppendLine("        private System.Collections.IEnumerator " + methodName + "(float duration)");
                            _coroutines.AppendLine("        {");
                            _coroutines.AppendLine("            yield return new WaitForSeconds(Mathf.Max(0f, duration));");
                            _coroutines.Append(routine);
                            _coroutines.AppendLine("        }");
                            _coroutines.AppendLine();
                        }

                        break;
                    }

                    case BlueprintNodeCatalog.PrintString:
                        body.AppendLine(indent + "PrintString(" + EvalInput(node, "string") + ", " + EvalInput(node, "print_screen") + ", " + EvalInput(node, "color") + ", " + EvalInput(node, "duration") + ", " + EvalInput(node, "print_log") + ");");
                        EmitExecChain(node.id, "then", indent, body);
                        break;

                    case BlueprintNodeCatalog.SetActorLocation:
                        body.AppendLine(indent + "BlueprintRuntime.SetActorLocation(" + EvalInput(node, "target") + ", " + EvalInput(node, "location") + ", " + EvalInput(node, "sweep") + ", " + EvalInput(node, "teleport") + ");");
                        EmitExecChain(node.id, "then", indent, body);
                        break;

                    case BlueprintNodeCatalog.AddActorWorldOffset:
                        body.AppendLine(indent + "BlueprintRuntime.AddActorWorldOffset(" + EvalInput(node, "target") + ", " + EvalInput(node, "delta") + ", " + EvalInput(node, "sweep") + ");");
                        EmitExecChain(node.id, "then", indent, body);
                        break;

                    case BlueprintNodeCatalog.SetActorRotation:
                        body.AppendLine(indent + "BlueprintRuntime.SetActorRotation(" + EvalInput(node, "target") + ", " + EvalInput(node, "rotation") + ");");
                        EmitExecChain(node.id, "then", indent, body);
                        break;

                    case BlueprintNodeCatalog.SpawnActor:
                    {
                        string field = "__spawnResult_" + SafeId(node.id);
                        DeclareField("spawn:" + node.id, "        private GameObject " + field + ";");
                        string key = _className + ":" + node.id;
                        body.AppendLine(indent + field + " = BlueprintRuntime.SpawnActor(" + BlueprintValueUtil.Quote(key) + ", " + EvalInput(node, "location") + ", " + EvalInput(node, "rotation") + ");");
                        EmitExecChain(node.id, "then", indent, body);
                        break;
                    }

                    case BlueprintNodeCatalog.DestroyActor:
                        body.AppendLine(indent + "BlueprintRuntime.DestroyActor(" + EvalInput(node, "target") + ");");
                        EmitExecChain(node.id, "then", indent, body);
                        break;

                    case BlueprintNodeCatalog.SetActive:
                        body.AppendLine(indent + "BlueprintRuntime.SetActive(" + EvalInput(node, "target") + ", " + EvalInput(node, "active") + ");");
                        EmitExecChain(node.id, "then", indent, body);
                        break;

                    case BlueprintNodeCatalog.CallCustomEvent:
                        body.AppendLine(indent + BlueprintNaming.EventMethodName(node.text) + "();");
                        EmitExecChain(node.id, "then", indent, body);
                        break;

                    case BlueprintNodeCatalog.SetVariable:
                    {
                        BlueprintVariable variable = _graph.FindVariable(node.variableId);
                        if (variable == null)
                        {
                            // Validation already reported this.
                            break;
                        }

                        body.AppendLine(indent + BlueprintNaming.VariableFieldName(variable) + " = " + EvalInput(node, "value") + ";");
                        EmitExecChain(node.id, "then", indent, body);
                        break;
                    }

                    default:
                        // Pure, literal and event nodes have no execution input. If one is
                        // reached by a wire, report it clearly instead of emitting junk.
                        _report.Errors.Add("The node '" + BlueprintNodeCatalog.GetNodeTitle(node, _graph) + "' cannot be used as an action. Reconnect the execution wire to an action node.");
                        break;
                }
            }

            private void DeclareField(string key, string declaration)
            {
                if (_declaredFields.Add(key))
                {
                    _fields.AppendLine(declaration);
                }
            }

            private string EvalInput(BlueprintNode node, string pinId)
            {
                BlueprintPin pin = Pin(node, pinId);
                if (pin == null)
                {
                    return "null";
                }

                BlueprintEdge edge = _graph.FindEdgeInto(node.id, pinId);
                if (edge == null)
                {
                    return DefaultFromPin(pin);
                }

                return EvalOutput(edge.fromNodeId, edge.fromPinId);
            }

            private string DefaultFromPin(BlueprintPin pin)
            {
                switch (pin.type)
                {
                    case BlueprintPinType.Bool: return BlueprintValueUtil.BoolLiteral(pin.defaultValue);
                    case BlueprintPinType.Integer: return BlueprintValueUtil.IntLiteral(pin.defaultValue);
                    case BlueprintPinType.Float: return BlueprintValueUtil.FloatLiteral(pin.defaultValue);
                    case BlueprintPinType.String: return BlueprintValueUtil.Quote(pin.defaultValue);
                    case BlueprintPinType.Vector:
                    case BlueprintPinType.Rotator: return BlueprintValueUtil.VectorLiteral(pin.defaultValue);
                    case BlueprintPinType.Color: return BlueprintValueUtil.ColorLiteral(pin.defaultValue);
                    case BlueprintPinType.Actor: return "gameObject";
                    case BlueprintPinType.Class: return "null";
                    default: return "null";
                }
            }

            private string EvalOutput(string nodeId, string pinId)
            {
                BlueprintNode node = _graph.FindNode(nodeId);
                BlueprintPin pin = node != null ? node.GetPin(pinId) : null;
                if (node == null || pin == null)
                {
                    return "null";
                }

                string key = nodeId + ":" + pinId;
                if (!_evalStack.Add(key))
                {
                    if (_reportedDataLoops.Add(nodeId))
                    {
                        _report.Errors.Add("Data loops are not supported. The inputs of '" + BlueprintNodeCatalog.GetNodeTitle(node, _graph) + "' eventually feed back into the same node.");
                    }

                    return BlueprintValueUtil.DefaultExpression(pin.type);
                }

                string result;
                switch (node.type)
                {
                    case BlueprintNodeCatalog.EventTick:
                        result = pinId == "delta" ? "Time.deltaTime" : BlueprintValueUtil.DefaultExpression(pin.type);
                        break;

                    case BlueprintNodeCatalog.GetSelf:
                        result = "gameObject";
                        break;

                    case BlueprintNodeCatalog.LiteralFloat:
                    case BlueprintNodeCatalog.LiteralInteger:
                    case BlueprintNodeCatalog.LiteralString:
                    case BlueprintNodeCatalog.LiteralBoolean:
                        result = EvalInput(node, "value");
                        break;

                    case BlueprintNodeCatalog.LiteralVector:
                    case BlueprintNodeCatalog.LiteralRotator:
                        result = "new Vector3(" + EvalInput(node, "x") + ", " + EvalInput(node, "y") + ", " + EvalInput(node, "z") + ")";
                        break;

                    case BlueprintNodeCatalog.AddFloat:
                        result = "(" + EvalInput(node, "a") + " + " + EvalInput(node, "b") + ")";
                        break;

                    case BlueprintNodeCatalog.Subtract:
                        result = "(" + EvalInput(node, "a") + " - " + EvalInput(node, "b") + ")";
                        break;

                    case BlueprintNodeCatalog.Multiply:
                        result = "(" + EvalInput(node, "a") + " * " + EvalInput(node, "b") + ")";
                        break;

                    case BlueprintNodeCatalog.Divide:
                        result = "BlueprintRuntime.Divide(" + EvalInput(node, "a") + ", " + EvalInput(node, "b") + ")";
                        break;

                    case BlueprintNodeCatalog.Append:
                        result = "(" + EvalInput(node, "a") + " + " + EvalInput(node, "b") + ")";
                        break;

                    case BlueprintNodeCatalog.GreaterThan:
                        result = "(" + EvalInput(node, "a") + " > " + EvalInput(node, "b") + ")";
                        break;

                    case BlueprintNodeCatalog.LessThan:
                        result = "(" + EvalInput(node, "a") + " < " + EvalInput(node, "b") + ")";
                        break;

                    case BlueprintNodeCatalog.Equal:
                        result = "Mathf.Approximately(" + EvalInput(node, "a") + ", " + EvalInput(node, "b") + ")";
                        break;

                    case BlueprintNodeCatalog.GetVariable:
                    {
                        BlueprintVariable variable = _graph.FindVariable(node.variableId);
                        result = variable != null ? BlueprintNaming.VariableFieldName(variable) : BlueprintValueUtil.DefaultExpression(pin.type);
                        break;
                    }

                    case BlueprintNodeCatalog.GetActorLocation:
                        result = "BlueprintRuntime.GetActorLocation(" + EvalInput(node, "target") + ")";
                        break;

                    case BlueprintNodeCatalog.GetActorRotation:
                        result = "BlueprintRuntime.GetActorRotation(" + EvalInput(node, "target") + ")";
                        break;

                    case BlueprintNodeCatalog.GetActorForwardVector:
                        result = "BlueprintRuntime.GetActorForwardVector(" + EvalInput(node, "target") + ")";
                        break;

                    case BlueprintNodeCatalog.GetPlayerCharacter:
                        result = "BlueprintRuntime.GetPlayerCharacter(" + EvalInput(node, "player_index") + ")";
                        break;

                    case BlueprintNodeCatalog.GetGameTimeInSeconds:
                        result = "Time.time";
                        break;

                    case BlueprintNodeCatalog.GetRandomFloatInRange:
                        result = "UnityEngine.Random.Range(" + EvalInput(node, "min") + ", " + EvalInput(node, "max") + ")";
                        break;

                    case BlueprintNodeCatalog.SpawnActor:
                        result = "__spawnResult_" + SafeId(node.id);
                        break;

                    default:
                        result = BlueprintValueUtil.DefaultExpression(pin.type);
                        break;
                }

                _evalStack.Remove(key);
                return result;
            }
        }
    }
}
