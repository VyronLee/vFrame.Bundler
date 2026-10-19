// ------------------------------------------------------------
//         File: ScriptablePipelineTests.cs
//        Brief: Public build/load coverage in both SBP package states.
//       Author: VyronLee, lwz_jz@hotmail.com
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using vFrame.Bundler.Editor;

namespace vFrame.Bundler.Tests.EditMode
{
    /// <summary>Exercises both factory spellings without referencing the optional assembly.</summary>
    [TestFixture(false)]
    [TestFixture(true)]
    public class ScriptablePipelineTests : BundleBuildTestBase
    {
        private readonly bool _historicalAlias;

        /// <inheritdoc />
        protected override string AssetContents => "SBP public contract";

        /// <summary>Selects the factory spelling under test.</summary>
        /// <param name="historicalAlias">Whether to use the original misspelling.</param>
        public ScriptablePipelineTests(bool historicalAlias)
        {
            _historicalAlias = historicalAlias;
        }

        private IPipeline Pipeline => _historicalAlias
            ? BundleGenerator.ScriptalbePipeline : BundleGenerator.ScriptablePipeline;

        /// <summary>Checks the registered package independently of the implementation under test.</summary>
        private static bool HasSbp => UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages()
            .Any(package => package.name == "com.unity.scriptablebuildpipeline");

        /// <summary>Builds with unchanged defaults and loads the generated JSON through real IBundler.</summary>
        [Test]
        public void Build_Defaults_LoadsTextAssetThroughBundler()
        {
            RequireSbp();
            var assetPath = CreateTextAsset();
            _rules.MainRules.Insert(0, new MainBundleRule {
                PackType = nameof(PackType.PackBySingleFile), SearchPath = _assetPath, Include = "no-match"
            });
            Pipeline.Build(_rules, _settings);

            var json = File.ReadAllText(Path.Combine(_outputPath, _settings.ManifestFileName));
            var manifest = BundlerManifest.FromJson(json);
            Assert.That(manifest.Assets.Count, Is.EqualTo(1));
            Assert.That(manifest.Bundles.Count, Is.EqualTo(1));
            Assert.That(File.Exists(Path.Combine(_outputPath, manifest.Assets[assetPath])), Is.True);
            IBundler bundler = new Bundler(manifest, new BundlerOptions {
                Mode = BundlerMode.AssetBundle, SearchPaths = new[] { _outputPath }, ListenAddress = null
            });
            try {
                var asset = bundler.LoadAsset<TextAsset>(assetPath);
                try {
                    bundler.Update();
                    bundler.Collect();
                    Assert.That(asset.GetRawAsset().text, Is.EqualTo("SBP public contract"));
                }
                finally {
                    asset.Unload();
                }
                bundler.Update();
                bundler.Collect();
            }
            finally {
                bundler.Destroy();
            }
        }

        /// <summary>Empty or fully excluded input must not create or overwrite output.</summary>
        /// <param name="excluded">Whether a real asset is excluded instead of the input being empty.</param>
        /// <param name="priorOutput">Whether a previous build already exists.</param>
        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public void Build_EmptyOrExcluded_PreservesOutput(bool excluded, bool priorOutput)
        {
            RequireSbp();
            if (excluded) {
                CreateTextAsset();
                _rules.MainRules[0].Exclude = ".+";
            }
            if (priorOutput) CreatePriorOutput();
            var error = Assert.Throws<BundleException>(() => Pipeline.Build(_rules, _settings));
            StringAssert.Contains("0 bundles", error.Message);
            StringAssert.Contains(_assetPath, error.Message);
            StringAssert.Contains("Include/Exclude", error.Message);
            AssertOutputUnchanged(priorOutput);
        }

        /// <summary>Missing SBP reports the package and never falls back, including through the old alias.</summary>
        /// <param name="priorOutput">Whether there is a previous build to protect.</param>
        [TestCase(false)]
        [TestCase(true)]
        public void Build_WithoutPackage_ReportsPrerequisiteBeforeOutput(bool priorOutput)
        {
            if (HasSbp) Assert.Ignore("Missing-package case runs in the fresh project without SBP.");
            CreateTextAsset();
            if (priorOutput) CreatePriorOutput();
            var error = Assert.Throws<BundleException>(() => Pipeline.Build(_rules, _settings));
            StringAssert.Contains("com.unity.scriptablebuildpipeline 1.20.1", error.Message);
            StringAssert.Contains("Package Manager", error.Message);
            AssertOutputUnchanged(priorOutput);
        }

        /// <summary>Unimplemented options are rejected explicitly, not silently ignored.</summary>
        /// <param name="dryRun">Whether DryRun rather than an unknown option is selected.</param>
        [TestCase(false)]
        [TestCase(true)]
        public void Build_UnimplementedOptions_PreservesPriorOutput(bool dryRun)
        {
            RequireSbp();
            CreateTextAsset();
            CreatePriorOutput();
            _settings.DryRun = dryRun;
            if (!dryRun) _settings.AssetBundleBuildOptions |= (BuildAssetBundleOptions)(1 << 29);
            var error = Assert.Throws<BundleException>(() => Pipeline.Build(_rules, _settings));
            StringAssert.Contains("default", error.Message);
            AssertOutputUnchanged(true);
        }

        /// <summary>Compatibility must not add a new source-level deprecation warning.</summary>
        [Test]
        public void HistoricalFactory_HasNoObsoleteAttribute()
        {
            var property = typeof(BundleGenerator).GetProperty(nameof(BundleGenerator.ScriptalbePipeline));
            Assert.That(property.IsDefined(typeof(ObsoleteAttribute), false), Is.False);
        }

        /// <summary>Creates independent previous manifest and bundle sentinels.</summary>
        private void CreatePriorOutput()
        {
            Directory.CreateDirectory(_outputPath);
            File.WriteAllText(Path.Combine(_outputPath, _settings.ManifestFileName), "previous manifest");
            File.WriteAllText(Path.Combine(_outputPath, "previous.ab"), "previous bundle");
        }

        /// <summary>Checks the exact previous files or the absence of output.</summary>
        private void AssertOutputUnchanged(bool priorOutput)
        {
            if (!priorOutput) {
                Assert.That(Directory.Exists(_outputPath), Is.False);
                return;
            }
            Assert.That(File.ReadAllText(Path.Combine(_outputPath, _settings.ManifestFileName)), Is.EqualTo("previous manifest"));
            Assert.That(File.ReadAllText(Path.Combine(_outputPath, "previous.ab")), Is.EqualTo("previous bundle"));
            Assert.That(Directory.GetFiles(_outputPath, "*", SearchOption.AllDirectories), Has.Length.EqualTo(2));
        }

        /// <summary>Makes the package-state boundary visible in test results.</summary>
        private static void RequireSbp()
        {
            if (!HasSbp) Assert.Ignore("SBP integration case requires the fresh project with SBP 1.20.1.");
            Assert.That(Type.GetType(
                "vFrame.Bundler.SBP.Editor.SbpPipeline, vFrame.Bundler.SBP.Editor", false), Is.Not.Null,
                "SBP is installed; a missing pipeline implementation must fail, not skip integration tests.");
        }
    }
}