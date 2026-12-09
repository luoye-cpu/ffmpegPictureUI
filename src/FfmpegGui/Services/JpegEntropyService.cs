using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FfmpegGui.Models;
using FfmpegGui.Services.ColorMapping;

namespace FfmpegGui.Services
{
    /// <summary>
    /// 单张 JPEG 的原生解码布局。用于“替换源文件”模式的像素哈希：
    /// 只描述解码器应输出的原生平面，不做任何 ICC/色彩转换。
    /// </summary>
    public sealed class JpegNativeLayout
    {
        public int Width { get; init; }
        public int Height { get; init; }
        public int Components { get; init; }
        public string PixelFormat { get; init; } = "";
        public bool Progressive { get; init; }
    }

    /// <summary>jpegtran 熵编码优化的源文件摘要（只读，供 UI/日志使用）。</summary>
    public sealed class JpegEntropySourceInfo
    {
        public string FileName { get; init; } = "";
        public long FileBytes { get; init; }
        public int Width { get; init; }
        public int Height { get; init; }
        public int Components { get; init; }
        public int BitDepth { get; init; }
        public bool Progressive { get; init; }
        public string ScanType { get; init; } = "";
        public string Sampling { get; init; } = "";
        public bool HasIcc { get; init; }
        public int IccBytes { get; init; }
        public string IccVersion { get; init; } = "";
        public bool HasMpf { get; init; }
        public bool HasGainMapXmp { get; init; }
        public bool HasGainMapContainer => HasMpf || HasGainMapXmp;
        public bool GainMapHandlingEnabled { get; init; }
        public bool Supported { get; init; }
        public string? UnsupportedReason { get; init; }

        public string ShortSummary =>
            $"{Width}×{Height} · {Components} 通道 · {Sampling} · {BitDepth}-bit · {ScanType} · " +
            (HasIcc ? $"ICC {IccBytes} B" + (string.IsNullOrWhiteSpace(IccVersion) ? "" : $" v{IccVersion}") : "无 ICC") +
            (HasGainMapContainer ? " · GainMap/MPF" : "");
    }

    /// <summary>一次 JPEG 熵编码优化的结果。</summary>
    public sealed class JpegEntropyResult
    {
        public bool Success { get; init; }
        public string Status { get; init; } = "";
        public string? Error { get; init; }
        public long SourceBytes { get; init; }
        public long OutputBytes { get; init; }
        public bool UsedSourceFallback { get; init; }
        public bool EmbeddedStandardIcc { get; init; }
        public bool NormalizedStandardIcc { get; init; }
        public bool RestoredSourceIcc { get; init; }
        public bool SourceHadIcc { get; init; }
        public bool OutputHasIcc { get; init; }
        public bool AggressiveMetadataCleanup { get; init; }
        public int RemovedExifThumbnailBytes { get; init; }
        public int RemovedDuplicateSegments { get; init; }
        public int RemovedDuplicateBytes { get; init; }
        public int TrimmedTrailingBytes { get; init; }
        public int RemovedFillBytes { get; init; }
        public int MetadataSavedBytes { get; init; }
        public string? Command { get; init; }
        public string? Log { get; init; }
        /// <summary>仅替换源文件模式：不落 outputPath，直接把候选字节交给调用方。</summary>
        public byte[]? CandidateBytes { get; init; }
    }

    /// <summary>
    /// JPEG→JPEG 的**系数级**熵编码优化：只调用 jpegtran 重写 Huffman 表，
    /// 不解码 IDCT、不重算 DCT、不改量化表/采样/尺寸/位深/像素。
    ///
    /// 为什么不是自研托管熵编码器：progressive / restart / 12-bit / arithmetic / MPF 的边界
    /// 远大于收益，直接复用 libjpeg-turbo 的 jpegtran 是唯一可验证的“无损且不破坏兼容性”路径。
    /// 本服务只做三件事：**前置结构闸 + 调 jpegtran + 交付前复核**。
    /// </summary>
    public static class JpegEntropyService
    {
        private static readonly object DetectLock = new();
        private static string? _detectedPath;
        private static bool _detected;

        /// <summary>jpegtran 的绝对路径；未找到时为 null。</summary>
        public static string? DetectedPath
        {
            get
            {
                lock (DetectLock)
                {
                    if (!_detected) DetectCore();
                    return _detectedPath;
                }
            }
        }

        public static bool IsAvailable => !string.IsNullOrWhiteSpace(DetectedPath);

        public static void Detect()
        {
            lock (DetectLock) DetectCore();
        }

        public static void ClearDetectionCache()
        {
            lock (DetectLock)
            {
                _detected = false;
                _detectedPath = null;
            }
        }

        private static void DetectCore()
        {
            _detected = true;
            _detectedPath = ResolveJpegtranPath();
        }

        private static string? ResolveJpegtranPath()
        {
            // ① PLAN/artifacts（打包后的正式位置；full 包与 app 包都放这里）
            var plan = PlatformServices.TryFindInPlanFolder(PlatformServices.JpegtranName);
            if (!string.IsNullOrWhiteSpace(plan) && File.Exists(plan))
                return plan;

            // ② ffmpeg 目录同级的 artifacts/jpegtran.exe（用户把工具放在 ffmpeg 旁的常见布局）
            var ffmpegDir = AppSettingsService.Current.FfmpegDirectory;
            if (!string.IsNullOrWhiteSpace(ffmpegDir))
            {
                foreach (var candidate in new[]
                {
                    Path.Combine(ffmpegDir, PlatformServices.JpegtranName),
                    Path.Combine(ffmpegDir, "artifacts", PlatformServices.JpegtranName),
                })
                {
                    if (File.Exists(candidate)) return candidate;
                }
            }

            // ③ 程序目录 / 程序目录/artifacts
            var baseDir = AppContext.BaseDirectory;
            foreach (var candidate in new[]
            {
                Path.Combine(baseDir, PlatformServices.JpegtranName),
                Path.Combine(baseDir, "artifacts", PlatformServices.JpegtranName),
            })
            {
                if (File.Exists(candidate)) return candidate;
            }

            // ④ PATH
            var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    var candidate = Path.Combine(dir.Trim(), PlatformServices.JpegtranName);
                    if (File.Exists(candidate)) return candidate;
                }
                catch (Exception)
                {
                    // PATH 里的畸形项不影响后续查找
                }
            }

