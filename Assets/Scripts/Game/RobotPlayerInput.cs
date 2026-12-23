using UnityEngine;

/// <summary>Reads the keyboard and pushes drive / weapon input to a RobotController.</summary>
public class RobotPlayerInput : MonoBehaviour
{
    [HideInInspector] public RobotController controller;

    private bool spinnerOn;

    void Update()
    {
        if (controller == null) return;
        float th, st;
        RWInput.GetDrive(out th, out st);
        if (MatchSettings.DriveAssist)
        {
            // Soft start for the keyboard and fine control around the centre of the stick.
            st *= Mathf.Lerp(0.55f, 1f, Mathf.Abs(st));
            controller.throttle = Mathf.MoveTowards(controller.throttle, th, Time.deltaTime * 6f);
            controller.steer = Mathf.MoveTowards(controller.steer, st, Time.deltaTime * (Mathf.Abs(st) > 0.05f ? 5f : 12f));
        }
        else
        {
            controller.throttle = th;
            controller.steer = st;
        }

        bool spinner = controller.config != null && controller.config.IsSpinnerType();
        if (spinner)
        {
            // Spinner weapons are a switch: tap E to start spinning, tap E again to stop.
            if (controller.powerCut) spinnerOn = false;
            else if (RWInput.WeaponTogglePressed) spinnerOn = !spinnerOn;
            controller.weaponHeld = spinnerOn || RWInput.SpaceHeld;
        }
        else
        {
            // Hammer, crusher and flipper still repeat while E or Space is held.
            spinnerOn = false;
            controller.weaponHeld = RWInput.WeaponHeld;
        }
    }
}
