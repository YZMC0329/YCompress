$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$demo = 'D:\Y压缩演示'
if (Test-Path -LiteralPath $demo) { Remove-Item -LiteralPath $demo -Recurse -Force }
$src = Join-Path $demo '项目资料'
foreach ($d in @('设计稿','源代码')) { New-Item -ItemType Directory -Path (Join-Path $src $d) -Force | Out-Null }
$utf8 = [Text.UTF8Encoding]::new($false)

$req = @'
Y压缩 项目需求文档

一、产品定位
轻量、无广告、不捆绑的 Windows 压缩解压工具。
二、核心功能
YZP 专属格式、全格式解压、安全加密、现代中文界面、右键菜单。
'@
[IO.File]::WriteAllText((Join-Path $src '需求文档.pdf'), (($req + "`n") * 180), $utf8)

$video = @'
Y压缩 宣传片演示脚本
分镜 01 轻量登场
分镜 02 YZP 专属格式
分镜 03 安全加密
分镜 04 对比与总结
'@
[IO.File]::WriteAllText((Join-Path $src '演示视频.mp4'), (($video + "`n") * 11000), $utf8)

[IO.File]::WriteAllText((Join-Path $src 'README.txt'), (("项目资料说明：本目录用于展示 Y压缩 界面与 YZP 专属格式。`n") * 140), $utf8)

$design1 = @'
PNG-DEMO-HEADER 0123456789ABCDEF 首页视觉设计稿
'@
[IO.File]::WriteAllText((Join-Path $src '设计稿\首页设计稿.png'), (($design1) * 12000), $utf8)

$design2 = @'
PNG-DEMO-DETAIL FEDCBA9876543210 详情页视觉设计稿
'@
[IO.File]::WriteAllText((Join-Path $src '设计稿\详情页设计稿.png'), (($design2) * 9000), $utf8)

$progCs = @'
// Y压缩 示例源代码
Console.WriteLine("Y压缩");
'@
[IO.File]::WriteAllText((Join-Path $src '源代码\Program.cs'), (($progCs + "`n") * 700), $utf8)

$helperCs = @'
namespace Demo;
public static class Helper { public static string Name => "Y压缩"; }
'@
[IO.File]::WriteAllText((Join-Path $src '源代码\Helper.cs'), (($helperCs + "`n") * 350), $utf8)

$rnd = New-Object byte[] 180000
(New-Object Random 42).NextBytes($rnd)
[IO.File]::WriteAllBytes((Join-Path $src '设计稿\图标素材.bin'), $rnd)

Get-ChildItem -LiteralPath $src -Recurse -File | ForEach-Object { "$($_.FullName.Substring($src.Length + 1)) | $($_.Length) bytes" }

$exe = 'D:\Program Files\Y压缩\Y压缩.exe'
$arc = Join-Path $demo '项目资料.yzp'
$p = Start-Process -FilePath $exe -ArgumentList @('-silent','-a',('"' + $src + '"'),'-o',('"' + $arc + '"'),'-l','7','-p','"Demo 密码 2026"') -Wait -PassThru -WindowStyle Hidden
"create exit=$($p.ExitCode); archive exists=$(Test-Path -LiteralPath $arc); bytes=$((Get-Item -LiteralPath $arc -ErrorAction SilentlyContinue).Length)"
