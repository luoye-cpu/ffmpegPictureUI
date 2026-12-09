# 更新日志

本项目所有值得注意的变更都记录在此文件。

> ℹ️ 各版本条目中记录的「探针 mode 数 / 门禁脚本数」为**当次发布时的基线**。
> 这些数量随开发持续增长，**实时权威值**以 `tests/scripts/_run-step3-gates.ps1` 中的
> `$Probes` 与 `$expectedScriptCount` 为准。

[English](CHANGELOG.en.md)

---

## 📝 更新日志

### 未发布（2026-12-08）— JPEG 熵编码 GainMap/MPF 开关（ISO 21496-1 / 传统 XMP）

- **开关**：新增 `--jpeg-entropy-gainmap` / `--no-jpeg-entropy-gainmap`，默认关闭。关闭时 GainMap/MPF 仍 fail-closed 拒绝、零产物；打开后才进入专用无损重写。
- **无损重写**：主图与增益图分别走 `jpegtran -copy all -optimize`，不改 DCT 系数、量化表、采样、尺寸与像素；逐图复核 SOF/DQT/尺寸/分量/位深/EOI 后，重建 APP2 MPF 的副图 size/offset。
- **承载可选**：`--jpeg-entropy-gainmap-metadata iso|xmp|both`（默认 `iso`）。`iso` 写 ISO 21496-1（APP2，逐通道 min/max/gamma/offset，分母 1,000,000）；`xmp` 写 hdrgm XMP；`both` 双写。源已有对应载荷时优先复用，缺失时按已解析的逐通道元数据生成。
- **UI / 预设**：仅 JPEG + “仅熵编码优化”档显示“处理 GainMap（MPF 主图 + 增益图）”开关与“GainMap 元数据承载”下拉（标准 ISO / 传统 XMP / 两者），默认 `iso`；预设新增可空字段，旧预设缺省为关闭。
- **门禁**：`verify-jpeg-entropy` **157/0**（新增真 GainMap 夹具：关闭拒绝、ISO、XMP、both+aggressive、MPF size/offset、DQT/SOF、两图解码像素哈希、ISO 逐通道分数、XMP-only / ISO-only / XMP 缺 Channels / ISO 在主图 / backward-direction flags、规范 `hdrgm:BaseRenditionIsHDR` 大小写、无效伪 GainMap 零产物；并断言开关打开时普通单图 JPEG 仍走原有单图路径）；`verify-ui-host` **524/0**（ui-core C23 四条开关联动）；`verify-module-registry` **12/0**；`verify-ui-split-union` **524=524**；构建 0 警告 / 0 错误。
- **边界**：仅支持恰好 2 张图的 GainMap 容器；通用 MPO、多图 MPF、Apple 专有 GainMap、多 XMP/ISO 段尚未覆盖；本版随 2026-12-09 RC5 重出。

### v1.6.0-rc5 (2026-12-08) — JPEG 熵编码两档：缩略图归基础档，激进档清理结构冗余

- **基础档（Basic，默认）**：`jpegtran -copy all -optimize` 重写 Huffman 表，并删除 EXIF IFD1 缩略图；再做标准 ICC 归一/补写。缩略图删除只在 IFD1 位于所有 IFD0/Exif/GPS/Interop 引用数据之后、且 IFD1 之后没有后续 IFD 时执行；引用枚举不完整或布局不可判定时 fail-closed 跳过。重复 APP/COM、EOI 尾随与 Marker Fill Bytes 不在基础档做产品级清理。
- **激进档（Aggressive）**：在基础档之上增加逐字节重复 APP/COM 删除、EOI 后尾随数据截断、头段 Marker Fill Bytes 归一；ICC 仍只做标准替换，不做 ICC 内部 Tag 去重/重排。
- **CLI / UI / 预设**：`--jpeg-entropy-level basic|aggressive`（兼容 `base/safe/基础`、`max/激进`）；GUI 增加“优化档位”下拉与对应提示；旧预设无此键时回放为 Basic。
- **GainMap/MPF 仍 fail-closed**：GainMap JPEG 是“主图 + MPF 副图”容器，jpegtran 只优化主图并改变其长度，APP2 MPF 中的副图偏移会失效；直接放行会产出副图不可达的坏文件。因此当前在进入熵编码前拒绝，零产物；专用 MPF-aware 重写不在本版范围。元数据清理器也不会把 ICC/MPF APP2 或含 `hdrgm`/`GainMap`/`21496-1` 的 APP1 参与去重。
- **门禁**：`verify-jpeg-entropy` **94/0**；`verify-ui-host` **520/0**；`verify-module-registry` **11/0**；构建 0 警告 / 0 错误。
- **RC5 出货包**：`FFmpegPictureUI-v1.6.0-rc5-x64.7z` 12,255,326 B / SHA-256 `F0BAA8A7FF0527B12B484FAD0F61FAFE43AA23A2BD176CFFA871638682DB0999`；`FFmpegPictureUI-v1.6.0-rc5-x64-full.7z` 56,633,154 B / SHA-256 `40AD9AA28B856B10193A103D73C750A2D108F0D4CFBE70D9AA774CED430E8195`。包内 `FfmpegGui.exe` 25,316,864 B，`ProductVersion=1.6.0-rc5+8b552057e90b01f1b6293597b95bbaa6ffd07c85`，sha256[:16] app `F1CE58472B5E1CE7` / full `FE73FFCA6BA847F7`。`7z t` 两档通过；`verify-release-package` **16/0**；`verify-package-gui-starts` **6/0 + 1 SKIP**（提权会话托盘 ⑥，非产品红）。
- **RC5 重出（2026-12-09，含 JPEG 熵编码 GainMap/MPF）**：旧包已按“只留最新一档”替换。新 `FFmpegPictureUI-v1.6.0-rc5-x64.7z` **13,114,564 B** / SHA-256 `D78CBA8E4826D883515F2403923CE93EFC609912DAEE917A03B148922347F875`；`FFmpegPictureUI-v1.6.0-rc5-x64-full.7z` **57,485,082 B** / SHA-256 `3A0EED406B2E45FF810D4F89B846B8604E9A770AA37EE7EE2EE48BB8E39825FD`。两档 `7z t` 通过（app 21 文件 / full 586 文件）；包内 `FfmpegGui.exe` **28,338,176 B**，`ProductVersion=1.6.0-rc5+cb4ae9f608977a2eef69632cf88d773730f418b5`，sha16 app `9134EB0727C247FA` / full `91B8B44DBA816A97`；app/full 均随附 `PLAN\artifacts\jpegtran.exe`（515,584 B，与 `publish/PLAN` 同指纹）。`verify-release-package` **16/0**；`verify-package-gui-starts` **6/0 + 1 SKIP**（提权会话托盘 ⑥，非产品红）；app 包 headless GainMap 冒烟通过（输出 2 幅图 + MPF + ISO + hdrgm，5,968 B）。
- **边界更正**：本版旧条目中的“未做 MPF/GainMap 的无损优化”已由 2026-12-09 重出条目取代；GainMap 熵编码由 `--jpeg-entropy-gainmap` 显式开启，默认仍 fail-closed。
- **边界**：未跑 107 条全量基线；`probe:bench` 仍为已知负载敏感项，不纳入发布清单。

### v1.6.0-rc4 (2026-12-07) — JPEG 出口一律写显式 ICC（默认 v4.4）

- **JPEG 默认补 ICC**：`jpg`/`jpeg`/`jpegli` 出口不再依赖“未标注即 sRGB”的隐含语义；sRGB 也写标准 ICC。自生成 profile 固定为 **ICC v4.4**（ICC.1:2022，profile version `4.4.0.0`，含 `cicp` tag，612 B sRGB 实测）。
- **覆盖路径**：引擎 auto（H1）、legacy ffmpeg、cjpegli 专用通路，以及 GainMap JPEG 底图；未标注源、带 ICC 源、Display P3 / BT.2020 目标均实测带 ICC。legacy 未标注路径补 `outP=bt709` / `outT=iec61966-2-1` 令牌，避免后置嵌入因缺 primaries 而 exit 91。
- **fail-closed**：`--color-strategy cicp-only`（S3）对 JPEG 明确拒绝（exit 91、零产物），不再产出“P3 像素按 sRGB 解读”的错误文件；ICC 未交付时不再回退“未标注 sRGB”。
- **JFIF 不再误报**：原生解析 APP0/JFIF；已是 1.02 直接跳过，无 JFIF 头也跳过（ExifTool 不能新建），均留 `JFIF 头写入 rc=0` 见证行；ICC(APP2) 仍是唯一权威色彩描述。
- **门禁（候选 `FfmpegGui.dll` `3F34A6C27EEA68B0`）**：`verify-color-strategy` **87/0/SKIP 3**；`verify-color-out-matrix` **331/0**（主矩阵 327 + 4 条 `-SelfCheck` 负控；新增 E4/E5：未标注源 → 默认 JPG engine/legacy 均带 v4.4 ICC + sRGB cicp）；`verify-jpg-webp-matrix` **71/0**；`verify-decision-delivery` **109/0**；`verify-gainmap-engine` **225/0**；`verify-color-wiring` **162/0**；`verify-probe-mirror-parity` **93/0**；`verify-module-registry` **11/0**。正式 runner 首轮 `verify-gainmap-engine` ⑫ 负控因 exiftool `perl532.dll` code 126 瞬断少生成剥离件（非产品红），同产物重跑 **225/0**；`verify-jpg-webp-matrix` 的 exiftool 读取只在 stderr 命中该模式时重试 4 次（工具装载瞬断，非判据放宽）。
- **RC4 出货包**：单文件版 `FFmpegPictureUI-v1.6.0-rc4-x64.7z` **12,117,249 B** / SHA-256 `1BC38414BCC79AC94C826BA4B35B76C2A41D4C58686C304E3FEC85EACF2D855D`；完整版 `FFmpegPictureUI-v1.6.0-rc4-x64-full.7z` **56,511,956 B** / SHA-256 `D0065B45DA5C7665E73D04F5B9B88CF3EB6E83B73E8895D47B4248C5EB2A54BF`。两档 `7z t` 通过（app 19 文件 / full 584 文件）；包内 exe sha16 依次为 `5EE07D104F0A65A7` / `DD9056BF3E2EA6B7`，`ProductVersion=1.6.0-rc4+9aa6654…`。包级 `verify-release-package` **16/0**、`verify-package-gui-starts` **6/0/1**（⑥ 提权会话托盘 `err=5` 按既定口径 SKIP，不计绿）。
- **边界**：未实现 `EXIF ColorSpace=1 + InteropIndex=R98` 兜底（ICC 失败即 fail-closed，不伪造 EXIF）；`-e Cjpegli` 产物仍无 JFIF（已有 ICC）；未跑 106 条全量基线；`probe:bench` 未纳入发布清单。

### v1.6.0-rc3 (2026-11-25) — 全部具名色彩空间输出类型收口（AVIF/P3/sRGB/HDR）

- **完整色彩类型审查**：12 个具名目标空间逐一跑 engine / legacy / manual；输出矩阵统一由目标原色派生，不再允许输入侧的 `gbr`/`rgb` 或编码器默认 601 留到 YUV 出口。sRGB、BT.709、Display P3 → `bt709`；DCI-P3、P3 PQ、P3 HLG、BT.2020、BT.2020 PQ、BT.2020 HLG、Adobe RGB、ProPhoto RGB、ColorMatch RGB → `bt2020nc`；仅 601 族使用 `smpte170m`。
- **高级 CP/CT 出口**：legacy 路径不再把 PNG 源的 `gbr` 输入矩阵当成输出矩阵；AVIF 真实 YUV 面按目标原色派生矩阵，`gbrp` identity 出口仍不写 YUV 矩阵。
- **输入矩阵声明与直通**：`--color-matrix` 只声明输入矩阵，不再吞掉 `--color-space` 目标；无标签源 + 显式目标 + 直通时用 `setparams` 把已裁决的 P/T/M 落到帧标签，像素不变。
- **门禁（候选 `FfmpegGui.dll` `4023A589109AA2DC`）**：`verify-color-out-matrix` **327/0**（A16 高级 CP/CT engine/legacy 的 M+P/T、A17 输入矩阵声明 + 目标 sRGB 完整三元组）；`verify-color-strategy` **87/0/SKIP 3**；`verify-decision-delivery` **109/0**；`verify-color-wiring` **162/0**；`verify-prophoto-faithful` **42/0**；`verify-gainmap-isobmff` **174/0/SKIP 9**；`verify-ui-host` **520/0**；`verify-ui-split-union` **11/0**（并集 520=520）；`verify-ui-split-reproducible` **19/0**；`verify-probe-mirror-parity` **93/0**；`verify-module-registry` **12/0**。包级 `verify-release-package` **16/0**、`verify-package-gui-starts` **6/0/1**（⑥ 提权会话托盘 `err=5` 按既定口径 SKIP，不计绿）。
- **G2 测试夹具校正（产品未改）**：G2 原先输入/输出同在 TempDir，产物名恒取输入基名 ⇒ PNG→PNG 写回输入、ffmpeg 报 `same as Input`/exit -22；改为独立 `g2_out/` 子目录，并按实际产物名断言。慢任务从 24MP 提到 48MP，`IsProcessing` 等待与 worker 扫描合到同一窗口，消除运行器负载下 Stop 撞完成边界。裸跑 ui-mode **66/0**。
- **RC3 出货包**：单文件版 `FFmpegPictureUI-v1.6.0-rc3-x64.7z` 12,117,553 B / SHA-256 `CF8733E817E3CE25C1D8551684B9DC1222F650DA672FE9FD65E09A96B3F5F32B`；完整版 `FFmpegPictureUI-v1.6.0-rc3-x64-full.7z` 56,508,167 B / SHA-256 `62ED2D81D9B3D39F7CD6B3C0E7D1CC505D2E52A8EF3AE182DB204E32A9D543D1`。两档 `7z t` 通过（app 19 文件 / full 584 文件）；包内 exe sha16 依次为 `B696B25101BF8A01` / `4FC60ADF01F824E8`，`ProductVersion=1.6.0-rc3+5b92323…`。
- **边界**：`auto`/无显式目标的 AVIF YUV 仍保留 `smpte170m` 兜底（A11 锁定）；不把“空目标策略边界”混同为显式空间修复，也不宣称未实测组合支持。本轮未运行 104 条全量基线；`probe:bench` 未纳入发布清单，一次默认探针轮中 H1 端到端比 `2.01×` 略超 `2.0` 阈值（已知负载敏感、无成对采样保护），不据此声明性能稳定。
- **RC3 重出（2026-11-27，GainMap/队列着色/跨格式覆盖补入）**：本版在 `9cc5a83` 重出，替换 11-25 首包；上条包哈希保留为首包时间点记录，不再作为下载指认。补入三项此前未入包修复：
  - **Apple/私有 HEIC GainMap**：Apple v2 `HDRGainMapHeadroom` 按线性倍率解析（不再误当 log2）；Apple aux HEIC 删除无依据的“128 中性”分支，统一 0 基 Rec.709 公式；OnePlus/OPPO 文件尾 `local.hdr.linear.mask` 按 EDR version / raw gain / EDR scale 与 LUT 链重建为标准 ISO 21496-1 增益图，且重建只在 `gmFromVendorMask` 时启用，禁止跨来源拼接。
  - **队列红/黄着色**：修复 `42a0880` 引入的无路径 `{Binding Converter=…}` 不随 `Status` 重算问题；新增 `QueueItem.StatusColorKey`，在 `Status` setter、`MarkWarning`、`ClearWarnings` 显式通知，真实 GUI 已复验失败红字与警告黄字。
  - **跨格式矩阵覆盖**：新增活 GUI 静态格式/编码器状态 × auto/engine/legacy × `bt709`/`bt2020nc`/`smpte170m` 的真实 `QueueProcessor` 路由与独立像素判定，并修 JXR 后端识别。
- **RC3 重出验证**：源码门禁在 pack 前候选 `FfmpegGui.dll` `5650FF1173F30085` 全绿：`verify-gainmap-engine` **225/0**、`verify-gainmap-isobmff` **185/0/0 SKIP**、`verify-ui-host` **520/0**、`verify-ui-split-union` **11/0**（并集 520=520）、`verify-ui-split-reproducible` **19/0**、`verify-probe-mirror-parity` **93/0**、`verify-module-registry` **12/0**、`verify-gui-color-combinations` **54/0**（36 真实转换 + 18 独立像素判定）、`verify-cross-format-matrix` **270/0**（135 真实转换 + 135 独立矩阵判定）、`verify-color-wiring` **162/0**、`verify-decision-delivery` **109/0**。`verify-gainmap-engine` 首轮 6 条红均为 exiftool Perl 启动器瞬断 `Failed to load Perl DLL code 126`；只在 stderr 命中该模式时对读写重试 3 次，ICC/XMP/像素判据未放宽。包级 `verify-release-package` **16/0**、`verify-package-gui-starts` **6/0/1**（⑥ 提权会话托盘 `err=5` SKIP，不计绿）；app 包 GUI 独立冒烟存活 12 s、窗口句柄 `0xE1482`。
- **RC3 重出包**：app `FFmpegPictureUI-v1.6.0-rc3-x64.7z` **12,112,727 B** / SHA-256 `B165AA058432B844B78CDA8415234DDAB1DBBC74D6AD35E12517C16EDFD36A58`；full `FFmpegPictureUI-v1.6.0-rc3-x64-full.7z` **56,508,950 B** / SHA-256 `E030F9C243191F45EDB3F991ACB3A5ED3C9FFB4AC30341BDE16A300C44729FD9`。两档 `7z t` 通过（app 19 文件 / full 584 文件）；包内 exe sha16 `2E136823C9B3EF28` / `7D07E0F62CFDC46F`，`ProductVersion=1.6.0-rc3+9cc5a83…`。AOT publish 会重写 `bin` 下 managed `FfmpegGui.dll`（pack 后实测 `F518136978A63EBE`），源码门禁读数与 pack 起始闸的 `5650FF1173F30085` 绑定；包级读数与包内 exe 指纹绑定。

### v1.6.0-rc2 (2026-11-24，重出) — 色彩矩阵合同、ICC/CICP、GUI 联动与执行日志可复制性收口

> RC2 承接 RC1 之后的未入包修复批（2026-11-19 → 11-24）。同日重出一次：纳入“执行日志恢复为可全选复制”的 GUI 修复，并整体替换此前 RC2 两档包；本条目包哈希以重出包为准。未实测硬件、明确 SKIP 与保守拒绝不等同于“全部组合支持”。

- **色彩矩阵输入合同**：普通显式目标、H1 与 Cjxl 专用通路复用实际解码位深、矩阵、范围和消费状态；仅在真实 Y′CbCr 输入进入首个 RGB 阶段前应用一次，已转目标像素的路径不重复应用。默认 `std` 档先按 BT.709-6 定义式反解到线性，再做色度/矩阵；`--color-709-curve zimg` 保持旧兼容行为。
- **出口能力与位深单一真值**：AVIF 输出矩阵与 `ResolveOutMatrixCapability` 同源；`rgb` 在编码器不支持 `gbrp` 时不再列出。libaom/NVENC/SVT/QSV/AMF 等 12-bit 请求在进入编码前按统一能力表拒绝，保留 16-bit Sample Transform 独立判定；NVENC 显式 12-bit 实测为零产物拒绝。
- **ICC/CICP**：新增 JPEG APP2、WebP ICCP、经典 TIFF/BigTIFF 与 AVIF 主项关联 `colr` 的独立读取；PNG 仅在 ICC 与 cICP 数值一致时双写，失配剥除且源 ICC 字节不变。TIFF 默认首页 ICC 与后续 IFD 严格区分，JXR 按 T.832 读取真实内容；静态 RGB PNG→PNG 的 Windows CMS/LUT 路径只开放已验证范围，其余组合显式拒绝。
- **GUI 可用性**：格式、编码器、色度、位深、输出矩阵与 ICC 模式联动重新校验；只重置新格式确实不允许的项，并提示被重置字段。能力表重建与用户手动改选分离，异步刷新不覆盖更新一代的选择；预设回放与 CLI/队列使用同一能力口径。
- **执行日志可复制性（同日重出补入）**：执行日志从虚拟化 `ListBox` 恢复为可见只读多行 `TextBox`，`Ctrl+A` / `Ctrl+C` 可直接全选复制；上限恢复 2,000,000 字符。保留 `UiLogService` 单点入队与 250 行/批刷新；写回 `Text` 时保存/恢复选区，后台刷新不会冲掉正在复制的选择。P0 回归判据要求 `LogText` 同时可见、只读、支持多行显示。
- **动画与元数据**：动画 AVIF 走真多帧 GIF 通路并核对选中彩色轨道的布局/范围；空描述性复制跳过无意义 ExifTool 写入，ICC carry、RAW 字段与隐私清理仍执行，单张 PNG 转换不再残留 `_exiftool_tmp`。
- **定向验证（重出候选 `2B90DE92DA2F937B`）**：`verify-ui-host` **520/0**、`verify-ui-split-union` **11/0**（并集 520=520）、`verify-ui-split-reproducible` **19/0**、`verify-color-wiring` **162/0**、`verify-color-strategy` **87/0/SKIP 3**、`verify-decision-delivery` **109/0/0**、`verify-prophoto-faithful` **42/0**、`verify-gainmap-isobmff` **174/0/SKIP 9**、`verify-probe-mirror-parity` **93/0**、`verify-module-registry` **12/0**；release-gate 清单 11 条全绿。3 个 strategy SKIP 是 legacy 16-bit 合理拒绝后的不可比较项，不计 PASS。首轮另外跑过的 `verify-ui-param-matrix` 126/0、`verify-color-matrix-full` 29/0、`verify-color-out-matrix` 241/0 记录在首轮报告，未在本次重出候选上重跑。
- **RC2 出货包（同日重出）**：单文件版 `FFmpegPictureUI-v1.6.0-rc2-x64.7z` 12,113,010 B / SHA-256 `0C81AD770BE5FD46618CB4F04BC8774967EBCC30EF58ABD36D7228124F64A615`；完整版 `FFmpegPictureUI-v1.6.0-rc2-x64-full.7z` 56,504,303 B / SHA-256 `1292DCB41FE571B846EFDE0685CAAA9DD0E9C25C0A050647B4339C41DF846216`。两档 `7z t` 均通过（app 19 文件 / full 584 文件），独立验包 **16/0**；包内 GUI **6 PASS / 0 FAIL / 1 SKIP**，SKIP 是提权会话无法点亮托盘，不计绿；app 包 GUI 存活 12 s、句柄 `0x237158E`、关窗退出 `0x0`。
- **RC2 重出（2026-11-25，AVIF legacy M 修复补入）**：版本位仍 `1.6.0-rc2`；从 `b04ec86` 重出，候选 `FfmpegGui.dll` `2BC80D80748C6968`。`verify-color-out-matrix` **249/0**（A11 legacy AVIF 回读 `yuv420p10le,pc,smpte170m`，A12 gbrp identity 回读 `gbrp,pc,gbr`），其余 10 条设计面门禁全绿；`verify-prophoto-faithful` 42/0、`verify-ui-host` 520/0 为单独复跑（首轮各有一条 exiftool/超时噪声，原日志保留在 `docs/review-2026-11-25/rc2-reissue-evidence/logs/first-run/`）。包级 `verify-release-package` **16/0**、`verify-package-gui-starts` **6/0/1**。重出包：app 12,117,401 B / SHA-256 `CCEFA26462AA7B0F9DE17D445578D6AFD739795AC37B912CE66696AB23FEE5BC`；full 56,518,339 B / SHA-256 `068A1D8AC10F2AF19A7BDDDD20D4B9AA8B9D9034AF0E13A6E2CB972C8B651117`；两档 `7z t` 通过（19/584 文件），包内 app exe `E112776D`、full exe `F4273391`。本轮未跑 `probe:bench`，不声明性能稳定。
- **边界**：未运行 104 条全量基线；QSV/AMF/VAAPI 无实机编码证据；少数 engine JXR 跨色域组合与 BT.2390 仍为显式拒绝。性能预检存在负载敏感波动，不能宣称绝对稳定。

### v1.6.0-rc1 (2026-11-18) — JXR 真实内容识别与 HDR 出口修正

- **容器识别**：按 ITU-T T.832 读取 `PIXEL_FORMAT` / `COLOR_SPACE` / `PTM_COLOR_INFO` / ICC，`JXR` 不再靠 ffprobe 猜位深与曲线；容器不可读才回退探测。
- **HDR 出口**：`auto` 下 HDR 输入输出真实 HDR（JXL `Rec.2100/PQ`、PNG `BT.2020/PQ cICP`、AVIF `bt2020/smpte2084`）；显式 sRGB 走线性域 Mobius，显式 `none` 才按 1.0 钳位。
- **JXR 出口元数据**：SDR 写 `COLOR_SPACE=1`，HDR 写 `PTM`；ICC 原样携带；坏 ICC 只警告不拒绝。
- **验证**：`verify-jxr-highbitdepth` 118 PASS / 0 FAIL / 1 SKIP，`verify-jxr-backend-choice` 15 PASS / 0 FAIL。

### v1.6.0-beta17 (2026-11-16) — PNG oxipng 独立为后处理档位

- **UI 独立化**：`PngOptimizerPanel` 从 `PngCodecPanel` / `AdvancedCodecPanel` 移出，放到 `StillOptionsPanel` 顶层、质量行之后。oxipng 是 PNG 后处理优化器而非编码器，因此不再受“高级编码”开关折叠。
- **显隐跟随出口格式**：仅静态 PNG 显示；APNG 隐藏（服务端检测到 `acTL` 后本就会跳过优化）。档位顺序 `off|default|max|zopfli15|zopfli30` 与默认 `max` 均不变。
- **不改编码语义**：CLI 值域、`PngOptimizerService`、ffmpeg 编码器选择与命令行参数均未改动；`off/null/空串` 仍是零播报零触碰。
- **停止状态诚实化**：用户在 ffmpeg 取消返回码阶段点击停止时，任务改报 **已停止**，不再写成 **失败 (退出码 -1)**；状态由外层取消分支统一收口。
- **测试稳定性**：`ui-mode` G2 在入队 24MP 慢任务前先停掉上一组消费循环，并仅在本项尚未被旧循环取走时显式 Start；拆分测试已用 `_gen-ui-split.ps1` 重建。
- **运行时读数**：`dotnet build ffmpegPictureUI.sln -c Release -m:1` 0 errors / 5 warnings；`verify-ui-host.ps1` **487 PASS / 0 FAIL**；`ui-startup-detect` 12/0；`ui-cli-strict` 60/0；`verify-ui-split-reproducible` 19/0。

### v1.6.0-beta16 (2026-11-16) — UI 格式切换卡死修复

- **执行日志改为虚拟化列表**：可见日志从单个大 TextBox 换成最多 5,000 行的虚拟化 `ListBox`；隐藏的 `LogText` 只保留最近 4k 字符，继续满足既有 UI 测例的 `Find<TextBox>("LogText")` / 读取 / 清空契约。2.4k 字符级每行 53 ms、10k 级每行 0.2 s、50k 级秒级、2M 级分钟级的全量文本重排路径被移除。
- **日志写入批处理**：`UiLogService` 的 sink 调用移到文件锁外；UI 日志改为有界队列 + 每批 250 行合并刷新，不再逐行重排控件。
- **源位深探测移出 UI 线程**：`ProbeCurrentSourceBitDepth` 改为按“路径 + 长度 + mtime”缓存，未命中时 `Task.Run` 跑 ffprobe，结果 Post 回 UI；HDR 选 `BT.2020 PQ` 不再同步 `WaitForExit(3000)`。
- **格式切换先收 popup**：`FormatCombo_SelectionChanged` 入口显式 `IsDropDownOpen=false`；编码器列表刷新加格式代，旧代结果不覆盖新选择。
- **选项重建抑制嵌套事件**：`UpdateOptionAvailability` 重建 `ColorSpaceCombo` 时抑制 Clear/Add 触发的 SelectionChanged，避免嵌套 HDR 分支探测。
- **队列通知合并**：`OnQueueItemUpdated` 从逐行 `Dispatcher.Post` 改为单次调度 + 整批刷新；“仅显示报错”过滤不再逐条重建集合。
- **运行时读数**：2k 行日志批量 flush 424 ms；10k 增量 871 ms；50k 增量 2,740 ms；隐藏镜像 3,996 字符；缓存命中的位深探测 1.09 ms。`verify-ui-host.ps1` **487 PASS / 0 FAIL**，`ui-startup-detect` 12/0，`ui-cli-strict` 60/0。

