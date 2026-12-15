using System;
using System.Diagnostics;
using System.IO;
using UnityEngine;

// The Windows edition starts through UMO_Kor_Launcher.exe, which checks the game data,
// converts textures when needed and checks for updates before starting the game.
// If someone starts UMO_Kor.exe directly, hand over to the launcher and quit.
public static class UMOLauncherRedirect
{
    public const string Argument = "-umo-launcher";
    public const string LauncherName = "UMO_Kor_Launcher.exe";

    public static bool LaunchedByLauncher
    {
        get
        {
            foreach (string argument in Environment.GetCommandLineArgs())
                if (string.Equals(argument, Argument, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }
    }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Redirect()
    {
        if (LaunchedByLauncher)
            return;
        try
        {
            string root = Path.GetDirectoryName(Application.dataPath);
            string launcher = Path.Combine(root, LauncherName);
            // Builds made by the PC build assistant have no launcher and run as before.
            if (!File.Exists(launcher))
                return;
            Process.Start(new ProcessStartInfo(launcher) { WorkingDirectory = root, UseShellExecute = true });
            // Nothing is loaded or saved yet, so end at once instead of a slow Application.Quit.
            Process.GetCurrentProcess().Kill();
        }
        catch (Exception e)
        {
            UnityEngine.Debug.Log("[UMO launcher] Could not start the launcher: " + e.Message);
        }
    }
#endif
}
