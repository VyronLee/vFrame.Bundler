// ------------------------------------------------------------
//         File: CompoundAsset.cs
//        Brief: Test main asset holding sub-asset references; its serialization can inject a build-window error.
//       Author: VyronLee, lwz_jz@hotmail.com
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using UnityEngine;

namespace vFrame.Bundler.Tests.Fixtures
{
    /// <summary>
    ///     Main asset of a compound fixture. It references one sub-asset stored inside itself and one stored in
    ///     another asset, and it logs an error while it is serialized once
    ///     <see cref="LogErrorOnSerialize" /> is enabled.
    /// </summary>
    public class CompoundAsset : ScriptableObject, ISerializationCallbackReceiver
    {
        /// <summary>Integer payload read back after loading.</summary>
        public int number;

        /// <summary>Text payload read back after loading.</summary>
        public string label;

        /// <summary>Sub-asset stored inside this asset.</summary>
        public SubAsset embedded;

        /// <summary>Sub-asset stored in another asset.</summary>
        public SubAsset externalReference;

        [SerializeField]
        private bool logErrorOnSerialize;

        /// <summary>Prefix of the injected error message.</summary>
        public const string InjectedMessage = "VFRAME_BUNDLER_INJECTED: compound asset serialization";

        /// <summary>Whether the next serialization logs an error.</summary>
        public bool LogErrorOnSerialize
        {
            get => logErrorOnSerialize;
            set => logErrorOnSerialize = value;
        }

        /// <inheritdoc />
        public void OnBeforeSerialize()
        {
            if (logErrorOnSerialize) {
                Debug.LogError(InjectedMessage);
            }
        }

        /// <inheritdoc />
        public void OnAfterDeserialize()
        {
        }
    }
}
