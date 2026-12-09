# 更新日志

本文件只记录新增功能；其他内容不在此记录。

[English](CHANGELOG.en.md)

---

## 📝 更新日志

### 未发布（2026-12-08）— JPEG 熵编码 GainMap/MPF 支持

- 新增 `--jpeg-entropy-gainmap` / `--no-jpeg-entropy-gainmap`。
- 开启后对主图与增益图分别执行无损熵编码优化，并重建 APP2 MPF 的副图偏移。
- 新增 `--jpeg-entropy-gainmap-metadata iso|xmp|both`，可写 ISO 21496-1、hdrgm XMP 或两者。
- GUI 新增“处理 GainMap（MPF 主图 + 增益图）”开关与元数据承载下拉；预设支持该配置。
- 新增 `--jpeg-entropy-replace-source`：仅熵编码模式下先校验源文件与候选的逐图像解码像素 SHA-256，全部一致后经同目录 staging 原子替换源文件。
- GUI 新增“替换源文件（危险：覆盖原图）”开关、风险确认倒计时和输出目录禁用。

### v1.6.0-rc5 (2026-12-08) — JPEG 熵编码优化档位

- 新增 `--jpeg-entropy-level basic|aggressive`。
- Basic：重写 Huffman 表，删除 EXIF IFD1 缩略图，并归一/补写标准 ICC。
- Aggressive：在 Basic 上清理逐字节重复 APP/COM、EOI 尾随数据和头段 Marker Fill Bytes。
- GUI 新增“优化档位”下拉；预设可保存档位。

### v1.6.0-rc4 (2026-12-07) — JPEG 显式 ICC

- `jpg` / `jpeg` / `jpegli` 出口新增显式 ICC 写入，sRGB 也写标准 ICC。
- 自生成 profile 使用 ICC v4.4，并带 `cicp` 标注。
- 覆盖引擎 auto、legacy ffmpeg、cjpegli 专用通路和 GainMap JPEG 底图。

### v1.6.0-rc3 (2026-11-25) — 具名色彩空间输出

- 12 个具名目标空间统一按目标原色派生输出矩阵，覆盖 sRGB、BT.709、Display P3、DCI-P3、P3 PQ/HLG、BT.2020、BT.2020 PQ/HLG、Adobe RGB、ProPhoto RGB、ColorMatch RGB。
- 新增高级 CP/CT 出口与 AVIF 真实 YUV 面矩阵派生；`gbrp` identity 出口不写 YUV 矩阵。
- `--color-matrix` 用于声明输入矩阵；无标签源 + 显式目标 + 直通时用 `setparams` 写帧标签。

### v1.6.0-rc2 (2026-11-24) — 色彩矩阵与执行日志

- 统一色彩矩阵输入合同，覆盖普通显式目标、H1 与 Cjxl 专用通路。
- 新增 JPEG APP2、WebP ICCP、TIFF/BigTIFF 与 AVIF `colr` 的独立 ICC/CICP 读取。
- GUI 新增格式、编码器、色度、位深、输出矩阵与 ICC 模式的联动校验和重置提示。
- 执行日志改为可见只读多行 `TextBox`，支持 `Ctrl+A` / `Ctrl+C` 全选复制。

### v1.6.0-rc1 (2026-11-18) — JXR 内容识别与 HDR 输出

- 新增按 ITU-T T.832 读取 `PIXEL_FORMAT` / `COLOR_SPACE` / `PTM_COLOR_INFO` / ICC 的 JXR 内容识别。
- HDR 出口支持 JXL `Rec.2100/PQ`、PNG `BT.2020/PQ cICP`、AVIF `bt2020/smpte2084`。
- JXR 出口新增 SDR `COLOR_SPACE=1`、HDR `PTM` 与 ICC 携带。

### v1.6.0-beta17 (2026-11-16) — PNG oxipng 独立档位

- oxipng 从编码器面板移出，作为 PNG 后处理档位独立显示。
- 档位保留 `off|default|max|zopfli15|zopfli30`，默认 `max`。
- 仅静态 PNG 显示；APNG 隐藏。

### v1.6.0-beta16 (2026-11-16) — 执行日志虚拟化

- 执行日志改为最多 5,000 行的虚拟化列表，隐藏镜像保留最近 4k 字符。
- 日志改为有界队列 + 每批 250 行合并刷新。
- 源位深探测改为缓存 + 后台执行，不再阻塞 UI 线程。

### v1.6.0-beta15 (2026-11-15) — ICC 双写与 AVIF ICC

- 双承载格式选择 ICC-only 时，若 ICC 有等价 H.273 令牌，自动补写 CICP，交付 ICC + CICP 双写。
- AVIF 静态出口接入 `avifenc --icc`，同一进程写 `--icc` 与 `--cicp`。
- AVIF ICC-only 使用 `2/2/0` nclx，不伪造 BT.709/BT.601。
- PNG/APNG 标准 ICC 改为内存生成并直接写 `iCCP`。

### v1.6.0-beta13 (2026-11-13) — 工具检测与 JXL 增益图

