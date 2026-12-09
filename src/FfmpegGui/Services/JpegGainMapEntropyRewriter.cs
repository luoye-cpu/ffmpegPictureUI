using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using FfmpegGui.Models;

namespace FfmpegGui.Services;

/// <summary>
/// “仅熵编码优化”的 GainMap/MPF 分支：把 Ultra HDR JPEG 拆成主图 + 增益图，
/// 两张图各自走 jpegtran 的 Huffman 重写，再重建 MPF 偏移。
/// <para>
/// 边界：不重做 DCT / 量化表 / 采样 / 尺寸；只重写 Huffman、清理两图各自的 EXIF 缩略图
/// （基础档）或额外重复段/尾随/Fill（激进档），并按目标承载重写 GainMap 元数据。
/// </para>
/// <para>
/// 为什么必须重建 MPF：jpegtran 只改主图长度，MPEntry 里的副图 offset/size 不会跟着变；
/// 旧 APP2 原样复制会让副图偏移失效，极端情况下副图会被当成 EOI 后尾随数据。
/// </para>
/// </summary>
internal static class JpegGainMapEntropyRewriter
{
    private const string XmpNamespace = "http://ns.adobe.com/xap/1.0/\0";
    private const string IsoNamespace = "urn:iso:std:iso:ts:21496:-1";

