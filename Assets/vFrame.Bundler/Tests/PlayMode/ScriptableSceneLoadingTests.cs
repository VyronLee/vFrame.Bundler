// ------------------------------------------------------------
//         File: ScriptableSceneLoadingTests.cs
//        Brief: PlayMode scene loading through Bundler from Builtin and SBP bundles.
//       Author: VyronLee, lwz_jz@hotmail.com
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using vFrame.Bundler.Tests.Fixtures;

namespace vFrame.Bundler.Tests.PlayMode
{
    /// <summary>
    ///     Builds the scene bundles before the Editor enters PlayMode. PlayMode tests cannot reference Editor
    ///     assemblies, so they reach the Editor-side fixture class by name.
    /// </summary>
    public sealed class SceneBundlePrebuild : IPrebuildSetup
    {
        /// <summary>Builds every variant of the scene and shader fixture.</summary>
        public void Setup()
        {
            EditorFixture.Call("BuildAll");
        }
    }

    /// <summary>
    ///     Removes the fixture assets and build outputs after the PlayMode scene tests. PlayMode tests
    ///     cannot reference Editor assemblies, so it reaches the Editor-side fixture class by name.
    /// </summary>
    public sealed class SceneBundlePostbuildCleanup : IPostBuildCleanup
    {
        /// <summary>Removes the fixture assets and every build output.</summary>
        public void Cleanup()
        {
            EditorFixture.Call("Delete");
        }
    }

    /// <summary>
    ///     Validates the runtime half of #113: scenes built by the ScriptablePipeline load through Bundler
    ///     synchronously and asynchronously, in Single and Additive mode, and keep their shader, material and
    ///     texture references. Builtin bundles of the same fixture pass the same assertions.
    /// </summary>
    [PrebuildSetup(typeof(SceneBundlePrebuild))]
    [PostBuildCleanup(typeof(SceneBundlePostbuildCleanup))]
    [TestFixture]
    public class ScriptableSceneLoadingTests
    {
        private static readonly bool[] SeparatedShaders = { true, false };

        private IBundler _bundler;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return SceneTestSupport.UnloadFixtureScenes();
            _bundler?.Destroy();
            _bundler = null;
        }

        /// <summary>A synchronous Single load replaces the current scene with the bundle scene.</summary>
        /// <param name="scriptable">Whether to load bundles built with the ScriptablePipeline.</param>
        /// <param name="separateShaders">Whether shaders were split into the shared shader bundle.</param>
        [UnityTest]
        public IEnumerator LoadsSceneSingle_Synchronously([Values(true, false)] bool scriptable,
            [ValueSource(nameof(SeparatedShaders))] bool separateShaders)
        {
            SceneTestSupport.IgnoreWithoutSbp(scriptable);
            _bundler = SceneTestSupport.CreateBundler(scriptable, separateShaders);
            var scene = _bundler.LoadScene(EditorFixture.AlphaScene, LoadSceneMode.Single);
            // Unity performs even a synchronous load at the start of the next frame.
            yield return null;
            SceneTestSupport.AssertSceneLoaded(EditorFixture.AlphaScene, "alpha", separateShaders);
            Assert.That(SceneManager.sceneCount, Is.EqualTo(1), "A Single load replaces every other scene.");
            yield return SceneTestSupport.Unload(_bundler, scene);

            Assert.That(SceneManager.GetSceneByPath(EditorFixture.AlphaScene).IsValid(), Is.False,
                "Unloading must close the scene.");
        }

        /// <summary>An asynchronous Single load completes while Bundler is driven every frame.</summary>
        /// <param name="scriptable">Whether to load bundles built with the ScriptablePipeline.</param>
        /// <param name="separateShaders">Whether shaders were split into the shared shader bundle.</param>
        [UnityTest]
        public IEnumerator LoadsSceneSingle_Asynchronously([Values(true, false)] bool scriptable,
            [ValueSource(nameof(SeparatedShaders))] bool separateShaders)
        {
            SceneTestSupport.IgnoreWithoutSbp(scriptable);
            _bundler = SceneTestSupport.CreateBundler(scriptable, separateShaders);
            var scene = _bundler.LoadSceneAsync(EditorFixture.AlphaScene, LoadSceneMode.Single);
            yield return SceneTestSupport.DriveUntil(_bundler, () => scene.IsDone, "the asynchronous scene load");
            SceneTestSupport.AssertSceneLoaded(EditorFixture.AlphaScene, "alpha", separateShaders);
            yield return SceneTestSupport.Unload(_bundler, scene);

            Assert.That(SceneManager.GetSceneByPath(EditorFixture.AlphaScene).IsValid(), Is.False);
        }

