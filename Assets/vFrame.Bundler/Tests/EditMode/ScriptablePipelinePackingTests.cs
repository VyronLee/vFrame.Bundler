// ------------------------------------------------------------
//         File: ScriptablePipelinePackingTests.cs
//        Brief: Verifies packing rules, naming, hashing, transitive dependencies and IBundler lifecycle under SBP.
//       Author: VyronLee, lwz_jz@hotmail.com
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using vFrame.Bundler.Editor;

namespace vFrame.Bundler.Tests.EditMode
{
    /// <summary>Validates #112 packing rules, naming, transitive closures and wrapper lifetimes under SBP.</summary>
    [TestFixture]
    public class ScriptablePipelinePackingTests : BundleBuildTestBase
    {
        /// <inheritdoc />
        protected override string AssetContents => "sbp-packing-contract";

        /// <summary>Covers all four PackType values and Include/Exclude filters against Builtin as oracle.</summary>
        [Test]
        public void Build_AllPackTypesAndFilters_MatchesBuiltinManifestAndLoadsAssets()
        {
            RequireSbp();
            var singleA = CreateTextAsset("single/a.txt", "single-a");
            var singleB = CreateTextAsset("single/b.txt", "single-b");
            var singleExcluded = CreateTextAsset("single/skip_me.txt", "excluded");
            var allRoot = CreateTextAsset("all/root.txt", "all-root");
            var allSub = CreateTextAsset("all/sub/nested.txt", "all-sub");
            var topRoot = CreateTextAsset("top/direct.txt", "top-direct");
            var topSub = CreateTextAsset("top/sub/ignored.txt", "top-sub-ignored");
            var dirRoot = CreateTextAsset("dirs/root.txt", "dirs-root");
            var dirSubA = CreateTextAsset("dirs/subA/item.txt", "dirs-sub-a");
            var dirSubB = CreateTextAsset("dirs/subB/item.txt", "dirs-sub-b");

            _rules = new BundleBuildRules();
            _rules.MainRules.Add(new MainBundleRule {
                PackType = nameof(PackType.PackBySingleFile),
                SearchPath = _assetPath + "/single",
                Include = ".+\\.txt$",
                Exclude = ".+skip_me\\.txt$"
            });
            _rules.MainRules.Add(new MainBundleRule {
                PackType = nameof(PackType.PackByAllFiles),
                SearchPath = _assetPath + "/all",
                Include = ".+\\.txt$"
            });
            _rules.MainRules.Add(new MainBundleRule {
                PackType = nameof(PackType.PackByTopDirectory),
                SearchPath = _assetPath + "/top",
                Include = ".+\\.txt$"
            });
            _rules.MainRules.Add(new MainBundleRule {
                PackType = nameof(PackType.PackByAllDirectories),
                SearchPath = _assetPath + "/dirs",
                Include = ".+\\.txt$"
            });

            var builtinOutput = AllocateOutputPath("builtin");
            var builtinSettings = CloneSettings(builtinOutput);
            BundleGenerator.BuiltinPipeline.Build(_rules, builtinSettings);
            BundleGenerator.ScriptablePipeline.Build(_rules, _settings);

            var expected = ReadManifest(builtinOutput, builtinSettings.ManifestFileName);
            var actual = ReadManifest(_outputPath, _settings.ManifestFileName);
            AssertManifestsEquivalent(expected, actual);

            Assert.That(actual.Assets.ContainsKey(singleExcluded), Is.False);
            Assert.That(actual.Assets.ContainsKey(topSub), Is.False);
            Assert.That(actual.Assets[singleA], Is.Not.EqualTo(actual.Assets[singleB]));
            Assert.That(actual.Assets[allRoot], Is.EqualTo(actual.Assets[allSub]));
            Assert.That(actual.Assets[dirRoot], Is.Not.EqualTo(actual.Assets[dirSubA]));
            Assert.That(actual.Assets[dirSubA], Is.Not.EqualTo(actual.Assets[dirSubB]));
            Assert.That(actual.Bundles.Count, Is.EqualTo(7));
            Assert.That(File.Exists(Path.Combine(_outputPath, "buildlogtep.json")), Is.False,
                "SBP must not pollute the bundle output directory with buildlogtep.json.");

            var expectedTexts = new[] {
                (singleA, "single-a"),
                (singleB, "single-b"),
                (allRoot, "all-root"),
                (allSub, "all-sub"),
                (topRoot, "top-direct"),
                (dirRoot, "dirs-root"),
                (dirSubA, "dirs-sub-a"),
                (dirSubB, "dirs-sub-b")
            };
            IBundler bundler = CreateAssetBundleBundler(actual, _outputPath);
            try {
                foreach (var item in expectedTexts) {
                    var handle = bundler.LoadAsset<TextAsset>(item.Item1);
                    try {
                        bundler.Update();
                        bundler.Collect();
                        Assert.That(handle.GetRawAsset().text, Is.EqualTo(item.Item2));
                    }
                    finally {
                        handle.Unload();
                    }
                }
                bundler.Update();
                bundler.Collect();
            }
            finally {
                bundler.Destroy();
            }
        }

