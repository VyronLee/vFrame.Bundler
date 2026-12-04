// ------------------------------------------------------------
//         File: ScriptableFileNameTests.cs
//        Brief: Verifies the file-name loading switches and compound sub-asset loading under SBP.
//       Author: VyronLee, lwz_jz@hotmail.com
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using vFrame.Bundler.Editor;
using vFrame.Bundler.Tests.Fixtures;
using Object = UnityEngine.Object;

namespace vFrame.Bundler.Tests.EditMode
{
    /// <summary>
    ///     Validates #114: filename-switch parity with the Builtin pipeline and compound sub-asset loading.
    /// </summary>
    [TestFixture]
    public class ScriptableFileNameTests : BundleBuildTestBase
    {
        /// <inheritdoc />
        protected override string AssetContents => "sbp-filename-contract";

        private const string LowGuid = "00000000000000000000000000000001";
        private const string LowerGuid = "00000000000000000000000000000002";
        private const string UpperGuid = "fffffffffffffffffffffffffffffffe";
        private const string HighGuid = "ffffffffffffffffffffffffffffffff";

        /// <summary>
        ///     All four switch combinations against the Builtin pipeline. Names written exactly as stored, be
        ///     they full paths, file names or file names with extensions, must resolve identically in both
        ///     backends, including colliding and mixed-type names.
        /// </summary>
        /// <param name="disableByFileName">Whether loading by file name is disabled.</param>
        /// <param name="disableByFileNameWithExtension">Whether loading by file name with extension is disabled.</param>
        [TestCase(true, true)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(false, false)]
        public void Build_FileNameSwitchCombinations_ResolveLikeBuiltin(
            bool disableByFileName, bool disableByFileNameWithExtension)
        {
            RequireSbp();
            var assets = CreateNameCollisionAssets();
            _rules = SingleBundleRules(_assetPath);
            _settings.AssetBundleBuildOptions = FileNameOptions(disableByFileName, disableByFileNameWithExtension);

            var builtinOutput = AllocateOutputPath("builtin");
            var builtinSettings = CloneSettings(builtinOutput);
            BundleGenerator.BuiltinPipeline.Build(_rules, builtinSettings);
            BundleGenerator.ScriptablePipeline.Build(_rules, _settings);

            var expected = ProbeLookups(builtinOutput, builtinSettings, assets);
            var actual = ProbeLookups(_outputPath, _settings, assets);
            AssertDifferences(expected.Exact, actual.Exact, "SBP must resolve the same names as Builtin.");

            // Independent expectations, not only parity: full paths always load, aliases follow their switch.
            Assert.That(actual.Exact[assets.FromA], Is.EqualTo("from-a"));
            Assert.That(actual.Exact[assets.MaterialPath], Is.EqualTo("same"));
            Assert.That(actual.Exact["same:TextAsset"], Is.EqualTo(disableByFileName ? null : "same-text"));
            Assert.That(actual.Exact["same:Material"], Is.EqualTo(disableByFileName ? null : "same"));
            Assert.That(actual.Exact["dup:TextAsset"], Is.EqualTo(disableByFileName ? null : "from-a"));
            Assert.That(actual.Exact["dup.txt:TextAsset"], Is.EqualTo(disableByFileNameWithExtension ? null : "from-a"));
            Assert.That(actual.Exact["dup:sub-assets"], disableByFileName
                ? Is.Null
                : Is.EqualTo("from-DirM,from-a,from-z"));
        }

