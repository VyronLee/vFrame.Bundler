// ------------------------------------------------------------
//         File: SbpBundleName.cs
//        Brief: Bundle file-name helper reproducing the Builtin hash-appended naming.
//       Author: VyronLee, lwz_jz@hotmail.com
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using UnityEngine;

namespace vFrame.Bundler.SBP.Editor
{
    /// <summary>
    ///     Bundle naming shared by the SBP build step, its hash-append task and the dry-run export.
    /// </summary>
    internal static class SbpBundleName
    {
        /// <summary>
        ///     Inserts the content hash before the extension exactly like the Builtin pipeline
        ///     (<c>shared/shared_1.ab</c> becomes <c>shared/shared_1_&lt;hash&gt;.ab</c>), so downstream
        ///     <c>*.ab</c> lookups keep working. SBP's own AppendBundleHash would append after the extension.
        /// </summary>
        /// <param name="bundleName">Bundle name or file path; only its last segment is changed.</param>
        /// <param name="hash">Content hash of the bundle.</param>
        /// <returns>The name with the hash inserted before the extension.</returns>
        public static string AppendHash(string bundleName, Hash128 hash)
        {
            var leafIndex = bundleName.LastIndexOf('/') + 1;
            var leaf = bundleName.Substring(leafIndex);
            var dotIndex = leaf.LastIndexOf('.');
            var hasExtension = dotIndex > 0;
            var stem = hasExtension ? leaf.Substring(0, dotIndex) : leaf;
            var extension = hasExtension ? leaf.Substring(dotIndex) : string.Empty;
            return bundleName.Substring(0, leafIndex) + stem + "_" + hash + extension;
        }
    }
}
