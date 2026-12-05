// ------------------------------------------------------------
//         File: ScriptableOptionTests.cs
//        Brief: Verifies every BuildAssetBundleOptions mapping of the ScriptablePipeline from real output.
//       Author: VyronLee, lwz_jz@hotmail.com
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using vFrame.Bundler.Editor;
using vFrame.Bundler.Tests.Fixtures;

namespace vFrame.Bundler.Tests.EditMode
{
    /// <summary>
    ///     Validates #116: each option is a tested mapping, a documented fixed behaviour or an explicit
    ///     rejection, and compression, type trees, headers, hashes, cache and strict failures are read from
    ///     the built output rather than from build success.
    /// </summary>
    [TestFixture]
    public class ScriptableOptionTests : BundleBuildTestBase
    {
        /// <inheritdoc />
        protected override string AssetContents => "sbp-option-contract";

        private static readonly Regex WithoutTypeTrees =
            new Regex("could not be loaded in the Editor because it was built without type trees");

        /// <summary>
        ///     The three valid compression selections produce the same per-block compression as Builtin,
        ///     read from the decoded blocks info of the archives.
        /// </summary>
        /// <param name="uncompressed">Whether UncompressedAssetBundle is selected.</param>
        /// <param name="chunked">Whether ChunkBasedCompression is selected.</param>
        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        public void Build_Compression_ProducesBuiltinBlockCompression(bool uncompressed, bool chunked)
        {
            RequireSbp();
            var assetPath = CreateTextAsset();
            var compoundPath = CreateCompoundAsset("compound/asset.asset", 3, "compound", (1, "one"));
            _rules.MainRules[0].SearchPath = _assetPath;
            _settings.AssetBundleBuildOptions = CompressionOptions(uncompressed, chunked);

            var builtinOutput = AllocateOutputPath("builtin");
            var builtinSettings = CloneSettings(builtinOutput);
            BundleGenerator.BuiltinPipeline.Build(_rules, builtinSettings);
            var summary = BuildAndSummarize(_rules, _settings);

            var builtin = ReadManifest(builtinOutput, builtinSettings.ManifestFileName);
            var manifest = ReadManifest(_outputPath, _settings.ManifestFileName);
            Assert.That(summary.Bundles, Is.EqualTo(manifest.Bundles.Count));
            foreach (var asset in new[] { assetPath, compoundPath }) {
                var expected = ArchiveHeader.Read(Path.Combine(builtinOutput, builtin.Assets[asset]));
                var actual = ArchiveHeader.Read(Path.Combine(_outputPath, manifest.Assets[asset]));
                Assert.That(actual.BlockCompression, Is.EqualTo(expected.BlockCompression),
                    $"Block compression must match Builtin for '{asset}'.");
                Assert.That(actual.Format, Is.EqualTo(expected.Format));
                Assert.That(actual.Revision, Is.EqualTo(expected.Revision));
            }

            var blocks = ArchiveHeader.Read(Path.Combine(_outputPath, manifest.Assets[assetPath])).BlockCompression;
            if (chunked) {
                // Chunk-based compression is LZ4 with high compression on this editor.
                Assert.That(blocks, Is.All.EqualTo(ArchiveHeader.BlockLz4Hc).Or.EqualTo(ArchiveHeader.BlockLz4));
            }
            else {
                var expectedType = uncompressed ? ArchiveHeader.BlockNone : ArchiveHeader.BlockLzma;
                Assert.That(blocks, Is.All.EqualTo(expectedType));
            }

            AssertLoadsText(manifest, assetPath);
        }

        /// <summary>Builtin returns no manifest for both compression bits, so SBP rejects them before any work.</summary>
        [Test]
        public void Build_ContradictoryCompression_IsRejectedBeforeWork()
        {
            RequireSbp();
            CreateTextAsset();
            CreatePriorOutput();
            _settings.AssetBundleBuildOptions = CompressionOptions(true, true);

            var error = Assert.Throws<BundleException>(() => BundleGenerator.ScriptablePipeline.Build(_rules, _settings));
            StringAssert.Contains("not both", error.Message);
            AssertOutputUnchanged(true);
        }

