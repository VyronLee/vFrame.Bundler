// ------------------------------------------------------------
//         File: OptionalAssemblyMarker.cs
//        Brief: Verifies that the optional SBP assembly resolves the real build API.
//
//       Author: VyronLee, lwz_jz@hotmail.com
//
//     Modified: 2026-10-19 20:06:58
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using UnityEditor.Build.Pipeline;

namespace vFrame.Bundler.SBP.Editor
{
    /// <summary>
    /// Proves that the enabled candidate resolves a real SBP API, not just an empty assembly.
    /// </summary>
    public static class OptionalAssemblyMarker
    {
        /// <summary>Returns the assembly containing SBP's build entry point.</summary>
        /// <returns>The name of the assembly containing SBP's build entry point.</returns>
        public static string GetBackendAssemblyName()
        {
            return typeof(ContentPipeline).Assembly.GetName().Name;
        }
    }
}
