using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FfmpegGui.Models;

namespace FfmpegGui.Services
{
    public sealed class JpegPixelHash
    {
        public int Index { get; init; }
        public string Kind { get; init; } = "";
        public int Width { get; init; }
        public int Height { get; init; }
        public string PixelFormat { get; init; } = "";
        public string Sha256 { get; init; } = "";
    }

    public sealed class JpegPixelHashSet
    {
        public List<JpegPixelHash> Images { get; } = new();
        public string? PrimarySha256 => Images.Count > 0 ? Images[0].Sha256 : null;
        public string? GainMapSha256 => Images.Count > 1 ? Images[1].Sha256 : null;
    }

    public sealed class JpegPixelVerificationResult
    {
        public bool Success { get; init; }
        public string? Error { get; init; }
        public JpegPixelHashSet? Source { get; init; }
        public JpegPixelHashSet? Candidate { get; init; }
    }

    /// <summary>
    /// 替换源文件前的“解码后像素图逐哈希”校验。
    ///
    /// 判据是 JPEG 解码器的**原生 raw 平面**（gray / yuvj420p / yuvj422p / yuvj444p），
    /// 不做任何 ICC、色彩空间或 RGB 转换。这样 ICC 归一、ISO/XMP 元数据变化不会被
    /// 误判成像素变化，同时能证明 DCT/量化/采样/尺寸/像素确实未变。
    /// </summary>
    public static class JpegPixelVerifier
    {
        // 解码子进程必须有硬上限：ct 只覆盖调用方取消，ffmpeg 自身卡住时不能永久占住队列槽。
        private static readonly TimeSpan DecodeTimeout = TimeSpan.FromSeconds(120);
        public static async Task<JpegPixelVerificationResult> VerifyBytesAsync(
            string sourcePath, byte[] candidateBytes, bool allowGainMap, CancellationToken ct)
        {
            JpegPixelHashSet source;
            JpegPixelHashSet candidate;
            try
            {
                source = await HashFileAsync(sourcePath, allowGainMap, ct).ConfigureAwait(false);
                candidate = await HashBytesAsync(candidateBytes, allowGainMap, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return new JpegPixelVerificationResult
                {
                    Success = false,
                    Error = ex.Message,
                };
            }

            return Compare(source, candidate);
        }

        public static async Task<bool> HashSetsEqualAsync(
            JpegPixelHashSet expected, byte[] bytes, bool allowGainMap, CancellationToken ct)
        {
            var actual = await HashBytesAsync(bytes, allowGainMap, ct).ConfigureAwait(false);
            return Equal(expected, actual);
        }

        private static JpegPixelVerificationResult Compare(JpegPixelHashSet source, JpegPixelHashSet candidate)
        {
            if (source.Images.Count != candidate.Images.Count)
            {
                return new JpegPixelVerificationResult
                {
                    Success = false,
                    Error = $"image count mismatch: source={source.Images.Count}, candidate={candidate.Images.Count}",
                    Source = source,
                    Candidate = candidate,
                };
            }

            for (int i = 0; i < source.Images.Count; i++)
            {
                var a = source.Images[i];
                var b = candidate.Images[i];
                if (!HashEqual(a, b))
                {
                    return new JpegPixelVerificationResult
                    {
                        Success = false,
                        Error = $"pixel hash mismatch at image {i} ({a.Kind}): "
                                + $"layout {a.Width}x{a.Height}/{a.PixelFormat} vs "
                                + $"{b.Width}x{b.Height}/{b.PixelFormat}",
                        Source = source,
                        Candidate = candidate,
                    };
                }
            }

            return new JpegPixelVerificationResult
            {
                Success = true,
                Source = source,
                Candidate = candidate,
            };
        }

        private static bool Equal(JpegPixelHashSet a, JpegPixelHashSet b)
        {
            if (a.Images.Count != b.Images.Count) return false;
            for (int i = 0; i < a.Images.Count; i++)
                if (!HashEqual(a.Images[i], b.Images[i])) return false;
            return true;
        }

        private static bool HashEqual(JpegPixelHash a, JpegPixelHash b)
            => a.Width == b.Width && a.Height == b.Height
               && string.Equals(a.PixelFormat, b.PixelFormat, StringComparison.Ordinal)
               && string.Equals(a.Sha256, b.Sha256, StringComparison.OrdinalIgnoreCase);

        public static async Task<JpegPixelVerificationResult> VerifyAsync(
            string sourcePath, string candidatePath, bool allowGainMap, CancellationToken ct)
        {
            JpegPixelHashSet source;
            JpegPixelHashSet candidate;
            try
            {
                source = await HashFileAsync(sourcePath, allowGainMap, ct).ConfigureAwait(false);
                candidate = await HashFileAsync(candidatePath, allowGainMap, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return new JpegPixelVerificationResult
                {
                    Success = false,
                    Error = ex.Message,
                };
            }

            return Compare(source, candidate);
        }

        public static async Task<bool> HashSetsEqualAsync(
            JpegPixelHashSet expected, string path, bool allowGainMap, CancellationToken ct)
        {
            var actual = await HashFileAsync(path, allowGainMap, ct).ConfigureAwait(false);
            return Equal(expected, actual);
        }

        /// <summary>读取一张 JPEG 文件内每个顶层图像的像素哈希；GainMap 容器会得到 2 项。</summary>
        public static async Task<JpegPixelHashSet> HashFileAsync(
            string path, bool allowGainMap, CancellationToken ct)
        {
            var bytes = await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false);
            return await HashBytesAsync(bytes, allowGainMap, ct).ConfigureAwait(false);
        }

        public static async Task<JpegPixelHashSet> HashBytesAsync(
            byte[] bytes, bool allowGainMap, CancellationToken ct)
        {
            var container = GainMapDecoder.JpegContainer.Parse(bytes)
                ?? throw new JpegPixelVerificationException("JPEG container parse failed");
            if (container.Images.Count == 0)
                throw new JpegPixelVerificationException("no top-level JPEG image found");
            if (container.Images.Count > 2)
                throw new JpegPixelVerificationException(
                    $"unsupported multi-image JPEG for verification: {container.Images.Count} images");
            if (container.Images.Count == 2 && !allowGainMap)
                throw new JpegPixelVerificationException(
                    "multi-image JPEG requires GainMap entropy mode");

            var primary = container.GetPrimaryImage()
                ?? throw new JpegPixelVerificationException("primary JPEG image missing");
            var images = new List<(int Index, string Kind, GainMapDecoder.JpegContainer.Img Img)>
            {
                (0, "primary", primary),
            };
            if (container.Images.Count == 2)
            {
                var secondary = container.GetSecondaryImage()
                    ?? throw new JpegPixelVerificationException("gain-map JPEG image missing");
                images.Add((1, "gainmap", secondary));
            }

            var result = new JpegPixelHashSet();
            foreach (var (index, kind, img) in images)
            {
                var slice = container.Slice(img);
                var layout = JpegEntropyService.InspectNativeLayout(slice, ct)
                    ?? throw new JpegPixelVerificationException(
                        $"unsupported native layout at image {index} ({kind})");
                var hash = await HashDecodedPixelsAsync(slice, layout, ct).ConfigureAwait(false);
                result.Images.Add(new JpegPixelHash
                {
                    Index = index,
                    Kind = kind,
                    Width = layout.Width,
                    Height = layout.Height,
                    PixelFormat = layout.PixelFormat,
                    Sha256 = hash,
                });
            }

            return result;
        }

        private static async Task<string> HashDecodedPixelsAsync(
            byte[] jpegBytes, JpegNativeLayout layout, CancellationToken ct)
        {
            var ffmpeg = AppSettingsService.Current.FfmpegPath;
            if (string.IsNullOrWhiteSpace(ffmpeg) || !File.Exists(ffmpeg))
                throw new JpegPixelVerificationException("ffmpeg not found for pixel verification");

            var psi = new ProcessStartInfo
            {
                FileName = ffmpeg,
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            psi.ArgumentList.Add("-hide_banner");
            psi.ArgumentList.Add("-loglevel");
            psi.ArgumentList.Add("error");
            psi.ArgumentList.Add("-f");
            psi.ArgumentList.Add("image2pipe");
            psi.ArgumentList.Add("-vcodec");
            psi.ArgumentList.Add("mjpeg");
            psi.ArgumentList.Add("-i");
            psi.ArgumentList.Add("pipe:0");
            psi.ArgumentList.Add("-frames:v");
            psi.ArgumentList.Add("1");
            psi.ArgumentList.Add("-threads");
            psi.ArgumentList.Add("1");
            psi.ArgumentList.Add("-pix_fmt");
            psi.ArgumentList.Add(layout.PixelFormat);
            psi.ArgumentList.Add("-f");
            psi.ArgumentList.Add("rawvideo");
            psi.ArgumentList.Add("pipe:1");

            using var decodeTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            decodeTimeout.CancelAfter(DecodeTimeout);
            var workCt = decodeTimeout.Token;

            using var process = new Process { StartInfo = psi };
            try
            {
                if (!process.Start())
                    throw new JpegPixelVerificationException("unable to start ffmpeg");

                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var header = Encoding.ASCII.GetBytes(
                    $"{layout.Width}x{layout.Height}:{layout.PixelFormat}:");
                hash.AppendData(header);

                long total = 0;
                var stdoutTask = Task.Run(async () =>
                {
                    var buffer = new byte[128 * 1024];
                    while (true)
                    {
                        int read = await process.StandardOutput.BaseStream
                            .ReadAsync(buffer, workCt).ConfigureAwait(false);
                        if (read <= 0) break;
                        hash.AppendData(buffer, 0, read);
                        total += read;
                    }
                });

                var stderrTask = process.StandardError.ReadToEndAsync(workCt);
                try
                {
                    await process.StandardInput.BaseStream.WriteAsync(jpegBytes, workCt).ConfigureAwait(false);
                    await process.StandardInput.BaseStream.FlushAsync(workCt).ConfigureAwait(false);
                    process.StandardInput.Close();
                }
                catch (Exception)
                {
                    // ffmpeg 可能提前退出；下面统一用退出码/stderr 报错。
                }

                await Task.WhenAll(stdoutTask, stderrTask).ConfigureAwait(false);
                await process.WaitForExitAsync(workCt).ConfigureAwait(false);
                var stderr = await stderrTask.ConfigureAwait(false);
                if (process.ExitCode != 0)
                    throw new JpegPixelVerificationException(
                        $"ffmpeg decode failed rc={process.ExitCode}: {stderr.Trim()}");

                long expected = ExpectedRawBytes(layout);
                if (expected <= 0 || total != expected)
                    throw new JpegPixelVerificationException(
                        $"decoded byte count mismatch: got {total}, expected {expected} "
                        + $"({layout.Width}x{layout.Height}/{layout.PixelFormat})");

                return Convert.ToHexString(hash.GetHashAndReset());
            }
            catch (JpegPixelVerificationException)
            {
                throw;
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
                throw new JpegPixelVerificationException(
                    $"ffmpeg decode timed out after {DecodeTimeout.TotalSeconds:0} s");
            }
            catch (OperationCanceledException)
            {
                try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
                throw;
            }
            catch (Exception ex)
            {
                try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
                throw new JpegPixelVerificationException("ffmpeg decode failed: " + ex.Message, ex);
            }
        }

        private static long ExpectedRawBytes(JpegNativeLayout layout)
        {
            long w = layout.Width;
            long h = layout.Height;
            return layout.PixelFormat switch
            {
                "gray" => w * h,
                "yuvj420p" => w * h + 2 * ((w + 1) / 2) * ((h + 1) / 2),
                "yuvj422p" => w * h + 2 * w * ((h + 1) / 2),
                "yuvj444p" => w * h * 3,
                _ => -1,
            };
        }
    }

    public sealed class JpegPixelVerificationException : Exception
    {
        public JpegPixelVerificationException(string message, Exception? inner = null) : base(message, inner)
        {
        }
    }
}
