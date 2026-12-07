using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace FfmpegGui.Services
{
    public class FormatCapabilities
    {
        public string Format { get; set; } = "";
        public bool SupportsQuality { get; set; }
        public bool SupportsChroma { get; set; }
        public bool SupportsBitDepth { get; set; }
        public bool SupportsMetadata { get; set; }
        public bool SupportsLossless { get; set; }
        /// <summary>是否支持 TV/PC 色彩范围控制（YUV 输出格式；RGB 原生/调色板格式不支持）</summary>
        public bool SupportsColorRange { get; set; }
        public List<int> SupportedBitDepths { get; set; } = new List<int>();
        public List<string> SupportedColorSpaces { get; set; } = new List<string>();
        /// <summary>是否支持 Gain Map (Ultra HDR) 编码</summary>
        public bool SupportsGainMap { get; set; }
        /// <summary>
        /// 能否在产物里落一个**能被回读的 EXIF IFD1 缩略图**（见 <c>ThumbnailService</c> 的实测矩阵）。
        /// 判据是「写入后消费者取得到图像数据」，不是「规范上允许」——所以按位赋值的依据是实测，
        /// 未实测过的格式一律 <c>false</c>（诚实原则：不确定就不给 UI 打开这条路）。
        /// </summary>
        public bool SupportsThumbnail { get; set; }
        /// <summary>是否原生支持 CICP (H.273) 色彩标记 (primaries/trc/matrix)</summary>
        public bool SupportsCicp { get; set; }
        /// <summary>CICP 支持说明（用于 UI 提示）</summary>
        public string CicpNote { get; set; } = "";
        /// <summary>
        /// ICC 嵌入支持级别:
        /// "native" = 编码器直接支持 -icc_profile
        /// "iccgen" = 需通过 iccgen 滤镜（FFmpeg ≥ 7.0 + lcms2）
        /// "" = 不支持
        /// </summary>
        public string IccEmbedSupport { get; set; } = "";
    }

    public static class FormatCapabilitiesService
    {
        // S-P1-5：必须是并发字典。写入发生在 InitializeAsync（后台初始化线程），读取发生在 UI 线程
        // （下拉框/能力提示），普通 Dictionary 并发读写会抛异常或读到损坏的内部状态。
        private static readonly ConcurrentDictionary<string, FormatCapabilities> _cache = new();

        /// <summary>
        /// 作废全部格式能力缓存。**换 ffmpeg 目录/包时必须调**：
        /// `SupportedColorSpaces` 是**在旧列表上累加**的语义 ⇒ 不清就等于"换了能力更弱的 ffmpeg 也回不去"
        /// （旧写法没有任何失效入口，全仓 0 调用点）。
        /// </summary>
        public static void ClearCache()
        {
            _cache.Clear();
        }

        public static FormatCapabilities? GetCapabilities(string format)
        {
            // ToLowerInvariant 而非 ToLower：缓存键全是 ASCII 小写字面量，
            // 用文化敏感转换会在土耳其语等区域把 "I" 变成 "ı"（无点 i）⇒ 查不到键。
            format = format.ToLowerInvariant();
            if (_cache.TryGetValue(format, out var cap)) return cap;
            return null;
        }

        public static async Task InitializeAsync(string? ffmpegPath = null)
        {
            // 1) 本地静态规则
            SeedLocalRules();
            // 2) 远端查询已禁用（离线优先，无网络依赖）
            // 3) 检测本地 ffmpeg 支持的编解码器/像素格式
            await DetectLocalFfmpegCapabilitiesAsync(ffmpegPath);
        }

        private static void SeedLocalRules()
        {
            // JPEG: mjpeg 仅 8-bit YUV，不支持 CICP；ICC(APP2) 是唯一权威色彩描述
            _cache["jpg"] = new FormatCapabilities
            {
                Format = "jpg",
                SupportsQuality = true,
                SupportsChroma = true,
                SupportsBitDepth = false,
                SupportsMetadata = true,
                SupportsLossless = false,
                SupportsGainMap = true,
                SupportsCicp = false,
                // 不支持 TV/PC 控制: mjpeg 编码器仅接受 yuvj (full range) 像素格式，limited 输入直接报错
                CicpNote = "JPEG 无 CICP 通路；ICC(APP2) 是唯一权威色彩描述（sRGB 出口也写标准 v4.4 ICC）；EXIF ColorSpace 仅 sRGB/Uncalibrated 提示，JFIF 不含色域",
                SupportedBitDepths = new List<int> { 8 },
                SupportedColorSpaces = new List<string> { "BT.709", "BT.2020" }
            };

            // PNG: 8/16-bit RGB，cHRM 块保留 CICP
            _cache["png"] = new FormatCapabilities
            {
                Format = "png",
                SupportsQuality = false,
                SupportsChroma = false,
                SupportsBitDepth = true,
                SupportsMetadata = true,
                SupportsLossless = true,
                SupportsCicp = true,
                CicpNote = "PNG cHRM 块保留 primaries/trc",
                SupportedBitDepths = new List<int> { 8, 16 },
                SupportedColorSpaces = new List<string> { "BT.709", "BT.2020" }
            };

            // WebP: VP8 仅 8-bit，不支持 CICP
            _cache["webp"] = new FormatCapabilities
            {
                Format = "webp",
                SupportsQuality = true,
                SupportsChroma = true,
                SupportsBitDepth = false,
                SupportsMetadata = true,
                SupportsLossless = true,
                SupportsCicp = false,
                // 不支持 TV/PC 控制: WebP 容器无范围标记，恒按 full range 约定解释，tv 输出会发灰
                CicpNote = "WebP 不支持 CICP；非 sRGB 时自动嵌入 ICC",
                SupportedBitDepths = new List<int> { 8 },
                SupportedColorSpaces = new List<string> { "BT.709" }
            };

            // AVIF: libaom-av1 支持 8/10/12-bit YUV+RGB，原生 CICP；GainMap 走 ISO-BMFF tmap
            _cache["avif"] = new FormatCapabilities
            {
                Format = "avif",
                SupportsQuality = true,
                SupportsChroma = true,
                SupportsBitDepth = true,
                SupportsMetadata = true,
                SupportsLossless = true,
                SupportsGainMap = true,
                SupportsCicp = true,
                SupportsColorRange = true, // AVIF CICP full_range_flag 原生支持 tv/pc
                CicpNote = "AVIF 原生支持 CICP (H.273)，8/10/12-bit；GainMap 走 ISO-BMFF tmap",
                SupportedBitDepths = new List<int> { 8, 10, 12 },
                SupportedColorSpaces = new List<string> { "BT.709", "BT.2020" }
            };

            // TIFF: 8/16-bit RGB/YUV，使用 ICC Profile（非 CICP）
            _cache["tiff"] = new FormatCapabilities
            {
                Format = "tiff",
                SupportsQuality = false,
                SupportsChroma = false,
                SupportsBitDepth = true,
                SupportsMetadata = true,
                SupportsLossless = true,
                SupportsCicp = false,
                CicpNote = "TIFF 使用 ICC Profile；非 sRGB 时自动嵌入 ICC",
                SupportedBitDepths = new List<int> { 8, 16 },
                SupportedColorSpaces = new List<string> { "BT.709", "BT.2020" }
            };

            // GIF: 256 色调色板，无色彩管理
            _cache["gif"] = new FormatCapabilities
            {
                Format = "gif",
                SupportsQuality = true,
                SupportsChroma = false,
                SupportsBitDepth = false,
                SupportsMetadata = false,
                SupportsLossless = false,
                SupportsCicp = false,
                CicpNote = "GIF 无色彩管理（256 色调色板）",
                SupportedBitDepths = new List<int> { 8 },
                SupportedColorSpaces = new List<string>()
            };

            // APNG: 动画 PNG，同 PNG 能力
            _cache["apng"] = new FormatCapabilities
            {
                Format = "apng",
                SupportsQuality = false,
                SupportsChroma = false,
                SupportsBitDepth = true,
                SupportsMetadata = false,
                SupportsLossless = true,
                SupportsCicp = true,
                CicpNote = "APNG 同 PNG，cHRM 块保留 CICP",
                SupportedBitDepths = new List<int> { 8, 16 },
                SupportedColorSpaces = new List<string> { "BT.709", "BT.2020" }
            };

            // JPEG XL: libjxl 8/16/32-bit RGB，原生 CICP
            _cache["jxl"] = new FormatCapabilities
            {
                Format = "jxl",
                SupportsQuality = true,
                SupportsChroma = true,
                SupportsBitDepth = true,
                SupportsMetadata = true,
                SupportsLossless = true,
                SupportsCicp = true,
                CicpNote = "JXL 原生 CICP + ICC，支持 8/16/32-bit",
                SupportedBitDepths = new List<int> { 8, 10, 12, 16, 32 },
                SupportedColorSpaces = new List<string> { "BT.709", "BT.2020" },
                // 2026-11-08 起 jxl 亦可承载增益图（jhgm box；判据口径见 ColorTransformPlan.Caps 的 jxl 条目）
                SupportsGainMap = true
            };

            // JPEG XR: JxrEncApp 外部工具，8/16/32-bit
            _cache["jxr"] = new FormatCapabilities
            {
                Format = "jxr",
                SupportsQuality = true,
                SupportsChroma = true,
                SupportsBitDepth = true,
                SupportsMetadata = true,
                SupportsLossless = true,
                SupportsCicp = false,
                CicpNote = "JXR 使用 EXIF ColorSpace + ICC",
                SupportedBitDepths = new List<int> { 8, 16, 32 },
                SupportedColorSpaces = new List<string> { "BT.709", "BT.2020" }
            };

            // DNG: dngtool 外部工具 (LibRaw + DNG SDK 1.7.1)，任意 RAW/DNG → DNG
            _cache["dng"] = new FormatCapabilities
            {
                Format = "dng",
                SupportsQuality = true,   // JXL 有损质量 (需勾选 JXL Modular 选项)
                SupportsChroma = false,
                SupportsBitDepth = false, // 保留源位深
                SupportsMetadata = true,
                SupportsLossless = true,
                SupportsCicp = false,
                CicpNote = "DNG 使用 Camera Profile + AsShot 白平衡",
                SupportedBitDepths = new List<int> { 8, 12, 14, 16 },
                SupportedColorSpaces = new List<string> { },
                SupportsGainMap = false
            };

            // WebM(Telegram 视频贴纸, 2026-11-03): VP9 8-bit yuva420p 固定 4:2:0, 质量走 -crf;
            // 无 ICC/CICP 载体(v1 保守口径, 见 ColorTransformPlan.Caps["webm"])。无位深/色度/无损旋钮。
            _cache["webm"] = new FormatCapabilities
            {
                Format = "webm",
                SupportsQuality = true,
                SupportsChroma = false,
                SupportsBitDepth = false,
                SupportsMetadata = false,
                SupportsLossless = false,
                SupportsCicp = false,
                CicpNote = "WEBM/VP9: limited-range YUV; no ICC/CICP carrier in v1",
                SupportedBitDepths = new List<int> { 8 },
                SupportedColorSpaces = new List<string> { "BT.709" }
            };

            // ── 缩略图（EXIF IFD1）兑现性：按 2026-10-02 本机实测赋值 ──
            // 测法：ffmpeg 造目标件（先验尺寸/FileType 非空）→ `exiftool -ThumbnailImage<=donor.jpg` →
            //       `exiftool -b -ThumbnailImage` 回读，**字节数须等于 `ThumbnailLength` 声明值**。
            // 实测通（写后取回 1980 B，首 4 字节 `ff d8 ff e0` 是真 JPEG）：
            //   jpg / png / **apng** / webp / avif / jxl
            //   ⇒ apng 与 png 共用 eXIf 通路，用第二个独立实现（`cjxl` 读 → `jxlinfo` 报 Exif 字节数）交叉核过：
            //     两者同为 2230 B，而 ffmpeg 造的悬空件只有 250 B ⇒ 差额就是被 muxer 丢掉的缩略图数据。
            //   avif 另有 `avifenc --exif FILE` 一条内嵌路（blob 逐字节往返 2152 B）。
            // 实测不通（一律「0 image files updated」，且 **退出码仍是 0** ⇒ 只看 rc 会假绿）：
            //   tiff / **gif** / **jxr**(FileType=HDP) / **dng**(FileType=DNG)
            //   ⇒ GIF 结构上就没有 EXIF 槽位；JXR 能收 ICC 却收不下 IFD1；DNG 虽为 TIFF 家族但 exiftool 拒建。
            // 未测 ⇒ 仍一律 false：无（能力表里 10 个条目已全部量过一遍）。
            foreach (var f in new[] { "jpg", "png", "apng", "webp", "avif", "jxl" })
                if (_cache.TryGetValue(f, out var thumbCap)) thumbCap.SupportsThumbnail = true;
        }

        private static async Task DetectLocalFfmpegCapabilitiesAsync(string? ffmpegPath = null)
        {
            try
            {
                var fileName = ffmpegPath ?? AppSettingsService.Current.FfmpegPath;
                if (string.IsNullOrWhiteSpace(fileName) || !System.IO.File.Exists(fileName))
                    return; // ffmpeg 不可用，跳过本地检测
                var psi = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = "-hide_banner -pix_fmts",
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    StandardOutputEncoding = System.Text.Encoding.UTF8
                };

                using var p = System.Diagnostics.Process.Start(psi);
                if (p == null) return;
                var outp = await p.StandardOutput.ReadToEndAsync();
                await p.WaitForExitAsync();

                // 简单判断是否支持特定像素格式
                foreach (var kv in _cache)
                {
                    var cap = kv.Value;
                    // ⚠ S-P1-5：**不要原地改** cap.SupportedColorSpaces —— 该对象在 SeedLocalRules() 里
                    // 就已经发布进缓存，UI 线程随时可能正在枚举这个 List；List<T> 非线程安全，
                    // 并发 Add + 枚举会抛 InvalidOperationException 或读到半成品。
                    // 改为 copy-on-write：在**新列表**上累加，最后整体替换属性 ⇒ 读者只会看到
                    // 「旧的完整列表」或「新的完整列表」，不会看到中间态。
                    var spaces = new List<string>(cap.SupportedColorSpaces ?? new List<string>());
                    void AddIfNotExists(string cs)
                    {
                        if (!spaces.Contains(cs, StringComparer.OrdinalIgnoreCase))
                            spaces.Add(cs);
                    }
                    if (outp.Contains("yuv444p")) AddIfNotExists("BT.709");
                    if (outp.Contains("yuv420p10le") || outp.Contains("yuv420p12le")) AddIfNotExists("BT.2020");
                    cap.SupportedColorSpaces = spaces;
                }
            }
            catch { }
        }
    }
}
