// ------------------------------------------------------------
//         File: BundleBuildTestBase.cs
//        Brief: Owns isolated inputs, output and import helpers for public pipeline tests.
//
//       Author: VyronLee, lwz_jz@hotmail.com
//
//     Modified: 2026-10-19 20:07:29
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using vFrame.Bundler.Editor;

namespace vFrame.Bundler.Tests.EditMode
{
    /// <summary>Owns isolated assets, output and rules shared by public build-pipeline tests.</summary>
    public abstract class BundleBuildTestBase
    {
        private readonly List<string> _extraOutputPaths = new List<string>();

        /// <summary>Project-relative input directory owned by the current test.</summary>
        protected string _assetPath;
        /// <summary>Build output directory owned by the current test.</summary>
        protected string _outputPath;
        /// <summary>Caller-owned collection and grouping rules.</summary>
        protected BundleBuildRules _rules;
        /// <summary>Caller-owned build settings.</summary>
        protected BundleBuildSettings _settings;

        /// <summary>Independent expected text used by the concrete pipeline fixture.</summary>
        protected abstract string AssetContents { get; }

        /// <summary>Checks the registered SBP package independently of the implementation under test.</summary>
        protected static bool HasSbp => TestAssetFactory.HasSbp;

        /// <summary>Creates input and settings without creating any build output.</summary>
        [SetUp]
        public void SetUp()
        {
            _extraOutputPaths.Clear();
            var name = "BundlerBuildTests_" + Guid.NewGuid().ToString("N");
            _assetPath = "Assets/" + name;
            _outputPath = TestAssetFactory.TestOutputRoot + "/" + name;
            AssetDatabase.CreateFolder("Assets", name);
            _rules = new BundleBuildRules();
            _rules.MainRules.Add(new MainBundleRule {
                PackType = nameof(PackType.PackBySingleFile),
                SearchPath = _assetPath
            });
            _settings = new BundleBuildSettings { BundlePath = _outputPath };
        }

        /// <summary>Removes only this test's assets and output, even when asset cleanup fails.</summary>
        [TearDown]
        public void TearDown()
        {
            try {
                AssetDatabase.DeleteAsset(_assetPath);
            }
            finally {
                AssetBundle.UnloadAllAssetBundles(true);
                DeleteDirectoryIfExists(_outputPath);
                foreach (var path in _extraOutputPaths) {
                    DeleteDirectoryIfExists(path);
                }

                _extraOutputPaths.Clear();
            }
        }

        /// <summary>Allocates an additional isolated output directory cleaned automatically in TearDown.</summary>
        /// <param name="suffix">Descriptive directory suffix.</param>
        /// <returns>Project-relative path below the test output root that does not yet exist.</returns>
        protected string AllocateOutputPath(string suffix)
        {
            var path = _outputPath + "_" + suffix;
            _extraOutputPaths.Add(path);
            return path;
        }

        /// <summary>Makes the SBP package-state boundary visible in test results.</summary>
        protected static void RequireSbp()
        {
            if (!HasSbp) Assert.Ignore("SBP integration case requires the fresh project with SBP 1.20.1.");
            var pipelineType = Type.GetType(
                "vFrame.Bundler.SBP.Editor.SbpPipeline, vFrame.Bundler.SBP.Editor", false);
            Assert.That(pipelineType, Is.Not.Null,
                "SBP is installed; a missing pipeline implementation must fail, not skip integration tests.");
        }

        /// <summary>Ensures a nested folder relative to <see cref="_assetPath"/> exists in AssetDatabase.</summary>
        /// <param name="relativeFolder">Forward-slash relative path under the test's asset root.</param>
        /// <returns>Full project-relative folder path.</returns>
        protected string EnsureFolder(string relativeFolder)
        {
            var full = _assetPath + "/" + relativeFolder;
            TestAssetFactory.CreateFolders(full);
            return full;
        }

        /// <summary>Imports the fixture's text synchronously.</summary>
        /// <returns>The project-relative asset path listed in the generated manifest.</returns>
        protected string CreateTextAsset()
        {
            return CreateTextAsset("sample.txt", AssetContents);
        }

