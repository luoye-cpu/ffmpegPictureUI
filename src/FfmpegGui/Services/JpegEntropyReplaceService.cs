using System;
using System.Collections.Concurrent;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using FfmpegGui.Models;

namespace FfmpegGui.Services
{
    public sealed class JpegEntropyReplaceResult
    {
        public bool Success { get; init; }
        public bool SourceReplaced { get; init; }
        public bool SourceUnchanged { get; init; }
        public bool BackupRetained { get; init; }
        public string? Error { get; init; }
        public string? BackupPath { get; init; }
        public string? SourcePath { get; init; }
        public string? SourceSha256 { get; init; }
        public string? CandidateSha256 { get; init; }
        public string? PrimaryPixelSha256 { get; init; }
        public string? GainMapPixelSha256 { get; init; }
        public JpegEntropyResult? Entropy { get; init; }
    }

    /// <summary>
    /// “仅熵编码优化 + 替换源文件”的事务编排：
    /// 源快照 → 同目录 staging → JpegEntropyService → 像素哈希 → 源未变 → 原子替换 → 回读。
    /// 本类不改变任何编码参数；候选始终由现有 JpegEntropyService 产生。
    /// </summary>
    public static class JpegEntropyReplaceService
    {
        // 同一源文件在进程内只允许一个替换事务。GUI/CLI 的入队去重挡不住
        // QueueProcessor.Add、IPC AddItemsToQueue、重排队和外部调用；这里做最后一道闸。
        // 字典不主动移除：每个被替换过的源路径只留一个空 SemaphoreSlim，成本远小于竞态风险。
        private static readonly ConcurrentDictionary<string, SemaphoreSlim> SourceGates =
            new(StringComparer.OrdinalIgnoreCase);

        public static async Task<JpegEntropyReplaceResult> RunAsync(
            string sourcePath,
            FfmpegOptions options,
            string? format,
            Action<string>? log,
            CancellationToken ct)
        {
            string sourceFull;
            try
            {
                sourceFull = SourceFileReplacement.ValidateSource(sourcePath);
            }
            catch (Exception ex)
            {
                return Fail(ex.Message, sourcePath: sourcePath);
            }

            var gate = SourceGates.GetOrAdd(sourceFull, _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                return await RunCoreAsync(sourceFull, options, format, log, ct).ConfigureAwait(false);
            }
            finally
            {
                gate.Release();
            }
        }

