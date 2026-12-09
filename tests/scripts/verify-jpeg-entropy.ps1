# verify-jpeg-entropy.ps1 — JPEG「仅熵编码优化（无损，jpegtran）」出口门禁
#
# 判据（全部走真 headless exe + 真 jpegtran）：
#   ① 源无 ICC：熵编码后 DQT/SOF/尺寸/采样/位深不变，RGB 像素 SHA 与源一致；输出补标准 sRGB ICC（612 B）。
#   ② 源有 ICC：P3 源熵编码后 ICC 字节逐字保留；显式同色域目标放行，显式异色域目标拒绝。
#   ③ 截断 JPEG：jpegtran 退出码非 0 或候选无 EOI ⇒ 任务失败且零产物，不得留下残缺文件。
#   ④ 输出目录不得残留 `.tmp` / `.jpegtran` / `.source` 临时件（2026-12-08 实测的 delete-pending 回归）。
#   ⑤ ICC 自动优化是可选开关：默认 auto 补/归一标准 ICC（含胖 sRGB、旧版 v2/v4.0 升 v4.4、BT.2020 PQ）；`--jpeg-icc preserve` 时源 ICC 逐字节保留，源无 ICC 也不补写。
#
# 口径：`--jpeg-encoder entropy-only` 只允许 JPEG 输出；本脚本不测 GainMap/MPF（由既有 GainMap 门禁覆盖）。
$ErrorActionPreference = 'Continue'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
Set-Location $root

$pass = 0; $fail = 0
function CK($ok, $msg) {
    if ($ok) { $script:pass++; Write-Output "  PASS $msg" }
    else { $script:fail++; Write-Output "  FAIL $msg" }
}

$exe = Join-Path $root 'src/FfmpegGui/bin/Release/net11.0/win-x64/FfmpegGui.exe'
$jpegtran = Join-Path $root 'publish/PLAN/artifacts/jpegtran.exe'
$ff = Join-Path $root 'publish/PLAN/ffmpeg-full/ffmpeg.exe'
if (-not (Test-Path $ff)) { $ff = Join-Path $root 'publish/PLAN/ffmpeg.exe' }
foreach ($p in @($exe, $jpegtran, $ff)) {
    if (-not (Test-Path $p)) { Write-Output "缺依赖: $p"; exit 1 }
}

