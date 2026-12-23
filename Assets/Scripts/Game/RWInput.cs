using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>Keyboard and gamepad input helper. Works with the Input System package or the legacy input manager.</summary>
public static class RWInput
{
    public static void GetDrive(out float throttle, out float steer)
    {
        throttle = 0f;
        steer = 0f;
#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) throttle += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) throttle -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) steer += 1f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) steer -= 1f;
        }
        // Gamepad left stick: left/right steers, up/down drives forward/back.
        Gamepad pad = Gamepad.current;
        if (pad != null)
        {
            Vector2 ls = pad.leftStick.ReadValue();
            if (ls.magnitude > 0.15f)
            {
                steer += ls.x;
                throttle += ls.y;
            }
            // D-pad also works for driving.
            Vector2 dp = pad.dpad.ReadValue();
            if (dp.y > 0.5f) throttle += 1f;
            if (dp.y < -0.5f) throttle -= 1f;
            if (dp.x > 0.5f) steer += 1f;
            if (dp.x < -0.5f) steer -= 1f;
        }
#else
        if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) throttle += 1f;
        if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) throttle -= 1f;
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) steer += 1f;
        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) steer -= 1f;
#endif
        throttle = Mathf.Clamp(throttle, -1f, 1f);
        steer = Mathf.Clamp(steer, -1f, 1f);
    }

    public static bool WeaponHeld
    {
        get
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            bool key = kb != null && (kb.eKey.isPressed || kb.spaceKey.isPressed);
            Gamepad pad = Gamepad.current;
            return key || (pad != null && pad.buttonSouth.isPressed);
#else
            return Input.GetKey(KeyCode.E) || Input.GetKey(KeyCode.Space);
#endif
        }
    }

    /// <summary>True on the frame E or gamepad A is pressed. Used as an on/off switch for spinner weapons.</summary>
    public static bool WeaponTogglePressed
    {
        get
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            bool key = kb != null && kb.eKey.wasPressedThisFrame;
            Gamepad pad = Gamepad.current;
            return key || (pad != null && pad.buttonSouth.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.E);
#endif
        }
    }

    public static bool SpaceHeld
    {
        get
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            return kb != null && kb.spaceKey.isPressed;
#else
            return Input.GetKey(KeyCode.Space);
#endif
        }
    }

    /// <summary>True on the frame gamepad X (or keyboard Tab) is pressed: toggles the damage diagram on and off.</summary>
    public static bool DamageViewTogglePressed
    {
        get
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            bool key = kb != null && kb.tabKey.wasPressedThisFrame;
            Gamepad pad = Gamepad.current;
            return key || (pad != null && pad.buttonWest.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.Tab);
#endif
        }
    }

    /// <summary>Escape or gamepad Start: pause menu.</summary>
    public static bool PausePressed
    {
        get
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            Gamepad pad = Gamepad.current;
            return (kb != null && kb.escapeKey.wasPressedThisFrame) || (pad != null && pad.startButton.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.Escape);
#endif
        }
    }

    /// <summary>C or gamepad Y: next camera view.</summary>
    public static bool CameraPressed
    {
        get
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            Gamepad pad = Gamepad.current;
            return (kb != null && kb.cKey.wasPressedThisFrame) || (pad != null && pad.buttonNorth.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.C);
#endif
        }
    }
}
