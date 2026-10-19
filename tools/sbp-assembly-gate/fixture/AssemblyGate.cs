// ------------------------------------------------------------
//         File: AssemblyGate.cs
//        Brief: Validates SBP package activation and assembly dependency isolation.
//
//       Author: VyronLee, lwz_jz@hotmail.com
//
//     Modified: 2026-10-19 20:06:53
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using System;
using System.IO;
using System.Linq;
using UnityEditor;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;
using UnityEngine;

namespace vFrame.Bundler.AssemblyGate
{
    /// <summary>Checks imported assemblies independently of Unity's process exit code.</summary>
    public static class AssemblyGate
    {
        /// <summary>Records observations and the validation outcome written to gate-result.json.</summary>
        [Serializable]
        private sealed class GateResult
        {
            /// <summary>Unity Editor version running the gate.</summary>
            public string editorVersion;
            /// <summary>Registered SBP package version, or "absent" if not installed.</summary>
            public string sbpVersion;
            /// <summary>Whether the optional assembly's marker type can be resolved.</summary>
            public bool optionalAssemblyPresent;
            /// <summary>Whether the real pipeline implementation can be resolved.</summary>
            public bool pipelinePresent;
            /// <summary>Assembly name reported by the marker for the SBP build API.</summary>
            public string backendAssembly;
            /// <summary>Whether all package activation and dependency checks succeeded.</summary>
            public bool passed;
            /// <summary>Full exception text on failure; unset on success.</summary>
            public string error;
        }

        /// <summary>Runs after compilation in a fresh project and writes the observed package state.</summary>
        public static void Run()
        {
            var result = new GateResult { editorVersion = Application.unityVersion };
            try
            {
                var args = Environment.GetCommandLineArgs();
                var expectedIndex = Array.IndexOf(args, "-sbpExpected");
                if (expectedIndex < 0 || expectedIndex + 1 >= args.Length)
                    throw new ArgumentException("Pass -sbpExpected present|absent.");
                var expected = args[expectedIndex + 1];
                if (expected != "present" && expected != "absent")
                    throw new ArgumentException("Unknown SBP expectation: " + expected);

                var package = PackageInfo.GetAllRegisteredPackages()
                    .SingleOrDefault(p => p.name == "com.unity.scriptablebuildpipeline");
                result.sbpVersion = package == null ? "absent" : package.version;
                if (result.sbpVersion != (expected == "present" ? "1.20.1" : "absent"))
                    throw new InvalidOperationException("Unexpected SBP version: " + result.sbpVersion);

                var optional = Type.GetType(
                    "vFrame.Bundler.SBP.Editor.OptionalAssemblyMarker, vFrame.Bundler.SBP.Editor");
                result.optionalAssemblyPresent = optional != null;
                if (result.optionalAssemblyPresent != (expected == "present"))
                    throw new InvalidOperationException("Optional assembly activation does not match package presence.");
                if (optional != null)
                {
                    result.backendAssembly = (string)optional.GetMethod("GetBackendAssemblyName").Invoke(null, null);
                    if (result.backendAssembly != "Unity.ScriptableBuildPipeline.Editor")
                        throw new InvalidOperationException("Candidate did not resolve the SBP build API.");
                }

                var pipeline = Type.GetType(
                    "vFrame.Bundler.SBP.Editor.SbpPipeline, vFrame.Bundler.SBP.Editor", false);
                result.pipelinePresent = pipeline != null;
                if (result.pipelinePresent != (expected == "present"))
                    throw new InvalidOperationException("Real SBP pipeline activation does not match package presence.");
                if (pipeline != null && !typeof(Editor.IPipeline).IsAssignableFrom(pipeline))
                    throw new InvalidOperationException("The installed SBP pipeline must implement IPipeline.");

                foreach (var assembly in new[] { typeof(BundlerManifest).Assembly, typeof(Editor.BundleGenerator).Assembly })
                {
                    if (assembly.GetReferencedAssemblies().Any(r => r.Name.StartsWith("Unity.ScriptableBuildPipeline")))
                        throw new InvalidOperationException("Mandatory SBP reference in " + assembly.GetName().Name);
                }
                result.passed = true;
            }
            catch (Exception exception)
            {
                result.error = exception.ToString();
                Debug.LogException(exception);
            }
            File.WriteAllText("gate-result.json", JsonUtility.ToJson(result, true));
            Debug.Log("SBP_ASSEMBLY_GATE: " + JsonUtility.ToJson(result));
            EditorApplication.Exit(result.passed ? 0 : 1);
        }
    }
}