### v1.6.0-beta15 (2026-11-15) — ICC-only 双写 + AVIF 静态出口真正携带 ICC

- **双承载格式的 ICC-only 收口**：容器同时支持 CICP + ICC 时，显式选择「携带 ICC / ICC-only」不再被 PNG/APNG 的自动 CICP-first 剥掉；只要 ICC 有可命名的等价 H.273 令牌，就补写同源 CICP，交付 **ICC + CICP 双写**。CICP 确实无法表达（如 ProPhoto/ROMM）时才保留 ICC-only。
- **AVIF 静态出口接入 `avifenc --icc`**：此前 ffmpeg/libaom 的 AVIF muxer 写不进 ICC，exiftool 后置也报 `0 image files updated`，导致 ProPhoto→AVIF 被误删。现在计划附 ICC 时改由 avifenc 编码，同一进程写 `--icc` 与 `--cicp`；硬件 AV1 编码器不静默换 avifenc。
- **AVIF ICC-only 的 nclx**：CICP 无法命名源空间时写 `2/2/0`（primaries/transfer unspecified、matrix identity），ICC 为唯一描述，不伪造 BT.709/BT.601；后置 exiftool 不再重复嵌入/误删 avifenc 已写好的 ICC。
- **标准 ICC 不落临时文件（PNG/APNG）**：标准 ICC 直接在内存生成并写 `iCCP`，绕开产品进程写系统 `%TEMP%` 时的 `UnauthorizedAccess_IODenied_Path`；ICC 仍为 v4.4.0 并带 `cicp` 标注。
- **修复 PNG cICP 取错源**：显式携带时 cICP 以计划目标空间为准，不再拿 `ffmpeg iccgen` 刚落的默认 ICC 反推成 BT.709；P3 源现在稳定交付 `iCCP(smpte432/sRGB, 4.4.0) + cICP(12/13/0)`。
- **契约探针**：新增「双承载格式不得 ICC-only」与「AVIF 计划附 ICC ⇒ `AvifIccExit` 必须为真」断言；`contract` 164/0。

### v1.6.0-beta14 (2026-11-14) — AOT 切换到 AVX2 基线 + .NET 11 GA 口径收口

- **AOT 目标 ISA**：NativeAOT 从 .NET 11 默认的 `x86-64-v2` 改为 `x86-64-v3`（AVX/AVX2/BMI1/BMI2/FMA 等）；`FfmpegGui.csproj` 与 `pack.ps1` 同步设置。AOT 进程自身现在能报告并使用 AVX2；旧 beta13 包仍是 v2 构建。
- **兼容性边界**：Windows 11 官方支持的 CPU 均满足 AVX2；Windows 10 仍存在 Sandy/Ivy Bridge、Bulldozer、部分 Atom/Celeron/Pentium 等无 AVX2 机型，这些机器不能运行本 AOT 包。`README.md` / `README.en.md` / `PACKAGING_SPEC.md` 已写明；需要 v2 兼容包时用 `-p:IlcInstructionSet=x86-64-v2`。
- **.NET 11 正式版**：SDK `11.0.100`（RTM，`allowPrerelease=false`）、运行时 `11.0.0`、ILLink `11.0.0`；不是预览依赖。`THIRD-PARTY-NOTICES.md` 中陈旧的 `Microsoft.NET.ILLink.Tasks 11.0.0-rc.2` 已更正为 `11.0.0`。
- 本包同时包含此前未提交的 ICC v4.4 / CICP 优先 / JPEG 可选 v2 / 色彩面板联动批次改动。

### v1.6.0-beta13 (2026-11-13) — 检测一致性 + JXL 增益图读写两侧 + .NET 11 GA 钉版 + 测试模块化（清单 94→104）与「不许跑全量」硬规矩

> 本档跨 **38 个提交**（2026-11-04 → 11-13），是 beta12 之后的一次大跨度合档，十条主线按落地顺序排列。
> 从 ⑨ 起属「测试基础设施」面：产品行为零变化，但测试的**执行方式**从此被定死为**细分单元**——
> 运行器无选择器即拒跑，那个 ≈2 h 的全量 104 条不再可能被顺手启动（见 ⑨ 末条）。

**① 跨设备检测一致性（2026-11-04，清单 94→95）：失效重发现 / 缓存分档 / 伪 PLAN 拒绝 / 来源可见**

> 背景：维护者报「很多设备上检测不一致」。Lead 全链复盘定位出六条检测链上的六处放大器
> （B1 settings 失效路径钉死 · B2 编码器缓存不分档 · B3 GPU 空报告缓存 · B4 cwd 依赖的 PLAN 发现 ·
> B5 扩展搜索/PATH 静默命中 · B6 能力表只加不减），全部同批修复并立第 95 条门禁。

- **B1（头号机制）settings 失效路径重发现**（`PlatformServices.EnsureFfmpegDirectoryResolved` 单点）：旧逻辑只在「FfmpegDirectory 为空」时做 PLAN 回填并持久化 ⇒ 首启后 settings 永远非空，路径失效（移包/换盘/拷贝 settings 到别的机器）就永远不再重发现，退化成裸名 `ffmpeg.exe` 靠子进程 PATH 撞 ⇒ 命中哪件 ffmpeg 全看运气，编码器清单/能力表/GPU 报告随之整体换血。**新语义**（`AppSettings.FnmpegDirectoryAuto` 来源标记，Save() 手写 clone 表补行——漏加会被 `_probe-settings-clone-coverage` 当场抓，第 95 条门禁 §1 实测抓到）：**失效 ⇒ 出声 + PLAN→PATH 重发现，Auto 值持久化、显式值只在会话内改用（不覆写用户选择）**。GUI 与 headless 同走单点。
- **B2 编码器/muxer 清单按被问的那件 ffmpeg 分档缓存**（`EncoderDetectionService`，与 2026-10-29 解码器同族补齐）；`GetDefaultEncoder` 增补 `enumerated` 形参——avif 的 svt/aom 判断消费**调用方刚枚举的列表**，旧写法读全局单份缓存，首刷前恒回 libaom-av1（时序性默认）。
- **B3 GPU 报告**：按被测 ffmpeg 分档；ffmpeg 路径无效时**不再缓存空报告**（旧写法首测早于路径回填 ⇒ 恒 Unknown）；`-hwaccels` 输出降级为**信息展示**（编译项≠硬件存在——旧写法还经「避免重复」守卫短路掉 `-init_hw_device` 实测 ⇒ 编译了 cuda 的机器没有 N 卡也显示设备可用）；`GetEncoderStatus` 增补 ffmpegPath 形参。
- **B4 PLAN 候选合法性**（`LooksLikePlan`）：非 env 候选必须含 ffmpeg-full/jxl/exiftool/artifacts 至少其一（旧写法对向上查找命中的任意同名 `PLAN/` 目录照单全收）；解析来源记 `PlanFolderSource` 并在 GUI 启动行可见（env/exe-dir/cwd/cwd-up-tree/exe-up-tree）。
- **B5 工具来源可见**：`ToolCapability.Source` + `ClassifyToolSource`（PLAN/manual/app-adjacent/extended-search/PATH 五档按路径反推）——GUI 与 headless 工具报告逐项带 `[来源]`，「为什么这台机器检测到的是这个版本」有了可读出处。
- **第 95 条门禁 `verify-tool-detection.ps1`（清单 94→95，四处散文+常量同批）**：§1 失效+Auto ⇒ 重发现 + 持久化（实机 `s1.json` 落盘验证）；§2 失效+显式 ⇒ 会话改用不覆写；§3 env 空壳 PLAN 配不出工具 + §3b cwd 空壳 PLAN 不被接受（`source=cwd` 绝迹）；§4 工具报告 ≥6 个 `[PLAN]` 标签；负控 = 判据打在有效路径夹具上必须不命中（`-SelfCheck` 期望红即红）。受管执行读数 **19/0（41.7 s）**。
- **实机取证**（`tests/output/_tmp/detect_evidence/`）：A1 auto+失效 ⇒ 出声重发现 + 落盘 + 转换 exit=0；A2 legacy+失效 ⇒ 三行出声（含「会话改用、不覆写」）+ settings 仍为原值 + exit=0；B 组双 ffmpeg（系统 `C:\PLAN\FFmpeg` vs 随包）各自解析正确、来源标签可辨；C 组 cwd 空壳 PLAN 被拒（来源=exe-dir 继续降级）。
- **相关链路复跑**：settings-clone-coverage **8/0**（有牙自证在）；CJK 硬编码扫描 **14/0**；矩阵结构 **8/0**；sln 构建 **0 警告 0 错误**（Win32TrayIcon 两条既有分析器告警除外——AGENTS 已登记独立批）。
- **边界**（如实）：B2 的进程内分档行为没有端到端闸（两进程演示覆盖解析层；in-process 换 ffmpeg 走 GUI「换目录即全量清缓存」路径）；GUI ctor 解析路径无 GUI 级点击实测（headless 与其同走单点函数）；整轮未跑（本批只跑相关链路）；`-hwaccels` 信息行与 `CompiledHwaccels` 字段为新增展示面，UI 深色主题下的排版未核。

**② JXL 增益图两侧（2026-11-08，清单 95→97）：纯托管 jhgm 写出 + 读侧识别播报**

- 写侧（新 `JxlGainMapWriter.cs`）：`sig + ftyp + jhgm + jxlc`，**`jhgm` 必须在 `jxlc` 之前**（尾随 box 在码流 >4096 B 时会被部分读者漏读，zenjxl #22）；载荷序 = `version(1) + BE16 元数据长 + ISO 21496-1 blob + 颜色编码长(1) + BE32 alt ICC 长 + 增益图`（尺寸不落盘，对齐 `gain_map.cc:118-145`）。选纯托管而不调 libjxl：随包是静态 exe、**无 DLL 可 P/Invoke** ⇒ 这是唯一零工具链变更的写路径。`GainMapEncoder` 加 `.jxl` 承载 + `jxl` 分支（v1 只支持 sRGB 底；bt2020 底 D6 拒绝、`both` 降级出声）；`CjxlService` 的子图只发 `-d/-e`——任何 `-x` 或 `--intensity_target` 都会让产物变成容器件（双重守卫 + 负控）。
- 读侧（新 `JxlGainMapProbe.Scan`）：纯托管顶层 box 遍历识别 `jhgm`；`brob` 压缩壳**零解压**识别（载荷前 4 B 即原始 box 类型）；**裸码流构造性判无**；box 链中断 fail-closed（`Determinate=false`，调用方不得当成「没有」）；不做窗口扫描兜底（压缩码流里出现 ASCII `jhgm` 会误报）。
- 诚实口径：**JXL→JXL 也不保留增益图**——两侧都是 `djxl→cjxl` 像素级重编码，容器 box 不随行（「确认透传」的原设想被实测推翻）。`QueueProcessor` 单点播报输入含 `jhgm`（`form=jhgm` / `jhgm-brob` + 字节读数），Status 带 ASCII 后缀 ` (gain map NOT preserved)`。
- 门禁：第 96 条 `verify-gainmap-jxl` **29/0**——正控含 **djxl 独立解码「抽出来的增益图裸码流」**（libjxl 认它是完整合法码流，不只长度闭合）；负控「增益图中段改坏而长度字段不变 ⇒ `jxlinfo` 照对、djxl 解不出」证明 djxl 臂**不是 `jxlinfo` 读数的复读**。第 97 条 `verify-jxl-gainmap-readside` **28/0**（R1 识别播报 / R2 不静默丢三臂 / R3 参数面结构锁）。ServiceProbe 新 mode `jxlgm`（21 条）。
- 后续批收紧（修复批 A2）：裁决把 `.jxl` 纳入**两图合成**（承载 = 容器 `jhgm` box）；`--gainmap-encoder` 对 jxl 建队即拒（子图恒由 cjxl 编、无选择面）；`GainMapComposeService` 的 JXL 回读自检改走 `JxlGainMapProbe.Scan` + ffprobe 尺寸——旧 `GainMapDecoder` 读不到 `jhgm`，会把**合法产物删掉**。`verify-gainmap-jxl` 33/0、`verify-gainmap-compose` 85/0。

**③ HEIC 解码八项（2026-11-09）：底图错拼 / alpha / 旋转 / 截断 / 降级 / 退出码**

56 件多形态语料 + 29 件真实设备样本三方对账（产品 headless / libheif 1.23.6 / 随包 ffmpeg）确认 8 项缺陷，本批修 7（D3/D4 根因在色彩引擎装配器，独立批次）：

- **D1（P0）增益图网格被当底图**：组判据改为「主图是不是 grid 派生项」（`pitm` 权威，`Probe.PrimaryIsGridDerived`）——增益图自己组成组会让 `InputIsGroupDerived` 误判（`synth_heic_grid_gainmap` 的 64×48 被拼成 128×96 马赛克）。
- **D2（P0）ISOBMFF alpha 静默丢弃**：探针识别 `auxC` URN=`auxid:1` 并入 `hasAlpha`；auto 位深补 `-pix_fmt rgba`；alphamerge 按 aux-alpha 分叉取灰度平面。
- **D8（P1）iPhone `irot` 旋转丢失**：Apple 的 `irot`/`imir` 是**非规范 9 B 短形盒**（无 FullBox version/flags，按规范 `psz>=5` 恒漏检）⇒ 双形态兼容 + 施加 `imir→irot` 次序。
- **D5（P2）截断件 ffmpeg 0xC0000005**：`iloc` extent 越过 EOF 预检（`CheckTruncationAsync`），截断件不进 ffmpeg，出人话日志。
- **D6/D7（P3）增益图失败仍报「已完成」**：降级状态改「已完成 (降级：…)」+ `ExitCode=3` + 保留产物；`Program.cs` 把「降级」计入进程退出码 ⇒ CI/批处理机读可区分。
- **D9** 拼接逐平面拷贝：`rawvideo gbrpf32le` 是 planar（G,B,R 三平面），按 packed 跨距写 = 通道与位置全乱。临时诊断字段（`DebugLastIpma/Props/Primary`）同批清除。
- 读数：`verify-gainmap-isobmff` **119/0**、`verify-gainmap-host` 24/0、`verify-decision-delivery` 94/0。

**④ 依赖三升（2026-11-09，随包工具同步换）**

- Avalonia `12.1.4 → 12.1.5`（产品 3 包 + 测试 2 处 `Avalonia.Headless` 同批）：XAML 隐式 glob 与 12.1.4 逐行一致 ⇒ 显式 `<AvaloniaXaml>` 登记逻辑不受影响；编译产物二进制内实测嵌入全部 7 个 `.xaml` 且带 `x:class→XAML URI` 映射表，无 CS0102。
- exiftool `13.60 → 13.61`：官方件取 SourceForge（exiftool.org 直链 404，`ver.txt` 定版本真值），sha256 与官方 `checksums-13.61.txt` 逐字一致；对语料枚举面零差异（复算 9526 == 9526）⇒ 零 `src/` 适配，仅版本表入册。
- LibRaw vendored `0.22.0 → 0.22.3`（bugfix-only，不选 API 未冻结的 snapshot）⇒ 重编 dngtool，新 exe 8,262,656 B（−45 KB）；`verify-dng-metadata-transport` 105/0，且旧新两版**同窗对照零行为差异**。

**⑤ 输出矩阵模式 + 一致性校验 + 多批次收口（2026-11-11，清单 97→100）**

八主题聚合批：

- **输出矩阵模式**（`--color-out-matrix` / GUI `OutputMatrixCombo` 紧挨色度抽样）：11 token 域（rgb / 601 族 / bt2020nc / ycgco / xyb）+ CLI 严格解析 + 规划层 `ResolveOutMatrixCapability`（C1–C13 判定表）+ 五出口落地（引擎 pixfmt-switch / legacy capM / cjxl / cjpegli `--xyb` / libjxl `-xyb`）。第 99 条 `verify-color-out-matrix` **58/0**。
- **CMX 一致性校验**（A1 严口径 + B1 能力过滤）：显式 H.273 矩阵 ≠ 推导值 ⇒ 契约拒绝 `exit 91`；601 族互通；推导 `null` 放行；GUI 下拉只收非 `Rejected` 档。判据扩至 **81/0**。
- **HEIC 矩阵修复 R1–R5**：png cICP / hdr-peak / 矩阵 CLI 缺口补位 / tonemap 措辞 / verdict 投影；验收矩阵 26/26 + 像素契约 framemd5 逐字节。
- **aux 辅助图（Apple / ISO URN 变体）**：`AppleMakerNoteParser` + `TryParseAppleAux`（`Determinate=true`）+ `GainMapDecoder` 四分支 + Apple headroom 公式；`verify-gainmap-isobmff` 143/0。
- **pngopt 集成**：`PngOptimizerService` + CLI `--png-optimizer` + GUI 联动（`UseAdvancedCodec` 复合判定）+ oxipng 10.2.1 随包（MIT）；第 100 条 `verify-png-optimizer`；**默认 off ⇒ 零漂移**。
- 同批抬表：J 122→126 / ui-host 458 / union 458 / CJK CsUi 952→1047 / 清单 97→100（四处散文 + 常量 + 第 ⑱ 针同批）。auto 回归锚：webp auto sha16 `9B6B2B1587840E05` 逐字节复现。

**⑥ 修复批 A/B/C（2026-11-11，维护者裁决「显式矩阵不许静默」）**

- **A1 显式输出矩阵在非承载出口正常跑通**（原 fail-closed/`exit 91` 改为「能跑通 + 如实播报」）：GIF→AVIF 两步法里 `avifenc --cicp` **只携带实测安全的档**（smpte170m⇒1/13/6、bt470bg⇒1/13/5、rgb⇒1/13/0 `-y 444`；601 族与 avifenc 默认逐像素 PSNR=inf，rgb 走 gbrp 帧 38.60→43.48 dB）；**bt709/bt2020nc 不携带**——avifenc 的 RGB→YUV 恒 libyuv BT.601（实测 43.76→42.26 / 38.60→38.45 dB），声明即乱标 ⇒ 播报「未生效」而不是假装支持。不经规划层的出口（bmp/ppm/dng/webm 及不吃 `BuildArguments` 的专用通路）成功时兜底点名；auto 档零播报（负控）。
- **B1 AVIF alpha（审查 P1-1）**：`IsoBmffGainMapProbe` 只认 `auxid:1`，漏 libavif 写 AVIF 用的 MIAF URN `…:auxiliary:alpha` ⇒ AVIF→PNG 被当无 alpha（rgb24、透明静默丢失、exit 0 零告警）。探针两条 URN 都认；并补「**无 `-vf` 时 aux alpha 仍必须 alphamerge**」——旧实现把合并逻辑嵌在「已有 `-vf`」分支里，只改探针会得到「声称了通道却仍是全不透明」（比 rgb24 更隐蔽）。新入库夹具 `tests/data/synth_heic_alpha.heic`（400×300 合成 RGBA，sha 锁）。
- **B2 D5 改 fail-closed**：`CheckTruncationAsync` 对「meta 未定位 + box 链断」「iloc 解析不完整」「`construction_method ∉ {0,1}`」「>256 MB」「读失败」旧返回「未截断」= **fail-open** ⇒ 新增 `TruncationIndeterminate` 并一律拦截点名。**行为变化**：>256 MB 的 ISO-BMFF 现一律拒绝（旧放行）。
- **C 性能**：oxipng `--out` 模式实证从不写输入 ⇒ 删掉前置整文件副本（产物三臂逐字节一致）；扩展搜索根表缓存 + `ProbeExecutable` 结果缓存（空 PLAN 回退场景 `Directory.Exists` 225→45，**正常 PLAN 场景 0/0 —— 不夸大**）；旧预设缺 pngopt 键 ⇒ 回退 `off`（零 `[pngopt]` 行，产物 sha 与显式 off 臂相等）。

**⑦ .NET 11 GA 钉版（2026-11-11..12，`docs/HANDOVER-NET11-GA-PACKAGING-2026-11-11.md`）**

- 仓库根新增 `global.json`（SDK `11.0.100`，`rollForward=latestFeature`、`allowPrerelease=false`）。全量 restore+build rc=0（0 错 4 警，4 条均与升级无关：两条既有分析器 + 两条最后触碰在升级之前的 `CS8604`/`CS8602`）；25/25 `runtimeconfig` 全 `Microsoft.NETCore.App 11.0.0`，assets ILLink=`11.0.0`，全树无 `11.0.0-rc` 残留。
- **AOT 五项验收全过**：exe 24,219,136 B（beta12 的 RC.3 = 23,923,712 B，+1.2%）、`!AvaloniaResources`×4 / `!XamlIlPopulate`×2 在位、`--help`/headless 三臂 rc=0、GUI `MainWindowHandle≠0` + 关闭 exit=0。代表门禁全绿：ps-compat 13/0、color-wiring 153/0、gainmap-engine 221/0、decision-delivery 94/0、ui-host 458/0。
- ⚠ 提权会话 GUI 冒烟坑（修法已固化）：`Start-Process`（ShellExecute）会弹「打开文件 - 安全警告」模态框把 driver **永久阻塞**（exe 无 `Zone.Identifier`，非 MOTW）⇒ 必须 `UseShellExecute=$false` 走裸 `CreateProcess`。

**⑧ 测试模块化五批（2026-11-12..13，清单 100→104；方案 `docs/TEST_MODULE_PLAN_2026-11-12.md`）**

- **机读模块账本** `tests/scripts/_module-registry.json`（67 条目：具名选项 / 透传代表 / 13 个能力域 / 盲区；tier 四档；`locks` 存三把尺现值 + C4 超时表）：第 101 条 `verify-module-registry`（判据含「CLI 选项全覆盖双向差集」= **不落后针**、「档位不撒谎」逐条目 carrier 语料、结构锁 + `src` ±3 行活见证 + 三把尺对账；负控三内存变异）。
- 新门禁 #101–#104：`verify-module-registry` / `verify-overwrite-contract`（盲区 #1 防覆盖契约 E2E）/ `verify-corrupt-input`（损坏输入）/ `verify-log-jsonlines`（`--log-format JsonLines` 全行 schema 锁：`+00:00` 非 Z 且在**原始行**上锁——`ConvertFrom-Json` 会把 ISO8601 串自动转本地时区 DateTime；`l` 小写枚举须用 `-ccontains`，`-in` 大小写不敏感是漏网口）。
- **ServiceProbe 源级 partial 拆分**：10,671 行 → 48 行壳 + `Parts/` 65 文件，重建审计逐字节相等。**方案前提更正**：plain dll 哈希等值原理**不可达**（PDB 派生字节随任何源触碰变化）⇒ 硬证据改 `-p:DebugType=none` 成对构建等值（IL + 成员序零漂移）。
- 单体 GroupN 增 N8（设置改→重启→GUI 生效）/ N9（四子窗口 headless 冒烟）；**三把尺 458→473**（ui-core 75→84）。`verify-ui-split-union` 改「逐工程**全组**跑」——原「逐 mode 起进程（19 次）」是产品不存在的执行形态，G2 确定性红根因整体移除。
- 顺带修出真缺陷：`QueueProcessor` 三处英文失败状态词不满足 `HasError`（`StartsWith("失败")`）⇒「条目失败 + 汇总失败 1 项 + exit=0」三者并存，改中文失败前缀。
- 批 5 死支处置：`git rm` 三个永不命中的旧脚本（`run-color-regress` / `run-full-matrix-test{,-safe}`），`run-ps-verify` 留为手动目检工具并改写理由。

**⑨ 门禁运维：全量轮陈账清偿 + 硬规矩「不许跑全量」（2026-11-13）**

- **门禁污染产品设置（最严重，已修）**：`verify-startup-warmup` 的 S8f/S8g 用 `FFMPEGGUI_*` 覆盖跑 headless，并故意把 ffmpeg 目录指空 ⇒ 子进程走「重新发现 PLAN」分支并 `Save()`，而 `Save` 序列化整份 `_current`（**含 env 覆盖值**）⇒ **便携 `settings.json` 被写成 `DngToolPath=<ffmpeg.exe>`、`WindowsArtifactsDir=<门禁临时空目录>`**，同一轮里 `verify-metadata-privacy` ⑥ 报「RAW→PNG 未产出」（日志里 dngtool 打的是 ffmpeg 的 banner）。修法两条：`--settings <临时副本>` + 新判据 **S8h**（前后对撞便携 settings 的 sha256）。⚠ 通用教训：**门禁用 env 覆盖跑产品时，必须同时隔离「产品会写回的文件」**——env 是内存态，任何一次 Save 都会把它固化成用户设置。
- 判据锚点漂移三处：`verify-startup-warmup` 的正则要求行尾即 ✅/❌，而工具报告自 11-11「来源可见」起追加 ` [PLAN]/[manual]/…` ⇒ **10 条假红**；`verify-ffmpeg-heartbeat` 调用点锁 26→**27**；`_lib-matrix` 六处行号锚（`git log -S` 证字面量未变）。
- 运行器升级三件：**C4 per-script 超时表**（单一真值 = 账本 `locks."script-timeouts".table`，表只许**抬**；`verify-color-strategy`/`verify-png-optimizer` 各 1200 s）、**`TESTING.md` 逐条索引从账本生成**（`-EmitIndex`，默认跑 = 逐字节对撞）、**`Run-Exe` 加硬超时**（原裸 `Start-Process -Wait` **无 timeout** ⇒ 一次挂死吃掉 900 s 预算且日志尾部全丢）。
- **硬规矩「不许跑全量」**（`AGENTS.md` §3 ⑥ + `docs/TESTING.md` §十）：`_run-step3-gates.ps1` 新增**早闸**——无 `-Scripts` / `-Domain` / `-FullBaseline` 三者之一 ⇒ 打印拒绝理由并 `exit 2`（**连锁都不拿**，不留残留锁）；新增 `-ListUnits`（只列可选单元）/ `-Domain`（13 个能力域，域→门禁映射取自账本；在册但零承载 = **拒跑**，不静默跑 0 条）/ `-Scripts`（具名单元）。形态自检 19 → **20 针**，第 ⑳ 针钉「全量拒跑闸」四形（拒绝标记 / `-FullBaseline` 声明 / 闸条件片段 / 选择器变量；token 一律拼接构造，否则会被针自己的源码满足 = 同义反复）。
- **`verify-package-gui-starts` ⑥（托盘图标真被点亮）改 SKIP 点名**：Windows 不允许高完整性进程调 `Shell_NotifyIcon(NIM_ADD)` 往交互桌面加图标（一律 **err=5**）⇒ 该判据在提权会话下**物理上不可能成立**，旧行为是永远红（所有人都学会忽略它 = 比没判据更坏）。新口径：`提权 且 tray.log 明写 err=5` ⇒ **SKIP**（不计绿、汇总行单独数、喊出「未判定」）；**其余任何情况（含非提权 err=5）照旧 FAIL**。读数 `PASS=6 FAIL=0 SKIP=1`、rc=0（原 `PASS=6 FAIL=1`、rc=1）。⚠ 未决：本机直接跑与计划任务跑**都是 High**，⑥ 的 PASS 形态尚未本地验证。
- **跨仓对撞面补齐**：`verify-color-engine-xcheck` 的红根因在 `C:\PLAN\ColorGainKit`（库停在 2026-10-12，不认 grid 型增益图）⇒ 库侧补候选三分类 + 移植 `ParseGridGainMap` + **连带补 `construction_method=1`（idat）**（iPhone 件的 tmap/grid 载荷全在 `meta/idat`，只修候选仍读不出载荷——原估计漏项）+ `Result` 增 8 个 grid 字段；宿主对撞面 **13 → 21 字段**（`GainMapTiles` 逐块比字节）+ 3 条 grid 正控（两实现都失败时逐字段全等同样成立 ⇒ 光靠全等抓不到瓦片是否真产出）。读数：`cgkparity` **14/0**、`xcheck` **rc=0**、库自检 `ColorMatrix 59/0` + `GainMapKit 86/0`。⚠ 两处「判据把缺口写成正确」同批纠正：库自检原有 `CK("grid ⇒ Determinate=false")` 把「不支持」当预期；`probe-mirror-parity` 的 `cgkparity` 条数锁 9→13。
- **CJK 硬编码棘轮**：本档四次抬基线（923→931 随 JXL 读侧、952→1047 随输出矩阵/HEIC 批、1047→1060、1060→1063 随 `HasError` 修复），每次均逐文件归因 + `restore` 哈希校验；余量保持 **0**（刀口 = +1 行）。

**出包与验收读数（beta13）**