        /// <summary>
        ///     Builtin matches addresses case-insensitively; SBP keeps the exact case of every address. Bundler
        ///     always loads the path stored in the manifest, so both work, but upper-case lookups only resolve
        ///     in Builtin. This difference is documented, not hidden.
        /// </summary>
        /// <param name="disableByFileName">Whether loading by file name is disabled.</param>
        /// <param name="disableByFileNameWithExtension">Whether loading by file name with extension is disabled.</param>
        [TestCase(true, true)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(false, false)]
        public void Build_UpperCaseLookups_ResolveInBuiltinOnly(
            bool disableByFileName, bool disableByFileNameWithExtension)
        {
            RequireSbp();
            var assets = CreateNameCollisionAssets();
            _rules = SingleBundleRules(_assetPath);
            _settings.AssetBundleBuildOptions = FileNameOptions(disableByFileName, disableByFileNameWithExtension);

            var builtinOutput = AllocateOutputPath("builtin");
            var builtinSettings = CloneSettings(builtinOutput);
            BundleGenerator.BuiltinPipeline.Build(_rules, builtinSettings);
            BundleGenerator.ScriptablePipeline.Build(_rules, _settings);

            var builtin = ProbeLookups(builtinOutput, builtinSettings, assets).Upper;
            var sbp = ProbeLookups(_outputPath, _settings, assets).Upper;
            Assert.That(builtin[nameof(assets.FromZ)], Is.EqualTo("from-z"), "Builtin full paths are case-insensitive.");
            Assert.That(builtin[assets.MaterialPath], Is.EqualTo("same"), "Builtin full paths are case-insensitive.");
            Assert.That(builtin["Dup"], Is.EqualTo(disableByFileName ? null : "from-a"));
            Assert.That(builtin["Dup.txt"], Is.EqualTo(disableByFileNameWithExtension ? null : "from-a"));
            Assert.That(sbp.Values, Is.All.Null, "SBP addresses are matched case-sensitively.");
        }

        /// <summary>
        ///     A colliding file name resolves to the same asset regardless of the GUID order SBP receives the
        ///     assets in, and to the same asset as the Builtin pipeline. Which asset wins is an observation of
        ///     this Unity version, not a promised rule.
        /// </summary>
        [Test]
        public void Build_CollidingFileNames_ResolveIndependentlyOfAssetOrder()
        {
            RequireSbp();
            var along = CreateCollidingPair("along", "along", LowGuid, HighGuid);
            var against = CreateCollidingPair("against", "against", UpperGuid, LowerGuid);
            Assert.That(AssetDatabase.AssetPathToGUID(along.Early), Is.EqualTo(LowGuid), "Fixture GUIDs must be kept.");
            Assert.That(AssetDatabase.AssetPathToGUID(against.Late), Is.EqualTo(LowerGuid), "Fixture GUIDs must be kept.");

            _rules = new BundleBuildRules();
            _rules.MainRules.Add(SingleBundleRules(along.Folder).MainRules[0]);
            _rules.MainRules.Add(SingleBundleRules(against.Folder).MainRules[0]);
            _settings.AssetBundleBuildOptions = FileNameOptions(false, false);

            var builtinOutput = AllocateOutputPath("builtin");
            var builtinSettings = CloneSettings(builtinOutput);
            BundleGenerator.BuiltinPipeline.Build(_rules, builtinSettings);
            BundleGenerator.ScriptablePipeline.Build(_rules, _settings);

            var builtinManifest = ReadManifest(builtinOutput, builtinSettings.ManifestFileName);
            var manifest = ReadManifest(_outputPath, _settings.ManifestFileName);
            foreach (var pair in new[] { along, against }) {
                var expected = ProbeCollision(builtinOutput, builtinManifest.Assets[pair.Late]);
                var actual = ProbeCollision(_outputPath, manifest.Assets[pair.Late]);
                Assert.That(actual.Winner, Is.EqualTo(pair.Prefix + "-a"),
                    "The path-sorted asset must win whatever order the backend receives the assets in.");
                Assert.That(actual.Siblings, Is.EqualTo(new[] { pair.Prefix + "-a", pair.Prefix + "-z" }));
                Assert.That(actual.Winner, Is.EqualTo(expected.Winner), "SBP must match Builtin.");
                Assert.That(actual.Siblings, Is.EqualTo(expected.Siblings), "SBP must match Builtin.");
            }
        }

