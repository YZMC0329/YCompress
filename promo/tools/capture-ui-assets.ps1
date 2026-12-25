$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class PromoWin32 {
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
}
"@

$AE = [System.Windows.Automation.AutomationElement]
$TS = [System.Windows.Automation.TreeScope]
$CT = [System.Windows.Automation.ControlType]
$exe = 'D:\Program Files\Y压缩\Y压缩.exe'
$demo = 'D:\Y压缩演示'
$arc = Join-Path $demo '项目资料.yzp'
$pdf = Join-Path $demo '项目资料\需求文档.pdf'
$outDir = 'D:\opencode\Y\promo\src\assets'
$secret = 'Demo 密码 2026'
New-Item -ItemType Directory -Path $outDir -Force | Out-Null

function Desc($el) { return $el.FindAll($TS::Descendants, [System.Windows.Automation.Condition]::TrueCondition) }
function FindWin([int]$procId, [string]$name, [int]$timeoutMs = 15000) {
    $conds = New-Object System.Windows.Automation.AndCondition(
        (New-Object System.Windows.Automation.PropertyCondition($AE::ProcessIdProperty, $procId)),
        (New-Object System.Windows.Automation.PropertyCondition($AE::ControlTypeProperty, $CT::Window)),
        (New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, $name)))
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt $timeoutMs) {
        $w = $AE::RootElement.FindFirst($TS::Descendants, $conds)
        if ($null -ne $w) { return $w }
        Start-Sleep -Milliseconds 150
    }
    return $null
}
function WaitNoWin([int]$procId, [string]$name, [int]$timeoutMs = 10000) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt $timeoutMs) {
        if ($null -eq (FindWin $procId $name 200)) { return $true }
        Start-Sleep -Milliseconds 120
    }
    return $false
}
function FindButton($root, [string]$name) {
    foreach ($d in (Desc $root)) {
        if ($d.Current.ControlType -eq $CT::Button -and $d.Current.Name -eq $name) { return $d }
    }
    return $null
}
function FindId($root, [string]$id) {
    $cond = New-Object System.Windows.Automation.PropertyCondition($AE::AutomationIdProperty, $id)
    return $root.FindFirst($TS::Descendants, $cond)
}
function Invoke-El($el) {
    if ($null -eq $el) { throw 'invoke target is null' }
    ($el.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)).Invoke()
}
function SetVal($el, [string]$value) {
    if ($null -eq $el) { throw 'value target is null' }
    ($el.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)).SetValue($value)
}
function SaveShot($win, [string]$path) {
    [void][PromoWin32]::SetForegroundWindow([IntPtr]$win.Current.NativeWindowHandle)
    Start-Sleep -Milliseconds 500
    $rect = $win.Current.BoundingRectangle
    $bmp = New-Object System.Drawing.Bitmap([int]$rect.Width, [int]$rect.Height)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen([int]$rect.X, [int]$rect.Y, 0, 0, $bmp.Size)
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
    "saved $path ($([int]$rect.Width)x$([int]$rect.Height))"
}
function Crop-InPlace([string]$path, [int]$x, [int]$y, [int]$w, [int]$h) {
    $src = [System.Drawing.Image]::FromFile($path)
    $bmp = New-Object System.Drawing.Bitmap($w, $h)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.DrawImage($src, (New-Object System.Drawing.Rectangle(0, 0, $w, $h)), (New-Object System.Drawing.Rectangle($x, $y, $w, $h)), [System.Drawing.GraphicsUnit]::Pixel)
    $g.Dispose(); $src.Dispose()
    $tmp = $path + '.tmp.png'
    $bmp.Save($tmp, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    Move-Item -LiteralPath $tmp -Destination $path -Force
}
function Assert([bool]$cond, [string]$msg) { if (-not $cond) { throw "ASSERT FAILED: $msg" } "OK: $msg" }
function Kill-App($proc) {
    try { if ($proc -and -not $proc.HasExited) { $proc.Kill() } } catch {}
}

# ---------------- 1) Main window + test result (clean YZP demo archive) ----------------
$p = Start-Process -FilePath $exe -ArgumentList ('"' + $arc + '"') -PassThru
try {
    $dlg = FindWin $p.Id '输入密码' 20000
    Assert ($null -ne $dlg) 'password dialog shown'
    SetVal (FindId $dlg 'PasswordBox') $secret
    Invoke-El (FindButton $dlg '确定')
    Assert (WaitNoWin $p.Id '输入密码' 15000) 'password accepted'
    $main = $null
    for ($i = 0; $i -lt 80; $i++) {
        $main = FindWin $p.Id '项目资料.yzp - Y压缩' 500
        if ($null -ne $main) { break }
        Start-Sleep -Milliseconds 200
    }
    Assert ($null -ne $main) 'main window loaded demo archive'
    Start-Sleep -Milliseconds 600
    $mainPng = Join-Path $outDir 'ui-main-yzp.png'
    SaveShot $main $mainPng
    Crop-InPlace $mainPng 0 34 1160 686   # 去掉系统标题栏及右上角录屏浮层，标题栏由视频自行绘制

    $testBtn = FindButton $main '测试压缩包'
    Assert ($null -ne $testBtn -and $testBtn.Current.IsEnabled) 'test button enabled'
    Invoke-El $testBtn
    $result = FindWin $p.Id '操作结果' 20000
    Assert ($null -ne $result) 'test result dialog shown'
    Start-Sleep -Milliseconds 400
    $resultPng = Join-Path $outDir 'ui-test-result.png'
    SaveShot $result $resultPng
    Crop-InPlace $resultPng 8 34 624 510
    Invoke-El (FindButton $result '关闭')
    Assert (WaitNoWin $p.Id '操作结果' 8000) 'result dialog closed'
    Start-Sleep -Milliseconds 300
    $p.CloseMainWindow() | Out-Null
    Start-Sleep -Milliseconds 700
} finally {
    Kill-App $p
}

# ---------------- 2) Create dialog with YZP selected ----------------
$p = Start-Process -FilePath $exe -PassThru
try {
    $main = FindWin $p.Id 'Y压缩' 20000
    Assert ($null -ne $main) 'main window found'
    $newBtn = $null
    for ($i = 0; $i -lt 60; $i++) {
        $cand = FindButton $main '新建压缩包'
        if ($null -ne $cand -and $cand.Current.IsEnabled) { $newBtn = $cand; break }
        Start-Sleep -Milliseconds 200
        $main = FindWin $p.Id 'Y压缩' 1500
    }
    Assert ($null -ne $newBtn) 'new archive button enabled'
    Invoke-El $newBtn
    $createDlg = FindWin $p.Id '新建压缩包' 12000
    Assert ($null -ne $createDlg) 'create dialog shown'
    Start-Sleep -Milliseconds 400

    Invoke-El (FindButton $createDlg '添加文件…')
    $fileDlg = FindWin $p.Id '选择要压缩的文件' 12000
    Assert ($null -ne $fileDlg) 'file dialog shown'
    [void][PromoWin32]::SetForegroundWindow([IntPtr]$fileDlg.Current.NativeWindowHandle)
    Start-Sleep -Milliseconds 350
    [System.Windows.Forms.Clipboard]::SetText($pdf)
    [System.Windows.Forms.SendKeys]::SendWait('^a')
    [System.Windows.Forms.SendKeys]::SendWait('^v')
    Start-Sleep -Milliseconds 350
    [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
    Assert (WaitNoWin $p.Id '选择要压缩的文件' 10000) 'file dialog closed'
    Start-Sleep -Milliseconds 700
    $createDlg = FindWin $p.Id '新建压缩包' 5000
    Assert ($null -ne $createDlg) 'create dialog present after add file'

    $combos = @()
    foreach ($d in (Desc $createDlg)) { if ($d.Current.ControlType -eq $CT::ComboBox) { $combos += $d } }
    $formatCombo = $null
    foreach ($c in $combos) { if ($c.Current.AutomationId -eq 'FormatCombo') { $formatCombo = $c } }
    Assert ($null -ne $formatCombo) 'format combo found'
    [void][PromoWin32]::SetForegroundWindow([IntPtr]$createDlg.Current.NativeWindowHandle)
    $formatCombo.SetFocus()
    Start-Sleep -Milliseconds 200
    [System.Windows.Forms.SendKeys]::SendWait('{HOME}')
    Start-Sleep -Milliseconds 200
    [System.Windows.Forms.SendKeys]::SendWait('{DOWN}')
    Start-Sleep -Milliseconds 700
    $selPat = $formatCombo.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern)
    $sel = @($selPat.Current.GetSelection() | ForEach-Object { $_.Current.Name }) -join ','
    Assert ($sel -match 'Value = Yzp') "YZP selected ($sel)"

    SetVal (FindId $createDlg 'OutputBox') $arc
    SetVal (FindId $createDlg 'PasswordBox') $secret
    SetVal (FindId $createDlg 'ConfirmPasswordBox') $secret
    Start-Sleep -Milliseconds 500
    $createPng = Join-Path $outDir 'ui-create-yzp.png'
    SaveShot $createDlg $createPng
    Crop-InPlace $createPng 0 34 840 686
    Invoke-El (FindButton $createDlg '取消')
    Assert (WaitNoWin $p.Id '新建压缩包' 8000) 'create dialog canceled'
    Start-Sleep -Milliseconds 300
    $p.CloseMainWindow() | Out-Null
    Start-Sleep -Milliseconds 700
} finally {
    Kill-App $p
}

# ---------------- 3) Built-in setup welcome window ----------------
$p = Start-Process -FilePath $exe -ArgumentList '--setup' -PassThru
try {
    $setup = FindWin $p.Id 'Y压缩 安装程序' 20000
    if ($null -eq $setup) {
        "setup window not found under expected title; windows:"
        $all = $AE::RootElement.FindAll($TS::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::ProcessIdProperty, $p.Id)))
        foreach ($d in $all) { if ($d.Current.ControlType -eq $CT::Window) { "  window=[$($d.Current.Name)]" } }
    } else {
        Start-Sleep -Milliseconds 700
        $setupPng = Join-Path $outDir 'ui-installer-welcome.png'
        SaveShot $setup $setupPng
        Crop-InPlace $setupPng 0 24 952 628
        $setup.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
        Start-Sleep -Milliseconds 500
    }
} finally {
    Kill-App $p
}

[System.Windows.Forms.Clipboard]::Clear()
"DONE UI ASSETS"
