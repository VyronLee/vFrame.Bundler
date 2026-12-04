// ------------------------------------------------------------
//         File: SceneMarker.cs
//        Brief: Test component placed in built scenes so loaded content can be verified at runtime.
//       Author: VyronLee, lwz_jz@hotmail.com
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using UnityEngine;

namespace vFrame.Bundler.Tests.Fixtures
{
    /// <summary>Marks a scene built into a bundle and carries the material the scene renders with.</summary>
    public class SceneMarker : MonoBehaviour
    {
        /// <summary>Text identifying the scene this component was built into.</summary>
        public string marker;

        /// <summary>Material assigned to the marker's renderer.</summary>
        public Material material;
    }
}