        /// <summary>An additive load adds the second scene next to the first and unloads it alone.</summary>
        /// <param name="scriptable">Whether to load bundles built with the ScriptablePipeline.</param>
        /// <param name="separateShaders">Whether shaders were split into the shared shader bundle.</param>
        [UnityTest]
        public IEnumerator LoadsSecondSceneAdditively_AndUnloadsItAlone([Values(true, false)] bool scriptable,
            [ValueSource(nameof(SeparatedShaders))] bool separateShaders)
        {
            SceneTestSupport.IgnoreWithoutSbp(scriptable);
            _bundler = SceneTestSupport.CreateBundler(scriptable, separateShaders);
            var alpha = _bundler.LoadScene(EditorFixture.AlphaScene, LoadSceneMode.Single);
            var beta = _bundler.LoadSceneAsync(EditorFixture.BetaScene, LoadSceneMode.Additive);
            yield return SceneTestSupport.DriveUntil(_bundler, () => beta.IsDone, "the additive scene load");
            SceneTestSupport.AssertSceneLoaded(EditorFixture.AlphaScene, "alpha", separateShaders);
            SceneTestSupport.AssertSceneLoaded(EditorFixture.BetaScene, "beta", separateShaders);
            Assert.That(SceneManager.sceneCount, Is.EqualTo(2), "Alpha and beta are loaded.");
            var alphaMaterial = SceneTestSupport.FindMarker("alpha").GetComponent<MeshRenderer>().sharedMaterial;
            var betaMaterial = SceneTestSupport.FindMarker("beta").GetComponent<MeshRenderer>().sharedMaterial;
            Assert.That(betaMaterial, Is.SameAs(alphaMaterial), "Both scenes share one material instance.");
            yield return SceneTestSupport.Unload(_bundler, beta);

            Assert.That(SceneManager.GetSceneByPath(EditorFixture.BetaScene).IsValid(), Is.False);
            SceneTestSupport.AssertSceneLoaded(EditorFixture.AlphaScene, "alpha", separateShaders);
            yield return SceneTestSupport.Unload(_bundler, alpha);
        }
    }

    /// <summary>Scene bundle, driver and teardown helpers shared by the PlayMode scene fixtures.</summary>
    internal static class SceneTestSupport
    {
        private const string BootstrapScene = "BundlerTestBootstrap";
        private const int TimeoutFrames = 600;

        /// <summary>Creates the Bundler over the prebuilt bundles of one backend and shader setting.</summary>
        public static IBundler CreateBundler(bool scriptable, bool separateShaders)
        {
            var output = (string)EditorFixture.Call("Output", scriptable, separateShaders);
            var manifestPath = (string)EditorFixture.Call("ManifestPath", scriptable, separateShaders);
            Assert.That(File.Exists(manifestPath), Is.True, $"The prebuild setup must have built '{manifestPath}'.");
            var manifest = BundlerManifest.FromJson(File.ReadAllText(manifestPath));
            return new Bundler(manifest, new BundlerOptions {
                Mode = BundlerMode.AssetBundle,
                SearchPaths = new[] { output },
                ListenAddress = null,
                EnableProfiler = false
            });
        }

        /// <summary>The SBP cases need the project that has SBP installed.</summary>
        public static void IgnoreWithoutSbp(bool scriptable)
        {
            if (scriptable && !(bool)EditorFixture.Call("get_HasSbp")) {
                Assert.Ignore("SBP integration case requires the project with SBP 1.20.1.");
            }
        }

        /// <summary>Checks that a fixture scene is loaded with its marker, payload and working material.</summary>
        public static void AssertSceneLoaded(string scenePath, string marker, bool separateShaders)
        {
            var scene = SceneManager.GetSceneByPath(scenePath);
            Assert.That(scene.isLoaded, Is.True, $"'{scenePath}' must be loaded.");
            var sceneMarker = FindMarker(marker);
            Assert.That(sceneMarker.gameObject.scene, Is.EqualTo(scene), "The marker must belong to its scene.");
            Assert.That(sceneMarker.transform.Find("Payload"), Is.Not.Null, "Scene content must be complete.");
            Assert.That(sceneMarker.material.name, Is.EqualTo("shared"), "The marker keeps its material reference.");

            var material = sceneMarker.GetComponent<MeshRenderer>().sharedMaterial;
            Assert.That(material.shader.name, Is.EqualTo(SceneShaderFixtureValues.ShaderName));
            Assert.That((Color32)material.GetColor("_Color"), Is.EqualTo(SceneShaderFixtureValues.SharedMaterialColor));
            var texture = material.mainTexture as Texture2D;
            Assert.That(texture, Is.Not.Null, separateShaders
                ? "The material keeps its texture while the shader lives in its own bundle."
                : "The material keeps its texture while the shader is embedded.");
            Assert.That(texture.GetPixels32()[0], Is.EqualTo(SceneShaderFixtureValues.SharedTextureColor));
        }

        public static SceneMarker FindMarker(string marker)
        {
            var markers = UnityEngine.Object.FindObjectsOfType<SceneMarker>()
                .Where(found => found.marker == marker).ToArray();
            Assert.That(markers, Has.Length.EqualTo(1), $"Exactly one '{marker}' marker must be alive.");
            return markers[0];
        }

        /// <summary>
        ///     Unloads a scene through its handle and drives Bundler until the unload finished. Unity refuses
        ///     to unload the last scene, so an empty scene is created first when none is left.
        /// </summary>
        public static IEnumerator Unload(IBundler bundler, Scene scene)
        {
            if (SceneManager.sceneCount <= 1) {
                SceneManager.CreateScene(BootstrapScene);
            }

            var operation = scene.Unload();
            yield return DriveUntil(bundler, () => !operation.keepWaiting, "the scene unload");
        }

        public static IEnumerator DriveUntil(IBundler bundler, Func<bool> done, string what)
        {
            var frames = 0;
            while (!done()) {
                bundler.Update();
                bundler.Collect();
                yield return null;
                Assert.That(++frames, Is.LessThan(TimeoutFrames), $"Timed out waiting for {what}.");
            }

            bundler.Update();
            bundler.Collect();
        }

        /// <summary>Closes any fixture scene a failed test left loaded.</summary>
        public static IEnumerator UnloadFixtureScenes()
        {
            var assetRoot = (string)EditorFixture.Call("get_AssetRoot");
            // A load issued right before a failure still lands in the next frame.
            yield return null;

            for (var index = SceneManager.sceneCount - 1; index >= 0; index--) {
                var scene = SceneManager.GetSceneAt(index);
                if (scene.isLoaded && scene.path.StartsWith(assetRoot, StringComparison.Ordinal)) {
                    if (SceneManager.sceneCount <= 1) {
                        SceneManager.CreateScene(BootstrapScene);
                    }

                    yield return SceneManager.UnloadSceneAsync(scene);
                }
            }
        }
    }

    /// <summary>Calls the Editor-side fixture preparation of the PlayMode tests by reflection.</summary>
    internal static class EditorFixture
    {
        private const string FixtureType = "vFrame.Bundler.Tests.EditMode.PlayModeSceneFixture, vFrame.Bundler.Tests.EditMode";

        /// <summary>Project path of the fixture scene whose marker reads <c>alpha</c>.</summary>
        public static string AlphaScene => (string)Call("get_AlphaScene");

        /// <summary>Project path of the fixture scene whose marker reads <c>beta</c>.</summary>
        public static string BetaScene => (string)Call("get_BetaScene");

        /// <summary>Invokes a public static method or property getter of the Editor-side fixture class.</summary>
        /// <param name="name">Method name or property getter name of the fixture class.</param>
        /// <param name="arguments">Arguments of the call.</param>
        /// <returns>The member's return value, or null for a void method.</returns>
        public static object Call(string name, params object[] arguments)
        {
            var type = Type.GetType(FixtureType);
            Assert.That(type, Is.Not.Null, "The Editor-side fixture class must be loaded in PlayMode.");
            var member = type.GetMember(name, BindingFlags.Public | BindingFlags.Static).SingleOrDefault();
            Assert.That(member, Is.Not.Null, $"The fixture class has no static member '{name}'.");
            switch (member) {
                case MethodInfo method:
                    return method.Invoke(null, arguments);
                case PropertyInfo property:
                    return property.GetValue(null);
                default:
                    throw new ArgumentException($"'{name}' is neither a method nor a property.");
            }
        }
    }
}
