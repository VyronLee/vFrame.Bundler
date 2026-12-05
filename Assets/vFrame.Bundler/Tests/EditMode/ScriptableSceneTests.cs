// ------------------------------------------------------------
//         File: ScriptableSceneTests.cs
//        Brief: Verifies scene bundle naming, shader separation and real material loading under SBP.
//       Author: VyronLee, lwz_jz@hotmail.com
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using vFrame.Bundler.Editor;
using vFrame.Bundler.Tests.Fixtures;

namespace vFrame.Bundler.Tests.EditMode
{
    /// <summary>
    ///     Validates the build side of #113: scene bundle naming and dependencies, shader separation and the
    ///     materials loaded through Bundler. Scene loading itself runs in PlayMode.
    /// </summary>
    [TestFixture]
    public class ScriptableSceneTests : BundleBuildTestBase
    {
        /// <inheritdoc />
        protected override string AssetContents => "sbp-scene-contract";

        private const string ShaderBundle = "shaders/my_shaders.bundle";

        /// <summary>
        ///     Scene bundles follow the scene formatter and carry the full dependency closure; the shader goes
        ///     to the configured shared bundle or stays with its own, matching Builtin in both cases.
        /// </summary>
        /// <param name="separateShaders">Whether shaders are split into the shared shader bundle.</param>
        [TestCase(true)]
        [TestCase(false)]
        public void Build_SceneNamingAndDependencies_MatchBuiltin(bool separateShaders)
        {
            RequireSbp();
            var assets = TestAssetFactory.CreateSceneShaderFixture(_assetPath);
            _rules = SingleFileRules(_assetPath);
            _settings.HashAssetBundlePath = false;
            _settings.SeparateShaderBundle = separateShaders;
            _settings.SceneBundleFormatter = "scenes/{0}.unity.bundle";
            _settings.SeparatedShaderBundlePath = ShaderBundle;

            var builtinSettings = CloneSettings(AllocateOutputPath("builtin"));
            BundleGenerator.BuiltinPipeline.Build(_rules, builtinSettings);
            var summary = BuildAndSummarize(_rules, _settings);

            var manifest = ReadManifest(_outputPath, _settings.ManifestFileName);
            AssertManifestsEquivalent(ReadManifest(builtinSettings.BundlePath, builtinSettings.ManifestFileName), manifest);
            Assert.That(summary.Bundles, Is.EqualTo(manifest.Bundles.Count));

            var sceneBundle = manifest.Assets[assets.AlphaScene];
            Assert.That(sceneBundle, Is.EqualTo("scenes/" + assets.AlphaScene.ToLowerInvariant() + ".unity.bundle"));
            Assert.That(manifest.Assets[assets.BetaScene],
                Is.EqualTo("scenes/" + assets.BetaScene.ToLowerInvariant() + ".unity.bundle"));
            foreach (var bundle in manifest.Bundles.Keys) {
                Assert.That(File.Exists(Path.Combine(_outputPath, bundle)), Is.True, $"Bundle '{bundle}' must exist.");
            }

            // Every fixture asset is a main asset of its own bundle, so the closure has three levels:
            // scene -> material -> texture, plus the shader bundle.
            var materialBundle = manifest.Assets[assets.Material];
            var textureBundle = manifest.Assets[assets.Texture];
            Assert.That(new[] { sceneBundle, materialBundle, textureBundle }.Distinct().Count(), Is.EqualTo(3));
            if (separateShaders) {
                Assert.That(manifest.Bundles.ContainsKey(ShaderBundle), Is.True,
                    "The configured shader bundle path must be honored.");
                Assert.That(manifest.Bundles[materialBundle].Values, Is.EquivalentTo(new[] { ShaderBundle, textureBundle }));
                Assert.That(manifest.Bundles[sceneBundle].Values,
                    Is.EquivalentTo(new[] { ShaderBundle, materialBundle, textureBundle }),
                    "Scene bundles must carry the full closure, not only their direct dependency.");
            }
            else {
                Assert.That(manifest.Bundles.ContainsKey(ShaderBundle), Is.False);
                var ownShaderBundle = manifest.Assets[assets.Shader];
                Assert.That(manifest.Bundles[materialBundle].Values, Is.EquivalentTo(new[] { ownShaderBundle, textureBundle }),
                    "Without separation the material depends on the shader's own bundle.");
                Assert.That(manifest.Bundles[sceneBundle].Values,
                    Is.EquivalentTo(new[] { ownShaderBundle, materialBundle, textureBundle }));
            }

            WithRawBundle(_outputPath, sceneBundle, bundle =>
                Assert.That(bundle.isStreamedSceneAssetBundle, Is.True, "Scene bundles must be marked as streamed scenes."));
        }

