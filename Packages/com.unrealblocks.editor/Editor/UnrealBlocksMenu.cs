using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace UnrealBlocks
{
    /// <summary>Menu entries, automatic first-run window and menu validation.</summary>
    public static class UnrealBlocksMenu
    {
        private const string AutoOpenPrefPrefix = "UnrealBlocks.AutoOpened.";

        [MenuItem("Tools/Unreal Blocks/Open Blueprint Editor", false, 0)]
        public static void OpenEditor()
        {
            UnrealBlocksWindow.OpenWindow();
        }

        [MenuItem("Tools/Unreal Blocks/Create Starter Blueprint", false, 20)]
        public static void CreateStarter()
        {
            UnrealBlocksWindow window = UnrealBlocksWindow.OpenWindow();
            window.CreateStarterGraph();
        }

        [MenuItem("Tools/Unreal Blocks/Create Empty Blueprint", false, 21)]
        public static void CreateEmpty()
        {
            UnrealBlocksWindow window = UnrealBlocksWindow.OpenWindow();
            window.CreateEmptyGraph();
        }

        [MenuItem("Tools/Unreal Blocks/Open Blueprint Editor %#u", true)]
        public static bool ValidateAlways()
        {
            return true;
        }

        /// <summary>Opens the editor once in each project, right after the package is installed.</summary>
        [InitializeOnLoadMethod]
        private static void ScheduleFirstRunOpen()
        {
            EditorApplication.delayCall += FirstRunOpen;
        }

        private static void FirstRunOpen()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += FirstRunOpen;
                return;
            }

            string key = AutoOpenPrefPrefix + Application.dataPath.GetHashCode().ToString("X8");
            if (EditorPrefs.GetBool(key, false))
            {
                return;
            }

            EditorPrefs.SetBool(key, true);
            UnrealBlocksWindow.OpenWindow();
        }
    }
}
