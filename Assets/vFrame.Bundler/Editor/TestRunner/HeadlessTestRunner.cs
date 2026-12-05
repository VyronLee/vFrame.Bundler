// ------------------------------------------------------------
//         File: HeadlessTestRunner.cs
//        Brief: Runs EditMode and PlayMode tests in-process via TestRunnerApi under
//               batchmode -executeMethod, writing XML results and the process exit code.
//
//       Author: VyronLee, lwz_jz@hotmail.com
//
//     Modified: 2026-09-22 04:18:36
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================



using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Text;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace vFrame.Bundler.TestRunner.Editor
{
    /// <summary>
    ///     In-process test runner for the standalone Bundler project. Runs tests via
    ///     <c>TestRunnerApi</c> (no Unity Test Protocol port), so it works under
    ///     <c>Unity -batchmode -executeMethod</c> even where <c>-runTests</c> is blocked.
    ///
    ///     <para>
    ///         This is a self-contained copy of vFrame.Core.Unity's HeadlessTestRunner: the Bundler
    ///         is standalone (no vFrame.Core.Unity dependency), so the shared runner cannot be
    ///         referenced. Keep the EditMode half in sync with the Core.Unity original.
    ///     </para>
    ///     <para>
    ///         EditMode usage:
    ///         <code>
    /// Unity -batchmode -nographics -quit -projectPath &lt;Bundler&gt; `
    ///   -executeMethod vFrame.Bundler.TestRunner.Editor.HeadlessTestRunner.RunAllEditMode `
    ///   -logFile &lt;path&gt;
    ///         </code>
    ///     </para>
    ///     <para>
    ///         PlayMode usage (Bundler-local): the run is asynchronous, so do not pass <c>-quit</c>;
    ///         the runner exits the process once the run finished. Omit <c>-nographics</c> to run
    ///         the rendering cases too.
    ///         <code>
    /// Unity -batchmode -projectPath &lt;Bundler&gt; `
    ///   -executeMethod vFrame.Bundler.TestRunner.Editor.HeadlessTestRunner.RunAllPlayMode `
    ///   -logFile &lt;path&gt;
    ///         </code>
    ///     </para>
    ///     <para>Exit codes: 0 = all pass, 1 = failures, 2 = no tests ran.</para>
    ///     <para>Results: <c>TestResults/headless-editmode-results.xml</c>, <c>TestResults/headless-playmode-results.xml</c>.</para>
    /// </summary>
    public static class HeadlessTestRunner
    {
        private const string EditModeResultsPath = "TestResults/headless-editmode-results.xml";
        private const string PlayModeResultsPath = "TestResults/headless-playmode-results.xml";

        /// <summary>Parameterless entry point for <c>-executeMethod</c>; runs all EditMode tests.</summary>
        public static void RunAllEditMode() => Run(TestMode.EditMode, null);

        /// <summary>
        ///     Parameterless entry point for <c>-executeMethod</c>; runs all PlayMode tests. The run is
        ///     asynchronous, so the process stays alive until the finished run exits it.
        /// </summary>
        public static void RunAllPlayMode() => Run(TestMode.PlayMode, null);

        /// <summary>
        ///     Executes EditMode tests synchronously, writes the results XML and exits the editor
        ///     with 0 (all passed), 1 (at least one failure) or 2 (no tests ran).
        /// </summary>
        /// <param name="assemblies">
        ///     Optional test assembly names to restrict the run to; null or empty means all.
        /// </param>
        public static void Run(params string[] assemblies) => Run(TestMode.EditMode, assemblies);

        /// <summary>Starts one test run whose state finishes and exits the process.</summary>
        /// <param name="mode">EditMode or PlayMode.</param>
        /// <param name="assemblies">Optional test assembly names; null or empty means all.</param>
        private static void Run(TestMode mode, string[] assemblies)
        {
            var playMode = mode == TestMode.PlayMode;
            var state = HeadlessRunState.instance;
            state.Begin(playMode ? PlayModeResultsPath : EditModeResultsPath, playMode ? "PlayMode" : "EditMode");
            var api = ScriptableObject.CreateInstance<TestRunnerApi>();
            state.Register(api);
            api.Execute(new ExecutionSettings(new Filter {
                testMode = mode,
                assemblyNames = assemblies == null || assemblies.Length == 0 ? null : assemblies
            }) {
                runSynchronously = !playMode
            });
            // A PlayMode run finishes through RunFinished once its tests are done.
            if (!playMode && !state.IsFinished) {
                state.Finish();
            }
        }
    }

    /// <summary>
    ///     Registers the collector of a running test run again after every domain reload. Entering
    ///     PlayMode reloads the domain and <c>TestRunnerApi</c> keeps its callbacks in memory only.
    /// </summary>
    [InitializeOnLoad]
    internal static class HeadlessRunRestarter
    {
        static HeadlessRunRestarter()
        {
            HeadlessRunState.instance.Resume();
        }
    }

    /// <summary>
    ///     Run state of the headless runner: result counters and failure details collected by the
    ///     callbacks of one run, the results XML built from them, and the process exit. It is a
    ///     <c>ScriptableSingleton</c> so the state survives the domain reloads of a run.
    /// </summary>
    internal sealed class HeadlessRunState : ScriptableSingleton<HeadlessRunState>
    {
        /// <summary>File the results XML of the run is written to.</summary>
        [SerializeField] private string resultsPath;
        /// <summary>Test mode named in the summary log.</summary>
        [SerializeField] private string mode;
        /// <summary>Whether a run was started and did not finish yet.</summary>
        [SerializeField] private bool running;
        /// <summary>Whether the run already finished.</summary>
        [SerializeField] private bool finished;
        /// <summary>Run-wide result counters copied from the finished run.</summary>
        [SerializeField] public int PassCount, FailCount, SkipCount, InconclusiveCount;
        /// <summary>Descriptions of finished non-suite tests that failed.</summary>
        [SerializeField] private List<string> failures = new List<string>();

        /// <summary>Whether the run already finished.</summary>
        public bool IsFinished => finished;

        /// <summary>Resets the state for a new run.</summary>
        /// <param name="path">File the results XML is written to.</param>
        /// <param name="modeName">Test mode named in the summary log.</param>
        public void Begin(string path, string modeName)
        {
            resultsPath = path;
            mode = modeName;
            running = true;
            finished = false;
            PassCount = FailCount = SkipCount = InconclusiveCount = 0;
            failures.Clear();
        }

        /// <summary>Registers a fresh collector on a new <c>TestRunnerApi</c> if a run is waiting for its result.</summary>
        public void Resume()
        {
            if (running && !finished) {
                Register(ScriptableObject.CreateInstance<TestRunnerApi>());
            }
        }

        /// <summary>Registers a collector that feeds this state on the given <c>TestRunnerApi</c>.</summary>
        /// <param name="api">Api to register the collector on.</param>
        public void Register(TestRunnerApi api)
        {
            api.RegisterCallbacks(new Collector(this));
        }

        /// <summary>Records the failure details of a finished non-suite test, if any.</summary>
        /// <param name="result">Result of the finished test.</param>
        public void Record(ITestResultAdaptor result)
        {
            if (result.Test.IsSuite || result.TestStatus != TestStatus.Failed) return;
            failures.Add("[" + result.ResultState + "] " + result.FullName + "\n" +
                         result.Message + "\n" + result.StackTrace);
        }

        /// <summary>Copies the run-wide result counters from the completed run and exits.</summary>
        /// <param name="result">Aggregated result of the completed test run.</param>
        public void Complete(ITestResultAdaptor result)
        {
            PassCount = result.PassCount;
            FailCount = result.FailCount;
            SkipCount = result.SkipCount;
            InconclusiveCount = result.InconclusiveCount;
            Finish();
        }

        /// <summary>
        ///     Writes the results XML, logs the pass/fail summary and exits the editor process
        ///     with the appropriate exit code.
        /// </summary>
        public void Finish()
        {
            if (finished) return;
            finished = true;
            running = false;

            Directory.CreateDirectory("TestResults");
            File.WriteAllText(resultsPath, ToXml(), Encoding.UTF8);
            var total = PassCount + FailCount + SkipCount + InconclusiveCount;
            Debug.Log("[HeadlessTestRunner] passed=" + PassCount +
                      " failed=" + FailCount +
                      " skipped=" + SkipCount +
                      " inconclusive=" + InconclusiveCount +
                      " total=" + total);
            if (total == 0) {
                Debug.LogError("[HeadlessTestRunner] No " + mode + " tests ran. " +
                               "Check the assembly name(s) and that the test asmdef compiles.");
                EditorApplication.Exit(2);
                return;
            }
            EditorApplication.Exit(FailCount > 0 ? 1 : 0);
        }

        /// <summary>Serializes the collected counters and failure details to XML.</summary>
        /// <returns>The full text of the custom results XML document.</returns>
        private string ToXml()
        {
            var sb = new StringBuilder();
            sb.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
            sb.AppendLine("<test-results>");
            sb.AppendLine("  <assembly passed=\"" + PassCount + "\" failed=\"" + FailCount +
                          "\" skipped=\"" + SkipCount + "\" inconclusive=\"" + InconclusiveCount + "\" />");
            foreach (var failure in failures) {
                sb.AppendLine("  <failure>");
                sb.AppendLine("    " + SecurityElement.Escape(failure));
                sb.AppendLine("  </failure>");
            }
            sb.AppendLine("</test-results>");
            return sb.ToString();
        }

        /// <summary>Feeds the callbacks of one registration into the run state.</summary>
        private sealed class Collector : ICallbacks
        {
            private readonly HeadlessRunState state;

            public Collector(HeadlessRunState state)
            {
                this.state = state;
            }

            /// <summary>No-op; run start notifications are not used.</summary>
            /// <param name="testsToRun">Root test adaptor for the run about to execute.</param>
            public void RunStarted(ITestAdaptor testsToRun) { }

            /// <summary>Copies the run-wide result counters from the completed run and exits.</summary>
            /// <param name="result">Aggregated result of the completed test run.</param>
            public void RunFinished(ITestResultAdaptor result)
            {
                state.Complete(result);
            }

            /// <summary>No-op; per-test start notifications are not used.</summary>
            /// <param name="test">Test adaptor about to start.</param>
            public void TestStarted(ITestAdaptor test) { }

            /// <summary>Records the failure details of a finished non-suite test, if any.</summary>
            /// <param name="result">Result of the finished test.</param>
            public void TestFinished(ITestResultAdaptor result)
            {
                state.Record(result);
            }
        }
    }
}
