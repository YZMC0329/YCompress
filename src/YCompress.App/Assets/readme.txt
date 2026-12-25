Y压缩 v1.0 使用说明
====================

一、运行环境
- Windows 10 1809 及以上 / Windows 11，x64
- 需要 .NET 8 Desktop Runtime（x64）。如果双击后提示缺少运行时，请安装：
  https://dotnet.microsoft.com/download/dotnet/8.0
  或在 PowerShell 中执行：winget install Microsoft.DotNet.DesktopRuntime.8
- 首次启动会把内置的 7-Zip 24.09 释放到 D:\YCompressData\bin（优先使用非系统盘；没有可用非系统盘时回退到 %LOCALAPPDATA%\YCompress\bin），无需另外安装 7-Zip。YZP 引擎内置于 Y压缩，不依赖 7-Zip。

二、安装与基本使用
- 安装：双击单文件安装程序 Y压缩.exe（已内嵌安装向导和全部所需文件），按向导选择安装位置。默认安装到 D:\Program Files\Y压缩（“仅为我安装”默认 D:\YCompress），不会默认安装到 C 盘；也可以在“选择安装位置”页点“浏览…”选择任意目录。
- 安装向导可选创建桌面快捷方式、添加右键菜单 / 打开方式；卸载时自动清理注册表、程序目录和 YCompressData 数据目录。
- 从安装目录双击 Y压缩.exe 打开主窗口。
- 把压缩包拖进窗口（或“打开”）即可预览条目；支持 YZP（Y压缩专属）/ ZIP / 7Z / RAR / TAR / TAR.GZ / GZ / XZ / BZ2 / ISO / CAB。
- 勾选条目后点“解压到”，可选择目标目录、同名文件策略和是否仅解压选中项。
- 点“新建压缩包”，可创建 YZP / ZIP / 7Z / TAR / TAR.GZ，支持密码（AES-256）、分卷（YZP 不支持分卷）、排除规则、压缩后删除源文件。
- 右键菜单：点击窗口右上角齿轮（设置）→ 系统集成 → 勾选“在资源管理器右键菜单中显示 Y压缩”→ 保存。
  也可以命令行运行：Y压缩.exe -register（注销用 -unregister）。不需要管理员权限。
- Windows 11 中传统菜单项在“显示更多选项”里可见。

三、YZP 专属格式
- YZP（扩展名 .yzp）是 Y压缩自有的压缩格式，只有 Y压缩 能压缩和解压；7-Zip、WinRAR 等第三方工具无法打开（即使改名为 .zip 或 .7z）。
- 识别以文件头魔数为准：YZP 改名后仍可由 Y压缩 打开；仅扩展名为 .yzp 的普通 ZIP 等压缩包仍按真实格式处理。
- 压缩使用 Brotli（级别 0 为仅存储），可选密码同时加密文件名、目录与内容：PBKDF2-HMAC-SHA256（210,000 次迭代）派生密钥，文件使用 AES-256-CBC + HMAC-SHA256，目录使用 AES-256-GCM。
- 每个文件带 CRC32 校验；损坏条目会被跳过并列入失败清单，其余文件继续解压；头信息、目录或数据被篡改 / 截断会被检出。
- YZP 不支持分卷（-v 无效），密码完全在 Y压缩 进程内处理，不会传给 7-Zip 子进程；密码遗失后无法恢复。

四、命令行（静默模式加 -silent）
  Y压缩.exe -silent -x <压缩包> [-o <目录>] [-p <密码>] [-overwrite|-skip|-rename]
  Y压缩.exe -silent -a <源文件或文件夹...> -o <输出文件> [-l 0-9] [-v 100m] [-p <密码>]
  Y压缩.exe -silent -t <压缩包> [-p <密码>]
  Y压缩.exe -register | -unregister
- 输出扩展名为 .yzp 时创建 YZP 压缩包，例如：
  Y压缩.exe -silent -a .\资料 -o .\资料.yzp -l 7 -p secret
  'secret' | & '.\Y压缩.exe' -silent -t '.\资料.yzp' -p -
  'secret' | & '.\Y压缩.exe' -silent -x '.\资料.yzp' -o '.\输出' -p - -overwrite
- 密码可写成 -p -，表示从标准输入读取一行（适合脚本管道）。
- 返回码：0 成功；1 部分失败/一般错误；2 参数错误；3 密码错误或需要密码；4 格式不支持；5 磁盘空间不足。

五、设置与日志
- 设置、最近记录：D:\YCompressData\settings.json（不保存密码）
- 日志：D:\YCompressData\logs\app-YYYYMMDD.log（保留 7 天，密码自动脱敏）
- 7-Zip 引擎：D:\YCompressData\bin\
- 临时文件：D:\YCompressData\tmp\
（数据目录优先选择非系统固定磁盘；若没有可用非系统盘，则回退到 %LOCALAPPDATA%\YCompress）

六、安全与隐私
- 不联网上传文件，不含广告、推广或捆绑组件。
- 路径穿越、绝对路径、保留文件名等不安全条目会被拒绝并在结果中提示；符号链接不创建。
- 损坏条目会被跳过并列在失败清单中，其余文件继续解压。
- YZP 密码仅在内存中使用，不会传给 7-Zip 子进程。ZIP / 7Z 等 7-Zip 格式不支持从标准输入读取密码，使用 -p <密码> 时密码会在操作期间短暂出现在 7-Zip 子进程命令行中，请勿在不可信的多用户环境中处理高敏感文件；改用 -p - 可避免密码出现在命令行中。

七、已知限制
- 不提供暂停/继续（仅取消）。
- 不提供“追加到已有压缩包”界面选项；输出文件已存在时按覆盖处理。
- 未实现 Windows 11 新版简化右键菜单（IExplorerCommand），仅传统右键菜单。
- 程序未进行代码签名，首次运行可能出现 SmartScreen 提示。
- RAR 仅解压、不支持创建。
- YZP v1 不支持分卷，不兼容 7-Zip / WinRAR 等第三方工具；密码遗失后无法恢复。
