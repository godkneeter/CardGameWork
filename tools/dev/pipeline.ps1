#requires -Version 5.1
<#
  確認とビルドの一括実行（MC-20261223-04）。開発者用。使い方は docs/DEVELOPMENT.md §4.1。

    tools\pipeline.bat [check|build|dist] [-UnityPath <Unity.exe>] [-ParkOldBuild]

    check（既定） 1 コンパイル → 2 Validate → 3 ビルド＋Player AutoTest → 4 写真 → 5 単体テスト・シミュレーション
    build         check ＋ 6a できたビルドの中身の確認
    dist          build ＋ 6b 配布 zip（T4）と配布フォルダ

  - 失敗したらそこで止め、logs\pipeline\<日時>\report.md に残す（工程が 1 つ終わるたびに書き直す）。
  - 終了コード: 0 = すべて合格、1 = どこかの工程で失敗、2 = 始める前の確認で中止。
  - Unity の場所は tools\build.bat の set "UNITY=..." の 1 行だけを正とする（ここには書かない）。
  - このファイルは UTF-8（BOM 付き）で保存する。Windows PowerShell 5.1 は BOM が無いと CP932 として読む。
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0)][ValidateSet('check', 'build', 'dist')][string]$Stage = 'check',
    # 今回だけ別の Unity.exe を使うとき
    [string]$UnityPath = '',
    # dist のとき、Build_Unity6 に残る旧名のビルドを一時的によけ、終わったら戻す
    [switch]$ParkOldBuild
)
Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

# ---------------------------------------------------------------- 設定
$ProductName = 'ミラエス・クロニクル'      # ReleaseRules.ProductName と同じ
$UnityTimeoutMinutes = 90                  # Unity の起動 1 回の上限（初回の取り込みは長い）
$TestTimeoutMinutes = 60
$AutoTestVolume = '0.10'                   # AutoTestRunner.TestAudioVolume の報告の表記
$FirstWinMin = 40.0; $FirstWinMax = 60.0   # 先攻勝率の許容範囲（SPEC §16。外れたら注意として記録）
$KnownUnitFailures = @('V7b-R01', 'V7b-R02')  # fixtures\build_unity6_files.txt が無いための既知の失敗。直ったら消す
$MainShots = @('01_title.png', '15_battle_setup.png', 'game0_0.png', '26_card_zoom.png')  # 主要な画面（無ければ失敗）
$OldBuildNames = @('EnergyChargeDuel.exe', 'EnergyChargeDuel_Data')  # 改名前のビルド。T4 は知らないファイルとして止まる

