using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FfmpegGui.Models;
using FfmpegGui.Services;

namespace FfmpegGui
{
    public partial class MainWindow : Window
    {
        private string? _inputPath;
        private string? _outputPath;
        private FormatCapabilities? _currentCapabilities;
        private readonly ObservableCollection<Models.QueueItem> _queueView = new();
        private readonly QueueProcessor _queueProcessor;
        private bool _initialized;
        // 主执行日志：可见的只读多行 TextBox（Ctrl+A/Ctrl+C 可直接全选复制），最多保留 2,000,000 字符；
        // _uiLogLines 保留最近 5,000 行结构化副本，供既有 UI 测例（GroupP 反射读取）使用。
        private const int UiLogTextMaxChars = 2_000_000;
        private const int UiLogMaxLines = 5_000;
        private const int UiLogFlushBatch = 250;
        private readonly ObservableCollection<string> _uiLogLines = new();
        private readonly ConcurrentQueue<string> _uiLogPending = new();
        private int _uiLogFlushQueued;

        private ComboBox? FormatCombo;
        private ComboBox? ConversionModeCombo;
        private ComboBox? DngCompressionCombo;
        private StackPanel? DngJxlQualityPanel;
        private Slider? DngJxlQualitySlider;
        private TextBox? DngJxlQualityBox;
        private StackPanel? DngJxlAdvancedPanel;
        private NumericUpDown? DngJxlEffortBox;
        private NumericUpDown? DngJxlDecodeSpeedBox;
        private ComboBox? DngLinearCombo;
        /// <summary>
        /// ⚠ 2026-09-21：**「线性 DNG」适用条件提示** —— 仅在选中「线性」时显示。
        /// 实测 dngtool 对 Bayer 输入会明确拒绝（`-linear 仅适用于线性/去马赛克输入`），
        /// 而 UI 原先把「线性」与「保留 CFA」并列为可选且**无任何提示** ⇒ 「UI 与真实不符」。
        /// </summary>
        private TextBlock? DngLinearHint;
        private CheckBox? DngLensCheck;
        private ComboBox? DngBitDepthCombo;
        private ComboBox? DngHighlightCombo;
        private TextBlock? RawEngineStatus;
        private StackPanel? RawPanel;
        /// <summary>
        /// ⚠ 2026-09-20：**DNG 输出专属选项面板**（压缩/JXL 质量/布局/位深/高光）。
        /// 可见性 = 「RAW 模式 **且** 输出格式 = dng」—— 原先这些选项直接在 <c>RawPanel</c> 里，
        /// 选「RAW → jpg/avif」时仍显示 ⇒ 「UI 与真实不符」。
        /// </summary>
        private StackPanel? DngOptionsPanel;
        private StackPanel? StillOptionsPanel;
        /// <summary>线程 + 生成指令；熵编码极简面板整体隐藏。</summary>
        private StackPanel? ThreadCommandPanel;
        /// <summary>预设/转换模式/输出格式；熵编码极简面板整体隐藏。</summary>
        private StackPanel? JpegEntropyHiddenPanel;
        private ComboBox? EncoderCombo;
        /// <summary>JPEG 专属编码器下拉（与全局 EncoderCombo 分开；含“仅熵编码优化”）。</summary>
        private StackPanel? JpegEncoderPanel;
        private ComboBox? JpegEncoderCombo;
        private TextBlock? JpegEntropyModeHint;
        private TextBlock? JpegEntropyLevelLabel;
        private ComboBox? JpegEntropyLevelCombo;
        private CheckBox? JpegEntropyIccCheck;
        private CheckBox? JpegEntropyGainMapCheck;
        private TextBlock? JpegEntropyGainMapMetadataLabel;
        private ComboBox? JpegEntropyGainMapMetadataCombo;
        private TextBlock? JpegEntropyGainMapHint;
        private TextBlock? JpegEntropySourceText;
        private CheckBox? JpegEntropyReplaceSourceCheck;
        private TextBlock? JpegEntropyReplaceSourceHint;
        private Button? BrowseOutputDirButton;
        private bool _replaceSourceEnabled;
        private bool _suppressReplaceSourceCheck;
        private bool _replaceSourceDialogOpen;
        private Slider? QualitySlider;
        private TextBox? QualityBox;
        private TextBlock? QualityValue;
        private ComboBox? ChromaCombo;
        private TextBlock? ColorOptionResetHint;
        private bool _chromaResetPending;
        private bool _bitDepthResetPending;
        private bool _colorSpaceResetPending;
        // 能力重建 Items.Clear/回填与“用户手动改选”都会发 SelectionChanged；重建期间不得清掉重置提示。
        private bool _rebuildingChromaBitDepthOptions;
        private ComboBox? OutputMatrixCombo;   // C-GUI@1（2026-11-10）：--color-out-matrix 的 GUI 承接（基本区，不受 useAdv 门控）
        private ComboBox? ColorSpaceCombo;
        private ComboBox? ColorToneMapCombo;   // R3（2026-11-09）：--color-tone-map 的 GUI 承接
        private ComboBox? ColorEngineCombo;    // R3（2026-11-09）：--color-engine 的 GUI 承接
        private ComboBox? ColorPrimariesCombo;
        private ComboBox? ColorTrcCombo;
        private ComboBox? ColorMatrixCombo;
        private ComboBox? ColorRangeCombo;
        private ComboBox? TonemapCurveCombo;
        private TextBlock? ColorRangeLabel;
        private ComboBox? IccVersionCombo;
        private TextBlock? IccVersionLabel;
        private TextBlock? ColorConflictLabel;
        private CheckBox? UseAdvancedColor;
        private StackPanel? AdvancedColorPanel;
        private ComboBox? BitDepthCombo;
        private NumericUpDown? ThreadsBox;
        private ComboBox? MetadataModeCombo;
        private Border? ExifToolPanel;
        private TextBlock? ExifToolHint;
        private CheckBox? StripExifGpsCheck;
        private CheckBox? StripExifTimeCheck;
        private CheckBox? StripExifCameraCheck;
        private CheckBox? StripExifAllCheck;
        private CheckBox? StripXmpCheck;
        private CheckBox? LosslessCheck;
        private CheckBox? AppendPngExtCheck;
        // 图片最长边限制
        private CheckBox? EnableMaxDimensionCheck;
        private StackPanel? MaxDimensionPanel;
        private NumericUpDown? MaxDimensionBox;
        private TextBlock? MaxDimensionHint;
        private ListBox? QueueList;
        private TextBox? ConcurrencyBox;
        private TextBox? CommandText;
        private TextBox? MediaInfoText;
        private TextBox? LogText;
        private TextBox? FfmpegPathBox;
        private TextBox? OutputDirBox;
        private TextBox? JxlLibDirBox;
        private TextBox? ExifToolPathBox;
        private TextBox? ArtifactsDirBox;
        private TextBox? CacheDirBox;
        private Button? CacheToggleBtn;
        private StackPanel? CachePanel;
        private TextBlock? JxlLibStatus;      // (保留兼容，已改用 StackPanel)
        private TextBlock? ArtifactsStatus;    // (保留兼容，已改用 StackPanel)
        // ── 外部工具详细状态面板（3 列水平布局）──
        private StackPanel? JxlToolsStatus;
        private StackPanel? ExifToolToolsStatus;
        private StackPanel? ArtifactsToolsStatus;
        // ── Photoshop ACR 验证 (2026-08-15) ──
        private TextBox? PhotoshopPathBox;
        private StackPanel? PsToolsStatus;
        private CheckBox? PreserveInputStructure;
        private CheckBox? StopAfterCurrentCheck;
        private CheckBox? ShowErrorsOnlyCheck;
        private CheckBox? ShowWarningsOnlyCheck;
        private TextBlock? QueueProgressLabel;
        private TextBlock? QueueEtaLabel;
        private TextBlock? ElapsedLabel;
        private Button? ClearQueueButton;
        private CheckBox? AutoThreadsCheck;
        private bool _isQueueRunning = false;
        private bool _allowFullExit = false;      // 允许完全退出（托盘菜单 Exit 时置 true）
        private bool _updatingQuality = false;  // 防止滑块/数字框双向同步时递归
        private bool _suppressCommandRegen = false; // 批量更新选项时抑制重复 RegenerateCommand 调用
        private CheckBox? SingleThreadCheck;
        private TextBlock? ThreadHintLabel;
        private TextBlock? ConcurrencyLabel;
        private TextBlock? QueueCountLabel;
        private Button? ConcurrencyUpBtn;
        private Button? ConcurrencyDownBtn;
        private Button? ThemeToggleBtn;
        private Button? GpuToggleBtn;
        private Button? SimpleModeEntryBtn;
        // 简洁模式控件
        private CheckBox? SimpleErrorsOnlyCheck;
        private CheckBox? SimpleWarningsOnlyCheck;
        private DockPanel? FullModePanel;
        private Grid? FullMainContent;
        private Grid? SimpleModePanel;
        private ListBox? SimpleQueueList;
        private ListBox? SimpleMediaList;
        private Border? SimpleDropZone;
        private TextBlock? SimpleFileCount;
        private TextBlock? SimpleQueueCount;
        private ToggleSwitch? AutoEncodeToggle;
        private ComboBox? SimplePresetCombo;
        private TextBlock? SimpleStatusLabel;
        private TextBlock? SimpleProgressLabel;
        private TextBlock? SimpleEtaLabel;
        private TextBlock? SimpleElapsedLabel;
        private TextBlock? SimpleCurrentStateLabel;
        // 应用预设那一刻抓的核心轴指纹，用于判断"之后的状态还等不等于那次预设"
        private string _simpleAppliedSig = "";
        private bool _simpleModeActive;
        private bool _simpleDropHandlersAttached; // 防止重复进入简洁模式时拖放 handler 重复注册
        private PresetEntry? _simpleActivePreset;
        private System.Timers.Timer? _autoEncodeTimer;
        // ── GainMap 合成模式（第 4 个模式：整窗替换，队列与主界面共用）──
        private Grid? GainMapModePanel;
        private ComboBox? GainMapFormatCombo;
        private TextBox? GainMapPeakBox;
        private ComboBox? GainMapBaseGamutCombo;
        private CheckBox? GainMapMultiChannelCheck;
        private ComboBox? GainMapEncoderCombo;
        private TextBlock? GainMapEncoderHint;
        private ComboBox? GainMapMetadataCombo;
        private TextBlock? GainMapMetadataHint;
        private Slider? GainMapBaseQualitySlider;
        private TextBox? GainMapBaseQualityBox;
        private TextBlock? GainMapBaseQualityValue;
        private Slider? GainMapGainQualitySlider;
        private TextBox? GainMapGainQualityBox;
        private TextBlock? GainMapGainQualityValue;
        private bool _gmQualitySync;
        /// <summary>可用但**不能按增益图精度交付**的编码器（刷新时算好，提示里点名）。</summary>
        private List<string> _gmExcludedEncoders = new();
        /// <summary>JPEG 下上次选的元数据承载（AVIF 只给 ISO，切回 JPEG 时恢复这一项）。0=iso 1=xmp 2=both</summary>
        private int _gmMetadataJpegIndex;
        private ComboBox? GainMapDownsampleCombo;
        private TextBlock? GainMapQueueEmptyHint;
        private TextBlock? QueueEmptyHint;
        private TextBlock? MediaEmptyHint;
        private Border? GainMapSdrSlot;
        private Border? GainMapHdrSlot;
        private TextBlock? GainMapSdrName;
        private TextBlock? GainMapHdrName;
        private TextBlock? GainMapSdrInfo;
        private TextBlock? GainMapHdrInfo;
        private TextBlock? GainMapValidateText;
        private Button? GainMapAddPairBtn;
        private ListBox? GainMapQueueList;
        private TextBlock? GainMapQueueSummary;
        private ProgressBar? GainMapOverallProgress;
        private TextBox? GainMapLogText;
        private bool _gainMapModeActive;
        private string? _gmSdrPath;
        private string? _gmHdrPath;
        /// <summary>当前这一对是否已通过 <see cref="GainMapComposeService.ProbePairAsync"/>（任一槽变动即失效）。</summary>
        private bool _gmPairValidated;
        // GPU 编码器警告面板
        private Border? GpuEncoderWarning;
        private TextBlock? GpuEncoderWarningText;
        private TextBlock? GpuEncoderWarningHint;
        // 高级编码选项被忽略/降级提示面板（原先只走 Console，GUI 模式下无控制台 ⇒ 不可见）
        private Border? EncoderOptionWarning;
        private TextBlock? EncoderOptionWarningText;
        private CheckBox? UseAdvancedCodec;
        private StackPanel? AdvancedCodecPanel;
        // 动图参数
        private StackPanel? AnimationPanel;
        private TextBox? AnimationFpsBox;
        private TextBox? AnimationLoopBox;
        private TextBox? AnimationScaleWBox;
        private StackPanel? AnimationDurationPanel;
        private TextBox? AnimationDurationBox;
        // 各格式高级面板
        private StackPanel? PngCodecPanel;
        private StackPanel? GifCodecPanel;
        private StackPanel? ApngCodecPanel;
        private CheckBox? GifPaletteCheck;
        private CheckBox? GifDitherCheck;
        private StackPanel? WebpCodecPanel;
        private StackPanel? AvifCodecPanel;
        private StackPanel? JxlCodecPanel;
        private StackPanel? JxlFfmpegPanel;
        private StackPanel? JxlCjxlPanel;
        private StackPanel? JpegCodecPanel;
        private StackPanel? TiffCodecPanel;
        private StackPanel? JxrCodecPanel;
        // 外部工具折叠面板
        private Button? ToggleToolsBtn;
        private StackPanel? ToolsDetailPanel;
        private Border? ToolsCompactPanel;
        private StackPanel? ToolsStatusBar;
        private ComboBox? PngPredCombo;
        private ComboBox? PngOptimizerCombo;
        private StackPanel? PngOptimizerPanel;
        private NumericUpDown? PngDpiBox;
        private ComboBox? WebpPresetCombo;
        private NumericUpDown? WebpCompressionBox;
        private StackPanel? WebpLosslessPanel;
        private NumericUpDown? AvifCpuUsedBox;
        private CheckBox? AvifStillPictureCheck;
        private CheckBox? AvifRowMtCheck;
        private CheckBox? AutoUseSimdCheck;
        private ComboBox? AvifTuneCombo;
        // ── libaom-av1 高级图像控件 ──
        private ComboBox? AvifAqModeCombo;
        private CheckBox? AvifCdefCheck;
        private CheckBox? AvifIntrabcCheck;
        private NumericUpDown? AvifDenoiseBox;
        // ── 各编码器专用面板 ──
        private StackPanel? LibaomAvifPanel;
        private StackPanel? SvtAvifPanel;
        private StackPanel? HwAvifPanel;
        private StackPanel? NvencAvifPanel;
        private StackPanel? QsvAvifPanel;
        private StackPanel? VaapiAvifPanel;
        private StackPanel? AmfAvifPanel;
        private NumericUpDown? SvtPresetBox;
        private ComboBox? SvtTuneCombo;
        // ── NVENC 专用控件 ──
        private ComboBox? NvencPresetCombo;
        private NumericUpDown? AvifNvencAqBox;
        private CheckBox? AvifNvencSpatialAqCheck;
        // ── QSV 专用控件 ──
        private ComboBox? QsvPresetCombo;
        private CheckBox? AvifQsvLowPowerCheck;
        // ── VAAPI 专用控件 ──
        private ComboBox? VaapiPresetCombo;
        private CheckBox? AvifVaapiLowPowerCheck;
        // ── AMF 专用控件 ──
        private ComboBox? AmfPresetCombo;
        // ── 旧硬件面板(保留兼容) ──
        private ComboBox? HwPresetCombo;
        private ComboBox? PriorityCombo;
        private NumericUpDown? JxlEffortBox;
        private NumericUpDown? CjxlEffortBox;
        private CheckBox? JxlModularCheck;
        private CheckBox? CjxlProgressiveCheck;
        private CheckBox? JxlLosslessJpegCheck;
        private StackPanel? JxlLosslessJpegPanel;
        private NumericUpDown? CjxlPhotonNoiseBox;
        private CheckBox? CjxlAutoPhotonNoiseCheck;
        private CheckBox? JxlPreserveUltrahdrCheck;
        private ComboBox? JpegHuffmanCombo;
        private ComboBox? JpegDctCombo;
        private ComboBox? JpegProgressiveCombo;
        // ── Gain Map (Ultra HDR) JPEG 控件 ──
        private Border? JpegGainMapPanel;
        private StackPanel? JpegGainMapOptions;
        private CheckBox? JpegGainMapFollowMainCheck;
        private CheckBox? JpegGainMapCheck;   // GainMap 唯一用户开关
        private CheckBox? ColorGamutMapCheck;       // 色域映射（GMO）开关（高级色彩面板，默认关）
        private ComboBox? RawColorTargetCombo;      // RAW 输出色域模式（rec2020 | auto | rec709）
        private StackPanel? JpegGainMapQualityPanel;
        private TextBox? JpegGainMapQualityBox;
        private Button? GainMapQualityUpBtn;
        private Button? GainMapQualityDownBtn;
        private Slider? JpegGainMapNitsSlider;
        private TextBox? JpegGainMapNitsBox;
        private ComboBox? JpegGainMapHdrCfCombo;
        private ComboBox? JpegGainMapDownsampleCombo;
        private ComboBox? JpegGainMapTypeCombo;
        private ComboBox? JpegGainMapBaseCombo;
        private ComboBox? JpegGainMapMetadataCombo;
        private TextBlock? JpegGainMapMetadataLabel;
        private TextBlock? JpegGainMapMetadataNote;
        private CheckBox? JpegGainMapMultiChannelCheck;  // 兼容旧代码引用
        private ComboBox? TiffCompressionCombo;
        private NumericUpDown? TiffDpiBox;
        // -- thumbnail (EXIF IFD1 embed) advanced codec panel controls --
        private StackPanel? ThumbnailPanel;
        private CheckBox? EnableThumbnailCheck;
        private NumericUpDown? ThumbnailSizeBox;
        private NumericUpDown? ThumbnailQualityBox;
        // ── cjpegli / jpegli 高级面板控件 ──
        private StackPanel? JpegliCodecPanel;
        private ComboBox? JpegliChromaCombo;
        private ComboBox? JpegliProgressiveCombo;
        private TextBlock? JpegliProgConflictHint;
        private CheckBox? JpegliOptimizeCheck;
        private CheckBox? JpegliAdaptiveQuantCheck;
        private ComboBox? JpegliEncoderBackendCombo;
        private Border? JpegliPsnrPanel;
        private NumericUpDown? JpegliPsnrBox;
        // ── ICC 色彩管理控件 ──
        private RadioButton? IccModeNone, IccModeCarry, IccModeBake, IccModeBakeOnly;
        private StackPanel? IccFilePanel, IccBakePanel;
        private TextBox? IccPathBox;
        private TextBlock? IccInfoLabel, IccCompatText, IccPreviewText;
        private ComboBox? IccSourceSpaceCombo;
        private Border? IccCompatPanel, IccPreviewPanel;
        private string? _iccFilePath;
        private int _lastProbedSourceBitDepth; // 上次探测的源位深，供冲突检测使用
        private int _formatRefreshGen;
        private long _encoderRefreshRequest;
        private bool _applyingPresetFormat;
        private bool _refreshingEncoderList;
        // 格式切换事件重入守卫：UpdateOptionAvailability / RefillOutMatrixComboForFormat 内部可能
        // 反向设置 FormatCombo.SelectedIndex（例如恢复可保留的目标项），从而在同一个 UI 批次里
        // 再次触发 SelectionChanged。两层同步重建叠加是“切完一次后界面不刷新/像卡死”的可达形态。
        private bool _formatComboHandlerActive;
        private bool _suppressOptionEvents;
        private int _probeGeneration;
        // UI-06：在途位深探测的取消句柄 —— 代际变化 / 窗口关闭时连带终止 ffprobe，不再只丢结果。
        private System.Threading.CancellationTokenSource? _probeCts;
        private string? _probeCachePath;
        private long _probeCacheLength;
        private DateTime _probeCacheWriteUtc;
        private int _probeCacheBitDepth;
        private readonly ConcurrentQueue<Models.QueueItem> _pendingQueueUiUpdates = new();
        private int _queueUiUpdatePostQueued;
        // ── 拖放区域 ──
        private Border? DropZone;
        private TextBlock? DropHint;
        private Border? MediaDropZone;
        private TextBlock? FileCountLabel;
        private ListBox? MediaFileList;
        private TextBlock? MediaFileCount;
        private Button? FormatFilterBtn;
        private Button? PresetManagerBtn;
        private readonly List<string> _selectedFiles = new();
        // 当批量拖拽多个文件夹时，记录每个已选文件对应的输入根目录，
        // 以便在保留输入目录结构时按各自根目录计算相对路径。
        private readonly Dictionary<string, string> _selectedFileBaseDirs = new();
        private readonly ObservableCollection<string> _mediaFiles = new();
        private readonly List<Models.QueueItem> _queueItems = new();
        private string? _inputBaseDir;

        // ── PNG 预测模式值数组（与 PngPredCombo 的 SelectedIndex 对应）──
        // 索引: 0=none, 1=sub, 2=up, 3=avg, 4=paeth, 5=mixed
        private static readonly string[] _pngPredValues = { "none", "sub", "up", "avg", "paeth", "mixed" };

        // PNG 出口优化器档位值数组（png-optimizer-integration C-GUI@1；与 PngOptimizerCombo 的 SelectedIndex 对应）
        // 索引: 0=off, 1=default, 2=max, 3=zopfli15, 4=zopfli30（默认选中 max = 索引 2，C-DEFOPT@1）
        private static readonly string[] _pngOptimizerValues = { "off", "default", "max", "zopfli15", "zopfli30" };

        public MainWindow()
        {
            InitializeComponent();
            _queueProcessor = new QueueProcessor(OnQueueItemUpdated, OnQueueStopped);
            Opened += (_, _) => InitControls();
        }

        private void InitControls()
        {
            if (_initialized) return;
            _initialized = true;

            // 获取 UI 控件引用
            ConversionModeCombo = this.FindControl<ComboBox>("ConversionModeCombo");
            FormatCombo = this.FindControl<ComboBox>("FormatCombo");
            DngCompressionCombo = this.FindControl<ComboBox>("DngCompressionCombo");
            DngJxlQualityPanel = this.FindControl<StackPanel>("DngJxlQualityPanel");
            DngJxlQualitySlider = this.FindControl<Slider>("DngJxlQualitySlider");
            DngJxlQualityBox = this.FindControl<TextBox>("DngJxlQualityBox");
            DngJxlAdvancedPanel = this.FindControl<StackPanel>("DngJxlAdvancedPanel");
            DngJxlEffortBox = this.FindControl<NumericUpDown>("DngJxlEffortBox");
            DngJxlDecodeSpeedBox = this.FindControl<NumericUpDown>("DngJxlDecodeSpeedBox");
            DngLinearCombo = this.FindControl<ComboBox>("DngLinearCombo");
            DngLinearHint = this.FindControl<TextBlock>("DngLinearHint");
            DngLensCheck = this.FindControl<CheckBox>("DngLensCheck");
            DngBitDepthCombo = this.FindControl<ComboBox>("DngBitDepthCombo");
            DngHighlightCombo = this.FindControl<ComboBox>("DngHighlightCombo");
            RawEngineStatus = this.FindControl<TextBlock>("RawEngineStatus");
            RawPanel = this.FindControl<StackPanel>("RawPanel");
            DngOptionsPanel = this.FindControl<StackPanel>("DngOptionsPanel");
            StillOptionsPanel = this.FindControl<StackPanel>("StillOptionsPanel");
            ThreadCommandPanel = this.FindControl<StackPanel>("ThreadCommandPanel");
            JpegEntropyHiddenPanel = this.FindControl<StackPanel>("JpegEntropyHiddenPanel");
            EncoderCombo = this.FindControl<ComboBox>("EncoderCombo");
            JpegEncoderPanel = this.FindControl<StackPanel>("JpegEncoderPanel");
            JpegEncoderCombo = this.FindControl<ComboBox>("JpegEncoderCombo");
            JpegEntropyModeHint = this.FindControl<TextBlock>("JpegEntropyModeHint");
            JpegEntropyLevelLabel = this.FindControl<TextBlock>("JpegEntropyLevelLabel");
            JpegEntropyLevelCombo = this.FindControl<ComboBox>("JpegEntropyLevelCombo");
            JpegEntropyIccCheck = this.FindControl<CheckBox>("JpegEntropyIccCheck");
            JpegEntropyGainMapCheck = this.FindControl<CheckBox>("JpegEntropyGainMapCheck");
            JpegEntropyGainMapMetadataLabel = this.FindControl<TextBlock>("JpegEntropyGainMapMetadataLabel");
            JpegEntropyGainMapMetadataCombo = this.FindControl<ComboBox>("JpegEntropyGainMapMetadataCombo");
            JpegEntropyGainMapHint = this.FindControl<TextBlock>("JpegEntropyGainMapHint");
            JpegEntropySourceText = this.FindControl<TextBlock>("JpegEntropySourceText");
            JpegEntropyReplaceSourceCheck = this.FindControl<CheckBox>("JpegEntropyReplaceSourceCheck");
            JpegEntropyReplaceSourceHint = this.FindControl<TextBlock>("JpegEntropyReplaceSourceHint");
            BrowseOutputDirButton = this.FindControl<Button>("BrowseOutputDirButton");
            QualitySlider = this.FindControl<Slider>("QualitySlider");
            QualityBox = this.FindControl<TextBox>("QualityBox");
            QualityValue = this.FindControl<TextBlock>("QualityValue");
            ChromaCombo = this.FindControl<ComboBox>("ChromaCombo");
            OutputMatrixCombo = this.FindControl<ComboBox>("OutputMatrixCombo");
            ColorSpaceCombo = this.FindControl<ComboBox>("ColorSpaceCombo");
            ColorToneMapCombo = this.FindControl<ComboBox>("ColorToneMapCombo");
            ColorEngineCombo = this.FindControl<ComboBox>("ColorEngineCombo");
            ColorPrimariesCombo = this.FindControl<ComboBox>("ColorPrimariesCombo");
            ColorTrcCombo = this.FindControl<ComboBox>("ColorTrcCombo");
            ColorMatrixCombo = this.FindControl<ComboBox>("ColorMatrixCombo");
            ColorRangeCombo = this.FindControl<ComboBox>("ColorRangeCombo");
            TonemapCurveCombo = this.FindControl<ComboBox>("TonemapCurveCombo");
            ColorRangeLabel = this.FindControl<TextBlock>("ColorRangeLabel");
            IccVersionCombo = this.FindControl<ComboBox>("IccVersionCombo");
            IccVersionLabel = this.FindControl<TextBlock>("IccVersionLabel");
            ColorConflictLabel = this.FindControl<TextBlock>("ColorConflictLabel");
            UseAdvancedColor = this.FindControl<CheckBox>("UseAdvancedColor");
            AdvancedColorPanel = this.FindControl<StackPanel>("AdvancedColorPanel");
            BitDepthCombo = this.FindControl<ComboBox>("BitDepthCombo");
            ColorOptionResetHint = this.FindControl<TextBlock>("ColorOptionResetHint");
            ThreadsBox = this.FindControl<NumericUpDown>("ThreadsBox");
            MetadataModeCombo = this.FindControl<ComboBox>("MetadataModeCombo");
            ExifToolPanel = this.FindControl<Border>("ExifToolPanel");
            ExifToolHint = this.FindControl<TextBlock>("ExifToolHint");
            StripExifGpsCheck = this.FindControl<CheckBox>("StripExifGpsCheck");
            StripExifTimeCheck = this.FindControl<CheckBox>("StripExifTimeCheck");
            StripExifCameraCheck = this.FindControl<CheckBox>("StripExifCameraCheck");
            StripExifAllCheck = this.FindControl<CheckBox>("StripExifAllCheck");
            StripXmpCheck = this.FindControl<CheckBox>("StripXmpCheck");
            LosslessCheck = this.FindControl<CheckBox>("LosslessCheck");
            AppendPngExtCheck = this.FindControl<CheckBox>("AppendPngExtCheck");
            // 图片最长边限制
            EnableMaxDimensionCheck = this.FindControl<CheckBox>("EnableMaxDimensionCheck");
            MaxDimensionPanel = this.FindControl<StackPanel>("MaxDimensionPanel");
            MaxDimensionBox = this.FindControl<NumericUpDown>("MaxDimensionBox");
            MaxDimensionHint = this.FindControl<TextBlock>("MaxDimensionHint");
            QueueList = this.FindControl<ListBox>("QueueList");
            QueueEmptyHint = this.FindControl<TextBlock>("QueueEmptyHint");
            ConcurrencyBox = this.FindControl<TextBox>("ConcurrencyBox");
            ConcurrencyLabel = this.FindControl<TextBlock>("ConcurrencyLabel");
            CommandText = this.FindControl<TextBox>("CommandText");
            MediaInfoText = this.FindControl<TextBox>("MediaInfoText");
            LogText = this.FindControl<TextBox>("LogText");

            // 唯一的 UI 日志入口：后台/服务层都可以写；真正的 UI 落地由 AppendUiLogLine
            // 合并到后台优先级批次里执行，避免每行同步重排 TextBox / 阻塞 Dispatcher。
            UiLogService.Attach(line => AppendUiLogLine(line));
            try
            {
                var logDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "FFmpegPictureUI", "logs");
                UiLogService.ConfigureFile(Path.Combine(logDir, $"execution-{DateTime.Now:yyyyMMdd}.log"));
            }
            catch { /* 日志落盘失败不影响启动 */ }
            FfmpegPathBox = this.FindControl<TextBox>("FfmpegPathBox");
            OutputDirBox = this.FindControl<TextBox>("OutputDirBox");
            JxlLibDirBox = this.FindControl<TextBox>("JxlLibDirBox");
            ExifToolPathBox = this.FindControl<TextBox>("ExifToolPathBox");
            ArtifactsDirBox = this.FindControl<TextBox>("ArtifactsDirBox");
            CacheDirBox = this.FindControl<TextBox>("CacheDirBox");
            CacheToggleBtn = this.FindControl<Button>("CacheToggleBtn");
            CachePanel = this.FindControl<StackPanel>("CachePanel");
            JxlLibStatus = this.FindControl<TextBlock>("JxlLibStatus");
            ArtifactsStatus = this.FindControl<TextBlock>("ArtifactsStatus");
            // ── 外部工具详细状态面板 ──
            JxlToolsStatus = this.FindControl<StackPanel>("JxlToolsStatus");
            ExifToolToolsStatus = this.FindControl<StackPanel>("ExifToolToolsStatus");
            ArtifactsToolsStatus = this.FindControl<StackPanel>("ArtifactsToolsStatus");
            // ── Photoshop ACR 验证 (2026-08-15) ──
            PhotoshopPathBox = this.FindControl<TextBox>("PhotoshopPathBox");
            PsToolsStatus = this.FindControl<StackPanel>("PsToolsStatus");
            ToggleToolsBtn = this.FindControl<Button>("ToggleToolsBtn");
            ToolsDetailPanel = this.FindControl<StackPanel>("ToolsDetailPanel");
            ToolsCompactPanel = this.FindControl<Border>("ToolsCompactPanel");
            ToolsStatusBar = this.FindControl<StackPanel>("ToolsStatusBar");
            PreserveInputStructure = this.FindControl<CheckBox>("PreserveInputStructure");
            AutoUseSimdCheck = this.FindControl<CheckBox>("AutoUseSimdCheck");
            AutoThreadsCheck = this.FindControl<CheckBox>("AutoThreadsCheck");
            SingleThreadCheck = this.FindControl<CheckBox>("SingleThreadCheck");
            ThreadHintLabel = this.FindControl<TextBlock>("ThreadHintLabel");
            UseAdvancedCodec = this.FindControl<CheckBox>("UseAdvancedCodec");
            AdvancedCodecPanel = this.FindControl<StackPanel>("AdvancedCodecPanel");
            // 动图参数
            AnimationPanel = this.FindControl<StackPanel>("AnimationPanel");
            AnimationFpsBox = this.FindControl<TextBox>("AnimationFpsBox");
            AnimationLoopBox = this.FindControl<TextBox>("AnimationLoopBox");
            AnimationScaleWBox = this.FindControl<TextBox>("AnimationScaleWBox");
            AnimationDurationPanel = this.FindControl<StackPanel>("AnimationDurationPanel");
            AnimationDurationBox = this.FindControl<TextBox>("AnimationDurationBox");
            // 动图参数默认空（auto，编码器自行决定）
            if (AnimationFpsBox != null) AnimationFpsBox.Text = "";
            if (AnimationLoopBox != null) AnimationLoopBox.Text = "";
            if (AnimationScaleWBox != null) AnimationScaleWBox.Text = "";
            if (AnimationDurationBox != null) AnimationDurationBox.Text = "";
            if (AnimationPanel != null) AnimationPanel.IsVisible = false;
            // 各格式高级面板
            PngCodecPanel = this.FindControl<StackPanel>("PngCodecPanel");
            GifCodecPanel = this.FindControl<StackPanel>("GifCodecPanel");
            ApngCodecPanel = this.FindControl<StackPanel>("ApngCodecPanel");
            GifPaletteCheck = this.FindControl<CheckBox>("GifPaletteCheck");
            GifDitherCheck = this.FindControl<CheckBox>("GifDitherCheck");
            WebpCodecPanel = this.FindControl<StackPanel>("WebpCodecPanel");
            AvifCodecPanel = this.FindControl<StackPanel>("AvifCodecPanel");
            JxlCodecPanel = this.FindControl<StackPanel>("JxlCodecPanel");
            JxlFfmpegPanel = this.FindControl<StackPanel>("JxlFfmpegPanel");
            JxlCjxlPanel = this.FindControl<StackPanel>("JxlCjxlPanel");
            JpegCodecPanel = this.FindControl<StackPanel>("JpegCodecPanel");
            TiffCodecPanel = this.FindControl<StackPanel>("TiffCodecPanel");
            JxrCodecPanel = this.FindControl<StackPanel>("JxrCodecPanel");
            PngPredCombo = this.FindControl<ComboBox>("PngPredCombo");
            PngOptimizerCombo = this.FindControl<ComboBox>("PngOptimizerCombo");
            PngOptimizerPanel = this.FindControl<StackPanel>("PngOptimizerPanel");
            PngDpiBox = this.FindControl<NumericUpDown>("PngDpiBox");
            WebpPresetCombo = this.FindControl<ComboBox>("WebpPresetCombo");
            WebpCompressionBox = this.FindControl<NumericUpDown>("WebpCompressionBox");
            WebpLosslessPanel = this.FindControl<StackPanel>("WebpLosslessPanel");
            AvifCpuUsedBox = this.FindControl<NumericUpDown>("AvifCpuUsedBox");
            AvifStillPictureCheck = this.FindControl<CheckBox>("AvifStillPictureCheck");
            AvifRowMtCheck = this.FindControl<CheckBox>("AvifRowMtCheck");
            AvifTuneCombo = this.FindControl<ComboBox>("AvifTuneCombo");
            // libaom-av1 高级图像控件
            AvifAqModeCombo = this.FindControl<ComboBox>("AvifAqModeCombo");
            AvifCdefCheck = this.FindControl<CheckBox>("AvifCdefCheck");
            AvifIntrabcCheck = this.FindControl<CheckBox>("AvifIntrabcCheck");
            AvifDenoiseBox = this.FindControl<NumericUpDown>("AvifDenoiseBox");
            // AVIF 编码器特定面板
            LibaomAvifPanel = this.FindControl<StackPanel>("LibaomAvifPanel");
            SvtAvifPanel = this.FindControl<StackPanel>("SvtAvifPanel");
            HwAvifPanel = this.FindControl<StackPanel>("HwAvifPanel");
            NvencAvifPanel = this.FindControl<StackPanel>("NvencAvifPanel");
            QsvAvifPanel = this.FindControl<StackPanel>("QsvAvifPanel");
            VaapiAvifPanel = this.FindControl<StackPanel>("VaapiAvifPanel");
            AmfAvifPanel = this.FindControl<StackPanel>("AmfAvifPanel");
            SvtPresetBox = this.FindControl<NumericUpDown>("SvtPresetBox");
            SvtTuneCombo = this.FindControl<ComboBox>("SvtTuneCombo");
            // NVENC / QSV / VAAPI / AMF 专用控件
            NvencPresetCombo = this.FindControl<ComboBox>("NvencPresetCombo");
            AvifNvencAqBox = this.FindControl<NumericUpDown>("AvifNvencAqBox");
            AvifNvencSpatialAqCheck = this.FindControl<CheckBox>("AvifNvencSpatialAqCheck");
            QsvPresetCombo = this.FindControl<ComboBox>("QsvPresetCombo");
            AvifQsvLowPowerCheck = this.FindControl<CheckBox>("AvifQsvLowPowerCheck");
            VaapiPresetCombo = this.FindControl<ComboBox>("VaapiPresetCombo");
            AvifVaapiLowPowerCheck = this.FindControl<CheckBox>("AvifVaapiLowPowerCheck");
            AmfPresetCombo = this.FindControl<ComboBox>("AmfPresetCombo");
            // 旧硬件面板(保留兼容)
            HwPresetCombo = this.FindControl<ComboBox>("HwPresetCombo");
            PriorityCombo = this.FindControl<ComboBox>("PriorityCombo");
            JxlEffortBox = this.FindControl<NumericUpDown>("JxlEffortBox");
            JxlModularCheck = this.FindControl<CheckBox>("JxlModularCheck");
            // cjxl 专属控件
            CjxlEffortBox = this.FindControl<NumericUpDown>("CjxlEffortBox");
            CjxlProgressiveCheck = this.FindControl<CheckBox>("CjxlProgressiveCheck");
            JxlLosslessJpegCheck = this.FindControl<CheckBox>("JxlLosslessJpegCheck");
            JxlLosslessJpegPanel = this.FindControl<StackPanel>("JxlLosslessJpegPanel");
            CjxlPhotonNoiseBox = this.FindControl<NumericUpDown>("CjxlPhotonNoiseBox");
            CjxlAutoPhotonNoiseCheck = this.FindControl<CheckBox>("CjxlAutoPhotonNoiseCheck");
            JxlPreserveUltrahdrCheck = this.FindControl<CheckBox>("JxlPreserveUltrahdrCheck");
            JpegHuffmanCombo = this.FindControl<ComboBox>("JpegHuffmanCombo");
            JpegDctCombo = this.FindControl<ComboBox>("JpegDctCombo");
            JpegProgressiveCombo = this.FindControl<ComboBox>("JpegProgressiveCombo");
            // ── Gain Map (Ultra HDR) JPEG 控件 ──
            JpegGainMapPanel = this.FindControl<Border>("JpegGainMapPanel");
            JpegGainMapOptions = this.FindControl<StackPanel>("JpegGainMapOptions");
            JpegGainMapCheck = this.FindControl<CheckBox>("JpegGainMapCheck");
            JpegGainMapFollowMainCheck = this.FindControl<CheckBox>("JpegGainMapFollowMainCheck");
            JpegGainMapQualityPanel = this.FindControl<StackPanel>("JpegGainMapQualityPanel");
            JpegGainMapQualityBox = this.FindControl<TextBox>("JpegGainMapQualityBox");
            GainMapQualityUpBtn = this.FindControl<Button>("GainMapQualityUpBtn");
            GainMapQualityDownBtn = this.FindControl<Button>("GainMapQualityDownBtn");
            JpegGainMapNitsSlider = this.FindControl<Slider>("JpegGainMapNitsSlider");
            JpegGainMapNitsBox = this.FindControl<TextBox>("JpegGainMapNitsBox");
            JpegGainMapHdrCfCombo = this.FindControl<ComboBox>("JpegGainMapHdrCfCombo");
            JpegGainMapDownsampleCombo = this.FindControl<ComboBox>("JpegGainMapDownsampleCombo");
            JpegGainMapTypeCombo = this.FindControl<ComboBox>("JpegGainMapTypeCombo");
            JpegGainMapBaseCombo = this.FindControl<ComboBox>("JpegGainMapBaseCombo");
            JpegGainMapMetadataCombo = this.FindControl<ComboBox>("JpegGainMapMetadataCombo");
            JpegGainMapMetadataLabel = this.FindControl<TextBlock>("JpegGainMapMetadataLabel");
            JpegGainMapMetadataNote = this.FindControl<TextBlock>("JpegGainMapMetadataNote");
            JpegGainMapMultiChannelCheck = this.FindControl<CheckBox>("JpegGainMapMultiChannelCheck");  // XAML 已改 ComboBox，此引用为 null 兼容
            // ── 色域映射（GMO）开关 ──
            ColorGamutMapCheck = this.FindControl<CheckBox>("ColorGamutMapCheck");
            RawColorTargetCombo = this.FindControl<ComboBox>("RawColorTargetCombo");
            TiffCompressionCombo = this.FindControl<ComboBox>("TiffCompressionCombo");
            TiffDpiBox = this.FindControl<NumericUpDown>("TiffDpiBox");
            ThumbnailPanel = this.FindControl<StackPanel>("ThumbnailPanel");
            EnableThumbnailCheck = this.FindControl<CheckBox>("EnableThumbnailCheck");
            ThumbnailSizeBox = this.FindControl<NumericUpDown>("ThumbnailSizeBox");
            ThumbnailQualityBox = this.FindControl<NumericUpDown>("ThumbnailQualityBox");
            // ── cjpegli / jpegli 高级面板控件 ──
            JpegliCodecPanel = this.FindControl<StackPanel>("JpegliCodecPanel");
            JpegliChromaCombo = this.FindControl<ComboBox>("JpegliChromaCombo");
            JpegliProgressiveCombo = this.FindControl<ComboBox>("JpegliProgressiveCombo");
            JpegliProgConflictHint = this.FindControl<TextBlock>("JpegliProgConflictHint");
            JpegliOptimizeCheck = this.FindControl<CheckBox>("JpegliOptimizeCheck");
            JpegliAdaptiveQuantCheck = this.FindControl<CheckBox>("JpegliAdaptiveQuantCheck");
            JpegliEncoderBackendCombo = this.FindControl<ComboBox>("JpegliEncoderBackendCombo");
            JpegliPsnrPanel = this.FindControl<Border>("JpegliPsnrPanel");
            JpegliPsnrBox = this.FindControl<NumericUpDown>("JpegliPsnrBox");
            DropZone = this.FindControl<Border>("DropZone");
            DropHint = this.FindControl<TextBlock>("DropHint");
            MediaDropZone = this.FindControl<Border>("MediaDropZone");
            FileCountLabel = this.FindControl<TextBlock>("FileCountLabel");
            MediaFileList = this.FindControl<ListBox>("MediaFileList");
            MediaEmptyHint = this.FindControl<TextBlock>("MediaEmptyHint");
            MediaFileCount = this.FindControl<TextBlock>("MediaFileCount");
            QueueCountLabel = this.FindControl<TextBlock>("QueueCountLabel");
            FormatFilterBtn = this.FindControl<Button>("FormatFilterBtn");
            PresetManagerBtn = this.FindControl<Button>("PresetManagerBtn");
            // ── ICC 色彩管理控件 ──
            IccModeNone = this.FindControl<RadioButton>("IccModeNone");
            IccModeCarry = this.FindControl<RadioButton>("IccModeCarry");
            IccModeBake = this.FindControl<RadioButton>("IccModeBake");
            IccModeBakeOnly = this.FindControl<RadioButton>("IccModeBakeOnly");
            IccFilePanel = this.FindControl<StackPanel>("IccFilePanel");
            IccBakePanel = this.FindControl<StackPanel>("IccBakePanel");
            IccPathBox = this.FindControl<TextBox>("IccPathBox");
            IccInfoLabel = this.FindControl<TextBlock>("IccInfoLabel");
            IccCompatText = this.FindControl<TextBlock>("IccCompatText");
            IccPreviewText = this.FindControl<TextBlock>("IccPreviewText");
            IccSourceSpaceCombo = this.FindControl<ComboBox>("IccSourceSpaceCombo");

            IccCompatPanel = this.FindControl<Border>("IccCompatPanel");
            IccPreviewPanel = this.FindControl<Border>("IccPreviewPanel");
            // GPU 编码器警告面板
            GpuEncoderWarning = this.FindControl<Border>("GpuEncoderWarning");
            GpuEncoderWarningText = this.FindControl<TextBlock>("GpuEncoderWarningText");
            GpuEncoderWarningHint = this.FindControl<TextBlock>("GpuEncoderWarningHint");
            EncoderOptionWarning = this.FindControl<Border>("EncoderOptionWarning");
            EncoderOptionWarningText = this.FindControl<TextBlock>("EncoderOptionWarningText");

            // 设置绑定和初始值
            if (FormatCombo != null) FormatCombo.SelectedIndex = 0;
            if (ChromaCombo != null) ChromaCombo.SelectedIndex = 0; // auto
            if (BitDepthCombo != null) BitDepthCombo.SelectedIndex = 0; // auto
            if (ColorSpaceCombo != null) ColorSpaceCombo.SelectedIndex = 0; // auto
            if (ColorPrimariesCombo != null) ColorPrimariesCombo.SelectedIndex = 0;
            if (ColorTrcCombo != null) ColorTrcCombo.SelectedIndex = 0;
            if (ColorMatrixCombo != null) ColorMatrixCombo.SelectedIndex = 0;
            if (OutputMatrixCombo != null) OutputMatrixCombo.SelectedIndex = 0; // auto（C-GUI@1 首项默认档；条目随后由 FillComboByLoc 填充）
            if (ColorRangeCombo != null) ColorRangeCombo.SelectedIndex = 0; // auto
            // ⚠⚠ 2026-10-04 修（P0）：`RawColorTargetCombo` 此前**漏了这一个初始化**（其 8 个兄弟下拉都在上面 :536-543）。
            //   不加 ⇒ `SelectedItem == null` ⇒ `RawColorTarget` 恒 null ⇒ GUI 选 `auto`/`rec709` **无效**
            //   （`QueueProcessor.cs:666` 的 `?? "rec2020"` 兜底）。三项顺序见 `MainWindow.xaml`：rec2020 | auto | rec709，
            //   首项 `rec2020` 正是产品默认档（与 CLI 默认一致）⇒ 选中 0 不改变既有行为，只让**控件变得可用**。
            if (RawColorTargetCombo != null) RawColorTargetCombo.SelectedIndex = 0; // rec2020（默认档）
            // R3（2026-11-09）：tone-map / engine 首项 auto = 「不指定」——选中 0 与模型默认
            // （ColorToneMap="none" 且不显式 / ColorEngine="auto"）语义相同，不改变既有行为。
            if (ColorToneMapCombo != null) ColorToneMapCombo.SelectedIndex = 0; // auto
            if (ColorEngineCombo != null) ColorEngineCombo.SelectedIndex = 0;  // auto

            // ── Photoshop 验证设置加载 (2026-08-15) ──
            RefreshPsPanelState();

            if (QueueList != null) QueueList.ItemsSource = _queueView;

            // 注册事件
            if (ColorSpaceCombo != null) ColorSpaceCombo.SelectionChanged += ColorSpaceCombo_SelectionChanged;
            // 其他参数变更时刷新命令预览
            if (ChromaCombo != null) ChromaCombo.SelectionChanged += (_, _) =>
            {
                if (!_suppressOptionEvents && !_rebuildingChromaBitDepthOptions)
                {
                    _chromaResetPending = false;
                    UpdateColorOptionResetHint(null, null, null);
                }
                RegenerateCommand();
            };
            // C-GUI@1：基本区控件，事件形态跟随 ChromaCombo/BitDepthCombo（不带 UpdateAdvancedColorValidation，
            // 不随高级面板锁定联动；ICC 烘焙锁定分支不受影响）。
            if (OutputMatrixCombo != null) OutputMatrixCombo.SelectionChanged += (_, _) =>
            {
                if (!_refillingOutputMatrix)
                {
                    _pendingPresetMatrix = null;
                    if (!_applyingPresetFormat) _pendingEncoderPreset = null;
                }
                ApplyRgbMatrixChromaLock();
                RegenerateCommand();
            };
            if (BitDepthCombo != null) BitDepthCombo.SelectionChanged += (_, _) =>
            {
                if (!_suppressOptionEvents && !_rebuildingChromaBitDepthOptions)
                {
                    _bitDepthResetPending = false;
                    UpdateColorOptionResetHint(null, null, null);
                }
                RegenerateCommand();
            };
            if (EncoderCombo != null) EncoderCombo.SelectionChanged += (_, _) => EncoderSelectionChanged();
            if (JpegEncoderCombo != null) JpegEncoderCombo.SelectionChanged += (_, _) => JpegEncoderSelectionChanged();
            if (JpegEntropyLevelCombo != null) JpegEntropyLevelCombo.SelectionChanged += (_, _) => UpdateJpegEntropyLevelHint();
            if (JpegEntropyIccCheck != null) JpegEntropyIccCheck.IsCheckedChanged += (_, _) => RegenerateCommand();
            if (JpegEntropyGainMapCheck != null)
                JpegEntropyGainMapCheck.IsCheckedChanged += (_, _) =>
                {
                    var on = JpegEntropyGainMapCheck?.IsChecked == true;
                    if (JpegEntropyGainMapMetadataLabel != null)
                        JpegEntropyGainMapMetadataLabel.IsVisible = on;
                    if (JpegEntropyGainMapMetadataCombo != null)
                        JpegEntropyGainMapMetadataCombo.IsVisible = on;
                    UpdateJpegEntropyLevelHint();
                    UpdateJpegEntropySourceText();
                    RegenerateCommand();
                };
            if (JpegEntropyGainMapMetadataCombo != null)
                JpegEntropyGainMapMetadataCombo.SelectionChanged += (_, _) =>
                {
                    UpdateJpegEntropyLevelHint();
                    RegenerateCommand();
                };
            if (JpegEntropyReplaceSourceCheck != null)
                JpegEntropyReplaceSourceCheck.IsCheckedChanged += async (_, _) =>
                    await JpegEntropyReplaceSourceCheckChangedAsync();
            if (ThreadsBox != null) ThreadsBox.ValueChanged += (_, _) => RegenerateCommand();
            // 动图参数
            if (AnimationFpsBox != null) AnimationFpsBox.TextChanged += (_, _) => RegenerateCommand();
            if (AnimationLoopBox != null) AnimationLoopBox.TextChanged += (_, _) => RegenerateCommand();
            if (AnimationScaleWBox != null) AnimationScaleWBox.TextChanged += (_, _) => RegenerateCommand();
            if (AnimationDurationBox != null) AnimationDurationBox.TextChanged += (_, _) => RegenerateCommand();
            if (GifPaletteCheck != null) GifPaletteCheck.IsCheckedChanged += (_, _) => RegenerateCommand();
            if (GifDitherCheck != null) GifDitherCheck.IsCheckedChanged += (_, _) => RegenerateCommand();
            // 高级色彩参数
            // ⚠️ 联动规则: 选择 primaries 时自动补全匹配的 trc/matrix (如 bt2020 → smpte2084 + bt2020nc)
            if (ColorPrimariesCombo != null)
                ColorPrimariesCombo.SelectionChanged += (_, _) =>
                {
                    AutoLinkColorParameters();
                    UpdateAdvancedColorValidation();
                    RegenerateCommand();
                };
            if (ColorTrcCombo != null) ColorTrcCombo.SelectionChanged += (_, _) => { UpdateAdvancedColorValidation(); RegenerateCommand(); };
            if (ColorMatrixCombo != null) ColorMatrixCombo.SelectionChanged += (_, _) => { UpdateAdvancedColorValidation(); RegenerateCommand(); };
            if (ColorRangeCombo != null) ColorRangeCombo.SelectionChanged += (_, _) => RegenerateCommand();
            if (IccVersionCombo != null) IccVersionCombo.SelectionChanged += (_, _) => RegenerateCommand();
            // ⚠⚠ 2026-10-04 修（P0：**控件是死的** —— 宣称≠交付）：
            //   本控件此前**既没有初始选中、也没有 SelectionChanged 处理器**（其 8 个兄弟下拉都有，见上面 :536-543）。
            //   后果：Avalonia 的 ComboBox 在无选中时 `SelectedItem == null` ⇒
            //   `RawColorTarget = RawColorTargetCombo?.SelectedItem as string`（:2879 / :5864）恒为 **null**
            //   ⇒ `QueueProcessor.cs:666` 的 `?? "rec2020"` **永远生效** ⇒ 用户在 GUI 里选
            //   `auto` / `rec709` **完全不起作用**，且命令预览不刷新。
            //   实测（审查 2026-10-04）：CLI `--raw-color-target rec709` 正常（产物 BT.709 ICC），
            //   缺陷**仅在 GUI** ⇒ 属"交付了却不能用的控件"。
            if (RawColorTargetCombo != null) RawColorTargetCombo.SelectionChanged += (_, _) => RegenerateCommand();
            // R3（2026-11-09）：tone-map / engine 变更 ⇒ 刷新采集与命令预览（与 RawColorTargetCombo 同款最小接线；
            // 预览串本身不含这两个 token —— 它们由引擎路径/裁决链消费，见 CollectOptionsFromUiAsync 的采集注释）。
            if (ColorToneMapCombo != null) ColorToneMapCombo.SelectionChanged += (_, _) => RegenerateCommand();
            if (ColorEngineCombo != null) ColorEngineCombo.SelectionChanged += (_, _) => RegenerateCommand();
            // 高级编码器选项
            if (PngPredCombo != null) PngPredCombo.SelectionChanged += (_, _) => RegenerateCommand();
            if (PngOptimizerCombo != null) PngOptimizerCombo.SelectionChanged += (_, _) => RegenerateCommand();
            if (PngDpiBox != null) PngDpiBox.ValueChanged += (_, _) => RegenerateCommand();
            if (WebpPresetCombo != null) WebpPresetCombo.SelectionChanged += (_, _) => RegenerateCommand();
            if (WebpCompressionBox != null) WebpCompressionBox.ValueChanged += (_, _) => RegenerateCommand();
            if (AvifCpuUsedBox != null) AvifCpuUsedBox.ValueChanged += (_, _) => RegenerateCommand();
            if (AvifStillPictureCheck != null) AvifStillPictureCheck.IsCheckedChanged += (_, _) => RegenerateCommand();
            if (AvifRowMtCheck != null) AvifRowMtCheck.IsCheckedChanged += (_, _) => RegenerateCommand();
            if (AvifTuneCombo != null) AvifTuneCombo.SelectionChanged += (_, _) => RegenerateCommand();
            if (SvtPresetBox != null) SvtPresetBox.ValueChanged += (_, _) => RegenerateCommand();
            if (SvtTuneCombo != null) SvtTuneCombo.SelectionChanged += (_, _) => RegenerateCommand();
            if (HwPresetCombo != null) HwPresetCombo.SelectionChanged += (_, _) => RegenerateCommand();
            // ── libaom-av1 高级图像控件 ──
            if (AvifAqModeCombo != null) AvifAqModeCombo.SelectionChanged += (_, _) => RegenerateCommand();
            if (AvifCdefCheck != null) AvifCdefCheck.IsCheckedChanged += (_, _) => RegenerateCommand();
            if (AvifIntrabcCheck != null) AvifIntrabcCheck.IsCheckedChanged += (_, _) => RegenerateCommand();
            if (AvifDenoiseBox != null) AvifDenoiseBox.ValueChanged += (_, _) => RegenerateCommand();
            // ── NVENC 控件 ──
            if (NvencPresetCombo != null) NvencPresetCombo.SelectionChanged += (_, _) => RegenerateCommand();
            if (AvifNvencAqBox != null) AvifNvencAqBox.ValueChanged += (_, _) => RegenerateCommand();
            if (AvifNvencSpatialAqCheck != null) AvifNvencSpatialAqCheck.IsCheckedChanged += (_, _) => RegenerateCommand();
            // ── QSV 控件 ──
            if (QsvPresetCombo != null) QsvPresetCombo.SelectionChanged += (_, _) => RegenerateCommand();
            if (AvifQsvLowPowerCheck != null) AvifQsvLowPowerCheck.IsCheckedChanged += (_, _) => RegenerateCommand();
            // ── VAAPI 控件 ──
            if (VaapiPresetCombo != null) VaapiPresetCombo.SelectionChanged += (_, _) => RegenerateCommand();
            if (AvifVaapiLowPowerCheck != null) AvifVaapiLowPowerCheck.IsCheckedChanged += (_, _) => RegenerateCommand();
            // ── AMF 控件 ──
            if (AmfPresetCombo != null) AmfPresetCombo.SelectionChanged += (_, _) => RegenerateCommand();
            // 进程优先级变更时持久化
            if (PriorityCombo != null)
            {
                var savedPriority = AppSettingsService.Current.FfmpegPriority;
                PriorityCombo.SelectedIndex = Math.Clamp(savedPriority, 0, 5);
                PriorityCombo.SelectionChanged += async (_, _) =>
                {
                    // RealTime 优先级风险确认
                    if (PriorityCombo.SelectedIndex == 0)
                    {
                        var confirmed = await ShowConfirmDialogAsync("⚠️ 实时优先级警告",
                            "「实时」优先级高于系统键盘/鼠标输入线程。\n" +
                            "如果 ffmpeg 进入 CPU 密集编码（如 AV1），系统将完全无响应，只能硬重启。\n\n" +
                            "确定要使用实时优先级吗？");
                        if (!confirmed)
                        {
                            // 恢复到之前的选择
                            PriorityCombo.SelectedIndex = Math.Clamp(
                                AppSettingsService.Current.FfmpegPriority, 0, 5);
                            return;
                        }
                    }
                    AppSettingsService.Current.FfmpegPriority = PriorityCombo.SelectedIndex;
                    AppSettingsService.Save();
                };
            }
            if (JxlEffortBox != null) JxlEffortBox.ValueChanged += (_, _) => RegenerateCommand();
            if (JxlModularCheck != null) JxlModularCheck.IsCheckedChanged += (_, _) => RegenerateCommand();
            // cjxl 控件事件
            if (CjxlEffortBox != null) CjxlEffortBox.ValueChanged += (_, _) => RegenerateCommand();
            if (CjxlProgressiveCheck != null) CjxlProgressiveCheck.IsCheckedChanged += (_, _) => RegenerateCommand();
            if (JxlLosslessJpegCheck != null) JxlLosslessJpegCheck.IsCheckedChanged += (_, _) => RegenerateCommand();
            if (CjxlPhotonNoiseBox != null) CjxlPhotonNoiseBox.ValueChanged += (_, _) => RegenerateCommand();
            if (CjxlAutoPhotonNoiseCheck != null)
            {
                CjxlAutoPhotonNoiseCheck.IsCheckedChanged += (_, _) =>
                {
                    // 自动模式禁用手动 ISO 输入框；无损时两只一起禁用（判据在
                    // UpdateCjxlPhotonNoiseAvailability，与 LosslessCheck 共用同一处）
                    UpdateCjxlPhotonNoiseAvailability();
                    RegenerateCommand();
                };
            }
            if (JxlPreserveUltrahdrCheck != null) JxlPreserveUltrahdrCheck.IsCheckedChanged += (_, _) => RegenerateCommand();
            if (JpegHuffmanCombo != null) JpegHuffmanCombo.SelectionChanged += (_, _) => RegenerateCommand();
            if (JpegDctCombo != null) JpegDctCombo.SelectionChanged += (_, _) => RegenerateCommand();
            if (JpegProgressiveCombo != null) JpegProgressiveCombo.SelectionChanged += (_, _) => RegenerateCommand();
            // Gain Map 控件事件
            if (JpegGainMapFollowMainCheck != null)
            {
                JpegGainMapFollowMainCheck.IsCheckedChanged += (_, _) =>
                {
                    if (JpegGainMapQualityPanel != null)
                        JpegGainMapQualityPanel.IsVisible = JpegGainMapFollowMainCheck.IsChecked != true;
                    RegenerateCommand();
                };
            }
            if (JpegGainMapQualityBox != null)
            {
                JpegGainMapQualityBox.TextChanged += (_, _) => RegenerateCommand();
                // 失焦时格式化：限制 1-100 范围
                JpegGainMapQualityBox.LostFocus += (_, _) =>
                {
                    if (int.TryParse(JpegGainMapQualityBox.Text, out var q))
                        JpegGainMapQualityBox.Text = Math.Clamp(q, 1, 100).ToString();
                    else
                        JpegGainMapQualityBox.Text = "75";
                };
            }
            if (GainMapQualityUpBtn != null)
                GainMapQualityUpBtn.Click += (_, _) => AdjustGainMapQuality(1);
            if (GainMapQualityDownBtn != null)
                GainMapQualityDownBtn.Click += (_, _) => AdjustGainMapQuality(-1);
            if (JpegGainMapNitsBox != null)
                JpegGainMapNitsBox.TextChanged += (_, _) =>
                {
                    SyncNitsToSlider();
                    RegenerateCommand();
                };
            if (JpegGainMapNitsSlider != null)
            {
                JpegGainMapNitsSlider.PropertyChanged += (_, e) =>
                {
                    if (e.Property.Name == nameof(Slider.Value))
                    {
                        JpegGainMapNitsBox!.Text = ((int)JpegGainMapNitsSlider.Value).ToString();
                        RegenerateCommand();
                    }
                };
            }
            if (JpegGainMapHdrCfCombo != null)
                JpegGainMapHdrCfCombo.SelectionChanged += (_, _) => RegenerateCommand();
            if (JpegGainMapDownsampleCombo != null)
                JpegGainMapDownsampleCombo.SelectionChanged += (_, _) => RegenerateCommand();
            if (JpegGainMapTypeCombo != null)
                JpegGainMapTypeCombo.SelectionChanged += (_, _) => RegenerateCommand();
            if (JpegGainMapBaseCombo != null)
                JpegGainMapBaseCombo.SelectionChanged += (_, _) => RegenerateCommand();
            // 元数据方式不改变通道数能力：Ultra HDR 的 hdrgm 用单值表示「适用于全部通道」，三通道参数本实现恒相同
            if (JpegGainMapMetadataCombo != null)
                JpegGainMapMetadataCombo.SelectionChanged += (_, _) => RegenerateCommand();
            if (JpegGainMapMultiChannelCheck != null)  // XAML 已改 ComboBox，此引用为 null 兼容
                JpegGainMapMultiChannelCheck.IsCheckedChanged += (_, _) => RegenerateCommand();
            if (TiffCompressionCombo != null) TiffCompressionCombo.SelectionChanged += (_, _) => RegenerateCommand();
            if (TiffDpiBox != null) TiffDpiBox.ValueChanged += (_, _) => RegenerateCommand();
            if (TiffDpiBox != null) TiffDpiBox.ValueChanged += (_, _) => RegenerateCommand();
            if (EnableThumbnailCheck != null) EnableThumbnailCheck.IsCheckedChanged += (_, _) => RegenerateCommand();
            if (ThumbnailSizeBox != null) ThumbnailSizeBox.ValueChanged += (_, _) => RegenerateCommand();
            if (ThumbnailQualityBox != null) ThumbnailQualityBox.ValueChanged += (_, _) => RegenerateCommand();
            // cjpegli / jpegli 高级选项事件
            if (JpegliChromaCombo != null) JpegliChromaCombo.SelectionChanged += (_, _) => RegenerateCommand();
            if (JpegliProgressiveCombo != null) JpegliProgressiveCombo.SelectionChanged += (_, _) => RegenerateCommand();
            if (JpegliOptimizeCheck != null) JpegliOptimizeCheck.IsCheckedChanged += (_, _) => RegenerateCommand();
            if (JpegliAdaptiveQuantCheck != null) JpegliAdaptiveQuantCheck.IsCheckedChanged += (_, _) => RegenerateCommand();
            if (JpegliEncoderBackendCombo != null) { JpegliEncoderBackendCombo.SelectionChanged += (_, _) => { UpdateJpegliPsnrVisibility(); RegenerateCommand(); }; }
            if (JpegliPsnrBox != null) JpegliPsnrBox.ValueChanged += (_, _) => RegenerateCommand();
            // ── ICC 色彩管理事件 ──
            if (IccModeNone != null) IccModeNone.IsCheckedChanged += (_, _) => { UpdateIccPanelVisibility(); RegenerateCommand(); };
            if (IccModeCarry != null) IccModeCarry.IsCheckedChanged += (_, _) => { UpdateIccPanelVisibility(); RegenerateCommand(); };
            if (IccModeBake != null) IccModeBake.IsCheckedChanged += (_, _) => { UpdateIccPanelVisibility(); RegenerateCommand(); };
            if (IccModeBakeOnly != null) IccModeBakeOnly.IsCheckedChanged += (_, _) => { UpdateIccPanelVisibility(); RegenerateCommand(); };
            if (IccSourceSpaceCombo != null) IccSourceSpaceCombo.SelectionChanged += (_, _) => { UpdateIccPreview(); RegenerateCommand(); };

            // 初始化 ICC 面板状态
            UpdateIccPanelVisibility();
            
            // 线程复选框互斥逻辑
            if (AutoThreadsCheck != null)
            {
                AutoThreadsCheck.IsChecked = true;
                AutoThreadsCheck.IsCheckedChanged += (_, _) => UpdateThreadControls();
            }
            if (SingleThreadCheck != null)
            {
                SingleThreadCheck.IsCheckedChanged += (_, _) => UpdateThreadControls();
            }
            UpdateThreadControls();

            if (PreserveInputStructure != null)
            {
                // 初始化值（LoadSettings 也会设置一次，冗余安全）
                PreserveInputStructure.IsChecked = AppSettingsService.Current.PreserveInputFolderStructure;
                PreserveInputStructure.IsCheckedChanged += (_, _) =>
                {
                    AppSettingsService.Current.PreserveInputFolderStructure = PreserveInputStructure.IsChecked ?? false;
                    AppSettingsService.Save();
                };
                if (AutoUseSimdCheck != null)
                {
                    AutoUseSimdCheck.IsChecked = AppSettingsService.Current.AutoUseSimdBinaries;
                    AutoUseSimdCheck.IsCheckedChanged += (_, _) =>
                    {
                        AppSettingsService.Current.AutoUseSimdBinaries = AutoUseSimdCheck.IsChecked ?? false;
                        AppSettingsService.Save();
                    };
                }
            }

            // 图片最长边限制：从配置加载并持久化
            if (EnableMaxDimensionCheck != null)
            {
                EnableMaxDimensionCheck.IsChecked = AppSettingsService.Current.EnableMaxDimension;
                EnableMaxDimensionCheck.IsCheckedChanged += (_, _) =>
                {
                    AppSettingsService.Current.EnableMaxDimension = EnableMaxDimensionCheck.IsChecked ?? false;
                    AppSettingsService.Save();
                };
                if (MaxDimensionBox != null)
                {
                    MaxDimensionBox.Value = (decimal)Math.Clamp(AppSettingsService.Current.MaxLength, 1, 7680);
                    MaxDimensionBox.ValueChanged += (_, _) =>
                    {
                        if (MaxDimensionBox.Value.HasValue)
                        {
                            AppSettingsService.Current.MaxLength = (int)Math.Clamp(MaxDimensionBox.Value.Value, 1, 7680);
                            AppSettingsService.Save();
                        }
                    };
                }
            }

            // 无损编码 / JXL 强制元数据 → 每次变化刷新命令与选项
            if (LosslessCheck != null)
                LosslessCheck.IsCheckedChanged += (_, _) =>
                {
                    RegenerateCommand();
                    // 无损开关影响 WebP 无损压缩级别面板可见性
                    UpdateCodecPanelVisibility(NormalizeFormat(FormatCombo?.SelectedItem as string));
                    // 无损与 cjxl 光子噪声互斥（distance=0 加噪声会静默破坏逐比特无损）
                    UpdateCjxlPhotonNoiseAvailability();
                };
            
            // 图片最长边限制：复选框变更时刷新命令预览，并切换 MaxDimensionPanel 可见性
            if (EnableMaxDimensionCheck != null)
            {
                EnableMaxDimensionCheck.IsCheckedChanged += (_, _) =>
                {
                    RegenerateCommand();
                    if (MaxDimensionPanel != null)
                        MaxDimensionPanel.IsVisible = EnableMaxDimensionCheck.IsChecked == true;
                };
                // 初始化面板可见性
                if (MaxDimensionPanel != null)
                    MaxDimensionPanel.IsVisible = EnableMaxDimensionCheck.IsChecked == true;
            }
            
            if (MetadataModeCombo != null)
                MetadataModeCombo.SelectionChanged += (_, _) => { UpdateExifToolPanelState(); RegenerateCommand(); };
            // ExifTool 复选框变更时刷新命令预览
            if (StripExifGpsCheck != null)
                StripExifGpsCheck.IsCheckedChanged += (_, _) => RegenerateCommand();
            if (StripExifTimeCheck != null)
                StripExifTimeCheck.IsCheckedChanged += (_, _) => RegenerateCommand();
            if (StripExifCameraCheck != null)
                StripExifCameraCheck.IsCheckedChanged += (_, _) => RegenerateCommand();
            if (StripExifAllCheck != null)
                StripExifAllCheck.IsCheckedChanged += (_, _) => RegenerateCommand();
            if (StripXmpCheck != null)
                StripXmpCheck.IsCheckedChanged += (_, _) => RegenerateCommand();
            if (UseAdvancedColor != null)
                UseAdvancedColor.IsCheckedChanged += (_, _) => RegenerateCommand();
            if (UseAdvancedCodec != null)
                UseAdvancedCodec.IsCheckedChanged += (_, _) => RegenerateCommand();

            // 清空队列按钮引用与初始可用性
            ClearQueueButton = this.FindControl<Button>("ClearQueueButton");
            if (ClearQueueButton != null)
                ClearQueueButton.IsEnabled = !_isQueueRunning;

            // 停止设置复选框（放在队列按钮旁）
            StopAfterCurrentCheck = this.FindControl<CheckBox>("StopAfterCurrentCheck");
            ShowErrorsOnlyCheck = this.FindControl<CheckBox>("ShowErrorsOnlyCheck");
            ShowWarningsOnlyCheck = this.FindControl<CheckBox>("ShowWarningsOnlyCheck");
            QueueProgressLabel = this.FindControl<TextBlock>("QueueProgressLabel");
            QueueEtaLabel = this.FindControl<TextBlock>("QueueEtaLabel");
            ElapsedLabel = this.FindControl<TextBlock>("ElapsedLabel");
            if (StopAfterCurrentCheck != null)
            {
                StopAfterCurrentCheck.IsCheckedChanged += (_, _) => 
                {
                    // 仅在队列正在运行时立即生效；否则在 Start 时会检查此复选框
                    if (StopAfterCurrentCheck.IsChecked == true)
                    {
                        if (_isQueueRunning)
                        {
                            UiLogService.Info("已设置：完成当前队列后停止\n");
                        }
                    }
                    else
                    {
                        if (_isQueueRunning)
                        {
                            UiLogService.Info("已取消：完成当前队列后停止\n");
                        }
                    }
                };
            }

            // 队列计数 + 并发数标签更新
            _queueView.CollectionChanged += (_, _) => UpdateQueueCountLabel();
            ConcurrencyUpBtn = this.FindControl<Button>("ConcurrencyUpBtn");
            ConcurrencyDownBtn = this.FindControl<Button>("ConcurrencyDownBtn");
            if (ConcurrencyBox != null)
            {
                // 仅允许输入数字
                ConcurrencyBox.AddHandler(TextBox.TextInputEvent, (_, e) =>
                {
                    if (e.Text != null && !e.Text.All(char.IsDigit))
                        e.Handled = true; // 阻止非数字字符输入
                }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
                // 失去焦点时校验范围
                ConcurrencyBox.LostFocus += (_, _) => ValidateAndApplyConcurrency();
                // 从配置加载已保存的队列上限值
                ConcurrencyBox.Text = Math.Clamp(AppSettingsService.Current.MaxQueueSize, 1, 128).ToString();
                UpdateConcurrencyLabel();
            }

            // 队列项双击 → 打开详情窗口
            if (QueueList != null)
                QueueList.DoubleTapped += QueueList_DoubleTapped;

            // 主题切换按钮
            ThemeToggleBtn = this.FindControl<Button>("ThemeToggleBtn");
            if (ThemeToggleBtn != null)
            {
                var isDark = AppSettingsService.Current.ThemeMode != 1; // 默认深色
                App.SetTheme(isDark);
                ThemeToggleBtn.Content = isDark ? "☀" : "🌙";
            }

            // GPU 硬件加速开关按钮
            GpuToggleBtn = this.FindControl<Button>("GpuToggleBtn");
            if (GpuToggleBtn != null)
            {
                var gpuOn = App.IsGpuEnabled;
                GpuToggleBtn.Content = gpuOn ? "GPU" : "CPU";
                ToolTip.SetTip(GpuToggleBtn, gpuOn
                    ? "GPU 加速已启用（ANGLE/D3D11）— 点击切换为 CPU 软件渲染（需重启）"
                    : "GPU 加速已禁用 — 点击切换为 GPU 硬件加速（需重启）");
            }

            // ⚙ 设置菜单：初始化勾选态（渲染后端 / 主题 / 语言 / 缓存目录）
            SyncSettingsMenuChecks();

            // ── ComboBox 选项本地化（见 FillComboByLoc 的说明）──
            // ⚠ key 顺序必须与原 XAML 里 <sys:String> 的顺序**逐字一致**：后端是按
            //   SelectedIndex 取值的，顺序错位会导致「界面选 A、实际跑 B」且不报错。
            // 参数：ComboBox、默认选中索引（须与原 XAML 的 SelectedIndex 一致）、选项 key（顺序同原 XAML）
            FillComboByLoc(this.FindControl<ComboBox>("DngCompressionCombo"), 1,
                "dng.comp.lossless.jpeg", "dng.comp.jxl");
            FillComboByLoc(this.FindControl<ComboBox>("DngLinearCombo"), 0,
                "dng.layout.cfa", "dng.layout.linear");
            FillComboByLoc(this.FindControl<ComboBox>("DngBitDepthCombo"), 1,
                "dng.bitdepth.8", "dng.bitdepth.16");
            FillComboByLoc(this.FindControl<ComboBox>("DngHighlightCombo"), 1,
                "dng.hl.clip", "dng.hl.recover", "dng.hl.blend");
            FillComboByLoc(this.FindControl<ComboBox>("ColorRangeCombo"), 0,
                "color.range.auto", "color.range.tv", "color.range.pc");
            // C-GUI@1：输出矩阵模式（11 档；顺序 = C-TOKEN@1 表序，auto 首项 = 默认档，不可乱序——
            // 本地化条目按 SelectedIndex 取值，乱序会静默改变语义）。
            FillComboByLoc(this.FindControl<ComboBox>("OutputMatrixCombo"), 0,
                "outmatrix.auto", "outmatrix.rgb", "outmatrix.bt709", "outmatrix.bt601",
                "outmatrix.bt470bg", "outmatrix.smpte170m", "outmatrix.smpte240m", "outmatrix.fcc",
                "outmatrix.bt2020nc", "outmatrix.ycgco", "outmatrix.xyb");
            // B1（CMX-2）：初始填充（全量 11 档）后立即按初始格式过滤。必须在本 FillComboByLoc
            // **之后**调——在其前调用会被这里的全量填充覆盖（初始化早段 :606 那次事件触发的
            // Refill 也是同样的中间态，最终以本调用收口）。见 RefillOutMatrixComboForFormat。
            RefillOutMatrixComboForFormat();
            FillComboByLoc(this.FindControl<ComboBox>("PngPredCombo"), 4,
                "png.pred.none", "png.pred.sub", "png.pred.up",
                "png.pred.avg", "png.pred.paeth", "png.pred.mixed");
            // C-GUI@1：PNG 优化器五档（顺序 = _pngOptimizerValues 逐位对应，不可乱序）；
            // 默认选中 max = 索引 2（png-default-oxipng C-DEFOPT@1：oxipng 升默认编码器）。
            FillComboByLoc(this.FindControl<ComboBox>("PngOptimizerCombo"), 2,
                "png.optimizer.off", "png.optimizer.default", "png.optimizer.max", "png.optimizer.zopfli15", "png.optimizer.zopfli30");
            FillComboByLoc(this.FindControl<ComboBox>("AvifTuneCombo"), 4,
                "avif.tune.default", "avif.tune.psnr", "avif.tune.ssim",
                "avif.tune.vmaf", "avif.tune.iq");
            FillComboByLoc(this.FindControl<ComboBox>("AvifAqModeCombo"), 0,
                "avif.aq.default", "avif.aq.variance", "avif.aq.complexity");
            FillComboByLoc(this.FindControl<ComboBox>("SvtTuneCombo"), 1,
                "svt.tune.default", "svt.tune.vmaf", "svt.tune.psnr", "svt.tune.ssim");
            FillComboByLoc(this.FindControl<ComboBox>("NvencPresetCombo"), 3,
                "nvenc.p1", "nvenc.p2", "nvenc.p3", "nvenc.p4", "nvenc.p5", "nvenc.p6", "nvenc.p7");
            FillComboByLoc(this.FindControl<ComboBox>("QsvPresetCombo"), 3,
                "qsv.veryfast", "qsv.faster", "qsv.fast", "qsv.medium",
                "qsv.slow", "qsv.slower", "qsv.veryslow");
            FillComboByLoc(this.FindControl<ComboBox>("VaapiPresetCombo"), 3,
                "vaapi.1", "vaapi.2", "vaapi.3", "vaapi.4", "vaapi.5", "vaapi.6", "vaapi.7");
            FillComboByLoc(this.FindControl<ComboBox>("AmfPresetCombo"), 1,
                "amf.speed", "amf.balanced", "amf.quality");
            FillComboByLoc(this.FindControl<ComboBox>("JpegGainMapTypeCombo"), 0,
                "gainmap.type.gray", "gainmap.type.rgb");
            FillComboByLoc(this.FindControl<ComboBox>("JpegGainMapBaseCombo"), 0,
                "gainmap.base.srgb", "gainmap.base.rec2020");
            FillComboByLoc(this.FindControl<ComboBox>("JpegGainMapMetadataCombo"), 0,
                "gainmap.metadata.iso", "gainmap.metadata.xmp", "gainmap.metadata.both");
            // HDR 实现不再是二选一：JPEG 只有 GainMap 开关；原生 HDR 由目标色彩空间决定。
            FillComboByLoc(this.FindControl<ComboBox>("JpegGainMapDownsampleCombo"), 1,
                "gainmap.ds.full", "gainmap.ds.half", "gainmap.ds.quarter",
                "gainmap.ds.eighth", "gainmap.ds.sixteenth");
            FillComboByLoc(this.FindControl<ComboBox>("MetadataModeCombo"), 0,
                "meta.keep.all", "meta.strip.all");
            FillComboByLoc(this.FindControl<ComboBox>("PriorityCombo"), 3,
                "priority.realtime", "priority.high", "priority.above.normal",
                "priority.normal", "priority.below.normal", "priority.low");
            FillComboByLoc(this.FindControl<ComboBox>("JpegProgressiveCombo"), 1,
                "jpeg.progressive.auto", "jpeg.progressive.baseline", "jpeg.progressive.prog");
            FillComboByLoc(this.FindControl<ComboBox>("JpegliProgressiveCombo"), 2,
                "jpeg.progressive.auto", "jpeg.progressive.baseline", "jpeg.progressive.prog");
            FillComboByLoc(this.FindControl<ComboBox>("JpegliEncoderBackendCombo"), 0,
                "jpegli.backend.libjpeg", "jpegli.backend.sjpeg");

            // ── 简洁模式控件 ──
            SimpleModeEntryBtn = this.FindControl<Button>("SimpleModeEntryBtn");
            SimpleErrorsOnlyCheck = this.FindControl<CheckBox>("SimpleErrorsOnlyCheck");
            SimpleWarningsOnlyCheck = this.FindControl<CheckBox>("SimpleWarningsOnlyCheck");
            FullModePanel = this.FindControl<DockPanel>("FullModePanel");
            FullMainContent = this.FindControl<Grid>("FullMainContent");
            SimpleModePanel = this.FindControl<Grid>("SimpleModePanel");
            SimpleQueueList = this.FindControl<ListBox>("SimpleQueueList");
            SimpleMediaList = this.FindControl<ListBox>("SimpleMediaList");
            SimpleDropZone = this.FindControl<Border>("SimpleDropZone");
            SimpleFileCount = this.FindControl<TextBlock>("SimpleFileCount");
            SimpleQueueCount = this.FindControl<TextBlock>("SimpleQueueCount");
            AutoEncodeToggle = this.FindControl<ToggleSwitch>("AutoEncodeToggle");
            SimplePresetCombo = this.FindControl<ComboBox>("SimplePresetCombo");
            SimpleStatusLabel = this.FindControl<TextBlock>("SimpleStatusLabel");
            SimpleProgressLabel = this.FindControl<TextBlock>("SimpleProgressLabel");
            SimpleEtaLabel = this.FindControl<TextBlock>("SimpleEtaLabel");
            SimpleElapsedLabel = this.FindControl<TextBlock>("SimpleElapsedLabel");
            SimpleCurrentStateLabel = this.FindControl<TextBlock>("SimpleCurrentStateLabel");

            // ── GainMap 合成模式控件（第 4 模式）──
            GainMapModePanel = this.FindControl<Grid>("GainMapModePanel");
            GainMapFormatCombo = this.FindControl<ComboBox>("GainMapFormatCombo");
            GainMapPeakBox = this.FindControl<TextBox>("GainMapPeakBox");
            GainMapBaseGamutCombo = this.FindControl<ComboBox>("GainMapBaseGamutCombo");
            GainMapMultiChannelCheck = this.FindControl<CheckBox>("GainMapMultiChannelCheck");
            GainMapBaseQualitySlider = this.FindControl<Slider>("GainMapBaseQualitySlider");
            GainMapBaseQualityBox = this.FindControl<TextBox>("GainMapBaseQualityBox");
            GainMapBaseQualityValue = this.FindControl<TextBlock>("GainMapBaseQualityValue");
            GainMapGainQualitySlider = this.FindControl<Slider>("GainMapGainQualitySlider");
            GainMapGainQualityBox = this.FindControl<TextBox>("GainMapGainQualityBox");
            GainMapGainQualityValue = this.FindControl<TextBlock>("GainMapGainQualityValue");
            GainMapEncoderCombo = this.FindControl<ComboBox>("GainMapEncoderCombo");
            GainMapEncoderHint = this.FindControl<TextBlock>("GainMapEncoderHint");
            GainMapMetadataCombo = this.FindControl<ComboBox>("GainMapMetadataCombo");
            GainMapMetadataHint = this.FindControl<TextBlock>("GainMapMetadataHint");
            GainMapDownsampleCombo = this.FindControl<ComboBox>("GainMapDownsampleCombo");
            GainMapSdrSlot = this.FindControl<Border>("GainMapSdrSlot");
            GainMapHdrSlot = this.FindControl<Border>("GainMapHdrSlot");
            GainMapSdrName = this.FindControl<TextBlock>("GainMapSdrName");
            GainMapHdrName = this.FindControl<TextBlock>("GainMapHdrName");
            GainMapSdrInfo = this.FindControl<TextBlock>("GainMapSdrInfo");
            GainMapHdrInfo = this.FindControl<TextBlock>("GainMapHdrInfo");
            GainMapValidateText = this.FindControl<TextBlock>("GainMapValidateText");
            GainMapAddPairBtn = this.FindControl<Button>("GainMapAddPairBtn");
            GainMapQueueList = this.FindControl<ListBox>("GainMapQueueList");
            GainMapQueueEmptyHint = this.FindControl<TextBlock>("GainMapQueueEmptyHint");
            GainMapQueueSummary = this.FindControl<TextBlock>("GainMapQueueSummary");
            GainMapOverallProgress = this.FindControl<ProgressBar>("GainMapOverallProgress");
            GainMapLogText = this.FindControl<TextBox>("GainMapLogText");
            // 两个配对槽都接受拖放（与文件选择共用 AssignGainMapSlotAsync）
            foreach (var slot in new[] { GainMapSdrSlot, GainMapHdrSlot })
            {
                if (slot == null) continue;
                DragDrop.SetAllowDrop(slot, true);
                slot.AddHandler(DragDrop.DragOverEvent, GainMapSlotDragOver);
                slot.AddHandler(DragDrop.DropEvent, GainMapSlotDrop);
            }
            // 模式项由代码补（ComboBox 的 <sys:String> 项无法用 Loc 标记扩展）⇒ 不新增 XAML 硬编码中文。
            if (ConversionModeCombo != null && ConversionModeCombo.Items.Count == 3)
                ConversionModeCombo.Items.Add(Services.LocalizationService.Instance["gm.mode"]);
            if (GainMapAddPairBtn != null) GainMapAddPairBtn.IsEnabled = false;
            if (GainMapQueueList != null) GainMapQueueList.ItemsSource = _queueView;
            SetGainMapValidateText(Services.LocalizationService.Instance["gm.validate.needboth"], null);

            // 编码器：候选与主面板同源（探测 + IsAvailable + 默认项），再按增益图子图的
            // 像素契约收窄；质量滑块与数字框双向同步并回显实际编码参数（与主面板同构）。
            if (GainMapFormatCombo != null)
                GainMapFormatCombo.SelectionChanged += (_, _) => _ = RefreshGainMapEncodersAsync();
            if (GainMapEncoderCombo != null)
                GainMapEncoderCombo.SelectionChanged += (_, _) =>
                {
                    RefreshGainMapEncoderHint();
                    UpdateGainMapQualityLabels();
                };
            if (GainMapMetadataCombo != null)
            {
                GainMapMetadataCombo.SelectionChanged += (_, _) =>
                {
                    // 三态（2026-11-08 加 JXL）：AVIF/JXL 的元数据下拉被锁成 ISO（见 RefreshGainMapMetadataCombo），
                    // 这两态不回写 JPEG 侧的记忆位，切回 JPEG 才恢复上次选择。
                    if (GainMapFormatCombo?.SelectedIndex is not (1 or 2))
                        _gmMetadataJpegIndex = Math.Max(0, GainMapMetadataCombo.SelectedIndex);
                    RefreshGainMapMetadataHint();
                };
            }
            RefreshGainMapMetadataCombo();
            _ = RefreshGainMapEncodersAsync();
            WireGainMapQuality(GainMapBaseQualitySlider, GainMapBaseQualityBox);
            WireGainMapQuality(GainMapGainQualitySlider, GainMapGainQualityBox);

            // 简洁模式预设列表初始化
            if (SimplePresetCombo != null)
            {
                var allPresets = PresetManagerService.GetAllPresets();
                foreach (var p in allPresets)
                    SimplePresetCombo.Items.Add(p);
                SimplePresetCombo.SelectedIndex = 0;
                _simpleActivePreset = allPresets.FirstOrDefault();
                // 预设切换时自动应用到主界面参数
                SimplePresetCombo.SelectionChanged += SimplePresetCombo_SelectionChanged;
            }

            // 媒体文件列表 — 双击查看详情
            if (MediaFileList != null)
            {
                MediaFileList.ItemsSource = _mediaFiles;
                MediaFileList.DoubleTapped += MediaFileList_DoubleTapped;
            }

            // 拖放支持 — 集成到媒体信息框
            if (MediaDropZone != null)
            {
                DragDrop.SetAllowDrop(MediaDropZone, true);
                MediaDropZone.AddHandler(DragDrop.DragEnterEvent, DragEnter);
                MediaDropZone.AddHandler(DragDrop.DragLeaveEvent, DragLeave);
                MediaDropZone.AddHandler(DragDrop.DragOverEvent, DragOver);
                MediaDropZone.AddHandler(DragDrop.DropEvent, DropHandler);
            }

            UpdateQualityLabel();
            // 质量滑块与数字输入框双向同步（用 _updatingQuality 标志防递归）
            // 输入框显示的是各格式的实际参数值（如 JPEG q:v 5、JXL distance 1.2）
            if (QualitySlider != null)
                QualitySlider.PropertyChanged += (_, e) =>
                {
                    if (e.Property.Name == nameof(Slider.Value) && !_updatingQuality)
                    {
                        _updatingQuality = true;
                        var fmt = NormalizeFormat(FormatCombo?.SelectedItem as string);
                        if (QualityBox != null) QualityBox.Text = Models.FfmpegOptions.FormatQualityForDisplay(fmt, (int)QualitySlider.Value, GetCurrentEncoderBackend());
                        _updatingQuality = false;
                        UpdateQualityLabel();
                    }
                };
            if (QualityBox != null)
            {
                // TextChanged is queued: its callback can outlive _updatingQuality and round-trip
                // a rounded display parameter back into the exact slider value. Observe Text inline.
                QualityBox.PropertyChanged += (_, e) =>
                {
                    if (e.Property.Name != nameof(TextBox.Text) || _updatingQuality) return;
                    var fmt = NormalizeFormat(FormatCombo?.SelectedItem as string);
                    if (double.TryParse(QualityBox.Text, System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out var parsed))
                    {
                        _updatingQuality = true;
                        var sliderVal = Models.FfmpegOptions.ParseQualityFromDisplay(fmt, parsed, GetCurrentEncoderBackend());
                        if (QualitySlider != null) QualitySlider.Value = sliderVal;
                        _updatingQuality = false;
                        UpdateQualityLabel();
                    }
                };
                // 失焦时格式化文本（清理无效输入，显示正确的格式参数值）
                QualityBox.LostFocus += (_, _) =>
                {
                    if (QualitySlider != null)
                    {
                        var fmt = NormalizeFormat(FormatCombo?.SelectedItem as string);
                        _updatingQuality = true;
                        try { QualityBox.Text = Models.FfmpegOptions.FormatQualityForDisplay(fmt, (int)QualitySlider.Value, GetCurrentEncoderBackend()); }
                        finally { _updatingQuality = false; }
                    }
                };
            }

            // DNG JXL 质量滑块与输入框双向同步（RAW 模式）
            if (DngJxlQualitySlider != null)
                DngJxlQualitySlider.PropertyChanged += (_, e) =>
                {
                    if (e.Property.Name == nameof(Slider.Value) && !_updatingQuality)
                    {
                        _updatingQuality = true;
                        if (DngJxlQualityBox != null)
                            DngJxlQualityBox.Text = ((int)DngJxlQualitySlider.Value).ToString();
                        _updatingQuality = false;
                    }
                };
            if (DngJxlQualityBox != null)
            {
                DngJxlQualityBox.TextChanged += (_, _) =>
                {
                    if (_updatingQuality) return;
                    if (int.TryParse(DngJxlQualityBox.Text, out var q) && DngJxlQualitySlider != null)
                    {
                        _updatingQuality = true;
                        DngJxlQualitySlider.Value = Math.Clamp(q, 0, 100);
                        _updatingQuality = false;
                    }
                };
                DngJxlQualityBox.LostFocus += (_, _) =>
                {
                    if (DngJxlQualitySlider != null)
                    {
                        var v = (int)DngJxlQualitySlider.Value;
                        DngJxlQualityBox.Text = v.ToString();
                        if (DngCompressionCombo != null && DngJxlQualityPanel != null)
                            DngJxlQualityPanel.IsVisible = DngCompressionCombo.SelectedIndex == 1;
                    }
                    RegenerateCommand();
                };
            }

            // ── DNG 高级选项事件 ──
            if (DngJxlEffortBox != null)
                DngJxlEffortBox.ValueChanged += (_, _) => RegenerateCommand();
            if (DngJxlDecodeSpeedBox != null)
                DngJxlDecodeSpeedBox.ValueChanged += (_, _) => RegenerateCommand();
            if (DngLinearCombo != null)
                DngLinearCombo.SelectionChanged += (_, _) =>
                {
                    // ⚠ 2026-09-21：选中「线性」时显示适用条件提示
                    //   （dngtool 对 Bayer 输入会明确拒绝 `-linear` ⇒ 必须让用户事先知道）
                    if (DngLinearHint != null)
                        DngLinearHint.IsVisible = DngLinearCombo.SelectedIndex == 1;
                    RegenerateCommand();
                };
            if (DngBitDepthCombo != null)
                DngBitDepthCombo.SelectionChanged += (_, _) => RegenerateCommand();
            if (DngHighlightCombo != null)
                DngHighlightCombo.SelectionChanged += (_, _) => RegenerateCommand();

            // RAW 引擎状态提示（dngtool）
            try
            {
                RawService.ClearCache();
                var rawOk = RawService.Detect();
                if (RawEngineStatus != null)
                {
                    RawEngineStatus.Text = rawOk
                        ? $"✅ dngtool 引擎: {Path.GetFileName(RawService.DetectedPath)} (支持 DNG 1.7 JXL 解码/编码)"
                        : "❌ 未检测到 dngtool — 请放入 PLAN/artifacts/ 目录";
                }
                if (DngCompressionCombo != null)
                    DngCompressionCombo.IsEnabled = rawOk && RawService.IsDngTool;
            }
            catch { }

            // 进度刷新定时器（每秒更新一次：完整模式 + 简洁模式）
            var progressTimer = new System.Timers.Timer(1000);
            progressTimer.Elapsed += (_, _) =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    UpdateProgressDisplay();
                    RefreshSimpleProgressIfActive();
                    RefreshGainMapProgressIfActive();
                });
            };
            progressTimer.Start();

            // 加载已保存的设置（如果有 ffmpeg 路径会自动触发能力检测）
            LoadSettings();
        }

        /// <summary>
        /// UI 日志唯一落点。所有线程都可调用，但只做入队和一次合并调度；
        /// 真正的 TextBox 更新在 UI 线程的 FlushUiLog 中按批完成。
        /// 这样每行不再触发 `LogText.Text = 全量文本` 的布局风暴。
        /// </summary>
        private void AppendUiLogLine(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            _uiLogPending.Enqueue(line);
            ScheduleUiLogFlush();
        }

        private void ScheduleUiLogFlush()
        {
            if (Interlocked.Exchange(ref _uiLogFlushQueued, 1) != 0) return;
            Dispatcher.UIThread.Post(FlushUiLog, DispatcherPriority.Background);
        }

        private void FlushUiLog()
        {
            try
            {
                if (_uiLogPending.IsEmpty) return;

                var batch = new StringBuilder();
                int drained = 0;
                while (drained < UiLogFlushBatch && _uiLogPending.TryDequeue(out var line))
                {
                    batch.AppendLine(line);
                    _uiLogLines.Add(line);
                    drained++;
                }
                if (drained == 0) return;

                while (_uiLogLines.Count > UiLogMaxLines)
                    _uiLogLines.RemoveAt(0);

                // 可见 TextBox 是执行日志的唯一展示面：保留 2,000,000 字符，使长任务也能整体
                // Ctrl+A/Ctrl+C。覆盖 .Text 会重置选区 ⇒ 先记下选区，写回后恢复，避免后台日志
                // 把用户正在复制的选择冲掉。
                if (LogText != null)
                {
                    var oldText = LogText.Text ?? "";
                    var selStart = LogText.SelectionStart;
                    var selEnd = LogText.SelectionEnd;
                    var hadSelection = selEnd > selStart;

                    var combined = oldText + batch;
                    var next = combined;
                    var cut = 0;
                    if (combined.Length > UiLogTextMaxChars)
                    {
                        cut = combined.Length - UiLogTextMaxChars;
                        var nl = combined.IndexOf('\n', cut);
                        if (nl >= 0 && nl < cut + 200) cut = nl + 1;
                        next = combined[cut..];
                    }

                    LogText.Text = next;
                    if (hadSelection)
                    {
                        LogText.SelectionStart = Math.Clamp(selStart - cut, 0, next.Length);
                        LogText.SelectionEnd = Math.Clamp(selEnd - cut, 0, next.Length);
                    }
                    else
                    {
                        LogText.CaretIndex = next.Length;
                    }
                }
            }
            finally
            {
                Interlocked.Exchange(ref _uiLogFlushQueued, 0);
                if (!_uiLogPending.IsEmpty) ScheduleUiLogFlush();
            }
        }

        private void LoadSettings()
        {
            var settings = AppSettingsService.Current;
            if (!string.IsNullOrWhiteSpace(settings.FfmpegDirectory) && FfmpegPathBox != null)
                FfmpegPathBox.Text = settings.FfmpegDirectory;
            if (!string.IsNullOrWhiteSpace(settings.OutputDirectory) && OutputDirBox != null)
                OutputDirBox.Text = settings.OutputDirectory;
            if (!string.IsNullOrWhiteSpace(settings.JxlLibDir) && JxlLibDirBox != null)
                JxlLibDirBox.Text = settings.JxlLibDir;
            if (!string.IsNullOrWhiteSpace(settings.ExifToolPath) && ExifToolPathBox != null)
                ExifToolPathBox.Text = settings.ExifToolPath;
            if (!string.IsNullOrWhiteSpace(settings.WindowsArtifactsDir) && ArtifactsDirBox != null)
                ArtifactsDirBox.Text = settings.WindowsArtifactsDir;
            if (!string.IsNullOrWhiteSpace(settings.CacheDirectory) && CacheDirBox != null)
                CacheDirBox.Text = settings.CacheDirectory;
            if (PreserveInputStructure != null)
                PreserveInputStructure.IsChecked = settings.PreserveInputFolderStructure;
            if (ConcurrencyBox != null)
                ConcurrencyBox.Text = Math.Clamp(settings.MaxQueueSize, 1, 128).ToString();

            // ── ffmpeg 目录解析（2026-11-04 检测一致性批 P1：集中到 PlatformServices 单点，与 headless 同源）──
            // 各外部工具（cjxl/djxl/cjpegli/exiftool/ultrahdr/jxr）的 PLAN 检测
            // 已内置于对应 Service.Detect() 中，此处只处理 ffmpeg 目录与解析来源的可见化。
            try
            {
                var resolution = PlatformServices.EnsureFfmpegDirectoryResolved();
                foreach (var m in resolution.Messages)
                    UiLogService.Info(m);
                if (resolution.Changed && FfmpegPathBox != null && !string.IsNullOrWhiteSpace(resolution.Directory))
                    FfmpegPathBox.Text = resolution.Directory;
                if (PlatformServices.PlanFolderSource != null)
                    UiLogService.Info($"[PLAN] 检测到便携组件包: {PlatformServices.PlanFolderPath} (source={PlatformServices.PlanFolderSource})");
            }
            catch { }

            // 启动时自动检测能力（异步，不阻塞 UI）
            _ = FullDetectionAsync();
        }

        /// <summary>
        /// 后台全量检测（完全异步，绝不阻塞 UI，每一步有独立超时保护）。
        /// 每步完成后通过 Dispatcher 增量更新 UI。
        /// </summary>
        private async Task FullDetectionAsync()
        {
            // 所有工作放到后台线程，主方法立即返回
            await Task.Run(async () =>
            {
                void Log(string msg) => UiLogService.Info(msg);

                Log("正在检测 ffmpeg 能力与可用编码器...");

                // ── Step 1: 文件系统检测（并行化）──
                // ⚠ 不变式：**槽位数 == 被检测工具数 == `[detect]` 日志条数**，且**异常必须留名**。
                //   旧形态是 7 槽 / 6 工具 / 4 条日志：第 5 槽是 `efc06221` 删掉 UltrahdrService 时
                //   留下的**空任务**，而 djxl/jxr 两条**不打日志** ⇒ ①人读日志数不出"预热了几个工具"
                //   ②某个 Detect 抛异常被 `catch { }` 吞掉时**连"未找到"都不打**,面板只留一个 ❌、
                //   原因零记录。⇒ 统一走下面的 Mk：探测 + 必打一行 + 异常点名异常。
                System.Threading.Tasks.Task Mk(string name, Action probe, Func<bool> ok) =>
                    System.Threading.Tasks.Task.Run(() =>
                    {
                        try { probe(); Log($"[detect] {name}: {(ok() ? "OK" : "未找到")}"); }
                        catch (Exception ex) { Log($"[detect] {name}: 探测抛异常 {ex.GetType().Name}: {ex.Message}（按未找到处理）"); }
                    });
                var detectTasks = new[]
                {
                    Mk("cjxl",      () => { CjxlService.ClearCache(); CjxlService.Detect(); },                        () => CjxlService.IsAvailable),
                    Mk("cjpegli",   () => { CjpegliService.ClearCache(); CjpegliService.Detect(); },                   () => CjpegliService.IsAvailable),
                    Mk("djxl",      () => { DjxlService.ClearCache(); DjxlService.Detect(); },                         () => DjxlService.IsAvailable),
                    Mk("exiftool",  () => { ExifToolService.ClearCache(); ExifToolService.Detect(m => Log(m.TrimEnd('\n'))); }, () => ExifToolService.IsAvailable),
                    Mk("JxrEncApp", () => { JxrService.ClearCache(); JxrService.Detect(); },                           () => JxrService.IsAvailable),
                    // avifenc 没有独立 Service，解析入口 `ResolveAvifencPath()` 本身无缓存 ⇒ 无 ClearCache 可做，
                    // 但**照样要占一个槽位、打一行日志**（否则"槽位=工具=日志"的不变式又被破坏）。
                    Mk("avifenc",   () => { },                                                                        () => PlatformServices.ResolveAvifencPath() != null),
                    Mk("dngtool",   () => { RawService.ClearCache(); RawService.Detect(); },                           () => RawService.IsAvailable),
                };
                await Task.WhenAll(detectTasks);

                // ── Step 2: ffmpeg 进程检测（串行，每项最多 8 秒）──
                var ffmpegPath = AppSettingsService.Current.FfmpegPath;
                if (!string.IsNullOrWhiteSpace(ffmpegPath) && File.Exists(ffmpegPath))
                {
                    Log("[detect] ffmpeg 已定位: " + ffmpegPath);
                    try
                    {
                        var t = Task.Run(() => FormatCapabilitiesService.InitializeAsync(ffmpegPath));
                        if (await Task.WhenAny(t, Task.Delay(8000)) == t) Log("[detect] ffmpeg 像素格式检测完成");
                        else Log("[detect] ⚠️ ffmpeg 像素格式检测超时（跳过）");
                    }
                    catch (Exception ex) { Log("[detect] ⚠️ ffmpeg 像素格式检测失败: " + ex.Message); }
                    try
                    {
                        var t = Task.Run(() => EncoderDetectionService.GetAllEncodersAsync(ffmpegPath));
                        if (await Task.WhenAny(t, Task.Delay(8000)) == t) Log("[detect] ffmpeg 编码器列表加载完成");
                        else Log("[detect] ⚠️ ffmpeg 编码器列表超时（跳过）");
                    }
                    catch (Exception ex) { Log("[detect] ⚠️ ffmpeg 编码器列表失败: " + ex.Message); }
                }
                else
                {
                    Log("[detect] ffmpeg 未找到（PATH 或 PLAN 均未检测到），跳过进程探测");
                }

                // ── Step 3: CPU / 外部工具版本 ──
                try { CpuFeatureService.Detect(); Log(CpuFeatureService.FullReport()); } catch { }
                try
                {
                    var fp = ExternalToolsDetector.ProbeFfmpeg(null, m => UiLogService.Info(m));
                    if (fp?.IsRunnable == true)
                        Log($"[ffmpeg] v{fp.Version} | SIMD: {string.Join(", ", fp.SimdFeatures)}");
                }
                catch { }
                try
                {
                    var tools = ExternalToolsDetector.ProbeAllTools(m => UiLogService.Info(m));
                    Log("── 外部工具检测 ──");
                    foreach (var t in tools)
                        Log($"  {t.StatusIcon} {t.Name}: {(t.IsAvailable ? "v" + t.Version : "未检测到")}{(string.IsNullOrEmpty(t.Source) ? "" : $" [{t.Source}]")}");
                }
                catch (Exception ex) { Log("[tools] 探测失败: " + ex.Message); }

                // ── Step 4: GPU 硬件编码能力检测 ──
                try
                {
                    Log("── GPU 硬件编码能力检测 ──");
                    var gpuReport = await Services.GpuCapabilityService.DetectAsync();
                    if (gpuReport.CompiledHwaccels.Count > 0)
                        Log($"  [hwaccel 编译方法（仅信息，非设备判定）] {string.Join(", ", gpuReport.CompiledHwaccels)}");
                    if (gpuReport.Devices.Count > 0)
                    {
                        foreach (var dev in gpuReport.Devices)
                        {
                            var text = !dev.IsApplicable
                                ? "— 不适用（当前 OS）"
                                : dev.IsAvailable
                                    ? "✅ 设备初始化通过"
                                    : $"❌ 不可用（{dev.StatusReason ?? "未知原因"}）";
                            Log($"  [GPU 设备] {dev.Description}: {text}");
                        }
                    }
                    else
                    {
                        Log("  [GPU 设备] 未检测到任何硬件加速设备");
                    }
                    foreach (var kv in gpuReport.Encoders)
                    {
                        var icon = kv.Value.Availability switch
                        {
                            Services.GpuEncoderAvailability.Verified => "✅",
                            Services.GpuEncoderAvailability.DeviceFoundUntested => "⚡",
                            Services.GpuEncoderAvailability.CompiledNoDevice => "⚠️",
                            Services.GpuEncoderAvailability.Failed => "❌",
                            Services.GpuEncoderAvailability.NotCompiled => "⊘",
                            _ => "❓"
                        };
                        var state = kv.Value.Availability switch
                        {
                            Services.GpuEncoderAvailability.Verified => "已验证",
                            Services.GpuEncoderAvailability.DeviceFoundUntested => "待运行时验证",
                            Services.GpuEncoderAvailability.CompiledNoDevice => "已编译但无设备",
                            Services.GpuEncoderAvailability.Failed => "验证失败",
                            Services.GpuEncoderAvailability.NotCompiled => "未编译",
                            _ => "未知"
                        };
                        Log($"  {icon} {kv.Key}: {kv.Value.FriendlyName} — {state}");
                    }

                    // 先宣布“基础检测完成”，再启动后台运行时验证，避免验证日志抢在完成提示之前。
                    Log("[detect] 基础检测完成（GPU 运行时验证与格式报告后台进行中）");

                    // 延迟运行时验证（后台，不阻塞启动）；完成时逐条记账并刷新 UI。
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            var validated = await Services.GpuCapabilityService.ValidateEncodersAsync();
                            var verified = validated.Count(e => e.Availability == Services.GpuEncoderAvailability.Verified);
                            var failed = validated.Count(e => e.Availability == Services.GpuEncoderAvailability.Failed);
                            foreach (var st in validated)
                            {
                                var result = st.Availability == Services.GpuEncoderAvailability.Verified
                                    ? "✅ 通过"
                                    : $"❌ 失败（{st.WarningMessage ?? "未知原因"}）";
                                UiLogService.Info($"[GPU] 运行时验证: {st.EncoderName} — {result}");
                            }
                            UiLogService.Info($"[GPU] 运行时验证完成: {verified} 通过 / {failed} 失败");
                            Dispatcher.UIThread.Post(() =>
                            {
                                try { _ = RefreshEncoderListAsync(); } catch { }
                                UpdateGpuEncoderWarning();
                            });
                        }
                        catch (Exception ex)
                        {
                            UiLogService.Error($"[GPU] 运行时验证异常: {ex.GetType().Name}: {ex.Message}");
                        }
                    });
                }
                catch (Exception ex) { Log($"[GPU] 检测失败: {ex.Message}"); }

                // ── UI 刷新 ──
                Dispatcher.UIThread.Post(() =>
                {
                    try { _ = RefreshEncoderListAsync(); } catch { }
                    UpdateExifToolPanelState();
                    // ⚠ 2026-10-12：这一拍排在 `[detect] 基础检测完成` **之后** ⇒ 用户完全可能已经选了值，
                    //   而裸调 `UpdateOptionAvailability()` 会无条件把色域/位深复位、把质量写成格式默认值
                    //   ⇒ 静默冲掉用户的三项（GroupO 的 O2/O3 间歇红就是它）。这里**没有换格式** ⇒ 走保护方法。
                    RefreshOptionsKeepingTargets();
                    RefreshPsPanelState();
                    RefreshToolsStatusBar();
                });
            });

            // 格式报告独立异步，不影响主检测
            _ = Task.Run(async () =>
            {
                try { await Task.Delay(2000); await ReportFormatCapabilityStatusAsync(); } catch { }
            });
        }

        /// <summary>异步报告各格式的编码/封装/解码能力状态</summary>
        private async Task ReportFormatCapabilityStatusAsync()
        {
            try
            {
                var formats = new[] { "jpg", "png", "webp", "avif", "tiff", "jxl", "jxr", "dng", "gif", "apng", "bmp" };
                var ffmpegPath = AppSettingsService.Current.FfmpegPath;
                var failed = 0;

                foreach (var fmt in formats)
                {
                    try
                    {
                        var status = await EncoderDetectionService.GetFormatStatusAsync(fmt, ffmpegPath);
                        UiLogService.Info($"[format] {status}");
                    }
                    catch (Exception ex)
                    {
                        failed++;
                        UiLogService.Warn($"[format] {fmt} 检测失败: {ex.GetType().Name}: {ex.Message}");
                    }
                }
                if (failed == 0)
                    UiLogService.Info("[format] 全部格式报告完成");
                else
                    UiLogService.Warn($"[format] 格式报告完成：{formats.Length - failed} 成功 / {failed} 失败");
            }
            catch (Exception ex)
            {
                UiLogService.Error($"[format] 格式报告异常: {ex.GetType().Name}: {ex.Message}");
            }
        }

        private void UpdateQualityLabel()
        {
            if (QualitySlider != null && QualityValue != null)
            {
                var fmt = NormalizeFormat(FormatCombo?.SelectedItem as string);
                var val = (int)QualitySlider.Value;
                QualityValue.Text = Models.FfmpegOptions.GetQualityLabel(fmt, val, GetCurrentEncoderBackend());
                // 确保数字输入框与滑块保持同步（程序化变更时）
                if (QualityBox != null && !_updatingQuality)
                {
                    _updatingQuality = true;
                    QualityBox.Text = Models.FfmpegOptions.FormatQualityForDisplay(fmt, val, GetCurrentEncoderBackend());
                    _updatingQuality = false;
                }
            }
            RegenerateCommand();
        }

        private string BuildCjpegliPreviewCommand(string input, string output, Models.FfmpegOptions opts)
        {
            // 如果检测到 cjpegli 则生成完整 cjpegli 命令，否则提示不可用
            if (CjpegliService.IsAvailable && !string.IsNullOrWhiteSpace(CjpegliService.DetectedPath))
            {
                var exe = CjpegliService.DetectedPath;
                var args = CjpegliService.BuildCjpegliArguments(input, output, opts);
                return $"\"{exe}\" {args}";
            }
            // 回退：ffmpeg mjpeg 编码（标准 JPEG，非 jpegli）并带说明
            return $"# cjpegli 不可用，回退到 ffmpeg:{Environment.NewLine}ffmpeg -i \"{input}\" -c:v mjpeg -q:v {Math.Clamp(100 - opts.Quality, 2, 31)} \"{output}\"";
        }

        private async void RegenerateCommand()
        {
            // 冲突提示与命令行预览**同源**刷新：JpegliOptimizeCheck / JpegliProgressiveCombo 只绑了
            // RegenerateCommand（见事件绑定处），所以显隐必须在这里刷；而且要早于下面那行早退，
            // 否则批量更新期间（_suppressCommandRegen）点了勾选，提示不会跟着变。
            UpdateJpegliProgressiveConflictHint();
            if (_suppressCommandRegen || string.IsNullOrWhiteSpace(_inputPath)) return;
            var fmt = NormalizeFormat(FormatCombo?.SelectedItem as string);
            var useAdvCodec = UseAdvancedCodec?.IsChecked ?? false;
            // Thumbnail: same gate as the collection side. Containers without a verified EXIF IFD1
            // write path hide the panel and reset the checkbox (see UpdateCodecPanelVisibility).
            var thumbOn = useAdvCodec && (EnableThumbnailCheck?.IsChecked ?? false);
            var thumbLongEdge = thumbOn ? (int)(ThumbnailSizeBox?.Value ?? 160) : 160;
            var thumbQuality = thumbOn ? (int)(ThumbnailQualityBox?.Value ?? 75) : 75;
            var autoTh = AutoThreadsCheck?.IsChecked ?? true;
            var singleTh = SingleThreadCheck?.IsChecked ?? false;
            int threads = singleTh ? 1 : autoTh ? Models.FfmpegOptions.ComputeAutoThreads() : (int)(ThreadsBox?.Value ?? 4);

            var backend = GetCurrentEncoderBackend();

            // DNG 输出: dngtool 编码命令预览 (非 ffmpeg 管线)
            if (fmt == "dng")
            {
                var dngOut = GetOutputPath(_inputPath, "dng");
                var useJxl = DngCompressionCombo?.SelectedIndex == 1;
                var jxlQ = ParseInt(DngJxlQualityBox?.Text, 0, 0, 100);
                var effort = (int)(DngJxlEffortBox?.Value ?? 7);
                var decSpeed = (int)(DngJxlDecodeSpeedBox?.Value ?? 1);
                var linear = DngLinearCombo?.SelectedIndex == 1;
                var cmd = useJxl
                    ? $"dngtool -e -i \"{_inputPath}\" -O \"{dngOut}\" -jxl" +
                      $"{(jxlQ > 0 ? $" -q {jxlQ}" : "")}" +
                      $" -effort {effort} -decode_speed {decSpeed}" +
                      (linear ? " -linear" : "")
                    : $"dngtool -e -i \"{_inputPath}\" -O \"{dngOut}\" -lossless" +
                      (linear ? " -linear" : "");
                if (CommandText != null)
                {
                    CommandText.Text = "# RAW → DNG 编码 (dngtool, 支持 DNG 1.7 JXL)" + Environment.NewLine +
                        $"# 压缩: {(useJxl ? $"JXL q={jxlQ} effort={effort} decodeSpeed={decSpeed}" : "无损 JPEG")} | 布局: {(linear ? "线性 DNG (无 CFA)" : "保留 CFA (Bayer)")}" + Environment.NewLine +
                        cmd;
                }
                return;
            }

            // JXL + 手动色彩空间 → 自动切 cjxl（ffmpeg libjxl 忽略 -color_primaries/-color_trc）
            if (fmt is "jxl" && backend != EncoderBackend.Cjxl
                && CjxlService.IsAvailable && IsColorManuallySpecified())
            {
                backend = EncoderBackend.Cjxl;
                if (LogText != null)
                    UiLogService.Info("[jxl] 手动色彩空间 → 自动切换 cjxl 编码器\n");
            }
            else if (fmt is "jxl" && backend != EncoderBackend.Cjxl
                && !CjxlService.IsAvailable && IsColorManuallySpecified())
            {
                // 可用性诚实：cjxl 不可用时，ffmpeg 内置 libjxl 会忽略 -color_primaries/-color_trc，
                // 手动色彩空间无法兑现 → 明确告警，避免用户误以为色彩已应用（静默丢色）。
                if (LogText != null)
                    UiLogService.Info("⚠️ [jxl] 手动色彩空间需 cjxl 兑现，但未检测到 cjxl；ffmpeg libjxl 会忽略色彩参数，手动色彩可能丢失。请安装 cjxl 或改用 auto 色彩。\n");
            }

            var replaceSource = _replaceSourceEnabled && IsJpegEntropyOnlyActive()
                && !string.IsNullOrWhiteSpace(_inputPath);
            var outputPath = replaceSource
                ? Path.GetFullPath(_inputPath)
                : GetOutputPath(_inputPath, fmt);

            // “仅熵编码优化”不是 ffmpeg 命令行：预览直接显示 jpegtran 调用，避免错误地展示重编码参数。
            if (IsJpegEntropyOnlyActive())
            {
                UpdateJpegEntropySourceText();
                if (CommandText != null)
                {
                    var preview = JpegEntropyService.BuildPreviewCommand(
                        _inputPath, outputPath,
                        GetJpegEntropyGainMap(), GetJpegEntropyGainMapMetadata());
                    CommandText.Text = replaceSource ? "[replace-source] " + preview : preview;
                }
                return;
            }

            // ── 根据编码器后端生成不同命令 ──
            if (backend == EncoderBackend.Cjpegli)
            {
                var useJpegliAdv = UseAdvancedCodec?.IsChecked ?? false;
                var jpegliOpts = new Models.FfmpegOptions
                {
                    Format = fmt,
                    Quality = (int)(QualitySlider?.Value ?? 92),
                    Threads = 1,
                    CjpegliChromaSubsampling = useJpegliAdv ? (JpegliChromaCombo?.SelectedItem as string ?? "auto") : "auto",
                    CjpegliProgressiveId = useJpegliAdv ? JpegliProgressiveCombo?.SelectedIndex switch { 0 => -1, 1 => 0, 2 => 2, _ => -1 } : -1,
                    CjpegliOptimize = useJpegliAdv ? (JpegliOptimizeCheck?.IsChecked ?? true) : true,
                    CjpegliAdaptiveQuant = useJpegliAdv ? (JpegliAdaptiveQuantCheck?.IsChecked ?? true) : true,
                    CjpegliEncoderBackend = useJpegliAdv ? (JpegliEncoderBackendCombo?.SelectedIndex == 1 ? "sjpeg" : "libjpeg") : "libjpeg",
                    CjpegliPsnrTarget = useJpegliAdv ? (float)(JpegliPsnrBox?.Value ?? 0) : 0,
                    CjpegliMultiThreadAvailable = false
                };
                if (CommandText != null)
                {
                    CommandText.Text = BuildCjpegliPreviewCommand(_inputPath, outputPath, jpegliOpts)
                        + BuildThumbnailPreviewSuffix(thumbOn, thumbLongEdge, thumbQuality);
                }
                return;
            }

            if (backend == EncoderBackend.Cjxl)
            {
                var effort = useAdvCodec ? (int?)CjxlEffortBox?.Value ?? 7 : 7;
                var progressive = useAdvCodec ? (CjxlProgressiveCheck?.IsChecked ?? false) : false;
                var photonNoise = useAdvCodec ? (int)(CjxlPhotonNoiseBox?.Value ?? 0) : 0;
                // 预览只印数字 ISO；auto 那条由运行侧解析（cjxl 无 auto 取值，见下方 A-19 注释）
                var isJpegInput = IsJpegInput(_inputPath);
                var qualityVal = (int)(QualitySlider?.Value ?? 90);
                // 2026-10-02：与实跑共用同一真值（libjxl 官方曲线），消除预览与实跑的第二份公式
                var distance = Services.ColorMapping.ImageEncoderArgs.MapJxlDistance(qualityVal);
                var t = threads > 0 ? $" --num_threads={threads}" : "";

                var cmd = new System.Text.StringBuilder();
                cmd.Append("\"").Append(CjxlService.DetectedPath).Append("\" \"")
                   .Append(_inputPath).Append("\" \"").Append(outputPath).Append("\" -e ").Append(effort).Append(t);

                if (isJpegInput)
                {
                    // 无损重封装开关 + 未开启「保留 Ultra HDR 增益图」→ 直接封装 DCT 系数
                    // A-10：与采集侧共用 ReadJxlAdvancedCheckStates（面板收起时这两只不参与）
                    var jxlChecks = ReadJxlAdvancedCheckStates(fmt, useAdvCodec);
                    if (!jxlChecks.PreserveUltrahdr && jxlChecks.LosslessJpeg)
                    {
                        LockLosslessForJxl();
                        cmd.Append(" -d 0 --lossless_jpeg=1");
                    }
                    else
                    {
                        RestoreLosslessAndQuality();
                        if (LosslessCheck?.IsChecked ?? false)
                            cmd.Append(" -d 0");
                        else
                            cmd.Append(" -d ").Append($"{distance:F1}");
                    }
                }
                else if (LosslessCheck?.IsChecked ?? false)
                {
                    cmd.Append(" -d 0");
                }
                else
                {
                    RestoreLosslessAndQuality();
                    cmd.Append(" -d ").Append($"{distance:F1}");
                }

                if (progressive) cmd.Append(" --progressive");
                // A-19（2026-09-26）：cjxl 没有 auto 这个取值（实测 --photon_noise_iso=auto ⇒ rc=1
                // "Error parsing flag"），真值是运行时从 EXIF 解析出的数字 ISO。预览不再印这条
                // 照着敲必然失败的占位串；也不在此起 exiftool 取真值 —— 本函数挂在每次控件变化上，
                // 为预览起进程等于每次改下拉框起一个进程。运行侧那条日志已点名解析结果。
                if (photonNoise > 0) cmd.Append(" --photon_noise_iso=").Append(photonNoise);

                if (CommandText != null)
                    CommandText.Text = cmd.ToString() + BuildThumbnailPreviewSuffix(thumbOn, thumbLongEdge, thumbQuality);

                return;
            }

            if (backend == EncoderBackend.Jxr)
            {
                var qualityVal = (int)(QualitySlider?.Value ?? 90);
                var lossless = LosslessCheck?.IsChecked ?? false;
                var q = lossless ? "1.0" : $"{qualityVal / 100.0:F2}";
                var cmd = new System.Text.StringBuilder();
                cmd.Append("JxrEncApp -i <input.bmp> -o \"").Append(outputPath)
                   .Append("\" -q ").Append(q);
                if (CommandText != null)
                    CommandText.Text = cmd.ToString();
                return;
            }

            // --- FFmpeg 后端：JPEG→JXL 无损重封装 ---
            // A-10（2026-09-26）：jbrd 重封装从此**只属于 cjxl 面板**（那只复选框就在 cjxl 面板里），
            // 而 ffmpeg libjxl 出口实测不写 jbrd box（见 FfmpegCommandBuilder 的 2026-09-19 更正）
            // ⇒ 这一侧不再自己算结论，只按采集侧同一个判定维持 LockLossless/Restore 的反向联动。
            if (fmt is "jxl" && IsJpegInput(_inputPath))
            {
                var jxlChecks = ReadJxlAdvancedCheckStates(fmt, useAdvCodec);
                if (jxlChecks.PreserveUltrahdr)
                {
                    RestoreLosslessAndQuality();
                    if (LogText != null)
                        UiLogService.Info("[jxl] 已启用「保留增益图」→ 跳过无损重封装，使用常规编码\n");
                }
                else
                {
                    RestoreLosslessAndQuality();
                    if (LogText != null)
                        UiLogService.Info("[jxl] FFmpeg libjxl 不支持 lossless_jpeg，可选择 cjxl 编码器启用极速模式\n");
                }
            }
            else
            {
                RestoreLosslessAndQuality();
            }

            // 唯一采集点：预览不再自己读控件（此前这份 opts 少读 AvifCpuUsed / Gif / cjpegli / DNG
            // 等二十来项，取消勾选后预览仍按开启画）。
            var opts = await CollectOptionsFromUiAsync(_inputPath, logNotices: false);
            if (opts == null) return;
            // A-10 之后上面那段联动与采集侧共用 ReadJxlAdvancedCheckStates ⇒ 两侧同式，
            // 原先这里那行「用预览算出的结论覆盖采集结果」已删除（它存在的唯一理由就是两侧不同式）。
            if (CommandText != null)
            {
                var args = "";
                WithEncoderOptionWarnings(() =>
                    args = Services.FfmpegCommandBuilder.BuildArguments(opts, _inputPath, outputPath));
                CommandText.Text = "ffmpeg " + args
                    + BuildThumbnailPreviewSuffix(opts.EnableThumbnail, opts.ThumbnailLongEdge, opts.ThumbnailQuality);
            }
        }

        /// <summary>
        /// App level thumbnail keys for the command preview. Only non default values are printed
        /// (same convention as the other previews); 160 / 75 mirror the FfmpegOptions defaults.
        /// </summary>
        private static string BuildThumbnailPreviewSuffix(bool enabled, int longEdge, int quality)
        {
            if (!enabled) return "";
            var sb = new System.Text.StringBuilder(" --thumbnail=true");
            if (longEdge != 160) sb.Append(" --thumbnail-size=").Append(longEdge);
            if (quality != 75) sb.Append(" --thumbnail-quality=").Append(quality);
            return sb.ToString();
        }

        // ── JXL 无损控件锁定/恢复 ──
        /// <summary>控件是否被 <see cref="LockLosslessForJxl"/> 锁上 —— 恢复时**只**撤销自己锁的那把。</summary>
        private bool _losslessLockedByJxl;

        private void LockLosslessForJxl()
        {
            if (LosslessCheck != null)
            {
                LosslessCheck.IsChecked = true;
                LosslessCheck.IsEnabled = false;
            }
            if (QualitySlider != null)
                QualitySlider.IsEnabled = false;
            if (QualityBox != null)
                QualityBox.IsEnabled = false;
            _losslessLockedByJxl = true;
        }

        /// <summary>
        /// 撤销 <see cref="LockLosslessForJxl"/> 加的无损/质量锁定。
        /// <para>
        /// ⚠ P1-F 缺陷 2（2026-09-19 修）：本方法原先在**每一次** <c>RegenerateCommand</c> 都被调用，
        /// 判据是 <c>!IsEnabled &amp;&amp; SupportsLossless</c> ⇒ 把 <c>UpdateOptionAvailability</c> 刚为
        /// **纯无损格式**（png / tiff / apng，见其 <c>fmt3 is "png" or "tiff" or "apng"</c> 分支）
        /// 与**动图 JXL/AVIF 模式**（见 <c>UpdateCodecPanelVisibility</c>）设下的 <c>IsEnabled = false</c>
        /// 重新打开 —— 控件看起来能改、实际被强制，UI 对用户**说谎**（值本身仍被强制 ⇒ 产物是对的，
        /// 属 UI 状态一致性缺陷，不是输出缺陷）。
        /// </para>
        /// <para>
        /// 现在只撤销**自己**（JXL 无损重封装）那把锁：<c>_losslessLockedByJxl</c> 未置位 ⇒ 直接返回
        /// （格式级/模式级锁定一律不碰）；已置位 ⇒ 撤销前**复核**当前格式/模式是否本来就该锁。
        /// 恢复时机因此变成「切换格式 / 编码器 / 切换 JXL 保留增益图开关」等真正改变锁定条件的动作，
        /// 而不是「每次重生成命令」。
        /// </para>
        /// </summary>
        private void RestoreLosslessAndQuality()
        {
            if (!_losslessLockedByJxl) return;
            _losslessLockedByJxl = false;
            var fmt = NormalizeFormat(FormatCombo?.SelectedItem as string);
            var isAnimMode = ConversionModeCombo?.SelectedIndex == 1;
            // 与 UpdateOptionAvailability / UpdateCodecPanelVisibility 的锁定口径一致：这些场景下不得解开。
            bool formatLocks = fmt is "png" or "tiff" or "apng"
                || (isAnimMode && (fmt is "jxl" or "avif"));
            if (LosslessCheck != null && !formatLocks
                && _currentCapabilities?.SupportsLossless == true)
            {
                LosslessCheck.IsEnabled = true;
            }
            if (QualitySlider != null && !formatLocks
                && _currentCapabilities?.SupportsQuality == true)
            {
                QualitySlider.IsEnabled = true;
                if (QualityBox != null) QualityBox.IsEnabled = true;
            }
        }

        /// <summary>
        /// cjxl 光子噪声两只控件的可用性 —— **唯一判据点**（2026-09-30）。
        /// <para>
        /// **为什么无损时光子噪声必须不可选**（实测，891x981 16-bit，同 effort 同尺寸）：
        /// <c>-d 0</c> 单独 ⇒ djxl 回读与源**逐字节相同**；<c>-d 0 --photon_noise_iso=400</c> ⇒
        /// **99.46%** 的 16-bit 样本被改动（平均偏差 30875/65535），而 jxlinfo 对两者都报
        /// <c>(possibly) lossless</c>。噪声是解码端按帧头参数合成的，所以文件只大 10 B ——
        /// 用体积根本查不出来，产物却已经不再无损。"勾选无损"与"加合成噪声"是互斥诉求，
        /// 因此这里直接不给选，而不是让用户撞上一条会静默改像素的组合。
        /// </para>
        /// <para>
        /// 命令行侧的同一规则在 <c>CjxlService.BuildCjxlArguments</c>（distance 为 0 时省略该 flag 并点名），
        /// 本方法只负责不让 UI 摆出一个做不到的选项。**不清 <c>IsChecked</c>**：撤掉无损时用户的意图要能回来
        /// （与 <see cref="RestoreLosslessAndQuality"/> 的"只撤自己那把锁"同一取向）。
        /// </para>
        /// </summary>
        private void UpdateCjxlPhotonNoiseAvailability()
        {
            bool lossless = LosslessCheck?.IsChecked == true;
            bool autoIso = CjxlAutoPhotonNoiseCheck?.IsChecked == true;
            if (CjxlAutoPhotonNoiseCheck != null)
                CjxlAutoPhotonNoiseCheck.IsEnabled = !lossless;
            // 自动模式禁用手动 ISO 输入框（既有规则）；无损时连同手动 ISO 一起禁用
            if (CjxlPhotonNoiseBox != null)
                CjxlPhotonNoiseBox.IsEnabled = !lossless && !autoIso;
        }

        /// <summary>
        /// A-10（2026-09-26）：JXL 那两只复选框的**面板可见才生效**判定 —— 唯一采集点与命令预览共用这一处。
        /// <para>
        /// 旧形状的毛病：「jbrd 无损重封装」那只挂在 <c>JxlCjxlPanel</c> 下（只在高级编码 + cjxl 后端可见），
        /// 「保留 Ultra HDR 增益图」那只挂在 <c>JxlCodecPanel</c> 下（只在高级编码 + jxl 格式可见），
        /// 而采集式里前者**任何时候都读**、否决条件才看 <c>useAdvCodec</c> ⇒
        /// 面板收起时这两只的存量值照样决定走不走无损重封装（控件看不见却能改命令，
        /// 正是 <c>IsAnimationMode()</c> 注释点名的忌讳形状），且预览与入队两侧算出的结论不同。
        /// </para>
        /// <para>
        /// 规则（单一、可解释）：**所属面板不可见 ⇒ 该复选框不参与，回落到数据模型的出厂默认**
        /// （<c>FfmpegOptions.JxlLosslessJpeg</c> = <see cref="FfmpegOptions.DefaultJxlLosslessJpeg"/>
        /// 即**默认重封装**、<c>JxlPreserveUltrahdr = true</c> 保留增益图）。
        /// ⚠ 2026-09-30：这里的回落曾写成「不可见 ⇒ false」，而默认勾着的增益图框又在采集式里
        ///   无条件否决重封装 ⇒ 两道叠加让无损重封装在默认配置下**永远不可能生效**。
        /// 可见条件与 <c>UpdateCodecPanelVisibility</c> 的 jxl 分支
        /// 逐条同构：格式 jxl + 勾了高级编码；cjxl 那只还额外要求后端为 cjxl 且非动图模式。
        /// 后端**刻意在函数内自己读** <c>GetCurrentEncoderBackend()</c>（即下拉当前值，与面板可见性同源），
        /// 不吃调用方那份可能被「手动色彩 → 自动切 cjxl」改写过的局部值：那种情形下用户看到的
        /// 仍是 ffmpeg 面板，控件依旧不该参与。
        /// </para>
        /// </summary>
        private (bool LosslessJpeg, bool PreserveUltrahdr) ReadJxlAdvancedCheckStates(
            string fmt, bool useAdvCodec)
        {
            var jxlPanelVisible = fmt is "jxl" && useAdvCodec;
            // jbrd 那只自 2026-09-30 起挂在**共用面板** `JxlLosslessJpegPanel` 上（JPEG 与 JPEG XL
            // 两格都可能出现，同一只控件），所以「是否参与」直接问面板可见性 —— 由
            // `UpdateCodecPanelVisibility` 单点决定，这里再算一份就会与 XAML 那侧漂移。
            // 不可见 ⇒ 回落出厂默认（**默认重封装**），不是回落 false。
            var losslessPanelVisible = JxlLosslessJpegPanel?.IsVisible == true;
            return (
                LosslessJpeg: losslessPanelVisible
                    ? (JxlLosslessJpegCheck?.IsChecked ?? FfmpegOptions.DefaultJxlLosslessJpeg)
                    : FfmpegOptions.DefaultJxlLosslessJpeg,
                PreserveUltrahdr: !jxlPanelVisible || (JxlPreserveUltrahdrCheck?.IsChecked ?? true));
        }

        private void UpdateThreadControls()
        {
            var auto = AutoThreadsCheck?.IsChecked ?? true;
            var single = SingleThreadCheck?.IsChecked ?? false;

            if (ThreadsBox != null)
            {
                ThreadsBox.IsEnabled = !auto && !single;
                if (auto)
                {
                    // 自动模式: 线程数留空 + 不可改 (运行时按并发任务数动态分配)
                    ThreadsBox.Value = null;
                    if (ThreadHintLabel != null)
                        ThreadHintLabel.Text = Services.LocalizationService.Instance["threads.auto.hint"];
                }
                else if (single)
                {
                    ThreadsBox.Value = 1;
                    if (ThreadHintLabel != null)
                        ThreadHintLabel.Text = Services.LocalizationService.Instance["threads.single.hint"];
                }
                else
                {
                    if (ThreadsBox.Value is null or < 1)
                        ThreadsBox.Value = 4;
                    if (ThreadHintLabel != null)
                        ThreadHintLabel.Text = Services.LocalizationService.Instance["threads.manual.hint"];
                }
            }

            // 互斥
            if (single && AutoThreadsCheck?.IsChecked == true)
            {
                if (AutoThreadsCheck != null) AutoThreadsCheck.IsChecked = false;
            }
            if (auto && SingleThreadCheck?.IsChecked == true)
            {
                if (SingleThreadCheck != null) SingleThreadCheck.IsChecked = false;
            }

            RegenerateCommand();
        }

        private int GetConcurrencyValue()
        {
            if (ConcurrencyBox == null) return 16;
            if (int.TryParse(ConcurrencyBox.Text, out var v))
                return Math.Clamp(v, 1, 128);
            return 16;
        }

        private void ValidateAndApplyConcurrency()
        {
            if (ConcurrencyBox == null) return;
            var val = GetConcurrencyValue();
            var text = val.ToString();
            if (ConcurrencyBox.Text != text)
                ConcurrencyBox.Text = text;
            // 红色边框反馈：超出范围或无效输入
            var valid = int.TryParse(ConcurrencyBox.Text, out var raw) && raw >= 1 && raw <= 128;
            ConcurrencyBox.BorderBrush = valid
                ? Avalonia.Media.Brushes.Transparent
                : Avalonia.Media.Brushes.Red;
            if (valid)
            {
                AppSettingsService.Current.MaxQueueSize = val;
                AppSettingsService.Save();
            }
            UpdateConcurrencyLabel();
            UpdateQueueCountLabel();
        }

        private void ConcurrencyUp_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (ConcurrencyBox == null) return;
            var val = GetConcurrencyValue();
            if (val < 128)
                ConcurrencyBox.Text = (val + 1).ToString();
            ValidateAndApplyConcurrency();
        }

        private void ConcurrencyDown_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (ConcurrencyBox == null) return;
            var val = GetConcurrencyValue();
            if (val > 1)
                ConcurrencyBox.Text = (val - 1).ToString();
            ValidateAndApplyConcurrency();
        }

        private void UpdateQueueCountLabel()
        {
            if (QueueCountLabel != null)
                QueueCountLabel.Text = $"队列: {_queueView.Count} 项";
            if (FileCountLabel != null)
                FileCountLabel.Text = $"总文件: {_queueView.Count}";
            if (QueueEmptyHint != null)
                QueueEmptyHint.IsVisible = _queueView.Count == 0;
        }

        /// <summary>更新进度显示：队列 N/M + 已用时间 + 剩余预估</summary>
        private void UpdateProgressDisplay()
        {
            // 队列进度
            var completed = _queueItems.Count(i => i.CompletedAt.HasValue || i.IsDeleted);
            var total = _queueItems.Count;
            if (QueueProgressLabel != null)
                QueueProgressLabel.Text = total > 0 ? $"队列: {completed} / {total}" : "队列: 0 / 0";

            // 已用时间：当前处理中任务
            var processing = _queueItems.FirstOrDefault(i => i.IsProcessing && i.StartedAt.HasValue);
            if (processing != null && ElapsedLabel != null)
            {
                var elapsed = DateTimeOffset.UtcNow - processing.StartedAt!.Value;
                ElapsedLabel.Text = elapsed.TotalMinutes >= 1
                    ? $"已用: {elapsed.TotalMinutes:F1}m"
                    : $"已用: {elapsed.TotalSeconds:F0}s";
            }
            else if (ElapsedLabel != null)
            {
                ElapsedLabel.Text = "";
            }

            // 刷新进行中队列项的实时耗时显示（DurationText 每秒更新）
            foreach (var qi in _queueItems)
            {
                if (qi.StartedAt.HasValue && !qi.CompletedAt.HasValue)
                    qi.RefreshDuration();
            }

            // 剩余预估：基于已完成任务的平均耗时
            if (QueueEtaLabel != null)
            {
                var finishedItems = _queueItems.Where(i => i.StartedAt.HasValue && i.CompletedAt.HasValue).ToList();
                if (finishedItems.Count > 0 && total > completed)
                {
                    var avgSec = finishedItems.Average(i => (i.CompletedAt!.Value - i.StartedAt!.Value).TotalSeconds);
                    var remaining = total - completed;
                    var etaSec = avgSec * remaining;
                    if (etaSec >= 3600)
                        QueueEtaLabel.Text = $"预计剩余: {etaSec / 3600:F1}h";
                    else if (etaSec >= 60)
                        QueueEtaLabel.Text = $"预计剩余: {etaSec / 60:F1}m";
                    else
                        QueueEtaLabel.Text = $"预计剩余: {etaSec:F0}s";
                }
                else
                {
                    QueueEtaLabel.Text = "";
                }
            }
        }

        private void UpdateConcurrencyLabel()
        {
            if (ConcurrencyLabel != null)
                ConcurrencyLabel.Text = $"(同时 {GetConcurrencyValue()} 个任务)";
        }

        private void FormatCombo_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            // 先收 popup：选择事件可能排在重建选项/日志刷新之后，显式关闭能保证
            // “鼠标按下选完”立刻收起，不再依赖后续 Dispatcher 批次。
            if (FormatCombo != null && FormatCombo.IsDropDownOpen)
                FormatCombo.IsDropDownOpen = false;

            // 普通格式切换中止尚未完成的预设编码器回放；预设自身改格式时由其末尾唯一刷新接管。
            if (!_applyingPresetFormat)
            {
                _pendingEncoderPreset = null;
                _pendingPresetMatrix = null;
            }

            // 同步重建段自带可重入触发点（见 _formatComboHandlerActive 注释）：嵌套那一次
            // 只负责把值落下，不再叠第二套“重建选项 + 异步刷新”。
            if (_formatComboHandlerActive) return;
            _formatComboHandlerActive = true;
            try
            {
                _formatRefreshGen++;
                UpdateOptionAvailability();
                // B1（CMX-2）：矩阵条目按新格式过滤（与 UpdateOptionAvailability 同理，格式变了
                // 都要按新格式重算；编码器列表的异步刷新收尾会再校准一次，见 Refill 方法注释）。
                RefillOutMatrixComboForFormat();
                // ⚠ 2026-09-20：**格式变化也要刷新「DNG 专属选项」的可见性** ——
                //   该面板要求「RAW 模式 **且** 输出格式 = dng」；模式没变但格式变了同样要重算
                //   （本 handler 原先只调 UpdateOptionAvailability()，**不**触发 UpdatePanels ⇒ 会漏刷）。
                if (DngOptionsPanel != null && ConversionModeCombo != null)
                    DngOptionsPanel.IsVisible = ConversionModeCombo.SelectedIndex == 2
                        && NormalizeFormat(FormatCombo?.SelectedItem as string) == "dng";
                if (!_applyingPresetFormat) _ = RefreshEncoderListAsync();
            }
            finally { _formatComboHandlerActive = false; }
        }

        // 静态图片模式格式列表
        private static readonly string[] StillFormats = { "JPEG", "PNG", "WebP", "AVIF", "JPEG XL", "TIFF" };
        // 动图模式格式列表
        private static readonly string[] AnimatedFormats = { "GIF", "WebP (动图)", "PNG (APNG)", "AVIF (动图)", "JPEG XL (动图)", "Telegram Sticker (WEBM)" };

        private static int ParseInt(string? text, int defaultValue, int min, int max)
        {
            if (string.IsNullOrWhiteSpace(text)) return defaultValue;
            if (int.TryParse(text, out var val))
                return Math.Clamp(val, min, max);
            return defaultValue;
        }

        private static int? ParseOptionalInt(string? text, int min, int max)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            if (int.TryParse(text, out var val))
                return Math.Clamp(val, min, max);
            return null;
        }

        private static double? ParseOptionalDouble(string? text, double min, double max)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            if (double.TryParse(text,
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var val))
                return Math.Clamp(val, min, max);
            return null;
        }

        /// <summary>
        /// 获取当前模式下的允许文件扩展名。
        /// 静态模式=启用图片扩展名; 动图模式=图片+视频; RAW 模式=RAW 相机文件。
        /// </summary>
        private string[] GetEnabledExtensionsForCurrentMode()
        {
            var mode = ConversionModeCombo?.SelectedIndex ?? 0;
            return mode switch
            {
                1 => AppSettingsService.Current.GetEnabledExtensionsIncludingVideo(),
                2 => RawService.RawExtensions.ToArray(),
                _ => AppSettingsService.Current.GetEnabledExtensions()
            };
        }

        private void ConversionMode_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (FormatCombo == null || ConversionModeCombo == null) return;

            var previousFormat = FormatCombo.SelectedItem as string ?? "";
            var mode = ConversionModeCombo.SelectedIndex;

            // 第 4 模式 = GainMap 合成：保留顶部工具栏，只替换下方内容区。
            // ⚠ 它**不参与**下面的格式列表重建/命令预览 —— 那套是「单输入 + 输出格式」的模型，
            //   而本模式的输出格式由面板自己的 GainMapFormatCombo 决定。
            if (mode == 3)
            {
                EnterGainMapMode();
                return;
            }
            if (_gainMapModeActive) LeaveGainMapModeCore();

            var isAnimated = mode == 1;
            var isRaw = mode == 2;
            var targetFormats = mode switch
            {
                1 => AnimatedFormats,
                2 => new[] { "DNG" },
                _ => StillFormats
            };

            // 动图模式：控制面板可见性
            if (AnimationPanel != null)
                AnimationPanel.IsVisible = isAnimated;
            // 视频时长控制仅在动图模式下显示
            if (AnimationDurationPanel != null)
                AnimationDurationPanel.IsVisible = isAnimated;
            // RAW 模式专属面板
            if (RawPanel != null)
                RawPanel.IsVisible = isRaw;
            // ⚠⚠ 2026-09-20：**DNG 输出专属选项**只在「RAW 模式 **且** 输出格式 = dng」时显示。
            //   原先它们直接放在 RawPanel 里 ⇒ 选「RAW → jpg/avif」时仍显示
            //   ⇒ 用户会以为压缩/布局/位深/高光设置生效，实际对非 DNG 输出**完全无效**
            //   ⇒ 正是「UI 与真实不符」。
            if (DngOptionsPanel != null)
                DngOptionsPanel.IsVisible = isRaw
                    && NormalizeFormat(FormatCombo?.SelectedItem as string) == "dng";
            // 静态图片/动图通用选项（编码器/质量/色度/位深/高级色彩/无损/.png后缀等）
            // RAW 模式整体隐藏 —— 2026-08-14 UI 审查修复:
            //   原实现逐个 IsEnabled=false 导致 RAW 面板下方残留灰色质量条/无损/高级选项,
            //   用户要求 RAW 面板为独立全新面板而非静态面板上禁用内容
            if (StillOptionsPanel != null)
                StillOptionsPanel.IsVisible = !isRaw && !(IsJpegFormat() && GetJpegEncoderChoice() == Models.JpegEncoderChoice.EntropyOnly);

            // 更新 FormatCombo 选项列表
            // ⚠ CS8602（2026-09-20）：FormatCombo 来自 FindControl，静态分析认为可能为 null
            var fmtItems = FormatCombo?.Items;
            fmtItems?.Clear();
            if (fmtItems != null)
                foreach (var f in targetFormats)
                    fmtItems.Add(f);

            // 尝试保留之前的选中项（如果在新列表中）
            var idx = Array.IndexOf(targetFormats, previousFormat);
            if (FormatCombo != null)   // ⚠ CS8602（2026-09-20）：FindControl 的结果静态分析认为可空
            {
                if (idx >= 0)
                {
                    FormatCombo.SelectedIndex = idx;
                }
                else
                {
                    FormatCombo.SelectedIndex = 0;
                    // 需要手动触发 SelectionChanged（列表重建后 SelectedIndex=0 可能不会自动触发）
                    UpdateOptionAvailability();
                    if (!_applyingPresetFormat) _ = RefreshEncoderListAsync();
                }
            }

            // RAW 模式下压缩/质量由 DNG 面板控制；静态面板已整体隐藏（见上方 StillOptionsPanel）
            // （原逐个 IsEnabled/IsVisible 处理已移除，2026-08-14）

            RegenerateCommand();
        }

        /// <summary>
        /// 当前是否「动图模式」（ConversionModeCombo 索引 1）。
        /// ⚠ P1-E 任务 C（2026-09-19）：动图参数（fps / 循环 / 缩放 / 时长）**只在动图模式下**
        /// 读取，判据的**单一真值**就是本方法 —— 三处 opts 构造（RegenerateCommand /
        /// AddSingleToQueue / BuildCommand_Click）一律调它，禁止各自内联索引比较。
        /// 为什么必须收口：非动图模式下 AnimationPanel 是 IsVisible=false（见
        /// <see cref="ConversionMode_SelectionChanged"/>），控件里的残留文本用户看不见、
        /// 却能改变命令（静态 WebP 带上 fps= 滤镜；静态 JXL 因 AnimationFps.HasValue 被换成
        /// libjxl_anim）—— 属本仓最忌讳的"看起来配置过"。
        /// </summary>
        private bool IsAnimationMode() => (ConversionModeCombo?.SelectedIndex ?? 0) == 1;

        /// <summary>DNG 压缩方式切换: 显示/隐藏 JXL 质量与高级面板</summary>
        private void DngCompression_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            var isJxl = DngCompressionCombo?.SelectedIndex == 1;
            if (DngJxlQualityPanel != null)
                DngJxlQualityPanel.IsVisible = isJxl;
            if (DngJxlAdvancedPanel != null)
                DngJxlAdvancedPanel.IsVisible = isJxl;
            RegenerateCommand();
        }

        private (int Generation, Models.PresetData Preset)? _pendingEncoderPreset;
        private (int Generation, string Format, string Token)? _pendingPresetMatrix;
        private bool _refillingOutputMatrix;

        private void EncoderSelectionChanged()
        {
            if (_refreshingEncoderList) return;
            // A user choice made while a preset encoder lookup is pending wins over that stale replay.
            if (!_applyingPresetFormat) _pendingEncoderPreset = null;
            RefreshEncoderDependentOptions();
        }

        private const string JpegEntropyLabel = "仅熵编码优化（无损，jpegtran）";
        private bool _refreshingJpegEncoderList;

        private bool IsJpegFormat()
            => NormalizeFormat(FormatCombo?.SelectedItem as string) is "jpg" or "jpeg";

        private Models.JpegEncoderChoice GetJpegEncoderChoice()
        {
            if (!IsJpegFormat()) return Models.JpegEncoderChoice.Ffmpeg;
            if (string.Equals(JpegEncoderCombo?.SelectedItem as string, JpegEntropyLabel, StringComparison.Ordinal))
                return Models.JpegEncoderChoice.EntropyOnly;
            return GetCurrentEncoderBackend() == EncoderBackend.Cjpegli
                ? Models.JpegEncoderChoice.Cjpegli
                : Models.JpegEncoderChoice.Ffmpeg;
        }

        private bool IsJpegEntropyOnlyActive()
            => IsJpegFormat() && GetJpegEncoderChoice() == Models.JpegEncoderChoice.EntropyOnly;

        private Models.JpegEntropyLevel GetJpegEntropyLevel()
            => JpegEntropyLevelCombo?.SelectedIndex == 1
                ? Models.JpegEntropyLevel.Aggressive
                : Models.JpegEntropyLevel.Basic;

        private void UpdateJpegEntropyLevelHint()
        {
            if (JpegEntropyModeHint == null) return;
            var aggressive = GetJpegEntropyLevel() == Models.JpegEntropyLevel.Aggressive;
            var hint = aggressive
                ? "激进档：在基础档上再清理重复 APP/COM、EOI 尾随数据与 Marker Fill Bytes；ICC 只做标准替换，不重排 ICC 内部。"
                : "基础档：Huffman 优化 + EXIF 缩略图清理 + 标准 ICC 归一；DCT 系数、量化表、采样、尺寸和像素不变。";
            JpegEntropyModeHint.Text = hint;
            if (JpegEntropyGainMapHint != null)
            {
                if (JpegEntropyGainMapCheck?.IsChecked == true)
                {
                    var carrier = GetJpegEntropyGainMapMetadata() switch
                    {
                        "xmp" => "传统 XMP（hdrgm）",
                        "both" => "ISO + XMP",
                        _ => "标准 ISO 21496-1（APP2）"
                    };
                    JpegEntropyGainMapHint.Text =
                        $"GainMap：主图与增益图分别重写 Huffman；重建 MPF 偏移，元数据输出 {carrier}。";
                }
                else
                {
                    JpegEntropyGainMapHint.Text =
                        "GainMap/MPF 关闭时保持 fail-closed 拒绝；打开后不重新编码主图或增益图像素。";
                }
            }
        }

        private bool GetJpegEntropyGainMap()
            => JpegEntropyGainMapCheck?.IsChecked == true;

        private string GetJpegEntropyGainMapMetadata()
            => JpegEntropyGainMapMetadataCombo?.SelectedIndex switch
            {
                1 => "xmp",
                2 => "both",
                _ => "iso"
            };

        private void JpegEncoderSelectionChanged()
        {
            if (_refreshingJpegEncoderList) return;
            var choice = GetJpegEncoderChoice();
            if (choice != Models.JpegEncoderChoice.EntropyOnly)
            {
                // JPEG 下拉里的普通项与全局 EncoderCombo 是同一批显示串；同步过去，
                // 后端/编码器名仍由既有 GetCurrentEncoderBackend/GetCurrentEncoderName 单一读取。
                var item = JpegEncoderCombo?.SelectedItem as string;
                if (item != null && EncoderCombo != null)
                {
                    var idx = EncoderCombo.Items?.IndexOf(item) ?? -1;
                    if (idx >= 0 && EncoderCombo.SelectedIndex != idx)
                        EncoderCombo.SelectedIndex = idx;
                }
            }
            RefreshEncoderDependentOptions();
        }

        private void UpdateJpegEntropySourceText()
        {
            if (JpegEntropySourceText == null) return;
            if (string.IsNullOrWhiteSpace(_inputPath) || !File.Exists(_inputPath))
            {
                JpegEntropySourceText.Text = "源：未选择输入文件";
                return;
            }
            try
            {
                var info = JpegEntropyService.Inspect(_inputPath, GetJpegEntropyGainMap());
                JpegEntropySourceText.Text = "源：" + info.ShortSummary
                    + (info.Supported ? "" : "  ⚠ " + info.UnsupportedReason);
            }
            catch (Exception ex)
            {
                JpegEntropySourceText.Text = "源：读取失败 — " + ex.Message;
            }
        }

        private async Task JpegEntropyReplaceSourceCheckChangedAsync()
        {
            if (_suppressReplaceSourceCheck || JpegEntropyReplaceSourceCheck == null)
                return;

            if (JpegEntropyReplaceSourceCheck.IsChecked != true)
            {
                ApplyReplaceSourceUiState(false);
                return;
            }

            if (!IsJpegEntropyOnlyActive())
            {
                ApplyReplaceSourceUiState(false);
                return;
            }

            if (_replaceSourceDialogOpen)
                return;

            // 免责声明确认前不能把复选框留在选中态：先回退，确认成功后再由 Apply 置回。
            _suppressReplaceSourceCheck = true;
            try { JpegEntropyReplaceSourceCheck.IsChecked = false; }
            finally { _suppressReplaceSourceCheck = false; }

            _replaceSourceDialogOpen = true;
            try
            {
                var confirmed = await new ReplaceSourceDisclaimerWindow().ShowDialog<bool>(this);
                ApplyReplaceSourceUiState(confirmed);
                RegenerateCommand();
            }
            catch (Exception ex)
            {
                ApplyReplaceSourceUiState(false);
                UiLogService.Info($"替换源文件免责声明失败: {ex.Message}\n");
            }
            finally
            {
                _replaceSourceDialogOpen = false;
            }
        }

        private void ApplyReplaceSourceUiState(bool enabled)
        {
            _replaceSourceEnabled = enabled;

            if (JpegEntropyReplaceSourceCheck != null)
            {
                _suppressReplaceSourceCheck = true;
                try { JpegEntropyReplaceSourceCheck.IsChecked = enabled; }
                finally { _suppressReplaceSourceCheck = false; }
            }

            if (OutputDirBox != null)
                OutputDirBox.IsEnabled = !enabled;
            if (BrowseOutputDirButton != null)
                BrowseOutputDirButton.IsEnabled = !enabled;
            if (PreserveInputStructure != null)
                PreserveInputStructure.IsEnabled = !enabled;
            if (JpegEntropyReplaceSourceHint != null)
                JpegEntropyReplaceSourceHint.IsVisible = enabled;
        }

        private void ResetReplaceSourceMode()
        {
            ApplyReplaceSourceUiState(false);
        }

        private void RefreshJpegEncoderList(IReadOnlyList<EncoderInfo> encoders)
        {
            if (JpegEncoderCombo == null) return;
            var keep = JpegEncoderCombo.SelectedItem as string;
            var global = EncoderCombo?.SelectedItem as string;
            _refreshingJpegEncoderList = true;
            try
            {
                JpegEncoderCombo.Items!.Clear();
                foreach (var enc in encoders)
                    JpegEncoderCombo.Items.Add(enc.ToString());
                JpegEntropyService.Detect();
                if (JpegEntropyService.IsAvailable)
                    JpegEncoderCombo.Items.Add(JpegEntropyLabel);

                var idx = keep != null ? JpegEncoderCombo.Items.IndexOf(keep) : -1;
                if (idx < 0 && global != null) idx = JpegEncoderCombo.Items.IndexOf(global);
                JpegEncoderCombo.SelectedIndex = idx >= 0 ? idx : (JpegEncoderCombo.Items.Count > 0 ? 0 : -1);
                JpegEncoderCombo.IsEnabled = JpegEncoderCombo.Items.Count > 0;
            }
            finally { _refreshingJpegEncoderList = false; }
        }

        private void RefreshEncoderDependentOptions()
        {
            var format = NormalizeFormat(FormatCombo?.SelectedItem as string);
            UpdateThreadAvailabilityForFormat(format);
            UpdateCodecPanelVisibility(format);
            UpdateAvifEncoderPanel();
            UpdateChromaBitDepthOptions();
            UpdateGpuEncoderWarning();
            // B1（CMX-2）：后端可能换出口（mjpeg↔cjpegli / libjxl↔cjxl）⇒ 重过滤矩阵条目。
            RefillOutMatrixComboForFormat();
            RegenerateCommand();
        }

        private async Task RefreshEncoderListAsync()
        {
            if (EncoderCombo == null || FormatCombo == null) return;

            // 同代也只提交最后发起的一轮：后台检测收尾可能与格式/预设刷新重叠。
            // 格式代保护跨格式结果，请求序号保护同代晚到结果。
            var generation = _formatRefreshGen;
            var request = ++_encoderRefreshRequest;
            var fmt1 = NormalizeFormat(FormatCombo.SelectedItem as string);
            var isAnimMode = ConversionModeCombo?.SelectedIndex == 1;

            var encoders = await EncoderDetectionService.GetEncodersForFormatAsync(fmt1);

            // 旧代刷新可能在 await 期间被用户的新格式选择超过；同代中较旧请求也会被后发请求淘汰。
            // 不把过期结果写回控件，避免旧 keepEncoder / 后端联动覆盖新预设状态。
            if (generation != _formatRefreshGen || request != _encoderRefreshRequest) return;

            // 可用性诚实原则：只向用户提供「当前环境真能兑现」的编码器，过滤掉不可用项
            // （如无对应 GPU 硬件的 nvenc/qsv、未检测到的外部工具），避免用户选中后运行时才失败
            // 或被静默回退到别的编码器 → 造成「实际编码器 ≠ 用户所选」。
            encoders = encoders.Where(e => e.IsAvailable).ToList();

            // 动图 JXL：cjxl 不支持动画，从编码器列表中移除
            if (isAnimMode && fmt1 == "jxl")
                encoders = encoders.Where(e => e.Backend != EncoderBackend.Cjxl).ToList();

            // 用户当前所选（必须在 Clear 之前取，Clear 之后 SelectedItem 就没了）
            var keepEncoder = EncoderCombo.SelectedItem as string;
            _refreshingEncoderList = true;
            try
            {
                EncoderCombo.Items!.Clear();
                if (encoders.Count > 0)
                {
                    foreach (var enc in encoders)
                    {
                        EncoderCombo.Items.Add(enc.ToString());
                    }

                    // 尝试选中默认编码器（P2：消费刚枚举的列表，avif 的 svt/aom 判断不再依赖全局缓存时序）
                    var defaultEnc = EncoderDetectionService.GetDefaultEncoder(fmt1, encoders);
                    var idx = encoders.FindIndex(e => e.Name.Equals(defaultEnc, StringComparison.OrdinalIgnoreCase));
                    // 格式没变时保留有效的用户选择；不在新列表中的项回落为该格式默认编码器。
                    int keepIdx = keepEncoder == null ? -1 : encoders.FindIndex(e => e.ToString() == keepEncoder);
                    EncoderCombo.SelectedIndex = keepIdx >= 0 ? keepIdx : (idx >= 0 ? idx : 0);
                    EncoderCombo.IsEnabled = true;
                }
                else
                {
                    EncoderCombo.Items.Add("(未检测到可用编码器)");
                    EncoderCombo.SelectedIndex = 0;
                    EncoderCombo.IsEnabled = false;
                }
            }
            finally { _refreshingEncoderList = false; }

            // Items.Clear / selection during refill can transiently look like a backend switch.
            // Re-run the dependent UI update once, after the final encoder selection, preserving
            // a still-compatible output-matrix selection rather than resetting it mid-refill.
            RefreshJpegEncoderList(encoders);
            RefreshEncoderDependentOptions();
            if (_pendingEncoderPreset is { } pending && pending.Generation == generation)
            {
                _pendingEncoderPreset = null;
                ApplyPresetEncoderMatrix(pending.Preset);
                RegenerateCommand();
                if (_simpleModeActive && ReferenceEquals(_simpleActivePreset?.Data, pending.Preset))
                {
                    _simpleAppliedSig = SimpleCoreSignature();
                    UpdateSimpleCurrentStateLabel();
                }
            }
        }

        private void ApplyPresetEncoderMatrix(Models.PresetData preset)
        {
            // 新一次用户回放只报告本次回放；旧的未确认提示不穿越到另一份预设。
            _chromaResetPending = false;
            _bitDepthResetPending = false;
            _colorSpaceResetPending = false;
            if (EncoderCombo?.Items is { } items)
            {
                int exact = -1, fallback = -1;
                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i] is not string label) continue;
                    if (!string.IsNullOrWhiteSpace(preset.EncoderName)
                        && (string.Equals(label, preset.EncoderName, StringComparison.OrdinalIgnoreCase)
                            || string.Equals(EncoderInfo.ParseEncoderName(label), preset.EncoderName, StringComparison.OrdinalIgnoreCase)))
                    { exact = i; break; }
                    if (fallback < 0 && string.Equals(EncoderInfo.ParseBackend(label).ToString(), preset.EncoderBackend,
                            StringComparison.OrdinalIgnoreCase)) fallback = i;
                }
                bool keepBackendSelection = string.IsNullOrWhiteSpace(preset.EncoderName)
                    && EncoderCombo.SelectedItem is string selected
                    && string.Equals(EncoderInfo.ParseBackend(selected).ToString(), preset.EncoderBackend,
                        StringComparison.OrdinalIgnoreCase);
                if (exact >= 0) EncoderCombo.SelectedIndex = exact;
                else if (fallback >= 0 && !keepBackendSelection) EncoderCombo.SelectedIndex = fallback;
            }
            SyncJpegEncoderComboToPreset(preset);
            // Chroma and AVIF bit depth depend on the final concrete encoder. The earlier
            // preset writes may have missed values filtered out by the previous encoder.
            UpdateChromaBitDepthOptions();
            SetComboByValue(ChromaCombo, preset.Chroma);
            SetComboByValue(BitDepthCombo, preset.BitDepth);
            // R5：显式位深若不在最终编码器候选集中，SetComboByValue 只会找不到项而停在 auto。
            // 这是能力重置，必须像格式切换一样点名；不能让“值没写进去”变成无提示的静默降级。
            if (BitDepthCombo != null && !string.IsNullOrWhiteSpace(preset.BitDepth)
                && !preset.BitDepth.Equals("auto", StringComparison.OrdinalIgnoreCase)
                && !BitDepthCombo.Items.OfType<string>().Contains(preset.BitDepth, StringComparer.OrdinalIgnoreCase))
            {
                BitDepthCombo.SelectedIndex = 0;
                _bitDepthResetPending = true;
                UiLogService.Info("[preset] bit depth '" + preset.BitDepth + "' is unavailable on encoder '"
                    + GetCurrentEncoderName() + "'; reset to auto");
            }
            RefillOutMatrixComboForFormat();
            SetOutMatrixCombo(preset.ColorOutMatrix);
            // G5（2026-11-24）：色度先于输出矩阵回放；矩阵索引不变（如 rgb→rgb）时 SelectionChanged 不触发，
            // 色度会以预设值留在置灰下拉里 ⇒ 回放收尾显式再套用一次 rgb 锁（幂等）。
            ApplyRgbMatrixChromaLock();
            UpdateColorOptionResetHint(null, null, null);
        }

        private void SyncJpegEncoderComboToPreset(Models.PresetData preset)
        {
            if (JpegEntropyIccCheck != null && preset.JpegEntropyIccOptimize.HasValue)
                JpegEntropyIccCheck.IsChecked = preset.JpegEntropyIccOptimize.Value;
            if (JpegEntropyLevelCombo != null)
            {
                // 旧预设没有该键（null）⇒ 回到基础档，不能沿用上一个预设留下的激进档。
                JpegEntropyLevelCombo.SelectedIndex =
                    string.Equals(preset.JpegEntropyLevel, nameof(Models.JpegEntropyLevel.Aggressive),
                        StringComparison.OrdinalIgnoreCase)
                        ? 1
                        : 0;
            }
            if (JpegEntropyGainMapCheck != null)
                JpegEntropyGainMapCheck.IsChecked = preset.JpegEntropyGainMap ?? false;
            if (JpegEntropyGainMapMetadataCombo != null)
            {
                var mode = (preset.JpegEntropyGainMapMetadata ?? GainMapEncoder.GainMapMetadataDefault)
                    .Trim().ToLowerInvariant();
                JpegEntropyGainMapMetadataCombo.SelectedIndex = mode switch
                {
                    "xmp" => 1,
                    "both" => 2,
                    _ => 0
                };
            }
            if (JpegEncoderCombo == null || JpegEncoderCombo.Items.Count == 0) return;
            var want = preset.JpegEncoder;
            if (string.Equals(want, nameof(Models.JpegEncoderChoice.EntropyOnly), StringComparison.OrdinalIgnoreCase))
            {
                var idx = JpegEncoderCombo.Items.IndexOf(JpegEntropyLabel);
                if (idx >= 0) JpegEncoderCombo.SelectedIndex = idx;
                return;
            }

            var global = EncoderCombo?.SelectedItem as string;
            if (string.Equals(want, nameof(Models.JpegEncoderChoice.Cjpegli), StringComparison.OrdinalIgnoreCase))
            {
                for (var i = 0; i < JpegEncoderCombo.Items.Count; i++)
                {
                    if (JpegEncoderCombo.Items[i] is string label &&
                        EncoderInfo.ParseBackend(label) == EncoderBackend.Cjpegli)
                    {
                        JpegEncoderCombo.SelectedIndex = i;
                        return;
                    }
                }
            }

            if (global != null)
            {
                var idx = JpegEncoderCombo.Items.IndexOf(global);
                if (idx >= 0) JpegEncoderCombo.SelectedIndex = idx;
            }
        }

        /// <summary>
        /// 获取当前选中的编码器后端类型
        /// </summary>
        /// <summary>用户是否手动指定了色彩空间（简单模式 ColorSpace 或高级模式精确参数）</summary>
        private bool IsColorManuallySpecified()
        {
            // 简单模式: ColorSpace != auto
            var cs = ColorSpaceCombo?.SelectedItem as string;
            if (!string.IsNullOrWhiteSpace(cs)
                && !cs.Equals("auto", StringComparison.OrdinalIgnoreCase))
                return true;
            // 高级模式: 勾选且**精确参数**非 auto
            // ⚠ 2026-10-04：`auto`（首项，= 不指定）**不算**"手动指定" —— 否则勾选后即便没动下拉
            //   也会被当成"用户指定了色彩"，正是"勾选/不勾选不应有策略差别"要消除的形状。
            if (UseAdvancedColor?.IsChecked == true
                && AutoToNull(ColorPrimariesCombo?.SelectedItem as string) != null)
                return true;
            return false;
        }

        private EncoderBackend GetCurrentEncoderBackend()
        {
            var encStr = EncoderCombo?.SelectedItem as string ?? "";
            return EncoderInfo.ParseBackend(encStr);
        }

        /// <summary>
        /// 获取当前选中的编码器名称（FFmpeg 编码器名或外部工具标识）
        /// </summary>
        private string GetCurrentEncoderName()
        {
            var encStr = EncoderCombo?.SelectedItem as string ?? "";
            return EncoderInfo.ParseEncoderName(encStr);
        }

        /// <summary>
        /// 将 UI 显示名称映射为内部小写格式名。
        /// "JPEG"→"jpg", "JPEG LI"→"jpg"（JPEG LI 现已整合为 JPEG 编码器选项）, "JPEG XL"→"jxl", 其他→小写
        /// </summary>
        private static string NormalizeFormat(string? displayName)
        {
            if (string.IsNullOrWhiteSpace(displayName)) return "jpeg";
            return displayName.Trim() switch
            {
                "JPEG" => "jpg",
                "JPEG LI" => "jpg",  // 已整合到 JPEG 格式的 cjpegli 编码器选项中
                "JPEG XL" => "jxl",
                "JPEG XL (动图)" => "jxl",
                "PNG" => "png",
                "PNG (APNG)" => "apng",
                "WebP" => "webp",
                "WebP (动图)" => "webp",
                "AVIF" => "avif",
                "AVIF (动图)" => "avif",
                "TIFF" => "tiff",
                "JPEG XR" => "jxr",
                "GIF" => "gif",
                "Telegram Sticker (WEBM)" => "webm",  // Telegram video sticker: WEBM/VP9
                _ => displayName.Trim().ToLower()
            };
        }

        private void UpdateOptionAvailability()
        {
            if (FormatCombo == null) return;
            // G8：在能力表重建控件前拍下旧选择；只有「非 auto → auto」才属于需要点名的能力重置。
            var previousChroma = ChromaCombo?.SelectedItem as string;
            var previousBitDepth = BitDepthCombo?.SelectedItem as string;
            var previousColorSpace = ColorSpaceCombo?.SelectedItem as string;
            var fmt3 = NormalizeFormat(FormatCombo.SelectedItem as string);
            _currentCapabilities = FormatCapabilitiesService.GetCapabilities(fmt3);

            // 批量更新期间抑制 RegenerateCommand，避免冗余调用导致 UI 卡顿
            _suppressCommandRegen = true;
            try
            {

            if (_currentCapabilities != null)
            {
                if (QualitySlider != null)
                {
                    QualitySlider.IsEnabled = _currentCapabilities.SupportsQuality;
                    if (QualityBox != null) QualityBox.IsEnabled = _currentCapabilities.SupportsQuality;
                    if (_currentCapabilities.SupportsQuality)
                    {
                        // 切换到该格式的视觉无损默认值
                        QualitySlider.Value = Models.FfmpegOptions.GetDefaultQuality(fmt3);
                    }
                }
                if (ChromaCombo != null) ChromaCombo.IsEnabled = _currentCapabilities.SupportsChroma;
                if (BitDepthCombo != null)
                {
                    // 所有格式均可选 auto，因此始终启用
                    BitDepthCombo.IsEnabled = true;
                    // 动态更新位深选项：始终首位为 auto
                    var prevBitDepth = BitDepthCombo.SelectedItem as string; BitDepthCombo.Items!.Clear();   // 2026-11-23 G8：先记住旧选择，重建后仅在新格式仍允许时保留
                    BitDepthCombo.Items.Add("auto");
                    foreach (var bd in _currentCapabilities.SupportedBitDepths)
                    {
                        var s = bd.ToString();
                        if (!BitDepthCombo.Items.Contains(s))
                            BitDepthCombo.Items.Add(s);
                    }
                    if (BitDepthCombo.Items.Count > 0) { var keepBd = prevBitDepth != null ? BitDepthCombo.Items.IndexOf(prevBitDepth) : -1; BitDepthCombo.SelectedIndex = keepBd > 0 ? keepBd : 0; }   // G8：旧值在新格式列表内才保留，否则回 auto
                }
                // ⚠ 2026-09-22：**必须与 `UpdateExifToolPanelState()` 同一表达式**（`&& ExifToolService.IsAvailable`）——
                //   否则本处会把那边的 exiftool 条件**覆盖**掉，导致「缺 exiftool 仍可选『删除全部』」的旧缺陷复活。
                if (MetadataModeCombo != null)
                    MetadataModeCombo.IsEnabled = _currentCapabilities.SupportsMetadata && ExifToolService.IsAvailable;
                if (LosslessCheck != null)
                {
                    if (fmt3 is "png" or "tiff" or "apng")
                    {
                        // PNG/TIFF/APNG 纯无损格式，强制勾选且锁定
                        LosslessCheck.IsEnabled = false;
                        LosslessCheck.IsChecked = true;
                        // 质量锁定 100%，滑块和输入框均禁用
                        if (QualitySlider != null)
                        {
                            QualitySlider.Value = 100;
                            QualitySlider.IsEnabled = false;
                        }
                        if (QualityBox != null)
                        {
                            QualityBox.Text = Models.FfmpegOptions.FormatQualityForDisplay(fmt3, 100, GetCurrentEncoderBackend());
                            QualityBox.IsEnabled = false;
                        }
                    }
                    else
                    {
                        LosslessCheck.IsEnabled = _currentCapabilities.SupportsLossless;
                        if (!_currentCapabilities.SupportsLossless)
                            LosslessCheck.IsChecked = false;
                    }
                }

                if (ColorSpaceCombo != null)
                {
                    // Clear/Add 会逐项触发 SelectionChanged；若旧选择是 HDR，会在这里
                    // 嵌套发起同步 ffprobe。重建期间抑制事件，重建完成后再显式选 auto，
                    // 让 handler 只跑一次（auto 分支不做探测）。
                    var prevSuppress = _suppressOptionEvents;
                    var prevColorSpace = ColorSpaceCombo.SelectedItem as string;   // 2026-11-23 G8: remember, keep only if the new format still offers it
                    _suppressOptionEvents = true;
                    try
                    {
                        ColorSpaceCombo.Items!.Clear();
                        ColorSpaceCombo.Items.Add("auto");
                        ColorSpaceCombo.Items.Add("sRGB");
                        ColorSpaceCombo.Items.Add("BT.709");
                        // Display P3: 广色域 SDR (Apple 生态标准), 所有格式均支持 (ICC/CICP)
                        ColorSpaceCombo.Items.Add("Display P3");
                        // SupportedColorSpaces 的 BT.2020 只证明能交付 BT.2020 色域，不等于能写原生 PQ/HLG。
                        // JPEG 的 HDR 只能由 GainMap 承载；mjpeg 普通出口不得继承 AVIF 的原生 HDR 目标。
                        var hasHdr = fmt3 != "jpg" && _currentCapabilities.SupportedColorSpaces.Contains("BT.2020");
                        // JPEG 的 HDR 由 GainMap 承载，不是原生 PQ/HLG 目标；不再因为勾选 GainMap
                        // 就向 JPEG 注入 BT.2020 PQ/HLG 目标项（AVIF/JXL 的原生 HDR 由能力表决定）。
                        if (hasHdr)
                        {
                            // P3 PQ: P3 色域 + PQ 曲线 (HDR 场景)
                            ColorSpaceCombo.Items.Add("P3 PQ");
                            ColorSpaceCombo.Items.Add("BT.2020 PQ");
                            ColorSpaceCombo.Items.Add("BT.2020 HLG");
                        }
                        ColorSpaceCombo.IsEnabled = _currentCapabilities.SupportedColorSpaces.Count > 0;
                    }
                    finally
                    {
                        _suppressOptionEvents = prevSuppress;
                    }
                    if (ColorSpaceCombo.Items.Count > 0)
                    {
                        // G8: keep a previous choice the new format still allows (index>0 = not auto); otherwise reset to auto.
                        var keepCs = prevColorSpace != null ? ColorSpaceCombo.Items.IndexOf(prevColorSpace) : -1;
                        ColorSpaceCombo.SelectedIndex = keepCs > 0 ? keepCs : 0;
                    }

                    // 更新 CICP 格式兼容性提示
                    UpdateCicpHint();
                }

                // TV/PC 范围: 仅 YUV 输出格式支持（AVIF）；不支持的格式整组隐藏（2026-08-16）
                var colorRangeSupported = _currentCapabilities.SupportsColorRange;
                if (ColorRangeCombo != null) ColorRangeCombo.IsVisible = colorRangeSupported;
                if (ColorRangeLabel != null) ColorRangeLabel.IsVisible = colorRangeSupported;
                if (!colorRangeSupported && ColorRangeCombo != null && ColorRangeCombo.SelectedIndex != 0)
                {
                    // 切换到不支持范围的格式时回到 auto，避免残留无效选择
                    ColorRangeCombo.SelectedIndex = 0;
                }

                // JPEG 专用：自生成 ICC 版本下拉（v4.4 推荐 / v2.0 最大兼容）。
                // 判定用**输出**格式 NormalizeFormat=="jpg"（勿复用 IsJpegInput——那是输入扩展名判定）；
                // 只影响自生成命名 ICC；源图自带 ICC 会先按实测色度/TRC 重写为等价 v4.4.0，
                // 再按携带策略写入（无法无损重建的旧版 profile 不携带）；能命名 H.273 空间的
                // 标准 profile 还在 ICC 内额外写 cicp tag。切走 JPEG 归 index 0（v4 默认），
                // 避免残留无效选择；非 JPEG 出口后端本就归一回 v4.4（IsJpegLikeFormat 闸）。
                var iccVerSupported = NormalizeFormat(FormatCombo.SelectedItem as string) == "jpg";
                if (IccVersionLabel != null) IccVersionLabel.IsVisible = iccVerSupported;
                if (IccVersionCombo != null) IccVersionCombo.IsVisible = iccVerSupported;
                if (!iccVerSupported && IccVersionCombo != null && IccVersionCombo.SelectedIndex != 0)
                    IccVersionCombo.SelectedIndex = 0;
            }
            else
            {
                if (QualitySlider != null) QualitySlider.IsEnabled = true;
                if (QualityBox != null) QualityBox.IsEnabled = true;
                if (ChromaCombo != null) ChromaCombo.IsEnabled = true;
                if (BitDepthCombo != null) BitDepthCombo.IsEnabled = true;
                if (LosslessCheck != null) LosslessCheck.IsEnabled = true;
                if (ColorSpaceCombo != null) ColorSpaceCombo.IsEnabled = true;
            }

            UpdateCodecPanelVisibility(fmt3);
            UpdateThreadAvailabilityForFormat(fmt3);
            }
            finally
            {
                _suppressCommandRegen = false;
            }
            UpdateChromaBitDepthOptions(deferResetHint: true);
            UpdateColorOptionResetHint(previousChroma, previousBitDepth, previousColorSpace);
            RegenerateCommand();
        }

        /// <summary>
        /// 按当前编码器调整色度/位深下拉的可用选项（2026-08-16 实测驱动）：
        /// - libsvtav1 / av1_qsv / av1_amf 仅支持 4:2:0、8/10-bit（ffmpeg 实测 pix_fmts）
        /// - libwebp 仅支持 4:2:0（yuv420p/yuva420p/bgra）
        /// - libaom-av1 / av1_nvenc 支持 4:4:4/4:2:2/4:2:0、8/10/12-bit
        /// 保留用户当前选择；不可用的选择自动回退 auto。
        /// </summary>
        private void UpdateChromaBitDepthOptions(bool deferResetHint = false)
        {
            _rebuildingChromaBitDepthOptions = true;
            try
            {
            var previousChroma = ChromaCombo?.SelectedItem as string;
            var previousBitDepth = BitDepthCombo?.SelectedItem as string;
            var fmt = NormalizeFormat(FormatCombo?.SelectedItem as string);
            // ⚠ P1-F 缺陷 1（显示侧）：这里原先读 **EncoderCombo 的显示串**（含硬件编码器的图标前缀
            //   "⚡ "）⇒ `StartsWith("av1_nvenc")` 对 "⚡ av1_nvenc — …" 恒假 ⇒ 按编码器过滤
            //   色度/位深选项的那几支永远不生效（av1_nvenc 会拿到 libaom 的选项集）。
            //   改用 GetCurrentEncoderName()（= EncoderInfo.ParseEncoderName，已剥图标）。
            var enc = GetCurrentEncoderName();
            var isSvt = enc.StartsWith("libsvt", StringComparison.OrdinalIgnoreCase);
            var isQsv = enc.StartsWith("av1_qsv", StringComparison.OrdinalIgnoreCase);
            var isAmf = enc.StartsWith("av1_amf", StringComparison.OrdinalIgnoreCase);

            // ── 色度子采样 ──
            if (ChromaCombo != null)
            {
                var only420 = fmt == "webp" || (fmt == "avif" && (isSvt || isQsv || isAmf));
                var cur = ChromaCombo.SelectedItem as string;
                ChromaCombo.Items.Clear();
                ChromaCombo.Items.Add("auto");
                if (!only420)
                {
                    ChromaCombo.Items.Add("4:4:4");
                    ChromaCombo.Items.Add("4:2:2");
                }
                ChromaCombo.Items.Add("4:2:0");
                if (cur != null && ChromaCombo.Items.Contains(cur))
                    ChromaCombo.SelectedIndex = ChromaCombo.Items.IndexOf(cur);
                else
                    ChromaCombo.SelectedIndex = 0; // auto
            }

            // ── 位深（仅 AVIF 需要按编码器过滤；其他格式由 UpdateOptionAvailability 的 SupportedBitDepths 控制）──
            if (BitDepthCombo != null && fmt == "avif")
            {
                var cur = BitDepthCombo.SelectedItem as string;
                // 上限与**钳制实际用的那一条规则**同源（任务 #36）：这里原先自带一份
                // `(isLibaom || isNvenc) ? 12 : 10`，且**不含**"编码器留空"这一支 ⇒
                // 留空时下拉只给到 10，而命令里不写 -c:v ⇒ 实跑 libaom-av1、能出 12bit。
                var maxBd = Services.ColorMapping.ImageEncoderArgs.AvifMaxBitDepthForEncoder(enc);
                // 16-bit AVIF：avifenc --depth 12,4 是唯一出口（avifenc 可用且编码器为默认/libaom）。
                // 其余编码器（libsvt/nvenc/qsv/amf/vaapi）没有 Sample Transform 出口，且上限表为 10（libaom 为 12）⇒ 只到 10。
                if (Services.ColorMapping.ImageEncoderArgs.CanUseAvif16(enc)
                    && !string.IsNullOrWhiteSpace(Services.PlatformServices.ResolveAvifencPath()))
                    maxBd = 16;
                BitDepthCombo.Items.Clear();
                BitDepthCombo.Items.Add("auto");
                for (int bd = 8; bd <= maxBd; bd += 2)
                {
                    if (bd == 14) continue;   // AVIF/AV1 没有 14-bit 档（8/10/12 + sato 16）
                    BitDepthCombo.Items.Add(bd.ToString());
                }
                if (cur != null && BitDepthCombo.Items.Contains(cur))
                    BitDepthCombo.SelectedIndex = BitDepthCombo.Items.IndexOf(cur);
                else
                    BitDepthCombo.SelectedIndex = 0; // auto
            }

            ApplyRgbMatrixChromaLock();
            if (!deferResetHint)
                UpdateColorOptionResetHint(previousChroma, previousBitDepth, previousColorSpace: null);
            }
            finally
            {
                _rebuildingChromaBitDepthOptions = false;
            }
        }

        // G8（2026-11-24）：能力收窄造成重置时必须点名，不允许只把下拉悄悄拨回 auto。
        private static bool ResetToAuto(string? previous, string? current) =>
            !string.IsNullOrWhiteSpace(previous)
            && !string.Equals(previous, "auto", StringComparison.OrdinalIgnoreCase)
            && string.Equals(current, "auto", StringComparison.OrdinalIgnoreCase);

        private static bool IsExplicitOption(string? value) =>
            !string.IsNullOrWhiteSpace(value) && !string.Equals(value, "auto", StringComparison.OrdinalIgnoreCase);

        private void UpdateColorOptionResetHint(string? previousChroma, string? previousBitDepth, string? previousColorSpace)
        {
            if (ColorOptionResetHint == null) return;
            // auto→auto 常见于异步编码器刷新，不代表用户确认了之前的重置；不得借此擦掉已有提示。
            // 非 auto→非 auto 才是“合法显式值被保留”，此时清除对应提示。
            if (IsExplicitOption(previousChroma))
                _chromaResetPending = ResetToAuto(previousChroma, ChromaCombo?.SelectedItem as string);
            if (IsExplicitOption(previousBitDepth))
                _bitDepthResetPending = ResetToAuto(previousBitDepth, BitDepthCombo?.SelectedItem as string);
            if (IsExplicitOption(previousColorSpace))
                _colorSpaceResetPending = ResetToAuto(previousColorSpace, ColorSpaceCombo?.SelectedItem as string);

            var resetLabels = new List<string>(3);
            if (_chromaResetPending)
                resetLabels.Add(Services.LocalizationService.Instance["chroma.subsampling"]);
            if (_bitDepthResetPending)
                resetLabels.Add(Services.LocalizationService.Instance["bit.depth"]);
            if (_colorSpaceResetPending)
                resetLabels.Add(Services.LocalizationService.Instance["color.space.quick"]);

            if (resetLabels.Count == 0)
            {
                ColorOptionResetHint.Text = "";
                ColorOptionResetHint.IsVisible = false;
                ToolTip.SetTip(ColorOptionResetHint, null);
                return;
            }
            var hint = string.Format(Services.LocalizationService.Instance["color.option.reset"],
                string.Join(", ", resetLabels.Distinct()));
            ColorOptionResetHint.Text = hint;
            ColorOptionResetHint.IsVisible = true;
            ToolTip.SetTip(ColorOptionResetHint, hint);
        }

        // G2（2026-11-24）：AVIF + 输出矩阵 rgb（AV1 identity）只能由 gbrp 承载，命令构建层会钉 gbrp 并
        // 跳过 YUV 色度重写（FfmpegCommandBuilder rgbPinWanted 分支）⇒ 此时色度下拉不起作用，
        // 放任可选会出现「选了 4:2:0 却被静默忽略」。这里置灰并回 auto；离开 rgb 时只解除自己加的锁
        // （避免覆盖 UpdateOptionAvailability 按格式能力设定的 IsEnabled）。位深在 rgb 下仍生效
        // （gbrp / gbrp10le / gbrp12le），故不锁。提示文案用英文，避免 CsUi 中文字面量基线。
        private bool _chromaLockedByRgbMatrix;

        private void ApplyRgbMatrixChromaLock()
        {
            if (ChromaCombo == null) return;
            var fmt = NormalizeFormat(FormatCombo?.SelectedItem as string);
            var tok = MapOutMatrixValue(OutputMatrixCombo?.SelectedItem as string);
            bool rgbLock = fmt == "avif" && tok == "rgb";
            if (rgbLock)
            {
                if (ChromaCombo.SelectedIndex != 0) ChromaCombo.SelectedIndex = 0; // auto
                ChromaCombo.IsEnabled = false;
                _chromaLockedByRgbMatrix = true;
                ToolTip.SetTip(ChromaCombo,
                    "Locked: output matrix rgb (AV1 identity) is carried as gbrp 4:4:4; chroma subsampling does not apply.");
            }
            else if (_chromaLockedByRgbMatrix)
            {
                ChromaCombo.IsEnabled = _currentCapabilities?.SupportsChroma ?? true;
                _chromaLockedByRgbMatrix = false;
                ToolTip.SetTip(ChromaCombo, null);
            }
        }

        /// <summary>
        /// 根据当前编码器后端更新线程控件的可用性。
        /// cjpegli 不支持多线程，强制锁定为单线程。
        /// </summary>
        private void UpdateThreadAvailabilityForFormat(string fmt)
        {
            var backend = GetCurrentEncoderBackend();
            var isSingleThreadOnly = backend == EncoderBackend.Cjpegli;
            if (isSingleThreadOnly)
            {
                if (AutoThreadsCheck != null)
                {
                    AutoThreadsCheck.IsEnabled = false;
                    AutoThreadsCheck.IsChecked = false;
                }
                if (SingleThreadCheck != null)
                {
                    SingleThreadCheck.IsEnabled = false;
                    SingleThreadCheck.IsChecked = true;
                }
                if (ThreadsBox != null)
                {
                    ThreadsBox.IsEnabled = false;
                    ThreadsBox.Value = 1;
                }
                if (ThreadHintLabel != null)
                    ThreadHintLabel.Text = Services.LocalizationService.Instance["threads.encoder.single"];
            }
            else
            {
                if (AutoThreadsCheck != null) AutoThreadsCheck.IsEnabled = true;
                if (SingleThreadCheck != null) SingleThreadCheck.IsEnabled = true;
                UpdateThreadControls();
            }
        }

        /// <summary>
        /// 当 cjpegli 编码器后端切换时，更新 PSNR 目标面板的可见性。
        /// 仅 sjpeg 后端支持 PSNR 目标搜索。
        /// </summary>
        private void UpdateJpegliPsnrVisibility()
        {
            if (JpegliEncoderBackendCombo == null || JpegliPsnrPanel == null) return;
            var isSjpeg = JpegliEncoderBackendCombo.SelectedIndex == 1;
            JpegliPsnrPanel.IsVisible = isSjpeg;
        }

        private void UpdateCodecPanelVisibility(string fmt)
        {
            // 全部隐藏
            if (PngCodecPanel != null) PngCodecPanel.IsVisible = false;
            // PNG 出口优化器是独立后处理选项：显隐只看出口格式，不由 AdvancedCodecPanel 代管。
            if (PngOptimizerPanel != null) PngOptimizerPanel.IsVisible = false;
            if (GifCodecPanel != null) GifCodecPanel.IsVisible = false;
            if (ApngCodecPanel != null) ApngCodecPanel.IsVisible = false;
            if (WebpCodecPanel != null) WebpCodecPanel.IsVisible = false;
            if (AvifCodecPanel != null) AvifCodecPanel.IsVisible = false;
            if (JxlCodecPanel != null) JxlCodecPanel.IsVisible = false;
            // JPEG→JXL 无损重封装那只：JPEG 与 JPEG XL 两格共用，先全隐，再由各自 case 打开
            if (JxlLosslessJpegPanel != null) JxlLosslessJpegPanel.IsVisible = false;
            if (JpegCodecPanel != null) JpegCodecPanel.IsVisible = false;
            if (JpegliCodecPanel != null) JpegliCodecPanel.IsVisible = false;
            if (JpegGainMapPanel != null) JpegGainMapPanel.IsVisible = false;
            if (JpegGainMapCheck != null)
                JpegGainMapCheck.IsVisible = GainMapEncoder.FormatCarriesGainMap(fmt);
            if (TiffCodecPanel != null) TiffCodecPanel.IsVisible = false;
            if (JxrCodecPanel != null) JxrCodecPanel.IsVisible = false;
            if (ThumbnailPanel != null) ThumbnailPanel.IsVisible = false;

            // 恢复动图模式下可能被隐藏的控件默认值
            if (WebpLosslessPanel != null) WebpLosslessPanel.IsVisible = true;

            var backend = GetCurrentEncoderBackend();
            var isAnimMode = ConversionModeCombo?.SelectedIndex == 1;

            // 按格式+编码器后端+动图模式显示对应面板
            switch (fmt)
            {
                case "png":
                    if (PngCodecPanel != null) PngCodecPanel.IsVisible = true;
                    // 独立后处理档位：静态 PNG 出口才显示；APNG 由 PngOptimizerService 的服务端
                    // acTL 检测明确跳过，故不在此处展示，避免用户误以为 APNG 会被优化。
                    if (PngOptimizerPanel != null) PngOptimizerPanel.IsVisible = true;
                    break;

                case "apng":
                    if (ApngCodecPanel != null) ApngCodecPanel.IsVisible = true;
                    break;

                case "gif":
                    if (GifCodecPanel != null) GifCodecPanel.IsVisible = true;
                    break;

                case "webp":
                    if (WebpCodecPanel != null) WebpCodecPanel.IsVisible = true;
                    // 动图 WebP (libwebp_anim) 不支持无损压缩级别，隐藏相关控件
                    if (isAnimMode && WebpLosslessPanel != null)
                        WebpLosslessPanel.IsVisible = false;
                    // 有损 WebP 不显示无损压缩级别（2026-08-16 修复: 此前有损模式仍显示该控件误导用户）
                    else if (WebpLosslessPanel != null)
                        WebpLosslessPanel.IsVisible = LosslessCheck?.IsChecked != false;
                    break;

                case "avif":
                    if (AvifCodecPanel != null) AvifCodecPanel.IsVisible = true;
                    UpdateAvifEncoderPanel();
                    // 动图 AVIF：强制禁用 still-picture + 隐藏 LosslessCheck
                    if (AvifStillPictureCheck != null)
                    {
                        AvifStillPictureCheck.IsEnabled = !isAnimMode;
                        if (isAnimMode) AvifStillPictureCheck.IsChecked = false;
                    }
                    if (isAnimMode && LosslessCheck != null)
                        LosslessCheck.IsEnabled = false;
                    break;

                case "jxl":
                    if (JxlCodecPanel != null) JxlCodecPanel.IsVisible = true;
                    // 动图 JXL：cjxl 不支持动画，强制只显示 FFmpeg 面板（隐藏 cjxl 选项）
                    if (isAnimMode)
                    {
                        if (JxlFfmpegPanel != null) JxlFfmpegPanel.IsVisible = true;
                        if (JxlCjxlPanel != null) JxlCjxlPanel.IsVisible = false;
                    }
                    else
                    {
                        // 根据后端切换 JXL 子面板
                        if (JxlFfmpegPanel != null)
                            JxlFfmpegPanel.IsVisible = backend != EncoderBackend.Cjxl;
                        if (JxlCjxlPanel != null)
                            JxlCjxlPanel.IsVisible = backend == EncoderBackend.Cjxl;
                    }
                    // 动图 JXL：禁用 LosslessCheck（libjxl_anim 不支持无损模式）
                    if (isAnimMode && LosslessCheck != null)
                        LosslessCheck.IsEnabled = false;
                    // 面板每次按格式/后端重算可见性时同步重算光子噪声可用性：
                    // LockLosslessForJxl 那类**程序化**置勾在已是 true 时不会再触发
                    // IsCheckedChanged，只挂处理器会漏掉这一格。
                    UpdateCjxlPhotonNoiseAvailability();
                    // jbrd 那只：只有 cjxl 后端 + 非动图才可能兑现（ffmpeg 的 libjxl 出口实测**不写**
                    // jbrd 盒，见 FfmpegCommandBuilder 的 2026-09-19 更正；cjxl 也不支持动画）
                    if (JxlLosslessJpegPanel != null)
                        JxlLosslessJpegPanel.IsVisible = !isAnimMode && backend == EncoderBackend.Cjxl;
                    break;

                case "jpg": case "jpeg":
                    // jpg/jpeg 格式：根据编码器后端显示不同高级面板
                    if (backend == EncoderBackend.Cjpegli)
                    {
                        if (JpegliCodecPanel != null) JpegliCodecPanel.IsVisible = true;
                    }
                    else
                    {
                        if (JpegCodecPanel != null) JpegCodecPanel.IsVisible = true;
                    }
                    // 用户要求（2026-09-30）：JPEG 这一格也要能看到「JPEG→JPEG XL 无损快速重封装」
                    // 这只开关 —— 与 JPEG XL 那格是**同一只控件**（见 MainWindow.xaml 的
                    // JxlLosslessJpegPanel），所以不存在两份真值；它实际生效的条件仍是
                    // 「目标格式 jxl + 输入是 JPEG」（采集式里的 fmt/IsJpegInput 两道）。
                    if (JxlLosslessJpegPanel != null) JxlLosslessJpegPanel.IsVisible = true;
                    break;
                case "tiff": if (TiffCodecPanel != null) TiffCodecPanel.IsVisible = true; break;
                case "jxr": if (JxrCodecPanel != null) JxrCodecPanel.IsVisible = true; break;
            }

            // Thumbnail panel is capability driven: the container key goes through the same
            // normalization ThumbnailService uses when it writes (or refuses) the embed.
            // Unsupported containers hide the whole panel AND reset the checkbox, so a value that
            // can never be honored does not stay behind an invisible control.
            var thumbSupported = FormatCapabilitiesService.GetCapabilities(ThumbnailService.CapabilityKey(fmt))
                is { SupportsThumbnail: true };
            if (ThumbnailPanel != null) ThumbnailPanel.IsVisible = thumbSupported;
            if (EnableThumbnailCheck != null)
            {
                EnableThumbnailCheck.IsEnabled = thumbSupported;
                if (!thumbSupported) EnableThumbnailCheck.IsChecked = false;
            }
            if (ThumbnailSizeBox != null) ThumbnailSizeBox.IsEnabled = thumbSupported;
            if (ThumbnailQualityBox != null) ThumbnailQualityBox.IsEnabled = thumbSupported;

            // 面板显隐刚定稿，此时才刷 JPEG LI 那条冲突提示（判据里带 JpegliCodecPanel.IsVisible，
            // 放在上面那批 IsVisible 赋值之前会读到上一轮的旧值）。
            UpdateJpegliProgressiveConflictHint();
            // GainMap 面板与 HdrMode 同属“格式承载能力”派生状态：上面所有子面板显隐定稿后再统一刷，
            // 避免本函数内的多个 case 各写一份 jpg/jpeg 列表（第二份真值）。
            UpdateGainMapPanelVisibility();

            // ── JPEG 专属编码器下拉与“仅熵编码优化”极简面板 ─────────────────────
            // 普通 JPEG：显示独立 JPEG 下拉，隐藏全局 EncoderCombo（两者是同一批后端项，JPEG 下拉是唯一入口）。
            // 熵编码：StillOptionsPanel 整体收起，只留 JPEG 下拉 + 模式说明 + 源信息 + 输出/队列/日志/预览。
            var jpegFmt = fmt is "jpg" or "jpeg";
            var isRawMode = ConversionModeCombo?.SelectedIndex == 2;
            var entropyOnly = jpegFmt && GetJpegEncoderChoice() == Models.JpegEncoderChoice.EntropyOnly;
            if (JpegEncoderPanel != null)
                JpegEncoderPanel.IsVisible = jpegFmt && !isRawMode;
            if (EncoderCombo != null)
                EncoderCombo.IsVisible = !jpegFmt;
            if (StillOptionsPanel != null)
                StillOptionsPanel.IsVisible = !isRawMode && !entropyOnly;
            if (ThreadCommandPanel != null)
                ThreadCommandPanel.IsVisible = !entropyOnly;
            if (JpegEntropyHiddenPanel != null)
                JpegEntropyHiddenPanel.IsVisible = !entropyOnly;
            if (JpegGainMapCheck != null)
                JpegGainMapCheck.IsVisible = !entropyOnly && GainMapEncoder.FormatCarriesGainMap(fmt);
            if (JpegEntropyModeHint != null)
                JpegEntropyModeHint.IsVisible = entropyOnly;
            if (JpegEntropyLevelLabel != null)
                JpegEntropyLevelLabel.IsVisible = entropyOnly;
            if (JpegEntropyLevelCombo != null)
                JpegEntropyLevelCombo.IsVisible = entropyOnly;
            if (entropyOnly) UpdateJpegEntropyLevelHint();
            if (JpegEntropyIccCheck != null)
                JpegEntropyIccCheck.IsVisible = entropyOnly;
            if (JpegEntropyGainMapCheck != null)
                JpegEntropyGainMapCheck.IsVisible = entropyOnly;
            var gainMapEntropy = entropyOnly && GetJpegEntropyGainMap();
            if (JpegEntropyGainMapMetadataLabel != null)
                JpegEntropyGainMapMetadataLabel.IsVisible = gainMapEntropy;
            if (JpegEntropyGainMapMetadataCombo != null)
                JpegEntropyGainMapMetadataCombo.IsVisible = gainMapEntropy;
            if (JpegEntropyGainMapHint != null)
                JpegEntropyGainMapHint.IsVisible = entropyOnly;
            if (JpegEntropyReplaceSourceCheck != null)
            {
                JpegEntropyReplaceSourceCheck.IsVisible = entropyOnly;
                if (!entropyOnly)
                    ResetReplaceSourceMode();
                else
                    ApplyReplaceSourceUiState(_replaceSourceEnabled);
            }
            if (entropyOnly) UpdateJpegEntropyLevelHint();
            if (JpegEntropySourceText != null)
            {
                JpegEntropySourceText.IsVisible = entropyOnly;
                if (entropyOnly) UpdateJpegEntropySourceText();
            }

        }

        /// <summary>
        /// 根据当前 AVIF 编码器切换显示不同的高级选项面板
        /// </summary>
        private void UpdateAvifEncoderPanel()
        {
            // ⚠ P1-F 缺陷 1（显示侧）：同 UpdateChromaBitDepthOptions —— 原先读显示串，
            //   硬件编码器的 "⚡ " 前缀让 `StartsWith("av1_nvenc")` 恒假 ⇒ 面板回退到兜底的
            //   HwAvifPanel，用户看到的是**别人的**参数面板。改用已剥图标的 GetCurrentEncoderName()。
            var enc = GetCurrentEncoderName();
            var isLibaom = enc.StartsWith("libaom", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(enc);
            var isSvt = enc.StartsWith("libsvt", StringComparison.OrdinalIgnoreCase);
            var isNvenc = enc.StartsWith("av1_nvenc", StringComparison.OrdinalIgnoreCase);
            var isQsv = enc.StartsWith("av1_qsv", StringComparison.OrdinalIgnoreCase);
            var isVaapi = enc.StartsWith("av1_vaapi", StringComparison.OrdinalIgnoreCase);
            var isAmf = enc.StartsWith("av1_amf", StringComparison.OrdinalIgnoreCase);

            // 隐藏所有子面板
            if (LibaomAvifPanel != null) LibaomAvifPanel.IsVisible = false;
            if (SvtAvifPanel != null) SvtAvifPanel.IsVisible = false;
            if (HwAvifPanel != null) HwAvifPanel.IsVisible = false;
            if (NvencAvifPanel != null) NvencAvifPanel.IsVisible = false;
            if (QsvAvifPanel != null) QsvAvifPanel.IsVisible = false;
            if (VaapiAvifPanel != null) VaapiAvifPanel.IsVisible = false;
            if (AmfAvifPanel != null) AmfAvifPanel.IsVisible = false;

            // 根据编码器显示对应面板
            if (isLibaom)
                { if (LibaomAvifPanel != null) LibaomAvifPanel.IsVisible = true; }
            else if (isSvt)
                { if (SvtAvifPanel != null) SvtAvifPanel.IsVisible = true; }
            else if (isNvenc)
                { if (NvencAvifPanel != null) NvencAvifPanel.IsVisible = true; }
            else if (isQsv)
                { if (QsvAvifPanel != null) QsvAvifPanel.IsVisible = true; }
            else if (isVaapi)
                { if (VaapiAvifPanel != null) VaapiAvifPanel.IsVisible = true; }
            else if (isAmf)
                { if (AmfAvifPanel != null) AmfAvifPanel.IsVisible = true; }
            else
                { if (HwAvifPanel != null) HwAvifPanel.IsVisible = true; } // 兜底
        }

        /// <summary>
        /// 获取当前编码器对应的 AvifPreset 值（SVT: 数值字符串, libaom: null）
        /// </summary>
        private string? GetAvifPresetValue()
        {
            var enc = EncoderCombo?.SelectedItem as string ?? "";
            if (enc.StartsWith("libsvt", StringComparison.OrdinalIgnoreCase))
                return SvtPresetBox?.Value.ToString();
            return null; // libaom: usage 由 tune IQ 自动管理
        }

        /// <summary>
        /// 从 libaom AqModeCombo 解析真正的 aq-mode 值
        /// 0=默认(不传), 1=variance, 2=complexity
        /// </summary>
        private string? ParseAvifAqMode()
        {
            var idx = AvifAqModeCombo?.SelectedIndex ?? 0;
            return idx switch
            {
                1 => "variance",
                2 => "complexity",
                _ => null  // 0=默认，不传参数
            };
        }

        /// <summary>
        /// 从当前选中的硬件编码器预设下拉框获取预设级别 (1-7)
        /// </summary>
        private int GetAvifHwPresetLevel()
        {
            // ⚠ P1-F 缺陷 1（显示侧）：同 UpdateAvifEncoderPanel —— 这四支判据的编码器名
            //   （av1_nvenc/qsv/vaapi/amf）**全部**是 GPU 编码器 ⇒ 显示串恒带 "⚡ " 前缀
            //   ⇒ `StartsWith("av1_nvenc")` 恒假 ⇒ 每次都落到「旧面板兜底」读**隐藏的**
            //   HwPresetCombo，用户在自己那块面板上选的预设被静默替换。改用 GetCurrentEncoderName()。
            var enc = GetCurrentEncoderName();
            if (enc.StartsWith("av1_nvenc", StringComparison.OrdinalIgnoreCase))
                return (NvencPresetCombo?.SelectedIndex ?? 3) + 1;
            if (enc.StartsWith("av1_qsv", StringComparison.OrdinalIgnoreCase))
                return (QsvPresetCombo?.SelectedIndex ?? 3) + 1;
            if (enc.StartsWith("av1_vaapi", StringComparison.OrdinalIgnoreCase))
                return (VaapiPresetCombo?.SelectedIndex ?? 3) + 1;
            if (enc.StartsWith("av1_amf", StringComparison.OrdinalIgnoreCase))
                return (AmfPresetCombo?.SelectedIndex ?? 1) + 1;  // AMF only 3 options
            // 旧面板兜底
            var oldIdx = HwPresetCombo?.SelectedIndex ?? 1;
            return oldIdx + 1; // 0→1, 1→2, 2→3 (old mapping)
        }

        /// <summary>
        /// 从 UI 下拉框获取当前元数据处理模式
        /// </summary>
        private Models.MetadataMode GetMetadataMode()
        {
            if (MetadataModeCombo?.SelectedIndex == 1)
                return Models.MetadataMode.StripAll;
            return Models.MetadataMode.PreserveAll;
        }

        // ── ICC 色彩管理 — 从 UI 读取选项 ──

        private Models.IccMode GetIccMode()
        {
            if (IccModeCarry?.IsChecked == true) return Models.IccMode.CarryIcc;
            if (IccModeBake?.IsChecked == true) return Models.IccMode.BakeToStandard;
            if (IccModeBakeOnly?.IsChecked == true) return Models.IccMode.BakeOnly;
            return Models.IccMode.None;
        }

        /// <summary>4 个策略单选→ColorStrategy（None→推荐, Carry→携带, Bake→仅CICP, BakeOnly→手动）。</summary>
        private Models.ColorStrategy GetColorStrategy()
        {
            if (IccModeCarry?.IsChecked == true) return Models.ColorStrategy.CarryIcc;
            if (IccModeBake?.IsChecked == true) return Models.ColorStrategy.BakeCicpOnly;
            if (IccModeBakeOnly?.IsChecked == true) return Models.ColorStrategy.Manual;
            return Models.ColorStrategy.Recommended;
        }

        /// <summary>
        /// 把 4 个策略单选设成指定策略（Recommended 对应 <c>IccModeNone</c> 单选）。
        /// 仅**预设显式记录了 ColorStrategy/旧 IccMode** 时调用（那是用户当初的显式选择）；
        /// 勾选会触发 IccMode_Changed → UpdateIccPanelVisibility/RegenerateCommand。
        /// </summary>
        private void SetColorStrategyRadio(Models.ColorStrategy strategy)
        {
            switch (strategy)
            {
                case Models.ColorStrategy.CarryIcc:
                    if (IccModeCarry != null) IccModeCarry.IsChecked = true;
                    break;
                case Models.ColorStrategy.BakeCicpOnly:
                    if (IccModeBake != null) IccModeBake.IsChecked = true;
                    break;
                case Models.ColorStrategy.Manual:
                    if (IccModeBakeOnly != null) IccModeBakeOnly.IsChecked = true;
                    break;
                default:   // Recommended（枚举定义上即未知值的兜底）
                    if (IccModeNone != null) IccModeNone.IsChecked = true;
                    break;
            }
        }

        /// <summary>
        /// 色域映射（GMO）开关 → <c>FfmpegOptions.ColorGamutMap</c>（off 默认 | on）。
        /// 控件缺失/未勾选一律 off ⇒ 与历史行为（钳位硬裁切）逐字节相同，默认行为不因新增控件而改变。
        /// </summary>
        private string GetColorGamutMap() => ColorGamutMapCheck?.IsChecked == true ? "on" : "off";

        /// <summary>勾选变化：刷新命令预览（选项经 GetColorGamutMap 进入 FfmpegOptions）。</summary>
        private void ColorGamutMap_Changed(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
            => RegenerateCommand();

        private string? GetIccSourceSpace()
        {
            if (IccSourceSpaceCombo?.SelectedIndex > 0)
                return IccSourceSpaceCombo?.SelectedItem as string;
            return null; // auto
        }

        private string GetIccTargetSpace()
        {
            // 烘焙目标 = 快速色彩空间所选（支持 Display P3 / P3 PQ / BT.2020 PQ/HLG，不再降级为 SDR）。
            var cs = ColorSpaceCombo?.SelectedItem as string;
            if (string.IsNullOrWhiteSpace(cs) || cs == "auto")
                return "sRGB";
            return cs;
        }

        /// <summary>
        /// 根据 exiftool 是否可用，显示/隐藏 ExifTool 面板，
        /// 并根据当前元数据模式（保留/删除全部）启用/禁用其选项
        /// </summary>
        private void UpdateExifToolPanelState()
        {
            var exifAvailable = ExifToolService.IsAvailable;
            var isPreserveMode = GetMetadataMode() == Models.MetadataMode.PreserveAll;
            var loc = Services.LocalizationService.Instance;

            // ⚠⚠ 2026-09-22（管线审查 §3.5 修复）：**exiftool 缺失时不得把面板整个藏起来**。
            //   旧行为 = `ExifToolPanel.IsVisible = exifAvailable` + 提示语**只在可用时才设置**
            //   ⇒ 用户**得不到任何解释**；而「元数据模式」下拉当时**仍可选中「删除全部」**
            //   ⇒ 剥离**静默失效**：ffmpeg 侧仍用 `-map_metadata 0` 把源元数据整体复制，
            //     产物**原样带出 GPS**（已实机复现：缺 exiftool 时产物 GPS 与源逐字相同）。
            //   现行为：面板**保持可见**、**所有相关选项禁用**、**始终**用显式提示说明不可用。
            if (ExifToolPanel != null)
                ExifToolPanel.IsVisible = true;

            if (ExifToolHint != null)
                ExifToolHint.Text = !exifAvailable
                    ? loc["exiftool.missing"]
                    : (isPreserveMode ? loc["exiftool.detected"] : loc["exiftool.mode.stripall"]);

            // 元数据模式下拉：**格式能力** ∧ **exiftool 可用**（缺一不可）。
            // ⚠ 不可用时**强制回「保留」**（安全侧）—— 否则「删除全部」会留在选中态而实际不生效。
            if (MetadataModeCombo != null)
            {
                // ⚠ 能力对象可空（`FormatCapabilities?`）⇒ 未知时**不触碰** `IsEnabled`（与既有 `UpdateOptionAvailability` 同口径）。
                if (_currentCapabilities != null)
                    MetadataModeCombo.IsEnabled = exifAvailable && _currentCapabilities.SupportsMetadata;
                if (!exifAvailable && MetadataModeCombo.SelectedIndex != 0)
                    MetadataModeCombo.SelectedIndex = 0;
            }

            var exifEnabled = exifAvailable && isPreserveMode;
            if (StripExifGpsCheck != null) StripExifGpsCheck.IsEnabled = exifEnabled;
            if (StripExifTimeCheck != null) StripExifTimeCheck.IsEnabled = exifEnabled;
            if (StripExifCameraCheck != null) StripExifCameraCheck.IsEnabled = exifEnabled;
            if (StripExifAllCheck != null) StripExifAllCheck.IsEnabled = exifEnabled;
            if (StripXmpCheck != null) StripXmpCheck.IsEnabled = exifEnabled;
        }

        private async Task InitializeCapabilitiesAsync()
        {
            UiLogService.Info("正在检测本地 ffmpeg 能力...\n");
            await FormatCapabilitiesService.InitializeAsync();
            UiLogService.Info("能力检测完成。\n");
            // ⚠ 2026-10-12：同 ①——`await` 之后这一拍也没换格式，裸调会冲掉用户已选的三项 ⇒ 走保护方法。
            RefreshOptionsKeepingTargets();
        }

        private async void SelectFile_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel?.StorageProvider == null) return;

            var mode = ConversionModeCombo?.SelectedIndex ?? 0;
            var isAnimationMode = mode == 1;
            var isRawMode = mode == 2;
            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = isAnimationMode ? "选择图片或视频文件" : isRawMode ? "选择 RAW 相机文件" : "选择图片文件",
                AllowMultiple = false,
                FileTypeFilter = isAnimationMode
                    ? AppSettingsService.Current.GetAnimationFilePickerFilter()
                    : isRawMode
                        ? new[]
                        {
                            new Avalonia.Platform.Storage.FilePickerFileType("RAW 相机文件")
                            {
                                Patterns = RawService.RawExtensions.Select(ext => "*" + ext).ToArray()
                            },
                            new Avalonia.Platform.Storage.FilePickerFileType("所有文件") { Patterns = new[] { "*" } }
                        }
                        : AppSettingsService.Current.GetImageFilePickerFilter()
            });

            if (files != null && files.Count > 0)
            {
                _inputPath = files[0].Path.LocalPath;
                // 单文件选择时，不设置输入基目录（仅在选择文件夹时保留结构）
                _inputBaseDir = null;
                AddToMediaFiles(files.Select(f => f.Path.LocalPath));
                // 单文件选择时清理任何残留的批量映射
                _selectedFileBaseDirs.Clear();
                UpdateMediaFileCount();
                UiLogService.Info($"已选择: {_inputPath}\n");
                if (MediaInfoText != null) MediaInfoText.Text = Services.LocalizationService.Instance["media.loading"];
                var info = await MediaInfoService.GetMediaInfoAsync(_inputPath);
                if (MediaInfoText != null) MediaInfoText.Text = info;
            }
        }

        private async void AddToQueue_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            // 如果有文件夹扫描结果，批量导入
            if (_selectedFiles.Count > 0)
            {
                foreach (var file in _selectedFiles)
                {
                    _selectedFileBaseDirs.TryGetValue(file, out var baseDir);
                    await AddSingleToQueue(file, baseDir);
                }
                UiLogService.Info($"已批量添加 {_selectedFiles.Count} 个文件到队列\n");
                _selectedFiles.Clear();
                _selectedFileBaseDirs.Clear();
                return;
            }

            // _selectedFiles 为空但 _mediaFiles 有内容：从已选文件列表批量添加
            if (_mediaFiles.Count > 0)
            {
                foreach (var file in _mediaFiles)
                {
                    _selectedFileBaseDirs.TryGetValue(file, out var baseDir);
                    await AddSingleToQueue(file, baseDir);
                }
                UiLogService.Info($"已从列表批量添加 {_mediaFiles.Count} 个文件到队列\n");
                return;
            }

            if (string.IsNullOrWhiteSpace(_inputPath))
            {
                UiLogService.Info("请先选择文件，再添加到队列\n");
                return;
            }

            await AddSingleToQueue(_inputPath);
        }

        /// <summary>
        /// 添加单个文件到队列。返回 true 表示成功添加。
        /// （2026-08-16 异步化：JXL 无损重封装需 await ffmpeg 能力检测，与预览一致）
        /// </summary>
        /// <summary>
        /// 唯一采集点：把高级模式的当前控件状态读成一份 FfmpegOptions。入队、命令预览、
        /// 简洁模式共用它 —— 任何一条路径都不再自己读控件（此前有 4 份各自独立的采集）。
        /// 返回 null = 该输入在当前转换模式下不合法（调用方跳过）。
        /// </summary>
        private async Task<Models.FfmpegOptions?> CollectOptionsFromUiAsync(string inputPath, bool logNotices = true)
        {
            // RAW 模式校验: 仅 RAW/DNG 文件可作为输入（DNG 编码需传感器数据）
            // 提前提示而非等队列执行失败 (2026-08-14 UI 审查修复)
            if ((ConversionModeCombo?.SelectedIndex ?? 0) == 2
                && !RawService.IsRawFile(inputPath))
            {
                if (logNotices && LogText != null)
                    UiLogService.Info($"⚠️ 跳过: {Path.GetFileName(inputPath)} 不是 RAW/DNG 文件（RAW 模式仅支持相机原始文件）\n");
                return null;
            }

            // 注：队列本身无容量上限，"并行编码任务数"仅控制同时运行的任务数
            var fmt = NormalizeFormat(FormatCombo?.SelectedItem as string);
            var chroma = ChromaCombo?.SelectedItem as string ?? "auto";
            var bitdepthStr = BitDepthCombo?.SelectedItem as string ?? "auto";
            int? bitdepth = null;
            if (!bitdepthStr.Equals("auto", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(bitdepthStr, out var bd))
                bitdepth = bd;
            var encoderStr = EncoderCombo?.SelectedItem as string ?? "";
            var encoderName = EncoderInfo.ParseEncoderName(encoderStr);
            var encoderBackend = EncoderInfo.ParseBackend(encoderStr);

            // JPEG 专属下拉是唯一入口：普通 JPEG 项与全局 EncoderCombo 同步；
            // “仅熵编码优化”强制 Ffmpeg 后端占位，真正执行由 QueueProcessor 分派到 jpegtran。
            var jpegEncoderChoice = fmt is "jpg" or "jpeg"
                ? GetJpegEncoderChoice()
                : Models.JpegEncoderChoice.Ffmpeg;
            if (fmt is "jpg" or "jpeg")
            {
                if (jpegEncoderChoice == Models.JpegEncoderChoice.EntropyOnly)
                {
                    encoderBackend = EncoderBackend.Ffmpeg;
                    encoderName = "mjpeg";
                }
                else if (jpegEncoderChoice == Models.JpegEncoderChoice.Cjpegli)
                {
                    encoderBackend = EncoderBackend.Cjpegli;
                    encoderName = "cjpegli";
                }
            }

            // JXL + 手动色彩空间 → 自动切 cjxl（ffmpeg libjxl 忽略 -color_primaries/-color_trc）
            if (fmt is "jxl" && encoderBackend != EncoderBackend.Cjxl
                && CjxlService.IsAvailable && IsColorManuallySpecified())
            {
                encoderBackend = EncoderBackend.Cjxl;
                encoderName = "cjxl";
                if (logNotices && LogText != null)
                    UiLogService.Info("[jxl] 手动色彩空间 → 自动切换 cjxl 编码器\n");
            }
            else if (fmt is "jxl" && encoderBackend != EncoderBackend.Cjxl
                && !CjxlService.IsAvailable && IsColorManuallySpecified())
            {
                // 可用性诚实：cjxl 不可用时 libjxl 会忽略手动色彩参数 → 明确告警，避免静默丢色。
                if (logNotices && LogText != null)
                    UiLogService.Info("⚠️ [jxl] 手动色彩空间需 cjxl 兑现，但未检测到 cjxl；ffmpeg libjxl 会忽略色彩参数，手动色彩可能丢失。请安装 cjxl 或改用 auto 色彩。\n");
            }

            var autoThreads = AutoThreadsCheck?.IsChecked ?? true;
            var singleThread = SingleThreadCheck?.IsChecked ?? false;
            int threads = singleThread ? 1
                : autoThreads ? Models.FfmpegOptions.ComputeAutoThreads()
                : (int)(ThreadsBox?.Value ?? 4);
            // 2026-08-15 自适应: 自动模式标记 AutoThreads, 运行时按并发任务数
            // 动态重算 (每任务线程 = max(1, 核数/并发数), 任务合计吃满核)。
            // Threads 存基准值仅供命令预览, 实际执行由 QueueProcessor 覆盖。
            var adaptiveAuto = autoThreads && !singleThread;

            var useAdv = UseAdvancedColor?.IsChecked ?? false;
            var useAdvCodec = UseAdvancedCodec?.IsChecked ?? false;
            // Thumbnail (EXIF IFD1 embed): only collected while the advanced codec panel is open.
            var thumbOn = useAdvCodec && (EnableThumbnailCheck?.IsChecked ?? false);
            // A-10：两只 JXL 复选框按「所属面板可见才参与」取值，采集与命令预览共用同一个判定函数。
            var jxlChecks = ReadJxlAdvancedCheckStates(fmt, useAdvCodec);
            var options = new FfmpegOptions
            {
                Format = fmt,
                Quality = (int)(QualitySlider?.Value ?? 75),
                Chroma = chroma,
                BitDepth = bitdepth,
                ColorSpace = ColorSpaceCombo?.SelectedItem as string,
                // RAW 输出色域模式：与 `ColorGamutMap` 同口径**无条件读**（不挂在 useAdv 上）——
                // 它是"RAW 默认档如何取"这根独立轴的取值；默认 rec2020 与历史行为逐字节相同。
                RawColorTarget = RawColorTargetCombo?.SelectedItem as string,
                // 高级色彩参数（2026-08-15 修复: 此前入队路径遗漏导致仅预览生效）
                UseAdvancedColorParameters = useAdv,   // ⚠ 仅 UI 状态；语义判据一律走 HasExplicitColorParams
                // ⚠⚠ 2026-10-04 设计裁定：勾选与不勾选**不得**造成策略差别。三个下拉的首项 `auto`
                //   在此映射为 **null** ⇒「勾选但没动下拉」提交的值与「不勾选」完全相同（都无精确参数）。
                //   模式 1 允许 auto（走自动默认）；模式 2/3/4 必须手动指定（见 UpdateAdvancedColorValidation）。
                ColorPrimaries = useAdv ? AutoToNull(ColorPrimariesCombo?.SelectedItem as string) : null,
                ColorTrc = useAdv ? AutoToNull(ColorTrcCombo?.SelectedItem as string) : null,
                ColorMatrix = useAdv ? AutoToNull(ColorMatrixCombo?.SelectedItem as string) : null,
                ColorRange = useAdv ? GetColorRangeValue() : null,
                // ── JPEG 专用：自生成 ICC 版本（v4.4/v2.0 显示串 → v4/v2 token）。不受 useAdv 门控：
                //   下拉恒有选中项（默认 index 0 = v4.4），MapIccVersionToken 对 null/空兜底 v4。
                IccProfileVersion = MapIccVersionToken(IccVersionCombo?.SelectedItem as string),
                // ── C-GUI@1：输出矩阵模式（基本区控件，不受 useAdv 门控——与 Chroma 同采集模式）──
                // auto/未知 ⇒ null（默认零行为变化，CM-REQ-08）；bt601 别名归一 smpte170m（C-TOKEN@1）。
                ColorOutMatrix = MapOutMatrixValue(OutputMatrixCombo?.SelectedItem as string),
                TonemapCurve = null, // tonemap 曲线内部默认 mobius
                // ── R3（2026-11-09）：tone-map / engine 两轴的采集（与 ColorTrc 等同挂 useAdv）──
                // tone-map：首项 "auto" = 不指定 ⇒ 提交 "none" 且 **不**置 Explicit（引擎按 HDR→SDR
                //   契约自动采用 Mobius，ToneMapAuto）；"none" = **显式**不映射 ⇒ 置 ColorToneMapExplicit
                //   （缺了它，「显式 none」会被 ColorIntentFactory 的兜底静默升级成 Mobius——该字段存在的
                //   唯一理由，见 FfmpegOptions.ColorToneMapExplicit 的注释）；其余算子直填。
                // engine：首项 "auto" ⇒ 提交模型默认 "auto"（默认路由，与不勾时逐字节相同）；
                //   "engine"/"legacy" 直填（路由语义由 ColorEngineRouter.Requested/ExplicitlyRequested 消费）。
                ColorToneMap = (useAdv ? (ColorToneMapCombo?.SelectedItem as string) : null) is { } toneSel && toneSel != "auto"
                    ? toneSel : "none",
                ColorToneMapExplicit = useAdv && ColorToneMapCombo?.SelectedItem as string == "none",
                ColorEngine = (useAdv ? (ColorEngineCombo?.SelectedItem as string) : null) is { } engSel && engSel != "auto"
                    ? engSel : "auto",
                Encoder = encoderName, EncoderBackend = encoderBackend,
                JpegEncoderChoice = jpegEncoderChoice,
                JpegEntropyIccOptimize = JpegEntropyIccCheck?.IsChecked ?? true,
                JpegEntropyLevel = GetJpegEntropyLevel(),
                JpegEntropyGainMap = GetJpegEntropyGainMap(),
                JpegEntropyGainMapMetadata = GetJpegEntropyGainMapMetadata(),
                Threads = threads,
                AutoThreads = adaptiveAuto,
                MetadataMode = GetMetadataMode(),
                Lossless = LosslessCheck?.IsChecked ?? false,
                PngPred = useAdvCodec && PngPredCombo?.SelectedIndex >= 0
                    ? _pngPredValues[Math.Min(PngPredCombo.SelectedIndex, _pngPredValues.Length - 1)]
                    : null,
                // C-DEFOPT@1：撤销 useAdvCodec=false→null 门控——oxipng 升默认编码器（R2：GUI 与 headless
                // 同源默认 max），档位控件常显后始终透传所选档位；控件未注册的极端路径落 max 同语义。
                PngOptimizer = PngOptimizerCombo?.SelectedIndex >= 0
                    ? _pngOptimizerValues[Math.Min(PngOptimizerCombo.SelectedIndex, _pngOptimizerValues.Length - 1)]
                    : "max",
                PngDpi = useAdvCodec && PngDpiBox?.Value > 0 ? (int?)PngDpiBox.Value : null,
                WebpPreset = useAdvCodec ? (WebpPresetCombo?.SelectedItem as string) : "picture",
                WebpCompressionLevel = useAdvCodec ? (int?)WebpCompressionBox?.Value : 4,
                AvifCpuUsed = useAdvCodec ? (int?)AvifCpuUsedBox?.Value : 4,
                AvifStillPicture = useAdvCodec ? AvifStillPictureCheck?.IsChecked : true,
                AvifRowMt = useAdvCodec ? AvifRowMtCheck?.IsChecked : true,
                AvifTune = useAdvCodec ? (AvifTuneCombo?.SelectedItem as string) : null,
                AvifPreset = GetAvifPresetValue(),
                AvifSvtPreset = useAdvCodec ? (int?)SvtPresetBox?.Value : 6,
                AvifSvtTune = useAdvCodec ? (SvtTuneCombo?.SelectedItem as string) : "VMAF (主观)",
                AvifHwPreset = useAdvCodec ? (HwPresetCombo?.SelectedItem as string) : null,
                AvifHwPresetLevel = useAdvCodec ? GetAvifHwPresetLevel() : 7,
                AvifAqMode = useAdvCodec ? ParseAvifAqMode() : "variance",
                AvifEnableCdef = useAdvCodec ? AvifCdefCheck?.IsChecked : true,
                AvifEnableIntrabc = useAdvCodec ? AvifIntrabcCheck?.IsChecked : true,
                AvifDenoiseLevel = useAdvCodec && AvifDenoiseBox?.Value > 0 ? (int?)AvifDenoiseBox.Value : null,
                // A-5：NVENC aq-strength 的官方区间是 [1,15]（实测 -h encoder=av1_nvenc 打印
                // from 1 to 15、default 8），传 0 是硬失败而非「关闭 AQ」（实测 out of range、退出码 127）
                // ⇒ 控件下限已改为 1；这里再钳一次，兜住「旧预设 JSON 里存着 0」那条回放路径。
                AvifNvencAqStrength = useAdvCodec
                    ? Math.Clamp((int?)AvifNvencAqBox?.Value ?? 8, 1, 15)
                    : 8,
                AvifNvencSpatialAq = useAdvCodec ? AvifNvencSpatialAqCheck?.IsChecked : true,
                AvifLowPower = useAdvCodec ? (AvifQsvLowPowerCheck?.IsChecked ?? AvifVaapiLowPowerCheck?.IsChecked) : false,
                // JXL effort: cjxl 后端用 cjxl 面板的 effort，ffmpeg 后端用 ffmpeg 面板的 effort
                // （2026-08-16 修复: 此前 CjxlEffortBox 仅预览生效，入队恒用 JxlEffortBox 默认值）
                JxlEffort = useAdvCodec
                    ? (encoderBackend == EncoderBackend.Cjxl
                        ? (int?)CjxlEffortBox?.Value ?? 7
                        : (int?)JxlEffortBox?.Value ?? 7)
                    : 7,
                JxlModular = useAdvCodec ? JxlModularCheck?.IsChecked : null,
                // A-10：jbrd 无损重封装只在「该复选框可见」时由用户决定（不可见 ⇒ 回落模型默认）。
                // 可见已蕴含后端是 cjxl ⇒ 原先那层 ffmpeg libjxl 能力检测不再需要（且实测该出口
                // 根本不写 jbrd box，见 FfmpegCommandBuilder 的 2026-09-19 更正）；
                // 否决条件也改读同一个判定结果，两侧不会再算出不同结论。
                // ⚠ 2026-09-30：增益图那只否决框**默认是勾着的**，旧写法无条件 `&& !PreserveUltrahdr`
                //   ⇒ 对**任何** JPEG 输入都把无损重封装永久否决了（这是"开关开着却没生效"的第一因）。
                //   两者真正互斥的只有「输入确实是 Ultra HDR JPEG 且用户要保留增益图」这一格，
                //   所以否决条件加上 Ultra HDR 实测判定；普通 JPEG 从此默认走重封装。
                JxlLosslessJpeg = fmt is "jxl" && IsJpegInput(inputPath)
                    && jxlChecks.LosslessJpeg
                    && !(jxlChecks.PreserveUltrahdr && await GainMapDecoder.IsUltraHdrManagedAsync(inputPath)),
                JxlPreserveUltrahdr = jxlChecks.PreserveUltrahdr,
                // ── cjxl 高级选项（2026-08-16 修复: 此前入队路径缺失导致仅预览生效）──
                CjxlProgressive = useAdvCodec ? (CjxlProgressiveCheck?.IsChecked ?? false) : false,
                CjxlPhotonNoiseIso = useAdvCodec && (CjxlAutoPhotonNoiseCheck?.IsChecked ?? false)
                    ? 0 : (useAdvCodec ? (int)(CjxlPhotonNoiseBox?.Value ?? 0) : 0),
                CjxlAutoPhotonNoise = useAdvCodec && (CjxlAutoPhotonNoiseCheck?.IsChecked ?? false),
                JpegHuffman = useAdvCodec ? (JpegHuffmanCombo?.SelectedItem as string) : "optimal",
                JpegDct = useAdvCodec ? (JpegDctCombo?.SelectedItem as string is "auto" ? null : JpegDctCombo?.SelectedItem as string) : null,
                JpegProgressiveId = useAdvCodec ? ParseJpegProgressiveId() : 0,
                JpegGainMap = JpegGainMapCheck?.IsChecked == true
                    && GainMapEncoder.FormatCarriesGainMap(fmt),
                JpegGainMapQuality = ParseGainMapQuality(),
                JpegGainMapTargetNits = ParseGainMapNits(),
                // (libultrahdr hdr-cf 字段已移除)
                JpegGainMapDownsample = ParseGainMapDownsample(),
                JpegGainMapMultiChannel = ParseGainMapMultiChannel(),
                JpegGainMapBaseGamut = ParseGainMapBaseGamut(),
                JpegGainMapMetadata = ParseGainMapMetadata(),
                TiffCompressionAlgo = useAdvCodec ? (TiffCompressionCombo?.SelectedItem as string) : "lzw",
                TiffDpi = useAdvCodec && TiffDpiBox?.Value > 0 ? (int?)TiffDpiBox.Value : null,
                // -- thumbnail (EXIF IFD1 embed), 160 / 75 are the FfmpegOptions defaults --
                EnableThumbnail = thumbOn,
                ThumbnailLongEdge = thumbOn ? (int)(ThumbnailSizeBox?.Value ?? 160) : 160,
                ThumbnailQuality = thumbOn ? (int)(ThumbnailQualityBox?.Value ?? 75) : 75,
                // ── cjpegli 高级选项（2026-08-16 修复: 此前入队路径完全缺失导致全部失效）──
                CjpegliChromaSubsampling = useAdvCodec ? (JpegliChromaCombo?.SelectedItem as string ?? "auto") : "auto",
                CjpegliProgressiveId = useAdvCodec ? JpegliProgressiveCombo?.SelectedIndex switch { 0 => -1, 1 => 0, 2 => 2, _ => -1 } : -1,
                CjpegliOptimize = useAdvCodec ? (JpegliOptimizeCheck?.IsChecked ?? true) : true,
                CjpegliAdaptiveQuant = useAdvCodec ? (JpegliAdaptiveQuantCheck?.IsChecked ?? true) : true,
                CjpegliEncoderBackend = useAdvCodec ? (JpegliEncoderBackendCombo?.SelectedIndex == 1 ? "sjpeg" : "libjpeg") : "libjpeg",
                CjpegliPsnrTarget = useAdvCodec ? (float)(JpegliPsnrBox?.Value ?? 0) : 0,
                CjpegliMultiThreadAvailable = false,
                StripExifGps = StripExifGpsCheck?.IsChecked ?? false,   // 控件缺席时按产品默认=不勾选（全保留）
                StripExifTime = StripExifTimeCheck?.IsChecked ?? false,
                StripExifCamera = StripExifCameraCheck?.IsChecked ?? false,
                StripExifAll = StripExifAllCheck?.IsChecked ?? false,
                StripXmp = StripXmpCheck?.IsChecked ?? false,
                AppendPngExtension = AppendPngExtCheck?.IsChecked ?? false,
                // 图片最长边限制
                EnableMaxDimension = EnableMaxDimensionCheck?.IsChecked ?? false,
                MaxDimension = (int?)MaxDimensionBox?.Value ?? 1920,
                // (IccMode 已由 ColorStrategy 取代)
                ColorStrategy = GetColorStrategy(),   // 色彩策略（4 单选直选）
                ColorGamutMap = GetColorGamutMap(),   // 色域映射（GMO）：off 默认（钳位）/ on（压缩）
                IccFilePath = null, // 新模式不使用外部 ICC
                // (源色彩空间已改为自动 CICP+ICC 检测)
                // (烘焙目标取主色域下拉，旧 IccTargetColorSpace 字段已移除)
                // 动图参数（⚠ P1-E 任务 C：只在动图模式下读取，否则静态 WebP/JXL 会带上
                // 隐藏面板里的残留 fps/scale —— 静态 JXL 甚至会被换成 libjxl_anim。理由见
                // RegenerateCommand 处的同一段注释）
                AnimationFps = IsAnimationMode() ? ParseOptionalInt(AnimationFpsBox?.Text, 1, 60) : null,
                AnimationLoop = IsAnimationMode() ? ParseInt(AnimationLoopBox?.Text, 0, -1, 999) : -1,
                GifPaletteOptimize = GifPaletteCheck?.IsChecked ?? true,
                GifDither = GifDitherCheck?.IsChecked ?? true,
                AnimationScaleW = IsAnimationMode() ? (ParseOptionalInt(AnimationScaleWBox?.Text, 0, 4096) ?? 0) : 0,
                AnimationDuration = IsAnimationMode() ? (ParseOptionalDouble(AnimationDurationBox?.Text, 0.1, 3600) ?? 0) : 0
            };

            // RAW 模式: DNG 压缩设置 → 独立 DNG 选项字段 (QueueProcessor.ProcessDngAsync 读取)
            if ((ConversionModeCombo?.SelectedIndex ?? 0) == 2 && DngCompressionCombo != null)
            {
                var useJxl = DngCompressionCombo.SelectedIndex == 1;
                var jxlQ = ParseInt(DngJxlQualityBox?.Text, 0, 0, 100);
                options.DngCompression = useJxl ? 1 : 0;
                options.DngJxlQuality = jxlQ;
                options.DngJxlEffort = (int)(DngJxlEffortBox?.Value ?? 7);
                options.DngJxlDecodeSpeed = (int)(DngJxlDecodeSpeedBox?.Value ?? 4);
                options.DngLinear = DngLinearCombo?.SelectedIndex == 1;
                options.DngBitDepth = DngBitDepthCombo?.SelectedIndex == 0 ? 8 : 16;
                options.DngHighlightMode = DngHighlightCombo?.SelectedIndex ?? 1;
                options.DngLensCorrection = DngLensCheck?.IsChecked ?? false;
                // 兼容旧字段（供其他路径读取）
                options.JxlModular = useJxl;
                options.Lossless = !useJxl || jxlQ <= 0;
                options.Quality = useJxl ? Math.Max(jxlQ, 0) : options.Quality;
            }

            // Gain Map 的 JPEG 渐进级别由 JpegProgressiveId **直接**决定（单一真值见
            // ColorMapping/GainMapJpegCodec.ProgressiveLevelOf，由引擎 GainMap 出口消费）。
            // ⚠ 2026-09-19 删除此处原先的 `CjpegliProgressiveId = JpegProgressiveId switch …`：
            //   GainMap 路径**从不读** CjpegliProgressiveId（底图/增益图恒由 GainMapEncoder 调
            //   cjpegli 编码）⇒ 那是死代码，用户设的渐进被静默丢弃（实测 0 与 1 产物 MD5 相同）。

            return options;
        }

        private async Task<bool> AddSingleToQueue(string inputPath, string? inputBaseDir = null)
        {
            var options = await CollectOptionsFromUiAsync(inputPath);
            if (options == null) return false;

            var replaceSource = _replaceSourceEnabled
                && options.JpegEncoderChoice == Models.JpegEncoderChoice.EntropyOnly
                && (options.Format is "jpg" or "jpeg");
            if (replaceSource)
            {
                try
                {
                    SourceFileReplacement.ValidateSource(inputPath);
                }
                catch (Exception ex)
                {
                    UiLogService.Info($"替换源文件预检失败: {inputPath} — {ex.Message}\n");
                    await ShowConfirmDialogAsync(
                        Services.LocalizationService.Instance["jpeg.replace.error.title"],
                        ex.Message);
                    return false;
                }

                // 同一源文件不能在一批里重复入队：两次替换会相互踩 staging/backup，
                // 且第一项已完成时第二项的快照语义会变得不可解释。
                var fullInput = Path.GetFullPath(inputPath);
                if (_queueItems.Any(q => q.ReplaceSource && !q.IsCancelled
                        && string.Equals(Path.GetFullPath(q.InputPath), fullInput,
                            StringComparison.OrdinalIgnoreCase)))
                {
                    var msg = Services.LocalizationService.Instance["jpeg.replace.error.duplicate"] + fullInput;
                    UiLogService.Info(msg + "\n");
                    await ShowConfirmDialogAsync(
                        Services.LocalizationService.Instance["jpeg.replace.error.title"], msg);
                    return false;
                }
            }

            var outp = replaceSource
                ? Path.GetFullPath(inputPath)
                : GetOutputPath(inputPath, options.Format, inputBaseDir);
            var item = new Models.QueueItem
            {
                InputPath = inputPath,
                OutputPath = outp,
                Options = options,
                InputBaseDir = inputBaseDir,
                ReplaceSource = replaceSource,
            };

            // 生成实际将执行的命令并存入队列项（供详情窗口展示）
            item.Command = BuildQueueItemCommand(item);

            _queueProcessor.Add(item);
            _queueView.Add(item);
            _queueItems.Add(item);
            UiLogService.Info($"已添加到队列: {item.InputPath}\n");
            // 自动生成指令预览
            if (CommandText != null)
            {
                CommandText.Text = item.Command;
            }
            return true;
        }

        /// <summary>
        /// 公共 API：供 IPC 服务器或外部调用添加任务到队列（线程安全）。
        /// QueueProcessor.Add 使用 ConcurrentQueue 线程安全，可同步调用；
        /// UI 集合更新通过 Dispatcher 调度到 UI 线程。
        /// </summary>
        /// <param name="items">要入队的任务列表</param>
        /// <returns>成功入队的数量</returns>
        public int AddItemsToQueue(IReadOnlyList<Models.QueueItem> items)
        {
            if (items == null || items.Count == 0) return 0;

            var addedList = new List<Models.QueueItem>();
            foreach (var item in items)
            {
                if (string.IsNullOrWhiteSpace(item.InputPath)) continue;
                // 线程安全入队（ConcurrentQueue）
                _queueProcessor.Add(item);
                addedList.Add(item);
            }

            // UI 集合更新调度到 UI 线程（异步，不阻塞）
            if (addedList.Count > 0)
            {
                var snapshot = addedList.ToArray();
                Dispatcher.UIThread.Post(() =>
                {
                    foreach (var item in snapshot)
                    {
                        _queueView.Add(item);
                        _queueItems.Add(item);
                    }
                    UiLogService.Info($"[IPC] 已添加 {snapshot.Length} 项到队列\n");
                });
            }

            return addedList.Count;
        }

        public void StartProcessing()
        {
            // Stop() 只发取消；替换事务的提交后校验/清理可能还在跑。旧 runner 未退出时
            // 不允许重建并发信号量并启动新循环（否则新旧两队会同时碰同一个源文件）。
            if (_queueProcessor.IsRunnerActive)
            {
                UiLogService.Info(Services.LocalizationService.Instance["queue.running"] + "\n");
                return;
            }

            int concurrency = GetConcurrencyValue();
            // 重新排队已停止和失败的项目
            _queueProcessor.RequeueStoppedAndFailed(_queueItems);
            // 如果设置为保留输入目录结构，则在开始队列前为所有待处理项预先生成输出路径与所在目录，
            // 并更新每项的 OutputPath（以防用户在入队后修改了输出目录）。
            if (AppSettingsService.Current.PreserveInputFolderStructure)
            {
                foreach (var qi in _queueItems)
                {
                    try
                    {
                        // 替换源文件没有输出目录：保留结构重算会把 OutputPath 改回输出目录，
                        // 并把用户源路径从队列项上抹掉。替换项必须原样保留。
                        if (qi.ReplaceSource)
                            continue;
                        qi.OutputPath = qi.Options.GainMapCompose
                            ? GetComposeOutputPath(qi.InputPath, qi.Options.Format, null, qi.InputBaseDir)
                            : GetOutputPath(qi.InputPath, qi.Options.Format, qi.InputBaseDir);
                        var dir = Path.GetDirectoryName(qi.OutputPath);
                        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                            Directory.CreateDirectory(dir);

                        qi.Command = BuildQueueItemCommand(qi);
                        qi.Log += $"[cmd-preview] {qi.Command}\n";
                    }
                    catch { }
                }
            }

            if (!_queueProcessor.Start(concurrency))
            {
                UiLogService.Info(Services.LocalizationService.Instance["queue.running"] + "\n");
                return;
            }
            _isQueueRunning = true;
            if (StopAfterCurrentCheck?.IsChecked == true)
            {
                _queueProcessor.StopAfterCurrentQueue();
                UiLogService.Info("已设置：完成当前队列后停止\n");
            }
            if (ClearQueueButton != null)
                ClearQueueButton.IsEnabled = false;
            UiLogService.Info($"队列开始，并行: {concurrency} 个任务\n");
        }

        private void StartQueue_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            StartProcessing();
        }

        private void StopQueue_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            _queueProcessor.Stop();
            _isQueueRunning = false;
            UiLogService.Info("队列已停止\n");
            if (ClearQueueButton != null)
                ClearQueueButton.IsEnabled = true;
        }

        private void OnQueueItemUpdated(Models.QueueItem item)
        {
            _pendingQueueUiUpdates.Enqueue(item);
            if (Interlocked.Exchange(ref _queueUiUpdatePostQueued, 1) == 0)
                Dispatcher.UIThread.Post(FlushQueueUiUpdates);
        }

        private void FlushQueueUiUpdates()
        {
            Interlocked.Exchange(ref _queueUiUpdatePostQueued, 0);

            bool changed = false;
            while (_pendingQueueUiUpdates.TryDequeue(out var item))
            {
                changed = true;
                if (item.IsDeleted) RemoveQueueItemFromUi(item);
            }
            if (!changed) return;

            // Status 变更由 INotifyPropertyChanged + DataTemplate 绑定自动反映到 UI；
            // 过滤/进度只在整批处理完后刷新一次，避免逐行重建集合。
            if (ShowErrorsOnlyCheck?.IsChecked == true)
                ApplyErrorOnlyFilter();
            if (ShowWarningsOnlyCheck?.IsChecked == true)
                ApplyWarningOnlyFilter();
            if (SimpleErrorsOnlyCheck?.IsChecked == true)
                RefreshSimpleErrorFilter();
            if (SimpleWarningsOnlyCheck?.IsChecked == true)
                RefreshSimpleWarningFilter();
            if (_gainMapModeActive) RefreshGainMapProgressIfActive();

            if (!_pendingQueueUiUpdates.IsEmpty
                && Interlocked.Exchange(ref _queueUiUpdatePostQueued, 1) == 0)
                Dispatcher.UIThread.Post(FlushQueueUiUpdates);
        }

        private void RemoveQueueItemFromUi(Models.QueueItem item)
        {
            // 若该项已被标记为删除，从 UI 中移除
            var idx = _queueItems.FindIndex(x => ReferenceEquals(x, item));
            if (idx >= 0 && idx < _queueView.Count)
            {
                _queueView.RemoveAt(idx);
                _queueItems.RemoveAt(idx);
                return;
            }

            // 回退：通过**显示名**匹配清理残留项（同时清理 _queueItems 和 _queueView）
            // ⚠ 2026-09-21：原先取 `Path.GetFileName(InputPath)`。RAW 预处理会把 `InputPath` 改写成
            //   内部临时 TIFF ⇒ 「改写前加入的重复条目」(`a.CR2`) 与「改写后的本项」(`a_raw.tiff`)
            //   会得到**两个不同名字** ⇒ 残留项**清不掉**。改用 `DisplayName`（源路径优先）后两侧一致。
            var fname = item.DisplayName;
            for (int j = _queueView.Count - 1; j >= 0; j--)
            {
                if (string.Equals(_queueView[j].DisplayName, fname, StringComparison.OrdinalIgnoreCase))
                {
                    _queueView.RemoveAt(j);
                }
            }
            for (int j = _queueItems.Count - 1; j >= 0; j--)
            {
                if (string.Equals(_queueItems[j].DisplayName, fname, StringComparison.OrdinalIgnoreCase))
                {
                    _queueItems.RemoveAt(j);
                }
            }
        }

        private void OnQueueStopped(bool completedNaturally)
        {
            Dispatcher.UIThread.Post(() =>
            {
                _isQueueRunning = false;
                // UI-05：仅自然跑完才写「队列已完成」；用户点停止已在 StopQueue_Click 写「队列已停止」，
                //   不再紧跟着补一句矛盾文案。
                if (completedNaturally)
                    UiLogService.Info("队列已完成\n");
                if (ClearQueueButton != null) ClearQueueButton.IsEnabled = true;
                if (_gainMapModeActive) RefreshGainMapProgressIfActive();
            });
        }

        // ═══════════════════════════════════════════════
        // 托盘支持：公共访问器
        // ═══════════════════════════════════════════════

        /// <summary>队列是否正在运行</summary>
        public bool IsQueueRunning => _isQueueRunning;

        /// <summary>
        /// 队列计数快照，供 IPC <c>GetStatus</c> 用（2026-10-29 B4）。
        ///
        /// <para>为什么必须有它：窗口明明看得见队列，旧写法却仍把三个计数写死成 0 报给客户端
        /// （<c>IpcService.HandleGetStatus</c> 的理由是"<c>IQueueOrchestrator</c> 只暴露 IsRunning"——
        /// 那是**没窗口**那条腿的理由，不是窗口在场时的理由）。本轮它把验收脚本自己骗了一次：
        /// 第一次轮询就报"空闲"，于是把 cjpegli 写完、exiftool 还没追加元数据的中间态当成终态。</para>
        ///
        /// <para>口径与 <see cref="Models.QueueItem"/> 的单一真值谓词同源，不另发明判定：
        /// <c>total</c> 排除状态"已删除"的墓碑项；<c>completed</c> = <c>IsCompleted</c>
        /// （状态以"已完成"开头**且** <c>ExitCode==0</c>）；<c>failed</c> = <c>IsFailure</c>。
        /// ⚠ 与进度条的「队列: N/M」**不同口径**（那条看 <c>CompletedAt</c> 不看 <c>ExitCode</c>，
        /// 且把"已删除"计入分子）——语义本就不是一回事，按 P2-6 的告诫不"顺手统一"。</para>
        ///
        /// <para>必须在 UI 线程调用：IPC 的 <c>DispatchAsync</c> 已整体编组到 UI 线程（<c>IpcService.cs:276</c>）。</para>
        /// </summary>
        public (int total, int completed, int failed, bool isRunning, string? currentFile) GetQueueStatusSnapshot()
        {
            int total = 0, completed = 0, failed = 0;
            string? current = null;
            foreach (var i in _queueItems)
            {
                if (i.IsDeleted) continue;
                total++;
                if (i.IsCompleted) completed++;
                else if (i.IsFailure) failed++;
                if (i.IsProcessing) current = i.DisplayName;
            }
            return (total, completed, failed, IsQueueRunning, current);
        }

        /// <summary>允许完全退出（托盘菜单 Exit 时置 true）</summary>
        public bool AllowFullExit
        {
            get => _allowFullExit;
            set => _allowFullExit = value;
        }

        /// <summary>获取正在处理的任务数量</summary>
        public int GetProcessingCount()
        {
            return _queueItems.Count(i => i.IsProcessing);
        }

        /// <summary>暂停队列（完成当前项后停止）</summary>
        public void PauseQueue()
        {
            if (_isQueueRunning)
            {
                _queueProcessor.StopAfterCurrentQueue();
                UiLogService.Info("已请求：完成当前队列后停止\n");
            }
        }

        /// <summary>继续队列（从暂停恢复）</summary>
        public void ResumeQueue()
        {
            if (!_isQueueRunning)
            {
                int concurrency = GetConcurrencyValue();
                if (!_queueProcessor.Start(concurrency))
                {
                    UiLogService.Info(Services.LocalizationService.Instance["queue.running"] + "\n");
                    return;
                }
                _isQueueRunning = true;
                UiLogService.Info($"队列继续，并行: {concurrency} 个任务\n");
            }
        }

        private void DeleteSelected_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (QueueList?.SelectedItem is not Models.QueueItem item)
                return;
            if (item.IsProcessing)
            {
                UiLogService.Info("无法删除正在处理的任务\n");
                return;
            }

            item.IsCancelled = true;
            int idx = _queueItems.IndexOf(item);
            if (idx >= 0)
            {
                _queueItems.RemoveAt(idx);
                _queueView.Remove(item);
            }
            UiLogService.Info($"已删除: {item.DisplayName}\n");
            UpdateQueueCountLabel();
            // 筛选视图是快照集合，删除后必须按当前筛选条件重建，否则可见列表与 _queueView 脱节。
            RefreshActiveQueueFilters();
        }

        private void ShowErrorsOnly_IsCheckedChanged(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (QueueList == null) return;
            if (ShowErrorsOnlyCheck?.IsChecked == true)
            {
                if (ShowWarningsOnlyCheck?.IsChecked == true)
                    ShowWarningsOnlyCheck.IsChecked = false;
                ApplyErrorOnlyFilter();
            }
            else
                QueueList.ItemsSource = _queueView;
        }

        private void ShowWarningsOnly_IsCheckedChanged(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (QueueList == null) return;
            if (ShowWarningsOnlyCheck?.IsChecked == true)
            {
                if (ShowErrorsOnlyCheck?.IsChecked == true)
                    ShowErrorsOnlyCheck.IsChecked = false;
                ApplyWarningOnlyFilter();
            }
            else
                QueueList.ItemsSource = _queueView;
        }

        private void ApplyErrorOnlyFilter()
        {
            if (QueueList == null) return;
            var filtered = new ObservableCollection<Models.QueueItem>(
                _queueView.Where(item => item.HasError || !item.IsCompleted));
            QueueList.ItemsSource = filtered;
        }

        private void ApplyWarningOnlyFilter()
        {
            if (QueueList == null) return;
            var filtered = new ObservableCollection<Models.QueueItem>(
                _queueView.Where(item => item.IsWarning));
            QueueList.ItemsSource = filtered;
        }

        /// <summary>按当前勾选状态重建两套队列视图（删除/清空/添加后调用）。</summary>
        private void RefreshActiveQueueFilters()
        {
            if (ShowWarningsOnlyCheck?.IsChecked == true)
                ApplyWarningOnlyFilter();
            else if (ShowErrorsOnlyCheck?.IsChecked == true)
                ApplyErrorOnlyFilter();

            if (SimpleWarningsOnlyCheck?.IsChecked == true)
                RefreshSimpleWarningFilter();
            else if (SimpleErrorsOnlyCheck?.IsChecked == true)
                RefreshSimpleErrorFilter();
        }

        private void ClearQueue_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (_isQueueRunning)
            {
                UiLogService.Info("请先停止队列再清空。\n");
                return;
            }
            try
            {
                // 1. 清空处理器内部待处理队列（尚未被取走执行的任务）
                _queueProcessor.ClearPending();

                // 2. 从本地 UI 列表中移除所有非"处理中"的项（已完成/已出错/待处理等都清掉）
                int removedCount = 0;
                for (int i = _queueItems.Count - 1; i >= 0; i--)
                {
                    if (_queueItems[i].Status != "处理中")
                    {
                        _queueItems.RemoveAt(i);
                        if (i < _queueView.Count)
                            _queueView.RemoveAt(i);
                        removedCount++;
                    }
                }

                UpdateQueueCountLabel();
                RefreshActiveQueueFilters();
                UiLogService.Info(removedCount > 0
                    ? $"已清空队列中 {removedCount} 个任务"
                    : "队列中没有可清空的任务。");
            }
            catch (Exception ex)
            {
                UiLogService.Info($"清空队列失败: {ex.Message}\n");
            }
        }

        /// <summary>
        /// 为队列项构建实际将执行的完整命令行（与 QueueProcessor 调度逻辑一致）。
        /// 覆盖所有后端路径：ffmpeg / cjxl / cjpegli / djxl 管道 / avifenc 两步法 等。
        /// </summary>
        internal static string BuildQueueItemCommand(QueueItem item)
        {
            var fmt = (item.Options.Format ?? "").ToLowerInvariant();
            var inputExt = Path.GetExtension(item.InputPath).ToLowerInvariant();

            // ── JPEG 仅熵编码优化（jpegtran，无 ffmpeg 命令行）──
            // 必须排在所有单输入分支之前；FfmpegCommandBuilder 对 EntropyOnly 是硬拒绝，
            // 入队预览若走它会直接抛异常，任务根本进不了队列。
            if (item.Options.JpegEncoderChoice == Models.JpegEncoderChoice.EntropyOnly)
            {
                if (item.ReplaceSource)
                    return "[replace-source] "
                           + JpegEntropyService.BuildPreviewCommand(
                               item.InputPath, item.InputPath,
                               item.Options.JpegEntropyGainMap,
                               item.Options.JpegEntropyGainMapMetadata);
                return JpegEntropyService.BuildPreviewCommand(item.InputPath, item.OutputPath,
                    item.Options.JpegEntropyGainMap, item.Options.JpegEntropyGainMapMetadata);
            }

            // ── 两图 GainMap 合成（由产品服务执行，没有一条对应的 ffmpeg 命令行）──
            // 必须排在所有单输入分支之前：否则预览会显示成"拿底图单跑一次编码"，与实际执行相反。
            if (item.Options.GainMapCompose)
            {
                // 文案走 Loc（预览是用户可见的）；`[GainMap合成]` 前缀本身是 [tag] 口径
                var loc = Services.LocalizationService.Instance;
                string peakText = item.Options.GainMapComposePeakNits > 0
                    ? item.Options.GainMapComposePeakNits + " nits"
                    : loc["gm.peak.auto.short"];
                string chText = item.Options.GainMapComposeMultiChannel ? loc["gm.ch.3"] : loc["gm.ch.1"];
                return "[GainMap合成] " + string.Format(loc["gm.preview"],
                    Path.GetFileName(item.OutputPath), peakText, chText,
                    Math.Max(item.Options.JpegGainMapDownsample, 1),
                    item.Options.GainMapComposeEncoder ?? "auto");
            }

            // ── DNG 输出 (dngtool 编码) ──
            // D-1 2026-10-07: preview must call the SAME argument builder as the real
            // execution path (QueueProcessor.ProcessDngAsync -> RawService.EncodeToDngAsync).
            // Previously this branch kept its own copy of the judgement and had drifted
            // three ways vs the real one:
            //   1. missing `-4` for --dng-bit-depth 8 (bitDepth was not passed at all)
            //   2. missing `-jxlq` (JXL quality never emitted)
            //   3. emitted `-q {q}` -- the stale pre-2026-09-21 form that the real path
            //      deliberately abandoned as severely lossy (dngtool reads -q as demosaic
            //      quality, so it was silently reinterpreted as JXL quality 3).
            // Sharing the builder makes a second drift structurally impossible.
            if (fmt == "dng")
            {
                var useJxl = item.Options.DngCompression == 1;
                var jxlQ = item.Options.DngJxlQuality;
                // Same legacy-field compatibility shim as ProcessDngAsync.
                if (!useJxl && item.Options.JxlModular == true)
                {
                    useJxl = true;
                    jxlQ = item.Options.Lossless ? 0 : Math.Clamp(item.Options.Quality, 1, 100);
                }
                return "dngtool " + RawService.BuildEncodeToDngArguments(
                    item.InputPath, item.OutputPath,
                    compression: useJxl ? 1 : 0, jxlQuality: jxlQ,
                    linear: item.Options.DngLinear,
                    jxlEffort: item.Options.DngJxlEffort,
                    jxlDecodeSpeed: item.Options.DngJxlDecodeSpeed,
                    bitDepth: item.Options.DngBitDepth,
                    highlightMode: item.Options.DngHighlightMode,
                    threads: item.Options.Threads,
                    carryRawMetadata: Services.QueueProcessor.DngCarriesRawMetadata(item.Options),
                    lensCorrection: item.Options.DngLensCorrection,
                    suppressGps: item.Options.StripExifGps);
            }

            // ── GIF → AVIF（avifenc 两步法）──
            if (inputExt == ".gif" && fmt == "avif")
            {
                return $"[两步法] ffmpeg 提取RGBA帧 → avifenc 编码为动图AVIF";
            }

            // ── AVIF → GIF/WebP（分轨+alphamerge）──
            if (inputExt == ".avif" && (fmt == "gif" || fmt == "webp"))
            {
                return $"[两步法] ffmpeg 分轨提取颜色+alpha → alphamerge 合并编码为 {fmt.ToUpper()}";
            }

            // ── JXL 输入 ──
            if (inputExt == ".jxl")
            {
                return BuildJxlInputCommand(item.InputPath, item.OutputPath, item.Options);
            }

            // ── cjxl 后端（仅当目标格式为 jxl 时，与真实分派一致）──
            if (item.Options.EncoderBackend == EncoderBackend.Cjxl && CjxlService.IsAvailable
                && EncoderBackendCompat.IsCompatibleWith(EncoderBackend.Cjxl, item.Options.Format))
            {
                return "cjxl " + CjxlService.BuildCjxlArguments(item.InputPath, item.OutputPath, item.Options,
                    forPreview: true);
            }

            // ── Gain Map (Ultra HDR) JPEG：纯 C# GainMapEncoder + cjpegli（jpg/jpeg/jpegli 同一条专用管线；
            //    批次 E 把 jpegli 列入是表意收敛——CLI 解析期已把它归一成 jpg，见 CliParser.cs:216）──
            if (item.Options.JpegGainMap && (fmt == "jpg" || fmt == "jpeg" || fmt == "jpegli"))
            {
                var q = item.Options.Quality;
                var nits = item.Options.JpegGainMapTargetNits;
                var gmq = item.Options.JpegGainMapQuality;
                var cj = CjpegliService.IsAvailable ? " + cjpegli" : "";
                return $"[纯托管] GainMapEncoder 色调映射{cj} + 增益图打包 (峰值 {nits}nits, q={q}, prog -p {Services.ColorMapping.GainMapJpegCodec.ProgressiveLevelOf(item.Options)} (-1=none))";
            }

            // ── Gain Map AVIF：ISO-BMFF tmap 容器（IsoBmffGainMapWriter + PatchColr），同样不经 ffmpeg 编码器。
            //    ⚠ 批次 E（审阅面 2 M3）：此前预览分支只认 jpg/jpeg => avif+gainmap 的 --dry-run 打印的是
            //    普通 avif ffmpeg 命令，与实际执行的 tmap 出口失真（与 D-1 修过的 JXR 预览漂移同类）。──
            if (item.Options.JpegGainMap && fmt == "avif")
            {
                var nits = item.Options.JpegGainMapTargetNits;
                return $"[纯托管] GainMapEncoder -> AVIF tmap 容器 (IsoBmffGainMapWriter, 峰值 {nits}nits) — 不经 ffmpeg 编码器";
            }

            // ── cjpegli 后端（仅当目标格式为 jpg/jpeg 时，与真实分派一致）──
            if (item.Options.EncoderBackend == EncoderBackend.Cjpegli && CjpegliService.IsAvailable
                && EncoderBackendCompat.IsCompatibleWith(EncoderBackend.Cjpegli, item.Options.Format))
            {
                return "cjpegli " + CjpegliService.BuildCjpegliArguments(item.InputPath, item.OutputPath, item.Options);
            }

            // ── JXR 后端 (JxrEncApp 编码) ──
            // D-1 2026-10-07: the JXR backend never reaches ffmpeg. Both real exits --
            // QueueProcessor.ProcessJxrAsync and the colour-engine exit
            // RawColorPipeline.EncodeJxrViaJxrEncAppAsync -- decode to a BMP/TIFF
            // intermediate and hand it to JxrEncApp. The preview used to fall through to
            // the ffmpeg default, so a user reading `--dry-run` saw only `ffmpeg` and had
            // no way to learn that JxrEncApp (the actual encoder) would run.
            // The intermediate is a temp file whose name is only known at run time, so the
            // preview names it symbolically -- the point of the preview here is *which
            // encoder runs*, and that is now stated exactly.
            if (item.Options.EncoderBackend == EncoderBackend.Jxr
                && EncoderBackendCompat.IsCompatibleWith(EncoderBackend.Jxr, item.Options.Format))
            {
                if (!JxrService.IsAvailable)
                    return "[JXR] JxrEncApp.exe 未检测到，真实执行将失败 (JxrEncApp 未找到)";
                var jxrQuality = JxrService.ResolveQuality(item.Options.Quality, item.Options.Lossless);
                var jxrIntermediate = (item.Options.BitDepth ?? 16) > 8 ? "<tmp>/input.tiff" : "<tmp>/input.bmp";
                return "JxrEncApp " + JxrService.BuildArguments(jxrIntermediate, item.OutputPath, jxrQuality);
            }

            // ── 默认 FFmpeg ──
            var args = FfmpegCommandBuilder.BuildArguments(item.Options, item.InputPath, item.OutputPath);
            return "ffmpeg " + args;
        }

        /// <summary>构建 JXL 输入文件的实际执行命令（与 ProcessJxlInputAsync 一致）</summary>
        private static string BuildJxlInputCommand(string inputPath, string outputPath, FfmpegOptions options)
        {
            var jxlType = JxlInspector.DetectType(inputPath);
            var targetFmt = (options.Format ?? "").ToLowerInvariant();
            var isAnimated = options.AnimationFps.HasValue
                || targetFmt == "gif" || targetFmt == "apng";

            // 与 ProcessJxlInputAsync 保持一致：JXL→JXL 时跳过 djxl 重构
            // （djxl 无法输出 .jxl），按原生码流重编码路径预览
            var effectiveType = jxlType;
            if (jxlType == JxlImageType.JpegReconstruction && targetFmt == "jxl")
                effectiveType = JxlImageType.NativeCodestream;

            if (effectiveType == JxlImageType.JpegReconstruction)
            {
                if (DjxlService.IsAvailable)
                    return $"djxl \"{inputPath}\" \"{outputPath}\"";
                else
                    return "ffmpeg " + FfmpegCommandBuilder.BuildArguments(options, inputPath, outputPath);
            }

            if (effectiveType == JxlImageType.NativeCodestream)
            {
                if (isAnimated)
                {
                    var ffmpegOpts = CloneOptionsForFfmpegCommand(options);
                    return "ffmpeg " + FfmpegCommandBuilder.BuildArguments(ffmpegOpts, inputPath, outputPath);
                }

                if (DjxlService.IsAvailable)
                {
                    var usePngIntermediary =
                        (CjpegliService.IsAvailable && (targetFmt == "jpg" || targetFmt == "jpeg" || targetFmt == "jpegli"))
                        || (CjxlService.IsAvailable && targetFmt == "jxl");

                    if (usePngIntermediary)
                    {
                        if ((targetFmt == "jpg" || targetFmt == "jpeg" || targetFmt == "jpegli") && CjpegliService.IsAvailable)
                        {
                            // djxl→cjpegli 管道（优先）或 PNM 中转
                            // 注：djxl v0.12+ 不再支持 PNG 输出，与实际执行一致用 pnm (PPM/PAM 自适应)
                            return $"djxl \"{inputPath}\" --output_format=pnm - | cjpegli "
                                + CjpegliService.BuildCjpegliArguments("-", outputPath, options);
                        }
                        if (targetFmt == "jxl" && CjxlService.IsAvailable)
                        {
                            // cjxl 需要文件输入 → PNM 中转
                            return $"[两步法] djxl 解码 → 临时PNM → cjxl "
                                + CjxlService.BuildCjxlArguments("<tmp.pnm>", outputPath, options,
                                    forPreview: true);
                        }
                    }

                    // 直接管道：djxl → ffmpeg
                    // ⚠ P7d：stdin 探不到位深/alpha ⇒ 必须拿真实源文件做探测替代，否则预览里看到的命令看不到实际输出像素。
                    // ⚠ 已知不一致（未修，只登记）：预览用 `--output_format=png -f image2pipe`，而实际执行
                    //   （QueueProcessor.PipeDjxlToFfmpegAsync）用 `ppm/pam + ppm_pipe/pam_pipe` 并注入高级色彩参数。
                    //   要真同源得把管道参数拼装收拢到一处（同一个 BuildFfmpegPipeArguments），属 P7a-3 后续。
                    var pipeArgs = FfmpegCommandBuilder.BuildArguments(options, "-", outputPath, inputPath);
                    var idx = pipeArgs.IndexOf("-i \"-\"", StringComparison.Ordinal);
                    if (idx >= 0)
                        pipeArgs = pipeArgs.Substring(0, idx) + "-f image2pipe " + pipeArgs.Substring(idx);
                    return $"djxl \"{inputPath}\" --output_format=png - | ffmpeg " + pipeArgs;
                }

                // 无 djxl，回退 ffmpeg
                return "ffmpeg " + FfmpegCommandBuilder.BuildArguments(options, inputPath, outputPath);
            }

            // 未知/其他 JXL 类型：ffmpeg 直接处理
            return "ffmpeg " + FfmpegCommandBuilder.BuildArguments(options, inputPath, outputPath);
        }

        /// <summary>为命令预览生成 FFmpeg 编码器回退选项（与 QueueProcessor.CloneOptionsForFfmpeg 一致）</summary>
        private static FfmpegOptions CloneOptionsForFfmpegCommand(FfmpegOptions original)
        {
            var fmt = (original.Format ?? "").ToLowerInvariant();
            string encoder = fmt switch
            {
                "avif" => "libsvtav1",
                "jxl" => "libjxl_anim",
                "jpg" or "jpeg" or "jpegli" => "mjpeg",
                "png" or "apng" => "apng",
                "webp" => "libwebp_anim",
                "webm" => "libvpx-vp9",  // 2026-11-03: Telegram sticker (must match QueueProcessor.CloneOptionsForFfmpeg)
                _ => original.Encoder ?? ""
            };
            return new FfmpegOptions
            {
                Format = original.Format ?? "avif",
                Quality = original.Quality,
                Chroma = original.Chroma,
                BitDepth = original.BitDepth,
                ColorSpace = original.ColorSpace,
                Threads = original.Threads,
                MetadataMode = original.MetadataMode,
                Encoder = encoder,
                EncoderBackend = EncoderBackend.Ffmpeg,
                Lossless = original.Lossless,
                AnimationFps = original.AnimationFps,
                AnimationLoop = original.AnimationLoop,
                GifPaletteOptimize = original.GifPaletteOptimize,
                GifDither = original.GifDither,
                AnimationScaleW = original.AnimationScaleW,
                AvifStillPicture = false,
                AvifCpuUsed = original.AvifCpuUsed,
                AvifRowMt = original.AvifRowMt,
                AvifTune = original.AvifTune,
                AvifPreset = original.AvifPreset,
                JxlEffort = original.JxlEffort,
                JxlModular = original.JxlModular,
                PngPred = original.PngPred,
                PngOptimizer = original.PngOptimizer,
                WebpPreset = original.WebpPreset,
                WebpCompressionLevel = original.WebpCompressionLevel,
                JpegHuffman = original.JpegHuffman,
                JpegDct = original.JpegDct,
                JpegProgressiveId = original.JpegProgressiveId,
                JxlPreserveUltrahdr = original.JxlPreserveUltrahdr,
                JpegGainMap = original.JpegGainMap,
                JpegGainMapQuality = original.JpegGainMapQuality,
                JpegGainMapTargetNits = original.JpegGainMapTargetNits,
                JpegGainMapDownsample = original.JpegGainMapDownsample,
                JpegGainMapMultiChannel = original.JpegGainMapMultiChannel,
                JpegGainMapBaseGamut = original.JpegGainMapBaseGamut,
                JpegGainMapMetadata = original.JpegGainMapMetadata,
                TiffCompressionAlgo = original.TiffCompressionAlgo,
                EnableThumbnail = original.EnableThumbnail,
                ThumbnailLongEdge = original.ThumbnailLongEdge,
                ThumbnailQuality = original.ThumbnailQuality,
            };
        }

        private void QueueList_DoubleTapped(object? sender, Avalonia.Input.TappedEventArgs e)
        {
            if (QueueList?.SelectedItem is Models.QueueItem item)
            {
                var command = string.IsNullOrEmpty(item.Command)
                    ? BuildQueueItemCommand(item)
                    : item.Command;
                var win = new ProgressWindow(item, command);
                win.Show();
            }
        }

        private void RemoveMediaFile_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (MediaFileList?.SelectedIndex is int idx and >= 0 && idx < _mediaFiles.Count)
            {
                _mediaFiles.RemoveAt(idx);
                UpdateMediaFileCount();
            }
        }

        /// <summary>
        /// 清空已选文件的唯一实现：完整模式的「清空文件」按钮与简洁模式覆盖层共用它
        /// （覆盖层的宗旨是"操作都落在高级模式上"，不允许自己维护第二套清空语义）。
        /// </summary>
        private void ClearSelectedMediaLists()
        {
            _mediaFiles.Clear();
            _selectedFiles.Clear();
            _selectedFileBaseDirs.Clear();
            UpdateMediaFileCount();
        }

        private void ClearMediaFiles_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            ClearSelectedMediaLists();
        }

        private void ClearFiles_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            _mediaFiles.Clear();
            _selectedFiles.Clear();
            _selectedFileBaseDirs.Clear();
            UpdateMediaFileCount();
        }

        private void MediaFileList_DoubleTapped(object? sender, Avalonia.Input.TappedEventArgs e)
        {
            if (MediaFileList?.SelectedItem is string path && !string.IsNullOrWhiteSpace(path))
            {
                var win = new ImageDetailWindow(path, null);
                win.Show(this);
            }
        }

        private void UpdateMediaFileCount()
        {
            if (MediaFileCount != null)
                MediaFileCount.Text = $"共 {_mediaFiles.Count} 个文件";
            if (MediaEmptyHint != null)
                MediaEmptyHint.IsVisible = _mediaFiles.Count == 0;
        }

        private void AddToMediaFiles(IEnumerable<string> files)
        {
            foreach (var f in files)
            {
                if (!_mediaFiles.Contains(f))
                    _mediaFiles.Add(f);
            }
        }

        private void ColorSpaceCombo_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (_suppressOptionEvents) return;

            _colorSpaceResetPending = false;
            UpdateColorOptionResetHint(null, null, null);
            var cs = ColorSpaceCombo?.SelectedItem as string;
            if (string.IsNullOrWhiteSpace(cs) || cs == "auto")
            {
                ClearColorConflict();
                UpdateAdvancedColorControls();
                return;
            }

            // 自动填充高级参数以匹配快速选择（委托 ColorSpaceRegistry 单一来源，避免映射表重复漂移）
            var (primaries, trc, matrix) = ColorSpaceRegistry.FfmpegTokens(cs);

            if (primaries != null && ColorPrimariesCombo != null)
                SelectComboItem(ColorPrimariesCombo, primaries);
            if (trc != null && ColorTrcCombo != null)
                SelectComboItem(ColorTrcCombo, trc);
            if (matrix != null && ColorMatrixCombo != null)
                SelectComboItem(ColorMatrixCombo, matrix);

            // HDR (BT.2020 PQ/HLG / P3 PQ) → 自动位深联动。先用缓存/保守值立即落一次，
            // 真正的 ffprobe 放到线程池；结果回来再校正，不在 UI 线程 WaitForExit。
            var isHdrCs = cs is "BT.2020 PQ" or "BT.2020 HLG" or "P3 PQ";
            if (isHdrCs && BitDepthCombo != null)
            {
                ApplyHdrBitDepth(ProbeCurrentSourceBitDepth());
                _ = RefreshSourceBitDepthAsync(cs);
            }

            // ── Gain Map 联动: HDR+JPEG → 建议 RGB 增益图 ──
            if (isHdrCs)
            {
                var fmt = FormatCombo?.SelectedItem as string ?? "";
                if (fmt == "JPEG" && JpegGainMapTypeCombo != null
                    && UseAdvancedCodec?.IsChecked == true)
                {
                    // HDR+JPEG: RGB增益图色彩更准（若用户未手动选择则自动切 RGB）
                    if (JpegGainMapTypeCombo.SelectedIndex == 0)
                    {
                        JpegGainMapTypeCombo.SelectedIndex = 1;  // RGB 增益图
                        if (LogText != null)
                            UiLogService.Info("[GainMap] HDR 输出建议使用 RGB 增益图以获得更优色彩\n");
                    }
                }
            }

            // Gain Map 面板可见性依赖 HDR 色彩
            UpdateGainMapPanelVisibility();

            DetectColorConflicts();
            UpdateAdvancedColorControls();

            // ── ICC 联动: 同步烘焙目标空间 + 更新模式2提示（只更标签，不动单选选中态）──
            // 2026-11-14 起：色彩空间/格式/HDR 等任何操作都**不再自动切换**策略单选——
            //   只要用户没手动点过四个单选，就一直停在「推荐」。显式策略（CarryIcc/BakeCicpOnly/Manual）
            //   只由用户点击或预设显式记录的 ColorStrategy 改变（见 SetColorStrategyRadio）。
            UpdateIccCarryLabel();
        }

        /// <summary>更新模式2(CarryIcc)的提示</summary>
        private void UpdateIccCarryLabel()
        {
            if (IccInfoLabel == null) return;
            var cs = ColorSpaceCombo?.SelectedItem as string;
            if (string.IsNullOrWhiteSpace(cs) || cs == "auto")
                cs = "sRGB（默认）";
            IccInfoLabel.Text = $"将保留源 ICC（如有），否则自动嵌入 {cs} 标准 ICC";
        }

        /// <summary>更新 CICP 格式兼容性提示</summary>
        private void UpdateCicpHint()
        {
            if (_currentCapabilities == null) return;
            var note = _currentCapabilities.CicpNote;
            if (!string.IsNullOrWhiteSpace(note) && IccInfoLabel != null
                && IccModeCarry?.IsChecked != true && IccModeBake?.IsChecked != true)
            {
                // 只在非 ICC 模式下显示 CICP 提示（ICC 模式下 IccInfoLabel 已有内容）
                IccInfoLabel.Text = $"📋 {note}";
                if (IccFilePanel != null) IccFilePanel.IsVisible = true;
            }
        }

        /// <summary>选择 ComboBox 中匹配的项</summary>
        private static void SelectComboItem(ComboBox combo, string value)
        {
            for (int i = 0; i < combo.Items.Count; i++)
            {
                if ((combo.Items[i] as string) == value)
                { combo.SelectedIndex = i; return; }
            }
        }

        /// <summary>读取已缓存的源位深；未命中返回 8，绝不在 UI 线程启动 ffprobe。</summary>
        private int ProbeCurrentSourceBitDepth()
        {
            if (TryGetCachedSourceBitDepth(out var bd))
            {
                _lastProbedSourceBitDepth = bd;
                return bd;
            }
            return 8;
        }

        private bool TryGetCachedSourceBitDepth(out int bitDepth)
        {
            bitDepth = 0;
            var input = _inputPath;
            if (string.IsNullOrWhiteSpace(input) || !File.Exists(input)) return false;
            try
            {
                var fi = new FileInfo(input);
                if (_probeCacheBitDepth > 0
                    && string.Equals(_probeCachePath, input, StringComparison.OrdinalIgnoreCase)
                    && _probeCacheLength == fi.Length
                    && _probeCacheWriteUtc == fi.LastWriteTimeUtc)
                {
                    bitDepth = _probeCacheBitDepth;
                    return true;
                }
            }
            catch { }
            return false;
        }

        private void ApplyHdrBitDepth(int sourceBd)
        {
            if (BitDepthCombo == null) return;

            var currentBd = BitDepthCombo.SelectedItem as string;
            // 确定目标位深: 不低于10bit, 匹配源位深, 不超格式上限
            int targetBd = sourceBd switch
            {
                <= 8 => 10,             // 源≤8bit → 至少升到10bit
                10 => 10,               // 源10bit → 保持10bit
                12 => 12,               // 源12bit → 保持12bit
                _ => 16                 // 源16bit+ → 保持16bit
            };
            int maxBd = _currentCapabilities?.SupportedBitDepths?.DefaultIfEmpty(8).Max() ?? 8;
            int effectiveBd = Math.Min(targetBd, maxBd);

            var bdStr = effectiveBd switch { <= 8 => "8", 10 => "10", 12 => "12", _ => "16" };
            if (currentBd == "auto" || currentBd == "8" || effectiveBd > (int.TryParse(currentBd, out var cb) ? cb : 8))
                SelectComboItem(BitDepthCombo, bdStr);

            // 记录源位深用于冲突检测
            _lastProbedSourceBitDepth = sourceBd;
        }

        /// <summary>
        /// 后台探测源位深并回填 HDR 位深联动。探测按“路径 + 长度 + mtime”缓存，
        /// 同一文件重复切格式/色域不会反复起 ffprobe。
        /// </summary>
        private async Task RefreshSourceBitDepthAsync(string colorSpace)
        {
            var input = _inputPath;
            if (string.IsNullOrWhiteSpace(input) || !File.Exists(input)) return;

            if (TryGetCachedSourceBitDepth(out var cached))
            {
                if (string.Equals(ColorSpaceCombo?.SelectedItem as string, colorSpace, StringComparison.Ordinal))
                {
                    ApplyHdrBitDepth(cached);
                    DetectColorConflicts();
                }
                return;
            }

            var ffprobe = System.IO.Path.Combine(
                System.IO.Path.GetDirectoryName(AppSettingsService.Current.FfmpegPath) ?? "",
                "ffprobe.exe");
            if (!File.Exists(ffprobe)) return;

            // UI-06：新一轮探测开始前先取消在途探测（旧代 ffprobe 连带终止，不再只丢结果）；
            //   旧句柄 Dispose。超时仍由本次 CTS 的 CancelAfter(3s) 兜住。
            try { _probeCts?.Cancel(); } catch { }
            try { _probeCts?.Dispose(); } catch { }
            var myProbeCts = new System.Threading.CancellationTokenSource();
            myProbeCts.CancelAfter(System.TimeSpan.FromSeconds(3));
            _probeCts = myProbeCts;

            var generation = ++_probeGeneration;
            var localCt = myProbeCts.Token;
            var bitDepth = await Task.Run(() => ProbeSourceBitDepthBlocking(input, ffprobe, localCt));

            // 不假设 await 一定回到 UI 线程；统一 Post 回 UI 再碰控件。
            Dispatcher.UIThread.Post(() =>
            {
                // 回灌整体包 try/catch（UI-06）：窗口关闭后碰已释放控件不得抛未捕获异常。
                try
                {
                    // 旧代探测不覆盖新选择；输入也必须在 await 期间没换。
                    if (generation != _probeGeneration) return;
                    if (!string.Equals(_inputPath, input, StringComparison.OrdinalIgnoreCase)) return;
                    if (!string.Equals(ColorSpaceCombo?.SelectedItem as string, colorSpace, StringComparison.Ordinal)) return;

                    if (bitDepth > 0)
                    {
                        try
                        {
                            var fi = new FileInfo(input);
                            _probeCachePath = input;
                            _probeCacheLength = fi.Length;
                            _probeCacheWriteUtc = fi.LastWriteTimeUtc;
                            _probeCacheBitDepth = bitDepth;
                        }
                        catch { }
                        ApplyHdrBitDepth(bitDepth);
                        DetectColorConflicts();
                    }
                }
                catch { }
            });
        }

        /// <summary>线程池上的同步 ffprobe：UI 线程永远不等待它。ct 同时承担 3s 超时与代际/窗口关闭取消。</summary>
        private static int ProbeSourceBitDepthBlocking(string input, string ffprobe, System.Threading.CancellationToken ct)
        {
            try
            {
                using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = ffprobe,
                    Arguments = $"-v error -select_streams v:0 -show_entries stream=bits_per_raw_sample -of csv=p=0 \"{input}\"",
                    RedirectStandardOutput = true,
                    StandardOutputEncoding = System.Text.Encoding.UTF8,
                    RedirectStandardError = true,
                    StandardErrorEncoding = System.Text.Encoding.UTF8,
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
                if (p == null) return 8;

                // 先挂读取任务、再等退出；ct（3s 超时或代际/窗口关闭取消）触发即 kill，避免线程池被畸形文件拖住。
                var outTask = p.StandardOutput.ReadToEndAsync();
                var errTask = p.StandardError.ReadToEndAsync();
                try
                {
                    p.WaitForExitAsync(ct).GetAwaiter().GetResult();
                }
                catch (System.OperationCanceledException)
                {
                    try { p.Kill(entireProcessTree: true); } catch { }
                    var why = ct.IsCancellationRequested ? "被取消" : "超时（3s）";
                    var bdMsg = $"[bitdepth] ffprobe 位深探测{why} ⇒ 已终止：{System.IO.Path.GetFileName(input)}（按 8bit 处理）";
                    System.Diagnostics.Trace.WriteLine(bdMsg);
                    UiLogService.Warn(bdMsg);
                    return 8;
                }

                string output;
                try { output = outTask.GetAwaiter().GetResult().Trim(); } catch { output = ""; }
                try { errTask.GetAwaiter().GetResult(); } catch { }
                if (int.TryParse(output, out var bd) && bd > 0) return bd;
                return 8;
            }
            catch { return 8; }
        }

        private void UseAdvancedColor_IsCheckedChanged(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (AdvancedColorPanel != null) AdvancedColorPanel.IsVisible = UseAdvancedColor?.IsChecked == true;
            // Gain Map 面板可见性依赖 HDR 色彩判断（高级参数中的 PQ/HLG 传输函数）
            UpdateGainMapPanelVisibility();
            DetectColorConflicts();
            RegenerateCommand();
        }

        /// <summary>
        /// 根据「格式承载能力 + HDR 色彩 (PQ/HLG)」刷新 Gain Map 面板。
        /// 唯一真值是 <see cref="GainMapEncoder.FormatCarriesGainMap"/>（jpg/jpeg/jpegli/avif/jxl），
        /// 本函数不再手写格式列表；AVIF/JXL 的 metadata 只留 ISO（XMP/both 后端本就拒绝），
        /// JXL v1 的 jhgm 只支持 sRGB 底图 ⇒ 底图下拉禁用并归零。
        /// </summary>
        private void UpdateGainMapPanelVisibility()
        {
            var fmt = NormalizeFormat(FormatCombo?.SelectedItem as string);
            var carries = GainMapEncoder.FormatCarriesGainMap(fmt);
            var hdrOn = JpegGainMapCheck?.IsChecked == true;

            if (JpegGainMapPanel != null)
                JpegGainMapPanel.IsVisible = carries && hdrOn;
            if (!carries) return;

            var jpegLike = fmt is "jpg" or "jpeg" or "jpegli";
            var jxl = fmt == "jxl";

            if (JpegGainMapMetadataLabel != null) JpegGainMapMetadataLabel.IsVisible = jpegLike;
            if (JpegGainMapMetadataNote != null) JpegGainMapMetadataNote.IsVisible = jpegLike;
            if (JpegGainMapMetadataCombo != null)
            {
                JpegGainMapMetadataCombo.IsVisible = jpegLike;
                // 隐藏控件不得带着 xmp/both 继续参与命令行：归一到 ISO 默认档。
                if (!jpegLike && JpegGainMapMetadataCombo.SelectedIndex != 0)
                    JpegGainMapMetadataCombo.SelectedIndex = 0;
            }

            if (JpegGainMapBaseCombo != null)
            {
                // JXL v1 只有 sRGB 底图；AVIF/JPEG 仍可自由选 Rec.2020 SDR 底。
                JpegGainMapBaseCombo.IsEnabled = !jxl;
                if (jxl && JpegGainMapBaseCombo.SelectedIndex != 0)
                    JpegGainMapBaseCombo.SelectedIndex = 0;
            }
        }

        private void UseAdvancedCodec_IsCheckedChanged(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (AdvancedCodecPanel != null) AdvancedCodecPanel.IsVisible = UseAdvancedCodec?.IsChecked == true;
            UpdateJpegliProgressiveConflictHint();

        }

        /// <summary>

        /// 显示/收起 JPEG LI 面板里「渐进档 vs 固定 Huffman 码表」的冲突提示。
        /// <para>
        /// 冲突是真的、且不可两全：cjpegli 的 <c>--fixed_code</c> 只接受 <c>-p 0</c>（实测
        /// <c>--fixed_code</c> 配 <c>-p 1/2</c> 或不配 <c>-p</c> ⇒ 退出码 1、零产物），而取消勾选
        /// 「优化 Huffman 编码」就是发 <c>--fixed_code</c> ⇒ <see cref="CjpegliService.BuildCjpegliArguments"/>
        /// 只能把上面的渐进档降成 <c>-p 0</c>。本行只负责**把这件事说出来**，不改这个降级。
        /// </para>
        /// <para>
        /// 判据要同时成立：高级编码选项已勾选（未勾时采集侧恒按 optimize=true 走，不冲突）、
        /// Huffman 优化被取消、且渐进档**不是**「基线」（「自动」也计入：它等于不传 <c>-p</c>，
        /// 而 cjpegli 自身默认是 <c>-p 2</c>，被降成 0 同样是行为变化）。
        /// 显隐还看 <c>JpegliCodecPanel</c> 本身，避免面板没露出时留一条看不懂的灰字。
        /// </para>
        /// </summary>
        private void UpdateJpegliProgressiveConflictHint()
        {
            if (JpegliProgConflictHint == null) return;
            var conflict = UseAdvancedCodec?.IsChecked == true
                           && JpegliCodecPanel?.IsVisible == true
                           && JpegliOptimizeCheck?.IsChecked != true
                           && JpegliProgressiveCombo?.SelectedIndex != 1;
            JpegliProgConflictHint.IsVisible = conflict;
        }

        /// <summary>检测色彩选项冲突并在 UI 中报告</summary>
        private void DetectColorConflicts()
        {
            if (ColorConflictLabel == null) return;
            var conflicts = new List<string>();
            var cs = ColorSpaceCombo?.SelectedItem as string;
            var fmt = FormatCombo?.SelectedItem as string ?? "";

            // 冲突1: HDR→SDR
            if (cs is "BT.2020 PQ" or "BT.2020 HLG" or "P3 PQ")
            {
                if (fmt is "JPEG" or "WebP" or "GIF" or "BMP")
                    conflicts.Add($"⚠ HDR({cs})→{fmt}(SDR)：将自动应用色调映射降级");
            }

            // ── 冲突2 已拆除（2026-11-14 色彩 UI 联动审计，COLOR_UI_LINKAGE_AUDIT）─────────
            // 旧代码用同一个 `isBaking = IccModeBake || IccModeBakeOnly` 布尔，把
            // 「仅CICP(BakeCicpOnly)」与「手动(BakeOnly/Manual)」的精确三元组
            // （primaries/trc/matrix）一起 IsEnabled=false。这是**纯策略副作用锁**，不是真实冲突：
            //   · Manual 策略的契约就是"完全按你指定的色彩空间 + 基准/传递/矩阵(联动可微调)处理"
            //     （Models/ColorStrategy.cs 的 Manual 注释），三元组正是它的输入 ⇒ 旧版把 Manual
            //     自己要用的三个字段锁死，用户反而调不动；
            //   · 仅CICP 策略"不写 ICC、仅用 CICP 标记"，而 CICP 载荷本身就是这三元组
            //     （color_primaries/color_trc/color_matrix）⇒ 锁掉它等于锁掉该策略的全部标定输入。
            // 三元组与快速色彩空间若失配，已由 UpdateAdvancedColorValidation 里
            // ColorSpaceRegistry.ValidateCicpTriple 给**非阻拦橙色告警**（仍按用户选择执行），
            // 无需硬锁。故这里不再触碰三元组 IsEnabled——它恒为可用（XAML 默认 true），
            // 可见性由 UseAdvancedColor 开关的 AdvancedColorPanel 控制。
            // ⚠ 注意：UpdateIccPreview 里的 `isBake = Bake || BakeOnly` 是**合法**复用——
            //   两个策略都会真做像素转换（zscale），那里只是判断"要不要显示转换预览"，不锁任何控件。

            // 冲突3: HDR + 目标格式位深限制
            if (cs is "BT.2020 PQ" or "BT.2020 HLG" or "P3 PQ")
            {
                var bdStr = BitDepthCombo?.SelectedItem as string;
                int.TryParse(bdStr, out var selBd);
                var fmtMaxBd = _currentCapabilities?.SupportedBitDepths?.DefaultIfEmpty(8).Max() ?? 8;

                if (fmtMaxBd <= 8)
                    conflicts.Add($"⚠ {fmt} 仅支持 8-bit，HDR 精度将损失（仍可继续）");
                else if (_lastProbedSourceBitDepth > fmtMaxBd)
                    conflicts.Add($"⚠ 源 {_lastProbedSourceBitDepth}-bit → 目标最大 {fmtMaxBd}-bit，将下采样");
                else if (selBd == 8 && _lastProbedSourceBitDepth > 8)
                    conflicts.Add($"⚠ 源 {_lastProbedSourceBitDepth}-bit，手动 8-bit 将损失精度");
            }

            // 烘焙目标现与输出色彩空间同源（均来自 ColorSpaceCombo），无需再校验二者不匹配。

            if (conflicts.Count > 0)
            {
                ColorConflictLabel.Text = string.Join("\n", conflicts);
                ColorConflictLabel.IsVisible = true;
                ColorConflictLabel.Foreground = Avalonia.Media.Brushes.Orange;
            }
            else { ClearColorConflict(); }
        }

        private void ClearColorConflict()
        {
            if (ColorConflictLabel != null)
            { ColorConflictLabel.Text = ""; ColorConflictLabel.IsVisible = false; }
        }

        /// <summary>仅「手动」策略：用户改三元组时实时校验 CICP 组合，非阻拦告警（仍按选择执行）。</summary>
        /// <summary>`auto`（下拉首项，= 不指定）归一为 <c>null</c>；其余原样返回。</summary>
        /// <remarks>
        /// 2026-10-04 设计裁定：模式 1 允许三个下拉取 `auto`（走自动默认）；模式 2/3/4 必须手动指定。
        /// 提交路径（`BuildOptionsFromUi`）与校验路径共用本函数 ⇒ "auto == 没指定"只有一处口径。
        /// </remarks>
        private static string? AutoToNull(string? v)
            => string.IsNullOrWhiteSpace(v) || v.Equals("auto", StringComparison.OrdinalIgnoreCase) ? null : v;

        private void UpdateAdvancedColorValidation()
        {
            if (ColorConflictLabel == null) return;
            var strategy = GetColorStrategy();
            // ── 模式 2/3/4：精确参数**必须手动指定**（2026-10-04 设计裁定）──
            //    模式 1（Recommended）允许 auto —— 由引擎按目标容器能力给自动默认
            //    （RAW→图片：能承载 BT.2020 ⇒ BT.2020，否则 sRGB/BT.709）。
            if (strategy != Models.ColorStrategy.Recommended)
            {
                var miss = new List<string>();
                if (AutoToNull(ColorPrimariesCombo?.SelectedItem as string) == null) miss.Add("原色");
                if (AutoToNull(ColorTrcCombo?.SelectedItem as string) == null) miss.Add("传递函数");
                if (AutoToNull(ColorMatrixCombo?.SelectedItem as string) == null) miss.Add("矩阵");
                if (miss.Count > 0)
                {
                    ColorConflictLabel.Text = $"⚠ 模式 2/3/4 需手动指定：{string.Join("、", miss)}（当前为 auto）";
                    ColorConflictLabel.IsVisible = true;
                    ColorConflictLabel.Foreground = Avalonia.Media.Brushes.Orange;
                    return;
                }
            }
            // 模式 4（Manual）沿用既有的三元组合法性校验
            if (strategy != Models.ColorStrategy.Manual) { ClearColorConflict(); return; }
            var warn = ColorSpaceRegistry.ValidateCicpTriple(
                AutoToNull(ColorPrimariesCombo?.SelectedItem as string),
                AutoToNull(ColorTrcCombo?.SelectedItem as string),
                AutoToNull(ColorMatrixCombo?.SelectedItem as string));
            if (warn != null)
            {
                ColorConflictLabel.Text = "⚠ " + warn + "（仍按你的选择执行）";
                ColorConflictLabel.IsVisible = true;
                ColorConflictLabel.Foreground = Avalonia.Media.Brushes.Orange;
            }
            else ClearColorConflict();
        }

        // ═══════════════════════════════════════════════
        //  ICC 色彩管理 — 事件处理
        // ═══════════════════════════════════════════════

        private void IccMode_Changed(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            // 已通过 InitControls 中的事件 lambda 绑定处理
        }

        private void UpdateIccPanelVisibility()
        {
            var strategy = GetColorStrategy();
            // 源/烘焙目标子面板已废弃（源恒自动检测；目标取主色域下拉）→ 隐藏。
            if (IccBakePanel != null) IccBakePanel.IsVisible = false;
            if (IccFilePanel != null) IccFilePanel.IsVisible = strategy == Models.ColorStrategy.CarryIcc;
            if (strategy == Models.ColorStrategy.CarryIcc && IccInfoLabel != null)
                UpdateIccCarryLabel(); // 动态显示当前色彩空间对应的 ICC 类型

            // 携带/仅CICP：色彩空间锁定（源为准）；推荐/手动：按格式能力启用。
            // ⚠ 但「快速选择」本身不能一起锁死：BT.2020 PQ 会自动把 ICC 模式切到仅CICP（BakeCicpOnly），
            //   若这里同时禁用它，用户就永远回不到 sRGB/BT.709（自锁）。显式目标（非 auto）一律允许切换；
            //   只有 auto（跟随源）时才按策略锁定。
            if (ColorSpaceCombo != null)
            {
                bool locked = strategy is Models.ColorStrategy.CarryIcc or Models.ColorStrategy.BakeCicpOnly;
                // 仅CICP 的快速选择就是烘焙目标，必须可改（含 auto 起步）；携带 ICC 仍以源为准，保持锁定。
                bool editableTarget = strategy == Models.ColorStrategy.BakeCicpOnly;
                ColorSpaceCombo.IsEnabled = (!locked || editableTarget)
                    && (_currentCapabilities is null || _currentCapabilities.SupportedColorSpaces.Count > 0);
            }

            // 仅CICP（策略3）：格式不支持 CICP 时禁用该单选；任意 GainMap 承载格式开启时例外可用。
            bool gainMapOn = JpegGainMapCheck?.IsChecked == true
                && GainMapEncoder.FormatCarriesGainMap(NormalizeFormat(FormatCombo?.SelectedItem as string));
            if (IccModeBake != null)
                IccModeBake.IsEnabled = (_currentCapabilities?.SupportsCicp ?? true) || gainMapOn;

            UpdateIccPreview();
            UpdateIccCompatibility();
            DetectColorConflicts();
            // ⚠ 2026-10-04：策略切换（模式 1 ↔ 2/3/4）会改变「精确参数是否**必须手动指定**」的判定
            //   ⇒ 本函数被 4 个策略单选的 IsCheckedChanged 调用，在此一并刷新校验（单点接线，避免漏接）。
            UpdateAdvancedColorValidation();
        }

        private async void BrowseIcc_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel?.StorageProvider == null) return;

            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "选择 ICC 配置文件",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("ICC 配置文件") { Patterns = new[] { "*.icc", "*.icm" } },
                    new FilePickerFileType("所有文件") { Patterns = new[] { "*" } }
                }
            });

            if (files != null && files.Count > 0)
            {
                _iccFilePath = files[0].Path.LocalPath;
                if (IccPathBox != null) IccPathBox.Text = _iccFilePath;

                // 解析 ICC 文件信息
                if (IccProfileService.IsValidIccProfile(_iccFilePath))
                {
                    var info = IccProfileService.ParseInfo(_iccFilePath);
                    if (IccInfoLabel != null)
                        IccInfoLabel.Text = info?.ToString() ?? "有效的 ICC 配置文件";
                }
                else
                {
                    if (IccInfoLabel != null)
                        IccInfoLabel.Text = Services.LocalizationService.Instance["icc.invalid.file"];
                }

                UpdateIccPreview();
                RegenerateCommand();
            }
        }

        private void ClearIcc_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            _iccFilePath = null;
            if (IccPathBox != null) IccPathBox.Text = "";
            if (IccInfoLabel != null) IccInfoLabel.Text = "";
            UpdateIccPreview();
            RegenerateCommand();
        }

        private void IccHelp_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            var msg = "🎨 ICC 色彩管理帮助\n\n" +
                "策略（从上到下）：\n" +
                "  • 推荐（默认）：优先写 CICP（容器可写且目标空间可精确命名时只写 CICP）；\n" +
                "    只有 CICP 无法正确承载时，才携带源 ICC 或生成标准 ICC 兜底。\n" +
                "  • 携带 ICC：像素零改动；源有 ICC 则保留，源无 ICC 时按源 CICP 或隐含 sRGB 生成标准 ICC，并保留 CICP 标注；\n" +
                "    若容器不能同时承载 ICC+CICP（JXL 等）或出口不写 ICC（静态 AVIF），则拒绝而不是静默降级。\n" +
                "  • 仅 CICP：把像素烘焙到目标色彩空间，只写 CICP，不嵌入 ICC。\n" +
                "  • 手动：按下方「精确色彩参数」的基准/传递/矩阵烘焙，并同时写 CICP 与 ICC（双标定）。\n\n" +
                "注意：\n" +
                "  - 需要查看器支持 ICC，或对应容器/编码支持 CICP，才能正确显示。\n" +
                "  - 显示器 ICC（mntr）适合软校样；烘焙到标准色域请使用标准色彩空间配置。\n" +
                "  - 烘焙会永久改变像素值，不可逆。\n" +
                "  - AVIF/JXL 的 ICC 嵌入依赖 FFmpeg ≥ 7.0 + lcms2；AVIF 静态出口当前不写 ICC。";
            UiLogService.Info(msg + "\n");
        }

        private void IccSourceSpace_Changed(object? sender, SelectionChangedEventArgs e)
        {
            UpdateIccPreview();
            RegenerateCommand();
        }

        private void UpdateIccPreview()
        {
            if (IccPreviewText == null) return;

            var isBake = IccModeBake?.IsChecked == true || IccModeBakeOnly?.IsChecked == true;
            if (!isBake)
            {
                IccPreviewText.Text = "";
                return;
            }

            var srcName = IccSourceSpaceCombo?.SelectedIndex > 0
                ? IccSourceSpaceCombo?.SelectedItem as string ?? "auto"
                : "auto（从文件检测）";
            var dstName = GetIccTargetSpace();

            IccPreviewText.Text = $"转换预览:\n  {srcName}  ──zscale──▶  {dstName}";
        }

        private void UpdateIccCompatibility()
        {
            if (IccCompatPanel == null || IccCompatText == null) return;

            var isAnyActive = IccModeCarry?.IsChecked == true
                || IccModeBake?.IsChecked == true
                || IccModeBakeOnly?.IsChecked == true;

            if (!isAnyActive)
            {
                IccCompatPanel.IsVisible = false;
                return;
            }

            var fmt = NormalizeFormat(FormatCombo?.SelectedItem as string);
            var isEmbed = IccModeCarry?.IsChecked == true || IccModeBakeOnly?.IsChecked == true;

            var nativeFormats = new[] { "jpg", "jpeg", "png", "tiff" };
            var iccgenFormats = new[] { "avif", "jxl", "webp" };

            if (isEmbed)
            {
                if (Array.Exists(nativeFormats, f => f == fmt))
                    IccCompatText.Text = $"✅ {fmt.ToUpper()} — 原生支持 ICC 嵌入";
                else if (Array.Exists(iccgenFormats, f => f == fmt))
                    IccCompatText.Text = $"⚠️ {fmt.ToUpper()} — 通过 iccgen 滤镜嵌入（需 FFmpeg ≥ 7.0 + lcms2）";
                else
                    IccCompatText.Text = $"❌ {fmt.ToUpper()} — 不支持 ICC 嵌入";
            }
            else
            {
                IccCompatText.Text = $"🔥 烘焙模式 — 像素将被转换，无需 ICC 读取支持";
            }

            IccCompatPanel.IsVisible = true;
        }

        private void UpdateAdvancedColorControls()
        {
            // 顶部“色彩空间”= auto 时，下面的原色/传递函数/矩阵必须同步回到 auto；
            // 旧实现把 null 映射成 bt709/iec61966-2-1/bt709，导致 UI 显示 auto、实际却是显式 SDR 目标
            // （HDR 源因此被当成“用户已指定 SDR”而丢失自动 HDR 路径）。
            var cs = ColorSpaceCombo?.SelectedItem as string;
            if (string.IsNullOrWhiteSpace(cs) || cs.Equals("auto", StringComparison.OrdinalIgnoreCase))
            {
                SetComboSelection(ColorPrimariesCombo, "auto");
                SetComboSelection(ColorTrcCombo, "auto");
                SetComboSelection(ColorMatrixCombo, "auto");
            }
            else
            {
                // 委托 ColorSpaceRegistry 单一来源（修正旧硬编码对 BT.2020 HLG 误填 smpte2084 的 bug）。
                var (p, t, m) = ColorSpaceRegistry.FfmpegTokens(cs);
                SetComboSelection(ColorPrimariesCombo, p ?? "auto");
                SetComboSelection(ColorTrcCombo, t ?? "auto");
                SetComboSelection(ColorMatrixCombo, m ?? "auto");
            }
            RegenerateCommand();
        }

        /// <summary>
        /// 高级色彩参数联动: 选择 primaries 时自动补全匹配的 trc/matrix。
        /// 仅在 trc/matrix 仍是旧值 (未手动改过) 时更新, 避免覆盖用户手动选择。
        /// </summary>
        private void AutoLinkColorParameters()
        {
            var prim = ColorPrimariesCombo?.SelectedItem as string;
            if (string.IsNullOrWhiteSpace(prim)) return;

            var trc = ColorTrcCombo?.SelectedItem as string;
            var mat = ColorMatrixCombo?.SelectedItem as string;

            switch (prim)
            {
                case "bt2020":
                    // BT.2020: 色域 bt2020 + PQ 曲线 + 非恒定亮度矩阵
                    if (trc is null or "" or "bt709" or "iec61966-2-1" or "smpte432")
                        SetComboSelection(ColorTrcCombo, "smpte2084");
                    if (mat is null or "" or "bt709" or "bt601")
                        SetComboSelection(ColorMatrixCombo, "bt2020nc");
                    break;
                case "smpte432":
                    // Display P3: 色域 P3 + sRGB 曲线 (P3D65 标准) + bt709 矩阵
                    // 若用户选了 PQ 则保留 (P3 PQ HDR 场景), 仅当 trc 仍是旧 SDR 值时切换
                    if (trc is null or "" or "bt709" or "bt470bg")
                        SetComboSelection(ColorTrcCombo, "iec61966-2-1");
                    if (mat is null or "" or "bt2020nc" or "bt601")
                        SetComboSelection(ColorMatrixCombo, "bt709");
                    break;
                case "bt709":
                    // BT.709: 标准 SDR
                    if (trc is null or "" or "smpte2084" or "arib-std-b67" or "iec61966-2-1" or "smpte432")
                        SetComboSelection(ColorTrcCombo, "bt709");
                    if (mat is null or "" or "bt2020nc" or "bt601")
                        SetComboSelection(ColorMatrixCombo, "bt709");
                    break;
            }
        }

        private void SetComboSelection(ComboBox? combo, string value)
        {
            if (combo == null) return;
            for (int i = 0; i < combo.Items!.Count; i++)
            {
                if ((combo.Items[i] as string) == value)
                {
                    combo.SelectedIndex = i;
                    return;
                }
            }
            if (combo.Items.Count > 0) combo.SelectedIndex = 0;
        }

        private async void BuildCommand_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_inputPath))
            {
                UiLogService.Info("请先选择输入文件\n");
                return;
            }

            var fmt = NormalizeFormat(FormatCombo?.SelectedItem as string);
            var options = await CollectOptionsFromUiAsync(_inputPath, logNotices: true);
            if (options == null) return;
            var threads = options.Threads;

            _outputPath = GetOutputPath(_inputPath, options.Format);
            if (CommandText != null)
            {
                var isCjxl = fmt is "jxl" && CjxlService.IsAvailable
                    && (IsJpegInput(_inputPath) || options.EncoderBackend == EncoderBackend.Cjxl);
                if (isCjxl)
                {
                    // 2026-09-30：这里原先**手写**一条 `cjxl "…" "…" -d 0 -e N --lossless_jpeg=1`，
                    // 完全不看 `options.JxlLosslessJpeg`、不看质量档、也不看渐进/光子噪声/色彩标注
                    // ⇒ 用户点「生成命令」看到的是一条根本不会执行的、且恰好是那条永远没被激活的
                    // 无损重封装命令（预览与实跑两套口径）。改为与实跑同一个构造器。
                    CommandText.Text = "cjxl " + CjxlService.BuildCjxlArguments(
                        _inputPath, _outputPath, options, forPreview: true);
                }
                else
                {
                    var args = "";
                    WithEncoderOptionWarnings(() =>
                        args = FfmpegCommandBuilder.BuildArguments(options, _inputPath, _outputPath));
                    CommandText.Text = "ffmpeg " + args;
                }
            }
        }

        /// <summary>
        /// Runs one command-preview build while collecting the "advanced encoder option ignored /
        /// downgraded" notices into the GUI panel.
        /// <para>
        /// Why: those notices are emitted by the encoder argument builders
        /// (<c>ImageEncoderArgs</c> / <c>FfmpegCommandBuilder</c>) straight to
        /// <c>Console.WriteLine</c>. This app is a WinExe with no console in GUI mode, so before this
        /// they were visible to headless users only. The sink is AsyncLocal so concurrent queue items
        /// cannot cross-contaminate, and it is disposed at the end of each preview build.
        /// </para>
        /// <para>
        /// Dedup: one preview can rebuild the command several times (format/option linkage), so the
        /// panel shows each distinct notice once per generation.
        /// </para>
        /// </summary>
        private void WithEncoderOptionWarnings(Action build)
        {
            var seen = new List<string>();
            var prev = Services.ColorMapping.ImageEncoderArgs.WarnSink.Value;
            Services.ColorMapping.ImageEncoderArgs.WarnSink.Value = msg =>
            {
                var t = (msg ?? "").Trim();
                if (t.Length == 0) return;
                foreach (var s in seen) { if (string.Equals(s, t, StringComparison.Ordinal)) return; }
                seen.Add(t);
            };
            try { build(); }
            finally { Services.ColorMapping.ImageEncoderArgs.WarnSink.Value = prev; }
            ShowEncoderOptionWarnings(seen);
        }

        /// <summary>Shows (or clears) the aggregated advanced-encoder-option notices.</summary>
        private void ShowEncoderOptionWarnings(IReadOnlyList<string> notices)
        {
            if (EncoderOptionWarning == null || EncoderOptionWarningText == null) return;
            if (notices.Count == 0)
            {
                EncoderOptionWarning.IsVisible = false;
                EncoderOptionWarningText.Text = "";
                return;
            }
            var sb = new System.Text.StringBuilder();
            foreach (var n in notices) sb.Append(n).Append('\n');
            EncoderOptionWarningText.Text = sb.ToString().TrimEnd('\n');
            EncoderOptionWarning.Background = Avalonia.Media.Brush.Parse("#33FF9800");
            EncoderOptionWarning.IsVisible = true;
        }

        // `StopAfterCurrent_Click` 已移除，使用队列旁的复选框 `StopAfterCurrentCheck` 控制该行为。

        /// <summary>语言切换：中文 ↔ 英文</summary>
        private void LangToggle_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            Services.LocalizationService.Instance.ToggleLanguage();
            var newLang = Services.LocalizationService.Instance.CurrentLanguage;
            AppSettingsService.Current.Language = newLang;
            AppSettingsService.Save();
            RefreshLocCombos();   // ComboBox 选项是 C# 填充的，需手动刷新
            // 按钮文本由 {ext:Loc language} 绑定自动更新，语言切换后 LocBindingSource 触发 Item[] 刷新
            // 窗口标题也由 {ext:Loc app.title} 绑定自动更新
        }

        private void ThemeToggle_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            var isDark = !App.IsDarkMode();
            App.SetTheme(isDark);
            if (ThemeToggleBtn != null)
                ThemeToggleBtn.Content = isDark ? "☀" : "🌙";
            AppSettingsService.Current.ThemeMode = isDark ? 2 : 1;
            AppSettingsService.Save();
            // 主题切换时刷新队列列表，确保 Foreground 绑定重新计算
            RefreshQueueListBinding();
        }

        private void GpuToggle_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            var currentGpu = AppSettingsService.Current.GpuAcceleration;
            var newGpu = !currentGpu;
            AppSettingsService.Current.GpuAcceleration = newGpu;
            AppSettingsService.Save();

            if (GpuToggleBtn != null)
            {
                GpuToggleBtn.Content = newGpu ? "GPU" : "CPU";
                ToolTip.SetTip(GpuToggleBtn, newGpu
                    ? "GPU 加速已启用（ANGLE/D3D11）— 点击切换为 CPU 软件渲染（需重启）"
                    : "GPU 加速已禁用 — 点击切换为 GPU 硬件加速（需重启）");
            }

            UiLogService.Info(newGpu
                ? "[GPU] GPU 硬件加速已启用（DX11/Vulkan），重启后生效"
                : "[GPU] GPU 硬件加速已禁用，将使用 CPU 软件渲染，重启后生效");
        }

        /// <summary>
        /// 根据当前选中的 GPU 编码器状态，显示/隐藏 GPU 编码器警告面板。
        /// 当用户选择了一个不可用的 GPU 硬件编码器时，显示橙色警告提示。
        /// </summary>
        private void UpdateGpuEncoderWarning()
        {
            if (GpuEncoderWarning == null || GpuEncoderWarningText == null)
                return;

            var encStr = EncoderCombo?.SelectedItem as string ?? "";
            var encoderName = EncoderInfo.ParseEncoderName(encStr);
            var isGpu = EncoderDetectionService.IsGpuEncoderName(encoderName);

            if (!isGpu)
            {
                GpuEncoderWarning.IsVisible = false;
                return;
            }

            var status = Services.GpuCapabilityService.GetEncoderStatus(encoderName);
            if (status == null)
            {
                // GPU 检测尚未运行
                GpuEncoderWarning.IsVisible = true;
                GpuEncoderWarning.Background = Avalonia.Media.Brush.Parse("#33FFB300");
                GpuEncoderWarningText.Text = $"⚡ {encoderName} 为 GPU 硬件编码器，GPU 能力检测尚未完成...";
                if (GpuEncoderWarningHint != null)
                    GpuEncoderWarningHint.IsVisible = false;
                return;
            }

            switch (status.Availability)
            {
                case Services.GpuEncoderAvailability.Verified:
                    // GPU 编码器可用 → 隐藏警告
                    GpuEncoderWarning.IsVisible = false;
                    break;

                case Services.GpuEncoderAvailability.DeviceFoundUntested:
                    // 有设备但未运行时验证 → 浅黄色提示
                    GpuEncoderWarning.IsVisible = true;
                    GpuEncoderWarning.Background = Avalonia.Media.Brush.Parse("#33FFB300");
                    GpuEncoderWarningText.Text = $"⚡ {status.FriendlyName} — GPU 设备已检测，但运行时验证尚未完成";
                    if (GpuEncoderWarningHint != null)
                        GpuEncoderWarningHint.IsVisible = false;
                    break;

                case Services.GpuEncoderAvailability.CompiledNoDevice:
                    // 编译了但无设备 → 橙色警告
                    GpuEncoderWarning.IsVisible = true;
                    GpuEncoderWarning.Background = Avalonia.Media.Brush.Parse("#33FF9800");
                    GpuEncoderWarningText.Text = $"⚠️ {status.WarningMessage}";
                    if (GpuEncoderWarningHint != null)
                    {
                        GpuEncoderWarningHint.IsVisible = true;
                        GpuEncoderWarningHint.Text = Services.LocalizationService.Instance["gpu.advice.switch.cpu"];
                    }
                    break;

                case Services.GpuEncoderAvailability.Failed:
                    // 运行时验证失败 → 红色警告
                    GpuEncoderWarning.IsVisible = true;
                    GpuEncoderWarning.Background = Avalonia.Media.Brush.Parse("#33F44336");
                    GpuEncoderWarningText.Text = $"❌ {status.WarningMessage}";
                    if (GpuEncoderWarningHint != null)
                    {
                        GpuEncoderWarningHint.IsVisible = true;
                        GpuEncoderWarningHint.Text = Services.LocalizationService.Instance["gpu.advice.switch.cpu.list"];
                    }
                    break;

                case Services.GpuEncoderAvailability.NotCompiled:
                    // 未编译 → 灰色提示
                    GpuEncoderWarning.IsVisible = true;
                    GpuEncoderWarning.Background = Avalonia.Media.Brush.Parse("#339E9E9E");
                    GpuEncoderWarningText.Text = $"ℹ️ {status.WarningMessage}";
                    if (GpuEncoderWarningHint != null)
                    {
                        GpuEncoderWarningHint.IsVisible = true;
                        GpuEncoderWarningHint.Text = Services.LocalizationService.Instance["gpu.advice.ffmpeg.version"];
                    }
                    break;

                default:
                    GpuEncoderWarning.IsVisible = false;
                    break;
            }
        }

        /// <summary>刷新队列列表 ItemsSource 绑定，触发 DataTemplate 重新应用前景色</summary>
        private void RefreshQueueListBinding()
        {
            if (QueueList == null) return;
            var items = QueueList.ItemsSource;
            QueueList.ItemsSource = null;
            QueueList.ItemsSource = items;
        }

        // ═══════════════════════════════════════════════
        // 简洁模式 — 入口、退出、全部控制逻辑
        // ═══════════════════════════════════════════════

        private void EnterSimpleMode_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (FullModePanel == null || SimpleModePanel == null) return;

            _simpleModeActive = true;
            FullModePanel.IsVisible = false;
            SimpleModePanel.IsVisible = true;

            // 绑定已选文件列表 —— 与完整模式共用同一份集合（覆盖层只是它的另一种显示）
            if (SimpleMediaList != null)
                SimpleMediaList.ItemsSource = _mediaFiles;

            // 绑定共享队列数据
            if (SimpleQueueList != null)
            {
                SimpleQueueList.ItemsSource = _queueView;
                if (SimpleWarningsOnlyCheck?.IsChecked == true)
                    RefreshSimpleWarningFilter();
                else if (SimpleErrorsOnlyCheck?.IsChecked == true)
                    RefreshSimpleErrorFilter();
            }

            // 同步自动编码开关状态
            if (AutoEncodeToggle != null)
                AutoEncodeToggle.IsChecked = AppSettingsService.Current.SimpleModeAutoEncode;

            // 同步预设选择
            SyncPresetToSimpleMode();

            // 设置拖放支持（仅注册一次，重复进入简洁模式不会重复 AddHandler）
            if (SimpleDropZone != null && !_simpleDropHandlersAttached)
            {
                DragDrop.SetAllowDrop(SimpleDropZone, true);
                SimpleDropZone.AddHandler(DragDrop.DragEnterEvent, SimpleDragEnter);
                SimpleDropZone.AddHandler(DragDrop.DragLeaveEvent, SimpleDragLeave);
                SimpleDropZone.AddHandler(DragDrop.DragOverEvent, SimpleDragOver);
                SimpleDropZone.AddHandler(DragDrop.DropEvent, SimpleDrop);
                _simpleDropHandlersAttached = true;
            }

            // 更新计数
            UpdateSimpleCounts();
            UpdateSimpleProgressDisplay();
        }

        protected override void OnClosed(EventArgs e)
        {
            // 释放自动编码轮询定时器，避免窗口关闭后 Timer 及其 Elapsed 处理器泄漏
            // （隐藏到托盘不会触发 OnClosed，仅真正退出时执行）
            try
            {
                if (_autoEncodeTimer != null)
                {
                    _autoEncodeTimer.Stop();
                    _autoEncodeTimer.Elapsed -= OnAutoEncodeTick;
                    _autoEncodeTimer.Dispose();
                    _autoEncodeTimer = null;
                }
            }
            catch { }
            // UI-06：窗口关闭连带终止在途位深探测 ffprobe。
            try { _probeCts?.Cancel(); } catch { }
            base.OnClosed(e);
        }

        private void SimpleReturn_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (FullModePanel == null || SimpleModePanel == null) return;

            _simpleModeActive = false;
            SimpleModePanel.IsVisible = false;
            FullModePanel.IsVisible = true;

            // 已选文件与队列本来就是同一份集合（覆盖层无自己的内容源）⇒ 此处不再需要任何同步/合并动作。

            // 如果自动编码在运行，日志提示
            if (_autoEncodeTimer != null && _autoEncodeTimer.Enabled)
            {
                if (LogText != null)
                    UiLogService.Info("[简洁模式] 已返回完整模式，自动编码保持运行\n");
            }
        }

        private void SimpleStartQueue_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            // 运行中或 Stop 后仍在收尾时再次点击会与旧任务重叠，需要保护
            if (_queueProcessor.IsRunnerActive)
            {
                if (LogText != null)
                    UiLogService.Info(Services.LocalizationService.Instance["queue.running"] + "\n");
                return;
            }

            int concurrency = GetConcurrencyValue();
            _queueProcessor.RequeueStoppedAndFailed(_queueItems);
            if (!_queueProcessor.Start(concurrency))
            {
                if (LogText != null)
                    UiLogService.Info(Services.LocalizationService.Instance["queue.running"] + "\n");
                return;
            }
            _isQueueRunning = true;

            if (LogText != null)
                UiLogService.Info("[简洁模式] 队列已启动\n");
            if (SimpleStatusLabel != null)
                SimpleStatusLabel.Text = Services.LocalizationService.Instance["queue.running"];
        }

        private void SimpleStopQueue_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            _queueProcessor.Stop();
            _isQueueRunning = false;

            if (LogText != null)
                UiLogService.Info("[简洁模式] 队列已停止\n");
            if (SimpleStatusLabel != null)
                SimpleStatusLabel.Text = Services.LocalizationService.Instance["queue.stopped"];
        }

        private async void SimpleAddFiles_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel?.StorageProvider == null) return;

            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "选择图片文件",
                AllowMultiple = true,
                FileTypeFilter = AppSettingsService.Current.GetImageFilePickerFilter()
            });

            if (files == null || files.Count == 0) return;

            int added = 0;
            foreach (var file in files)
            {
                var inputPath = file.Path.LocalPath;

                // 1) 加入高级模式的已选文件列表（去重；覆盖层显示的就是它）
                if (!_mediaFiles.Contains(inputPath))
                {
                    _mediaFiles.Add(inputPath);
                    added++;
                }

                // 2) 入队复用高级模式的唯一采集点，简洁模式不自带选项映射
                await AddSingleToQueue(inputPath);
            }

            UpdateMediaFileCount();   // 已选计数标签属完整模式，覆盖层改了同一份集合要一并刷新
            UpdateSimpleCounts();

            if (LogText != null)
                UiLogService.Info($"[简洁模式] 已添加 {added} 个文件 → 已选列表 + 转换队列\n");
            // 自动编码检查
            if (AutoEncodeToggle?.IsChecked == true)
                CheckAutoEncode();
        }

        /// <summary>清空已选文件列表（不影响转换队列）</summary>
        private void SimpleClearMedia_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            ClearSelectedMediaLists();
            UpdateSimpleCounts();
        }

        // ═══════════════════════════════════════════════
        // 简洁模式拖放处理
        // ═══════════════════════════════════════════════

        private void SimpleDragEnter(object? sender, DragEventArgs e)
        {
            if (e.DataTransfer.Contains(DataFormat.File))
            {
                e.DragEffects = DragDropEffects.Copy;
                if (SimpleDropZone != null)
                    SimpleDropZone.BorderBrush = Avalonia.Media.Brushes.DodgerBlue;
            }
            else
                e.DragEffects = DragDropEffects.None;
        }

        private void SimpleDragLeave(object? sender, DragEventArgs e)
        {
            if (SimpleDropZone != null)
                SimpleDropZone.BorderBrush = Avalonia.Media.Brushes.Gray;
        }

        private void SimpleDragOver(object? sender, DragEventArgs e)
        {
            if (e.DataTransfer.Contains(DataFormat.File))
                e.DragEffects = DragDropEffects.Copy;
            else
                e.DragEffects = DragDropEffects.None;
        }

        private async void SimpleDrop(object? sender, DragEventArgs e)
        {
            if (SimpleDropZone != null)
                SimpleDropZone.BorderBrush = Avalonia.Media.Brushes.Gray;

            if (!e.DataTransfer.Contains(DataFormat.File)) return;

            var items = e.DataTransfer.TryGetFiles();
            if (items == null) return;

            int added = 0;
            var enabledExts = new HashSet<string>(AppSettingsService.Current.GetEnabledExtensions());

            foreach (var item in items)
            {
                var path = item.TryGetLocalPath() ?? item.Path.LocalPath;
                if (string.IsNullOrWhiteSpace(path)) continue;

                // 跳过非启用格式
                var ext = Path.GetExtension(path).ToLowerInvariant();
                if (!enabledExts.Contains(ext)) continue;

                // 加入高级模式的已选文件列表（去重）
                if (!_mediaFiles.Contains(path))
                {
                    _mediaFiles.Add(path);
                    added++;
                }

                // 入队复用高级模式的唯一采集点
                await AddSingleToQueue(path);
            }

            UpdateMediaFileCount();   // 同 SimpleAddFiles_Click：共用一份集合 ⇒ 完整模式的计数标签也要跟着走
            UpdateSimpleCounts();

            if (LogText != null && added > 0)
                UiLogService.Info($"[简洁模式] 拖放添加 {added} 个文件 → 已选列表 + 转换队列\n");
            if (AutoEncodeToggle?.IsChecked == true)
                CheckAutoEncode();
        }

        private void SimpleClearAll_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (_queueProcessor.IsRunning)
            {
                if (LogText != null)
                    UiLogService.Info("[简洁模式] 请先停止队列再清空\n");
                return;
            }

            // 清空已完成和失败的队列项
            int removed = 0;
            for (int i = _queueItems.Count - 1; i >= 0; i--)
            {
                if (_queueItems[i].Status != "处理中")
                {
                    _queueItems.RemoveAt(i);
                    if (i < _queueView.Count) _queueView.RemoveAt(i);
                    removed++;
                }
            }

            // 清空已选文件列表（走完整模式自己的那套清空语义）
            ClearSelectedMediaLists();

            UpdateSimpleCounts();
            RefreshActiveQueueFilters();

            if (LogText != null && removed > 0)
                UiLogService.Info($"[简洁模式] 已清空 {removed} 个队列项 + 已选文件列表\n");
        }

        private void AutoEncodeToggle_Changed(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            var enabled = AutoEncodeToggle?.IsChecked == true;
            AppSettingsService.Current.SimpleModeAutoEncode = enabled;
            AppSettingsService.Save();

            if (enabled)
            {
                // 启动轮询定时器
                if (_autoEncodeTimer == null)
                {
                    _autoEncodeTimer = new System.Timers.Timer(2000);
                    _autoEncodeTimer.Elapsed += OnAutoEncodeTick;
                }
                _autoEncodeTimer.Start();

                if (LogText != null)
                    UiLogService.Info("[简洁模式] 自动编码已开启，队列有任务时自动开始\n");
                // 立即检查一次
                CheckAutoEncode();
            }
            else
            {
                _autoEncodeTimer?.Stop();

                if (LogText != null)
                    UiLogService.Info("[简洁模式] 自动编码已关闭\n");
            }
        }

        private void SimpleErrorsOnly_Changed(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (SimpleQueueList == null) return;

            bool showErrorsOnly = (sender as CheckBox)?.IsChecked == true;

            if (showErrorsOnly)
            {
                if (SimpleWarningsOnlyCheck?.IsChecked == true)
                    SimpleWarningsOnlyCheck.IsChecked = false;
                RefreshSimpleErrorFilter();
            }
            else
                SimpleQueueList.ItemsSource = _queueView;
        }

        private void SimpleWarningsOnly_Changed(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (SimpleQueueList == null) return;

            bool showWarningsOnly = (sender as CheckBox)?.IsChecked == true;

            if (showWarningsOnly)
            {
                if (SimpleErrorsOnlyCheck?.IsChecked == true)
                    SimpleErrorsOnlyCheck.IsChecked = false;
                RefreshSimpleWarningFilter();
            }
            else
                SimpleQueueList.ItemsSource = _queueView;
        }

        /// <summary>重建简洁模式"仅显示报错"过滤集合（队列状态变化时由 OnQueueItemUpdated 调用）</summary>
        private void RefreshSimpleErrorFilter()
        {
            if (SimpleQueueList == null) return;
            var filtered = new ObservableCollection<Models.QueueItem>(
                _queueView.Where(i => i.HasError || !i.IsCompleted));
            SimpleQueueList.ItemsSource = filtered;
        }

        /// <summary>重建简洁模式"仅显示警告条目"过滤集合（队列状态变化时由 OnQueueItemUpdated 调用）</summary>
        private void RefreshSimpleWarningFilter()
        {
            if (SimpleQueueList == null) return;
            var filtered = new ObservableCollection<Models.QueueItem>(
                _queueView.Where(i => i.IsWarning));
            SimpleQueueList.ItemsSource = filtered;
        }

        private void SimpleViewDetail_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is QueueItem item)
            {
                var command = string.IsNullOrEmpty(item.Command)
                    ? BuildQueueItemCommand(item)
                    : item.Command;
                var win = new ProgressWindow(item, command);
                win.Show(this);
            }
        }

        // ═══════════════════════════════════════════════
        // 简洁模式 — 内部辅助方法
        // ═══════════════════════════════════════════════

        /// <summary>将当前的简洁模式预设 ComboBox 同步到主界面保存的预设</summary>
        private void SyncPresetToSimpleMode()
        {
            if (SimplePresetCombo == null || SimplePresetCombo.Items == null) return;

            if (_simpleActivePreset != null)
            {
                for (int i = 0; i < SimplePresetCombo.Items.Count; i++)
                {
                    if (SimplePresetCombo.Items[i] is PresetEntry pe &&
                        pe.Name == _simpleActivePreset.Name)
                    {
                        SimplePresetCombo.SelectedIndex = i;
                        return;
                    }
                }
            }

            if (SimplePresetCombo.Items.Count > 0)
            {
                SimplePresetCombo.SelectedIndex = 0;
                _simpleActivePreset = SimplePresetCombo.Items[0] as PresetEntry;
            }
        }

        /// <summary>简洁模式预设切换 → 自动应用到主界面参数控件</summary>
        private void SimplePresetCombo_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (!_simpleModeActive) return; // 仅简洁模式激活时生效
            if (SimplePresetCombo?.SelectedItem is PresetEntry preset)
            {
                _simpleActivePreset = preset;
                ApplyPresetData(preset.Data);
                // ApplyPresetData owns the option rebuild and its single encoder refresh.
                // Its async completion refreshes this fingerprint after restoring the requested encoder.
                _simpleAppliedSig = SimpleCoreSignature();
                UpdateSimpleCurrentStateLabel();
            }
        }

        /// <summary>自动编码轮询：检查是否有待处理任务且调度器空闲，是则自动启动</summary>
        private void OnAutoEncodeTick(object? sender, System.Timers.ElapsedEventArgs e)
        {
            Dispatcher.UIThread.Post(() => CheckAutoEncode());
        }

        private void CheckAutoEncode()
        {
            // 自动编码仅限简洁模式（含从简洁模式返回后 timer 仍在运行的场景，
            // _simpleModeActive=false 时静默跳过，避免在完整模式误启动队列）
            if (!_simpleModeActive) return;
            if (_queueProcessor.IsRunnerActive) return;

            var hasPending = _queueItems.Any(i =>
                i.IsPending && !i.IsCancelled);

            if (hasPending)
            {
                _queueProcessor.RequeueStoppedAndFailed(_queueItems);
                if (!_queueProcessor.Start(GetConcurrencyValue()))
                    return;

                if (SimpleStatusLabel != null)
                    SimpleStatusLabel.Text = "自动编码运行中...";
                if (LogText != null)
                    UiLogService.Info("[简洁模式] 自动编码已启动\n");
            }
        }

        /// <summary>更新简洁模式底部状态栏（进度 + 已用时间 + 预计剩余）</summary>
        private void UpdateSimpleProgressDisplay()
        {
            if (!_simpleModeActive) return;

            var total = _queueItems.Count;
            var completed = _queueItems.Count(i => i.CompletedAt.HasValue || i.IsDeleted);
            var processing = _queueItems.Count(i => i.IsProcessing);

            if (SimpleProgressLabel != null)
                SimpleProgressLabel.Text = $"队列: {completed}/{total}";
            if (SimpleStatusLabel != null && !_queueProcessor.IsRunning)
                SimpleStatusLabel.Text = total > 0 ? "就绪" : "队列为空";

            // 已用时间：当前处理中任务（与完整模式同口径）
            var cur = _queueItems.FirstOrDefault(i => i.IsProcessing && i.StartedAt.HasValue);
            if (cur != null && SimpleElapsedLabel != null)
            {
                var elapsed = DateTimeOffset.UtcNow - cur.StartedAt!.Value;
                SimpleElapsedLabel.Text = elapsed.TotalMinutes >= 1
                    ? $"已用: {elapsed.TotalMinutes:F1}m"
                    : $"已用: {elapsed.TotalSeconds:F0}s";
            }
            else if (SimpleElapsedLabel != null)
            {
                SimpleElapsedLabel.Text = "";
            }

            // 预计剩余：基于已完成任务的平均耗时（与完整模式同口径）
            if (SimpleEtaLabel != null)
            {
                var finishedItems = _queueItems.Where(i => i.StartedAt.HasValue && i.CompletedAt.HasValue).ToList();
                if (finishedItems.Count > 0 && total > completed)
                {
                    var avgSec = finishedItems.Average(i => (i.CompletedAt!.Value - i.StartedAt!.Value).TotalSeconds);
                    var etaSec = avgSec * (total - completed);
                    if (etaSec >= 3600)
                        SimpleEtaLabel.Text = $"预计剩余: {etaSec / 3600:F1}h";
                    else if (etaSec >= 60)
                        SimpleEtaLabel.Text = $"预计剩余: {etaSec / 60:F1}m";
                    else
                        SimpleEtaLabel.Text = $"预计剩余: {etaSec:F0}s";
                }
                else
                {
                    SimpleEtaLabel.Text = "";
                }
            }
        }

        /// <summary>更新简洁模式双列表计数标签</summary>
        private void UpdateSimpleCounts()
        {
            if (SimpleFileCount != null)
                SimpleFileCount.Text = $"{_mediaFiles.Count} 个文件";
            if (SimpleQueueCount != null)
                SimpleQueueCount.Text = $"{_queueView.Count} 项";
            UpdateSimpleCurrentStateLabel();
        }

        /// <summary>覆盖层的只读回显：把高级模式当前的生效设置原样显示出来（值取自同一批控件的当前显示串）。</summary>
        private void UpdateSimpleCurrentStateLabel()
        {
            if (SimpleCurrentStateLabel == null) return;
            var loc = Services.LocalizationService.Instance;
            var fmt = FormatCombo?.SelectedItem as string ?? "?";
            var parts = new List<string> { fmt, ConversionModeCombo?.SelectedItem as string ?? "?" };
            var enc = EncoderCombo?.SelectedItem as string;
            if (!string.IsNullOrWhiteSpace(enc)) parts.Add(enc!);
            if (QualitySlider != null)
                parts.Add("q" + Models.FfmpegOptions.FormatQualityForDisplay(
                    NormalizeFormat(fmt), (int)QualitySlider.Value, GetCurrentEncoderBackend()));
            var text = loc["simple.current.state"] + ": " + string.Join(" | ", parts);
            if (IsSimplePresetDrifted()) text += "  (" + loc["simple.preset.custom"] + ")";
            SimpleCurrentStateLabel.Text = text;
        }

        // 只比对回显里出现的那几根轴，且拿「应用预设那一刻」的指纹作参照 —— 不是拿预设 JSON 本身比对：
        // 后者会被 Build/Apply 尚未完全对称的旁路字段噪成「永不匹配」，那条账由 N1b / E 组去锁，
        // 不该由一个显示层回显天天喊假警。
        private string SimpleCoreSignature()
        {
            var p = BuildPresetData();
            var mode = p.ConversionMode ?? ModeOfPresetFormat(p.Format);
            return string.Join("|",
                (p.Format ?? "").Trim(),
                mode,
                (p.EncoderBackend ?? "Ffmpeg").Trim(),
                p.Quality,
                p.Lossless ? 1 : 0);
        }

        private bool IsSimplePresetDrifted()
            => _simpleAppliedSig.Length > 0 && SimpleCoreSignature() != _simpleAppliedSig;

        // 暴露给简洁模式进度刷新的公开入口（由每秒定时器调用）
        private void RefreshSimpleProgressIfActive()
        {
            if (_simpleModeActive)
            {
                Dispatcher.UIThread.Post(() => UpdateSimpleProgressDisplay());
            }
        }

        private async void FormatFilter_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            var result = await FormatFilterWindow.ShowFilterDialog(this);
            if (result != null)
            {
                // 格式筛选变更后，刷新当前已选文件的过滤显示
                RefreshMediaFilesFilter();
            }
        }

        /// <summary>根据当前启用的格式，重新过滤已选文件列表</summary>
        private void RefreshMediaFilesFilter()
        {
            var enabledExts = new HashSet<string>(AppSettingsService.Current.GetEnabledExtensions());
            var toRemove = _mediaFiles
                .Where(f => !enabledExts.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .ToList();
            foreach (var f in toRemove)
                _mediaFiles.Remove(f);
            toRemove = _selectedFiles
                .Where(f => !enabledExts.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .ToList();
            foreach (var f in toRemove)
            {
                _selectedFiles.Remove(f);
                _selectedFileBaseDirs.Remove(f);
            }
            UpdateMediaFileCount();
        }

        private async void BrowseFfmpeg_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel?.StorageProvider == null) return;

            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "选择 ffmpeg",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("可执行文件") { Patterns = new[] { "*.exe" } },
                    new FilePickerFileType("所有文件") { Patterns = new[] { "*" } }
                }
            });

            if (files != null && files.Count > 0)
            {
                var fullPath = files[0].Path.LocalPath;
                var dir = Path.GetDirectoryName(fullPath) ?? "";
                AppSettingsService.Current.FfmpegDirectory = dir;
                AppSettingsService.Current.FfmpegDirectoryAuto = false;   // 用户显式指定 ⇒ 失效时不自动改写（P1，2026-11-04）
                AppSettingsService.Save();
                EncoderDetectionService.ClearCache();
            // ⚠ 换 ffmpeg 目录 = 换了"环境"，凡是**以 ffmpeg 身份为隐含键**的静态缓存都必须一起失效。
            //   旧写法只清了 EncoderDetectionService 一份，导致：
            //     · GPU 硬件编码报告（`GpuCapabilityService._cachedReport`，缓存键里根本没有 ffmpeg 身份）
            //       ⇒ 换包后仍报旧 GPU 结论；它的 ClearCache 此前**全仓 0 调用点**。
            //     · 格式能力（`FormatCapabilitiesService._cache`，`SupportedColorSpaces` 是**累加**语义
            //       ⇒ 换能力更弱的 ffmpeg 也回不去）。
            //     · PLAN 定位（`PlatformServices._planScanned` 是一次性闩 ⇒ 插拔/换包后不重扫）。
            GpuCapabilityService.ClearCache();
            FormatCapabilitiesService.ClearCache();
            PlatformServices.ResetPlanFolderCache();
            PlatformServices.ResetToolLaunchabilityCache();   // 换包 ⇒ 旧 exe 的「起不来」判定不能再留着（否则修好了也不恢复）

                if (FfmpegPathBox != null) FfmpegPathBox.Text = dir;
                UiLogService.Info($"FFmpeg 目录已更新: {dir}\n");
                // 触发完整能力检测与编码器刷新
                _ = FullDetectionAsync();
            }
        }

        private async void BrowseOutputDir_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (_replaceSourceEnabled) return;
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel?.StorageProvider == null) return;

            var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "选择输出目录",
                AllowMultiple = false
            });

            if (folders != null && folders.Count > 0)
            {
                var dir = folders[0].Path.LocalPath;
                AppSettingsService.Current.OutputDirectory = dir;
                AppSettingsService.Save();

                if (OutputDirBox != null) OutputDirBox.Text = dir;
                UiLogService.Info($"输出目录已更新: {dir}\n");
            }
        }

        // ═══════════════════════════════════════════
        // v2.0 外部工具浏览 (3 项统一)
        // ═══════════════════════════════════════════

        private async void BrowseJxlLibDir_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel?.StorageProvider == null) return;
            var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            { Title = "选择 JPEG XL 参考库目录 (含 cjxl/djxl/cjpegli)", AllowMultiple = false });
            if (folders == null || folders.Count == 0) return;
            var dir = folders[0].Path.LocalPath;
            AppSettingsService.Current.JxlLibDir = dir;
            AppSettingsService.Save();
            if (JxlLibDirBox != null) JxlLibDirBox.Text = dir;
            RefreshJxlServices();
            ValidateJxlLibDir(dir);
            RegenerateCommand();
        }

        private async void BrowseArtifactsDir_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel?.StorageProvider == null) return;
            var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            { Title = "选择 Windows 构建产物目录 (Jxr/avifenc/dngtool/...)", AllowMultiple = false });
            if (folders == null || folders.Count == 0) return;
            var dir = folders[0].Path.LocalPath;
            AppSettingsService.Current.WindowsArtifactsDir = dir;
            AppSettingsService.Save();
            if (ArtifactsDirBox != null) ArtifactsDirBox.Text = dir;
            RefreshArtifactsServices();
            ValidateArtifactsDir(dir);
            RegenerateCommand();
        }

        private void ClearJxlLibDir_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            AppSettingsService.Current.JxlLibDir = null;
            AppSettingsService.Save();
            if (JxlLibDirBox != null) JxlLibDirBox.Text = "";
            RefreshJxlServices();
            RefreshToolsStatusBar();
            RegenerateCommand();
        }

        private void ClearArtifactsDir_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            AppSettingsService.Current.WindowsArtifactsDir = null;
            AppSettingsService.Save();
            if (ArtifactsDirBox != null) ArtifactsDirBox.Text = "";
            RefreshArtifactsServices();
            RefreshToolsStatusBar();
            RegenerateCommand();
        }

        // ── 旧事件处理（v2.0 已废弃，保留兼容 XAML 引用）──
        private void BrowseCjxl_Click(object? s, Avalonia.Interactivity.RoutedEventArgs e) => BrowseJxlLibDir_Click(s, e);
        private void ClearCjxlPath_Click(object? s, Avalonia.Interactivity.RoutedEventArgs e) => ClearJxlLibDir_Click(s, e);
        private void BrowseAvifenc_Click(object? s, Avalonia.Interactivity.RoutedEventArgs e) => BrowseArtifactsDir_Click(s, e);
        private void ClearAvifencPath_Click(object? s, Avalonia.Interactivity.RoutedEventArgs e) => ClearArtifactsDir_Click(s, e);
        private void BrowseUltrahdr_Click(object? s, Avalonia.Interactivity.RoutedEventArgs e) => BrowseArtifactsDir_Click(s, e);
        private void ClearUltrahdrPath_Click(object? s, Avalonia.Interactivity.RoutedEventArgs e) => ClearArtifactsDir_Click(s, e);
        private void BrowseJxr_Click(object? s, Avalonia.Interactivity.RoutedEventArgs e) => BrowseArtifactsDir_Click(s, e);
        private void ClearJxrPath_Click(object? s, Avalonia.Interactivity.RoutedEventArgs e) => ClearArtifactsDir_Click(s, e);

        // exiftool 仍独立保留（选择文件而非文件夹），保留原版完整实现
        private async void BrowseExifTool_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel?.StorageProvider == null) return;
            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "选择 exiftool",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("可执行文件") { Patterns = PlatformServices.ExeFilePickerPatterns },
                    new FilePickerFileType("所有文件") { Patterns = new[] { "*" } }
                }
            });
            if (files != null && files.Count > 0)
            {
                var path = files[0].Path.LocalPath;
                AppSettingsService.Current.ExifToolPath = path;
                AppSettingsService.Save();
                if (ExifToolPathBox != null) ExifToolPathBox.Text = path;
                ExifToolService.ClearCache();   // 用户主动入口（浏览/清除/重新检测）⇒ 必须绕开「一次进程一遍」的门控
            ExifToolService.Detect(m => UiLogService.Info(m), force: true);
                UpdateExifToolPanelState();
                UiLogService.Info(ExifToolService.IsAvailable
                    ? $"✅ exiftool 路径已更新: {path}"
                    : $"⚠️ exiftool 路径已设置但无法使用: {path}");
                RegenerateCommand();
            }
        }

        private void ClearExifToolPath_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            AppSettingsService.Current.ExifToolPath = null;
            AppSettingsService.Save();
            if (ExifToolPathBox != null) ExifToolPathBox.Text = "";
            ExifToolService.ClearCache();   // 用户主动入口（浏览/清除/重新检测）⇒ 必须绕开「一次进程一遍」的门控
            ExifToolService.Detect(m => UiLogService.Info(m), force: true);
            UpdateExifToolPanelState();
            UiLogService.Info(ExifToolService.IsAvailable
                ? $"✅ exiftool 自动检测: {ExifToolService.DetectedPath}"
                : "ℹ️ exiftool: 未检测到");
            RegenerateCommand();
        }

        // ═══════════════════════════════════════════════
        // Photoshop ACR 验证 (2026-08-15)
        // ═══════════════════════════════════════════════

        private async void BrowsePhotoshop_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel?.StorageProvider == null) return;
            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "选择 Photoshop.exe",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("可执行文件") { Patterns = PlatformServices.ExeFilePickerPatterns },
                    new FilePickerFileType("所有文件") { Patterns = new[] { "*" } }
                }
            });
            if (files != null && files.Count > 0)
            {
                var path = files[0].Path.LocalPath;
                AppSettingsService.Current.PhotoshopPath = path;
                AppSettingsService.Save();
                if (PhotoshopPathBox != null) PhotoshopPathBox.Text = path;
                PsRenderService.ClearCache();
                RefreshPsPanelState();
                UiLogService.Info(PsRenderService.IsAvailable
                    ? $"✅ Photoshop 路径已更新: {path}"
                    : $"⚠️ Photoshop 路径已设置但无法使用: {path}");
            }
        }

        private void ClearPhotoshopPath_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            AppSettingsService.Current.PhotoshopPath = null;
            AppSettingsService.Save();
            if (PhotoshopPathBox != null) PhotoshopPathBox.Text = "";
            PsRenderService.ClearCache();
            RefreshPsPanelState();
            UiLogService.Info(PsRenderService.IsAvailable
                ? $"✅ Photoshop 自动检测: {PsRenderService.DetectedPath}"
                : "ℹ️ Photoshop: 未检测到");
        }

        /// <summary>从 AppSettings 加载 Photoshop 设置并刷新状态</summary>
        private void RefreshPsPanelState()
        {
            if (PhotoshopPathBox != null)
                PhotoshopPathBox.Text = AppSettingsService.Current.PhotoshopPath ?? "";

            PsRenderService.ClearCache();
            PsRenderService.Detect();
            if (PsToolsStatus != null)
            {
                PsToolsStatus.Children.Clear();
                PsToolsStatus.Children.Add(new TextBlock
                {
                    Text = PsRenderService.IsAvailable
                        ? $"✅ PS {Path.GetFileName(PsRenderService.DetectedPath)}"
                        : "❌ Photoshop (未检测到)",
                    FontSize = 10,
                    Foreground = Avalonia.Media.Brushes.Gray,
                    Margin = new Avalonia.Thickness(0, 0, 2, 0)
                });
            }
        }

        private void RefreshJxlServices()
        {
            CjxlService.ClearCache(); CjxlService.Detect();
            DjxlService.ClearCache(); DjxlService.Detect();
            CjpegliService.ClearCache(); CjpegliService.Detect();
        }

        private void RefreshArtifactsServices()
        {
            JxrService.ClearCache(); JxrService.Detect();
            RawService.ClearCache(); RawService.Detect();
        }

        private void ValidateJxlLibDir(string dir)
        {
            if (LogText == null) return;
            var found = new List<string>();
            if (File.Exists(Path.Combine(dir, PlatformServices.Cjxl))) found.Add("cjxl");
            if (File.Exists(Path.Combine(dir, PlatformServices.Djxl))) found.Add("djxl");
            if (File.Exists(Path.Combine(dir, PlatformServices.Cjpegli))) found.Add("cjpegli");
            UiLogService.Info($"[jxl] 目录扫描: {(found.Count > 0 ? string.Join(", ", found) : "未检测到 JXL 工具")}\n");
            RefreshToolsStatusBar();
        }

        private void ValidateArtifactsDir(string dir)
        {
            if (LogText == null) return;
            var found = new List<string>();
            if (File.Exists(Path.Combine(dir, PlatformServices.JxrEnc))) found.Add("JxrEnc");
            if (File.Exists(Path.Combine(dir, PlatformServices.Avifenc))) found.Add("avifenc");
            if (File.Exists(Path.Combine(dir, PlatformServices.DngToolName))) found.Add("dngtool");
            UiLogService.Info($"[artifacts] 目录扫描: {(found.Count > 0 ? string.Join(", ", found) : "未检测到")}\n");
            RefreshToolsStatusBar();
        }

        private void ToggleToolsPanel_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (ToolsDetailPanel != null)
                ToolsDetailPanel.IsVisible = !ToolsDetailPanel.IsVisible;
            RefreshToolsStatusBar();
        }

        // ═══════════════════════════════════════════════
        // 缓存目录设置（折叠面板）
        // ═══════════════════════════════════════════════

        private void ToggleCachePanel_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (CachePanel != null)
                CachePanel.IsVisible = !CachePanel.IsVisible;
        }

        // ═══════════ ⚙ 设置菜单（二级菜单）处理器（2026-09-16 新增）═══════════
        // 设计原则：菜单项只负责「改设置 + 保存 + 回显」，实际生效路径一律复用既有逻辑
        // （主题走 App.SetTheme、语言走 LocalizationService、缓存目录走既有选择器），
        // 避免出现第二份真值。

        /// <summary>渲染后端（手动选择 GPU）。需重启生效，故在日志里明确告知。</summary>
        private void RenderModeMenu_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (sender is not MenuItem mi || mi.Tag is not string mode) return;
            AppSettingsService.Current.RenderingMode = mode;
            // "software" 与 GpuAcceleration=false 语义等价 ⇒ 两者同步，避免出现
            // 「菜单显示 CPU 软件渲染、而设置里 GPU 仍是开启」这种自相矛盾的状态。
            AppSettingsService.Current.GpuAcceleration = mode != "software";
            AppSettingsService.Save();
            SyncSettingsMenuChecks();
            if (LogText != null)
                UiLogService.Info($"[渲染] 后端已设为 {DescribeRenderMode(mode)}，重启后生效\n");
        }

        private void ThemeMenu_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (sender is not MenuItem mi || mi.Tag is not string tag) return;
            var isDark = tag == "dark";
            App.SetTheme(isDark);
            AppSettingsService.Current.ThemeMode = isDark ? 2 : 1;
            AppSettingsService.Save();
            if (ThemeToggleBtn != null) ThemeToggleBtn.Content = isDark ? "☀" : "🌙";
            SyncSettingsMenuChecks();
            RefreshQueueListBinding();   // 主题切换后队列列表 Foreground 需重算
        }

        private void LangMenu_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (sender is not MenuItem mi || mi.Tag is not string lang) return;
            Services.LocalizationService.Instance.SetLanguage(lang);
            AppSettingsService.Current.Language = lang;
            AppSettingsService.Save();
            SyncSettingsMenuChecks();
            RefreshLocCombos();   // ComboBox 选项是 C# 填充的，需手动刷新
        }

        /// <summary>
        /// 关窗行为开关（⚙ 设置菜单，2026-10-31）：勾选=关窗隐藏到托盘继续跑；取消=关窗即退出进程。
        /// 托盘建不起来时 App 侧强制走真退出，本项无效（菜单项由 SyncSettingsMenuChecks 灰掉并点名原因）。
        /// </summary>
        private void CloseToTrayMenu_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            // ToggleType=CheckBox ⇒ 勾选态此刻已由 Avalonia 翻转，直接取它当新态；
            // 随后 SyncSettingsMenuChecks 再从设置回灌，保证菜单与 settings.json 永远同源。
            var on = sender is MenuItem mi && mi.IsChecked;
            AppSettingsService.Current.CloseToTray = on;
            AppSettingsService.Save();
            App.SetCloseToTray(on);
            SyncSettingsMenuChecks();
            UiLogService.Info($"[托盘] 关窗行为已设为：{(on ? "隐藏到托盘" : "退出程序")}\n");
        }

        /// <summary>
        /// ⚙ 菜单里的显式退出。托盘不可用 / 被用户关掉时常驻图标不在，这就是唯一看得见的出口。
        /// </summary>
        private void AppExitMenu_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (Avalonia.Application.Current is App app) app.ExitApp();
        }

        /// <summary>设置缓存目录（复用既有目录选择器逻辑，不另起一份真值）。</summary>
        private async void CacheDirMenu_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            var result = await StorageProvider.OpenFolderPickerAsync(new Avalonia.Platform.Storage.FolderPickerOpenOptions
            {
                Title = "选择缓存/临时文件目录",
                AllowMultiple = false
            });
            if (result.Count > 0)
            {
                var dir = result[0].Path.LocalPath;
                if (CacheDirBox != null) CacheDirBox.Text = dir;
                AppSettingsService.Current.CacheDirectory = dir;
                AppSettingsService.Save();
                SyncSettingsMenuChecks();
                UiLogService.Info($"[缓存] 目录已设为 {dir}\n");
            }
        }

        /// <summary>在系统文件管理器中打开当前缓存目录。</summary>
        private void OpenCacheDirMenu_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            var dir = Services.PlatformServices.GetTempDir();
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
            {
                UiLogService.Info("[缓存] 缓存目录不存在或不可用\n");
                return;
            }
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = dir,
                    UseShellExecute = true      // 必须：交给 shell 用默认文件管理器打开
                });
            }
            catch (Exception ex)
            {
                UiLogService.Info($"[缓存] 打开失败：{ex.Message}\n");
            }
        }

        /// <summary>
        /// 按 Tag 在设置菜单里查项。
        /// ⚠ <c>MenuFlyout</c> 及其内部的 <c>MenuItem</c> **不在可视树**里，因此 XAML 的
        /// <c>x:Name</c> 不会生成字段、<c>FindControl</c> 也找不到（编译期就会报 CS0103）。
        /// 唯一可靠入口是按钮的 <c>Flyout</c> 属性。
        /// </summary>
        private MenuItem? FindMenuByTag(string tag)
        {
            var btn = this.FindControl<Button>("SettingsMenuBtn");
            if (btn?.Flyout is not MenuFlyout fly) return null;
            // ⚠ 必须**先比顶层项自己的 Tag**：`cachedir` / `closetotray` 这一类是
            //   `MenuFlyout` 的**直接子项**（叶子），它们的 `Items` 为空 ⇒ 只比子项会
            //   恒返回 null（实测后果：勾选态与「托盘不可用 ⇒ 灰掉 + 回显原因」全部不生效）。
            foreach (var top in fly.Items.OfType<MenuItem>())
            {
                if (top.Tag as string == tag) return top;
                foreach (var sub in top.Items.OfType<MenuItem>())
                    if (sub.Tag as string == tag) return sub;
            }
            return null;
        }

        // ═══════════ ComboBox 选项本地化（2026-09-16 新增）═══════════
        // 背景：XAML 里的 `<sys:String>中文</sys:String>` 是**元素内容**，标记扩展
        // `{ext:Loc}` 在那里不生效 ⇒ 这些选项切英文后仍是中文；而且 i18n 门禁的正则
        // 只匹配属性值，**也看不见它们**（等于一类隐形缺口）。
        // 这里改为 C# 填充，并登记到 _locCombos 以便语言切换时统一刷新。
        private readonly Dictionary<ComboBox, string[]> _locCombos = new();

        /// <summary>
        /// 用 Loc key 填充 ComboBox 选项，并登记以便语言切换时刷新。
        /// ⚠ **选项顺序必须与原 XAML 完全一致**——后端是用 <c>SelectedIndex</c> 取值的，
        /// 顺序变了会静默改变语义（界面选 A、实际跑 B），这是本项目反复出现过的坑。
        /// </summary>
        private void FillComboByLoc(ComboBox? combo, int defaultIndex, params string[] keys)
        {
            if (combo == null) return;
            _locCombos[combo] = keys;
            // ⚠ 首次填充时 ItemsSource 为空 ⇒ XAML 里写的 SelectedIndex 已被重置为 -1，
            //   必须显式给默认索引；否则选中项会丢，后端还可能拿到 -1 出错。
            var idx = combo.SelectedIndex >= 0 ? combo.SelectedIndex : defaultIndex;
            combo.ItemsSource = keys.Select(k => Services.LocalizationService.Instance[k]).ToList();
            combo.SelectedIndex = idx;
        }

        private static void ApplyLocCombo(ComboBox combo, string[] keys)
        {
            var loc = Services.LocalizationService.Instance;
            var idx = combo.SelectedIndex;
            combo.ItemsSource = keys.Select(k => loc[k]).ToList();
            combo.SelectedIndex = idx;   // 按索引保持选中项（顺序不变 ⇒ 语义不变）
        }

        /// <summary>语言切换后刷新所有已登记的 ComboBox 选项。</summary>
        private void RefreshLocCombos()
        {
            foreach (var kv in _locCombos) ApplyLocCombo(kv.Key, kv.Value);
            // 第 4 个模式项由代码填充（ComboBox 的 <sys:String> 项无法用 Loc 标记扩展）
            if (ConversionModeCombo != null && ConversionModeCombo.Items.Count > 3)
                ConversionModeCombo.Items[3] = Services.LocalizationService.Instance["gm.mode"];
            // 元数据承载候选随语言与出口容器两维变化（AVIF 只给 ISO），不走 _locCombos 的固定列表
            RefreshGainMapMetadataCombo();
        }

        /// <summary>
        /// 把当前设置回显到菜单勾选态。初始化时与每次改动后各调一次。
        /// ⚠ 只做回显，不写设置——避免「回显」反而把配置改掉。
        /// </summary>
        private void SyncSettingsMenuChecks()
        {
            try
            {
                var mode = (AppSettingsService.Current.RenderingMode ?? "auto").ToLowerInvariant();
                if (!AppSettingsService.Current.GpuAcceleration) mode = "software";
                foreach (var m in new[] { "auto", "angle", "vulkan", "software" })
                    FindMenuByTag(m)?.SetCurrentValue(MenuItem.IsCheckedProperty, m == mode);

                var dark = App.IsDarkMode();
                FindMenuByTag("dark")?.SetCurrentValue(MenuItem.IsCheckedProperty, dark);
                FindMenuByTag("light")?.SetCurrentValue(MenuItem.IsCheckedProperty, !dark);

                var lang = AppSettingsService.Current.Language ?? "zh-CN";
                var isZh = lang.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
                FindMenuByTag("zh-CN")?.SetCurrentValue(MenuItem.IsCheckedProperty, isZh);
                FindMenuByTag("en-US")?.SetCurrentValue(MenuItem.IsCheckedProperty, !isZh);

                var cache = AppSettingsService.Current.CacheDirectory;
                var cacheItem = FindMenuByTag("cachedir");
                if (cacheItem != null)
                {
                    // ⚠ 这里直接赋值会覆盖 XAML 里的 {ext:Loc} 绑定 ⇒ 必须靠
                    // 「语言切换后重新调用本方法」来保证它是新语言（LangMenu_Click 已如此）。
                    var loc = Services.LocalizationService.Instance;
                    cacheItem.Header = string.IsNullOrWhiteSpace(cache)
                        ? loc["settings.cache.set"]
                        : string.Format(loc["settings.cache.current"], cache);
                }

                // 关窗行为（2026-10-31）：勾选态跟设置走；托盘不可用时灰掉并回显原因——
                // 否则用户勾着「最小化到托盘」，App 侧却强制真退出，UI 与真实不符。
                var trayItem = FindMenuByTag("closetotray");
                // loc 在 cacheItem 分支里才声明（它是那个分支的局部量）⇒ 这里另取一份实例
                if (trayItem != null)
                {
                    trayItem.SetCurrentValue(MenuItem.IsCheckedProperty, AppSettingsService.Current.CloseToTray);
                    trayItem.SetCurrentValue(MenuItem.IsEnabledProperty, App.IsTrayAvailable);
                    Avalonia.Controls.ToolTip.SetTip(trayItem, App.IsTrayAvailable
                        ? Services.LocalizationService.Instance["settings.tray.close.tip"]
                        : string.Format(Services.LocalizationService.Instance["settings.tray.unavailable.tip"], App.TrayFailureReason));
                }
            }
            catch { /* 回显失败不影响功能 */ }
        }

        private static string DescribeRenderMode(string mode) => mode switch
        {
            "angle" => "GPU：ANGLE / D3D11",
            "vulkan" => "GPU：Vulkan",
            "software" => "CPU 软件渲染",
            _ => "自动（推荐）"
        };

        private async void BrowseCacheDir_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            var result = await StorageProvider.OpenFolderPickerAsync(new Avalonia.Platform.Storage.FolderPickerOpenOptions
            {
                Title = "选择缓存/临时文件目录",
                AllowMultiple = false
            });
            if (result.Count > 0)
            {
                var dir = result[0].Path.LocalPath;
                if (CacheDirBox != null) CacheDirBox.Text = dir;
                AppSettingsService.Current.CacheDirectory = dir;
                AppSettingsService.Save();
            }
        }

        private void ClearCacheDir_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (CacheDirBox != null) CacheDirBox.Text = "";
            AppSettingsService.Current.CacheDirectory = null;
            AppSettingsService.Save();
        }

        private void RedetectTools_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            AppSettingsService.Current.JxlLibDir = null;
            AppSettingsService.Current.WindowsArtifactsDir = null;
            AppSettingsService.Current.ExifToolPath = null;
            AppSettingsService.Current.PhotoshopPath = null;
            AppSettingsService.Save();
            if (JxlLibDirBox != null) JxlLibDirBox.Text = "";
            if (ArtifactsDirBox != null) ArtifactsDirBox.Text = "";
            if (ExifToolPathBox != null) ExifToolPathBox.Text = "";

            UiLogService.Info("正在重新自动检测外部工具...\n");
            RefreshJxlServices();
            RefreshArtifactsServices();
            ExifToolService.ClearCache();   // 用户主动入口（浏览/清除/重新检测）⇒ 必须绕开「一次进程一遍」的门控
            ExifToolService.Detect(m => UiLogService.Info(m), force: true);
            UpdateExifToolPanelState();
            RefreshPsPanelState();
            // ⚠ 旧写法到此就结束 ⇒ **顶部状态行不刷新**：用户按了"重新检测",折叠态的 ✅/❌ 与版本段
            //   还停在上一轮（`RefreshToolsStatusBar` 才是那 8 项的唯一出口）。
            //   另外"重新检测"= 环境可能变了 ⇒ GPU 报告与格式能力这两处以 ffmpeg 身份为隐含键的
            //   静态缓存必须一起作废。PLAN 目录的同理：`_planScanned` 是一次性闩,不复位
            //   就等于"整个便携包被挪了位置,重新检测仍去旧 PLAN 里找"。
            GpuCapabilityService.ClearCache();
            FormatCapabilitiesService.ClearCache();
            PlatformServices.ResetPlanFolderCache();
            PlatformServices.ResetToolLaunchabilityCache();   // 否则一次误判会在本进程里永久化（用户就是来重试的）
            RefreshToolsStatusBar();
            RegenerateCommand();
        }

        /// <summary>刷新顶部工具状态指示器（折叠态 + 展开态详情）</summary>
        private void RefreshToolsStatusBar()
        {
            // ── 折叠态：一行显示所有工具状态 ──
            if (ToolsStatusBar != null)
            {
                ToolsStatusBar.Children.Clear();
                // JXL 类
                AddToolStatus(CjxlService.IsAvailable, "cjxl");
                AddToolStatus(DjxlService.IsAvailable, "djxl");
                AddToolStatus(CjpegliService.IsAvailable, "cjpegli");
                AddSeparator();
                // exiftool
                AddToolStatus(ExifToolService.IsAvailable, "exiftool");
                AddSeparator();
                // artifacts 类
                AddToolStatus(JxrService.IsAvailable, "jxr");
                AddToolStatus(PlatformServices.ResolveAvifencPath() != null, "avifenc");
                AddToolStatus(RawService.IsAvailable, "dngtool");
            }

            // ── 展开态：3 列详细状态 ──
            PopulateCategoryTools(JxlToolsStatus, new[]
            {
                ("cjxl", CjxlService.IsAvailable),
                ("djxl", DjxlService.IsAvailable),
                ("cjpegli", CjpegliService.IsAvailable),
            });
            PopulateCategoryTools(ExifToolToolsStatus, new[]
            {
                ("exiftool", ExifToolService.IsAvailable),
            });
            PopulateCategoryTools(ArtifactsToolsStatus, new[]
            {
                ("jxr", JxrService.IsAvailable),
                ("avifenc", PlatformServices.ResolveAvifencPath() != null),
                ("dngtool", RawService.IsAvailable),
            });
            PopulateCategoryTools(PsToolsStatus, new[]
            {
                ("photoshop", PsRenderService.IsAvailable),
            });

            // 检测完成后显示紧凑状态栏
            if (ToolsCompactPanel != null) ToolsCompactPanel.IsVisible = true;
        }

        private void PopulateCategoryTools(StackPanel? panel, (string name, bool available)[] tools)
        {
            if (panel == null) return;
            panel.Children.Clear();
            foreach (var (name, ok) in tools)
            {
                panel.Children.Add(new TextBlock
                {
                    Text = $"{(ok ? "✅" : "❌")} {name}",
                    FontSize = 10,
                    Foreground = Avalonia.Media.Brushes.Gray,
                    Margin = new Avalonia.Thickness(0, 0, 2, 0)
                });
            }
        }

        private void AddToolStatus(bool available, string name)
        {
            if (ToolsStatusBar == null) return;
            ToolsStatusBar.Children.Add(new TextBlock
            {
                Text = $"{(available ? "✅" : "❌")} {name}",
                FontSize = 10,
                Foreground = Avalonia.Media.Brushes.Gray,
                Margin = new Avalonia.Thickness(0, 0, 4, 0),
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
            });
        }

        private void AddSeparator()
        {
            if (ToolsStatusBar == null) return;
            ToolsStatusBar.Children.Add(new TextBlock
            {
                Text = "│",
                FontSize = 10,
                Foreground = Avalonia.Media.Brushes.LightGray,
                Margin = new Avalonia.Thickness(2, 0, 2, 0),
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
            });
        }

        // ⚠ P7f：UI 不再自带“avifenc 是否可用”的副本（曾经这里是第三份拷贝，且漏了手动 AvifencPath）。
        //   下面两处状态展示直接问全局唯一入口 PlatformServices.ResolveAvifencPath()。

        private async void SelectFolder_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel?.StorageProvider == null) return;

            var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "选择包含图片的文件夹",
                AllowMultiple = false
            });

            if (folders == null || folders.Count == 0) return;

            var dir = folders[0].Path.LocalPath;
            // 记录当前输入基目录，后续用于保留子目录结构
            _inputBaseDir = dir;
            var supported = AppSettingsService.Current.GetEnabledExtensions();

            try
            {
                var files = Directory.EnumerateFiles(dir, "*.*", SearchOption.AllDirectories)
                    .Where(f => supported.Contains(Path.GetExtension(f).ToLower()))
                    .ToList();

                if (files.Count == 0)
                {
                    UiLogService.Info($"文件夹中未找到支持的图片文件: {dir}\n");
                    return;
                }

                _selectedFiles.Clear();
                _selectedFileBaseDirs.Clear();
                foreach (var f in files)
                {
                    _selectedFiles.Add(f);
                    _selectedFileBaseDirs[f] = dir;
                }
                AddToMediaFiles(files);
                UpdateMediaFileCount();
                UiLogService.Info($"已扫描到 {files.Count} 个文件\n");
                // 取第一个文件获取媒体信息
                _inputPath = files[0];
                if (MediaInfoText != null) MediaInfoText.Text = Services.LocalizationService.Instance["media.loading"];
                var info = await MediaInfoService.GetMediaInfoAsync(_inputPath);
                if (MediaInfoText != null) MediaInfoText.Text = $"[文件夹: {dir}]\n共 {files.Count} 个文件\n\n{info}";
            }
            catch (Exception ex)
            {
                UiLogService.Info($"文件夹扫描失败: {ex.Message}\n");
            }
        }

        /// <summary>
        /// 两图 GainMap 合成的产物路径（与 CLI 同一命名约定：`&lt;底图名&gt;_gainmap.&lt;ext&gt;`）。
        /// 单独一个入口是必要的：主界面的「保留目录结构」重算会把每个条目的 OutputPath 按
        /// <see cref="GetOutputPath"/> 重新推一遍 —— 若那里不认合成项，`_gainmap` 后缀会被悄悄丢掉
        /// （产物改成与底图同名，换目录跑一次就可能覆盖源文件）。
        /// </summary>
        private string GetComposeOutputPath(string sdrPath, string format, string? outDirOverride, string? inputBaseDir)
        {
            string basePath;
            if (!string.IsNullOrWhiteSpace(outDirOverride))
            {
                var ext = format switch { "jpegli" => "jpg", "apng" => "png", _ => format };
                basePath = Path.Combine(outDirOverride!, Path.GetFileNameWithoutExtension(sdrPath) + "." + ext);
            }
            else
            {
                basePath = GetOutputPath(sdrPath, format, inputBaseDir);
            }
            return Path.Combine(
                Path.GetDirectoryName(basePath) ?? "",
                Path.GetFileNameWithoutExtension(basePath) + "_gainmap" + Path.GetExtension(basePath));
        }

        private string GetOutputPath(string inputPath, string format, string? overrideInputBaseDir = null)
        {
            // jpegli 生成标准 .jpg，apng 生成 .png
            var ext = format switch
            {
                "jpegli" => "jpg",
                "apng" => "png",
                _ => format
            };
            var outDir = AppSettingsService.Current.OutputDirectory;
            var fileName = Path.GetFileNameWithoutExtension(inputPath) + "." + ext;

            string resultPath;
            if (string.IsNullOrWhiteSpace(outDir))
            {
                resultPath = Path.ChangeExtension(inputPath, ext);
            }
            else
            {
                // 当用户选择保留输入文件夹结构时，且存在输入基目录，则在输出目录下重建相对路径
                var baseDirToUse = overrideInputBaseDir ?? _inputBaseDir;
                if (AppSettingsService.Current.PreserveInputFolderStructure && !string.IsNullOrWhiteSpace(baseDirToUse))
                {
                    try
                    {
                        var rel = Path.GetRelativePath(baseDirToUse!, inputPath);
                        // 如果不是基于 base 的子路径（例如不同盘符），Path.GetRelativePath 会以 ".." 开头
                        if (rel.StartsWith(".."))
                        {
                            resultPath = Path.Combine(outDir, fileName);
                        }
                        else
                        {
                                        var relDir = Path.GetDirectoryName(rel);
                                        // 尝试保留最外层目录名
                                        var baseTrim = baseDirToUse!.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                                        var baseFolderName = string.IsNullOrEmpty(baseTrim) ? null : Path.GetFileName(baseTrim);
                                        if (!string.IsNullOrEmpty(relDir))
                                        {
                                            string destDir;
                                            if (!string.IsNullOrEmpty(baseFolderName))
                                                destDir = Path.Combine(outDir, baseFolderName, relDir);
                                            else
                                                destDir = Path.Combine(outDir, relDir);
                                            resultPath = Path.Combine(destDir, fileName);
                                        }
                                        else
                                        {
                                            if (!string.IsNullOrEmpty(baseFolderName))
                                                resultPath = Path.Combine(outDir, baseFolderName, fileName);
                                            else
                                                resultPath = Path.Combine(outDir, fileName);
                                        }
                        }
                    }
                    catch
                    {
                        resultPath = Path.Combine(outDir, fileName);
                    }
                }
                else
                {
                    resultPath = Path.Combine(outDir, fileName);
                }
            }

            try
            {
                return Path.GetFullPath(resultPath);
            }
            catch
            {
                return resultPath;
            }
        }

        /// <summary>
        /// 判断输入文件是否为 JPEG 格式（用于 JPEG→JXL 快速路径检测）
        /// </summary>
        private static bool IsJpegInput(string path)
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            return ext is ".jpg" or ".jpeg" or ".jpe" or ".jfif";
        }

        /// <summary>
        /// 解析增益图质量：勾选"跟随主图"返回 -1，否则从 TextBox 读取 1-100 的值
        /// </summary>
        /// <summary>判断当前选择的色彩空间是否为 HDR（BT.2020 PQ/HLG 或 P3 PQ 或高级参数 PQ/HLG 传输函数）。
        /// Gain Map (Ultra HDR) 仅在 HDR 色彩下有意义（记录 HDR 高光扩展），SDR 内容 headroom=1 无增益。</summary>
        /// <summary>刷新选项可用性，但**保住用户已设的目标色域 / 位深 / 质量**（D-1 的「快照—回放」抽成方法，2026-10-12）。
        /// <para><b>为什么必须有</b>：<c>UpdateOptionAvailability()</c> 内部是**无条件复位**——位深与色域都是
        /// <c>Items.Clear()</c> + 重建后 <c>SelectedIndex = 0</c>（见该方法内 <c>BitDepthCombo</c> 与
        /// <c>ColorSpaceCombo</c> 那两段），质量被写成该格式的默认值（<c>GetDefaultQuality(fmt3)</c>，
        /// jpg = 92，见 <c>Models/FfmpegOptions.cs</c> 那张表）。
        /// 「用户改了格式」时这是**期望行为**（候选集变了，旧值可能已非法）；但**没换格式**的刷新
        /// ——启动探测收尾的 <c>Dispatcher.UIThread.Post</c>、<c>InitializeCapabilitiesAsync()</c> 的
        /// <c>await</c> 之后那一次——会把用户刚选好的三项静默冲掉。
        /// 2026-10-12 由 GroupO 的 O2/O3 <b>间歇红</b>抓到，读数是 <c>Display P3→auto</c>、
        /// 位深 <c>8→auto</c>、质量 <c>74→92</c>（92 正是那张默认表算出来的）；同一二进制秒级重跑可绿，
        /// 说明它取决于「那拍何时落地」而非用例本身。</para>
        /// <para><b>语义与 2026-09-20 的 D-1 修法逐字相同</b>（原先内联在 <c>HdrMode_Changed</c> 里）：
        /// 回写一律走 <c>SetComboByValue</c> ⇒ 值若不在新候选集里就**保持刷新后的默认**，绝不写进非法值；
        /// 顺序色域先、位深后（HDR 色域会联动位深 ⇒ 用户的显式位深必须是最后一次写入）；
        /// 纯无损格式（png/tiff/apng）的质量被产品语义锁定 100，不回写。</para>
        /// <para>⚠ 只给「**没有换格式**」的刷新点用。<c>FormatCombo_SelectionChanged</c>、
        /// 预设应用、格式列表重建那三处**一字不变**（D-1 明确限定，避免动到「切格式 ⇒ 重建候选集」的既有语义）。</para>
        /// </summary>
        private void RefreshOptionsKeepingTargets()
        {
            var keepColorSpace = ColorSpaceCombo?.SelectedItem as string;
            var keepBitDepth = BitDepthCombo?.SelectedItem as string;
            var keepQuality = QualitySlider?.Value ?? double.NaN;
            var keepFmt = NormalizeFormat(FormatCombo?.SelectedItem as string);
            UpdateOptionAvailability();
            // ⚠ 顺序：色域先、位深后。HDR 色域会触发位深自动联动（`ColorSpaceCombo_SelectionChanged`）
            //   ⇒ 后写位深 = 用户的显式位深是**最后一次写入**（与「用户选择即终态」的语义一致）。
            SetComboByValue(ColorSpaceCombo, keepColorSpace);
            SetComboByValue(BitDepthCombo, keepBitDepth);
            if (QualitySlider != null && !double.IsNaN(keepQuality)
                && keepFmt is not ("png" or "tiff" or "apng"))
            {
                QualitySlider.Value = keepQuality;
            }
        }

        /// <summary>GainMap 独立开关变化：切换子选项面板可见性 + 刷新色彩面板（仅CICP 例外）与命令。</summary>
        private void JpegGainMap_Changed(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            UpdateGainMapPanelVisibility();
            UpdateIccPanelVisibility();
            // ── D-1（2026-09-20）+ 2026-10-12 扩展：所有**没换格式**的刷新都走同一个保护方法 ──────
            //   勾/取消「GainMap (Ultra HDR)」会改变 JPEG 的 HDR 能力 ⇒ 目标色域列表需重新过滤，
            //   但用户已选的色域 / 位深 / 质量必须留住。快照—回放的语义（含「值不在新候选集里就不回写」
            //   ⇒ 保持刷新后的默认，绝不写进非法值；顺序色域先、位深后；纯无损格式的质量不回写）
            //   见 `RefreshOptionsKeepingTargets()` 的文档注释。
            //   ⚠ 2026-10-12：原先这段只保护**本处理器**，注释也写着"另外 5 个调用点一字不变"；
            //     但启动探测收尾的 Post 与 `InitializeCapabilitiesAsync()` 的 await 之后那两次
            //     **同样没换格式**的刷新仍在裸调 ⇒ GroupO 的 O2/O3 间歇红（读数 auto/auto/92）。
            //     现已两处改走保护方法。**仍然裸调**的是"切格式 ⇒ 重建候选集"那三处
            //     （`FormatCombo_SelectionChanged`、格式列表重建的兜底分支、简易预设）与预设应用，
            //     它们的复位是**期望行为**，行为一字未动。
            RefreshOptionsKeepingTargets();
            UpdateQualityLabel();
            RegenerateCommand();
        }

        private bool IsHdrColorSelected()
        {
            var cs = ColorSpaceCombo?.SelectedItem as string;
            if (cs is "BT.2020 PQ" or "BT.2020 HLG" or "P3 PQ") return true;
            if (UseAdvancedColor?.IsChecked == true)
            {
                var trc = ColorTrcCombo?.SelectedItem as string;
                if (trc is "smpte2084" or "arib-std-b67") return true;
            }
            return false;
        }

        /// <summary>解析增益图类型：0=灰度(1通道), 1=RGB(3通道)。回退到旧 CheckBox 语义。</summary>
        private bool ParseGainMapMultiChannel()
        {
            if (JpegGainMapTypeCombo != null)
                return JpegGainMapTypeCombo.SelectedIndex == 1;
            // 兼容：旧 CheckBox（XAML 已移除，此路径仅旧预设/旧二进制）
            return JpegGainMapMultiChannelCheck?.IsChecked ?? false;
        }

        /// <summary>解析底图色域：0=sRGB SDR 底（默认）, 1=Rec.2020 SDR 底（广色域）；HDR 始终由增益图承载。
        /// JXL v1 的 jhgm 只支持 sRGB 底图 ⇒ 即使旧预设/隐藏控件残留 bt2020，也在这里归零。</summary>
        private string ParseGainMapBaseGamut()
        {
            var fmt = NormalizeFormat(FormatCombo?.SelectedItem as string);
            if (fmt == "jxl") return "srgb";
            return JpegGainMapBaseCombo?.SelectedIndex == 1 ? "bt2020" : "srgb";
        }

        /// <summary>解析元数据方式。取值域只有一处定义 = <see cref="GainMapEncoder.GainMapMetadataModes"/>
        /// （下拉项顺序与它一致），越界一律回落默认档，不在 UI 里另抄一份字符串表。
        /// AVIF 的 tmap 只有 ISO 形式、JXL 的 jhgm 也只有 ISO 形式 ⇒ 即使旧预设/隐藏控件残留
        /// xmp/both，也在这里按出口格式归一，避免后端收到必然被拒的组合。</summary>
        private string ParseGainMapMetadata()
        {
            var fmt = NormalizeFormat(FormatCombo?.SelectedItem as string);
            if (GainMapEncoder.FormatCarriesGainMap(fmt) && fmt != "jpg" && fmt != "jpeg" && fmt != "jpegli")
                return GainMapEncoder.GainMapMetadataDefault;
            var modes = GainMapEncoder.GainMapMetadataModes;
            int idx = JpegGainMapMetadataCombo?.SelectedIndex ?? -1;
            if (idx < 0 || idx >= modes.Length) return GainMapEncoder.GainMapMetadataDefault;
            return modes[idx];
        }

        private int ParseGainMapQuality()
        {
            if (JpegGainMapFollowMainCheck?.IsChecked == true)
                return -1;
            if (int.TryParse(JpegGainMapQualityBox?.Text, out var q))
                return Math.Clamp(q, 1, 100);
            return -1; // 默认跟随主图
        }

        /// <summary>
        /// 解析目标亮度 (nit)：从 TextBox 读取 200-10000 的值
        /// </summary>
        private int ParseGainMapNits()
        {
            if (int.TryParse(JpegGainMapNitsBox?.Text, out var n))
                return Math.Clamp(n, 200, 10000);
            return 1000;
        }

        /// <summary>解析 HDR 色彩格式：当前仅支持 0=p010</summary>
        private int ParseGainMapHdrCf()
        {
            // 仅 p010 (ffmpeg rawvideo 不支持 rgba1010102 / rgbahalffloat 的 packed 布局)
            return 0;
        }

        /// <summary>解析增益图下采样因子。默认半分辨率(2)，仅在勾选"高级编码选项"时使用手动设置。</summary>
        private int ParseGainMapDownsample()
        {
            if (UseAdvancedCodec?.IsChecked != true)
                return 2;  // 默认半分辨率
            return JpegGainMapDownsampleCombo?.SelectedIndex switch
            {
                0 => 1,    // 满分辨率
                2 => 4,    // 1/4
                3 => 8,    // 1/8
                4 => 16,   // 1/16
                _ => 2     // 1/2 (默认)
            };
        }

        /// <summary>解析 JPEG 渐进模式 (Gain Map / mjpeg 路径): -1=自动, 0=基线, 1=渐进</summary>
        private int ParseJpegProgressiveId()
        {
            if (UseAdvancedCodec?.IsChecked != true)
                return -1;  // 未展开高级选项时自动
            return JpegProgressiveCombo?.SelectedIndex switch
            {
                0 => -1,  // 自动
                1 => 0,   // 顺序 (sequential，旧文案「基线/标准」见 §13：产物可能是 SOF0 或 SOF1)
                2 => 1,   // 渐进式
                _ => 0
            };
        }

        /// <summary>增益图质量 +/- 按钮调整</summary>
        private void AdjustGainMapQuality(int delta)
        {
            var current = ParseGainMapQuality();
            if (current < 0) current = 75; // 从「跟随主图」切换到手动时，默认 75（⚠ 引号用「」：直引号会被 _probe-cjk-hardcode-scan.ps1 误计成硬编码文案，见该脚本口径②）
            var val = Math.Clamp(current + delta, 1, 100);
            if (JpegGainMapQualityBox != null)
                JpegGainMapQualityBox.Text = val.ToString();
        }

        /// <summary>Nits Slider 变更时同步到 TextBox</summary>
        private void SyncNitsToSlider()
        {
            if (JpegGainMapNitsSlider == null || JpegGainMapNitsBox == null) return;
            if (int.TryParse(JpegGainMapNitsBox.Text, out var n))
                JpegGainMapNitsSlider.Value = Math.Clamp(n, 200, 10000);
        }

        private async void OpenPresetManager_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            var win = new PresetManagerWindow();
            win.CurrentSettings = BuildPresetData();
            await win.ShowDialog(this);

            if (win.AppliedPreset != null)
            {
                ApplyPresetData(win.AppliedPreset);
                RegenerateCommand();
                UiLogService.Info("[预设] 已应用预设配置\n");
            }
        }

        private Models.PresetData BuildPresetData()
        {
            return new Models.PresetData
            {
                Format = FormatCombo?.SelectedItem as string,
                Quality = (int)(QualitySlider?.Value ?? 92),
                Chroma = ChromaCombo?.SelectedItem as string,
                ColorSpace = ColorSpaceCombo?.SelectedItem as string,
                UseAdvancedColor = UseAdvancedColor?.IsChecked ?? false,
                ColorPrimaries = ColorPrimariesCombo?.SelectedItem as string,
                ColorTrc = ColorTrcCombo?.SelectedItem as string,
                ColorMatrix = ColorMatrixCombo?.SelectedItem as string,
                ColorRange = MapColorRangeValue(ColorRangeCombo?.SelectedItem as string),
                // Missing is a historical preset; auto is an explicit reset.
                ColorOutMatrix = MapOutMatrixValue(OutputMatrixCombo?.SelectedItem as string) ?? "auto",
                TonemapCurve = null, // tonemap 曲线内部默认 mobius
                // R3（2026-11-09）：tone-map / engine 进 preset（旧预设 JSON 无这两个键 ⇒ null ⇒
                // ApplyPresetData 的 SetComboByValue 对 null 直接 return，控件保持现状）。
                ColorToneMap = ColorToneMapCombo?.SelectedItem as string,
                ColorEngine = ColorEngineCombo?.SelectedItem as string,
                BitDepth = BitDepthCombo?.SelectedItem as string,
                AutoThreads = AutoThreadsCheck?.IsChecked ?? true,
                SingleThread = SingleThreadCheck?.IsChecked ?? false,
                ManualThreads = (int)(ThreadsBox?.Value ?? 4),
                MetadataMode = MetadataModeCombo?.SelectedIndex == 1 ? "StripAll" : "PreserveAll",
                Lossless = LosslessCheck?.IsChecked ?? false,
                UseAdvancedCodec = UseAdvancedCodec?.IsChecked ?? false,
                PngPred = PngPredCombo?.SelectedIndex >= 0
                    ? _pngPredValues[Math.Min(PngPredCombo.SelectedIndex, _pngPredValues.Length - 1)]
                    : null,
                PngOptimizer = PngOptimizerCombo?.SelectedIndex >= 0
                    ? _pngOptimizerValues[Math.Min(PngOptimizerCombo.SelectedIndex, _pngOptimizerValues.Length - 1)]
                    : null,
                PngDpi = PngDpiBox?.Value > 0 ? (int?)PngDpiBox.Value : null,
                WebpPreset = WebpPresetCombo?.SelectedItem as string,
                AvifCpuUsed = (int?)AvifCpuUsedBox?.Value,
                AvifTune = AvifTuneCombo?.SelectedItem as string,
                AvifPreset = GetAvifPresetValue(),
                AvifStillPicture = AvifStillPictureCheck?.IsChecked,
                JxlEffort = (int?)JxlEffortBox?.Value,
                JxlModular = JxlModularCheck?.IsChecked,
                JpegHuffman = JpegHuffmanCombo?.SelectedItem as string,
                JpegDct = JpegDctCombo?.SelectedItem as string,
                JpegProgressiveId = ParseJpegProgressiveId(),
                JxlPreserveUltrahdr = JxlPreserveUltrahdrCheck?.IsChecked ?? true,
                JxlLosslessJpeg = JxlLosslessJpegCheck?.IsChecked ?? true,
                TiffCompressionAlgo = TiffCompressionCombo?.SelectedItem as string,
                // ── 编码器后端 ──
                EncoderBackend = GetCurrentEncoderBackend().ToString(),
                JpegEncoder = GetJpegEncoderChoice().ToString(),
                JpegEntropyIccOptimize = JpegEntropyIccCheck?.IsChecked ?? true,
                JpegEntropyLevel = GetJpegEntropyLevel().ToString(),
                JpegEntropyGainMap = GetJpegEntropyGainMap(),
                JpegEntropyGainMapMetadata = GetJpegEntropyGainMapMetadata(),
                // ── Gain Map ──
                JpegGainMap = JpegGainMapCheck?.IsChecked == true
                    && GainMapEncoder.FormatCarriesGainMap(NormalizeFormat(FormatCombo?.SelectedItem as string)),
                JpegGainMapQuality = ParseGainMapQuality(),
                JpegGainMapTargetNits = ParseGainMapNits(),
                JpegGainMapMultiChannel = ParseGainMapMultiChannel(),
                JpegGainMapBaseGamut = ParseGainMapBaseGamut(),
                JpegGainMapMetadata = ParseGainMapMetadata(),
                JpegGainMapDownsample = ParseGainMapDownsample(),
                // ── WebP 无损压缩级别 ──
                WebpCompressionLevel = (int?)WebpCompressionBox?.Value,
                // ── AVIF 扩展 ──
                AvifSvtPreset = (int?)SvtPresetBox?.Value,
                AvifSvtTune = SvtTuneCombo?.SelectedItem as string,
                AvifHwPreset = HwPresetCombo?.SelectedItem as string,
                AvifHwPresetLevel = GetAvifHwPresetLevel(),
                AvifRowMt = AvifRowMtCheck?.IsChecked,
                // ── libaom-av1 高级图像 ──
                AvifAqMode = ParseAvifAqMode(),
                AvifEnableCdef = AvifCdefCheck?.IsChecked,
                AvifEnableIntrabc = AvifIntrabcCheck?.IsChecked,
                AvifDenoiseLevel = AvifDenoiseBox?.Value > 0 ? (int?)AvifDenoiseBox.Value : null,
                // ── NVENC 高级 ──
                AvifNvencAqStrength = (int?)AvifNvencAqBox?.Value,
                AvifNvencSpatialAq = AvifNvencSpatialAqCheck?.IsChecked,
                // ── QSV/VAAPI ──
                AvifLowPower = AvifQsvLowPowerCheck?.IsChecked ?? AvifVaapiLowPowerCheck?.IsChecked,
                // ── cjpegli 扩展 ──
                CjpegliChromaSubsampling = JpegliChromaCombo?.SelectedItem as string,
                CjpegliProgressiveId = JpegliProgressiveCombo?.SelectedIndex switch { 1 => 0, 2 => 2, _ => -1 },
                CjpegliOptimize = JpegliOptimizeCheck?.IsChecked,
                CjpegliAdaptiveQuant = JpegliAdaptiveQuantCheck?.IsChecked,
                CjpegliEncoderBackend = JpegliEncoderBackendCombo?.SelectedIndex == 1 ? "sjpeg" : "libjpeg",
                CjpegliPsnrTarget = (float)(JpegliPsnrBox?.Value ?? 0),
                // ── cjxl 高级 ──
                CjxlProgressive = CjxlProgressiveCheck?.IsChecked ?? false,
                CjxlPhotonNoiseIso = (int)(CjxlPhotonNoiseBox?.Value ?? 0),
                CjxlAutoPhotonNoise = CjxlAutoPhotonNoiseCheck?.IsChecked ?? false,
                StripExifGps = StripExifGpsCheck?.IsChecked ?? false,   // 控件缺席时按产品默认=不勾选（全保留）
                StripExifTime = StripExifTimeCheck?.IsChecked ?? false,
                StripExifCamera = StripExifCameraCheck?.IsChecked ?? false,
                StripExifAll = StripExifAllCheck?.IsChecked ?? false,
                StripXmp = StripXmpCheck?.IsChecked ?? false,
                AppendPngExtension = AppendPngExtCheck?.IsChecked ?? false,
                // ── DNG 输出选项 ──
                DngCompression = DngCompressionCombo?.SelectedIndex == 1 ? 1 : 0,
                DngJxlQuality = ParseInt(DngJxlQualityBox?.Text, 0, 0, 100),
                DngLinear = DngLinearCombo?.SelectedIndex == 1,
                DngJxlEffort = (int)(DngJxlEffortBox?.Value ?? 7),
                DngJxlDecodeSpeed = (int)(DngJxlDecodeSpeedBox?.Value ?? 4),
                DngHighlightMode = DngHighlightCombo?.SelectedIndex ?? 1,
                DngBitDepth = DngBitDepthCombo?.SelectedIndex == 0 ? 8 : 16,
                DngLensCorrection = DngLensCheck?.IsChecked ?? false,
                // ── Snapshot backfill: axes BuildPresetData never wrote (2026-09-26) ──
                // Without these the round trip Build -> Apply silently dropped them, and since
                // simple mode now enqueues from the advanced-mode UI state, a preset that cannot
                // express an axis no longer reproduces the state it was saved from.
                ConversionMode = ConversionModeCombo?.SelectedIndex,
                EncoderName = EncoderCombo?.SelectedItem as string,
                ColorGamutMap = GetColorGamutMap(),
                RawColorTarget = RawColorTargetCombo?.SelectedItem as string,
                CjxlEffort = (int?)CjxlEffortBox?.Value,
                TiffDpi = TiffDpiBox?.Value > 0 ? (int?)TiffDpiBox.Value : null,
                EnableThumbnail = EnableThumbnailCheck?.IsChecked ?? false,
                ThumbnailLongEdge = ThumbnailSizeBox?.Value > 0 ? (int?)ThumbnailSizeBox.Value : null,
                ThumbnailQuality = ThumbnailQualityBox?.Value > 0 ? (int?)ThumbnailQualityBox.Value : null,
                AnimationFps = ParseOptionalInt(AnimationFpsBox?.Text, 1, 60),
                AnimationLoop = ParseInt(AnimationLoopBox?.Text, 0, -1, 999),
                AnimationScaleW = ParseOptionalInt(AnimationScaleWBox?.Text, 0, 4096) ?? 0,
                AnimationDuration = ParseOptionalDouble(AnimationDurationBox?.Text, 0.1, 3600) ?? 0,
                GifPaletteOptimize = GifPaletteCheck?.IsChecked ?? true,
                GifDither = GifDitherCheck?.IsChecked ?? true,
                EnableMaxDimension = EnableMaxDimensionCheck?.IsChecked ?? false,
                MaxDimension = (int?)MaxDimensionBox?.Value ?? 1920,
                // ── 色彩策略 ──
                // 必须**同时**写两个字段（实测缺陷，2026-09-19）：
                //   · `ColorStrategy` 是新预设的**真值**（PresetData.cs:144-145）；
                //   · `IccMode` 是**遗留**字段（PresetData.cs:142-143），保留它旧版本应用仍能读新预设（向后兼容）。
                // 此前只写 IccMode ⇒ 载入侧 FfmpegOptions.ApplyPresetData（FfmpegOptions.cs:135-138）先读
                // ColorStrategy（为空）再回退 FromIccMode(IccMode)，而两处对同名按钮语义互斥
                // （GetIccMode:2514-2520 vs GetColorStrategy:2523-2529）⇒ 中间两个模式往返错位：
                //   IccModeBake(BakeCicpOnly) 存 BakeToStandard → 载入 Recommended
                //   IccModeBakeOnly(Manual)   存 BakeOnly       → 载入 BakeCicpOnly
                // ⚠ 取值必须是 ColorStrategyMapper.TryParse 认得的**规范串**（PresetData.cs:144 自述格式
                //   recommended/carry/cicp-only/manual），**不能**用 `Enum.ToString()`：实测
                //   `BakeCicpOnly` 不在 TryParse 的别名表内（ColorStrategy.cs:56-71），ToString() 写出的
                //   "BakeCicpOnly" 会被 TryParse 拒绝 ⇒ 又回退 IccMode 迁移 ⇒ IccModeBake 仍然错位。
                ColorStrategy = GetColorStrategy() switch
                {
                    Models.ColorStrategy.CarryIcc => "carry-icc",
                    Models.ColorStrategy.BakeCicpOnly => "cicp-only",
                    Models.ColorStrategy.Manual => "manual",
                    _ => "recommended",
                },
                IccMode = GetIccMode().ToString(),
                IccFilePath = null, // 新模式不使用外部 ICC
                // (源色彩空间已改为自动 CICP+ICC 检测)
                // (烘焙目标取主色域下拉，旧 IccTargetColorSpace 字段已移除)
                Concurrency = GetConcurrencyValue(),
                MaxQueueSize = GetConcurrencyValue()
            };
        }

        private void ApplyPresetData(Models.PresetData p)
        {
            // 危险模式不能随预设带入：每次载入预设都要求用户重新勾选并看完 10 秒免责声明。
            ResetReplaceSourceMode();
            _pendingEncoderPreset = null;
            _pendingPresetMatrix = null;
            // Format / mode handlers still advance the generation and rebuild their normal options,
            // but their intermediate refreshes are coalesced into this preset's final refresh.
            bool wasApplyingPresetFormat = _applyingPresetFormat;
            _applyingPresetFormat = true;
            try { ApplyPresetDataCore(p); }
            finally { _applyingPresetFormat = wasApplyingPresetFormat; }
        }

        private void ApplyPresetDataCore(Models.PresetData p)
        {
            // Mode first: ConversionMode_SelectionChanged rebuilds FormatCombo's item list
            // (still / animated / RAW carry disjoint format sets), so a format written before the
            // mode would be dropped when that rebuild runs. null = preset predates the axis.
            var presetMode = p.ConversionMode
                ?? (string.IsNullOrWhiteSpace(p.Format) ? null : ModeOfPresetFormat(p.Format));
            if (presetMode.HasValue && ConversionModeCombo != null
                && ConversionModeCombo.SelectedIndex != presetMode.Value)
            {
                ConversionModeCombo.SelectedIndex = presetMode.Value;
            }
            SetComboByValue(FormatCombo, p.Format);
            if (QualitySlider != null && p.Quality >= 0) QualitySlider.Value = p.Quality;
            SetComboByValue(ChromaCombo, p.Chroma);
            SetComboByValue(BitDepthCombo, p.BitDepth);
            SetComboByValue(ColorSpaceCombo, p.ColorSpace);
            if (UseAdvancedColor != null) UseAdvancedColor.IsChecked = p.UseAdvancedColor;
            SetComboByValue(ColorPrimariesCombo, p.ColorPrimaries);
            SetComboByValue(ColorTrcCombo, p.ColorTrc);
            SetComboByValue(ColorMatrixCombo, p.ColorMatrix);
            // Output matrix is restored after the encoder's capability set is known.
            // R3（2026-11-09）：tone-map / engine 恢复（SetComboByValue 对 null 早退 ⇒ 旧预设不动控件）
            SetComboByValue(ColorToneMapCombo, p.ColorToneMap);
            SetComboByValue(ColorEngineCombo, p.ColorEngine);
            SetColorRangeCombo(p.ColorRange);
            // JPEG ICC 版本回放：SetIccVersionCombo 对 null/旧预设早退（停默认 v4.4 index 0），不覆盖控件。
            SetIccVersionCombo(p.IccProfileVersion);
            if (AutoThreadsCheck != null) AutoThreadsCheck.IsChecked = p.AutoThreads;
            if (SingleThreadCheck != null) SingleThreadCheck.IsChecked = p.SingleThread;
            if (ThreadsBox != null) ThreadsBox.Value = p.ManualThreads;
            UpdateThreadControls();
            if (MetadataModeCombo != null)
            {
                if (p.MetadataMode == "StripAll")
                    MetadataModeCombo.SelectedIndex = 1;
                else
                    MetadataModeCombo.SelectedIndex = 0;
            }
            // ExifTool 选项
            if (StripExifGpsCheck != null) StripExifGpsCheck.IsChecked = p.StripExifGps;
            if (StripExifTimeCheck != null) StripExifTimeCheck.IsChecked = p.StripExifTime;
            if (StripExifCameraCheck != null) StripExifCameraCheck.IsChecked = p.StripExifCamera;
            if (StripExifAllCheck != null) StripExifAllCheck.IsChecked = p.StripExifAll;
            if (StripXmpCheck != null) StripXmpCheck.IsChecked = p.StripXmp;
            if (LosslessCheck != null) LosslessCheck.IsChecked = p.Lossless;
            if (UseAdvancedCodec != null) UseAdvancedCodec.IsChecked = p.UseAdvancedCodec;
            SetComboByValueOrIndex(PngPredCombo, p.PngPred, _pngPredValues);
            SetComboByValueOrIndex(PngOptimizerCombo, p.PngOptimizer, _pngOptimizerValues);
            if (PngDpiBox != null && p.PngDpi.HasValue) PngDpiBox.Value = p.PngDpi.Value;
            SetComboByValue(WebpPresetCombo, p.WebpPreset);
            if (AvifCpuUsedBox != null && p.AvifCpuUsed.HasValue) AvifCpuUsedBox.Value = p.AvifCpuUsed.Value;
            SetComboByValue(AvifTuneCombo, p.AvifTune);
            // AvifPreset 由编码器上下文动态决定（SVT: SvtPresetBox, libaom: 不可用）
            if (AvifStillPictureCheck != null && p.AvifStillPicture.HasValue) AvifStillPictureCheck.IsChecked = p.AvifStillPicture.Value;
            if (JxlEffortBox != null && p.JxlEffort.HasValue) JxlEffortBox.Value = p.JxlEffort.Value;
            if (JxlModularCheck != null && p.JxlModular.HasValue) JxlModularCheck.IsChecked = p.JxlModular.Value;
            SetComboByValue(JpegHuffmanCombo, p.JpegHuffman);
            if (JpegProgressiveCombo != null && p.JpegProgressiveId is >= -1 and <= 1)
                JpegProgressiveCombo.SelectedIndex = p.JpegProgressiveId + 1;  // -1→0(自动), 0→1(基线), 1→2(渐进)
            if (JxlPreserveUltrahdrCheck != null) JxlPreserveUltrahdrCheck.IsChecked = p.JxlPreserveUltrahdr;
            if (JxlLosslessJpegCheck != null) JxlLosslessJpegCheck.IsChecked = p.JxlLosslessJpeg;
            // ── Gain Map (Ultra HDR) ──
            if (JpegGainMapTypeCombo != null)
                JpegGainMapTypeCombo.SelectedIndex = p.JpegGainMapMultiChannel ? 1 : 0;
            if (JpegGainMapBaseCombo != null)
                JpegGainMapBaseCombo.SelectedIndex =
                    string.Equals(p.JpegGainMapBaseGamut, "bt2020", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            if (JpegGainMapMetadataCombo != null)
            {
                // 未知/缺字段（旧预设）一律落默认档 iso，而不是留空选择
                int metaIdx = System.Array.IndexOf(GainMapEncoder.GainMapMetadataModes,
                    (p.JpegGainMapMetadata ?? GainMapEncoder.GainMapMetadataDefault).Trim().ToLowerInvariant());
                JpegGainMapMetadataCombo.SelectedIndex = metaIdx >= 0 ? metaIdx : 0;
            }
            if (JpegGainMapFollowMainCheck != null)
            {
                JpegGainMapFollowMainCheck.IsChecked = p.JpegGainMapQuality < 0;
                if (JpegGainMapQualityPanel != null)
                    JpegGainMapQualityPanel.IsVisible = p.JpegGainMapQuality >= 0;
                if (JpegGainMapQualityBox != null && p.JpegGainMapQuality >= 0)
                    JpegGainMapQualityBox.Text = p.JpegGainMapQuality.ToString();
            }
            if (JpegGainMapNitsBox != null && p.JpegGainMapTargetNits > 0)
                JpegGainMapNitsBox.Text = p.JpegGainMapTargetNits.ToString();
            if (JpegGainMapDownsampleCombo != null)
                JpegGainMapDownsampleCombo.SelectedIndex = p.JpegGainMapDownsample switch
                {
                    1 => 0, 2 => 1, 4 => 2, 8 => 3, 16 => 4, _ => 1
                };
            SetComboByValue(TiffCompressionCombo, p.TiffCompressionAlgo);
            if (TiffDpiBox != null && p.TiffDpi.HasValue) TiffDpiBox.Value = p.TiffDpi.Value;
            if (EnableThumbnailCheck != null) EnableThumbnailCheck.IsChecked = p.EnableThumbnail;
            if (ThumbnailSizeBox != null && p.ThumbnailLongEdge.HasValue) ThumbnailSizeBox.Value = p.ThumbnailLongEdge.Value;
            if (ThumbnailQualityBox != null && p.ThumbnailQuality.HasValue) ThumbnailQualityBox.Value = p.ThumbnailQuality.Value;
            // ── DNG 输出选项恢复 ──
            if (DngCompressionCombo != null)
                DngCompressionCombo.SelectedIndex = p.DngCompression == 1 ? 1 : 0;
            if (DngJxlQualityBox != null)
                DngJxlQualityBox.Text = p.DngJxlQuality.ToString();
            if (DngLinearCombo != null)
                DngLinearCombo.SelectedIndex = p.DngLinear ? 1 : 0;
            if (DngJxlEffortBox != null)
                DngJxlEffortBox.Value = Math.Clamp(p.DngJxlEffort, 1, 9);
            if (DngJxlDecodeSpeedBox != null)
                DngJxlDecodeSpeedBox.Value = Math.Clamp(p.DngJxlDecodeSpeed, 1, 4);
            if (DngHighlightCombo != null)
                DngHighlightCombo.SelectedIndex = Math.Clamp(p.DngHighlightMode, 0, 2);
            if (DngLensCheck != null)
                DngLensCheck.IsChecked = p.DngLensCorrection;
            if (DngBitDepthCombo != null)
                DngBitDepthCombo.SelectedIndex = p.DngBitDepth <= 8 ? 0 : 1;
            // Encoder and capability-dependent matrix are restored after the final refresh below.
            // ── WebP 无损压缩级别 ──
            if (WebpCompressionBox != null && p.WebpCompressionLevel.HasValue)
                WebpCompressionBox.Value = p.WebpCompressionLevel.Value;
            // ── AVIF 扩展选项 ──
            if (SvtPresetBox != null && p.AvifSvtPreset.HasValue)
                SvtPresetBox.Value = p.AvifSvtPreset.Value;
            SetComboByValue(SvtTuneCombo, p.AvifSvtTune);
            SetComboByValue(HwPresetCombo, p.AvifHwPreset);
            if (AvifRowMtCheck != null && p.AvifRowMt.HasValue)
                AvifRowMtCheck.IsChecked = p.AvifRowMt.Value;
            // ── libaom-av1 高级图像 ──
            if (AvifAqModeCombo != null && !string.IsNullOrWhiteSpace(p.AvifAqMode))
                AvifAqModeCombo.SelectedIndex = p.AvifAqMode switch { "variance" => 1, "complexity" => 2, _ => 0 };
            if (AvifCdefCheck != null && p.AvifEnableCdef.HasValue) AvifCdefCheck.IsChecked = p.AvifEnableCdef.Value;
            if (AvifIntrabcCheck != null && p.AvifEnableIntrabc.HasValue) AvifIntrabcCheck.IsChecked = p.AvifEnableIntrabc.Value;
            if (AvifDenoiseBox != null && p.AvifDenoiseLevel.HasValue) AvifDenoiseBox.Value = p.AvifDenoiseLevel.Value;
            // ── NVENC ──
            if (NvencPresetCombo != null && p.AvifHwPresetLevel >= 1)
                NvencPresetCombo.SelectedIndex = Math.Clamp(p.AvifHwPresetLevel - 1, 0, 6);
            if (AvifNvencAqBox != null && p.AvifNvencAqStrength.HasValue) AvifNvencAqBox.Value = p.AvifNvencAqStrength.Value;
            if (AvifNvencSpatialAqCheck != null && p.AvifNvencSpatialAq.HasValue) AvifNvencSpatialAqCheck.IsChecked = p.AvifNvencSpatialAq.Value;
            // ── QSV/VAAPI ──
            if (QsvPresetCombo != null && p.AvifHwPresetLevel >= 1)
                QsvPresetCombo.SelectedIndex = Math.Clamp(p.AvifHwPresetLevel - 1, 0, 6);
            if (VaapiPresetCombo != null && p.AvifHwPresetLevel >= 1)
                VaapiPresetCombo.SelectedIndex = Math.Clamp(p.AvifHwPresetLevel - 1, 0, 6);
            if (AmfPresetCombo != null && p.AvifHwPresetLevel >= 1)
                AmfPresetCombo.SelectedIndex = Math.Clamp(p.AvifHwPresetLevel <= 2 ? 0 : p.AvifHwPresetLevel <= 5 ? 1 : 2, 0, 2);
            if (AvifQsvLowPowerCheck != null && p.AvifLowPower.HasValue) AvifQsvLowPowerCheck.IsChecked = p.AvifLowPower.Value;
            if (AvifVaapiLowPowerCheck != null && p.AvifLowPower.HasValue) AvifVaapiLowPowerCheck.IsChecked = p.AvifLowPower.Value;
            // ── cjpegli 扩展选项 ──
            SetComboByValue(JpegliChromaCombo, p.CjpegliChromaSubsampling);
            if (JpegliProgressiveCombo != null)
            {
                JpegliProgressiveCombo.SelectedIndex = p.CjpegliProgressiveId switch
                {
                    0 => 1,  // 基线
                    2 => 2,  // 渐进
                    _ => 0   // 自动
                };
            }
            if (JpegliOptimizeCheck != null && p.CjpegliOptimize.HasValue)
                JpegliOptimizeCheck.IsChecked = p.CjpegliOptimize.Value;
            if (JpegliAdaptiveQuantCheck != null && p.CjpegliAdaptiveQuant.HasValue)
                JpegliAdaptiveQuantCheck.IsChecked = p.CjpegliAdaptiveQuant.Value;
            // ── 2026-08-16 补齐: cjpegli 编码后端 / PSNR 目标 / cjxl 高级选项 / TIFF DPI ──
            if (JpegliEncoderBackendCombo != null)
                JpegliEncoderBackendCombo.SelectedIndex = p.CjpegliEncoderBackend == "sjpeg" ? 1 : 0;
            if (JpegliPsnrBox != null) JpegliPsnrBox.Value = (decimal)p.CjpegliPsnrTarget;
            if (CjxlProgressiveCheck != null) CjxlProgressiveCheck.IsChecked = p.CjxlProgressive;
            if (CjxlAutoPhotonNoiseCheck != null) CjxlAutoPhotonNoiseCheck.IsChecked = p.CjxlAutoPhotonNoise;
            if (CjxlPhotonNoiseBox != null) CjxlPhotonNoiseBox.Value = Math.Clamp(p.CjxlPhotonNoiseIso, 0, 3200);
            if (ConcurrencyBox != null) ConcurrencyBox.Text = Math.Clamp(p.MaxQueueSize, 1, 128).ToString();
            UpdateConcurrencyLabel();
            // ── Snapshot backfill replay (2026-09-26) ────────────────────────────────────────
            // Controls BuildPresetData now captures but this method never restored, so a preset
            // silently left them at whatever the user had. Placed before the color-strategy radio
            // block because handlers fired here (gain map enable, max dimension) rebuild panels and
            // can move that radio -- the strategy write must stay the last one.
            if (ColorGamutMapCheck != null && !string.IsNullOrWhiteSpace(p.ColorGamutMap))
                ColorGamutMapCheck.IsChecked =
                    string.Equals(p.ColorGamutMap, "on", StringComparison.OrdinalIgnoreCase);
            // RAW 输出色域模式：只在预设**带了值**时回写（与上面 ColorGamutMap 同口径）——
            // 旧预设无此字段 ⇒ 不动控件，避免把用户当前选择悄悄重置成 rec2020。
            // ⚠ 预设里可能是别名（bt2020/bt709/srgb）⇒ 先过规范化器再落到下拉项。
            if (RawColorTargetCombo != null && !string.IsNullOrWhiteSpace(p.RawColorTarget))
            {
                var wantRaw = Services.ColorSpaceRegistry.NormalizeRawColorTargetToken(p.RawColorTarget) ?? "rec2020";
                RawColorTargetCombo.SelectedItem = wantRaw is "auto" or "rec709" ? wantRaw : "rec2020";
            }
            if (CjxlEffortBox != null && p.CjxlEffort.HasValue)
                CjxlEffortBox.Value = Math.Clamp(p.CjxlEffort.Value, 1, 9);
            if (GifPaletteCheck != null) GifPaletteCheck.IsChecked = p.GifPaletteOptimize;
            if (GifDitherCheck != null) GifDitherCheck.IsChecked = p.GifDither;
            if (AnimationFpsBox != null && p.AnimationFps.HasValue)
                AnimationFpsBox.Text = p.AnimationFps.Value.ToString();
            if (AnimationLoopBox != null && p.AnimationLoop.HasValue)
                AnimationLoopBox.Text = p.AnimationLoop.Value.ToString();
            if (AnimationScaleWBox != null) AnimationScaleWBox.Text = p.AnimationScaleW.ToString();
            if (AnimationDurationBox != null && p.AnimationDuration > 0)
                AnimationDurationBox.Text = p.AnimationDuration.ToString("0.###");
            if (EnableMaxDimensionCheck != null) EnableMaxDimensionCheck.IsChecked = p.EnableMaxDimension;
            if (MaxDimensionBox != null && p.MaxDimension > 0) MaxDimensionBox.Value = p.MaxDimension;
            if (AppendPngExtCheck != null) AppendPngExtCheck.IsChecked = p.AppendPngExtension;
            if (JpegGainMapCheck != null) JpegGainMapCheck.IsChecked = p.JpegGainMap;
            SetComboByValue(JpegDctCombo, p.JpegDct);
            // ── 色彩策略单选恢复（2026-09-19 修复）──────────────────────────────────
            // 缺陷：保存侧已写规范串 ColorStrategy（BuildPresetData 内），但本方法此前**整块缺失**
            //   对 IccMode*/ColorStrategy 的引用（引用数 = 0）⇒「应用预设」后 4 个策略单选保持原样，
            //   下一次保存/编码用的是**旧策略**，预设形同虚设（违反验收面「四大模式正确」）。
            // 语义与 FfmpegOptions.ApplyPresetData（FfmpegOptions.cs:135-138）**逐条同构**：
            //   ① 优先规范串 ColorStrategyMapper.TryParse(p.ColorStrategy)（大小写/别名不敏感）；
            //   ② 否则用遗留 IccMode 迁移：Enum.TryParse<IccMode> + FromIccMode
            //      （None 与 BakeToStandard 同归 Recommended 是**有意的等价类**，不在此"修"）；
            //   ③ 两者都不可用 ⇒ **保持当前单选不变**，并在日志里**点名**两个字段的原始取值。
            //      本仓价值序：静默 < 响亮但看不懂 < 响亮且点名 ⇒ 绝不静默改写为 Recommended。
            // ⚠ 日志串**保持 ASCII**：`_probe-cjk-hardcode-scan.ps1` 的判据是「UI 面硬编码中文行
            //   不得增加」，而 `LogText.Text +=` 落进它认不出的 sink ⇒ fail-closed 计为 UI 面；
            //   本处是**新增**行且该锁余量为 0，用中文会立刻把它顶红。
            // ⚠ 位置：色域恢复不再改单选（色彩空间→ICC 模式联动已于 2026-11-14 移除），
            //   本块仍是最后一次写入策略态。
            if (Models.ColorStrategyMapper.TryParse(p.ColorStrategy, out var presetStrategy))
            {
                SetColorStrategyRadio(presetStrategy);
            }
            else if (!string.IsNullOrWhiteSpace(p.IccMode)
                     && Enum.TryParse<Models.IccMode>(p.IccMode, true, out var presetIccMode))
            {
                SetColorStrategyRadio(Models.ColorStrategyMapper.FromIccMode(presetIccMode));
            }
            else
            {
                UiLogService.Info("[preset] color strategy unresolved: ColorStrategy='"
                    + (p.ColorStrategy ?? "<null>") + "', IccMode='" + (p.IccMode ?? "<null>")
                    + "' -- current strategy radio kept unchanged");
            }
            UpdateOptionAvailability();

            // ── D-1 修复（2026-09-19）：刷新**之后**再落一次「随格式变化的控件」──────────────
            // 缺陷：`UpdateOptionAvailability()` 会 `Items.Clear()` + 重建 `ColorSpaceCombo` /
            //   `BitDepthCombo` 并把 `SelectedIndex` 归 0，还会把 `QualitySlider.Value` 设为该格式
            //   默认值 ⇒ 本方法上面写进去的**三项预设值（目标色域 / 位深 / 质量）**被**整体冲掉**
            //   （症状：「应用预设」后目标色域 / 位深 / 质量三项留不住，预设形同虚设）。
// 修法：把这三项**移到刷新之后**再写一次。**不修改刷新函数本体** ⇒ 另外 6 个调用点
//   （格式切换 `FormatCombo_SelectionChanged`、动图模式 `ConversionMode_SelectionChanged`、
//   能力初始化 `InitializeCapabilitiesAsync`、简易预设 `SimplePresetCombo_SelectionChanged`、
//   GainMap 开关 `HdrMode_Changed`）行为**一字不变**，避免动到「切格式 ⇒ 重建候选集」的既有语义。
//   ⚠ 2026-09-21 改：原先此处写的是**绝对行号**（`:1851`/`:1948`/`:2611`/`:4604`/`:5610`），
//     插入任何行都会失效（本仓 `COLOR_TRAPS §十四` 已立规「行号不是稳定标识符」）⇒ 改为**具名 handler**。
            // ⚠ 不得顺手改「PNG/TIFF/APNG 强制无损」那段——那是**既定产品语义**，
            //   被 `UiTestHost` 的 J9a / J14d-1 / L2a-L2d 三条锁住；故质量只在**非**纯无损格式上回写。
            // ⚠ 顺序：色域先、位深后。色域变更会触发 HDR 位深自动联动（`ColorSpaceCombo_SelectionChanged`），
            //   后写位深 = 预设的显式位深为**最后一次写入**（与「预设即终态」的语义一致）。
            // ⚠ 色域回写不会改坏 ICC 单选：色彩空间→ICC 模式联动已移除，
            //   ColorSpaceCombo 变更不再触碰四个策略单选（单选只由用户点击/预设显式记录改变）。
            var presetFmt = NormalizeFormat(FormatCombo?.SelectedItem as string);
            SetComboByValue(ColorSpaceCombo, p.ColorSpace);
            SetComboByValue(BitDepthCombo, p.BitDepth);
            if (QualitySlider != null && p.Quality >= 0
                && presetFmt is not ("png" or "tiff" or "apng"))
            {
                QualitySlider.Value = p.Quality;
            }

            UpdateExifToolPanelState();
            UpdateQualityLabel();

            _pendingEncoderPreset = (_formatRefreshGen, p);
            _ = RefreshEncoderListAsync();
        }

        /// <summary>
        /// Conversion mode implied by a preset format string. The three modes carry disjoint format
        /// lists (see ConversionMode_SelectionChanged), so "GIF" only ever selects in animated mode
        /// and "DNG" only in RAW mode. Presets saved before the ConversionMode axis existed rely on
        /// this, otherwise their Format write misses silently against the rebuilt item list.
        /// </summary>
        private static int ModeOfPresetFormat(string? format)
        {
            var f = (format ?? "").Trim();
            if (f.Equals("DNG", StringComparison.OrdinalIgnoreCase)) return 2;
            if (AnimatedFormats.Any(a => string.Equals(a, f, StringComparison.OrdinalIgnoreCase))) return 1;
            return 0;
        }

        private static void SetComboByValue(ComboBox? combo, string? value)
        {
            if (combo == null || value == null) return;
            for (int i = 0; i < combo.Items!.Count; i++)
            {
                if ((combo.Items[i] as string) == value)
                {
                    combo.SelectedIndex = i;
                    return;
                }
            }
        }

        // ── 色彩范围 (TV/PC) 显示文字 ↔ 规范值映射 ──
        // ComboBox 显示带说明（如 "auto（跟随输入）"），内部传递规范值 "auto"/"tv"/"pc"
        private static string MapColorRangeValue(string? display)
        {
            if (string.IsNullOrWhiteSpace(display)) return "auto";
            var t = display.Trim();
            if (t.StartsWith("tv", StringComparison.OrdinalIgnoreCase)) return "tv";
            if (t.StartsWith("pc", StringComparison.OrdinalIgnoreCase)) return "pc";
            return "auto";
        }

        private string GetColorRangeValue()
            => MapColorRangeValue(ColorRangeCombo?.SelectedItem as string);

        private void SetColorRangeCombo(string? value)
        {
            if (ColorRangeCombo == null) return;
            var v = MapColorRangeValue(value);
            for (int i = 0; i < ColorRangeCombo.Items!.Count; i++)
            {
                if (MapColorRangeValue(ColorRangeCombo.Items[i] as string) == v)
                {
                    ColorRangeCombo.SelectedIndex = i;
                    return;
                }
            }
            if (ColorRangeCombo.Items.Count > 0) ColorRangeCombo.SelectedIndex = 0;
        }

        // ── JPEG 自生成 ICC 版本：显示串 ↔ 后端 token 映射（照 MapColorRangeValue/SetColorRangeCombo 模式）──
        // 显示项恒为 ASCII："v4.4"（推荐）/ "v2.0"（最大兼容）；后端 token 为 "v4" / "v2"。
        // 不裸比显示串：按"是否以 v2 开头"归一，其余（含 null/空/未知）fail-safe 归 "v4"（后端默认档）。
        private static string MapIccVersionToken(string? display)
        {
            if (string.IsNullOrWhiteSpace(display)) return "v4";
            var t = display.Trim();
            if (t.StartsWith("v2", StringComparison.OrdinalIgnoreCase)) return "v2";
            return "v4";
        }

        // 回放预设：token → 下拉索引。null/旧预设（无该字段）不覆盖、停默认 index 0（v4.4）。
        private void SetIccVersionCombo(string? value)
        {
            if (IccVersionCombo == null) return;
            var v = MapIccVersionToken(value);
            for (int i = 0; i < IccVersionCombo.Items!.Count; i++)
            {
                if (MapIccVersionToken(IccVersionCombo.Items[i] as string) == v)
                {
                    IccVersionCombo.SelectedIndex = i;
                    return;
                }
            }
            if (IccVersionCombo.Items.Count > 0) IccVersionCombo.SelectedIndex = 0;
        }

        // ── 输出矩阵模式 显示文字 ↔ 规范 token 映射（C-GUI@1 / C-TOKEN@1）──
        // ComboBox 条目由 FillComboByLoc 本地化填充（zh「自动」「BT.601」…/ en "Auto" "BT.601"…），
        // 内部传递规范 token。归一规则与 C-TOKEN@1 对齐：大小写不敏感、空白 ⇒ null、
        // bt601 为 smpte170m 的显示别名（落模型前归一）。语义与 T2 的
        // ColorSpaceRegistry.NormalizeOutMatrixToken 相同（此处自含映射，不新增跨层依赖；
        // 未知值 fail-safe 归 null = auto ⇒ 零行为变化，CM-REQ-08）。
        private static string? MapOutMatrixValue(string? label)
        {
            if (string.IsNullOrWhiteSpace(label)) return null;   // 未选中 ⇒ auto（不指定）
            var t = label.Trim();
            if (t.Equals("auto", StringComparison.OrdinalIgnoreCase)) return null;
            // zh 首项显示名（「自动」）不在这里显式判定——归一后不匹配任何 token，由 `_ => null` 兜底
            // 归 auto（与 MapColorRangeValue 对 zh 显示名的既有处理同构；避免在代码里写中文字面量，
            // _probe-cjk-hardcode-scan 的 CsUi 基线余量为 0）。
            // 归一：去空格/点/斜杠 + 小写（覆盖 zh/en 两种显示形态与 token 本身：
            // "BT.470 B/G"→"bt470bg"、"SMPTE 170M"→"smpte170m"、"BT.2020 NC"→"bt2020nc"…）
            var norm = t.Replace(" ", "").Replace(".", "").Replace("/", "").ToLowerInvariant();
            return norm switch
            {
                "rgb" => "rgb",
                "bt709" => "bt709",
                "bt601" => "smpte170m",      // 显示别名归一（C-TOKEN@1）
                "bt470bg" => "bt470bg",
                "smpte170m" => "smpte170m",
                "smpte240m" => "smpte240m",
                "fcc" => "fcc",
                "bt2020nc" => "bt2020nc",
                "ycocg" => "ycgco",          // 显示名 "YCoCg"
                "ycgco" => "ycgco",
                "xyb" => "xyb",
                _ => null,                    // 未知 ⇒ auto（fail-safe：零行为变化）
            };
        }

        private void SetOutMatrixCombo(string? value)
        {
            if (OutputMatrixCombo == null || value == null) return;
            var v = MapOutMatrixValue(value);
            if (v == null)
            {
                _pendingPresetMatrix = null;
                if (OutputMatrixCombo.Items.Count > 0) OutputMatrixCombo.SelectedIndex = 0;
                return;
            }
            for (int i = 0; i < OutputMatrixCombo.Items!.Count; i++)
            {
                if (MapOutMatrixValue(OutputMatrixCombo.Items[i] as string) == v)
                {
                    OutputMatrixCombo.SelectedIndex = i;
                    _pendingPresetMatrix = null;
                    return;
                }
            }
            if (OutputMatrixCombo.Items.Count > 0) OutputMatrixCombo.SelectedIndex = 0;
            _pendingPresetMatrix = (_formatRefreshGen, NormalizeFormat(FormatCombo?.SelectedItem as string), v);
        }

        // ── B1（CMX-2，color-matrix-options 计划）：GUI 条目按输出格式 + 编码器后端能力过滤 ──
        // 用户裁决「色彩矩阵应该根据各个编码器的能力，禁止乱塞入」⇒ 下拉条目按当前输出格式
        // 动态过滤。判定唯一真值 = 规划层 Services.ColorMapping.ColorMappingEngine
        // .ResolveOutMatrixCapability（C-CAPS@1 单点）：本侧对 11 档逐个试判定，**非 Rejected
        // 才进下拉**（Carried/Redundant 都显示——Redundant 是「合法但与 auto 恒同值」的显式
        // 确认档，不是矛盾档；NotApplicable = auto 恒显示）。GUI 不建第二份承载表。
        // 条目填充沿用 FillComboByLoc 键序模式（outmatrix.* Loc 键原样，过滤是子集选择、
        // 不加新 Loc 键），语言切换刷新（RefreshLocCombos）因此自动按过滤后集合工作。
        // C-TOKEN@1 表序（= 上方初始 FillComboByLoc 填充序，不可乱序）；bt601 是 smpte170m 的
        // **显示别名档**，判定 token 用归一值（与 FfmpegOptions.ColorOutMatrix setter /
        // MapOutMatrixValue 落模型值同规则）⇒ 两档恒同格同保留。
        private static readonly (string Key, string? Tok)[] _outMatrixGuiTokens =
        {
            ("outmatrix.auto", null),
            ("outmatrix.rgb", "rgb"),
            ("outmatrix.bt709", "bt709"),
            ("outmatrix.bt601", "smpte170m"),
            ("outmatrix.bt470bg", "bt470bg"),
            ("outmatrix.smpte170m", "smpte170m"),
            ("outmatrix.smpte240m", "smpte240m"),
            ("outmatrix.fcc", "fcc"),
            ("outmatrix.bt2020nc", "bt2020nc"),
            ("outmatrix.ycgco", "ycgco"),
            ("outmatrix.xyb", "xyb"),
        };

        /// <summary>
        /// 按当前输出格式 + 编码器后端重建输出矩阵下拉条目（B1，CMX-2）。
        /// <para>
        /// backend 推导与规划层**同源**（不另立判据）：规划层 ApplyExplicitOutMatrix 按
        /// (jxr) / (jxl 且 cjxl 外部出口) / 其余=Ffmpeg 推导；jpg×cjpegli 不经规划层
        /// （QueueProcessor 的 cjpegli 分派带引擎豁免），其判定由 cjpegli 出口层以
        /// backend=Cjpegli 直调同一真值函数（CjpegliService）⇒ GUI 过滤对这两维各取用户
        /// 下拉当前所选：jxr → Jxr；jxl 且用户选 cjxl → Cjxl；jpg 且用户选 cjpegli →
        /// Cjpegli；其余 → Ffmpeg。「用户选」= EncoderCombo 显示串经 EncoderInfo.ParseBackend
        /// 解析（与 GetCurrentEncoderBackend 同源；编码器下拉只含可用项 ⇒ 不可用的
        /// cjpegli/cjxl 不会让 backend 虚高）。⚠ jxl 两后端判定格一致（cjxl VarDCT 隐式
        /// 承载 = libjxl -xyb default 1，均为 Carried）；采集侧「手动色彩空间自动切 cjxl」
        /// 不改变判定格 ⇒ 不复刻该判据。⚠ 格式切换瞬间 EncoderCombo 仍是旧格式编码器，
        /// 但外部后端只匹配同族格式列表（Cjxl 只出现在 jxl、Cjpegli 只在 jpg、Jxr 只在
        /// jxr）⇒ 推导不会串档；刷新收尾（RefreshEncoderListAsync 选定编码器）会再触发
        /// 一次校准（下方幂等检查吸收）。
        /// </para>
        /// </summary>
        private void RefillOutMatrixComboForFormat()
        {
            if (OutputMatrixCombo == null) return;
            var fmt = NormalizeFormat(FormatCombo?.SelectedItem as string);
            var userBackend = GetCurrentEncoderBackend();
            var backend = (fmt, userBackend) switch
            {
                ("jxr", _) => EncoderBackend.Jxr,
                ("jxl", EncoderBackend.Cjxl) => EncoderBackend.Cjxl,
                ("jpg" or "jpeg", EncoderBackend.Cjpegli) => EncoderBackend.Cjpegli,
                _ => EncoderBackend.Ffmpeg,
            };

            // 逐档试判定（唯一真值函数，规划层单点）。auto（null）= NotApplicable ⇒ 恒显示。
            var kept = new List<string>();       // Loc keys（C-TOKEN@1 表序的子序）
            var keptToks = new List<string?>();  // 归一 token（与 kept 一一对应；auto = null）
            foreach (var (key, tok) in _outMatrixGuiTokens)
            {
                if (Services.ColorMapping.ColorMappingEngine.ResolveOutMatrixCapability(
                        fmt, tok, backend, GetCurrentEncoderName()) != Services.ColorMapping.OutMatrixCapability.Rejected)
                {
                    kept.Add(key);
                    keptToks.Add(tok);
                }
            }
            // auto 恒 NotApplicable ⇒ kept 至少 1 项；防御兜底（异常情形不重建，保持现状）。
            if (kept.Count == 0) return;

            // 幂等：同格式 + 同后端的重复触发（格式切换先跑一次、编码器刷新收尾再跑一次、
            // 或编码器在两个非外部后端间切换）不重建，避免 ItemsSource 抖动与冗余事件链。
            var pendingIndex = _pendingPresetMatrix is { } pending
                && pending.Generation == _formatRefreshGen && pending.Format == fmt
                ? keptToks.IndexOf(pending.Token) : -1;
            if (_locCombos.TryGetValue(OutputMatrixCombo, out var curKeys)
                && curKeys.SequenceEqual(kept))
            {
                if (pendingIndex > 0)
                {
                    _pendingPresetMatrix = null;
                    OutputMatrixCombo.SelectedIndex = pendingIndex;
                }
                return;
            }

            // 选中值失效重置：重建后当前 token 不在过滤后集合 ⇒ 归 0（auto）；在 ⇒ 保持。
            // 回放优先按显示名精确匹配（保留用户可见档），失败再按归一 token 匹配
            // （语言切换后显示串变化的兜底；bt601/smpte170m 两档同 token ⇒ 命中其一即可）。
            var prevLabel = OutputMatrixCombo.SelectedItem as string;
            var prevTok = MapOutMatrixValue(prevLabel);
            var loc = Services.LocalizationService.Instance;
            int newIdx = -1;
            if (prevLabel != null)
            {
                for (int i = 0; i < kept.Count; i++)
                    if (loc[kept[i]] == prevLabel) { newIdx = i; break; }
            }
            if (newIdx < 0 && prevTok != null)
            {
                for (int i = 0; i < keptToks.Count; i++)
                    if (keptToks[i] == prevTok) { newIdx = i; break; }
            }
            if (newIdx < 0) newIdx = 0;   // 失效（token 不在过滤后集合 / 未选中）⇒ 归 auto

            // FillComboByLoc 的 SelectedIndex 保留逻辑面向「等长同序」集合；过滤后集合收缩 ⇒
            // 先归 -1（让它走 defaultIndex=0），再按新索引回放，避免旧索引越界或错位。
            _refillingOutputMatrix = true;
            try
            {
                OutputMatrixCombo.SelectedIndex = -1;
                FillComboByLoc(OutputMatrixCombo, 0, kept.ToArray());
                if (pendingIndex > 0)
                {
                    _pendingPresetMatrix = null;
                    newIdx = pendingIndex;
                }
                if (newIdx != 0) OutputMatrixCombo.SelectedIndex = newIdx;
            }
            finally { _refillingOutputMatrix = false; }
        }

        /// <summary>通过值数组匹配设置 ComboBox 索引（用于显示文本≠原始值的情况，如 PNG 预测模式）</summary>
        private static void SetComboByValueOrIndex(ComboBox? combo, string? value, string[] valueArray)
        {
            if (combo == null || value == null) return;
            for (int i = 0; i < valueArray.Length && i < combo.Items!.Count; i++)
            {
                if (valueArray[i].Equals(value, StringComparison.OrdinalIgnoreCase))
                {
                    combo.SelectedIndex = i;
                    return;
                }
            }
        }

        private void DragEnter(object? sender, DragEventArgs e)
        {
            if (e.DataTransfer.Contains(DataFormat.File))
            {
                if (MediaDropZone != null) MediaDropZone.BorderBrush = Avalonia.Media.Brushes.DodgerBlue;
                if (MediaInfoText != null) MediaInfoText.Text = "释放以载入文件/文件夹...";
                e.DragEffects = DragDropEffects.Copy;
            }
        }

        private void DragOver(object? sender, DragEventArgs e)
        {
            if (e.DataTransfer.Contains(DataFormat.File))
            {
                e.DragEffects = DragDropEffects.Copy;
            }
        }

        private void DragLeave(object? sender, DragEventArgs e)
        {
            if (MediaDropZone != null) MediaDropZone.BorderBrush = Avalonia.Media.Brushes.LightGray;
        }

        private async void DropHandler(object? sender, DragEventArgs e)
        {
            DragLeave(sender, e); // 还原样式

            var files = new List<string>();

            // 使用 IStorageItem 接口获取拖放文件
            if (e.DataTransfer.Contains(DataFormat.File))
            {
                var items = e.DataTransfer.TryGetFiles();
                if (items != null)
                {
                    foreach (var item in items)
                    {
                        var localPath = item.TryGetLocalPath() ?? item.Path.LocalPath;
                        if (!string.IsNullOrWhiteSpace(localPath))
                            files.Add(localPath);
                    }
                }
            }

            if (files.Count == 0) return;

            // 单文件 → 作为输入文件
            if (files.Count == 1)
            {
                var path = files[0];
                if (System.IO.Directory.Exists(path))
                {
                    await ScanFolderAsync(path);
                }
                else
                {
                    _inputPath = path;
                    var supported = GetEnabledExtensionsForCurrentMode();
                    if (supported.Contains(System.IO.Path.GetExtension(path).ToLower()))
                    {
                        // 追加到已选文件列表（不清空已有文件，保持目录结构映射）
                        if (!_mediaFiles.Contains(path))
                            _mediaFiles.Add(path);
                        if (!_selectedFiles.Contains(path))
                            _selectedFiles.Add(path);
                        var parentDir = Path.GetDirectoryName(path);
                        if (!string.IsNullOrEmpty(parentDir) && !_selectedFileBaseDirs.ContainsKey(path))
                            _selectedFileBaseDirs[path] = parentDir;
                        UpdateMediaFileCount();
                        UiLogService.Info($"已拖放: {path}\n");
                        if (MediaInfoText != null) MediaInfoText.Text = Services.LocalizationService.Instance["media.loading"];
                        var info = await MediaInfoService.GetMediaInfoAsync(path);
                        if (MediaInfoText != null) MediaInfoText.Text = info;
                    }
                    else
                    {
                        UiLogService.Info($"不支持的文件类型: {path}\n");
                    }
                }
            }
            // 多文件或文件夹 → 批量追加（不清空已有文件）
            else
            {
                var supported = GetEnabledExtensionsForCurrentMode();
                foreach (var path in files)
                {
                    if (System.IO.Directory.Exists(path))
                    {
                        try
                        {
                            var dirFiles = System.IO.Directory.EnumerateFiles(path, "*.*", System.IO.SearchOption.AllDirectories)
                                .Where(f => supported.Contains(System.IO.Path.GetExtension(f).ToLower()));
                            foreach (var f in dirFiles)
                            {
                                if (!_selectedFiles.Contains(f))
                                    _selectedFiles.Add(f);
                                // 将此文件映射到当前被拖入的文件夹作为基目录（最新拖放优先）
                                _selectedFileBaseDirs[f] = path;
                            }
                        }
                        catch { }
                    }
                    else if (supported.Contains(System.IO.Path.GetExtension(path).ToLower()))
                    {
                        if (!_selectedFiles.Contains(path))
                            _selectedFiles.Add(path);
                        var parentDir = Path.GetDirectoryName(path);
                        if (!string.IsNullOrEmpty(parentDir) && !_selectedFileBaseDirs.ContainsKey(path))
                            _selectedFileBaseDirs[path] = parentDir;
                    }
                }

                if (_selectedFiles.Count > 0)
                {
                    AddToMediaFiles(_selectedFiles);
                    UiLogService.Info($"已拖放 {_selectedFiles.Count} 个文件\n");
                    // 注意：不清空 _selectedFiles，以便后续"添加到队列"可批量导入
                    UpdateMediaFileCount();
                }
            }
        }

        private async Task ScanFolderAsync(string dir)
        {
            var supported = GetEnabledExtensionsForCurrentMode();
            try
            {
                // 记录基目录以便后续在输出目录中保留相对结构
                _inputBaseDir = dir;
                var files = System.IO.Directory.EnumerateFiles(dir, "*.*", System.IO.SearchOption.AllDirectories)
                    .Where(f => supported.Contains(System.IO.Path.GetExtension(f).ToLower()))
                    .ToList();

                if (files.Count == 0)
                {
                    UiLogService.Info($"文件夹中未找到支持的图片文件: {dir}\n");
                    return;
                }

                _selectedFiles.Clear();
                _selectedFileBaseDirs.Clear();
                foreach (var f in files)
                {
                    _selectedFiles.Add(f);
                    _selectedFileBaseDirs[f] = dir;
                }
                AddToMediaFiles(files);
                UpdateMediaFileCount();
                UiLogService.Info($"已扫描到 {files.Count} 个文件\n");
                _inputPath = files[0];
                if (MediaInfoText != null) MediaInfoText.Text = $"正在获取媒体信息...";
                var info = await MediaInfoService.GetMediaInfoAsync(_inputPath);
                if (MediaInfoText != null) MediaInfoText.Text = $"[文件夹: {dir}]\n共 {files.Count} 个文件\n\n{info}";
            }
            catch (Exception ex)
            {
                UiLogService.Info($"文件夹扫描失败: {ex.Message}\n");
            }
        }

        /// <summary>显示确认对话框（确定/取消），返回用户是否点击了确定</summary>
        private async Task<bool> ShowConfirmDialogAsync(string title, string message)
        {
            var tcs = new TaskCompletionSource<bool>();

            var dialog = new Window
            {
                Title = title,
                Width = 420,
                Height = 200,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                CanResize = false,
                Content = new Grid
                {
                    RowDefinitions = new RowDefinitions("*,Auto"),
                    Margin = new Avalonia.Thickness(16),
                    Children =
                    {
                        new TextBlock
                        {
                            Text = message, FontSize = 13,
                            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                            [Grid.RowProperty] = 0,
                            Margin = new Avalonia.Thickness(0, 0, 0, 12)
                        },
                        new StackPanel
                        {
                            Orientation = Avalonia.Layout.Orientation.Horizontal,
                            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                            Spacing = 8,
                            [Grid.RowProperty] = 1,
                            Children =
                            {
                                new Button { Content = "确定", Padding = new Avalonia.Thickness(12, 4), IsDefault = true },
                                new Button { Content = "取消", Padding = new Avalonia.Thickness(12, 4), IsCancel = true }
                            }
                        }
                    }
                }
            };

            var buttons = ((dialog.Content as Grid)?.Children[1] as StackPanel)?.Children;
            if (buttons != null && buttons.Count >= 2)
            {
                ((Button)buttons[0]).Click += (_, _) => { tcs.TrySetResult(true); dialog.Close(); };
                ((Button)buttons[1]).Click += (_, _) => { tcs.TrySetResult(false); dialog.Close(); };
            }

            await dialog.ShowDialog(this);
            return await tcs.Task;
        }

        // ═══════════════════════════════════════════════
        // GainMap 合成模式（第 4 模式）— 整窗替换面板
        // 队列与主界面**共用**（_queueView / _queueItems / _queueProcessor）：
        // 配对只是另一种入队方式，不是第二套队列。
        // ═══════════════════════════════════════════════

        /// <summary>
        /// 编码器候选与主面板**同一份逻辑**（`GetEncodersForFormatAsync` → `IsAvailable` →
        /// `GetDefaultEncoder`，并保留用户已选项），再按增益图子图的像素契约收窄：
        /// JPEG ⇒ <c>mjpeg</c> / <c>cjpegli</c>；AVIF ⇒ <c>libaom-av1</c> / <c>libsvtav1</c>。
        /// <para>
        /// 硬件编码器不进列表：增益图要求按声明成套的 4:4:4（三通道）或单平面灰度，
        /// 而实测 NVENC AV1 只接 nv12/yuv420p/p010le（yuv444p 报 "not supported"）、
        /// QSV AV1 直接 unsupported、AMF 无设备，mjpeg_qsv 会把 4:4:4/灰度**静默**转成
        /// 4:2:0/4 平面 ⇒ 交付像素与 tmap/ISO 声明脱节。列表里没有它们，提示里逐个点名。
        /// </para>
        /// </summary>
        private async Task RefreshGainMapEncodersAsync()
        {
            if (GainMapEncoderCombo == null) return;
            // 三态（2026-11-08 加 JXL）：0=JPEG 族、1=AVIF（tmap）、2=JXL（jhgm）
            int fmtIdx = GainMapFormatCombo?.SelectedIndex ?? 0;
            string fmt = fmtIdx switch { 1 => "avif", 2 => "jxl", _ => "jpg" };
            string? prev = GainMapEncoderCombo.SelectedItem as string;
            List<EncoderInfo> encoders;
            try { encoders = await EncoderDetectionService.GetEncodersForFormatAsync(fmt); }
            catch { encoders = new List<EncoderInfo>(); }

            var available = encoders.Where(e => e.IsAvailable).ToList();
            var supported = available.Where(e => IsGainMapEncoderSupported(e, fmtIdx)).ToList();
            _gmExcludedEncoders = available
                .Where(e => !IsGainMapEncoderSupported(e, fmtIdx))
                .Select(e => e.Name).ToList();

            if (supported.Count > 0)
            {
                GainMapEncoderCombo.ItemsSource = supported.Select(e => e.ToString()).ToList();
                string def = EncoderDetectionService.GetDefaultEncoder(fmt, available);
                int keepIdx = prev == null ? -1 : supported.FindIndex(e => e.ToString() == prev);
                int defIdx = supported.FindIndex(e => e.Name.Equals(def, StringComparison.OrdinalIgnoreCase));
                GainMapEncoderCombo.SelectedIndex = keepIdx >= 0 ? keepIdx : (defIdx >= 0 ? defIdx : 0);
                GainMapEncoderCombo.IsEnabled = true;
            }
            else
            {
                GainMapEncoderCombo.ItemsSource =
                    new List<string> { Services.LocalizationService.Instance["gm.encoder.none"] };
                GainMapEncoderCombo.SelectedIndex = 0;
                GainMapEncoderCombo.IsEnabled = false;
            }
            RefreshGainMapEncoderHint();
            RefreshGainMapMetadataCombo();
            UpdateGainMapQualityLabels();
        }

        /// <summary>
        /// 增益图子图能按声明精度交付的编码器（与引擎的显式白名单逐字一致）。
        /// </summary>
        /// <remarks>
        /// 三态（2026-11-08 加 JXL）：AVIF=软件 AV1（libaom-av1/libsvtav1；硬件编码器给不出
        /// 4:4:4/单平面灰度，见 <see cref="RefreshGainMapEncodersAsync"/> 头注释）；
        /// JXL=外部 cjxl（jhgm 组装是纯托管，底图/子图裸码流都由 cjxl 产出）；
        /// JPEG=cjpegli/mjpeg。
        /// </remarks>
        private static bool IsGainMapEncoderSupported(EncoderInfo e, int fmtIdx) =>
            fmtIdx == 1
                ? e.Backend == EncoderBackend.Ffmpeg
                  && (e.Name.Equals("libaom-av1", StringComparison.OrdinalIgnoreCase)
                      || e.Name.Equals("libsvtav1", StringComparison.OrdinalIgnoreCase))
                : fmtIdx == 2
                    ? e.Backend == EncoderBackend.Cjxl
                    : e.Backend == EncoderBackend.Cjpegli
                      || (e.Backend == EncoderBackend.Ffmpeg
                          && e.Name.Equals("mjpeg", StringComparison.OrdinalIgnoreCase));

        private void RefreshGainMapEncoderHint()
        {
            if (GainMapEncoderHint == null) return;
            var loc = Services.LocalizationService.Instance;
            int fmtIdx = GainMapFormatCombo?.SelectedIndex ?? 0;
            var text = loc[fmtIdx switch
            {
                1 => "gm.encoder.hint.avif",
                2 => "gm.encoder.hint.jxl",
                _ => "gm.encoder.hint.jpeg"
            }];
            if (_gmExcludedEncoders.Count > 0)
                text += "\n" + string.Format(loc["gm.encoder.excluded"],
                    string.Join(", ", _gmExcludedEncoders));
            GainMapEncoderHint.Text = text;
        }

        /// <summary>
        /// 元数据承载候选**按可交付性给**：JPEG 三态（默认 ISO）；AVIF（tmap）与 JXL（jhgm，2026-11-08）
        /// 都只承载 ISO，下拉里就只放 ISO 一项 —— 不让用户选一个注定被拒绝的项。切回 JPEG 时恢复上次的选择。
        /// </summary>
        private void RefreshGainMapMetadataCombo()
        {
            if (GainMapMetadataCombo == null) return;
            var loc = Services.LocalizationService.Instance;
            int fmtIdx = GainMapFormatCombo?.SelectedIndex ?? 0;
            if (fmtIdx is 1 or 2)
            {
                GainMapMetadataCombo.ItemsSource = new List<string> { loc["gm.metadata.iso"] };
                GainMapMetadataCombo.SelectedIndex = 0;
                GainMapMetadataCombo.IsEnabled = false;
            }
            else
            {
                GainMapMetadataCombo.ItemsSource = new List<string>
                {
                    loc["gm.metadata.iso"], loc["gm.metadata.xmp"], loc["gm.metadata.both"]
                };
                GainMapMetadataCombo.SelectedIndex = Math.Clamp(_gmMetadataJpegIndex, 0, 2);
                GainMapMetadataCombo.IsEnabled = true;
            }
            RefreshGainMapMetadataHint();
        }

        private void RefreshGainMapMetadataHint()
        {
            if (GainMapMetadataHint == null) return;
            int fmtIdx = GainMapFormatCombo?.SelectedIndex ?? 0;
            GainMapMetadataHint.Text = Services.LocalizationService.Instance[
                fmtIdx switch
                {
                    1 => "gm.metadata.hint.avif",
                    2 => "gm.metadata.hint.jxl",
                    _ => "gm.metadata.hint.jpeg"
                }];
        }

        /// <summary>当前选择落到引擎的承载词（AVIF/JXL 恒 iso）。</summary>
        private string SelectedGainMapMetadata()
        {
            if (GainMapFormatCombo?.SelectedIndex is 1 or 2) return "iso";
            return GainMapMetadataCombo?.SelectedIndex switch
            {
                1 => "xmp",
                2 => "both",
                _ => "iso"
            };
        }

        /// <summary>滑块值 → 实际编码参数回显（与主面板同一套映射：AVIF=CRF、jxl=distance、mjpeg=q:v、cjpegli=distance）。</summary>
        private void UpdateGainMapQualityLabels()
        {
            int fmtIdx = GainMapFormatCombo?.SelectedIndex ?? 0;
            string fmt = fmtIdx switch { 1 => "avif", 2 => "jxl", _ => "jpg" };
            var backend = EncoderInfo.ParseBackend(GainMapEncoderCombo?.SelectedItem as string);
            int bq = (int)Math.Round(GainMapBaseQualitySlider?.Value ?? 90);
            int gq = (int)Math.Round(GainMapGainQualitySlider?.Value ?? 75);
            if (GainMapBaseQualityValue != null)
                GainMapBaseQualityValue.Text = Models.FfmpegOptions.GetQualityLabel(fmt, bq, backend);
            if (GainMapGainQualityValue != null)
                GainMapGainQualityValue.Text = Models.FfmpegOptions.GetQualityLabel(fmt, gq, backend);
        }

        private void WireGainMapQuality(Slider? slider, TextBox? box)
        {
            if (slider == null || box == null) return;
            slider.PropertyChanged += (_, e) =>
            {
                if (e.Property.Name != nameof(Slider.Value) || _gmQualitySync) return;
                _gmQualitySync = true;
                try { box.Text = ((int)slider.Value).ToString(); }
                finally { _gmQualitySync = false; }
                UpdateGainMapQualityLabels();
            };
            box.TextChanged += (_, _) =>
            {
                if (_gmQualitySync || !int.TryParse(box.Text, out var q)) return;
                _gmQualitySync = true;
                try { slider.Value = Math.Clamp(q, 0, 100); }
                finally { _gmQualitySync = false; }
                UpdateGainMapQualityLabels();
            };
            box.LostFocus += (_, _) => box.Text = ((int)slider.Value).ToString();
        }

        /// <summary>进入第 4 模式：保留顶部工具栏，只替换它下面的内容区。</summary>
        private void EnterGainMapMode()
        {
            _gainMapModeActive = true;
            if (SimpleModePanel != null) SimpleModePanel.IsVisible = false;
            if (FullModePanel != null) FullModePanel.IsVisible = true;
            if (FullMainContent != null) FullMainContent.IsVisible = false;
            if (GainMapModePanel != null) GainMapModePanel.IsVisible = true;
            if (GainMapQueueList != null) GainMapQueueList.ItemsSource = _queueView;
            _ = RefreshGainMapEncodersAsync();
            RefreshGainMapProgressIfActive();
        }

        /// <summary>离开第 4 模式、恢复顶部栏下方的主内容区。只动可见性：已登记的配对/参数/队列全部保留。</summary>
        private void LeaveGainMapModeCore()
        {
            _gainMapModeActive = false;
            if (GainMapModePanel != null) GainMapModePanel.IsVisible = false;
            if (FullMainContent != null) FullMainContent.IsVisible = true;
            if (FullModePanel != null) FullModePanel.IsVisible = true;
        }

        private void GainMapReturn_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (ConversionModeCombo != null && ConversionModeCombo.SelectedIndex == 3)
            {
                // 交给模式处理器统一恢复（单一出口），避免这里再实现一遍显隐逻辑
                ConversionModeCombo.SelectedIndex = 0;
                return;
            }
            LeaveGainMapModeCore();
        }

        private async void GainMapPickSdr_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            var path = await PickGainMapImageAsync("gm.pick.sdr.title");
            if (path == null) return;
            await AssignGainMapSlotAsync(sdr: true, path);
        }

        private async void GainMapPickHdr_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            var path = await PickGainMapImageAsync("gm.pick.hdr.title");
            if (path == null) return;
            await AssignGainMapSlotAsync(sdr: false, path);
        }

        /// <summary>把一张图放进指定槽并重新校验（文件选择与拖放**共用**这一处，避免两套行为）。</summary>
        private async Task AssignGainMapSlotAsync(bool sdr, string path)
        {
            if (sdr)
            {
                _gmSdrPath = path;
                if (GainMapSdrName != null) GainMapSdrName.Text = Path.GetFileName(path);
                if (GainMapSdrSlot != null)
                    GainMapSdrSlot.BorderBrush = Avalonia.Media.Brush.Parse("#2E7D32");
            }
            else
            {
                _gmHdrPath = path;
                if (GainMapHdrName != null) GainMapHdrName.Text = Path.GetFileName(path);
                if (GainMapHdrSlot != null)
                    GainMapHdrSlot.BorderBrush = Avalonia.Media.Brush.Parse("#2E7D32");
            }
            await ValidateGainMapPairAsync();
        }

        private void GainMapSlotDragOver(object? sender, DragEventArgs e)
        {
            e.DragEffects = e.DataTransfer.Contains(DataFormat.File)
                ? DragDropEffects.Copy : DragDropEffects.None;
        }

        private async void GainMapSlotDrop(object? sender, DragEventArgs e)
        {
            if (!e.DataTransfer.Contains(DataFormat.File)) return;
            var item = e.DataTransfer.TryGetFiles()?.FirstOrDefault();
            var path = item?.TryGetLocalPath() ?? item?.Path.LocalPath;
            if (string.IsNullOrWhiteSpace(path) || Directory.Exists(path)) return;
            await AssignGainMapSlotAsync(ReferenceEquals(sender, GainMapSdrSlot), path);
        }

        private void GainMapClearPair_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            _gmSdrPath = null;
            _gmHdrPath = null;
            _gmPairValidated = false;
            var loc = Services.LocalizationService.Instance;
            if (GainMapSdrName != null) GainMapSdrName.Text = loc["gm.slot.empty"];
            if (GainMapHdrName != null) GainMapHdrName.Text = loc["gm.slot.empty"];
            if (GainMapSdrInfo != null) GainMapSdrInfo.Text = "";
            if (GainMapHdrInfo != null) GainMapHdrInfo.Text = "";
            if (GainMapSdrSlot != null)
                GainMapSdrSlot.BorderBrush = Avalonia.Media.Brush.Parse("#66767676");
            if (GainMapHdrSlot != null)
                GainMapHdrSlot.BorderBrush = Avalonia.Media.Brush.Parse("#66767676");
            if (GainMapAddPairBtn != null) GainMapAddPairBtn.IsEnabled = false;
            SetGainMapValidateText(loc["gm.validate.needboth"], null);
        }

        private async Task<string?> PickGainMapImageAsync(string titleKey)
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel?.StorageProvider == null) return null;
            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = Services.LocalizationService.Instance[titleKey],
                AllowMultiple = false,
                FileTypeFilter = AppSettingsService.Current.GetImageFilePickerFilter()
            });
            return files != null && files.Count > 0 ? files[0].Path.LocalPath : null;
        }

        /// <summary>
        /// 校验当前一对。判据**完全**来自 <see cref="GainMapComposeService.ProbePairAsync"/>（与执行侧同一份），
        /// 界面这里只负责显示与按钮使能，不另写一套「尺寸/传递函数」判断。
        /// </summary>
        private async Task ValidateGainMapPairAsync()
        {
            _gmPairValidated = false;
            if (GainMapAddPairBtn != null) GainMapAddPairBtn.IsEnabled = false;
            if (GainMapSdrInfo != null) GainMapSdrInfo.Text = "";
            if (GainMapHdrInfo != null) GainMapHdrInfo.Text = "";
            var loc = Services.LocalizationService.Instance;

            if (string.IsNullOrWhiteSpace(_gmSdrPath) || string.IsNullOrWhiteSpace(_gmHdrPath))
            {
                SetGainMapValidateText(loc["gm.validate.needboth"], null);
                return;
            }

            SetGainMapValidateText(loc["gm.validate.running"], null);
            try
            {
                var p = await GainMapComposeService.ProbePairAsync(_gmSdrPath!, _gmHdrPath!, null, default);
                if (!p.Ok)
                {
                    SetGainMapValidateText(string.Format(loc["gm.validate.fail"], p.RejectReason.Trim()), false);
                    return;
                }
                if (GainMapSdrInfo != null)
                    GainMapSdrInfo.Text = string.Format(loc["gm.slot.info"], p.Width, p.Height, p.SdrPrimaries, p.SdrTrc);
                if (GainMapHdrInfo != null)
                    GainMapHdrInfo.Text = string.Format(loc["gm.slot.info"], p.Width, p.Height, p.HdrPrimaries, p.HdrTrc);
                string peak = p.MetaPeakNits > 0
                    ? string.Format(loc["gm.peak.readout"], p.MetaPeakNits, p.MetaPeakSource ?? "")
                    : loc["gm.peak.none"];
                SetGainMapValidateText(string.Format(loc["gm.validate.ok"], p.Width, p.Height, p.HdrTrc, peak), true);
                _gmPairValidated = true;
                if (GainMapAddPairBtn != null) GainMapAddPairBtn.IsEnabled = true;
            }
            catch (Exception ex)
            {
                SetGainMapValidateText(string.Format(loc["gm.validate.error"], ex.Message), false);
            }
        }

        /// <summary>ok=true 绿 / false 红 / null 中性（探测中、尚未选齐）。</summary>
        private void SetGainMapValidateText(string text, bool? ok)
        {
            if (GainMapValidateText == null) return;
            GainMapValidateText.Text = text;
            GainMapValidateText.Foreground = Avalonia.Media.Brush.Parse(
                ok == true ? "#2E7D32" : ok == false ? "#C62828" : "#8A8A8A");
        }

        private void GainMapAddPair_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            var loc = Services.LocalizationService.Instance;
            if (!_gmPairValidated || string.IsNullOrWhiteSpace(_gmSdrPath) || string.IsNullOrWhiteSpace(_gmHdrPath))
            {
                SetGainMapValidateText(loc["gm.err.notvalid"], false);
                return;
            }

            int peak = 0;
            var peakText = GainMapPeakBox?.Text?.Trim() ?? "";
            if (peakText.Length > 0
                && (!int.TryParse(peakText, out peak) || peak < 100 || peak > 10000))
            {
                SetGainMapValidateText(loc["gm.err.peak"], false);
                return;
            }

            var sdr = _gmSdrPath!;
            var hdr = _gmHdrPath!;
            if (_queueItems.Any(i => i.Options.GainMapCompose
                    && string.Equals(i.InputPath, sdr, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(i.GainMapReferencePath, hdr, StringComparison.OrdinalIgnoreCase)))
            {
                SetGainMapValidateText(loc["gm.err.dup"], false);
                return;
            }

            string ext = GainMapFormatCombo?.SelectedIndex switch { 1 => "avif", 2 => "jxl", _ => "jpg" };
            // 元数据承载：候选已按可交付性给过（AVIF 只有 ISO），这里只取值、不再二次猜测。
            string metadata = SelectedGainMapMetadata();
            // 编码器下拉项是 EncoderInfo.ToString() 的展示名（可能带 ⚡ / 🔧 前缀或 " — " 描述），
            // 传给引擎前按主面板同一解析器取名字（"mjpeg — MJPEG…" → "mjpeg"）。
            var encoderName = EncoderInfo.ParseEncoderName(GainMapEncoderCombo?.SelectedItem as string);
            if (string.IsNullOrWhiteSpace(encoderName))
            {
                SetGainMapValidateText(loc["gm.err.encoder"], false);
                return;
            }
            // 输出目录单一口径 = 顶部栏（与其它模式一致）；空则跟随全局设置，再空才落源目录。
            var outDir = OutputDirBox?.Text?.Trim();
            if (string.IsNullOrWhiteSpace(outDir)) outDir = AppSettingsService.Current.OutputDirectory;
            if (string.IsNullOrWhiteSpace(outDir)) outDir = Path.GetDirectoryName(sdr);
            string outp;
            try
            {
                Directory.CreateDirectory(outDir!);
                outp = Path.GetFullPath(GetComposeOutputPath(sdr, ext, outDir, null));
            }
            catch (Exception ex)
            {
                SetGainMapValidateText(string.Format(loc["gm.validate.error"], ex.Message), false);
                return;
            }

            var options = new Models.FfmpegOptions
            {
                Format = ext,
                GainMapCompose = true,
                GainMapComposePeakNits = peak,
                GainMapComposeMultiChannel = GainMapMultiChannelCheck?.IsChecked ?? true,
                Quality = (int)Math.Round(GainMapBaseQualitySlider?.Value ?? 90),
                JpegGainMapQuality = (int)Math.Round(GainMapGainQualitySlider?.Value ?? 75),
                JpegGainMapDownsample = 1 << Math.Clamp(GainMapDownsampleCombo?.SelectedIndex ?? 1, 0, 3),
                JpegGainMapBaseGamut = GainMapBaseGamutCombo?.SelectedIndex == 1 ? "bt2020" : "srgb",
                GainMapComposeEncoder = encoderName,
                GainMapComposeMetadata = metadata,
            };
            var item = new Models.QueueItem
            {
                InputPath = sdr,
                SourceInputPath = sdr,
                GainMapReferencePath = hdr,
                OutputPath = outp,
                Options = options,
                Command = "[GainMap合成] GainMapComposeService（SDR 底图 + HDR 参考）",
            };
            _queueProcessor.Add(item);
            _queueView.Add(item);
            _queueItems.Add(item);

            if (GainMapLogText != null)
                GainMapLogText.Text = string.Format(loc["gm.added"], item.GainMapSdrName + " + " + item.GainMapHdrName);
            RefreshGainMapProgressIfActive();

            // 入队后清空两槽（参数与输出目录保留），便于连续配下一对
            _gmSdrPath = null;
            _gmHdrPath = null;
            _gmPairValidated = false;
            if (GainMapSdrName != null) GainMapSdrName.Text = loc["gm.slot.empty"];
            if (GainMapHdrName != null) GainMapHdrName.Text = loc["gm.slot.empty"];
            if (GainMapSdrInfo != null) GainMapSdrInfo.Text = "";
            if (GainMapHdrInfo != null) GainMapHdrInfo.Text = "";
            if (GainMapAddPairBtn != null) GainMapAddPairBtn.IsEnabled = false;
            SetGainMapValidateText(loc["gm.validate.needboth"], null);
        }

        private void GainMapStart_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            var loc = Services.LocalizationService.Instance;
            if (_queueProcessor.IsRunnerActive)
            {
                if (GainMapLogText != null) GainMapLogText.Text += loc["gm.running"] + "\n";
                return;
            }
            if (!_queueItems.Any(i => i.Options.GainMapCompose))
            {
                if (GainMapLogText != null) GainMapLogText.Text += loc["gm.err.empty"] + "\n";
                return;
            }
            _queueProcessor.RequeueStoppedAndFailed(_queueItems);
            if (!_queueProcessor.Start(GetConcurrencyValue()))
            {
                if (GainMapLogText != null) GainMapLogText.Text += loc["gm.running"] + "\n";
                return;
            }
            _isQueueRunning = true;
            if (GainMapLogText != null) GainMapLogText.Text += loc["gm.started"] + "\n";
            RefreshGainMapProgressIfActive();
        }

        private void GainMapStop_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            _queueProcessor.Stop();
            _isQueueRunning = false;
            if (GainMapLogText != null)
                GainMapLogText.Text += Services.LocalizationService.Instance["gm.stopped"] + "\n";
            RefreshGainMapProgressIfActive();
        }

        private void GainMapQueueList_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (GainMapLogText == null) return;
            if (GainMapQueueList?.SelectedItem is Models.QueueItem item)
                GainMapLogText.Text = item.Log;
        }

        /// <summary>每秒 / 每次状态变化调用：只在本模式可见时工作。</summary>
        private void RefreshGainMapProgressIfActive()
        {
            if (!_gainMapModeActive) return;
            UpdateGainMapQueueDisplay();
            // 选中项的日志实时跟随（只读回显；不改变选中项）
            if (GainMapLogText != null && GainMapQueueList?.SelectedItem is Models.QueueItem sel
                && !string.Equals(GainMapLogText.Text, sel.Log, StringComparison.Ordinal))
            {
                GainMapLogText.Text = sel.Log;
            }
        }

        private void UpdateGainMapQueueDisplay()
        {
            var loc = Services.LocalizationService.Instance;
            var items = _queueItems.Where(i => i.Options.GainMapCompose).ToList();
            if (GainMapQueueEmptyHint != null) GainMapQueueEmptyHint.IsVisible = _queueView.Count == 0;
            if (items.Count == 0)
            {
                if (GainMapQueueSummary != null) GainMapQueueSummary.Text = loc["gm.summary.empty"];
                if (GainMapOverallProgress != null) GainMapOverallProgress.Value = 0;
                return;
            }
            int done = items.Count(i => i.IsSuccessStatus);
            int failed = items.Count(i => i.IsFailure);
            int running = items.Count(i => i.IsProcessing);
            if (GainMapQueueSummary != null)
                GainMapQueueSummary.Text = string.Format(loc["gm.summary"], items.Count, done, failed, running);
            if (GainMapOverallProgress != null)
                GainMapOverallProgress.Value = 100.0 * (done + failed) / items.Count;
        }

        private void InitializeComponent()
        {
            AvaloniaXamlLoader.Load(this);
        }
    }
}