        /// <summary>
        ///     File-name addresses are additional: every full path still loads the exact asset through the real
        ///     Bundler API, synchronously and asynchronously, including sub-assets.
        /// </summary>
        [Test]
        public void Build_WithFileNameAddresses_LoadsExactAssetsByFullPathThroughBundler()
        {
            RequireSbp();
            var assets = CreateNameCollisionAssets();
            var sheetPath = CreateSpriteSheetAsset("sheet/sheet.png", "left", "right");
            _rules = SingleBundleRules(_assetPath);
            _settings.AssetBundleBuildOptions = FileNameOptions(false, false);

            BundleGenerator.ScriptablePipeline.Build(_rules, _settings);
            var manifest = ReadManifest(_outputPath, _settings.ManifestFileName);

            IBundler bundler = CreateAssetBundleBundler(manifest, _outputPath);
            try {
                foreach (var asset in assets.Texts) {
                    AssertLoaded(bundler, asset.Path, typeof(TextAsset),
                        raw => Assert.That(((TextAsset)raw).text, Is.EqualTo(asset.Text)));
                }

                AssertLoadedWithSubAssets(bundler, sheetPath, typeof(Sprite), raw => Assert.That(SpriteNames(raw),
                    Is.EqualTo(new[] { "left", "right" })));
                AssertLoaded(bundler, sheetPath, typeof(Texture2D),
                    raw => Assert.That(raw.name, Is.EqualTo("sheet")));
            }
            finally {
                bundler.Destroy();
            }
        }

        /// <summary>
        ///     Main assets, embedded references and multiple sub-assets load through the Bundler sync and async
        ///     APIs from SBP bundles exactly as from Builtin bundles.
        /// </summary>
        /// <param name="scriptable">Whether to build with SBP; false validates the Builtin reference.</param>
        [TestCase(false)]
        [TestCase(true)]
        public void Build_CompoundAssets_LoadMainEmbeddedAndSubAssetsThroughBundler(bool scriptable)
        {
            if (scriptable) {
                RequireSbp();
            }

            var compoundPath = CreateCompoundAsset("compound/main.asset", 7, "root", (1, "first"), (2, "second"));
            var otherPath = CreateCompoundAsset("compound/other.asset", 9, "other", (5, "five"));
            var compound = AssetDatabase.LoadAssetAtPath<CompoundAsset>(compoundPath);
            compound.externalReference = LoadSubAsset(otherPath, 5);
            EditorUtility.SetDirty(compound);
            AssetDatabase.SaveAssets();
            var prefabPath = CreatePrefabHierarchy("compound/tree.prefab", "leaf");

            _rules = PerFileRules(_assetPath + "/compound");
            if (scriptable) {
                BundleGenerator.ScriptablePipeline.Build(_rules, _settings);
            }
            else {
                BundleGenerator.BuiltinPipeline.Build(_rules, _settings);
            }

            var manifest = ReadManifest(_outputPath, _settings.ManifestFileName);
            Assert.That(manifest.Assets[compoundPath], Is.Not.EqualTo(manifest.Assets[otherPath]));
            IBundler bundler = CreateAssetBundleBundler(manifest, _outputPath);
            try {
                AssertLoaded(bundler, compoundPath, typeof(CompoundAsset), raw => AssertCompound((CompoundAsset)raw));
                AssertLoadedWithSubAssets(bundler, compoundPath, typeof(SubAsset), AssertSubAssets);
                AssertLoaded(bundler, prefabPath, typeof(GameObject), raw => AssertLeaf((GameObject)raw));
            }
            finally {
                bundler.Destroy();
            }
        }

        /// <summary>
        ///     Loads one asset synchronously and asynchronously through the real Bundler API and checks both
        ///     results. The two loads are issued one after another because the runtime keeps a single loader
        ///     group per asset path.
        /// </summary>
        private void AssertLoaded(IBundler bundler, string path, Type type, Action<Object> assertion)
        {
            var sync = bundler.LoadAsset(path, type);
            try {
                PumpCollectCycles(bundler);
                assertion(sync.GetRawAsset());
            }
            finally {
                sync.Unload();
            }

            PumpCollectCycles(bundler);
            var asyncHandle = bundler.LoadAssetAsync(path, type);
            try {
                var raw = ResolveAsyncAll(bundler, asyncHandle);
                Assert.That(raw, Has.Length.EqualTo(1));
                assertion(raw[0]);
            }
            finally {
                asyncHandle.Unload();
            }

            PumpCollectCycles(bundler);
        }