# ---------------------------------------------------------------- 場所
$Root = [IO.Path]::GetFullPath([IO.Path]::Combine($PSScriptRoot, '..', '..'))
function P { param([string]$Rel) return [IO.Path]::GetFullPath([IO.Path]::Combine($Root, $Rel)) }
$Project = P 'MiraesChronicle'
$BuildDir = P 'Build_Unity6'               # BuildScript.OutputFolder と同じ
$ShotSource = P 'logs/autotest_player'     # PlayerAutoTest.ShotDir と同じ
$ShotDir = P 'logs/pipeline/screenshots'
$ReleasesDir = P 'releases'
$StartedAt = Get-Date
$RunDir = P ('logs/pipeline/' + $StartedAt.ToString('yyyyMMdd_HHmmss'))
$ReportPath = Join-Path $RunDir 'report.md'
$Utf8 = New-Object Text.UTF8Encoding($false)
$OnWindows = [Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT

$Steps = New-Object Collections.ArrayList
$Notes = New-Object Collections.ArrayList
$Overall = '実行中'
$Cur = $null            # 実行中の工程
$Child = $null          # 起動中の子プロセス（中断したときに止める）
$Unity = ''
$Dotnet = $null
$LastBuildGuid = ''
$ZipPath = ''
$GitBefore = $null

# ---------------------------------------------------------------- 補助
function Add-Detail { param([string]$Text) [void]$script:Cur.Details.Add($Text); Write-Host ('    ' + $Text) }
function Add-Note { param([string]$Text) [void]$script:Notes.Add($Text); Write-Host ('  注意: ' + $Text) }
function Format-Span { param([TimeSpan]$T) return ('{0}分{1:00}秒' -f [int][Math]::Floor($T.TotalMinutes), $T.Seconds) }
function Read-Text { param([string]$Path) if (Test-Path -LiteralPath $Path) { return [IO.File]::ReadAllText($Path, $Utf8) } else { return '' } }
function Split-Lines { param([string]$Text) return @($Text -split "`r?`n") }
function Test-SameFile {
    param([string]$A, [string]$B)
    if (-not (Test-Path -LiteralPath $A) -or -not (Test-Path -LiteralPath $B)) { return $false }
    return (Get-FileHash -LiteralPath $A -Algorithm SHA256).Hash -eq (Get-FileHash -LiteralPath $B -Algorithm SHA256).Hash
}

function Stop-Child {
    $p = $script:Child
    if ($null -eq $p) { return }
    if (-not $p.HasExited) {
        # 自分が起動したプロセスと、その子（ビルド版の自動テストなど）だけを止める
        if ($OnWindows) { & taskkill.exe /PID $p.Id /T /F | Out-Null } else { $p.Kill($true) }
    }
    $script:Child = $null
}

# 起動して終わるまで待つ。Start-Process -Wait は孫プロセスまで待つので使わない。
function Invoke-Program {
    param([string]$Exe, [string[]]$Arguments, [string]$OutFile = '', [string]$WorkDir = $Root, [int]$TimeoutMinutes = 5)
    $quoted = @($Arguments | ForEach-Object { if ($_ -match '\s' -or $_ -eq '') { '"' + $_ + '"' } else { $_ } }) -join ' '
    $opt = @{ FilePath = $Exe; ArgumentList = $quoted; WorkingDirectory = $WorkDir; PassThru = $true }
    if ($OutFile -ne '') {
        $opt.RedirectStandardOutput = $OutFile
        $opt.RedirectStandardError = $OutFile + '.err'
        $opt.NoNewWindow = $true
    }
    $p = Start-Process @opt
    $null = $p.Handle   # 5.1 では先に触っておかないと ExitCode が空になる
    $script:Child = $p
    $begin = Get-Date
    $nextTick = 60
    while (-not $p.WaitForExit(1000)) {
        $sec = ((Get-Date) - $begin).TotalSeconds
        if ($sec -gt $TimeoutMinutes * 60) {
            Stop-Child
            throw ('時間切れ（' + $TimeoutMinutes + ' 分）で止めました: ' + [IO.Path]::GetFileName($Exe))
        }
        if ($sec -ge $nextTick) { Write-Host ('    …実行中 ' + [int]($nextTick / 60) + ' 分'); $nextTick += 60 }
    }
    $p.WaitForExit()
    $script:Child = $null
    return $p.ExitCode
}

# Unity のバッチ実行。ログから失敗の手がかりを拾う。
function Invoke-Unity {
    param([string]$LogName, [string]$Method = '', [switch]$NoQuit)
    $log = Join-Path $RunDir $LogName
    $a = @('-batchmode', '-nographics')
    if (-not $NoQuit) { $a += '-quit' }
    $a += @('-projectPath', $Project)
    if ($Method -ne '') { $a += @('-executeMethod', $Method) }
    $a += @('-logFile', $log)
    $code = Invoke-Program -Exe $Unity -Arguments $a -TimeoutMinutes $UnityTimeoutMinutes
    $text = Read-Text $log
    $lines = @(Split-Lines $text)
    $r = New-Object PSObject -Property @{
        ExitCode = $code; Text = $text; Log = $log
        CsErrors = @($lines | Where-Object { $_ -match 'error CS\d+' } | Select-Object -Unique)
        CsWarnings = @($lines | Where-Object { $_ -match 'warning CS\d+' } | Select-Object -Unique)
        Hints = @($lines | Where-Object { $_ -match 'error CS\d+|Aborting batchmode|another Unity instance|No valid Unity|executeMethod .*(not|could)|Build (failed|exception)|\[EnergyCharge\]\[Validate\] エラー [^0]|\[EnergyCharge\]\[T4\]' } | Select-Object -Unique -First 8)
    }
    if ($text -eq '') { throw ('Unity のログがありません（終了コード ' + $code + '）: ' + $log) }
    return $r
}
function Assert-Unity {
    param($R, [string]$What)
    if ($R.ExitCode -eq 0 -and $R.CsErrors.Count -eq 0) { return }
    foreach ($h in $R.Hints) { Add-Detail $h.Trim() }
    throw ($What + '（終了コード ' + $R.ExitCode + '、error CS ' + $R.CsErrors.Count + ' 件）。ログ: ' + $R.Log)
}

function Get-GitLines {
    param([string[]]$GitArgs)
    try {
        $f = Join-Path $RunDir 'git.tmp'
        $code = Invoke-Program -Exe 'git' -Arguments (@('-c', 'core.quotepath=false') + $GitArgs) -OutFile $f
        $out = @(Split-Lines (Read-Text $f) | Where-Object { $_ -ne '' })
        Remove-Item -LiteralPath $f, ($f + '.err') -Force
        if ($code -ne 0) { return $null }
        return , $out
    }
    catch { return $null }
}

# ---------------------------------------------------------------- 結果レポート
function Write-Report {
    $md = New-Object Text.StringBuilder
    $L = { param([string]$s) [void]$md.Append($s).Append("`n") }
    $names = @{ check = '確認だけ'; build = 'ビルドまで'; dist = '配布まで' }
    & $L '# 一括確認の結果'
    & $L ''
    & $L ('**結果：' + $Overall + '**')
    & $L ''
    & $L ('- 段階：' + $Stage + '（' + $names[$Stage] + '）')
    & $L ('- 開始：' + $StartedAt.ToString('yyyy-MM-dd HH:mm:ss') + '、所要：' + (Format-Span ((Get-Date) - $StartedAt)))
    & $L ('- 作業フォルダ：`' + $Root + '`')
    if ($GitHead -ne '') { & $L ('- コミット：' + $GitHead) }
    if ($Unity -ne '') { & $L ('- Unity：`' + $Unity + '`') }
    if ($null -ne $Dotnet) { & $L ('- .NET：' + $Dotnet.Label) }
    & $L ''
    & $L '| 工程 | 結果 | 所要時間 | 内容 |'
    & $L '|---|---|---|---|'
    foreach ($s in $Steps) {
        $sum = if ($s.Reason -ne '') { $s.Reason } else { $s.Summary }
        & $L ('| ' + $s.Name + ' | ' + $s.Result + ' | ' + $(if ($null -ne $s.Elapsed) { Format-Span $s.Elapsed } else { '—' }) + ' | ' + $sum.Replace('|', '\|').Replace("`r", '').Replace("`n", ' ') + ' |')
    }
    $bad = @($Steps | Where-Object { $_.Result -eq '失敗' })
    if ($bad.Count -gt 0) {
        & $L ''
        & $L '## 失敗した工程と理由'
        & $L ''
        foreach ($s in $bad) { & $L ('- **' + $s.Name + '**：' + $s.Reason) }
    }
    if ($Notes.Count -gt 0) {
        & $L ''
        & $L '## 注意'
        & $L ''
        foreach ($n in $Notes) { & $L ('- ' + $n) }
    }
    foreach ($s in $Steps) {
        if ($s.Details.Count -eq 0) { continue }
        & $L ''
        & $L ('## ' + $s.Name)
        & $L ''
        foreach ($d in $s.Details) { & $L ('- ' + $d) }
    }
    & $L ''
    & $L ('ログ：`' + $RunDir + '`')
    [IO.File]::WriteAllText($ReportPath, $md.ToString(), $Utf8)
}

function Invoke-Step {
    param($Step, [scriptblock]$Body)
    $script:Cur = $Step
    $Step.Result = '実行中'
    Write-Host ''
    Write-Host ('== ' + $Step.Name)
    Write-Report
    $begin = Get-Date
    try {
        & $Body
        $Step.Result = '成功'
    }
    catch {
        $Step.Result = '失敗'
        $Step.Reason = $_.Exception.Message
        Write-Host ('[失敗] ' + $Step.Reason) -ForegroundColor Red
        Write-Verbose $_.ScriptStackTrace
        throw
    }
    finally {
        if ($Step.Result -eq '実行中') { $Step.Result = '中断' }
        $Step.Elapsed = (Get-Date) - $begin
        Write-Report
    }
    Write-Host ('[成功] ' + $Step.Summary + '（' + (Format-Span $Step.Elapsed) + '）') -ForegroundColor Green
}

# ---------------------------------------------------------------- 始める前の確認
function Resolve-Unity {
    if ($UnityPath -ne '') { $u = $UnityPath }
    else {
        $bat = P 'tools/build.bat'
        $text = [IO.File]::ReadAllText($bat, [Text.Encoding]::GetEncoding(932))
        $m = [regex]::Match($text, '(?m)^\s*set "UNITY=([^"\r\n]+)"')
        if (-not $m.Success) { throw 'tools\build.bat に set "UNITY=..." の行がありません' }
        $u = $m.Groups[1].Value
    }
    if (-not (Test-Path -LiteralPath $u -PathType Leaf)) { throw ('Unity.exe が見つかりません: ' + $u + '（tools\build.bat の UNITY の行を直すか、-UnityPath で指定してください）') }
    $v = [regex]::Match((Read-Text (P 'MiraesChronicle/ProjectSettings/ProjectVersion.txt')), 'm_EditorVersion:\s*(\S+)').Groups[1].Value
    if ($u.IndexOf($v, [StringComparison]::OrdinalIgnoreCase) -lt 0) { throw ('Unity の版が違うおそれがあります。プロジェクトは ' + $v + '、指定は ' + $u + '（違う版で開くとプロジェクトが変換されるため中止）') }
    return $u
}

# .NET 8 SDK があればそれを、無ければ Unity 同梱の .NET と Roslyn を使う（MC-20261217-07 §5 と同じ方法）。
function Resolve-Dotnet {
    $cmd = Get-Command dotnet -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($null -ne $cmd) {
        $f = Join-Path $RunDir 'dotnet_info.tmp'
        $sdk = $null; $rt = $null
        if ((Invoke-Program -Exe $cmd.Source -Arguments @('--list-sdks') -OutFile $f) -eq 0) {
            $sdk = @(Split-Lines (Read-Text $f) | Where-Object { $_ -match '^8\.' }) | Select-Object -Last 1
        }
        if ((Invoke-Program -Exe $cmd.Source -Arguments @('--list-runtimes') -OutFile $f) -eq 0) {
            $rt = @(Split-Lines (Read-Text $f) | Where-Object { $_ -match '^Microsoft\.NETCore\.App 8\.' }) | Select-Object -Last 1
        }
        Remove-Item -LiteralPath $f, ($f + '.err') -Force
        if ($sdk -and $rt) {
            $sm = [regex]::Match($sdk, '^(\S+) \[(.+)\]'); $rm = [regex]::Match($rt, '^\S+ (\S+) \[(.+)\]')
            $csc = [IO.Path]::Combine($sm.Groups[2].Value, $sm.Groups[1].Value, 'Roslyn', 'bincore', 'csc.dll')
            if (Test-Path -LiteralPath $csc) {
                return New-Object PSObject -Property @{ Exe = $cmd.Source; Csc = $csc; Runtime = $rm.Groups[1].Value
                    RefDir = [IO.Path]::Combine($rm.Groups[2].Value, $rm.Groups[1].Value); Label = 'SDK ' + $sm.Groups[1].Value + '（ランタイム ' + $rm.Groups[1].Value + '）' }
            }
        }
    }
    $data = [IO.Path]::Combine([IO.Path]::GetDirectoryName($Unity), 'Data')
    $rtRoot = [IO.Path]::Combine($data, 'NetCoreRuntime')
    $exe = Join-Path $rtRoot $(if ($OnWindows) { 'dotnet.exe' } else { 'dotnet' })
    $ref = Get-ChildItem -LiteralPath ([IO.Path]::Combine($rtRoot, 'shared', 'Microsoft.NETCore.App')) -Directory -ErrorAction SilentlyContinue | Select-Object -Last 1
    $csc = Get-ChildItem -LiteralPath (Join-Path $data 'DotNetSdkRoslyn') -Recurse -Filter 'csc.dll' -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not (Test-Path -LiteralPath $exe) -or $null -eq $ref -or $null -eq $csc) { throw ('.NET 8 SDK も、Unity 同梱の .NET（' + $rtRoot + '）と Roslyn も見つかりません') }
    return New-Object PSObject -Property @{ Exe = $exe; Csc = $csc.FullName; Runtime = $ref.Name; RefDir = $ref.FullName; Label = 'Unity 同梱（ランタイム ' + $ref.Name + '）' }
}

