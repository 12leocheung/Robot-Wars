using System;
using System.Globalization;
using UnityEngine;

namespace UnrealBlocks
{
    /// <summary>
    /// Runtime functions used by generated Blueprint scripts.
    /// These bridge Unreal-style nodes to Unity components.
    /// </summary>
    public static class BlueprintRuntime
    {
        public static string ToBlueprintString(object value)
        {
            if (value == null)
            {
                return string.Empty;
            }

            if (value is float f)
            {
                return f.ToString("0.###", CultureInfo.InvariantCulture);
            }

            if (value is IFormattable formattable)
            {
                return formattable.ToString(null, CultureInfo.InvariantCulture);
            }

            return value.ToString();
        }

        public static float Divide(float a, float b)
        {
            return Mathf.Approximately(b, 0f) ? 0f : a / b;
        }

        public static Vector3 GetActorLocation(GameObject target)
        {
            return target != null ? target.transform.position : Vector3.zero;
        }

        public static Vector3 GetActorRotation(GameObject target)
        {
            return target != null ? target.transform.eulerAngles : Vector3.zero;
        }

        public static Vector3 GetActorForwardVector(GameObject target)
        {
            return target != null ? target.transform.forward : Vector3.forward;
        }

        public static void SetActorLocation(GameObject target, Vector3 location, bool sweep, bool teleport)
        {
            if (target == null)
            {
                return;
            }

            Rigidbody body = target.GetComponent<Rigidbody>();
            if (body != null && !teleport)
            {
                body.MovePosition(location);
            }
            else
            {
                if (body != null)
                {
                    body.position = location;
                }

                target.transform.position = location;
            }
        }

        public static void AddActorWorldOffset(GameObject target, Vector3 delta, bool sweep)
        {
            if (target == null)
            {
                return;
            }

            SetActorLocation(target, target.transform.position + delta, sweep, false);
        }

        public static void SetActorRotation(GameObject target, Vector3 eulerAngles)
        {
            if (target == null)
            {
                return;
            }

            Quaternion rotation = Quaternion.Euler(eulerAngles);
            Rigidbody body = target.GetComponent<Rigidbody>();
            if (body != null && !body.isKinematic)
            {
                body.MoveRotation(rotation);
            }
            else
            {
                target.transform.rotation = rotation;
            }
        }

        public static GameObject GetPlayerCharacter(int playerIndex)
        {
            if (playerIndex != 0)
            {
                return null;
            }

            return GameObject.FindGameObjectWithTag("Player");
        }

        public static GameObject SpawnActor(string prefabKey, Vector3 location, Vector3 rotation)
        {
            BlueprintPrefabLibrary library = Resources.Load<BlueprintPrefabLibrary>(BlueprintPrefabLibrary.ResourcePath);
            if (library == null)
            {
                Debug.LogWarning("[Unreal Blocks] Spawn Actor failed: the Blueprint prefab library is missing.");
                return null;
            }

            GameObject prefab = library.Find(prefabKey);
            if (prefab == null)
            {
                Debug.LogWarning("[Unreal Blocks] Spawn Actor failed: no prefab is registered for key '" + prefabKey + "'. Recompile the Blueprint.");
                return null;
            }

            return UnityEngine.Object.Instantiate(prefab, location, Quaternion.Euler(rotation));
        }

        public static void DestroyActor(GameObject target)
        {
            if (target != null)
            {
                UnityEngine.Object.Destroy(target);
            }
        }

        public static void SetActive(GameObject target, bool active)
        {
            if (target != null)
            {
                target.SetActive(active);
            }
        }
    }
}
