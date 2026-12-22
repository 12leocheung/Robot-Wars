using System.Collections.Generic;
using UnityEngine;

namespace UnrealBlocks
{
    public sealed class BlueprintNodeRow
    {
        public BlueprintPin Pin;
        public float CenterY;
        public bool IsExec;
    }

    /// <summary>Computed geometry of one node in Blueprint units (before editor zoom).</summary>
    public sealed class BlueprintNodeLayout
    {
        public const float HeaderHeight = 32f;
        public const float RowHeight = 26f;
        public const float ExecRowHeight = 26f;
        public const float BodyBottom = 8f;
        public const float PinSize = 13f;

        public float Width;
        public float Height;
        public float ExecCenterY;
        public bool HasExecRow;
        public BlueprintPin PrimaryExecInput;
        public BlueprintPin PrimaryExecOutput;
        public readonly List<BlueprintNodeRow> Rows = new List<BlueprintNodeRow>();

        public BlueprintNodeRow RowFor(string pinId)
        {
            for (int i = 0; i < Rows.Count; i++)
            {
                if (Rows[i].Pin != null && Rows[i].Pin.id == pinId)
                {
                    return Rows[i];
                }
            }

            return null;
        }

        /// <summary>Pin position relative to the node's top-left corner.</summary>
        public Vector2 PinAnchor(string pinId, out bool found)
        {
            BlueprintNodeRow row = RowFor(pinId);
            if (row == null)
            {
                found = false;
                return Vector2.zero;
            }

            found = true;
            float x = row.Pin.direction == BlueprintPinDirection.Input ? 0f : Width;
            return new Vector2(x, row.CenterY);
        }
    }

    public static class BlueprintNodeLayouts
    {
        public static BlueprintNodeLayout Compute(BlueprintNode node, BlueprintGraph graph)
        {
            BlueprintNodeLayout layout = new BlueprintNodeLayout();
            layout.Width = BlueprintNodeCatalog.GetNodeWidth(node, graph);

            BlueprintPin primaryInput = null;
            BlueprintPin primaryOutput = null;
            List<BlueprintPin> extraOutputs = new List<BlueprintPin>();
            List<BlueprintPin> extraInputs = new List<BlueprintPin>();
            List<BlueprintPin> dataInputs = new List<BlueprintPin>();
            List<BlueprintPin> dataOutputs = new List<BlueprintPin>();

            for (int i = 0; i < node.pins.Count; i++)
            {
                BlueprintPin pin = node.pins[i];
                if (pin == null)
                {
                    continue;
                }

                if (pin.type == BlueprintPinType.Execution)
                {
                    if (pin.direction == BlueprintPinDirection.Input)
                    {
                        if (primaryInput == null)
                        {
                            primaryInput = pin;
                        }
                        else
                        {
                            extraInputs.Add(pin);
                        }
                    }
                    else
                    {
                        if (primaryOutput == null)
                        {
                            primaryOutput = pin;
                        }
                        else
                        {
                            extraOutputs.Add(pin);
                        }
                    }
                }
                else if (pin.direction == BlueprintPinDirection.Input)
                {
                    dataInputs.Add(pin);
                }
                else
                {
                    dataOutputs.Add(pin);
                }
            }

            bool hasExec = primaryInput != null || primaryOutput != null;
            layout.HasExecRow = hasExec;
            layout.PrimaryExecInput = primaryInput;
            layout.PrimaryExecOutput = primaryOutput;

            float centerY;
            if (hasExec)
            {
                centerY = BlueprintNodeLayout.HeaderHeight + BlueprintNodeLayout.ExecRowHeight * 0.5f;
                layout.ExecCenterY = centerY;
                if (primaryInput != null)
                {
                    layout.Rows.Add(new BlueprintNodeRow { Pin = primaryInput, CenterY = centerY, IsExec = true });
                }

                if (primaryOutput != null)
                {
                    layout.Rows.Add(new BlueprintNodeRow { Pin = primaryOutput, CenterY = centerY, IsExec = true });
                }

                centerY += BlueprintNodeLayout.RowHeight;
            }
            else
            {
                centerY = BlueprintNodeLayout.HeaderHeight + 7f + BlueprintNodeLayout.RowHeight * 0.5f;
            }

            for (int i = 0; i < extraOutputs.Count; i++)
            {
                layout.Rows.Add(new BlueprintNodeRow { Pin = extraOutputs[i], CenterY = centerY, IsExec = true });
                centerY += BlueprintNodeLayout.RowHeight;
            }

            for (int i = 0; i < dataInputs.Count; i++)
            {
                layout.Rows.Add(new BlueprintNodeRow { Pin = dataInputs[i], CenterY = centerY, IsExec = false });
                centerY += BlueprintNodeLayout.RowHeight;
            }

            for (int i = 0; i < extraInputs.Count; i++)
            {
                layout.Rows.Add(new BlueprintNodeRow { Pin = extraInputs[i], CenterY = centerY, IsExec = true });
                centerY += BlueprintNodeLayout.RowHeight;
            }

            for (int i = 0; i < dataOutputs.Count; i++)
            {
                layout.Rows.Add(new BlueprintNodeRow { Pin = dataOutputs[i], CenterY = centerY, IsExec = false });
                centerY += BlueprintNodeLayout.RowHeight;
            }

            if (layout.Rows.Count == 0)
            {
                layout.Height = BlueprintNodeLayout.HeaderHeight + 12f;
            }
            else
            {
                float lastCenter = 0f;
                for (int i = 0; i < layout.Rows.Count; i++)
                {
                    lastCenter = Mathf.Max(lastCenter, layout.Rows[i].CenterY);
                }

                layout.Height = lastCenter + BlueprintNodeLayout.RowHeight * 0.5f + BlueprintNodeLayout.BodyBottom;
            }

            return layout;
        }
    }
}