        /// <summary>Creates and imports a text asset at a path relative to the test root.</summary>
        /// <param name="relativePath">Relative file path under <see cref="_assetPath"/>.</param>
        /// <param name="contents">Exact text content written to disk.</param>
        /// <returns>Project-relative asset path.</returns>
        protected string CreateTextAsset(string relativePath, string contents)
        {
            return TestAssetFactory.CreateText(_assetPath, relativePath, contents);
        }

        /// <summary>Creates and imports a readable PNG texture filled with a solid color.</summary>
        /// <param name="relativePath">Relative .png path under <see cref="_assetPath"/>.</param>
        /// <param name="fill">Exact solid pixel color written to the texture.</param>
        /// <param name="size">Width and height in pixels.</param>
        /// <returns>Project-relative asset path.</returns>
        protected string CreateTextureAsset(string relativePath, Color32 fill, int size = 4)
        {
            return TestAssetFactory.CreateTexture(_assetPath, relativePath, fill, size);
        }

        /// <summary>Creates and imports a texture holding one named 4x4 sprite per entry, side by side.</summary>
        /// <param name="relativePath">Relative .png path under <see cref="_assetPath"/>.</param>
        /// <param name="spriteNames">Names of the sprites to carve out, left to right.</param>
        /// <returns>Project-relative asset path.</returns>
        protected string CreateSpriteSheetAsset(string relativePath, params string[] spriteNames)
        {
            return TestAssetFactory.CreateSpriteSheet(_assetPath, relativePath, spriteNames);
        }

        /// <summary>Creates and imports a Material asset referencing an optional texture.</summary>
        /// <param name="relativePath">Relative .mat path under <see cref="_assetPath"/>.</param>
        /// <param name="shader">Shader assigned to the material.</param>
        /// <param name="color">Main color property stored on the material.</param>
        /// <param name="mainTexture">Optional main texture reference.</param>
        /// <returns>Project-relative asset path.</returns>
        protected string CreateMaterialAsset(string relativePath, Shader shader, Color color, Texture mainTexture = null)
        {
            return TestAssetFactory.CreateMaterial(_assetPath, relativePath, shader, color, mainTexture as Texture2D);
        }

        /// <summary>Creates and imports the shader fixture.</summary>
        /// <param name="relativePath">Relative .shader path under <see cref="_assetPath"/>.</param>
        /// <returns>Project-relative asset path.</returns>
        protected string CreateShaderAsset(string relativePath)
        {
            return TestAssetFactory.CreateShader(_assetPath, relativePath);
        }

        /// <summary>Creates and imports a prefab with a MeshRenderer bound to the supplied material.</summary>
        /// <param name="relativePath">Relative .prefab path under <see cref="_assetPath"/>.</param>
        /// <param name="material">Material assigned to the prefab's MeshRenderer.</param>
        /// <returns>Project-relative asset path.</returns>
        protected string CreatePrefabWithMaterial(string relativePath, Material material)
        {
            return TestAssetFactory.CreatePrefabWithMaterial(_assetPath, relativePath, material);
        }

        /// <summary>Creates and imports a prefab made of a root and one child GameObject.</summary>
        /// <param name="relativePath">Relative .prefab path under <see cref="_assetPath"/>.</param>
        /// <param name="childName">Name of the child GameObject.</param>
        /// <returns>Project-relative asset path.</returns>
        protected string CreatePrefabHierarchy(string relativePath, string childName)
        {
            return TestAssetFactory.CreatePrefabHierarchy(_assetPath, relativePath, childName);
        }

        /// <summary>
        ///     Creates a compound asset: a main asset that references its first sub-asset stored in the same file.
        /// </summary>
        /// <param name="relativePath">Relative .asset path under <see cref="_assetPath"/>.</param>
        /// <param name="number">Integer payload of the main asset.</param>
        /// <param name="label">Text payload of the main asset.</param>
        /// <param name="subAssets">Id and label of every sub-asset stored in the same file.</param>
        /// <returns>Project-relative asset path.</returns>
        protected string CreateCompoundAsset(string relativePath, int number, string label,
            params (int Id, string Label)[] subAssets)
        {
            return TestAssetFactory.CreateCompound(_assetPath, relativePath, number, label, subAssets);
        }

