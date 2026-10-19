// ------------------------------------------------------------
//         File: ScriptablePipeline.cs
//        Brief: Resolves the optional SBP implementation only when explicitly selected.
//
//       Author: VyronLee, lwz_jz@hotmail.com
//
//     Modified: 2026-10-19 20:07:10
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================


using System;

namespace vFrame.Bundler.Editor
{
    /// <summary>Late-bound entry that keeps SBP out of the base Editor assembly's dependencies.</summary>
    internal class ScriptablePipeline : IPipeline
    {
        /// <summary>Resolves the optional backend before any analysis or output work.</summary>
        /// <param name="buildRules">Main-asset and dependency grouping rules.</param>
        /// <param name="buildSettings">Caller-owned output and build settings.</param>
        public void Build(BundleBuildRules buildRules, BundleBuildSettings buildSettings)
        {
            var type = Type.GetType("vFrame.Bundler.SBP.Editor.SbpPipeline, vFrame.Bundler.SBP.Editor", false);
            if (type == null) {
                throw new BundleException(
                    "ScriptablePipeline requires com.unity.scriptablebuildpipeline 1.20.1. " +
                    "Install it using Unity Package Manager and let scripts compile, " +
                    "or explicitly select BundleGenerator.BuiltinPipeline. No output was changed.");
            }
            var pipeline = (IPipeline)Activator.CreateInstance(type, true);
            pipeline.Build(buildRules, buildSettings);
        }
    }
}