function Test-Preflight {
    $script:Unity = Resolve-Unity
    Add-Detail ('Unity: ' + $Unity)
    $script:Dotnet = Resolve-Dotnet
    Add-Detail ('.NET: ' + $Dotnet.Label)

    # 開いているエディターはロックファイルを握っている（落ちた後に残っただけのファイルなら開ける）
    $lock = Join-Path $Project 'Temp/UnityLockfile'
    if (Test-Path -LiteralPath $lock) {
        try { $fs = [IO.File]::Open($lock, 'Open', 'ReadWrite', 'None'); $fs.Dispose() }
        catch { throw 'このプロジェクトを Unity エディターで開いたままです。閉じてから実行してください。' }
    }
    $exe = Join-Path $BuildDir ($ProductName + '.exe')
    foreach ($q in @(Get-Process -Name $ProductName -ErrorAction SilentlyContinue)) {
        if ($q.Path -eq $exe) { throw 'ビルド版のゲームが起動中です。閉じてから実行してください。' }
    }
    if ($Stage -eq 'dist') {
        $old = @($OldBuildNames | Where-Object { Test-Path -LiteralPath (Join-Path $BuildDir $_) })
        if ($old.Count -gt 0 -and -not $ParkOldBuild) {
            throw ('Build_Unity6 に旧名のビルド（' + ($old -join '、') + '）が残っているため、T4 が配布 zip を作りません。一時的によけてよければ -ParkOldBuild を付けて実行してください（終わったら元に戻します）。')
        }
    }
    $script:Cur.Summary = '問題なし'
}