- 版本位 `1.6.0-beta12 → 1.6.0-beta13`；release 提交 `01c427e`，annotated tag `1.6.0BETA13` 锚它（§8.1：tag = 可重现出包点，包内 `ProductVersion` 锚定该提交哈希）。
- `pack.ps1 -Mode all`：双包 `publish/FFmpegPictureUI-v1.6.0-beta13-x64.7z`（**11,522,055 B**）与 `-x64-full.7z`（**56,262,538 B**）；完整包 584 文件 / 128 目录 / 313,280,372 B，完整性闸通过。
- 第 93 条 `verify-release-package`（`PKG_VER=1.6.0-beta13`）：**PASS=16 FAIL=0**——归档与磁盘目录同数、14 必需项齐备、full 五工具同指纹（avifenc `625B8FCEB4726C05` / dngtool `B3399C1B28C2B2DF`）、包内 exe `ProductVersion=1.6.0-beta13+01c427ea4872c30d9e5e953a2508915ddd2e4511`。清掉旧档后**不设 `PKG_VER` 复跑同样 16/0**（版本从归档名自动推导 ⇒「只留最新一档」是机器可验的）。**beta12 遗留的那 2 红（包过期）随本次重切自然消失，判据一字未改。**
- 第 85 条 `verify-package-gui-starts`（`PKG_VER=1.6.0-beta13`）：**PASS=6 FAIL=0 SKIP=1**、rc=0——SKIP 是 ⑥（提权托盘，按 ⑨ 的新口径点名，**不计绿**）。
- sha16：app 包 `8FC1E56FD517A961` / full 包 `BC74E591133B0FC9`；包内 exe app `48C8BB33CCC067FA` / full `5929F19D188B02D7`（app 与 full 各自独立 AOT 发布 ⇒ 两件 exe 指纹不同属正常，不是打包不一致）。
- 包内 exe 冒烟：`--headless -i anim.gif -f webm` ⇒ vp9 / 512×512 / 10 fps / 0.300 s / 22,744 B，exit=0；八件外部工具全部 `[PLAN]` 命中（① 的来源标签在真实使用中可见）。
- 旧包清理（§1「出包只留最新一档」）：删 `publish/FFmpegPictureUI-v1.6.0-beta12-x64{,-full}.7z` 与 `publish/build/FFmpegPictureUI-v1.6.0-beta12-x64{,-full}/`，删前扫描 **601 项 0 reparse point**，删后 `Test-Path` 全 False；`publish/PLAN` 与 beta13 双包保留。
- 本轮唯一红 = 子集轮内的 `probe:bench` **34/3**（39.7 vs ≥40 MPix/s · 2.6× vs ≥4× · 21.3 vs ≥25 MPix/s）——AGENTS §7 已登记的计时噪声族，当轮有并行重建负载；本档产品代码零改动（只改版本位与文档），不构成回归。
- ⚠ 两点流程记录：① 首跑出包门禁被 **STALE 闸**当场拒（`FfmpegGui.csproj` 07:32 比测试工程内的 `FfmpegGui.dll` 06:51 新——版本位一改，所有引用件的副本都过期），按闸的指示 `-c Release` 重建十三个项目后复跑才绿；② `dotnet build ffmpegpictureUI.sln` 的默认多节点在本机沙箱下会让 **15 个 MSBuild 节点进程被杀**（MSB1025 `Cannot acquire required number of nodes`）⇒ 改用 **`-m:1`** 单节点（41 s，0 错 4 警）。

### v1.6.0-beta12 (2026-11-04) — 托盘黑洞修复（Windows 换原生 Shell_NotifyIcon，NIM_ADD 返回值=托盘真可用唯一真源）+ GainMap 批次 E 审阅修复

**缺陷实况（维护者报障）**：软件运行后关窗，右下角没有任何托盘图标，进程却常驻后台——窗口消失、图标不存在、唯一出口是任务管理器。

**根因（UIA + Win32 探针实证，本机 Win11 26300）**

- Avalonia 12.1.4 的 `TrayIcon` 在本机**从不真正向 shell 注册**：standalone 创建、挂 `TrayIcon.Icons` 附加集合、真实 app 三种方式，UIA 枚举任务栏+溢出区（含展开弹窗的全名单）均 0 命中；而其 `IsVisible` 属性**自报 True**。
- 旧实现把「Avalonia 自报可见」当「托盘真可用」（`create=ok IsVisible=True` 落 tray.log，第 85 条门禁 ⑥ 按同一自证转绿）⇒ `_trayAvailable=true` ⇒ 关窗被拦进 `HideMainWindowToTray` ⇒ 黑洞。
- 同机对照：直接 `Shell_NotifyIcon(NIM_ADD)` 从**正常 medium-IL 无限制 token**（explorer 代启）**成功**（托盘按钮数 +1）；从**提权**（High IL）与**受限**（runas `/trustlevel:0x20000`）上下文一律 **FALSE + GetLastError=5 (ACCESS_DENIED)**。

**修复（`src/FfmpegGui/Win32TrayIcon.cs` 新增 + `App.xaml.cs` 接线）**

- Windows 侧弃用 Avalonia `TrayIcon`，改为自研原生托盘：自带 STA 消息泵线程 + 隐藏消息窗口 + `TrackPopupMenu` 菜单（显示主窗口 / 暂停队列 / 退出；左键单击 = 显示主窗口）；图标经 `SHDefExtractIconW` 从本进程 exe 提取（绕开 Avalonia 的 PNG→WindowIcon→HICON 链，UiTestHost C20c 曾实测该链可解出 1×1）；`TaskbarCreated` 广播后自动重挂（Explorer 重启韧性）。非 Windows 平台保留 Avalonia 路径原样。
- **NIM_ADD 的真实返回值 = `_trayAvailable`**：失败（典型：提权/受限上下文被 shell 拒绝）⇒ `create=failed` 落 tray.log、`TrayFailureReason` 进 ⚙ 设置菜单回显、关窗走真退出——「不许藏成不可见进程」契约由返回值兜底而非组件自报。托盘线程事件一律 marshal 回 UI 线程；泵线程异常降级不崩进程。
- 菜单文案三句提为 `TrayLabel*` 共用字段（Win32 与 NativeMenu 两路径引用同一份，CJK 硬编码锁净 0；失败原因文本改 ASCII）。`_probe-cjk-hardcode-scan` 复跑 **PASS=14 FAIL=0**。
- `create=failed` 行内联 `IsVisible=False`：图标定义上不可见，同时让门禁 ⑦ 的「IsVisible=False」断言与运行上下文无关。
- 门禁 85 ④ 增补**契约第三态**判读（判据形态收紧，不是放宽）：关窗退出时若 tray.log 带 `create=failed` ⇒ PASS（托盘不可用 ⇒ 真退出合法）；退出但 `create=ok` ⇒ 仍 FAIL（拦截链路断了，旧语义保留）。门禁头部本就写着「三态判读」，此前只有两态有判据。

**实机验证（开发件 `src/FfmpegGui/bin/Release/net11.0/win-x64/FfmpegGui.exe` + 出货包，提权上下文）**

- 启动：tray.log `create=failed IsVisible=False reason=Shell_NotifyIcon(NIM_ADD) denied (err=5) ... => real exit`（诚实失败，不再自报成功）。
- 关窗（WM_CLOSE）：`window closing ⇒ real exit (closeToTray=True trayAvailable=False)` → `exit requested` → **进程退干净**，黑洞消除。日志在 `tests/output/_tmp/tray-debug/run3..run5/`。
- 正常上下文（用户双击，medium-IL）：机制上 NIM_ADD 将成功 ⇒ 图标应出现（explorer 代启探针已证 shell 接受正常 token 的 NIM_ADD；app 级最终确认待维护者双击复验）。**托盘退出菜单 / 左键恢复窗口**两条链路未做程序化点击实测（点击属交互面）。

**GainMap 批次 E（审阅面修复，同档随附）**

- 方向位（审阅面 1）：ISO flags bit2（backwardDirection）置位时**以标志为准**——旧写法无条件用 headroom 覆写 `BaseRenditionIsHdr`，与 `ParseIso21496` 的 bit2 语义自相矛盾（bit2=1 而 headroom 读数相反时，显式标志被静默翻掉）；未置位沿用 headroom 推断（libavif 兼容）。ISO `min_version>0` 此前**静默降级 SDR**，现经 `IsoMinVersionSkipped` 透传点名。
- 承载格式单一真值（审阅面 2 M2）：`GainMapEncoder.FormatCarriesGainMap`——分派/契约拒绝/规划表三处各写一份字面量表已漂移（jpegli 在规划表声称支持而分派不认），收敛后分派与拒绝判据一律读它（jpegli 在 CLI 解析期已归一 jpg，列入是表意收敛）。
- 增益图产物不拷源 XMP（审阅面 2 M1）：`ExifToolService` 新增 `excludeGainMapXmp`——编码器自写载体（ISO APP2 / hdrgm XMP / both）才是权威，拷入源 XMP 会与双语义打架。
- 预览失真（审阅面 2 M3）：avif+gainmap 的 `--dry-run` 此前打印普通 avif ffmpeg 命令（与实际执行的 tmap 出口失真），现点名纯托管 tmap 管线。
- 判据（本批复跑读数）：`verify-gainmap-isobmff` §3h（bit2 字节手术 + 原件负控，+12 条）总 **119/0**；`verify-gainmap-engine` §14（14a 预览诚实性 / 14b routable+`-e Cjpegli` 真增益图 / 14c 动画回归对照）总 **220/0**。

**出包与验收读数（beta12）**

- 版本位 `1.6.0-beta10 → 1.6.0-beta12`（beta11 已有归档与账本条目，按 §8 重出不复用版本号）；release 提交与 annotated tag `1.6.0BETA12` 随本档落地（§8.1：tag=可重现出包点，包内 `ProductVersion` 锚定 release 提交哈希）。⚠ 更正条目：`4044f76` 提交信息声称「标签 1.6.0BETA11 → bb04bba」，实测本地与远端（`git ls-remote`）**均无 1.6.0BETA11 tag**——该声明与现实不符，在此立此存照。
- `pack.ps1 -Mode all`：双包落盘 `publish/FFmpegPictureUI-v1.6.0-beta12-x64.7z`（11,420,703 B）与 `-x64-full.7z`（55,856,762 B）。
- 第 93 条 `verify-release-package`（PKG_VER=1.6.0-beta12）：**PASS=16 FAIL=0**（归档 582 文件与磁盘目录同数、14 必需项齐备、五工具同指纹、包内 exe `ProductVersion=1.6.0-beta12+ff2dbfd`、sha16 `2B4D42B03A50EEF6`）。
- 第 85 条 `verify-package-gui-starts`（PKG_VER=1.6.0-beta12）：**PASS=6 FAIL=1**——唯一红是 ⑥（提权上下文 shell 拒绝 NIM_ADD，真读数）；④（第三态）/⑦ 两条全 PASS。
- 旧包清理（§1「出包只留最新一档」）：删 `publish/FFmpegPictureUI-v1.6.0-beta11-x64{,-full}.7z` 与 `publish/build/FFmpegPictureUI-v1.6.0-beta11-x64{,-full}/`，删前扫描 732 项 **0 reparse point**，删后 `Test-Path` 全 False；`publish/PLAN` 与 beta12 双包保留。
- **提交后重出读数（2026-11-04 同日，§8 release 提交/tag 落地后按「tag=可重现出包点」重打）**：5 提交落地——`82976cf`（批次 E）→ `e592227`（TG 贴纸）→ `ef898e9`（托盘）→ `14c3482`（本账本）→ `54c31c0`（release），tag `1.6.0BETA12` 锚 `54c31c0`；包内 exe `ProductVersion=1.6.0-beta12+54c31c0c9287cb678ea88a4fb06609559b22d9da`（锚 release 提交，取代 ff2dbfd）；双包 11,423,133 B / 55,859,128 B，sha16：app `D8E3276728E88C79` / full `38E52D2F528ACB35` / 包内 exe `EA8569DD5D8D3FD5`；门禁 93 复跑 **16/0**、门禁 85 复跑 **6/1**（唯一红 ⑥=提权拒绝，真读数）；包内 exe 冒烟：anim_gif → webm 512×384 / 10fps / 1.000s / 94,462 B（exit=0）。上一条晨间读数（ff2dbfd 锚、sha16 `2B4D42B03A50EEF6`）按时间点保留，已被本次重出取代。

**门禁影响（如实）**

- 第 85 条 ⑥（要求 `create=ok`）在**提权整轮**会转红——这是真读数：提权上下文 shell 确实拒绝托盘注册，⑥ 此前的绿是 Avalonia 谎报；**正常终端跑该门禁**（medium-IL）⑥ 预期转绿、④⑦ 两种上下文都绿。
- 已知后续项（分析器级，不影响功能）：`Win32TrayIcon.cs` 两条告警——CA1416（`SetApartmentState` 平台守卫，调用点已被 `OperatingSystem.IsWindows()` 包住）与 IL3002（`Marshal.GetHINSTANCE` 单文件返回 -1；窗口类注册不解引用该值，功能已由包体门禁实测）。
- 本批只跑相关链路（Release 构建 + CJK 扫描 + 门禁 85 ×2 + 验包 + 端到端读数），整轮 94 条未跑（§4「改动只跑所在链路」；全轮须正常终端会话）。

### v1.6.0-beta11 (2026-11-03) — 动图输出新增「Telegram Sticker (WEBM)」：WebM/VP9 + alpha、长边 512、≤3s/≤30fps/无音轨、256KB 体积闭环

> 本档包含下方「v1.6.0-beta11 开发线（2026-11-02）」批次的全部内容。本批另含 TG 视频贴纸与两项门禁维护；
> 实机读数与产物见 `tests/output/tgsticker-a5a07cdd/`。

**新增：Telegram 视频贴纸输出（动图格式下拉第 6 项 / CLI `--format webm`）**

- UI：动图格式下拉新增 `Telegram Sticker (WEBM)`（ASCII 显示名 —— CJK 硬编码锁余量 0），`NormalizeFormat` → `webm`，输出扩展名直通 `.webm`。
- 命令构建（`FfmpegCommandBuilder` `case "webm"`）：强制 `-c:v libvpx-vp9`（CLI 无 `--encoder` 时 options.Encoder 为空 ⇒ 不发 `-c:v`，而 webm muxer 默认选 **vp8**，必须补）；`-b:v 0 -crf`（CQ 恒定质量；质量轴 52 ⇒ crf 30 = 官方样例档）；`-an` 无音轨（Matroska 容器装得下音频，视频输入的默认选流会带上）；长边**恰 512**、另一边偶数且 ≤512（允许上采样，`scale='if(gt(iw,ih),512,-2)':…`）；`-t` 钳 ≤3s（未设时默认 3s）；fps 显式值钳 30、未设时用 `fps='min(30,source_fps)'` 表达式钳源帧率（随包 ffmpeg 实测支持）；多帧判据纳入 webm（防 `-frames:v 1` 把动图截成单帧）。
- 透明通道：GIF pal8 → `rgba` → `yuva420p` 前置链；所有探测到 alpha 的输入显式 `-pix_fmt yuva420p`（8-bit auto 档不发通用 `-pix_fmt`，编码器自协商会静默丢 alpha）；**alphamerge 通路不含 webm**（底图恒含 512 缩放 ⇒ 与原尺寸 alpha 源尺寸错配 = EINVAL，实测三例 `-22` 零产物后才定此口径）。
- 色彩范围：出口恒 `tv`（swscale 对 RGB 源默认按 limited 计算；发 pc 会把 limited 摆进 full 栅格）。显式 `--color-range pc` 出声拒绝。往返 PSNR 实测 y=**46.67** / avg=**33.62 dB**（未洗白，与 webp 同族错标区的 28–32 dB 可区分）。
- **256KB 体积闭环**（`QueueProcessor.EnsureTelegramStickerBudgetAsync`）：编码后查产物大小，超预算升 CRF 重编码（≤3 次、逐档出声）；仍超则响亮警告并保留最小产物（不静默降级）。调度点在 `colorPostStepsDone` 窗口内、重编码走 `FfmpegRunner` 保心跳。
- 策略登记：`FormatCapabilitiesService`（质量可用 / 色度·位深·无损·ICC 不可用）、`EncoderDetectionService` 编码器/muxer/默认编码器三表、`ColorTransformPlan.Caps["webm"]`（无色彩通路，同 gif 口径）+ `CodecLoss.Lossy`、`ExitWritesIccFor`（webm=false，muxer 不写 ICC）；**不进** `IsEngineEncodable`（动画本就走 legacy，显式 engine 仍硬失败 90）。

**实机验证（随包 ffmpeg，`tests/output/tgsticker-a5a07cdd/`）**

- 7 组真机转换全部 exit=0：256×192/10fps GIF → vp9 512×384、10 帧保留、1.000s、无音轨、94 KB；60fps/12s/1024×768 噪声源 → **30/1 fps**、**3.000s**、长边 512，体积闭环 8.86MB→crf24→6.93MB→crf32→4.21MB→crf40→1.68MB（仍超 ⇒ 响亮警告，极限噪声件）；真透明 APNG → `alpha_mode=1`，libvpx 解码 alpha **0..255**、不透明源 255..255；`--color-range pc` → 出声拒绝并恒 tv；`--animation-fps 60` → 钳 30 并出声。
- ⚠ 原生 vp9 解码器读不出 BlockAdditional alpha（ffmpeg 已知限制，仅 libvpx 解码器读）⇒ app 内预览/缩略图看 webm 贴纸会不透明；文件本身正确（`alpha_mode=1` + alpha 流，Telegram/libvpx 系解码端透明正常）。属平台属性，若需 app 内预览透明须另接 libvpx 解码（独立一批）。

**门禁维护（同批）**

- `_lib-matrix.ps1`：4 处 `FfmpegCommandBuilder` 行号钉因 `case "webm"` 插入整体下移 +85（1071→1156 / 1083→1168 / 1115→1200 / 2478→2563），按仓规同批重钉并登记演进；`_probe-matrix-structure` 复跑 8/0（MATRIX RESULT 38/0，变异对照仍有牙）。
- `_probe-cjk-hardcode-scan.ps1`：判据桶基线 922→923（+1 归因 = 工作树内**先于本批**的并发在制品一行；本批新增字面量全 ASCII、新增注释为整行 `//`，净贡献 0）。复跑 PASS=14/0。
- 覆盖边界（如实）：整轮 94 条**未跑**（本档只跑相关链路：Release 构建 + 上述两个文本探针 + 7 组真机转换）；UI 下拉未做 GUI 级点击实测（无头 CLI 覆盖不到 Avalonia 界面；下拉项与映射已进二进制，UTF-16 检得 `Telegram Sticker (WEBM)`）。

### v1.6.0-beta11 开发线（2026-11-02，`753cb33`）— 门禁 87→94、托盘常驻/关窗退出修复、UI 执行面切拆分件、白点出口顶码归一、视图扩展名统一 `.xaml`

> 本节是 beta10 重出之后、下一档发布之前的开发批次合计（`31498ea` → `f778280` → `753cb33`）。
> 各项读数的完整账目见 `docs/HANDOVER.md` 与 `docs/review-2026-10-31/`。

- **门禁清单 87→94**：6 支清单外脚本接线为受管门禁（`run-color-tests` / `run-quality-tests` / `run-thread-tests` / `verify-color-matrix-full` / `verify-oracle-matrix` / `verify-release-package`），新增第 94 条 `_probe-host-temp-sites`（宿主 TEMP 站点 39 站点/7 文件冻结锁），`_accept-ui-split` / `_gen-ui-split` 落 ⑪-d 豁免表（CoveredBy 必须全为受管门禁）。
- **UI 执行面迁移完成**：5 条 UI 门禁的执行体从单体 `UiTestHost.exe` 切到拆分件，条数锁全部收紧为精确等值（`verify-ui-host` 合计锁 430 = 75+53+89+141+72；`ui-sweep` J=98；`ui-strategy-map` K=27；`ui-param-defects` L=43+9；`verify-cli-strict` 87 = 60+15+12）。
- **托盘 / 关窗契约修复**：托盘图标随启动即常驻（跟 `CloseToTray`，默认开）；仅「设置要托盘 且 托盘真可用」才拦关窗，否则关窗即真退出（不再藏不可见进程）；退出唯一实现 `App.ExitApp()`；托盘失败一律落 `tray.log`。
- **白点出口顶码归一（S8）**：`31498ea` 按实测 65283 归一，修掉「色彩管理出口白点被系统性压低 1 LSB」，并登记第 86/87 条门禁。
- **视图扩展名统一 `.xaml`**：8 对 `.axaml`→`.xaml` 改名（现 `git ls-files 'src/**/*.xaml'` = 7、`.axaml` = 0）；Avalonia 隐式 glob 只收 `.axaml` ⇒ `.xaml` 仅作资源，`MainWindow`/`ProgressWindow` 靠手写 `InitializeComponent()`。
- **出包链补强**：`verify-release-package` 新增解包目录残留自动清理（2026-11-01 外部实例写入 `debug.log`+`settings.json.bak` 曾致 584 vs 582 对账假红）。
- **HEIC 增益图 grid 分块 + idat 承载（2026-11-02，实机报障修复）**：真实 iPhone HDR HEIC 的增益图以 `grid` 派生项分块承载、`tmap`/`grid` 载荷在 `meta/idat`（`iloc construction_method=1`）——旧探针两处都不认 ⇒ 整条增益图解码 fail-closed、HDR 层静默丢失。修复：`IsoBmffGainMapProbe` 支持 method=0/1 切片、tmap 的 dimg 目标可为 `grid`（逐瓦片切出 + 各瓦片 `hvcC`→Annex-B）；`GainMapDecoder` 逐瓦片解码后按 raster 拼接（日志「分块增益图拼接完成」）；降级 WARN 带上 FailReason。判据 = `verify-gainmap-isobmff` §1d（12 条，含 grid version 负控与端到端拼接点名；变异实测 PASS=84 FAIL=8），总断言 80→92。实机验证：4320x5760 源件解出线性 HDR（maxLinear 1.97，cap 4.43，over1 18.96M/74.65M），jpg 出口完成 1 项 失败 0 项。
- **HEIC clean aperture（clap）裁切进入几何口径（2026-11-02，同族修复）**：`ImageGeometry.BuildProbeArguments` 补 `-show_entries stream_side_data`（缺这条则 ffprobe 恒只报 coded 尺寸，后续全做完仍算成 64x64）；新增 `ReadFrameCropping` 只认 `streams[0].side_data_list` 里 `side_data_type` 含 `Frame Cropping` 的那条（与 ICC Profile 同层，逐条扫键名会读到无关数字）；裁切在旋转**之前**扣减、量由 `DisplaySizeWithCropAsync` 单点透传；分块源（`tiles>1`）返回组尺寸且裁切量置 0（组级 clap 语义未实测，只点名不扣减）。`GainMapDecoder` 的尺寸对账随后只在「容器声明了裁切」时才允许改写，未声明而像素数不符 ⇒ 具名 fail-closed，不再靠 `len/12` 反推行跳步。判据 = `verify-gainmap-isobmff` §1e（15 条，含容器字节变异负控），本条与之同批把总断言 92→107；实测 16x16 裁切件从「判像素不完整 ⇒ 返回 null ⇒ 静默退回 SDR」变为按 16x16 解码。
- **第三方 GainMap 语料进判据（2026-11-02，第 13 条门禁 §13，16 条断言）**：ISO 21496-1 APP2 支路此前只有自家产物覆盖。三件第三方实拍件落 `tests/output/corpus/gainmap-iso21496/`（`DSC00037.jpg` / `DSC01058.jpg` / `seine_sdr_gainmap_srgb.jpg`，`sha256[:16]` 逐一钉死；整树 gitignore ⇒ 永不随仓分发，故写成 fail-closed 前提断言 + 缺失时打印 `Invoke-WebRequest` 取回命令）。覆盖两个合成夹具造不出的形态：**负 min**（`min=-0.005`，切 0 后报 `切割 (333451 B)`）与**剂量分叉**（`maxLinear=10.1899` > 1.5×4.1263 且 cap 更大）；`seine` 作为 hdrgm-XMP **负控**（不得被认成「元数据来源: ISO 21496-1 APP2」）。整脚本 `PASS=199 FAIL=0`。
- **尺寸对账裁决抽纯函数 + 调用点接线（2026-11-02）**：`GainMapDecoder` 的底图尺寸裁决抽成 `internal static BaseSizeVerdict ReconcileBaseSize(...)`，探针 `gainmap-stats` 加 `--size-recon` 臂（6→16）；关键是**同时**钉调用点（`verify-gainmap-isobmff` §1f-b）——变异实测「把纯函数从调用点摘掉」⇒ 单条红（`PASS=114 FAIL=1`），证明纯函数臂全绿不等于接线正确。
- **取向探针 ffprobe 参数单一真值（2026-11-02）**：`Coded()` / `Rotation()` 原各写一份 ffprobe 串且缺 `stream_side_data` ⇒ 产品侧补上容器级 clap 后这一臂看不到裁切。改走 `ImageGeometry.BuildProbeArguments`（**参数同源、解析自写**，不把产品解析器当对照臂用），并加「参数三要素文本锁」+「同一份 JSON 上两把尺对账」两条断言；`orientation` 登记 19→21、`$regSum` 867→869。实测 `orientation` 17/0、`verify-geometry-orientation` 31/0、`verify-probe-mirror-parity` 87/0；变异 ⇒ 16/1。
- **`colorRange` 缓存回拷补齐（2026-11-02）**：`FfmpegCommandBuilder.cs:1687`（当时 `:1664`） 无条件回拷 `meta.colorRange`（此前只补了 `pixFmt`）。判据 = `verify-color-token-normalize` F 段 R0–R6（10 条，实测 43/0；变异 38/5）。**同时更正旧结论**：`MapPixFmt` 取用户值、从不读探测 ⇒ 旧记「命中缓存的路径上 8-bit 尺取错」是推断，漏拷的真实后果只有三处意图死支，像素与 tag 自洽。
- **整轮负控臂接线（2026-11-02）**：5 条 UI 门禁此前在整轮里只有正向臂（负控块包在 `if ($SelfCheck)` 里而 runner 不传该开关）。`$scriptArgs` 现逐条传 `-SelfCheck`（**零门禁改码**），代价实测 139.4 → 285.4 s（+146.0 s）；五条负控臂全部按契约转红。防复发靠新增的**第 ⑱ 形态针**（`$scriptArgs` 条目数 ==6 / 表内 `-SelfCheck` 字面量 ==5 / 5 键逐一在位）——删掉任一行整轮当场红。
- **WebP 出口色彩范围口径纠正 + JPEG 显式 limited 放行（2026-11-03，批次 D 续）**：上一条的 `colorRange`
  回拷让 webp 出口的 auto 档从「不发范围参数」变成 `-color_range pc`（跟随 rgb48 源的 pc），而 WebP 容器
  **写不进范围标记**——ffprobe 读那份产物仍报 `color_range=tv`，解码端只能按 limited 解释 ⇒ 存储按 pc 摆、
  解读按 limited 拉 = 像素错位。同一源三档实测（512×384 左上 1px，读数用**随包 ffmpeg** `crop=1:1:0:0` 取；源 `a2_srgb_p3.png` 左上 = `116,20,244`）：
