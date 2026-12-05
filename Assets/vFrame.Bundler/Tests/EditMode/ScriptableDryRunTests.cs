// ------------------------------------------------------------
//         File: ScriptableDryRunTests.cs
//        Brief: Verifies ScriptablePipeline dry runs: metadata without archives, cleanup and output protection.
//       Author: VyronLee, lwz_jz@hotmail.com
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using System;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using vFrame.Bundler.Editor;

namespace vFrame.Bundler.Tests.EditMode
{
    /// <summary>
    ///     Validates #115: a dry run keeps the Bundler manifest phase, publishes no archive, cleans up its
    ///     temporary work and protects existing output.
    /// </summary>
    [TestFixture]
    public class ScriptableDryRunTests : BundleBuildTestBase
    {
        /// <inheritdoc />
        protected override string AssetContents => "sbp-dry-run-contract";

        private const string SbpTemporaryFolder = "Temp/ContentBuildData";

        /// <summary>
        ///     A dry run writes the Bundler manifest and nothing else, never an archive or SBP's temporary
        ///     serialization folder, while leaving unrelated folders alone.
        /// </summary>
        /// <param name="appendHash">Whether bundle names carry their content hash.</param>
        [TestCase(false)]
        [TestCase(true)]
        public void DryRun_WritesManifestOnly_AndCleansTemporaryWork(bool appendHash)
        {
            RequireSbp();
            TestAssetFactory.CreateSceneShaderFixture(_assetPath);
            _rules = SingleFileRules(_assetPath);
            _settings.DryRun = true;
            if (appendHash) {
                _settings.AssetBundleBuildOptions |= BuildAssetBundleOptions.AppendHashToAssetBundleName;
            }

            const string unrelated = "Temp/UnrelatedDryRunSentinel";
            Directory.CreateDirectory(unrelated);
            File.WriteAllText(unrelated + "/keep.txt", "keep");

            var summary = BuildAndSummarize(_rules, _settings);

            Assert.That(summary.DryRun, Is.True);
            Assert.That(summary.Bundles, Is.GreaterThan(5), "The fixture must produce several bundles.");
            Assert.That(Directory.GetFiles(_outputPath, "*", SearchOption.AllDirectories),
                Is.EqualTo(new[] { Path.Combine(_outputPath, _settings.ManifestFileName) }),
                "A dry run must publish the manifest only.");
            Assert.That(Directory.Exists(SbpTemporaryFolder), Is.False, "SBP must delete its own temporary folder.");
            Assert.That(File.Exists(unrelated + "/keep.txt"), Is.True, "Unrelated temporary work must be left alone.");
            Assert.That(ReadManifest(_outputPath, _settings.ManifestFileName).Bundles.Count, Is.EqualTo(summary.Bundles));
        }

        /// <summary>
        ///     The dry-run manifest is byte-identical to the manifest of a full build of the same inputs:
        ///     asset map, bundle names and full dependency closures, including the content hashes of
        ///     hash-appended names.
        /// </summary>
        /// <param name="variant">Settings variant: default, appendHash, naming, embeddedShaders, fileNames or customShaderBundle.</param>
        [TestCase("default")]
        [TestCase("appendHash")]
        [TestCase("naming")]
        [TestCase("embeddedShaders")]
        [TestCase("fileNames")]
        [TestCase("customShaderBundle")]
        public void DryRun_Manifest_IsIdenticalToFullBuild(string variant)
        {
            RequireSbp();
            TestAssetFactory.CreateSceneShaderFixture(_assetPath);
            _rules = SingleFileRules(_assetPath);
            ApplyVariant(variant);
            _settings.DryRun = true;

            var summary = BuildAndSummarize(_rules, _settings);
            var fullSettings = CloneSettings(AllocateOutputPath("full"));
            fullSettings.DryRun = false;
            BundleGenerator.ScriptablePipeline.Build(_rules, fullSettings);

            Assert.That(summary.DryRun, Is.True);
            Assert.That(summary.Archived, Is.EqualTo(0));
            Assert.That(Directory.GetFiles(_outputPath, "*", SearchOption.AllDirectories), Has.Length.EqualTo(1));
            var fullManifest = ReadManifest(fullSettings.BundlePath, fullSettings.ManifestFileName);
            Assert.That(fullManifest.Bundles.Count, Is.EqualTo(summary.Bundles));
            Assert.That(File.ReadAllText(Path.Combine(_outputPath, _settings.ManifestFileName)),
                Is.EqualTo(File.ReadAllText(Path.Combine(fullSettings.BundlePath, fullSettings.ManifestFileName))),
                $"The dry-run manifest must equal the full build manifest for '{variant}'.");
        }

        /// <summary>The dry-run manifest carries the same assets and dependencies as Builtin's dry run.</summary>
        [Test]
        public void DryRun_MatchesBuiltinDryRunManifest()
        {
            RequireSbp();
            TestAssetFactory.CreateSceneShaderFixture(_assetPath);
            _rules = SingleFileRules(_assetPath);
            _settings.DryRun = true;

            var builtinSettings = CloneSettings(AllocateOutputPath("builtin"));
            builtinSettings.DryRun = true;
            BundleGenerator.BuiltinPipeline.Build(_rules, builtinSettings);
            BuildAndSummarize(_rules, _settings);

            AssertManifestsEquivalent(ReadManifest(builtinSettings.BundlePath, builtinSettings.ManifestFileName),
                ReadManifest(_outputPath, _settings.ManifestFileName));
            Assert.That(Directory.GetFiles(builtinSettings.BundlePath, "*.ab", SearchOption.AllDirectories), Is.Empty,
                "Builtin's dry run publishes no archive either.");
        }