    public static async Task<JpegEntropyResult> RunAsync(
        string inputPath,
        string outputPath,
        FfmpegOptions options,
        bool allowOverwriteExisting,
        StringBuilder logs,
        CancellationToken ct,
        bool captureCandidate = false)
    {
        void Log(string line)
        {
            logs.AppendLine(line);
        }

        JpegEntropyResult Fail(string message)
        {
            Log("[jpeg-entropy] " + message);
            return new JpegEntropyResult
            {
                Success = false,
                Error = message,
                SourceBytes = SafeLength(inputPath),
                OutputBytes = 0,
                Log = logs.ToString(),
            };
        }

        try
        {
            if (string.IsNullOrWhiteSpace(inputPath) || !File.Exists(inputPath))
                return Fail("输入文件不存在");
            if (string.IsNullOrWhiteSpace(outputPath))
                return Fail("输出路径为空");
            if (options.EnableMaxDimension || options.EnableThumbnail)
                return Fail("缩放/缩略图需要重新编码像素，不能与 GainMap 熵编码优化同时启用");
            if (options.MetadataMode != MetadataMode.PreserveAll)
                return Fail("GainMap 熵编码优化要求保留全部元数据；剥离元数据会破坏源结构");
            if (options.ColorStrategy is ColorStrategy.BakeCicpOnly or ColorStrategy.Manual)
                return Fail("GainMap 熵编码优化不写 CICP、不做手动色彩转换；请使用推荐/携带策略");

            var exe = JpegEntropyService.DetectedPath;
            if (string.IsNullOrWhiteSpace(exe))
                return Fail("未找到 jpegtran.exe（应位于 PLAN/artifacts）；请重新打包或安装随包工具链");

            var mode = (options.JpegEntropyGainMapMetadata ?? GainMapEncoder.GainMapMetadataDefault)
                .Trim().ToLowerInvariant();
            if (mode is not ("iso" or "xmp" or "both"))
                return Fail($"未知 GainMap 元数据承载: {mode}（可选 iso / xmp / both）");
            var writeIso = mode is "iso" or "both";
            var writeXmp = mode is "xmp" or "both";

            var sourceBytes = await File.ReadAllBytesAsync(inputPath, ct).ConfigureAwait(false);
            var container = GainMapDecoder.JpegContainer.Parse(sourceBytes);
            if (container == null)
                return Fail("无法解析 JPEG 容器（缺少 SOI）");
            if (container.Images.Count != 2)
                return Fail($"GainMap 熵编码只支持恰好 2 张图；源含 {container.Images.Count} 张");

            var primary = container.GetPrimaryImage();
            var secondary = container.GetSecondaryImage();
            if (primary is not { } pri || secondary is not { } sec)
                return Fail("GainMap 容器缺少主图或增益图");
            if (pri.W <= 0 || pri.H <= 0 || sec.W <= 0 || sec.H <= 0)
                return Fail("GainMap 主图/增益图尺寸不可解析");
            // Ultra HDR 也允许 1:1 的增益图（本仓样例就是 400x300 对 400x300）；只校验同比例，
            // 不把“必须降采样”当硬条件。真正的判据是主图/增益图各自的 ISO/XMP 增益元数据。
            if (Math.Abs((double)pri.W / pri.H - (double)sec.W / sec.H) / ((double)pri.W / pri.H) > 0.05)
                return Fail("GainMap 增益图与主图宽高比不一致；拒绝按 GainMap 重写");

            var primaryBytes = Slice(sourceBytes, pri.Start, pri.Length);
            var secondaryBytes = Slice(sourceBytes, sec.Start, sec.Length);
            var primaryXmp = FindXmp(primaryBytes, requireGainMap: false);
            var secondaryGainXmp = FindXmp(secondaryBytes, requireGainMap: true);
            var secondaryIso = FindIso(secondaryBytes);

            GainMapDecoder.GainMapMetadata? meta = container.IsoMetadata;
            string metaSource = meta != null ? "ISO 21496-1" : "";
            if (meta == null && secondaryGainXmp != null)
            {
                meta = TryParseXmpMetadata(secondaryGainXmp, sec.Components);
                if (meta != null) metaSource = "次图 XMP";
            }
            if (meta == null && primaryXmp != null && ContainsGainMapXmp(primaryXmp))
            {
                meta = TryParseXmpMetadata(primaryXmp, sec.Components);
                if (meta != null) metaSource = "主图 XMP";
            }
            if (meta == null)
                return Fail("GainMap 容器缺少可解析的 ISO/XMP 增益元数据；拒绝在无损路径上猜测参数");

            Log($"[jpeg-entropy] GainMap container: primary {pri.W}x{pri.H} {pri.Length} B, " +
                $"gain {sec.W}x{sec.H} {sec.Length} B, metadata={metaSource}, channels={meta.Channels}");

            var scope = options.JpegEntropyLevel == JpegEntropyLevel.Aggressive
                ? JpegMetadataCleanupScope.Full
                : JpegMetadataCleanupScope.ThumbnailOnly;
            var aggressive = options.JpegEntropyLevel == JpegEntropyLevel.Aggressive;

            // 主图：保留非增益元数据与 XMP；去掉旧 MPF/ISO，XMP 的 Item:Length 在最终副图长度确定后修补。
            var cleanPrimary = WithoutMpfAndIso(primaryBytes);
            if (cleanPrimary == null) return Fail("主图缺少 SOS，无法拆段");
            var optimizedPrimary = await OptimizeOneAsync(exe, cleanPrimary, scope, "primary", aggressive, Log, ct)
                .ConfigureAwait(false);
            if (optimizedPrimary.Data == null)
                return Fail("主图熵编码失败：" + optimizedPrimary.Error);

            // 增益图：去掉旧 MPF/ISO/增益 XMP；按目标承载重新插入元数据。
            var cleanSecondary = WithoutMpfAndIsoAndGainXmp(secondaryBytes);
            if (cleanSecondary == null) return Fail("增益图缺少 SOS，无法拆段");
            var optimizedSecondary = await OptimizeOneAsync(exe, cleanSecondary, scope, "gain", aggressive, Log, ct)
                .ConfigureAwait(false);
            if (optimizedSecondary.Data == null)
                return Fail("增益图熵编码失败：" + optimizedSecondary.Error);

            byte[]? secondaryXmp = writeXmp ? (secondaryGainXmp ?? GainMapEncoder.BuildSecondaryXmpMetadata(meta)) : null;
            byte[]? secondaryIsoPayload = writeIso
                ? (secondaryIso ?? GainMapEncoder.BuildIso21496Metadata(meta))
                : null;
            var secondaryFinal = InsertMetadata(optimizedSecondary.Data, secondaryXmp, secondaryIsoPayload);
            if (secondaryFinal == null) return Fail("增益图缺少 SOS，无法插入 GainMap 元数据");

            // 主图 XMP：源有就修补 Item:Length；源没有且输出 XMP 时补一份最小主图 XMP。
            var primaryXmpOut = primaryXmp;
            if (writeXmp && primaryXmpOut == null)
            {
                primaryXmpOut = GainMapEncoder.BuildPrimaryXmpMetadata(meta,
                    pri.W, pri.H, sec.W, sec.H, secondaryFinal.Length);
            }
            if (primaryXmpOut != null)
                primaryXmpOut = PatchItemLength(primaryXmpOut, secondaryFinal.Length);

            var primaryFinal = RewritePrimary(optimizedPrimary.Data, primaryXmpOut, addXmpIfMissing: writeXmp);
            if (primaryFinal == null) return Fail("主图缺少 SOS，无法重建 MPF");

            int sos = FindSos(primaryFinal);
            if (sos < 0) return Fail("主图缺少 SOS，无法重建 MPF");
            const int mpfSegmentBytes = 4 + 86;
            var primarySize = primaryFinal.Length + mpfSegmentBytes;
            var mpfDataStart = sos + 8; // APP2 marker(2)+length(2)+"MPF\0"(4)
            var gainOffset = primarySize - mpfDataStart;
            if (gainOffset <= 0) return Fail("MPF 偏移计算非法");

            var mpf = GainMapEncoder.BuildMpf(gainOffset, secondaryFinal.Length, primarySize);
            var outputBytes = AssembleContainer(primaryFinal, sos, mpf, secondaryFinal);
            if (outputBytes == null) return Fail("GainMap 容器重组失败");

            var check = GainMapDecoder.JpegContainer.Parse(outputBytes);
            if (check == null || check.Images.Count != 2)
                return Fail("重组后的容器不是两张图");
            var checkSecondary = check.GetSecondaryImage();
            if (check.Images[0].Length != primarySize || checkSecondary is not { } checkSec ||
                checkSec.Start != primarySize || checkSec.Length != secondaryFinal.Length)
            {
                return Fail("重组后的 MPF 偏移/长度与主图边界不一致");
            }
            if (writeIso && check.IsoMetadata == null)
                return Fail("重组后的容器缺少 ISO 21496-1 元数据");
            if (writeXmp && FindXmp(Slice(outputBytes, checkSec.Start, checkSec.Length), true) == null)
                return Fail("重组后的增益图缺少 hdrgm XMP");

            var structureError = JpegEntropyService.ValidateSingleImage(primaryBytes, Slice(outputBytes, 0, primarySize));
            if (structureError != null) return Fail("主图结构复核失败：" + structureError);
            structureError = JpegEntropyService.ValidateSingleImage(
                secondaryBytes, Slice(outputBytes, primarySize, secondaryFinal.Length));
            if (structureError != null) return Fail("增益图结构复核失败：" + structureError);

            if (!captureCandidate)
            {
                var outDir = Path.GetDirectoryName(Path.GetFullPath(outputPath));
                if (!string.IsNullOrWhiteSpace(outDir)) Directory.CreateDirectory(outDir);
                await File.WriteAllBytesAsync(outputPath, outputBytes, ct).ConfigureAwait(false);
                Log($"[jpeg-entropy] GainMap delivered {outputPath} ({sourceBytes.Length} -> {outputBytes.Length} B), " +
                    $"metadata={mode}, MPF primary={primarySize} B gain={secondaryFinal.Length} B offset={gainOffset}");
            }
            else
            {
                Log($"[jpeg-entropy] GainMap candidate captured in memory ({sourceBytes.Length} -> {outputBytes.Length} B), " +
                    $"metadata={mode}, MPF primary={primarySize} B gain={secondaryFinal.Length} B offset={gainOffset}");
            }

            return new JpegEntropyResult
            {
                Success = true,
                Status = aggressive
                    ? $"已完成（GainMap 激进档：两图熵编码 + 元数据 {mode.ToUpperInvariant()}）"
                    : $"已完成（GainMap 基础档：两图熵编码 + 元数据 {mode.ToUpperInvariant()}）",
                SourceBytes = sourceBytes.Length,
                OutputBytes = outputBytes.Length,
                SourceHadIcc = FindIcc(primaryBytes) != null,
                OutputHasIcc = FindIcc(Slice(outputBytes, 0, primarySize)) != null,
                AggressiveMetadataCleanup = aggressive,
                RemovedExifThumbnailBytes = optimizedPrimary.RemovedExifThumbnailBytes +
                                             optimizedSecondary.RemovedExifThumbnailBytes,
                RemovedDuplicateSegments = optimizedPrimary.RemovedDuplicateSegments +
                                           optimizedSecondary.RemovedDuplicateSegments,
                RemovedDuplicateBytes = optimizedPrimary.RemovedDuplicateBytes +
                                        optimizedSecondary.RemovedDuplicateBytes,
                TrimmedTrailingBytes = optimizedPrimary.TrimmedTrailingBytes +
                                       optimizedSecondary.TrimmedTrailingBytes,
                RemovedFillBytes = optimizedPrimary.RemovedFillBytes + optimizedSecondary.RemovedFillBytes,
                MetadataSavedBytes = optimizedPrimary.MetadataSavedBytes + optimizedSecondary.MetadataSavedBytes,
                Command = BuildPreview(exe, mode),
                Log = logs.ToString(),
                CandidateBytes = captureCandidate ? outputBytes : null,
            };
        }
        catch (OperationCanceledException)
        {
            return Fail("已取消");
        }
        catch (Exception ex)
        {
            return Fail(ex.Message);
        }
    }