        /// <summary>
        ///     Materials loaded through Bundler keep their shader, color and texture, for both backends and
        ///     both shader settings. Scene bundles open as streamed-scene archives.
        /// </summary>
        /// <param name="scriptable">Whether to build with SBP; false validates the Builtin reference.</param>
        /// <param name="separateShaders">Whether shaders are split into the shared shader bundle.</param>
        [TestCase(false, true)]
        [TestCase(true, true)]
        [TestCase(false, false)]
        [TestCase(true, false)]
        public void Build_ScenesAndShaders_LoadRealMaterialsThroughBundler(bool scriptable, bool separateShaders)
        {
            if (scriptable) {
                RequireSbp();
            }

            var assets = TestAssetFactory.CreateSceneShaderFixture(_assetPath);
            _rules = SingleFileRules(_assetPath);
            _settings.SeparateShaderBundle = separateShaders;
            if (scriptable) {
                BundleGenerator.ScriptablePipeline.Build(_rules, _settings);
            }
            else {
                BundleGenerator.BuiltinPipeline.Build(_rules, _settings);
            }

            var manifest = ReadManifest(_outputPath, _settings.ManifestFileName);
            IBundler bundler = CreateAssetBundleBundler(manifest, _outputPath);
            try {
                var materialHandle = bundler.LoadAsset<Material>(assets.Material);
                var prefabHandle = bundler.LoadAsset<GameObject>(assets.PrefabA);
                var shaderHandle = bundler.LoadAsset<Shader>(assets.Shader);
                try {
                    var material = materialHandle.GetRawAsset();
                    Assert.That(material, Is.Not.Null);
                    Assert.That(material.shader.name, Is.EqualTo(SceneShaderFixtureValues.ShaderName));
                    Assert.That((Color32)material.GetColor("_Color"), Is.EqualTo(SceneShaderFixtureValues.SharedMaterialColor));
                    Assert.That(ShaderUtil.ShaderHasError(material.shader), Is.False, "The shader must compile.");
                    Assert.That(material.shader, Is.SameAs(shaderHandle.GetRawAsset()),
                        "A material must use the shader instance of its bundle.");
                    var texture = material.mainTexture as Texture2D;
                    Assert.That(texture, Is.Not.Null);
                    Assert.That(texture.GetPixels32()[0], Is.EqualTo(SceneShaderFixtureValues.SharedTextureColor));

                    var rendered = prefabHandle.GetRawAsset().GetComponent<MeshRenderer>().sharedMaterial;
                    Assert.That(rendered, Is.SameAs(material), "Prefabs must share the material instance.");
                    Assert.That(rendered.shader.name, Is.EqualTo(SceneShaderFixtureValues.ShaderName));
                }
                finally {
                    materialHandle.Unload();
                    prefabHandle.Unload();
                    shaderHandle.Unload();
                }

                PumpCollectCycles(bundler);
            }
            finally {
                bundler.Destroy();
            }

            WithRawBundle(_outputPath, manifest.Assets[assets.AlphaScene], bundle => {
                Assert.That(bundle.isStreamedSceneAssetBundle, Is.True);
                Assert.That(bundle.GetAllScenePaths(), Does.Contain(assets.AlphaScene));
            });
        }
    }
}
