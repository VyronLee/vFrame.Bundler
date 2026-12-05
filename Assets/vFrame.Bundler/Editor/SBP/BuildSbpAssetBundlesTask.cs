// ------------------------------------------------------------
//         File: BuildSbpAssetBundlesTask.cs
//        Brief: SBP-only build step: validates options and names, runs SBP and exports neutral bundle results.
//       Author: VyronLee, lwz_jz@hotmail.com
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Pipeline;
using UnityEditor.Build.Pipeline.Interfaces;
using UnityEditor.Build.Pipeline.Tasks;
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
            var builds = BuildAssetBundleTask.CollectBuilds(context);
            ValidateBundleNames(builds);
            var options = SbpBuildOptions.From(settings);
            var parameters = CreateParameters(settings, options);
            var content = CreateContent(builds);
            var dryRun = new ExportDryRunResultsTask();
            var log = new SbpBuildLog();

            IBundleBuildResults results;
            ReturnCode code;
            using (var errors = new SbpLogErrorCapture()) {
                code = ContentPipeline.BuildAssetBundles(parameters, content, out results,
                    CreateTasks(options, dryRun), log);
                Report(settings, options, log, errors, results, code, dryRun);
            }

            context.BuiltBundles = ExportBuiltBundles(options, results, dryRun);
        }

        /// <summary>Rejects bundle names that cannot become file paths before SBP runs.</summary>
        /// <param name="builds">Normalized build descriptors to validate.</param>
        private static void ValidateBundleNames(IEnumerable<AssetBundleBuild> builds)
        {
            foreach (var build in builds) {
                var name = build.assetBundleName;
                var invalid = string.IsNullOrWhiteSpace(name)
                              || name.IndexOfAny(InvalidBundleNameChars) >= 0
                              || name.Split('/').Any(segment => segment.Length == 0 || segment == "." || segment == "..");
                if (invalid) {
                    throw new BundleException(
                        $"Invalid AssetBundle name '{name}'. No output was changed.");
                }
            }
        }

        /// <summary>Creates SBP parameters for the selected target and classified options.</summary>
        /// <param name="settings">Caller-owned build settings.</param>
        /// <param name="options">Classified SBP options.</param>
        /// <returns>Parameters whose output folder is the configured bundle path.</returns>
        private static BundleBuildParameters CreateParameters(BundleBuildSettings settings, SbpBuildOptions options)
        {
            var target = settings.BuildTarget;
            var group = BuildPipeline.GetBuildTargetGroup(target);
            if (!BuildPipeline.IsBuildTargetSupported(group, target)) {
                throw new BundleException(
                    $"Build target {target} is not available in this Editor; install its platform module or " +
                    "select another BundleBuildSettings.BuildTarget. No output was changed.");
            }

            return new BundleBuildParameters(target, group, settings.BundlePath) {
                BundleCompression = options.Compression,
                ContentBuildFlags = options.ContentBuildFlags,
                UseCache = options.UseCache
            };
        }

        /// <summary>Wraps the SBP layout validation so callers receive a Bundler exception.</summary>
        /// <param name="builds">Normalized build descriptors.</param>
        /// <returns>The explicit asset-to-bundle layout.</returns>
        private static IBundleBuildContent CreateContent(IEnumerable<AssetBundleBuild> builds)
        {
            try {
                return new BundleBuildContent(builds);
            }
            catch (ArgumentException exception) {
                throw new BundleException(
                    $"SBP rejected the bundle layout: {exception.Message} No output was changed.");
            }
        }

        /// <summary>
        ///     Builds on SBP's AssetBundleCompatible task list. A dry run stops before archiving and exports
        ///     metadata instead; a real build keeps the archive step and adds Bundler's header and naming tasks.
        /// </summary>
        /// <param name="options">Classified SBP options.</param>
        /// <param name="dryRun">Task that exports dry-run metadata.</param>
        /// <returns>The ordered tasks to run.</returns>
        private static IList<IBuildTask> CreateTasks(SbpBuildOptions options, ExportDryRunResultsTask dryRun)
        {
            var tasks = new List<IBuildTask>();
            foreach (var task in DefaultBuildTasks.Create(DefaultBuildTasks.Preset.AssetBundleCompatible)) {
                if (task is ArchiveAndCompressBundles) {
                    if (options.DryRun) {
                        break;
                    }

                    tasks.Add(task);
                    if (options.StripUnityVersion) {
                        tasks.Add(new StripArchiveUnityVersionTask());
                    }
                    continue;
                }

                if (task is AppendBundleHash) {
                    if (options.AppendHash) {
                        tasks.Add(new AppendBundleHashTask());
                    }
                    continue;
                }

                tasks.Add(task);
                if (task is GenerateSubAssetPathMaps) {
                    tasks.Add(new AddFileNameAddressesTask(options.LoadByFileName, options.LoadByFileNameWithExtension));
                }
            }

            if (options.DryRun) {
                tasks.Add(dryRun);
            }

            return tasks;
        }

        /// <summary>Fails the build on SBP errors and on logged errors under StrictMode, then logs what ran.</summary>
        /// <param name="settings">Caller-owned build settings.</param>
        /// <param name="options">Classified SBP options.</param>
        /// <param name="log">Log that counted the executed work.</param>
        /// <param name="errors">Errors captured inside the build window.</param>
        /// <param name="results">SBP results; null when SBP failed before producing any.</param>
        /// <param name="code">SBP return code.</param>
        /// <param name="dryRun">Task holding dry-run metadata.</param>
        /// <exception cref="BundleException">
        ///     SBP failed, or errors were logged inside the build window while StrictMode is on.
        /// </exception>
        private static void Report(BundleBuildSettings settings, SbpBuildOptions options, SbpBuildLog log,
            SbpLogErrorCapture errors, IBundleBuildResults results, ReturnCode code, ExportDryRunResultsTask dryRun)
        {
            if (code < ReturnCode.Success || results == null) {
                throw new BundleException(DescribeFailure(settings, code, log.LastStep));
            }

            var bundleCount = options.DryRun ? dryRun.Dependencies.Count : results.BundleInfos.Count;
            if (errors.Count > 0) {
                var sample = string.Join(" | ", errors.Messages);
                if (options.StrictMode) {
                    throw new BundleException(
                        $"SBP build failed: {errors.Count} error(s) were logged while building {bundleCount} " +
                        $"bundle(s) for target {settings.BuildTarget}, output '{settings.BundlePath}' " +
                        $"(StrictMode). First errors: {sample}");
                }

                Debug.LogWarning(
                    $"ScriptablePipeline build completed with {errors.Count} error(s) logged during the build " +
                    $"because StrictMode is off. First errors: {sample}");
            }

            var cached = results.WriteResults.Count - log.SerializedWrites;
            var serialized = $"{results.WriteResults.Count} serialized file(s) ({log.SerializedWrites} written, {cached} from cache)";
            Debug.Log(options.DryRun
                ? $"SBP dry run finished: {bundleCount} bundle(s), {serialized}; no archive published. " +
                  $"Output '{settings.BundlePath}'."
                : $"SBP build finished: {bundleCount} bundle(s), {serialized}, " +
                  $"{log.Archives} archived ({bundleCount - log.Archives} from cache). Output '{settings.BundlePath}'.");
        }

        /// <summary>Maps SBP return codes to the action the caller can take.</summary>
        /// <param name="lastStep">Last build step SBP started.</param>
        /// <returns>The failure message.</returns>
        private static string DescribeFailure(BundleBuildSettings settings, ReturnCode code, string lastStep)
        {
            const string suffix = " See the Unity console for details.";
            switch (code) {
                case ReturnCode.UnsavedChanges:
                    return "SBP requires saved scenes: save or close the modified scene(s) before building." + suffix;
                case ReturnCode.Canceled:
                    return "SBP build was canceled." + suffix;
                case ReturnCode.Error:
                    return $"SBP build task '{lastStep}' reported an error for target {settings.BuildTarget}, " +
                           $"output '{settings.BundlePath}'." + suffix;
                default:
                    return $"SBP build task '{lastStep}' failed with {code} for target {settings.BuildTarget}, " +
                           $"output '{settings.BundlePath}'." + suffix;
            }
        }

        /// <summary>Extracts bundle names and full dependency closures into the backend-neutral result.</summary>
        /// <param name="options">Classified SBP options.</param>
        /// <param name="results">Successful SBP results.</param>
        /// <param name="dryRun">Task holding dry-run metadata.</param>
        /// <returns>Final bundle names mapped to their final dependency names.</returns>
        private static Dictionary<string, string[]> ExportBuiltBundles(SbpBuildOptions options,
            IBundleBuildResults results, ExportDryRunResultsTask dryRun)
        {
            var built = new Dictionary<string, string[]>();
            var hashes = options.DryRun ? dryRun.Hashes : ToHashes(results);
            foreach (var name in hashes.Keys) {
                var dependencies = options.DryRun ? dryRun.Dependencies[name] : results.BundleInfos[name].Dependencies;
                built[FinalName(name, hashes[name], options)] = (dependencies ?? Array.Empty<string>())
                    .Select(dependency => FinalName(dependency, hashes[dependency], options))
                    .ToArray();
            }

            return built;
        }

        private static string FinalName(string name, Hash128 hash, SbpBuildOptions options)
        {
            return options.AppendHash ? SbpBundleName.AppendHash(name, hash) : name;
        }

        private static Dictionary<string, Hash128> ToHashes(IBundleBuildResults results)
        {
            return results.BundleInfos.ToDictionary(pair => pair.Key, pair => pair.Value.Hash);
        }
    }
}