        /// <summary>Loads one sub-asset of a compound asset by its id.</summary>
        /// <param name="assetPath">Project-relative path of the compound asset.</param>
        /// <param name="id">Id of the sub-asset to find.</param>
        /// <returns>The matching sub-asset.</returns>
        protected static vFrame.Bundler.Tests.Fixtures.SubAsset LoadSubAsset(string assetPath, int id)
        {
            return TestAssetFactory.FindSubAsset(assetPath, id);
        }

        /// <summary>
        ///     Switches the injected serialization error of a compound asset without saving, so the error is
        ///     first raised by the next build that serializes the asset.
        /// </summary>
        /// <param name="assetPath">Project-relative path of the compound asset.</param>
        /// <param name="enabled">Whether serialization logs an error.</param>
        protected static void SetInjectedError(string assetPath, bool enabled)
        {
            TestAssetFactory.SetInjectedError(assetPath, enabled);
        }

        /// <summary>Saves a new scene as an asset and restores the scenes that were open before.</summary>
        /// <param name="relativePath">Relative .unity path under <see cref="_assetPath"/>.</param>
        /// <param name="populate">Function filling the scene; new GameObjects land in it.</param>
        /// <returns>Project-relative asset path.</returns>
        protected string CreateSceneAsset(string relativePath, Action<UnityEngine.SceneManagement.Scene> populate)
        {
            return TestAssetFactory.CreateScene(_assetPath, relativePath, populate);
        }

        /// <summary>Reopens the scenes recorded by <see cref="EditorSceneManager.GetSceneManagerSetup" />.</summary>
        /// <param name="setup">Recorded scene setup; an empty record reopens one empty scene.</param>
        protected static void RestoreScenes(SceneSetup[] setup)
        {
            TestAssetFactory.RestoreScenes(setup);
        }

        /// <summary>Creates independent previous manifest and bundle sentinels in the output directory.</summary>
        protected void CreatePriorOutput()
        {
            Directory.CreateDirectory(_outputPath);
            File.WriteAllText(Path.Combine(_outputPath, _settings.ManifestFileName), "previous manifest");
            File.WriteAllText(Path.Combine(_outputPath, "previous.ab"), "previous bundle");
        }

        /// <summary>Checks the exact previous sentinel files or the absence of output.</summary>
        /// <param name="priorOutput">Whether prior sentinel files are expected.</param>
        protected void AssertOutputUnchanged(bool priorOutput)
        {
            if (!priorOutput) {
                Assert.That(Directory.Exists(_outputPath), Is.False);
                return;
            }

            Assert.That(File.ReadAllText(Path.Combine(_outputPath, _settings.ManifestFileName)), Is.EqualTo("previous manifest"));
            Assert.That(File.ReadAllText(Path.Combine(_outputPath, "previous.ab")), Is.EqualTo("previous bundle"));
            Assert.That(Directory.GetFiles(_outputPath, "*", SearchOption.AllDirectories), Has.Length.EqualTo(2));
        }

        /// <summary>Reads and deserializes a generated Bundler JSON manifest.</summary>
        /// <param name="outputPath">Build output directory.</param>
        /// <param name="manifestFileName">Configured manifest file name.</param>
        /// <returns>Deserialized manifest.</returns>
        protected static BundlerManifest ReadManifest(string outputPath, string manifestFileName)
        {
            var json = File.ReadAllText(Path.Combine(outputPath, manifestFileName));
            return BundlerManifest.FromJson(json);
        }

        /// <summary>Creates an AssetBundle-mode IBundler pointing at the supplied output folder.</summary>
        /// <param name="manifest">Deserialized manifest to load from.</param>
        /// <param name="outputPath">Directory containing the built bundles.</param>
        /// <returns>Initialized IBundler with profiler disabled.</returns>
        protected static IBundler CreateAssetBundleBundler(BundlerManifest manifest, string outputPath)
        {
            return new Bundler(manifest, new BundlerOptions {
                Mode = BundlerMode.AssetBundle,
                SearchPaths = new[] { outputPath },
                ListenAddress = null,
                EnableProfiler = false
            });
        }

