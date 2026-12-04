// ------------------------------------------------------------
//         File: AddFileNameAddressesTask.cs
//        Brief: SBP task restoring the Builtin file-name lookups that SBP leaves out of bundle containers.
//       Author: VyronLee, lwz_jz@hotmail.com
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Content;
using UnityEditor.Build.Pipeline;
using UnityEditor.Build.Pipeline.Injector;
using UnityEditor.Build.Pipeline.Interfaces;
using UnityEditor.Build.Pipeline.WriteTypes;

namespace vFrame.Bundler.SBP.Editor
{
    /// <summary>
    ///     SBP stores a single address per asset, its full path. The Builtin pipeline additionally allows loading
    ///     by file name and by file name with extension unless the matching DisableLoadAssetByFileName switch is
    ///     set. This task adds container entries for the enabled addresses so both backends accept the same names.
    /// </summary>
    internal sealed class AddFileNameAddressesTask : IBuildTask
    {
        private readonly bool _byFileName;
        private readonly bool _byFileNameWithExtension;

        [InjectContext(ContextUsage.In)]
        private IBundleWriteData m_WriteData;

        /// <summary>
        ///     Creates the task for the two file-name switches.
        /// </summary>
        /// <param name="byFileName">Whether loading by file name without extension stays available.</param>
        /// <param name="byFileNameWithExtension">Whether loading by file name with extension stays available.</param>
        public AddFileNameAddressesTask(bool byFileName, bool byFileNameWithExtension)
        {
            _byFileName = byFileName;
            _byFileNameWithExtension = byFileNameWithExtension;
        }

        /// <inheritdoc />
        public int Version => 1;

        /// <inheritdoc />
        public ReturnCode Run()
        {
            if (!_byFileName && !_byFileNameWithExtension) {
                return ReturnCode.SuccessNotRun;
            }

            foreach (var operation in m_WriteData.WriteOperations.OfType<AssetBundleWriteOperation>()) {
                AddAddresses(operation.Info.bundleAssets);
            }

            return ReturnCode.Success;
        }

        /// <summary>
        ///     Appends file-name entries after the existing full-path entries, using the layout SBP itself applies
        ///     to sub-asset representations: an entry resolves to the first object of its list, and every entry
        ///     sharing an address must list the same objects. Each contributor therefore gets one entry built from
        ///     the shared object set with its own main object moved to the front. Loading by file name then returns
        ///     the first contributor of the requested type, and loading with sub-assets returns every contributor.
        ///     Contributors keep the order of their full asset paths, which is the order the Builtin pipeline
        ///     resolves them in.
        /// </summary>
        /// <remarks>
        ///     File names are grouped without regard to letter case, as the Builtin pipeline does, but an
        ///     AssetBundle keeps one entry per name and matches it case-sensitively. The address written is
        ///     therefore the spelling of the first contributor.
        /// </remarks>
        /// <param name="bundleAssets">Asset entries of one asset bundle write operation.</param>
        private void AddAddresses(List<AssetLoadInfo> bundleAssets)
        {
            var groups = new Dictionary<string, List<(string Path, int Order, AssetLoadInfo Info)>>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < bundleAssets.Count; i++) {
                var source = bundleAssets[i];
                if (source.includedObjects == null || source.includedObjects.Count == 0) {
                    continue;
                }

                var path = AssetDatabase.GUIDToAssetPath(source.asset.ToString());
                if (_byFileName) {
                    AddToGroup(groups, source, path, Path.GetFileNameWithoutExtension(path), i);
                }

                if (_byFileNameWithExtension) {
                    AddToGroup(groups, source, path, Path.GetFileName(path), i);
                }
            }

            foreach (var group in groups) {
                var contributors = group.Value;
                contributors.Sort((left, right) => {
                    var byPath = string.Compare(left.Path, right.Path, StringComparison.OrdinalIgnoreCase);
                    return byPath != 0 ? byPath : left.Order.CompareTo(right.Order);
                });

                var included = contributors.SelectMany(contributor => contributor.Info.includedObjects).Distinct().ToList();
                var referenced = contributors
                    .SelectMany(contributor => contributor.Info.referencedObjects ?? Enumerable.Empty<ObjectIdentifier>())
                    .Distinct().ToList();
                AddEntries(bundleAssets, contributors, CanonicalAddress(group.Key, contributors[0].Path), included, referenced);
            }
        }

        /// <summary>Returns the file-name spelling of the asset that ranks first for this address.</summary>
        /// <param name="groupKey">First spelling seen for the address; only its letter case may differ.</param>
        /// <param name="firstPath">Full path of the first contributor.</param>
        /// <returns>The contributor's file name, with or without extension as grouped.</returns>
        private static string CanonicalAddress(string groupKey, string firstPath)
        {
            var withExtension = Path.GetFileName(firstPath);
            return string.Equals(withExtension, groupKey, StringComparison.OrdinalIgnoreCase)
                ? withExtension
                : Path.GetFileNameWithoutExtension(firstPath);
        }

        /// <summary>Adds one entry per contributor for a file-name address.</summary>
        /// <param name="bundleAssets">Asset entries of the write operation; entries are appended.</param>
        /// <param name="contributors">Contributors ordered by their full asset paths.</param>
        /// <param name="address">Exact spelling of the address.</param>
        /// <param name="included">Object set shared by every contributor.</param>
        /// <param name="referenced">Referenced-object set shared by every contributor.</param>
        private static void AddEntries(List<AssetLoadInfo> bundleAssets,
            List<(string Path, int Order, AssetLoadInfo Info)> contributors, string address,
            List<ObjectIdentifier> included, List<ObjectIdentifier> referenced)
        {
            foreach (var contributor in contributors) {
                var entry = new AssetLoadInfo {
                    asset = contributor.Info.asset,
                    address = address,
                    includedObjects = new List<ObjectIdentifier>(included),
                    referencedObjects = new List<ObjectIdentifier>(referenced)
                };
                var mainIndex = entry.includedObjects.IndexOf(contributor.Info.includedObjects[0]);
                if (mainIndex > 0) {
                    entry.includedObjects[mainIndex] = entry.includedObjects[0];
                    entry.includedObjects[0] = contributor.Info.includedObjects[0];
                }

                bundleAssets.Add(entry);
            }
        }

        /// <summary>
        ///     Registers an existing entry under a file-name address unless the address equals its full path or
        ///     the entry already contributes to that address.
        /// </summary>
        /// <param name="groups">Address to the entries that contribute to it.</param>
        /// <param name="source">Existing asset entry to mirror.</param>
        /// <param name="path">Full asset path of <paramref name="source" />.</param>
        /// <param name="address">File-name address.</param>
        /// <param name="order">Position of <paramref name="source" />, used as a stable tie-breaker.</param>
        private static void AddToGroup(Dictionary<string, List<(string, int, AssetLoadInfo)>> groups, AssetLoadInfo source,
            string path, string address, int order)
        {
            if (string.IsNullOrEmpty(address) || address == source.address) {
                return;
            }

            if (!groups.TryGetValue(address, out var contributors)) {
                groups[address] = contributors = new List<(string, int, AssetLoadInfo)>();
            }

            if (contributors.Any(contributor => contributor.Item2 == order)) {
                return;
            }

            contributors.Add((path, order, source));
        }
    }
}