不发 ⇒ `116,16,237`（对源 PSNR **31.88 dB**）；发 `tv` ⇒ 逐像素等价（31.88 dB）；发 `pc` ⇒ `104,9,240`
（**28.22 dB**，丢 **3.66 dB**）。批量量测脚本与原始日志见 `tests/output/_tmp/corpus-1102/measure_webp_range.log`。
  修法 = webp 出口恒 `tv`（用户显式 `--color-range pc` 也不发：容器无法告知解码端，出口语义由后置 ICCP
  块精确描述）；旧代码那条「webp 且 tv ⇒ 防御性回退 pc」方向相反，已删。
  **同批修两条本批自主引入的回归**：①收窄该分支时丢了 jpg/jpeg 的保护——`mjpeg` 对 limited YUV 直接
  `Non full-range YUV is non-standard` 而 **exit=1 零产物**；②初版处置「对 `(jpg|jpeg) + outRange=tv` 一律
  追加 `-strict unofficial`」被审阅实测推翻——`ResolveOutputColorRange` 的 auto 档跟随输入推断，**默认
  参数下** webp/avif/视频帧 → jpg 全部落进 limited 存储，而 **JPEG 没有任何范围载体**（marker 实测只有
  COM/DQT/DHT/SOF0/SOS），libjpeg/WIC/浏览器按满量程直取 ⇒ 发灰（webp(tv)→jpg 默认参数：PIL 对源
  **45.16 → 25.67 dB**）。**最终口径**：**auto 档压回 pc**（HEAD 语义，yuvj 满量程 = JPEG 事实标准；
  旧记「jpg 三档同值 `118,17,243`」**作废**）；**显式 `--color-range tv` 才放行**（产物真写 limited
  `pix_fmt=yuv420p` / `ffprobe color_range=tv` / 读回 `120,16,245`）并**出声播报**（libjpeg/WIC 会发灰）；
  webp 出口显式 pc 被压成 tv 同样播报。
  判据 = `verify-color-token-normalize` G 段 R7/R7b/R7b'/R8-PSNR（含像素侧负控：pc 确实改变读回像素
  ⇒ 不是空跑；PSNR 由门禁自己用 ffmpeg `psnr` 滤镜现算并打印）+ H 段 R9a–R9f（零产物负控 + 放行
  必须出声）+ I 段 R10a–R10d（auto 压回 pc：命令行/载体/像素三层 + 重标尺负控），整脚本
  **58→64/0**；`verify-decision-delivery` ⑨ 另加整图 PSNR 兜底 **94/0**。

**版本轨迹补记（更正条目——beta10 重出 #2/#3/#4 当时未记入本日志，按「不回改旧条目」规矩补记于此）**：
v1.6.0-beta10 同一版本位共五次成包——首发 `0640fb5`（10-28）→ 重出 #1 `9ea68f3`（同日：版本位从 beta11 拉回 beta10，`1.6.0BETA11` tag 删除）→ 重出 #2 `af8ae9b`、#3 `775d210`（10-29）→ 第四次重指：`1.6.0BETA10` tag 于 10-30 移到 `5fd3996`（含 `bb9a809` 随包工具换源与 JXR 输出格式下拉修复），无 release 提交。publish/ 现仅存此档两包（app 11,430,807 B / full 55,853,619 B，2026-11-02 核对）。

### v1.6.0-beta10 (2026-10-28 **重出**) — 出货包的 GUI 起不来修复（AOT 产物保住 Avalonia 编译 XAML 载荷）+ GainMap 出口两条静默降级修复 + 新增第 85 条「包内 exe 必须开窗口」

> ⚠ 合并说明：GUI 打不开的修复**属于 v1.6.0-beta10 的重出**，不是新版本。本节「验证」段与下面 GainMap 段的读数是
> **第一次**出的 beta10（`0640fb5`，包内 exe 打不开）；本次重出重新生成两档归档，新的出包读数追加在本节末尾。

> **这是修一个"全绿却打不开"的缺陷**。v1.6.0-beta10 出包时 `verify-release-package` 16/0、L3 五套件
> 17/0·100/0·28/0·24/0·19/0 全绿，而双击包内 `FfmpegGui.exe` 一键都起不来——事件日志里
> 0xc0000409 三次（维护者两次 + 复现一次），异常文本
> `Avalonia.Markup.Xaml.XamlLoadException: No precompiled XAML found for FfmpegGui.App`，位置在 `App.Initialize()`。
> ⚠ 归属：**beta9 的包就是这样**（beta8 的包内件有载荷、能起）；根因是 .NET 11 SDK 在 10-24 从
> `11.0.0-rc.1.26425.128` 升到 `11.0.0-rc.2.26504.105`（三份包内 exe 各自内嵌的运行时版本串实测，不是靠安装时间猜），
> 新链路下 `dotnet publish -p:PublishAot=true` 会**自己重编一次**，而那次重编的产物里没有 Avalonia 资源表。

**🟢 修：pack 侧改成"先 build、再 publish `-p:NoBuild=true`"**

- 让 ILC 直接吃普通构建产物（带 `!AvaloniaResources` 的那份），不在发布里重编。
- 单变量实测（同一份源码）：去掉 `PublishSingleFile`/自解压 ⇒ 仍无载荷；`TrimMode=partial` ⇒ 仍无载荷；
  把 ILC/运行时钉到 rc.1 ⇒ 仍无载荷（且那次"发布"只花 58 秒，属性多半没生效，如实记为未证）；
  **build + NoBuild ⇒ 23,923,712 B、载荷在位、`XamlIlPopulate` 命中 2 次、GUI 存活 15 s 且 `MainWindowHandle` 非 0**。
- 代价如实登记：包内 exe 由 15.7 MB 涨回 23.9 MB（rc.1 时代 beta8 是 23.7 MB），归档随之变大。

**🟢 判据补漏：第 85 条 `verify-package-gui-starts.ps1`**

- 全仓此前**没有一条**门禁把包内 exe 当"要开窗口的程序"起过：L3 一律 `--headless`，而 headless 不碰 Skia/XAML
  ⇒ 84 条全绿与"GUI 一键都打不开"同时成立。这条把"不带 `--headless` 起进程 ⇒ 必须活过观察窗"变成判据。
- 两档被测照其余 L3 同一约定（默认 Release 产物 ⇒ 每轮跑；`$env:PKG_VER` ⇒ 打出货包；两档都缺即 `exit 2`，不回退 Debug）。
- 自带**负控**：同一份 exe 以 `--headless -i <不存在的输入>` 起 ⇒ 必然很快退出 ⇒ 若"存活"那把尺此时还报存活，本条判红
  （证尺子是活的，不是恒绿）。窗口句柄判据在无交互桌面时只 **WARN 不判红**，避免造出一台假红机器。
- 牙已实测：打在**第一次**出的 beta10 包（`0640fb5`）上 ⇒ `FAIL gui 存活… exit=0xC0000409` 并点名异常文本、负控 PASS、`PASS=1 FAIL=1`、exit 1。
- ⚠ 判据只读 `MainWindowHandle`，**绝不读 `MainWindowTitle`**：后者会向目标进程取文本，进程不响应时调用方直接挂死
  （本轮实测连挂两次，每次 60~180 秒）。
- 接线随批：`$scriptList` + 84 → **85**、`$expectedScriptCount`、三种散文形态各改（`script-list=85 条（受管基线 85）`、
  `shape-selfcheck=OK（17 针）`、`verify-ps-compat 13/0`）。

**🟢 GainMap 出口的两条静默降级修复（第一次出包的本体内容）**

> **验证（按模块跑，不起全量轮）**：本批 `src` 改动的绑定轮 = `tests/output/gates-round-20261028b.log`
> （**111/111**、49 min 50 s、`artifact-sha16: FfmpegGui.dll=A061CF3ADD2052BF`）——它验的是**版本位之前**的同一批源码字节。
> 版本位 `1.6.0-beta9 → beta10` 之后只重跑受影响模块（被测 `FfmpegGui.dll=2141C77632A51828`、`FfmpegGui.exe=1E1B4E597190E81E`）：
> `contract 160/0`、`gainmap-engine 185/0`、`probe-mirror-parity 87/0`、`gainmap-compose 85/0`、`gainmap-managed 49/0`
> （§8 `gmgamut` 33/0 在内）。出货包本体由 `verify-release-package` + L3 五套件负责：
> app 17 文件 / 9.1 MB + full 581 文件 / 51.7 MB；独立验包 **16/0**；L3 五套件 **17/0 · 100/0 · 28/0 · 24/0 · 19/0**
> （各首行 `SUBJ = v1.6.0-beta10 (L3 出货包)`，包内 exe `F5706887B8FB56FF`、`ProductVersion=1.6.0-beta10+0640fb5`）。
> 出货件上重打本批两条修复的像素复测：未标注件底图 **12/128/200 与 (19,59,180)**（修前 64/189/232）、
> ProPhoto 件 **14/146/210 与 (0,82,204)** 且日志点名「ProPhoto RGB → bt709」。附注标签 `1.6.0BETA10` → `0640fb5`。

**🟢 修复①：未标注素材进 GainMap 出口不再落「直解」兜底（底图被提亮）**

- 旧解码串只给 `zscale=t=linear:npl=…:r=pc:pin=…`，`tin`/`p` 让 zscale 自己去读**帧标签**。未标注素材（PNG 实测
  `rgb24(pc, gbr/unknown/unknown)`，无 cICP 也无 ICC）读不到传递特性 ⇒ `code 3074: no path between colorspaces`
  ⇒ 调用方（传统管线路与色彩引擎出口**两处都是**）落「直解」兜底，把**已经 gamma 化的值当线性**用 ⇒ 底图二次编码被提亮。
  产品级旧读数：纯色块 **13→64、128→189、200→232**；同一条命令旧串 `rc=127` 且写出 **0 字节**，新串 `rc=0` 出满帧。
- 现在 `p=` 与 `tin=` 由产品**显式钉进串**，zscale 真失败就响亮失败——「直解」兜底支删除（它产出的不是报错，是一张提亮的错图）。
- 源传递特性按**五级取数**：上游输入声明 ＞ 容器 CICP/EXIF ＞ 源 ICC 曲线吻合 CICP ＞ 源 ICC 托管 EOTF（纯托管曲线解码）
  ＞ 未标注 8-bit RGB 的 sRGB 惯例假定。每一档把**来源文本**写进日志，用户看得见「这条假定从哪儿来」。
- 声明或 CICP 为 `linear` 的输入（RAW 中间件、Ultra HDR 解码出的 PFM）登记 `AlreadyLinear`，**逐字节沿用旧行为**。

**🟢 修复②：底图原色不再拿「近似到 bt709」的 token 冒充源的真实原色**

- Adobe RGB / ColorMatch / ProPhoto 没有 CICP 命名 ⇒ 探测侧旧写法统一写 `colorPrimaries=bt709`，靠「出口携带源 ICC」兜住；
  而 **GainMap 底图不携带源 ICC** ⇒ 矩阵求成 `bt709 → bt709` 恒等 ⇒ **只改标签、不改像素**。
  现新增 `primariesApproximated` 登记位，求矩阵走三级：ICC 度量出的**具名空间** ＞ CICP token ＞ 同空间恒等
  ⇒ ProPhoto 源真的做 ProPhoto→sRGB 矩阵（实测偏离恒等 1.0344）；有 CICP 命名的素材**逐字节行为不变**。
- 告警的两个方向一起纠正：旧条件只在「底图更宽」分支打（默认 `srgb` 档上的真危险完全静默），又把「同空间恒等」这种
  良性报成色偏风险。现在两侧同口径，求不出矩阵时点名「未能求出…矩阵」，恒等另打一条「源已在 … 内 ⇒ 恒等」。
- **三条路同一批收口**（传统队列 / 色彩引擎出口 / 两图合成）：解码分派与托管 EOTF 绑成一次调用
  （`DecodeArgsFor` / `DecodeToRgba`，分两步就有人漏第二步）；两图合成的 SDR 槽与 HDR 槽各自交出 token + 具名空间 + 近似位，
  HDR 解码串补上 `tin=`。

**🟢 判据（新 mode + 三处锁随批）**

- 新增 ServiceProbe 派发 mode `gmgamut`：运行时 **33/0**，由在册门禁 `verify-gainmap-managed.ps1` §8 执行——
  钉 `pass=33 fail=0` **并**逐臂点名四个落点（防「总数照涨而某一臂整段没跑」）。`verify-probe-mirror-parity`
  按**源文本调用位**登记 31（与运行时 33 是两把互补的尺，故意不对齐），登记表各值之和 818 → **849**、该门禁 **87/0**；
  `TestGroups.cs` 已并入 `ServiceProbe` 组 ⇒ `_probe-test-group-coverage` **37/0**。
- 夹具全部自造（四档纯色未标注 PNG + exiftool 附着 ProPhoto ICC），断言含：夹具判别力正控（PNG 必须命名不了 trc）、
  取值表正反控、两处文本锁（调用点不得直解码臂、仓里不得再有「尝试直接解码」）、zscale 像素与托管曲线**两套实现互测**、
  直解对照臂（不补 EOTF 差 0.2841）、端到端**开关分叉**（同一份像素：近似位在案 191→204，关掉即停在 191，Δ≥8）、
  良性恒等只许报恒等、谁都命名不了时必须点名「未能求出」。
- 三处结构锁随实况改：`_lib-matrix.ps1` 取证锚 `FfmpegCommandBuilder.cs:2400 → 2408`；
  `verify-ffmpeg-heartbeat.ps1` 的 `RunAsync` 调用点 **27 → 26**（少的正是被删掉的兜底支，四个预期心跳站点一个没动）；
  `_probe-cjk-hardcode-scan` UI 面棘轮第十七次 **904 → 913**（换回法单文件归因，其余六文件合计净零）。
- `verify-gainmap-engine.ps1` 的 ⑫ 由「六项 AND 成一条」改成**逐条报命中位**（通过条件一条没减没加）——
  一批作废轮里它就是靠手工翻日志才定位到负载红，这条改动让下次当场可归因。
- 第三方（libultrahdr）像素往返尺**不采**并登记理由：这两条臂都以 SDR 底图收口（headroom 1 ⇒ 零增益短路），
  盘上没有增益图 ⇒ 第三方读手只会报 `does not contain gainmap image`，没有往返可判；像素尺由上面的开关分叉承担，
  第三方**元数据**判据保持 24/0。

**⚠ 已知边界（如实登记，本批不扩）**：① 两图合成的 SDR 槽解码仍按「sRGB 编码值」契约（该白名单的既有注释自陈是惯例近似）；
② `primariesApproximated` 只覆盖 ICC 度量出的三支，非 ICC 的未知原色仍走「求不出矩阵 ⇒ 点名」；
③ RAW→GainMap 的 `AlreadyLinear` 由输入声明驱动，`PeakNits` 仍取 SDR 白点（与改动前逐字一致）。

完整取证、机械层表格与整轮绑定见 `docs/IMPLEMENT_PLAN_2026-10-11.md` §57。

**🟢 重出读数（2026-10-28，同一版本号不升版）**

- 旧归档清场：beta7–beta11 共 10 个 `.7z` + 8 个解包目录（实测 **1.7 GB**）先挪进 `publish/_void-20261028/`，
  **维护者当场把处置否成"删"**（原话「应该删掉旧版本的包，只留新包」）⇒ 已连解包目录一起删除，
  `publish/` 现在只剩本版的两档。删前扫 reparse point：2936 项里 **0 个**（`pack.ps1` 往 full 包里放 PLAN 是实拷贝，
  不是 junction）⇒ 递归删不会伤到 `publish/PLAN`。这条已写进本仓 `AGENTS.md` §1：**出包只留最新一档，旧包直接删**——
  证据留在日志与哈希里，不留在包上。
- `pack.ps1 -Mode all` 从 `9ea68f3` 重出两档 ⇒ `PACK-EXIT=0 @17:24:12`。两档包内 exe 均 **23,923,712 B**、
  `!AvaloniaResources` 命中 4、`XamlIlPopulate` 命中 2、`/Resources/icon_raw.png` 在位（缺陷件这三项是 0/0/0）；
  `ProductVersion=1.6.0-beta10+9ea68f3e93a0efaa7d31f62eb0ca20d98f215fb3`；包内 exe sha256[:16]
  app `FCA47FD4EE4ECE30` / full `6871E4E3498EDDD7`（两次 publish 相隔约 3 分钟，差在 PE `TimeDateStamp`，不是内容差）。
- **验证只跑了第 85 条**（维护者当场口径：没有要求不许跑全量，改了哪里就跑哪里）：
  `gui-starts: PASS=4 FAIL=0`、16.9 s、首行 `SUBJ(被测) = v1.6.0-beta10 (L3 出货包)`、`MainWindowHandle=0x518F2`、
  收尾判到「窗口已隐藏到托盘（本产品的关窗契约）」、负控 `exit=0x00000002` ⇒
  日志 `tests/output/gui-starts-beta10-reissue.log`（经运行器 `-Scripts` 子集 1/85 ⇒ **不构成基线**，
  `script-list=85 条（受管基线 85）`、`shape-selfcheck=OK（17 针）`）。
- ⚠ `verify-release-package`、L3 五套件、以及上面那段"出货件像素复测"**没有在重出的包上跑过**：那三档读数属于
  第一次出的 beta10（`0640fb5`）与已作废的 beta11 包。本件的交付证据 = 上一条那一条门禁 + 字节级载荷读数。
- 归因更正：把这一批打成 **beta11 并另打标签**是我自己的擅自决定（依据是我的一条旧推断，不是维护者的要求）；
  维护者要的是**重出 beta10**。`1.6.0BETA11` 已删，附注 `1.6.0BETA10` 现指 **`9ea68f3`**（旧标签对象 `85cacd47…`、
  被删对象 `c428e696…` 都能用 `git update-ref refs/tags/<名> <对象sha>` 原样挂回）。**未 push**。

---

### v1.6.0-beta9 (2026-10-26) — DNG 读路径改走 Adobe DNG SDK + 两图 GainMap 合成 + JPG/WebP 改按 BT.601 + AVIF 出口 ICC 诚实性收口

> **谱系**：`6fc9719`（DNG/ACR 路线 + 第 79 条门禁，12 文件 +721/−34）、`0b07b1c`（两图 GainMap 合成收口 +
> JPG/WebP 按 BT.601（#84）+ 实机三缺陷（#81–#83），35 文件 +3,310/−109），加本批**工作树 33 文件**
> （+1,986/−265）。受管门禁 **78 → 84** 条，加 27 个探针 mode ⇒ 整轮 **111** 条。
> 整轮 `tests/output/gates-round-20261026f.log`：**111/111「运行器汇总：全部通过」**
> （16:31:30 → 17:26:49，55 min 19 s；`artifact-sha16: FfmpegGui.dll=DC9587599E8D3DC9`、
> `FfmpegGui.exe=D4FAD60A006DCA6F`、`ServiceProbe.exe=0B2B8F6E542C9A2E`、
> `runner-self-sha256=68B63CA442962086`）。出包 app + full（581 文件 / 51.7 MB 归档，包内 exe
> `E53F7D391382D33B`）；独立验包 `verify-release-package` **16/0**；L3 五套件
> **17/0 · 100/0 · 28/0 · 19/0 · 19/0**；附注标签 `1.6.0BETA9` → `6d7a418`（= 包内 `ProductVersion` 里那颗）。
> ⚠ 同日的 `full-round-20261026e.log`（wiring 60/56 等成片红）**作废**：那次临时启动器漏了
> `TMP/TEMP/TMPDIR` 重定向 ⇒ 产品写 `%TEMP%\cms_*.rgb48` 被沙箱拒（`exit -13`）的环境假红——
> **同一份被测件**在 20261026d 轮 wiring 是 153/0。取证见账本 `docs/IMPLEMENT_PLAN_2026-10-11.md` §51。

**🟢 DNG 输入改走 Adobe DNG SDK（ACR 路线）**

- `dngtool` 新增 `-rd` / `-rdp [-rdspace srgb|p3|rec2020]`：`-rdp` 用 SDK 的 `dng_render` 施加白平衡与相机
  profile（identity tone curve），**OpcodeList1/2/3 全部执行**（旧 LibRaw 臂一张都不执行；实测同一件 DNG
  四角/中心 1.70 → 1.84）。
- 产品：`.dng` 输入自动走 ACR 路线；目标原色为 bt709 时渲 `srgb`，其余渲 `rec2020`，
  `ColorSourceDeclPrimaries` 与渲染空间**同源**。ARW/CR2/NEF… 仍走 LibRaw（**DNG SDK 只读 DNG**），日志点名。
- ⚠ 行为差异（仅 DNG 输入）：`-H` 高光 / `-q` 去马赛克质量 / `-W` 白平衡 / `-threads` **不生效**（逐项点名）；
  解码耗时约为 LibRaw 的 **2.2×**（24MP：5.1 s vs 2.3 s）。enhanced-image IFD 的 DNG 直接点名拒绝。
- 修：SDK 中间件 TIFF 不带 EXIF ⇒ `Make`/`Model` 纳入「从源 RAW 补回」白名单，避免 DNG→JPEG 丢厂/型号。
- 门禁：第 79 条 `verify-acr-route.ps1` 本批 **31/0 @163.2 s**（26/0 → 加 ⑫「LibRaw 臂必须真线性」28/0 →
  本批给 ⑦/⑧/⑨ 各加一条**下发点**日志断言 31/0：只验决策日志会漏「决策 ≠ 实际下发参数」的传参分叉）。

**🟢 LibRaw 解码臂的中间件改成真线性**

- 产品把非 DNG RAW 的中间件声明为 `linear` 并喂 `zscale=tin=linear`，而 LibRaw 默认 `gamm={0.45,4.5}` 会让
  `write_ppm_tiff()` 先套一遍 dcraw 曲线 ⇒ **二次 gamma**（实测 ARW→PNG 中位 0.41 vs 参考 0.32，PSNR 21.5 dB）。
  现固定恒等 gamm（真线性 16-bit），`-o 0` 那条近似不变。
- 判据 = 第 79 条 ⑫：同一 DNG 的 `-d` 与 `-rd` 两臂中位比必须落在 **0.35~1.5**（修复前实测 2.42）。

**🟢 两图 GainMap 合成（SDR 底图 + HDR 参考）与元数据承载三态**

- `--compose-gainmap` 吃**成对**输入（SDR 底图 + HDR 参考），出 Ultra HDR JPEG（MPF + APP2）或 AVIF
  （`tmap` 派生项）；面板加「增益图元数据」三选与 JPEG/AVIF 各自的编码器大/小类。
- 新增 `--gainmap-metadata iso|xmp|both`：**默认 ISO 21496-1（APP2 / tmap）**；AVIF 的增益图只能由 tmap 承载
  ⇒ 固定 ISO，显式 `xmp` 在建队时**拒绝**（不静默改写）。
- `HDRCapacityMax = log2(peak/203)` 与 `GainMapMax` **实测解耦**（固定 peak=1000 时 2.30 vs 1.76）；
  单通道臂 `Channels=1` 证明开关不是死旋钮；AVIF 质量滑块真的改 CRF（`-q 99 ⇒ CRF 1` / `-q 30 ⇒ CRF 44`，
  产物 7541 B vs 3313 B）。底图保真：主 JPEG 解回 rgb24 对 SDR 夹具 **28.97 dB ≥26**，同法对无关同尺寸图仅 4.16 dB。
- 门禁：第 80 条 `verify-gainmap-compose.ps1` 本批 **85/0 @50.9 s**（四层判据 + 五条负控，全部零产物且点名）。

**🟢 JPG 与 WebP 的 YUV 矩阵改按 BT.601**

- `-colorspace bt709` 不只写标签——它**改 RGB→YUV 系数**，而 JPG 容器没有矩阵字段、libwebp 解码默认按
  BT.601 ⇒ 饱和红被解成 232/234。产品改为单一真值 `ColorSpaceRegistry.ContainerYuvMatrix()`（`bt470bg`），
  legacy 与引擎两条路同源。
- 门禁：第 84 条 `verify-jpg-webp-matrix.ps1` 本批 **30/0 @14.8 s**（8/16-bit 三原色块、命令行**末个**
  `-colorspace` 必须是 `bt470bg`、像素回读、AVIF 回归、JPG 仍带 ICC，另配「直编 bt709 ⇒ 红 ≤240」负控）。

**🟢 实机三缺陷 #81–#83（DNG 前置校验 / 显式 `-e` 兑现 / JXR(alpha)→AVIF 透明交付）**

- 非 RAW/DNG 输入 + `-f dng`：**统一前置拒绝**（旧行为按路由分叉成「点名拒绝」与 ffmpeg muxer `-22` 两种结果）。
  第 81 条 `verify-dng-nonraw-input.ps1` **30/0**（6 格负控同一句文案 + 零产物，并用 DNG→DNG 正控证明没误伤真 DNG）。
- 旁路对显式 `-e` 的兑现：JPG/JXL 按 `Options.EncoderBackend` **真分叉**（日志点名 + 产物哈希双判），JXR 目标
  固定 `JxrEncApp` 且覆盖警告**恰好出现一次**；跨族后端（`-f jpg -e Cjxl`）仍被兼容性守卫拒绝且零产物。
  第 82 条 `verify-jxr-backend-choice.ps1` **15/0**。
- JXR(alpha)→AVIF：ffmpeg 的 AVIF muxer 实测丢 alpha（即使显式 `-pix_fmt yuva420p` 也只剩单条 `av1/yuv420p` 流）
  ⇒ 源含 alpha 且目标 avif 时改走 `ffmpeg → RGBA PNG → avifenc`，写成标准 alpha 辅助流（8-bit→`yuv420p`+`gray`、
  16-bit→`yuv420p10le`+`gray10le`）。第 83 条 `verify-avif-alpha.ps1` **16/0**（含「ffmpeg 直编该 RGBA 只有 1 条流」分叉尺）。

**🟢 AVIF 静态出口写不进 ICC：把「假成功」改成诚实交付**

- 实测：ffmpeg 的 AVIF muxer 不写 ICC，exiftool 后置报「0 image files updated」而**退出码仍是 0** ⇒ 旧日志照打
  「ICC Profile 已恢复」，而产物 `avifdec --info` 报 `ICC Profile: Absent`。
- `PlanPolicy.ExitWritesIcc` 升级为计划层的**一等输入**，唯一真值 `ColorIntentFactory.ExitWritesIccFor(fmt)`；
  装配处与探针共用同一函数，而探针的**预期**另一侧独立推导（两侧同源就等于恒绿）。
- 四策略重排：源**可 CICP 命名** ⇒ 零改动携带、只以 nclx 描述；**不可命名**（ProPhoto/Adobe/自定义）⇒
  S2 携带**契约拒绝**（项级退出码 91、零产物、点名「出口不写 ICC」与「源无 CICP 名」两因），
  S1 推荐落「最宽可命名目标 BT.2020/SDR」并播报 `GamutClipped` + `NoIccCarrier` ⇒ AVIF 出口对 ProPhoto
  源从"拒绝"变"交付且言行一致"。
- `TransferCurve.TryClaimNamed`：标准 Display P3 ICC 的 TRC 是 parametric 曲线、量化后 `CicpToken=null`
  ⇒ 会被上面的 S2 拒绝误伤；现按 7 参数一致性（2e-4）+ 采样点 ToLinear（5e-4）认领成具名曲线
  （`carry-p3-avif` 从 0 产物变回 4755 B）。
- 判据：`verify-prophoto-faithful.ps1` §6 的 ⑥a–⑥f 六臂（nclx 可命名 / 日志不许谎报 / 产物本不该带 ICC /
  拒绝 + 零产物 + 点名两因 / 反真空：同法 carry→PNG 的 ICC 与源**逐字节**相同）。本批 **37/0 @45.9 s**。
- ⚠ 口径层级：`91` 是**项级**退出码（日志「失败 (退出码 91)」），headless 的**进程** rc 仍是 1 ⇒
  拿进程码去对 91 会误判"判据没牙"。

**🟢 bench 计时档自钉快核簇（只收口测量环境，阈值一条没动）**

- 症状：同一份被测件一天里既 37/0 又 30/7，bench 墙钟 64.8 s vs 121.3 s —— 本机 14 核 20 线程（6 P + 8 E），
  线程可被调度到 E 核 ⇒ 单核吞吐腰斩、绝对门槛按调度假红。b/c 两轮 `FfmpegGui.dll` 逐字相同就是天然对照臂。
- `BenchCorePin`：逐核实测分簇（最大相邻比 ≥1.25×）⇒ 混合架构钉快簇，**单簇机器不钉并在日志点名**；
  阶梯改按**有效核数**排（`Environment.ProcessorCount` 不随进程内改亲和性而变，实测钉 12 线程仍报 20 ⇒
  超订阅会毒后面的单核档：同掩码下 38.9 vs 29.0 MPix/s）；标定本身改**零分配**（第一版积下 ~2 MB gen0/LOH，
  6 MB rgb48 那档极差实测 25.5 ms → 1.9 ms）。另附一条**不参与判据**的负载读数行供红时归因。
- 本机读数：`bench-affinity=0xFFF 钉快核簇 12/20 线程（分档比 2.11~2.18×）`；整轮 `[bench] 37/0 @92.3 s`。
- ⚠ 仍开放：`8b sRGB→P3 ≥25` 这一档在有背景负载时读数分布 **17.8~29.4**，钉核后仍跨阈值 ⇒ 属判据设计面欠账
  （见账本 §50.5），本轮不靠调阈值解决。

**⚠ 界面文案与随包清单**

- 移除 4 处标题 emoji 前缀、删 3 个死 key、新增 12 条 key（中英成对）；新文案全部走 locales，无硬编码 CJK。
  UI 面棘轮按**换回法**归因后抬到 **901**（876→881(+5)→885(+4)→901(+16)，变异两臂：901⇒14/0、885⇒13/1）。
