using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class BuildScript
{
    // Called by GameCI: -executeMethod BuildScript.BuildAndroid
    public static void BuildAndroid()
    {
        PlayerSettings.companyName = "Nova Studio";
        PlayerSettings.productName = "Shadow of the Sand Throne";
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.novastudio.shadowofthesandthrone");
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
        PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevel34;
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64 | AndroidArchitecture.ARMv7;
        EditorUserBuildSettings.buildAppBundle = false;

        // Project lives in unity/ subfolder; workflow uploads build/Android/*.apk
        // from repo root, so write one level up from the project directory.
        string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../build/Android"));
        Directory.CreateDirectory(outDir);
        string apk = Path.Combine(outDir, "ShadowOfTheSandThrone.apk");

        var options = new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/Main.unity" },
            locationPathName = apk,
            target = BuildTarget.Android,
            options = BuildOptions.None
        };
        BuildReport report = BuildPipeline.BuildPlayer(options);
        if (report.summary.result != BuildResult.Succeeded)
        {
            throw new System.Exception("Android build failed: " + report.summary.result);
        }
        if (!File.Exists(apk))
        {
            throw new System.Exception("Android build reported success but APK missing: " + apk);
        }
        Debug.Log("Android build succeeded: " + apk + " (" + report.summary.totalSize + " bytes)");
    }
}
