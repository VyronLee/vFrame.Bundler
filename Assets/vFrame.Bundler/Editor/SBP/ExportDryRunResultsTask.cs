// ------------------------------------------------------------
//         File: ExportDryRunResultsTask.cs
//        Brief: SBP task computing bundle names, dependency closures and content hashes without archiving.
//       Author: VyronLee, lwz_jz@hotmail.com
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using System.Collections.Generic;
using System.Linq;
using UnityEditor.Build.Content;
using UnityEditor.Build.Pipeline;
using UnityEditor.Build.Pipeline.Injector;
using UnityEditor.Build.Pipeline.Interfaces;
using UnityEditor.Build.Pipeline.Utilities;
using UnityEngine;

namespace vFrame.Bundler.SBP.Editor
{
    /// <summary>
    ///     Terminal task of a dry run. SBP normally derives bundle dependencies and content hashes while
    ///     archiving; a dry run stops before that step, so this task recomputes both from the serialized results
    ///     with the same rules ArchiveAndCompressBundles applies.
    /// </summary>
    internal sealed class ExportDryRunResultsTask : IBuildTask
    {
        [InjectContext(ContextUsage.In)]
        private IBundleWriteData m_WriteData;

        [InjectContext(ContextUsage.In)]
        private IBundleBuildContent m_Content;

        [InjectContext(ContextUsage.In)]
        private IBuildResults m_Results;

        /// <summary>Bundle name to its full transitive dependency set.</summary>
        public Dictionary<string, string[]> Dependencies { get; private set; }

        /// <summary>Bundle name to the content hash a full build would append.</summary>
        public Dictionary<string, Hash128> Hashes { get; private set; }

        /// <inheritdoc />
        public int Version => 1;

        /// <inheritdoc />
        public ReturnCode Run()
        {
            var fileToBundle = m_WriteData.FileToBundle;
            var contentHashes = new Dictionary<string, List<Hash128>>();
            foreach (var pair in m_Results.WriteResults) {
                var bundle = fileToBundle[pair.Key];
                if (!contentHashes.TryGetValue(bundle, out var hashes)) {
                    contentHashes[bundle] = hashes = new List<Hash128>();
                }
                if (m_Results.WriteResultsMetaData.TryGetValue(pair.Key, out var metaData)) {
                    hashes.Add(metaData.ContentHash);
                }
                if (m_Content.AdditionalFiles.TryGetValue(bundle, out var additionalFiles)) {
                    var fileHash = HashingMethods.Calculate(additionalFiles.Select(file => HashingMethods.CalculateFile(file.fileName)));
                    hashes.Add(fileHash.ToHash128());
                }
            }

            Dependencies = CalculateDependencies(m_WriteData.AssetToFiles.Values.ToList(), fileToBundle);
            Hashes = new Dictionary<string, Hash128>();
            foreach (var pair in contentHashes) {
                Hashes[pair.Key] = HashingMethods.Calculate(pair.Value, Dependencies[pair.Key]).ToHash128();
            }

            return ReturnCode.Success;
        }

        /// <summary>
        ///     Mirrors ArchiveAndCompressBundles.CalculateBundleDependencies: every asset depends on the bundles
        ///     holding the files it references, and the relation is closed transitively.
        /// </summary>
        /// <param name="assetFileList">For each asset, the files it lives in and references; the first holds the asset.</param>
        /// <param name="fileToBundle">Internal file name to its bundle name.</param>
        /// <returns>Bundle name to its sorted, deduplicated transitive dependencies.</returns>
        private static Dictionary<string, string[]> CalculateDependencies(List<List<string>> assetFileList,
            Dictionary<string, string> fileToBundle)
        {
            var direct = new Dictionary<string, HashSet<string>>();
            foreach (var files in assetFileList) {
                if (files == null || files.Count == 0) {
                    continue;
                }

                var bundle = fileToBundle[files[0]];
                if (!direct.TryGetValue(bundle, out var dependencies)) {
                    direct[bundle] = dependencies = new HashSet<string>();
                }
                dependencies.UnionWith(files.Select(file => fileToBundle[file]));
                dependencies.Remove(bundle);

                foreach (var file in files) {
                    if (!direct.ContainsKey(fileToBundle[file])) {
                        direct[fileToBundle[file]] = new HashSet<string>();
                    }
                }
            }

            foreach (var pair in direct.ToList()) {
                var dependencies = pair.Value.ToList();
                for (var i = 0; i < dependencies.Count; i++) {
                    if (!direct.TryGetValue(dependencies[i], out var transitive)) {
                        continue;
                    }
                    foreach (var dependency in transitive) {
                        if (pair.Value.Add(dependency)) {
                            dependencies.Add(dependency);
                        }
                    }
                }
            }

            return direct.ToDictionary(pair => pair.Key, pair => Sorted(pair.Value));
        }

        private static string[] Sorted(HashSet<string> dependencies)
        {
            var array = dependencies.ToArray();
            // ArchiveAndCompressBundles hashes this very ordering, so Array.Sort must be used here too.
            System.Array.Sort(array);
            return array;
        }
    }
}