- `THIRD-PARTY-NOTICES` 与实包版本对齐写实：Avalonia 12.1.4、MicroCom.Runtime 0.11.6、
  Tmds.DBus.Protocol 0.94.1、libjxl 0.11.2、libavif 1.4.2（libaom 3.15.0）、jxrlib 微软 2013 参考实现。

**⚠ 合流偏差（2026-10-27）：标签不作废、包不重出；容器形状按"第三方读手实测"逐条处置**

- 出货包与附注标签 `1.6.0BETA9` 指向同一份代码（`6d7a418`）——这一条不变。与 `origin/main` 的合流
  落在标签**之后**，包不重打，所以下面三点是**已出货件的既成偏差**，在此点名而不是回改上面的读数：
  1. **JPEG 元数据三档下拉在包里只覆盖"两图合成"出口。** 授权在案的要求是"JPEG 可以下拉选
     ISO / XMP / 双写；AVIF 只支持 ISO"。AVIF 那一半在包里就是对的（`xmp` 直接失败并点名，不静默改承载）；
     但**单输入 Ultra HDR 出口没有旋钮**——`FfmpegOptions.JpegGainMapMetadata` 在 `6d7a418` 里 0 命中，
     `QueueProcessor` 的调用点不传该实参 ⇒ 那条路固定吃 API 兜底 `"both"`（两份都写）。
     合流把远端的**管道**补齐（模型属性 + CLI `--jpeg-gain-map-metadata` + UI 下拉 + 中英 locales），
     并把取值域收成单点真值 `GainMapEncoder.GainMapMetadataModes` / `GainMapMetadataDefault`（两条产品路默认一致）。
  2. **`xmp` 单承载的产物原本对参考读手不可读——已在合流后修掉（方案一），但不随本包出货。**
     参考实现 libultrahdr 只把**增益图（次图）**的 ISO/XMP 交给元数据解析器（`jpegr.cpp:1495-1500`），
     且它的 XMP 读手按**属性**取数（`jpegrutils.cpp:770-800`，写侧属性形式见 `:915-940`）；
     而 `6d7a418` 的形状把 hdrgm 写在**底图** ⇒ 第三方判据实测 `xmp+RGB`（无 ISO）产物被读手判
     `received no valid buffer to parse gainmap metadata`（`tests/output/gates-round-20261027e.log` 的 D5e FAIL）。
     ⇒ 这一条不是形状偏好之争，是"写出去的东西别人看不懂"。修法：写出器给**次图**补一份属性形式 hdrgm XMP，
     九项数值与底图那份同源于同一个 `FormatHdrgmNine()`（不留第二副本 ⇒ 两处声明不可能互相矛盾），
     MPF `Item:Length` 与底图 XMP 声明的次图长度同步改成**含这段 XMP 之后**的次图总长；
     底图那份**照旧保留**（自家解码器与 exiftool 读它，`#80` 的几何/通道成套判据正钉在底图那 5 个扩展字段上）。
     修后 D5e 直读通过（`Ultra HDR Image: Yes` 并读出 `maxContentBoost`）。⚠ 出货件里
     `--compose-gainmap --gainmap-metadata xmp` 那一档仍是读不到的版本（单输入路固定 `both`、ISO 在次图 ⇒ 本来就读得到）。
  3. **另两条形状主张没有随合流改变出货件，也未证伪。** `origin/main` 同批还要求"底图也插一根 ISO 21496-1
     版本裸桩"（P0-3）与"XMP 只许规范九项、五个扩展字段绝迹"（P0-5）。这两条出自 2026-10-20 批次
     （`docs/FIX_PLAN_2026-10-14.md:1119-1145`），当时写作"维护者裁决"，**该归因已于 2026-10-27 由维护者本人否认**
     （"你不要把其他 agent 的要求当做我的"）⇒ 不属授权在案的要求。"九项"对参考实现是**真读数**
     （`jpegrutils.cpp:452-474` 的常量确实只有九个），但那五个扩展字段会不会被真实读者拒绝，本机**没有可证的读者**
     ⇒ 属未决，不据此改产品。两者对应的判据已改为对本树形状同样有牙的等价判据（三档容器指纹 + 读尺活性反控 +
     规范九项逐项可读 + 扩展字段与第三方实测几何/通道成套），原主张以 `KNOWN` 行留在
     `tests/scripts/verify-gainmap-engine.ps1` / `verify-gainmap-thirdparty.ps1` 内点名待裁决，不写成"已通过"。
     读数：`verify-gainmap-engine` 合流前 `173/9` ⇒ **185/0**（整轮 `20261027f`，绑 `artifact-sha16: FfmpegGui.dll=6EC9ED243BCB7563`）；`verify-gainmap-thirdparty` 由合流态的 `20/3`（D5d/D5f/D5e 三条红）转为 **24/0**，其中 D5e 是实测真绿。

### v1.6.0-beta8 (2026-10-23) — 私有内容审计收口：厂商裁剪进 DefaultCrop + 逐实例账本 + 测试工程迁入 tests/projects

> **谱系**：`src/` **17 个产品文件**（+306/−68 行）、`tools/src/dngtool`（+1,970/−79 行，含此前各轮的
> 镜头三表/IDC/opcode 与本轮裁剪路由），以及 **172 个文件**的仓库重排（`tests/<工程>` →
> `tests/projects/<工程>`、`docs/` 按承重/审查/归档三分并新增 `docs/INDEX.md`）。受管门禁 **78 条**，
> `#77` 默认档 **99 → 105/0**。整轮（`TMP/TEMP/TMPDIR` 重定向臂）**78/78 全部通过**
> （`artifact-sha16: FfmpegGui.dll=B5A7FA1F732990EA`，与本包同源构建）。⚠ 版本位落地前那一轮（同源代码、
> 仅版本串不同）曾出现 `bench` 两条计时阈值红（多核 `4.0×` vs ≥4×、8b 单核 `24.3` vs ≥25 MPix/s），
> 同二进制空载独跑 **37/0**（43.5/46.1 MPix/s）⇒ 判为轮内争用；beta8 轮已复绿，不写成"回退"。
> ⚠ 不重定向 `%TEMP%` 的臂会**成片假红**：
> 沙箱禁止工具进程写临时目录 ⇒ `exit -13`（full22 实测 38 红，证据
> `tests/output/validate/fmtmatrix_4ef00c74/run_webp.out`）。

**🟢 DNG 出口：厂商裁剪框第一次真正落到标准位**

- `dngtool` 把 LibRaw 的 `raw_inset_crops[0]`（0.20 起标为 "vendor specified crop"）写进
  `DefaultCropOrigin/Size`（**相对 ActiveArea**）。四道门槛：make 白名单、55% 尺寸下限、必须落在
  ActiveArea 内、"只有宽高没有原点"的机型直接拒绝；每次决策都点名
  `default-crop=vendor WxH@x,y` 或 `default-crop=active(... rejected: 原因)`。
- 44 件样本实测：**13 件映射成功**（Canon/Fuji/Panasonic/Leica/Pentax/Nikon/Olympus/Kodak/Epson）、
  Sony 3 件只给宽高 ⇒ 拒绝、Canon EOS R6 的 3408 超过 ActiveArea 3407 ⇒ 拒绝、22 件无厂商裁剪、
  5 件转换失败（RPi×2 + COOLSCAN×3）。
- 原点正确性用**机身内嵌 JPEG 对拍**独立证实（Canon EOS 40D：最优 (4,3)、相关系数 0.9422，
  次优 (5,3) 0.8696）——不是只信 LibRaw 的数字。
- ⚠ 行为变化：开启该路由后，产物在 PS/Camera Raw 里显示的是**厂商有效区**，不再等于整幅 ActiveArea。

**🟢 色彩：产物矩阵不冒名，ForwardMatrix 被证实是生效矩阵**

- 14 条厂商 `ColorMatrix*` 与产物 `ColorMatrix1/2` **无一相等**（最佳残差 0.38~0.83）⇒ 产物矩阵来自
  LibRaw `adobe_coeff`，不冒充厂商值。
- `dng_validate` 渲染实测：删掉 `ForwardMatrix1/2` 的逐像素 MAD **1.605**、只改 `ColorMatrix1` 为
  **0.117**、`AsShotNeutral` R×2 为 **38.531** ⇒ ASN 与 FM 是活的，CM1 在 FM 在场时几乎不参与。

**🟡 逐实例账本（44 件 / 9,517 条厂商组标签）**

- 处置：carry_verified 174 / carry_indirect 451 / carry_gap 5 / info_duplicate_standard 341 /
  drop_no_carrier 929 / drop_semantics_unknown 386 / policy_discarded 75 / unaudited 7,156；
  已审 **2,361（24.8%）**，三类和与总数自洽（门禁 ㉛ 钉住）。
- `carry_gap` 本轮只有 `ImageUniqueID`（5 条）：值只在厂商组、ExifIFD 缺位，且 Sigma 两份值不同
  ⇒ 不做无条件覆盖，留作下一轮条件搬运。
- CR3：198 是 Canon 组去重后的键名，母体按实例是 **220**；"93 条可修"是已撤回的硬编码字符串。
- COOLSCAN 3 件维持显式拒绝：源已声明 3 平面 / 16 bit / RGB，阻塞点是 `cam_xyz` 全零（无 ColorMatrix1）。

**🧪 测试层**

- `#77` 新增 ㉚a–d（裁剪映射 + 两负控 + 机身 JPEG 原点对拍）/ ㉛（逐实例账本自洽）/ ㉜（色彩变异渲染）。
- 新增 5 支探针（裁剪三侧对账、机身 JPEG 原点对齐、厂商矩阵逐值、色彩效果变异、逐实例账本审计），
  全部平铺在 `tests/scripts/` 且在册。
- 13 个测试工程迁入 `tests/projects/<工程名>/`；`docs/` 按承重/审查/归档三分，新增 `docs/INDEX.md`。

### v1.6.0-beta7 (2026-10-09) — JPEG LI「选了渐进式却拿到 baseline」四因分层 + 冲突出声 + 每图探测链合并

> **谱系**：`src/` 下 **13 个产品文件**改动（+189/−17 行）；测试侧 **4 个文件**（+124/−15 行，
> UiTestHost 与 `uicoreGroup.cs` 各新增 4 条冲突提示断言 ⇒ UI 并集断言数 **409 → 413**）；
> 受管门禁**条数不变（73 条）**，但 `_lib-matrix.ps1` 里 **7 处行锚**随源码位移做了修正。
> 全部改动都带**产物字节级**判据（直接读 JPEG 的 SOF 标记：SOF0=baseline / SOF1=extended-sequential /
> SOF2=progressive）。整轮（`TMP/TEMP` 重定向臂）**73 条受管脚本逐条 `exit=0`**，26 个探针 mode 里只剩
> `probe:runner` 一条红（本机沙箱对进程树的限制，与 beta6 定性同一条）。⚠ 默认 `%TEMP%` 臂会**成片假红**
> —— 本会话沙箱禁止工具进程写临时目录 ⇒ `exit -13`；负/正/刷臂三侧对照与处方记在
> `docs/JPEGLI_GAINMAP_PANEL_PLAN_2026-10-09.md §14`（同一份读数顺带**撤销**了一条被登记成"既有红"的
> `I3 ProPhoto 保真`：重定向臂下 UI 宿主 **413 PASS / 0 FAIL**，与旧读数 412/1 总数守恒）。

**🔴 选「渐进式」却输出非渐进式 —— 四个互相独立的原因（按影响排序 R0 > R1 > R2 > R3）**

- **R0 后端推断空档（静默、影响最大）**：`InferDefaultBackend` 没有 jpg/jpeg/jpegli 分支 ⇒ 用户**没显式**
  `-e Cjpegli` 时任务实际走 ffmpeg 的 `mjpeg`，而 mjpeg **根本没有渐进式能力**。面板的选择被
  **完整接收、无声丢弃**。CLI 侧有 `EncoderBackendExplicit` 守卫所以不受影响 —— 这也解释了为什么
  先前一次带 `-e Cjpegli` 的复测**没能重现**它（那次测的是回退出口，不是 GUI 默认路径）。
- **R1** `--animation-fps` 一类的动图参数 ⇒ 明确回落 mjpeg（**有播报**，不属静默失效）。
- **R2 固定码表 + 渐进式的静默降级**：`--fixed_code` 要求 `-p 0`，而界面上「优化哈夫曼编码」关掉
  就等价于 `--fixed_code` ⇒ 此前代码**直接把 `-p 2` 改成 `-p 0` 且不留一字**。
- **R3** 增益图采集器把隐藏的 `JpegProgressiveId` 钉为 0 ⇒ 面板值进不去。⚠ 两个出口都**如实消费**了
  那个 0（实测三种面板设置下增益图产物 md5 **逐字节相同**）⇒ 这是采集层的口径，不是出口缺陷。
- **本轮落地的修法**：
  ① `CjpegliProgressiveId` 默认由 `2` 改为 `-1`（=「用户未表达」）⇒ 消掉一条**恒响的告警**
  （恒响＝没有告警）；
  ② R2 的降级**出声**：按 `CjxlService` 的 `log:` 形参约定走**单一通道**，`QueueProcessor` 与
  `JxlPipelineService` 两条管道路由同步接入 ⇒ headless 与 GUI 都看得到；
  ③ 新增第三条告警：`--cjpegli-progressive` 遇上非 JPEG LI 后端时点名「本任务由 ffmpeg mjpeg 编码，
  它没有渐进式能力，产物是 baseline」，并直接给解法（`-e Cjpegli`）。
- ⚠ **R0 本身本轮未动**：补齐 jpg 的默认后端推断属色彩管线 P7a-3「单一裁决点」的范围，
  已登记在 `docs/JPEGLI_GAINMAP_PANEL_PLAN_2026-10-09.md` 的账本里。

**🟠 GUI：渐进式与「优化哈夫曼编码」同时勾选时，就地给出冲突提示**

- `JpegliProgressiveCombo` 下方新增 `JpegliProgConflictHint`（默认隐藏）。条件 = 高级面板在位
  **且** 哈夫曼优化未勾 **且** 渐进式不是「顺序」档；三处刷新（`RegenerateCommand` 头部、
  面板可见性尾部、`UseAdvancedCodec` 切换）。
- ⚠ 首版走 `Console.WriteLine` + 中继 ⇒ 实测每个任务多打 **3 行重复 stdout**（会破坏依赖 stdout 文本的
  门禁 grep）。改回 `log:` 单通道后 **stdout 行数与日志条数一致**。

**🟠 「基线/标准(兼容性)」这个档名是假承诺 ⇒ 下拉只写身份，解释移到灰字**

- 实测 `-p 0` 在**高熵内容**上产出的是 **SOF1**（extended-sequential），不是它承诺的 baseline。
  机制在上游：jpegli 的 `is_baseline` 由**实际发出的霍夫曼槽位**决定（内容相关），
  而 libjpeg-turbo 只看声明的 `tbl_no` —— 所以同一档位两种后端可以给出不同 SOF。
- **修法**：`jpeg.progressive.baseline` → 「顺序 (sequential)」/「Sequential (non-progressive)」；
  SOF0/SOF1 的边界说明移进新 tooltip `tip.jpeg.progressive.mode`。
- ⚠ **待补**：SOF 三态的**门禁断言**本轮没进清单（新增断言会作废正在跑的整轮读数），已记账。

**🟢 性能：每图一次独立的 exiftool 探测并进既有 argv（省 0.170 s/图）**

- 探测链里 ICC 提取原本是**第二次**独立 exiftool 调用，外面还套着一个恒真条件
  `!string.IsNullOrWhiteSpace(exifColorSpace) || true`（死代码，恰好掩盖了「其实每次都跑」）。
- **修法**：把 `-b -icc_profile` 合进同一条 argv，新增 `IccProfileService.ExtractIccFromBase64`
  直接吃返回值（长度下界 + `IsValidIccProfile` 双闸，坏值一律当「无 ICC」而不是猜）。
- **实测**：`--dry-run` 单图墙钟 **0.797 → 0.644 s**；ICC 读回**逐字节相同**；受影响门禁 A/B 计数一致。
- 完整口径与其余待做项（P2 后置链合并 0.34 s/图、P4 引擎路 `-threads` 本机无判据）见
  `docs/PIPELINE_PERF_ANALYSIS_2026-10-09.md`。

**📌 门禁基线（本次发布时）**：受管脚本 **73 条**；`ServiceProbe` 探针默认清单 **26 个 mode**。
⚠ 实时权威值以 `_run-step3-gates.ps1` 的 `$Probes` 与 `$expectedScriptCount` 为准。

---

### v1.6.0-beta6 (2026-10-07) — 4 个静默缺陷修复（含「给了参数却被否认给了」）+ 高级编码选项全量核查 + 测试二分细化（门禁 72→73）

> **谱系**：`src/` 下 **11 个产品文件**改动（+346/−49 行）；测试侧一次**二级细分**
> （5 个巨型组文件 → 31 个「一个 mode 一个文件」）；新增门禁 **第 73 条**。
> 所有修复均有**产物级 / 字节级**判据背书（全量 73 条门禁：仅 `probe:runner` 因
> **本机沙箱限制**失败，已完整定性为**非产品缺陷**）。

**🔴 `manual` 色彩策略下「只给 primaries」被误拒，且报错文案与事实不符（含**静默不交付**）**

- 用户可见症状（`--color-strategy manual --color-primaries bt2020`）：命令被拒、零产物，
  且提示「**未提供任何目标色彩描述**」—— 而用户**明明给了** primaries。
- 根因**三层**，逐层实测：
  ① `ColorIntentFactory` 的判据在 `HasExplicitColorTarget`（CP **或** CT 非空）成立时**只**看 `ColorTrc`
  ⇒ 只给 primaries 时 `Target=null` ⇒ 规划层立即 `Reject`；
  ② `FfmpegCommandBuilder.Decision` 的高级分支同样**只**看 `ColorTrc`
  ⇒ 即便放行，也只是"命令被接受"而**产物标注仍是源的 P3**（`smpte432`）——
  **静默不交付**，比误拒更隐蔽；
  ③ 放宽判据后，描述符要求**两半都能命名** ⇒ 只给一半会报 `目标语义 bt2020/ 无法命名`。
- **修法**：判据改为「CP 或 CT 任一在位即算显式目标」+ 缺失的一半按**源语义**补齐；
  两处判据同源。`ManualIntent` 的装配同时接通（此前 `ManualIntent.Create` **全仓零调用点**，
  属"有声明、无实现"）。
- **实测**：`--color-primaries bt2020` ⇒ 产物 `color_primaries=bt2020`（修前 rc=1 零产物）；
  `bt709`/`smpte432` 各自兑现；`--color-trc linear` ⇒ `jxlinfo` 报 *Linear transfer function*。
  ⇒ **不止放行，而是真兑现**。

**🔴 `--dry-run` 预览与真实执行不同源 ⇒ 预览**少报真实编码器**（会导致审计假阴性）**

- 实测两处不一致：① `-f jxr -e Jxr` 预览只写 `ffmpeg`，真实核心编码器是 **JxrEncApp**；
  ② `-f dng --dng-bit-depth 8` 预览**漏 `-4`**、漏 `-jxlq`，且用了**已废弃的 `-q`**
  （`-q` 是 demosaic 质量，被 dngtool 当成 JXL 质量 3 ⇒ **严重有损**）。
- **影响**：任何以 dry-run 为准的自动化审计都会得到**假阴性**
  —— 实测若只信 dry-run，会误报两条**不存在**的缺陷（「dng-bit-depth 失效」「JXR 后端没接上」）。
- **修法 = 结构级单一真源**（不是补两行参数）：抽出 `RawService.BuildEncodeToDngArguments`
  （预览+执行 2→1 处）与 `JxrService.ResolveQuality`（两个真实出口+预览 3→1 处）
  ⇒ **结构上不可能再漂移**。

**🟠 14 条「高级编码选项被忽略/降级」的告警在 **GUI 里完全不可见****

- 产品是 `WinExe`（GUI 无控制台），而这些告警全走 `Console.WriteLine`
  ⇒ headless 用户看得到、**GUI 用户看不到**（属"门禁看得见、用户看不见"的盲区）。
- **修法**：保留 Console 输出（headless 与门禁依赖其文本，**逐字未变**），
  另加 `AsyncLocal<Action<string>?> WarnSink` + `EmitWarn()` 转发到 GUI 面板
  `EncoderOptionWarning`。14 处调用点全部改走 `EmitWarn`，**告警文案一字未改**。
- ⚠ 选 `AsyncLocal` 而非普通 static：队列项**多线程并发**，ambient 值会把 A 项的告警串进 B 项。
- ⚠ **已知边界**：转换**执行期**（queue-run）的告警仍只在 headless stdout + 详情窗口
  —— 接到 GUI 面板会让 `item.Log` 经 `FlushItemLog` **回显到 stdout ⇒ 告警翻倍**、破坏门禁 grep
  （实测后主动回退，`QueueProcessor` 最终 0 diff）。

**🟠 两个 API 未过色彩 token 规范化器 ⇒ 传用户友好名直接 `exit -22`、零产物**

- `RawColorPipeline.WriteRgb48ToPngAsync` 与 `GainMapEncoder.EncodeAvifFileAsync` 直接把
  `primaries/trc/matrix` 拼进命令行，**没过** `ColorSpaceRegistry` 的规范化器
  —— 而本仓自己在注释里逐字写着「不规范化 ⇒ ffmpeg 报 `Unable to parse` ⇒ **退出码 -22、零产物**」，
  且 `FfmpegOptions` 的 setter **确实**调了规范化器 ⇒ 属**口径不一致**。
- **实测**：`-color_primaries srgb` ⇒ `[Eval] Undefined constant … in 'srgb'`、零产物；
  过规范化器（`srgb→bt709`）后 ⇒ rc=0、产物正常。修复后 `xcheck` 的 SDR 格从**硬崩**变 **73.19 dB 全绿**。

**🚦 门禁 72 → 73 条：新增 `verify-dryrun-parity.ps1`**

- 锁「`--dry-run` 预览 ↔ 真实执行」的**同源性**：判据 **A 多报 / B 少报（只认编码器类工具）/
  C 实参级逐字同源** + 负控 + 各臂「真实侧非空」反控；4 臂（jxr/png/jpg/dng）。实测 **16/0**、~8 s。
- ⚠ **接线时发现并封住门禁自身的假阴性**：初版头注释声称锁**两处**缺陷，但**无 dng 臂**
  ⇒ 判据②**无人锁**。变异实测（dng 预览改成恒 16 位）当时仍 `pass=10 fail=0` **全绿**；
  补 dng 臂 + 判据 C 后同一变异 ⇒ `pass=15 fail=1` **转红**。
- ⚠ 边界（如实登记）：`JxrEncApp` **无实参级锁**（真实侧中转是运行时临时名，逐字比会假红）、
  gif/webp/apng/tiff **暂无臂**。依赖仓内夹具 `tests/fixtures/raw_src_8bit.dng`，缺件 ⇒ SKIP 点名（fail-closed）。

**🧪 测试工程**二级细分**：一个 mode 一个文件**

- 动机（用户原话）：「测试应该是一个个项目，这样可以单独测试部分项目避免一点更改就需要跑一大堆测试」。
- 5 个巨型组文件（**2437 / 1274 / 1076 / 728 / 693 行**）→
  **5 个 53~136 行的共享底座 + 31 个 `Modes/<mode>.cs`**；类改 `partial`
  ⇒ **`Program.cs` 与全部调用点一字未动**。
- **验收三道**：① **逐字性** —— `Modes/*.cs` 的每一个代码行都能在改前文件里找到（零改写）；
  ② **读数零漂移** —— `core 332/1`、`color 126/0`、`engine 82/1`、`geometry 75/1`、`diagnostics 82/6` 逐字一致；
  ③ **结构锁全绿**。拆分后单 mode 可独立跑（实测 113–288 ms/个）。

**🔧 其它**

- `_lib-matrix.ps1` 的 A30 取证锚点因源码插入 31 行而漂移 ⇒ **重 pin**（`821→852`、`773→804`），
  并以变异验牙证明锁仍有牙（改回旧行号 ⇒ `pass=7 fail=1` 转红）。
- `verify-ui-split-verbatim.ps1` 引入**已登记偏离组**（恰 1 项 `GroupJ_`），
  其余 16 组仍逐字比较；变异验牙通过（改 `GroupL_` 真断言 ⇒ 立刻红）。
- **订正**两处此前报告的结论：NVENC `-rc` 的"三档产物差异"在本机**不可复核**
  （`av1_nvenc` 报 `No capable devices found`，且证据里无原始日志）⇒ 由 P0 降 P1；
  avifenc `--target-size` 实测呈**阶梯且不命中**目标（2000→3570、10000→7930、60000→7930）⇒ 由 P0 降 P2。

**🔧 构建卫生**

- 恢复 **0 警告 / 0 错误** 构建：L-1 修复改动可空流分析状态后，`ColorIntentFactory` 的
  `src.Curve` 报出 `CS8602`。根因是**作者侧**两处：① 早退保证 `src` 非空、但分析器对
  「跨多个 if 重赋值 + 早退」不收敛；② 同一函数里我写的 `src?.PrimariesToken`（空条件运算符）
  会把 `src` **重新放宽为可能为 null**。修法 = 去掉不必要的 `?.` + 用一次 `!`（null-forgiving）
  把已知不变量写给编译器 —— **运行时不改行为**。
  ⚠ 刻意**不**新增 `if (src == null) { … }` 判空：那会重复一条既有中文文案，而
  `_probe-cjk-hardcode-scan` 的「C# UI 面」桶**按行计数、余量为 0** ⇒ 会顶成 834 > 833（实测踩过）。

**🐛 修一处「断言名随环境抖动」导致的门禁周期性假红**

- `verify-ui-split-union.ps1` 硬要求「旧宿主断言名并集 == 409 且 extra == 0」。
  上一版把 J1z 写成 `if (hw == null) Skip(...) else Check(...)` ⇒ **断言名随环境出现/消失**
  ⇒ 并集计数在 **409 / 408 间抖动**（实测：早先 409，之后连跑 5/5 次都走 SKIP ⇒ 408）⇒ 周期性假红。
- 根因是**作者侧设计缺陷**：同组 `L1a`/`L1b` 之所以稳定，是因为它们**无条件** `Check(...)`。
- 修法 = 两条都**无条件**发出（与 `L1a`/`L1b` 同形）：`Skip` 仍只在前置不满足时点名"未验证"，
  `Check` 无条件发、判据设计成"前置不满足时判通过"（**没有硬件项就不存在图标污染**，这本身是
  符合预期的事实，不是"没测"）⇒ 名字恒定、计数稳定；**既不谎报红、也不静默消失**。
- 实测：`ui-sweep` 连跑 3 次均 **139/0 skip=1** 且断言名每次都在；union **11/0（new=409 old=409）**。

**📌 门禁基线（本次发布时）**：受管脚本 **73 条**；`ServiceProbe` 探针默认清单 **26 个 mode**。
⚠ 实时权威值以 `_run-step3-gates.ps1` 的 `$Probes` 与 `$expectedScriptCount` 为准。

---

### v1.6.0-beta5 (2026-10-05) — 10 个 P0 修复（含 2 个静默数据/隐私缺陷）+ 测试工程物理拆分（门禁 68→72）

> **谱系**：本条是**大量真行为变更** —— `src/` 下 11 个产品文件被改动（+547/−31 行），
> 且**测试与门禁结构**发生一次大改（三个测试宿主 → 17 个子系统工程）。所有修复均有产物级判据背书。

**🔴 隐私：JXL 默认输出曾**静默保留 GPS**（P0）**

- 根因（三层，逐条实测）：① `jxl` 是默认输出格式，`--jxl-lossless-jpeg`（`jbrd` 无损重封装）默认开启，
  而它**逐字复制源 JPEG 码流**（含 EXIF/GPS）；② 默认路径走 `CopyMetadataSafeAsync` 的安全复制，
  其剥离分支只覆盖 `png/apng`；③ 即便补上，**排除式 `--GPS:all` 在 JXL 上无效**
  （exiftool 报"1 image files updated"但 GPS 仍在），**只有删除式 `-GPS:all=` 有效**。
