// ------------------------------------------------------------
//         File: BundleGenerator.cs
//        Brief: Static entry points for creating the Builtin, Scriptable and Simulation AssetBundle build pipelines.
//
//       Author: VyronLee, lwz_jz@hotmail.com
//
//     Modified: 2026-10-18 20:09:37
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

namespace vFrame.Bundler.Editor
{
    /// <summary>
    ///     Static entry points for creating the AssetBundle build pipelines of the bundler.
    /// </summary>
    public static class BundleGenerator
    {
        /// <summary>
        ///     Gets a new <c>BuiltinPipeline</c> instance that performs the formal AssetBundle build.
        /// </summary>
        public static IPipeline BuiltinPipeline => new BuiltinPipeline();

        /// <summary>
        ///     Gets an opt-in SBP pipeline. Building requires com.unity.scriptablebuildpipeline 1.20.1.
        /// </summary>
        public static IPipeline ScriptablePipeline => new ScriptablePipeline();

        /// <summary>Historical spelling retained as a forwarding compatibility alias.</summary>
        public static IPipeline ScriptalbePipeline => ScriptablePipeline;

        /// <summary>
        ///     Gets a new <c>SimulationPipeline</c> instance that generates the bundler manifest
        ///     without producing real AssetBundle files.
        /// </summary>
        public static IPipeline SimulationPipeline => new SimulationPipeline();
    }
}