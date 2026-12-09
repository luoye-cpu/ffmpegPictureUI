**简体中文** | [English](README.en.md)

# 🖼️ FFmpegPictureUI — FFmpeg 图片转换器

**v1.6.0** — 2026-09-28 发布 · 基于 Avalonia UI 的跨平台批量图片 / 动图 / 视频转换工具，封装 `ffmpeg` / `ffprobe` + 外部编码器（`cjxl` / `djxl` / `cjpegli` / `JxrEncApp` / `JxrDecApp`）。

> ℹ️ 本 README 记述的是**已发布的稳定版 v1.6.0**；**本工作区当前为 `v1.6.0-rc5` 发布候选线**（最新条目见 [CHANGELOG.md](CHANGELOG.md)）。

QQ 交流群：754439779 | [点击加群](https://qm.qq.com/q/M2181PvCkW)

---

## ✨ 核心功能

| 功能 | 说明 |
|---|---|
| **多格式** | JPEG, PNG, WebP, AVIF, JPEG XL, JPEG XR, TIFF, DNG — 动图：GIF, WebP (动态), APNG, AVIF (动态), JPEG XL (动态)；JPEG-LI 已整合为 JPEG 的 `cjpegli` 编码器选项；RAW/DNG 输入（DNG 走 Adobe DNG SDK 渲染，其余 RAW 走 LibRaw） |
| **编码器后端** | 每种格式可选 `ffmpeg` / `cjxl` / `cjpegli` 编码器；`cjxl` 用于 JXL 无损 JPEG 重封装 |
| **质量控制** | 质量滑块（吸附整数）+ 格式感知数字输入框（JPEG q:v 2-31，JXL distance 0-15 等） |
| **高级编码选项** | 按格式独立高级面板：DCT 算法、渐进模式、Huffman 优化、自适应量化、sjpeg 后端、PSNR 目标、无损压缩级别、row-mt、still-picture、modular 模式 |
| **色彩管理** | sRGB/BT.709/Display P3/BT.2020 PQ/HLG 快速选择；CICP (H.273) 与 ICC 双标定；4 种**色彩策略**（推荐 / 携带源 ICC / 仅CICP / 手动）；`iccgen` 自动生成标准 ICC；**ProPhoto/ROMM 像素原样保真（仅靠 ICC 描述，不归一削色）**；**纯托管 ICC 写入器**（iccgen 无法命名的空间，无需外部 .icc 资源）；zscale 双向烘焙；HDR→SDR 色调映射降级；BT.2020 自动位深联动；TV/PC 色彩范围（auto 跟随输入，AVIF 原生支持）；Gain Map RGB 建议 |
| **JXL 智能** | 自动检测 JPEG 重建 vs 原生码流；字节级检测（`JxlInspector`）；自动选择最优管线 |
| **JPEG-LI** | `cjpegli` 作为 JPEG 格式的编码器后端选项，提供完整高级配置（色度子采样、渐进模式等）|
| **CPU SIMD** | 自动检测 AVX2/AVX/SSE4 兼容二进制；运行时探测验证兼容性 |
| **批量队列** | 拖放输入；可配置并发（1–128）；队列完成后自动停止 |
| **元数据编辑** | ~90 字段 9 大分类 exiftool 编辑器（Basic, DateTime, Camera, Shooting, GPS, Image, IPTC, XMP, Color），双击文件打开 |
| **隐私清理** | 剥离 GPS、时间戳、相机信息、全部 EXIF、XMP |
| **质量分析** | 编码后 SSIM + PSNR；自动检测无损；**.NET 原生 PSNR**（AVX512/AVX2/SSE2，比 ffmpeg filter 快 20×）；**目标域分析**（RGB 原生格式 → RGB，YUV 原生 → YUV，与 ffmpeg 0.0000dB 一致）；**位深归一化**（8/10/16-bit，MaxValue 缩放） |
| **预设** | 29 个内置预设 + 二级管理窗口，支持保存/加载/导入用户预设 |
| **双色主题** | 深色/浅色主题；队列文字颜色自适应 |
| **双语界面** | 中文 / English 一键切换，右上角按钮即时生效，JSON 资源文件 |
| **格式筛选** | 勾选启用的图片格式，持久化保存到设置 |
| **动图模式** | 模式切换（静态/动图）；帧率/循环/缩放/时长控制（自动或手动）；按格式独立动画高级面板；支持视频输入 |
| **无损锁定** | PNG/TIFF/APNG 无损格式自动锁定最高质量、禁用滑块 |
| **搜索拖放** | Windows 搜索结果经 Shell 命名空间路径正确解析 |
| **Gain Map (Ultra HDR)** | **全纯托管编解码，无 libultrahdr 依赖**：编码用所选 JPEG 后端（`cjpegli`/`ffmpeg mjpeg`），底层符合 ISO 21496-1 + XMP(hdrgm) + MPF 三重元数据；解码为纯托管 ISO/MPF 容器直读（exiftool 仅做交叉校验/兜底）；底图可选 **sRGB SDR**（默认，兼容 Android/libultrahdr）或 **BT.2100 PQ HDR**（实验性，容器内保留完整 HDR） |
| **两图 GainMap 合成** | 底图 + 增益图两路输入合成增益图输出（`GainMapComposeService`，beta9 起；CLI 入口 `--compose-gainmap`） |
| **GainMap 面板** | 「Gain Map（Ultra HDR）」参数面板：底图色域（sRGB SDR / Rec.2020 广色域）、增益图分辨率（满~1/16 五档）、独立质量（或跟随主图）、目标亮度（nit）、RGB 多通道、元数据标记（ISO 21496-1 / XMP hdrgm）；CLI 同款 `--gainmap-peak` / `--gainmap-multichannel` / `--gainmap-encoder` / `--gainmap-metadata` |
| **实时进度** | 详情窗口实时更新命令 + 进度，支持 ffmpeg/cjxl/cjpegli/djxl/管道全部后端 |

---

## 🔧 外部工具依赖

| 工具 | 状态 | 用途 |
|---|---|---|
| `ffmpeg` + `ffprobe` | ✅ 必需 | 核心编解码、媒体探测 |
| `cjxl` / `djxl` / `cjpegli` | ⭐ 推荐 | JXL 转码、解码、JPEG-LI 编码 |
| `JxrEncApp` / `JxrDecApp` | ⭐ 推荐 | JPEG XR 编码/解码 (Microsoft jxrlib) |
| `avifenc` | ⚪ 可选 | GIF → AVIF 两步编码（保留 alpha） |
| `dngtool` | ⭐ 推荐 | DNG 1.7 JXL 解码/编码、RAW 去马赛克 (LibRaw + Adobe DNG SDK) |
| `exiftool` | ⚪ 可选 | 元数据编辑、隐私清理、ICC 嵌入 |

---

## 🚀 快速开始

### 前提条件

- **系统**：Windows 10/11（其他 .NET 11 平台应可运行）
- **CPU（AOT 发布包）**：x86-64-v3 / AVX2 基线（Intel Haswell 2013+、AMD Excavator 2015+）；无 AVX2 的旧 CPU 不能运行 AOT 包，请改用 JIT/源码构建
- **.NET 11 运行时**：[下载](https://dotnet.microsoft.com/en-us/download/dotnet/11.0)
- **FFmpeg**：安装并确认终端可运行 `ffmpeg -version`

```bash
# 克隆并构建
git clone https://github.com/luoye-cpu/ffmpegPictureUI.git
cd ffmpegPictureUI
dotnet build src/FfmpegGui/FfmpegGui.csproj -c Release
dotnet run --project src/FfmpegGui/FfmpegGui.csproj
```

或从 [Releases 发布页](https://github.com/luoye-cpu/ffmpegPictureUI/releases) 下载。

---

## 🖥️ 桌面应用

### 系统托盘

托盘图标随程序启动即常驻（跟随设置项「关闭主窗口时最小化到托盘」，默认开启），队列后台继续运行。托盘菜单支持「显示主窗口 / 暂停队列 / 退出」。

> 关闭主窗口**只有**在「设置要求托盘 且 托盘真实可用」时才被拦截（最小化到托盘）；否则关闭主窗口即真正退出程序（不会隐藏成不可见进程）。退出唯一实现为 `App.ExitApp()`（托盘菜单 / 设置页「退出程序」/ 关窗兜底三处共用）；托盘失败诊断写 `tray.log`。

---

## ⚙️ 无界面批处理（Headless CLI）

支持 `--headless` 模式，无需 GUI 即可批量转换，适合脚本/CI/服务器后台任务。

### 基本用法

```bash
# 批量转换目录下所有图片为 JXL（无损，保留目录结构）
FfmpegGui.exe --headless -i D:\Photos -o D:\Converted -f jxl -e Cjxl --preserve-structure

# 指定质量/并发转为 AVIF
FfmpegGui.exe --headless -i *.jpg -o out -f avif -q 85 -j 4

# 使用预设
FfmpegGui.exe --headless -i input.mov -o out -f jxl --preset "JXL Lossless"

# 仅预览命令不执行（dry-run）
FfmpegGui.exe --headless --dry-run -i *.jpg -o out -f jxl -e Cjxl

# 结构化日志双写（控制台 + JSONL 文件）
FfmpegGui.exe --headless -i *.jpg -o out -f jxl \
  --log-file logs/convert.jsonl --log-format JsonLines
```

### 主要参数

| 参数 | 说明 |
|------|------|
| `-i/--input` | 输入文件/目录/通配符（逗号分隔多个） |
| `-o/--output` | 输出目录 |
| `--preserve-structure` | 保留输入目录结构 |
| `-f/--format` | 输出格式 (jpg/png/webp/avif/jxl/jxr/tiff/gif/dng) |
| `-e/--encoder` | 编码器后端 (Ffmpeg/Cjxl/Cjpegli/Jxr/Dng) |
| `-q/--quality` | 质量 1-100 |
| `-j/--concurrency` | 并发任务数（默认 CPU 核心数） |
| `--auto-threads` | 自动分配每任务线程数 |
| `--settings <file>` | 指定配置文件 |
| `--log-file <file>` | 日志输出文件 |
| `--log-level <lvl>` | Error/Warn/Info/Debug/Trace |
| `--log-format <fmt>` | Text/JsonLines |
| `--dry-run` | 仅打印命令不执行 |
| `--preset <name>` | 使用内置/用户预设 |
| `--strip-*` | 隐私清理（--strip-gps/--strip-time/--strip-camera/--strip-all-exif/--strip-xmp） |
| `--compose-gainmap` | 两图 GainMap 合成（`-i` 多输入按顺序配对）；配 `--gainmap-peak <nits>` / `--gainmap-multichannel <true\|false>` / `--gainmap-encoder <cjpegli\|mjpeg\|libaom-av1\|libsvtav1>` / `--gainmap-metadata <iso\|xmp\|both>`（仅 `-f jpg/avif`） |

### 配置分层优先级

```
环境变量 (FFMPEGGUI_*) > --settings 文件 > 便携 settings.json > 用户配置目录 > 默认
```

常用环境变量：`FFMPEGGUI_FFMPEG_DIR`、`FFMPEGGUI_OUTPUT_DIR`、`FFMPEGGUI_JXL_LIB_DIR`、`FFMPEGGUI_PLAN_DIR`、`FFMPEGGUI_GPU`。

外部工具探测兜底：`FFMPEGGUI_EXT_SEARCH_DIRS`（`;` 分隔的目录列表）。设置后，探测的"系统扩展搜索"一级**只用这些根**，
不再递归 `%LOCALAPPDATA%\Programs`、`C:\Program Files` 与 PATH 里的每个目录（该级实测在 PATH 含大树时会把启动拖成分钟级）。
未设置时行为不变。

---

## 🔬 JXL 转换管线

应用通过字节级检测判断 JXL 文件类型并自动选择最优路径：

### 场景 A — JPEG 套壳（JPEG Reconstruction）

```
.jxl (JPEG 套壳)  ──djxl──▶  .jpg (位级还原，零质量损失)
```

### 场景 B — 原生（Native Codestream）

```
.jxl (原生)  ──djxl──▶  PNG 流 ══管道══▶  cjpegli  ──▶  .jpg (首选)
              ──djxl──▶  临时 PNG   ──▶  cjpegli  ──▶  .jpg (回退)
              ──ffmpeg libjxl──▶  mjpeg     ──▶  .jpg (兜底)
```

---

## 🏗️ 项目结构

```
ffmpegPictureUI/
├── src/FfmpegGui/
│   ├── Models/            设置/选项/队列/预设等数据模型
│   ├── Services/          管线层（51 个 .cs）：FfmpegCommandBuilder、QueueProcessor、
│   │                      JxlPipelineService、IccProfileService、GainMap*Service、
│   │                      ExternalToolsDetector、QualityAnalysisService、IpcService …
│   ├── Services/ColorMapping/  色彩引擎层（19 个 .cs，对 UI 零依赖）
│   ├── Controls/          MetadataEditor 等复合控件
│   ├── Resources/Locales/ zh-CN.json, en-US.json
│   └── 视图（7 个 .xaml）  App、MainWindow、ProgressWindow、ImageDetailWindow、
│                          FormatFilterWindow、PresetManagerWindow、Controls/MetadataEditor
│                          （MainWindow/ProgressWindow 靠 MainWindow.xaml.cs 手写
│                          InitializeComponent/FindControl，其余走 XAML 编译）
├── tools/                 vendored 上游源码与自建小工具（pngcicp / dngjxlprobe / dngtool）
├── tests/                 13 个测试工程（tests/projects/）+ tests/scripts 门禁
│                          （output/ 整树 git 忽略，见 docs/TESTING.md）
└── publish/               打包输出与随包工具链（整树 git 忽略）
```

---

## 📦 已抽出的独立库（MIT，可单独取用）

本项目里有两块**纯托管、零进程调用、不依赖应用设置**的实现，抽成一个独立公开仓
**[ColorGainKit](https://github.com/luoye-cpu/ColorGainKit)**，以 **MIT** 发布 ——
你可以只用它，而不接受本项目的 GPL-3.0。仓里是**两个互不引用的工程**：

| 工程 | 装什么 | 刻意不装什么 | 出货前自证（本机实测）|
|---|---|---|---|
| `src/ColorMatrix`（命名空间 `ColorMatrix`） | 色彩数学内核：CICP/H.273 原色表与矩阵推导、Bradford 色适应、标准传递函数（sRGB / PQ / HLG …）、BT.2100 OOTF、BT.2446 Method A、色调映射算子、逐像素内核与 AVX2 路径；**增益图的像素侧数学**（`ComputeGainMapGray`、分段 Reinhard）也在这里 | ffmpeg / cjxl 命令行编排、规划层、设置单例 | 构建 **0 警告 0 错误**；零依赖自检 **43 PASS / 0 FAIL**；原色表逐 token 对撞 zimg |
| `src/GainMapKit`（命名空间 `GainMapKit`） | 增益图**容器层**：Ultra HDR JPEG（ISO 21496-1 元数据 + MPF）解析，AVIF / HEIC 的 `tmap` 派生项**探测与写出** | 把增益作用到像素、编码调度、XMP `hdrgm` 读取 | 构建 **0 警告 0 错误**；自检 **78 PASS / 0 FAIL**、6 处定向变异 6/6 被抓；产物被 `avifdec` 接受并读回正确 CICP |

两工程互不依赖（实测：容器层对内核的类型引用计数 = 0，彼此也没有 `ProjectReference`）⇒ 只要一半的人可以只引一半。
⚠ 所以「做一张增益图」这件事在本仓是**切开的**：像素侧数学在 `ColorMatrix`、容器读写在 `GainMapKit`，
而编解码调度（真正起 ffmpeg / cjxl / ultrahdr_app）仍在本项目里，没有抽出去。

仓内文档：总览 `README.md`，两份详情 `ColorMatrix.md` / `GainMapKit.md`，出处登记 `THIRD-PARTY-NOTICES.md`。

**凭什么能单独给 MIT**：这两块的代码全部出自本仓唯一作者（`git log` 全量作者去重 = 1 人，
含触及这些文件的提交），且不含 ffmpeg 源码。唯一的第三方**代码**是内核里一处按 libjxl 逐行移植的
色域映射算子（BSD-3-Clause），其署名义务由该仓 `THIRD-PARTY-NOTICES.md` 履行。

**与主仓的关系**：主仓这几处代码**仍是权威**，该仓是抽取副本（尚未切 `ProjectReference`）
⇒ 改到这些逻辑时两边都要动；该仓两份文档的 §7 记着回灌必须逐条映射的既定差异。

---

## 📝 更新日志

当前稳定版 **v1.6.0**（2026-09-28），工作区为 **v1.6.0-rc5**。以下只列 1.6.0 系列**有新增功能的版本**；修复与完整版本记录见 **[CHANGELOG.md](CHANGELOG.md)**。

| 版本 | 新增功能 |
|---|---|
| **v1.6.0** (2026-09-28) | 双语完整本地化（主窗口 + 6 个独立窗口，切换即时刷新）；右上角设置菜单（渲染后端 / 主题 / 语言 / 缓存目录）；新增 `RenderingMode` 四档（auto / angle / vulkan / software） |
| **v1.6.0-beta4** (2026-10-01) | RAW 输出色域模式 `--raw-color-target rec2020 / auto / rec709`（CLI + GUI）；`--jxl-modular` 选项；浮点 JXL 读取 |
| **v1.6.0-beta9** (2026-10-26) | DNG 输入走 Adobe DNG SDK 渲染（含 OpcodeList）；两图 GainMap 合成；AVIF 出口 ICC 描述 |
| **v1.6.0-beta11** (2026-11-03) | 动图输出新增 Telegram Sticker (WEBM)：VP9 + alpha、长边 512、≤3s / ≤30fps、无音轨、256KB 体积闭环 |
| **v1.6.0-beta13** (2026-11-13) | JXL 增益图 `jhgm` 写出与读侧识别；输出矩阵选择（`--color-out-matrix` / GUI） |
| **v1.6.0-beta15** (2026-11-15) | ICC-only 时自动补同源 CICP，交付 ICC + CICP 双写；AVIF 静态出口经 avifenc 真正写入 ICC |
| **v1.6.0-beta17** (2026-11-16) | PNG oxipng 独立为后处理档位（`off/default/max/zopfli15/zopfli30`），仅静态 PNG 显示 |
| **v1.6.0-rc1** (2026-11-18) | JXR 按 T.832 读取真实容器内容；HDR 出口自动保持 HDR；JXR 出口写 SDR `COLOR_SPACE` / HDR `PTM` 元数据并携带 ICC |
| **v1.6.0-rc2** (2026-11-24) | 执行日志支持 `Ctrl+A` / `Ctrl+C` 全选复制；JPEG APP2、WebP ICCP、TIFF/BigTIFF、AVIF `colr` 的 ICC/CICP 独立读取 |
| **v1.6.0-rc3** (2026-11-25) | 12 个具名色彩空间输出类型统一收口；Apple / OnePlus / OPPO 私有 HEIC GainMap 解析与标准 ISO 21496-1 重建 |
| **v1.6.0-rc4** (2026-12-07) | JPEG 出口一律写显式 ICC（sRGB 也写标准 v4.4 ICC）；GainMap JPEG 底图同样携带 ICC |
| **v1.6.0-rc5** (2026-12-08) | JPEG 仅熵编码两档 `basic / aggressive`；GainMap/MPF 无损熵编码重写（`--jpeg-entropy-gainmap`，元数据 `iso / xmp / both`） |


## 📄 许可

本项目采用 **GNU General Public License v3.0 (GPL 3.0)** 许可。

- ⚠ 范围区分：本项目本身是 GPL-3.0；从中抽出的独立库
  **[ColorGainKit](https://github.com/luoye-cpu/ColorGainKit)**（内含 `ColorMatrix` 色彩数学内核与
  `GainMapKit` 增益图容器层两个工程）以 **MIT** 单独发布，可以脱离本项目、脱离 GPL 使用
  （见上节「已抽出的独立库」）。
- 完整许可文本：[LICENSE](LICENSE)
- 版权与必需声明：[NOTICE](NOTICE)
- 第三方组件许可清单：[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)
- 各第三方许可原文：[licenses/](licenses/)

> This product includes DNG technology under license by Adobe.
> 本产品包含 Adobe 授权的 DNG 技术（dngtool 使用 Adobe DNG SDK）。

> ⚠️ GPL 3.0 是强传染性许可证。若你分发本软件的修改版本（含二进制形式），你必须同时以 GPL 3.0 开源其源代码。

> FFmpeg 是 Fabrice Bellard 的商标。本项目与 FFmpeg 项目无隶属关系，亦未获其背书。