# ---------------------------------------------------------------- 工程
function Step-Compile {
    $r = Invoke-Unity -LogName 'unity_compile.log'
    Assert-Unity $r 'Unity のコンパイル確認に失敗'
    $script:Cur.Summary = 'error CS 0 件、warning CS ' + $r.CsWarnings.Count + ' 件'
    foreach ($w in ($r.CsWarnings | Select-Object -First 10)) { Add-Detail $w.Trim() }
}

function Step-Validate {
    $r = Invoke-Unity -LogName 'unity_validate.log' -Method 'EnergyCharge.EditorTools.ProjectValidation.ValidateBatch'
    $sum = [regex]::Match($r.Text, '\[EnergyCharge\]\[Validate\] エラー (\d+) 件、警告 (\d+) 件')
    if ($sum.Success) {
        $script:Cur.Summary = 'エラー ' + $sum.Groups[1].Value + ' 件、警告 ' + $sum.Groups[2].Value + ' 件'
        Add-Detail $script:Cur.Summary
        $items = [regex]::Matches($r.Text, '(?m)^\[EnergyCharge\]\[Validate\] (エラー|警告) ([A-Z0-9_]+): (.*)$')
        foreach ($g in @($items | Group-Object { $_.Groups[1].Value + ' ' + $_.Groups[2].Value } | Sort-Object Name)) { Add-Detail ('内訳: ' + $g.Name + ' ' + $g.Count + ' 件') }
        foreach ($e in @($items | Where-Object { $_.Groups[1].Value -eq 'エラー' } | Select-Object -First 10)) { Add-Detail ($e.Groups[2].Value + ': ' + $e.Groups[3].Value.Trim()) }
        if ([int]$sum.Groups[1].Value -gt 0) { throw ('Validate の' + $script:Cur.Summary) }
    }
    Assert-Unity $r 'Validate の実行に失敗'
    if (-not $sum.Success) { throw ('Validate の件数の行がログにありません: ' + $r.Log) }
}