- **修法**：复制后补一次**显式删除**；剥离触发条件由"仅 `--strip-metadata`"扩到"任一剥离开关"。
- ⚠ **由此暴露的设计矛盾已显式化（不静默）**：jbrd 要保住"可逐字节还原原始 JPEG"就**不能**动容器元数据，
  而 GPS 正在那里 ⇒ **二者结构上不可兼得**。按「无损重封装是绝对默认」的裁定，
  **默认保住可逆性**并在**状态串（默认级别可见）**上点名"未剥除 EXIF/GPS"及两条替代路径；
  用户显式给 `--strip-gps`/`--strip-metadata` 时才**放弃重封装并真正剥除**。

**🔴 无损可逆性被自身步骤摧毁 + djxl 静默降级被谎报（P0）**

- 根因：正向 `cjxl` 产出带 `jbrd` 的 JXL 后，**元数据恢复步骤改写了容器** ⇒ `djxl` **拒绝无损重构**，
  转而**静默降级**为 `--pixels_to_jpeg` 像素重编码，**退出码仍为 0** ⇒ 状态写成"已完成 (djxl 重构 JPEG)"，
  **与事实相反**；后果是往返不再逐字节相同、色度 `yuvj420p → yuvj444p`。
- **修法**：真走 `jbrd` 时**跳过元数据恢复**；反向**捕获 djxl 的降级信号**并点名，不再声称"重构"。
- 实测：`verify-jbrd-e2e` **52/8 → 100/0**；变异验证（改回原样）⇒ 立刻 97/3 转红。

**🔴 8-bit 出口静默丢弃色调映射等四算子（P0，像素静默错误）**

- `TransformRgb48leToRgb8` 此前只读 `SrcCurve`+矩阵+`GamutMap`+`Clamp`，**从不读**
  `Tone`/`LinearScale`/`EncodeScale`/`SrcIsHlgScene` ⇒ `-f gif`/`-f jpg`/`--bit-depth 8`
  等**默认可达**路径上 HDR→SDR **不做色调映射**（高光截顶、约亮 57%），HLG 源不做 BT.2100 OOTF。
  实测：`--bit-depth 8` 下 `hable`/`none`/`reinhard` 三者产物**同一 SHA**，而日志仍打"激活=是"。
- **修法**：按 16-bit 兄弟实现的**同一顺序**补齐（HLG OOTF → LinearScale → ToneMap →
  矩阵 → GMO → EncodeScale → 逆向 OOTF → 钳位），并让表快路径在这些算子启用时回退解析式。
  验证：8-bit 三档 tonemap 均值 **73.8/91.6/92.6** ≈ 16-bit **74/92/92.9**（修前三者同值）。
- 顺带修：**显式 `--color-tone-map none` 被自动兜底静默升级为 Hable**（值与"未指定"同形）
  ⇒ 新增显式标志，让显式选择**优先于**自动兜底（`none` 现走既有的诚实拒绝，exit 91）。

**🔴 其余 P0（均实测复现后修）**

- **非法 CLI 取值导致进程崩溃**：`-q abc` 等原本退出 `-532462766`（CLR 未处理异常），
  而非契约的 `2`。修法：唯一入口接住 `ArgumentException` ⇒ `错误: …` + exit 2（**只捕参数错**，不吞真崩溃）。
- **重复 `-i` 静默丢弃前面的输入**：`-i a -i b -i a` 原本"找到 **1** 个"（逗号形式给 3）⇒ 改为**追加**。
- **输出目录在输入根之下 ⇒ 自我吞噬**：同一命令重跑会把上一轮产物当输入（找到 1→2→3，滚出 `pic_1/pic_2.png`）
  ⇒ 枚举时**跳过输出子树**。
- **工具缺失时启动停顿 135.8s**（像卡死）：递归扫描把 PATH 里每个目录都扫一遍（实测 67,558 个目录）
  ⇒ PATH 目录**不进递归面**（另有非递归解析 PATH 的路径），`Program Files` 只保留具名子目录，
  并把单根预算改为"剩余总预算"⇒ 实测 **135.8s → 9.2s**，8 个工具仍全部检出。
- **已有产物被静默覆盖**（不可逆）：新增 `--no-overwrite`（存在即**拒绝并点名**、计入失败、exit 1）；
  ⚠ 默认**保持覆盖**（既有语义）。
- **"绿在错误后端上"的假绿**：缺 `settings.json`（被 `.gitignore` 忽略，装的是本机绝对路径）时
  `JxlLibDir` 为空 ⇒ 编码器**静默退回 ffmpeg 的 mjpeg**；该组**仍报全绿、汇总数字不变**，
  只有断言里的实测值（2694B→2553B）暴露它。修法：`JxlLibDir`/`WindowsArtifactsDir`
  **从仓库根推导** ⇒ 新克隆者开箱即得同一编码器。

**🧪 测试工程物理拆分（用户指令：「一个部分一个测试组，不再改一点就跑整个项目」）**

- 三个巨型宿主（`ServiceProbe` 577 KB / `UiTestHost` 238 KB / `GainMapTestHost` 98 KB）
  拆成 **17 个独立工程** + 2 个共享底座（`Tests.Shared` / `UiHostShared`），每个工程**自带 Main**、
  可单独 `dotnet run`，支持 `--list` 与单 mode 运行，未知 mode **exit 2 fail-closed**。
- **读数守恒（主 Agent 独立复核）**：`UiTestHost` 409/409（missing=0 extra=0，连续 5 轮 + 交替顺序稳定）；
  `GainMapTestHost` **103 ✅ = 103 ✅ 逐行差异 0**；`ServiceProbe` 逐 mode 一致。
- ⚠ **三个旧宿主全部保留**作兼容层（**29 个门禁脚本**硬编码其 exe，且运行器 STALE 闸比对 4 个产物新鲜度）。
- 拆出的 4 条**「顺序运气」隐性依赖**已记账并显式化为**有名字的入口前置**（如
  `UiHost.ApplyToolPaths()` 必须**先于** `BootWindow()`）—— 这类依赖**不表现为红、而是少跑几条断言**，
  只看汇总数字发现不了。

**🚦 门禁 68 → 72 条**

- **第 69 条** `_probe-test-group-coverage.ps1`：组表（`TestGroups`）↔ 运行器 `$Probes` **覆盖一致性**。
  含第 ⑤ 条"每个声明的 mode 必须**真的进了分派链**"—— 立锁动机是审查实测的**假覆盖**：
  `engine` 组声明 4 个 mode 却只实现 1 个 ⇒ `engine` 35/0→**0/0**、`simdswitch` 28/0→**0/0**，
  共 **63 条断言静默消失**而门禁全绿。
- **第 70/71 条**：UiTestHost 拆分**逐字锁**（17 个组方法体逐行逐字，2991 行；19/0）与
  **并集锁**（旧宿主断言名集合 == 5 工程并集，双向差集为空；9/0）。
- **第 72 条** `verify-usability-e2e.ps1`：**用户可感知可用性**实机端到端矩阵
  （A 格式互转 8×6 + B 色彩目标兑现 + C 批量与目录 + D 动图帧数，81 格）。
  ⚠ 它**早已存在却不在清单** ⇒ 谁也不跑 ⇒ 自身累积 2 个缺陷无人发现
  （`ffprobe -of csv=p=0` **列序与请求顺序相反** ⇒ 12 条 HDR 格假红；
  `Start-Process -ArgumentList <数组>` **不逐元素加引号** ⇒ `"Display P3"` 被拆开 ⇒ 3 格恒红）。
  **两处都是闸自身缺陷，产品侧无问题。**

**🐛 修一处「断言名随环境抖动」导致的门禁周期性假红**

- `verify-ui-split-union.ps1` 硬要求「旧宿主断言名并集 == 409 且 extra == 0」。
  上一版把 J1z 写成 `if (hw == null) Skip(...) else Check(...)` ⇒ **断言名随环境出现/消失**
  ⇒ 并集计数在 **409 / 408 间抖动**（实测：早先 409，之后连跑 5/5 次都走 SKIP ⇒ 408）⇒ 周期性假红。
- 根因是**作者侧设计缺陷**：同组 `L1a`/`L1b` 之所以稳定，是因为它们**无条件** `Check(...)`。
- 修法 = 两条都**无条件**发出（与 `L1a`/`L1b` 同形）：`Skip` 仍只在前置不满足时点名"未验证"，
  `Check` 无条件发、判据设计成"前置不满足时判通过"（**没有硬件项就不存在图标污染**，这本身是
  符合预期的事实，不是"没测"）⇒ 名字恒定、计数稳定；**既不谎报红、也不静默消失**。
- 实测：`ui-sweep` 连跑 3 次均 **139/0 skip=1** 且断言名每次都在；union **11/0（new=409 old=409）**。

**📌 门禁基线（本次发布时）**

- 受管脚本 **72 条**、探针默认清单 **26 个 mode**；权威全量门禁 **exit=0「全部通过」**。
- ⚠ 各版本条目里记录的数量为**当次发布基线**；实时权威值以 `_run-step3-gates.ps1` 的
  `$Probes` 与 `$expectedScriptCount` 为准。

### v1.6.0-beta4 (2026-10-01) — 增益图 JPEG 不再冒充无损 + float JXL 能取回来 + `--jxl-modular` 接上；首批 L3 判据进门禁清单（60→65）

> **谱系**：与 beta3 不同，本条**是真行为变更** —— `src/` 下 3 个产品文件在 beta3 出包后被改动
> （`CjxlService.cs` / `QueueProcessor.cs` / `ImageEncoderArgs.cs`），下面四条都各有产物级判据背书。
> ⚠ 2026-10-02 追加：**新增**一节（缩略图）也落在 beta4 里，产品侧再 +1 个文件 `ThumbnailService.cs`
> （新）+ `ExifToolService.cs` / `FormatCapabilitiesService.cs` / `QueueProcessor.cs` / `CliParser.cs` / 模型两处。

**🆕 新选项（2026-10-04）：`--raw-color-target` / GUI「RAW 输出色域模式」三档**

- **`rec2020`（默认）= 既有行为一字不改**（Rec.2020 表达优先：能承载 HDR 传递的容器与 TIFF ⇒ `bt2020`，其余 ⇒ `bt709`）。
- **`auto`**：在默认档之上叠加**内容判定** —— 若该图**实际用色未超出 bt709 范围**，就不用 Rec.2020 表达。
  ⚠ **作用域仅限「SDR 传递的 bt2020 档位」**（当前 = TIFF 例外档）；**HDR 传递档（avif / jxl / png-16bit）不参与** ——
  bt2020 是 BT.2100/PQ 的组成部分，只降原色会产生 `bt709 + PQ` 这个合法但**非标准**的组合（日志显式点名该档位不降级）。
- **`rec709`**：强制 `bt709 + sRGB`（最大兼容性），覆盖容器能力。
- **判据**：经 `bt2020 → bt709` 矩阵后取最小分量，**只统计亮度 ≥ 0.25 × Y(p99.9) 的像素** ——
  暗部噪声会把色度甩到色域外但完全不可见，必须排除（实测：A7II 样本的"超界"像素全在最暗两档，过地板后为 **0**；
  而黄色花卉样本集中在最亮档 **20.98%**）。阈值 = 越界像素 **< 0.1%** 且最负超出 **> −0.5%**。
  ⚠ **三态**：测不出（尺寸不符 / 地板以上无像素）⇒ **保守保持 `bt2020`**，绝不把"测不出"当成"装得下"。
- 选项**进预设**；GUI 位于「高级色彩参数」面板内（取值用 ASCII 记号 + 本地化标签/提示）。
- **实测**（ARW → TIFF，A7II 白纸黑线稿样本）：默认 ⇒ `bt2020`（**回归锁：默认档未变**）；
  `auto` ⇒ 实测超出 bt709 = **0.0000%** ⇒ **`bt709`**；`rec709` ⇒ `bt709`；非法取值 ⇒ **退出码 2** 并点名取值域。
- 新增 `ServiceProbe gamutfit`（**15 条**，合成数据、不依赖素材）：矩阵**同源锁**（本内核的 `M2020To709` 派生自
  `ColorSpaceRegistry`，两处独立维护同一对常数时**实测差 2.7e-4** ⇒ 会让"判据说装得下、实际却裁切"）、正反互逆、
  阈值形态、**三态**、`EpsNeg` 与**亮度地板负控**。已**变异验证**（`FloorFactor=0` + `EpsNeg=0` ⇒ `pass=11 fail=4`，
  红的正是行为断言 (d)(e)；还原后回 `15/0`）⇒ 探针默认清单 **25 → 26 个 mode**，整轮合计 **673 → 688 / 0 fail / 1 skip**
  （⚠ 2026-10-04 审查订正：原写 `669 → 688` 差 4。`688 − 15(gamutfit) = 673`；
   `669` 是同日更早（03:10）的陈旧读数，其间 `wire` 探针自身 **89 → 93（+4）**，与本次改动无关）。
- 维护：CJK 闸判据项 `CsUi` **822 → 828**（+6，成因 = 同日上午更晚一批**未登记**的 UI 桶中文；已用可回滚对照实验
  证明与本次改动无关 —— 注释掉本次新增的 6 条 `[RAW]` 日志后 `[tag] 493 → 487` 而 `CsUi` 不变）；
  `_lib-matrix.ps1` 的 4 处 `FfmpegCommandBuilder.cs` 行号锚重钉 **+4**（977→981 / 987→991 / 1019→1023 / 2061→2065）。

**🔧 行为变更（RAW 默认输出目标，2026-10-03）**

- **RAW 输入未指定目标色域时的输出目标改为三档**（此前一律 `bt709|bt2020 + linear`，等于把**线性**中间件原样交付）：
  - 容器能承载 HDR **传递**（`avif` / `jxl` / `png`-16bit…）⇒ **Rec.2020 + PQ**；
  - **TIFF 为唯一例外** ⇒ **16-bit + Rec.2020 + SDR**（bt2020 原色 + sRGB 曲线，经生成的 2020 ICC 描述）；
    ⚠ 位深默认 **16-bit** 于 2026-10-04 **显式钉住** —— 此前只是"恰好"跟随源探测位深，换一台 12-bit 的机器就会变 12-bit；
  - 其余（`webp` / `jpg` / `jpegli` / `gif` / `jxr` / `ppm`…）⇒ **bt709 + sRGB**（默认路线）。
  用户显式选择目标色域时仍以用户为准，并同样受容器能力钳制（`GetFormatColorCapabilities` 单一真值）。
- **顺带修复：RAW 任务的色彩引擎「直通」缺陷**。`ColorPrimaries/ColorTrc` 此前**同时**充当「输入声明」
  （`BuildColorArgsSplit`，写在 `-i` 之前）与「输出语义」（`DecideOutputColor`），而 dngtool 的中间件是
  **线性**的 ⇒ 一对字段表达不了两个值：输入被正确标成 `linear`、输出却被同一份 `linear` 拖住
  ⇒ **像素一个都没动**（实测 ARW→TIF 产物与中间件 `cmp` 逐字节相同）。现拆为：新增**运行时**字段
  `ColorSourceDeclPrimaries/Trc` 只喂输入侧与引擎源描述符（不再兼作目标），`ColorPrimaries/ColorTrc`
  **在 RAW / JXL 这两条自产中间件的路径上**从此只表示输出目标；源描述符改用 `FromCicp(...)` ⇒ 置信度 `CicpTag` 恰达闸门阈值 ⇒ 映射被放行。
  ⚠ 2026-10-04 审查收窄措辞：该拆分**只覆盖 RAW / JXL 路径**。`FfmpegCommandBuilder.cs:832-852` 的
  分支在**没有** `ColorSourceDecl*` 时**仍**把 `ColorPrimaries/ColorTrc` 当作 `-i` 前的**输入声明**
  （见 `:813-822` 的注释与 `docs/review-2026-10-04/audit-B-执行落盘.md` 的同类登记）⇒ 原措辞
  「从此只表示输出目标」若脱离上下文单读，是**过宽的全称断言**。
  实测：ARW→TIF `决策：Map`、产物 `bt2020/iec61966-2-1`；ARW→AVIF 产物
  `yuv420p12le + color_primaries=bt2020 + color_transfer=smpte2084`。
- **修复：`--color-space`（非高级模式）此前会被 RAW 默认目标覆盖**（2026-10-04 修）。RAW 默认块的「用户是否已选
  目标」判据原先只查 `UseAdvancedColorParameters` + `ColorPrimaries`/`ColorTrc`，**漏了非高级模式下的 `ColorSpace`**
  （CLI `--color-space`、GUI 色空间友好名走的正是这条）⇒ 用户显式选过目标时 RAW 默认块**照样触发并覆盖**
  （实测 `--color-space sRGB` 交付 `bt2020 + sRGB`，而用户要的是 bt709 原色）。现新增 `rawUserChoseTarget` 判定：
  用户显式指定**任一**色彩目标轴（色空间友好名 `ColorSpace` / `ColorPrimaries` / `ColorTrc`）都不再被 RAW 默认值覆盖；
  同时把**输入声明** `ColorSourceDecl*` 移出该判定（**恒写** —— 用户选了目标时 dngtool 中间件**仍是线性**）。
- **RAW 三档的 HDR 档判据由 `CanHdrWith(JpegGainMap)` 改用 `CanHdr`**：`jpg`+GainMap **不再**算作 HDR 档
  ⇒ 这类目标的默认输出由 **Rec.2020 + PQ** 变为 **bt709 + sRGB**（Ultra HDR 的**底图**必须是 SDR；把 `jpg`+GainMap
  算进 HDR 档会让底图写成 PQ，属语义错）。

**🔧 行为变更（精确色彩参数生效 + 复选框语义，2026-10-04）**

- **命令行的 `--color-primaries` / `--color-trc` 此前是"死开关"**。这两个开关（以及 GUI 高级面板里的同名下拉）
  只有在 `UseAdvancedColorParameters` 为真时才算「输出目标」，而**那个布尔只有 GUI 会置位、`CliParser` 从不设置**
  ⇒ 命令行传它们只落到 `-i` 之前的**输入声明**，改不了输出色域（实测：ARW→TIF 传与不传都交付 `bt2020`，
  用户要的 `bt709` 从未生效）。现把**语义判据一律改为值派生**（新增 `FfmpegOptions.HasExplicitColorParams`
  = 原色 / 传递函数 / 矩阵任一非空），12 处语义读点不再读那个 UI 布尔，并按职责分工：
  **判「目标是谁」用 `HasExplicitColorTarget`**（只认原色 / 传递函数 —— `--color-matrix` 是**输入矩阵声明**、
  不是目标轴），**判「是否给了精确参数 / 输入声明」才用 `HasExplicitColorParams`**（含矩阵）。
  实测 ARW→TIF：`--color-primaries bt709 --color-trc srgb` ⇒ 产物 ICC 实测 **BT.709**
  （`rXYZ=[0.4360,0.2225,0.0139]`）。
- **「高级色彩参数 ⚙」复选框明确为纯 UI 开关**（面板可见性 / 能否选模式 2、3、4），**不再参与色彩决策** ——
  勾选与不勾选**不再造成策略差别**。三个精确参数下拉（原色 / 传递函数 / 矩阵）新增首项 **`auto`（= 不指定）**
  并作为默认：**模式 1（Recommended）** 允许 `auto`（走自动默认：容器能承载 BT.2020 ⇒ BT.2020，否则 sRGB/BT.709），
  **模式 2/3/4 必须手动指定**（缺项时界面点名）。此前"勾选但没动下拉"会提交 `bt709/iec61966-2-1`，与"不勾选"
  的目标不同；现提交 `null`，两者**完全一致**。
- **TIFF 的目标色彩声明补齐**：经精确参数指定目标的 TIFF 此前**不嵌目标 ICC**（后置门控只看色空间友好名）
  ⇒ 交付物零色彩声明；**RAW 默认档**（未指定目标）同样被排除 ⇒ ARW→TIF 默认档像素已被 zscale 转到 `bt2020`、
  产物却**不声明任何色彩**（下游按 sRGB 误读 —— 属"日志宣称 bt2020 而产物不声明"）。现两路都嵌目标 ICC。
  实测三格（ARW→TIF）：精确参数 ⇒ 584 B **BT.709**；`--color-space sRGB` ⇒ 584 B **BT.709**；默认档 ⇒ 584 B **BT.2020**。

**🔧 行为变更（完整审查修复：JXL 输入目标 / RAW 默认档位深 / Ultra HDR 峰值，2026-10-04）**

- **JXL 作为输入时，用户显式指定的目标色域此前被静默吞掉**（2026-10-04 完整审查 线B P1-1 修）。
  SDR JXL 的「输入色声明」原先写进 `ColorPrimaries/ColorTrc`，而这对字段在 `DecideOutputColor` 里是
  **输出目标** ⇒ `-i x.jxl -f png --color-space "Display P3"` 产物 CICP 仍是 `bt709`（P3 被吞、无任何告警）。
  现改走 `ColorSourceDeclPrimaries/Trc`（与 RAW 同一条路）⇒ 实测产物 `smpte432` ✓。
  同批把 `ColorIntentFactory` 的「自产中间件」分支收紧为**只认 RAW 与 Ultra HDR 解码**两条路，
  命令行/其它路径设的 `ColorSourceDecl*` 不再被误当"已知源"。
- **RAW 默认档的「HDR 承载力」判据用错了位深**（同审查 线D P1-2 修）：旧判据取 `BitDepth ?? 8`（**请求**档），
  而实际交付位深**跟随源**（RAW 中间件恒 16-bit）⇒ 16-bit 可承载 HDR 的容器被误判成 8-bit
  ⇒ 默认档降到 `bt709/sRGB`，产物是 `rgb48be` 却标 SDR。现按**实际交付档**判 ⇒
  **ARW→PNG / JXL 等 16-bit 容器的默认档变为 `Rec.2020 + PQ`**（实测 `rgb48be, smpte2084, bt2020`）；
  `webp` / `jpg`（8-bit 上限）仍为 `bt709/sRGB`；**TIFF 例外档仍为 `16-bit + Rec.2020 + SDR`**。
- **Ultra HDR 增益图解码路径：峰值接入意图 + 补输入侧声明**（同审查 线D P1-1 部分修）。
  解码产物是**线性** HDR（1.0 = SDR 白点 203 nits），此前既无输入侧色彩声明、也没把
  `DecodedUltraHdrPeakNits` 接进 `it.HdrPeakNits` ⇒ 用户给的目标会被置信度闸门挡住、headroom 恒为 1。
  现两者都补 ⇒ **用户显式目标在 Ultra HDR 输入下生效**（实测 `--color-space sRGB` ⇒ `决策：Map`）。
  ⚠ **仍未解**：**未给目标时**该路径仍无默认目标（`决策：None` 直通）；且因源曲线声明为 `linear`、
  而引擎的 HDR 认定是**曲线类型**（PQ/HLG），`Ultra HDR → SDR` 仍**不挂色调映射**（>1.0 截顶）。
  需在**规划层**决定「线性 HDR 中间件」的 HDR 认定与默认目标。

**🔧 行为变更（GUI「RAW 输出色域模式」下拉此前**完全无效**，2026-10-04 修）**

- **`--raw-color-target` 的 GUI 下拉 `RawColorTargetCombo` 此前是"死的控件"**（P0，宣称≠交付）：
  它在 `MainWindow.xaml` 里声明、在 `.cs` 里 `FindControl` 并被两处读取，
  但**既没有初始选中、也没有 `SelectionChanged` 处理器**（其 8 个兄弟下拉**都有**初始选中）。
  ⇒ Avalonia 的 `ComboBox` 无选中时 `SelectedItem == null` ⇒ `RawColorTarget` 恒为 **null**
  ⇒ `QueueProcessor` 的 `?? "rec2020"` **永远生效** ⇒ **用户在 GUI 里选 `auto` / `rec709` 完全不起作用**，
  且命令预览不刷新。⚠ **CLI 同参数一直正常**（实测 `rec709` 产物为 BT.709 ICC）⇒ 缺陷**仅在 GUI**。
  现补 `SelectedIndex = 0`（= `rec2020` 默认档，不改变既有行为）+ `SelectionChanged` 处理器。
  **永久锁**：新增门禁第 68 条 `_probe-gui-control-wiring.ps1` —— 结构锁：XAML 里每个 `x:Name` 下拉
  必须在**三条合法路径**之一被接线（`.cs` 直赋 / `FillComboByLoc` / XAML 属性），
  带反控（白名单外 combo ≥ 8，防提取器空跑）与 `RawColorTargetCombo` 点名锁。
  变异验证：删掉该控件的初始选中 + 处理器 ⇒ **77/0 → 73/4 转红**；恢复 ⇒ **77/0**。
- **`--raw-color-target rec709` 与显式目标色域同时给出时，不再被静默丢弃**（P1）：
  `rawUserChoseTarget` 门会挡住整块默认档逻辑（含 `rec709`），旧日志只说「用户已指定目标色域 ⇒
  保留用户配置」、**一个字都不提 rec709** ⇒ 用户以为 `rec709` 生效了，实际被丢弃，
  且与 `CliParser` 帮助文本（"覆盖容器能力"）矛盾。语义裁定**用户显式目标优先**（不改既有优先级），
  但**必须点名冲突**并给出可执行建议（去掉显式目标色域参数）。⚠ 仅 `rec709` 有冲突：
  `rec2020` 即默认档、`auto` 的作用域只在 TIFF 那条 SDR 例外档 ⇒ 二者**不点名**（避免噪声）。
- **动图回退路径的克隆漏抄 3 个字段（P1，已修）**：`CloneOptionsForFfmpeg` 逐字段手抄，
  漏了本批新增的 `ColorSourceDeclPrimaries/Trc` 与 `RawColorTarget`（另有既有的 `ColorFromRawDefault`）。
  不补 ⇒ 动图回退时 `ColorSourceDecl*` 为空 ⇒ `BuildColorArgsSplit` 回落到**拿
  `ColorPrimaries/ColorTrc`（现为输出目标）当 `-i` 前输入声明**的分支 —— 正是这对新字段要消灭的缺陷
  ⇒ 修复此前只覆盖非动图路径。现已补齐 4 个字段。

**🔧 行为变更（HDR→SDR 色调映射被静默跳过时**如实点名**，2026-10-04）**

- **无 HDR 余量时不再"静默 off"，而是出声说明"这是恒等、不是丢弃你的请求"**。
  机制：`ToneMapParams.Active = Mode != None && Headroom > 1+1e-6`，而 `Headroom = PeakNits/SdrWhiteNits`；
  当**整帧实测内容峰值 ≤ SDR 参考白（203nit）**时，`ApplyMeasuredPeak` 的钳制把 `PeakNits` 拉到正好 203
  ⇒ `Headroom == 1.0` ⇒ `Active=false` ⇒ 内核 `toneOn=false` ⇒ **用户显式 `--color-tone-map hable` 整段不执行**。
  ⚠ 这在数学上**是正确的**（无余量时 Hable 在该区间恒等），所以**没有改算法**；
  但此前日志自相矛盾（同一份日志里一处打 `tonemap=off`、另一处打 `tonemap=Hable`）⇒ **无法归因**。
  现新增一条点名日志：`⚠️ 实测内容峰值 199nit ≤ SDR 参考白 203nit ⇒ 本图无 HDR 余量，色调映射（Hable）
  在此为**恒等**、按无余量直通处理（**不是**丢弃用户请求；Headroom=1.00）`。
- **新增「内核状态」审计日志**（可审计性缺口）：HLG 的 BT.2100 OOTF 是否真的施加，**此前任何日志都拿不到**
  （排查只能靠反推，曾导致误判）。现每次输出源/目标曲线名、`HLG源OOTF=开/关(γ)`、`HLG目标逆OOTF=开/关`、
  `tonemap` 的**模式 / 激活 / headroom / 采用峰值**。⚠ 模式与激活**分开打**：`激活=否` 有
  「用户没要」与「要了但本图无余量⇒恒等」两种相反含义，只打一个无法区分。
- ⚠ 附带**记账诚实化**（文案，非功能）：计划层 `Backend=H2(FfmpegFilter)` 目前**全仓无执行体**
  （实际恒由 H1 进程内内核兑现），原日志单方面声称"由 zscale 执行"与事实不符；现如实加注
  `[⚠ 本档暂无 H2 执行体，实际由 H1 进程内内核兑现（记账项）]`。**真正的 H2 执行支属独立任务**。

**🔧 行为变更（AVIF 增益图主图的 range 标签，2026-10-03）**

