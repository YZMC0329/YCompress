# 第三方组件与许可声明

Y压缩（YCompress）本体的源代码以根目录 `LICENSE`（MIT License）开源。发布产物中内嵌了下列第三方组件，它们仍分别适用其原始许可。

## 7-Zip 24.09（x64）

- 文件：`7z.exe`、`7z.dll`（随发布产物嵌入资源，运行时释放到数据目录的 `bin` 下）
- 版权：Copyright (C) 1999-2024 Igor Pavlov
- 来源：<https://www.7-zip.org/download.html>（7-Zip 24.09）
- 对应源码：<https://www.7-zip.org/a/7z2409-src.7z>
- 许可要点（完整文本见 `src/YCompress.App/Assets/7-Zip-License.txt`，安装后也会作为 `7-Zip-License.txt` 放在安装目录中）：
  - `7z.dll` 主要适用 **GNU LGPL 2.1 或更高版本**；
  - 部分代码（unRAR）适用 **带 unRAR 限制的 GNU LGPL**；unRAR 限制仅禁止用该代码开发 RAR 压缩器，本项目仅使用 7-Zip 解压 RAR / RAR5，不提供 RAR 压缩；
  - 部分代码适用 **BSD 3-clause** / **BSD 2-clause**。
- 本项目对 `7z.exe`、`7z.dll` 未作修改，仅以原始二进制形式嵌入并调用其命令行接口。

## .NET 8 / WPF

- 本项目使用 .NET 8 与 WPF（Windows Desktop Runtime）构建，但发布产物为**框架依赖单文件**，未随包附带 .NET 运行时。
- .NET 8 及其运行时由 Microsoft 依据 MIT License 发布：<https://github.com/dotnet/runtime/blob/main/LICENSE.TXT>。

## YZP 专有格式引擎

- YZP（`.yzp`）是 Y压缩自有的容器与加密格式，由本项目源码以 MIT License 实现（`Services/YzpFormat.cs`、`Services/YzpEngine.cs`），不依赖 7-Zip，也未引入新的第三方组件。
- 压缩使用 .NET 8 内置的 Brotli 流（`System.IO.Compression.BrotliStream`），加密使用 .NET 8 内置的 AES、PBKDF2、HMAC-SHA256、SHA-256 与自实现的 CRC32。

## 其他说明

- 项目源码中的 `doc.txt` 为产品开发规格文字提取，仅作为设计参考保留。
- 界面截图位于 `docs/screenshots/`，由本项目实际运行截图生成。
