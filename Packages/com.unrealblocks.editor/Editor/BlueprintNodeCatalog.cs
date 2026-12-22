using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnrealBlocks
{
    public sealed class BlueprintNodeDefinition
    {
        public string type;
        public string title;
        public string group;
        public BlueprintNodeCategory category;
        public string icon;
        public float width;
        public string description;
        public bool hideInPalette;
        public List<BlueprintPin> pins;

        public BlueprintNodeDefinition(string type, string title, string group, BlueprintNodeCategory category, string icon, float width, string description, bool hideInPalette, params BlueprintPin[] pins)
        {
            this.type = type;
            this.title = title;
            this.group = group;
            this.category = category;
            this.icon = icon;
            this.width = width;
            this.description = description;
            this.hideInPalette = hideInPalette;
            this.pins = new List<BlueprintPin>(pins ?? new BlueprintPin[0]);
        }
    }

    /// <summary>
    /// The library of nodes shown in the Add Node palette. Pin names, node names and
    /// colors follow Unreal Engine 5 Blueprints wherever Unity has an equivalent.
    /// </summary>
    public static class BlueprintNodeCatalog
    {
        private static readonly List<BlueprintNodeDefinition> Definitions = new List<BlueprintNodeDefinition>();
        private static readonly Dictionary<string, BlueprintNodeDefinition> Lookup = new Dictionary<string, BlueprintNodeDefinition>();
        private static readonly List<string> GroupOrder = new List<string>();

        public const string EventBeginPlay = "EventBeginPlay";
        public const string EventTick = "EventTick";
        public const string EventCustom = "EventCustom";
        public const string CallCustomEvent = "CallCustomEvent";
        public const string Branch = "Branch";
        public const string Sequence = "Sequence";
        public const string DoOnce = "DoOnce";
        public const string FlipFlop = "FlipFlop";
        public const string Delay = "Delay";
        public const string PrintString = "PrintString";
        public const string SetActorLocation = "SetActorLocation";
        public const string AddActorWorldOffset = "AddActorWorldOffset";
        public const string SetActorRotation = "SetActorRotation";
        public const string SpawnActor = "SpawnActor";
        public const string DestroyActor = "DestroyActor";
        public const string SetActive = "SetActive";
        public const string GetActorLocation = "GetActorLocation";
        public const string GetActorRotation = "GetActorRotation";
        public const string GetActorForwardVector = "GetActorForwardVector";
        public const string GetSelf = "GetSelf";
        public const string GetPlayerCharacter = "GetPlayerCharacter";
        public const string GetGameTimeInSeconds = "GetGameTimeInSeconds";
        public const string GetRandomFloatInRange = "GetRandomFloatInRange";
        public const string LiteralFloat = "LiteralFloat";
        public const string LiteralInteger = "LiteralInteger";
        public const string LiteralString = "LiteralString";
        public const string LiteralBoolean = "LiteralBoolean";
        public const string LiteralVector = "LiteralVector";
        public const string LiteralRotator = "LiteralRotator";
        public const string GetVariable = "GetVariable";
        public const string SetVariable = "SetVariable";
        public const string AddFloat = "Add";
        public const string Subtract = "Subtract";
        public const string Multiply = "Multiply";
        public const string Divide = "Divide";
        public const string Append = "Append";
        public const string GreaterThan = "GreaterThan";
        public const string LessThan = "LessThan";
        public const string Equal = "Equal";

        static BlueprintNodeCatalog()
        {
            Build();
        }

        private static BlueprintPin Pin(string id, string label, BlueprintPinType type, BlueprintPinDirection direction, string defaultValue = "")
        {
            return new BlueprintPin(id, label, type, direction, defaultValue);
        }

        private static BlueprintPin ExecIn(string id = "exec", string label = "Exec")
        {
            return Pin(id, label, BlueprintPinType.Execution, BlueprintPinDirection.Input);
        }

        private static BlueprintPin ExecOut(string id = "then", string label = "Then")
        {
            return Pin(id, label, BlueprintPinType.Execution, BlueprintPinDirection.Output);
        }

        private static void Add(BlueprintNodeDefinition definition)
        {
            Definitions.Add(definition);
            Lookup[definition.type] = definition;
            if (!definition.hideInPalette && !GroupOrder.Contains(definition.group))
            {
                GroupOrder.Add(definition.group);
            }
        }

        private static void Build()
        {
            Definitions.Clear();
            Lookup.Clear();
            GroupOrder.Clear();

            // ----------------------------------------------------------------- Events
            Add(new BlueprintNodeDefinition(EventBeginPlay, "Event BeginPlay", "Events", BlueprintNodeCategory.Event, "event", 220f,
                "Fires once when the Blueprint starts, like Unity's Start. Connect Then to the first action.",
                false, ExecOut()));

            Add(new BlueprintNodeDefinition(EventTick, "Event Tick", "Events", BlueprintNodeCategory.Event, "event", 250f,
                "Fires every frame, like Unity's Update. Delta Seconds is the time since the last frame.",
                false, ExecOut(), Pin("delta", "Delta Seconds", BlueprintPinType.Float, BlueprintPinDirection.Output)));

            Add(new BlueprintNodeDefinition(EventCustom, "Custom Event", "Events", BlueprintNodeCategory.Event, "event", 240f,
                "Creates a reusable event with its own name. Call it with a Call Custom Event node.",
                false, ExecOut()));

            Add(new BlueprintNodeDefinition(CallCustomEvent, "Call Custom Event", "Events", BlueprintNodeCategory.Function, "function", 260f,
                "Runs a Custom Event with the same name. Set the event name in Details.",
                false, ExecIn(), ExecOut()));

            // ----------------------------------------------------------- Flow control
            Add(new BlueprintNodeDefinition(Branch, "Branch", "Flow Control", BlueprintNodeCategory.Flow, "branch", 230f,
                "Runs True or False depending on Condition. Like Unreal's Branch or a Unity if statement.",
                false, ExecIn(), ExecOut("true", "True"), ExecOut("false", "False"),
                Pin("condition", "Condition", BlueprintPinType.Bool, BlueprintPinDirection.Input, "false")));

            Add(new BlueprintNodeDefinition(Sequence, "Sequence", "Flow Control", BlueprintNodeCategory.Flow, "sequence", 220f,
                "Runs several execution wires in order, top to bottom.",
                false, ExecIn(), ExecOut("then_0", "Then 0"), ExecOut("then_1", "Then 1")));

            Add(new BlueprintNodeDefinition(DoOnce, "Do Once", "Flow Control", BlueprintNodeCategory.Flow, "flow", 240f,
                "Lets execution pass one time. Use Reset to allow it again. Start Closed blocks the first pass.",
                false, ExecIn(), Pin("start_closed", "Start Closed", BlueprintPinType.Bool, BlueprintPinDirection.Input, "false"),
                ExecIn("reset", "Reset"), ExecOut("completed", "Completed")));

            Add(new BlueprintNodeDefinition(FlipFlop, "Flip Flop", "Flow Control", BlueprintNodeCategory.Flow, "flow", 220f,
                "Alternates between A and B each time execution enters the node.",
                false, ExecIn(), ExecOut("a", "A"), ExecOut("b", "B")));

            Add(new BlueprintNodeDefinition(Delay, "Delay", "Flow Control", BlueprintNodeCategory.Function, "clock", 230f,
                "Waits for Duration seconds, then continues from Completed. Other Blueprint work keeps running.",
                false, ExecIn(), Pin("duration", "Duration", BlueprintPinType.Float, BlueprintPinDirection.Input, "1.0"), ExecOut("completed", "Completed")));

            // ---------------------------------------------------------------- Actions
            Add(new BlueprintNodeDefinition(PrintString, "Print String", "Actions", BlueprintNodeCategory.Function, "function", 320f,
                "Prints text to the Console and to the Game view, like Unreal's Print String. Great for testing.",
                false, ExecIn(), ExecOut(),
                Pin("string", "In String", BlueprintPinType.String, BlueprintPinDirection.Input, "Hello from Unreal Blocks!"),
                Pin("print_screen", "Print to Screen", BlueprintPinType.Bool, BlueprintPinDirection.Input, "true"),
                Pin("print_log", "Print to Log", BlueprintPinType.Bool, BlueprintPinDirection.Input, "true"),
                Pin("color", "Text Color", BlueprintPinType.Color, BlueprintPinDirection.Input, "#FFFFFFFF"),
                Pin("duration", "Duration", BlueprintPinType.Float, BlueprintPinDirection.Input, "2.0")));

            Add(new BlueprintNodeDefinition(SetActorLocation, "Set Actor Location", "Actions", BlueprintNodeCategory.Function, "actor", 310f,
                "Moves an actor to a world location. Target defaults to the object that owns this Blueprint.",
                false, ExecIn(), ExecOut(),
                Pin("target", "Target", BlueprintPinType.Actor, BlueprintPinDirection.Input, "self"),
                Pin("location", "New Location", BlueprintPinType.Vector, BlueprintPinDirection.Input, "0, 0, 0"),
                Pin("sweep", "Sweep", BlueprintPinType.Bool, BlueprintPinDirection.Input, "false"),
                Pin("teleport", "Teleport", BlueprintPinType.Bool, BlueprintPinDirection.Input, "true")));

            Add(new BlueprintNodeDefinition(AddActorWorldOffset, "Add Actor World Offset", "Actions", BlueprintNodeCategory.Function, "actor", 300f,
                "Moves an actor by a world-space offset, relative to its current location.",
                false, ExecIn(), ExecOut(),
                Pin("target", "Target", BlueprintPinType.Actor, BlueprintPinDirection.Input, "self"),
                Pin("delta", "Delta Location", BlueprintPinType.Vector, BlueprintPinDirection.Input, "0, 0, 0"),
                Pin("sweep", "Sweep", BlueprintPinType.Bool, BlueprintPinDirection.Input, "false")));

            Add(new BlueprintNodeDefinition(SetActorRotation, "Set Actor Rotation", "Actions", BlueprintNodeCategory.Function, "actor", 300f,
                "Sets an actor's world rotation in degrees (X Pitch, Y Yaw, Z Roll).",
                false, ExecIn(), ExecOut(),
                Pin("target", "Target", BlueprintPinType.Actor, BlueprintPinDirection.Input, "self"),
                Pin("rotation", "New Rotation", BlueprintPinType.Rotator, BlueprintPinDirection.Input, "0, 0, 0")));

            Add(new BlueprintNodeDefinition(SpawnActor, "Spawn Actor", "Actions", BlueprintNodeCategory.Function, "actor", 310f,
                "Creates a copy of a prefab at a world location and rotation. Choose the prefab in Class.",
                false, ExecIn(),
                Pin("class", "Class", BlueprintPinType.Class, BlueprintPinDirection.Input),
                ExecOut(),
                Pin("location", "Spawn Location", BlueprintPinType.Vector, BlueprintPinDirection.Input, "0, 0, 0"),
                Pin("rotation", "Spawn Rotation", BlueprintPinType.Rotator, BlueprintPinDirection.Input, "0, 0, 0"),
                Pin("return", "Return Value", BlueprintPinType.Actor, BlueprintPinDirection.Output)));

            Add(new BlueprintNodeDefinition(DestroyActor, "Destroy Actor", "Actions", BlueprintNodeCategory.Function, "actor", 250f,
                "Removes an actor from the scene, like Unity's Destroy.",
                false, ExecIn(), ExecOut(),
                Pin("target", "Target", BlueprintPinType.Actor, BlueprintPinDirection.Input, "self")));

            Add(new BlueprintNodeDefinition(SetActive, "Set Actor Active", "Actions", BlueprintNodeCategory.Function, "actor", 250f,
                "Shows or hides an actor and turns its components on or off, like GameObject.SetActive.",
                false, ExecIn(), ExecOut(),
                Pin("target", "Target", BlueprintPinType.Actor, BlueprintPinDirection.Input, "self"),
                Pin("active", "New Active", BlueprintPinType.Bool, BlueprintPinDirection.Input, "true")));

            // ---------------------------------------------------------------- Getters
            Add(new BlueprintNodeDefinition(GetActorLocation, "Get Actor Location", "Utilities", BlueprintNodeCategory.Pure, "actor", 250f,
                "Returns an actor's world position.",
                false, Pin("target", "Target", BlueprintPinType.Actor, BlueprintPinDirection.Input, "self"),
                Pin("return", "Return Value", BlueprintPinType.Vector, BlueprintPinDirection.Output)));

            Add(new BlueprintNodeDefinition(GetActorRotation, "Get Actor Rotation", "Utilities", BlueprintNodeCategory.Pure, "actor", 250f,
                "Returns an actor's world rotation in degrees.",
                false, Pin("target", "Target", BlueprintPinType.Actor, BlueprintPinDirection.Input, "self"),
                Pin("return", "Return Value", BlueprintPinType.Rotator, BlueprintPinDirection.Output)));

            Add(new BlueprintNodeDefinition(GetActorForwardVector, "Get Actor Forward Vector", "Utilities", BlueprintNodeCategory.Pure, "actor", 260f,
                "Returns the forward direction of an actor. Multiply it by a speed to move forward.",
                false, Pin("target", "Target", BlueprintPinType.Actor, BlueprintPinDirection.Input, "self"),
                Pin("return", "Return Value", BlueprintPinType.Vector, BlueprintPinDirection.Output)));

            Add(new BlueprintNodeDefinition(GetSelf, "Self", "Utilities", BlueprintNodeCategory.Pure, "variable", 150f,
                "A reference to the GameObject that owns this Blueprint. Use it as an Actor.",
                false, Pin("self", "Self", BlueprintPinType.Actor, BlueprintPinDirection.Output)));

            Add(new BlueprintNodeDefinition(GetPlayerCharacter, "Get Player Character", "Utilities", BlueprintNodeCategory.Pure, "actor", 260f,
                "Returns the GameObject with the Player tag. Player Index 0 is supported.",
                false, Pin("player_index", "Player Index", BlueprintPinType.Integer, BlueprintPinDirection.Input, "0"),
                Pin("return", "Return Value", BlueprintPinType.Actor, BlueprintPinDirection.Output)));

            Add(new BlueprintNodeDefinition(GetGameTimeInSeconds, "Get Game Time in Seconds", "Utilities", BlueprintNodeCategory.Pure, "clock", 260f,
                "Returns the time in seconds since the game started, like Unity's Time.time.",
                false, Pin("return", "Return Value", BlueprintPinType.Float, BlueprintPinDirection.Output)));

            Add(new BlueprintNodeDefinition(GetRandomFloatInRange, "Get Random Float in Range", "Utilities", BlueprintNodeCategory.Pure, "math", 290f,
                "Returns a random float between Min and Max.",
                false, Pin("min", "Min", BlueprintPinType.Float, BlueprintPinDirection.Input, "0.0"),
                Pin("max", "Max", BlueprintPinType.Float, BlueprintPinDirection.Input, "1.0"),
                Pin("return", "Return Value", BlueprintPinType.Float, BlueprintPinDirection.Output)));

            // --------------------------------------------------------------- Literals
            Add(new BlueprintNodeDefinition(LiteralFloat, "Float", "Literals", BlueprintNodeCategory.Literal, "literal", 190f,
                "A decimal number, such as 2.5. Edit Value in the node.",
                false, Pin("value", "Value", BlueprintPinType.Float, BlueprintPinDirection.Input, "0.0"),
                Pin("return", "Return Value", BlueprintPinType.Float, BlueprintPinDirection.Output)));

            Add(new BlueprintNodeDefinition(LiteralInteger, "Integer", "Literals", BlueprintNodeCategory.Literal, "literal", 190f,
                "A whole number, such as 3. Edit Value in the node.",
                false, Pin("value", "Value", BlueprintPinType.Integer, BlueprintPinDirection.Input, "0"),
                Pin("return", "Return Value", BlueprintPinType.Integer, BlueprintPinDirection.Output)));

            Add(new BlueprintNodeDefinition(LiteralString, "String", "Literals", BlueprintNodeCategory.Literal, "literal", 220f,
                "A text value. Edit Value in the node.",
                false, Pin("value", "Value", BlueprintPinType.String, BlueprintPinDirection.Input, "Hello"),
                Pin("return", "Return Value", BlueprintPinType.String, BlueprintPinDirection.Output)));

            Add(new BlueprintNodeDefinition(LiteralBoolean, "Boolean", "Literals", BlueprintNodeCategory.Literal, "literal", 200f,
                "A true or false value. Edit Value in the node.",
                false, Pin("value", "Value", BlueprintPinType.Bool, BlueprintPinDirection.Input, "false"),
                Pin("return", "Return Value", BlueprintPinType.Bool, BlueprintPinDirection.Output)));

            Add(new BlueprintNodeDefinition(LiteralVector, "Make Vector", "Literals", BlueprintNodeCategory.Literal, "literal", 270f,
                "Builds a Vector (X, Y, Z) from three floats. Use it for locations and offsets.",
                false, Pin("x", "X", BlueprintPinType.Float, BlueprintPinDirection.Input, "0.0"),
                Pin("y", "Y", BlueprintPinType.Float, BlueprintPinDirection.Input, "0.0"),
                Pin("z", "Z", BlueprintPinType.Float, BlueprintPinDirection.Input, "0.0"),
                Pin("return", "Return Value", BlueprintPinType.Vector, BlueprintPinDirection.Output)));

            Add(new BlueprintNodeDefinition(LiteralRotator, "Make Rotator", "Literals", BlueprintNodeCategory.Literal, "literal", 270f,
                "Builds a Rotator (X Pitch, Y Yaw, Z Roll) in degrees from three floats.",
                false, Pin("x", "X", BlueprintPinType.Float, BlueprintPinDirection.Input, "0.0"),
                Pin("y", "Y", BlueprintPinType.Float, BlueprintPinDirection.Input, "0.0"),
                Pin("z", "Z", BlueprintPinType.Float, BlueprintPinDirection.Input, "0.0"),
                Pin("return", "Return Value", BlueprintPinType.Rotator, BlueprintPinDirection.Output)));

            // -------------------------------------------------------------- Variables
            Add(new BlueprintNodeDefinition(GetVariable, "Get", "Variables", BlueprintNodeCategory.Variable, "variable", 220f,
                "Reads a Blueprint variable. Choose the variable in Details.",
                true, Pin("value", "Value", BlueprintPinType.Float, BlueprintPinDirection.Output)));

            Add(new BlueprintNodeDefinition(SetVariable, "Set", "Variables", BlueprintNodeCategory.Variable, "variable", 270f,
                "Writes a Blueprint variable, then continues execution. Choose the variable in Details.",
                true, ExecIn(), ExecOut(), Pin("value", "Value", BlueprintPinType.Float, BlueprintPinDirection.Input, "0.0")));

            // ------------------------------------------------------------------- Math
            Add(new BlueprintNodeDefinition(AddFloat, "Add", "Math", BlueprintNodeCategory.Math, "math", 230f,
                "Adds A and B. Works with floats.",
                false, Pin("a", "A", BlueprintPinType.Float, BlueprintPinDirection.Input, "0.0"),
                Pin("b", "B", BlueprintPinType.Float, BlueprintPinDirection.Input, "0.0"),
                Pin("return", "Return Value", BlueprintPinType.Float, BlueprintPinDirection.Output)));

            Add(new BlueprintNodeDefinition(Subtract, "Subtract", "Math", BlueprintNodeCategory.Math, "math", 230f,
                "Subtracts B from A.",
                false, Pin("a", "A", BlueprintPinType.Float, BlueprintPinDirection.Input, "0.0"),
                Pin("b", "B", BlueprintPinType.Float, BlueprintPinDirection.Input, "0.0"),
                Pin("return", "Return Value", BlueprintPinType.Float, BlueprintPinDirection.Output)));

            Add(new BlueprintNodeDefinition(Multiply, "Multiply", "Math", BlueprintNodeCategory.Math, "math", 230f,
                "Multiplies A and B.",
                false, Pin("a", "A", BlueprintPinType.Float, BlueprintPinDirection.Input, "1.0"),
                Pin("b", "B", BlueprintPinType.Float, BlueprintPinDirection.Input, "1.0"),
                Pin("return", "Return Value", BlueprintPinType.Float, BlueprintPinDirection.Output)));

            Add(new BlueprintNodeDefinition(Divide, "Divide", "Math", BlueprintNodeCategory.Math, "math", 230f,
                "Divides A by B. Division by zero returns 0, so the game never crashes.",
                false, Pin("a", "A", BlueprintPinType.Float, BlueprintPinDirection.Input, "0.0"),
                Pin("b", "B", BlueprintPinType.Float, BlueprintPinDirection.Input, "1.0"),
                Pin("return", "Return Value", BlueprintPinType.Float, BlueprintPinDirection.Output)));

            Add(new BlueprintNodeDefinition(Append, "Append", "Math", BlueprintNodeCategory.Math, "math", 250f,
                "Joins two strings into one. Useful for showing scores and names with Print String.",
                false, Pin("a", "A", BlueprintPinType.String, BlueprintPinDirection.Input, string.Empty),
                Pin("b", "B", BlueprintPinType.String, BlueprintPinDirection.Input, string.Empty),
                Pin("return", "Return Value", BlueprintPinType.String, BlueprintPinDirection.Output)));

            Add(new BlueprintNodeDefinition(GreaterThan, "Greater Than", "Math", BlueprintNodeCategory.Math, "math", 230f,
                "Returns true when A is greater than B.",
                false, Pin("a", "A", BlueprintPinType.Float, BlueprintPinDirection.Input, "0.0"),
                Pin("b", "B", BlueprintPinType.Float, BlueprintPinDirection.Input, "0.0"),
                Pin("return", "Return Value", BlueprintPinType.Bool, BlueprintPinDirection.Output)));

            Add(new BlueprintNodeDefinition(LessThan, "Less Than", "Math", BlueprintNodeCategory.Math, "math", 230f,
                "Returns true when A is less than B.",
                false, Pin("a", "A", BlueprintPinType.Float, BlueprintPinDirection.Input, "0.0"),
                Pin("b", "B", BlueprintPinType.Float, BlueprintPinDirection.Input, "0.0"),
                Pin("return", "Return Value", BlueprintPinType.Bool, BlueprintPinDirection.Output)));

            Add(new BlueprintNodeDefinition(Equal, "Equal", "Math", BlueprintNodeCategory.Math, "math", 230f,
                "Returns true when A and B are equal (with a tiny float tolerance).",
                false, Pin("a", "A", BlueprintPinType.Float, BlueprintPinDirection.Input, "0.0"),
                Pin("b", "B", BlueprintPinType.Float, BlueprintPinDirection.Input, "0.0"),
                Pin("return", "Return Value", BlueprintPinType.Bool, BlueprintPinDirection.Output)));
        }

        public static BlueprintNodeDefinition Get(string type)
        {
            BlueprintNodeDefinition definition;
            return Lookup.TryGetValue(type ?? string.Empty, out definition) ? definition : null;
        }

        public static IList<BlueprintNodeDefinition> All
        {
            get { return Definitions; }
        }

        public static IList<string> Groups
        {
            get { return GroupOrder; }
        }

        public static List<BlueprintNodeDefinition> GetPaletteNodes(string group)
        {
            List<BlueprintNodeDefinition> result = new List<BlueprintNodeDefinition>();
            for (int i = 0; i < Definitions.Count; i++)
            {
                BlueprintNodeDefinition definition = Definitions[i];
                if (!definition.hideInPalette && definition.group == group)
                {
                    result.Add(definition);
                }
            }

            return result;
        }

        public static string NewId()
        {
            return Guid.NewGuid().ToString("N").Substring(0, 8);
        }

        public static BlueprintNode CreateNode(BlueprintGraph graph, string type, Vector2 position)
        {
            BlueprintNodeDefinition definition = Get(type);
            if (definition == null)
            {
                return null;
            }

            BlueprintNode node = new BlueprintNode
            {
                id = NewId(),
                type = type,
                position = position
            };

            for (int i = 0; i < definition.pins.Count; i++)
            {
                node.pins.Add(definition.pins[i].Clone());
            }

            if (type == EventCustom || type == CallCustomEvent)
            {
                node.text = "CustomEvent";
            }

            return node;
        }

        public static BlueprintVariable GetVariableForNode(BlueprintNode node, BlueprintGraph graph)
        {
            if (node == null || graph == null)
            {
                return null;
            }

            if (node.type != GetVariable && node.type != SetVariable)
            {
                return null;
            }

            return graph.FindVariable(node.variableId);
        }

        /// <summary>Rebuilds a variable node's title and pins after its variable changes.</summary>
        public static void RefreshVariableNode(BlueprintGraph graph, BlueprintNode node)
        {
            if (node == null || (node.type != GetVariable && node.type != SetVariable))
            {
                return;
            }

            BlueprintVariable variable = graph.FindVariable(node.variableId);
            BlueprintPinType pinType = variable != null ? variable.type : BlueprintPinType.Float;
            string label = variable != null && !string.IsNullOrEmpty(variable.name) ? variable.name : "Variable";
            string defaultLiteral = variable != null ? variable.defaultValue : BlueprintValueUtil.DefaultValueForType(pinType);

            node.pins.Clear();
            if (node.type == GetVariable)
            {
                node.pins.Add(new BlueprintPin("value", label, pinType, BlueprintPinDirection.Output));
            }
            else
            {
                node.pins.Add(new BlueprintPin("exec", "Exec", BlueprintPinType.Execution, BlueprintPinDirection.Input));
                node.pins.Add(new BlueprintPin("then", "Then", BlueprintPinType.Execution, BlueprintPinDirection.Output));
                node.pins.Add(new BlueprintPin("value", label, pinType, BlueprintPinDirection.Input, defaultLiteral));
            }
        }

        public static string GetNodeTitle(BlueprintNode node, BlueprintGraph graph)
        {
            if (node == null)
            {
                return string.Empty;
            }

            BlueprintNodeDefinition definition = Get(node.type);
            string title = definition != null ? definition.title : node.type;

            if (node.type == EventCustom)
            {
                return string.IsNullOrWhiteSpace(node.text) ? "Custom Event" : node.text.Trim();
            }

            if (node.type == CallCustomEvent)
            {
                return string.IsNullOrWhiteSpace(node.text) ? "Call Custom Event" : "Call " + node.text.Trim();
            }

            if (node.type == GetVariable)
            {
                BlueprintVariable variable = graph != null ? graph.FindVariable(node.variableId) : null;
                return variable != null && !string.IsNullOrWhiteSpace(variable.name) ? variable.name : "Get";
            }

            if (node.type == SetVariable)
            {
                BlueprintVariable variable = graph != null ? graph.FindVariable(node.variableId) : null;
                return "Set " + (variable != null && !string.IsNullOrWhiteSpace(variable.name) ? variable.name : "Variable");
            }

            return title;
        }

        public static float GetNodeWidth(BlueprintNode node, BlueprintGraph graph)
        {
            BlueprintNodeDefinition definition = Get(node.type);
            float width = definition != null ? definition.width : 240f;

            if (node.type == GetVariable || node.type == SetVariable)
            {
                string title = GetNodeTitle(node, graph);
                width = Mathf.Max(width, 70f + title.Length * 7.5f);
            }
            else if (node.type == EventCustom)
            {
                string title = GetNodeTitle(node, graph);
                width = Mathf.Max(width, 70f + title.Length * 8f);
            }
            else if (node.type == CallCustomEvent)
            {
                string title = GetNodeTitle(node, graph);
                width = Mathf.Max(width, 70f + title.Length * 7.5f);
            }

            return width;
        }
    }
}
