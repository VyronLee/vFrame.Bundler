// ------------------------------------------------------------
//         File: SbpBuildSummary.cs
//        Brief: Test-only parser of the SBP build summary line the ScriptablePipeline logs.
//       Author: VyronLee, lwz_jz@hotmail.com
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using System;
using System.Text.RegularExpressions;

namespace vFrame.Bundler.Tests.EditMode
{
    /// <summary>
    ///     Work SBP reported for one build. The ScriptablePipeline logs what it serialized and archived for
    ///     real, which is the only trustworthy signal of cache hits and rebuilds.
    /// </summary>
    internal sealed class SbpBuildSummary
    {
        private const string Prefix = "SBP ";
        private static readonly Regex Pattern = new Regex(
            @"^SBP (build|dry run) finished: (\d+) bundle\(s\), (\d+) serialized file\(s\) " +
            @"\((\d+) written, (\d+) from cache\)(?:, (\d+) archived \((\d+) from cache\))?");

        /// <summary>Whether the build was a dry run.</summary>
        public bool DryRun { get; private set; }

        /// <summary>Number of bundles in the build.</summary>
        public int Bundles { get; private set; }

        /// <summary>Serialized files written during this build.</summary>
        public int Written { get; private set; }

        /// <summary>Serialized files reused from the SBP cache.</summary>
        public int SerializedFromCache { get; private set; }

        /// <summary>Archives created during this build.</summary>
        public int Archived { get; private set; }

        /// <summary>Archives reused from the SBP cache.</summary>
        public int ArchivedFromCache { get; private set; }

        /// <summary>Message prefix shared by every summary line.</summary>
        public static string LogPrefix => Prefix;

        /// <summary>Parses the single summary line of one build.</summary>
        /// <param name="line">The logged summary line.</param>
        /// <returns>The parsed work report.</returns>
        public static SbpBuildSummary Parse(string line)
        {
            var match = Pattern.Match(line);
            if (!match.Success) {
                throw new FormatException($"Not an SBP build summary: '{line}'.");
            }

            return new SbpBuildSummary {
                DryRun = match.Groups[1].Value == "dry run",
                Bundles = int.Parse(match.Groups[2].Value),
                Written = int.Parse(match.Groups[4].Value),
                SerializedFromCache = int.Parse(match.Groups[5].Value),
                Archived = match.Groups[6].Success ? int.Parse(match.Groups[6].Value) : 0,
                ArchivedFromCache = match.Groups[7].Success ? int.Parse(match.Groups[7].Value) : 0
            };
        }
    }
}