    private static async Task<OptimizedImage> OptimizeOneAsync(string exe, byte[] input,
        JpegMetadataCleanupScope scope, string label, bool aggressive, Action<string> log, CancellationToken ct)
    {
        var progressive = ProbeProgressive(input);
        var args = new List<string> { "-copy", "all", "-optimize" };
        if (progressive) args.Add("-progressive");
        var (exitCode, candidate, stderr) = await JpegEntropyService
            .RunProcessWithInputAsync(exe, args, input, ct).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(stderr))
            log($"[jpeg-entropy] GainMap {label} stderr: {stderr.Trim()}");
        if (exitCode != 0)
            return new OptimizedImage { Error = $"jpegtran 退出码 {exitCode}" };
        if (candidate.Length < 4 || candidate[0] != 0xFF || candidate[1] != 0xD8)
            return new OptimizedImage { Error = "jpegtran 未写出有效候选" };

        var structure = JpegEntropyService.ValidateSingleImage(input, candidate);
        if (structure != null)
            return new OptimizedImage { Error = "jpegtran 后结构变化：" + structure };

        var before = candidate.Length;
        var cleaned = JpegMetadataOptimizer.Optimize(candidate, scope, out var cleanup);
        structure = JpegEntropyService.ValidateSingleImage(input, cleaned);
        if (structure != null)
            return new OptimizedImage { Error = "元数据清理后结构变化：" + structure };

