// ------------------------------------------------------------
//         File: StripArchiveUnityVersionTask.cs
//        Brief: SBP task rewriting the UnityFS header so it matches the Builtin AssetBundleStripUnityVersion output.
//       Author: VyronLee, lwz_jz@hotmail.com
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using System;
using System.IO;
using System.Text;
using UnityEditor.Build.Pipeline;
using UnityEditor.Build.Pipeline.Injector;
using UnityEditor.Build.Pipeline.Interfaces;

namespace vFrame.Bundler.SBP.Editor
{
    /// <summary>
    ///     ContentBuildFlags.StripUnityVersion only rewrites the serialized files inside a bundle; SBP 1.20.1
    ///     archives them with the Editor revision still in the archive header. The Builtin pipeline writes
    ///     <c>0.0.0</c> there instead, so this task patches the header of every published archive to match.
    ///     Blocks and directory data are copied unchanged.
    /// </summary>
    internal sealed class StripArchiveUnityVersionTask : IBuildTask
    {
        private const string StrippedRevision = "0.0.0";
        private const int NeedPaddingAtStart = 0x200;
        private const int Alignment = 16;
        private const int CopyBufferSize = 64 * 1024;

        private static readonly byte[] Signature = Encoding.ASCII.GetBytes("UnityFS\0");

        [InjectContext(ContextUsage.In)]
        private IBundleBuildResults m_Results;

        /// <inheritdoc />
        public int Version => 1;

        /// <inheritdoc />
        public ReturnCode Run()
        {
            foreach (var pair in m_Results.BundleInfos) {
                StripUnityVersion(pair.Value.FileName);
            }

            return ReturnCode.Success;
        }

        /// <summary>
        ///     Replaces the archive revision with <c>0.0.0</c> and realigns the data blocks that follow the header.
        ///     Archives copied from the cache are patched the same way, so no archive is compressed twice.
        /// </summary>
        /// <param name="path">Published archive to patch in place.</param>
        /// <exception cref="InvalidOperationException">The file is not a UnityFS archive with a consistent size.</exception>
        private static void StripUnityVersion(string path)
        {
            var temporary = path + ".stripping";
            using (var source = File.OpenRead(path))
            using (var reader = new BinaryReader(source, Encoding.UTF8)) {
                var signature = reader.ReadBytes(Signature.Length);
                var format = ReadInt32(reader);
                var playerVersion = ReadString(reader);
                var revision = ReadString(reader);
                if (!Equals(signature, Signature)) {
                    throw new InvalidOperationException($"'{path}' is not a UnityFS archive.");
                }
                if (revision == StrippedRevision) {
                    return;
                }

                var size = ReadInt64(reader);
                var compressedInfoSize = ReadInt32(reader);
                var uncompressedInfoSize = ReadInt32(reader);
                var flags = ReadInt32(reader);
                if (size != source.Length) {
                    throw new InvalidOperationException(
                        $"'{path}' declares {size} bytes but holds {source.Length}; its header was left unchanged.");
                }

                var headerSize = source.Position;
                var padded = (flags & NeedPaddingAtStart) != 0;
                var oldDataOffset = Align(padded, headerSize);
                var strippedHeaderSize = headerSize - Encoding.UTF8.GetByteCount(revision) - 1 +
                                         Encoding.UTF8.GetByteCount(StrippedRevision) + 1;
                var newDataOffset = Align(padded, strippedHeaderSize);
                var newSize = newDataOffset + (size - oldDataOffset);

                using (var target = File.Create(temporary))
                using (var writer = new BinaryWriter(target, Encoding.UTF8)) {
                    writer.Write(Signature);
                    WriteInt32(writer, format);
                    WriteString(writer, playerVersion);
                    WriteString(writer, StrippedRevision);
                    WriteInt64(writer, newSize);
                    WriteInt32(writer, compressedInfoSize);
                    WriteInt32(writer, uncompressedInfoSize);
                    WriteInt32(writer, flags);
                    while (target.Position < newDataOffset) {
                        writer.Write((byte)0);
                    }

                    source.Position = oldDataOffset;
                    var buffer = new byte[CopyBufferSize];
                    int read;
                    while ((read = source.Read(buffer, 0, buffer.Length)) > 0) {
                        writer.Write(buffer, 0, read);
                    }
                }
            }

            File.Delete(path);
            File.Move(temporary, path);
        }

        private static long Align(bool padded, long offset)
        {
            return padded ? (offset + Alignment - 1) / Alignment * Alignment : offset;
        }

        private static bool Equals(byte[] left, byte[] right)
        {
            if (left.Length != right.Length) {
                return false;
            }
            for (var i = 0; i < left.Length; i++) {
                if (left[i] != right[i]) {
                    return false;
                }
            }
            return true;
        }

        private static int ReadInt32(BinaryReader reader)
        {
            return (int)ReadInt64(reader, 4);
        }

        private static long ReadInt64(BinaryReader reader)
        {
            return ReadInt64(reader, 8);
        }

        private static long ReadInt64(BinaryReader reader, int count)
        {
            long value = 0;
            for (var i = 0; i < count; i++) {
                value = (value << 8) | reader.ReadByte();
            }
            return value;
        }

        private static string ReadString(BinaryReader reader)
        {
            var builder = new StringBuilder();
            byte current;
            while ((current = reader.ReadByte()) != 0) {
                builder.Append((char)current);
            }
            return builder.ToString();
        }

        private static void WriteInt32(BinaryWriter writer, int value)
        {
            WriteInt64(writer, value, 4);
        }

        private static void WriteInt64(BinaryWriter writer, long value)
        {
            WriteInt64(writer, value, 8);
        }

        private static void WriteInt64(BinaryWriter writer, long value, int count)
        {
            for (var i = count - 1; i >= 0; i--) {
                writer.Write((byte)((value >> (8 * i)) & 0xFF));
            }
        }

        private static void WriteString(BinaryWriter writer, string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            writer.Write(bytes);
            writer.Write((byte)0);
        }
    }
}