function Step-AutoTest {
    $begin = Get-Date
    # RunBatch は T3（ビルド＋ビルド版の自動テスト＋合格条件 7 項目）を実行し、自分で終了する。-quit は付けない。
    $r = Invoke-Unity -LogName 'unity_autotest.log' -Method 'EnergyCharge.EditorTools.PlayerAutoTest.RunBatch' -NoQuit
    # 今回書かれたものだけを見る（前回の合格を拾わない）
    $fresh = { param([string]$f) (Test-Path -LiteralPath $f) -and (Get-Item -LiteralPath $f).LastWriteTime -ge $begin.AddSeconds(-2) }
    $summaryPath = Join-Path $ShotSource 'summary.txt'
    $reportTxt = Join-Path $ShotSource 'autotest_report.txt'
    $summary = ''; $rep = ''
    if (& $fresh $summaryPath) { $summary = Read-Text $summaryPath; Copy-Item -LiteralPath $summaryPath -Destination (Join-Path $RunDir 'autotest_summary.txt') }
    if (& $fresh $reportTxt) { $rep = Read-Text $reportTxt; Copy-Item -LiteralPath $reportTxt -Destination $RunDir }
    if (& $fresh (P 'logs/player.log')) { Copy-Item -LiteralPath (P 'logs/player.log') -Destination $RunDir }

    foreach ($x in @(Split-Lines $summary | Where-Object { $_ -match '^(Player AutoTest|time:|build:|OK  |NG  )' })) { Add-Detail $x.Trim() }
    $repLines = @(Split-Lines $rep)
    $ok = @($repLines | Where-Object { $_ -match '^\s+ok\s' }).Count
    $ng = @($repLines | Where-Object { $_ -match '^\s+FAIL\s' })
    $err = [regex]::Match($rep, '(?m)^errors=(\d+)').Groups[1].Value
    $vol = [regex]::Match($rep, '(?m)^app audio volume \(AudioListener\) = (\S+)').Groups[1].Value
    if ($rep -ne '') {
        $script:Cur.Summary = 'errors=' + $(if ($err -ne '') { $err } else { '(なし)' }) + '、ok ' + $ok + ' 件、FAIL ' + $ng.Count + ' 件、アプリの音量 ' + $(if ($vol -ne '') { $vol } else { '(記録なし)' })
        Add-Detail $script:Cur.Summary
        foreach ($f in ($ng | Select-Object -First 10)) { Add-Detail $f.Trim() }
    }
    if ($summary -match '^Player AutoTest FAIL : (.*)') {
        $why = $Matches[1].Trim()
        $items = @(Split-Lines $summary | Where-Object { $_ -match '^NG  ' } | ForEach-Object { $_.Substring(4).Trim() })
        if ($items.Count -gt 0) { $why += '（' + ($items -join ' ／ ') + '）' }
        else { foreach ($h in $r.Hints) { Add-Detail $h.Trim() } }   # ビルドで止まったときはログの手がかりを残す
        throw ('Player AutoTest の工程が不合格: ' + $why)
    }
    Assert-Unity $r 'ビルドまたは Player AutoTest に失敗'
    if ($summary -notmatch '^Player AutoTest PASS') { throw 'Player AutoTest の summary.txt が今回の実行で作られていません' }
    if ($vol -ne $AutoTestVolume) { throw ('AutoTest のアプリの音量が ' + $AutoTestVolume + ' になっていません（記録: ' + $vol + '）') }
    $script:LastBuildGuid = [regex]::Match($summary, '(?m)^build: (\S+)').Groups[1].Value
}

function Step-Screenshots {
    $names = @([regex]::Matches((Read-Text (Join-Path $ShotSource 'autotest_report.txt')), '(?m)^\s*shot: (.+?)\s*$') | ForEach-Object { $_.Groups[1].Value })
    $lack = @($MainShots | Where-Object { $names -notcontains $_ })
    if ($lack.Count -gt 0) { throw ('主要な画面の写真がありません: ' + ($lack -join '、')) }
    [void][IO.Directory]::CreateDirectory($ShotDir)
    Get-ChildItem -LiteralPath $ShotDir -Filter '*.png' | Remove-Item -Force   # 前回の写真を混ぜない
    foreach ($n in $names) { Copy-Item -LiteralPath (Join-Path $ShotSource $n) -Destination $ShotDir }
    $script:Cur.Summary = '' + $names.Count + ' 枚を保存（見た目の確認は人が行う）'
    Add-Detail ('保存先: ' + $ShotDir)
    Add-Detail ('ファイル: ' + ($names -join '、'))
}

# dotnet/build_tests.sh と同じソース・同じオプション。参照だけは実行に使う .NET の DLL を使う。
function Build-TestDll {
    param([string]$OutDir, [string]$Name, [string[]]$Sources, [string[]]$Extra = @())
    $rsp = New-Object Collections.Generic.List[string]
    $rsp.AddRange([string[]](@('-nologo', '-nostdlib', '-target:exe', '-langversion:9.0', '-optimize+') + $Extra))
    $rsp.Add('-out:"' + (Join-Path $OutDir ($Name + '.dll')) + '"')
    foreach ($d in (Get-ChildItem -LiteralPath $Dotnet.RefDir -Filter '*.dll')) {
        try { [void][Reflection.AssemblyName]::GetAssemblyName($d.FullName) } catch { continue }   # ネイティブの DLL は除く
        $rsp.Add('-r:"' + $d.FullName + '"')
    }
    foreach ($s in $Sources) { $rsp.Add('"' + $s + '"') }
    $rspPath = Join-Path $OutDir ($Name + '.rsp')
    [IO.File]::WriteAllLines($rspPath, $rsp, (New-Object Text.UTF8Encoding($true)))
    $log = Join-Path $RunDir ('build_' + $Name + '.log')
    # -noconfig は応答ファイルの中では効かない
    $code = Invoke-Program -Exe $Dotnet.Exe -Arguments @($Dotnet.Csc, '-noconfig', ('@' + $rspPath)) -OutFile $log -TimeoutMinutes 10
    if ($code -ne 0) {
        foreach ($e in @(Split-Lines (Read-Text $log) | Where-Object { $_ -match 'error CS' } | Select-Object -First 5)) { Add-Detail $e.Trim() }
        throw ($Name + '.dll のコンパイルに失敗。ログ: ' + $log)
    }
    $v = $Dotnet.Runtime.Split('.')
    $cfg = '{"runtimeOptions":{"tfm":"net' + $v[0] + '.' + $v[1] + '","framework":{"name":"Microsoft.NETCore.App","version":"' + $v[0] + '.' + $v[1] + '.0"}}}'
    [IO.File]::WriteAllText((Join-Path $OutDir ($Name + '.runtimeconfig.json')), $cfg, $Utf8)
}
function Get-Sources { param([string]$Rel, [switch]$Recurse) return @(Get-ChildItem -LiteralPath (P $Rel) -Filter '*.cs' -File -Recurse:$Recurse | ForEach-Object { $_.FullName }) }

