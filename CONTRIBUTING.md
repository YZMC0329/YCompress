# 参与开发

欢迎提交 Issue 和 Pull Request。

## 开发环境

- Windows 10 1809 及以上 / Windows 11，x64
- .NET 8 SDK（本项目使用 8.0.428）
- 无需安装 7-Zip：`src/YCompress.App/Assets` 已包含 7-Zip 24.09 的 `7z.exe` / `7z.dll`

## 构建

```powershell
# 调试构建
dotnet build src\YCompress.App\YCompress.App.csproj -c Release

# 发布单文件（框架依赖，需要本机有 .NET 8 Desktop Runtime 与 .NET 8 SDK）
dotnet publish src\YCompress.App\YCompress.App.csproj -c Release -r win-x64 `
  --self-contained false `
  -p:PublishSingleFile=true `
  -p:EnableSingleFileAnalyzer=false `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:DebugType=None -p:DebugSymbols=false `
  -o dist
Copy-Item dist\YCompress.exe dist\Y压缩.exe -Force
```

> 在离线环境还原 NuGet 时，可在命令末尾追加 `-p:RestoreConfigFile=tools\offline-nuget.config`。

## 源码结构

- `src/YCompress.App/ViewModels`、`Views`、`Themes`、`Converters`：WPF 主程序
- `src/YCompress.App/Services`：YZP 专属格式引擎（`YzpFormat.cs` / `YzpEngine.cs`）、7-Zip 引擎封装、格式识别、路径安全、合并、命令行、Shell 集成等
- `src/YCompress.App/Setup`：内置安装 / 修复 / 卸载向导（`SetupUI.xaml` 为运行时加载的界面资源）
- `src/YCompress.App/Assets`：7-Zip 二进制与许可、使用说明、安装向导许可、图标

## 修改后请留意

- 安装向导内嵌在 `Y压缩.exe` 中：修改 `Setup/SetupUI.xaml`、`SetupWindow.cs`、`InstallerEngine.cs` 后需要重新发布。
- 安装后的 `使用说明.txt` 来自 `src/YCompress.App/Assets/readme.txt`；修改该文件后重新发布即可更新安装载荷。
- 请保持 `src/YCompress.App/Assets/7-Zip-License.txt` 与第三方许可声明完整。
- 涉及路径处理、解压合并、压缩参数时，建议在 D 盘临时目录验证正常解压、同名覆盖 / 跳过 / 重命名、路径穿越拦截和卸载清理。
- 修改 YZP 格式（`Services/YzpFormat.cs` / `YzpEngine.cs`）时，请保持 v1 文件头与容器布局兼容；如需变更格式应提升版本号并同步更新使用说明与 README。

## 提交规范

- 一个 PR 聚焦一个功能或修复，附上复现步骤 / 验证说明。
- 不要提交 `bin/`、`obj/`、`dist/` 或本机路径相关的临时文件。
- 提交代码即表示你同意以 MIT License 授权你的贡献。
