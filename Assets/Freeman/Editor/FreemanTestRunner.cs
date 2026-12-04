using System.IO;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace Freeman.Editor
{
    [InitializeOnLoad]
    public static class FreemanTestRunner
    {
        static readonly TestRunnerApi Api;
        static FreemanTestRunner()
        {
            Api = ScriptableObject.CreateInstance<TestRunnerApi>();
            Api.RegisterCallbacks(new Results());
        }

        [MenuItem("Freeman/Run Edit Mode Regression Tests")]
        public static void Run()
        {
            if (EditorApplication.isPlaying) throw new System.InvalidOperationException("Exit Play Mode before EditMode tests.");
            Api.Execute(new ExecutionSettings(new Filter { testMode = TestMode.EditMode, assemblyNames = new[] { "Freeman.Tests" } }));
        }

        sealed class Results : ICallbacks
        {
            public void RunStarted(ITestAdaptor test) { }
            public void TestStarted(ITestAdaptor test) { }
            public void TestFinished(ITestResultAdaptor result) { }
            public void RunFinished(ITestResultAdaptor result)
            {
                Directory.CreateDirectory("Logs/Freeman");
                TestRunnerApi.SaveResultToFile(result, "Logs/Freeman/spatial-editmode-results.xml");
                File.WriteAllText("Logs/Freeman/spatial-tests.txt", $"Passed={result.PassCount} Failed={result.FailCount} Skipped={result.SkipCount}");
                Debug.Log($"FREEMAN TESTS passed={result.PassCount} failed={result.FailCount}");
            }
        }
    }
}
