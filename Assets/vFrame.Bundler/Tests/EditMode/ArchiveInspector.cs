// ------------------------------------------------------------
//         File: ArchiveInspector.cs
//        Brief: Test-only reader of UnityFS archive headers: compression blocks, revision and type-tree flag.
//       Author: VyronLee, lwz_jz@hotmail.com
//    Copyright: Copyright (c) 2026, VyronLee
// ============================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace vFrame.Bundler.Tests.EditMode
{
    /// <summary>
    ///     Reads the real bytes of a built AssetBundle so option effects are verified from output instead of
    ///     from build success. Supports header formats that store one or two blocks-info hashes.
    /// </summary>
    public sealed class ArchiveHeader
    {
        public const int BlockNone = 0;
        public const int BlockLzma = 1;
        public const int BlockLz4 = 2;
        public const int BlockLz4Hc = 3;

        private const int NeedPaddingAtStart = 0x200;

        /// <summary>UnityFS header format version.</summary>
        public int Format { get; private set; }

        /// <summary>Player version line of the archive header.</summary>
        public string PlayerVersion { get; private set; }

        /// <summary>Revision line of the archive header; <c>0.0.0</c> once stripped.</summary>
        public string Revision { get; private set; }

        /// <summary>Total file size declared by the header.</summary>
        public long Size { get; private set; }

        /// <summary>Header flags.</summary>
        public int Flags { get; private set; }

        /// <summary>Compression code of every data block.</summary>
        public int[] BlockCompression { get; private set; } = Array.Empty<int>();

        /// <summary>Unity version stored in the first serialized file; only readable in uncompressed archives.</summary>
        public string SerializedVersion { get; private set; }

        /// <summary>Type-tree flag of the first serialized file; only readable in uncompressed archives.</summary>
        public int? TypeTree { get; private set; }

        /// <summary>
        ///     Unity revision of the first serialized file without any trailing suffix. Builtin appends a
        ///     suffix to the line when type trees are disabled; the revision itself is what matters.
        /// </summary>
        public string EffectiveVersion => SerializedVersion == null ? null : SerializedVersion.Split('\n')[0];

        /// <summary>Parses one archive from disk.</summary>
        /// <param name="path">Archive file to read.</param>
        /// <returns>The parsed header.</returns>
        public static ArchiveHeader Read(string path)
        {
            var bytes = File.ReadAllBytes(path);
            using (var stream = new MemoryStream(bytes, false))
            using (var reader = new BinaryReader(stream, Encoding.UTF8)) {
                var signature = Encoding.ASCII.GetString(reader.ReadBytes(8));
                if (signature != "UnityFS\0") {
                    throw new InvalidDataException($"'{path}' is not a UnityFS archive.");
                }

                var header = new ArchiveHeader {
                    Format = ReadInt32(reader),
                    PlayerVersion = ReadString(reader),
                    Revision = ReadString(reader)
                };
                header.Size = ReadInt64(reader);
                var compressedInfoSize = ReadInt32(reader);
                var uncompressedInfoSize = ReadInt32(reader);
                header.Flags = ReadInt32(reader);
                var headerSize = (int)stream.Position;
                if (header.Size != bytes.Length) {
                    throw new InvalidDataException(
                        $"'{path}' declares {header.Size} bytes but holds {bytes.Length}.");
                }

                var padded = (header.Flags & NeedPaddingAtStart) != 0;
                var infoStart = padded ? Align(headerSize) : headerSize;
                var infoCompressed = (header.Flags & 0x3F) != 0;
                var infoOffset = infoStart;
                var infoBytes = new byte[compressedInfoSize];
                Array.Copy(bytes, infoOffset, infoBytes, 0, compressedInfoSize);
                var info = infoCompressed
                    ? Lz4Decode(infoBytes, uncompressedInfoSize)
                    : infoBytes;

                var blocks = ReadBlocks(info);
                header.BlockCompression = blocks;
                if (blocks.Length > 0 && blocks[0] == BlockNone) {
                    var dataStart = padded ? Align(infoStart + compressedInfoSize) : infoStart + compressedInfoSize;
                    stream.Position = dataStart;
                    ReadSerializedHeader(reader, header);
                }

                return header;
            }
        }

        private static int[] ReadBlocks(byte[] info)
        {
            foreach (var hashSize in new[] { 16, 32 }) {
                var position = hashSize;
                var count = ReadBigEndianInt32(info, position);
                if (count <= 0 || count > 1024 || position + 4 + count * 10 > info.Length) {
                    continue;
                }

                var blocks = new int[count];
                position += 4;
                for (var i = 0; i < count; i++) {
                    blocks[i] = ReadBigEndianInt16(info, position + 8) & 0x3F;
                    position += 10;
                }

                if (EndsWithNodes(info, position)) {
                    return blocks;
                }
            }

            throw new InvalidDataException("Blocks info does not match any known UnityFS layout.");
        }

        private static bool EndsWithNodes(byte[] info, int position)
        {
            var count = ReadBigEndianInt32(info, position);
            position += 4;
            for (var i = 0; i < count; i++) {
                position += 20;
                while (position < info.Length && info[position] != 0) {
                    position++;
                }

                position++;
            }

            return count >= 0 && position == info.Length;
        }

        private static void ReadSerializedHeader(BinaryReader reader, ArchiveHeader header)
        {
            reader.ReadInt32(); // metadata size
            reader.ReadInt32(); // file size
            var version = ReadInt32(reader);
            reader.ReadInt32(); // data offset
            reader.ReadByte(); // endianness
            reader.ReadBytes(3);
            if (version >= 22) {
                reader.ReadBytes(28);
            }

            header.SerializedVersion = ReadString(reader);
            ReadInt32(reader); // target platform
            header.TypeTree = reader.ReadByte();
        }

        private static int Align(int offset)
        {
            return (offset + 15) / 16 * 16;
        }

        private static int ReadInt32(BinaryReader reader)
        {
            return (int)ReadBigEndian(reader.ReadBytes(4), 0, 4);
        }

        private static long ReadInt64(BinaryReader reader)
        {
            return ReadBigEndian(reader.ReadBytes(8), 0, 8);
        }

        private static int ReadBigEndianInt32(byte[] bytes, int offset)
        {
            return (int)ReadBigEndian(bytes, offset, 4);
        }

        private static int ReadBigEndianInt16(byte[] bytes, int offset)
        {
            return (int)ReadBigEndian(bytes, offset, 2);
        }

        private static long ReadBigEndian(byte[] bytes, int offset, int count)
        {
            long value = 0;
            for (var i = 0; i < count; i++) {
                value = (value << 8) | bytes[offset + i];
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

        private static byte[] Lz4Decode(byte[] source, int outputSize)
        {
            var output = new byte[outputSize];
            var sourceIndex = 0;
            var outputIndex = 0;
            while (sourceIndex < source.Length) {
                var token = source[sourceIndex++];
                var literals = token >> 4;
                if (literals == 15) {
                    byte extra;
                    do {
                        extra = source[sourceIndex++];
                        literals += extra;
                    } while (extra == 255);
                }

                Array.Copy(source, sourceIndex, output, outputIndex, literals);
                sourceIndex += literals;
                outputIndex += literals;
                if (sourceIndex >= source.Length) {
                    break;
                }

                var offset = source[sourceIndex] | (source[sourceIndex + 1] << 8);
                sourceIndex += 2;
                var match = token & 0xF;
                if (match == 15) {
                    byte extra;
                    do {
                        extra = source[sourceIndex++];
                        match += extra;
                    } while (extra == 255);
                }

                match += 4;
                var reference = outputIndex - offset;
                for (var i = 0; i < match; i++) {
                    output[outputIndex + i] = output[reference + i];
                }

                outputIndex += match;
            }

            return output;
        }
    }
}
