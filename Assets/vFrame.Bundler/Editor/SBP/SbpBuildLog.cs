// ------------------------------------------------------------
//         File: SbpBuildLog.cs
//        Brief: SBP build log counting the serialized files and archives actually written.
//       Author: VyronLee, lwz_jz@hotmail.com
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using System.Threading;
using UnityEditor.Build.Pipeline.Interfaces;
using UnityEditor.Build.Pipeline.Utilities;
using SbpLogLevel = UnityEditor.Build.Pipeline.Interfaces.LogLevel;

namespace vFrame.Bundler.SBP.Editor
{
    /// <summary>
    ///     SBP build log that counts the work actually executed. Cached items skip the write and archive steps,
    ///     so the counts separate real serialization from cache hits.
    /// </summary>
    internal sealed class SbpBuildLog : BuildLog, IBuildLogger
    {
        private int _serializedWrites;
        private int _archives;
        private string _lastStep = string.Empty;

        /// <summary>Serialized files written to disk during this build.</summary>
        public int SerializedWrites => Volatile.Read(ref _serializedWrites);

        /// <summary>Archives created during this build.</summary>
        public int Archives => Volatile.Read(ref _archives);

        /// <summary>
        ///     Name of the most recently started build step. SBP swallows task exceptions, so this is the only
        ///     pointer to the task that failed.
        /// </summary>
        public string LastStep => Volatile.Read(ref _lastStep);

        /// <inheritdoc />
        void IBuildLogger.BeginBuildStep(SbpLogLevel level, string stepName, bool threaded)
        {
            if (stepName.StartsWith("Writing ", System.StringComparison.Ordinal)) {
                Interlocked.Increment(ref _serializedWrites);
            }
            else if (stepName == "ArchiveSingleItem") {
                Interlocked.Increment(ref _archives);
            }

            Volatile.Write(ref _lastStep, stepName);
            base.BeginBuildStep(level, stepName, threaded);
        }

        /// <inheritdoc />
        void IBuildLogger.EndBuildStep()
        {
            base.EndBuildStep();
        }

        /// <inheritdoc />
        void IBuildLogger.AddEntry(SbpLogLevel level, string message)
        {
            base.AddEntry(level, message);
        }
    }
}