        /// <summary>
        ///     DisableWriteTypeTree clears the type-tree flag of the serialized file exactly like Builtin. The
        ///     Editor cannot open player bundles without type trees, for either backend, so the effect is read
        ///     from the header and loading them stays a Player check.
        /// </summary>
        /// <param name="disableTypeTree">Whether DisableWriteTypeTree is selected.</param>
        [TestCase(false)]
        [TestCase(true)]
        public void Build_DisableWriteTypeTree_MatchesBuiltinSerializedHeader(bool disableTypeTree)
        {
            RequireSbp();
            var assetPath = CreateTextAsset();
            _settings.AssetBundleBuildOptions = CompressionOptions(true, false);
            if (disableTypeTree) {
                _settings.AssetBundleBuildOptions |= BuildAssetBundleOptions.DisableWriteTypeTree;
            }

            var builtinOutput = AllocateOutputPath("builtin");
            var builtinSettings = CloneSettings(builtinOutput);
            BundleGenerator.BuiltinPipeline.Build(_rules, builtinSettings);
            BundleGenerator.ScriptablePipeline.Build(_rules, _settings);

            var expected = Header(builtinOutput, builtinSettings, assetPath);
            var actual = Header(_outputPath, _settings, assetPath);
            Assert.That(actual.TypeTree, Is.EqualTo(disableTypeTree ? 0 : 1));
            Assert.That(actual.TypeTree, Is.EqualTo(expected.TypeTree));
            Assert.That(actual.EffectiveVersion, Is.EqualTo(Application.unityVersion));
            Assert.That(expected.EffectiveVersion, Is.EqualTo(Application.unityVersion));

            if (disableTypeTree) {
                // The Editor refuses such bundles explicitly, for both backends.
                LogAssert.Expect(LogType.Error, WithoutTypeTrees);
                LogAssert.Expect(LogType.Error, WithoutTypeTrees);
            }

            var loadsInEditor = LoadsWithoutTypeTree(_outputPath, _settings, assetPath);
            Assert.That(loadsInEditor, Is.EqualTo(!disableTypeTree), "Only bundles with type trees load in the Editor.");
            Assert.That(LoadsWithoutTypeTree(builtinOutput, builtinSettings, assetPath), Is.EqualTo(loadsInEditor),
                "SBP must behave like Builtin in the Editor.");
        }

        /// <summary>
        ///     AssetBundleStripUnityVersion must drop the revision from both the serialized file and the
        ///     archive header. SBP only handles the first one itself; the header is patched to match Builtin,
        ///     including on a later build that reuses cached archives.
        /// </summary>
        [Test]
        public void Build_StripUnityVersion_RewritesBothHeadersLikeBuiltin()
        {
            RequireSbp();
            var assetPath = CreateTextAsset();
            _settings.AssetBundleBuildOptions = CompressionOptions(true, false);

            var builtinOutput = AllocateOutputPath("builtin");
            var builtinSettings = CloneSettings(builtinOutput);
            builtinSettings.AssetBundleBuildOptions |= BuildAssetBundleOptions.AssetBundleStripUnityVersion;
            _settings.AssetBundleBuildOptions |= BuildAssetBundleOptions.AssetBundleStripUnityVersion;

            // Cold build: the archive is written and then patched.
            BundleGenerator.BuiltinPipeline.Build(_rules, builtinSettings);
            BuildAndSummarize(_rules, _settings);
            var manifest = ReadManifest(_outputPath, _settings.ManifestFileName);
            var expected = Header(builtinOutput, builtinSettings, assetPath);
            var actual = Header(_outputPath, _settings, assetPath);
            Assert.That(actual.Revision, Is.EqualTo("0.0.0"));
            Assert.That(actual.SerializedVersion, Is.EqualTo("0.0.0"));
            Assert.That(actual.PlayerVersion, Is.EqualTo(expected.PlayerVersion));
            Assert.That(actual.Revision, Is.EqualTo(expected.Revision));
            Assert.That(actual.SerializedVersion, Is.EqualTo(expected.SerializedVersion));
            Assert.That(actual.Size, Is.EqualTo(new FileInfo(Path.Combine(_outputPath, manifest.Assets[assetPath])).Length));
            AssertLoadsText(manifest, assetPath);

            // Warm build: the archive comes from the cache and is patched again.
            var warm = BuildAndSummarize(_rules, _settings);
            Assert.That(warm.Archived, Is.EqualTo(0), "The unchanged input must reuse the cached archive.");
            Assert.That(Header(_outputPath, _settings, assetPath).Revision, Is.EqualTo("0.0.0"),
                "A cached archive must be patched as well.");
            AssertLoadsText(ReadManifest(_outputPath, _settings.ManifestFileName), assetPath);
        }

