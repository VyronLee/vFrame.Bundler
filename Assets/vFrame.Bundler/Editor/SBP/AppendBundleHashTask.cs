// ------------------------------------------------------------
//         File: AppendBundleHashTask.cs
//        Brief: SBP task appending content hashes to built bundle file names using the Builtin naming.
//       Author: VyronLee, lwz_jz@hotmail.com
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using System.IO;
using UnityEditor.Build.Pipeline;
using UnityEditor.Build.Pipeline.Injector;
using UnityEditor.Build.Pipeline.Interfaces;

namespace vFrame.Bundler.SBP.Editor
{
    /// <summary>
    ///     Replaces SBP's AppendBundleHash whenever AppendHashToAssetBundleName is selected. The hash is the
    ///     content hash SBP computed, and the file is renamed with the Builtin shape
    ///     (<c>name_&lt;hash&gt;.ext</c>) instead of SBP's <c>name.ext_&lt;hash&gt;</c>.
    /// </summary>
    internal sealed class AppendBundleHashTask : IBuildTask
    {
        [InjectContext(ContextUsage.In)]
        private IBundleBuildResults m_Results;

        /// <inheritdoc />
        public int Version => 1;

        /// <inheritdoc />
        public ReturnCode Run()
        {
            foreach (var pair in m_Results.BundleInfos) {
                var details = pair.Value;
                var oldPath = details.FileName;
                var leafIndex = oldPath.LastIndexOfAny(new[] { '/', '\\' }) + 1;
                var hashedLeaf = SbpBundleName.AppendHash(oldPath.Substring(leafIndex), details.Hash);
                var newPath = oldPath.Substring(0, leafIndex) + hashedLeaf;
                File.Move(oldPath, newPath);
                details.FileName = newPath;
                m_Results.BundleInfos[pair.Key] = details;
            }

            return ReturnCode.Success;
        }
    }
}