        /// <summary>Covers explicit GroupRules, fallback rule and single-reference inlining against Builtin.</summary>
        [Test]
        public void Build_GroupRulesFallbackAndSingleReference_PreservesDependencyGrouping()
        {
            RequireSbp();
            var shader = Shader.Find("Sprites/Default");
            Assert.That(shader, Is.Not.Null);

            var singleTexPath = CreateTextureAsset("deps/single/only.png", new Color32(255, 0, 0, 255));
            var singleTex = AssetDatabase.LoadAssetAtPath<Texture2D>(singleTexPath);
            var singleMatPath = CreateMaterialAsset("deps/single/only.mat", shader, Color.red, singleTex);
            var singleMat = AssetDatabase.LoadAssetAtPath<Material>(singleMatPath);

            var fallbackTexPath = CreateTextureAsset("deps/fallback/shared_leaf.png", new Color32(0, 0, 255, 255));
            var fallbackTex = AssetDatabase.LoadAssetAtPath<Texture2D>(fallbackTexPath);
            var groupedMatPath = CreateMaterialAsset("deps/grouped/shared_mat.mat", shader, Color.green, fallbackTex);
            var groupedMat = AssetDatabase.LoadAssetAtPath<Material>(groupedMatPath);

            var main1Path = CreatePrefabWithMaterial("mains/main1.prefab", groupedMat);
            var main2Path = CreatePrefabWithMaterial("mains/main2.prefab", groupedMat);
            var mainSinglePath = CreatePrefabWithMaterial("mains/main_single.prefab", singleMat);

            _rules = new BundleBuildRules();
            _rules.MainRules.Add(new MainBundleRule {
                PackType = nameof(PackType.PackBySingleFile),
                SearchPath = _assetPath + "/mains",
                Include = ".+\\.prefab$"
            });
            _rules.GroupRules.Add(new AutoGroupRule {
                Include = "(" + Regex.Escape(_assetPath + "/deps/grouped/") + ").+",
                Exclude = ".+\\.png$"
            });

            _settings.HashAssetBundlePath = false;
            var builtinOutput = AllocateOutputPath("builtin");
            var builtinSettings = CloneSettings(builtinOutput);
            BundleGenerator.BuiltinPipeline.Build(_rules, builtinSettings);
            BundleGenerator.ScriptablePipeline.Build(_rules, _settings);

            var expected = ReadManifest(builtinOutput, builtinSettings.ManifestFileName);
            var actual = ReadManifest(_outputPath, _settings.ManifestFileName);
            AssertManifestsEquivalent(expected, actual);

            var singleMainBundle = actual.Assets[mainSinglePath];
            Assert.That(actual.Bundles[singleMainBundle].Values, Is.Empty,
                "Single-reference dependencies must inline into main_single without creating shared bundles.");

            var groupedBundle = actual.Bundles.Keys.Single(k => k.Contains("deps/grouped.ab"));
            var fallbackBundle = actual.Bundles.Keys.Single(k => k.Contains("deps/fallback/shared_leaf.png"));
            Assert.That(actual.Bundles[actual.Assets[main1Path]].Values,
                Is.EquivalentTo(new[] { groupedBundle, fallbackBundle }));
            Assert.That(actual.Bundles[actual.Assets[main2Path]].Values,
                Is.EquivalentTo(new[] { groupedBundle, fallbackBundle }));
            Assert.That(actual.Bundles[groupedBundle].Values, Is.EquivalentTo(new[] { fallbackBundle }));

            IBundler bundler = CreateAssetBundleBundler(actual, _outputPath);
            try {
                var main1 = bundler.LoadAsset<GameObject>(main1Path);
                var mainSingle = bundler.LoadAsset<GameObject>(mainSinglePath);
                try {
                    bundler.Update();
                    bundler.Collect();
                    var sharedMat = main1.GetRawAsset().GetComponent<MeshRenderer>().sharedMaterial;
                    Assert.That(sharedMat, Is.Not.Null);
                    Assert.That(sharedMat.name, Is.EqualTo("shared_mat"));
                    var sharedTex = sharedMat.mainTexture as Texture2D;
                    Assert.That(sharedTex, Is.Not.Null);
                    Assert.That(sharedTex.GetPixels32()[0], Is.EqualTo(new Color32(0, 0, 255, 255)));

                    var inlinedMat = mainSingle.GetRawAsset().GetComponent<MeshRenderer>().sharedMaterial;
                    Assert.That(inlinedMat, Is.Not.Null);
                    var inlinedTex = inlinedMat.mainTexture as Texture2D;
                    Assert.That(inlinedTex, Is.Not.Null);
                    Assert.That(inlinedTex.GetPixels32()[0], Is.EqualTo(new Color32(255, 0, 0, 255)));
                }
                finally {
                    main1.Unload();
                    mainSingle.Unload();
                }
                bundler.Update();
                bundler.Collect();
            }
            finally {
                bundler.Destroy();
            }
        }

