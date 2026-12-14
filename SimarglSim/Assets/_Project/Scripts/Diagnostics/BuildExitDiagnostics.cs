using System;
using UnityEngine;

namespace Simargl.Diagnostics
{
    public static class BuildExitDiagnostics
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Register()
        {
            Application.wantsToQuit -= OnWantsToQuit;
            Application.quitting -= OnQuitting;
            Application.wantsToQuit += OnWantsToQuit;
            Application.quitting += OnQuitting;
            Debug.Log("[BuildDiagnostics] Exit hooks registered.");
        }

        private static bool OnWantsToQuit()
        {
            Debug.Log("[BuildDiagnostics] wantsToQuit; frame=" + Time.frameCount
                + "; uptime=" + Time.realtimeSinceStartup.ToString("F2")
                + "\n" + Environment.StackTrace);
            return true;
        }

        private static void OnQuitting()
        {
            Debug.Log("[BuildDiagnostics] quitting; frame=" + Time.frameCount
                + "; uptime=" + Time.realtimeSinceStartup.ToString("F2"));
        }
    }
}
