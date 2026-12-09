# Changelog

This file records new features only. Nothing else belongs here.

[简体中文](CHANGELOG.md)

---

## 📝 Changelog

### Unreleased (2026-12-08) — JPEG entropy-coded GainMap/MPF support

- Adds `--jpeg-entropy-gainmap` / `--no-jpeg-entropy-gainmap`.
- When enabled, the primary and gain images each get a lossless entropy-optimization pass, with the APP2 MPF secondary offset rebuilt.
- Adds `--jpeg-entropy-gainmap-metadata iso|xmp|both` to write ISO 21496-1, hdrgm XMP, or both.
- The GUI adds a "Process GainMap (MPF primary + gain image)" switch and a metadata-carrier selector; presets can store both.
- Adds `--jpeg-entropy-replace-source`: in entropy-only mode, first verifies the per-image decoded pixel SHA-256 of the source and candidate; only when all match does it atomically replace the source via same-directory staging.
- The GUI adds a "Replace source file (danger: overwrites the original)" switch, a risk-confirmation countdown, and disables the output directory.

### v1.6.0-rc5 (2026-12-08) — JPEG entropy-optimization levels

- Adds `--jpeg-entropy-level basic|aggressive`.
- Basic: rewrites Huffman tables, removes the EXIF IFD1 thumbnail, and normalizes or writes the standard ICC.
- Aggressive: additionally removes byte-identical duplicate APP/COM segments, EOI trailing data, and header Marker Fill Bytes.
- The GUI adds an "Optimization level" selector; presets can store the level.

### v1.6.0-rc4 (2026-12-07) — Explicit ICC for JPEG

- `jpg` / `jpeg` / `jpegli` output now writes an explicit ICC, including for sRGB.
- The generated profile uses ICC v4.4 with a `cicp` annotation.
- Covers engine auto, legacy ffmpeg, the cjpegli-specific path, and the GainMap JPEG base image.

### v1.6.0-rc3 (2026-11-25) — Named color-space output

- Twelve named target spaces derive the output matrix from the target primaries, covering sRGB, BT.709, Display P3, DCI-P3, P3 PQ/HLG, BT.2020, BT.2020 PQ/HLG, Adobe RGB, ProPhoto RGB, and ColorMatch RGB.
- Adds advanced CP/CT output and AVIF real-YUV-plane matrix derivation; `gbrp` identity output still omits the YUV matrix.
- `--color-matrix` declares the input matrix; for an unlabeled source with an explicit target in passthrough mode, `setparams` writes the frame tags.

### v1.6.0-rc2 (2026-11-24) — Color matrix and execution log

- Unifies the color-matrix input contract across normal explicit targets, H1, and the Cjxl-specific path.
- Adds independent ICC/CICP reading for JPEG APP2, WebP ICCP, TIFF/BigTIFF, and AVIF `colr`.
- The GUI adds linked validation and reset hints for format, encoder, chroma, bit depth, output matrix, and ICC mode.
- The execution log is a visible read-only multiline `TextBox` with `Ctrl+A` / `Ctrl+C` select-all copy.

### v1.6.0-rc1 (2026-11-18) — JXR content identification and HDR output

- Adds JXR content identification by reading `PIXEL_FORMAT` / `COLOR_SPACE` / `PTM_COLOR_INFO` / ICC per ITU-T T.832.
- HDR output supports JXL `Rec.2100/PQ`, PNG `BT.2020/PQ cICP`, and AVIF `bt2020/smpte2084`.
- JXR output adds SDR `COLOR_SPACE=1`, HDR `PTM`, and ICC carriage.

### v1.6.0-beta17 (2026-11-16) — PNG oxipng as an independent level

- oxipng moves out of the encoder panels and is shown as a PNG post-process level.
- The levels remain `off|default|max|zopfli15|zopfli30`, default `max`.
- Shown only for static PNG; hidden for APNG.

### v1.6.0-beta16 (2026-11-16) — Virtualized execution log

- The execution log uses a virtualized list capped at 5,000 rows, with a hidden mirror holding the latest 4k characters.
- Log writes use a bounded queue and merge flushes at 250 rows per batch.
- Source bit-depth probing is cached and runs in the background instead of blocking the UI thread.

### v1.6.0-beta15 (2026-11-15) — ICC dual write and AVIF ICC

- For dual-carrier formats, selecting ICC-only now also writes CICP when the ICC has an equivalent H.273 token, delivering ICC + CICP.
- Static AVIF output uses `avifenc --icc` to write `--icc` and `--cicp` in the same process.
- AVIF ICC-only uses `2/2/0` nclx instead of inventing BT.709/BT.601.
- PNG/APNG standard ICC is generated in memory and written directly to `iCCP`.

