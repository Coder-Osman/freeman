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
        public static void Build()
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                throw new System.InvalidOperationException("Unity did not activate the Android build target.");

            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.freeman.rhythmgame");
            PlayerSettings.productName = "Freeman";
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            EditorUserBuildSettings.buildAppBundle = false;
            AssetDatabase.SaveAssets();

            var scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
            if (scenes.Length == 0)
                throw new System.InvalidOperationException("No enabled scenes are configured for the Android build.");

            var output = Path.GetFullPath("Builds/SpacePro/Freeman-Space-Pro-Dev.apk");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = output,
                target = BuildTarget.Android,
                options = BuildOptions.Development | BuildOptions.AllowDebugging
            });

            File.WriteAllText(Path.ChangeExtension(output, ".build-report.txt"),
                $"Result={report.summary.result}\nErrors={report.summary.totalErrors}\nWarnings={report.summary.totalWarnings}\nSize={report.summary.totalSize}\nOutput={output}\n");
            if (report.summary.result != BuildResult.Succeeded)
                throw new System.InvalidOperationException($"Android build failed: {report.summary.totalErrors} errors.");

            Debug.Log($"SPACE PRO APK READY: {output}");
        }
    }
}
#endif