        /// <summary>Drives an async asset handle through Update-before-Collect and resolves its loaded asset.</summary>
        /// <typeparam name="T">Loaded asset type.</typeparam>
        /// <param name="bundler">Active bundler instance.</param>
        /// <param name="handle">Async asset handle started by <paramref name="bundler"/>.</param>
        /// <returns>The resolved raw asset once the async loader finishes.</returns>
        protected static T ResolveAsync<T>(IBundler bundler, AssetAsync<T> handle) where T : UnityEngine.Object
        {
            bundler.Update();
            bundler.Collect();
            var raw = handle.GetRawAsset();
            bundler.Update();
            bundler.Collect();
            Assert.That(handle.IsDone, Is.True, "Async Bundler load must reach IsDone.");
            return raw;
        }

        /// <summary>Drives an async sub-asset handle through Update-before-Collect and resolves all its assets.</summary>
        /// <typeparam name="T">Loaded asset type.</typeparam>
        /// <param name="bundler">Active bundler instance.</param>
        /// <param name="handle">Async sub-asset handle started by <paramref name="bundler"/>.</param>
        /// <returns>All resolved raw assets of the requested type once the async loader finishes.</returns>
        protected static T[] ResolveAsyncAll<T>(IBundler bundler, AssetAsync<T> handle) where T : UnityEngine.Object
        {
            bundler.Update();
            bundler.Collect();
            var raw = handle.GetAllRawAssets();
            bundler.Update();
            bundler.Collect();
            Assert.That(handle.IsDone, Is.True, "Async Bundler load must reach IsDone.");
            return raw.OfType<T>().ToArray();
        }

        /// <summary>Drives an untyped async sub-asset handle through Update-before-Collect and resolves all its assets.</summary>
        /// <param name="bundler">Active bundler instance.</param>
        /// <param name="handle">Async sub-asset handle started by <paramref name="bundler"/>.</param>
        /// <returns>All resolved raw assets once the async loader finishes.</returns>
        protected static UnityEngine.Object[] ResolveAsyncAll(IBundler bundler, AssetAsync handle)
        {
            bundler.Update();
            bundler.Collect();
            var raw = handle.GetAllRawAssets();
            bundler.Update();
            bundler.Collect();
            Assert.That(handle.IsDone, Is.True, "Async Bundler load must reach IsDone.");
            return raw;
        }

        /// <summary>Runs several Update-before-Collect frames so cascading loader references settle.</summary>
        /// <param name="bundler">Active bundler instance.</param>
        /// <param name="frames">Number of Update-then-Collect cycles to drive.</param>
        protected static void PumpCollectCycles(IBundler bundler, int frames = 4)
        {
            for (var i = 0; i < frames; i++) {
                bundler.Update();
                bundler.Collect();
            }
        }

        /// <summary>Asserts exact equality of asset-to-bundle and transitive bundle-dependency maps.</summary>
        /// <param name="expected">Reference manifest (e.g. BuiltinPipeline output).</param>
        /// <param name="actual">Manifest under test.</param>
        protected static void AssertManifestsEquivalent(BundlerManifest expected, BundlerManifest actual)
        {
            Assert.That(actual.Assets, Is.EquivalentTo(expected.Assets), "Manifest Assets table mismatch.");
            Assert.That(actual.Bundles.Keys, Is.EquivalentTo(expected.Bundles.Keys), "Manifest Bundles keys mismatch.");
            foreach (var pair in expected.Bundles) {
                var expectedDeps = pair.Value.Values.OrderBy(v => v, StringComparer.Ordinal).ToArray();
                var actualDeps = actual.Bundles[pair.Key].Values.OrderBy(v => v, StringComparer.Ordinal).ToArray();
                Assert.That(actualDeps, Is.EqualTo(expectedDeps),
                    $"Transitive dependency mismatch for bundle '{pair.Key}'.");
            }
        }