function Step-Tests {
    # Tests.dll は baseline を「DLL の 1 つ上のフォルダ」から探すので、build_tests.sh と同じ dotnet/out に置く
    $out = P 'dotnet/out'
    [void][IO.Directory]::CreateDirectory($out)
    $src = 'MiraesChronicle/Assets/Scripts/'
    Build-TestDll $out 'Tests' (@(Get-Sources ($src + 'Core') -Recurse) + @(Get-Sources ($src + 'AI') -Recurse) + @(Get-Sources ($src + 'Sim') -Recurse) + @(Get-Sources 'dotnet/Tests')) @('-nowarn:CS1701,CS0168,CS0219')
    Build-TestDll $out 'Foundation' (@(Get-Sources ($src + 'Core')) + @(P 'dev_tests/foundation/Tests/Program.cs'))

    $fLog = Join-Path $RunDir 'foundation.log'
    $fCode = Invoke-Program -Exe $Dotnet.Exe -Arguments @((Join-Path $out 'Foundation.dll')) -OutFile $fLog -WorkDir (P 'dev_tests/foundation/Tests') -TimeoutMinutes $TestTimeoutMinutes
    $f = [regex]::Match((Read-Text $fLog), 'PASS=(\d+) FAIL=(\d+)')

    # 引数は tools/dev/check_all.sh の 3〜5 段と同じ
    $tLog = Join-Path $RunDir 'tests.log'
    $tCode = Invoke-Program -Exe $Dotnet.Exe -Arguments @((Join-Path $out 'Tests.dll'), '400', '--root', $Root, '--csv', (Join-Path $RunDir 'games.csv'), '--csv08', (Join-Path $RunDir 'games08.csv')) -OutFile $tLog -TimeoutMinutes $TestTimeoutMinutes
    $text = Read-Text $tLog
    $lines = @(Split-Lines $text)
    $problems = New-Object Collections.ArrayList

    # 単体テスト
    $u = [regex]::Match($text, '(?m)^Unit tests: passed (\d+), failed (\d+)')
    if (-not $u.Success) { throw ('単体テストが最後まで動いていません（終了コード ' + $tCode + '）。ログ: ' + $tLog) }
    $idx = [Array]::IndexOf($lines, $u.Value.TrimEnd())
    $fails = @()
    for ($i = $idx + 1; $i -lt $lines.Count -and $lines[$i].StartsWith('  FAIL '); $i++) { $fails += $lines[$i].Substring(7) }
    $new = @($fails | Where-Object { $KnownUnitFailures -notcontains ($_ -split '[\s:]', 2)[0] })
    $unit = '単体テスト 合格 ' + $u.Groups[1].Value + '・失敗 ' + $u.Groups[2].Value
    if ($fails.Count -gt 0) { $unit += '（うち既知 ' + ($fails.Count - $new.Count) + '）' }
    Add-Detail $unit
    foreach ($x in $fails) { Add-Detail ($(if ($new -contains $x) { '新しい失敗: ' } else { '既知の失敗: ' }) + $x) }
    # 一覧の行数と件数が合わないときも、知らない失敗として扱う
    if ($new.Count -gt 0 -or $fails.Count -ne [int]$u.Groups[2].Value) { [void]$problems.Add('単体テストに新しい失敗がある') }

    # 基盤テスト
    $found = '基盤テスト ' + $(if ($f.Success) { '合格 ' + $f.Groups[1].Value + '・失敗 ' + $f.Groups[2].Value } else { '結果の行なし' })
    Add-Detail $found
    if ($fCode -ne 0 -or -not $f.Success -or $f.Groups[2].Value -ne '0') { [void]$problems.Add('基盤テストの失敗') }

    # シミュレーション
    foreach ($t in @('V06 SIM', 'V06 DECK SIM', 'SIM', 'DECK SIM')) {
        $pass = $text -match ('(?m)^' + $t + ' PASS')
        Add-Detail ($t + ': ' + $(if ($pass) { 'PASS' } else { 'FAIL' }))
        if (-not $pass) { [void]$problems.Add($t + ' が PASS でない') }
    }
    $rates = @(); $tag = 'v06'
    foreach ($x in $lines) {
        if ($x -match '^#+ (v0[68])') { $tag = $Matches[1] }
        if ($x -match 'first-player winrate=([\d.]+)%') {
            $rate = [double]::Parse($Matches[1], [Globalization.CultureInfo]::InvariantCulture)
            $rates += ($tag + ' ' + $Matches[1] + '%')
            if ($tag -eq 'v08' -and ($rate -lt $FirstWinMin -or $rate -gt $FirstWinMax)) { Add-Note ('先攻勝率 ' + $Matches[1] + '% が許容範囲（' + $FirstWinMin + '〜' + $FirstWinMax + '%）の外です') }
        }
    }
    if ($rates.Count -eq 0) { [void]$problems.Add('先攻勝率の行がない') }
    Add-Detail ('先攻勝率: ' + ($rates -join '、') + '（v08 が今のプリセット、v06 は凍結した旧デッキ）')
    # 既知の不一致があるため、合否には入れず記録だけする（MC-20261217-07 §6）
    foreach ($x in @($lines | Where-Object { $_ -match '^(CRITERIA94|BASELINE V0[68]) (PASS|FAIL|SKIP)' })) { Add-Detail ('参考（合否に含めない）: ' + $x) }

    $script:Cur.Summary = $unit + '、' + $found + '、先攻勝率 ' + ($rates -join '・')
    if ($problems.Count -gt 0) { throw (($problems -join '、') + '（' + $script:Cur.Summary + '）。ログ: ' + $tLog) }
}

