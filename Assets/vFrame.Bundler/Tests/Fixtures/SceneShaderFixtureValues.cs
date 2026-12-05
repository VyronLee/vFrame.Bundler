// ------------------------------------------------------------
//         File: SceneShaderFixtureValues.cs
//        Brief: Values shared by the Editor and PlayMode tests of the scene and shader fixture.
//       Author: VyronLee, lwz_jz@hotmail.com
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using UnityEngine;

namespace vFrame.Bundler.Tests.Fixtures
{
    /// <summary>
    ///     Name and colors of the scene and shader fixture. The shader renders <c>_Color</c> multiplied by
    ///     <c>_MainTex</c>, so the colors loaded from a bundle prove the shader program ran.
    /// </summary>
    public static class SceneShaderFixtureValues
    {
        /// <summary>Name of the fixture shader as passed to <c>Shader.Find</c>.</summary>
        public const string ShaderName = "vFrame/Bundler/Test";

        /// <summary>Color stored on the shared material of the fixture.</summary>
        public static readonly Color32 SharedMaterialColor = new Color32(30, 144, 255, 255);

        /// <summary>Solid color of the texture referenced by the shared material of the fixture.</summary>
        public static readonly Color32 SharedTextureColor = new Color32(200, 60, 20, 255);
    }
}
