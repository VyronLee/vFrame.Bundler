// ------------------------------------------------------------
//         File: BuildSbpAssetBundlesTask.cs
//        Brief: Builds the initial default-settings SBP slice and exports neutral results.
//       Author: VyronLee, lwz_jz@hotmail.com
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Pipeline;
using UnityEditor.Build.Pipeline.Interfaces;
using UnityEditor.Build.Pipeline.Utilities;
using UnityEngine;
using vFrame.Bundler.Editor;
using BuildContext = vFrame.Bundler.Editor.BuildContext;

namespace vFrame.Bundler.SBP.Editor
{
    /// <summary>SBP-only build step; no SBP type escapes into shared tasks or runtime.</summary>
    internal sealed class BuildSbpAssetBundlesTask : BuildTaskBase
    {
        private static readonly char[] InvalidBundleNameChars = { ':', '*', '?', '"', '<', '>', '|', '\0' };

        /// <summary>Validates inputs, builds bundles and records names and full dependency sets.</summary>
        /// <param name="context">Analyzed assets and caller-owned settings.</param>
        public override void Run(BuildContext context)
        {
            var settings = context.BuildSettings;
            // shortcut: only the approved default slice is implemented; extend with verified mappings in #114/#115/#116.
            if (settings.DryRun || settings.AssetBundleBuildOptions != new BundleBuildSettings().AssetBundleBuildOptions) {
                throw new BundleException(
                    "This initial ScriptablePipeline delivery requires DryRun=false and the default " +
                    "AssetBundleBuildOptions. Additional mappings await #115/#116; " +
                    "StripUnatlasedSpriteCopies is explicitly unsupported. No output was changed.");
            }

            var builds = BuildAssetBundleTask.CollectBuilds(context);
            ValidateBundleNames(builds);

            IBundleBuildContent content;
            try {
                content = new BundleBuildContent(builds);
            }
            catch (Exception ex) {
                throw new BundleException(
                    $"SBP build content validation failed for {builds.Length} bundle(s): {ex.Message} No output was changed.");
            }

            var group = BuildPipeline.GetBuildTargetGroup(settings.BuildTarget);
            var parameters = new BundleBuildParameters(settings.BuildTarget, group, settings.BundlePath) {
                BundleCompression = BuildCompression.LZ4
            };
            var tasks = DefaultBuildTasks.Create(DefaultBuildTasks.Preset.AssetBundleCompatible);
            var buildLog = new BuildLog();
            var errors = new ConcurrentQueue<string>();
            Application.LogCallback captureError = (message, stack, type) => {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) {
                    errors.Enqueue(message);
                }
            };

            IBundleBuildResults results;
            ReturnCode code;
            Application.logMessageReceivedThreaded += captureError;
            try {
                code = ContentPipeline.BuildAssetBundles(parameters, content, out results, tasks, buildLog);
            }
            finally {
                Application.logMessageReceivedThreaded -= captureError;
            }

            if (code < ReturnCode.Success || results == null || !errors.IsEmpty) {
                throw new BundleException(
                    $"SBP build failed ({code}) for {builds.Length} bundle(s), target {settings.BuildTarget}, " +
                    $"output '{settings.BundlePath}'. Build errors: {string.Join("; ", errors)}. See the Unity console.");
            }

            // SBP 1.20.1 ArchiveAndCompressBundles already computes the full dependency closure.
            context.BuiltBundles = results.BundleInfos.ToDictionary(
                pair => pair.Key,
                pair => pair.Value.Dependencies ?? Array.Empty<string>());
        }

        /// <summary>Rejects invalid bundle names before SBP runs so prior output stays untouched.</summary>
        /// <param name="builds">Normalized build descriptors to validate.</param>
        private static void ValidateBundleNames(IEnumerable<AssetBundleBuild> builds)
        {
            foreach (var build in builds) {
                var name = build.assetBundleName;
                if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(InvalidBundleNameChars) >= 0) {
                    throw new BundleException(
                        $"Invalid AssetBundle name '{name}'. No output was changed.");
                }
                var segments = name.Split('/');
                if (segments.Any(segment => segment == "..")) {
                    throw new BundleException(
                        $"Invalid AssetBundle path traversal in '{name}'. No output was changed.");
                }
            }
        }
    }
}