        /// <summary>Rejected inputs stop before any work, so a previous build in the output directory survives.</summary>
        /// <param name="rejection">unknownOption, spriteStripping or invalidName.</param>
        [TestCase("unknownOption")]
        [TestCase("spriteStripping")]
        [TestCase("invalidName")]
        public void DryRun_RejectedInput_PreservesPriorOutput(string rejection)
        {
            RequireSbp();
            CreateTextAsset();
            CreatePriorOutput();
            _settings.DryRun = true;
            switch (rejection) {
                case "unknownOption":
                    _settings.AssetBundleBuildOptions |= (BuildAssetBundleOptions)(1 << 29);
                    break;
                case "spriteStripping":
                    _settings.AssetBundleBuildOptions |= BuildAssetBundleOptions.StripUnatlasedSpriteCopies;
                    break;
                default:
                    _settings.BundleFormatter = "invalid:bundle.ab";
                    break;
            }

            var error = Assert.Throws<BundleException>(() => BuildAndSummarize(_rules, _settings));
            StringAssert.Contains("No output was changed", error.Message);
            AssertOutputUnchanged(true);
        }

        /// <summary>
        ///     A dry run over an existing full build replaces the manifest only; the published archives stay
        ///     byte-identical and loadable.
        /// </summary>
        [Test]
        public void DryRun_KeepsExistingBundles_AndReplacesOnlyTheManifest()
        {
            RequireSbp();
            var textPath = CreateTextAsset();
            BundleGenerator.ScriptablePipeline.Build(_rules, _settings);
            var published = ReadManifest(_outputPath, _settings.ManifestFileName);
            var bundlePath = Path.Combine(_outputPath, published.Assets[textPath]);
            var archiveBytes = File.ReadAllBytes(bundlePath);

            _settings.DryRun = true;
            BuildAndSummarize(_rules, _settings);

            Assert.That(File.ReadAllBytes(bundlePath), Is.EqualTo(archiveBytes), "A dry run must not touch archives.");
            var manifest = ReadManifest(_outputPath, _settings.ManifestFileName);
            AssertManifestsEquivalent(published, manifest);
            var bundler = CreateAssetBundleBundler(manifest, _outputPath);
            try {
                var handle = bundler.LoadAsset<TextAsset>(textPath);
                try {
                    Assert.That(handle.GetRawAsset().text, Is.EqualTo(AssetContents));
                }
                finally {
                    handle.Unload();
                }
            }
            finally {
                bundler.Destroy();
            }
        }

        /// <summary>
        ///     An error inside the build window fails a dry run under StrictMode before the manifest is
        ///     written, so the previous manifest survives; the next clean dry run succeeds again.
        /// </summary>
        [Test]
        public void DryRun_StrictModeError_PreservesPriorManifest_ThenRecovers()
        {
            RequireSbp();
            var compoundPath = CreateCompoundAsset("compound/asset.asset", 3, "compound", (1, "one"));
            BuildAndSummarize(_rules, _settings);
            var manifestPath = Path.Combine(_outputPath, _settings.ManifestFileName);
            var previous = File.ReadAllText(manifestPath);

            SetInjectedError(compoundPath, true);
            _settings.DryRun = true;
            _settings.AssetBundleBuildOptions |= BuildAssetBundleOptions.ForceRebuildAssetBundle;
            LogAssert.ignoreFailingMessages = true;
            try {
                Assert.Throws<BundleException>(() => BuildAndSummarize(_rules, _settings));
            }
            finally {
                LogAssert.ignoreFailingMessages = false;
            }

            Assert.That(File.ReadAllText(manifestPath), Is.EqualTo(previous), "A failed dry run must not replace the manifest.");
            Assert.That(Directory.GetFiles(_outputPath, "*", SearchOption.AllDirectories), Has.Length.EqualTo(2),
                "The failed dry run must leave exactly the previous manifest and archive.");

            SetInjectedError(compoundPath, false);
            var clean = BuildAndSummarize(_rules, _settings);
            Assert.That(clean.DryRun, Is.True);
        }

        private void ApplyVariant(string variant)
        {
            switch (variant) {
                case "appendHash":
                    _settings.AssetBundleBuildOptions |= BuildAssetBundleOptions.AppendHashToAssetBundleName;
                    break;
                case "naming":
                    _settings.BundleFormatter = "b/{0}.bundle";
                    _settings.SharedBundleFormatter = "s/{0}.bundle";
                    _settings.SceneBundleFormatter = "{0}.scene.bundle";
                    _settings.HashAssetBundlePath = false;
                    _settings.ManifestFileName = "DryManifest.json";
                    break;
                case "embeddedShaders":
                    _settings.SeparateShaderBundle = false;
                    break;
                case "fileNames":
                    _settings.AssetBundleBuildOptions = FileNameOptions(false, false);
                    break;
                case "customShaderBundle":
                    _settings.SeparatedShaderBundlePath = "custom/my_shaders.bundle";
                    break;
                default:
                    break;
            }
        }
    }
}
