// ------------------------------------------------------------
//         File: PlayModeSceneFixture.cs
//        Brief: Builds the scene and shader bundles the PlayMode tests load; called by their prebuild setup.
//       Author: VyronLee, lwz_jz@hotmail.com
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using UnityEditor;
using UnityEngine;
using vFrame.Bundler.Editor;

namespace vFrame.Bundler.Tests.EditMode
{
    /// <summary>
    ///     Editor-side preparation for the PlayMode scene tests. PlayMode tests cannot reference Editor
    ///     assemblies, so their prebuild setup reaches this class by name.
    /// </summary>
    public static class PlayModeSceneFixture
    {
        /// <summary>Project folder that holds the fixture assets while the PlayMode tests run.</summary>
        public static string AssetRoot => "Assets/BundlerPlayModeFixtures";

        /// <summary>Folder that holds one build per backend and shader setting.</summary>
        public static string OutputRoot => TestAssetFactory.TestOutputRoot + "/BundlerPlayModeFixtures";


        /// <summary>Project path of the scene whose marker reads <c>alpha</c>.</summary>
        public static string AlphaScene => AssetRoot + "/scenes/alpha.unity";

        /// <summary>Project path of the scene whose marker reads <c>beta</c>.</summary>
        public static string BetaScene => AssetRoot + "/scenes/beta.unity";

        /// <summary>Project-relative path of the Bundler manifest of one variant.</summary>
        /// <param name="scriptable">Whether the bundles were built with the ScriptablePipeline.</param>
        /// <param name="separateShaders">Whether shaders were split into the shared shader bundle.</param>
        /// <returns>Path of the manifest to load in PlayMode.</returns>
        public static string ManifestPath(bool scriptable, bool separateShaders)
        {
            return Output(scriptable, separateShaders) + "/BundlerManifest.json";
        }

        /// <summary>Whether the ScriptablePipeline can build in this project.</summary>
        public static bool HasSbp => TestAssetFactory.HasSbp;

        /// <summary>Name of the output folder of one backend and shader setting.</summary>
        /// <param name="scriptable">Whether the bundles were built with the ScriptablePipeline.</param>
        /// <param name="separateShaders">Whether shaders were split into the shared shader bundle.</param>
        /// <returns>Folder name below <see cref="OutputRoot" />.</returns>
        public static string Variant(bool scriptable, bool separateShaders)
        {
            return (scriptable ? "sbp" : "builtin") + (separateShaders ? "-separated" : "-embedded");
        }

        /// <summary>Output folder of one backend and shader setting.</summary>
        /// <param name="scriptable">Whether the bundles were built with the ScriptablePipeline.</param>
        /// <param name="separateShaders">Whether shaders were split into the shared shader bundle.</param>
        /// <returns>Project-relative output folder.</returns>
        public static string Output(bool scriptable, bool separateShaders)
        {
            return OutputRoot + "/" + Variant(scriptable, separateShaders);
        }

        /// <summary>
        ///     Rebuilds the fixture with every available backend and both shader settings. The SBP variants are
        ///     skipped when the package is not installed.
        /// </summary>
        public static void BuildAll()
        {
            Delete();
            TestAssetFactory.CreateSceneShaderFixture(AssetRoot);
            var rules = new BundleBuildRules();
            rules.MainRules.Add(new MainBundleRule {
                PackType = nameof(PackType.PackBySingleFile),
                SearchPath = AssetRoot
            });

            foreach (var separateShaders in new[] { true, false }) {
                var builtin = new BundleBuildSettings {
                    BundlePath = Output(false, separateShaders),
                    SeparateShaderBundle = separateShaders
                };
                BundleGenerator.BuiltinPipeline.Build(rules, builtin);
                if (!HasSbp) {
                    continue;
                }

                var scriptable = new BundleBuildSettings {
                    BundlePath = Output(true, separateShaders),
                    SeparateShaderBundle = separateShaders
                };
                BundleGenerator.ScriptablePipeline.Build(rules, scriptable);
            }
        }

        /// <summary>Removes the fixture assets and every build output.</summary>
        public static void Delete()
        {
            TestAssetFactory.DeleteFixture(AssetRoot, OutputRoot);
        }
    }
}