        /// <summary>Without the option the archive keeps the Editor revision, as Builtin does.</summary>
        [Test]
        public void Build_DefaultHeaders_KeepEditorRevisionLikeBuiltin()
        {
            RequireSbp();
            var assetPath = CreateTextAsset();
            _settings.AssetBundleBuildOptions = CompressionOptions(true, false);

            var builtinOutput = AllocateOutputPath("builtin");
            var builtinSettings = CloneSettings(builtinOutput);
            BundleGenerator.BuiltinPipeline.Build(_rules, builtinSettings);
            BundleGenerator.ScriptablePipeline.Build(_rules, _settings);

            var expected = Header(builtinOutput, builtinSettings, assetPath);
            var actual = Header(_outputPath, _settings, assetPath);
            Assert.That(actual.Revision, Is.EqualTo(Application.unityVersion));
            Assert.That(actual.SerializedVersion, Is.EqualTo(Application.unityVersion));
            Assert.That(expected.Revision, Is.EqualTo(actual.Revision));
            Assert.That(expected.SerializedVersion, Is.EqualTo(actual.SerializedVersion));
        }

        /// <summary>
        ///     AppendHashToAssetBundleName renames files to name_hash.ext, the shape Builtin uses, and the
        ///     manifest points at the renamed files so Bundler keeps loading them.
        /// </summary>
        [Test]
        public void Build_AppendHash_NamesBundlesLikeBuiltinAndLoadsRenamedFiles()
        {
            RequireSbp();
            var assetPath = CreateTextAsset();
            var compoundPath = CreateCompoundAsset("compound/asset.asset", 3, "compound", (1, "one"));
            _rules.MainRules[0].SearchPath = _assetPath;
            _settings.AssetBundleBuildOptions = CompressionOptions(true, false);
            _settings.AssetBundleBuildOptions |= BuildAssetBundleOptions.AppendHashToAssetBundleName;

            var builtinOutput = AllocateOutputPath("builtin");
            var builtinSettings = CloneSettings(builtinOutput);
            BundleGenerator.BuiltinPipeline.Build(_rules, builtinSettings);
            BuildAndSummarize(_rules, _settings);

            var manifest = ReadManifest(_outputPath, _settings.ManifestFileName);
            Assert.That(manifest.Bundles.Count, Is.EqualTo(2));
            var pattern = new Regex(@"^[0-9a-f]{32}_[0-9a-f]{32}\.ab$");
            foreach (var bundle in manifest.Bundles.Keys) {
                Assert.That(pattern.IsMatch(bundle), Is.True, $"Hash-appended bundle '{bundle}' must keep the *.ab shape.");
                Assert.That(File.Exists(Path.Combine(_outputPath, bundle)), Is.True, "The manifest must name the renamed file.");
            }

            var builtin = ReadManifest(builtinOutput, builtinSettings.ManifestFileName);
            Assert.That(builtin.Bundles.Keys.All(bundle => pattern.IsMatch(bundle)), Is.True,
                "Builtin is observed to use the same name_hash.ab shape.");
            Assert.That(Directory.GetFiles(_outputPath, "*.ab_*"), Is.Empty, "SBP's own name.ab_hash shape must not be used.");
            AssertLoadsText(manifest, assetPath);
        }