- **AVIF 增益图产物的主图 range 标签不再被写死为 full**（`IsoBmffGainMapWriter.PatchColr`）：此前 `PatchColr`
  按调用方参数**改写**底图 `colr` 盒的 `full_range` 位，且 `Build()` 的 `baseFullRangeFallback` 默认 `true`（full）
  ⇒ **每条 AVIF 增益图产物的主图**都被贴上 full range 标签，而像素实为 **limited/tv**（ffmpeg 实产 `color_range=tv`、
  容器内 `colr` 末字节 `0x00`）⇒ 下游按 full 解读会把 Y∈[16,235] 当成 [0,255]，表现为**黑阶抬起、对比度压缩**。
  现改为**只读继承底图原 `colr` 的 `full_range` 位**（新增 `ReadNclxFullRange`），默认兜底值 `true → false`
  （limited/tv，与 ffmpeg 实产一致）；底图自带 nclx 时一律以原 `colr` 为准，且继承是**双向**的
  （底图真为 full 时仍写 full）。
  ⚠ 这是**已交付产物的标签发生变化**：此前产出的 AVIF 增益图文件，其主图 range 标注与像素不符 ⇒ 需重新导出。
  永久锁：新增 `ServiceProbe avifgm` 模式（默认清单第 25 个），端到端校验产物主图 `colr` 末字节与底图一致
  （三段：① 单元级反射直调 `PatchColr`，验证只读继承且双向；② `Build` 的 `baseFullRangeFallback` 默认值必须 `false`；
  ③ 真 ffmpeg 编 tv 底图经产品写出器后，产物底图 `colr` 仍为 `0x00`）。

**✨ 新增**

- **缩略图（EXIF IFD1）：`--thumbnail` / `--thumbnail-size` / `--thumbnail-quality`**。高级编码面板加一只
  `ThumbnailPanel`（勾选 + 长边 + 质量），只对**实测能兑现**的容器开放：`jpg / png / apng / webp / avif / jxl` 六格
  （判据 = 写完能用 `exiftool -b -ThumbnailImage` **取回与 `ThumbnailLength` 等长的图像数据**，apng 另用
  `cjxl`+`jxlinfo` 做第二个独立读者交叉核过：两者同为 2230 B，而 ffmpeg 造的悬空件只有 250 B）；
  `tiff / gif / jxr / dng` 实测均被 exiftool 拒（「0 image files updated」**而退出码仍是 0** ⇒ 只看 rc 会假绿），
  勾选状态下走这些格式会**出声拒绝**而非静默出一张没缩略图的图。GIF 结构上没有 EXIF 槽位，JXR 收得下 ICC 却收不下 IFD1。
  实现是**后置单通道**：从**最终产物**缩一张 8-bit JPEG（`scale` 两维都钳长边、只缩不放、取偶），
  再走 `exiftool -ThumbnailImage<=` 嵌入 ⇒ 不碰 cjxl/avifenc 命令行，也不新增第二份探测口径。
  调用点收在**元数据阶段**（`RestoreMetadataAsync` 内、色彩后置之前），维持本仓「元数据先写、
  色彩标签最后定」的不变量；`StripAll` / `StripExifAll` 时缩略图**让位**（隐私不能让新功能破口）。
  门禁：新增 `ServiceProbe thumbnail` 模式 **40/0**（2026-10-02 本机实测，10 s；两次变异验牙
  `M1 33/7`、`M2 38/2`），已接进 `$Probes` 默认清单（第 23 个 mode）。
  ⚠ **未判**：缩略图在各查看器里是否**显示**（本机未在资源管理器/第三方 viewer 里逐项看过）；
  广色域产物的小预览因 EXIF 无 ICC 槽位会按 sRGB 解读而略欠饱和。

**🐛 修复**

- **U1 前半｜携带增益图的 JPEG 不再被算成"免解码重封装"**：源 JPEG 内含 Ultra HDR / ISO 21496-1 增益图时，
  `--lossless_jpeg=1` 的"无损"宣称会**静默退化**成 float 重编码 —— 增益图被抹平、原 JPEG 再也取不回来，
  而日志照常报"无损"。单一裁决点 `CjxlService.UsesLosslessJpegRewrap` 从 3 条加到 **5 条**
  （新增"源不携带增益图"“未强制模块化"；增益图由 `GainMapDecoder.JpegContainer` 读文件头 256 KB 判定，
  带 512 项按路径缓存）。判据补在**这个谓词**而不是只补在命令行里，是因为它同时决定两件事：
  命令行发不发 `--lossless_jpeg=1`，**以及**元数据恢复要不要把源的取向标签带走 —— 漏掉它，一条
  "像素其实已被解成 float"的路线仍会被当作"像素一个没动"而保留 `Orientation=8` = 查看器二次旋转
  （A-28 的同族）。`BuildCjxlArguments` 另加一条播报，点名"这份 JPEG 带增益图 ⇒ 不走无损重封装"。
- **U1 后半｜float JXL 输入不再静默失败**：`djxl` 的 PPM/PNM 输出不支持 float 图像 ⇒ 中转必然非零退出，
  旧代码在这里 `return false`（任务标失败、不给第二条路）。现改走 **ffmpeg 直读 `.jxl`**，
  终态串点名用的是哪条路（`已完成 (ffmpeg 直读 JXL)`），失败时把两个退出码都报出来。
- **U5｜`--jxl-modular` 从空枪接成实参**：该选项此前被 UI 采集、进模型、再不被任何消费者读取 ⇒
  勾了等于没勾。现在发 `--modular=1`，且它与 jbrd 无损是**结构互斥**的（jbrd 依赖 varloss 通道），
  两者同时给出时 modular 获胜并播报"这一把覆盖了无损重封装"。
- **U4b｜libaom-av1 承接不了的 tune 档位不再静默丢（同日补齐第二半）**：`--avif-tune MS_SSIM`（SVT 独有）走 libaom 时
  旧实现**既不发 tune 参数、也不说一句** ⇒ `rc=0`、产物照常出，用户以为调了（这是从代码直接可证的：
  该值折成 `ms_ssim` 后落进 switch 的空档）。现按本仓既有原则"不可用要显式播报"打印原因与可用档位；
  用户没选（折成空串）不播报，免得把"没选"说成"失败"。
  **第二半**是同一个洞的另一半：`NormalizeTuneToken` 此前把**认不出**的显示串也折成空串，
  而空串同时是"没选/选了默认档" ⇒ `--avif-tune film` 这类越界值到了分发层也是"不发也不说"；
  另外那个 switch 只有 libaom 与 SVT 两支 ⇒ 硬件 AVIF 后端（nvenc/qsv/amf/vaapi）上任何已选 tune
  都被整支跳过。⚠ 这条**面板直接可达**：那把 tune 下拉的默认选中项是 `avif.tune.iq`
  （`MainWindow.xaml.cs:916-918`，`FillComboByLoc(…, 4, …)`），而它人在 `LibaomAvifPanel` 里
  （`MainWindow.xaml:551-555`）—— 换到硬件后端后面板被藏起来、采集侧却仍按它的 `SelectedItem` 取值
  （`MainWindow.xaml.cs:2840`，只受"高级编码选项"总开关管）⇒ 用户什么都没"选"，`tune=IQ` 就已经
  被静默吞掉了；旧预设回放同理（`Models/PresetData.cs:168` 带 `EncoderName`）。
  **CLI 到不了这一支**：`-e/--encoder` 收的是 EncoderBackend 枚举，没有任何旗标能设
  `FfmpegOptions.Encoder`；传 `-e av1_nvenc` 会按既有约定**硬失败**（`未知编码器: av1_nvenc`、
  rc≠0、零产物 —— 实测 2026-10-02，`tests/output/t84/nvenc_probe.err`）。
  现在：默认档与空串才返回空串，其余认不出的原样返回并由分发层点名；tune switch 之后另加
  一条中心播报，兜住"这条后端整支没有 tune 通路"的形状。
  判据 = 旋钮活性套件（清单第 65 条）的 **N 段命名臂**：不可表达的值要么非零退出、要么有播报，
  只有"`rc=0` 且全程没一句话"才判红（本批新增 `--avif-tune film` 一臂）。
  ⚠ **诚实声明**：硬件后端那一支的播报**目前没有闸内判据**（CLI 走不到，只有 GUI 采集/预设回放到得了；
  我试过用 `-e av1_nvenc` 写一臂，量出来的是"无效后端值硬失败"而不是这条播报 ⇒ 已把那条臂撤掉）。
  ⇒ 登记为 §5.2 的缺口项，补法与命令写在 `docs/HANDOVER_2026-10-02.md`。

**✅ 测试**

- **`ServiceProbe` 新增 8-bit 降位恒等断言**（`PROBE RESULT: pass=39 fail=0`）：8-bit 源经 `format=rgb48le`
  升位后的码值恒为 **257 的整数倍**（这正是"可精确还原"的前提），断言把 256 级斜坡按 `v*257` 直接摆进 16-bit
  缓冲、再过内核的 16→8 出口，要求**逐码值恒等**；扫 16 个抖动相位 × {解析式, 表驱动} 两条出口，
  实测最大偏差 **0/255**。带两条反真空对照（夹具与产物都须是满值域斜坡、去重数 ≥250；与 `want+1` 比的
  最小偏差须恰为 1 —— 读到 0 就说明这条恒等判据其实没在比东西）。
  ⇒ 这条把 #12（`BayerCenter` 居中）从"读过代码认为它对"变成**有断言背书** —— 其实现随 v1.6.0 已出货，
  本条补的是判据。旧写法减 `2/16` 会让 16 相位里的 6 个把本可精确表示的码值抬 +1。
- **首批 L3 判据从 gitignored 目录迁入受管清单（60 → 65）**：`t69/pkg-smoke3`、`t76/jbrd-e2e`、
  `t76/orientation-rewrap`、`t77/gainmap-thirdparty`、`t79/knob-liveness` 此前只活在 `tests/output/`
  （`.gitignore:78`）⇒ 一次 `git clean -xdf` 就没了，也不在任何轮里被跑。现全部落 `tests/scripts/`：
  路径改为运行时推导（`$PSScriptRoot`），默认被测 = **刚构建的 Release 产物**（每轮都跑，缺则拒绝跑、
  不回退 Debug），设 `$env:PKG_VER` 时才升 L3 打出货包；包不在位或包内 `ProductVersion` 与期望不符
  ⇒ `exit 2` 且**不产出任何读数**（防"beta4 的读数打在 beta3 包上"）。

### v1.6.0-beta3 (2026-10-01) — 两台"假绿机器"修掉 + 首批打出货包（L3）的判据；含 09-30 的取向标签与几何探测批次

> **谱系（重要，别把两版当成两次行为变更）**：`src/` 下自 beta2 出包（10-01 08:23）后**零个产品源文件被改动**
> （`find src \( -name '*.cs' -o -name '*.xaml' \) -newermt "2026-10-01 08:23"` 实测命中 **0**）⇒
> **beta3 与 beta2 的产品行为差异只有版本号一处**。DLL 指纹确实变了
> （`8FF98B12BE0B71CD` → `41b44697a8289d44`），原因正是版本串被编译进 assembly metadata，
> 不是代码变更 —— 这一点别拿指纹当"改了实现"的证据。本批其余变化全在测试/门禁/文档侧。
> 下面「2026-09-30 第二段」那组取向标签/几何探测改动**已由 beta2 包携带**，本条是把它正式计入版本记录。

**🐛 修复（全部在测试/门禁侧，产品行为未变）**

- **35 个门禁的"构建类型标注"恒假**（40 处）：标注行用 `-like '*\Debug\*'` 去比一条**正斜杠**拼出来的路径
  ⇒ 永不命中，于是 `Release 缺 ⇒ 静默换 Debug` 这条回退在日志里被写成 `(Release)`。
  实测抓到一条 `PASS=22 FAIL=0` 的门禁，被测的是 `09-30 22:11` 的 Debug 产物（早于本批所有改动）。
  模式改为同时认两种分隔符 `'*[/\\]Debug[/\\]*'`（PS 5.1 / 7 双宿主实测语义）。
- **整轮不再容忍"被测产物缺失"**：`bin/` 在 `.gitignore` 里 ⇒ 产物被外部构建打回时 git 完全看不见；
  STALE 闸原先只比 mtime 且用 `-and` 短路，产物为 `$null` 时整条判据被跳过。现补 5 条**缺席即拒跑**，
  并把被测产物指纹钉进日志头（`artifact-sha16: FfmpegGui.dll=… FfmpegGui.exe=… …`），
  取代"人工在结论里抄 DLL 前 16 位"的旧约定。本轮整轮 **83 步全部通过**，
  绑定 `FfmpegGui.dll=8FF98B12BE0B71CD`（与出货包内那份同指纹）。

**✅ 测试（此前清单里 L3=0：没有一条门禁打的是出货包）**

- 新增五套**产物级/出货包**判据：`t76/jbrd-e2e.ps1`（JPEG↔JXL 无损互转换，**89/2**，含逐字节往返、
  反真空、三类参数冲突、后端翻转、手工独立参照）、`t76/orientation-rewrap.ps1`（取向标签 × 免解码重封装，14/0）、
  `t77/gainmap-thirdparty.ps1`（**用 libultrahdr 自己认证 Ultra HDR** 并把文件里的逐项数值与产品声明的
  log2 余量对账，13/0；此前 GainMap 数值只从产品自己的日志正则取，属 L1）、
  `t69/pkg-smoke3.ps1`（包级冒烟 17/0）、`t79/knob-liveness.ps1`（**逐格式高级编码选项"活性"实测**，
  18 臂 = 活 15 / 死 1 / 被拒 1 / 未判 1）。
- 台账全文见 **`docs/PIPELINE_TEST_AUDIT_2026-10-01.md`**：证据等级分类（60 条 = L3 0 / L2+ 24 / L2 17 / L1 19）、
  逐格式"缺失 / 不可用 / 死控件"矩阵（含 5 个本构建根本不存在的编码器候选名）、应覆盖范围建议。

**🐛 已知未修（本轮新抓，都有复现）**

- **增益图 JPEG → JXL**：`--lossless_jpeg=1` 对带 MPF/APP2 的 JPEG **静默退化**成
  `lossy, 32-bit float`（应点名"做不到"），且该产物**取不回来**（`djxl` 路 0 产物、rc=1）。
- **`--jxl-modular`** 在 cjxl 后端**两端都不下发**（ffmpeg-libjxl 路线有效）⇒ 同一选项两条通路一条活一条静默死。
- **`--avif-tune` 域外值被静默丢**（白名单外返回空串，不报错也不播报）。

**🐛 修复（打包工具侧：一个能产出"残缺发行件"的 fail-open）**

- **`pack.ps1` 在清理旧输出目录失败时不中止**：`Remove-Item` 报"文件被另一进程占用"后脚本继续走压缩，
  照样打印 `✅ 压缩完成` 与 `🎉 全部 2 个版本打包完成!`。实测该次磁盘上的产物目录只剩 **58 个文件**
  （`PLAN/exiftool/`、`PLAN/artifacts/` 全缺），而归档却是完整的 580 文件 ⇒ 目录与归档两种状态并存。
  现：① 清理失败即 `throw`（绝不拿旧目录出包）；② 压缩**前**加完整性闸 —— 必需成员逐项 `Test-Path`
  （`FfmpegGui.exe`/三份法律文件/`licenses/`，完整版再加 ffmpeg、cjxl、djxl、jxlinfo、exiftool、
  JxrEncApp、JxrDecApp、avifenc、dngtool 与四个 PLAN 子目录）+ 总文件数门槛（full ≥ 560、app ≥ 8），
  不达标直接拒绝出包。本次两档均通过并打印 `完整性闸通过：17 / 580 个文件`。
- **新增独立出包验收 `tests/output/t83/verify-package.ps1`**（16/0）：不信脚本自己打的"完成"，
  验归档条目数、必需成员、**目录与归档对账**、六件工具与仓内 `publish/PLAN` 逐字节同指纹、包内 `ProductVersion`。
- ⚠ 取证口径教训（全文见 `docs/PIPELINE_TEST_AUDIT_2026-10-01.md §7.2`）：`7z l` 用**反斜杠**打印路径，
  拿正斜杠去 grep 会让六件工具恒 0 命中 —— 我因此一度误报"beta3 包里缺 exiftool/artifacts"。
  缺席类结论必须先对已知存在的一条命中过才算数。

**🐛 修复（本批第二段：取向标签与几何探测，2026-09-30）**

- **手机/相机直出的 TIFF（`Orientation=8`）转 JXL/PNG 会产出"错位条纹"图**：ffmpeg 对取向标签会
  **自动旋正**（实测：6000×4000 的 16-bit TIFF，解码帧挂 `displaymatrix rotation=90` ⇒ 实际是 4000×6000），
  而色彩引擎读的是 `ffprobe stream=width,height`（= **coded** 6000×4000）⇒ 编码段用未旋正的几何去声明
  已旋正的像素，**每一行都被错位重排**。实测该产物 vs 真值 **PSNR 7.97 dB**；把同一段像素改按 4000×6000
  重排再旋回则 **inf**（逐字节等）⇒ 错的是几何标注，与 JXL 无关（PNG 出口同样 7.97 dB），走「最长边限制」
  时反而正常（中继产物 coded 与显示已一致）。**与目标格式无关，legacy 直通路线一直是正确的。**
- **质量分析对这类图两头都错**：预检比的也是 coded 尺寸 ⇒ ①对**正确**的产物直接报
  「源图 (6000x4000) 与输出图 (4000x6000) 分辨率不一致」而拒绝对拍；②对**几何错**的产物预检反而通过，
  最后只把 ffmpeg 的报错尾巴丢给用户。现预检与帧长计算统一按**显示**尺寸，报错文案点名"含取向旋正"。
- **宽高探测在仓库里有四份实现，全部只读 coded 尺寸**（色彩引擎 / GainMap 解码 / 质量分析 / 队列的
  GainMap 专用管线）⇒ 修一处漏三处。现统一到一个 `ImageGeometry`（coded 尺寸 + 帧级 `displaymatrix`
  旋转角，±90 交换宽高），并由结构锁禁止再长出第五份。
- **修好像素后仍会横过来：元数据恢复把源的 `Orientation` 抄到了已旋正的产物上**——两条恢复通路（`-all:all` 全量复制与安全模式 `-EXIF:all`）都不排除该标签，实测对 4000×6000 的无标签产物跑一次恢复 ⇒ 产物读回 `Orientation : 8` ⇒ 合规查看器**再转一次**（像素对、标签错）。现两条通路都剥掉它；唯一例外是 **JPEG→JXL 免解码重封装**（像素原样搬 DCT 系数 ⇒ 标签仍然成立、必须保留），该判据与 cjxl 命令行里 `--lossless_jpeg=1` 的判据是同一份实现。⚠ 排除式形态是量出来的：照抄 GPS/XMP 的组通配写成 `--Orientation:all` **实测不生效**。
- **解码产物的长度自检由"下界"改为"精确等式"**：旧写法 `rawLen < w*h*6` 对转置**完全盲**
  （旋正前后字节数恒等），是本次缺陷能静默出厂的直接原因之一。

**🧪 测试**

- 新增探针 `ServiceProbe orientmeta`（8 条）：M1/M3 两条恢复通路各自剥标签、M2 控制臂（Make/Model 必须仍到产物，
  否则"整块复制没跑"会让 M1 假绿）、M4 反证臂（重封装时标签必须留得住）、M5 判据三格；
  并入 `verify-geometry-orientation.ps1` 第 ⑥ 段 + 三条结构锁。变异验牙：排除式退回空串 ⇒ `pass=6 fail=2`。


- 新增门禁 `verify-geometry-orientation.ps1` **18/0**（配套探针 `ServiceProbe orientation` 15 条）：
  夹具自检（coded 64×32 而 `rotation` 必须 90 ⇒ 两口径轴向不同才有效）、16-bit 出口与独立参照
  **逐字节等**、8-bit 出口 ≥45 dB、`+最长边限制 16` 时滤镜必须是纵向分支 `scale=-2:16` 且产出 8×16、
  无标签负控不得凭空旋转。⚠ 变异验牙：把旋转补偿改回恒等（= 退回 coded）⇒ **7 条 FAIL**。
- 新增结构锁 `_probe-geometry-single-source-scan.ps1`（清单第 59 条）；红/绿两态退出码 1/0 均经实测。
- **把 `GainMapTestHost` 全量套件接进门禁清单**（第 60 条 `verify-gainmap-host.ps1`，并补 STALE 第 ⑤ 对）：
  该宿主的 exe 此前**不被任何门禁执行**，于是 2026-09-20「SDR ⇒ 普通 JPEG」裁定作废的 4 条 `sdr` 格期望
  在树里红了 10 天无人被拦。测试期望已按裁定换成 **6 条更严的契约断言**（降级必须点名、产物必须是完整
  JPEG、**不得**残留 MPImage2/hdrgm、底图尺寸不得变、解码器必须判为**非 UltraHDR**）⇒ 套件 **86/0**、新门禁 **14/0**（变异验牙：禁掉零余量分支 ⇒ `PASS=3 FAIL=11`）。**产物侧无改动**——那 4 条是测试写旧了。
- 另补**取向标签（`Orientation=8`）两条用例**（`E1` 九条 + `E2` 八条 ⇒ 套件 **103/0**、门禁 **18/0**）：`E1` 钉 GainMap 解码走**显示**几何（自带反证臂：显示参照 46.22 dB vs coded 步长重排 12.95 dB），`E2` 钉质量分析对取向源不再误拒、且 `E2g2` 保证**真**轴向不一致仍被拒（挡住"用放宽判据换绿灯"）。

### v1.6.0-beta2 (2026-09-30) — cjxl 三项修复：自动光子噪声端到端 / 无损体积（16-bit 载体）/ JPEG→JXL 重封装激活

**🐛 修复**

- **勾了「自动读取 EXIF ISO」的 JXL 任务在默认路线上必失败**：`--photon_noise_iso` 的 UI 预览占位串 `auto`
  被直接发给 cjxl（它的解析器只吃浮点，`ParseFloat && >= 0`）⇒ 编码器在读 stdin 之前就退出 1、零产物，
  界面停在「处理中」，30 分钟后只报「超时或已取消」。根因是「从 EXIF 解析 ISO」这一步内联在旧的分派分支里，
  引擎接管后那条分支不再执行 ⇒ 解析上提到分叉之前，三条 cjxl 出口共用一份已解析参数；
  命令行构造器另加 fail-closed 兜底（真执行时宁可省略该 flag 也绝不发占位串，并点名原因）。
- **无损（distance=0）叠加光子噪声会静默破坏逐比特无损**：实测 891×981 16-bit，`-d 0` 往返逐字节相同，
  而 `-d 0 --photon_noise_iso=400` 有 **99.46%** 的 16-bit 样本偏离源（平均偏差 30875/65535），
  而 jxlinfo 对两者都报 `(possibly) lossless`（噪声由解码端按帧头参数合成，体积只多 10 B ⇒ 从文件大小查不出来）
  ⇒ 该组合不再发给编码器；面板上勾选无损时光子噪声两项置灰（撤掉无损即恢复，不吞用户意图）。
- **外部编码器提前退出后不再挂 30 分钟**：全仓 **5 条**双进程管道（引擎 cjxl 出口、传统外部编码器管道、
  djxl→cjxl、djxl→ffmpeg、djxl→cjpegli）统一为同一契约 —— 传输一失败就杀掉写侧进程（写侧会永久堵在
  无人读的 stdout 上），且**半截流不再可能被算成功**（原先两条 djxl 管道只看读侧退出码，
  传输抛异常也能判「已完成」并恢复元数据）；异常文本带上编码器自己的 stderr —— 此前用户看到的是
  broken pipe 这个症状，不是真因。`verify-color-wiring.ps1 (10h)` 逐条锁这套要求，并带一条
  「进程→进程管道条数」发现闸（新增第 6 条而没入表 ⇒ 先红）。

- **8-bit 源的无损 JPEG XL 被按 16-bit 交付，产物比源 PNG 还大**：引擎的直通/携带计划恒用 16-bit
  承载（那是**中间件**精度），而 cjxl 出口把它当成了**交付**样本深度 ⇒ 同一份像素 8-bit 交付
  11,485.5 kB、16-bit 交付 **20,233.6 kB（+76.2%）**，对源 PNG（12,163.9 kB）从"小 6%"变成"大 66%"。
  修复在出口：PPM/PAM 的样本深度改按 `plan.TargetBitDepth` + 容器自己的 `MapPixFmt` 取档，
  降位交给 ffmpeg 的 `format=rgb24` 做（实测逐比特精确）。
  ⚠ 弯路记一笔：先试过在规划层把直通支改成 8-bit，结果引擎内核 `EncodeTo8` 的
  `code16/65535*255` 在 float 下对 ×257 码值不是恒等（0..91 恒等、92 起约半数偏低 1）
  ⇒ **把无损改成了 ±1 有损**。同一份素材 A/B（旧二进制当对照臂）：**8,206 kB → 4,584 kB（−44.1%）**，
  两侧往返都逐比特相同。
- **JPEG→JPEG XL 无损快速重封装（jbrd）从未被激活**：三道独立失效叠加——数据模型默认 `false` +
  采集式「面板不可见 ⇒ false」+ 与一只**默认勾着**的「保留 Ultra HDR 增益图」无条件相与 ⇒
  默认配置下 JPEG→JXL 走的其实是 `-d 3.8` 的**有损**像素重编码（用户以为拿到无损），
  而全仓 95 个门禁脚本没有一条问过"app 自己发没发 `--lossless_jpeg=1`"。
  现在：**开关默认启用**（`FfmpegOptions.DefaultJxlLosslessJpeg = true`），JPEG 输入 + JXL 输出
  一律优先重封装；实测产物 3,042 kB / 源 JPEG 3,209 kB（0.95×），jxlinfo 报
  `JPEG bitstream reconstruction data available`。
  同时把「开关」与「本次有效值」分成两件事（有效值必须与"输入真是 JPEG"相与，否则
  `ImageEncoderArgs` 会把 **PNG→JXL 整批误挡出色彩引擎**——它只看布尔、看不到输入格式）。
- **JPEG 与 JPEG XL 两格共用同一只「无损重压缩 JPEG」开关**（新面板 `JxlLosslessJpegPanel`，
  与 `JpegGainMapPanel` 同一条理由放在按格式切换的面板之外；两只控件 = 两个真值）。
- **开关默认启用后，`-e Ffmpeg` 后端的质量档被 `-distance 0` 整条吞掉**：那条传统管线特例把
  「用户要 jbrd」翻译成「恒发 `-distance 0`」，而后端根本做不到重封装 ⇒ 同一 JPEG 在
  `q30/q50/q75/q90` 四档产物**逐字节同尺寸**（59,685 B，取证 `tests/output/t70/`）——滑块动了、产物不动。
  现在删除该特例，jxl 的质量档一律走 `BuildJxlOptions` 这一根天平（探针 `qa-①` 锁 q30⇒`-d 10.5`、
  q90⇒`-d 1.5`），「这个后端做不到 jbrd」改由任务日志点名，而不是用一个参数冒充。
- **同一类「中间件精度被当成交付深度」的缺陷在 JXR 出口也存在**：中转容器、`-pix_fmt`、TIFF 附加项
  三处都按 `plan.OutBitDepth` 选档 ⇒ 8-bit 素材也被按 16-bit 交付。同素材 A/B（**旧发布包当对照臂**，
  取证 `tests/output/t71/jxr-exact.ps1`）：**877.2 kB → 186.8 kB（−78.7%）**，两侧解码回来
  **逐比特相同** ⇒ 改的是载体档位，不是像素。
- 顺手两处不诚实：`生成命令` 按钮此前**无条件**打印 `--lossless_jpeg=1`（不看开关、不看质量档，
  是一条永远不会执行的命令）⇒ 改与实跑同一个构造器；`-e Ffmpeg` 后端做不到 jbrd 此前只写在
  源码注释里 ⇒ 现在打进任务日志。

**🧪 门禁**（每组都做过变异验牙）

- `ServiceProbe wire` +7 条：命令行构造规则（不发 `auto`、预览保留 `auto`、distance=0 不发噪声、正控）
  ＋ `qa-①②③` 三条质量轴（开关开着也不吞质量档、真要无损由 `Lossless` 决定、`-modular` 跟着单一真值）
- `verify-color-wiring.ps1` 新增 `(10g)` 段 +9 条（真产品 CLI 端到端 + 三条源码结构锁）、
  `(10h)` 段（5 条双进程管道的杀写侧/半截流不判成功）、`(10j)` 段 +3 条（cjxl/JXR 出口的交付档取自
  `TargetBitDepth` 而非中间件档）
