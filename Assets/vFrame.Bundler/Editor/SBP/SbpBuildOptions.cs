// ------------------------------------------------------------
//         File: SbpBuildOptions.cs
//        Brief: Classifies BuildAssetBundleOptions for the SBP backend: mapped, documented or rejected.
//       Author: VyronLee, lwz_jz@hotmail.com
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using System;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Content;
using UnityEngine;
using vFrame.Bundler.Editor;
using BuildCompression = UnityEngine.BuildCompression;

namespace vFrame.Bundler.SBP.Editor
{
    /// <summary>
    ///     SBP interpretation of <see cref="BuildAssetBundleOptions" />. Every set bit is either mapped to an SBP
    ///     parameter, accepted as an explicitly documented fixed behaviour, or rejected before any build work or
    ///     output change; no option is ignored silently.
    /// </summary>
    internal sealed class SbpBuildOptions
    {
        private SbpBuildOptions()
        {
        }

        /// <summary>Serializes content but never archives or publishes bundles.</summary>
        public bool DryRun { get; private set; }

        /// <summary>Whether SBP may reuse its incremental cache.</summary>
        public bool UseCache { get; private set; } = true;

        /// <summary>Whether the content hash is appended to every bundle file name.</summary>
        public bool AppendHash { get; private set; }

        /// <summary>Whether an error logged inside the build window fails the build.</summary>
        public bool StrictMode { get; private set; }

        /// <summary>Whether assets stay loadable by file name without extension.</summary>
        public bool LoadByFileName { get; private set; } = true;

        /// <summary>Whether assets stay loadable by file name with extension.</summary>
        public bool LoadByFileNameWithExtension { get; private set; } = true;

        /// <summary>Archive compression applied to every bundle.</summary>
        public BuildCompression Compression { get; private set; } = BuildCompression.LZMA;

        /// <summary>Serialized-file flags applied to every bundle.</summary>
        public ContentBuildFlags ContentBuildFlags { get; private set; } = ContentBuildFlags.None;

        /// <summary>Whether the archive header must also drop the Unity revision.</summary>
        public bool StripUnityVersion => (ContentBuildFlags & ContentBuildFlags.StripUnityVersion) != 0;

        /// <summary>
        ///     Classifies the options of the caller-owned settings for the SBP backend.
        /// </summary>
        /// <param name="settings">Caller-owned build settings.</param>
        /// <returns>The classified SBP options.</returns>
        /// <exception cref="BundleException">
        ///     Thrown when an option is unknown, unsupported or contradictory. Nothing was built when thrown.
        /// </exception>
        public static SbpBuildOptions From(BundleBuildSettings settings)
        {
            var options = settings.AssetBundleBuildOptions;
            var result = new SbpBuildOptions {
                DryRun = settings.DryRun
            };
            var known = BuildAssetBundleOptions.None;
            foreach (BuildAssetBundleOptions defined in Enum.GetValues(typeof(BuildAssetBundleOptions))) {
                known |= defined;
            }

            var unknown = options & ~known;
            if (unknown != BuildAssetBundleOptions.None) {
                throw NotSupported(unknown, "is not a defined BuildAssetBundleOptions value");
            }

            var compression = BuildAssetBundleOptions.None;
            foreach (BuildAssetBundleOptions bit in Enum.GetValues(typeof(BuildAssetBundleOptions))) {
                if (bit == BuildAssetBundleOptions.None || (options & bit) == BuildAssetBundleOptions.None) {
                    continue;
                }

                switch (bit) {
                    case BuildAssetBundleOptions.UncompressedAssetBundle:
                        result.Compression = BuildCompression.Uncompressed;
                        compression |= bit;
                        break;
                    case BuildAssetBundleOptions.ChunkBasedCompression:
                        result.Compression = BuildCompression.LZ4;
                        compression |= bit;
                        break;
                    case BuildAssetBundleOptions.DisableWriteTypeTree:
                        result.ContentBuildFlags |= ContentBuildFlags.DisableWriteTypeTree;
                        break;
                    case BuildAssetBundleOptions.AssetBundleStripUnityVersion:
                        result.ContentBuildFlags |= ContentBuildFlags.StripUnityVersion;
                        break;
                    case BuildAssetBundleOptions.ForceRebuildAssetBundle:
                        result.UseCache = false;
                        break;
                    case BuildAssetBundleOptions.AppendHashToAssetBundleName:
                        result.AppendHash = true;
                        break;
                    case BuildAssetBundleOptions.DryRunBuild:
                        result.DryRun = true;
                        break;
                    case BuildAssetBundleOptions.StrictMode:
                        result.StrictMode = true;
                        break;
                    case BuildAssetBundleOptions.DisableLoadAssetByFileName:
                        result.LoadByFileName = false;
                        break;
                    case BuildAssetBundleOptions.DisableLoadAssetByFileNameWithExtension:
                        result.LoadByFileNameWithExtension = false;
                        break;
                    case BuildAssetBundleOptions.StripUnatlasedSpriteCopies:
                        throw NotSupported(bit, "stripping of atlased sprite copies is not implemented");
                    default:
                        ClassifyFixedBehaviour(bit);
                        break;
                }
            }

            if (compression == (BuildAssetBundleOptions.UncompressedAssetBundle | BuildAssetBundleOptions.ChunkBasedCompression)) {
                throw NotSupported(compression, "select either UncompressedAssetBundle or ChunkBasedCompression, not both");
            }

            return result;
        }

        /// <summary>
        ///     Accepts options whose Unity behaviour is fixed and already matched by SBP, so that setting or
        ///     clearing them cannot change the outcome. Anything else is rejected rather than dropped.
        /// </summary>
        /// <param name="bit">A single defined option bit that has no direct SBP parameter.</param>
        private static void ClassifyFixedBehaviour(BuildAssetBundleOptions bit)
        {
            switch (bit.ToString()) {
                // Unity marks these obsolete: dependencies are always collected recursively and bundles are deterministic.
                case "CollectDependencies":
                case "CompleteAssets":
                case "DeterministicAssetBundle":
                case "RecurseDependencies":
                // SBP keys its cache on content and type hashes, so neither bit can disable a needed rebuild.
                case "IgnoreTypeTreeChanges":
                case "UseContentHash":
                    return;
                default:
                    throw NotSupported(bit, "has no verified SBP mapping");
            }
        }

        /// <summary>Builds the explicit rejection shared by every unsupported option.</summary>
        /// <param name="bit">The rejected option value.</param>
        /// <param name="reason">Why the option cannot be honoured.</param>
        /// <returns>The exception to throw; output stays unchanged.</returns>
        private static BundleException NotSupported(BuildAssetBundleOptions bit, string reason)
        {
            return new BundleException(
                $"ScriptablePipeline does not support BuildAssetBundleOptions.{bit} ({(int)bit}): {reason}. " +
                "Remove the option or build with BundleGenerator.BuiltinPipeline. No output was changed.");
        }
    }
}
