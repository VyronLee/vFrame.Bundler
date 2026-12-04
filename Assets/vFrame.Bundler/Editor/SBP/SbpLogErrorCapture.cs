// ------------------------------------------------------------
//         File: SbpLogErrorCapture.cs
//        Brief: Captures errors logged by any thread while an SBP build call is executing.
//       Author: VyronLee, lwz_jz@hotmail.com
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace vFrame.Bundler.SBP.Editor
{
    /// <summary>
    ///     Build-scoped error capture. It is subscribed immediately before SBP runs and released right after, on
    ///     the threaded channel because SBP writes and archives on worker threads.
    /// </summary>
    internal sealed class SbpLogErrorCapture : IDisposable
    {
        private const int MaxSample = 5;

        private readonly Application.LogCallback _callback;
        private readonly List<string> _messages = new List<string>();
        private int _count;

        /// <summary>Starts capturing errors, exceptions and assertions from every thread.</summary>
        public SbpLogErrorCapture()
        {
            _callback = Capture;
            Application.logMessageReceivedThreaded += _callback;
        }

        /// <summary>Number of errors captured inside the build window.</summary>
        public int Count => Volatile.Read(ref _count);

        /// <summary>First few captured messages, for diagnostics.</summary>
        public IReadOnlyList<string> Messages
        {
            get {
                lock (_messages) {
                    return _messages.ToArray();
                }
            }
        }

        /// <summary>Stops capturing, even when the build throws.</summary>
        public void Dispose()
        {
            Application.logMessageReceivedThreaded -= _callback;
        }

        private void Capture(string message, string stackTrace, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) {
                return;
            }

            Interlocked.Increment(ref _count);
            lock (_messages) {
                if (_messages.Count < MaxSample) {
                    _messages.Add(message);
                }
            }
        }
    }
}