        if (cleanup.Changed)
            log($"[jpeg-entropy] GainMap {label} {(aggressive ? "aggressive" : "basic")} cleanup: " +
                $"{before} -> {cleaned.Length} B");
        return new OptimizedImage
        {
            Data = cleaned,
            RemovedExifThumbnailBytes = cleanup.RemovedExifThumbnailBytes,
            RemovedDuplicateSegments = cleanup.RemovedDuplicateSegments,
            RemovedDuplicateBytes = cleanup.RemovedDuplicateBytes,
            TrimmedTrailingBytes = cleanup.TrimmedTrailingBytes,
            RemovedFillBytes = cleanup.RemovedFillBytes,
            MetadataSavedBytes = cleanup.TotalSaved,
        };
    }

    private static byte[]? RewritePrimary(byte[] jpeg, byte[]? xmp, bool addXmpIfMissing)
    {
        var segments = ParseHeader(jpeg, out var sos);
        if (segments == null || sos < 0) return null;
        var ms = new MemoryStream(jpeg.Length + (xmp?.Length ?? 0) + 64);
        ms.Write(jpeg, 0, 2); // SOI
        var xmpWritten = false;
        foreach (var s in segments)
        {
            if (s.Marker == 0xE2 && IsMpf(jpeg, s))
                continue;
            if (s.Marker == 0xE2 && IsIso(jpeg, s))
                continue;
            if (s.Marker == 0xE1 && IsXmp(jpeg, s) && xmp != null)
            {
                WriteSegment(ms, 0xE1, xmp);
                xmpWritten = true;
                continue;
            }
            ms.Write(jpeg, s.PrefixStart, s.End - s.PrefixStart);
        }
        if (xmp != null && addXmpIfMissing && !xmpWritten)
            WriteSegment(ms, 0xE1, xmp);
        ms.Write(jpeg, sos, jpeg.Length - sos);
        return ms.ToArray();
    }

    private static byte[]? WithoutMpfAndIso(byte[] jpeg)
    {
        var segments = ParseHeader(jpeg, out var sos);
        if (segments == null || sos < 0) return null;
        var ms = new MemoryStream(jpeg.Length);
        ms.Write(jpeg, 0, 2);
        foreach (var s in segments)
        {
            if (s.Marker == 0xE2 && (IsMpf(jpeg, s) || IsIso(jpeg, s))) continue;
            ms.Write(jpeg, s.PrefixStart, s.End - s.PrefixStart);
        }
        ms.Write(jpeg, sos, jpeg.Length - sos);
        return ms.ToArray();
    }

    private static byte[]? WithoutMpfAndIsoAndGainXmp(byte[] jpeg)
    {
        var segments = ParseHeader(jpeg, out var sos);
        if (segments == null || sos < 0) return null;
        var ms = new MemoryStream(jpeg.Length);
        ms.Write(jpeg, 0, 2);
        foreach (var s in segments)
        {
            if (s.Marker == 0xE2 && (IsMpf(jpeg, s) || IsIso(jpeg, s))) continue;
            if (s.Marker == 0xE1 && IsXmp(jpeg, s) && ContainsGainMapXmp(ReadSegmentPayload(jpeg, s)))
                continue;
            ms.Write(jpeg, s.PrefixStart, s.End - s.PrefixStart);
        }
        ms.Write(jpeg, sos, jpeg.Length - sos);
        return ms.ToArray();
    }

    private static byte[]? InsertMetadata(byte[] jpeg, byte[]? xmp, byte[]? isoPayload)
    {
        var segments = ParseHeader(jpeg, out var sos);
        if (segments == null || sos < 0) return null;
        var ms = new MemoryStream(jpeg.Length + (xmp?.Length ?? 0) + (isoPayload?.Length ?? 0) + 64);
        ms.Write(jpeg, 0, 2); // SOI
        if (xmp != null) WriteSegment(ms, 0xE1, xmp);
        if (isoPayload != null)
        {
            var ns = Encoding.ASCII.GetBytes(IsoNamespace + "\0");
            var payload = new byte[ns.Length + isoPayload.Length];
            Array.Copy(ns, 0, payload, 0, ns.Length);
            Array.Copy(isoPayload, 0, payload, ns.Length, isoPayload.Length);
            WriteSegment(ms, 0xE2, payload);
        }
        ms.Write(jpeg, 2, jpeg.Length - 2);
        return ms.ToArray();
    }

    private static byte[]? AssembleContainer(byte[] primary, int sos, byte[] mpf, byte[] secondary)
    {
        var ms = new MemoryStream(primary.Length + 4 + mpf.Length + secondary.Length);
        ms.Write(primary, 0, sos);
        WriteSegment(ms, 0xE2, mpf);
        ms.Write(primary, sos, primary.Length - sos);
        ms.Write(secondary, 0, secondary.Length);
        return ms.ToArray();
    }

    private static byte[]? FindXmp(byte[] jpeg, bool requireGainMap)
    {
        var segments = ParseHeader(jpeg, out _);
        if (segments == null) return null;
        foreach (var s in segments)
        {
            if (s.Marker != 0xE1 || !IsXmp(jpeg, s)) continue;
            var payload = ReadSegmentPayload(jpeg, s);
            if (!requireGainMap || ContainsGainMapXmp(payload)) return payload;
        }
        return null;
    }

    private static byte[]? FindIso(byte[] jpeg)
    {
        var segments = ParseHeader(jpeg, out _);
        if (segments == null) return null;
        foreach (var s in segments)
            if (s.Marker == 0xE2 && IsIso(jpeg, s)) return ReadIsoPayload(jpeg, s);
        return null;
    }

    private static byte[]? FindIcc(byte[] jpeg)
    {
        var segments = ParseHeader(jpeg, out _);
        if (segments == null) return null;
        foreach (var s in segments)
        {
            if (s.Marker != 0xE2) continue;
            var payload = ReadSegmentPayload(jpeg, s);
            if (payload.Length > 12 && payload[0] == (byte)'I' && payload[1] == (byte)'C' &&
                payload[2] == (byte)'C' && payload[3] == 0)
                return payload;
        }
        return null;
    }

    private static List<Segment>? ParseHeader(byte[] jpeg, out int sos)
    {
        sos = -1;
        if (jpeg.Length < 4 || jpeg[0] != 0xFF || jpeg[1] != 0xD8) return null;
        var list = new List<Segment>();
        int p = 2;
        while (p + 1 < jpeg.Length)
        {
            if (jpeg[p] != 0xFF) { p++; continue; }
            byte m = jpeg[p + 1];
            if (m == 0xFF || m == 0x00) { p++; continue; }
            if (m == 0xDA) { sos = p; break; }
            if (m == 0x01 || (m >= 0xD0 && m <= 0xD8))
            {
                list.Add(new Segment(p, p + 2, m));
                p += 2;
                continue;
            }
            if (p + 3 >= jpeg.Length) return null;
            int len = (jpeg[p + 2] << 8) | jpeg[p + 3];
            if (len < 2 || p + 2 + len > jpeg.Length) return null;
            list.Add(new Segment(p, p + 2 + len, m));
            p += 2 + len;
        }
        return sos >= 0 ? list : null;
    }

    private static int FindSos(byte[] jpeg)
    {
        var segments = ParseHeader(jpeg, out var sos);
        return segments == null ? -1 : sos;
    }

    private static bool IsMpf(byte[] jpeg, Segment s)
    {
        if (s.Marker != 0xE2) return false;
        var payload = ReadSegmentPayload(jpeg, s);
        return payload.Length >= 4 && payload[0] == (byte)'M' && payload[1] == (byte)'P' &&
               payload[2] == (byte)'F' && payload[3] == 0;
    }

    private static bool IsIso(byte[] jpeg, Segment s)
    {
        if (s.Marker != 0xE2) return false;
        var payload = ReadSegmentPayload(jpeg, s);
        var ns = Encoding.ASCII.GetBytes(IsoNamespace);
        if (payload.Length <= ns.Length) return false;
        for (int i = 0; i < ns.Length; i++) if (payload[i] != ns[i]) return false;
        return payload[ns.Length] == 0;
    }

    private static bool IsXmp(byte[] jpeg, Segment s)
    {
        if (s.Marker != 0xE1) return false;
        var payload = ReadSegmentPayload(jpeg, s);
        var ns = Encoding.ASCII.GetBytes(XmpNamespace);
        if (payload.Length < ns.Length) return false;
        for (int i = 0; i < ns.Length; i++) if (payload[i] != ns[i]) return false;
        return true;
    }

    private static bool ContainsGainMapXmp(byte[] payload)
    {
        if (payload.Length == 0) return false;
        var text = Encoding.UTF8.GetString(payload);
        return text.Contains("hdrgm", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("GainMap", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("hdr-gain-map", StringComparison.OrdinalIgnoreCase);
    }

    private static byte[] ReadSegmentPayload(byte[] jpeg, Segment s)
    {
        int len = (jpeg[s.MarkerIndex + 2] << 8) | jpeg[s.MarkerIndex + 3];
        return Slice(jpeg, s.MarkerIndex + 4, len - 2);
    }

    private static byte[]? ReadIsoPayload(byte[] jpeg, Segment s)
    {
        var payload = ReadSegmentPayload(jpeg, s);
        var ns = Encoding.ASCII.GetBytes(IsoNamespace + "\0");
        if (payload.Length <= ns.Length) return null;
        for (int i = 0; i < ns.Length; i++) if (payload[i] != ns[i]) return null;
        return Slice(payload, ns.Length, payload.Length - ns.Length);
    }

    private static byte[] PatchItemLength(byte[] xmp, long secondaryLength)
    {
        var text = Encoding.UTF8.GetString(xmp);
        var patched = Regex.Replace(text,
            "(Item:Length\\s*=\\s*\")\\d+(\")",
            "$1" + secondaryLength.ToString(CultureInfo.InvariantCulture) + "$2",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return Encoding.UTF8.GetBytes(patched);
    }

    private static GainMapDecoder.GainMapMetadata? TryParseXmpMetadata(byte[] payload, int primaryComponents)
    {
        try
        {
            var text = Encoding.UTF8.GetString(payload);
            int start = text.IndexOf("<?xpacket", StringComparison.Ordinal);
            if (start < 0) start = text.IndexOf("<x:xmpmeta", StringComparison.Ordinal);
            if (start < 0) return null;
            var doc = XDocument.Parse(text.Substring(start), LoadOptions.PreserveWhitespace);
            XNamespace rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";
            XNamespace hdrgm = "http://ns.adobe.com/hdr-gain-map/1.0/";
            var desc = doc.Descendants(rdf + "Description").FirstOrDefault();
            if (desc == null) return null;

            float[]? Read(string name)
            {
                var el = desc.Element(hdrgm + name);
                if (el != null)
                {
                    var lis = el.Descendants(rdf + "li").ToList();
                    if (lis.Count > 0)
                        return lis.Select(x => ParseFloat(x.Value)).Where(x => x.HasValue).Select(x => x!.Value).ToArray();
                    var scalar = ParseFloat(el.Value);
                    return scalar.HasValue ? new[] { scalar.Value } : null;
                }
                var attr = desc.Attribute(hdrgm + name);
                if (attr != null)
                {
                    var scalar = ParseFloat(attr.Value);
                    return scalar.HasValue ? new[] { scalar.Value } : null;
                }
                return null;
            }

            int ReadInt(string name, int fallback)
            {
                var arr = Read(name);
                return arr is { Length: > 0 } ? (int)MathF.Round(arr[0]) : fallback;
            }

            bool ReadBool(string name, bool fallback)
            {
                var el = desc.Element(hdrgm + name)?.Value ?? desc.Attribute(hdrgm + name)?.Value;
                return bool.TryParse(el, out var b) ? b : fallback;
            }

            var max = Read("GainMapMax");
            if (max == null || max.Length == 0) return null;
            var min = Read("GainMapMin") ?? new[] { 0f };
            var gamma = Read("Gamma") ?? new[] { 1f };
            var offSdr = Read("OffsetSDR") ?? new[] { 1f / 64f };
            var offHdr = Read("OffsetHDR") ?? new[] { 1f / 64f };
            int channels = ReadInt("Channels", Math.Max(max.Length, primaryComponents >= 3 ? 3 : 1));
            if (channels is not (1 or 3)) channels = max.Length >= 3 ? 3 : 1;
            var meta = new GainMapDecoder.GainMapMetadata
            {
                Channels = channels,
                HdrCapacityMin = Read("HDRCapacityMin")?[0] ?? 0f,
                HdrCapacityMax = Read("HDRCapacityMax")?[0] ?? max[0],
                BaseRenditionIsHdr = ReadBool("BaseRenditionIsHDR", false) ||
                                      ReadBool("BaseRenditionIsHdr", false),
                UseBaseColorSpace = true,
            };
            for (int c = 0; c < channels; c++)
            {
                meta.GainMapMinC[c] = Pick(min, c);
                meta.GainMapMaxC[c] = Pick(max, c);
                meta.GammaC[c] = Pick(gamma, c);
                meta.OffsetSdrC[c] = Pick(offSdr, c);
                meta.OffsetHdrC[c] = Pick(offHdr, c);
            }
            return meta;
        }
        catch
        {
            return null;
        }
    }

    private static float Pick(float[] values, int c)
        => values.Length == 0 ? 0f : values[Math.Min(c, values.Length - 1)];

    private static float? ParseFloat(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var t = s.Trim();
        return float.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
    }

    private static bool ProbeProgressive(byte[] jpeg)
    {
        var segments = ParseHeader(jpeg, out _);
        if (segments == null) return false;
        foreach (var s in segments)
            if (s.Marker is >= 0xC0 and <= 0xCF && s.Marker is not (0xC4 or 0xC8 or 0xCC))
                return s.Marker == 0xC2 || s.Marker == 0xC6 || s.Marker == 0xCA || s.Marker == 0xCE;
        return false;
    }

    private static void WriteSegment(Stream s, byte marker, byte[] payload)
    {
        int len = payload.Length + 2;
        if (len > 0xFFFF) throw new InvalidOperationException("JPEG 段超过 65535 字节");
        s.WriteByte(0xFF);
        s.WriteByte(marker);
        s.WriteByte((byte)(len >> 8));
        s.WriteByte((byte)(len & 0xFF));
        s.Write(payload, 0, payload.Length);
    }

    private static byte[] Slice(byte[] data, int start, int length)
    {
        var b = new byte[length];
        Array.Copy(data, start, b, 0, length);
        return b;
    }

    private static long SafeLength(string path)
    {
        try { return File.Exists(path) ? new FileInfo(path).Length : 0; }
        catch { return 0; }
    }

    private static string BuildPreview(string exe, string mode)
        => $"\"{exe}\" -copy all -optimize  [primary]\n" +
           $"\"{exe}\" -copy all -optimize  [gainmap]\n" +
           $"rebuild MPF; GainMap metadata={mode}";

    private readonly record struct Segment(int PrefixStart, int End, int Marker)
    {
        public int MarkerIndex => PrefixStart;
    }

    private sealed class OptimizedImage
    {
        public byte[]? Data;
        public string? Error;
        public int RemovedExifThumbnailBytes;
        public int RemovedDuplicateSegments;
        public int RemovedDuplicateBytes;
        public int TrimmedTrailingBytes;
        public int RemovedFillBytes;
        public int MetadataSavedBytes;
    }
}


