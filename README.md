# Sky简谱转换

[![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![ASP.NET Core](https://img.shields.io/badge/ASP.NET%20Core-Razor%20Pages-512BD4)](https://learn.microsoft.com/aspnet/core/)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)
[![Build](https://github.com/TeoMixx/Sky-/actions/workflows/build.yml/badge.svg)](https://github.com/TeoMixx/Sky-/actions/workflows/build.yml)

将 **Sky Studio** 乐谱转换为适合手机长图阅读的**简谱**。  
支持普通/加密 JSON、ABC1/5 文本、背景图片、夜间模式和 JPEG 导出。

![Sky简谱转换预览](docs/preview.png)

## 功能

- **多种乐谱格式**
  - Sky Studio 普通 JSON（`.txt` / `.json`）
  - 加密 JSON（`isEncrypted: true`、数字数组 `songNotes`、`keyVersion: 1`）
  - ABC1/5 文本格式
  - 自动识别 UTF-16 LE / UTF-16 BE / UTF-8（含 BOM）
- **自动生成简谱**
  - Key0–6 → 低音 1–7（不带点）
  - Key7–13 → 中音 1–7（上方一点）
  - Key14 → 高音 1（上方两点）
  - 同一时间点的多个音自动上下排列为和弦；主旋律颜色和和弦颜色可分别设置
- **32 分音符处理**
  - 按真实时间位置落入 16 分格，不丢音
  - 连续 3 个 32 分音符会以紧凑的一组显示（例如 666、552）
  - 32 分音符主旋律 17px，和弦保持 18px，两者行高对齐
- **排版设置**
  - 拍号：2/4、3/4、4/4、8/8、8/4（每小节格数自动 = 拍数 × 2）
  - 每行小节数 1–8（默认 4）
  - 谱面宽度 320–3000px（默认 700px）
  - 最后一行的空位自动补空白小节
  - 每个实际小节上方显示小节号码
  - 调号标注、谱子名字、谱子速度（BPM）可覆盖原谱
  - 主旋律颜色 / 和弦颜色可自定义，夜间模式即时切换
- **背景图片**
  - 完整显示（contain）
  - 重复平铺（repeat，按 contain 大小平铺）
  - 横向填充（宽度撑满）
  - 透明度、模糊、水平/垂直位置可调
- **导出与打印**
  - 导出 JPEG（宽度与「谱面宽度」一致）
  - 浏览器原生 SVG → canvas 导出，长谱面也能快速完成
  - 支持浏览器打印
- **其他**
  - 上传乐谱和背景图会在服务器内存 Session 中保留 60 分钟，方便改设置后继续生成
  - 平板/手机选择文件后会自动读取到文本框，绕过 Android 文件选择器权限问题
  - 可发布为自包含程序，分享给没有安装 .NET 的朋友

## 快速开始

### 环境要求

- [.NET SDK 10.0 或以上](https://dotnet.microsoft.com/download)
- Windows（使用 `run.bat` 时；其他系统可用 `dotnet` 命令运行）

### 从源码运行

```powershell
git clone https://github.com/TeoMixx/Sky-.git
cd Sky-
dotnet run --project "Sky简谱转换\Sky简谱转换.csproj" --launch-profile http
```

然后打开控制台显示的地址（默认是 `http://localhost:5234`）。

> 也可以直接 `dotnet run --project "Sky简谱转换\Sky简谱转换.csproj"`，按控制台显示的地址打开即可。

### 发布后双击运行

```powershell
dotnet publish "Sky简谱转换\Sky简谱转换.csproj" -c Release -o publish
```

发布后进入 `publish` 文件夹，**双击 `run.bat`**，然后打开：

```
http://localhost:5000
```

服务默认监听 `0.0.0.0:5000`（见 `appsettings.json` 的 `Urls`）。

### 发布给朋友（自包含版本）

如果朋友没有安装 .NET 运行时，可以发布 Windows 自包含版本：

```powershell
dotnet publish "Sky简谱转换\Sky简谱转换.csproj" -c Release -r win-x64 --self-contained true -o publish-win
```

把整个 `publish-win` 文件夹压缩后发给朋友。朋友解压后双击 `run.bat`，浏览器打开提示的地址即可。

## 使用说明

1. 上传 Sky Studio 的 `.txt` / `.json` 文件，或把乐谱 JSON / ABC1/5 文本粘贴到下方面板。
2. 选择拍号、每行小节数、谱面宽度等设置。
3. 点击 **生成谱面**，预览会显示在下方。
4. 点击 **导出 JPEG** 下载 `.jpeg` 图片，或点击 **打印** 打印谱面。

### 平板/手机使用

选择文件后，页面会自动读取文件内容到文本框。成功后会出现「已读取…到文本框」提示，此时再点「生成谱面」即可。

如果文件选择器仍然读取失败，可以直接用文本编辑器打开 `.txt`，全选复制，粘贴到「或直接粘贴 JSON / ABC1/5 文本」文本框中再生成。

### 常用设置

| 设置 | 默认值 | 说明 |
|---|---:|---|
| 拍号 | 4/4 | 支持 2/4、3/4、4/4、8/8、8/4 |
| 每行小节数 | 4 | 1–8 |
| 谱面宽度 (px) | 700 | 320–3000；导出 JPEG 使用同一宽度 |
| 谱子名字 | 留空 | 留空使用乐谱自带名称 |
| 谱子速度 (BPM) | 留空 | 留空使用乐谱自带 BPM；修改会重新计算拍位 |
| 调号标注 | `1 = C` | 显示在谱面右上角 |
| 主旋律颜色 | `#111111` | 普通音符及主旋律 |
| 和弦颜色 | `#d97706` | 和弦/伴奏 |
| 背景图透明度 | 30% | 0–100% |
| 背景图模糊 | 0px | 0–20px |
| 背景图水平/垂直位置 | 0px | -300 ~ 300px；主要用来调整 repeat 平铺位置 |

## 输入格式

### Sky Studio JSON

支持数组形式的 JSON，例如：

```json
[
  {
    "name": "曲名",
    "author": "作者",
    "transcribedBy": "制谱者",
    "bpm": 120,
    "bitsPerPage": 16,
    "songNotes": [
      { "time": 0, "key": "1Key0" },
      { "time": 500, "key": "1Key7" }
    ]
  }
]
```

- `time`：毫秒时间；`key`：`1Key0`–`1Key14`
- 同时兼容加密谱：`isEncrypted: true`，`songNotes` 为数字数组
- 不支持音频、图片、MIDI 或非 Sky Studio 格式的谱面

### ABC1/5 文本

支持以 `<DontCopyThisLine>` 开头的 Sky Studio ABC1/5 文本导出版本。第一行是头信息，第二行是每个格子的音符或 `.` 休止符。

## 部署

### 局域网访问

在同一 Wi-Fi / 局域网内，让朋友访问：

```
http://你的局域网IP:5000
```

例如 `http://192.168.1.203:5000`。

如果 Windows 防火墙拦截，可在管理员 PowerShell 执行一次：

```powershell
netsh advfirewall firewall add rule name="Sky简谱转换" dir=in action=allow protocol=TCP localport=5000
```

### 公网访问

如果朋友不在同一个地方，可使用：

- **ngrok**：`ngrok http 5000`
- **Cloudflare Tunnel**：把 `https://你的域名` 转发到 `http://localhost:5000`
- 租用一台云服务器，把 `publish` 文件夹部署到服务器上

> 当前程序没有登录鉴权。把地址公开到互联网之前，请先加访问密码或反向代理认证，不要把没有保护的服务直接暴露给所有人。

## 隐私说明

- 上传/粘贴的乐谱内容只在服务器内存中用于转换，不写入数据库或文件。
- 可选的背景图片保存在服务器内存 Session 中，Session 空闲约 60 分钟后过期，服务重启会清空。
- 本站只使用必要的 Session Cookie 和防伪 Cookie，不使用广告、统计或跟踪 Cookie。
- 导出的 JPEG 在浏览器中生成并下载，不会上传到服务器。
- 完整说明见网页内的 [Privacy.cshtml](Sky简谱转换/Pages/Privacy.cshtml)。

## 常见问题

### 上传大文件时浏览器一直加载或连接被断开

请使用发布后的 `publish\run.bat` 或 `dotnet run` 启动，不要使用 Visual Studio 的 F5 调试器启动；调试器环境可能对上传缓存目录的访问有限制。

### 平板提示「无法访问文件，可能被转移修改或删除了」

这是 Android 文件选择器的临时文件权限问题。新版在选中文件后会自动读取内容；请刷新页面后重试。若仍失败，请先把文件保存到平板的本地「下载」文件夹，再重新选择。

### 32 分音符为什么看起来比普通音符小？

32 分音符需要两个数字挤在一个 16 分格中。主旋律使用 17px 字号，和弦仍为 18px，并保持相同行高。

## 项目结构

```
Sky简谱转换/
├─ Sky简谱转换/
│  ├─ Pages/
│  │  ├─ Index.cshtml          # 转换器页面、排版和导出脚本
│  │  ├─ Index.cshtml.cs       # 表单处理、Session、背景样式生成
│  │  ├─ Privacy.cshtml        # 隐私说明页面
│  │  └─ Shared/_Layout.cshtml # 全站布局
│  ├─ SkyScoreConverter.cs     # Sky Studio 解析 / 解密 / 简谱转换
│  ├─ Program.cs               # 启动配置、上传限制、Session
│  ├─ appsettings.json         # 默认监听地址等
│  ├─ run.bat                  # 发布后双击运行
│  └─ wwwroot/                 # CSS、JS、Bootstrap、jQuery
├─ docs/preview.png            # README 预览图
├─ publish/                    # 发布输出（已被 .gitignore 忽略）
└─ Sky简谱转换.slnx
```

## 技术栈

- ASP.NET Core Razor Pages（.NET 10）
- Bootstrap 5、jQuery（项目模板自带）
- 浏览器原生 SVG `foreignObject` + Canvas 导出 JPEG
- 无数据库

## 参与贡献

- 欢迎提交 Issue 或 Pull Request。
- 提交 Issue 时，请尽量附上：
  - 使用的乐谱格式（JSON / 加密 JSON / ABC1/5）
  - 操作步骤
  - 报错截图或控制台错误
  - 浏览器和系统版本

## 许可证

本项目采用 [MIT License](LICENSE) 开源。

你可以自由使用、复制、修改、合并、发布、分发、再许可和／或销售本软件的副本，只需保留版权声明和许可声明。软件按“原样”提供，不附带任何明示或暗示的担保。

---

Made with ❤️ for Sky光遇 players.
