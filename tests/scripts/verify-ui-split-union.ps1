# ═══════════════════════════════════════════════════════════════════════════════
# _accept-ui-split-union.ps1 —— UI 拆分验收（**并集判据**，权威口径）
#
# 【为什么用并集而不是"每组各对一次"】
#   5 个工程的 mode 划分**不是**断言名的划分：个别断言跑在别的组的代码块里
#   （例：`B1 H11 …`/`B2 I3 …`/`B3 I9 …` 是"任务 B"编号的 TempDir 断言，
#   却写在 H/I 组的块尾）。⇒ 逐工程按组字母算期望值必然对不上，
#   而**唯一正确的判据**是：
#       ① 旧宿主全量的断言名集合  ==  5 个工程全组输出断言名的**并集**
#       ② 差集两个方向都必须为空（missing = 0 且 extra = 0）
#       ③ 并集计数 == 旧宿主汇总行里的 $expectedOldCount（登记在 §3 上方，改断言数必须同步它）
#
# 【步骤】
#   1. 跑一次旧 UiTestHost（未修改，仍在仓里）→ 取它的断言名集合 + 汇总行
#   2. 逐个工程跑**全组**（不传 mode，与 verify-ui-host 同形）→ 并集
#      ⚠ 2026-11-12 从「逐 mode 跑」改「全组跑」：受管轮（runner 设 FFMPEGGUI_* env）下
#        按 mode 过滤的 ui-mode 'ui-end-to-end' 臂（只跑 E,F,G）里 G2 **确定性红**
#        （workers=[] + muxer EINVAL exit -22，2/2；全序列六条全绿——批 4·3+4 钉出）。
#        产品无「只跑 E,F,G」形态，union 也不需要 per-mode 计数 ⇒ 改全组跑后该缺口消失，
#        且 19 次进程 → 5 次（提速 ~1 分钟）。5 工程全组断言名并集与逐 mode 并集恒等
#        （bare 轮 473/473 双向验证）。
#   3. 比对 + 报 diff
#
# ⚠ 并发互斥：UI 测试共用全局态，与别的 UI 宿主实例同时跑会抖动 ⇒ 开头显式拒绝。
# ═══════════════════════════════════════════════════════════════════════════════

param(
    [int]$TimeoutSec = 240,
    [switch]$SkipOldHost
)

$ErrorActionPreference = 'Continue'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $root

$env:FFMPEGGUI_PLAN_DIR = (Join-Path $root 'publish/PLAN')
$srcDir = Join-Path $root 'tests/output/sources'