### v1.6.0-beta13 (2026-11-13) — Tool detection and JXL gain maps

- Tool detection adds failure re-discovery, per-ffmpeg encoder/GPU report caching, and PLAN candidate validation.
- Tool reports add a `[source]` label (PLAN/manual/app-adjacent/extended-search/PATH).
- JXL gain maps gain both read and write support.

### v1.6.0-beta12 (2026-11-04) — Native Windows tray

- The Windows tray uses native `Shell_NotifyIcon` with its own message pump, hidden window, and `TrackPopupMenu` menu.
- The menu provides show-main-window, pause-queue, and exit; left-click shows the main window.
- Re-registers automatically on Explorer restart via `TaskbarCreated`.

### v1.6.0-beta11 (2026-11-03) — Telegram Sticker (WEBM)

- Adds `Telegram Sticker (WEBM)` as an animated output format.
- Outputs WebM/VP9 + alpha, long edge 512, ≤3s, ≤30fps, no audio.
- Adds a 256KB budget loop that raises CRF and re-encodes when the output exceeds the budget.

### v1.6.0-beta9 (2026-10-26) — DNG and GainMap

- `.dng` input gains an Adobe DNG SDK route (`dngtool -rd/-rdp`).
- Adds `--compose-gainmap`, taking an SDR base + HDR reference pair and outputting Ultra HDR JPEG or AVIF.
- JPG/WebP output switches to the BT.601 matrix.

### v1.6.0-beta8 (2026-10-23) — DNG vendor crop

- DNG output writes the vendor active area into `DefaultCrop`.
- Supports vendor crop mapping for Canon/Fuji/Panasonic/Leica/Pentax/Nikon/Olympus/Kodak/Epson and others.

### v1.6.0-beta7 (2026-10-09) — JPEG LI conflict hint

- Adds `JpegliProgConflictHint`, shown when progressive mode conflicts with fixed Huffman tables.

### v1.6.0-beta4 (2026-10-01) — Color target and JXL options

- Adds color-target modes `rec2020` / `auto` / `rec709`.
- Adds `--jxl-modular` support.
- Adds float JXL reading.

### v1.6.0-beta2 (2026-09-30) — JPEG→JXL and photon noise

- Adds lossless JPEG→JPEG XL rewrap (jbrd).
- Adds automatic EXIF ISO reading for photon noise.
- Lossless JPEG XL from 8-bit sources uses an 8-bit carrier.

### v1.6.0 (2026-09-28) — Full bilingual localization

- The main window and six independent windows are localized in Chinese and English.
- ComboBox options are populated from C# and refresh live on language switch.

### v1.5.4 (2026-08-16) — TIFF DPI and color options

- Adds a TIFF DPI control.
- The color-range control hides per format; chroma/bit-depth options filter per encoder.
- Compact-mode presets add cjpegli, cjxl, WebP, TIFF, and related fields.

### v1.5.3 (2026-08-15) — Native PSNR

- Adds a pure .NET PSNR implementation with AVX512BW/AVX2/SSE2/scalar fallback.
- Adds target-domain quality analysis and multi-frame semantics.
- The calculation domain follows the format (RGB or YUV).

### v1.5.2 (2026-08-13) — Metadata and packaging

- Adds an independent JPEG XL lossless-rewrap switch.
- Adds automatic photon-noise ISO.
- Adds NativeAOT single-file and full packages.
- Adds fuzzy matching for the PLAN ffmpeg directory.

### v1.5.0 (2026-07-23) — Stable release

- AVIF adds aq-mode, CDEF, intrabc, and film grain; NVENC adds aq-strength/spatial-aq; QSV/VAAPI add low_power.
- Adds 7-level hardware encoder presets for NVENC/QSV/VAAPI.
- Adds 29 built-in presets and high-quality defaults.
- PNG adds 6 prediction modes and DPI.
- Adds Chinese/English UI, compact mode, and GPU UI acceleration.

### v1.5.0 BETA3 (2026-07-15) — Color management

- Adds a simplified color-space selector: sRGB / BT.709 / BT.2020 PQ / BT.2020 HLG.
- ICC adds four modes: none, carry, bake+embed, and bake-only.
- CICP is always enabled; HDR→SDR falls back automatically.

### v1.5.0 BETA2 (2026-07-14) — Compact mode and GPU

- Adds compact mode.
- Adds QSV/NVENC/AMF startup detection and status indicators.
- Adds ANGLE/D3D11 GPU UI acceleration with a `--no-gpu` fallback.
- Configuration and presets move next to the exe for portable use.

### v1.5.0 BETA (2026-07-14) — Color and presets

- Adds ICC color management v1.
- Adds preset system v2.0.
- Adds independent AVIF encoder panels.
- Adds video-to-animation duration limits and dngtool RAW decoding.
