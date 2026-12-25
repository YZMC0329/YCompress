# Y压缩 · 代码生成宣传片与宣传图

成片下载（GitHub Releases）：[`YCompress-promo-1080p.mp4`](https://github.com/YZMC0329/YCompress/releases/download/v1.0.0/YCompress-promo-1080p.mp4)

> 本地执行 `build.ps1` 时输出到 `promo/Y压缩宣传片.mp4`（约 84 MB）；该视频作为 Release 资源分发，不纳入 Git 仓库历史。

## 宣传图（横版 4:3 / 竖版 3:4）

**横版 4:3**

- [`Y压缩宣传图-4x3.png`](Y压缩宣传图-4x3.png)（2000×1500，PNG，约 1.7 MB）
- [`Y压缩宣传图-4x3.jpg`](Y压缩宣传图-4x3.jpg)（2000×1500，JPEG，约 0.4 MB）

**竖版 3:4**

- [`Y压缩宣传图-3x4.png`](Y压缩宣传图-3x4.png)（1500×2000，PNG，约 1.7 MB）
- [`Y压缩宣传图-3x4.jpg`](Y压缩宣传图-3x4.jpg)（1500×2000，JPEG，约 0.4 MB）

内容：真实主界面、YZP 专属格式卡片、常见压缩软件对比表、四张功能卡片（YZP 专属格式 / 安全加密 / 全格式兼容 / 单文件一体安装）。竖版把同一套内容重新编排为「文案 + 真实界面」「YZP 横幅」「2×2 功能卡」「全宽对比表」，适合手机端与竖版社交平台。

- 横版源码：`poster/poster.html`、`poster/poster.css`、`poster/poster.js`
- 竖版源码：`poster/vertical.html`、`poster/vertical.css`、`poster/vertical.js`
- 重新生成横版：`node promo\tools\render-poster.mjs`
- 重新生成竖版：`node promo\tools\render-poster.mjs --vertical`

## 宣传片规格

- 时长：**60 秒**
- 规格：**1920×1080 / 30 fps / H.264 High + AAC 48 kHz 立体声**，约 84 MB
- 形式：**纯文字动效 + 真实界面演示 + 对比图表 + 代码合成的配乐与音效**
- 配音：**无人声解说**（按需求不使用旁白）
- 生成方式：HTML / CSS / JavaScript 确定性时间轴 → 无头 Edge 逐帧截图 → Node.js 合成音频 → FFmpeg NVENC 编码

## 分镜

| 时间 | 章节 | 内容 |
| --- | --- | --- |
| 0:00–0:05.4 | 开场 Hook | “弹窗广告 / 捆绑安装 / 付费提醒”被划除，Y压缩 品牌登场：轻量 · 无广告 · 不捆绑 |
| 0:05.4–0:15 | 01 轻量登场 | 真实主界面展示；拖拽、右键、AES-256、分卷、深浅主题、命令行；YZP / ZIP / 7Z / RAR / TAR / GZ / XZ / BZ2 / ISO / CAB |
| 0:15–0:20.4 | 02 YZP 专属格式 | 只认 YZP：不是 ZIP、也不是 7Z；7-Zip / WinRAR / 其他解压工具“无法识别”，只有 Y压缩“打开成功” |
| 0:20.4–0:25 | 02 安全加密 | “新建压缩包”界面（YZP 格式 + 密码）；PBKDF2-HMAC-SHA256（210,000 次）、AES-256-GCM 目录加密、AES-256-CBC + HMAC-SHA256、逐文件 CRC32、密码不传给 7-Zip 子进程 |
| 0:25–0:30 | 02 完整可验证 | 终端演示 `-silent`、`-p -` 管道密码；测试结果“完整”，逐文件 CRC32 全部通过 |
| 0:30–0:42 | 03 细节体验 | 全格式兼容、路径安全与损坏条目隔离、命令行静默模式、约 3.2 MB 单文件 + 内置安装 / 修复 / 卸载向导、深浅主题与系统集成 |
| 0:42–0:53.4 | 04 横向对比 | 一张表对比：Y压缩 / 7-Zip / WinRAR / 其他免费工具（界面、广告与捆绑、YZP 专属格式、密码处理、格式兼容、安装向导、授权与成本） |
| 0:53.4–1:00 | 05 Closing | 品牌定格：“Y压缩 · 让压缩回归简单”；`Y压缩.exe` 约 3.2 MB、系统要求与许可注记 |

> 关于对比：表格基于公开常见版本的一般特性，仅作功能与体验演示，具体以各软件实际版本为准；软件名称及商标归其各自所有者。画面未使用任何第三方软件 Logo。
>
> 关于 YZP：YZP 为 Y压缩 自有的专有格式，仅 Y压缩 可读写；7-Zip / WinRAR 等第三方工具无法打开。画面中的 7-Zip 24.09 行为与项目测试结论一致。

## 代码结构

```text
promo/
├─ README.md
├─ Y压缩宣传图-4x3.png       # 横版 4:3 宣传图（2000×1500，PNG）
├─ Y压缩宣传图-4x3.jpg       # 横版 4:3 宣传图（2000×1500，JPEG）
├─ Y压缩宣传图-3x4.png       # 竖版 3:4 宣传图（1500×2000，PNG）
├─ Y压缩宣传图-3x4.jpg       # 竖版 3:4 宣传图（1500×2000，JPEG）
├─ src/
│  ├─ index.html              # 全部场景的语义化 DOM 结构
│  ├─ styles.css              # 视觉系统、排版、卡片、对比表
│  ├─ timeline.js             # 确定性时间轴：renderAt(t) 渲染任意时刻
│  └─ assets/                 # 从已安装的 Y压缩 采集的真实界面截图
│     ├─ ui-main-yzp.png
│     ├─ ui-create-yzp.png
│     ├─ ui-test-result.png
│     └─ ui-installer-welcome.png
├─ poster/
│  ├─ poster.html             # 横版 4:3 宣传图 DOM 结构
│  ├─ poster.css              # 横版版式与视觉样式
│  ├─ poster.js               # 横版背景粒子与资源预加载
│  ├─ vertical.html           # 竖版 3:4 宣传图 DOM 结构
│  ├─ vertical.css            # 竖版版式与视觉样式
│  └─ vertical.js             # 竖版背景粒子与资源预加载
└─ tools/
   ├─ make-demo-content.ps1   # 生成演示文件并用 CLI 创建演示 YZP 压缩包
   ├─ capture-ui-assets.ps1   # UI 自动化采集真实界面截图（并裁掉系统标题栏 / 浮层）
   ├─ synth-audio.mjs         # 纯代码合成配乐与音效（100 BPM，无人声）
   ├─ render.mjs               # 无头 Edge + CDP 逐帧渲染（--stills 可导出任意时刻预览）
   ├─ render-poster.mjs        # 无头 Edge 渲染宣传图（默认 4:3；--vertical 为 3:4）
   └─ build.ps1                # 一键合成音频 → 渲染 1800 帧 → 编码 MP4
```

## 重新生成

环境：Windows x64、Node.js 22+、Microsoft Edge（或 Chrome）、FFmpeg（当前环境使用 `h264_nvenc`；无 NVIDIA 显卡时可把 `build.ps1` 中的编码器换成 `h264_mf`）、系统字体 Microsoft YaHei UI / Bahnschrift。

```powershell
# 1) 重新采集真实界面素材（可选；需要已安装 D:\Program Files\Y压缩\Y压缩.exe）
powershell -ExecutionPolicy Bypass -File promo\tools\make-demo-content.ps1
powershell -ExecutionPolicy Bypass -File promo\tools\capture-ui-assets.ps1

# 2) 合成音频 + 渲染帧 + 编码成片
powershell -ExecutionPolicy Bypass -File promo\tools\build.ps1

# 3) 重新渲染宣传图（横版输出 promo\Y压缩宣传图-4x3.png，竖版输出 promo\Y压缩宣传图-3x4.png）
node promo\tools\render-poster.mjs
node promo\tools\render-poster.mjs --vertical
```

也可以只做其中一步：

```powershell
# 仅重新合成音频（约 20s）
node promo\tools\synth-audio.mjs

# 导出若干时刻的 1080p 静帧预览
node promo\tools\render.mjs --stills "2.35,8.5,17.5,28.5,39,51.5,56.5"

# 只重新编码（沿用 build\frames 与 build\promo-audio.wav）
powershell -ExecutionPolicy Bypass -File promo\tools\build.ps1 -SkipAudio -SkipFrames
```

可用环境变量覆盖工具路径：

- `PROMO_NODE`：Node.js 可执行文件
- `EDGE_PATH`：Edge / Chrome 可执行文件
- `FFMPEG_PATH`：FFmpeg 可执行文件

生成过程中的中间文件位于 `promo/build/`（帧序列、WAV、预览图、Edge 临时配置），不属于交付物，可随时删除。

## 实现说明

- **确定性动画**：`timeline.js` 暴露 `window.renderAt(t)`；所有元素的位移、透明度、打字机、数字与 Canvas 背景都只由 `t` 计算，不含随机时间或 CSS transition，因此任意时刻都能精确重放、逐帧截图不会出现时序漂移。
- **真实界面素材**：4 张界面截图由已安装的 `Y压缩.exe` 实机采集：打开带密码的演示 YZP、测试结果、新建压缩包（选择 YZP、填入密码）以及内置安装向导。系统标题栏中可能出现的录屏工具浮层已裁掉，改由视频绘制统一的窗口标题栏。
- **声音设计**：`synth-audio.mjs` 仅用数学合成，无任何采样或第三方音乐。100 BPM、D 小调 / F 大调色彩：Dm9–B♭maj7–Fmaj9–Cadd9 和声进行；合成器 Pad、Sub Bass、拨弦琶音、Kick / Clap / Hi-Hat、侧链压缩、转场 Riser / Whoosh / Impact，以及与界面元素同步的轻量提示音、打字声与完成提示音。**全片无人声**。
- **编码**：JPEG 96 帧序列通过 FFmpeg `h264_nvenc`（`preset p6`、`tune hq`、`rc vbr`、`cq 19`）编码为 H.264 High @ 1920×1080 / 30fps，音频为 AAC-LC 256 kbps / 48 kHz 立体声，启用 `+faststart` 便于网页与移动端播放。
