using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnrealBlocks
{
    /// <summary>
    /// Stores prefab references used by Spawn Actor nodes so generated scripts can
    /// find them in player builds. Created automatically by the Blueprint compiler.
    /// </summary>
    public class BlueprintPrefabLibrary : ScriptableObject
    {
        public const string ResourcePath = "UnrealBlocksPrefabLibrary";

        [Serializable]
        public class Entry
        {
            public string key;
            public GameObject prefab;
        }

        [SerializeField] private List<Entry> entries = new List<Entry>();

        public GameObject Find(string key)
        {
            if (entries == null || string.IsNullOrEmpty(key))
            {
                return null;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i] != null && entries[i].key == key)
                {
                    return entries[i].prefab;
                }
            }

            return null;
        }

        public void Set(string key, GameObject prefab)
        {
            if (entries == null)
            {
                entries = new List<Entry>();
            }

            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i] != null && entries[i].key == key)
                {
                    entries[i].prefab = prefab;
                    return;
                }
            }

            entries.Add(new Entry { key = key, prefab = prefab });
        }

        /// <summary>Removes old entries for one Blueprint while keeping entries from other Blueprints.</summary>
        public void RemoveStaleKeys(string prefix, ICollection<string> validKeys)
        {
            if (entries == null)
            {
                return;
            }

            for (int i = entries.Count - 1; i >= 0; i--)
            {
                if (entries[i] == null)
                {
                    entries.RemoveAt(i);
                    continue;
                }

                if (!string.IsNullOrEmpty(prefix) && entries[i].key != null && entries[i].key.StartsWith(prefix) && (validKeys == null || !validKeys.Contains(entries[i].key)))
                {
                    entries.RemoveAt(i);
                }
            }
        }
    }
}
