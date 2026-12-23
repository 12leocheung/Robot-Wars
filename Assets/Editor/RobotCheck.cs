#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Temporary play-mode check: stages all robot prefabs, fires their weapons and logs the results.</summary>
public static class RobotCheck
{
    public static void Run()
    {
        GameObject go = new GameObject("RobotCheckRunner");
        go.AddComponent<RobotCheckRunner>();
    }
}

public class RobotCheckRunner : MonoBehaviour
{
    IEnumerator Start()
    {
        yield return new WaitForSeconds(0.5f);
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            if (root.name.StartsWith("Player_") || root.name.StartsWith("Enemy_")) root.SetActive(false);
        }
        List<GameObject> pool = new List<GameObject>(Resources.LoadAll<GameObject>("Robots"));
        pool.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        List<RobotController> list = new List<RobotController>();
        List<Transform> weapons = new List<Transform>();
        float[] startZ = new float[10];
        for (int i = 0; i < pool.Count; i++)
        {
            float x = (i % 5 - 2) * 2.6f;
            float z = -3.0f + (i / 5) * 3.0f;
            GameObject go = Instantiate(pool[i], new Vector3(x, 0.6f, z), Quaternion.identity);
            RobotController rc = go.GetComponent<RobotController>();
            rc.inputEnabled = false;
            list.Add(rc);
            weapons.Add(go.transform.Find("Weapon"));
            startZ[i] = z;
        }
        HingeJoint hj = weapons[7].GetComponent<HingeJoint>();
        Rigidbody wrb = weapons[7].GetComponent<Rigidbody>();
        for (int k = 0; k < 6; k++)
        {
            yield return new WaitForSeconds(0.15f);
            Debug.Log("MODELCHK dbg k=" + k + " rot=" + weapons[7].localEulerAngles.x.ToString("F1") + " angVel=" + wrb.angularVelocity.x.ToString("F1") + " useMotor=" + hj.useMotor + " force=" + hj.motor.force.ToString("F0") + " target=" + hj.motor.targetVelocity.ToString("F0") + " free=" + hj.motor.freeSpin);
        }
        for (int i = 0; i < list.Count; i++)
        {
            RobotController rc = list[i];
            RobotDamageVisual dv = rc.GetComponent<RobotDamageVisual>();
            Debug.Log("MODELCHK rest " + rc.config.robotName + " rot=" + weapons[i].localEulerAngles.x.ToString("F0") + " y=" + rc.transform.position.y.ToString("F2")
                + " panels=" + (dv.panels != null ? dv.panels.Length : 0) + " parts=" + (dv.parts != null ? dv.parts.Length : 0)
                + " bat=" + (dv.FindAttached("Battery") != null) + " eng=" + (dv.FindAttached("Engine") != null) + " mb=" + (dv.FindAttached("Motherboard") != null)
                + " wFL=" + dv.HasWheel("Wheel_FL") + " wRR=" + dv.HasWheel("Wheel_RR"));
        }
        for (int i = 0; i < list.Count; i++) { list[i].inputEnabled = true; list[i].throttle = 0f; list[i].steer = 0f; list[i].weaponHeld = true; }
        yield return new WaitForSeconds(0.4f);
        for (int i = 0; i < list.Count; i++)
        {
            Debug.Log("MODELCHK fire " + list[i].config.robotName + " rot=" + weapons[i].localEulerAngles.x.ToString("F0") + " speed=" + list[i].WeaponSpeedDeg.ToString("F0"));
        }
        yield return new WaitForSeconds(1.4f);
        for (int i = 0; i < list.Count; i++)
        {
            Debug.Log("MODELCHK fire2 " + list[i].config.robotName + " rot=" + weapons[i].localEulerAngles.x.ToString("F0") + " speed=" + list[i].WeaponSpeedDeg.ToString("F0"));
        }
        for (int i = 0; i < list.Count; i++) list[i].weaponHeld = false;
        yield return new WaitForSeconds(0.9f);
        for (int i = 0; i < list.Count; i++)
        {
            list[i].inputEnabled = true;
            list[i].throttle = 0.7f;
        }
        yield return new WaitForSeconds(0.8f);
        for (int i = 0; i < list.Count; i++)
        {
            list[i].throttle = 0f;
            Vector3 p = list[i].transform.position;
            Debug.Log("MODELCHK drive " + list[i].config.robotName + " dz=" + (p.z - startZ[i]).ToString("F2") + " y=" + p.y.ToString("F2"));
        }
        yield return new WaitForSeconds(0.4f);
        Debug.Log("MODELCHK DONE");
    }
}
#endif