- 工具检测新增失效重发现、编码器/GPU 报告分档缓存、PLAN 候选合法性检查。
- 工具报告新增 `[来源]` 标签（PLAN/manual/app-adjacent/extended-search/PATH）。
- JXL 增益图新增读写两侧支持。

### v1.6.0-beta12 (2026-11-04) — 原生 Windows 托盘

- Windows 托盘改为原生 `Shell_NotifyIcon`，自带消息泵、隐藏窗口与 `TrackPopupMenu` 菜单。
- 菜单提供显示主窗口、暂停队列、退出；左键单击显示主窗口。
- 支持 Explorer 重启后的 `TaskbarCreated` 自动重挂。

### v1.6.0-beta11 (2026-11-03) — Telegram Sticker (WEBM)

- 动图格式新增 `Telegram Sticker (WEBM)`。
- 输出 WebM/VP9 + alpha，长边 512，≤3s、≤30fps、无音轨。
- 新增 256KB 体积闭环：超预算自动升 CRF 重编码。

### v1.6.0-beta9 (2026-10-26) — DNG 与 GainMap

- `.dng` 输入新增 Adobe DNG SDK 路线（`dngtool -rd/-rdp`）。
- 新增 `--compose-gainmap`，成对输入 SDR 底图 + HDR 参考，输出 Ultra HDR JPEG 或 AVIF。
- JPG/WebP 输出改用 BT.601 矩阵。

### v1.6.0-beta8 (2026-10-23) — DNG 厂商裁切

- DNG 输出新增厂商有效区写入 `DefaultCrop`。
- 支持 Canon/Fuji/Panasonic/Leica/Pentax/Nikon/Olympus/Kodak/Epson 等厂商裁切映射。

### v1.6.0-beta7 (2026-10-09) — JPEG LI 冲突提示

- 新增 `JpegliProgConflictHint`，在渐进式与固定码表冲突时显示提示。

### v1.6.0-beta4 (2026-10-01) — 色彩目标与 JXL 选项

- 新增色彩目标模式 `rec2020` / `auto` / `rec709`。
- 新增 `--jxl-modular` 支持。
- 新增 float JXL 读取。

### v1.6.0-beta2 (2026-09-30) — JPEG→JXL 与光子噪声

- 新增 JPEG→JPEG XL 无损重封装（jbrd）。
- 新增光子噪声自动读取 EXIF ISO。
- 8-bit 源的无损 JPEG XL 使用 8-bit 载体。

### v1.6.0 (2026-09-28) — 完整双语本地化

- 主窗口与 6 个独立窗口完成中英双语本地化。
- ComboBox 选项改由 C# 填充，支持语言切换实时刷新。

### v1.5.4 (2026-08-16) — TIFF DPI 与色彩选项

- 新增 TIFF DPI 控件。
- 色彩范围控件按格式隐藏，色度/位深选项按编码器过滤。
- 简洁模式预设补齐 cjpegli、cjxl、WebP、TIFF 等字段。

### v1.5.3 (2026-08-15) — 原生 PSNR

- 新增纯 .NET PSNR 计算，支持 AVX512BW/AVX2/SSE2/标量回退。
- 新增目标域质量分析与多帧语义。
- RGB/YUV 按格式选择计算域。

### v1.5.2 (2026-08-13) — 元数据与打包

- 新增 JPEG XL 无损重封装独立开关。
- 新增光子噪声自动 ISO。
- 新增 NativeAOT 单文件版与完整版打包。
- 新增 PLAN ffmpeg 目录模糊匹配。

### v1.5.0 (2026-07-23) — 正式版

- AVIF 新增 aq-mode、CDEF、intrabc、胶片颗粒；NVENC 新增 aq-strength/spatial-aq；QSV/VAAPI 新增 low_power。
- 新增 NVENC/QSV/VAAPI 7 档硬件编码预设。
- 新增 29 个内置预设与高质量默认值。
- PNG 新增 6 种预测模式与 DPI。
- 新增中英双语、简洁模式、GPU UI 加速。

### v1.5.0 BETA3 (2026-07-15) — 色彩管理

- 新增简化色彩空间选择器：sRGB / BT.709 / BT.2020 PQ / BT.2020 HLG。
- ICC 新增无 ICC / 携带 ICC / 烘焙+嵌入 / 仅烘焙四种模式。
- CICP 始终启用；HDR→SDR 自动降级。

### v1.5.0 BETA2 (2026-07-14) — 简洁模式与 GPU

- 新增简洁模式。
- 新增 QSV/NVENC/AMF 启动检测与状态提示。
- 新增 ANGLE/D3D11 GPU UI 加速与 `--no-gpu` 回退。
- 配置/预设改为 exe 同目录便携化。

### v1.5.0 BETA (2026-07-14) — 色彩与预设

- 新增 ICC 色彩管理 v1。
- 新增预设系统 v2.0。
- 新增 AVIF 编码器独立面板。
- 新增视频转动图时长限制与 dngtool RAW 解码。