        /// <summary>Covers custom formatters, nested output, manifest name, path hashing on/off and content edits.</summary>
        [TestCase(false)]
        [TestCase(true)]
        public void Build_NamingFormattersHashingAndNestedOutput_DistinguishesPathFromContentHash(bool hashPaths)
        {
            RequireSbp();
            var shader = Shader.Find("Sprites/Default");
            var sharedTexPath = CreateTextureAsset("shared/icon.png", new Color32(10, 200, 30, 255));
            var sharedTex = AssetDatabase.LoadAssetAtPath<Texture2D>(sharedTexPath);
            var sharedMatPath = CreateMaterialAsset("shared/mat.mat", shader, Color.white, sharedTex);
            var sharedMat = AssetDatabase.LoadAssetAtPath<Material>(sharedMatPath);
            var prefabA = CreatePrefabWithMaterial("main/a.prefab", sharedMat);
            var prefabB = CreatePrefabWithMaterial("main/b.prefab", sharedMat);
            var textPath = CreateTextAsset("main/note.txt", "version-1");

            _rules = new BundleBuildRules();
            _rules.MainRules.Add(new MainBundleRule {
                PackType = nameof(PackType.PackBySingleFile),
                SearchPath = _assetPath + "/main",
                Include = ".+"
            });

            var nestedOut = Path.Combine(_outputPath, "nested", "platform", "out");
            _settings.BundlePath = nestedOut;
            _settings.ManifestFileName = "CustomManifest.json";
            _settings.BundleFormatter = "regular/pkg_{0}.bundle";
            _settings.SharedBundleFormatter = "deps/sh_{0}.bundle";
            _settings.HashAssetBundlePath = hashPaths;
            _settings.BuildTarget = EditorUserBuildSettings.activeBuildTarget;

            BundleGenerator.ScriptalbePipeline.Build(_rules, _settings);

            var manifestPath = Path.Combine(nestedOut, "CustomManifest.json");
            Assert.That(File.Exists(manifestPath), Is.True);
            var firstManifest = ReadManifest(nestedOut, "CustomManifest.json");
            var textBundleBefore = firstManifest.Assets[textPath];
            var sharedBundles = firstManifest.Bundles[firstManifest.Assets[prefabA]].Values.ToArray();

            StringAssert.StartsWith("regular/pkg_", textBundleBefore);
            StringAssert.EndsWith(".bundle", textBundleBefore);
            Assert.That(sharedBundles.Length, Is.GreaterThanOrEqualTo(1));
            foreach (var dep in sharedBundles) {
                StringAssert.StartsWith("deps/sh_", dep);
                StringAssert.EndsWith(".bundle", dep);
                Assert.That(File.Exists(Path.Combine(nestedOut, dep)), Is.True);
            }

            if (hashPaths) {
                var stem = textBundleBefore.Substring("regular/pkg_".Length,
                    textBundleBefore.Length - "regular/pkg_".Length - ".bundle".Length);
                Assert.That(Regex.IsMatch(stem, "^[0-9a-f]{32}$"), Is.True,
                    $"Expected 32-hex MD5 path hash, got '{stem}'.");
            }
            else {
                StringAssert.Contains(textPath.ToLowerInvariant(), textBundleBefore);
            }

            // Mutate content without changing the asset path: path hash stays identical, loaded content updates.
            File.WriteAllText(textPath, "version-2-modified-content");
            AssetDatabase.ImportAsset(textPath, ImportAssetOptions.ForceSynchronousImport);
            BundleGenerator.ScriptablePipeline.Build(_rules, _settings);

            var secondManifest = ReadManifest(nestedOut, "CustomManifest.json");
            Assert.That(secondManifest.Assets[textPath], Is.EqualTo(textBundleBefore),
                "HashAssetBundlePath hashes the asset path, not bundle content.");
            Assert.That(secondManifest.Assets.ContainsKey(prefabB), Is.True);

            IBundler bundler = CreateAssetBundleBundler(secondManifest, nestedOut);
            try {
                var handle = bundler.LoadAsset<TextAsset>(textPath);
                try {
                    bundler.Update();
                    bundler.Collect();
                    Assert.That(handle.GetRawAsset().text, Is.EqualTo("version-2-modified-content"));
                }
                finally {
                    handle.Unload();
                }
                bundler.Update();
                bundler.Collect();
            }
            finally {
                bundler.Destroy();
            }
        }

