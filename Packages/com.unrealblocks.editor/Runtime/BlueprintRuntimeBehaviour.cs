using System.Collections.Generic;
using UnityEngine;

namespace UnrealBlocks
{
    /// <summary>
    /// Base class for every script compiled by Unreal Blocks.
    /// Provides Unreal-style event entry points and the Print String overlay.
    /// </summary>
    public abstract class BlueprintRuntimeBehaviour : MonoBehaviour
    {
        private struct ScreenMessage
        {
            public string Text;
            public Color Color;
            public float ExpiresAt;
        }

        private readonly List<ScreenMessage> _screenMessages = new List<ScreenMessage>();
        private GUIStyle _messageStyle;
        private GUIStyle _shadowStyle;

        /// <summary>Called once, when the component starts. Maps to Event BeginPlay.</summary>
        protected virtual void Start()
        {
            OnBlueprintBeginPlay();
        }

        /// <summary>Called every frame. Maps to Event Tick.</summary>
        protected virtual void Update()
        {
            OnBlueprintTick(Time.deltaTime);
        }

        protected virtual void OnBlueprintBeginPlay()
        {
        }

        protected virtual void OnBlueprintTick(float deltaSeconds)
        {
        }

        /// <summary>
        /// Unity equivalent of Unreal's Print String node.
        /// Writes to the Console and, optionally, draws on the Game view.
        /// </summary>
        protected void PrintString(string text, bool printToScreen, Color color, float duration, bool printToLog)
        {
            if (text == null)
            {
                text = string.Empty;
            }

            if (printToLog)
            {
                Debug.Log(text, this);
            }

            if (!printToScreen)
            {
                return;
            }

            if (_screenMessages.Count >= 24)
            {
                _screenMessages.RemoveAt(0);
            }

            _screenMessages.Add(new ScreenMessage
            {
                Text = text,
                Color = color,
                ExpiresAt = Time.unscaledTime + Mathf.Max(0.05f, duration)
            });
        }

        /// <summary>Draws Print String messages on the Game view, like Unreal's viewport text.</summary>
        protected virtual void OnGUI()
        {
            if (_screenMessages.Count == 0)
            {
                return;
            }

            float now = Time.unscaledTime;
            for (int i = _screenMessages.Count - 1; i >= 0; i--)
            {
                if (_screenMessages[i].ExpiresAt <= now)
                {
                    _screenMessages.RemoveAt(i);
                }
            }

            if (_screenMessages.Count == 0)
            {
                return;
            }

            if (_messageStyle == null)
            {
                int size = Mathf.Clamp(Screen.height / 42, 14, 30);
                _messageStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = size,
                    fontStyle = FontStyle.Bold,
                    richText = false,
                    wordWrap = false,
                    clipping = TextClipping.Clip
                };
                _shadowStyle = new GUIStyle(_messageStyle);
            }

            float x = Screen.width * 0.035f;
            float y = Screen.height * 0.055f;
            float lineHeight = _messageStyle.fontSize * 1.35f;

            for (int i = 0; i < _screenMessages.Count; i++)
            {
                ScreenMessage message = _screenMessages[i];
                float remaining = message.ExpiresAt - now;
                float alpha = Mathf.Clamp01(remaining / 0.35f);
                Color main = message.Color;
                main.a *= alpha;

                Color shadow = new Color(0f, 0f, 0f, 0.8f * alpha);
                _shadowStyle.normal.textColor = shadow;
                _messageStyle.normal.textColor = main;

                Rect position = new Rect(x + 2f, y + 2f, Screen.width * 0.9f, lineHeight);
                GUI.Label(position, message.Text, _shadowStyle);
                GUI.Label(new Rect(x, y, Screen.width * 0.9f, lineHeight), message.Text, _messageStyle);
                y += lineHeight;
            }
        }
    }
}
