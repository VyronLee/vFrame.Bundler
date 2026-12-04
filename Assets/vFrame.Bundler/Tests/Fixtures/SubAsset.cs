// ------------------------------------------------------------
//         File: SubAsset.cs
//        Brief: Test sub-asset type stored inside compound assets.
//       Author: VyronLee, lwz_jz@hotmail.com
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using UnityEngine;

namespace vFrame.Bundler.Tests.Fixtures
{
    /// <summary>ScriptableObject stored as a sub-asset; its payloads are read back after loading.</summary>
    public class SubAsset : ScriptableObject
    {
        /// <summary>Integer payload read back after loading.</summary>
        public int id;

        /// <summary>Text payload read back after loading.</summary>
        public string label;
    }
}