        private void AssertLoadedWithSubAssets(IBundler bundler, string path, Type type, Action<Object[]> assertion)
        {
            var sync = bundler.LoadAssetWithSubAssets(path, type);
            try {
                PumpCollectCycles(bundler);
                assertion(sync.GetAllRawAssets());
            }
            finally {
                sync.Unload();
            }

            PumpCollectCycles(bundler);
            var asyncHandle = bundler.LoadAssetWithSubAssetsAsync(path, type);
            try {
                assertion(ResolveAsyncAll(bundler, asyncHandle));
            }
            finally {
                asyncHandle.Unload();
            }

            PumpCollectCycles(bundler);
        }

        private CollidingPair CreateCollidingPair(string folder, string prefix, string earlyGuid, string lateGuid)
        {
            var root = EnsureFolder(folder);
            var early = CreateTextAssetWithGuid(folder + "/a_dir/dup.txt", prefix + "-a", earlyGuid);
            var late = CreateTextAssetWithGuid(folder + "/z_dir/dup.txt", prefix + "-z", lateGuid);
            return new CollidingPair { Folder = root, Prefix = prefix, Early = early, Late = late };
        }

        private string CreateTextAssetWithGuid(string relativePath, string contents, string guid)
        {
            var fullRelative = _assetPath + "/" + relativePath;
            var folder = fullRelative.Substring(0, fullRelative.LastIndexOf('/'));
            EnsureFolder(folder.Substring(_assetPath.Length + 1));
            File.WriteAllText(fullRelative, contents);
            File.WriteAllText(fullRelative + ".meta",
                "fileFormatVersion: 2\nguid: " + guid + "\nTextScriptImporter:\n  externalObjects: {}\n" +
                "  userData: \n  assetBundleName: \n  assetBundleVariant: \n");
            AssetDatabase.ImportAsset(fullRelative, ImportAssetOptions.ForceSynchronousImport);
            return fullRelative;
        }

        private NameCollisionAssets CreateNameCollisionAssets()
        {
            var fromZ = CreateTextAsset("z_dir/dup.txt", "from-z");
            var fromA = CreateTextAsset("a_dir/dup.txt", "from-a");
            var fromDirM = CreateTextAsset("DirM/Dup.txt", "from-DirM");
            var same = CreateTextAsset("same.txt", "same-text");
            var material = new Material(Shader.Find("Sprites/Default")) { name = "same" };
            var materialPath = _assetPath + "/same.mat";
            AssetDatabase.CreateAsset(material, materialPath);
            AssetDatabase.SaveAssets();
            return new NameCollisionAssets {
                FromA = fromA,
                FromZ = fromZ,
                MaterialPath = materialPath,
                Texts = new[] {
                    (fromZ, "from-z"),
                    (fromA, "from-a"),
                    (fromDirM, "from-DirM"),
                    (same, "same-text")
                }
            };
        }

        private static BundleBuildRules PerFileRules(string folder)
        {
            var rules = new BundleBuildRules();
            rules.MainRules.Add(new MainBundleRule {
                PackType = nameof(PackType.PackBySingleFile),
                SearchPath = folder
            });
            return rules;
        }

        private static BundleBuildRules SingleBundleRules(string folder)
        {
            var rules = new BundleBuildRules();
            rules.MainRules.Add(new MainBundleRule {
                PackType = nameof(PackType.PackByAllFiles),
                SearchPath = folder
            });
            return rules;
        }