- `UiTestHost` 新增 `J9d-a~d` +4 条（无损/非无损下光子噪声控件的可用性状态机）、`J16a/b`（共用开关面板的采集）
- `verify-jxl-codestream-route.ps1` 新增 `⑫`（4 条）：jbrd 的**文件级**判据 —— JPEG→JXL→JPEG 与源
  **逐字节相同**（实测同一 SHA256 前 16 位 19EA0030240ACB77），并带反真空臂（显式关掉 jbrd ⇒ 往返
  **不再**逐字节相同）。此前全仓只判过"正向产物含 reconstruction 盒"，从没比过往返文件本身。
- `verify-color-wiring.ps1` 新增 `(12)`（8 条 ⇒ 该门 140/0）：取向自洽 —— 先自检夹具（coded=640x480 且
  Orientation=8，不成立就整段判红而不给绿），再判 jpg/png/webp 三格"像素被旋正 ⇒ 标签必须丢"、
  jxl(jbrd) 一格"像素没动 ⇒ 取向必须被带走"，最后一格反真空（jxl 关掉 jbrd ⇒ 标签反过来必须丢）。
  ⚠ 该段第一版用 `ffprobe` 读 JXL 尺寸 ⇒ 假红一条：ffprobe 对 JXL 返回的是**显示**尺寸（它自己应用了
  容器 Orientation），coded 尺寸只能从 `jxlinfo` 第一行读；改用后者后同一条判据成立。
- `verify-jxl-codestream-route.ps1` 新增 `⑩`（app 自己发没发 `--lossless_jpeg=1`，含 jxlinfo 独立读回 +
  PNG 输入负控 + XAML 单份结构锁）与 `⑪`（`EncoderUnsupportedSetting` 的 jxl 格首次被**真跑**驱动：
  四条臂两两只差一个变量 —— G1↔G3 差输入扩展名、G1↔G4 差开关值，故拦截判据"吃输入、也吃那个值"
  不需要改源码做变异就能证伪）
- `_lib-reject.ps1`：**26 处 `file:line` 定位重新锚到当前树**（`ColorVerdict.cs`/`ColorEngineRouter.cs`/
  `ColorStrategyPlanning.cs` 都漂移过 ⇒ 自检由 34/6 回到 **40/0**，变异臂 `pass=35 fail=6` 与文件头声明一致）。
  ⚠ 该库**不在 60 条门禁清单内**（`_lib-*` 只被 dot-source），所以它的定位漂移不会让任何整轮变红 ——
  这条事实已写进其 NOTES N7，并顺手更正 `EncoderUnsupportedSetting` 的 jxl 子格前置条件（需 JPEG 输入）。
- **同批附带修掉一处"假文案"（打包冒烟实测抓到）**：JXR 出口的进度播报与失败异常都用 `out8`（盘上中间件
  档位）判断中转容器，而容器实际由 `deliver8`（交付档位）选 ⇒ 8-bit 直通源写的是 `in.bmp`，日志却说
  「raw → TIFF」。同一段里两个谓词各说一件事，正是本仓反复出现的"两处独立推导"形状。
  现在两处都读 `deliver8`，并由 `verify-color-wiring.ps1 (11)` 新增一条判据钉住
  （**播报的容器名必须与命令行的中转文件名一致**）。
- **⚠ 本包曾带一处取向回归，已由产物级测试抓到并修掉（2026-10-01）**：上面那条"开关默认启用"把
  `JxlLosslessJpeg` 的**有效值**在**所有** JPEG 输入上都置成了 true，而同一个布尔又被元数据恢复当作
  「这次像素没动」的唯一判据（`CjxlService.UsesLosslessJpegRewrap` 当时只与"输入是 JPEG"）⇒
  **JPEG→JPEG/PNG/WebP/AVIF** 也自认"没动像素"，把源的 `Orientation=8` 留在已被解码器旋正的像素上
  ⇒ 查看器二次旋转。出货包实测（源 coded=640×480 / Orientation=8）：四格产物 coded=480×640 且
  标签仍为 8。修法是给该判据与两处归一各补上"目标格式必须是 jxl"这个本来就隐含在语义里的条件；
  修后四格标签均被丢弃，而 jxl(jbrd) 仍正确带走取向（EXIF=8 且容器 Orientation=8，两者一致）。
- 另两处**未修**、但已被本次审查登记（附复现，见 `docs/ENCODING_OPTIONS_AUDIT_2026-09-26.md` 第六节）：
  ① app 自产的 **HDR/float JXL 回灌失败**：`Ultra HDR JPEG → JXL` 得到 `32-bit float` 的 JXL，
     再转任何目标都死在 `djxl 解码退出码 1`；手跑 `djxl → .png` 成功、`→ .ppm` 报
     `JxlDecoderSetImageOutBitDepth failed`，而随包 ffmpeg 能正常解出 `rgbf32le`
     ⇒ 是反向管道的中间格式选择问题，不是产物坏了。② `--jxl-modular` 在 **cjxl 后端**下被静默丢弃
     （`CjxlService` 里该字段命中 0 次；面板 `JxlFfmpegPanel` 已按后端收窄，所以只有 CLI 这条路会
     拿到"设了但不生效、且一句话都没有"的结果）。
- `verify-color-wiring.ps1` 第 (11) 段与 `verify-jxr-anim-input.ps1` 第 ③ 段是 JXR 改动的**镜像断言**，
  原先钉的是"中转恒 48-bit"：已按新契约重写并**加**了判据（两档 2×2 实测：8-bit 无 alpha `24-bit BGR`／
  16-bit `48-bit RGB`／8-bit alpha `32-bit BGRA`／16-bit alpha `64-bit RGBA`，码表逐字取自 JxrDecApp 自己的
  usage；解码码改由**产物 PixelFormat** 现推，档位再漂时红在"期望 vs 实测不一致"那句，
  而不是红在"产物解不出来"这种会被误读成坏文件的假红）。同批新增体积锚：
  同一素材 8-bit 交付 30,925 B < 16-bit 交付 151,899 B（alpha 格 8,292 B < 81,655 B）。
  两部门禁现 **129/0** 与 **59/0**。

**ℹ️ 本包另含工作树中尚未提交的 `--preserve-structure` 与同批输出冲突防护改动（2026-09-28 那批，非本轮所写）。**

### v1.6.0 (2026-09-28) — 双语完整本地化 + UI 可用性修复 + 全局异常兜底 + 色彩矩阵正确性修复

**🌐 双语本地化补全（i18n）**
- 硬编码中文 **122 → 9** 处（剩余均为动态占位值与语言自称，按设计不迁移）；`<sys:String>` 选项 **67 → 0**
- 新增 `FillComboByLoc` 机制：ComboBox 选项改由 C# 填充，支持语言切换实时刷新
  （⚠ `<sys:String>` 是元素内容，`{ext:Loc}` 在那里不生效，此前整类选项在英文界面下仍是中文）
- 覆盖主窗口 + 6 个独立窗口（ImageDetail / MetadataEditor / PresetManager / FormatFilter / Progress）
- 语言文件 key **223 → 568**，两语言集合始终一致
- 新增结构锁 `_probe-i18n-scan.ps1`（两语言 key 一致性 + XAML 引用完整性），已纳入门禁套件

**🖥️ UI 可用性修复**
- 左侧面板 **276 → 300px**：内容可用宽 ~236 → ~260，消除多处「恰好用满」的临界裁剪
- 修复多处横向 StackPanel + 长文本导致的**静默裁剪**（改为折行 / 拆行）
- `NumericUpDown` 组件级修复：统一字号 13 与 `MinWidth=88`，微调按钮收窄至 18px，把宽度让给数值本身
- 右上角新增 **⚙ 设置菜单**：渲染后端（手动选 GPU）/ 主题 / 语言 / 缓存目录
- 新增 `AppSettings.RenderingMode`（auto / angle / vulkan / software），每种模式都保留软件渲染兜底

**🛡️ 稳定性**
- 新增**全局异常兜底**：订阅 Avalonia `Dispatcher` + `AppDomain` + `TaskScheduler`，
  把 28 处 `async void` 的未处理异常从「进程无声消失」降级为「记录 + 继续」，异常落盘至缓存目录 `crash.log`

**🎨 色彩矩阵正确性修复（2026-09-28）**

- **PQ 传递函数常数修正** — `m1` 由 `2615/16384` 修正为 `2610/16384`（SMPTE ST 2084 标准值）。
  两处实现（`TransferCurve` / `SimdPixelOps`）曾**同时写错**，导致互检式测试必然通过、长期未被发现
- **SMPTE 240M 传递函数修正** — 幂 `0.44 → 0.45`、编码域断点 `0.07611 → 0.0912`（与 zimg / libplacebo 一致）；
  该曲线在 H2 口径黑名单内只走进程内路径，此前无外部参照可校
- **H1 亮度域换算** — 新增编码侧 `EncodeScale`，与解码侧 `LinearScale` 构成完整换算链。修复：
  SDR→PQ **过曝 49×**、PQ↔HLG 亮度差 **10×**、无 tone mapping 的 PQ→SDR 整体 **暗 49×**
- **HLG 目标侧补上 BT.2100 逆向 OOTF** — 48-bit 主循环原先**整段缺失**，float 路径还存在「把归一值当 nits」的错位
- **nits 语义按曲线定义兜底** — PQ/HLG 的「1.0 = 10000 / 1000 nits」不再依赖调用方是否记得传参
- 实测效果：PQ(BT.2020)→sRGB 与 zimg 对拍 **PSNR 7.26dB → 23.20dB**，平均 ΔE **46.5 → 3.30**

**🖼️ GainMap（Ultra HDR / ISO 21496-1）修复**

- **XMP 元数据读取限定增益图命名空间** — 此前按标签后缀匹配，`EXIF:Gamma`（相机 JPEG 常见，典型值 2.2）
  会被误当成增益图 gamma，导致**旧版 Ultra HDR 文件整图增益错乱**
- **底图 SOS 定位失败不再静默产出「假 Ultra HDR」** — 改为宣告失败，不产出自称 Ultra HDR 的普通 JPEG
- **JPEG 段扫描正确处理无长度字段标记**（TEM / RSTn / 填充字节），此前会跳位错乱而找不到 SOS
- **解码健壮性** — 尺寸运算改 `long` 并设单帧像素上限（防整数溢出绕过长度自检）、
  采样索引改按**解码缓冲区**钳位（此前只钳 x1/y1，x0/y0 漏钳）
- **峰值亮度改用 `alternateHdrHeadroom`** — 第三方文件（Adobe 等）不再因 `gainMapMax` 更大而高估峰值

**🧪 测试门禁加固**

- **PQ 绝对锚点**改为 zimg 实测码值（`0.580694` / `0.751812`），容差由 `1/1/3` 收紧到 `0.5/0.5/1.0`，
  使锚点真正能抓住常数级错误（旧锚点码值精度不足 + 容差过松，正是 m1 错误长期存活的原因）
- **修正两处探针绕过生产换算的构造点**（`xcheck` / `hlgwire`）— 此前它们手搓 spec，测的不是真实引擎路径，
  其中一个还把真实缺陷误定性为「已知非缺陷的口径分歧」而永久豁免
- 补充记录：zimg 的 `smpte240m` 与 `bt709` 输出**逐位相同**（均为纯 γ2.4），本仓按 SMPTE 240M-1995 定义式实现，
  与 zimg 形态不同构 —— 已写入代码注释，防止被误「对齐」成 zimg

**✅ 验证**
- 全层网格 **full 360 格全绿**（`PASS=24 FAIL=0`）；`color-strategy` 78/0、`decision-delivery` 84/0、
  `color-wiring` 105/0、`gamut-map` 36/0、`prophoto-faithful` 27/0、`gainmap-managed` 22/0、
  `gainmap-engine` 138/0、`gainmap-isobmff` 52/0
- 探针 `contract` 136/0、`selftest` 36/0、`curve` 44/0、`hlgwire` 3/3；编译 0 警告 0 错误

### v1.5.6 (2026-09-06) — 完整实机测试 + 格式色彩能力约束 + HDR 全链路修复

**🔧 HDR 全链路修复（10 个根因修复）**
- **HDR→TIFF sRGB tonemap 修复** — RGB 原生格式不再跳过 tonemap，TIFF/PNG 16bit HDR→SDR 正确转换
- **iccgen HDR 兼容** — 高位深 YUV 输入前强制 `format=rgb48le`（规避 iccgen 上游 "Not yet implemented" 限制）
- **AVIF 奇数尺寸修复** — zscale 前 `scale=ceil(iw/2)*2:ceil(ih/2)*2` 避免 libzimg 1027 错误
- **GIF→静态目标首帧** — `insertFramesV1` 标记 + `-frames:v 1` 取首帧
- **静态 AVIF→WebP/GIF 两步法** — `IsAnimatedAvifAsync()` 探测动画 AVIF，静态失败回退普通 ffmpeg
- **`-vsync 0` → `-fps_mode passthrough`** — 新版 ffmpeg 兼容
- **RAW 预处理高级色彩注入** — dngtool 线性 TIFF 设置 `UseAdvancedColorParameters=true` + `ColorPrimaries=bt709` + `ColorTrc=linear`
- **DNG HDR→各格式全通** — jpg/png/webp/avif/tiff/jxl 全部通过，色彩元数据正确传递（`rgb48le,linear,bt709`）
- **AnimationLoop 默认值 0→-1** — 防止静态图被当动画处理

**📂 目录结构规范化**
- 根目录散落临时目录清理（`temp_e2e/`、`temp_headless_test/`、`output/`），统一规范到 `tests/output/`
- 一次性诊断脚本（32 个）归档到 `tests/scripts/_archived_diag/`（git 忽略）
- 从 git 索引移除被误跟踪的 40+ 外部工具二进制（`tests/GainMapTestHost/PLAN/`）
- 移除嵌套 git 仓库 gitlink（`tools/src/aom` 等 4 个）
- `.gitignore` 全面重写，覆盖所有二进制/第三方源码/临时产物路径

### v1.5.5 (2026-08-30) — 原生 JXL 转 PNG 管道传输修复

**🐛 管道传输修复（实测驱动）**
- **JXL→PNG/WebP/AVIF/TIFF/GIF 管道 PAM 识别失败** — `djxl` 解码含 alpha 通道的 JXL 时输出 PAM 流，但 ffmpeg 使用 `-f image2pipe` 无法识别 PAM（`Stream #0:0: Video: none, none` / `Could not find codec parameters`）。按流类型改用专用 demuxer：PAM→`pam_pipe`、PPM→`ppm_pipe`，两者均实测 exit=0 正常产出
- **覆盖全部走 `PipeDjxlToFfmpegAsync` 的转换路径** — 无 alpha（PPM）不受影响，含 alpha 的 JXL 全链路修复

**✅ 验证**
- 项目编译通过（0 错误）
- 端到端实测：含 alpha 的 JXL `djxl --output_format=pam` → `ffmpeg -f pam_pipe -i -` → PNG，exit=0，图像正确产出

### v1.5.4 (2026-08-16) — 色彩管线全面修复 + UI 选项生效性审查 + 布局重构

**🎨 色彩管线修复（实测驱动）**
- **色度子采样全位深生效** — 修复 10/12/16-bit 输出恒为 4:2:0 的 Bug（`MapPixFmt` 高位深分支忽略 Chroma），4:4:4/4:2:2 在全部位深下正确映射（libaom 实测 `yuv444p10le`/`yuv422p10le`）
- **PC 范围 TIFF → TV 范围 AVIF 修复** — 输出侧补 `-color_range` 声明，RGB 全范围输入不再被 limited 矩阵压缩（实测 Y 域：pc=10-239 / tv=26-220）
- **TV/PC 范围自动跟随输入** — pix_fmt 推断（RGB/yuvj→pc，yuv limited→tv），输入 TV 范围图片 → 输出 TV，数据零拉伸（PSNR 53dB）
- **AVIF 位深按编码器 clamp** — libaom/NVENC→12-bit，SVT/QSV/AMF→10-bit（防 16-bit 输入编码失败）
- **UI 按编码器过滤选项** — `UpdateChromaBitDepthOptions()`：SVT/QSV/AMF/WebP 仅显示 auto/4:2:0；libaom/NVENC 显示 8/10/12 位深
- **ColorRange 控件按格式隐藏** — 不支持的格式（JPEG/WebP/PNG 等）整组隐藏而非仅禁用，切换格式自动复位 auto

**🔧 选项生效性全面修复（预览与入队行为一致）**
- 新增 TIFF DPI 控件（`TiffDpiBox`，实测 300dpi 正确写入）
- 简洁模式预设补齐字段（cjpegli 后端/PSNR、cjxl 系列、JxlEffort/Modular、WebpCompressionLevel、TiffDpi）
- WebP 无损压缩级别仅无损模式显示

**🎯 默认值与内置预设重做**
- 模型默认值统一：`Chroma=auto`、`StripExifGps=true`、`CjpegliChromaSubsampling=auto`、`CjpegliProgressiveId=2`（渐进实测压缩率更高：体积小 5-38%）
- WebP/TIFF 下拉默认对齐高级面板关闭时的值（picture/lzw）
- 29 个内置预设全面重做：GIF 预设格式修正（原为 JPEG）、SVT/QSV/WebP 色度 444→420（实测仅支持 420）、JXL 色度→auto、极限压缩启用 cjpegli 渐进、PNG 快速存档补无损

**🖥 顶部布局重构**
- FFmpeg 目录 + 输出目录合并一行（Grid 弹性列宽，输出目录 1.4 倍权重）
- 修复 Grid 列错位（输出目录标签曾落入 12px 固定列导致残字/塌陷）
- 窗口默认 1100×850（适配 150% DPI 1080p 屏），右侧区域行比例 2:1:2（队列优先）

**🌍 其他**
- cjpegli 参数适配当前 libjxl 版本（`--fixed_code`/`--noadaptive_quantization`，移除已失效的 `--jpeg_encoder`/`--psnr`）
- 窗口标题版本号自动同步程序集版本（`NormalizeAppTitleVersion`），发版不再遗漏
- UI 测试方法论：UIA 边界框 + 视觉模型（SenseNova 6.8 Flash Lite）交叉验证

### v1.5.3 (2026-08-15) — 原生 PSNR + 目标域质量分析 + SIMD 加速

**📊 .NET 原生 PSNR（替代 ffmpeg psnr filter）**
- 新增 `PsnrCalculator.cs` — 纯 .NET 实现，**无外部依赖**，60MP 大图 **20× 加速**（359ms→17.6ms）
- 自动 dispatch: AVX512BW → AVX2 → SSE2 → 标量回退
- 位深归一化: `MaxValue = (1 << bitsPerSample) - 1`，8/10/16-bit 统一计算
- 多帧语义: `average` = 全局 MSE 聚合，`min`/`max` = 逐帧极值（与 ffmpeg 一致）

**🎯 目标域质量分析（彻底解决跨格式域偏差）**
- RGB 系格式（PNG/TIFF/JXL/APNG/GIF/BMP）→ RGB 域（rgb24/rgb48le）
- YUV 系格式（JPEG/WebP/AVIF/HEIC/JXR）→ YUV 域（yuv444p/yuv444p16le）
- 与 ffmpeg psnr filter **逐位一致（0.0000dB，D37 断言）**
- `scale=out_range=pc` 统一 full range（消除 limited vs full 值域错乱）
- UI 质量分析结果标注 `(RGB)` / `(YUV)` 域

**⚡ GainMap SIMD 加速**
- 新增 `SimdPixelOps.cs` — 4 个热点，实测数据驱动取舍
- `FloatToSrgb8` AVX2 **2.5×**（0.15→0.06ms，1024 项 LUT + gather 插值）
- 已集成 GainMapEncoder（ReinhardToSdr / WriteBgra8PngAsync 批量转换 / ComputeGainMap 灰度）
- 已集成 GainMapDecoder（SrgbToLinearRgba）

### v1.5.2 (2026-08-13) — 管线修复与元数据增强

**🔧 管线修复**
- **修复 ffprobe 色彩字段错位解析** — `-show_entries` 逗号分隔仅最后一个字段生效，实际输出 `pix_fmt,color_space,color_primaries,color_transfer`（无 bits_per_raw_sample），此前 primaries/transfer 一直被交换。修正解析 + 位深解析器重写（yuvj420p→8、yuv420p10le→10、rgb48le→16 全覆盖）
- **修复 RAW 预处理临时目录泄漏** — `raw_{GUID}` 目录任务完成后统一清理
- **JXR 命令显示过期** — 显示实际 PPM/PAM 管道命令

**🖼 编码增强**
- **JPEG XL 无损重封装开关** — 高级选项可独立关闭（关闭时显式 `--lossless_jpeg=0` 重新编码）
- **光子噪声自动 ISO** — 可选从每张输入照片 EXIF 自动读取 ISO（每图独立，比固定值准确）

**🏗 平台**
- **NativeAOT 打包** — 2 版本发布（单文件版 / 完整版含 PLAN），全部 NativeAOT 编译，无需 .NET Runtime
- **PLAN ffmpeg 目录模糊匹配** — 目录名包含 "ffmpeg-full" 即自动识别（如 ffmpeg-full-2026.7.24）

---

### v1.5.1 (2026-07-27) — 色彩管线修复

**🎨 色彩管理修复**
- **修复 SDR→HDR 像素未转换** — 16-bit TIFF 等无元数据输入手动指定 BT.2020 PQ/HLG 时，输出仅有 HDR 标签但像素未做电光转换（画面偏暗）。`BuildColorArgsSplit` 简化模式改为返回实际输入色彩，新增通用目标色域 zscale 转换逻辑
- **修复 JXL→PNG 卡死** — 管道模式下 `inputPath="-"` 被传给 ffprobe 探测函数导致无限阻塞。三个探测函数添加管道守卫
- **HDR→SDR 排除判断** — 简化模式 zscale 转换排除 HDR→SDR 场景（交给 tonemap 处理，避免高光裁剪）

---

### v1.5.0 (2026-07-23) — 正式版

**🎛 编码器与质量**
- **AVIF 深度优化** — libaom 新增 aq-mode（自适应量化，Variance/Complexity）、CDEF 方向增强滤波、帧内块复制(intrabc)、胶片颗粒合成(denoise 0-50)；NVENC 新增 aq-strength(0-15)+空间自适应量化(spatial-aq)；QSV/VAAPI 新增低功耗模式(low_power)
- **硬件编码器 7 档精细预设** — NVENC(p1~p7) / QSV(veryfast~veryslow) / VAAPI(compression_level 1~7) 独立面板，默认最高质量(p7/veryslow/7)
- **29 个内置预设** — 覆盖 AOM×4 / SVT×4 / NVENC×3 / QSV×3 / JPEG LI×3 / JXL×4 / WebP×3 / PNG×2 / TIFF / Ultra HDR / GIF，全部使用最新参数
- **智能默认值** — 不勾选"高级编码选项"即可获得优化输出，所有参数内置高质量默认（cpu-used=4, still-picture=1, aq-mode=variance, huffman=optimal...）
- **PNG 增强** — 6 种预测模式带中文场景说明 + DPI 打印分辨率（默认不设，纯可选）

**🌐 界面与体验**
- **双语界面** — 中文 / English 一键切换，右上角按钮即时生效，JSON 资源文件
- **简洁模式** — 同窗口极简覆盖视图，拖放文件直接入队，自动编码开关
- **GPU UI 加速** — Windows ANGLE/D3D11 渲染，GPU/CPU 按钮可切换
- **便携化部署** — 配置与预设存于 exe 同目录，零 %AppData% 依赖，拷贝即用

**🎨 色彩管理**
- **ICC 系统重写** — 4 种新模式：①无ICC(CICP) ②携带ICC ③烘焙+嵌入 ④仅烘焙；zscale 像素烘焙；iccgen 自动生成标准 ICC
- **CICP 始终启用** — H.273 色彩标记在所有模式生效；非 CICP 格式非 sRGB 时自动嵌入 ICC
- **HDR→SDR 自动降级** — 输出格式不支持 HDR 时自动色调映射；双重转换冲突检测与锁定
- **色彩空间快速选择** — sRGB / BT.709 / BT.2020 PQ / BT.2020 HLG；BT.2020 自动 ≥10-bit

**🔧 工具与架构**
- **工具面板重构** — 3 列水平布局（JXL库|exiftool|artifacts）；紧凑状态栏后台检测完自动显示 ✅/❌；PLAN 便携包自动识别
- **GPU 编码器检测** — 启动时自动检测 NVENC/QSV/AMF 可用性并逐编码器运行时验证
- **检测模块重写** — 全异步后台管线，真实超时保护，增量日志
- **打包优化** — 精简调试符号 ~100MB；Resources/Locales/ 多语言资源自动包含

**🐛 修复与优化**
- 消除重复 settings.json I/O；7 个外部工具并行检测
- Windows 搜索拖放路径正确解析
- 输出类型 WinExe，无 CMD 窗口

<details>
<summary>v1.5.0 Beta 版本详情</summary>

### v1.5.0 BETA3 (2026-07-15)
- **色彩空间重构** — 简化选择器：sRGB / BT.709 / BT.2020 PQ / BT.2020 HLG；移除 BT.601；选择后自动填充 primaries/trc/matrix；BT.2020 根据源位深自动 ≥10-bit
- **ICC 系统重写** — 4 种新模式（无ICC / 携带ICC / 烘焙+嵌入 / 仅烘焙）；zscale 像素烘焙；iccgen 自动生成标准 ICC；烘焙目标跟随色彩空间选择
- **CICP 始终启用** — H.273 标记在所有模式生效；非 CICP 格式非 sRGB 时自动嵌入 ICC
- **HDR→SDR 降级** — 输出格式不支持 HDR 时自动 zscale+tonemap；位深比较警告
- **双重转换锁定** — ICC 烘焙时锁定手动色彩参数，6 种冲突场景检测
- **打包优化** — 移除原生 .pdb 调试符号 ~100MB；55 项管线测试矩阵全部通过

### v1.5.0 BETA2 (2026-07-14)
- **简洁模式** — 同窗口极简覆盖视图；拖放直接入队；自动编码开关；预设同步主界面
- **GPU 编码器检测** — 启动时自动检测 QSV/NVENC/AMF；逐编码器运行时验证；✅⚡⚠️❌ 彩色状态提示
- **GPU UI 加速** — ANGLE/D3D11 渲染（Windows）；GPU/CPU 一键切换；`--no-gpu` 命令行回退
- **启动优化** — 消除重复 I/O；7 个外部工具 Task.WhenAll 并行检测；GPU 验证延迟到后台
- **便携化部署** — 配置/预设存于 exe 同目录 `presets/`；零 %AppData% 依赖；拷贝即用

### v1.5.0 BETA (2026-07-14)
- **ICC 色彩管理 v1** — 外部 .icc/.icm 加载；exiftool/iccgen 嵌入；zscale 像素烘焙；sRGB~Rec.2100 完整色彩空间映射
- **预设系统 v2.0** — 24 内置预设 + 二级管理窗口 + 用户 JSON 预设 CRUD
- **工具面板重构** — 3 列水平布局；紧凑状态栏后台检测完自动显示 ✅/❌；PLAN 便携包自动识别
- **检测模块重写** — 全异步 3 阶段后台管线；每步 8s 超时；增量 Dispatcher 日志
- **AVIF 编码器面板** — AOM/SVT/NVENC/QSV/AMF 各自独立选项，编码器切换时动态切换面板
- **动图与 RAW** — 视频转动图时长限制；dngtool RAW 解码自动检测；扩展 RAW 格式支持

</details>

<details>
<summary>v1.4.5 及更早</summary>

- **v1.4.5** — Windows 搜索结果拖放路径正确解析（Shell 命名空间）；JXL 无损 JPEG 重封装（直接复制 DCT 系数，5-10× 速度）；Linux ARM 迁移技术分析完成
- **v1.3.0** — UI 卡片化重构（圆角阴影卡片容器）；深色/浅色双主题一键切换；GridSplitter 弹性三区布局；ExifTool 隐私清理（GPS/时间/相机/EXIF/XMP 选择性删除）
- **v1.2.0** — 批量队列引擎（ConcurrentQueue + 并发 1-128 + 失败重试）；元数据编辑器（~90 字段 9 大分类 + 双击编辑）；格式筛选窗口；预设系统 v1.0；CPU SIMD 指令集自动检测
- **v1.0.0** — 初始发布：JPEG/PNG/WebP/AVIF/JXL/TIFF 多格式编码；质量滑块；外部编码器集成（ffmpeg/cjxl/cjpegli）；命令行构建与预览

</details>
