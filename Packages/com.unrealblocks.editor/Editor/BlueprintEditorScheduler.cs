using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace UnrealBlocks
{
    /// <summary>
    /// After Unity compiles the generated script, this scheduler attaches the new
    /// component to the target GameObject and reports the result to the editor window.
    /// It survives the domain reload caused by script compilation.
    /// </summary>
    [InitializeOnLoad]
    public static class BlueprintEditorScheduler
    {
        private const string PendingPathKey = "UnrealBlocks.Pending.GraphPath";
        private const string PendingClassKey = "UnrealBlocks.Pending.ClassName";
        private const string PendingMessageKey = "UnrealBlocks.Pending.Message";
        private const string PendingAttemptsKey = "UnrealBlocks.Pending.Attempts";
        private const string PendingAttachKey = "UnrealBlocks.Pending.Attach";

        static BlueprintEditorScheduler()
        {
            EditorApplication.delayCall += Tick;
        }

        public static void QueueCompileFinish(string graphPath, string className, string message, bool attach)
        {
            SessionState.SetString(PendingPathKey, graphPath ?? string.Empty);
            SessionState.SetString(PendingClassKey, className ?? string.Empty);
            SessionState.SetString(PendingMessageKey, message ?? string.Empty);
            SessionState.SetBool(PendingAttachKey, attach);
            SessionState.SetInt(PendingAttemptsKey, 0);
            EditorApplication.delayCall += Tick;
        }

        private static void Tick()
        {
            string graphPath = SessionState.GetString(PendingPathKey, string.Empty);
            if (string.IsNullOrEmpty(graphPath))
            {
                return;
            }

            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorApplication.delayCall += Tick;
                return;
            }

            int attempts = SessionState.GetInt(PendingAttemptsKey, 0);
            string className = SessionState.GetString(PendingClassKey, string.Empty);
            Type type = FindGeneratedType(className);
            if (type == null && attempts < 60)
            {
                SessionState.SetInt(PendingAttemptsKey, attempts + 1);
                EditorApplication.delayCall += Tick;
                return;
            }

            string message;
            bool success;
            if (type == null)
            {
                message = "The Blueprint compiled, but Unity could not load the generated component. Check the Console for C# errors.";
                success = false;
            }
            else
            {
                success = true;
                message = SessionState.GetString(PendingMessageKey, "Compiled successfully.");
                bool attach = SessionState.GetBool(PendingAttachKey, false);
                BlueprintGraph graph = AssetDatabase.LoadAssetAtPath<BlueprintGraph>(graphPath);
                if (attach && graph != null && graph.targetActor != null)
                {
                    if (graph.targetActor.scene.IsValid())
                    {
                        if (graph.targetActor.GetComponent(type) == null)
                        {
                            Undo.AddComponent(graph.targetActor, type);
                            EditorUtility.SetDirty(graph.targetActor);
                        }

                        Selection.activeGameObject = graph.targetActor;
                        message = message.TrimEnd('.') + ". Added to " + graph.targetActor.name + ".";
                    }
                    else
                    {
                        message = message.TrimEnd('.') + ". Target is a prefab asset, so add the generated component to the prefab manually.";
                    }
                }
            }

            ClearPending();
            Finish(message, success, graphPath);
        }

        private static void ClearPending()
        {
            SessionState.EraseString(PendingPathKey);
            SessionState.EraseString(PendingClassKey);
            SessionState.EraseString(PendingMessageKey);
            SessionState.EraseInt(PendingAttemptsKey);
            SessionState.EraseBool(PendingAttachKey);
        }

        private static void Finish(string message, bool success, string graphPath)
        {
            UnrealBlocksWindow[] windows = Resources.FindObjectsOfTypeAll<UnrealBlocksWindow>();
            bool delivered = false;
            for (int i = 0; i < windows.Length; i++)
            {
                if (windows[i] != null)
                {
                    windows[i].OnCompileFinished(message, success, graphPath);
                    delivered = true;
                }
            }

            if (!delivered)
            {
                SessionState.SetString("UnrealBlocks.LastFinishMessage", message);
                SessionState.SetBool("UnrealBlocks.LastFinishSuccess", success);
            }
        }

        private static Type FindGeneratedType(string className)
        {
            if (string.IsNullOrEmpty(className))
            {
                return null;
            }

            string fullName = "UnrealBlocks.Generated." + className;
            System.Reflection.Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type type = assemblies[i].GetType(fullName, false);
                if (type != null)
                {
                    return type;
                }
            }

            return null;
        }
    }
}
