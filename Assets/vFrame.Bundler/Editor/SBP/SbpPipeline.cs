// ------------------------------------------------------------
//         File: SbpPipeline.cs
//        Brief: Optional SBP backend reusing Bundler's analysis and manifest tasks.
//       Author: VyronLee, lwz_jz@hotmail.com
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using vFrame.Bundler.Editor;

namespace vFrame.Bundler.SBP.Editor
{
    /// <summary>Formal SBP pipeline loaded only through the opt-in factory.</summary>
    internal sealed class SbpPipeline : PipelineBase
    {
        /// <summary>Reuses the Builtin sequence with only the native build step replaced.</summary>
        /// <returns>The ordered build tasks.</returns>
        protected override BuildTaskBase[] GetTasks()
        {
            return BuiltinPipeline.CreateTasks(new BuildSbpAssetBundlesTask());
        }
    }
}