        /// <summary>Verifies A->B->C full transitive closure and actual loaded references via sync/async IBundler.</summary>
        [Test]
        public void Build_TransitiveAtoBtoC_ProducesFullClosureAndResolvesObjectReferences()
        {
            RequireSbp();
            var fixture = CreateAtoBtoCFixture();

            var builtinOutput = AllocateOutputPath("builtin");
            var builtinSettings = CloneSettings(builtinOutput);
            BundleGenerator.BuiltinPipeline.Build(_rules, builtinSettings);
            BundleGenerator.ScriptablePipeline.Build(_rules, _settings);

            var expected = ReadManifest(builtinOutput, builtinSettings.ManifestFileName);
            var actual = ReadManifest(_outputPath, _settings.ManifestFileName);
            AssertManifestsEquivalent(expected, actual);

            var bundleA = actual.Assets[fixture.RootPrefab];
            var bundleB = actual.Assets[fixture.MidMaterial];
            var bundleC = actual.Assets[fixture.LeafTexture];
            Assert.That(new[] { bundleA, bundleB, bundleC }.Distinct().Count(), Is.EqualTo(3));
            Assert.That(actual.Bundles[bundleA].Values, Is.EquivalentTo(new[] { bundleB, bundleC }),
                "Bundle A must declare full transitive closure [B, C], not only direct dependency B.");
            Assert.That(actual.Bundles[bundleB].Values, Is.EquivalentTo(new[] { bundleC }));
            Assert.That(actual.Bundles[bundleC].Values, Is.Empty);

            IBundler bundler = CreateAssetBundleBundler(actual, _outputPath);
            try {
                // Sync load resolves A -> B -> C object graph.
                var syncHandle = bundler.LoadAsset<GameObject>(fixture.RootPrefab);
                try {
                    bundler.Update();
                    bundler.Collect();
                    AssertResolvedAtoBtoC(syncHandle.GetRawAsset(), fixture.ExpectedColor);
                }
                finally {
                    syncHandle.Unload();
                }
                PumpCollectCycles(bundler);
                Assert.That(AssetBundle.GetAllLoadedAssetBundles().Any(), Is.False,
                    "Unloading A must release all transitive dependency bundles after Update-before-Collect.");

                // Async load resolves A -> B -> C object graph.
                var asyncHandle = bundler.LoadAssetAsync<GameObject>(fixture.RootPrefab);
                try {
                    var asyncRoot = ResolveAsync(bundler, asyncHandle);
                    AssertResolvedAtoBtoC(asyncRoot, fixture.ExpectedColor);
                }
                finally {
                    asyncHandle.Unload();
                }
                PumpCollectCycles(bundler);
                Assert.That(AssetBundle.GetAllLoadedAssetBundles().Any(), Is.False,
                    "Unloading async handle must release all loaded bundles.");
            }
            finally {
                bundler.Destroy();
            }
        }