# ── 断言计数基线（1a / 3c / 3d 共用的**唯一真值**；不要在下面再写一遍字面量）──
#   演进：2026-10-07 = 409；2026-10-09 = 413（旧宿主 GroupC 增 C6 组 4 条 ——
#   JPEG LI「固定码表 vs 渐进档」冲突提示，见 UiTestHost/Program.cs 与 Tests.UiCore）。
#   抬这个数必须同时看到 3c（新旧集合相等）仍 PASS：只抬 1a/3d 而 3c 红，就是"用改数掩盖丢断言"。
#   2026-10-12 = 417（GroupO 增 **O4 四条**：`O4 前置(反控)` + `O4a/O4b/O4c` 晚到刷新保持色域/位深/质量；
#   配套产品侧把 D-1 的「快照—回放」扩到两处**没换格式**的晚到刷新 ——
#   立条动机：O2/O3 长期间歇红，同一份二进制秒级连跑一次红一次绿，红的读数是 `auto/auto/92`
#   （92 = `GetDefaultQuality("jpg")`）⇒ 根因在 `Dispatcher.UIThread.Post` 那拍，不在开关处理器。
#   实测旧宿主 `417 PASS / 0 FAIL`、拆分并集同数 ⇒ 3c 仍 PASS 才允许抬。）
#   2026-10-12 再 = 419（同组增 **O5 两条**：`O5a` 晚到的**编码器列表**刷新保持所选后端 + `O5b` 命令里
#   `-c:v` 仍是它。产品侧同族第三处：`RefreshEncoderListAsync` 跨 await 后**无条件**选默认编码器
#   ⇒ 与它自己上方"可用性诚实…避免『实际编码器 ≠ 用户所选』"相反。判据确定性（反射跑完那次刷新）：
#   修前 3/3 红、修后 13/0。⚠ 抬数同时 3c 必须仍 PASS —— 实测旧宿主与拆分并集同为 419。）
#   2026-10-13 = 421（GroupJ 增 **J8d 两条**：`J8d 前置：高级 trc 已设为非 auto` +
#   `J8d 选 ColorSpaceCombo=auto ⇒ 高级 trc 保持原值`。这**不是**新增产品行为，而是给一条
#   原本只写在注释里的规范事实找落点 —— 事实：`auto` 分支只清冲突提示（`MainWindow.xaml.cs:3594-3600`），
#   **不**复位高级三元组 ⇒ 断言前的复位必须显式做。它原先由死包装 `UiHost.ResetAdvancedColorToAuto`
#   的注释独家承载（该包装自 J8 换成 `SelectColorSpaceSettled` 后全仓零调用点）；
#   事实进了断言 ⇒ 同一批把死包装删掉（`R-9 零死包装` 与 `R-1..R-5 逐字节` 仍 19/0、22/0）。
#   ⚠ 抬数同前例：3c 仍 PASS（实测旧宿主 421 PASS / 0 FAIL，拆分并集同数）。
#   2026-10-27 与 `origin/main` 合流 = **430**（+9，全部来自远端那批为"JPEG 元数据三档下拉"写的 UI/CLI 判据：
#   `tests/projects/UiTestHost/Program.cs` 的 **O6a–O6g 七条**（下拉恰好三档 / 默认档 iso / xmp 档不锁通道 /
#   三档采集落进预设快照）+ **M2 两条**（CLI 取值轴与默认值锁）。抬数前提与历次相同：
#   **3c 必须仍 PASS** —— 整轮 20261027e 实测旧宿主 `430 PASS / 0 FAIL`，拆分并集同为 430（一对一改名守恒），
#   `verify-ui-split-reproducible` 与 `verify-ui-split-verbatim` 同轮 0 红 ⇒ 生成件与权威源逐字一致，
#   这 9 条不是"手改拆分侧"造出来的差额。
#   2026-11-09（R3）= **446**（+16：GroupJ 增 **J17a–J17h 八条** ColorConflictLabel 显示逻辑
#   （此前 verify-ui-* 零显示断言）+ **J18a–J18h 八条** ColorToneMapCombo/ColorEngineCombo 采集映射
#   （CLI 色彩开关 tone-map/engine 的 GUI 承接，断言载体 = CollectOptionsFromUiAsync 的 options 字段）。
#   改断言改单体、_gen-ui-split.ps1 重新切片；与 verify-ui-param-matrix.ps1 的 $jExpected=114、
#   verify-ui-host.ps1 的 ui-sweep=157/合计=446 同批抬表。）
#   2026-11-10（color-matrix-options 批 T7）= **454**（+8：GroupJ 增 **J19a–J19h 八条**
#   OutputMatrixCombo out-matrix 采集映射（--color-out-matrix 的 GUI 承接，C-GUI@1 基本区控件；
#   断言载体同 J18 = options.ColorOutMatrix 字段；条目本地化 ⇒ 按 SelectedIndex 语义选档；
#   语义锁 = bt601→smpte170m 别名归一 / 不受 useAdv 门控 / 预设回放 null 早退 + bt601 归位）。
#   改断言改单体、_gen-ui-split.ps1 重新切片；实测拆分 ui-sweep `122 PASS / 0 FAIL`
#   （J=122；宿主跑分见 tests/output/_tmp/color-matrix-t7-probe/j19run.log）；
#   与 verify-ui-param-matrix.ps1 的 $jExpected=122、verify-ui-host.ps1 的 ui-sweep=165/
#   合计=454 同批抬表——三把尺同一来历。）
#   2026-11-11（CMX 一致性批 CMX-3）= **458**（+4：J19 段按 CMX-2 能力过滤行为重写并新增
#   **J19i–J19l 四条**——avif 过滤集条数与在集判定 / ycgco·fcc·xyb 被过滤判定 /
#   jpg(cjpegli) backend 感知过滤集 / 切格式失效重置 auto。改写动因 = CMX-2 的
#   RefillOutMatrixComboForFormat 落地后旧断言全数失效（基线轮实测 ui-sweep 116/6）；
#   实测拆分 ui-sweep mode `126 PASS / 0 FAIL`（J=126，tests/output/_tmp/cmx3-gate/j19-after.log），
#   verify-ui-split-reproducible 19/0；与 verify-ui-param-matrix.ps1 的 $jExpected=126、
#   verify-ui-host.ps1 的 ui-sweep=169/合计=458 同批抬表——三把尺同一来历。）
#   2026-11-12（测试模块化批 2 模块 2，取消路径 G2）= **464**（+6：G 组增 G2 六条——点停止→已停止+
#   子进程死+无半截产物+无已完成项+前置输入；改断言改单体后 _gen-ui-split.ps1 重跑；与 verify-ui-host.ps1
#   的 ui-mode=59/合计=464、_module-registry.json locks 同批抬表——三把尺同一来历。）
#   2026-11-12（测试模块化批 4·3+4）= **473**（+9：N 组增 N8 五条设置重启 + N9 四条子窗口冒烟
#   ⇒ ui-core 84/合计=473，verify-ui-host.ps1 与 _module-registry.json locks 同批抬表。）
#   2026-11-14（策略单选不再自动联动批）= **475**（+2：ui-color I 组 I5/I6/I7 改写为新口径
#   + 新增 I5b(P3PQ)/I9(切格式)；删 AutoLinkIccModeFromColorSpace 隐式联动。
#   改断言改单体、_gen-ui-split.ps1 重切片；与 verify-ui-host.ps1 ui-color=91/合计=475、
#   _module-registry.json locks 同批抬表——三把尺同一来历。）
#   2026-11-14（色彩 UI 联动审计 + JPEG ICC 版本下拉批）= **487**（+12：ui-color I 组新增
#   I11 策略面板锁定审计 8 条 + I12 JPEG ICC 版本下拉 4 条；拆除 DetectColorConflicts 的
#   isBaking 三元组灰化纯副作用锁。改断言改单体、_gen-ui-split.ps1 重切片；
#   与 verify-ui-host.ps1 ui-color=103/合计=487、_module-registry.json locks 同批抬表。）
#   2026-11-16（队列停止语义修复批 UI-01/02/03/05/06 + oxipng 面板锁 UI-04）= **497**
#   （+10：ui-mode G 组增 G2b 管道停止 4 条 + G2c 优雅停止 IsRunning=false 3 条 ⇒ ui-mode 59→66；
#   ui-core C 组增 C22 oxipng 面板显隐+默认 max 3 条 ⇒ ui-core 84→87；
#   改断言改单体、_gen-ui-split.ps1 重切片；与 _module-registry.json locks 同批抬表——三把尺同一来历。）
#   2026-11-24（色彩矩阵 GUI 收口）= **520**：首轮 N11/N12/N13 共 11 条，覆盖 rgb 锁、预设二次回放、
#   GUI→CLI 采集一致性与 G8 重置提示；R5/R6 复核再增 4 条（NVENC/QSV/AMF 候选集 + NVENC 12-bit 回放）。
#   2026-12-08（GainMap 熵编码开关）= **524**：ui-core C23 增 4 条（开关显隐、承载下拉、hdrgm 提示、关闭回收）。
#   2026-12-09（替换源文件免责声明）= **533**：ui-core C24 增 9 条（10s 倒计时、输出目录禁用、取消恢复）。
#   2026-12-10（真实 GUI i18n）：ui-i18n 的 9 条用独立 `[I18N PASS]`，不匹配 `[PASS]` ⇒ 不进并集，533 不变。
#   单体与拆分件由生成器同步，锁表同批抬。
$expectedOldCount = 533
# 一对一改名 ⇒ 新旧总数相同（不是 408/412）
$expectedNewCount = $expectedOldCount

