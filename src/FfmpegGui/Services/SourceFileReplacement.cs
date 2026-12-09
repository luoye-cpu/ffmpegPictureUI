using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace FfmpegGui.Services
{
    /// <summary>替换源文件前的只读快照。哈希用于发现编码期间的外部修改。</summary>
    public sealed class SourceFileSnapshot
    {
        public string FullPath { get; init; } = "";
        public long Length { get; init; }
        public DateTime LastWriteTimeUtc { get; init; }
        public DateTime CreationTimeUtc { get; init; }
        public FileAttributes Attributes { get; init; }
        public string Sha256 { get; init; } = "";
    }

    public sealed class SourceReplacementException : Exception
    {
        public SourceReplacementException(string message, Exception? inner = null) : base(message, inner)
        {
        }
    }

    /// <summary>替换后回读失败，但原文件已成功恢复。</summary>
    public sealed class SourceReplacementRollbackException : Exception
    {
        public SourceReplacementRollbackException(string message, Exception? inner = null) : base(message, inner)
        {
        }
    }

    /// <summary>替换后回读失败且回滚失败；原始字节仅存于内存或回滚临时件，必须点名路径。</summary>
    public sealed class SourceReplacementCriticalException : Exception
    {
        public string BackupPath { get; }

        public SourceReplacementCriticalException(string message, string backupPath, Exception? inner = null)
            : base(message, inner)
        {
            BackupPath = backupPath;
        }
    }

    public sealed class SourceReplacementCommitResult
    {
        public bool Replaced { get; init; }
        public bool BackupRetained { get; init; }
        public string? BackupPath { get; init; }
    }

    /// <summary>
    /// 源文件替换的底层事务：快照、同目录 staging、原子替换、回读回滚。
    /// 本类只做文件系统动作，不决定“像素是否一致”；后者由 JpegPixelVerifier 校验。
    /// </summary>
    public static class SourceFileReplacement
    {
        /// <summary>
        /// 源文件能否进入替换事务。只读/重解析点/非 JPEG/空文件一律拒绝；
        /// 不尝试清除只读属性，也不跟随符号链接。
        /// </summary>
        public static string ValidateSource(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new SourceReplacementException("source path is empty");

            var full = Path.GetFullPath(path);
            if (!File.Exists(full))
                throw new SourceReplacementException("source file does not exist: " + full);

            var ext = Path.GetExtension(full).ToLowerInvariant();
            if (ext is not (".jpg" or ".jpeg"))
                throw new SourceReplacementException("source must be .jpg/.jpeg: " + full);

            var attrs = File.GetAttributes(full);
            if ((attrs & FileAttributes.ReparsePoint) != 0)
                throw new SourceReplacementException("source is a reparse point/symlink; refusing to replace it: " + full);
            if ((attrs & FileAttributes.ReadOnly) != 0)
                throw new SourceReplacementException("source is read-only; refusing to replace it: " + full);

            var info = new FileInfo(full);
            if (!info.Exists || info.Length <= 0)
                throw new SourceReplacementException("source is empty or inaccessible: " + full);

            var dir = Path.GetDirectoryName(full);
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
                throw new SourceReplacementException("source directory does not exist: " + full);

            return full;
        }

        /// <summary>流式抓取源快照；读取期间若文件长度或 mtime 变化，直接失败。</summary>
        public static async Task<SourceFileSnapshot> CaptureAsync(string path, CancellationToken ct)
        {
            var full = Path.GetFullPath(path);
            var before = new FileInfo(full);
            if (!before.Exists)
                throw new SourceReplacementException("source file does not exist: " + full);

            long length = before.Length;
            var lastWrite = before.LastWriteTimeUtc;
            var creation = before.CreationTimeUtc;
            var attrs = before.Attributes;

            string sha;
            using (var fs = new FileStream(
                       full, FileMode.Open, FileAccess.Read, FileShare.Read,
                       128 * 1024, FileOptions.SequentialScan | FileOptions.Asynchronous))
            {
                var hash = await SHA256.HashDataAsync(fs, ct).ConfigureAwait(false);
                sha = Convert.ToHexString(hash);
            }

            var after = new FileInfo(full);
            if (!after.Exists || after.Length != length || after.LastWriteTimeUtc != lastWrite)
                throw new SourceReplacementException("source changed while taking its snapshot: " + full);

            return new SourceFileSnapshot
            {
                FullPath = full,
                Length = length,
                LastWriteTimeUtc = lastWrite,
                CreationTimeUtc = creation,
                Attributes = attrs,
                Sha256 = sha,
            };
        }

        /// <summary>源文件内容仍与快照一致？不一致就拒绝替换。</summary>
        public static async Task EnsureUnchangedAsync(
            string sourcePath, SourceFileSnapshot snapshot, CancellationToken ct)
        {
            var current = await CaptureAsync(sourcePath, ct).ConfigureAwait(false);
            if (!string.Equals(current.Sha256, snapshot.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new SourceReplacementException("source changed after the snapshot; refusing to replace it");
        }

        public static async Task<string> HashFileAsync(string path, CancellationToken ct)
        {
            using var fs = new FileStream(
                path, FileMode.Open, FileAccess.Read, FileShare.Read,
                128 * 1024, FileOptions.SequentialScan | FileOptions.Asynchronous);
            var hash = await SHA256.HashDataAsync(fs, ct).ConfigureAwait(false);
            return Convert.ToHexString(hash);
        }

        public static string CreateStagingPath(string sourcePath)
        {
            var full = Path.GetFullPath(sourcePath);
            var dir = Path.GetDirectoryName(full);
            if (string.IsNullOrWhiteSpace(dir))
                throw new SourceReplacementException("source directory is empty: " + full);
            var stem = Path.GetFileNameWithoutExtension(full);
            return Path.Combine(dir, $".{stem}.{Guid.NewGuid():N}.replace.tmp");
        }

        /// <summary>
        /// 同卷原子替换。候选与源必须位于同一目录；先把原文件读入内存做回滚底，
        /// 再用同卷 rename 原子替换；成功后调用 <paramref name="verifyAfterReplace"/>
        /// 做回读校验，校验失败则用内存原始字节回滚。
        /// 不使用“删除源再改名”的两步写法，避免源文件短暂消失。
        /// </summary>
        public static async Task<SourceReplacementCommitResult> ReplaceAsync(
            string stagingPath,
            string sourcePath,
            SourceFileSnapshot snapshot,
            Func<CancellationToken, Task> verifyAfterReplace,
            Action<string>? log,
            CancellationToken ct)
        {
            void Log(string line) => log?.Invoke(line + "\n");

            var fullSource = Path.GetFullPath(sourcePath);
            await EnsureUnchangedAsync(fullSource, snapshot, ct).ConfigureAwait(false);

            if (!File.Exists(stagingPath))
                throw new SourceReplacementException("staging candidate is missing: " + stagingPath);

            // 先把候选落稳；File.Replace 之前仍只动 staging，不动源文件。
            using (var fs = new FileStream(
                       stagingPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None,
                       64 * 1024, FileOptions.WriteThrough))
            {
                fs.Flush(flushToDisk: true);
            }

            // 原文件内容留在内存里做回滚。为什么不落 .bak：本机实测安全软件/文件过滤驱动
            // 会在替换后继续占用刚创建的 backup，File.Delete / DeleteOnClose 都无法在
            // 进程存活时清掉目录项，成功路径会永久留下 .bak；内存回滚则成功路径零临时件。
            // 沿用快照的同一 ct；读入后必须再核一次快照，确认读到的就是被校验的版本。
            var originalBytes = await File.ReadAllBytesAsync(fullSource, ct).ConfigureAwait(false);
            await EnsureUnchangedAsync(fullSource, snapshot, ct).ConfigureAwait(false);

            var replaced = false;
            try
            {
                // 同卷 rename 是原子替换；不用 File.Replace。本机实测 ReplaceFile 会在
                // 源目录留下 `~RF*.TMP` 且 backup 句柄 delete-pending。File.Move(overwrite)
                // 走 MoveFileEx，同样不出现“先删源再改名”的空窗，且不产生系统临时件。
                File.Move(stagingPath, fullSource, overwrite: true);
                replaced = true;
                Log("[jpeg-replace] atomic replacement committed");

                try
                {
                    // 提交后的回读必须完成，不能被队列取消打断。
                    await verifyAfterReplace(CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception verifyEx)
                {
                    await RestoreFromMemoryAsync(fullSource, originalBytes, snapshot, Log).ConfigureAwait(false);
                    throw new SourceReplacementRollbackException(
                        "post-replace verification failed; original source restored", verifyEx);
                }

                return new SourceReplacementCommitResult { Replaced = true };
            }
            catch (SourceReplacementRollbackException)
            {
                throw;
            }
            catch (SourceReplacementCriticalException)
            {
                throw;
            }
            catch (Exception ex)
            {
                // 已确认替换成功但后续异常 ⇒ 必须回滚；尚未替换 ⇒ 源文件仍是原文件。
                if (replaced)
                {
                    try
                    {
                        await RestoreFromMemoryAsync(fullSource, originalBytes, snapshot, Log).ConfigureAwait(false);
                    }
                    catch (Exception restoreEx)
                    {
                        throw new SourceReplacementCriticalException(
                            "atomic replacement failed and rollback also failed; original bytes only in memory",
                            fullSource, new AggregateException(ex, restoreEx));
                    }
                }
                throw;
            }
        }

        /// <summary>
        /// 用内存中的原始字节回滚。写入同目录 restore staging 后 rename 回源路径；
        /// 失败时上报 restore staging 路径，绝不把候选态留在源路径上还假装成功。
        /// </summary>
        private static async Task RestoreFromMemoryAsync(
            string sourcePath, byte[] originalBytes, SourceFileSnapshot snapshot, Action<string> log)
        {
            var restorePath = CreateStagingPath(sourcePath);
            try
            {
                await File.WriteAllBytesAsync(restorePath, originalBytes, CancellationToken.None)
                    .ConfigureAwait(false);
                using (var fs = new FileStream(
                           restorePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None,
                           64 * 1024, FileOptions.WriteThrough))
                {
                    fs.Flush(flushToDisk: true);
                }
                File.Move(restorePath, sourcePath, overwrite: true);
            }
            catch (Exception ex)
            {
                throw new SourceReplacementCriticalException(
                    "rollback failed; original bytes only in memory, restore staging retained: " + restorePath,
                    restorePath, ex);
            }

            var restored = await HashFileAsync(sourcePath, CancellationToken.None).ConfigureAwait(false);
            if (!string.Equals(restored, snapshot.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new SourceReplacementCriticalException(
                    "rollback completed but restored bytes do not match the original snapshot",
                    sourcePath);
            try
            {
                File.SetCreationTimeUtc(sourcePath, snapshot.CreationTimeUtc);
                File.SetLastWriteTimeUtc(sourcePath, snapshot.LastWriteTimeUtc);
                File.SetAttributes(sourcePath, snapshot.Attributes);
            }
            catch (Exception metadataEx)
            {
                log("[jpeg-replace] rollback restored bytes but metadata restore failed: " + metadataEx.Message);
            }
            log("[jpeg-replace] rollback restored original source");
        }

        /// <summary>
        /// 删除事务临时件（staging）。File.Delete 在某些文件系统过滤驱动下会
        /// “返回成功但目录项仍在”；这里显式回读确认，避免成功替换后在源目录留下 .bak/.tmp。
        /// 只动事务临时件，绝不碰源文件。
        /// </summary>
        internal static void DeleteTransactionFile(string path, Action<string>? log)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return;

            Exception? last = null;
            // 用 FileOptions.DeleteOnClose 打开后关闭：删除由内核在句柄关闭时完成，
            // 不会像 File.Delete 那样被安全软件的临时扫描句柄挡住而“返回成功但目录项仍在”。
            for (var attempt = 0; attempt < 200; attempt++)
            {
                try
                {
                    File.SetAttributes(path, FileAttributes.Normal);
                    using (new FileStream(
                               path, FileMode.Open, FileAccess.Read,
                               FileShare.ReadWrite | FileShare.Delete,
                               4096, FileOptions.DeleteOnClose))
                    {
                    }
                }
                catch (Exception ex)
                {
                    last = ex;
                    log?.Invoke("[jpeg-replace] delete retry " + attempt + ": " + ex.Message + "\n");
                    try
                    {
                        File.SetAttributes(path, FileAttributes.Normal);
                        File.Delete(path);
                    }
                    catch (Exception deleteEx)
                    {
                        last = deleteEx;
                    }
                }

                if (!File.Exists(path))
                {
                    log?.Invoke("[jpeg-replace] deleted transaction file " + Path.GetFileName(path) + "\n");
                    return;
                }

                System.Threading.Thread.Sleep(50);
            }

            throw new IOException(
                "transaction file still exists after delete: " + path,
                last);
        }
    }
}