        /// <summary>Collects the log lines with the given prefix emitted while an action runs.</summary>
        /// <param name="action">Action to run, typically a build.</param>
        /// <param name="prefix">Prefix of the lines to collect.</param>
        /// <returns>Matching lines in emission order.</returns>
        protected static List<string> CaptureLogs(Action action, string prefix)
        {
            var lines = new List<string>();
            Application.LogCallback capture = (message, stack, type) => {
                if (message.StartsWith(prefix, StringComparison.Ordinal)) {
                    lines.Add(message);
                }
            };
            Application.logMessageReceived += capture;
            try {
                action();
            }
            finally {
                Application.logMessageReceived -= capture;
            }

            return lines;
        }

        /// <summary>Loads one built bundle from disk and unloads it again after <paramref name="probe"/> ran.</summary>
        /// <param name="outputPath">Build output directory.</param>
        /// <param name="bundlePath">Bundle path from the manifest.</param>
        /// <param name="probe">Function reading raw data from the loaded bundle.</param>
        protected static void WithRawBundle(string outputPath, string bundlePath, Action<AssetBundle> probe)
        {
            var bundle = AssetBundle.LoadFromFile(Path.GetFullPath(Path.Combine(outputPath, bundlePath)));
            Assert.That(bundle, Is.Not.Null, $"Bundle '{bundlePath}' must load from '{outputPath}'.");
            try {
                probe(bundle);
            }
            finally {
                bundle.Unload(true);
            }
        }

        /// <summary>Runs one ScriptablePipeline build and parses the work summary it logs.</summary>
        /// <param name="rules">Rules to build with.</param>
        /// <param name="settings">Settings to build with.</param>
        /// <returns>The summary of the single build.</returns>
        protected static SbpBuildSummary BuildAndSummarize(BundleBuildRules rules, BundleBuildSettings settings)
        {
            var lines = CaptureLogs(() => BundleGenerator.ScriptablePipeline.Build(rules, settings),
                SbpBuildSummary.LogPrefix);
            Assert.That(lines, Has.Count.EqualTo(1), "Exactly one SBP summary must be logged per build.");
            return SbpBuildSummary.Parse(lines[0]);
        }

        /// <summary>Copies the test settings into independent settings for another output directory.</summary>
        /// <param name="outputPath">Output directory of the copied settings.</param>
        /// <returns>Settings equal to <see cref="_settings"/> except for the output directory.</returns>
        protected BundleBuildSettings CloneSettings(string outputPath)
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

        /// <summary>Reads the default build options with the two file-name switches applied or cleared.</summary>
        /// <param name="disableByFileName">Whether to set DisableLoadAssetByFileName.</param>
        /// <param name="disableByFileNameWithExtension">Whether to set DisableLoadAssetByFileNameWithExtension.</param>
        /// <returns>Default options with only the two switches changed.</returns>
        protected static BuildAssetBundleOptions FileNameOptions(bool disableByFileName,
            bool disableByFileNameWithExtension)
        {
            var options = new BundleBuildSettings().AssetBundleBuildOptions
                           & ~BuildAssetBundleOptions.DisableLoadAssetByFileName
                           & ~BuildAssetBundleOptions.DisableLoadAssetByFileNameWithExtension;
            if (disableByFileName) {
                options |= BuildAssetBundleOptions.DisableLoadAssetByFileName;
            }

            if (disableByFileNameWithExtension) {
                options |= BuildAssetBundleOptions.DisableLoadAssetByFileNameWithExtension;
            }

            return options;
        }

        /// <summary>Creates rules that pack every asset below a folder into its own bundle.</summary>
        /// <param name="folder">Project-relative folder to search.</param>
        /// <returns>Rules with one PackBySingleFile main rule.</returns>
        protected static BundleBuildRules SingleFileRules(string folder)
        {
            var rules = new BundleBuildRules();
            rules.MainRules.Add(new MainBundleRule {
                PackType = nameof(PackType.PackBySingleFile),
                SearchPath = folder
            });
            return rules;
        }

        private static void DeleteDirectoryIfExists(string path)
        {
            if (Directory.Exists(path)) {
                Directory.Delete(path, true);
            }
        }
    }
}
