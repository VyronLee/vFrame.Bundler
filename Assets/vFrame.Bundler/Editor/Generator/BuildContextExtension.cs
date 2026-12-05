// ------------------------------------------------------------
//         File: BuildContextExtension.cs
//        Brief: Computes final bundle file paths for normal, shared, scene and shader bundles,
//               applying optional MD5 path hashing and configured bundle name formatters.
//
//       Author: VyronLee, lwz_jz@hotmail.com
//
//     Modified: 2026-09-22 06:17:14
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================


using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;

namespace vFrame.Bundler.Editor
{
    /// <summary>
    /// Extension methods on <see cref="BuildContext"/> that compute final bundle file paths
    /// for normal, shared, scene and shader bundles.
    /// </summary>
    internal static class BuildContextExtension
    {
        /// <summary>
        /// Builds the final bundle path for a normal asset bundle.
        /// </summary>
        /// <param name="context">Build context providing path hashing and formatter settings.</param>
        /// <param name="path">Logical bundle path to transform.</param>
        /// <returns>The normalized bundle path after optional MD5 hashing and formatter application.</returns>
        public static string BuildBundlePath(this BuildContext context, string path)
        {
            var bundlePath = path.TrimEnd('/');
            bundlePath = HashBundlePathIfNeed(context, bundlePath);
            bundlePath = string.Format(context.BuildSettings.BundleFormatter, bundlePath);
            bundlePath = PathUtils.NormalizeAssetBundlePath(bundlePath);
            return bundlePath;
        }

        /// <summary>
        /// Builds the final bundle path for a shared dependency asset bundle.
        /// </summary>
        /// <param name="context">Build context providing path hashing and formatter settings.</param>
        /// <param name="path">Logical shared bundle path to transform.</param>
        /// <returns>The normalized shared bundle path after optional MD5 hashing and formatter application.</returns>
        public static string BuildSharedBundlePath(this BuildContext context, string path)
        {
            var bundlePath = path.TrimEnd('/');
            bundlePath = HashBundlePathIfNeed(context, bundlePath);
            bundlePath = string.Format(context.BuildSettings.SharedBundleFormatter, bundlePath);
            bundlePath = PathUtils.NormalizeAssetBundlePath(bundlePath);
            return bundlePath;
        }

        /// <summary>
        /// Builds the final bundle path for a scene asset bundle.
        /// </summary>
        /// <param name="context">Build context providing path hashing and formatter settings.</param>
        /// <param name="path">Scene asset path to transform.</param>
        /// <returns>The normalized scene bundle path after optional MD5 hashing and formatter application.</returns>
        /// <exception cref="BundleArgumentException">Thrown when <paramref name="path"/> is not a scene file path.</exception>
        public static string BuildSceneBundlePath(this BuildContext context, string path)
        {
            if (!AssetHelper.IsScene(path)) {
                ThrowHelper.ThrowArgumentException($"Scene file path required, got: {path}");
            }

            var bundlePath = path;
            bundlePath = HashBundlePathIfNeed(context, bundlePath);
            bundlePath = string.Format(context.BuildSettings.SceneBundleFormatter, bundlePath);
            bundlePath = PathUtils.NormalizeAssetBundlePath(bundlePath);
            return bundlePath;
        }

        /// <summary>
        /// Builds the final bundle path of the separated shared shader bundle.
        /// </summary>
        /// <param name="context">Build context providing the shader bundle path, hashing and formatter settings.</param>
        /// <returns>The normalized shader bundle path after optional MD5 hashing.</returns>
        public static string BuildSharedShaderBundlePath(this BuildContext context)
        {
            var bundlePath = context.BuildSettings.SeparatedShaderBundlePath.TrimEnd('/');
            bundlePath = HashBundlePathIfNeed(context, bundlePath);
            bundlePath = PathUtils.NormalizeAssetBundlePath(bundlePath);
            return bundlePath;
        }

