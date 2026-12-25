param(
    [switch]$SkipAudio,
    [switch]$SkipFrames,
    [switch]$SkipEncode
)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8

$promo = Split-Path -Parent $PSScriptRoot
$build = Join-Path $promo 'build'
New-Item -ItemType Directory -Path $build -Force | Out-Null

# 定位 Node.js 22+
$node = $env:PROMO_NODE
if (-not $node -or -not (Test-Path -LiteralPath $node)) {
    $cmd = Get-Command node -ErrorAction SilentlyContinue
    if ($cmd) { $node = $cmd.Source }
}
if (-not $node -or -not (Test-Path -LiteralPath $node)) {
    $candidates = @(
        'C:\Users\Administrator\.workbuddy\binaries\node\versions\22.23.4-6\node.exe'
    )
    foreach ($c in $candidates) { if (Test-Path -LiteralPath $c) { $node = $c; break } }
}
if (-not $node -or -not (Test-Path -LiteralPath $node)) { throw '找不到 node.exe，请设置环境变量 PROMO_NODE' }

# 定位 FFmpeg（需要 h264_nvenc 或 h264_mf 以及 aac 编码器）
$ffmpeg = $env:FFMPEG_PATH
if (-not $ffmpeg -or -not (Test-Path -LiteralPath $ffmpeg)) {
    $cmd = Get-Command ffmpeg -ErrorAction SilentlyContinue
    if ($cmd) { $ffmpeg = $cmd.Source }
}
if (-not $ffmpeg -or -not (Test-Path -LiteralPath $ffmpeg)) {
    $candidates = @(
        'D:\HRSoftstore\Install\jianyangzhuanyeban\11.5.0.14471\ffmpeg.exe',
        'D:\HRSoftstore\Install\jianyangzhuanyeban\8.9.0.13361\ffmpeg.exe'
    )
    foreach ($c in $candidates) { if (Test-Path -LiteralPath $c) { $ffmpeg = $c; break } }
}
if (-not $ffmpeg -or -not (Test-Path -LiteralPath $ffmpeg)) { throw '找不到 ffmpeg.exe，请设置环境变量 FFMPEG_PATH' }

Write-Host "Node:   $node"
Write-Host "FFmpeg: $ffmpeg"

# 1) 合成配乐与音效（纯代码，无人声）
if (-not $SkipAudio) {
    & $node (Join-Path $PSScriptRoot 'synth-audio.mjs')
    if ($LASTEXITCODE -ne 0) { throw "音频合成失败：$LASTEXITCODE" }
}

# 2) 逐帧渲染（30 fps，1920x1080，JPEG 96）
$framesDir = Join-Path $build 'frames'
if (-not $SkipFrames) {
    if (Test-Path -LiteralPath $framesDir) { Remove-Item -LiteralPath $framesDir -Recurse -Force }
    & $node (Join-Path $PSScriptRoot 'render.mjs') --frames 0 60 30 jpg
    if ($LASTEXITCODE -ne 0) { throw "逐帧渲染失败：$LASTEXITCODE" }
}

# 3) 编码与混流
if (-not $SkipEncode) {
    $outFile = Join-Path $promo 'Y压缩宣传片.mp4'
    $framePattern = Join-Path $framesDir 'frame_%05d.jpg'
    $audioFile = Join-Path $build 'promo-audio.wav'
    $ffArgs = @(
        '-hide_banner', '-loglevel', 'warning', '-y',
        '-framerate', '30', '-i', $framePattern,
        '-i', $audioFile,
        '-vf', 'scale=in_range=full:out_range=tv,format=yuv420p',
        '-c:v', 'h264_nvenc', '-preset', 'p6', '-tune', 'hq',
        '-rc', 'vbr', '-cq', '19', '-b:v', '0', '-maxrate', '24M', '-bufsize', '48M',
        '-profile:v', 'high', '-level', '4.2', '-g', '60', '-bf', '2',
        '-spatial_aq', '1', '-temporal_aq', '1',
        '-c:a', 'aac', '-b:a', '256k', '-ar', '48000', '-ac', '2',
        '-shortest', '-movflags', '+faststart',
        '-metadata', 'title=Y压缩 产品宣传片',
        '-metadata', 'comment=Generated with HTML/CSS/JS + Node.js + FFmpeg, no voice-over',
        $outFile
    )
    $old = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    & $ffmpeg @ffArgs
    $code = $LASTEXITCODE
    $ErrorActionPreference = $old
    if ($code -ne 0) { throw "FFmpeg 编码失败：$code" }
    $size = (Get-Item -LiteralPath $outFile).Length
    Write-Host ("输出：{0}（{1:N0} 字节，约 {2:N1} MB）" -f $outFile, $size, ($size / 1MB))
}