        /// <summary>Verifies wrapper Retain/Release prevents premature collection and releases on balance.</summary>
        [Test]
        public void Load_WrapperRetainReleaseAndUpdateBeforeCollect_RetainsThenUnloadsBundles()
        {
            RequireSbp();
            var fixture = CreateAtoBtoCFixture();
            BundleGenerator.ScriptablePipeline.Build(_rules, _settings);

            var manifest = ReadManifest(_outputPath, _settings.ManifestFileName);
            IBundler bundler = CreateAssetBundleBundler(manifest, _outputPath);
            try {
                var handle = bundler.LoadAsset<GameObject>(fixture.RootPrefab);
                bundler.Update();
                bundler.Collect();
                var rawPrefab = handle.GetRawAsset();
                AssertResolvedAtoBtoC(rawPrefab, fixture.ExpectedColor);
                Assert.That(AssetBundle.GetAllLoadedAssetBundles().Count(), Is.EqualTo(3));

                // Extra Retain survives Unload + Update/Collect cycles.
                handle.Retain();
                handle.Unload();
                PumpCollectCycles(bundler);
                Assert.That(rawPrefab != null, Is.True, "Extra Retain must keep loaded prefab alive after Unload.");
                Assert.That(AssetBundle.GetAllLoadedAssetBundles().Count(), Is.EqualTo(3));

                // Balancing Release allows Update-before-Collect to unload all bundles.
                handle.Release();
                PumpCollectCycles(bundler);
                Assert.That(rawPrefab == null, Is.True, "Releasing final retain must unload the underlying asset.");
                Assert.That(AssetBundle.GetAllLoadedAssetBundles().Any(), Is.False);
            }
            finally {
                bundler.Destroy();
            }
        }

        /// <summary>Invalid bundle names fail explicitly before SBP runs and preserve prior output.</summary>
        [Test]
        public void Build_InvalidBundleName_FailsExplicitlyAndPreservesPriorOutput()
        {
            RequireSbp();
            CreateTextAsset();
            CreatePriorOutput();
            _settings.BundleFormatter = "invalid:bundle.ab";

            var error = Assert.Throws<BundleException>(() =>
                BundleGenerator.ScriptablePipeline.Build(_rules, _settings));
            StringAssert.Contains("invalid:bundle.ab", error.Message);
            AssertOutputUnchanged(true);
        }

        private (string RootPrefab, string MidMaterial, string LeafTexture, Color32 ExpectedColor) CreateAtoBtoCFixture()
        {
            var shader = Shader.Find("Sprites/Default");
            Assert.That(shader, Is.Not.Null);
            var color = new Color32(42, 128, 210, 255);
            var leafPath = CreateTextureAsset("chain/leaf.png", color);
            var leafTex = AssetDatabase.LoadAssetAtPath<Texture2D>(leafPath);
            var midPath = CreateMaterialAsset("chain/mid.mat", shader, Color.green, leafTex);
            var midMat = AssetDatabase.LoadAssetAtPath<Material>(midPath);
            var rootPath = CreatePrefabWithMaterial("chain/root.prefab", midMat);

            _rules = new BundleBuildRules();
            _rules.MainRules.Add(new MainBundleRule {
                PackType = nameof(PackType.PackBySingleFile),
                SearchPath = _assetPath + "/chain",
                Include = ".+"
            });
            return (rootPath, midPath, leafPath, color);
        }

        private static void AssertResolvedAtoBtoC(GameObject rootPrefab, Color32 expectedPixel)
        {
            Assert.That(rootPrefab, Is.Not.Null);
            var renderer = rootPrefab.GetComponent<MeshRenderer>();
            Assert.That(renderer, Is.Not.Null);
            Assert.That(renderer.sharedMaterial, Is.Not.Null);
            Assert.That(renderer.sharedMaterial.name, Is.EqualTo("mid"));
            Assert.That(renderer.sharedMaterial.color, Is.EqualTo(Color.green));
            var tex = renderer.sharedMaterial.mainTexture as Texture2D;
            Assert.That(tex, Is.Not.Null);
            Assert.That(tex.name, Is.EqualTo("leaf"));
            Assert.That(tex.width, Is.EqualTo(4));
            Assert.That(tex.height, Is.EqualTo(4));
            Assert.That(tex.GetPixels32()[0], Is.EqualTo(expectedPixel));
        }

        private BundleBuildSettings CloneSettings(string outputPath)
        {
            return new BundleBuildSettings {
                DryRun = _settings.DryRun,
                BundlePath = outputPath,
                ManifestFileName = _settings.ManifestFileName,
                BuildTarget = _settings.BuildTarget,
                BundleFormatter = _settings.BundleFormatter,
                SharedBundleFormatter = _settings.SharedBundleFormatter,
                SceneBundleFormatter = _settings.SceneBundleFormatter,
                HashAssetBundlePath = _settings.HashAssetBundlePath,
                SeparateShaderBundle = _settings.SeparateShaderBundle,
                SeparatedShaderBundlePath = _settings.SeparatedShaderBundlePath,
                AssetBundleBuildOptions = _settings.AssetBundleBuildOptions
            };
        }
    }
}
