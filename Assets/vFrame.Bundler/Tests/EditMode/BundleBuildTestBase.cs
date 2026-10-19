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
using System.IO;
using NUnit.Framework;
using UnityEditor;
using vFrame.Bundler.Editor;

namespace vFrame.Bundler.Tests.EditMode
{
    /// <summary>Owns isolated assets, output and rules shared by public build-pipeline tests.</summary>
    public abstract class BundleBuildTestBase
    {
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

        /// <summary>Creates input and settings without creating any build output.</summary>
        [SetUp]
        public void SetUp()
        {
            var name = "BundlerBuildTests_" + Guid.NewGuid().ToString("N");
            _assetPath = "Assets/" + name;
            _outputPath = "Library/" + name;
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
                if (Directory.Exists(_outputPath)) {
                    Directory.Delete(_outputPath, true);
                }
            }
        }

        /// <summary>Imports the fixture's text synchronously.</summary>
        /// <returns>The project-relative asset path listed in the generated manifest.</returns>
        protected string CreateTextAsset()
        {
            var path = _assetPath + "/sample.txt";
            File.WriteAllText(path, AssetContents);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return path;
        }
    }
}
