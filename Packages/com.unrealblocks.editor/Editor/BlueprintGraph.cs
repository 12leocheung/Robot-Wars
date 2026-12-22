using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnrealBlocks
{
    public enum BlueprintPinType
    {
        Execution,
        Bool,
        Integer,
        Float,
        String,
        Vector,
        Rotator,
        Color,
        Actor,
        Class
    }

    public enum BlueprintPinDirection
    {
        Input,
        Output
    }

    public enum BlueprintNodeCategory
    {
        Event,
        Flow,
        Function,
        Pure,
        Math,
        Literal,
        Variable
    }

    [Serializable]
    public class BlueprintPin
    {
        public string id;
        public string label;
        public BlueprintPinType type;
        public BlueprintPinDirection direction;
        public string defaultValue = string.Empty;

        public BlueprintPin()
        {
        }

        public BlueprintPin(string id, string label, BlueprintPinType type, BlueprintPinDirection direction, string defaultValue = "")
        {
            this.id = id;
            this.label = label;
            this.type = type;
            this.direction = direction;
            this.defaultValue = defaultValue ?? string.Empty;
        }

        public BlueprintPin Clone()
        {
            return new BlueprintPin(id, label, type, direction, defaultValue);
        }
    }

    [Serializable]
    public class BlueprintNode
    {
        public string id = string.Empty;
        public string type = string.Empty;
        public Vector2 position;
        public string text = string.Empty;
        public string variableId = string.Empty;
        public GameObject prefab;
        public List<BlueprintPin> pins = new List<BlueprintPin>();

        public BlueprintPin GetPin(string pinId)
        {
            for (int i = 0; i < pins.Count; i++)
            {
                if (pins[i].id == pinId)
                {
                    return pins[i];
                }
            }

            return null;
        }
    }

    [Serializable]
    public class BlueprintEdge
    {
        public string id = string.Empty;
        public string fromNodeId = string.Empty;
        public string fromPinId = string.Empty;
        public string toNodeId = string.Empty;
        public string toPinId = string.Empty;
    }

    [Serializable]
    public class BlueprintVariable
    {
        public string id = string.Empty;
        public string name = string.Empty;
        public BlueprintPinType type = BlueprintPinType.Float;
        public string defaultValue = "0.0";
    }

    /// <summary>
    /// A Blueprint graph asset. This is the file users create, edit, save and compile.
    /// </summary>
    public class BlueprintGraph : ScriptableObject
    {
        public string graphName = "Event Graph";
        public string className = string.Empty;
        public string generatedScriptPath = string.Empty;
        public GameObject targetActor;
        public List<BlueprintNode> nodes = new List<BlueprintNode>();
        public List<BlueprintEdge> edges = new List<BlueprintEdge>();
        public List<BlueprintVariable> variables = new List<BlueprintVariable>();

        [NonSerialized] public bool dirty;

        public BlueprintNode FindNode(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }

            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i] != null && nodes[i].id == id)
                {
                    return nodes[i];
                }
            }

            return null;
        }

        public BlueprintVariable FindVariable(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }

            for (int i = 0; i < variables.Count; i++)
            {
                if (variables[i] != null && variables[i].id == id)
                {
                    return variables[i];
                }
            }

            return null;
        }

        public BlueprintVariable FindVariableByName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return null;
            }

            for (int i = 0; i < variables.Count; i++)
            {
                if (variables[i] != null && variables[i].name == name)
                {
                    return variables[i];
                }
            }

            return null;
        }

        public BlueprintNode AddNode(string type, Vector2 position)
        {
            BlueprintNode node = BlueprintNodeCatalog.CreateNode(this, type, position);
            if (node == null)
            {
                return null;
            }

            nodes.Add(node);
            dirty = true;
            return node;
        }

        public bool RemoveNode(string nodeId)
        {
            BlueprintNode node = FindNode(nodeId);
            if (node == null)
            {
                return false;
            }

            for (int i = edges.Count - 1; i >= 0; i--)
            {
                if (edges[i].fromNodeId == nodeId || edges[i].toNodeId == nodeId)
                {
                    edges.RemoveAt(i);
                }
            }

            nodes.Remove(node);
            dirty = true;
            return true;
        }

        public BlueprintEdge FindEdgeInto(string nodeId, string pinId)
        {
            for (int i = 0; i < edges.Count; i++)
            {
                BlueprintEdge edge = edges[i];
                if (edge.toNodeId == nodeId && edge.toPinId == pinId)
                {
                    return edge;
                }
            }

            return null;
        }

        public List<BlueprintEdge> FindEdgesFrom(string nodeId, string pinId)
        {
            List<BlueprintEdge> result = new List<BlueprintEdge>();
            for (int i = 0; i < edges.Count; i++)
            {
                BlueprintEdge edge = edges[i];
                if (edge.fromNodeId == nodeId && edge.fromPinId == pinId)
                {
                    result.Add(edge);
                }
            }

            return result;
        }

        public bool Disconnect(string edgeId)
        {
            for (int i = 0; i < edges.Count; i++)
            {
                if (edges[i].id == edgeId)
                {
                    edges.RemoveAt(i);
                    dirty = true;
                    return true;
                }
            }

            return false;
        }

        public bool DisconnectPin(string nodeId, string pinId, bool output)
        {
            bool removed = false;
            for (int i = edges.Count - 1; i >= 0; i--)
            {
                BlueprintEdge edge = edges[i];
                bool match = output
                    ? edge.fromNodeId == nodeId && edge.fromPinId == pinId
                    : edge.toNodeId == nodeId && edge.toPinId == pinId;
                if (match)
                {
                    edges.RemoveAt(i);
                    removed = true;
                }
            }

            if (removed)
            {
                dirty = true;
            }

            return removed;
        }

        /// <summary>
        /// Connects one output pin to one input pin. Input pins accept a single wire.
        /// Execution outputs may fan out to several inputs. Data outputs may fan out freely.
        /// </summary>
        public bool TryConnect(string fromNodeId, string fromPinId, string toNodeId, string toPinId, out string error)
        {
            error = string.Empty;
            BlueprintNode fromNode = FindNode(fromNodeId);
            BlueprintNode toNode = FindNode(toNodeId);
            BlueprintPin fromPin = fromNode != null ? fromNode.GetPin(fromPinId) : null;
            BlueprintPin toPin = toNode != null ? toNode.GetPin(toPinId) : null;

            if (fromNode == null || toNode == null || fromPin == null || toPin == null)
            {
                error = "The pin no longer exists.";
                return false;
            }

            if (fromPin.direction != BlueprintPinDirection.Output || toPin.direction != BlueprintPinDirection.Input)
            {
                error = "Connect an output pin to an input pin.";
                return false;
            }

            if (fromNodeId == toNodeId)
            {
                error = "A node cannot connect to itself.";
                return false;
            }

            if (fromPin.type != toPin.type)
            {
                error = "These pins are not the same type. " + BlueprintPinTypeLabel(fromPin.type) + " cannot connect to " + BlueprintPinTypeLabel(toPin.type) + ".";
                return false;
            }

            // Replace the existing wire on an input pin.
            for (int i = edges.Count - 1; i >= 0; i--)
            {
                if (edges[i].toNodeId == toNodeId && edges[i].toPinId == toPinId)
                {
                    edges.RemoveAt(i);
                }
            }

            BlueprintEdge newEdge = new BlueprintEdge
            {
                id = Guid.NewGuid().ToString("N").Substring(0, 10),
                fromNodeId = fromNodeId,
                fromPinId = fromPinId,
                toNodeId = toNodeId,
                toPinId = toPinId
            };
            edges.Add(newEdge);
            dirty = true;
            return true;
        }

        public static string BlueprintPinTypeLabel(BlueprintPinType type)
        {
            switch (type)
            {
                case BlueprintPinType.Execution: return "Execution";
                case BlueprintPinType.Bool: return "Boolean";
                case BlueprintPinType.Integer: return "Integer";
                case BlueprintPinType.Float: return "Float";
                case BlueprintPinType.String: return "String";
                case BlueprintPinType.Vector: return "Vector";
                case BlueprintPinType.Rotator: return "Rotator";
                case BlueprintPinType.Color: return "Color";
                case BlueprintPinType.Actor: return "Actor";
                case BlueprintPinType.Class: return "Class";
                default: return type.ToString();
            }
        }
    }
}
