using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace FfmpegGui.Services
{
    /// <summary>元数据清理范围：基础档只删 EXIF 缩略图；激进档再做重复段/尾随/Fill 清理。</summary>
    public enum JpegMetadataCleanupScope
    {
        ThumbnailOnly = 0,
        Full = 1,
    }

    /// <summary>激进档的元数据/结构清理统计。只统计“真删掉的字节”，不把重排当收益。</summary>
    public sealed class JpegMetadataCleanupResult
    {
        public int OriginalBytes { get; init; }
        public int OutputBytes { get; init; }
        public int RemovedExifThumbnailBytes { get; init; }
        public int RemovedDuplicateSegments { get; init; }
        public int RemovedDuplicateBytes { get; init; }
        public int TrimmedTrailingBytes { get; init; }
        public int RemovedFillBytes { get; init; }
        public bool ExifThumbnailSkipped { get; init; }
        public string? ExifThumbnailSkipReason { get; init; }
        public bool GainMapOrMpfSeen { get; init; }

        public int TotalSaved => OriginalBytes - OutputBytes;
        public bool Changed => OutputBytes != OriginalBytes;
    }

    /// <summary>
    /// JPEG 文件级清理（不改 JPEG 编码格式）：
    /// <list type="bullet">
    /// <item>删除 EXIF IFD1 缩略图（基础档与激进档都做；仅当 IFD1 位于所有 IFD0/Exif/GPS/Interop 引用数据之后，避免搬移 MakerNote）；</item>
    /// <item><b>激进档</b>删除逐字节相同的重复 APP/COM 段（ICC/MPF/GainMap 段不参与去重）；</item>
    /// <item><b>激进档</b>截断 EOI 后的尾随数据；</item>
    /// <item><b>激进档</b>把 SOI→SOS 之间的 Marker Fill Bytes 归一为一个 0xFF。</item>
    /// </list>
    /// 熵编码数据和 EOI 后的语义数据不在本类里解码或改写。
    /// </summary>
    public static class JpegMetadataOptimizer
    {
        public static byte[] Optimize(byte[] input, out JpegMetadataCleanupResult result)
            => Optimize(input, JpegMetadataCleanupScope.Full, out result);
        private sealed class Segment
        {
            public int PrefixStart;
            public int MarkerIndex;
            public int Marker;
            public int PayloadStart;
            public int PayloadLength;
            public int End;
            public bool Standalone;
        }

        private sealed class TiffIfd
        {
            public uint Offset;
            public ushort Count;
            public uint Next;
            public int TableEnd;
            public bool HasThumbnailTag;
        }

        public static byte[] Optimize(byte[] input, JpegMetadataCleanupScope scope,
            out JpegMetadataCleanupResult result)
        {
            if (input is not { Length: >= 4 } || input[0] != 0xFF || input[1] != 0xD8)
                throw new InvalidDataException("不是 JPEG（缺少 SOI）");

            var segments = new List<Segment>();
            var fullCleanup = scope == JpegMetadataCleanupScope.Full;
            var scanStart = -1;
            var headerEoiEnd = -1;
            var eoiPrefixStart = -1;
            var pos = 2;
            while (pos < input.Length)
            {
                var prefixStart = pos;
                if (input[pos] != 0xFF) throw new InvalidDataException("JPEG 标记前出现非 0xFF 字节");
                while (pos < input.Length && input[pos] == 0xFF) pos++;
                if (pos >= input.Length) throw new InvalidDataException("JPEG 标记被截断");
                var marker = input[pos++];

                if (marker == 0xD9)
                {
                    eoiPrefixStart = prefixStart;
                    headerEoiEnd = pos;
                    break;
                }
                if (marker == 0xD8)
                {
                    // 多余 SOI：激进档只保留文件头那一个；基础档必须原样保留，保证无缩略图时逐字节不变。
                    if (!fullCleanup)
                        segments.Add(new Segment
                        {
                            PrefixStart = prefixStart,
                            MarkerIndex = pos - 1,
                            Marker = marker,
                            PayloadStart = pos,
                            PayloadLength = -1,
                            End = pos,
                            Standalone = true,
                        });
                    continue;
                }
                if (marker == 0xDA)
                {
                    scanStart = prefixStart;
                    break;
                }

                var seg = new Segment
                {
                    PrefixStart = prefixStart,
                    MarkerIndex = pos - 1,
                    Marker = marker,
                    PayloadStart = pos,
                    PayloadLength = -1,
                    End = pos,
                    Standalone = marker == 0x01 || marker is >= 0xD0 and <= 0xD7,
                };
                if (seg.Standalone)
                {
                    seg.End = pos;
                    segments.Add(seg);
                    continue;
                }

                if (pos + 2 > input.Length) throw new InvalidDataException($"JPEG 段 0x{marker:X2} 缺少长度");
                var length = (input[pos] << 8) | input[pos + 1];
                if (length < 2) throw new InvalidDataException($"JPEG 段 0x{marker:X2} 长度非法");
                var payloadStart = pos + 2;
                var payloadEnd = payloadStart + length - 2;
                if (payloadEnd > input.Length) throw new InvalidDataException($"JPEG 段 0x{marker:X2} 被截断");
                seg.PayloadStart = payloadStart;
                seg.PayloadLength = length - 2;
                seg.End = payloadEnd;
                segments.Add(seg);
                pos = payloadEnd;
            }

            int eoiEnd;
            int scanDataStart;
            if (scanStart >= 0)
            {
                scanDataStart = scanStart;
                eoiEnd = FindEoiEnd(input, scanStart);
                if (eoiEnd < 0) throw new InvalidDataException("JPEG 缺少 EOI（文件可能被截断）");
            }
            else
            {
                if (headerEoiEnd < 0) throw new InvalidDataException("JPEG 缺少 EOI（文件可能被截断）");
                scanDataStart = headerEoiEnd;
                eoiEnd = headerEoiEnd;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            var removedThumb = 0;
            var removedDupSegments = 0;
            var removedDupBytes = 0;
            var trimmedTrailing = fullCleanup ? input.Length - eoiEnd : 0;
            var removedFill = 0;
            var thumbnailSkipped = false;
            string? thumbnailSkipReason = null;
            var gainMapOrMpf = false;

            using var output = new MemoryStream(input.Length);
            output.Write(input, 0, 2); // SOI

            foreach (var seg in segments)
            {
                var payload = seg.PayloadLength >= 0
                    ? input.AsSpan(seg.PayloadStart, seg.PayloadLength)
                    : ReadOnlySpan<byte>.Empty;

                if (seg.Marker == 0xE1 && StartsWith(payload, "Exif\0\0"))
                {
                    if (TryStripExifThumbnail(payload, out var rewritten, out var saved, out var skipReason))
                    {
                        payload = rewritten;
                        removedThumb += saved;
                    }
                    else
                    {
                        thumbnailSkipped = true;
                        thumbnailSkipReason ??= skipReason;
                    }
                }

                if (seg.Marker == 0xE1 &&
                    (ContainsAscii(payload, "hdrgm") || ContainsAscii(payload, "GainMap") ||
                     ContainsAscii(payload, "21496-1")))
                    gainMapOrMpf = true;
                if (seg.Marker == 0xE2 &&
                    (StartsWith(payload, "MPF\0") || StartsWith(payload, "ICC_PROFILE\0")))
                {
                    if (StartsWith(payload, "MPF\0")) gainMapOrMpf = true;
                }

                if (fullCleanup && IsDedupeEligible(seg.Marker, payload))
                {
                    var key = $"{seg.Marker:X2}:{Convert.ToHexString(SHA256.HashData(payload))}";
                    if (!seen.Add(key))
                    {
                        removedDupSegments++;
                        removedDupBytes += seg.End - seg.PrefixStart;
                        continue;
                    }
                }

                if (fullCleanup)
                {
                    var fillCount = seg.MarkerIndex - seg.PrefixStart;
                    if (fillCount > 1) removedFill += fillCount - 1;
                    output.WriteByte(0xFF);
                    output.WriteByte((byte)seg.Marker);
                }
                else
                {
                    // 基础档只改 EXIF payload；marker 前的 Fill Bytes 原样保留。
                    output.Write(input, seg.PrefixStart, seg.MarkerIndex - seg.PrefixStart + 1);
                }
                if (seg.Standalone) continue;

                var outLength = payload.Length + 2;
                if (outLength > 0xFFFF) throw new InvalidDataException("JPEG 段超过 65535 B");
                output.WriteByte((byte)(outLength >> 8));
                output.WriteByte((byte)(outLength & 0xFF));
                output.Write(payload);
            }

            if (scanStart >= 0)
            {
                var scanEnd = fullCleanup ? eoiEnd : input.Length;
                output.Write(input, scanDataStart, scanEnd - scanDataStart);
            }
            else if (fullCleanup)
            {
                output.WriteByte(0xFF);
                output.WriteByte(0xD9);
            }
            else
            {
                // 基础档保留原 EOI（含其前的 Fill Bytes）与 EOI 后尾随数据。
                output.Write(input, eoiPrefixStart, input.Length - eoiPrefixStart);
            }

            var resultBytes = output.ToArray();
            result = new JpegMetadataCleanupResult
            {
                OriginalBytes = input.Length,
                OutputBytes = resultBytes.Length,
                RemovedExifThumbnailBytes = removedThumb,
                RemovedDuplicateSegments = removedDupSegments,
                RemovedDuplicateBytes = removedDupBytes,
                TrimmedTrailingBytes = trimmedTrailing,
                RemovedFillBytes = removedFill,
                ExifThumbnailSkipped = thumbnailSkipped,
                ExifThumbnailSkipReason = thumbnailSkipReason,
                GainMapOrMpfSeen = gainMapOrMpf,
            };
            return resultBytes;
        }

        private static bool IsDedupeEligible(int marker, ReadOnlySpan<byte> payload)
        {
            if (marker is not (>= 0xE0 and <= 0xEF) && marker != 0xFE) return false;
            // ICC 与 MPF 的 APP2 段参与结构/色彩语义，不能按“看起来一样”删除。
            if (marker == 0xE2 &&
                (StartsWith(payload, "ICC_PROFILE\0") || StartsWith(payload, "MPF\0")))
                return false;
            // Ultra HDR/GainMap XMP 不参与重复段清理。
            if (marker == 0xE1 &&
                (ContainsAscii(payload, "hdrgm") || ContainsAscii(payload, "GainMap") ||
                 ContainsAscii(payload, "21496-1")))
                return false;
            return true;
        }

        private static int FindEoiEnd(byte[] bytes, int start)
        {
            for (var i = start; i + 1 < bytes.Length; i++)
            {
                if (bytes[i] == 0xFF && bytes[i + 1] == 0xD9) return i + 2;
            }
            return -1;
        }

        private static bool TryStripExifThumbnail(
            ReadOnlySpan<byte> app1Payload, out byte[] rewrittenPayload, out int removedBytes,
            out string? skipReason)
        {
            rewrittenPayload = Array.Empty<byte>();
            removedBytes = 0;
            skipReason = null;

            const int exifHeaderLength = 6;
            if (app1Payload.Length <= exifHeaderLength + 8) return false;
            var tiff = app1Payload[exifHeaderLength..];
            if (!TryReadTiffHeader(tiff, out var littleEndian, out var ifd0Offset))
            {
                skipReason = "EXIF TIFF 头不可解析";
                return false;
            }
            if (!TryReadIfd(tiff, ifd0Offset, littleEndian, out var ifd0))
            {
                skipReason = "EXIF IFD0 不可解析";
                return false;
            }
            if (ifd0.Next == 0)
            {
                skipReason = "EXIF 无 IFD1";
                return false;
            }

            var visited = new HashSet<uint> { ifd0Offset };
            var preserveEnd = ifd0.TableEnd;
            if (!CollectReferencedEnd(tiff, ifd0, littleEndian, visited, 0, ref preserveEnd))
            {
                skipReason = "EXIF 引用数据无法完整枚举，拒绝猜测性截断";
                return false;
            }

            var ifd1Offset = ifd0.Next;
            if (ifd1Offset < preserveEnd)
            {
                skipReason = "IFD1 位于 MakerNote/Exif 数据之前，移动会破坏私有偏移";
                return false;
            }
            if (!TryReadIfd(tiff, ifd1Offset, littleEndian, out var ifd1))
            {
                skipReason = "EXIF IFD1 不可解析";
                return false;
            }
            if (!ifd1.HasThumbnailTag)
            {
                skipReason = "IFD1 不含缩略图标签";
                return false;
            }
            if (ifd1.Next != 0)
            {
                skipReason = "IFD1 之后仍有 IFD；截断会丢结构";
                return false;
            }
            if (ifd1Offset >= tiff.Length || ifd1Offset < 8)
            {
                skipReason = "IFD1 偏移越界";
                return false;
            }

            var newTiffLength = (int)ifd1Offset;
            var newTiff = tiff[..newTiffLength].ToArray();
            // IFD0 的 next IFD 指针清零；IFD1 及其缩略图数据随后整段截断。
            var nextPtr = (int)ifd0Offset + 2 + ifd0.Count * 12;
            if (nextPtr + 4 > newTiff.Length)
            {
                skipReason = "IFD0 next 指针越界";
                return false;
            }
            WriteUInt32(newTiff.AsSpan(nextPtr, 4), 0, littleEndian);

            rewrittenPayload = new byte[exifHeaderLength + newTiff.Length];
            app1Payload[..exifHeaderLength].CopyTo(rewrittenPayload);
            newTiff.CopyTo(rewrittenPayload.AsSpan(exifHeaderLength));
            removedBytes = tiff.Length - newTiff.Length;
            return removedBytes > 0;
        }

        private static bool TryReadTiffHeader(ReadOnlySpan<byte> tiff, out bool littleEndian, out uint ifd0Offset)
        {
            littleEndian = false;
            ifd0Offset = 0;
            if (tiff.Length < 8) return false;
            if (tiff[0] == (byte)'I' && tiff[1] == (byte)'I') littleEndian = true;
            else if (tiff[0] == (byte)'M' && tiff[1] == (byte)'M') littleEndian = false;
            else return false;
            if (ReadUInt16(tiff[2..4], littleEndian) != 42) return false;
            ifd0Offset = ReadUInt32(tiff[4..8], littleEndian);
            return ifd0Offset >= 8 && ifd0Offset < tiff.Length;
        }

        private static bool TryReadIfd(ReadOnlySpan<byte> tiff, uint offset, bool littleEndian, out TiffIfd ifd)
        {
            ifd = new TiffIfd { Offset = offset };
            if (offset > int.MaxValue) return false;
            var pos = (int)offset;
            if (pos + 2 > tiff.Length) return false;
            var count = ReadUInt16(tiff.Slice(pos, 2), littleEndian);
            var tableEnd = pos + 2 + count * 12 + 4;
            if (tableEnd > tiff.Length) return false;
            ifd.Count = count;
            ifd.TableEnd = tableEnd;
            ifd.Next = ReadUInt32(tiff.Slice(pos + 2 + count * 12, 4), littleEndian);
            for (var i = 0; i < count; i++)
            {
                var entry = pos + 2 + i * 12;
                var tag = ReadUInt16(tiff.Slice(entry, 2), littleEndian);
                if (tag is 0x0201 or 0x0202) ifd.HasThumbnailTag = true;
            }
            return true;
        }

        private static bool CollectReferencedEnd(
            ReadOnlySpan<byte> tiff, TiffIfd ifd, bool littleEndian, HashSet<uint> visited,
            int depth, ref int preserveEnd)
        {
            if (depth > 8) return false;
            preserveEnd = Math.Max(preserveEnd, ifd.TableEnd);
            for (var i = 0; i < ifd.Count; i++)
            {
                var entry = (int)ifd.Offset + 2 + i * 12;
                if (entry + 12 > tiff.Length) return false;
                var tag = ReadUInt16(tiff.Slice(entry, 2), littleEndian);
                var type = ReadUInt16(tiff.Slice(entry + 2, 2), littleEndian);
                var count = ReadUInt32(tiff.Slice(entry + 4, 4), littleEndian);
                var valueOffset = ReadUInt32(tiff.Slice(entry + 8, 4), littleEndian);
                var typeSize = TypeSize(type);
                if (count > 0 && typeSize == 0) return false;
                var size = (long)typeSize * count;
                if (size > 0 && size <= 4)
                    continue;
                if (size > 0)
                {
                    if (valueOffset > int.MaxValue || valueOffset + size > tiff.Length) return false;
                    preserveEnd = Math.Max(preserveEnd, (int)(valueOffset + size));
                }

                if (tag is 0x8769 or 0x8825 or 0xA005)
                {
                    if (type != 4 || count < 1 || valueOffset >= tiff.Length) return false;
                    if (!visited.Add(valueOffset)) continue;
                    if (!TryReadIfd(tiff, valueOffset, littleEndian, out var child)) return false;
                    if (!CollectReferencedEnd(tiff, child, littleEndian, visited, depth + 1, ref preserveEnd))
                        return false;
                }
            }
            return true;
        }

        private static int TypeSize(ushort type) => type switch
        {
            1 or 6 or 7 => 1,
            2 or 3 or 8 => 2,
            4 or 9 or 11 => 4,
            5 or 10 or 12 => 8,
            _ => 0,
        };

        private static ushort ReadUInt16(ReadOnlySpan<byte> b, bool littleEndian)
            => littleEndian ? BinaryPrimitives.ReadUInt16LittleEndian(b) : BinaryPrimitives.ReadUInt16BigEndian(b);

        private static uint ReadUInt32(ReadOnlySpan<byte> b, bool littleEndian)
            => littleEndian ? BinaryPrimitives.ReadUInt32LittleEndian(b) : BinaryPrimitives.ReadUInt32BigEndian(b);

        private static void WriteUInt32(Span<byte> b, uint value, bool littleEndian)
        {
            if (littleEndian) BinaryPrimitives.WriteUInt32LittleEndian(b, value);
            else BinaryPrimitives.WriteUInt32BigEndian(b, value);
        }

        private static bool StartsWith(ReadOnlySpan<byte> payload, string ascii)
        {
            var bytes = Encoding.ASCII.GetBytes(ascii);
            return payload.Length >= bytes.Length && payload[..bytes.Length].SequenceEqual(bytes);
        }

        private static bool ContainsAscii(ReadOnlySpan<byte> payload, string ascii)
        {
            var bytes = Encoding.ASCII.GetBytes(ascii);
            for (var i = 0; i + bytes.Length <= payload.Length; i++)
            {
                if (payload.Slice(i, bytes.Length).SequenceEqual(bytes)) return true;
            }
            return false;
        }
    }
}