$pass = 0; $fail = 0
function CK([bool]$ok, [string]$msg) {
    if ($ok) { Write-Host "PASS $msg" -ForegroundColor Green; $script:pass++ }
    else     { Write-Host "FAIL $msg" -ForegroundColor Red;   $script:fail++ }
}

Write-Host "===== accept-ui-split-union =====" -ForegroundColor Cyan

# ── 并发互斥（fail-closed，不给被污染的绿）────────────────────────────────────
# ⚠ 先**等**一小段（前一次跑剩的实例/被超时击杀的孤儿可能正在退出），
#   再判定。若仍在跑则拒绝出结论 —— UI 测试共用全局态，并发读数会抖动。
$rivalNames = @('UiTestHost','Tests.UiCore','Tests.UiMode','Tests.UiColor','Tests.UiSweep','Tests.UiCli')
$rivals = @()
for ($try = 0; $try -lt 12; $try++) {
    $rivals = @(Get-Process -Name $rivalNames -ErrorAction SilentlyContinue)
    if ($rivals.Count -eq 0) { break }
    if ($try -eq 0) { Write-Host "waiting for prior UI hosts to exit: $((($rivals | ForEach-Object { "$($_.ProcessName)#$($_.Id)" }) -join ', '))" }
    Start-Sleep -Seconds 5
}
if ($rivals.Count -gt 0) {
    Write-Host "FAIL 前置：无其它 UI 宿主在跑（发现：$((($rivals | ForEach-Object { "$($_.ProcessName)#$($_.Id)" }) -join ', '))）" -ForegroundColor Red
    Write-Host "      UI 测试共用全局态，并发会让读数抖动 ⇒ 拒绝在争用下判定。" -ForegroundColor Yellow
    Write-Host "===== ui-split-union: PASS=0 FAIL=1 =====" -ForegroundColor Cyan
    exit 1
}
CK $true "0 前置：仓库安静（无其它 UI 宿主在跑）"

$work = Join-Path $root ('tests/output/ui-split-union/' + [guid]::NewGuid().ToString('N').Substring(0, 12))
New-Item -ItemType Directory -Path $work -Force | Out-Null
# 子宿主必须拿到可写 TEMP；裸跑门禁时 %TEMP% 可能是 C:\Windows\TEMP（非提权拒绝）。
$tmpRoot = Join-Path $work 'tmp'
New-Item -ItemType Directory -Path $tmpRoot -Force | Out-Null
$env:TMP = $tmpRoot
$env:TEMP = $tmpRoot
$env:TMPDIR = $tmpRoot

function Invoke-Exe([string]$exePath, [string[]]$exeArgs, [int]$timeoutMs) {
    $tag  = [guid]::NewGuid().ToString('N').Substring(0, 8)
    $outF = Join-Path $work "o_$tag.txt"
    $errF = Join-Path $work "e_$tag.txt"
    $rcF  = Join-Path $work "r_$tag.txt"
    $q = @(); foreach ($a in $exeArgs) { $q += ("'" + ($a -replace "'", "''") + "'") }
    $inner = "& '" + ($exePath -replace "'", "''") + "' " + ($q -join ' ') +
             "; [System.IO.File]::WriteAllText('" + ($rcF -replace "'", "''") + "', [string]`$LASTEXITCODE)"
    $p = Start-Process -FilePath ((Get-Process -Id $PID).Path) -ArgumentList @('-NoProfile', '-Command', $inner) `
            -NoNewWindow -PassThru -RedirectStandardOutput $outF -RedirectStandardError $errF
    $finished = $false
    try { $finished = $p.WaitForExit($timeoutMs) } catch { }
    $timedOut = $false
    if (-not $finished) {
        $timedOut = $true
        try { & taskkill.exe /PID $p.Id /T /F 2>$null | Out-Null } catch { }
        try { $null = $p.WaitForExit(5000) } catch { }
        if (-not $p.HasExited) { try { $p.Kill() } catch { } }
    }
    $rc = -1
    if (Test-Path $rcF) { try { $rc = [int]([System.IO.File]::ReadAllText($rcF).Trim()) } catch { $rc = -1 } }
    # ⚠ 读输出要重试（超时击杀后句柄可能未释放）
    $txt = ''
    if (Test-Path $outF) {
        for ($k = 0; $k -lt 20; $k++) {
            try { $txt = [System.IO.File]::ReadAllText($outF); break } catch { Start-Sleep -Milliseconds 200 }
        }
    }
    return @{ ExitCode = $rc; TimedOut = $timedOut; Text = $txt }
}

# 从输出里取**断言名集合**（`[PASS] name` / `[FAIL] name :: detail` ⇒ 只留 name）
function Get-Names([string]$text) {
    $s = New-Object 'System.Collections.Generic.HashSet[string]'
    foreach ($l in ($text -split "`r?`n")) {
        $m = [regex]::Match($l, '^\s*\[(PASS|FAIL)\]\s+(.*?)(?:\s+::\s+.*)?$')
        if ($m.Success) { [void]$s.Add($m.Groups[2].Value.Trim()) }
    }
    return $s
}

# ══════════════ 1) 旧宿主（参照实现，未被修改）══════════════
$oldNames = New-Object 'System.Collections.Generic.HashSet[string]'
$oldSummary = ''
$oldFail = -1
if (-not $SkipOldHost) {
    $oldExe = Join-Path $root 'tests/projects/UiTestHost/bin/Release/net11.0/win-x64/UiTestHost.exe'
    if (-not (Test-Path $oldExe)) { CK $false "旧宿主 exe 存在（$oldExe）"; exit 1 }
    Write-Host "run: UiTestHost (reference implementation) ..."
    $r = Invoke-Exe $oldExe @($srcDir) ($TimeoutSec * 1000)
    $oldNames = Get-Names $r.Text
    $oldSummary = (@(($r.Text -split "`r?`n") | Where-Object { $_ -match 'PASS / \d+ FAIL' })) -join ''
    $mf = [regex]::Match($r.Text, '(\d+) PASS / (\d+) FAIL')
    if ($mf.Success) { $oldFail = [int]$mf.Groups[2].Value }
    Write-Host "  old host: $oldSummary ; names=$($oldNames.Count) ; exit=$($r.ExitCode)"
    # ⚠ 基线演进：2026-10-07 为 409；2026-10-09 旧宿主新增 C6 组 4 条（JPEG LI 固定码表 vs 渐进档
    #   冲突提示，见 UiTestHost/Program.cs GroupC 与拆出的 Tests.UiCore）⇒ **413**。
    #   这是"参照实现"的基线，**不随拆分侧改动而变**（见下方 §3 的改名白名单）；
    #   但它**会**随旧宿主本身增删断言而变 ⇒ 抬它时必须同时核对 3c（新旧集合相等）仍是 PASS，
    #   否则就是"用改数掩盖丢断言"。
    CK ($oldNames.Count -eq $expectedOldCount) "1a 旧宿主断言名数 == $expectedOldCount（实 $($oldNames.Count)）"
    CK ($oldFail -eq 0) "1b 旧宿主 FAIL == 0（实 $oldFail）"
} else {
    Write-Host "run: UiTestHost SKIPPED (-SkipOldHost)" -ForegroundColor Yellow
}

# ══════════════ 2) 5 个工程的并集 ══════════════
# ⚠ 只存 exe 的字面相对路径（**不**复制 mode 清单——组归属的唯一真值是
#   tests/projects/Tests.Shared/TestGroups.cs，这里再来一份必然漂移）。
#   字面路径（不插值）+ 内联 Join-Path 起件 ⇒ 调用点文本可被 _probe-test-group-coverage
#   的调用点索引解析出具体工程 ⇒ (5b) fullrun 证据链成立（2026-11-12）。
$modes = [ordered]@{
    'ui-core'  = 'tests/projects/ui-core/bin/Release/net11.0/win-x64/Tests.UiCore.exe'
    'ui-mode'  = 'tests/projects/ui-mode/bin/Release/net11.0/win-x64/Tests.UiMode.exe'
    'ui-color' = 'tests/projects/ui-color/bin/Release/net11.0/win-x64/Tests.UiColor.exe'
    'ui-sweep' = 'tests/projects/ui-sweep/bin/Release/net11.0/win-x64/Tests.UiSweep.exe'
    'ui-cli'   = 'tests/projects/ui-cli/bin/Release/net11.0/win-x64/Tests.UiCli.exe'
}

$newNames = New-Object 'System.Collections.Generic.HashSet[string]'
$perProj = [ordered]@{}
Write-Host ""
Write-Host ("{0,-26} {1,-9} {2,-9} {3}" -f 'project','run','PASS','FAIL')
Write-Host ("{0,-26} {1,-9} {2,-9} {3}" -f ('-'*26),('-'*9),('-'*9),('-'*4))

foreach ($proj in $modes.Keys) {
    $exe = Join-Path $root $modes[$proj]
    if (-not (Test-Path $exe)) { CK $false "$proj exe 存在（$exe）"; continue }
    # 2026-11-12：全组跑（不传 mode，与 verify-ui-host 同形）——理由见文件头【步骤】2。
    #   ⚠ 路径表达式内联在调用里（不先存 $exe）：调用点 AST 子树因此含 `$modes[$proj]`，
    #     索引按 varMap 展开后能解析出字面工程路径（fullrun 证据链）。
    $r = Invoke-Exe (Join-Path $root $modes[$proj]) @($srcDir) ($TimeoutSec * 1000)
    $ns = Get-Names $r.Text
    foreach ($n in $ns) { [void]$newNames.Add($n) }
    $np = @(($r.Text -split "`r?`n") | Where-Object { $_ -match '^\s*\[PASS\]' }).Count
    $nf = @(($r.Text -split "`r?`n") | Where-Object { $_ -match '^\s*\[FAIL\]' }).Count
    $perProj[$proj] = @{ Pass=$np; Fail=$nf; Timeout=$r.TimedOut }
    Write-Host ("{0,-26} {1,-9} {2,-9} {3}" -f $proj, '(full)', $np, $nf) `
        -ForegroundColor $(if ($nf -eq 0 -and -not $r.TimedOut) { 'Green' } else { 'Red' })
    if ($nf -gt 0) {
        foreach ($fl in @(($r.Text -split "`r?`n") | Where-Object { $_ -match '^\s*\[FAIL\]' })) {
            Write-Host "      $fl" -ForegroundColor Red
        }
    }
}

Write-Host ""
Write-Host "union of new projects = $($newNames.Count) names"
$sumPerProjPass = ($perProj.Values | Measure-Object -Property Pass -Sum).Sum
Write-Host "sum of per-project PASS lines = $sumPerProjPass (⚠ 会 > 并集：个别断言行跨工程重复出现)"

# ══════════════ 3) 判据 ══════════════
$newFailTotal = ($perProj.Values | Measure-Object -Property Fail -Sum).Sum
CK ($newFailTotal -eq 0) "2a 5 个工程全组无 FAIL（实 $newFailTotal）"

# ── 2026-10-07（**历史**，2026-10-12 已回灌参照件 ⇒ 白名单归零）：一处**有意**的断言
#    **改名 + 语义修正**（必须在账上，不能靠放宽判据消化）───────────────────────────
#   `J1z` 原本是 `Check("J1z 硬件编码器可选（前置）", hw != null, "no hardware encoder item
#   in this environment")` —— 把**环境前置**写成了硬 `FAIL`（失败文案自己就写着
#   "in this environment"）⇒ 环境不满足时**恒定假红**，并把判据 ② 一起带红。
#   现改为：
#     · 无硬件项 ⇒ `Skip(...)`（点名、计 skip、不判红）；
#     · 有硬件项 ⇒ 断言**不变量**：`-c:v` 是单个 token 且不含 `⚡`/空格/`—`
#       （这正是 J1z 当初登记的缺陷形态：图标前缀污染 `-c:v`）。
#   ⚠ 第一版硬编码 `== "av1_nvenc"` ⇒ 在**本机当场红**（实得 `av1_amf`）——
#     本机 GPU 检测先命中 amd 项，而 `av1_amf` 同样是合法 token ⇒
#     **锁了"某台机器的取值"而不是"不变量"**（本仓 §6 第 116 条同族）。已改为形态判据。
#   ⇒ 对集合的影响是**一对一替换**（旧名出、新名入）⇒ **总数不变**（基数见文件头 `$expectedOldCount`）。
#   ⚠ 这**不是**放宽：`missing` 只白名单这一条旧名、`extra` 只白名单这一条新名，
#     两侧各自**恰好命中 1 条**（`3a2`/`3b2` 两个反控），其余任何差集照常红。
#   ⚠ 断言**数量**不变（旧 1 条 → 新 1 条，Skip 与 PASS 互斥）⇒ union 计数守恒。
# ── 断言**改名**白名单：2026-10-12 批次 G 起**清空**──────────────────────────────
#   2026-10-07 那次 `J1z 硬件编码器可选（前置）` → `J1z 硬件编码器名解析（…）` 之所以要白名单，
#   是因为改名只落在**拆分侧**、参照件（旧宿主）还发旧名 ⇒ 集合差 1 进 1 出，只能点名放行。
#   现已把该修复**回灌旧宿主** ⇒ 两侧发同一个名字，`missing`/`extra` 都应真为 0。
#   ⚠ 以后若又要改名：先在**两侧同名**之后把白名单留空；只有"参照件与拆分件暂时不同名"
#     才允许登记，且必须同批把 `$expectedOldCount` 的演进理由写在文件头（3a2/3b2 会数命中数）。
$renamedPairs = @()
# $expectedOldCount / $expectedNewCount 的唯一出处在文件头（与 1a 共用同一把尺；此处不再重复定义）

if (-not $SkipOldHost) {
    $renamedOld = @($renamedPairs | ForEach-Object { $_.Old })
    $renamedNew = @($renamedPairs | ForEach-Object { $_.New })
    $missing = @($oldNames | Where-Object { -not $newNames.Contains($_) -and $_ -notin $renamedOld } | Sort-Object)
    $extra   = @($newNames | Where-Object { -not $oldNames.Contains($_) -and $_ -notin $renamedNew } | Sort-Object)
    $waivedOld = @($oldNames | Where-Object { -not $newNames.Contains($_) -and $_ -in $renamedOld } | Sort-Object)
    $waivedNew = @($newNames | Where-Object { -not $oldNames.Contains($_) -and $_ -in $renamedNew } | Sort-Object)
    CK ($missing.Count -eq 0) "3a missing（旧有新无、且**不在**已登记改名白名单内）== 0（实 $($missing.Count)）$(if ($missing.Count) { '：' + ($missing -join ' ⧉ ') })"
    CK ($extra.Count -eq 0)   "3b extra（新有旧无、且**不在**已登记改名白名单内）== 0（实 $($extra.Count)）$(if ($extra.Count) { '：' + ($extra -join ' ⧉ ') })"
    CK ($waivedOld.Count -eq $renamedPairs.Count) "3a2 白名单的**旧名**恰好命中 $($renamedPairs.Count) 条（实 $($waivedOld.Count)）—— 防白名单过期后变成""什么都放过"""
    CK ($waivedNew.Count -eq $renamedPairs.Count) "3b2 白名单的**新名**恰好命中 $($renamedPairs.Count) 条（实 $($waivedNew.Count)）—— 防""只删不加""的静默丢断言"
    CK ($newNames.Count -eq $oldNames.Count) "3c 并集计数 == 旧宿主计数（一对一改名 ⇒ 总数守恒）（new=$($newNames.Count) old=$($oldNames.Count)）"
    CK ($newNames.Count -eq $expectedNewCount) "3d 并集计数 == $expectedNewCount（实 $($newNames.Count)）"

    # 反控：判据段必须真的读到非空集合
    CK ($oldNames.Count -gt 0 -and $newNames.Count -gt 0) "4  反控：两侧集合都非空（防路径错导致空比全绿）"

    if ($missing.Count -or $extra.Count) {
        Write-Host ""
        if ($missing.Count) { Write-Host "--- missing ---" -ForegroundColor Yellow; $missing | ForEach-Object { Write-Host "  $_" } }
        if ($extra.Count)   { Write-Host "--- extra ---"   -ForegroundColor Yellow; $extra   | ForEach-Object { Write-Host "  $_" } }
    }
    if ($waivedOld.Count -or $waivedNew.Count) {
        Write-Host ""
        Write-Host "--- 已登记改名（有意差异，非缺陷）---" -ForegroundColor DarkGray
        $waivedOld | ForEach-Object { Write-Host "  (旧) $_" -ForegroundColor DarkGray }
        $waivedNew | ForEach-Object { Write-Host "  (新) $_" -ForegroundColor DarkGray }
    }
}

Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue

Write-Host ""
Write-Host "===== ui-split-union: PASS=$pass FAIL=$fail =====" -ForegroundColor Cyan
if ($fail -gt 0) { exit 1 } else { exit 0 }