            return null;
        }

        /// <summary>快速读取源文件结构（只读到第一段 SOS 前，不扫熵编码数据）。</summary>
        public static JpegEntropySourceInfo Inspect(string inputPath, bool allowGainMap = false)
        {
            var probe = ProbeCore(inputPath, stopAtFirstSos: true, CancellationToken.None);
            var sampling = DescribeSampling(probe);
            var (supported, reason) = EvaluateSupport(probe);
            var gainMap = probe.HasMpf || probe.HasGainMapXmp;
            if (allowGainMap && gainMap)
            {
                // 快速 Inspect 只读到第一段 SOS 前，无法在这里证明副图/MPF 一定有效；
                // 先如实标成“将按 GainMap 处理”，真正执行时仍由 RunAsync 的容器校验 fail-closed。
                supported = true;
                reason = null;
            }
            return new JpegEntropySourceInfo
            {
                FileName = Path.GetFileName(inputPath),
                FileBytes = probe.FileBytes,
                Width = probe.Width,
                Height = probe.Height,
                Components = probe.Components,
                BitDepth = probe.Precision,
                Progressive = probe.Progressive,
                ScanType = probe.ScanType,
                Sampling = sampling,
                HasIcc = probe.IccBytes is { Length: > 0 },
                IccBytes = probe.IccBytes?.Length ?? 0,
                IccVersion = probe.IccBytes is { Length: > 0 } ? IccVersionString(probe.IccBytes) : "",
                HasMpf = probe.HasMpf,
                HasGainMapXmp = probe.HasGainMapXmp,
                GainMapHandlingEnabled = allowGainMap,
                Supported = supported,
                UnsupportedReason = reason,
            };
        }

        /// <summary>
        /// 解析单张 JPEG 的原生像素布局，供替换源文件前的像素哈希使用。
        /// 4 分量/未知采样/非 8-bit 返回 null，由调用方 fail-closed。
        /// </summary>
        public static JpegNativeLayout? InspectNativeLayout(byte[] bytes, CancellationToken ct = default)
        {
            if (bytes is not { Length: >= 4 }) return null;
            var probe = ProbeBytes(bytes, stopAtFirstSos: false, ct);
            if (!probe.IsJpeg || !probe.HasSof || !probe.HasEoi || probe.Precision != 8)
                return null;

            var pixelFormat = probe.Components switch
            {
                1 => "gray",
                3 => DescribeNativePixelFormat(probe.Sampling),
                _ => null,
            };
            if (pixelFormat == null || probe.Width <= 0 || probe.Height <= 0)
                return null;

            return new JpegNativeLayout
            {
                Width = probe.Width,
                Height = probe.Height,
                Components = probe.Components,
                PixelFormat = pixelFormat,
                Progressive = probe.Progressive,
            };
        }

        private static string? DescribeNativePixelFormat((int H, int V)[] sampling)
        {
            if (sampling.Length == 0) return null;
            if (sampling.Length == 1)
            {
                // 单分量 JPEG 的采样因子不影响解码平面尺寸（只有 Y），统一按 gray 输出。
                return "gray";
            }
            if (sampling.Length != 3) return null;

            // ffmpeg 的 mjpeg 编码器会写出 1x2/1x2/1x2 这类“所有分量相同、但因子不是 1x1”
            // 的 4:4:4 JPEG；不能用字面 (1,1) 判定。按分量相对最大采样因子归一：
            //   · 三分量都与最大值相同 ⇒ 4:4:4（yuvj444p）
            //   · 仅色度水平减半       ⇒ 4:2:2（yuvj422p）
            //   · 色度水平与垂直都减半 ⇒ 4:2:0（yuvj420p）
            var maxH = Math.Max(sampling[0].H, Math.Max(sampling[1].H, sampling[2].H));
            var maxV = Math.Max(sampling[0].V, Math.Max(sampling[1].V, sampling[2].V));
            if (maxH <= 0 || maxV <= 0) return null;

            var y = sampling[0];
            if (y.H != maxH || y.V != maxV) return null;

            var chroma = sampling.AsSpan(1);
            bool allEqual = true;
            bool halfH = true;
            bool halfV = true;
            foreach (var s in chroma)
            {
                allEqual &= s.H == maxH && s.V == maxV;
                halfH &= s.H * 2 == maxH;
                halfV &= s.V * 2 == maxV;
            }

            if (allEqual) return "yuvj444p";
            if (halfH && halfV) return "yuvj420p";
            if (halfH && sampling[1].V == maxV && sampling[2].V == maxV) return "yuvj422p";
            return null;
        }

        /// <summary>给命令预览用的 jpegtran 命令行；源是 progressive 时自动带 -progressive。</summary>
        public static string BuildPreviewCommand(string inputPath, string outputPath,
            bool gainMap = false, string? gainMapMetadata = null)
        {
            var exe = DetectedPath;
            if (string.IsNullOrWhiteSpace(exe))
                return "# jpegtran 未找到（应位于 PLAN/artifacts/jpegtran.exe）";

            if (gainMap)
            {
                var mode = string.IsNullOrWhiteSpace(gainMapMetadata) ? "iso" : gainMapMetadata.Trim().ToLowerInvariant();
                return $"# GainMap：主图/增益图各跑一次 jpegtran，重建 MPF；元数据={mode}\n" +
                       $"\"{exe}\" -copy all -optimize  [primary stdin/stdout]\n" +
                       $"\"{exe}\" -copy all -optimize  [gainmap stdin/stdout]\n" +
                       $"# 输出：{outputPath}";
            }

            var progressive = false;
            try { progressive = ProbeCore(inputPath, true, CancellationToken.None).Progressive; }
            catch (Exception) { /* 预览不因源损坏而崩；运行侧会给出准确错误 */ }

            var sb = new StringBuilder();
            sb.Append('"').Append(exe).Append('"')
              .Append(" -copy all -optimize");
            if (progressive) sb.Append(" -progressive");
            sb.Append(" -outfile \"").Append(outputPath).Append("\" \"")
              .Append(inputPath).Append('"');
            return sb.ToString();
        }

        /// <summary>
        /// 执行熵编码优化。调用方必须已确认 <see cref="FfmpegOptions.JpegEncoderChoice"/> 是
        /// <see cref="JpegEncoderChoice.EntropyOnly"/>，且目标格式是 JPEG。
        /// </summary>
        public static async Task<JpegEntropyResult> RunAsync(
            string inputPath,
            string outputPath,
            FfmpegOptions options,
            string? format,
            bool allowOverwriteExisting,
            Action<string>? log,
            CancellationToken ct,
            bool captureCandidate = false)
        {
            var logs = new StringBuilder();
            void Log(string line)
            {
                logs.AppendLine(line);
                log?.Invoke(line + "\n");
            }

            JpegEntropyResult Fail(string message) => new()
            {
                Success = false,
                Status = "失败：JPEG 熵编码优化",
                Error = message,
                SourceBytes = SafeLength(inputPath),
                OutputBytes = SafeLength(outputPath),
                Command = null,
                Log = logs.ToString(),
            };

            try
            {
                if (string.IsNullOrWhiteSpace(inputPath) || !File.Exists(inputPath))
                    return Fail("输入文件不存在");
                if (string.IsNullOrWhiteSpace(outputPath))
                    return Fail("输出路径为空");
                if (format is not ("jpg" or "jpeg"))
                    return Fail("“仅熵编码优化”只接受 JPEG 输出；当前目标格式不是 JPEG");
                if (options.JpegEncoderChoice != JpegEncoderChoice.EntropyOnly)
                    return Fail("调用方未选择“仅熵编码优化”；拒绝执行 jpegtran");

                var samePath = PathsEqual(inputPath, outputPath);
                if (!samePath && File.Exists(outputPath) && !allowOverwriteExisting)
                    return Fail($"输出文件已存在且未允许覆盖: {outputPath}");

                if (options.JpegGainMap || options.GainMapCompose)
                    return Fail("GainMap/多图合成不走熵编码优化；请使用 GainMap 专用管线");
                if (options.EnableMaxDimension || options.EnableThumbnail)
                    return Fail("缩放/缩略图需要重新编码像素，不能与熵编码优化同时启用");
                if (options.MetadataMode != MetadataMode.PreserveAll)
                    return Fail("熵编码优化要求保留全部元数据；剥离元数据会破坏源结构");
                if (options.ColorStrategy is ColorStrategy.BakeCicpOnly or ColorStrategy.Manual)
                    return Fail("熵编码优化不写 CICP、不做手动色彩转换；请使用推荐/携带策略");

                var exe = DetectedPath;
                if (string.IsNullOrWhiteSpace(exe))
                    return Fail("未找到 jpegtran.exe（应位于 PLAN/artifacts）；请重新打包或安装随包工具链");

                // 完整结构解析：只有单图、8-bit、1/3 通道、Baseline/Progressive、无 MPF/GainMap 的 JPEG 才进入。
                var source = ProbeCore(inputPath, stopAtFirstSos: false, ct);
                // 开关只把“检测到 MPF/GainMap XMP”的容器分流到重写器；
                // 普通单图 JPEG 在开关打开时仍走原有单图熵编码路径，不能被开关误伤。
                if (options.JpegEntropyGainMap && (source.HasMpf || source.HasGainMapXmp))
                    return await JpegGainMapEntropyRewriter.RunAsync(
                        inputPath, outputPath, options, allowOverwriteExisting, logs, ct,
                        captureCandidate);
                var (supported, reason) = EvaluateSupport(source);
                if (!supported)
                    return Fail(reason ?? "源 JPEG 结构不受支持");

                var sourceIcc = source.IccBytes;
                var sourceSpace = "srgb";
                var sourceIccVersion = "";
                ColorSpaceDescriptor? sourceDescriptor = null;
                if (sourceIcc is { Length: > 0 })
                {
                    var identity = IdentifyIcc(sourceIcc);
                    if (identity is null || !identity.IsValid)
                        return Fail($"源 ICC 无效（{identity?.Kind.ToString() ?? "Malformed"} / {identity?.IssueCode ?? identity?.Detail}）；fail-closed");
                    sourceIccVersion = identity.Version ?? "";
                    sourceDescriptor = identity.CreateMatrixTrcDescriptor();
                    sourceSpace = sourceDescriptor?.KnownSpaceName ?? "";
                    if (string.IsNullOrWhiteSpace(sourceSpace))
                        return Fail("源 ICC 不是可命名的矩阵/TRC 描述，无法证明目标色域一致；fail-closed");
                }

                // 标准命名空间（sRGB / Display P3 / BT.2020 等）的源 ICC 可以等价替换为
                // 本仓库生成的标准 ICC。旧版本（v2.x / v4.0-v4.3）优先升级到 v4.4，
                // v4.4 只在更小时替换，高于 v4.4 不降级。
                byte[]? preferredStandardIcc = null;
                var normalizedStandardIcc = options.JpegEntropyIccOptimize
                    && TryBuildPreferredStandardIcc(sourceIcc, sourceDescriptor, out preferredStandardIcc);

                // 未显式指定目标 ⇒ 熵编码优化保持源色域（不是把它归一到 sRGB）。
                // 显式指定目标且与源不一致 ⇒ 拒绝：不重编码像素，做不了色彩转换。
                var targetExplicit = options.HasExplicitColorTarget
                    || (!string.IsNullOrWhiteSpace(options.ColorSpace)
                        && !options.ColorSpace.Equals("auto", StringComparison.OrdinalIgnoreCase));
                var target = targetExplicit ? ResolveTargetKey(options) : sourceSpace;
                if (!SpaceEquivalent(sourceSpace, target))
                    return Fail($"源色彩空间 {sourceSpace} 与目标 {target} 不一致；熵编码优化不做色彩转换");

                var dir = Path.GetDirectoryName(Path.GetFullPath(outputPath));
                if (string.IsNullOrWhiteSpace(dir)) dir = ".";
                Directory.CreateDirectory(dir);

                var args = new List<string> { "-copy", "all", "-optimize" };
                if (source.Progressive) args.Add("-progressive");
                // jpegtran 不传 -outfile 时把结果写到 stdout；由本进程持有候选字节，
                // 不在输出目录创建由外部进程写入的临时件。
                args.Add(inputPath);

                    var command = BuildPreviewCommand(inputPath, outputPath);
                    Log($"[jpeg-entropy] jpegtran: {command}");

                    var (exitCode, candidateData, stderr) = await RunProcessAsync(exe, args, ct).ConfigureAwait(false);
                    if (!string.IsNullOrWhiteSpace(stderr)) Log($"[jpeg-entropy] stderr: {stderr.Trim()}");
                    if (exitCode != 0)
                    {
                        return Fail($"jpegtran 退出码 {exitCode}；未交付残缺产物");
                    }
                    if (candidateData.Length < 4 || candidateData[0] != 0xFF || candidateData[1] != 0xD8)
                    {
                        return Fail("jpegtran 未写出有效候选数据");
                    }

                    // 交付前复核：DQT/SOF/采样/尺寸 与源逐项一致，且候选可完整解析到 EOI。
                    var candidate = ProbeBytes(candidateData, stopAtFirstSos: false, ct);
                    var mismatch = CompareStructure(source, candidate);
                    if (mismatch != null)
                    {
                        return Fail($"候选结构复核失败：{mismatch}");
                    }

                    JpegMetadataCleanupResult? metadataCleanup = null;
                    var aggressiveCleanup = options.JpegEntropyLevel == JpegEntropyLevel.Aggressive;
                    var cleanupScope = aggressiveCleanup
                        ? JpegMetadataCleanupScope.Full
                        : JpegMetadataCleanupScope.ThumbnailOnly;
                    var beforeCleanup = candidateData.Length;
                    candidateData = JpegMetadataOptimizer.Optimize(candidateData, cleanupScope,
                        out metadataCleanup);
                    var cleaned = ProbeBytes(candidateData, stopAtFirstSos: false, ct);
                    mismatch = CompareStructure(source, cleaned);
                    if (mismatch != null)
                        return Fail("元数据清理后结构复核失败：" + mismatch);
                    candidate = cleaned;
                    if (metadataCleanup.Changed)
                        Log($"[jpeg-entropy] {(aggressiveCleanup ? "aggressive" : "basic")} cleanup: " +
                            $"{beforeCleanup} -> {candidateData.Length} B");

                    // ICC：标准命名的源 profile 可换成更小的等价标准 ICC；源有 ICC 就保留/归一；
                    // 候选丢 ICC 则补回；源没有且目标 sRGB 就自动嵌入标准 ICC。
                    byte[]? iccToWrite = normalizedStandardIcc ? preferredStandardIcc : sourceIcc;
                    var embeddedStandard = normalizedStandardIcc;
                    var restoredSource = false;
                    if (normalizedStandardIcc)
                    {
                        var v = string.IsNullOrWhiteSpace(sourceIccVersion) ? "?" : sourceIccVersion;
                        Log($"[jpeg-entropy] normalized standard ICC {sourceIcc!.Length} -> {preferredStandardIcc!.Length} B ({sourceSpace}, ICC {v} -> 4.4)");
                    }
                    if (sourceIcc is { Length: > 0 })
                    {
                        if (candidate.IccBytes is { Length: > 0 })
                        {
                            if (candidate.IccBytes.AsSpan().SequenceEqual(iccToWrite))
                            {
                                // 候选已是目标 ICC（源 profile 或刚归一后的紧凑 profile），无需改动。
                            }
                            else if (normalizedStandardIcc && candidate.IccBytes.AsSpan().SequenceEqual(sourceIcc))
                            {
                                candidateData = ReplaceIccSegments(candidateData, iccToWrite!);
                                Log($"[jpeg-entropy] replaced source ICC with compact standard profile");
                            }
                            else
                            {
                                return Fail("候选 ICC 与源 ICC 不一致；拒绝交付");
                            }
                        }
                        else
                        {
                            candidateData = InsertIccSegments(candidateData, iccToWrite!);
                            restoredSource = !normalizedStandardIcc;
                            Log(restoredSource
                                ? $"[jpeg-entropy] restored source ICC {iccToWrite!.Length} B"
                                : $"[jpeg-entropy] inserted compact standard ICC {iccToWrite!.Length} B");
                        }
                    }
                    else
                    {
                        // 源无 ICC：JPEG 按既定口径补标准 sRGB v4.4 ICC（612 B 结构由 IccProfileService 生成）。
                        if (candidate.IccBytes is { Length: > 0 })
                        {
                            var existing = IdentifyIcc(candidate.IccBytes);
                            if (existing is null || !existing.IsValid)
                            {
                                return Fail("候选携带不可读 ICC；拒绝交付");
                            }
                            iccToWrite = candidate.IccBytes;
                        }
                        else if (options.JpegEntropyIccOptimize)
                        {
                            var standard = IccProfileService.BuildStandardIccBytesFromCicp("bt709", "iec61966-2-1");
                            if (standard is not { Length: > 0 })
                            {
                                return Fail("无法生成标准 sRGB ICC；拒绝交付无 ICC 的 JPEG");
                            }
                            candidateData = InsertIccSegments(candidateData, standard);
                            embeddedStandard = true;
                            iccToWrite = standard;
                            Log($"[jpeg-entropy] embedded standard sRGB ICC {standard.Length} B");
                        }
                        else
                        {
                            Log("[jpeg-entropy] ICC optimization disabled; source has no ICC and none was added");
                        }
                    }

                    // ICC/EOI 在选定最终候选后再统一复核（源回退时也必须复核实际交付字节）。

                    var sourceBytes = source.FileBytes;
                    var candidateLength = candidateData.LongLength;
                    var chosenData = candidateData;
                    var chosenIsFallback = false;

                    if (candidateLength >= sourceBytes)
                    {
                        // 已优化的源常见 0.1% 级别收益，小图甚至为负；此时保留源副本，不做负优化。
                        chosenData = await File.ReadAllBytesAsync(inputPath, ct).ConfigureAwait(false);
                        var beforeFallbackCleanup = chosenData.Length;
                        chosenData = JpegMetadataOptimizer.Optimize(chosenData, cleanupScope,
                            out metadataCleanup);
                        if (metadataCleanup.Changed)
                            Log($"[jpeg-entropy] fallback {(aggressiveCleanup ? "aggressive" : "basic")} cleanup: " +
                                $"{beforeFallbackCleanup} -> {chosenData.Length} B");
                        if (sourceIcc is { Length: > 0 })
                        {
                            if (normalizedStandardIcc)
                                chosenData = ReplaceIccSegments(chosenData, iccToWrite!);
                        }
                        else if (iccToWrite is { Length: > 0 })
                        {
                            chosenData = InsertIccSegments(chosenData, iccToWrite);
                        }
                        chosenIsFallback = true;
                        Log($"[jpeg-entropy] candidate {candidateLength} B >= source {sourceBytes} B; keep source");
                    }

                    var finalProbe = ProbeBytes(chosenData, stopAtFirstSos: false, ct);
                    if (!finalProbe.HasEoi)
                        return Fail("最终候选缺少 EOI（可能被截断）");
                    if (iccToWrite is { Length: > 0 } &&
                        (finalProbe.IccBytes is not { Length: > 0 } ||
                         !iccToWrite.AsSpan().SequenceEqual(finalProbe.IccBytes)))
                    {
                        return Fail("最终候选 ICC 复核失败；拒绝交付");
                    }
                    mismatch = CompareStructure(source, finalProbe);
                    if (mismatch != null)
                        return Fail($"最终候选结构复核失败：{mismatch}");

                    var metadataChanged = metadataCleanup?.Changed == true;
                    var metadataSaved = metadataCleanup?.TotalSaved ?? 0;
                    if (metadataCleanup != null) LogCleanup(metadataCleanup, options.JpegEntropyLevel, Log);

                    if (samePath && chosenIsFallback && !embeddedStandard && !restoredSource &&
                        !normalizedStandardIcc && !metadataChanged)
                    {
                        // 源==输出且不需要补 ICC/清元数据：本来就已经是最终态，避免原地覆盖改 mtime。
                        return new JpegEntropyResult
                        {
                            Success = true,
                            Status = "已完成（源已是最终态，未改写）",
                            SourceBytes = sourceBytes,
                            OutputBytes = chosenData.LongLength,
                            UsedSourceFallback = true,
                            EmbeddedStandardIcc = embeddedStandard,
                            NormalizedStandardIcc = normalizedStandardIcc,
                            SourceHadIcc = sourceIcc is { Length: > 0 },
                            OutputHasIcc = finalProbe.IccBytes is { Length: > 0 },
                            AggressiveMetadataCleanup = aggressiveCleanup && metadataCleanup != null,
                            RemovedExifThumbnailBytes = metadataCleanup?.RemovedExifThumbnailBytes ?? 0,
                            RemovedDuplicateSegments = metadataCleanup?.RemovedDuplicateSegments ?? 0,
                            RemovedDuplicateBytes = metadataCleanup?.RemovedDuplicateBytes ?? 0,
                            TrimmedTrailingBytes = metadataCleanup?.TrimmedTrailingBytes ?? 0,
                            RemovedFillBytes = metadataCleanup?.RemovedFillBytes ?? 0,
                            MetadataSavedBytes = metadataSaved,
                            Command = command,
                            Log = logs.ToString(),
                        };
                    }

                    if (!captureCandidate)
                        await File.WriteAllBytesAsync(outputPath, chosenData, ct).ConfigureAwait(false);

                    var finalLength = chosenData.LongLength;
                    var thumbnailRemoved = metadataCleanup?.RemovedExifThumbnailBytes > 0;
                    var status = chosenIsFallback
                        ? (aggressiveCleanup
                            ? "已完成（激进档：源无净收益，保留源副本并清理元数据）"
                            : thumbnailRemoved
                                ? "已完成（基础档：源无净收益，保留源副本并清理缩略图）"
                                : "已完成（源无净收益，已保留源副本）")
                        : (aggressiveCleanup
                            ? "已完成（激进档：熵编码 + 元数据清理）"
                            : thumbnailRemoved
                                ? "已完成（基础档：熵编码 + 缩略图清理）"
                                : "已完成（仅熵编码优化）");
                    Log(captureCandidate
                        ? $"[jpeg-entropy] candidate captured in memory ({sourceBytes} -> {finalLength} B)"
                        : $"[jpeg-entropy] delivered {outputPath} ({sourceBytes} -> {finalLength} B)");

                    return new JpegEntropyResult
                    {
                        Success = true,
                        Status = status,
                        SourceBytes = sourceBytes,
                        OutputBytes = finalLength,
                        UsedSourceFallback = chosenIsFallback,
                        EmbeddedStandardIcc = embeddedStandard,
                        NormalizedStandardIcc = normalizedStandardIcc,
                        RestoredSourceIcc = restoredSource,
                        SourceHadIcc = sourceIcc is { Length: > 0 },
                        OutputHasIcc = finalProbe.IccBytes is { Length: > 0 } || embeddedStandard || restoredSource || normalizedStandardIcc,
                        AggressiveMetadataCleanup = aggressiveCleanup && metadataCleanup != null,
                        RemovedExifThumbnailBytes = metadataCleanup?.RemovedExifThumbnailBytes ?? 0,
                        RemovedDuplicateSegments = metadataCleanup?.RemovedDuplicateSegments ?? 0,
                        RemovedDuplicateBytes = metadataCleanup?.RemovedDuplicateBytes ?? 0,
                        TrimmedTrailingBytes = metadataCleanup?.TrimmedTrailingBytes ?? 0,
                        RemovedFillBytes = metadataCleanup?.RemovedFillBytes ?? 0,
                        MetadataSavedBytes = metadataSaved,
                        Command = command,
                        Log = logs.ToString(),
                        CandidateBytes = captureCandidate ? chosenData : null,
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

        private static (bool Supported, string? Reason) EvaluateSupport(JpegProbe p)
        {
            if (!p.IsJpeg) return (false, "不是 JPEG 文件（缺少 SOI）");
            if (p.HasMpf) return (false, "含 MPF 多图结构；jpegtran 会破坏副图，必须走现有 GainMap/多图管线");
            if (p.HasGainMapXmp) return (false, "含 Ultra HDR GainMap XMP；必须走现有 GainMap 管线");
            if (p.Precision != 8) return (false, $"仅支持 8-bit JPEG；源为 {p.Precision}-bit");
            if (p.Components is not (1 or 3)) return (false, $"仅支持灰度/YCbCr 三通道；源为 {p.Components} 通道（CMYK/YCCK 拒绝）");
            if (p.HasArithmetic) return (false, "算术编码 JPEG 不支持；只处理 Huffman 熵编码");
            if (p.IccMalformed) return (false, "源 ICC APP2 分块缺失/不完整；fail-closed");
            if (p.SofMarker is not (0xC0 or 0xC1 or 0xC2))
                return (false, $"不支持的 SOF 类型 0x{p.SofMarker:X2}（仅 Baseline/Extended sequential/Progressive）");
            if (!p.HasDqt) return (false, "缺少 DQT 量化表");
            if (!p.HasSof) return (false, "缺少 SOF 帧头");
            if (!p.HasEoi && p.WasFullyParsed) return (false, "JPEG 缺少 EOI（文件可能被截断）");
            return (true, null);
        }

        private static string? CompareStructure(JpegProbe source, JpegProbe output)
        {
            if (source.Width != output.Width || source.Height != output.Height)
                return $"尺寸变化 {source.Width}x{source.Height} -> {output.Width}x{output.Height}";
            if (source.Components != output.Components)
                return $"分量数变化 {source.Components} -> {output.Components}";
            if (source.Precision != output.Precision)
                return $"位深变化 {source.Precision} -> {output.Precision}";
            if (!source.DqtDigest.AsSpan().SequenceEqual(output.DqtDigest))
                return "DQT 量化表变化（不是系数无损）";
            if (!source.SofDigest.AsSpan().SequenceEqual(output.SofDigest))
                return "SOF 帧头/采样因子变化（不是系数无损）";
            if (!output.HasEoi)
                return "候选缺少 EOI";
            return null;
        }

        private static void LogCleanup(JpegMetadataCleanupResult? cleanup, JpegEntropyLevel level, Action<string> log)
        {
            if (cleanup is null) return;
            if (level == JpegEntropyLevel.Basic)
            {
                log($"[jpeg-entropy] basic metadata cleanup saved {cleanup.TotalSaved} B " +
                    $"(EXIF thumbnail {cleanup.RemovedExifThumbnailBytes} B)");
            }
            else
            {
                log($"[jpeg-entropy] metadata cleanup saved {cleanup.TotalSaved} B " +
                    $"(EXIF thumbnail {cleanup.RemovedExifThumbnailBytes} B, " +
                    $"duplicate APP/COM {cleanup.RemovedDuplicateSegments} 段/{cleanup.RemovedDuplicateBytes} B, " +
                    $"trailing {cleanup.TrimmedTrailingBytes} B, fill {cleanup.RemovedFillBytes} B)");
            }
            if (cleanup.ExifThumbnailSkipped && !string.IsNullOrWhiteSpace(cleanup.ExifThumbnailSkipReason))
                log($"[jpeg-entropy] EXIF thumbnail not removed: {cleanup.ExifThumbnailSkipReason}");
            if (cleanup.GainMapOrMpfSeen)
                log("[jpeg-entropy] GainMap/MPF marker seen; metadata cleanup preserved it");
        }

        private static IccProfileIdentity? IdentifyIcc(byte[] icc)
        {
            try { return ColorSpaceIdentify.IdentifyIccBytes(icc); }
            catch (Exception) { return null; }
        }

        private static string ResolveTargetKey(FfmpegOptions options)
        {
            var primaries = (options.ColorPrimaries ?? "").Trim().ToLowerInvariant();
            var trc = (options.ColorTrc ?? "").Trim().ToLowerInvariant();
            var space = (options.ColorSpace ?? "").Trim().ToLowerInvariant();

            if (primaries is "" or "auto")
            {
                if (space.Contains("p3")) primaries = "display-p3";
                else if (space.Contains("2020")) primaries = "bt2020";
                else primaries = "bt709";
            }
            if (trc is "" or "auto")
            {
                if (space.Contains("pq") || space.Contains("hdr")) trc = "smpte2084";
                else if (space.Contains("hlg")) trc = "arib-std-b67";
                else trc = "iec61966-2-1";
            }

            if ((primaries is "bt709" or "srgb") && (trc is "iec61966-2-1" or "srgb"))
                return "srgb";
            if ((primaries is "display-p3" or "p3" or "smpte432") && (trc is "iec61966-2-1" or "srgb"))
                return "display-p3";
            if (primaries == "bt2020" && trc == "smpte2084") return "bt2020-pq";
            if (primaries == "bt2020" && trc == "arib-std-b67") return "bt2020-hlg";
            return $"{primaries}/{trc}";
        }

        private static bool SpaceEquivalent(string a, string b)
            => string.Equals(CanonicalSpace(a), CanonicalSpace(b), StringComparison.OrdinalIgnoreCase);

        private static string CanonicalSpace(string value)
        {
            var s = new string(value.Where(ch => ch is not (' ' or '_' or '.' or '-')).ToArray()).ToLowerInvariant();
            return s switch
            {
                "displayp3" or "smpte432" or "p3" or "dcip3" => "display-p3",
                "srgb" or "bt709" or "iec6196621" => "srgb",
                "bt2020pq" or "smpte2084" => "bt2020-pq",
                "bt2020hlg" or "aribstdb67" => "bt2020-hlg",
                _ => s,
            };
        }

        private static string DescribeSampling(JpegProbe p)
        {
            if (p.Components == 1) return "Gray";
            if (p.Components != 3 || p.Sampling.Length < 2) return $"{p.Components}ch";
            var (h, v) = p.Sampling[0];
            if (h == 2 && v == 2) return "4:2:0";
            if (h == 2 && v == 1) return "4:2:2";
            if (h == 1 && v == 1) return "4:4:4";
            return $"{h}x{v}";
        }

        /// <summary>GainMap 重写器用：对**单张** JPEG 做 DQT/SOF/尺寸/分量/位深/EOI 复核。</summary>
        internal static string? ValidateSingleImage(byte[] input, byte[] output)
        {
            try
            {
                var a = ProbeBytes(input, stopAtFirstSos: false, CancellationToken.None);
                var b = ProbeBytes(output, stopAtFirstSos: false, CancellationToken.None);
                return CompareStructure(a, b);
            }
            catch (Exception ex)
            {
                return "结构解析失败: " + ex.Message;
            }
        }

        /// <summary>跑 jpegtran；stdin 非空时把图字节从标准输入喂入，stdout 收候选（不落临时文件）。</summary>
        internal static async Task<(int ExitCode, byte[] StdoutBytes, string Stderr)> RunProcessWithInputAsync(
            string exe, IReadOnlyList<string> args, byte[] stdin, CancellationToken ct)
        {
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardErrorEncoding = Encoding.UTF8,
            };
            foreach (var a in args) psi.ArgumentList.Add(a);

            using var process = new Process { StartInfo = psi };
            if (!process.Start()) throw new InvalidOperationException("jpegtran 启动失败");
            var stdoutTask = ReadAllBytesAsync(process.StandardOutput.BaseStream, ct);
            var stderrTask = process.StandardError.ReadToEndAsync(ct);
            try
            {
                await process.StandardInput.BaseStream.WriteAsync(stdin, ct).ConfigureAwait(false);
                await process.StandardInput.BaseStream.FlushAsync(ct).ConfigureAwait(false);
                process.StandardInput.Close();
                await process.WaitForExitAsync(ct).ConfigureAwait(false);
                process.WaitForExit();
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); } catch { }
                throw;
            }
            return (process.ExitCode, await stdoutTask.ConfigureAwait(false), await stderrTask.ConfigureAwait(false));
        }

        private static async Task<(int ExitCode, byte[] StdoutBytes, string Stderr)> RunProcessAsync(
            string exe, IReadOnlyList<string> args, CancellationToken ct)
        {
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardErrorEncoding = Encoding.UTF8,
            };
            foreach (var a in args) psi.ArgumentList.Add(a);

            using var process = new Process { StartInfo = psi };
            if (!process.Start()) throw new InvalidOperationException("jpegtran 启动失败");
            var stdoutTask = ReadAllBytesAsync(process.StandardOutput.BaseStream, ct);
            var stderrTask = process.StandardError.ReadToEndAsync(ct);
            try
            {
                await process.WaitForExitAsync(ct).ConfigureAwait(false);
                process.WaitForExit(); // 让 stdout/stderr 与子进程句柄彻底收尾
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); } catch { }
                throw;
            }
            return (process.ExitCode, await stdoutTask.ConfigureAwait(false), await stderrTask.ConfigureAwait(false));
        }

        private static async Task<byte[]> ReadAllBytesAsync(Stream stream, CancellationToken ct)
        {
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, 64 * 1024, ct).ConfigureAwait(false);
            return buffer.ToArray();
        }

        private static string Quote(string s)
            => s.Contains(' ') || s.Contains('"') ? "\"" + s.Replace("\"", "\\\"") + "\"" : s;

        private static bool PathsEqual(string a, string b)
        {
            try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        private static long SafeLength(string path)
        {
            try { return File.Exists(path) ? new FileInfo(path).Length : 0; }
            catch { return 0; }
        }

        /// <summary>
        /// 源 ICC 若是可精确命名的标准空间（sRGB / Display P3 / BT.2020 等），生成等价标准 ICC。
        /// <para>版本策略：源为 v2.x / v4.0-v4.3 时，即使新 profile 略大也升级到 v4.4；源为 v4.4 时
        /// 只在更小时替换；源高于 v4.4 时不降级。生成的 profile 必须能重新解析为同一 CICP 三元组。</para>
        /// </summary>
        private static bool TryBuildPreferredStandardIcc(
            byte[]? sourceIcc, ColorSpaceDescriptor? descriptor, out byte[]? preferred)
        {
            preferred = null;
            if (sourceIcc is not { Length: > 0 } || descriptor == null) return false;
            if (!TryResolveStandardCicp(descriptor, out var primaries, out var transfer)) return false;

            var built = IccProfileService.BuildStandardIccBytesFromCicp(primaries, transfer);
            if (built is not { Length: > 0 }) return false;
            if (built.Length < 12 || built[8] != 4 || (built[9] >> 4) != 4) return false;

            // 不把比 v4.4 更新的 profile 降级；旧版本升级优先于“严格更小”，
            // 因为 v2/v4.0 的旧 header/tag 写法本身就是要消除的兼容性来源。
            var sourceOlder = IsIccOlderThan44(sourceIcc);
            var sourceNewer = IsIccNewerThan44(sourceIcc);
            if (sourceNewer) return false;
            if (!sourceOlder && built.Length >= sourceIcc.Length) return false;

            var check = IdentifyIcc(built);
            var checkDescriptor = check?.CreateMatrixTrcDescriptor();
            var transferOk = checkDescriptor != null
                && (string.Equals(checkDescriptor.TransferToken, transfer, StringComparison.OrdinalIgnoreCase)
                    || (transfer == "smpte2084" && CurveMatches(checkDescriptor.Curve, TransferCurve.Pq))
                    || (transfer == "arib-std-b67" && CurveMatches(checkDescriptor.Curve, TransferCurve.Hlg)));
            if (checkDescriptor == null
                || !string.Equals(checkDescriptor.PrimariesToken, primaries, StringComparison.OrdinalIgnoreCase)
                || !transferOk)
                return false;

            preferred = built;
            return true;
        }

        private static string IccVersionString(byte[] icc)
            => icc.Length < 12 ? "" : $"{icc[8]}.{icc[9] >> 4}.{icc[9] & 15}";

        private static bool IsIccOlderThan44(byte[] icc)
        {
            if (icc.Length < 12) return false;
            var major = icc[8];
            var minor = icc[9] >> 4;
            return major < 4 || (major == 4 && minor < 4);
        }

        private static bool IsIccNewerThan44(byte[] icc)
        {
            if (icc.Length < 12) return false;
            var major = icc[8];
            var minor = icc[9] >> 4;
            return major > 4 || (major == 4 && minor > 4);
        }

        /// <summary>
        /// 把「标准命名空间 + 标准 TRC」解析为可生成紧凑 ICC 的 CICP 三元组。
        /// ICC 里常见的 table TRC 没有 CICP token，但若数值上就是 sRGB/BT.709，则按标准曲线命名。
        /// </summary>
        private static bool TryResolveStandardCicp(ColorSpaceDescriptor descriptor, out string primaries, out string transfer)
        {
            primaries = descriptor.PrimariesToken ?? "";
            if (string.IsNullOrWhiteSpace(primaries))
            {
                primaries = (descriptor.KnownSpaceName ?? "").Trim().ToLowerInvariant() switch
                {
                    "srgb" => "bt709",
                    "display p3" => "smpte432",
                    "rec.2020" or "bt.2020" => "bt2020",
                    _ => ""
                };
            }
            if (string.IsNullOrWhiteSpace(primaries)) { transfer = ""; return false; }

            transfer = descriptor.TransferToken ?? "";
            if (!string.IsNullOrWhiteSpace(transfer)) return true;
            if (CurveMatches(descriptor.Curve, TransferCurve.Srgb)) transfer = "iec61966-2-1";
            else if (CurveMatches(descriptor.Curve, TransferCurve.Bt709)) transfer = "bt709";
            else if (CurveMatches(descriptor.Curve, TransferCurve.Pq)) transfer = "smpte2084";
            else if (CurveMatches(descriptor.Curve, TransferCurve.Hlg)) transfer = "arib-std-b67";
            else return false;
            return true;
        }

        private static bool CurveMatches(TransferCurve curve, TransferCurve reference)
        {
            if (curve.Equivalent(reference)) return true;
            foreach (var x in new[] { 0.02, 0.05, 0.18, 0.5, 0.9 })
            {
                if (Math.Abs(curve.ToLinear(x) - reference.ToLinear(x)) > 5e-4) return false;
            }
            return true;
        }

        /// <summary>把 ICC 按 65,519 B 分块写成 APP2；先删除已有 ICC APP2，再插在 SOI 之后。</summary>
        private static byte[] ReplaceIccSegments(byte[] bytes, byte[] icc)
            => InsertIccSegments(StripIccSegments(bytes), icc);

        /// <summary>删除 JPEG 中全部 ICC_PROFILE APP2 段（只处理 SOS 前的头段，熵编码数据原样保留）。</summary>
        private static byte[] StripIccSegments(byte[] bytes)
        {
            if (bytes.Length < 2 || bytes[0] != 0xFF || bytes[1] != 0xD8)
                throw new InvalidDataException("不是 JPEG（缺少 SOI）");

            using var ms = new MemoryStream(bytes.Length);
            ms.Write(bytes, 0, 2);
            var pos = 2;
            while (pos < bytes.Length)
            {
                var markerPos = pos;
                if (bytes[pos] != 0xFF) break;
                while (pos < bytes.Length && bytes[pos] == 0xFF) pos++;
                if (pos >= bytes.Length) { pos = markerPos; break; }
                var marker = bytes[pos++];
                if (marker is 0xD9 or 0xDA) { pos = markerPos; break; } // EOI / SOS
                if (pos + 1 >= bytes.Length) { pos = markerPos; break; }
                var segLen = (bytes[pos] << 8) | bytes[pos + 1];
                if (segLen < 2 || pos + segLen > bytes.Length) { pos = markerPos; break; }
                var payload = bytes.AsSpan(pos + 2, segLen - 2);
                var isIcc = marker == 0xE2 && payload.Length >= 12 && StartsWith(payload, "ICC_PROFILE\0");
                if (!isIcc)
                    ms.Write(bytes, markerPos, pos + segLen - markerPos);
                pos += segLen;
            }
            if (pos < bytes.Length) ms.Write(bytes, pos, bytes.Length - pos);
            return ms.ToArray();
        }

        /// <summary>把 ICC 按 65,519 B 分块写成 APP2，插在 SOI 之后；已存在 ICC 时不动。</summary>
        private static byte[] InsertIccSegments(byte[] bytes, byte[] icc)
        {
            if (bytes.Length < 2 || bytes[0] != 0xFF || bytes[1] != 0xD8)
                throw new InvalidDataException("不是 JPEG（缺少 SOI）");

            const int maxData = 65533 - 14; // 段长上限 65533，含 2 B 长度 + 14 B ICC 头
            var total = (icc.Length + maxData - 1) / maxData;
            if (total is < 1 or > 255)
                throw new InvalidDataException($"ICC 过大，无法写入 JPEG APP2（{icc.Length} B）");

            using var ms = new MemoryStream(bytes.Length + icc.Length + total * 18);
            ms.Write(bytes, 0, 2); // SOI
            for (var i = 0; i < total; i++)
            {
                var offset = i * maxData;
                var len = Math.Min(maxData, icc.Length - offset);
                ms.WriteByte(0xFF);
                ms.WriteByte(0xE2);
                var segmentLength = len + 14 + 2;
                ms.WriteByte((byte)(segmentLength >> 8));
                ms.WriteByte((byte)(segmentLength & 0xFF));
                ms.Write(Encoding.ASCII.GetBytes("ICC_PROFILE\0"));
                ms.WriteByte((byte)(i + 1));
                ms.WriteByte((byte)total);
                ms.Write(icc, offset, len);
            }
            ms.Write(bytes, 2, bytes.Length - 2);
            return ms.ToArray();
        }

        // ── JPEG 结构解析 ────────────────────────────────────────────────────────

        private sealed class JpegProbe
        {
            public bool IsJpeg;
            public bool WasFullyParsed;
            public long FileBytes;
            public int Width;
            public int Height;
            public int Components;
            public int Precision;
            public bool Progressive;
            public int SofMarker;
            public bool HasSof;
            public bool HasDqt;
            public bool HasEoi;
            public bool HasMpf;
            public bool HasGainMapXmp;
            public bool HasArithmetic;
            public bool IccMalformed;
            public byte[] DqtDigest = Array.Empty<byte>();
            public byte[] SofDigest = Array.Empty<byte>();
            public (int H, int V)[] Sampling = Array.Empty<(int, int)>();
            public byte[]? IccBytes;

            public string ScanType => SofMarker switch
            {
                0xC0 => "Baseline",
                0xC1 => "Extended sequential",
                0xC2 => "Progressive",
                _ => $"SOF 0x{SofMarker:X2}",
            };
        }

        private static JpegProbe ProbeCore(string path, bool stopAtFirstSos, CancellationToken ct)
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, FileOptions.SequentialScan);
            return ProbeStream(fs, SafeLength(path), stopAtFirstSos, ct);
        }

        private static JpegProbe ProbeBytes(byte[] bytes, bool stopAtFirstSos, CancellationToken ct)
        {
            using var ms = new MemoryStream(bytes, writable: false);
            return ProbeStream(ms, bytes.Length, stopAtFirstSos, ct);
        }

        private static JpegProbe ProbeStream(Stream fs, long fileBytes, bool stopAtFirstSos, CancellationToken ct)
        {
            var probe = new JpegProbe { FileBytes = fileBytes };
            var b0 = fs.ReadByte();
            var b1 = fs.ReadByte();
            if (b0 != 0xFF || b1 != 0xD8)
                return probe; // IsJpeg=false

            probe.IsJpeg = true;
            var dqtParts = new List<byte[]>();
            var iccChunks = new SortedDictionary<int, byte[]>();
            var iccTotal = 0;
            var pendingMarker = -1;

            while (true)
            {
                ct.ThrowIfCancellationRequested();
                int marker;
                if (pendingMarker >= 0)
                {
                    marker = pendingMarker;
                    pendingMarker = -1;
                }
                else
                {
                    marker = ReadMarker(fs);
                }

                if (marker == 0xD9) // EOI
                {
                    probe.HasEoi = true;
                    probe.WasFullyParsed = true;
                    break;
                }
                if (marker == 0xD8) continue; // 多余 SOI
                if (marker == 0x01 || marker is >= 0xD0 and <= 0xD7) continue; // TEM / RST

                var payload = ReadSegmentPayload(fs, marker);

                switch (marker)
                {
                    case 0xE0: // APP0 (JFIF)
                        break;
                    case 0xE1: // APP1 (EXIF/XMP)
                        if (ContainsAscii(payload, "hdrgm") || ContainsAscii(payload, "GainMap") ||
                            ContainsAscii(payload, "21496-1"))
                            probe.HasGainMapXmp = true;
                        break;
                    case 0xE2: // APP2 (ICC / MPF)
                        if (StartsWith(payload, "ICC_PROFILE\0"))
                        {
                            if (payload.Length >= 14)
                            {
                                var seq = payload[12];
                                var total = payload[13];
                                if (total > 0 && seq >= 1 && seq <= total)
                                {
                                    iccTotal = total;
                                    if (!iccChunks.ContainsKey(seq))
                                        iccChunks[seq] = payload.AsSpan(14).ToArray();
                                }
                            }
                        }
                        else if (StartsWith(payload, "MPF\0"))
                        {
                            probe.HasMpf = true;
                        }
                        break;
                    case 0xDB: // DQT
                        ParseDqt(payload, dqtParts);
                        break;
                    case >= 0xC0 and <= 0xCF:
                        if (marker is 0xC4 or 0xC8) break; // DHT/JPG 不是 SOF
                        if (marker == 0xCC)
                        {
                            probe.HasArithmetic = true;
                            break;
                        }
                        ParseSof(payload, marker, probe);
                        break;
                    case 0xDA: // SOS
                        if (stopAtFirstSos)
                        {
                            probe.WasFullyParsed = false;
                            return FinishProbe(probe, dqtParts, iccChunks, iccTotal);
                        }
                        pendingMarker = ScanEntropy(fs);
                        break;
                }
            }

            return FinishProbe(probe, dqtParts, iccChunks, iccTotal);
        }

        private static JpegProbe FinishProbe(JpegProbe probe, List<byte[]> dqtParts,
            SortedDictionary<int, byte[]> iccChunks, int iccTotal)
        {
            if (dqtParts.Count > 0)
            {
                probe.HasDqt = true;
                using var ms = new MemoryStream();
                foreach (var part in dqtParts)
                {
                    ms.WriteByte((byte)part.Length);
                    ms.Write(part, 0, part.Length);
                }
                probe.DqtDigest = SHA256.HashData(ms.ToArray());
            }

            if (probe.HasSof)
            {
                using var ms = new MemoryStream();
                ms.WriteByte((byte)probe.SofMarker);
                ms.WriteByte((byte)probe.Precision);
                Span<byte> wh = stackalloc byte[4];
                BinaryPrimitives.WriteUInt16BigEndian(wh[..2], (ushort)probe.Width);
                BinaryPrimitives.WriteUInt16BigEndian(wh[2..], (ushort)probe.Height);
                ms.Write(wh);
                ms.WriteByte((byte)probe.Components);
                foreach (var (h, v) in probe.Sampling)
                {
                    ms.WriteByte((byte)h);
                    ms.WriteByte((byte)v);
                }
                probe.SofDigest = SHA256.HashData(ms.ToArray());
            }

            if (iccTotal > 0 && iccChunks.Count == iccTotal)
            {
                using var ms = new MemoryStream();
                for (var i = 1; i <= iccTotal; i++)
                {
                    if (!iccChunks.TryGetValue(i, out var chunk)) { ms.SetLength(0); break; }
                    ms.Write(chunk, 0, chunk.Length);
                }
                if (ms.Length > 0) probe.IccBytes = ms.ToArray();
            }
            else if (iccTotal > 0)
            {
                // 分块缺失：交给 IdentifyIcc 判 Malformed，避免“看起来有 ICC”的假象。
                probe.IccMalformed = true;
                probe.IccBytes = Array.Empty<byte>();
            }

            return probe;
        }

        private static void ParseDqt(byte[] payload, List<byte[]> dqtParts)
        {
            var pos = 0;
            while (pos < payload.Length)
            {
                if (pos + 1 > payload.Length) throw new InvalidDataException("DQT 段被截断");
                var pqTq = payload[pos++];
                var precision = pqTq >> 4;
                var tableId = pqTq & 0x0F;
                if (precision > 1)
                    throw new InvalidDataException($"不支持的量化表精度 {precision}");
                var tableBytes = precision == 0 ? 64 : 128;
                if (pos + tableBytes > payload.Length) throw new InvalidDataException("DQT 表被截断");
                var part = new byte[1 + tableBytes];
                part[0] = (byte)((precision << 4) | tableId);
                Buffer.BlockCopy(payload, pos, part, 1, tableBytes);
                dqtParts.Add(part);
                pos += tableBytes;
            }
        }

        private static void ParseSof(byte[] payload, int marker, JpegProbe probe)
        {
            if (payload.Length < 6) throw new InvalidDataException("SOF 段被截断");
            probe.SofMarker = marker;
            probe.HasSof = true;
            probe.Precision = payload[0];
            probe.Height = BinaryPrimitives.ReadUInt16BigEndian(payload.AsSpan(1, 2));
            probe.Width = BinaryPrimitives.ReadUInt16BigEndian(payload.AsSpan(3, 2));
            probe.Components = payload[5];
            if (probe.Components is < 1 or > 4) throw new InvalidDataException("SOF 分量数非法");
            var sampling = new (int H, int V)[probe.Components];
            var pos = 6;
            for (var i = 0; i < probe.Components; i++)
            {
                if (pos + 3 > payload.Length) throw new InvalidDataException("SOF 分量表被截断");
                var hv = payload[pos + 1];
                sampling[i] = (hv >> 4, hv & 0x0F);
                pos += 3;
            }
            probe.Sampling = sampling;
            probe.Progressive = marker == 0xC2;
        }

        private static byte[] ReadSegmentPayload(Stream s, int marker)
        {
            var hi = s.ReadByte();
            var lo = s.ReadByte();
            if (hi < 0 || lo < 0) throw new InvalidDataException($"段 0x{marker:X2} 缺少长度");
            var length = (hi << 8) | lo;
            if (length < 2) throw new InvalidDataException($"段 0x{marker:X2} 长度非法");
            var payloadLength = length - 2;
            if (payloadLength > 32 * 1024 * 1024) throw new InvalidDataException($"段 0x{marker:X2} 过大");
            var buffer = new byte[payloadLength];
            ReadExactly(s, buffer, 0, buffer.Length);
            return buffer;
        }

        private static int ReadMarker(Stream s)
        {
            int b;
            do
            {
                b = s.ReadByte();
                if (b < 0) throw new InvalidDataException("JPEG 在标记前被截断");
            } while (b != 0xFF);

            int m;
            do
            {
                m = s.ReadByte();
                if (m < 0) throw new InvalidDataException("JPEG 标记被截断");
            } while (m == 0xFF);

            if (m == 0x00) throw new InvalidDataException("标记外出现填充字节 0x00");
            return m;
        }

        private static int ScanEntropy(Stream s)
        {
            while (true)
            {
                var b = s.ReadByte();
                if (b < 0) throw new InvalidDataException("JPEG 熵编码数据被截断");
                if (b != 0xFF) continue;
                var m = s.ReadByte();
                if (m < 0) throw new InvalidDataException("JPEG 熵编码标记被截断");
                while (m == 0xFF)
                {
                    m = s.ReadByte();
                    if (m < 0) throw new InvalidDataException("JPEG 熵编码标记被截断");
                }
                if (m == 0x00) continue;      // FF00 = 数据
                if (m is >= 0xD0 and <= 0xD7) continue; // RST
                return m;
            }
        }

        private static void ReadExactly(Stream s, byte[] buffer, int offset, int count)
        {
            while (count > 0)
            {
                var read = s.Read(buffer, offset, count);
                if (read <= 0) throw new InvalidDataException("JPEG 段被截断");
                offset += read;
                count -= read;
            }
        }

        private static bool StartsWith(ReadOnlySpan<byte> payload, string ascii)
        {
            var bytes = Encoding.ASCII.GetBytes(ascii);
            return payload.Length >= bytes.Length && payload.Slice(0, bytes.Length).SequenceEqual(bytes);
        }

        private static bool ContainsAscii(byte[] payload, string ascii)
        {
            var bytes = Encoding.ASCII.GetBytes(ascii);
            for (var i = 0; i + bytes.Length <= payload.Length; i++)
            {
                if (payload.AsSpan(i, bytes.Length).SequenceEqual(bytes)) return true;
            }
            return false;
        }
    }
}
