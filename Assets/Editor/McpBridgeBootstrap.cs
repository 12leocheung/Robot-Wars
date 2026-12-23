#if UNITY_EDITOR
using System;
using System.Threading.Tasks;
using MCPForUnity.Editor.Services;
using MCPForUnity.Editor.Services.Transport;
using UnityEditor;
using UnityEngine;

/// <summary>Starts the MCP for Unity HTTP bridge automatically after editor load so port 8080 can reach Unity.</summary>
[InitializeOnLoad]
public static class McpBridgeBootstrap
{
    static McpBridgeBootstrap()
    {
        EditorApplication.delayCall += TryStart;
    }

    static void TryStart()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        try
        {
            EditorPrefs.SetBool("MCPForUnity.AutoStartOnLoad", true);
            EditorPrefs.SetBool("MCPForUnity.HttpServerLaunchConfirmed", true);
            if (MCPServiceLocator.TransportManager.IsRunning(TransportMode.Http)) return;
            StartBridge();
        }
        catch (Exception e)
        {
            Debug.Log("McpBridgeBootstrap: " + e.Message);
        }
    }

    static async void StartBridge()
    {
        try
        {
            await Task.Delay(800);
            bool started = await MCPServiceLocator.Bridge.StartAsync();
            Debug.Log("McpBridgeBootstrap: bridge started = " + started);
        }
        catch (Exception e)
        {
            Debug.Log("McpBridgeBootstrap: " + e.Message);
        }
    }
}
#endif
