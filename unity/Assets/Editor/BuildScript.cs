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

        string outDir = "build/Android";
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
            Debug.LogError("Android build failed: " + report.summary.result);
            EditorApplication.Exit(1);
        }
        Debug.Log("Android build succeeded: " + apk + " (" + report.summary.totalSize + " bytes)");
    }
}