        /// <summary>Builds the file name of a bundle, including an appended content hash when there is one.</summary>
        /// <param name="context">Build context carrying the recorded bundle file names.</param>
        /// <param name="bundlePath">Bundle path to resolve.</param>
        /// <returns>The file name on disk for <paramref name="bundlePath" />.</returns>
        public static string BuildBundleFileName(this BuildContext context, string bundlePath)
        {
            return context.BundleFileNames.TryGetValue(bundlePath, out var fileName) ? fileName : bundlePath;
        }

        /// <summary>
        ///     Maps built bundle names that carry an appended content hash back to their bundle paths. With
        ///     AppendHashToAssetBundleName every backend reports file names such as
        ///     <c>name_&lt;hash&gt;.ab</c>; outcome validation and manifest generation work on bundle paths, so
        ///     the file names are recorded in <see cref="BuildContext.BundleFileNames" /> and removed from the
        ///     built results. Without the option, or when no name carries a hash, nothing changes.
        /// </summary>
        /// <param name="context">Build context providing the desired bundles and receiving normalized results.</param>
        public static void RemoveAppendedHashes(this BuildContext context)
        {
            if ((context.BuildSettings.AssetBundleBuildOptions & BuildAssetBundleOptions.AppendHashToAssetBundleName) == 0 ||
                context.BuiltBundles == null) {
                return;
            }

            var desired = new HashSet<string>(context.BundleInfos.Keys);
            var bundlePaths = new Dictionary<string, string>();
            foreach (var fileName in context.BuiltBundles.Keys) {
                var bundlePath = StripAppendedHash(fileName);
                if (bundlePath != fileName && desired.Contains(bundlePath)) {
                    bundlePaths[fileName] = bundlePath;
                }
            }

            if (bundlePaths.Count == 0) {
                return;
            }

            var rebuilt = new Dictionary<string, string[]>();
            foreach (var pair in context.BuiltBundles) {
                var bundlePath = bundlePaths.TryGetValue(pair.Key, out var mapped) ? mapped : pair.Key;
                context.BundleFileNames[bundlePath] = pair.Key;
                rebuilt[bundlePath] = pair.Value
                    .Select(dependency => bundlePaths.TryGetValue(dependency, out var dependencyPath) ? dependencyPath : dependency)
                    .ToArray();
            }

            context.BuiltBundles = rebuilt;
        }

        /// <summary>Removes a 32-digit hexadecimal hash that sits between an underscore and the extension.</summary>
        /// <param name="fileName">File name possibly carrying an appended hash.</param>
        /// <returns>The file name without the appended hash, or unchanged when it carries none.</returns>
        private static string StripAppendedHash(string fileName)
        {
            const int appendedLength = 33; // the underscore and 32 hexadecimal digits
            var leafIndex = fileName.LastIndexOf('/') + 1;
            var leaf = fileName.Substring(leafIndex);
            var dotIndex = leaf.LastIndexOf('.');
            var stemEnd = dotIndex > 0 ? dotIndex : leaf.Length;
            if (stemEnd < appendedLength || leaf[stemEnd - appendedLength] != '_') {
                return fileName;
            }

            for (var i = stemEnd - appendedLength + 1; i < stemEnd; i++) {
                if (!Uri.IsHexDigit(leaf[i])) {
                    return fileName;
                }
            }

            return fileName.Substring(0, leafIndex) + leaf.Substring(0, stemEnd - appendedLength) + leaf.Substring(stemEnd);
        }

        /// <summary>
        /// Returns the MD5 hash of <paramref name="path"/> as a lowercase hex string when path hashing
        /// is enabled in build settings; otherwise returns the path unchanged.
        /// </summary>
        /// <param name="context">Build context providing the hashing switch.</param>
        /// <param name="path">Bundle path to hash.</param>
        /// <returns>The hashed or original path, depending on build settings.</returns>
        private static string HashBundlePathIfNeed(BuildContext context, string path)
        {
            if (!context.BuildSettings.HashAssetBundlePath) {
                return path;
            }
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(path))) {
                using (var md5 = MD5.Create()) {
                    var hash = md5.ComputeHash(stream);
                    return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
                }
            }
        }
    }
}