function Assert-Credits {
    param([string]$Dir)
    foreach ($n in @('CREDITS.txt', 'licenses/OFL.txt', 'licenses/CC-BY-3.0.txt')) {
        if (-not (Test-SameFile (Join-Path $Dir $n) (P ('docs/' + $n)))) { throw ($n + ' が無いか、docs の正本と違います: ' + $Dir) }
    }
    Add-Detail 'CREDITS.txt・licenses（OFL・CC BY 3.0）は docs の正本と同じ'
}

function Step-Build {
    # ビルドは工程 3 で済んでいる（自動テストに合格したものと同じ実物を使うため、作り直さない）
    foreach ($n in @(($ProductName + '.exe'), ($ProductName + '_Data'), 'UnityPlayer.dll', 'MonoBleedingEdge')) {
        if (-not (Test-Path -LiteralPath (Join-Path $BuildDir $n))) { throw ('ビルドに ' + $n + ' がありません: ' + $BuildDir) }
    }
    Assert-Credits $BuildDir
    $lb = Read-Text (P 'logs/last_build.txt')
    $guid = [regex]::Match($lb, '(?m)^guid: (\S+)').Groups[1].Value
    if ($guid -eq '' -or $guid -ne $LastBuildGuid) { throw ('ビルドの GUID（' + $guid + '）が自動テストに合格したもの（' + $LastBuildGuid + '）と違います') }
    $ver = [regex]::Match($lb, '(?m)^version: (\S+)').Groups[1].Value
    $script:Cur.Summary = '版 ' + $ver + '、GUID ' + $guid
    Add-Detail ('場所: ' + $BuildDir)
}

