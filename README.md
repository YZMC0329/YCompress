# Y压缩（YCompress）v1.0

轻量、无广告、不捆绑的 Windows 压缩 / 解压工具。界面使用 **.NET 8 + WPF**，内置 Y压缩专属的 **YZP** 专有格式引擎（Brotli 压缩 + 可选 AES-256 加密，仅 Y压缩 可读写），并集成 **7-Zip 24.09**（`7z.exe` / `7z.dll`，以嵌入资源随单文件 EXE 分发，首次启动释放到 `D:\YCompressData\bin`；优先使用非系统盘，下同）。项目源代码以 MIT License 开源，详见 [开源与许可](#开源与许可)。

## 直接使用

- **直接下载**：[`YCompress-v1.0.0-win-x64.exe`](https://github.com/YZMC0329/YCompress/releases/download/v1.0.0/YCompress-v1.0.0-win-x64.exe)（与 `dist\Y压缩.exe` 相同）
- **单文件 EXE**：`dist\Y压缩.exe`（约 3.2 MB，主程序 + 内置现代安装 / 修复向导 + 内置卸载程序，**不依赖任何其他文件**）
- **使用方式**：直接双击 `dist\Y压缩.exe`。如果当前目录缺少 `7-Zip-License.txt`、`uninstall.exe`、`使用说明.txt`，会自动强制进入内置安装程序；安装完成后从安装目录启动 `Y压缩.exe` 即可直接打开主界面。
- **宣传片与宣传图**：[`YCompress-promo-1080p.mp4`](https://github.com/YZMC0329/YCompress/releases/download/v1.0.0/YCompress-promo-1080p.mp4)（60 秒 / 1080p，代码生成，无人声解说）；横版 4:3 [`promo\Y压缩宣传图-4x3.png`](promo/Y压缩宣传图-4x3.png)（2000×1500）、竖版 3:4 [`promo\Y压缩宣传图-3x4.png`](promo/Y压缩宣传图-3x4.png)（1500×2000）。源码与重新生成方法见 [`promo/README.md`](promo/README.md)
- **默认安装位置**：优先使用 **D 盘** —— “为所有用户安装”默认 `D:\Program Files\Y压缩`，“仅为我安装”默认 `D:\YCompress`；安装位置页可改为任意目录，不会默认往 C 盘安装程序文件。
- **系统要求**：Windows 10 1809 及以上 / Windows 11，x64
- **运行时**：Y压缩（含内置安装向导）需要 **.NET 8 Desktop Runtime（x64）**。若目标电脑未安装，直接运行 EXE 时 Windows 会给出安装引导；也可以执行：
  ```powershell
  winget install Microsoft.DotNet.DesktopRuntime.8
  ```
  或从 <https://dotnet.microsoft.com/download/dotnet/8.0> 下载 “.NET Desktop Runtime 8”。
- 无需安装 7-Zip；软件运行时的配置、日志、临时文件和引擎缓存位于 `D:\YCompressData`（优先使用非系统固定磁盘；如果电脑没有可用的非系统盘，则回退到 `%LOCALAPPDATA%\YCompress`），默认不往 C 盘写数据。

![主界面（深色）](docs/screenshots/main-headerenc.png)
![主界面（浅色）](docs/screenshots/main-light.png)

## 官方下载站

下载站是纯静态站点，源码位于 [`site/`](site/)，使用 Cloudflare Pages 托管（免费 `*.pages.dev` 子域名，无需购买域名）：

- **在线地址**：<https://ycompress-download.pages.dev>（首次部署后生效）
- **站内直链**：`site/downloads/YCompress-v1.0.0-win-x64.exe`（3,200,641 字节，SHA-256 `B17A8A4FC0917A7B9C692DB4EA60640973F73630709352068BEC1D93814ABAFB`，与 GitHub Release 资源完全一致）
- **站内短链**（`site/_redirects`）：`/download`、`/download/windows` 重定向到站内 EXE；`/github`、`/releases` 重定向到 GitHub 仓库 / Releases
- **Web 版宣传片**：`site/assets/video/YCompress-promo-web.mp4`（约 23.92 MiB，1080p H.264 + AAC，低于 Cloudflare Pages 单文件 25 MiB 上限；原始 84 MB 版仍通过 GitHub Release 分发）
- **安全响应头**（`site/_headers`）：CSP（仅允许同源脚本 / 样式 / 媒体）、`X-Content-Type-Options: nosniff`、`X-Frame-Options: SAMEORIGIN`、`Referrer-Policy`、`Permissions-Policy`；EXE 强制 `application/octet-stream` + `Content-Disposition: attachment`
- **页面结构**：首屏、功能亮点、YZP 专属格式、真实界面截图预览（支持灯箱）、横向对比表、宣传片与横 / 竖版宣传图、下载与 SHA-256 校验、安装说明、FAQ；默认深色主题，可切换浅色并记住选择；支持移动端与 `prefers-reduced-motion`

本地预览与部署：

```powershell
# 本地静态预览（任选其一）
npx serve site
python -m http.server 8080 -d site

# 部署到 Cloudflare Pages（需要已登录 Wrangler 或设置 CLOUDFLARE_API_TOKEN）
npx wrangler pages deploy site --project-name ycompress-download
```

也可以在 Cloudflare Dashboard → Workers & Pages 中连接本仓库，构建命令留空、输出目录填 `site`；或直接上传 `site/` 目录。项目配置见 [`wrangler.toml`](wrangler.toml)。

## 内置安装 / 修复 / 卸载

`dist\Y压缩.exe` 本身同时是主程序、安装向导和卸载程序：安装界面、`使用说明.txt`、`7-Zip-License.txt`、许可说明、7-Zip 引擎、图标全部嵌入在这一个 EXE 中，**不依赖任何其他文件**。安装目录中的 `uninstall.exe` 也是安装时由当前 EXE 复制自身生成，具备同样的内置卸载界面。

启动时的行为：

- **正常启动**：当前目录同时存在 `7-Zip-License.txt`、`uninstall.exe`、`使用说明.txt` 时，直接打开主程序。
- **缺少文件（强制安装 / 修复）**：启动时检查这三个文件，任意一个缺失都会**强制启动内置安装程序**（不会打开主界面）：
  - 当前目录已有部分配套文件，或注册表中的安装位置指向当前目录：以“修复安装 Y压缩”模式启动，路径预填为当前目录并列出缺失文件；完成修复后缺失文件被恢复。
  - 全新目录（如 `dist` 中只有 `Y压缩.exe`）：以全新安装模式启动，默认仍优先安装到 D 盘。
  - 欢迎页顶部会显示黄色提示条，明确列出缺少的文件。
- **手动进入**：`Y压缩.exe --install` / `--repair` 打开安装 / 修复向导；`Y压缩.exe --uninstall` 或运行安装目录中的 `uninstall.exe`（无需参数）打开内置卸载向导。
- **CLI 模式**：显式的应用命令行操作（`-x`、`-a`、`-t`、`-register`、`-unregister`、`-h`，以及应用静默模式 `-silent`）会跳过配套文件检查，便携单文件也能直接使用命令行。

向导界面为现代深色风格：

![内置安装向导 - 缺少文件时的强制安装提示](docs/screenshots/installer-welcome.png)
![修复安装提示](docs/screenshots/installer-repair.png)
![安装位置](docs/screenshots/installer-location.png)
![安装进度](docs/screenshots/installer-installing.png)
![安装完成](docs/screenshots/installer-finish.png)

- **欢迎页**：功能亮点、自动检测 .NET 8 Desktop Runtime、许可说明弹窗与同意勾选；强制安装 / 修复时显示缺失文件提示。
- **选择安装位置**：两种模式（为所有用户安装 / 仅为我安装）；默认优先 D 盘（`D:\Program Files\Y压缩` / `D:\YCompress`）；可直接编辑或通过 Windows 现代文件夹选择器（Explorer 风格）选择任意目录，实时显示可用空间。
- **安装选项**：卡片式勾选项 —— 创建桌面快捷方式、添加资源管理器右键菜单和“打开方式”、安装完成后启动 Y压缩；底部显示安装摘要。
- **安装进度**：进度条 / 百分比 / 当前动作 + 五阶段步骤清单（准备目录 → 复制文件 → 创建快捷方式 → 注册右键菜单与卸载信息 → 完成）。
- **完成页**：展示安装位置与已创建项，可打开安装目录或点击“完成”启动程序。
- **卸载**：清理程序文件、快捷方式、右键菜单 / 打开方式注册项、卸载信息，并可选择是否同时删除 `D:\YCompressData`（以及旧版 / 回退目录 `%LOCALAPPDATA%\YCompress`，默认删除）；完成后自动移除卸载程序与空目录。
- **权限**：选择“为所有用户安装”且当前进程不是管理员时，会通过 UAC 重新启动自身并以相同向导完成安装；“仅为我安装”不需要管理员权限。
- **静默模式**（安装程序开关使用双横线 `--`，与应用 CLI 的 `-silent` 区分）：
  ```text
  Y压缩.exe --silent [--currentuser|--allusers] [--dir=<目录>] [--desktop=0|1] [--contextmenu=0|1] [--launch=0|1]
  uninstall.exe --uninstall --silent [--deletedata=0|1]
  ```
- 因安装向导内置于 .NET 8 应用中，首次在未安装 .NET 8 Desktop Runtime 的电脑上运行时，需要先按 Windows 提示安装运行时；主程序与安装向导均未做代码签名，可能出现 SmartScreen 提示。

## YZP 专属格式

YZP（扩展名 `.yzp`）是 Y压缩自有的压缩格式：**只有 Y压缩 能创建和解压**，7-Zip、WinRAR 等第三方工具无法打开（即使把它改名为 `.zip` / `.7z`）。界面“新建压缩包”中提供“YZP（Y压缩专属）”，设置中也可把它设为默认压缩格式。

- **识别方式**：以文件头魔数 `YZPACK\x1A\n` 为准，不依赖扩展名。`.yzp` 改名为 `.zip` / `.7z` 后仍由 Y压缩 按 YZP 打开，7-Zip 仍无法识别；反之，仅扩展名为 `.yzp` 的 ZIP 等普通压缩包仍按实际格式打开。
- **压缩**：每个文件独立使用 Brotli 压缩；级别 0 为仅存储，1–2 为极速（Fastest），3–6 为标准（Optimal），7–9 为极限（SmallestSize）。
- **密码**：可选密码同时加密文件名、目录信息和文件内容。PBKDF2-HMAC-SHA256（210,000 次迭代）派生加密与校验密钥，每个文件使用独立 IV 的 AES-256-CBC + HMAC-SHA256，目录区使用 AES-256-GCM 加密并认证。密码错误时立即拒绝打开，不写出任何文件；YZP 密码完全在 Y压缩 进程内处理，**不会传给 7-Zip 子进程**。
- **完整性**：每个文件记录 CRC32，解压时边写边校验；损坏条目会被跳过并列入失败清单，其余文件继续解压。目录区带 SHA-256 截断校验（加密时由 GCM 认证），文件头、目录或数据被篡改、截断都能被检出。
- **安全**：与其它格式一样拒绝 `..`、绝对路径、盘符、Windows 保留名等不安全条目；不创建符号链接。
- **限制**：YZP v1 不支持分卷（`-v` 对 `.yzp` 无效），不支持追加到已有压缩包，也不兼容 7-Zip / WinRAR 等第三方工具（这是专有格式的设计目标）；密码遗忘后无法恢复。
- **命令行示例**：

  ```powershell
  # 创建带密码的 YZP（输出扩展名决定格式；-v 对 YZP 不生效）
  & '.\Y压缩.exe' -silent -a '.\资料' -o '.\资料.yzp' -l 7 -p 'secret'

  # 测试并解压 YZP（密码从标准输入读取）
  'secret' | & '.\Y压缩.exe' -silent -t '.\资料.yzp' -p -
  'secret' | & '.\Y压缩.exe' -silent -x '.\资料.yzp' -o '.\输出' -p - -overwrite
  ```

格式概要（v1，字节序均为小端）：

| 区域 | 说明 |
| --- | --- |
| 文件头（96 字节） | 魔数 `YZPACK\x1A\n`（8 字节）、版本 `u16`=1、标志 `u16`（bit0=加密）、KDF 迭代次数 `u32`、盐 16 字节、密码校验值 16 字节、目录偏移 `i64`、目录长度 `u32`、目录随机数 12 字节、保留 8 字节、目录明文 SHA-256 前 16 字节 |
| 数据区（逐条目） | 非加密：Brotli / Store 数据流；加密：IV(16) + AES-256-CBC 密文 + HMAC-SHA256(32) |
| 目录区（UTF-8 JSON） | 路径、是否目录、原始大小、压缩后大小、数据偏移、修改时间（UTC ticks）、CRC32、压缩方法、属性；加密时为 AES-256-GCM 密文 + 16 字节认证标签 |

> YZP 引擎使用 .NET 8 内置的 Brotli、AES、PBKDF2、HMAC 与 SHA-256 实现，不依赖 7-Zip，也不引入新的第三方组件。

## 功能

### 解压

- 支持格式：**YZP（Y压缩专属）、ZIP、7Z、RAR / RAR5、TAR、TAR.GZ / TGZ、TAR.BZ2、TAR.XZ、GZ、XZ、BZ2、ISO、CAB**（RAR、ISO、CAB 仅解压不压缩；YZP 仅 Y压缩 可读写）。
- 压缩包列表预览：名称、原始大小、压缩后大小、压缩比、修改时间、CRC；支持点击列头排序。
- 搜索框即时过滤条目；支持勾选条目后**仅解压选中项**，也可全选 / 取消全选。
- 解压位置：当前文件夹、同名文件夹、指定文件夹；自动记住上次选择。
- 同名文件策略：每次询问、覆盖、跳过、自动重命名；冲突时展示冲突清单并批量应用。
- 密码：弹出密码框，输错可重试；密码仅在本次运行期间缓存，不写入磁盘；日志自动脱敏。
- 分卷：自动识别 `.zip.001`、`.z01`、`.part1.rar`、`.7z.001`、`.7z.002` 等命名；缺卷时给出缺少的分卷文件名。
- ZIP 文件名编码：无 UTF-8 标志位时自动按系统代码页回退 GBK，也可手动切换 UTF-8 / GBK / Big5 / Shift-JIS 后重新载入列表。
- 损坏包容错：CRC 校验失败的条目会被跳过并列入失败清单，其余文件继续解压。
- 安全防护：拒绝 `..` 路径穿越、绝对路径、盘符、Windows 保留名（CON/PRN/AUX/NUL/COM1-9/LPT1-9）等不安全条目；跳过符号链接 / 重解析点；解压出 exe、bat、cmd、lnk 等可执行文件时在结果面板提示。
- 结果对话框：展示写入 / 覆盖 / 跳过 / 重命名数量、失败清单、提示信息和引擎输出；支持打开目标文件夹、复制详情。

![解压对话框](docs/screenshots/extract-dialog2.png)
![部分失败结果](docs/screenshots/result-partial.png)

### 压缩

- 支持创建：**YZP、ZIP、7Z、TAR、TAR.GZ**，自动补全扩展名。
- 压缩级别：0 仅存储、1 极速、3 快速、5 标准、7 较高、9 极限。
- 密码：YZP 使用 Brotli + AES-256 并同时加密文件名与数据（YZP 密码不经过 7-Zip）；ZIP 使用 AES-256；7Z 使用 AES-256 并同时加密文件名；界面强制二次确认。
- 分卷：不分卷、10 / 50 / 100 / 200 / 500 MB、1 / 2 / 4 GB 或自定义大小，输出 `.001` 序列（YZP 不支持分卷，选择该格式时界面自动禁用分卷选项）。
- 排除规则：如 `*.tmp;bin;obj;.git`。
- 压缩后删除源文件（默认关闭，开启时二次确认）。
- 添加源时自动去重并剔除相互嵌套的子目录；禁止把输出文件放进待压缩文件夹内部。

![新建压缩包](docs/screenshots/create-dialog3.png)
![压缩结果](docs/screenshots/result-create.png)

### 界面与系统集成

- 中文界面，高 DPI（PerMonitorV2）支持。
- 主题：跟随系统 / 浅色 / 深色；深色模式会尝试启用系统暗色标题栏。
- 顶部工具栏、可折叠右侧详情面板、底部状态栏（条目数、总大小、进度、速度、剩余时间、取消按钮）。
- 空状态支持**拖入压缩包打开**；拖入一个或多个文件 / 文件夹则直接进入新建压缩包对话框。
- 单实例：重复启动时把命令行参数 / 文件转交给已运行的窗口（可在设置中关闭）。
- 最近打开列表（空状态显示最近 6 个，可在设置中清空）。
- 资源管理器右键菜单：文件 / 文件夹的“添加到 Y压缩”；常见压缩包（含 `.yzp`）的“用 Y压缩打开”“解压到当前文件夹”“解压到…”“测试压缩包”。
- 文件关联：“打开方式”列表注册（含 `.yzp`，不强制抢占默认程序）。
- 日志按天写入，保留 7 天；可在设置中调整日志级别或打开日志目录。

### 命令行

```text
Y压缩.exe [-silent] -x <archive> [-o <dir>] [-p <password>] [-here] [-overwrite|-skip|-rename]
Y压缩.exe [-silent] -a <source...> -o <out> [-l 0-9] [-v 100m] [-p <password>]
Y压缩.exe [-silent] -t <archive> [-p <password>]
Y压缩.exe -register | -unregister
Y压缩.exe -h
```

| 参数 | 含义 |
| --- | --- |
| `-x <archive>` | 解压；省略 `-o` 且未使用 `-silent` 时打开界面。加 `-silent` 时解压到当前目录或 `-o` 指定目录 |
| `-a <source...>` | 压缩源文件 / 文件夹；界面模式下打开“新建压缩包”对话框，`-silent` 模式需配合 `-o` |
| `-o <path>` | 解压目标目录或压缩输出文件 |
| `-t <archive>` | 测试压缩包完整性（只读） |
| `-l <0-9>` | 压缩级别，默认 5 |
| `-v <size>` | 分卷大小，如 `100m`、`1g`、`700m`（YZP 不支持分卷，忽略该参数） |
| `-p <password>` | 密码；`-p -` 表示从标准输入读取一行（适合脚本管道） |
| `-silent` | 静默模式：不显示界面，仅返回退出码 |
| `-here` | 解压到压缩包所在目录 |
| `-overwrite` / `-skip` / `-rename` | 静默解压时的同名文件策略（默认覆盖） |
| `-register` / `-unregister` | 注册 / 注销当前用户的右键菜单和“打开方式”项 |
| `-h` / `--help` | 显示命令行帮助 |

**返回码**：`0` 成功；`1` 部分失败 / 一般错误；`2` 参数错误；`3` 密码错误或需要密码；`4` 格式不支持；`5` 磁盘空间不足。

示例（PowerShell）：

```powershell
# 创建带密码的 7z 分卷包
& '.\Y压缩.exe' -silent -a '.\src' -o '.\out\src.7z' -l 7 -p 'secret' -v 100m

# 测试并解压（密码从标准输入读取）
'secret' | & '.\Y压缩.exe' -silent -t '.\out\src.7z.001' -p -
'secret' | & '.\Y压缩.exe' -silent -x '.\out\src.7z.001' -o '.\out\extracted' -p - -overwrite

# 注册右键菜单（写入 HKCU，无需管理员权限）
& '.\Y压缩.exe' -register
```

> 说明：7-Zip 不支持从标准输入读取密码，`-p <密码>` 用于 ZIP / 7Z 等 7-Zip 格式时，密码会在进程生命周期内出现在 7-Zip 子进程的命令行中；YZP 在 Y压缩 进程内加解密，不会把密码传给 7-Zip。`-p -` 可避免密码出现在进程命令行中（对 YZP 与 7-Zip 格式均适用），日志也不会记录密码。

## 右键菜单与文件关联

- 方式一：设置 → 系统集成 → 勾选“在资源管理器右键菜单中显示 Y压缩”，保存即可。
- 方式二：命令行运行 `Y压缩.exe -register`；注销使用 `-unregister`。
- 所有注册项都写入 `HKEY_CURRENT_USER\Software\Classes`，不需要管理员权限，卸载 / 注销时清理。
- Windows 11 中传统右键菜单项位于“显示更多选项”里（与多数传统 Win32 程序一致）；新版简化菜单的 `IExplorerCommand` 未实现，详见“已知限制”。

## 数据目录

| 路径 | 内容 |
| --- | --- |
| `D:\YCompressData\settings.json` | 界面设置、最近打开记录（不含密码） |
| `D:\YCompressData\logs\app-YYYYMMDD.log` | 按天日志，保留 7 天，密码字段脱敏 |
| `D:\YCompressData\bin\` | 首次启动释放的 7-Zip 24.09（`7z.exe`、`7z.dll`） |
| `D:\YCompressData\tmp\` | tar.gz 等复合格式处理与选择性解压列表的临时文件 |

> 数据目录规则：优先选择可写的非系统固定磁盘根目录下的 `YCompressData`（本机为 `D:\YCompressData`）；若没有可用的非系统盘，则回退到 `%LOCALAPPDATA%\YCompress`。

## 构建

需要 .NET 8 SDK（本项目使用 8.0.428 构建）。

```powershell
# 普通构建
dotnet build src\YCompress.App\YCompress.App.csproj -c Release

# 发布单文件（框架依赖，约 3.2 MB，需目标机器安装 .NET 8 Desktop Runtime）
dotnet publish src\YCompress.App\YCompress.App.csproj -c Release -r win-x64 `
  --self-contained false `
  -p:PublishSingleFile=true `
  -p:EnableSingleFileAnalyzer=false `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:DebugType=None -p:DebugSymbols=false `
  -o dist
```

- 本环境无法访问 NuGet，故提供了 `tools\offline-nuget.config`（空源配置）；离线构建时请在命令末尾追加 `-p:RestoreConfigFile=tools\offline-nuget.config`。同时关闭了单文件分析器（`EnableSingleFileAnalyzer=false`）与 ReadyToRun（R2R 需要联网下载 crossgen 运行时包）。
- 发布目录中生成的文件名为 `YCompress.exe`，重命名为 `dist\Y压缩.exe` 即为最终交付的单文件（约 3.2 MB）；不再需要单独编译安装包。
- 内置安装 / 修复 / 卸载向导全部在项目中：`Setup\SetupUI.xaml`（现代深色界面）与 `Setup\SetupWindow.cs`、`InstallerEngine.cs`、`FolderPicker.cs`、`BuiltInSetup.cs`；载荷为 `Assets\readme.txt`（安装后的 `使用说明.txt`）、`Assets\installer-license.txt`、`Assets\7-Zip-License.txt`、`Assets\app.ico`。`uninstall.exe` 由安装程序复制当前 EXE 自身生成。
- 如需调整安装后的使用说明，请修改 `src\YCompress.App\Assets\readme.txt` 后重新执行上述 `dotnet publish`。
- 如果网络可用且希望更快冷启动，可去掉 `EnableSingleFileAnalyzer=false`，并加上 `-p:ReadyToRun=true`。
- 若去掉 `--self-contained false` 改为自包含发布，可生成不依赖 .NET 运行时的单文件 EXE，但体积会明显超过 25 MB。

## 开源与许可

- **项目代码**：以 **MIT License** 开源，完整文本见 [`LICENSE`](LICENSE)。
- **第三方组件**：见 [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md)。发布产物内嵌 **7-Zip 24.09**（`7z.exe` / `7z.dll`，未作修改），分别适用 GNU LGPL 2.1+、带 unRAR 限制的 GNU LGPL 及 BSD 许可；完整许可文本见 `src/YCompress.App/Assets/7-Zip-License.txt`，对应源码可从 <https://www.7-zip.org/a/7z2409-src.7z> 获取。本项目仅使用 7-Zip 解压 RAR / RAR5，不提供 RAR 压缩。
- **参与开发**：构建方式、源码结构与提交注意事项见 [`CONTRIBUTING.md`](CONTRIBUTING.md)。
- **持续集成**：`.github/workflows/build.yml` 在 push / PR 时使用 `windows-latest` + .NET 8 SDK 构建单文件 EXE，并上传为 artifact `YCompress-win-x64`。
- `dist/`、`bin/`、`obj/` 等构建产物已写入 `.gitignore`，发布二进制建议通过 GitHub Releases 或 Actions artifact 分发。

## 验证情况

已在当前 Windows 环境（x64）实际验证：

- ZIP 创建 / 测试 / 解压（含 AES-256 密码、含空格密码、覆盖 / 跳过 / 自动重命名）。
- YZP 引擎专项验证（16 组自动化断言全部通过）：
  - 无密码 / 有密码创建、列出、测试、完整与选择性解压；中文路径、空格、空目录、空文件、随机二进制、排除规则、仅空目录、仅空文件。
  - 级别 0 仅存储、1 / 5 / 9 Brotli；覆盖只读旧输出；取消时清理半成品。
  - 加密包中不出现明文文件名 / 内容；缺密码、错误密码均返回密码错误且不写出文件；加密 Store、加密空文件、加密选择性解压。
  - 文件头、目录哈希、截断、版本、标志、KDF 参数、密文目录 / GCM 标签、未加密数据、加密数据与 HMAC 单字节篡改均可检出；损坏条目进入失败清单，其余条目继续还原。
  - 不安全路径条目（`../`、盘符、`CON.txt` 等）被跳过并警告，暂存区外无写入。
  - 魔数优先于扩展名：YZP 改名 `.zip` / `.7z` 仍按 YZP 识别；名为 `.yzp` 的 ZIP 仍按 ZIP 打开。
  - 实测 7-Zip 24.09 的 `l` / `t` / `x` 对 YZP（含加密包、改名为 `.zip` / `.7z`、带 `-p`）均返回失败且列不出 / 解不出内容。
- YZP 发布单文件 CLI 验证：加密 / 无密码创建、级别 0 / 7、测试与解压、中文文件名、`-v` 不分卷、密码错误 / 缺密码退出码 3、未知输出扩展名退出码 2 且提示含 `.yzp`；`-p -` 管道创建 / 测试 / 解压通过，空标准输入密码返回 3 且不挂起；截断包测试 / 解压退出码 1 且不写出明文；密码在日志中脱敏为 `***`（含带空格的密码），`settings.json` 不保存密码。
- YZP 界面验证（安装后的最终 EXE）：打开带密码 YZP 时弹出密码框，错误密码提示“密码不正确”并重试，正确后主界面显示 YZP 格式、加密“是”与条目列表；测试压缩包结果为“完整”；“解压到”对话框默认同名文件夹并成功写出条目（哈希一致）；“新建压缩包”选择 YZP 后显示专属格式提示并禁用分卷，填写源文件、输出路径与密码后创建加密 YZP，结果对话框显示“YZP 压缩包创建完成”，再由 CLI 测试 / 解压并比对哈希一致。
- 7Z 创建 / 测试 / 解压（含密码、加密文件名、`.001` 分卷；缺少 `.002` 时提示“缺少分卷：xxx.002”）。
- TAR、TAR.GZ 创建 / 测试 / 解压。
- 损坏 ZIP：CRC 失败条目被跳过并删除半成品，其余文件成功写出，结果面板标记“操作完成，但有问题”并列出失败条目。
- 路径穿越恶意 ZIP（`../`、绝对路径、盘符、`CON.txt` 等 6 个不安全条目）：仅安全条目被解压，目标目录外无写入。
- GBK 编码 ZIP：自动回退正确显示中文名；切换 UTF-8 后重新载入为乱码，切回正确。
- 界面：主界面（深 / 浅主题）、解压对话框、新建压缩包、密码框（含输错重试）、同名冲突框、结果框、设置、关于。
- 单实例转交文件、拖放代码路径、右键菜单 / 打开方式注册与注销（注册表项已核对并清理）。
- 命令行返回码 0 / 1 / 2 / 3 / 4，以及 `-p -` 管道读取密码。
- 内置安装 / 修复 / 卸载（全部由 `dist\Y压缩.exe` 单文件完成）：
  - 在缺少配套文件的目录启动 `Y压缩.exe`：强制进入内置安装向导，欢迎页黄色提示条列出缺少的 `7-Zip-License.txt`、`uninstall.exe`、`使用说明.txt`；默认路径为 `D:\Program Files\Y压缩`，切换“仅为我安装”后为 `D:\YCompress`；完整走通欢迎 → 许可 → 安装位置 → 选项 → 进度 → 完成，安装目录生成 `Y压缩.exe`、`uninstall.exe`、`7-Zip-License.txt`、`使用说明.txt`。
  - 删除已安装目录的 `使用说明.txt` 和 `uninstall.exe` 后启动 `Y压缩.exe`：强制进入“修复安装 Y压缩”，提示条列出缺失文件、安装位置预填当前目录；完成修复后两个文件恢复。
  - 三个文件齐全时启动：直接打开主窗口（`Y压缩`，1160×720），不会进入安装向导。
  - `uninstall.exe` 无需参数即可进入内置卸载向导；卸载后安装目录、快捷方式、右键菜单 / 打开方式中的 Y压缩 项、卸载信息与 `D:\YCompressData` 均被清理（默认删除数据目录，可用 `--deletedata=0` 保留）。
  - 静默模式验证通过（包括 `--silent --currentuser` 安装，以及 `uninstall.exe --uninstall --silent` 的卸载清理）；显式 CLI（`-silent -a/-x/-t`）在未安装的 `dist\Y压缩.exe` 上也可直接运行。
  - 最终交付版（3,200,641 字节，约 3.2 MB）以 `Y压缩.exe --silent --allusers --dir="D:\Program Files\Y压缩" --desktop=1 --contextmenu=1 --launch=0` 安装到本机 `D:\Program Files\Y压缩`：目录包含 `Y压缩.exe`、`uninstall.exe`、`7-Zip-License.txt`、`使用说明.txt`，两个 EXE 均与交付件 SHA-256 一致；HKLM 卸载项 `YCompressMode=all`、公共桌面与开始菜单快捷方式、HKCU 下 `.yzp` 等扩展的右键菜单 / 打开方式命令均指向已安装 EXE；已安装主程序可启动，`uninstall.exe` 无参数可打开“卸载 Y压缩”确认页。

**未逐一用样本验证**：RAR / RAR5、ISO、CAB、独立 GZ / XZ / BZ2 解压（这些格式由内置 7-Zip 24.09 编解码器处理，但当前环境没有可用样本，未做实包回归）。批量任务面板与包内预览属于文档中的 V1.1 内容，未实现。

## 已知限制与与开发文档的差异

1. **暂停 / 继续**：进度条提供取消，不提供暂停（7-Zip 命令行没有原生暂停能力）。
2. **追加到已有压缩包**：界面未提供“追加”选项，输出文件已存在时按覆盖处理。
3. **Windows 11 新版简化右键菜单**：仅注册传统 verb（在“显示更多选项”中可见），未实现 `IExplorerCommand` COM 扩展。
4. **代码签名与运行时**：交付物是单个 `dist\Y压缩.exe`（约 3.2 MB，主程序 + 内置安装 / 修复 / 卸载向导），未做代码签名，首次运行可能出现 SmartScreen 提示；内置安装向导运行在 .NET 8 上，因此首次安装前需要 .NET 8 Desktop Runtime（x64）。
5. **语言**：界面为中文，未实现中英双语切换。
6. **运行时**：为满足 25 MB 以内的体积目标，EXE 为框架依赖单文件，需要 .NET 8 Desktop Runtime（未随包附带）。
7. **预计体积 / 耗时**：新建压缩包界面只显示原始大小，不给出预计压缩体积与耗时区间。
8. **密码传递**：7-Zip 不支持标准输入密码，对 ZIP / 7Z 等格式使用 `-p <password>` 时密码会短暂出现在 7-Zip 子进程命令行中；YZP 密码在 Y压缩 进程内处理，不会传给子进程。请勿在不可信的多用户环境中用命令行 `-p <password>` 处理高敏感压缩包，改用 `-p -` 即可避免密码出现在任何子进程命令行中。
9. **临时目录 / 并发数设置**：设置页未暴露这两项（固定使用系统临时目录、单任务串行执行）。
10. **RAR 仅解压**：遵守 unRAR 许可，不提供 RAR 压缩；7-Zip 许可文本已随程序内嵌并可在“关于”窗口查看。
11. **YZP 专有格式**：仅 Y压缩 能创建和解压，不兼容 7-Zip / WinRAR 等第三方工具；v1 不支持分卷与追加；密码遗失后无法恢复；YZP 密码不做命令行之外的密钥文件 / 恢复码机制。

## 目录结构

```text
Y压缩/
├─ LICENSE                   # MIT License（项目代码）
├─ THIRD-PARTY-NOTICES.md    # 第三方组件与许可声明（7-Zip 等）
├─ CONTRIBUTING.md           # 参与开发 / 构建说明
├─ .github/workflows/        # GitHub Actions 构建工作流
├─ .gitignore
├─ dist/
│  └─ Y压缩.exe              # 唯一交付文件：主程序（含 YZP 引擎）+ 内置安装 / 修复 / 卸载向导
├─ src/YCompress.App/        # WPF 应用源码（单项目）
│  ├─ Assets/                # 7z.exe、7z.dll、图标、许可、使用说明、安装向导许可
│  ├─ Setup/                 # 内置现代安装 / 修复 / 卸载向导（SetupUI.xaml 及 SetupWindow 等）
│  ├─ Models/                # 数据模型与设置
│  ├─ Services/              # YZP 引擎（YzpFormat / YzpEngine）、7-Zip 引擎、格式识别、路径安全、合并、CLI、Shell 集成等
│  ├─ ViewModels/            # MVVM
│  ├─ Views/                 # 主窗口与所有对话框
│  ├─ Themes/                # 浅色 / 深色主题与控件样式
│  └─ Converters/
├─ docs/screenshots/         # 界面截图
├─ promo/                    # 代码生成的 60 秒宣传片（MP4 + HTML/CSS/JS 时间轴 + 音频合成 / 渲染脚本）
├─ site/                     # 官方下载站（纯静态 HTML/CSS/JS + 截图 / 宣传片 Web 版 / 站内安装包直链）
├─ wrangler.toml             # Cloudflare Pages 项目配置（输出目录 ./site）
├─ tools/                    # 图标生成脚本、离线 NuGet 配置
├─ README.md
└─ doc.txt                   # 开发文档文字提取（原始规格）
```
