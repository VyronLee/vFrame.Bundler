// ------------------------------------------------------------
//         File: AppendBundleHashTask.cs
//        Brief: SBP task appending content hashes to built bundle file names using the Builtin naming.
//       Author: VyronLee, lwz_jz@hotmail.com
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using System;
using System.IO;
using System.Linq;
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
            foreach (var name in m_Results.BundleInfos.Keys.ToArray()) {
                var details = m_Results.BundleInfos[name];
                var oldPath = details.FileName;
                var leafIndex = oldPath.LastIndexOfAny(new[] { '/', '\\' }) + 1;
                var newPath = oldPath.Substring(0, leafIndex) + SbpBundleName.AppendHash(oldPath.Substring(leafIndex), details.Hash);
                try {
                    if (File.Exists(newPath)) {
                        File.Delete(newPath);
                    }

                    File.Move(oldPath, newPath);
                }
                catch (IOException exception) {
                    throw new IOException(
                        $"Cannot rename bundle '{name}' from '{oldPath}' to '{newPath}': {exception.Message}", exception);
                }

                details.FileName = newPath;
                m_Results.BundleInfos[name] = details;
            }

            return ReturnCode.Success;
        }
    }
}