function Step-Package {
    $park = Join-Path $RunDir 'old_build'
    $moved = New-Object Collections.ArrayList
    try {
        foreach ($n in $OldBuildNames) {
            $from = Join-Path $BuildDir $n
            if (-not (Test-Path -LiteralPath $from)) { continue }
            [void][IO.Directory]::CreateDirectory($park)
            Add-Detail ('旧名のビルドを一時的によけます: ' + $n + ' → ' + $park)
            Write-Report   # 途中で電源が落ちても、どこへよけたかが残るように
            Move-Item -LiteralPath $from -Destination $park
            [void]$moved.Add($n)
        }
        $r = Invoke-Unity -LogName 'unity_package.log' -Method 'EnergyCharge.EditorTools.ReleasePackager.PackageBatch'
    }
    finally {
        foreach ($n in $moved) { Move-Item -LiteralPath (Join-Path $park $n) -Destination $BuildDir }
        if ($moved.Count -gt 0) { Add-Detail '旧名のビルドを Build_Unity6 に戻しました' }
    }
    if ($r.ExitCode -ne 0) {
        # T4 は見出しの次の行から「・理由」を並べる
        foreach ($x in @(Split-Lines $r.Text | Where-Object { $_ -match '^・' } | Select-Object -Unique -First 10)) { Add-Detail $x }
    }
    Assert-Unity $r '配布 zip（T4）を作れませんでした'
    $zip = [regex]::Match($r.Text, '(?m)^zip: (.+?\.zip)\s*$').Groups[1].Value
    $man = [regex]::Match($r.Text, '(?m)^manifest: (.+?\.txt)\s*$').Groups[1].Value
    if ($zip -eq '' -or -not (Test-Path -LiteralPath $zip) -or $man -eq '' -or -not (Test-Path -LiteralPath $man)) { throw ('T4 のログから zip と manifest を見つけられません: ' + $r.Log) }
    $script:ZipPath = $zip
    Add-Detail ('zip: ' + $zip)
    Add-Detail ('manifest: ' + $man)

    # 検証済みの zip を、版と日付の入った名前（zip と同じ名前）のフォルダに展開する
    $dest = Join-Path $ReleasesDir ([IO.Path]::GetFileNameWithoutExtension($zip))
    if (Test-Path -LiteralPath $dest) { throw ('配布フォルダが既にあります（上書きしません）: ' + $dest) }
    $tmp = Join-Path $RunDir 'extract'
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::ExtractToDirectory($zip, $tmp)
    $inner = @(Get-ChildItem -LiteralPath $tmp)
    if ($inner.Count -ne 1) { throw ('zip の中のフォルダが 1 つではありません: ' + $zip) }

    # manifest の一覧（パス・大きさ・SHA-256）と展開したものを照合する
    $files = 0
    foreach ($m in [regex]::Matches((Read-Text $man), '(?m)^([^\t\r\n]+)\t(\d+)\t([0-9a-f]{64})\s*$')) {
        $p = Join-Path $tmp $m.Groups[1].Value
        if (-not (Test-Path -LiteralPath $p) -or (Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash -ne $m.Groups[3].Value) { throw ('展開したファイルが manifest と違います: ' + $m.Groups[1].Value) }
        $files++
    }
    $actual = @(Get-ChildItem -LiteralPath $tmp -Recurse -File -Force).Count
    if ($files -eq 0 -or $actual -ne $files) { throw ('展開したファイルの数（' + $actual + '）が manifest（' + $files + '）と違います') }
    Assert-Credits $inner[0].FullName
    if (-not (Test-Path -LiteralPath (Join-Path $inner[0].FullName 'README_PLAYER.txt'))) { throw 'README_PLAYER.txt がありません' }
    Move-Item -LiteralPath $inner[0].FullName -Destination $dest
    Remove-Item -LiteralPath $tmp -Force
    $script:Cur.Summary = $dest + '（' + $files + ' ファイル）'
    Add-Detail ('配布フォルダ: ' + $dest)
}

# ---------------------------------------------------------------- 実行
$plan = @(
    @('0. 始める前の確認', ${function:Test-Preflight}),
    @('1. コンパイル確認', ${function:Step-Compile}),
    @('2. Validate', ${function:Step-Validate}),
    @('3. ビルドと Player AutoTest', ${function:Step-AutoTest}),
    @('4. 写真の保存', ${function:Step-Screenshots}),
    @('5. 単体テストとシミュレーション', ${function:Step-Tests})
)
if ($Stage -ne 'check') { $plan += , @('6a. ビルドの中身の確認', ${function:Step-Build}) }
if ($Stage -eq 'dist') { $plan += , @('6b. 配布 zip と配布フォルダ', ${function:Step-Package}) }
foreach ($s in $plan) {
    [void]$Steps.Add((New-Object PSObject -Property @{ Name = $s[0]; Body = $s[1]; Result = '未実行'; Summary = ''; Reason = ''; Elapsed = $null; Details = (New-Object Collections.ArrayList) }))
}

$GitHead = ''
$exitCode = 1
$oldEncoding = $null
try {
    # 子プロセスの日本語の出力を UTF-8 で受ける（コンソールが無いときは設定できないので無視）
    try { $oldEncoding = [Console]::OutputEncoding; [Console]::OutputEncoding = $Utf8 } catch { $oldEncoding = $null }
    [void][IO.Directory]::CreateDirectory($RunDir)
    Write-Host ('結果レポート: ' + $ReportPath)
    $h = Get-GitLines @('log', '-1', '--format=%h %s')
    if ($null -ne $h) { $GitHead = [string]$h[0] }
    $GitBefore = Get-GitLines @('status', '--porcelain', '--untracked-files=normal')

    foreach ($s in $Steps) { Invoke-Step $s $s.Body }
    $Overall = '成功'
    $exitCode = 0
}
catch {
    $bad = @($Steps | Where-Object { $_.Result -eq '失敗' }) | Select-Object -First 1
    $Overall = '失敗' + $(if ($null -ne $bad) { '（' + $bad.Name + '）' } else { '（' + $_.Exception.Message + '）' })
    if ($null -ne $bad -and $bad.Name.StartsWith('0.')) { $exitCode = 2 }
}
finally {
    if ($Overall -eq '実行中') { $Overall = '中断' }
    Stop-Child
    if ($null -ne $GitBefore) {
        # ビルドは追跡中のファイル（Main.unity など）も書き換える。勝手に戻さず、一覧だけを残す
        $after = Get-GitLines @('status', '--porcelain', '--untracked-files=normal')
        $diff = @($after | Where-Object { $_ -and $GitBefore -notcontains $_ })
        if ($diff.Count -gt 0) {
            Add-Note ('この実行で Git の変更が ' + $diff.Count + ' 件増えました（戻していません。コミットに混ぜないでください）: ' + ((@($diff | Select-Object -First 25 | ForEach-Object { '`' + $_.Trim() + '`' })) -join '、') + $(if ($diff.Count -gt 25) { ' ほか' } else { '' }))
        }
    }
    if (Test-Path -LiteralPath $RunDir) { Write-Report }
    if ($null -ne $oldEncoding) { try { [Console]::OutputEncoding = $oldEncoding } catch { $null = $_ } }
}
Write-Host ''
Write-Host ('PIPELINE ' + $(if ($exitCode -eq 0) { 'OK' } else { 'NG' }) + ' : ' + $Overall)
Write-Host ('結果レポート: ' + $ReportPath)
exit $exitCode
