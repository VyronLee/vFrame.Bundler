// ------------------------------------------------------------
//         File: TestAssetFactory.cs
//        Brief: Creates the asset fixtures of the build tests: text, textures, materials, shaders, prefabs, scenes.
//       Author: VyronLee, lwz_jz@hotmail.com
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using vFrame.Bundler.Tests.Fixtures;
using UnityScene = UnityEngine.SceneManagement.Scene;

namespace vFrame.Bundler.Tests.EditMode
{
    /// <summary>
    ///     Asset fixtures of the build tests. Every method creates one imported asset below a project folder,
    ///     so the same fixtures serve EditMode tests and the Editor-side preparation of PlayMode tests.
    /// </summary>
    public static class TestAssetFactory
    {
        /// <summary>
        ///     Project folder that holds the build output of the tests. Unity rejects scene bundles built into
        ///     <c>Library</c> on some platforms (seen on the Linux Editor), and the Editor deletes <c>Temp</c>
        ///     when it closes, so a failed test leaves nothing behind.
        /// </summary>
        public const string TestOutputRoot = "Temp";

        private const string ShaderSource = @"Shader ""vFrame/Bundler/Test""
{
    Properties
    {
        _Color (""Tint"", Color) = (1, 1, 1, 1)
        _MainTex (""Texture"", 2D) = ""white"" {}
    }
    SubShader
    {
        Tags { ""RenderType"" = ""Opaque"" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
            };
            v2f vert(appdata v)
            {
                v2f o;
                o.pos = mul(UNITY_MATRIX_MVP, v.vertex);
                o.uv = v.uv;
                return o;
            }
            sampler2D _MainTex;
            fixed4 _Color;
            fixed4 frag(v2f i) : SV_Target
            {
                return _Color * tex2D(_MainTex, i.uv);
            }
            ENDCG
        }
    }
}
";
        /// <summary>Checks whether the SBP package is registered, independently of the implementation under test.</summary>
        public static bool HasSbp => UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages()
            .Any(package => package.name == "com.unity.scriptablebuildpipeline");

