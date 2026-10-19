// ------------------------------------------------------------
//         File: BuildSbpAssetBundlesTask.cs
//        Brief: Builds the initial default-settings SBP slice and exports neutral results.
//       Author: VyronLee, lwz_jz@hotmail.com
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Pipeline;
using UnityEditor.Build.Pipeline.Interfaces;
using UnityEngine;
using vFrame.Bundler.Editor;
using BuildContext = vFrame.Bundler.Editor.BuildContext;

namespace vFrame.Bundler.SBP.Editor
{
    /// <summary>SBP-only build step; no SBP type escapes into shared tasks or runtime.</summary>
    internal sealed class BuildSbpAssetBundlesTask : BuildTaskBase
    {
        /// <summary>Validates inputs, builds bundles and records names and full dependency sets.</summary>
        /// <param name="context">Analyzed assets and caller-owned settings.</param>
        public override void Run(BuildContext context)
        {
            var settings = context.BuildSettings;
            // shortcut: only the approved default slice is implemented; extend with verified mappings in #115/#116.
            if (settings.DryRun || settings.AssetBundleBuildOptions != new BundleBuildSettings().AssetBundleBuildOptions) {
                throw new BundleException(
                    "This initial ScriptablePipeline delivery requires DryRun=false and the default " +
                    "AssetBundleBuildOptions. Additional mappings await #115/#116; " +
                    "StripUnatlasedSpriteCopies is explicitly unsupported. No output was changed.");
            }
            var builds = BuildAssetBundleTask.CollectBuilds(context);
            var parameters = new BundleBuildParameters(settings.BuildTarget,
                BuildPipeline.GetBuildTargetGroup(settings.BuildTarget), settings.BundlePath) {
                BundleCompression = BuildCompression.LZ4
            };
            var errors = new List<string>();
            Application.LogCallback captureError = (message, stack, type) => {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) {
                    errors.Add(message);
                }
            };
            IBundleBuildResults results;
            ReturnCode code;
            Application.logMessageReceived += captureError;
            try {
                code = ContentPipeline.BuildAssetBundles(parameters, new BundleBuildContent(builds), out results);
            }
            finally {
                Application.logMessageReceived -= captureError;
            }
            if (code < ReturnCode.Success || results == null || errors.Count > 0) {
                throw new BundleException(
                    $"SBP build failed ({code}) for {builds.Length} bundle(s), target {settings.BuildTarget}, " +
                    $"output '{settings.BundlePath}'. Build errors: {string.Join("; ", errors)}. See the Unity console.");
            }
            // SBP 1.20.1 ArchiveAndCompressBundles already computes the full dependency closure.
            context.BuiltBundles = results.BundleInfos.ToDictionary(pair => pair.Key, pair => pair.Value.Dependencies);
        }
    }
}
