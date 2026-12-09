using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FfmpegGui.Models
{
    /// <summary>
    /// 元数据处理模式
    /// </summary>
    public enum MetadataMode
    {
        PreserveAll,  // 保留所有元数据
        StripAll      // 删除所有元数据
    }

    /// <summary>
    /// ICC 色彩处理模式（CICP 始终启用，以下控制 ICC 文件的处理方式）
    /// </summary>
    public enum IccMode
    {
        /// <summary>模式1: 默认 — 输出不包含 ICC（输入端即使有 ICC 也丢弃），仅保留 CICP 标记</summary>
        None = 0,
        /// <summary>模式2: 携带 ICC — 源文件有 ICC 则保留，否则嵌入匹配色域的标准 ICC</summary>
        CarryIcc = 1,
        /// <summary>模式3: 烘焙 + 嵌入标准 ICC — 像素转换到标准色彩空间，输出嵌入标准 ICC</summary>
        BakeToStandard = 2,
        /// <summary>模式4: 仅烘焙 — 像素转换到标准色彩空间，输出不携带 ICC</summary>
        BakeOnly = 3
    }

    /// <summary>
    /// 运行时色彩来源。仅用于标记本程序生成的中间件，不能由普通输入声明冒充。
    /// </summary>
    public enum ColorSourceOrigin
    {
        None = 0,
        RawIntermediate = 1,
        UltraHdrDecoded = 2,
        ContainerDeclared = 3
    }

    /// <summary>
    /// 本次任务实际编码输入的色彩来源事实。
    /// <para>
    /// 这是运行时 provenance，不是用户预设字段：它必须随任务克隆传递，
    /// 但不能进入 settings.json、PresetData 或 CLI 预设序列化。
    /// </para>
    /// </summary>
    public sealed class ColorSourceProvenance
    {
        public ColorSourceOrigin Origin { get; set; } = ColorSourceOrigin.None;
        public string? OriginalInputPath { get; set; }
        public string? IntermediatePath { get; set; }
        public string? DeclaredPrimaries { get; set; }
        public string? DeclaredTrc { get; set; }

        public ColorSourceProvenance DeepClone() => new()
        {
            Origin = Origin,
            OriginalInputPath = OriginalInputPath,
            IntermediatePath = IntermediatePath,
            DeclaredPrimaries = DeclaredPrimaries,
            DeclaredTrc = DeclaredTrc
        };
    }

    public class FfmpegOptions
    {
        /// <summary>
        /// 运行时来源事实；不进入 settings/preset JSON。队列克隆时由 <see cref="DeepClone"/> 显式复制。
        /// </summary>
        [JsonIgnore]
        public ColorSourceProvenance? ColorSourceProvenance { get; set; }

        /// <summary>深度克隆（通过 JSON 序列化保证所有字段拷贝；运行时 provenance 显式深拷贝）</summary>
        public FfmpegOptions DeepClone()
        {
            var json = JsonSerializer.Serialize(this, AppJsonContext.Default.FfmpegOptions);
            var clone = JsonSerializer.Deserialize(json, AppJsonContext.Default.FfmpegOptions)!;
            clone.ColorSourceProvenance = ColorSourceProvenance?.DeepClone();
            return clone;
        }

        /// <summary>从 PresetData 应用预设到当前 FfmpegOptions 实例</summary>
        public void ApplyPresetData(PresetData p)
        {
            if (p.Format != null) Format = p.Format;
            if (p.Quality >= 0) Quality = p.Quality;
            if (p.Chroma != null) Chroma = p.Chroma;
            if (p.BitDepth != null) BitDepth = string.IsNullOrEmpty(p.BitDepth) ? null : int.TryParse(p.BitDepth, out var bd) ? bd : BitDepth;
            if (p.ColorSpace != null) ColorSpace = p.ColorSpace;
            UseAdvancedColorParameters = p.UseAdvancedColor;
            if (p.ColorPrimaries != null) ColorPrimaries = p.ColorPrimaries;
            if (p.ColorTrc != null) ColorTrc = p.ColorTrc;
            if (p.ColorMatrix != null) ColorMatrix = p.ColorMatrix;
            if (p.ColorRange != null) ColorRange = p.ColorRange;
            if (p.ColorOutMatrix != null) ColorOutMatrix = p.ColorOutMatrix;   // 输出矩阵模式（C-TOKEN@1）；null 不覆盖（旧预设不动）
            if (p.TonemapCurve != null) TonemapCurve = p.TonemapCurve;
            if (p.RawColorTarget != null) RawColorTarget = p.RawColorTarget;   // null 归一 ⇒ 保持模型默认（rec2020）
            AutoThreads = p.AutoThreads;
            Threads = p.ManualThreads;
            if (!string.IsNullOrWhiteSpace(p.MetadataMode) && Enum.TryParse<MetadataMode>(p.MetadataMode, true, out var mm))
                MetadataMode = mm;
            Lossless = p.Lossless;
            // 注：预设的 UseAdvancedCodec（高级编码面板开关）无对应的 FfmpegOptions 字段，
            // 其效果由下方各具体编码子选项（PngPred/JpegHuffman/JxlEffort 等）携带，故此处不需赋值。
            // （旧代码误将其赋给 UseAdvancedColorParameters，会错误开启高级色彩参数，已移除）

            if (p.PngPred != null) PngPred = p.PngPred;
            // PNG 优化器档位（png-optimizer-integration T4，C-CLI@1 clone 行：漏行 = preset/队列克隆丢档位）。
            // ⚠ 2026-11-11（beta12 后审查修复批 C3）：**字段缺席 ⇒ off**，不是"保持当前值"。
            //   旧预设（无此键）回放必须零漂移（= 未接入 oxipng 前的行为）；旧 JSON 经 PresetData 反序列化
            //   本就得到 "off"（属性初值），这里的 `?? "off"` 是防御第二道（显式 null 的 JSON 也归 off）。
            //   新默认 max 由 FfmpegOptions.PngOptimizer 初始化器承担，与预设回放无关。
            PngOptimizer = p.PngOptimizer ?? "off";
            if (p.PngDpi.HasValue) PngDpi = p.PngDpi;
            if (p.WebpPreset != null) WebpPreset = p.WebpPreset;
            if (p.AvifCpuUsed.HasValue) AvifCpuUsed = p.AvifCpuUsed;
            if (p.AvifStillPicture.HasValue) AvifStillPicture = p.AvifStillPicture;
            if (p.AvifRowMt.HasValue) AvifRowMt = p.AvifRowMt;
            if (p.JxlEffort.HasValue) JxlEffort = p.JxlEffort;
            if (p.JxlModular.HasValue) JxlModular = p.JxlModular;
            if (p.JpegHuffman != null) JpegHuffman = p.JpegHuffman;
            if (p.JpegDct != null) JpegDct = p.JpegDct;
            JpegProgressiveId = p.JpegProgressiveId;
            JxlLosslessJpeg = p.JxlLosslessJpeg;
            JxlPreserveUltrahdr = p.JxlPreserveUltrahdr;

            if (p.TiffCompressionAlgo != null) TiffCompressionAlgo = p.TiffCompressionAlgo;
            if (p.TiffDpi.HasValue) TiffDpi = p.TiffDpi;
            if (p.AvifTune != null) AvifTune = p.AvifTune;
            if (p.WebpCompressionLevel.HasValue) WebpCompressionLevel = p.WebpCompressionLevel;
            if (p.AvifSvtPreset.HasValue) AvifSvtPreset = p.AvifSvtPreset;
            if (p.AvifSvtTune != null) AvifSvtTune = p.AvifSvtTune;
            if (p.AvifAqMode != null) AvifAqMode = p.AvifAqMode;
            if (p.AvifEnableCdef.HasValue) AvifEnableCdef = p.AvifEnableCdef;
            if (p.AvifEnableIntrabc.HasValue) AvifEnableIntrabc = p.AvifEnableIntrabc;
            if (p.AvifDenoiseLevel.HasValue) AvifDenoiseLevel = p.AvifDenoiseLevel;
            if (p.AvifNvencAqStrength.HasValue) AvifNvencAqStrength = p.AvifNvencAqStrength;
            if (p.AvifNvencSpatialAq.HasValue) AvifNvencSpatialAq = p.AvifNvencSpatialAq;
            if (p.AvifLowPower.HasValue) AvifLowPower = p.AvifLowPower;
            if (p.AvifHwPresetLevel > 0) AvifHwPresetLevel = p.AvifHwPresetLevel;
            if (p.CjpegliChromaSubsampling != null) CjpegliChromaSubsampling = p.CjpegliChromaSubsampling;
            CjpegliProgressiveId = p.CjpegliProgressiveId;
            if (p.CjpegliOptimize.HasValue) CjpegliOptimize = p.CjpegliOptimize.Value;
            if (p.CjpegliAdaptiveQuant.HasValue) CjpegliAdaptiveQuant = p.CjpegliAdaptiveQuant.Value;
            if (p.CjpegliEncoderBackend != null) CjpegliEncoderBackend = p.CjpegliEncoderBackend;
            CjpegliPsnrTarget = p.CjpegliPsnrTarget;
            if (p.CjxlProgressive) CjxlProgressive = p.CjxlProgressive;
            if (p.CjxlPhotonNoiseIso > 0) CjxlPhotonNoiseIso = p.CjxlPhotonNoiseIso;
            if (p.CjxlAutoPhotonNoise) CjxlAutoPhotonNoise = p.CjxlAutoPhotonNoise;

            StripExifGps = p.StripExifGps;
            StripExifTime = p.StripExifTime;
            StripExifCamera = p.StripExifCamera;
            StripExifAll = p.StripExifAll;
            StripXmp = p.StripXmp;
            EnableThumbnail = p.EnableThumbnail;
            if (p.ThumbnailLongEdge.HasValue) ThumbnailLongEdge = p.ThumbnailLongEdge.Value;
            if (p.ThumbnailQuality.HasValue) ThumbnailQuality = p.ThumbnailQuality.Value;

            if (p.JpegGainMap) JpegGainMap = p.JpegGainMap;
            if (p.JpegGainMapQuality >= 0) JpegGainMapQuality = p.JpegGainMapQuality;
            if (p.JpegGainMapTargetNits > 0) JpegGainMapTargetNits = p.JpegGainMapTargetNits;
            JpegGainMapDownsample = p.JpegGainMapDownsample;
            JpegGainMapMultiChannel = p.JpegGainMapMultiChannel;
            if (!string.IsNullOrEmpty(p.JpegGainMapMetadata)) JpegGainMapMetadata = p.JpegGainMapMetadata;
            if (!string.IsNullOrEmpty(p.JpegGainMapBaseGamut)) JpegGainMapBaseGamut = p.JpegGainMapBaseGamut;
            // 注：`VendorGm*` 三个覆盖位**不进预设合并** —— 它们是 CLI/诊断用的校准参数，
            // 存进预设会让一台机器的临时校准悄悄影响另一台机器的预设。

            if (p.DngCompression >= 0) DngCompression = p.DngCompression;
            if (p.DngJxlQuality >= 0) DngJxlQuality = p.DngJxlQuality;
            DngLinear = p.DngLinear;
            DngLensCorrection = p.DngLensCorrection;
            if (p.DngJxlEffort > 0) DngJxlEffort = p.DngJxlEffort;
            if (p.DngJxlDecodeSpeed > 0) DngJxlDecodeSpeed = p.DngJxlDecodeSpeed;
            if (p.DngHighlightMode >= 0) DngHighlightMode = p.DngHighlightMode;
            if (p.DngBitDepth > 0) DngBitDepth = p.DngBitDepth;

            if (p.AnimationFps.HasValue) AnimationFps = p.AnimationFps;
            if (p.AnimationLoop.HasValue) AnimationLoop = p.AnimationLoop.Value;
            GifPaletteOptimize = p.GifPaletteOptimize;
            GifDither = p.GifDither;
            if (p.AnimationScaleW > 0) AnimationScaleW = p.AnimationScaleW;
            if (p.AnimationDuration > 0) AnimationDuration = p.AnimationDuration;

            if (!string.IsNullOrWhiteSpace(p.EncoderBackend) && Enum.TryParse<Services.EncoderBackend>(p.EncoderBackend, true, out var eb))
                EncoderBackend = eb;
            if (!string.IsNullOrWhiteSpace(p.EncoderName))
                Encoder = Services.EncoderInfo.ParseEncoderName(p.EncoderName);

            // JPEG 专属选择：新预设写 JpegEncoder；旧预设没有该键 ⇒ 从既有后端映射。
            // 非 JPEG 预设保持默认 Ffmpeg，不影响其它格式。
            if (!string.IsNullOrWhiteSpace(p.JpegEncoder)
                && Enum.TryParse<JpegEncoderChoice>(p.JpegEncoder, true, out var jec))
            {
                JpegEncoderChoice = jec;
            }
            else if (EncoderBackend == Services.EncoderBackend.Cjpegli)
            {
                JpegEncoderChoice = JpegEncoderChoice.Cjpegli;
            }
            else
            {
                JpegEncoderChoice = JpegEncoderChoice.Ffmpeg;
            }
            if (p.JpegEntropyIccOptimize.HasValue)
                JpegEntropyIccOptimize = p.JpegEntropyIccOptimize.Value;
            if (!string.IsNullOrWhiteSpace(p.JpegEntropyLevel) &&
                Enum.TryParse<JpegEntropyLevel>(p.JpegEntropyLevel, true, out var jel))
                JpegEntropyLevel = jel;
            else
                JpegEntropyLevel = JpegEntropyLevel.Basic; // 旧预设无此键 ⇒ 基础档，不继承上一个预设的激进档
            JpegEntropyGainMap = p.JpegEntropyGainMap ?? false;
            JpegEntropyGainMapMetadata = string.IsNullOrWhiteSpace(p.JpegEntropyGainMapMetadata)
                ? Services.GainMapEncoder.GainMapMetadataDefault
                : p.JpegEntropyGainMapMetadata.Trim().ToLowerInvariant();

            // 图片最长边限制
            EnableMaxDimension = p.EnableMaxDimension;
            if (p.MaxDimension > 0) MaxDimension = p.MaxDimension;

            if (!string.IsNullOrWhiteSpace(p.ColorStrategy) && ColorStrategyMapper.TryParse(p.ColorStrategy, out var cs))
                ColorStrategy = cs;
            else if (!string.IsNullOrWhiteSpace(p.IccMode) && Enum.TryParse<IccMode>(p.IccMode, true, out var icc))
                ColorStrategy = ColorStrategyMapper.FromIccMode(icc);   // 旧预设 IccMode 迁移
            if (p.IccFilePath != null) IccFilePath = p.IccFilePath;
            // ICC 版本档：null（旧预设）= 不覆盖，停在模型默认 v4.4；显式 "v2" 才回放兼容档。
            if (p.IccProfileVersion != null) IccProfileVersion = p.IccProfileVersion;
        }

        public string Format { get; set; } = "jpg";
        public int Quality { get; set; } = 75;
        /// <summary>色度子采样: auto/4:4:4/4:2:2/4:2:0（默认 auto 跟随输入/格式能力）</summary>
        public string Chroma { get; set; } = "auto";
        /// <summary>
        /// 位深：null = auto（不指定，由编码器自行判断）
        /// </summary>
        public int? BitDepth { get; set; } = null;
        /// <summary>
        /// <see cref="BitDepth"/> 被容器上限**就地钳制之前**的那一档 = 用户真正请求的位深；null = 未指定或从未被钳。
        /// <para>
        /// 为什么需要它（任务 #35）：<c>FfmpegCommandBuilder.Decision</c> 里
        /// `if (options.BitDepth.Value > capBd) options.BitDepth = capBd;` 是本仓唯一的位深事实源，
        /// 就地改写会把"用户要 10"这个事实**擦掉** ⇒ 规划层拿到的目标档已经是 8，于是
        /// `--bit-depth 10 -f webp`（请求 10、交付 8）这类**真实降位**成了零播报。
        /// 播报本身仍只由规划层 <c>CollectDegradations</c> ①b 登记（本字段只补它缺的那半个事实）。
        /// </para>
        /// ⚠ 不是用户可选项：预设 DTO（<c>PresetData</c>）里没有它，也不进简洁模式；
        ///   值由钳制点就地补记 ⇒ CLI/GUI/预设回放三种入口都会得到正确的请求档。
        /// </summary>
        public int? BitDepthRequested { get; set; } = null;
        public string? ColorSpace { get; set; }
        public bool UseAdvancedColorParameters { get; set; } = false;

        /// <summary>
        /// **值派生**判据：用户是否真的给了任一「精确色彩参数」（<see cref="ColorPrimaries"/> /
        /// <see cref="ColorTrc"/> / <see cref="ColorMatrix"/>）。
        /// <para>
        /// ⚠⚠ 一切**语义**判据一律用本属性，**不要**读 <see cref="UseAdvancedColorParameters"/> ——
        /// 后者自 2026-10-04 起只是 **UI 状态**（色彩面板是否展开 / 能否选模式 2/3/4），
        /// 不再参与色彩决策。设计裁定（用户 2026-10-04）：勾选与不勾选**不得**造成策略差别；
        /// 勾选只是"允许选 2/3/4 模式"，不勾选默认走**模式 1（Recommended）**。
        /// 模式 1 下三个下拉**允许 `auto`**（= 不指定，走自动默认）；模式 2/3/4 必须手动指定。
        /// </para>
        /// <para>
        /// 为什么必须值派生：命令行**从不**设置那个 UI 布尔（`CliParser` 无写点）⇒ 旧口径下
        /// `--color-primaries bt709 --color-trc srgb` 永远进不了"精确参数"分支 ⇒ 用户设了却无效
        /// （实测：ARW→TIF 交付 bt2020，而用户要 bt709）。
        /// </para>
        /// <para>
        /// 安全前提（2026-10-04 核过）：本仓所有**内部注入**都同时置开关与值
        /// （RAW 默认块 `QueueProcessor:620`、SDR JXL 输入声明 `:4331`）⇒ 改用本属性后行为不变；
        /// **唯一**开关与值不一致的路径就是 CLI，也正是要修的那条。
        /// </para>
        /// </summary>
        public bool HasExplicitColorParams =>
            !string.IsNullOrWhiteSpace(ColorPrimaries)
            || !string.IsNullOrWhiteSpace(ColorTrc)
            || !string.IsNullOrWhiteSpace(ColorMatrix);

        /// <summary>
        /// **目标轴**判据：用户是否显式指定了**目标色域 / 传递函数**（只认 `ColorPrimaries` / `ColorTrc`）。
        /// <para>
        /// ⚠⚠ 与 <see cref="HasExplicitColorParams"/> 的分工（2026-10-04 修一处**实机确证的回归**）：
        /// `ColorMatrix` 的文档语义是**输入矩阵声明**（`--color-matrix` 的 help 原话，`BuildColorArgsSplit`
        /// 也把它当 `-i` 前的输入声明）⇒ **它不是目标轴**。若把它算进"用户选了目标"，那些**互斥型**判据
        /// （`!advanced &amp;&amp; ColorSpace…` / `advanced ? ColorTrc非空 : ColorSpace…`）就会在
        /// `advanced` 为真时**整条丢掉 `ColorSpace` 目标**。
        /// 实测：`--color-matrix bt709 --color-space sRGB` 对 HDR(PQ) 源 → png ⇒ `决策：None`、
        /// 产物仍是 `smpte2084/bt2020`（用户要的 sRGB 被静默丢弃）；去掉 `--color-matrix` 则 `决策：Map`。
        /// </para>
        /// <para>
        /// ⇒ **凡判「目标是谁」的地方一律用本属性**（`DecideOutputColor` / `userTargetExplicit` /
        /// `NeedsHdrToSdrTonemap` / `noExplicitTarget` / `ColorEncodingHelper` / `rawUserChoseTarget`）；
        /// 判「是否给了精确参数（含输入声明）」才用 <see cref="HasExplicitColorParams"/>。
        /// </para>
        /// </summary>
        public bool HasExplicitColorTarget =>
            !string.IsNullOrWhiteSpace(ColorPrimaries)
            || !string.IsNullOrWhiteSpace(ColorTrc);
        /// <summary>
        /// ⚠⚠ **本组色彩三元组是「程序按 RAW 预处理默认值注入」的，不是用户显式指定**（2026-09-20 新增）。
        /// <para>
        /// 为什么需要它：<c>ColorIntentFactory</c> 在 <see cref="UseAdvancedColorParameters"/> 为 true 时，
        /// 用「<see cref="ColorTrc"/> 非空」判定 **`targetExplicit`**（= 用户显式指定了目标色彩）。
        /// 而 RAW 预处理（<c>QueueProcessor</c>）会注入 `ColorPrimaries` + `ColorTrc=linear`，
        /// 这两个值被**误当成用户意图** ⇒ `it.Target` 非 null ⇒ 规划层「**无色彩通路容器**（GIF/JXR）
        /// ⇒ 把目标钉成 sRGB」那条**不生效** ⇒ `Reject`
        /// （实测：**RAW → GIF 无路可走**，而普通 PNG → GIF 可以）。
        /// </para>
        /// <para>
        /// ⚠ 只影响**意图装配**（`targetExplicit` / 目标描述符），**不影响输出标注** ——
        /// 后者走另一条独立的线（<c>FfmpegCommandBuilder.EffectiveOutputColorTokens</c>），
        /// 仍按本组值写 CICP ⇒ 「RAW 默认色域按目标 HDR 能力取值」那条功能**不受影响**。
        /// </para>
        /// </summary>
        public bool ColorFromRawDefault { get; set; } = false;
        // ── RAW 中间件的**输入侧色彩声明**（2026-10-03 新增，运行时专用、不进预设）────────────
        // 为什么必须有这一对：`ColorPrimaries/ColorTrc` 目前**同时**被两处消费 ——
        //   ① `FfmpegCommandBuilder.BuildColorArgsSplit` 当作**输入声明**（写在 `-i` 之前）；
        //   ② `FfmpegCommandBuilder.DecideOutputColor`（高级分支）当作**输出语义**。
        // dngtool 的去马赛克产物是**线性**的，所以 ① 要 `linear`；而 ② 要的是**目标**（PQ / sRGB / …）。
        // 一对字段表达不了两个值 ⇒ 结果就是本仓实测到的「标签与像素相反」：
        // 输入被正确标成 linear，输出却被同一份 `linear` 拖住（`ColorTrc` 恒 linear ⇒ 目标永远是线性）。
        // ⇒ 这一对只喂 ①（以及 `ColorIntentFactory` 的**源描述符**）；`ColorPrimaries/ColorTrc`
        //   从此**只**表示输出目标。⚠ 运行时字段：**不要**加进 `PresetData`（预设是用户意图，不该带它）。
        /// <summary>RAW 中间件的输入侧 primaries 声明（仅 `BuildColorArgsSplit` / 源描述符消费）。</summary>
        public string? ColorSourceDeclPrimaries { get; set; }
        /// <summary>RAW 中间件的输入侧 trc 声明（dngtool 产物是线性 ⇒ 恒 "linear"）。</summary>
        public string? ColorSourceDeclTrc { get; set; }
        // ── 精确色彩三元组：**在属性入口规范化**（单一真值，2026-09-16）──
        //  这些值会原样拼进 ffmpeg 的 `-color_primaries/-color_trc/-colorspace`，而 ffmpeg 只认
        //  自己的常量名；CLI 面向用户宣传的却是友好名（`--color-trc srgb|pq|hlg`）、GUI 历史词表里
        //  还混有 zimg 风格名（bt2020ncl/ycgcocn）。不规范化 ⇒ `Unable to parse` ⇒ 退出码 -22、零产物。
        //  入口只有一个 ⇒ CLI / GUI / 预设 JSON / 程序内注入四条路径一次覆盖，模型内恒为规范名。
        private string? _colorPrimaries;
        private string? _colorTrc;
        private string? _colorMatrix;
        public string? ColorPrimaries
        {
            get => _colorPrimaries;
            set => _colorPrimaries = Services.ColorSpaceRegistry.NormalizePrimariesToken(value);
        }
        public string? ColorTrc
        {
            get => _colorTrc;
            set => _colorTrc = Services.ColorSpaceRegistry.NormalizeTrcToken(value);
        }
        public string? ColorMatrix
        {
            get => _colorMatrix;
            set => _colorMatrix = Services.ColorSpaceRegistry.NormalizeMatrixToken(value);
        }
        /// <summary>
        /// 输出色彩范围: null/"auto" = 自动（RGB 输入→pc），"tv" = limited（视频范围），"pc" = full（全范围）
        /// </summary>
        public string? ColorRange { get; set; }
        // ── 输出矩阵模式（C-TOKEN@1，color-matrix-options 计划）：独立于精确色彩三元组的输出轴 ──
        private string? _colorOutMatrix;
        /// <summary>
        /// **输出矩阵模式**：RGB→YUV 转换系数与容器标注（输出侧）；null = auto（不指定，
        /// 沿用现有推导，产物逐字节不变）。取值域为
        /// <see cref="Services.ColorSpaceRegistry.OutputMatrixTokens"/>（auto/rgb/bt709/bt601/
        /// bt470bg/smpte170m/smpte240m/fcc/bt2020nc/ycgco/xyb）。
        /// <para>
        /// ⚠ 与 <see cref="ColorMatrix"/>（**输入**矩阵声明，`-i` 前 -colorspace）语义正交：
        /// 一个管「源怎么读」、一个管「产物怎么转/怎么标」，同给不冲突、不合并。
        /// </para>
        /// <para>
        /// ⚠ 在属性入口归一（复刻 <see cref="ColorPrimaries"/>/<see cref="ColorTrc"/>/
        /// <see cref="ColorMatrix"/> 的「属性入口规范化，单一真值」模式）：bt601→smpte170m、
        /// 大小写不敏感、auto/空白→null、未知值原样保留（合法性拦截在 CLI 入口，
        /// 「能识别但格式不承载」在规划层 C-CAPS 判定）。⇒ CLI / GUI / 预设 JSON / 程序内注入
        /// 四条路径一次覆盖，模型内恒为归一后规范 token；采集层（CliParser /
        /// MainWindow.MapOutMatrixValue）自己的归一调用与 setter 幂等。
        /// </para>
        /// <para>
        /// ⚠ xyb 特殊成员：libjxl 内部感知色彩表示（非 H.273），仅 jxl / jpg(cjpegli) 出口承载——
        /// 承载判定在规划层（C-CAPS），本字段只存 token。auto（null）不触发任何播报；
        /// 显式值必须经规划层播报（C-REPORT@1）。
        /// </para>
        /// </summary>
        public string? ColorOutMatrix
        {
            get => _colorOutMatrix;
            set => _colorOutMatrix = Services.ColorSpaceRegistry.NormalizeOutMatrixToken(value);
        }
        /// <summary>HDR→SDR tonemap 曲线: null/"mobius"(默认)/"hable"/"reinhard"。仅对 HDR 降级生效。</summary>
        public string? TonemapCurve { get; set; }
        public int Threads { get; set; } = ComputeAutoThreads();
        /// <summary>
        /// 自动线程模式 (2026-08-15): 运行时按并发任务数动态分配。
        /// 每任务线程 = max(1, ProcessorCount / 并发数) — 所有任务合计吃满核数,
        /// 任务数超过核数时每任务 1 线程。手动/单线程模式为 false (用 Threads 固定值)。
        /// </summary>
        public bool AutoThreads { get; set; } = false;
        public MetadataMode MetadataMode { get; set; } = MetadataMode.PreserveAll;
        public string? Encoder { get; set; }
        /// <summary>编码器后端类型（由 UI 设置，供 QueueProcessor 调度）</summary>
        public Services.EncoderBackend EncoderBackend { get; set; } = Services.EncoderBackend.Ffmpeg;
        public bool Lossless { get; set; } = false;
        // 高级编码器私有选项
        public string? PngPred { get; set; }
        /// <summary>
        /// PNG 出口优化器档位（png-optimizer-integration，C-CLI@1；默认值变更 png-default-oxipng C-DEFOPT@1）：
        /// off|default|max|zopfli15|zopfli30，默认 <c>max</c>。
        /// off 时 PNG 出口行为与未集成前逐字节一致（R1.1）；非 off 时编码产物经 oxipng 后置重压（C-EXEC@1）：
        /// default = level 2 显式化（C-DEFARGV@1），max/zopfli15/zopfli30 沿 C-PARAMS@1。
        /// </summary>
        public string? PngOptimizer { get; set; } = "max";
        public int? PngDpi { get; set; }
        public string? WebpPreset { get; set; }
        /// <summary>WebP 无损模式压缩级别 (0-6, 0=最快)</summary>
        public int? WebpCompressionLevel { get; set; }
        public int? AvifCpuUsed { get; set; }
        public bool? AvifStillPicture { get; set; }
        public bool? AvifRowMt { get; set; }
        public int? JxlEffort { get; set; }
        public bool? JxlModular { get; set; }
        /// <summary>
        /// JPEG→JXL 无损重封装的**出厂默认**（2026-09-30 由 false 改为 true）。
        /// 默认值只此一处：<c>PresetData</c> 的初始值、面板不可见时的回落、以及各探针夹具都引它，
        /// 不再各写一份字面量（此前"数据模型默认 false + 采集式再与一个默认勾着的开关相与"
        /// 两道叠加，使这条功能在默认配置下永不可能生效）。
        /// </summary>
        public const bool DefaultJxlLosslessJpeg = true;
        /// <summary>
        /// JPEG→JXL 无损重封装模式：不解码像素，直接复制 DCT 系数（cjxl 的 <c>--lossless_jpeg=1</c>
        /// / jbrd 盒），速度极快且完全保留原图质量。
        /// <para>
        /// **本字段存的是「本次任务的有效值」，不是「用户开关的位置」**——有效值必须同时满足
        /// 「开关开着」**且**「输入真是 JPEG」。开关的默认值在
        /// <see cref="DefaultJxlLosslessJpeg"/>（2026-09-30 起为 **true**：默认走重封装）。
        /// 之所以不在这里直接默认 true：<c>ImageEncoderArgs.UnsupportedEncoderSettings</c> 只读这个布尔
        /// 就决定「引擎不可承接 jxl」（引擎要先解码，结构上无法复制 DCT 系数），而它**看不到输入格式**
        /// ⇒ 模型默认 true 会把 **PNG→JXL 整批挡出色彩引擎**。归一化在
        /// <c>QueueProcessor</c>（唯一同时看得到输入路径与 options 的执行漏斗）与 UI 采集式各做一次。
        /// </para>
        /// </summary>
        public bool JxlLosslessJpeg { get; set; } = false;
        /// <summary>
        /// CLI 侧「用户是否**显式**指定过无损重封装」（<c>--jxl-lossless-jpeg true|false</c>）。
        /// null = 没指定 ⇒ 按 <see cref="DefaultJxlLosslessJpeg"/> 取默认。
        /// 为什么需要这一格：布尔本身分不清"没写"和"写了 false"，而默认值翻成 true 之后，
        /// 拿 `opts.JxlLosslessJpeg == false` 判"用户要关"会把**没指定**也当成关。
        /// 只有 <c>CliParser.CreateQueueItems</c> 读它（UI 侧走控件本身的状态，不需要）。
        /// </summary>
        public bool? JxlLosslessJpegRequested { get; set; }
        /// <summary>cjxl 渐进式解码 (--progressive)</summary>
        public bool CjxlProgressive { get; set; } = false;
        /// <summary>cjxl 光子噪声 ISO (0=禁用, 100-3200)</summary>
        public int CjxlPhotonNoiseIso { get; set; } = 0;

        /// <summary>自动从输入图片 EXIF 元数据读取 ISO 用于光子噪声（每张图独立读取）</summary>
        public bool CjxlAutoPhotonNoise { get; set; } = false;
        /// <summary>JXL 处理 Ultra HDR JPEG 时保留增益图（解码后重新编码），false=无损重封装忽略增益图</summary>
        public bool JxlPreserveUltrahdr { get; set; } = true;
        /// <summary>解码的 Ultra HDR 输出色彩空间提示（线性 HDR 为 "RGB_D65_SRG_Rel_Lin"），用于 cjxl -x color_space=</summary>
        public string? DecodedUltraHdrColorSpace { get; set; }
        /// <summary>解码的 Ultra HDR 线性像素峰值亮度 (nits) = 203 × 2^GainMapMax，用于 cjxl --intensity_target 与 ffmpeg tonemap</summary>
        public float DecodedUltraHdrPeakNits { get; set; }

        /// <summary>
        /// 【运行时推导，非用户选项】超广色域「像素原样 + 仅靠 ICC 描述」保真路径的 ICC 绝对路径。
        /// 由色彩管线在探测到源为 ProPhoto/ROMM（色域超出 BT.2020，zscale/iccgen/CICP 均无法正确命名）
        /// 且能解析到命名 ICC 时设置：此时跳过像素转换与 iccgen，编码完成后由队列把该 ICC 附着到输出。
        /// null = 不适用（走原有 BT.2020 归一化）。
        /// </summary>
        public string? FaithfulIccPath { get; set; }

        // ── DNG 输出选项（dngtool 编码）──
        /// <summary>DNG 压缩方式: 0=无损 JPEG, 1=JPEG XL (DNG 1.7)。默认 JXL（最大压缩度）</summary>
        public int DngCompression { get; set; } = 1;
        /// <summary>DNG JXL 质量 (0=无损, 1-100=有损)。默认 0=无损（最好画质）</summary>
        public int DngJxlQuality { get; set; } = 0;
        /// <summary>DNG 输出布局: false=保留 CFA (Bayer, 可重新去马赛克), true=线性 DNG (无 CFA, 体积更小)。默认保留 CFA（信息无损）</summary>
        public bool DngLinear { get; set; } = false;
        /// <summary>DNG JXL 编码努力 (effort 1-9, 默认 7=压缩率与速度平衡)</summary>
        public int DngJxlEffort { get; set; } = 7;
        /// <summary>DNG JXL 解码速度提示 (DNG 规范 1-4, 默认 1=最高压缩率)</summary>
        public int DngJxlDecodeSpeed { get; set; } = 1;
        /// <summary>DNG 高光模式 (LibRaw -H, 0=裁剪, 1=高光恢复, 2=无裁剪/blend)。默认 1=高光恢复</summary>
        public int DngHighlightMode { get; set; } = 1;
        /// <summary>DNG 位深: 8/16 (dngtool -4/-6 即 8/16bit, 默认 16 保留原始位深)</summary>
        public int DngBitDepth { get; set; } = 16;
        /// <summary>
        /// DNG 镜头校正: 把**源 RAW 自己的**暗角/畸变/横向色差三张表换算成规范 OpcodeList3 opcode
        /// (FixVignetteRadial + [WarpRectilinear2 optional] + [WarpRectilinear required])。
        /// <para>默认 false —— 与其余 DNG 旋钮不同，它**改变渲染像素**，且产物与 Adobe 转换器的结果
        /// 分叉（Adobe 只把索尼标签原样塞进私有位，不换算成 opcode；见 docs/DNG_SONY_IDC.md §5e）。
        /// 源没有这三张表时 dngtool 点名 `lens-tables=absent` 且一个像素都不动，不是失败。</para>
        /// </summary>
        public bool DngLensCorrection { get; set; } = false;
        public string? JpegHuffman { get; set; }
        /// <summary>JPEG DCT 算法: "int" / "fastint" / "float"</summary>
        public string? JpegDct { get; set; }
        /// <summary>JPEG 渐进模式: -1=自动, 0=基线, 1=渐进 (Gain Map / mjpeg 路径)</summary>
        public int JpegProgressiveId { get; set; } = 0;  // 0=Baseline (Gain Map 推荐基线)
        /// <summary>
        /// JPEG 专属编码器选择（UI 是 JPEG 格自己的下拉，不是全局 EncoderBackend 的第六项）。
        /// <see cref="JpegEncoderChoice.EntropyOnly"/> ⇒ 只跑 jpegtran 熵编码优化，不重编码。
        /// 常规档的具体 FFmpeg 编码器名仍由 <see cref="Encoder"/> 携带。
        /// </summary>
        public JpegEncoderChoice JpegEncoderChoice { get; set; } = JpegEncoderChoice.Ffmpeg;
        /// <summary>
        /// 仅熵编码优化时的 ICC 自动优化开关：true = 标准 sRGB/P3/BT.2020 源 ICC 归一为更小的等价标准
        /// ICC，源无 ICC 时自动补标准 sRGB ICC；false = 逐字节保留源 ICC（源无 ICC 也不补）。
        /// 该选项只作用于 <see cref="JpegEncoderChoice.EntropyOnly"/>，不改变常规 JPEG 编码的 ICC 契约。
        /// </summary>
        public bool JpegEntropyIccOptimize { get; set; } = true;
        /// <summary>
        /// 仅熵编码优化的档位：Basic = jpegtran Huffman + 标准 ICC 归一；
        /// Aggressive = 额外做文件级结构清理（EXIF 缩略图、重复 APP/COM、EOI 尾随、Fill Bytes）。
        /// 不改变 DCT/量化/熵编码数据；ICC 内部不做重排/去重。
        /// </summary>
        public JpegEntropyLevel JpegEntropyLevel { get; set; } = JpegEntropyLevel.Basic;
        /// <summary>
        /// 熵编码路径是否处理 GainMap/MPF 容器。关闭（默认）时维持 fail-closed 拒绝；
        /// 打开后主图与增益图分别做 Huffman 无损重写，并重建 MPF 偏移。
        /// </summary>
        public bool JpegEntropyGainMap { get; set; } = false;
        /// <summary>
        /// GainMap 熵编码输出的元数据承载：<c>iso</c>（默认）/ <c>xmp</c> / <c>both</c>。
        /// 只影响元数据落点，不重新编码主图或增益图像素。
        /// </summary>
        public string JpegEntropyGainMapMetadata { get; set; } = Services.GainMapEncoder.GainMapMetadataDefault;
        // ── Gain Map (Ultra HDR) JPEG 选项 ──
        /// <summary>是否启用 Gain Map（JPEG/AVIF/JXL 输出；纯 C# GainMapEncoder + 各容器结构实现，无 libultrahdr 依赖）</summary>
        public bool JpegGainMap { get; set; } = false;
        /// <summary>Gain Map 压缩质量 (0-100)，-1 表示使用主 Quality 值</summary>
        public int JpegGainMapQuality { get; set; } = -1;
        /// <summary>目标显示器亮度 (nit)：默认 1000（显式指定）；置 0 = auto，优先读源 HDR 静态元数据
        /// (MaxCLL / mastering max_luminance)，无元数据时仍按 1000。</summary>
        public int JpegGainMapTargetNits { get; set; } = 1000;
        /// <summary>增益图下采样因子: 1=满分辨率, 2=1/2(默认), 4=1/4, 8=1/8</summary>
        public int JpegGainMapDownsample { get; set; } = 2;
        /// <summary>多通道增益图: true=RGB, false=灰度(默认,更小体积)</summary>
        public bool JpegGainMapMultiChannel { get; set; } = false;
        // ── 两图 GainMap 合成（SDR 底图 + HDR 参考）选项 ──
        /// <summary>
        /// 本次任务是否走「两图合成」而不是单输入增益图。第二张图的路径存在
        /// <see cref="FfmpegGui.Models.QueueItem.GainMapReferencePath"/>（每项一份，不进预设）。
        /// </summary>
        public bool GainMapCompose { get; set; } = false;
        /// <summary>
        /// 两图合成的 HDR 峰值（nits）：0 = auto（静态元数据优先，缺失时按内容实测）。
        /// 与 <see cref="JpegGainMapTargetNits"/> 分开的理由：后者默认 1000 是「显式指定」语义，
        /// 复用它会让「没填」与「就要 1000」不可区分 —— 合成模式的 auto 必须能表达。
        /// </summary>
        public int GainMapComposePeakNits { get; set; } = 0;
        /// <summary>
        /// 两图合成的增益图通道数：默认**三通道**。两张独立渲染的图通常不止差一个标量亮度
        ///（实测色度差异对：单色 10.98 dB vs 三通道 27.18 dB），单色只作为体积优先的显式选择。
        /// </summary>
        public bool GainMapComposeMultiChannel { get; set; } = true;
        /// <summary>
        /// 合成的**具体编码器**（面板「大类/小类」最终落到这里；null = 沿用旧优先级）。
        /// 合法值按容器分：JPEG ⇒ <c>cjpegli</c> | <c>mjpeg</c>；AVIF ⇒ <c>libaom-av1</c> | <c>libsvtav1</c>。
        /// 显式值在引擎侧**不可用即失败**，不静默换别的编码器。
        /// </summary>
        public string? GainMapComposeEncoder { get; set; }
        /// <summary>
        /// 合成的增益图元数据承载：<c>iso</c>（默认；JPEG APP2 ISO 21496-1 / AVIF tmap）|
        /// <c>xmp</c>（Ultra HDR v1 的 XMP hdrgm，仅 JPEG）| <c>both</c>（JPEG 两者并存）。
        /// AVIF 的增益图只能由 tmap 承载 ISO ⇒ AVIF 出口忽略 <c>xmp</c>（引擎点名拒绝）。
        /// </summary>
        public string GainMapComposeMetadata { get; set; } = Services.GainMapEncoder.GainMapMetadataDefault;
        /// <summary>元数据标记方式: "iso"(默认,只写 ISO 21496-1) / "xmp"(只写 hdrgm XMP,兼容旧栈) /
        /// "both"(两份都写)。取值域与组合合法性由 <c>GainMapEncoder.ValidateGainMapMetadata</c> 单点裁决。</summary>
        public string JpegGainMapMetadata { get; set; } = Services.GainMapEncoder.GainMapMetadataDefault;
        // ── 厂商增益图（OnePlus/OPPO `local.hdr.*`）参数覆盖：null = 不覆盖，沿用尾注实测值 ──
        // 存在的理由：144 B 参数块无公开规范，min/max 有两条独立读数互证、γ 只有单读数推断；
        // 留出覆盖位，将来拿到规范或对照样机时不必改代码就能校准（非法值只警告并回落实测）。
        // ⚠ 必须是 `float?` 而**不能是 float + NaN**：本类会被 System.Text.Json 序列化，
        //   而它默认**拒绝** NaN/Infinity（实测抛
        //   「The entry with key 'VendorGmGamma' could not be written because it was a NaN or Infinity value」
        //   ⇒ 设置落盘一炸，整个产品退出码 2、零产物，表现为一大片无关门禁红）。
        /// <summary>覆盖厂商 log2 增益下限（线性域取 2^值）；null=用尾注值。</summary>
        public float? VendorGmMin { get; set; }
        /// <summary>覆盖厂商 log2 增益上限；null=用尾注值。</summary>
        public float? VendorGmMax { get; set; }
        /// <summary>覆盖厂商 γ（施加时为 g^(1/γ)）；null=用尾注值。</summary>
        public float? VendorGmGamma { get; set; }
        /// <summary>
        /// **本次运行**解出的源 SDR 底图（gbrpf32le 无头裸流路径，值域 0..1 的 sRGB 编码值）。
        /// 增益图出口用它当出口底图 ⇒ `hdr/sdr` 才能出现 &lt;1 的暗部端点（T12/A 路配对重封装）。
        /// <para>标 `[JsonIgnore]`：这是流水线的中间产物路径，不是用户设置——进 settings/preset
        /// 会把一次运行的临时路径钉到下一次运行/另一台机器上。</para>
        /// </summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public string? GainMapSourceBaseRaw { get; set; }
        /// <summary>
        /// 增益图出口的底图取法（T12 审查第 6 条要的**回退粒度**）：<c>true</c>（默认）= A 路，
        /// 底图用源自己的 SDR 底图（<see cref="GainMapSourceBaseRaw"/>）；<c>false</c> = B 路，
        /// 出口自造 Reinhard 底图 —— 即 2026-10-15 之前的行为，用作对照臂与安全网。
        /// <para>为什么只留两态：三态里的 “on” 与默认态行为相同 ⇒ 死旋钮，按《产品选项设计的成本论据与隐藏原则》删掉。</para>
        /// </summary>
        public bool GainMapBaseFromSource { get; set; } = true;
        /// <summary>
        /// 两个出口（引擎 <c>RawColorPipeline</c> 与队列专用管线）**共用的唯一取底图入口**：
        /// 关掉 A 路时返回 null ⇒ 编码器自然回落 Reinhard。写在这里而不是各调用点判一次，
        /// 是因为两处各写一遍必然漂移（本仓反复修过这类缺陷）。
        /// </summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public string? GainMapSourceBaseRawForEncode => GainMapBaseFromSource ? GainMapSourceBaseRaw : null;
        /// <summary>
        /// 交给 GainMap 编码器的线性数组用的是哪一种单位：<c>true</c> = **1.0 是 SDR 白点**
        /// （解码器产出的 PFM 就是这一种），<c>false</c> = 1.0 是**峰值亮度**（zscale npl 语义，
        /// 编码器要再乘 peak/white 归一）。
        /// <para>存在理由：`AlreadyLinear` 支不走 zscale，值域原样是「1.0=SDR 白点」；若编码器
        /// 再乘一次 peakOverWhite，整张图被抬 1.217× ⇒ 源声明的 &lt;1 暗部端点被推到 0 以上，
        /// A 路的 gainMapMin 就永远测不出来（2026-10-15 实测 1% 分位 = 0.00000）。</para>
        /// </summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public bool GainMapInputIsSdrWhiteUnit { get; set; }
        /// <summary>
        /// GainMap 底图（base rendition）色域："srgb"（默认）或 "bt2020"。
        /// 两者均为 **SDR** 底（sRGB 传递 + 203nits 白点），HDR 完全由增益图承载；
        /// 选 bt2020 时底图像素由源原色映射到 Rec.2020 并附对应 SDR ICC
        /// （对齐 libultrahdr writeIccProfile(UHDR_CT_SRGB, cg) / ultrahdr_color_gamut = BT709|P3|BT2100）。
        /// </summary>
        public string JpegGainMapBaseGamut { get; set; } = "srgb";

        /// <summary>
        /// **HDR 实现模式**（用户-facing 单真值）：GainMap（SDR 底图 + 增益图）还是 Traditional（原生 PQ/HLG）。
        ///
        /// <para>
        /// ⚠ **这是对 <see cref="JpegGainMap"/> 的强类型视图，不是第二个存储字段** —— getter 读它、setter 写它。
        /// 这样做的理由：`JpegGainMap` 是**已持久化**的位（旧 CLI / 旧预设 / 旧 AppSettings 都在写），
        /// 若另起一个存储字段就必须在多处同步两个真值 —— 本仓反复修过这类「两套映射必然漂移」的缺陷。
        /// </para>
        /// <para>
        /// ⇒ 消费方**读**该用本属性（语义自明）；**不要**再新增读 `JpegGainMap` 的判定点。
        /// </para>
        /// </summary>
        public HdrImplementationMode HdrMode
        {
            get => JpegGainMap ? HdrImplementationMode.GainMap : HdrImplementationMode.Traditional;
            set => JpegGainMap = value == HdrImplementationMode.GainMap;
        }
        public string? TiffCompressionAlgo { get; set; }
        public int? TiffDpi { get; set; }
        public string? AvifTune { get; set; }
        public string? AvifPreset { get; set; }
        /// <summary>SVT-AV1 编码器 preset 值 (0-13, null=不指定)</summary>
        public int? AvifSvtPreset { get; set; }
        /// <summary>SVT-AV1 编码器 tune 类型</summary>
        public string? AvifSvtTune { get; set; }
        /// <summary>硬件编码器质量预设: 快速/平衡/高质量</summary>
        public string? AvifHwPreset { get; set; }
        /// <summary>硬件编码器预设数值 (1-7, 用于 NVENC p1-p7 / QSV veryfast-veryslow / VAAPI compression_level)</summary>
        public int AvifHwPresetLevel { get; set; } = 4;
        // ── libaom-av1 高级图像选项 ──
        /// <summary>自适应量化模式: null=默认, "variance"=适合照片, "complexity"=适合混合内容</summary>
        public string? AvifAqMode { get; set; }
        /// <summary>约束方向增强滤波器 (CDEF): null=默认开启, false=关闭提速但边缘可能有振铃</summary>
        public bool? AvifEnableCdef { get; set; }
        /// <summary>帧内块复制 (适合截图/UI/文字): null=默认开启, false=关闭</summary>
        public bool? AvifEnableIntrabc { get; set; }
        /// <summary>降噪+颗粒合成 (0=关闭): 对噪点多的照片先降噪后合成颗粒,大幅减小体积</summary>
        public int? AvifDenoiseLevel { get; set; }
        // ── NVENC 硬件编码器高级选项 ──
        /// <summary>NVENC 自适应量化强度 (0-15, 默认8): 值越大平坦区域压缩越激进</summary>
        public int? AvifNvencAqStrength { get; set; }
        /// <summary>NVENC 空间自适应量化: null=默认开启, false=关闭(均匀QP,可能更大文件)</summary>
        public bool? AvifNvencSpatialAq { get; set; }
        // ── QSV/VAAPI 硬件编码器选项 ──
        /// <summary>QSV/VAAPI 低功耗模式: true=固定功能硬件(质量可能下降但省电), null=默认关闭</summary>
        public bool? AvifLowPower { get; set; }

        // ── cjpegli / jpegli 专属高级选项 ──
        /// <summary>色度子采样: "auto"/"444"/"422"/"420"/"440"（默认 auto 跟随输入）</summary>
        public string CjpegliChromaSubsampling { get; set; } = "auto";
        /// <summary>
        /// 渐进模式: -1=未表达（不传 `-p`，交 cjpegli 自身默认 2=渐进）, 0=基线, 2=渐进。
        /// <para>
        /// 默认值 2 → -1（2026-10-09）：**产物不变**，实测同一素材三臂 md5 全等
        /// （省略 `-p` / `-p 2` / `--cjpegli-progressive -1` 均为 `9ee10590c96a079c`，
        /// 读数 `tests/output/jpegli-prog/e2e/o_{default,prog2,progAuto}/in.jpg`）——
        /// cjpegli 自身默认就是 `-p 2`（`-h`：Default: 2），所以"要渐进"从来不需要模型替用户填一个值。
        /// </para>
        /// <para>
        /// 为什么必须让默认表示"未表达"：`FfmpegCommandBuilder` 的 ③ 告警要在"任务其实走了 ffmpeg mjpeg、
        /// 你设的渐进档兑现不了"时点名。若默认仍是 2，每一个没碰过该选项的 CLI jpg 任务都会被当作
        /// "用户显式要渐进"而报警 ⇒ 告警恒响＝没有告警。
        /// 与 `PresetData.cs:109`（默认 -1）的不一致也一并消掉（`FfmpegOptions.cs:92` 是无条件覆写）。
        /// 2026-08-16 的原始意图（默认拿渐进、体积小 5-38%）由 cjpegli 的默认档继续兑现。
        /// </para>
        /// </summary>
        public int CjpegliProgressiveId { get; set; } = -1;
        /// <summary>Huffman 表优化</summary>
        public bool CjpegliOptimize { get; set; } = true;
        /// <summary>自适应量化</summary>
        public bool CjpegliAdaptiveQuant { get; set; } = true;
        /// <summary>编码器后端: "libjpeg" / "sjpeg"</summary>
        public string CjpegliEncoderBackend { get; set; } = "libjpeg";
        /// <summary>PSNR 目标 (sjpeg, 0=禁用)</summary>
        public float CjpegliPsnrTarget { get; set; } = 0;
        /// <summary>多线程是否可用（运行时检测，默认 false）</summary>
        public bool CjpegliMultiThreadAvailable { get; set; } = false;

        // ── ExifTool 隐私清理选项（仅在 exiftool 可用时生效）──
        /// <summary>删除 GPS 位置信息。
        /// <para><b>默认 false（=全保留）</b>：产品口径是"默认不勾选、全保留"，剥除只在用户显式要求时发生（GUI 勾选 / <c>--strip-gps</c> / <c>--strip-metadata</c>）。
        /// ⚠ 2026-10-20 之前这里是 true（当年按"隐私默认"定），与 GUI 的未勾选初值互相矛盾，且 CLI 的 <c>?? true</c> 会把第二个真值请回来 ⇒ 四处默认已统一。</para></summary>
        public bool StripExifGps { get; set; } = false;
        /// <summary>删除拍摄时间日期</summary>
        public bool StripExifTime { get; set; } = false;
        /// <summary>删除相机/镜头型号与拍摄参数</summary>
        public bool StripExifCamera { get; set; } = false;
        /// <summary>删除全部 EXIF 数据</summary>
        public bool StripExifAll { get; set; } = false;
        /// <summary>删除 XMP 元数据</summary>
        public bool StripXmp { get; set; } = false;

        /// <summary>
        /// 用户是否**显式**给出了"剥离描述性元数据"的请求（2026-10-05 新增）。
        /// <para><b>为什么需要它</b>：上面几个开关都有**默认值**（`StripExifGps` 现默认 false；旧史是 true），
        /// 而 `jxl` 的 **jbrd 无损重封装**与"剥除元数据"在结构上**不可兼得**（jbrd 逐字复制源 JPEG
        /// 码流，含 EXIF/GPS，而 exiftool 改不了 `jbrd` 内的字节 —— 实测）。
        /// 若拿"含默认值的开关"去决定要不要关重封装，就会**在默认路径上悄悄关掉无损重封装**，
        /// 而用户裁定「无损重封装是**绝对默认**」。
        /// ⇒ 只有**用户真的在命令行/界面要求了**（`--strip-gps` / `--strip-metadata` / …）才置位，
        /// 默认值**不**置位。这样：默认 = 无损重封装；显式要求剥除 = 放弃重封装并**点名**取舍。</para>
        /// <para>⚠ 由 CLI/UI 在**解析到显式请求**时置位，不要从别的开关推导（那会重新引入默认值问题）。</para>
        /// </summary>
        public bool StripDescriptiveExplicitly { get; set; } = false;

        // ── 缩略图（EXIF IFD1）──
        /// <summary>生成并嵌入 EXIF IFD1 缩略图。只有 <see cref="Services.FormatCapabilities.SupportsThumbnail"/>
        /// 为真的容器才兑现；不支持的容器**出声拒绝**，不静默丢弃。</summary>
        public bool EnableThumbnail { get; set; } = false;
        /// <summary>缩略图长边像素。默认 160 = EXIF 基线缩略图（160x128）的长边。</summary>
        public int ThumbnailLongEdge { get; set; } = 160;
        /// <summary>缩略图质量 1..100，映射到 ffmpeg 的 <c>-qscale:v</c>（见 <c>ThumbnailService.MapQualityToQscale</c>）。</summary>
        public int ThumbnailQuality { get; set; } = 75;

        /// <summary>
        /// 允许**覆盖已存在的输出文件**（2026-10-05 新增）。
        /// <para><b>默认 `true` = 保持既有行为</b>（历史上全链路无条件带 `-y`，静默覆盖）。
        /// 之所以默认不变：覆盖是本工具"重跑同一批"的既有语义，改成默认拒绝会打断所有人的既有脚本。</para>
        /// <para>但**静默**覆盖是不可逆的数据损失（实测：`out\pic.png` 里的既有内容被直接替换、
        /// 无提示、退出码 0；全仓唯一的覆盖确认在 `PresetManagerWindow`，与转换流程无关）。
        /// ⇒ 提供 <c>--no-overwrite</c> 让用户能要求"不覆盖"：此时**存在即拒绝该文件并点名**，
        /// 而不是默默毁掉它。GUI 侧对应"不覆盖已有文件"开关。</para>
        /// <para>⚠ 语义是"**拒绝并点名**"而不是"自动改名"：改名会掩盖冲突（用户以为写到了目标路径），
        /// 而本仓既有 `[output-conflict]` 自动改名那条**只处理同批内重名**，两者不冲突。</para>
        /// </summary>
        public bool AllowOverwriteExisting { get; set; } = true;

        // ── 色彩策略（取代旧 IccMode；源色彩恒自动检测，不再手动）──
        /// <summary>色彩策略（推荐/携带/仅CICP/手动），色彩处理总控。</summary>
        public ColorStrategy ColorStrategy { get; set; } = ColorStrategy.Recommended;

        /// <summary>
        /// 自生成 ICC 的规范版本档：<c>"v4"</c>（默认，v4.4.0）| <c>"v2"</c>（v2.0.0 兼容档，
        /// 真 v2：desc=descriptionType、cprt=textType、TRC=curv 采样，无 chad/bkpt）。
        /// <para>作用范围**只有自生成的命名 ICC**（ProPhoto/PQ 保真路径，
        /// <see cref="Services.IccProfileService.BuildNamedIcc"/>）；源图自带 ICC 一律原样字节携带、
        /// 绝不重写版本；用户 PLAN/iccs 文件也原样返回。</para>
        /// <para>v2 档的消费意义在**JPEG 出口**（Windows Photo Viewer/旧浏览器只认 v2）；
        /// 非 JPEG 出口即使传 "v2" 也会被调用方归一回 v4（见 ResolveFaithfulUltraWideIcc）。</para>
        /// </summary>
        public string IccProfileVersion { get; set; } = "v4";
        
        // ── 自研色彩引擎开关（三值语义，2026-09-16）──
        /// <summary>
        /// 色彩执行路径。**默认 `auto`**（用户指令「清理传统管线，以自研管线为准」）。
        /// <list type="bullet">
        /// <item><c>auto</c>（默认）：优先走自研引擎（`ColorStrategyPlanning` 决策 + `RawColorPipeline` 执行）；
        /// 该次任务**不在引擎能力内**时（JXR/DNG 输出、动画输入、GainMap+最长边几何缩放）
        /// **优雅回退传统管线**并记一条说明 —— 那些格式本就是传统管线的正常归属。
        /// ⚠ 2026-09-17 更正：清单里原先还写着 **AVIF** 与裸 **GainMap**，二者均已接入引擎
        /// （AVIF 见 `ImageEncoderArgs.BuildAvifOptions`；GainMap 见 `RawColorPipeline` 的 GainMap 出口），
        /// 只剩「GainMap + 最长边缩放」这条组合仍被显式拦（底图与增益图必须同几何）。
        /// ⚠ 同日第二次更正：**GIF** 与 **JXL（Ffmpeg 子情形）** 亦已接入（GIF 见
        /// `ImageEncoderArgs.BuildGifOptions`；JXL 见 `BuildJxlOptions`）。
        /// ⚠ 同日第三次更正（cjxl 出口轮）：**JXL 的 Cjxl 后端**也已接入（`ColorTransformPlan.ExternalEncoderExit`
        /// ⇒ `RawColorPipeline` 的 cjxl 执行出口）⇒ 本条清单**不再含任何 JXL 项**。⚠ 出口内 cjxl 缺失等
        /// 失败一律**显式失败**，不回退 ffmpeg 的 libjxl。</item>
        /// ⚠ 同日第四次更正（JXR 出口轮）：**JXR 也已接入**（同一计划位 ⇒ `RawColorPipeline` 的
        /// BMP/TIFF 中转 + `JxrEncApp` 执行出口）⇒ 本条清单只剩 **DNG/动画** 与「GainMap + 最长边缩放」。
        /// ⚠ 本工具链的 ffmpeg **有** `libjxr`（09-26 构建实测，取证 `tests/output/t50/`），但它**无质量
        /// AVOption** 且字节序与 jxrlib 不一致 ⇒ 不作回退项（唯一口径见 `RawColorPipeline` 的 JXR 出口文档）；
        /// JXR 出口内失败**没有可回退的替代编码器**，同样一律显式失败。</item>
        /// <item><c>engine</c>：**显式要求**引擎。不可走时**硬失败并点名原因**（绝不静默回退，可用性诚实）。</item>
        /// <item><c>legacy</c>：**显式**回退传统 ffmpeg 色彩链。仅用于 A/B 对拍与故障排查
        /// （其 4 个策略只有两个布尔近似：无 Reject、无超集归一）。</item>
        /// </list>
        /// <para>
        /// 切默认的依据：A/B 实测 **8-bit 源上两条管线逐字节等价**（png/tiff 逐字节相同、jpg PSNR=inf），
        /// 16-bit 源残余为舍入级（png/tiff 85.8dB）。见 `docs/TESTING.md §6` 第 48/49/50 条。
        /// </para>
        /// </summary>
        public string ColorEngine { get; set; } = "auto";
        /// <summary>BT.709 编码口径：std=ITU-R BT.709-6 定义式（默认，对 bt709 目标禁 zscale）；zimg=对齐历史产物（纯 γ2.4）。</summary>
        public string Color709Curve { get; set; } = "std";
        /// <summary>S1（推荐）携带范围：none | unnameable | all（默认 all，无损优先）。</summary>
        public string ColorCarryScope { get; set; } = "all";
        /// <summary>允许在未标注语义不统一的容器（TIFF 类）产出无标注结果（需显式开启）。</summary>
        public bool ColorAllowUnlabeled { get; set; }
        /// <summary>HDR→SDR 色调映射算子：none（默认，不映射）| reinhard | hable | mobius | bt2446a（ITU-R BT.2446-1 §4 Method A）。
        /// bt2390 已核对现行正文无 EETF 定义→不可选；需与“降 SDR”意图同时成立。</summary>
        public string ColorToneMap { get; set; } = "none";

        /// <summary>
        /// 用户是否**显式**写了 `--color-tone-map`（2026-10-05 新增）。
        /// <para><b>为什么必须与 <see cref="ColorToneMap"/> 的值分开</b>：该属性的默认值就是 `"none"`，
        /// 于是「用户明确要 <b>不映射</b>」与「用户没提这件事」在值上**完全同形**。
        /// 而 `ColorIntentFactory` 有一条**自动兜底**：HDR 源 + SDR 结局 ⇒ 自动采用 Mobius
        /// （`ColorIntentFactory.cs` 的 HDR→SDR 自动分支，动机是"GUI 不暴露曲线，否则 HDR→JPEG 无路可走"）。
        /// 该兜底写在 `else` 分支里 ⇒ **显式 `--color-tone-map none` 会被它静默升级成 Mobius**
        /// —— 用户的明确选择被覆盖，且日志只说"自动采用"。</para>
        /// <para>实测（2026-10-05，当时默认仍为 Hable）：`--color-tone-map none` 与 `--color-tone-map hable`
        /// 的产物**逐字节相同**（两者实际都在跑 Hable）；内核运行时探针亦显示
        /// `mode=Hable` 而传入的是 `none`。2026-11-18 默认已切换为 Mobius，本标志的语义不变。</para>
        /// <para>⇒ 本标志让"显式 none"可被识别，从而**不被自动兜底覆盖**（显式选择优先）。</para>
        /// </summary>
        public bool ColorToneMapExplicit { get; set; } = false;
        /// <summary>
        /// 源色域超出目标时的处理方式：off（**默认**，与历史行为逐字节相同：钳位=硬裁切）| on（GMO 色域压缩）。
        /// <para>
        /// on 时引擎在**目标色域**线性 RGB 上施加 libjxl 的标量色域映射
        /// （<c>ColorKernels.GamutMapScalar</c>）：越界像素向"同亮度灰"混合去饱和，再按最大分量归一，
        /// 而不是把越界分量直接裁到 0/1。只在**源色域超出目标**（<c>GamutOutsideDestination</c>）时生效；
        /// 未越界的像素**逐字节不变**（算子在不越界输入上是严格 no-op）。
        /// </para>
        /// <para>⚠ 只在自研引擎路径（H1 进程内）有意义：传统 ffmpeg/zscale 链只有钳位，没有 GMO 算子。</para>
        /// </summary>
        public string ColorGamutMap { get; set; } = "off";
        /// <summary>
        /// **RAW 输出色域模式**（三档，仅对 RAW 输入生效）。取值见
        /// <see cref="Services.ColorSpaceRegistry.NormalizeRawColorTargetToken"/>。
        /// <para>
        /// <c>rec2020</c>（**默认**，Rec.2020 表达优先）：现状三档 —— 容器能承载 HDR 传递 / TIFF 例外档
        /// ⇒ <c>bt2020</c>，其余（webp/jpg/gif/jxr/ppm…）⇒ <c>bt709</c>。
        /// </para>
        /// <para>
        /// <c>auto</c>：在默认档之上叠加**内容判定** —— 若该图实际用色未超出 bt709 范围，
        /// 就不用 Rec.2020 表达。⚠ **作用域仅限「SDR 传递的 bt2020 档位」**（当前 = TIFF 例外档）：
        /// HDR 传递档（avif/jxl/png-16bit，默认 <c>bt2020 + PQ</c>）**不参与**，因为 bt2020 是
        /// BT.2100/PQ 的组成部分，只降原色会产生 <c>bt709 + PQ</c> 这个合法但**非标准**的组合
        /// （2026-10-04 用户裁定）。命中降级时该档位改为 <c>bt709 + srgb</c>；未命中则保持默认档。
        /// </para>
        /// <para>
        /// <c>rec709</c>：**强制** <c>bt709 + srgb</c>（最大兼容性），覆盖容器能力。
        /// </para>
        /// <para>
        /// ⚠ 本属性是**第三根独立的轴**（"默认档如何取"），**不得**并入
        /// <see cref="HasExplicitColorParams"/> / <see cref="HasExplicitColorTarget"/> ——
        /// 那两者判的是"用户是否显式指定了目标"，混入会让 <c>QueueProcessor</c> 的
        /// <c>rawUserChoseTarget</c> 误判、进而吞掉用户显式指定的目标。
        /// </para>
        /// <para>⚠ 消费点**只有** <c>QueueProcessor</c> 的 RAW 预处理默认块（非 RAW 输入下为空操作）。</para>
        /// </summary>
        private string? _rawColorTarget;
        public string? RawColorTarget
        {
            get => _rawColorTarget;
            set => _rawColorTarget = Services.ColorSpaceRegistry.NormalizeRawColorTargetToken(value);
        }
        /// <summary>Method A 的 SDR 目标峰值 L_SDR（nits；建议书默认 100，与参考白 203 是两个量）。</summary>
        public double ColorSdrPeakNits { get; set; } = 100;
        /// <summary>内容峰值亮度 nits（&gt;0 = 用户指定，优先一切）。0 = auto，优先级：
        /// 容器 HDR 静态元数据（MaxCLL→BS.2086 mastering）→ 整帧实测内容像素峰值（引擎路径）
        /// → 源曲线名义峰值（PQ=10000/HLG=1000，仅兜底）；绝不猜 1000。
        /// 来源会写进日志（<c>[tonemap: … 峰值来源=…]</c> 与 <c>[色彩] 峰值来源=整帧实测…</c>）。</summary>
        public double ColorHdrPeakNits { get; set; }
        /// <summary>SDR 目标白点 nits（默认 203，BT.2100）。</summary>
        public double ColorSdrWhiteNits { get; set; } = 203;
        /// <summary>用户选择的 ICC 文件绝对路径（.icc / .icm）</summary>
        public string? IccFilePath { get; set; }
        /// <summary>输出文件名后追加 .png 后缀（仅 JXL/AVIF 生效，解决某些软件不识别的兼容性问题）</summary>
        public bool AppendPngExtension { get; set; } = false;

        // ── 图片最长边限制 (缩放) ──
        /// <summary>启用最长边限制功能</summary>
        public bool EnableMaxDimension { get; set; } = false;
        /// <summary>最长边像素限制 (默认 1920，1-7680)</summary>
        public int MaxDimension { get; set; } = 1920;

        // ── 动图参数 ──
        /// <summary>帧率 (FPS)，null=不指定</summary>
        public int? AnimationFps { get; set; }
        /// <summary>循环次数: 0=无限, -1=不循环, >0=指定次数</summary>
        public int AnimationLoop { get; set; } = -1;
        /// <summary>GIF 调色板优化</summary>
        public bool GifPaletteOptimize { get; set; } = true;
        /// <summary>GIF 抖动处理</summary>
        public bool GifDither { get; set; } = true;
        /// <summary>动图缩放宽度 (0=保持原始)</summary>
        public int AnimationScaleW { get; set; } = 0;
        /// <summary>视频/动图最大时长（秒），0=不限制。仅对视频输入生效，防止生成超大动图</summary>
        public double AnimationDuration { get; set; } = 0;

        public static int ComputeAutoThreads()
        {
            int total = Environment.ProcessorCount;
            if (total >= 12) return Math.Max(1, total - 4);
            if (total > 4)   return Math.Max(1, total - 2);
            return Math.Max(1, total - 1);
        }

        /// <summary>
        /// 自适应线程分配 (2026-08-15): 多任务并行时每任务应分到的线程数。
        /// 规则: max(1, 总核数 / 并发任务数) — 所有任务合计吃满核数;
        ///       并发数 ≥ 核数时每任务 1 线程 (任务并行本身已占满核)。
        /// 并发=1 → 全部核给单个任务 (多线程)。
        /// </summary>
        public static int ComputeAdaptiveThreads(int concurrency)
        {
            int total = Environment.ProcessorCount;
            int per = concurrency > 0 ? total / concurrency : total;
            return Math.Max(1, per);
        }

        /// <summary>
        /// 各格式视觉无损默认质量值 (0-100)
        /// </summary>
        public static int GetDefaultQuality(string format) => format.ToLower() switch
        {
            "png" => 100,
            "apng" => 100,
            "webp" => 95,
            "avif" => 90,
            "jxl" => 90,
            "tiff" => 0,
            "jpegli" => 92,
            "gif" => 90,
            "webm" => 52, // Telegram 贴纸: 52 ⇒ crf 30 = 官方样例档(2026-11-03)
            _ => 92 // jpg 默认
        };

        /// <summary>butteraugli distance 0-25（扩展范围，同质量下 cjpegli 输出略小于 mjpeg）</summary>
        public static double MapJpegliDistance(int quality) =>
            Math.Round((100 - quality) * 25.0 / 100.0, 1);

        // ── 正反映射：滑块 0-100 ↔ 各格式实际编码参数 ──

        // JPEG q:v 2-31（整数，越小质量越高）
        public static int MapJpegQualityForward(int quality) => (int)Math.Round(2 + (100 - quality) * 29.0 / 100.0);
        public static int MapJpegQualityInverse(double qv) => (int)Math.Round(100 - (Math.Clamp(qv, 2, 31) - 2) * 100.0 / 29.0);

        // JPEGli distance 0-25（1 位小数）
        public static double MapJpegliDistanceForward(int quality) => MapJpegliDistance(quality);
        public static int MapJpegliDistanceInverse(double d) => (int)Math.Round(100 - Math.Clamp(d, 0, 25) * 100.0 / 25.0);

        // PNG compression_level 0-9（整数，越大压缩越狠）
        public static int MapPngLevelForward(int quality) => (int)Math.Round((100 - quality) * 9.0 / 100.0);
        public static int MapPngLevelInverse(double level) => (int)Math.Round(100 - Math.Clamp(level, 0, 9) * 100.0 / 9.0);

        // WebP q:v 0-100（与滑块同尺度）
        public static int MapWebpQualityForward(int quality) => quality;
        public static int MapWebpQualityInverse(double qv) => (int)Math.Clamp(qv, 0, 100);

        // AVIF CRF 0-63（整数，越小质量越高）
        public static int MapAvifCrfForward(int quality) => (int)Math.Round((100 - quality) * 63.0 / 100.0);
        public static int MapAvifCrfInverse(double crf) => (int)Math.Round(100 - Math.Clamp(crf, 0, 63) * 100.0 / 63.0);

        // VP9 CRF 0-63（整数，越小质量越高）。2026-11-03 Telegram 贴纸(webm)与 AVIF 同曲线(libvpx CRF 0-63)。
        // 预设锚点: quality 52 ⇒ crf 30 = Telegram 官方样例档。
        public static int MapVp9CrfForward(int quality) => (int)Math.Round((100 - quality) * 63.0 / 100.0);
        public static int MapVp9CrfInverse(double crf) => (int)Math.Round(100 - Math.Clamp(crf, 0, 63) * 100.0 / 63.0);

        // JXL distance（1 位小数）。2026-10-02：不再自写公式，转调唯一真值
        //   `ImageEncoderArgs.MapJxlDistance`（libjxl 官方曲线），消除"两处各写一遍"的双真值。
        public static double MapJxlDistanceForward(int quality) => Services.ColorMapping.ImageEncoderArgs.MapJxlDistance(quality);
        public static int MapJxlDistanceInverse(double d) => Services.ColorMapping.ImageEncoderArgs.MapJxlDistanceInverse(d);

        /// <summary>滑块值 → 格式实际参数文本（用于输入框显示）</summary>
        public static string FormatQualityForDisplay(string fmt, int quality, Services.EncoderBackend backend = Services.EncoderBackend.Ffmpeg) => fmt.ToLower() switch
        {
            "jpg" or "jpeg" => backend == Services.EncoderBackend.Cjpegli
                ? MapJpegliDistanceForward(quality).ToString("F1")
                : MapJpegQualityForward(quality).ToString(),
            "png" => MapPngLevelForward(quality).ToString(),
            "webp" => MapWebpQualityForward(quality).ToString(),
            "avif" => MapAvifCrfForward(quality).ToString(),
            "webm" => MapVp9CrfForward(quality).ToString(),
            "jxl" => MapJxlDistanceForward(quality).ToString("F1"),
            "tiff" => "N/A",
            _ => quality.ToString(),
        };

        /// <summary>格式实际参数 → 滑块值（用户输入解析用）</summary>
        public static int ParseQualityFromDisplay(string fmt, double value, Services.EncoderBackend backend = Services.EncoderBackend.Ffmpeg) => fmt.ToLower() switch
        {
            "jpg" or "jpeg" => backend == Services.EncoderBackend.Cjpegli
                ? MapJpegliDistanceInverse(value)
                : MapJpegQualityInverse(value),
            "png" => MapPngLevelInverse(value),
            "webp" => MapWebpQualityInverse(value),
            "avif" => MapAvifCrfInverse(value),
            "webm" => MapVp9CrfInverse(value),
            "jxl" => MapJxlDistanceInverse(value),
            _ => (int)Math.Clamp(value, 0, 100),
        };

        /// <summary>质量参数标签名</summary>
        public static string GetQualityLabel(string format, int quality, Services.EncoderBackend backend = Services.EncoderBackend.Ffmpeg) => format.ToLower() switch
        {
            "jpg" or "jpeg" => backend == Services.EncoderBackend.Cjpegli
                ? $"质量: {quality}% → distance {MapJpegliDistanceForward(quality):F1}"
                : $"质量: {quality}% → q:v {MapJpegQualityForward(quality)}",
            "png" => $"压缩: {quality}% → level {MapPngLevelForward(quality)}",
            "webp" => $"质量: {quality}% → q:v {MapWebpQualityForward(quality)}",
            "avif" => $"质量: {quality}% → CRF {MapAvifCrfForward(quality)}",
            // ASCII 文案(英文): _probe-cjk-hardcode-scan 的 CsUi 桶余量 0,新增中文字面量会判红
            "webm" => $"Quality: {quality}% -> CRF {MapVp9CrfForward(quality)}",
            "jxl" => $"质量: {quality}% → distance {MapJxlDistanceForward(quality):F1}",
            "tiff" => "质量: 不适用 (无损格式)",
            _ => $"质量: {quality}%"
        };
    }
}