        /// <summary>Loads one bundle and records what every probe name resolves to, split by letter case.</summary>
        private LookupProbe ProbeLookups(string outputPath, BundleBuildSettings settings, NameCollisionAssets assets)
        {
            var manifest = ReadManifest(outputPath, settings.ManifestFileName);
            var exact = new Dictionary<string, string>();
            var upper = new Dictionary<string, string>();
            WithRawBundle(outputPath, manifest.Assets[assets.FromA], bundle => {
                foreach (var probe in new[] { "dup", "dup.txt", "same", "same.txt", "same.mat" }) {
                    exact[probe + ":TextAsset"] = bundle.LoadAsset<TextAsset>(probe)?.text;
                    exact[probe + ":Material"] = bundle.LoadAsset<Material>(probe)?.name;
                }

                foreach (var asset in assets.Texts) {
                    exact[asset.Path] = bundle.LoadAsset<TextAsset>(asset.Path)?.text;
                }

                exact[assets.MaterialPath] = bundle.LoadAsset<Material>(assets.MaterialPath)?.name;
                var siblings = bundle.LoadAssetWithSubAssets<TextAsset>("dup");
                exact["dup:sub-assets"] = siblings.Length > 0
                    ? string.Join(",", siblings.Select(asset => asset.text).OrderBy(text => text, StringComparer.Ordinal))
                    : null;

                upper["Dup"] = bundle.LoadAsset<TextAsset>("Dup")?.text;
                upper["Dup.txt"] = bundle.LoadAsset<TextAsset>("Dup.txt")?.text;
                upper[nameof(assets.FromZ)] = bundle.LoadAsset<TextAsset>(assets.FromZ.ToUpperInvariant())?.text;
                upper[assets.MaterialPath] = bundle.LoadAsset<Material>(assets.MaterialPath.ToUpperInvariant())?.name;
            });
            return new LookupProbe { Exact = exact, Upper = upper };
        }

        private static (string Winner, string[] Siblings) ProbeCollision(string outputPath, string bundlePath)
        {
            string winner = null;
            var siblings = Array.Empty<string>();
            WithRawBundle(outputPath, bundlePath, bundle => {
                winner = bundle.LoadAsset<TextAsset>("dup")?.text;
                siblings = bundle.LoadAssetWithSubAssets<TextAsset>("dup")
                    .Select(asset => asset.text).OrderBy(text => text, StringComparer.Ordinal).ToArray();
            });
            return (winner, siblings);
        }

        private static string[] SpriteNames(Object[] rawAssets)
        {
            return rawAssets.Select(sprite => sprite.name).OrderBy(name => name, StringComparer.Ordinal).ToArray();
        }

        private static void AssertDifferences(Dictionary<string, string> expected, Dictionary<string, string> actual,
            string message)
        {
            var differences = expected.Keys.Union(actual.Keys)
                .Where(key => !expected.TryGetValue(key, out var left) || !actual.TryGetValue(key, out var right) ||
                              left != right)
                .Select(key =>
                {
                    expected.TryGetValue(key, out var first);
                    actual.TryGetValue(key, out var second);
                    return key + ": builtin=" + (first ?? "<unresolved>") + " sbp=" + (second ?? "<unresolved>");
                })
                .ToArray();
            Assert.That(differences, Is.Empty, message + " Differences: " + string.Join("; ", differences));
        }

        private static void AssertCompound(CompoundAsset asset)
        {
            Assert.That(asset, Is.Not.Null);
            Assert.That(asset.number, Is.EqualTo(7));
            Assert.That(asset.label, Is.EqualTo("root"));
            Assert.That(asset.embedded, Is.Not.Null, "The embedded sub-asset reference must survive the build.");
            Assert.That(asset.embedded.id, Is.EqualTo(1));
            Assert.That(asset.externalReference, Is.Not.Null, "The cross-bundle sub-asset reference must resolve.");
            Assert.That(asset.externalReference.id, Is.EqualTo(5));
        }

        private static void AssertSubAssets(Object[] rawAssets)
        {
            Assert.That(rawAssets.OfType<SubAsset>().Select(sub => sub.id).OrderBy(id => id), Is.EqualTo(new[] { 1, 2 }));
        }

        private static void AssertLeaf(GameObject prefab)
        {
            Assert.That(prefab, Is.Not.Null);
            Assert.That(prefab.transform.Find("leaf"), Is.Not.Null, "The child GameObject must load with the prefab.");
        }

        private sealed class NameCollisionAssets
        {
            public string FromA;
            public string FromZ;
            public string MaterialPath;
            public (string Path, string Text)[] Texts;
        }

        private sealed class CollidingPair
        {
            public string Folder;
            public string Prefix;
            public string Early;
            public string Late;
        }

        private sealed class LookupProbe
        {
            public Dictionary<string, string> Exact;
            public Dictionary<string, string> Upper;
        }
    }
}
