using System;
using System.IO;
using System.Text;
using FfmpegGui.Services;

namespace ServiceProbe
{
    internal static partial class Program
    {
        /// <summary>
        /// raw-routes —— 非 DNG RAW 的**扩展名分派 + 路线日志分叉**判据。
        ///
        /// 为什么需要：ACR 路线只覆盖 `.dng`，CR3/NEF/ARW 等必须走 LibRaw 臂。
        /// 旧账本的 blindspot 记的是「没有真机品牌样本」；这里先用**无样本**的
        /// 路线判据把「扩展名识别」和「DNG/LibRaw 分叉」锁住，真实品牌解码仍是
        /// 独立盲区（不在本探针里冒充）。
        ///
        /// 只写临时占位文件，dngtool 必然解码失败；判据只看**解码前的路线日志**，
        /// 不把失败解码当成功。临时目录由宿主 TMP 根承载并在 finally 删除。
        /// </summary>
        private static void ProbeRawRoutes()
        {
            string[] positives =
            {
                ".dng", ".DNG", ".cr2", ".cr3", ".crw", ".nef", ".nrw",
                ".arw", ".srf", ".sr2", ".orf", ".raf", ".rw2", ".rwl",
                ".pef", ".3fr", ".srw", ".erf", ".kdc", ".dcr", ".mef",
                ".mos", ".iiq", ".bay", ".raw"
            };
            foreach (var ext in positives)
                Check(RawService.IsRawFile("probe" + ext), $"raw extension recognized: {ext}");

            foreach (var ext in new[] { ".x3f", ".jpg", ".jpeg", ".png", ".tif", ".tiff", ".txt" })
                Check(!RawService.IsRawFile("probe" + ext), $"non-raw extension rejected: {ext}");
            Check(!RawService.IsRawFile(""), "empty path is not raw");
            Check(!RawService.RawExtensions.Contains(".x3f"), "X3F remains deliberately excluded");

            if (!RawService.IsAvailable)
            {
                Skip("raw-routes: dngtool unavailable; extension checks ran, route log not judged");
                return;
            }

            var root = Path.Combine(Path.GetTempPath(), "raw-routes-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var arwLog = new StringBuilder();
                var arw = Path.Combine(root, "probe.ARW");
                File.WriteAllBytes(arw, new byte[] { 0, 1, 2, 3 });
                var arwOk = RunRoute(arw, Path.Combine(root, "arw.tif"), arwLog);
                var arwText = arwLog.ToString();
                Console.WriteLine("RAW-ROUTES arw ok=" + arwOk);
                Check(arwText.Contains("非 DNG 输入 ⇒ LibRaw 臂"), "ARW route logs the LibRaw arm");
                Check(!arwText.Contains("ACR 路线 = Adobe DNG SDK"), "ARW route does not log the DNG SDK arm");
                Check(arwText.Contains("DNG SDK 不读 .ARW"), "ARW route names the unsupported SDK extension");

                var dngLog = new StringBuilder();
                var dng = Path.Combine(root, "probe.dng");
                File.WriteAllBytes(dng, new byte[] { 0, 1, 2, 3 });
                var dngOk = RunRoute(dng, Path.Combine(root, "dng.tif"), dngLog);
                var dngText = dngLog.ToString();
                Console.WriteLine("RAW-ROUTES dng ok=" + dngOk);
                Check(dngText.Contains("ACR 路线 = Adobe DNG SDK"), "DNG route logs the Adobe DNG SDK arm");
                Check(dngText.Contains("-rdp -rdspace rec2020"), "DNG route uses -rdp with the requested render space");
                Check(!dngText.Contains("非 DNG 输入 ⇒ LibRaw 臂"), "DNG route does not log the LibRaw arm");
                Check(!dngText.Contains("-H 1"), "DNG route does not pass the LibRaw -H argument");
                Check(!dngText.Contains("-threads 1"), "DNG route does not pass the LibRaw -threads argument");
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        }

        private static bool RunRoute(string input, string output, StringBuilder log)
        {
            try
            {
                return RawService.PreProcessAsync(
                    input, output, s => log.Append(s),
                    default, highlightMode: 1, threads: 1, renderSpace: "rec2020")
                    .GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                log.Append("exception: " + ex.GetType().Name + ": " + ex.Message);
                return false;
            }
        }
    }
}