        /// <summary>
        ///     The appended hash follows content, not the asset path: an unchanged rebuild keeps every name and
        ///     an edited asset receives a new one while its path hash is untouched.
        /// </summary>
        [Test]
        public void Build_AppendHash_FollowsContentNotPath()
        {
            RequireSbp();
            var assetPath = CreateTextAsset("note.txt", "version-1");
            var otherPath = CreateTextAsset("other.txt", "stable");
            _rules.MainRules[0].SearchPath = _assetPath;
            _settings.AssetBundleBuildOptions = new BundleBuildSettings().AssetBundleBuildOptions |
                                               BuildAssetBundleOptions.AppendHashToAssetBundleName;

            BuildAndSummarize(_rules, _settings);
            var first = ReadManifest(_outputPath, _settings.ManifestFileName);
            File.WriteAllText(assetPath, "version-2");
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            BuildAndSummarize(_rules, _settings);
            var second = ReadManifest(_outputPath, _settings.ManifestFileName);

            Assert.That(second.Assets[otherPath], Is.EqualTo(first.Assets[otherPath]), "Unchanged content keeps its hash.");
            Assert.That(second.Assets[assetPath], Is.Not.EqualTo(first.Assets[assetPath]), "Edited content gets a new hash.");
            var firstStem = Path.GetFileNameWithoutExtension(first.Assets[assetPath]).Split('_')[0];
            Assert.That(Path.GetFileNameWithoutExtension(second.Assets[assetPath]).Split('_')[0], Is.EqualTo(firstStem),
                "The path-hash part of the name must not change with content.");
            var bundler = CreateAssetBundleBundler(second, _outputPath);
            try {
                var handle = bundler.LoadAsset<TextAsset>(assetPath);
                try {
                    Assert.That(handle.GetRawAsset().text, Is.EqualTo("version-2"));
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
        ///     UseContentHash and the obsolete fixed-behaviour bits neither change the result nor are ignored
        ///     silently: each build succeeds and produces the manifest of the default build.
        /// </summary>
        /// <param name="optionName">Name of the option under test.</param>
        [TestCase("UseContentHash")]
        [TestCase("IgnoreTypeTreeChanges")]
        [TestCase("CollectDependencies")]
        [TestCase("CompleteAssets")]
        [TestCase("DeterministicAssetBundle")]
        [TestCase("RecurseDependencies")]
        public void Build_FixedBehaviourOptions_KeepDefaultManifest(string optionName)
        {
            RequireSbp();
            CreateTextAsset("deps/leaf.txt", "leaf");
            CreateCompoundAsset("main/asset.asset", 1, "main", (1, "one"));
            _rules.MainRules[0].SearchPath = _assetPath;
            var defaults = CloneSettings(AllocateOutputPath("default"));
            var withOption = _settings;
            var option = (BuildAssetBundleOptions)Enum.Parse(typeof(BuildAssetBundleOptions), optionName);
            withOption.AssetBundleBuildOptions |= option;

            BundleGenerator.ScriptablePipeline.Build(_rules, defaults);
            var summary = BuildAndSummarize(_rules, withOption);

            Assert.That(summary.Bundles, Is.GreaterThanOrEqualTo(2));
            Assert.That(File.ReadAllText(Path.Combine(defaults.BundlePath, defaults.ManifestFileName)),
                Is.EqualTo(File.ReadAllText(Path.Combine(withOption.BundlePath, withOption.ManifestFileName))),
                $"'{optionName}' is documented as fixed behaviour and must not change the manifest.");
        }

        /// <summary>
        ///     Cache semantics are read from the work SBP actually did: an unchanged rebuild serializes and
        ///     archives nothing, a forced rebuild redoes everything, and IgnoreTypeTreeChanges leaves ordinary
        ///     cache reuse in place.
        /// </summary>
        [Test]
        public void Build_UnchangedInputReusesCache_AndForceRebuildRedoesWork()
        {
            RequireSbp();
            CreateCompoundAsset("compound/asset.asset", 3, "compound", (1, "one"));
            var textPath = CreateTextAsset();
            _rules.MainRules[0].SearchPath = _assetPath;
            _settings.AssetBundleBuildOptions = CompressionOptions(true, false);

            var cold = BuildAndSummarize(_rules, _settings);
            Assert.That(cold.DryRun, Is.False);
            Assert.That(cold.Bundles, Is.EqualTo(2));
            Assert.That(cold.Written, Is.EqualTo(2), "A cold build serializes every bundle.");
            Assert.That(cold.Archived, Is.EqualTo(2), "A cold build archives every bundle.");

            var warm = BuildAndSummarize(_rules, _settings);
            Assert.That(warm.Written, Is.EqualTo(0), "An unchanged input must reuse cached serialized files.");
            Assert.That(warm.Archived, Is.EqualTo(0), "An unchanged input must reuse cached archives.");
            Assert.That(warm.SerializedFromCache, Is.EqualTo(2));
            Assert.That(warm.ArchivedFromCache, Is.EqualTo(2));

            _settings.AssetBundleBuildOptions |= BuildAssetBundleOptions.IgnoreTypeTreeChanges;
            var ignoring = BuildAndSummarize(_rules, _settings);
            Assert.That(ignoring.Written, Is.EqualTo(0), "IgnoreTypeTreeChanges keeps ordinary unchanged-input reuse.");

            _settings.AssetBundleBuildOptions |= BuildAssetBundleOptions.ForceRebuildAssetBundle;
            var forced = BuildAndSummarize(_rules, _settings);
            Assert.That(forced.Written, Is.EqualTo(2), "ForceRebuildAssetBundle must serialize again.");
            Assert.That(forced.Archived, Is.EqualTo(2), "ForceRebuildAssetBundle must archive again.");

            AssertLoadsText(ReadManifest(_outputPath, _settings.ManifestFileName), textPath);
        }

        /// <summary>
        ///     Clean StrictMode controls pass, an error inside the build window fails them with that error
        ///     reported, and the following clean build proves no state leaked.
        /// </summary>
        [Test]
        public void Build_StrictMode_FailsOnBuildWindowError_ThenRecovers()
        {
            RequireSbp();
            var compoundPath = CreateCompoundAsset("compound/asset.asset", 3, "compound", (1, "one"));
            _settings.AssetBundleBuildOptions = new BundleBuildSettings().AssetBundleBuildOptions;

            Assert.DoesNotThrow(() => BuildAndSummarize(_rules, _settings), "The clean control must pass.");

            // The serialized file is cached, so the asset is forced through serialization again to raise the error.
            SetInjectedError(compoundPath, true);
            _settings.AssetBundleBuildOptions |= BuildAssetBundleOptions.ForceRebuildAssetBundle;
            // SBP serializes the asset more than once per build, so every raised error is the injected one.
            LogAssert.ignoreFailingMessages = true;
            BundleException error;
            try {
                error = Assert.Throws<BundleException>(() => BuildAndSummarize(_rules, _settings));
            }
            finally {
                LogAssert.ignoreFailingMessages = false;
            }

            StringAssert.Contains("StrictMode", error.Message);
            StringAssert.Contains(CompoundAsset.InjectedMessage, error.Message);

            SetInjectedError(compoundPath, false);
            var clean = BuildAndSummarize(_rules, _settings);
            Assert.That(clean.Written, Is.EqualTo(1), "The recovery build serializes the asset again.");
            var manifest = ReadManifest(_outputPath, _settings.ManifestFileName);
            var bundler = CreateAssetBundleBundler(manifest, _outputPath);
            try {
                var handle = bundler.LoadAsset<CompoundAsset>(compoundPath);
                try {
                    Assert.That(handle.GetRawAsset().number, Is.EqualTo(3));
                }
                finally {
                    handle.Unload();
                }
            }
            finally {
                bundler.Destroy();
            }
        }

        /// <summary>Without StrictMode a logged error is reported as a warning and the build still publishes.</summary>
        [Test]
        public void Build_Permissive_ContinuesAfterBuildWindowError()
        {
            RequireSbp();
            var compoundPath = CreateCompoundAsset("compound/asset.asset", 3, "compound", (1, "one"));
            _settings.AssetBundleBuildOptions = new BundleBuildSettings().AssetBundleBuildOptions &
                                               ~BuildAssetBundleOptions.StrictMode;
            SetInjectedError(compoundPath, true);

            // SBP serializes the asset more than once per build, so every raised error is the injected one.
            LogAssert.ignoreFailingMessages = true;
            SbpBuildSummary summary;
            try {
                summary = BuildAndSummarize(_rules, _settings);
            }
            finally {
                LogAssert.ignoreFailingMessages = false;
            }

            Assert.That(summary.Bundles, Is.EqualTo(1));
            Assert.That(File.Exists(Path.Combine(_outputPath, _settings.ManifestFileName)), Is.True);
        }

        /// <summary>An error logged outside the build window never counts against the next build.</summary>
        [Test]
        public void Build_ErrorOutsideBuildWindow_DoesNotAffectBuild()
        {
            RequireSbp();
            CreateTextAsset();
            _settings.AssetBundleBuildOptions = new BundleBuildSettings().AssetBundleBuildOptions;

            LogAssert.Expect(LogType.Error, new Regex("VFRAME_BUNDLER_UNRELATED: outside the build window"));
            Debug.LogError("VFRAME_BUNDLER_UNRELATED: outside the build window");
            var summary = BuildAndSummarize(_rules, _settings);
            Assert.That(summary.Bundles, Is.EqualTo(1));
        }

        /// <summary>Fatal failures stay fatal without StrictMode: unsaved scenes stop SBP in any mode.</summary>
        [Test]
        public void Build_UnsavedScenes_FailEvenWithoutStrictMode()
        {
            RequireSbp();
            CreateTextAsset();
            CreatePriorOutput();
            _settings.AssetBundleBuildOptions = new BundleBuildSettings().AssetBundleBuildOptions &
                                               ~BuildAssetBundleOptions.StrictMode;
            var setup = EditorSceneManager.GetSceneManagerSetup();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSceneManager.MarkSceneDirty(scene);
            try {
                Assert.That(scene.isDirty, Is.True, "The fixture must leave a scene modified.");
                var error = Assert.Throws<BundleException>(() => BuildAndSummarize(_rules, _settings));
                StringAssert.Contains("save", error.Message.ToLowerInvariant());
                AssertOutputUnchanged(true);
            }
            finally {
                RestoreScenes(setup);
            }
        }

        /// <summary>
        ///     StripUnatlasedSpriteCopies and an undefined bit are rejected before any work, so a previous
        ///     build in the output directory stays untouched.
        /// </summary>
        /// <param name="optionName">
        ///     "StripUnatlasedSpriteCopies" for the approved rejection or "Undefined" for an undefined bit.
        /// </param>
        [TestCase("StripUnatlasedSpriteCopies")]
        [TestCase("Undefined")]
        public void Build_UnsupportedOptions_AreRejectedBeforeWork(string optionName)
        {
            RequireSbp();
            CreateTextAsset();
            CreatePriorOutput();
            _settings.AssetBundleBuildOptions |= optionName == "Undefined"
                ? (BuildAssetBundleOptions)(1 << 29)
                : (BuildAssetBundleOptions)Enum.Parse(typeof(BuildAssetBundleOptions), optionName);

            var error = Assert.Throws<BundleException>(() => BundleGenerator.ScriptablePipeline.Build(_rules, _settings));
            StringAssert.Contains("does not support", error.Message);
            StringAssert.Contains("No output was changed", error.Message);
            AssertOutputUnchanged(true);
        }

        /// <summary>
        ///     DryRunBuild selects a dry run exactly like the settings switch does, with the same manifest
        ///     as a full build.
        /// </summary>
        [Test]
        public void Build_DryRunBuildBit_MatchesSettingsSwitch()
        {
            RequireSbp();
            CreateCompoundAsset("compound/asset.asset", 3, "compound", (1, "one"));
            _rules.MainRules[0].SearchPath = _assetPath;
            _settings.AssetBundleBuildOptions |= BuildAssetBundleOptions.DryRunBuild;
            BundleGenerator.ScriptablePipeline.Build(_rules, _settings);
            var byBit = File.ReadAllText(Path.Combine(_outputPath, _settings.ManifestFileName));

            var bySwitch = CloneSettings(AllocateOutputPath("switch"));
            bySwitch.DryRun = true;
            var lines = CaptureLogs(() => BundleGenerator.ScriptablePipeline.Build(_rules, bySwitch), "SBP ");
            Assert.That(SbpBuildSummary.Parse(lines[0]).DryRun, Is.True);
            Assert.That(File.ReadAllText(Path.Combine(bySwitch.BundlePath, bySwitch.ManifestFileName)), Is.EqualTo(byBit));
            Assert.That(Directory.GetFiles(_outputPath, "*.ab", SearchOption.AllDirectories), Is.Empty);
        }

        private static BuildAssetBundleOptions CompressionOptions(bool uncompressed, bool chunked)
        {
            var options = new BundleBuildSettings().AssetBundleBuildOptions
                           & ~BuildAssetBundleOptions.ChunkBasedCompression;
            if (uncompressed) {
                options |= BuildAssetBundleOptions.UncompressedAssetBundle;
            }

            if (chunked) {
                options |= BuildAssetBundleOptions.ChunkBasedCompression;
            }

            return options;
        }

        /// <summary>Tries to open one built bundle in the Editor and reports whether that succeeded.</summary>
        private static bool LoadsWithoutTypeTree(string outputPath, BundleBuildSettings settings, string assetPath)
        {
            var manifest = ReadManifest(outputPath, settings.ManifestFileName);
            var bundle = AssetBundle.LoadFromFile(Path.GetFullPath(Path.Combine(outputPath, manifest.Assets[assetPath])));
            if (bundle == null) {
                return false;
            }

            bundle.Unload(true);
            return true;
        }

        private static ArchiveHeader Header(string outputPath, BundleBuildSettings settings, string assetPath)
        {
            var manifest = ReadManifest(outputPath, settings.ManifestFileName);
            return ArchiveHeader.Read(Path.Combine(outputPath, manifest.Assets[assetPath]));
        }

        private void AssertLoadsText(BundlerManifest manifest, string assetPath)
        {
            var bundler = CreateAssetBundleBundler(manifest, _outputPath);
            try {
                var handle = bundler.LoadAsset<TextAsset>(assetPath);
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
    }
}