        private static async Task<JpegEntropyReplaceResult> RunCoreAsync(
            string sourcePath,
            FfmpegOptions options,
            string? format,
            Action<string>? log,
            CancellationToken ct)
        {
            string sourceFull;
            try
            {
                sourceFull = SourceFileReplacement.ValidateSource(sourcePath);
            }
            catch (Exception ex)
            {
                return Fail(ex.Message, sourcePath: sourcePath);
            }

            if (options.JpegEncoderChoice != JpegEncoderChoice.EntropyOnly)
                return Fail("replace-source requires the entropy-only JPEG encoder", sourcePath: sourceFull);
            var effectiveFormat = (format ?? "").Trim().TrimStart('.').ToLowerInvariant();
            if (effectiveFormat is not ("jpg" or "jpeg"))
                return Fail("replace-source only supports JPEG output", sourcePath: sourceFull);

            string? staging = null;
            JpegEntropyResult? entropy = null;
            try
            {
                var snapshot = await SourceFileReplacement.CaptureAsync(sourceFull, ct).ConfigureAwait(false);
                log?.Invoke($"[jpeg-replace] source snapshot sha256={Short(snapshot.Sha256)} bytes={snapshot.Length}\n");

                staging = SourceFileReplacement.CreateStagingPath(sourceFull);
                log?.Invoke("[jpeg-replace] candidate will be staged in the source directory after verification\n");

                entropy = await JpegEntropyService.RunAsync(
                    sourceFull,
                    staging,
                    options,
                    effectiveFormat,
                    allowOverwriteExisting: true,
                    log,
                    ct,
                    captureCandidate: true).ConfigureAwait(false);

                if (!entropy.Success)
                {
                    return new JpegEntropyReplaceResult
                    {
                        Success = false,
                        SourceUnchanged = true,
                        Error = entropy.Error ?? "entropy-only failed",
                        SourcePath = sourceFull,
                        Entropy = entropy,
                    };
                }

                var candidateBytes = entropy.CandidateBytes;
                if (candidateBytes == null && !File.Exists(staging))
                    return new JpegEntropyReplaceResult
                    {
                        Success = false,
                        SourceUnchanged = true,
                        Error = "entropy-only reported success but no candidate is available",
                        SourcePath = sourceFull,
                        Entropy = entropy,
                    };

                var candidateSha = candidateBytes != null
                    ? Convert.ToHexString(SHA256.HashData(candidateBytes))
                    : await SourceFileReplacement.HashFileAsync(staging!, ct).ConfigureAwait(false);
                if (string.Equals(candidateSha, snapshot.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    log?.Invoke("[jpeg-replace] candidate is byte-identical to source; no replacement needed\n");
                    return new JpegEntropyReplaceResult
                    {
                        Success = true,
                        SourceUnchanged = true,
                        SourcePath = sourceFull,
                        SourceSha256 = snapshot.Sha256,
                        CandidateSha256 = candidateSha,
                        Entropy = entropy,
                    };
                }

                var pixel = candidateBytes != null
                    ? await JpegPixelVerifier.VerifyBytesAsync(
                        sourceFull, candidateBytes, options.JpegEntropyGainMap, ct).ConfigureAwait(false)
                    : await JpegPixelVerifier.VerifyAsync(
                        sourceFull, staging!, options.JpegEntropyGainMap, ct).ConfigureAwait(false);
                if (!pixel.Success)
                {
                    log?.Invoke("[jpeg-replace] pixel verification failed: " + pixel.Error + "\n");
                    return new JpegEntropyReplaceResult
                    {
                        Success = false,
                        SourceUnchanged = true,
                        Error = pixel.Error ?? "pixel verification failed",
                        SourcePath = sourceFull,
                        SourceSha256 = snapshot.Sha256,
                        CandidateSha256 = candidateSha,
                        Entropy = entropy,
                    };
                }

                var sourcePixels = pixel.Source!;
                log?.Invoke($"[jpeg-replace] pixel primary sha256={Short(sourcePixels.PrimarySha256)}\n");
                if (sourcePixels.GainMapSha256 != null)
                    log?.Invoke($"[jpeg-replace] pixel gainmap sha256={Short(sourcePixels.GainMapSha256)}\n");

                // 候选先留在内存；像素校验通过后才落 staging，避免校验失败时在源目录留临时件。
                if (candidateBytes != null && !File.Exists(staging))
                {
                    await File.WriteAllBytesAsync(staging!, candidateBytes, ct).ConfigureAwait(false);
                    log?.Invoke("[jpeg-replace] staging candidate written after pixel verification\n");
                }

                var pauseText = Environment.GetEnvironmentVariable("FFMPEGGUI_REPLACE_TEST_PAUSE_MS");
                if (int.TryParse(pauseText, out var pauseMs) && pauseMs > 0)
                {
                    log?.Invoke("[jpeg-replace] test pause " + pauseMs + " ms before commit\n");
                    await Task.Delay(pauseMs, ct).ConfigureAwait(false);
                }

                // 像素校验期间源文件仍可能被外部程序改写；替换前必须再确认一次。
                await SourceFileReplacement.EnsureUnchangedAsync(sourceFull, snapshot, ct).ConfigureAwait(false);

                var commit = await SourceFileReplacement.ReplaceAsync(
                    staging,
                    sourceFull,
                    snapshot,
                    async _ =>
                    {
                        var afterBytes = await SourceFileReplacement
                            .HashFileAsync(sourceFull, CancellationToken.None).ConfigureAwait(false);
                        if (!string.Equals(afterBytes, candidateSha, StringComparison.OrdinalIgnoreCase))
                            throw new SourceReplacementException(
                                "post-replace byte hash does not match candidate");

                        if (!await JpegPixelVerifier.HashSetsEqualAsync(
                                sourcePixels, sourceFull, options.JpegEntropyGainMap, CancellationToken.None)
                                .ConfigureAwait(false))
                            throw new SourceReplacementException(
                                "post-replace pixel hash does not match original source");

                        log?.Invoke("[jpeg-replace] post-replace byte/pixel verification passed\n");
                    },
                    log,
                    ct).ConfigureAwait(false);

                log?.Invoke($"[jpeg-replace] source replaced: {sourceFull}\n");
                if (commit.BackupRetained)
                    log?.Invoke("[jpeg-replace] backup retained at " + commit.BackupPath + "\n");

                return new JpegEntropyReplaceResult
                {
                    Success = true,
                    SourceReplaced = true,
                    SourcePath = sourceFull,
                    SourceSha256 = candidateSha,
                    CandidateSha256 = candidateSha,
                    PrimaryPixelSha256 = sourcePixels.PrimarySha256,
                    GainMapPixelSha256 = sourcePixels.GainMapSha256,
                    BackupRetained = commit.BackupRetained,
                    BackupPath = commit.BackupPath,
                    Entropy = entropy,
                };
            }
            catch (SourceReplacementRollbackException ex)
            {
                log?.Invoke("[jpeg-replace] " + ex.Message + "\n");
                return new JpegEntropyReplaceResult
                {
                    Success = false,
                    SourceUnchanged = true,
                    Error = ex.Message,
                    SourcePath = sourceFull,
                    Entropy = entropy,
                };
            }
            catch (SourceReplacementCriticalException ex)
            {
                log?.Invoke("[jpeg-replace] critical: " + ex.Message + "; backup=" + ex.BackupPath + "\n");
                return new JpegEntropyReplaceResult
                {
                    Success = false,
                    SourceUnchanged = false,
                    BackupRetained = true,
                    BackupPath = ex.BackupPath,
                    Error = ex.Message,
                    SourcePath = sourceFull,
                    Entropy = entropy,
                };
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                log?.Invoke("[jpeg-replace] failed: " + ex.Message + "\n");
                return new JpegEntropyReplaceResult
                {
                    Success = false,
                    SourceUnchanged = true,
                    Error = ex.Message,
                    SourcePath = sourceFull,
                    Entropy = entropy,
                };
            }
            finally
            {
                if (!string.IsNullOrWhiteSpace(staging))
                {
                    try
                    {
                        if (File.Exists(staging))
                        {
                            SourceFileReplacement.DeleteTransactionFile(staging, log);
                            log?.Invoke("[jpeg-replace] staging cleanup done\n");
                        }
                    }
                    catch (Exception cleanupEx)
                    {
                        log?.Invoke("[jpeg-replace] staging cleanup failed: " + cleanupEx.Message + "\n");
                    }
                }
            }
        }

        private static JpegEntropyReplaceResult Fail(string error, string? sourcePath = null)
            => new()
            {
                Success = false,
                SourceUnchanged = true,
                Error = error,
                SourcePath = sourcePath,
            };

        private static string Short(string? hash)
            => string.IsNullOrWhiteSpace(hash) ? "-" : hash[..Math.Min(16, hash.Length)];
    }
}