        /// <summary>Creates every folder of a project-relative path that does not exist yet.</summary>
        /// <param name="folder">Project-relative folder path to create.</param>
        public static void CreateFolders(string folder)
        {
            var parts = folder.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            var current = parts[0];
            for (var i = 1; i < parts.Length; i++) {
                current = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(current)) {
                    AssetDatabase.CreateFolder(Path.GetDirectoryName(current).Replace("\\", "/"), parts[i]);
                }
            }
        }

        /// <summary>Creates and imports a text asset.</summary>
        /// <param name="root">Project-relative folder that owns the fixture.</param>
        /// <param name="relativePath">File path relative to <paramref name="root" />.</param>
        /// <param name="contents">Exact text written to disk.</param>
        /// <returns>Project-relative asset path.</returns>
        public static string CreateText(string root, string relativePath, string contents)
        {
            var path = Prepare(root, relativePath);
            File.WriteAllText(path, contents);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return path;
        }

        /// <summary>Creates and imports a readable uncompressed texture filled with one color.</summary>
        /// <param name="root">Project-relative folder that owns the fixture.</param>
        /// <param name="relativePath">File path relative to <paramref name="root" />.</param>
        /// <param name="fill">Solid pixel color of the texture.</param>
        /// <param name="size">Width and height in pixels.</param>
        /// <returns>Project-relative asset path.</returns>
        public static string CreateTexture(string root, string relativePath, Color32 fill, int size = 4)
        {
            var path = Prepare(root, relativePath);
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            try {
                texture.SetPixels32(Enumerable.Repeat(fill, size * size).ToArray());
                texture.Apply();
                File.WriteAllBytes(path, texture.EncodeToPNG());
            }
            finally {
                UnityEngine.Object.DestroyImmediate(texture);
            }

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.isReadable = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();
            return path;
        }

        /// <summary>Creates and imports a texture holding one named 4x4 sprite per entry, side by side.</summary>
        /// <param name="root">Project-relative folder that owns the fixture.</param>
        /// <param name="relativePath">File path relative to <paramref name="root" />.</param>
        /// <param name="spriteNames">Names of the sprites to carve out, left to right.</param>
        /// <returns>Project-relative asset path.</returns>
        public static string CreateSpriteSheet(string root, string relativePath, params string[] spriteNames)
        {
            var path = Prepare(root, relativePath);
            var width = spriteNames.Length * 4;
            var texture = new Texture2D(width, 4, TextureFormat.RGBA32, false);
            try {
                var pixels = new Color32[width * 4];
                for (var i = 0; i < spriteNames.Length; i++) {
                    var shade = (byte)(40 * (i + 1));
                    for (var y = 0; y < 4; y++) {
                        for (var x = 0; x < 4; x++) {
                            pixels[y * width + i * 4 + x] = new Color32(shade, shade, shade, 255);
                        }
                    }
                }

                texture.SetPixels32(pixels);
                texture.Apply();
                File.WriteAllBytes(path, texture.EncodeToPNG());
            }
            finally {
                UnityEngine.Object.DestroyImmediate(texture);
            }

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.mipmapEnabled = false;
            importer.isReadable = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.spritesheet = spriteNames.Select((name, index) => new SpriteMetaData {
                name = name,
                rect = new Rect(index * 4, 0, 4, 4),
                alignment = (int)SpriteAlignment.Center,
                pivot = new Vector2(0.5f, 0.5f)
            }).ToArray();
            importer.SaveAndReimport();
            return path;
        }

        /// <summary>Creates and imports a material.</summary>
        /// <param name="root">Project-relative folder that owns the fixture.</param>
        /// <param name="relativePath">File path relative to <paramref name="root" />.</param>
        /// <param name="shader">Shader assigned to the material.</param>
        /// <param name="color">Main color stored on the material.</param>
        /// <param name="mainTexture">Optional main texture of the material.</param>
        /// <returns>Project-relative asset path.</returns>
        public static string CreateMaterial(string root, string relativePath, Shader shader, Color32 color,
            Texture2D mainTexture = null)
        {
            var path = Prepare(root, relativePath);
            var material = new Material(shader) {
                name = Path.GetFileNameWithoutExtension(relativePath),
                color = color,
                mainTexture = mainTexture
            };
            AssetDatabase.CreateAsset(material, path);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return path;
        }

        /// <summary>Creates and imports the shader fixture.</summary>
        /// <param name="root">Project-relative folder that owns the fixture.</param>
        /// <param name="relativePath">File path relative to <paramref name="root" />.</param>
        /// <returns>Project-relative asset path.</returns>
        public static string CreateShader(string root, string relativePath)
        {
            var path = Prepare(root, relativePath);
            File.WriteAllText(path, ShaderSource);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return path;
        }

        /// <summary>Creates and imports a prefab whose MeshRenderer uses the given material.</summary>
        /// <param name="root">Project-relative folder that owns the fixture.</param>
        /// <param name="relativePath">File path relative to <paramref name="root" />.</param>
        /// <param name="material">Material assigned to the prefab's MeshRenderer.</param>
        /// <returns>Project-relative asset path.</returns>
        public static string CreatePrefabWithMaterial(string root, string relativePath, Material material)
        {
            var path = Prepare(root, relativePath);
            var prefab = new GameObject(Path.GetFileNameWithoutExtension(relativePath));
            try {
                prefab.AddComponent<MeshRenderer>().sharedMaterial = material;
                PrefabUtility.SaveAsPrefabAsset(prefab, path);
            }
            finally {
                UnityEngine.Object.DestroyImmediate(prefab);
            }

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return path;
        }

        /// <summary>Creates and imports a prefab made of a root and one child GameObject.</summary>
        /// <param name="root">Project-relative folder that owns the fixture.</param>
        /// <param name="relativePath">File path relative to <paramref name="root" />.</param>
        /// <param name="childName">Name of the child GameObject.</param>
        /// <returns>Project-relative asset path.</returns>
        public static string CreatePrefabHierarchy(string root, string relativePath, string childName)
        {
            var path = Prepare(root, relativePath);
            var prefab = new GameObject(Path.GetFileNameWithoutExtension(relativePath));
            try {
                new GameObject(childName).transform.SetParent(prefab.transform, false);
                PrefabUtility.SaveAsPrefabAsset(prefab, path);
            }
            finally {
                UnityEngine.Object.DestroyImmediate(prefab);
            }

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return path;
        }

        /// <summary>
        ///     Creates a compound asset: a main <see cref="CompoundAsset" /> that references its first
        ///     sub-asset stored in the same file.
        /// </summary>
        /// <param name="root">Project-relative folder that owns the fixture.</param>
        /// <param name="relativePath">File path relative to <paramref name="root" />.</param>
        /// <param name="number">Integer payload of the main asset.</param>
        /// <param name="label">Text payload of the main asset.</param>
        /// <param name="subAssets">Id and label of every sub-asset stored in the same file.</param>
        /// <returns>Project-relative asset path.</returns>
        public static string CreateCompound(string root, string relativePath, int number, string label,
            params (int Id, string Label)[] subAssets)
        {
            var path = Prepare(root, relativePath);
            var main = ScriptableObject.CreateInstance<CompoundAsset>();
            main.number = number;
            main.label = label;
            AssetDatabase.CreateAsset(main, path);
            foreach (var spec in subAssets) {
                var sub = ScriptableObject.CreateInstance<SubAsset>();
                sub.name = "Sub" + spec.Id;
                sub.id = spec.Id;
                sub.label = spec.Label;
                AssetDatabase.AddObjectToAsset(sub, path);
            }

            EditorUtility.SetDirty(main);
            AssetDatabase.SaveAssets();
            main.embedded = FindSubAsset(path, subAssets[0].Id);
            EditorUtility.SetDirty(main);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return path;
        }

        /// <summary>Loads one sub-asset of a compound asset by its id.</summary>
        /// <param name="assetPath">Project-relative path of the compound asset.</param>
        /// <param name="id">Id of the sub-asset to find.</param>
        /// <returns>The matching sub-asset.</returns>
        public static SubAsset FindSubAsset(string assetPath, int id)
        {
            return AssetDatabase.LoadAllAssetRepresentationsAtPath(assetPath)
                .OfType<SubAsset>()
                .Single(sub => sub.id == id);
        }

        /// <summary>
        ///     Switches the injected serialization error of a compound asset without saving, so the error is
        ///     first raised by the next build that serializes the asset.
        /// </summary>
        /// <param name="assetPath">Project-relative path of the compound asset.</param>
        /// <param name="enabled">Whether serialization logs an error.</param>
        public static void SetInjectedError(string assetPath, bool enabled)
        {
            var asset = AssetDatabase.LoadAssetAtPath<CompoundAsset>(assetPath);
            var serialized = new SerializedObject(asset);
            serialized.FindProperty("logErrorOnSerialize").boolValue = enabled;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.ClearDirty(asset);
        }

        /// <summary>
        ///     Saves a new scene as an asset and restores the scenes that were open before. An additive scene
        ///     cannot be created while the Editor holds an unsaved untitled scene, so the new scene replaces
        ///     the open ones until it is saved.
        /// </summary>
        /// <param name="root">Project-relative folder that owns the fixture.</param>
        /// <param name="relativePath">File path relative to <paramref name="root" />.</param>
        /// <param name="populate">Function filling the scene; new GameObjects land in it.</param>
        /// <returns>Project-relative asset path.</returns>
        public static string CreateScene(string root, string relativePath, Action<UnityScene> populate)
        {
            var path = Prepare(root, relativePath);
            var setup = EditorSceneManager.GetSceneManagerSetup();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            try {
                populate(scene);
                if (!EditorSceneManager.SaveScene(scene, path)) {
                    throw new IOException($"Failed to save scene '{path}'.");
                }
            }
            finally {
                RestoreScenes(setup);
            }

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return path;
        }

        /// <summary>Reopens the scenes recorded by <see cref="EditorSceneManager.GetSceneManagerSetup" />.</summary>
        /// <param name="setup">Recorded scene setup; an empty record reopens one empty scene.</param>
        public static void RestoreScenes(SceneSetup[] setup)
        {
            if (setup.Length > 0) {
                EditorSceneManager.RestoreSceneManagerSetup(setup);
            }
            else {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }

        /// <summary>
        ///     Builds the scene and shader fixture: a project shader, a texture, a material shared by two
        ///     prefabs and two scenes, a text asset and a compound asset.
        /// </summary>
        /// <param name="root">Project-relative folder that receives the fixture.</param>
        /// <returns>Paths of the created assets.</returns>
        public static SceneShaderFixtureAssets CreateSceneShaderFixture(string root)
        {
            CreateFolders(root);
            var shaderPath = CreateShader(root, "shaders/test.shader");
            var texturePath = CreateTexture(root, "textures/leaf.png", SceneShaderFixtureValues.SharedTextureColor);
            var materialPath = CreateMaterial(root, "materials/shared.mat", Shader.Find(SceneShaderFixtureValues.ShaderName), SceneShaderFixtureValues.SharedMaterialColor,
                AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath));
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            var prefabA = CreatePrefabWithMaterial(root, "prefabs/a.prefab", material);
            var prefabB = CreatePrefabWithMaterial(root, "prefabs/b.prefab", material);
            var alpha = CreateScene(root, "scenes/alpha.unity", scene => PopulateScene(scene, "alpha", material));
            var beta = CreateScene(root, "scenes/beta.unity", scene => PopulateScene(scene, "beta", material));
            var note = CreateText(root, "data/note.txt", "scene-fixture-note");
            var compound = CreateCompound(root, "compound/asset.asset", 5, "fixture", (4, "four"));
            return new SceneShaderFixtureAssets {
                Shader = shaderPath,
                Texture = texturePath,
                Material = materialPath,
                PrefabA = prefabA,
                PrefabB = prefabB,
                AlphaScene = alpha,
                BetaScene = beta,
                Note = note,
                Compound = compound
            };
        }

        /// <summary>Deletes a fixture folder and its output if they exist.</summary>
        /// <param name="assetRoot">Project-relative folder that holds the fixture.</param>
        /// <param name="outputPath">Build output folder of the fixture.</param>
        public static void DeleteFixture(string assetRoot, string outputPath)
        {
            if (AssetDatabase.IsValidFolder(assetRoot)) {
                AssetDatabase.DeleteAsset(assetRoot);
            }

            if (Directory.Exists(outputPath)) {
                Directory.Delete(outputPath, true);
            }
        }

        /// <summary>Adds a marker that renders with the material and carries a child GameObject.</summary>
        /// <param name="scene">Scene receiving the marker.</param>
        /// <param name="marker">Text identifying the scene.</param>
        /// <param name="material">Material of the marker's renderer.</param>
        public static void PopulateScene(UnityScene scene, string marker, Material material)
        {
            var root = GameObject.CreatePrimitive(PrimitiveType.Cube);
            // NewScene made this scene active, so new GameObjects land in it.
            root.name = "Marker";
            UnityEngine.Object.DestroyImmediate(root.GetComponent<Collider>());
            var sceneMarker = root.AddComponent<SceneMarker>();
            sceneMarker.marker = marker;
            sceneMarker.material = material;
            root.GetComponent<MeshRenderer>().sharedMaterial = material;
            var child = new GameObject("Payload");
            child.transform.SetParent(root.transform, false);
        }

        private static string Prepare(string root, string relativePath)
        {
            var path = root + "/" + relativePath;
            CreateFolders(Path.GetDirectoryName(path).Replace("\\", "/"));
            return path;
        }
    }

    /// <summary>Paths of the assets created by <see cref="TestAssetFactory.CreateSceneShaderFixture" />.</summary>
    public sealed class SceneShaderFixtureAssets
    {
        /// <summary>Project shader used by the shared material.</summary>
        public string Shader;
        /// <summary>Texture referenced by the shared material.</summary>
        public string Texture;
        /// <summary>Material shared by both prefabs and both scenes.</summary>
        public string Material;
        /// <summary>First prefab using the shared material.</summary>
        public string PrefabA;
        /// <summary>Second prefab using the shared material.</summary>
        public string PrefabB;
        /// <summary>Scene whose marker reads <c>alpha</c>.</summary>
        public string AlphaScene;
        /// <summary>Scene whose marker reads <c>beta</c>.</summary>
        public string BetaScene;
        /// <summary>Text asset of the fixture.</summary>
        public string Note;
        /// <summary>Compound asset of the fixture.</summary>
        public string Compound;
    }
}
