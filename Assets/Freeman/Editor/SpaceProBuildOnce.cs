#if UNITY_EDITOR
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Freeman.Editor
{
    public static class SpaceProBuildOnce
    {
        public static void Build() => BuildApk("com.freeman.rhythmgame", "Freeman",
            "Builds/SpacePro/Freeman-Space-Pro-Dev.apk", BuildOptions.Development | BuildOptions.AllowDebugging);

        public static void BuildDeviceTest() => BuildApk("com.freeman.rhythmgame.dev", "Freeman Dev",
            "Builds/SpacePro/Freeman-Space-Pro-Device-Test.apk", BuildOptions.None);

        static void BuildApk(string packageName, string productName, string outputPath, BuildOptions options)
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                throw new System.InvalidOperationException("Unity did not activate the Android build target.");

            var scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
            if (scenes.Length == 0)
                throw new System.InvalidOperationException("No enabled scenes are configured for the Android build.");

            var output = Path.GetFullPath(outputPath);
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            string previousPackage = PlayerSettings.GetApplicationIdentifier(BuildTargetGroup.Android);
            string previousProduct = PlayerSettings.productName;
            var previousArchitectures = PlayerSettings.Android.targetArchitectures;
            bool previousBuildAppBundle = EditorUserBuildSettings.buildAppBundle;
            bool previousExportProject = EditorUserBuildSettings.exportAsGoogleAndroidProject;
            BuildReport report;
            try
            {
                PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, packageName);
                PlayerSettings.productName = productName;
                PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
                EditorUserBuildSettings.buildAppBundle = false;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
                report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = scenes,
                    locationPathName = output,
                    target = BuildTarget.Android,
                    options = options
                });
            }
            finally
            {
                PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, previousPackage);
                PlayerSettings.productName = previousProduct;
                PlayerSettings.Android.targetArchitectures = previousArchitectures;
                EditorUserBuildSettings.buildAppBundle = previousBuildAppBundle;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = previousExportProject;
                AssetDatabase.SaveAssets();
            }

            File.WriteAllText(Path.ChangeExtension(output, ".build-report.txt"),
                $"Result={report.summary.result}\nErrors={report.summary.totalErrors}\nWarnings={report.summary.totalWarnings}\nSize={report.summary.totalSize}\nOutput={output}\n");
            if (report.summary.result != BuildResult.Succeeded)
                throw new System.InvalidOperationException($"Android build failed: {report.summary.totalErrors} errors.");

            Debug.Log($"SPACE PRO APK READY: {output}");
        }
    }
}
#endif
