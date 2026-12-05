// ------------------------------------------------------------
//         File: LoadedShaderRenderingTests.cs
//        Brief: PlayMode pixel checks of the shader loaded from Builtin and SBP scene bundles.
//       Author: VyronLee, lwz_jz@hotmail.com
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using vFrame.Bundler.Tests.Fixtures;

namespace vFrame.Bundler.Tests.PlayMode
{
    /// <summary>
    ///     Proves that the shader loaded from a scene bundle really runs on the graphics device: with a
    ///     white tint the marker shows the texture color, and with a white texture it shows the tint
    ///     color. The cases are ignored under <c>-nographics</c>, where there is no device to draw.
    [PrebuildSetup(typeof(SceneBundlePrebuild))]
    [PostBuildCleanup(typeof(SceneBundlePostbuildCleanup))]
    [TestFixture]
    public class LoadedShaderRenderingTests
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

        /// <summary>A white tint shows the texture color and a white texture shows the tint color.</summary>
        /// <param name="scriptable">Whether to load bundles built with the ScriptablePipeline.</param>
        /// <param name="separateShaders">Whether shaders were split into the shared shader bundle.</param>
        [UnityTest]
        public IEnumerator LoadedShaderRendersTextureAndTint([Values(true, false)] bool scriptable,
            [ValueSource(nameof(SeparatedShaders))] bool separateShaders)
        {
            SceneTestSupport.IgnoreWithoutSbp(scriptable);
            IgnoreWithoutGraphicsDevice();
            _bundler = SceneTestSupport.CreateBundler(scriptable, separateShaders);
            var scene = _bundler.LoadScene(EditorFixture.AlphaScene, LoadSceneMode.Single);
            // Unity performs even a synchronous load at the start of the next frame.
            yield return null;
            SceneTestSupport.AssertSceneLoaded(EditorFixture.AlphaScene, "alpha", separateShaders);
            var material = SceneTestSupport.FindMarker("alpha").GetComponent<MeshRenderer>().sharedMaterial;
            Assert.That(material.shader.isSupported, Is.True, "The bundled shader must be usable on this device.");

            material.color = Color.white;
            AssertPixel(RenderMarker(material), SceneShaderFixtureValues.SharedTextureColor,
                "tint white shows the texture");
            material.color = SceneShaderFixtureValues.SharedMaterialColor;
            material.mainTexture = Texture2D.whiteTexture;
            AssertPixel(RenderMarker(material), SceneShaderFixtureValues.SharedMaterialColor,
                "white texture shows the tint");
            yield return SceneTestSupport.Unload(_bundler, scene);
        }

        private static void IgnoreWithoutGraphicsDevice()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) {
                Assert.Ignore("No graphics device: rendered shader output needs a run without -nographics.");
            }
        }

        /// <summary>
        ///     Draws the alpha marker's mesh with the given material into an offscreen target and returns the
        ///     center pixel. It draws directly instead of rendering through a camera, so the skybox and
        ///     ambient probe stay out of the check.
        /// </summary>
        private static Color32 RenderMarker(Material material)
        {
            const int size = 32;
            var mesh = SceneTestSupport.FindMarker("alpha").GetComponent<MeshFilter>().sharedMesh;
            var renderTexture = new RenderTexture(size, size, 24);
            var readback = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var previous = RenderTexture.active;
            try {
                RenderTexture.active = renderTexture;
                GL.Clear(false, true, Color.black);
                GL.PushMatrix();
                GL.LoadOrtho();
                GL.modelview = Matrix4x4.TRS(new Vector3(0.5f, 0.5f, 0f), Quaternion.identity, Vector3.one * 0.2f);
                material.SetPass(0);
                Graphics.DrawMeshNow(mesh, Vector3.zero, Quaternion.identity);
                GL.PopMatrix();

                readback.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                readback.Apply();
                Assert.That((Color32)readback.GetPixel(0, 0), Is.EqualTo(new Color32(0, 0, 0, 255)),
                    "The corner stays empty, so the center pixel is the marker.");
                return readback.GetPixel(size / 2, size / 2);
            }
            finally {
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(readback);
                renderTexture.Release();
                UnityEngine.Object.DestroyImmediate(renderTexture);
            }
        }

        private static void AssertPixel(Color32 actual, Color32 expected, string message)
        {
            Assert.That(Math.Abs(actual.r - expected.r), Is.LessThanOrEqualTo(2), message + " (red)");
            Assert.That(Math.Abs(actual.g - expected.g), Is.LessThanOrEqualTo(2), message + " (green)");
            Assert.That(Math.Abs(actual.b - expected.b), Is.LessThanOrEqualTo(2), message + " (blue)");
        }
    }
}