$d = Join-Path $root ('tests/output/jpeg-entropy/' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $d | Out-Null
$env:FFMPEGGUI_PLAN_DIR = (Join-Path $root 'publish/PLAN')
Write-Output ("[gate] exe=" + $exe)
Write-Output ("[gate] jpegtran=" + $jpegtran)

function Get-JpegParts([string]$path) {
    $b = [IO.File]::ReadAllBytes($path)
    $dqt = New-Object System.IO.MemoryStream
    $sof = New-Object System.IO.MemoryStream
    $iccParts = @{}
    $i = 2
    while ($i -lt $b.Length - 1) {
        if ($b[$i] -ne 0xFF) { break }
        $m = $b[$i + 1]
        if ($m -eq 0xD8 -or $m -eq 0x01) { $i += 2; continue }
        if ($m -eq 0xD9 -or $m -eq 0xDA) { break }
        if ($i + 3 -ge $b.Length) { break }
        $len = ([int]$b[$i + 2] -shl 8) + [int]$b[$i + 3]
        if ($len -lt 2 -or $i + 2 + $len -gt $b.Length) { break }
        $payloadLen = $len - 2
        $payload = New-Object byte[] $payloadLen
        [Array]::Copy($b, $i + 4, $payload, 0, $payloadLen)
        if ($m -eq 0xDB) {
            $dqt.WriteByte(0xDB); $dqt.Write($payload, 0, $payload.Length)
        } elseif ($m -ge 0xC0 -and $m -le 0xCF -and $m -notin 0xC4, 0xC8, 0xCC) {
            $sof.WriteByte([byte]$m); $sof.Write($payload, 0, $payload.Length)
        } elseif ($m -eq 0xE2 -and $payloadLen -gt 14) {
            $sig = [Text.Encoding]::ASCII.GetString($payload, 0, 12)
            if ($sig -eq "ICC_PROFILE`0") {
                $seq = [int]$payload[12]
                $iccParts[$seq] = $payload[14..($payloadLen - 1)]
            }
        }
        $i += 2 + $len
    }
    $icc = New-Object System.IO.MemoryStream
    foreach ($k in ($iccParts.Keys | Sort-Object)) { $icc.Write($iccParts[$k], 0, $iccParts[$k].Length) }
    return [pscustomobject]@{
        DqtHex = [Convert]::ToHexString($dqt.ToArray())
        SofHex = [Convert]::ToHexString($sof.ToArray())
        Icc    = $icc.ToArray()
    }
}

function Get-IccVersion([byte[]]$icc) {
    if ($null -eq $icc -or $icc.Length -lt 10) { return '?' }
    return ('{0}.{1}.{2}' -f $icc[8], ($icc[9] -shr 4), ($icc[9] -band 15))
}

function Read-U16At([byte[]]$b, [int]$o, [bool]$le) {
    if ($le) { return ([int]$b[$o] -bor ([int]$b[$o + 1] -shl 8)) }
    return (([int]$b[$o] -shl 8) -bor [int]$b[$o + 1])
}

function Read-U32At([byte[]]$b, [int]$o, [bool]$le) {
    if ($le) {
        return ([uint32]$b[$o] -bor ([uint32]$b[$o + 1] -shl 8) -bor
                ([uint32]$b[$o + 2] -shl 16) -bor ([uint32]$b[$o + 3] -shl 24))
    }
    return (([uint32]$b[$o] -shl 24) -bor ([uint32]$b[$o + 1] -shl 16) -bor
            ([uint32]$b[$o + 2] -shl 8) -bor [uint32]$b[$o + 3])
}

# 纯读手：只判断 APP1/EXIF 的 IFD1 是否存在 0x0201/0x0202（不依赖 exiftool）。
function Get-ExifThumbnailInfo([string]$path) {
    $b = [IO.File]::ReadAllBytes($path)
    $i = 2
    $tiff = -1
    while ($i -lt $b.Length - 1) {
        if ($b[$i] -ne 0xFF) { break }
        $m = $b[$i + 1]
        if ($m -eq 0xD9 -or $m -eq 0xDA) { break }
        if ($i + 3 -ge $b.Length) { break }
        $len = ([int]$b[$i + 2] -shl 8) + [int]$b[$i + 3]
        if ($len -lt 2 -or $i + 2 + $len -gt $b.Length) { break }
        if ($m -eq 0xE1) {
            $ps = $i + 4
            if ($len -gt 8 -and [Text.Encoding]::ASCII.GetString($b, $ps, 6) -eq "Exif`0`0") {
                $tiff = $ps + 6
                break
            }
        }
        $i += 2 + $len
    }
    if ($tiff -lt 0) { return [pscustomobject]@{ HasThumb = $false; ThumbBytes = 0 } }
    $le = ($b[$tiff] -eq 0x49 -and $b[$tiff + 1] -eq 0x49)
    if (-not $le -and -not ($b[$tiff] -eq 0x4D -and $b[$tiff + 1] -eq 0x4D)) {
        return [pscustomobject]@{ HasThumb = $false; ThumbBytes = 0 }
    }
    $ifd0 = Read-U32At $b ($tiff + 4) $le
    $cnt = Read-U16At $b ($tiff + [int]$ifd0) $le
    $nextPos = $tiff + [int]$ifd0 + 2 + $cnt * 12
    if ($nextPos + 4 -gt $b.Length) { return [pscustomobject]@{ HasThumb = $false; ThumbBytes = 0 } }
    $ifd1 = Read-U32At $b $nextPos $le
    if ($ifd1 -eq 0) { return [pscustomobject]@{ HasThumb = $false; ThumbBytes = 0 } }
    $cnt1 = Read-U16At $b ($tiff + [int]$ifd1) $le
    $has = $false; $bytes = 0
    for ($j = 0; $j -lt $cnt1; $j++) {
        $e = $tiff + [int]$ifd1 + 2 + $j * 12
        if ($e + 12 -gt $b.Length) { break }
        $tag = Read-U16At $b $e $le
        $typ = Read-U16At $b ($e + 2) $le
        $v = Read-U32At $b ($e + 8) $le
        if ($tag -eq 0x0201) { $has = $true }
        if ($tag -eq 0x0202 -and $typ -eq 4) { $bytes = [int]$v }
    }
    return [pscustomobject]@{ HasThumb = $has; ThumbBytes = $bytes }
}

# 只扫 SOI→SOS 的头段：COM 数、多余 FF 填充、EOI 后尾随字节。
function Get-JpegHeaderStats([string]$path) {
    $b = [IO.File]::ReadAllBytes($path)
    $i = 2; $com = 0; $extraFf = 0; $eoi = -1
    while ($i -lt $b.Length - 1) {
        $runStart = $i
        if ($b[$i] -ne 0xFF) { break }
        while ($i -lt $b.Length -and $b[$i] -eq 0xFF) { $i++ }
        if ($i - $runStart -gt 1) { $extraFf += $i - $runStart - 1 }
        if ($i -ge $b.Length) { break }
        $m = $b[$i]
        if ($m -eq 0xD9) { $eoi = $i + 1; break }
        if ($m -eq 0xDA) { break }
        if ($m -eq 0x01 -or ($m -ge 0xD0 -and $m -le 0xD7)) { $i++; continue }
        if ($i + 2 -ge $b.Length) { break }
        $len = ([int]$b[$i + 1] -shl 8) + [int]$b[$i + 2]
        if ($len -lt 2 -or $i + 1 + $len -gt $b.Length) { break }
        if ($m -eq 0xFE) { $com++ }
        $i += 1 + $len
    }
    if ($eoi -lt 0) {
        for ($k = $b.Length - 2; $k -ge 0; $k--) {
            if ($b[$k] -eq 0xFF -and $b[$k + 1] -eq 0xD9) { $eoi = $k + 2; break }
        }
    }
    $trailing = if ($eoi -ge 0) { $b.Length - $eoi } else { 0 }
    return [pscustomobject]@{ ComCount = $com; ExtraFf = $extraFf; Trailing = $trailing }
}

function Get-RgbHash([string]$src, [string]$tag) {
    $raw = Join-Path $d ($tag + '.rgb')
    & $ff -y -v error -i $src -f rawvideo -pix_fmt rgb24 $raw 2>$null
    if (-not (Test-Path $raw)) { return '' }
    return (Get-FileHash $raw -Algorithm SHA256).Hash
}

function Add-IccSegments([string]$src, [string]$iccPath, [string]$dst) {
    $b = [IO.File]::ReadAllBytes($src)
    $icc = [IO.File]::ReadAllBytes($iccPath)
    $maxData = 65533 - 14
    $total = [int][Math]::Ceiling($icc.Length / $maxData)
    $ms = New-Object System.IO.MemoryStream
    $ms.Write($b, 0, 2)
    for ($i = 0; $i -lt $total; $i++) {
        $off = $i * $maxData
        $len = [Math]::Min($maxData, $icc.Length - $off)
        $payloadLen = $len + 14
        $segLen = $payloadLen + 2
        $ms.WriteByte(0xFF); $ms.WriteByte(0xE2)
        $ms.WriteByte([byte](($segLen -shr 8) -band 0xFF))
        $ms.WriteByte([byte]($segLen -band 0xFF))
        $hdr = [Text.Encoding]::ASCII.GetBytes("ICC_PROFILE`0")
        $ms.Write($hdr, 0, $hdr.Length)
        $ms.WriteByte([byte]($i + 1)); $ms.WriteByte([byte]$total)
        $ms.Write($icc, $off, $len)
    }
    $ms.Write($b, 2, $b.Length - 2)
    [IO.File]::WriteAllBytes($dst, $ms.ToArray())
}

function Invoke-Entropy([string]$src, [string]$outDir, [string[]]$extra = @()) {
    $cliArgs = @('--headless', '-i', $src, '-o', $outDir, '-f', 'jpg', '--jpeg-encoder', 'entropy-only') + $extra
    $log = Join-Path $d ('cli-' + [guid]::NewGuid().ToString('N') + '.log')
    $errLog = Join-Path $d ('cli-' + [guid]::NewGuid().ToString('N') + '.err')
    $p = Start-Process -FilePath $exe -ArgumentList $cliArgs -RedirectStandardOutput $log -RedirectStandardError $errLog -NoNewWindow -Wait -PassThru
    $rc = $p.ExitCode
    $expect = Join-Path $outDir (Split-Path $src -Leaf)
    for ($w = 0; $w -lt 50 -and -not (Test-Path $expect); $w++) { Start-Sleep -Milliseconds 100 }
    Start-Sleep -Milliseconds 300
    $text = (Get-Content $log -Raw -Encoding UTF8 -ErrorAction SilentlyContinue)
    if (-not $text) { $text = (Get-Content $errLog -Raw -Encoding UTF8 -ErrorAction SilentlyContinue) }
    Remove-Item $errLog -Force -ErrorAction SilentlyContinue
    return [pscustomobject]@{ ExitCode = $rc; Log = $text }
}

function Invoke-Preserve([string]$src, [string]$outDir) {
    return Invoke-Entropy $src $outDir @('--jpeg-icc', 'preserve')
}

function Invoke-Replace([string]$src, [string[]]$extra = @(), [int]$testPauseMs = 0) {
    $cliArgs = @('--headless', '-i', $src, '-f', 'jpg', '--jpeg-encoder', 'entropy-only',
                 '--jpeg-entropy-replace-source', '--log-level', 'Debug') + $extra
    $log = Join-Path $d ('replace-' + [guid]::NewGuid().ToString('N') + '.log')
    $errLog = Join-Path $d ('replace-' + [guid]::NewGuid().ToString('N') + '.err')
    $oldPause = $env:FFMPEGGUI_REPLACE_TEST_PAUSE_MS
    if ($testPauseMs -gt 0) { $env:FFMPEGGUI_REPLACE_TEST_PAUSE_MS = [string]$testPauseMs }
    else { Remove-Item Env:FFMPEGGUI_REPLACE_TEST_PAUSE_MS -ErrorAction SilentlyContinue }
    try {
        $p = Start-Process -FilePath $exe -ArgumentList $cliArgs -RedirectStandardOutput $log -RedirectStandardError $errLog -NoNewWindow -Wait -PassThru
    }
    finally {
        if ($null -ne $oldPause) { $env:FFMPEGGUI_REPLACE_TEST_PAUSE_MS = $oldPause }
        else { Remove-Item Env:FFMPEGGUI_REPLACE_TEST_PAUSE_MS -ErrorAction SilentlyContinue }
    }
    # Start-Process -Wait 对 GUI 子系统 exe 的队列收尾不保证已落盘；等状态行再读，
    # 否则会在替换事务尚未 cleanup 时检查临时件，误报“源目录有 .replace.bak”。
    for ($w = 0; $w -lt 300; $w++) {
        $probe = Get-Content $log -Raw -Encoding UTF8 -ErrorAction SilentlyContinue
        if ($probe -match '队列处理完毕') { break }
        Start-Sleep -Milliseconds 100
    }
    Start-Sleep -Milliseconds 200
    $text = (Get-Content $log -Raw -Encoding UTF8 -ErrorAction SilentlyContinue)
    if (-not $text) { $text = (Get-Content $errLog -Raw -Encoding UTF8 -ErrorAction SilentlyContinue) }
    Remove-Item $log, $errLog -Force -ErrorAction SilentlyContinue
    return [pscustomobject]@{ ExitCode = $p.ExitCode; Log = $text }
}

function Invoke-Cli([string[]]$cliArgs) {
    $log = Join-Path $d ('cli-' + [guid]::NewGuid().ToString('N') + '.log')
    $errLog = Join-Path $d ('cli-' + [guid]::NewGuid().ToString('N') + '.err')
    $p = Start-Process -FilePath $exe -ArgumentList $cliArgs -RedirectStandardOutput $log -RedirectStandardError $errLog -NoNewWindow -Wait -PassThru
    $text = (Get-Content $log -Raw -Encoding UTF8 -ErrorAction SilentlyContinue)
    if (-not $text) { $text = (Get-Content $errLog -Raw -Encoding UTF8 -ErrorAction SilentlyContinue) }
    Remove-Item $log, $errLog -Force -ErrorAction SilentlyContinue
    return [pscustomobject]@{ ExitCode = $p.ExitCode; Log = $text }
}

function Get-ReplaceTemps([string]$sourcePath) {
    $stem = [IO.Path]::GetFileNameWithoutExtension($sourcePath)
    return @(Get-ChildItem -LiteralPath $d -Force -Filter ('.' + $stem + '.*.replace.*') -ErrorAction SilentlyContinue)
}

# ① 源无 ICC：生成默认 Huffman 表源（不要用已优化样本，否则候选可能回退）
$src = Join-Path $d 'src.jpg'
& $ff -y -v error -f lavfi -i 'testsrc2=size=320x240:duration=0.1' -frames:v 1 -q:v 3 $src 2>$null
CK (Test-Path $src) '生成默认 Huffman 表 JPEG 源'
$srcParts = Get-JpegParts $src
CK ($srcParts.Icc.Length -eq 0) '源 JPEG 无 ICC（标准 ICC 补写路径的前置）'
$outDir = Join-Path $d 'out'
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$r = Invoke-Entropy $src $outDir
$out = Join-Path $outDir 'src.jpg'
CK ($r.ExitCode -eq 0) ("熵编码任务 exit=0（实 " + $r.ExitCode + "）")
CK (Test-Path $out) '熵编码输出存在'
if (-not (Test-Path $out)) { Write-Output ("===== jpeg-entropy: PASS=$pass FAIL=$fail ====="); exit 1 }
$outParts = Get-JpegParts $out
CK ($outParts.DqtHex -eq $srcParts.DqtHex) 'DQT 量化表逐字节不变'
CK ($outParts.SofHex -eq $srcParts.SofHex) 'SOF（尺寸/采样/位深/分量）逐字节不变'
CK ($outParts.Icc.Length -eq 612) ("源无 ICC ⇒ 自动补标准 ICC 612 B（实 " + $outParts.Icc.Length + " B）")
$srcHash = Get-RgbHash $src 'src'
$outHash = Get-RgbHash $out 'out'
CK ($srcHash -and $srcHash -eq $outHash) ("解码 RGB SHA 一致（" + $srcHash.Substring(0, 16) + "）")
$temp = @(Get-ChildItem $outDir -Force | Where-Object { $_.Name -match '\.(tmp|jpegtran|source)' -or $_.Name -like '*.tmp.jpg' })
CK ($temp.Count -eq 0) ("输出目录无临时件（实 " + $temp.Count + "）")

# ①-b ICC 自动优化可关闭：源无 ICC 时 preserve 不补写、不动像素
$preserveDir = Join-Path $d 'out-preserve'
New-Item -ItemType Directory -Force -Path $preserveDir | Out-Null
$r = Invoke-Preserve $src $preserveDir
$preserveOut = Join-Path $preserveDir 'src.jpg'
CK ($r.ExitCode -eq 0) ("preserve ICC 熵编码 exit=0（实 " + $r.ExitCode + "）")
if (Test-Path $preserveOut) {
    $preserveParts = Get-JpegParts $preserveOut
    CK ($preserveParts.Icc.Length -eq 0) ("preserve 源无 ICC ⇒ 输出不补 ICC（实 " + $preserveParts.Icc.Length + " B）")
    CK ($preserveParts.DqtHex -eq $srcParts.DqtHex) 'preserve DQT 不变'
    CK ($preserveParts.SofHex -eq $srcParts.SofHex) 'preserve SOF 不变'
    $preserveHash = Get-RgbHash $preserveOut 'preserve'
    CK ($srcHash -eq $preserveHash) 'preserve 解码 RGB SHA 一致'
} else {
    CK $false 'preserve ICC 输出存在'
}

# ② P3 源：ICC 保留；显式同色域放行，异色域拒绝
$p3 = Join-Path $root 'tests/fixtures/jpeg-entropy/p3_icc_src.jpg'
CK (Test-Path $p3) 'P3 ICC 夹具存在'
if (Test-Path $p3) {
    $p3SrcParts = Get-JpegParts $p3
    $p3OutDir = Join-Path $d 'p3out'
    New-Item -ItemType Directory -Force -Path $p3OutDir | Out-Null
    $r = Invoke-Entropy $p3 $p3OutDir
    $p3Out = Join-Path $p3OutDir 'p3_icc_src.jpg'
    CK ($r.ExitCode -eq 0) ("P3 源熵编码 exit=0（实 " + $r.ExitCode + "）")
    if (-not (Test-Path $p3Out)) { Write-Output ("===== jpeg-entropy: PASS=$pass FAIL=$fail ====="); exit 1 }
    $p3OutParts = Get-JpegParts $p3Out
    CK ($p3OutParts.Icc.Length -gt 0 -and $p3OutParts.Icc.Length -eq $p3SrcParts.Icc.Length) ('P3 ICC 字节数保留（' + $p3OutParts.Icc.Length + ' B）')
    CK ([Convert]::ToHexString($p3OutParts.Icc) -eq [Convert]::ToHexString($p3SrcParts.Icc)) 'P3 ICC 逐字节保留'

    $sameDir = Join-Path $d 'p3same'
    $r = Invoke-Entropy $p3 $sameDir @('--color-primaries', 'display-p3', '--color-trc', 'srgb')
    CK ($r.ExitCode -eq 0) ("显式同色域 P3 放行（实 " + $r.ExitCode + "）")

    $badDir = Join-Path $d 'p3bad'
    $r = Invoke-Entropy $p3 $badDir @('--color-primaries', 'bt709', '--color-trc', 'srgb')
    CK ($r.Log -match '不一致' -and $r.Log -match '失败' -and $r.ExitCode -ne 0) ("显式异色域目标拒绝（日志点名不一致且非 0 退出，实 rc=" + $r.ExitCode + "）")
    CK (-not (Test-Path (Join-Path $badDir 'p3_icc_src.jpg'))) '异色域拒绝零产物'
}

# ②-c 旧版标准 ICC（v2.x / v4.0）即使生成的 v4.4 profile 略大，也要升级；
#     对照：上面 P3 fixture 是 v4.4，必须继续保持逐字节不替换。
$oldIccCases = @(
    @{ Tag = 'v21_srgb'; Icc = (Join-Path $root 'tools/src/libjxl/third_party/skcms/profiles/sRGB_Facebook.icc'); Expect = '2.1.0' },
    @{ Tag = 'v40_p3';   Icc = (Join-Path $root 'tools/src/libjxl/third_party/skcms/profiles/mobile/Display_P3_parametric.icc'); Expect = '4.0.0' }
)
foreach ($case in $oldIccCases) {
    CK (Test-Path $case.Icc) ("旧版标准 ICC 夹具存在: " + $case.Tag)
    if (-not (Test-Path $case.Icc)) { continue }
    $oldSrc = Join-Path $d ($case.Tag + '_src.jpg')
    Add-IccSegments $src $case.Icc $oldSrc
    $oldParts = Get-JpegParts $oldSrc
    $oldVer = Get-IccVersion $oldParts.Icc
    CK ($oldVer -eq $case.Expect) ("旧版 ICC 版本符合夹具: " + $oldVer)

    $oldOutDir = Join-Path $d ($case.Tag + 'out')
    New-Item -ItemType Directory -Force -Path $oldOutDir | Out-Null
    $r = Invoke-Entropy $oldSrc $oldOutDir
    $oldOut = Join-Path $oldOutDir ($case.Tag + '_src.jpg')
    CK ($r.ExitCode -eq 0) ("旧版 ICC 熵编码 exit=0（实 " + $r.ExitCode + "）")
    if (Test-Path $oldOut) {
        $oldOutParts = Get-JpegParts $oldOut
        CK ((Get-IccVersion $oldOutParts.Icc) -eq '4.4.0') ("旧版 ICC 升级到 v4.4（" + $oldVer + " -> " + (Get-IccVersion $oldOutParts.Icc) + "）")
        CK ($oldOutParts.Icc.Length -gt $oldParts.Icc.Length) ("旧版 ICC 允许略增体积（" + $oldParts.Icc.Length + " -> " + $oldOutParts.Icc.Length + " B）")
        CK ([Convert]::ToHexString($oldOutParts.Icc) -ne [Convert]::ToHexString($oldParts.Icc)) '旧版 ICC 已替换而不是原样携带'
        CK ($oldOutParts.DqtHex -eq $oldParts.DqtHex) '旧版 ICC DQT 量化表不变'
        CK ($oldOutParts.SofHex -eq $oldParts.SofHex) '旧版 ICC SOF 不变'
        $oldSrcHash = Get-RgbHash $oldSrc ($case.Tag + 'src')
        $oldOutHash = Get-RgbHash $oldOut ($case.Tag + 'out')
        CK ($oldSrcHash -and $oldSrcHash -eq $oldOutHash) '旧版 ICC 解码 RGB SHA 一致'
    } else {
        CK $false ("旧版 ICC 输出存在: " + $case.Tag)
    }
}

# ②-b 标准 sRGB 的“胖”ICC：必须归一为更小的等价标准 ICC（DQT/SOF/像素不变）
$fatIcc = Join-Path $root 'tools/src/libjxl/third_party/skcms/profiles/color.org/sRGB2014.icc'
CK (Test-Path $fatIcc) '标准 sRGB 胖 ICC 夹具存在'
if (Test-Path $fatIcc) {
    $fat = Join-Path $d 'fat_srgb.jpg'
    Add-IccSegments $src $fatIcc $fat
    $fatParts = Get-JpegParts $fat
    CK ($fatParts.Icc.Length -eq (Get-Item $fatIcc).Length) ("胖 sRGB 源 ICC 已嵌入（实 " + $fatParts.Icc.Length + " B）")
    $fatOutDir = Join-Path $d 'fatout'
    New-Item -ItemType Directory -Force -Path $fatOutDir | Out-Null
    $r = Invoke-Entropy $fat $fatOutDir
    $fatOut = Join-Path $fatOutDir 'fat_srgb.jpg'
    CK ($r.ExitCode -eq 0) ("胖 sRGB 熵编码 exit=0（实 " + $r.ExitCode + "）")
    if (Test-Path $fatOut) {
        $fatOutParts = Get-JpegParts $fatOut
        CK ($fatOutParts.Icc.Length -eq 612) ("标准 sRGB ICC 归一为 612 B（实 " + $fatOutParts.Icc.Length + " B）")
        CK ([Convert]::ToHexString($fatOutParts.Icc) -ne [Convert]::ToHexString($fatParts.Icc)) '标准 sRGB ICC 已替换而不是原样携带'
        CK ($fatOutParts.DqtHex -eq $fatParts.DqtHex) '胖 sRGB DQT 量化表不变'
        CK ($fatOutParts.SofHex -eq $fatParts.SofHex) '胖 sRGB SOF 不变'
        $fatSrcHash = Get-RgbHash $fat 'fatsrc'
        $fatOutHash = Get-RgbHash $fatOut 'fatout'
        CK ($fatSrcHash -and $fatSrcHash -eq $fatOutHash) '胖 sRGB 解码 RGB SHA 一致'

        $fatPreserveDir = Join-Path $d 'fatout-preserve'
        New-Item -ItemType Directory -Force -Path $fatPreserveDir | Out-Null
        $r = Invoke-Preserve $fat $fatPreserveDir
        $fatPreserveOut = Join-Path $fatPreserveDir 'fat_srgb.jpg'
        CK ($r.ExitCode -eq 0) ("胖 sRGB preserve exit=0（实 " + $r.ExitCode + "）")
        if (Test-Path $fatPreserveOut) {
            $fatPreserveParts = Get-JpegParts $fatPreserveOut
            CK ($fatPreserveParts.Icc.Length -eq $fatParts.Icc.Length) ("preserve 源 ICC 原样保留（实 " + $fatPreserveParts.Icc.Length + " B）")
            CK ((Get-IccVersion $fatPreserveParts.Icc) -eq '2.0.0') 'preserve 旧版 v2 ICC 不升级'
            CK ([Convert]::ToHexString($fatPreserveParts.Icc) -eq [Convert]::ToHexString($fatParts.Icc)) 'preserve 源 ICC 逐字节保留'
        } else {
            CK $false '胖 sRGB preserve 输出存在'
        }
    } else {
        CK $false '胖 sRGB 熵编码输出存在'
    }
}

# ②-c 标准 BT.2020（PQ table TRC）胖 ICC：也必须归一为更小的等价标准 ICC。
#     HDR 曲线不能生成 612 B 参数曲线，生成器按 1024 点 table 采样 ⇒ 约 2.6 KB，仍应严格小于 8.7 KB 源。
$btIcc = Join-Path $root 'tools/src/libjxl/third_party/skcms/profiles/misc/Rec2020_PQ_cicp.icc'
CK (Test-Path $btIcc) '标准 BT.2020 PQ 胖 ICC 夹具存在'
if (Test-Path $btIcc) {
    $bt = Join-Path $d 'bt2020_pq.jpg'
    Add-IccSegments $src $btIcc $bt
    $btParts = Get-JpegParts $bt
    CK ($btParts.Icc.Length -eq (Get-Item $btIcc).Length) ("BT.2020 PQ 源 ICC 已嵌入（实 " + $btParts.Icc.Length + " B）")
    $btOutDir = Join-Path $d 'bt2020out'
    New-Item -ItemType Directory -Force -Path $btOutDir | Out-Null
    $r = Invoke-Entropy $bt $btOutDir
    $btOut = Join-Path $btOutDir 'bt2020_pq.jpg'
    CK ($r.ExitCode -eq 0) ("BT.2020 PQ 熵编码 exit=0（实 " + $r.ExitCode + "）")
    if (Test-Path $btOut) {
        $btOutParts = Get-JpegParts $btOut
        CK ($btOutParts.Icc.Length -gt 0 -and $btOutParts.Icc.Length -lt $btParts.Icc.Length) ("标准 BT.2020 ICC 归一为更小体积（" + $btParts.Icc.Length + " → " + $btOutParts.Icc.Length + " B）")
        CK ([Convert]::ToHexString($btOutParts.Icc) -ne [Convert]::ToHexString($btParts.Icc)) '标准 BT.2020 ICC 已替换而不是原样携带'
        CK ($btOutParts.DqtHex -eq $btParts.DqtHex) 'BT.2020 PQ DQT 量化表不变'
        CK ($btOutParts.SofHex -eq $btParts.SofHex) 'BT.2020 PQ SOF 不变'
        $btSrcHash = Get-RgbHash $bt 'btsrc'
        $btOutHash = Get-RgbHash $btOut 'btout'
        CK ($btSrcHash -and $btSrcHash -eq $btOutHash) 'BT.2020 PQ 解码 RGB SHA 一致'
    } else {
        CK $false 'BT.2020 PQ 熵编码输出存在'
    }
}

# ④ 基础档 / 激进档：两者都清理 EXIF 缩略图；激进档再做其他结构清理；都不动 DQT/SOF/像素。
$thumbSrc = Join-Path $root 'tests/fixtures/jpeg-entropy/exif_thumbnail_src.jpg'
CK (Test-Path $thumbSrc) 'EXIF 缩略图夹具存在'
if (Test-Path $thumbSrc) {
    $thumbSrcInfo = Get-ExifThumbnailInfo $thumbSrc
    CK ($thumbSrcInfo.HasThumb -and $thumbSrcInfo.ThumbBytes -gt 0) ("源夹具确含 IFD1 缩略图（" + $thumbSrcInfo.ThumbBytes + " B）")
    $thumbBaseParts = Get-JpegParts $thumbSrc
    $thumbSrcHash = Get-RgbHash $thumbSrc 'thumb-src'

    $thumbBasicDir = Join-Path $d 'thumb-basic'
    New-Item -ItemType Directory -Force -Path $thumbBasicDir | Out-Null
    $r = Invoke-Entropy $thumbSrc $thumbBasicDir @('--jpeg-entropy-level', 'basic')
    $thumbBasic = Join-Path $thumbBasicDir 'exif_thumbnail_src.jpg'
    CK ($r.ExitCode -eq 0) ("基础档 EXIF 样本 exit=0（实 " + $r.ExitCode + "）")
    if (Test-Path $thumbBasic) {
        $basicInfo = Get-ExifThumbnailInfo $thumbBasic
        $basicParts = Get-JpegParts $thumbBasic
        CK (-not $basicInfo.HasThumb) ("基础档删除 IFD1 缩略图（源 " + $thumbSrcInfo.ThumbBytes + " B）")
        CK ($basicParts.DqtHex -eq $thumbBaseParts.DqtHex) '基础档 DQT 不变'
        CK ($basicParts.SofHex -eq $thumbBaseParts.SofHex) '基础档 SOF 不变'
        CK ($basicParts.Icc.Length -eq 612) ("基础档补标准 ICC 612 B（实 " + $basicParts.Icc.Length + " B）")
        CK ((Get-RgbHash $thumbBasic 'thumb-basic') -eq $thumbSrcHash) '基础档解码 RGB SHA 一致'
        CK ($r.Log -match '基础档' -or $r.Log -match 'basic') '基础档状态/日志可辨识'
    } else { CK $false '基础档 EXIF 输出存在' }

    $thumbAggDir = Join-Path $d 'thumb-aggressive'
    New-Item -ItemType Directory -Force -Path $thumbAggDir | Out-Null
    $r = Invoke-Entropy $thumbSrc $thumbAggDir @('--jpeg-entropy-level', 'aggressive')
    $thumbAgg = Join-Path $thumbAggDir 'exif_thumbnail_src.jpg'
    CK ($r.ExitCode -eq 0) ("激进档 EXIF 样本 exit=0（实 " + $r.ExitCode + "）")
    if (Test-Path $thumbAgg) {
        $aggInfo = Get-ExifThumbnailInfo $thumbAgg
        $aggParts = Get-JpegParts $thumbAgg
        CK (-not $aggInfo.HasThumb) '激进档删除 IFD1 缩略图'
        CK ($aggParts.DqtHex -eq $thumbBaseParts.DqtHex) '激进档 DQT 不变'
        CK ($aggParts.SofHex -eq $thumbBaseParts.SofHex) '激进档 SOF 不变'
        CK ($aggParts.Icc.Length -eq 612) ("激进档补标准 ICC 612 B（实 " + $aggParts.Icc.Length + " B）")
        CK ((Get-RgbHash $thumbAgg 'thumb-agg') -eq $thumbSrcHash) '激进档解码 RGB SHA 一致'
        CK ($r.Log -match '激进档' -or $r.Log -match 'aggressive') '激进档状态/日志可辨识'
    } else { CK $false '激进档 EXIF 输出存在' }

    # ICC 开关仍独立：preserve 时激进档只清结构，不补 ICC。
    $thumbPreserveDir = Join-Path $d 'thumb-preserve'
    New-Item -ItemType Directory -Force -Path $thumbPreserveDir | Out-Null
    $r = Invoke-Entropy $thumbSrc $thumbPreserveDir @('--jpeg-entropy-level', 'aggressive', '--jpeg-icc', 'preserve')
    $thumbPreserve = Join-Path $thumbPreserveDir 'exif_thumbnail_src.jpg'
    CK ($r.ExitCode -eq 0) ("激进档 ICC preserve exit=0（实 " + $r.ExitCode + "）")
    if (Test-Path $thumbPreserve) {
        $preserveParts = Get-JpegParts $thumbPreserve
        CK ($preserveParts.Icc.Length -eq 0) '激进档 preserve 不补 ICC'
        CK (-not (Get-ExifThumbnailInfo $thumbPreserve).HasThumb) '激进档 preserve 仍清理缩略图'
    } else { CK $false '激进档 preserve 输出存在' }
}

# ④-b 重复 COM、Marker Fill Bytes、EOI 尾随数据：只在激进档清理。
$thumbBytes = [IO.File]::ReadAllBytes($thumbSrc)
$comSegment = [byte[]](0xFF, 0xFE, 0x00, 0x0B, 0x63, 0x6F, 0x6D, 0x6D, 0x65, 0x6E, 0x74, 0x21, 0x21)
$tailBytes = [Text.Encoding]::ASCII.GetBytes('TRAILING-DATA-1234567890')
$ms = New-Object System.IO.MemoryStream
$ms.Write($thumbBytes, 0, 2)
$ms.WriteByte(0xFF)                 # 额外的 Marker Fill Byte
$ms.Write($comSegment, 0, $comSegment.Length)
$ms.Write($comSegment, 0, $comSegment.Length)
$ms.Write($thumbBytes, 2, $thumbBytes.Length - 2)
$ms.Write($tailBytes, 0, $tailBytes.Length)
$dirty = Join-Path $d 'dirty.jpg'
[IO.File]::WriteAllBytes($dirty, $ms.ToArray())
$dirtyStats = Get-JpegHeaderStats $dirty
CK ($dirtyStats.ComCount -eq 3 -and $dirtyStats.ExtraFf -ge 1 -and $dirtyStats.Trailing -eq $tailBytes.Length) '构造源含重复 COM + Fill + 尾随数据'

# 基础档只把缩略图纳入清理：重复 COM 必须保留（jpegtran 自身会重写头段，不能拿 Fill/尾随反证产品清理范围）。
$dirtyBasicDir = Join-Path $d 'dirty-basic'
New-Item -ItemType Directory -Force -Path $dirtyBasicDir | Out-Null
$r = Invoke-Entropy $dirty $dirtyBasicDir @('--jpeg-entropy-level', 'basic')
$dirtyBasic = Join-Path $dirtyBasicDir 'dirty.jpg'
CK ($r.ExitCode -eq 0) ("基础档结构对照 exit=0（实 " + $r.ExitCode + "）")
if (Test-Path $dirtyBasic) {
    $dirtyBasicStats = Get-JpegHeaderStats $dirtyBasic
    CK ($dirtyBasicStats.ComCount -eq $dirtyStats.ComCount) ("基础档保留重复 COM（" + $dirtyStats.ComCount + " → " + $dirtyBasicStats.ComCount + "）")
    CK (-not (Get-ExifThumbnailInfo $dirtyBasic).HasThumb) '基础档清理脏样本中的 IFD1 缩略图'
    CK ((Get-RgbHash $dirtyBasic 'dirty-basic') -eq (Get-RgbHash $dirty 'dirty-src')) '基础档脏样本解码 RGB SHA 一致'
} else { CK $false '基础档结构对照输出存在' }

$dirtyDir = Join-Path $d 'dirty-out'
New-Item -ItemType Directory -Force -Path $dirtyDir | Out-Null
$r = Invoke-Entropy $dirty $dirtyDir @('--jpeg-entropy-level', 'aggressive')
$dirtyOut = Join-Path $dirtyDir 'dirty.jpg'
CK ($r.ExitCode -eq 0) ("激进档结构清理 exit=0（实 " + $r.ExitCode + "）")
if (Test-Path $dirtyOut) {
    $dirtyOutStats = Get-JpegHeaderStats $dirtyOut
    CK ($dirtyOutStats.ComCount -lt $dirtyStats.ComCount) ("重复 COM 已删除（" + $dirtyStats.ComCount + " → " + $dirtyOutStats.ComCount + "）")
    CK ($dirtyOutStats.ExtraFf -eq 0) ("Marker Fill Bytes 已归一（" + $dirtyStats.ExtraFf + " → " + $dirtyOutStats.ExtraFf + "）")
    CK ($dirtyOutStats.Trailing -eq 0) ("EOI 尾随数据已截断（" + $dirtyStats.Trailing + " → " + $dirtyOutStats.Trailing + " B）")
    CK ((Get-RgbHash $dirtyOut 'dirty-out') -eq (Get-RgbHash $dirty 'dirty-src')) '结构清理后解码 RGB SHA 一致'
} else { CK $false '激进档结构清理输出存在' }

# ④-c GainMap/MPF 必须 fail-closed，不能进入元数据清理。
function Get-JpegImageEnd([byte[]]$b, [int]$start) {
    $i = $start + 2
    while ($i + 1 -lt $b.Length) {
        if ($b[$i] -ne 0xFF) { return -1 }
        $m = $b[$i + 1]
        if ($m -eq 0xD9) { return $i + 2 }
        if ($m -eq 0xD8 -or $m -eq 0x01 -or ($m -ge 0xD0 -and $m -le 0xD7)) { $i += 2; continue }
        if ($i + 3 -ge $b.Length) { return -1 }
        $len = ([int]$b[$i + 2] -shl 8) + [int]$b[$i + 3]
        if ($len -lt 2 -or $i + 2 + $len -gt $b.Length) { return -1 }
        $i += 2 + $len
        if ($m -eq 0xDA) {
            # 跳过熵编码数据：FF00 是填充字节，RSTn 可出现在数据中；其他标记是段边界。
            while ($i + 1 -lt $b.Length) {
                if ($b[$i] -ne 0xFF) { $i++; continue }
                $n = $b[$i + 1]
                if ($n -eq 0x00 -or ($n -ge 0xD0 -and $n -le 0xD7)) { $i += 2; continue }
                break
            }
        }
    }
    return -1
}

function Get-DqtTablesHex([byte[]]$jpeg) {
    $ms = New-Object System.IO.MemoryStream
    $i = 2
    while ($i + 1 -lt $jpeg.Length) {
        if ($jpeg[$i] -ne 0xFF) { break }
        $m = $jpeg[$i + 1]
        if ($m -eq 0xD9) { break }
        if ($m -eq 0xD8 -or $m -eq 0x01 -or ($m -ge 0xD0 -and $m -le 0xD7)) { $i += 2; continue }
        $len = ([int]$jpeg[$i + 2] -shl 8) + [int]$jpeg[$i + 3]
        if ($len -lt 2 -or $i + 2 + $len -gt $jpeg.Length) { break }
        if ($m -eq 0xDB) { $ms.Write($jpeg, $i + 4, $len - 2) }
        $i += 2 + $len
        if ($m -eq 0xDA) {
            while ($i + 1 -lt $jpeg.Length) {
                if ($jpeg[$i] -ne 0xFF) { $i++; continue }
                $n = $jpeg[$i + 1]
                if ($n -eq 0x00 -or ($n -ge 0xD0 -and $n -le 0xD7)) { $i += 2; continue }
                break
            }
        }
    }
    return [Convert]::ToHexString($ms.ToArray())
}

function Split-JpegContainer([string]$path, [string]$tag) {
    $b = [IO.File]::ReadAllBytes($path)
    $end = Get-JpegImageEnd $b 0
    if ($end -le 0 -or $end -ge $b.Length) { return $null }
    $primary = New-Object byte[] $end
    [Array]::Copy($b, 0, $primary, 0, $end)
    $secondary = New-Object byte[] ($b.Length - $end)
    [Array]::Copy($b, $end, $secondary, 0, $secondary.Length)
    $pPath = Join-Path $d ($tag + '_primary.jpg')
    $sPath = Join-Path $d ($tag + '_secondary.jpg')
    [IO.File]::WriteAllBytes($pPath, $primary)
    [IO.File]::WriteAllBytes($sPath, $secondary)
    return [pscustomobject]@{
        Primary = $primary; Secondary = $secondary; PrimaryLen = $end; SecondaryLen = $secondary.Length
        PrimaryPath = $pPath; SecondaryPath = $sPath
    }
}

function Get-MpfEntries([byte[]]$primary) {
    $i = 2
    while ($i + 1 -lt $primary.Length) {
        if ($primary[$i] -ne 0xFF) { $i++; continue }
        $m = $primary[$i + 1]
        if ($m -eq 0xD8 -or $m -eq 0x01 -or ($m -ge 0xD0 -and $m -le 0xD7)) { $i += 2; continue }
        if ($m -eq 0xDA) { break }
        $len = ([int]$primary[$i + 2] -shl 8) + [int]$primary[$i + 3]
        if ($len -lt 2 -or $i + 2 + $len -gt $primary.Length) { break }
        $ps = $i + 4; $plen = $len - 2
        if ($m -eq 0xE2 -and $plen -ge 4 -and
            $primary[$ps] -eq 0x4D -and $primary[$ps + 1] -eq 0x50 -and
            $primary[$ps + 2] -eq 0x46 -and $primary[$ps + 3] -eq 0) {
            $tiff = $i + 8
            $ifd = $tiff + [int](Read-U32At $primary ($tiff + 4) $false)
            $count = Read-U16At $primary $ifd $false
            $mpEntries = @()
            for ($n = 0; $n -lt $count; $n++) {
                $e = $ifd + 2 + 12 * $n
                $tag = Read-U16At $primary $e $false
                if ($tag -ne 0xB002) { continue }
                $cnt = [int](Read-U32At $primary ($e + 4) $false)
                $val = [int](Read-U32At $primary ($e + 8) $false)
                $arr = $tiff + $val
                for ($k = 0; $k + 16 -le $cnt; $k += 16) {
                    $mpEntries += [pscustomobject]@{
                        Attr = Read-U32At $primary ($arr + $k) $false
                        Size = [int](Read-U32At $primary ($arr + $k + 4) $false)
                        Offset = [int](Read-U32At $primary ($arr + $k + 8) $false)
                        Abs = $tiff + [int](Read-U32At $primary ($arr + $k + 8) $false)
                    }
                }
            }
            return [pscustomobject]@{ Base = $tiff; Entries = $mpEntries }
        }
        $i += 2 + $len
    }
    return $null
}

function Test-IsoSegment([byte[]]$jpeg) {
    $i = 2
    while ($i + 1 -lt $jpeg.Length) {
        if ($jpeg[$i] -ne 0xFF) { $i++; continue }
        $m = $jpeg[$i + 1]
        if ($m -eq 0xDA) { break }
        if ($m -eq 0xD8 -or $m -eq 0x01 -or ($m -ge 0xD0 -and $m -le 0xD7)) { $i += 2; continue }
        $len = ([int]$jpeg[$i + 2] -shl 8) + [int]$jpeg[$i + 3]
        if ($len -lt 2 -or $i + 2 + $len -gt $jpeg.Length) { break }
        if ($m -eq 0xE2) {
            $sig = [Text.Encoding]::ASCII.GetString($jpeg, $i + 4, [Math]::Min(32, $len - 2))
            if ($sig.StartsWith("urn:iso:std:iso:ts:21496:-1`0")) { return $true }
        }
        $i += 2 + $len
    }
    return $false
}

function Get-IsoPayload([byte[]]$jpeg) {
    $ns = [Text.Encoding]::ASCII.GetBytes("urn:iso:std:iso:ts:21496:-1`0")
    $i = 2
    while ($i + 1 -lt $jpeg.Length) {
        if ($jpeg[$i] -ne 0xFF) { break }
        $m = $jpeg[$i + 1]
        if ($m -eq 0xDA) { break }
        if ($m -eq 0xD8 -or $m -eq 0x01 -or ($m -ge 0xD0 -and $m -le 0xD7)) { $i += 2; continue }
        $len = ([int]$jpeg[$i + 2] -shl 8) + [int]$jpeg[$i + 3]
        if ($len -lt 2 -or $i + 2 + $len -gt $jpeg.Length) { break }
        if ($m -eq 0xE2 -and ($len - 2) -gt $ns.Length) {
            $ok = $true
            for ($k = 0; $k -lt $ns.Length; $k++) {
                if ($jpeg[$i + 4 + $k] -ne $ns[$k]) { $ok = $false; break }
            }
            if ($ok) {
                $payload = New-Object byte[] ($len - 2 - $ns.Length)
                [Array]::Copy($jpeg, $i + 4 + $ns.Length, $payload, 0, $payload.Length)
                return $payload
            }
        }
        $i += 2 + $len
    }
    return $null
}

function Test-XmpSegment([byte[]]$jpeg) {    $i = 2
    while ($i + 1 -lt $jpeg.Length) {
        if ($jpeg[$i] -ne 0xFF) { $i++; continue }
        $m = $jpeg[$i + 1]
        if ($m -eq 0xDA) { break }
        if ($m -eq 0xD8 -or $m -eq 0x01 -or ($m -ge 0xD0 -and $m -le 0xD7)) { $i += 2; continue }
        $len = ([int]$jpeg[$i + 2] -shl 8) + [int]$jpeg[$i + 3]
        if ($len -lt 2 -or $i + 2 + $len -gt $jpeg.Length) { break }
        if ($m -eq 0xE1) {
            $sig = [Text.Encoding]::ASCII.GetString($jpeg, $i + 4, [Math]::Min(32, $len - 2))
            if ($sig.StartsWith("http://ns.adobe.com/xap/1.0/`0")) { return $true }
        }
        $i += 2 + $len
    }
    return $false
}

function Add-AppSegment([byte[]]$src, [byte]$marker, [byte[]]$payload, [string]$dst) {    $len = $payload.Length + 2
    $seg = New-Object byte[] ($payload.Length + 4)
    $seg[0] = 0xFF; $seg[1] = $marker
    $seg[2] = [byte](($len -shr 8) -band 0xFF); $seg[3] = [byte]($len -band 0xFF)
    [Array]::Copy($payload, 0, $seg, 4, $payload.Length)
    $ms = New-Object System.IO.MemoryStream
    $ms.Write($src, 0, 2)
    $ms.Write($seg, 0, $seg.Length)
    $ms.Write($src, 2, $src.Length - 2)
    [IO.File]::WriteAllBytes($dst, $ms.ToArray())
}
# ④-d 真 GainMap 夹具：开关关闭仍拒绝；打开后主图/增益图各自动熵编码，MPF 重建，
#      并分别验证 ISO / XMP 两种元数据承载。源是产品生成的 256x192 XMP-only Ultra HDR。
$gmFixture = Join-Path $root 'tests/fixtures/jpeg-entropy/gainmap_xmp_src.jpg'
CK (Test-Path $gmFixture) 'GainMap XMP 夹具存在'
if (Test-Path $gmFixture) {
    $gmOffDir = Join-Path $d 'gainmap-off'
    New-Item -ItemType Directory -Force -Path $gmOffDir | Out-Null
    $r = Invoke-Entropy $gmFixture $gmOffDir @('--jpeg-entropy-level', 'basic')
    CK ($r.ExitCode -ne 0 -and $r.Log -match 'GainMap|MPF') ("GainMap 开关关闭仍拒绝（实 rc=" + $r.ExitCode + "）")
    CK (-not (Test-Path (Join-Path $gmOffDir 'gainmap_xmp_src.jpg'))) 'GainMap 开关关闭零产物'

    # 开关只分流“检测到 MPF/GainMap XMP”的容器；普通单图 JPEG 不能因开关打开而失败。
    $normalSwitchDir = Join-Path $d 'gainmap-switch-normal'
    New-Item -ItemType Directory -Force -Path $normalSwitchDir | Out-Null
    $r = Invoke-Entropy $thumbSrc $normalSwitchDir @('--jpeg-entropy-gainmap')
    CK ($r.ExitCode -eq 0) ("普通 JPEG + GainMap 开关打开仍走单图路径（实 rc=" + $r.ExitCode + "）")
    CK (Test-Path (Join-Path $normalSwitchDir 'exif_thumbnail_src.jpg')) '普通 JPEG + GainMap 开关打开有产物'

    $srcSplit = Split-JpegContainer $gmFixture 'gmsrc'
    CK ($null -ne $srcSplit -and $srcSplit.PrimaryLen -gt 0 -and $srcSplit.SecondaryLen -gt 0) 'GainMap 源含主图+增益图'
    if ($null -ne $srcSplit) {
        $srcPriParts = Get-JpegParts $srcSplit.PrimaryPath
        $srcSecParts = Get-JpegParts $srcSplit.SecondaryPath
        $srcPriHash = Get-RgbHash $srcSplit.PrimaryPath 'gmsrc-pri'
        $srcSecHash = Get-RgbHash $srcSplit.SecondaryPath 'gmsrc-sec'

        $gmIsoDir = Join-Path $d 'gainmap-iso'
        New-Item -ItemType Directory -Force -Path $gmIsoDir | Out-Null
        $r = Invoke-Entropy $gmFixture $gmIsoDir @('--jpeg-entropy-gainmap', '--jpeg-entropy-gainmap-metadata', 'iso')
        $gmIso = Join-Path $gmIsoDir 'gainmap_xmp_src.jpg'
        CK ($r.ExitCode -eq 0) ("GainMap ISO 档 exit=0（实 " + $r.ExitCode + "）")
        if (Test-Path $gmIso) {
            $isoSplit = Split-JpegContainer $gmIso 'gmi'
            CK ($null -ne $isoSplit -and $isoSplit.PrimaryLen -gt 0 -and $isoSplit.SecondaryLen -gt 0) 'GainMap ISO 产物仍是两图容器'
            if ($null -ne $isoSplit) {
                $mpf = Get-MpfEntries $isoSplit.Primary
                CK ($null -ne $mpf -and $mpf.Entries.Count -ge 2) ("ISO 产物 MPF 含两条镜像条目（实 " + ($(if ($null -eq $mpf) { 0 } else { $mpf.Entries.Count })) + "）")
                if ($null -ne $mpf -and $mpf.Entries.Count -ge 2) {
                    CK ($mpf.Entries[0].Size -eq $isoSplit.PrimaryLen) ("MPF 主图 size = 主图长度（" + $mpf.Entries[0].Size + "）")
                    CK ($mpf.Entries[1].Size -eq $isoSplit.SecondaryLen) ("MPF 增益图 size = 增益图长度（" + $mpf.Entries[1].Size + "）")
                    CK ($mpf.Entries[1].Abs -eq $isoSplit.PrimaryLen) ("MPF 增益图 offset 命中第二张 SOI（" + $mpf.Entries[1].Abs + "）")
                }
                $isoPriParts = Get-JpegParts $isoSplit.PrimaryPath
                $isoSecParts = Get-JpegParts $isoSplit.SecondaryPath
                CK ((Get-DqtTablesHex $isoSplit.Primary) -eq (Get-DqtTablesHex $srcSplit.Primary)) 'ISO 主图 DQT 量化表不变'
                CK ($isoPriParts.SofHex -eq $srcPriParts.SofHex) 'ISO 主图 SOF 不变'
                CK ((Get-DqtTablesHex $isoSplit.Secondary) -eq (Get-DqtTablesHex $srcSplit.Secondary)) 'ISO 增益图 DQT 量化表不变'
                CK ($isoSecParts.SofHex -eq $srcSecParts.SofHex) 'ISO 增益图 SOF 不变'
                CK ((Get-RgbHash $isoSplit.PrimaryPath 'gmi-pri') -eq $srcPriHash) 'ISO 主图解码 RGB SHA 一致'
                CK ((Get-RgbHash $isoSplit.SecondaryPath 'gmi-sec') -eq $srcSecHash) 'ISO 增益图解码 RGB SHA 一致'
                CK (Test-IsoSegment $isoSplit.Secondary) 'ISO 增益图携带 21496-1 APP2'
                $isoPayload = Get-IsoPayload $isoSplit.Secondary
                CK ($null -ne $isoPayload -and $isoPayload.Length -ge 61) ("ISO 载荷可解析（" + $(if ($null -eq $isoPayload) { 0 } else { $isoPayload.Length }) + " B）")
                if ($null -ne $isoPayload -and $isoPayload.Length -ge 61) {
                    $flags = [int]$isoPayload[4]
                    $altHdr = [double][int](Read-U32At $isoPayload 13 $false) / [double][int](Read-U32At $isoPayload 17 $false)
                    $max0 = [double][int](Read-U32At $isoPayload 29 $false) / [double][int](Read-U32At $isoPayload 33 $false)
                    $off0 = [double][int](Read-U32At $isoPayload 45 $false) / [double][int](Read-U32At $isoPayload 49 $false)
                    CK (($flags -band 0x40) -ne 0) ("ISO flags 含 useBaseColorSpace（实 0x" + $flags.ToString('X2') + "）")
                    CK ([Math]::Abs($altHdr - 2.3) -lt 0.001) ("ISO HDRCapacityMax ≈ 2.3（实 " + $altHdr + "）")
                    CK ([Math]::Abs($max0 - 2.3) -lt 0.001) ("ISO 通道 0 GainMapMax ≈ 2.3（实 " + $max0 + "）")
                    CK ([Math]::Abs($off0 - 0.015625) -lt 0.000001) ("ISO 通道 0 OffsetSDR = 1/64（实 " + $off0 + "）")
                }
                CK (-not (Test-XmpSegment $isoSplit.Secondary)) 'ISO 增益图不再保留旧 hdrgm XMP'
            }
        } else { CK $false 'GainMap ISO 产物存在' }

        $gmXmpDir = Join-Path $d 'gainmap-xmp'
        New-Item -ItemType Directory -Force -Path $gmXmpDir | Out-Null
        $r = Invoke-Entropy $gmIso $gmXmpDir @('--jpeg-entropy-gainmap', '--jpeg-entropy-gainmap-metadata', 'xmp')
        $gmXmp = Join-Path $gmXmpDir 'gainmap_xmp_src.jpg'
        CK ($r.ExitCode -eq 0) ("GainMap XMP 档 exit=0（实 " + $r.ExitCode + "）")
        if (Test-Path $gmXmp) {
            $xmpSplit = Split-JpegContainer $gmXmp 'gmx'
            CK ($null -ne $xmpSplit -and $xmpSplit.PrimaryLen -gt 0 -and $xmpSplit.SecondaryLen -gt 0) 'GainMap XMP 产物仍是两图容器'
            if ($null -ne $xmpSplit) {
                CK (Test-XmpSegment $xmpSplit.Secondary) 'XMP 增益图携带 hdrgm APP1'
                CK (-not (Test-IsoSegment $xmpSplit.Secondary)) 'XMP 增益图不再保留 ISO APP2'
                CK ((Get-RgbHash $xmpSplit.PrimaryPath 'gmx-pri') -eq $srcPriHash) 'XMP 主图解码 RGB SHA 一致'
                CK ((Get-RgbHash $xmpSplit.SecondaryPath 'gmx-sec') -eq $srcSecHash) 'XMP 增益图解码 RGB SHA 一致'
                $exiftool = Join-Path $root 'publish/PLAN/exiftool/exiftool.exe'
                if (Test-Path $exiftool) {
                    $gmTags = ''
                    for ($t = 0; $t -lt 4; $t++) {
                        $gmTags = & $exiftool -s -GainMapMax -HDRCapacityMax $xmpSplit.SecondaryPath 2>&1
                        if ($gmTags -notmatch 'perl\d+\.dll') { break }
                        Start-Sleep -Milliseconds 300
                    }
                    CK ($gmTags -match 'GainMapMax\s*:\s*2\.3' -and $gmTags -match 'HDRCapacityMax\s*:\s*2\.3') 'XMP 增益图保留 GainMapMax/HDRCapacityMax'
                }
            }
        } else { CK $false 'GainMap XMP 产物存在' }

        $gmBothDir = Join-Path $d 'gainmap-both'
        New-Item -ItemType Directory -Force -Path $gmBothDir | Out-Null
        $r = Invoke-Entropy $gmFixture $gmBothDir @('--jpeg-entropy-gainmap', '--jpeg-entropy-gainmap-metadata', 'both', '--jpeg-entropy-level', 'aggressive')
        $gmBoth = Join-Path $gmBothDir 'gainmap_xmp_src.jpg'
        CK ($r.ExitCode -eq 0) ("GainMap 双承载 + 激进档 exit=0（实 " + $r.ExitCode + "）")
        if (Test-Path $gmBoth) {
            $bothSplit = Split-JpegContainer $gmBoth 'gmb'
            CK ($null -ne $bothSplit -and $bothSplit.PrimaryLen -gt 0 -and $bothSplit.SecondaryLen -gt 0) 'GainMap 双承载产物仍是两图容器'
            if ($null -ne $bothSplit) {
                CK ((Test-IsoSegment $bothSplit.Secondary) -and (Test-XmpSegment $bothSplit.Secondary)) '双承载增益图同时含 ISO APP2 与 hdrgm APP1'
                CK ((Get-RgbHash $bothSplit.PrimaryPath 'gmb-pri') -eq $srcPriHash) '双承载主图解码 RGB SHA 一致'
                CK ((Get-RgbHash $bothSplit.SecondaryPath 'gmb-sec') -eq $srcSecHash) '双承载增益图解码 RGB SHA 一致'
            }
        } else { CK $false 'GainMap 双承载产物存在' }
    }
}

# ④-d-2 真元数据承载变体：ISO 在主图、仅 XMP、仅 ISO、XMP 缺 Channels。
# 这四类都不该把主图当增益图，也不该把 1 通道误写成 3 通道。
$exiftool = Join-Path $root 'publish/PLAN/exiftool/exiftool.exe'
$gmXmpOnly = Join-Path $root 'tests/fixtures/jpeg-entropy/gainmap_xmp_only_src.jpg'
$gmIsoOnly = Join-Path $root 'tests/fixtures/jpeg-entropy/gainmap_iso_only_src.jpg'
$gmNoChannels = Join-Path $root 'tests/fixtures/jpeg-entropy/gainmap_no_channels_src.jpg'
$gmIsoPrimary = Join-Path $root 'tests/fixtures/jpeg-entropy/gainmap_iso_primary_src.jpg'
$gmBackward = Join-Path $root 'tests/fixtures/jpeg-entropy/gainmap_backward_src.jpg'
CK (Test-Path $gmXmpOnly) 'GainMap XMP-only 夹具存在'
CK (Test-Path $gmIsoOnly) 'GainMap ISO-only 夹具存在'
CK (Test-Path $gmNoChannels) 'GainMap 无 Channels 夹具存在'
CK (Test-Path $gmIsoPrimary) 'GainMap ISO-在主图夹具存在'
CK (Test-Path $gmBackward) 'GainMap backward-direction 夹具存在'

if ((Test-Path $gmXmpOnly) -and (Test-Path $gmIsoOnly) -and (Test-Path $gmNoChannels) -and (Test-Path $gmIsoPrimary)) {
    $xmpOnlySrc = Split-JpegContainer $gmXmpOnly 'gmxo-src'
    $xmpOnlyDir = Join-Path $d 'gainmap-xmp-only-iso'
    New-Item -ItemType Directory -Force -Path $xmpOnlyDir | Out-Null
    $r = Invoke-Entropy $gmXmpOnly $xmpOnlyDir @('--jpeg-entropy-gainmap', '--jpeg-entropy-gainmap-metadata', 'iso')
    $xmpOnlyOut = Join-Path $xmpOnlyDir 'gainmap_xmp_only_src.jpg'
    CK ($r.ExitCode -eq 0) ("XMP-only 源 ISO 输出 exit=0（实 " + $r.ExitCode + "）")
    if ((Test-Path $xmpOnlyOut) -and $null -ne $xmpOnlySrc) {
        $xo = Split-JpegContainer $xmpOnlyOut 'gmxo'
        CK ($null -ne $xo -and (Test-IsoSegment $xo.Secondary)) 'XMP-only 源输出携带 ISO APP2'
        CK ((Get-RgbHash $xo.SecondaryPath 'gmxo-sec') -eq (Get-RgbHash $xmpOnlySrc.SecondaryPath 'gmxo-src-sec')) 'XMP-only 源输出增益图像素不变'
    }

    $isoOnlySrc = Split-JpegContainer $gmIsoOnly 'gmio-src'
    $isoOnlyDir = Join-Path $d 'gainmap-iso-only-xmp'
    New-Item -ItemType Directory -Force -Path $isoOnlyDir | Out-Null
    $r = Invoke-Entropy $gmIsoOnly $isoOnlyDir @('--jpeg-entropy-gainmap', '--jpeg-entropy-gainmap-metadata', 'xmp')
    $isoOnlyOut = Join-Path $isoOnlyDir 'gainmap_iso_only_src.jpg'
    CK ($r.ExitCode -eq 0) ("ISO-only 源 XMP 输出 exit=0（实 " + $r.ExitCode + "）")
    if ((Test-Path $isoOnlyOut) -and $null -ne $isoOnlySrc) {
        $io = Split-JpegContainer $isoOnlyOut 'gmio'
        CK ($null -ne $io -and -not (Test-IsoSegment $io.Secondary)) 'ISO-only 源 XMP 输出不残留 ISO APP2'
        CK ((Get-RgbHash $io.SecondaryPath 'gmio-sec') -eq (Get-RgbHash $isoOnlySrc.SecondaryPath 'gmio-src-sec')) 'ISO-only 源输出增益图像素不变'
        $xmpRead = ''
        for ($t = 0; $t -lt 4; $t++) {
            $xmpRead = & $exiftool -s -GainMapMax $io.SecondaryPath 2>&1
            if ($xmpRead -notmatch 'perl\d+\.dll') { break }
            Start-Sleep -Milliseconds 300
        }
        CK ($xmpRead -match 'GainMapMax\s*:\s*2\.3') 'ISO-only 源生成的次图 hdrgm 属性可被 exiftool 读取'
        $xmpText = [Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes($io.SecondaryPath))
        CK ($xmpText -cmatch 'hdrgm:BaseRenditionIsHDR') 'ISO-only 源生成的次图 XMP 使用规范 hdrgm:BaseRenditionIsHDR 大小写'
    }

    $noChDir = Join-Path $d 'gainmap-no-channels'
    New-Item -ItemType Directory -Force -Path $noChDir | Out-Null
    $r = Invoke-Entropy $gmNoChannels $noChDir @('--jpeg-entropy-gainmap', '--jpeg-entropy-gainmap-metadata', 'iso')
    $noChOut = Join-Path $noChDir 'gainmap_no_channels_src.jpg'
    CK ($r.ExitCode -eq 0) ("XMP 缺 Channels 源 exit=0（实 " + $r.ExitCode + "）")
    if (Test-Path $noChOut) {
        $nc = Split-JpegContainer $noChOut 'gmnc'
        $ncPayload = if ($null -ne $nc) { Get-IsoPayload $nc.Secondary } else { $null }
        CK ($null -ne $ncPayload -and $ncPayload.Length -ge 61) 'XMP 缺 Channels 源输出 ISO 载荷可解析'
        if ($null -ne $ncPayload -and $ncPayload.Length -ge 61) {
            CK (([int]$ncPayload[4] -band 0x80) -eq 0) 'XMP 缺 Channels 时按次图 1 通道写 ISO（不误写 3 通道）'
        }
    }

    $isoPriSrc = Split-JpegContainer $gmIsoPrimary 'gmip-src'
    $isoPriDir = Join-Path $d 'gainmap-iso-primary'
    New-Item -ItemType Directory -Force -Path $isoPriDir | Out-Null
    $r = Invoke-Entropy $gmIsoPrimary $isoPriDir @('--jpeg-entropy-gainmap', '--jpeg-entropy-gainmap-metadata', 'iso')
    $isoPriOut = Join-Path $isoPriDir 'gainmap_iso_primary_src.jpg'
    CK ($r.ExitCode -eq 0) ("ISO 在主图 exit=0（实 " + $r.ExitCode + "）")
    if ((Test-Path $isoPriOut) -and $null -ne $isoPriSrc) {
        $ip = Split-JpegContainer $isoPriOut 'gmip'
        CK ($null -ne $ip -and (Test-IsoSegment $ip.Secondary)) 'ISO 在主图时输出仍把增益图作为次图并携带 ISO'
        CK ((Get-RgbHash $ip.SecondaryPath 'gmip-sec') -eq (Get-RgbHash $isoPriSrc.SecondaryPath 'gmip-src-sec')) 'ISO 在主图时输出次图像素不变（未把主图当增益图）'
    }

    if (Test-Path $gmBackward) {
        $backSrc = Split-JpegContainer $gmBackward 'gmbw-src'
        $backDir = Join-Path $d 'gainmap-backward'
        New-Item -ItemType Directory -Force -Path $backDir | Out-Null
        $r = Invoke-Entropy $gmBackward $backDir @('--jpeg-entropy-gainmap', '--jpeg-entropy-gainmap-metadata', 'iso')
        $backOut = Join-Path $backDir 'gainmap_backward_src.jpg'
        CK ($r.ExitCode -eq 0) ("backward-direction 源 exit=0（实 " + $r.ExitCode + "）")
        if ((Test-Path $backOut) -and $null -ne $backSrc) {
            $bw = Split-JpegContainer $backOut 'gmbw'
            $bwPayload = if ($null -ne $bw) { Get-IsoPayload $bw.Secondary } else { $null }
            CK ($null -ne $bwPayload -and $bwPayload.Length -gt 4 -and (([int]$bwPayload[4] -band 0x04) -ne 0)) 'backward-direction ISO flags bit2 原样保留'
            CK ((Get-RgbHash $bw.SecondaryPath 'gmbw-sec') -eq (Get-RgbHash $backSrc.SecondaryPath 'gmbw-src-sec')) 'backward-direction 源输出增益图像素不变'
        }
    }
}

$xmpPayload = [Text.Encoding]::UTF8.GetBytes("http://ns.adobe.com/xap/1.0/`0<x:xmpmeta><rdf:Description hdrgm:Version=`"1.0`"/></x:xmpmeta>")
$gm = Join-Path $d 'gainmap.jpg'
Add-AppSegment $thumbBytes 0xE1 $xmpPayload $gm
$gmDir = Join-Path $d 'gainmap-out'
$r = Invoke-Entropy $gm $gmDir @('--jpeg-entropy-level', 'aggressive')
CK ($r.ExitCode -ne 0 -and $r.Log -match 'GainMap') ("GainMap 源拒绝（实 rc=" + $r.ExitCode + "）")
CK (-not (Test-Path (Join-Path $gmDir 'gainmap.jpg'))) 'GainMap 拒绝零产物'

$mpfPayload = [Text.Encoding]::ASCII.GetBytes("MPF`0dummy")
$mpf = Join-Path $d 'mpf.jpg'
Add-AppSegment $thumbBytes 0xE2 $mpfPayload $mpf
$mpfDir = Join-Path $d 'mpf-out'
$r = Invoke-Entropy $mpf $mpfDir @('--jpeg-entropy-level', 'aggressive')
CK ($r.ExitCode -ne 0 -and $r.Log -match 'MPF') ("MPF 源拒绝（实 rc=" + $r.ExitCode + "）")
CK (-not (Test-Path (Join-Path $mpfDir 'mpf.jpg'))) 'MPF 拒绝零产物'

# 开关打开也不能把“长得像 GainMap”的单图/坏 MPF 放过去：仍须零产物失败。
$gmOnDir = Join-Path $d 'gainmap-on-invalid'
$r = Invoke-Entropy $gm $gmOnDir @('--jpeg-entropy-gainmap')
CK ($r.ExitCode -ne 0) ("假 GainMap 开关打开仍失败（实 rc=" + $r.ExitCode + "）")
CK (-not (Test-Path (Join-Path $gmOnDir 'gainmap.jpg'))) '假 GainMap 开关打开零产物'
$mpfOnDir = Join-Path $d 'mpf-on-invalid'
$r = Invoke-Entropy $mpf $mpfOnDir @('--jpeg-entropy-gainmap')
CK ($r.ExitCode -ne 0) ("坏 MPF 开关打开仍失败（实 rc=" + $r.ExitCode + "）")
CK (-not (Test-Path (Join-Path $mpfOnDir 'mpf.jpg'))) '坏 MPF 开关打开零产物'

# ③ 截断 JPEG 必须失败且零产物
$trunc = Join-Path $d 'trunc.jpg'
$sb = [IO.File]::ReadAllBytes($src)
[IO.File]::WriteAllBytes($trunc, $sb[0..($sb.Length - 201)])
$truncDir = Join-Path $d 'truncout'
$r = Invoke-Entropy $trunc $truncDir
CK ($r.Log -match '失败' -and $r.ExitCode -ne 0) ("截断 JPEG 拒绝（日志点名失败且非 0 退出，实 rc=" + $r.ExitCode + "）")
CK (-not (Test-Path (Join-Path $truncDir 'trunc.jpg'))) '截断 JPEG 零产物'

# ⑤ 替换源文件模式：候选先做解码像素逐哈希校验，通过后才原子替换源文件。
#   任何校验失败必须源文件零改动；成功/失败都不得在源目录残留 .replace.tmp / .replace.bak。
Write-Output "`n--- ⑤ 替换源文件 ---"
$replaceSrc = Join-Path $d 'replace-source.jpg'
Copy-Item -LiteralPath $src -Destination $replaceSrc
$replaceBeforeHash = (Get-FileHash -LiteralPath $replaceSrc -Algorithm SHA256).Hash
$replaceBeforeRgb = Get-RgbHash $replaceSrc 'replace-before'
$r = Invoke-Replace $replaceSrc
CK ($r.ExitCode -eq 0) ("替换模式 exit=0（实 " + $r.ExitCode + "）")
CK (Test-Path -LiteralPath $replaceSrc) '替换模式源文件仍存在'
$replaceAfterHash = (Get-FileHash -LiteralPath $replaceSrc -Algorithm SHA256).Hash
CK ($replaceAfterHash -ne $replaceBeforeHash) '源文件字节已替换'
CK ($replaceBeforeRgb -and $replaceBeforeRgb -eq (Get-RgbHash $replaceSrc 'replace-after')) '替换后解码 RGB SHA 与源一致'
$replaceTemp = Get-ReplaceTemps $replaceSrc
CK ($replaceTemp.Count -eq 0) ("替换成功后源目录无事务临时件（实 " + $replaceTemp.Count + "）")

$replaceMtime = [IO.File]::GetLastWriteTimeUtc($replaceSrc)
$replaceHash2 = (Get-FileHash -LiteralPath $replaceSrc -Algorithm SHA256).Hash
$r = Invoke-Replace $replaceSrc
CK ($r.ExitCode -eq 0) ("已是最终态再跑 exit=0（实 " + $r.ExitCode + "）")
CK ((Get-FileHash -LiteralPath $replaceSrc -Algorithm SHA256).Hash -eq $replaceHash2) '已是最终态不改源文件字节'
CK ([IO.File]::GetLastWriteTimeUtc($replaceSrc) -eq $replaceMtime) '已是最终态不改源文件 mtime'
CK ($r.Log -match '已是最终态|unchanged') '已是最终态状态点名未替换'

# 只读源必须拒绝，源字节与 mtime 不变。
$readonlySrc = Join-Path $d 'replace-readonly.jpg'
Copy-Item -LiteralPath $src -Destination $readonlySrc
Set-ItemProperty -LiteralPath $readonlySrc -Name IsReadOnly -Value $true
$readonlyHash = (Get-FileHash -LiteralPath $readonlySrc -Algorithm SHA256).Hash
$r = Invoke-Replace $readonlySrc
CK ($r.ExitCode -ne 0) ("只读源拒绝（实 rc=" + $r.ExitCode + "）")
CK ((Get-FileHash -LiteralPath $readonlySrc -Algorithm SHA256).Hash -eq $readonlyHash) '只读源字节不变'
CK ($r.Log -match 'read-only') '只读源日志点名 read-only'
Set-ItemProperty -LiteralPath $readonlySrc -Name IsReadOnly -Value $false

# 候选被外部篡改：像素哈希必须 mismatch，源文件零改动且事务临时件被清理。
$tamperSrc = Join-Path $d 'replace-tamper.jpg'
$tamperAlt = Join-Path $d 'replace-tamper-alt.jpg'
& $ff -y -v error -f lavfi -i 'testsrc2=size=2000x1500' -frames:v 1 -q:v 2 $tamperSrc 2>$null
& $ff -y -v error -f lavfi -i 'testsrc=size=2000x1500' -frames:v 1 -q:v 2 $tamperAlt 2>$null
$tamperHash = (Get-FileHash -LiteralPath $tamperSrc -Algorithm SHA256).Hash
$tamperJob = Start-Job -ScriptBlock {
    param($dir, $alt)
    $deadline = [DateTime]::UtcNow.AddSeconds(20)
    while ([DateTime]::UtcNow -lt $deadline) {
        $f = Get-ChildItem -LiteralPath $dir -Filter '*.replace.tmp' -Force -ErrorAction SilentlyContinue |
             Select-Object -First 1
        if ($f) {
            # 等写入稳定：JpegEntropyService 可能刚 create 文件、还没写完候选；
            # 过早覆盖会被随后的 WriteAllBytes 覆盖回去，测不到篡改。
            $len1 = $f.Length
            Start-Sleep -Milliseconds 200
            try { $f.Refresh() } catch { }
            if ($f.Length -ne $len1 -or $f.Length -le 0) { continue }
            try { Copy-Item -LiteralPath $alt -Destination $f.FullName -Force -ErrorAction Stop; 'tampered'; return }
            catch { Start-Sleep -Milliseconds 20 }
        }
        Start-Sleep -Milliseconds 5
    }
    'timeout'
} -ArgumentList $d, $tamperAlt
$r = Invoke-Replace $tamperSrc @() 2500
Wait-Job $tamperJob -Timeout 25 | Out-Null
$tamperJobOut = Receive-Job $tamperJob
Remove-Job $tamperJob -Force -ErrorAction SilentlyContinue
CK ($tamperJobOut -match 'tampered') ("候选篡改已注入（" + $tamperJobOut + "）")
CK ($r.ExitCode -ne 0 -and $r.Log -match 'pixel hash mismatch|post-replace verification failed') ("篡改候选被校验拒绝（实 rc=" + $r.ExitCode + "）")
CK ((Get-FileHash -LiteralPath $tamperSrc -Algorithm SHA256).Hash -eq $tamperHash) '篡改候选源文件零改动'
$tamperTemp = Get-ReplaceTemps $tamperSrc
CK ($tamperTemp.Count -eq 0) ("篡改失败后无事务临时件（实 " + $tamperTemp.Count + "）")

# GainMap/MPF 容器：主图+增益图两张都必须通过像素哈希。
$gmSrc = Join-Path $root 'tests/fixtures/jpeg-entropy/gainmap_xmp_src.jpg'
if (Test-Path $gmSrc) {
    $gmReplace = Join-Path $d 'replace-gainmap.jpg'
    Copy-Item -LiteralPath $gmSrc -Destination $gmReplace
    $gmBefore = (Get-FileHash -LiteralPath $gmReplace -Algorithm SHA256).Hash
    $r = Invoke-Replace $gmReplace @('--jpeg-entropy-gainmap')
    CK ($r.ExitCode -eq 0) ("GainMap 替换 exit=0（实 " + $r.ExitCode + "）")
    CK ((Get-FileHash -LiteralPath $gmReplace -Algorithm SHA256).Hash -ne $gmBefore) 'GainMap 替换已改写源文件'
    CK ($r.Log -match 'pixel primary' -and $r.Log -match 'pixel gainmap') 'GainMap 主图/增益图均做像素哈希'
    CK (@(Get-ReplaceTemps $gmReplace).Count -eq 0) 'GainMap 替换后无事务临时件'
} else {
    CK $false 'GainMap 替换夹具存在'
}

# ffmpeg mjpeg 会写 1x2/1x2/1x2 的非标准 4:4:4 采样；采样归一必须通过。
$layout444 = Join-Path $d 'replace-444.jpg'
& $ff -y -v error -f lavfi -i 'testsrc2=size=127x95' -frames:v 1 -pix_fmt yuvj444p -q:v 3 $layout444 2>$null
$r = Invoke-Replace $layout444
CK ($r.ExitCode -eq 0 -and $r.Log -match 'yuvj444p|替换成功|源文件已替换') ("4:4:4 采样替换通过（实 rc=" + $r.ExitCode + "）")
CK (@(Get-ReplaceTemps $layout444).Count -eq 0) '4:4:4 替换后无事务临时件'

# CLI 冲突：替换模式不接受输出目录/不覆盖/保留结构/合成，且必须显式 entropy-only + JPEG + 唯一源。
$conflictSrc = Join-Path $d 'replace-conflict.jpg'
Copy-Item -LiteralPath $src -Destination $conflictSrc
$conflictHash = (Get-FileHash -LiteralPath $conflictSrc -Algorithm SHA256).Hash
$conflictPng = Join-Path $d 'replace-conflict.png'
& $ff -y -v error -f lavfi -i 'testsrc2=size=64x64' -frames:v 1 $conflictPng 2>$null
$conflictCases = @(
    @{ Name = '拒绝 -o'; Args = @('--headless', '-i', $conflictSrc, '-o', (Join-Path $d 'conflict-out'), '-f', 'jpg', '--jpeg-encoder', 'entropy-only', '--jpeg-entropy-replace-source') },
    @{ Name = '拒绝 --no-overwrite'; Args = @('--headless', '-i', $conflictSrc, '-f', 'jpg', '--jpeg-encoder', 'entropy-only', '--jpeg-entropy-replace-source', '--no-overwrite') },
    @{ Name = '拒绝 --preserve-structure'; Args = @('--headless', '-i', $conflictSrc, '-f', 'jpg', '--jpeg-encoder', 'entropy-only', '--jpeg-entropy-replace-source', '--preserve-structure') },
    @{ Name = '拒绝 --compose-gainmap'; Args = @('--headless', '-i', $conflictSrc, '-f', 'jpg', '--jpeg-encoder', 'entropy-only', '--jpeg-entropy-replace-source', '--compose-gainmap') },
    @{ Name = '拒绝非 JPEG 源'; Args = @('--headless', '-i', $conflictPng, '-f', 'jpg', '--jpeg-encoder', 'entropy-only', '--jpeg-entropy-replace-source') },
    @{ Name = '拒绝非 entropy-only'; Args = @('--headless', '-i', $conflictSrc, '-f', 'jpg', '--jpeg-entropy-replace-source') },
    @{ Name = '拒绝重复源'; Args = @('--headless', '-i', $conflictSrc, $conflictSrc, '-f', 'jpg', '--jpeg-encoder', 'entropy-only', '--jpeg-entropy-replace-source') }
)
foreach ($case in $conflictCases) {
    $r = Invoke-Cli $case.Args
    CK ($r.ExitCode -ne 0) ($case.Name + "（实 rc=" + $r.ExitCode + "）")
}
CK ((Get-FileHash -LiteralPath $conflictSrc -Algorithm SHA256).Hash -eq $conflictHash) 'CLI 冲突全部未动源文件'

Write-Output ("===== jpeg-entropy: PASS=$pass FAIL=$fail =====")
if ($fail -gt 0) { exit 1 }
exit 0
