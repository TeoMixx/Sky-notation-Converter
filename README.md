# Sky简谱转换

[![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![ASP.NET Core](https://img.shields.io/badge/ASP.NET%20Core-Razor%20Pages-512BD4)](https://learn.microsoft.com/aspnet/core/)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)
[![Build](https://github.com/TeoMixx/Sky-notation-Converter/actions/workflows/build.yml/badge.svg)](https://github.com/TeoMixx/Sky-notation-Converter/actions/workflows/build.yml)

将 **Sky Studio** 乐谱转换为适合手机长图阅读的**简谱**。  
支持普通/加密 JSON、ABC1/5 文本、背景图片、夜间模式和 JPEG 导出。
暂不支持格子铺

![诀别书简谱预览](docs/juebieshu-preview.jpeg)

## 功能

- **多种乐谱格式**
  - Sky Studio 普通 JSON（`.txt` / `.json`）
  - 加密 JSON（`isEncrypted: true`、数字数组 `songNotes`、`keyVersion: 1`）
  - ABC1/5 文本格式
  - 自动识别 UTF-16 LE / UTF-16 BE / UTF-8
- **自动生成简谱**
  - Key0–6 → 低音 1–7
  - Key7–13 → 中音 1–7
  - Key14 → 高音 1
  - 同一时间点的多个音自动上下排列为和弦；主旋律颜色和和弦颜色可分别设置
- **已有乐谱**
  - 点击「输入乐谱」旁的「已有乐谱」只会显示内置《诀别书》
  - 点选后由服务器完整载入谱面、拍号、布局和背景等已保存设置；游客也可以调整《诀别书》排版、播放和导出，但修改只用于本次预览，不会上传到乐谱
  - 站长可以调整排版并保存回内置《诀别书》，不会重复上传一份
  - 游客从「乐谱」页点开《诀别书》也能直接调整排版（同样不会上传）；其它已保存乐谱仍只显示右侧预览，站长仍显示完整的左侧编辑面板
  - 手机／平板宽度下可以轻点谱面进入全屏放大查看，支持双指缩放、拖动以及按钮放大缩小
- **全局乐谱库**
  - 顶部左侧是 Logo、乐谱，右侧是首页、隐私说明、GitHub；「乐谱」在手机上也能直接进入
  - 展示站长和游客添加的所有乐谱；数据保存在服务器 `App_Data/score-library.json`
  - 每张乐谱卡片会显示按 BPM、每小节格数和小节数估算的「约 m:ss」时长
  - 内置《诀别书》卡片带有「站长内置」「可自定义」徽章；游客也能调整其排版，但不会上传
  - 「生成谱面」下方的「添加到乐谱」会保存当前谱面以及可选的背景图片和背景设置；点「打开排版」可重新载入，游客也能看到保存的背景
  - 再次添加同一首（同标题）乐谱时，会更新该条目的背景和排版设置，不会多出重复记录
  - 站长模式下每张乐谱有「自定义」和「删除」：自定义可改标题、谱面、排版和背景并保存回原乐谱；已上传的站长/游客乐谱可删除，内置示例不可删除
  - 站长登录后添加的归入「我的乐谱」；游客添加必须填写名称，归入「游客乐谱」
- **排版设置**
  - 拍号：2/4、3/4、4/4、3/8、8/8（每小节格数自动 = 拍数 × 2）；另有 **3/4 宽版（每小节 12 格）**，适合每小节 6 格排不下的 3/4 曲目
  - 如果上传txt后铺面不整齐，可以试试调整拍号或者谱子速度
  - 每行小节数 1–8（默认 4）
  - 谱面宽度 320–3000px（默认 700px）
  - 每个实际小节上方显示小节号码
  - 手机窄屏保持谱面设定的实际宽度，不压缩音符；在谱面区域左右滑动即可查看完整宽度
  - 小节高度按行统一：默认每行保留 3 个音符行的高度；只有该行某小节达到 4 行或更高时才加高这一行
  - 16 分格参考线默认关闭；打开「导出参考线」后可在预览和 JPEG 中显示（4/4 为 8 列）
  - 调号标注、谱子名字、谱子速度（BPM）可覆盖原谱
  - 主旋律颜色 / 和弦颜色可自定义，夜间模式默认开启并即时切换（关闭后会在本机记住）
  - 可自定背景图片，透明度等

- **导出与打印**
  - 导出 JPEG（宽度与「谱面宽度」一致），并使用当前预览的日间／夜间模式
  - 预览右上角提供日间／夜间切换按钮，打开已保存乐谱时也能切换；整页和导出会一起改变
  - 浏览器原生 SVG → canvas 导出，长谱面也能快速完成
  - 支持浏览器打印
- **播放谱面**
  - 根据谱面的音符音高和时间节奏播放
  - 内置钢琴、吉他、卡林巴、小提琴四种 Sky Studio / Sky Music Nightly 音色（默认钢琴）
  - 钢琴、吉他、卡林巴播放带更长尾音的反馈回声，延音会自然延续到下一个音之后
  - 小提琴在每个音之后只保留约 0.26 秒的短延音，不保留反馈回声，并保留双层音色
  - 乐器采样与 15 键音域配置对应 Sky Music Nightly 的 Piano、Guitar、Kalimba、Violin（见 `wwwroot/soundfonts/NOTICE.txt`）
  - 播放时谱面上有一条红色播放线随节奏移动，经过音符即触发声音
  - 播放进度可点击 / 拖动调整，也可用进度条上的左右方向键跳转
  - 播放时底部会出现 Sky 的 3×5 十五键演奏键盘，当前音符对应的键会亮起反馈
  - 演奏键位面板可以拖动到屏幕任意位置，位置会被记住；双击面板可回到默认位置
  - 支持暂停 / 继续、进度显示和音量调节
  - 按「调号标注」自动移调（如 `1 = F` 会按 F 大调播放）
- **编辑谱面**
  - 点击任意音符修改音高 / 音区，或删除该音符
  - 选中一个音符后点「添加到和弦」，可以把当前音高/音区直接加入它所在的和弦组；点空拍位后也能直接添加和弦
  - 和弦可以和主旋律独立保存：即使这一列没有主旋律（或刚删掉主旋律），仍会保留为和弦
  - 选中音符后用 ↑/↓ 把主旋律下移到和弦行（或把和弦升回主旋律行），用 ←/→ 移动到上/下一个拍位，按住可连续移动；Backspace 删除选中音符
  - Ctrl+Z 撤销编辑，Ctrl+Y 或 Ctrl+Shift+Z 重做
  - Ctrl+点击可多选，多选后可以批量删除、应用音高，或用方向键一起调整主旋律/和弦行与拍位
  - 点击拍位后用「添加音符」放主旋律，或用「添加到和弦」放和弦（已有主旋律时会补到和弦）
  - 内置 15 键快捷键盘（低音 1–7、中音 1–7、高音 1）
  - 电脑端直接按数字 1–7：单按是低音，快速连按同一个键两次是中音；数字 1 按三次是高音 1
  - 快捷键：先点音符再按数字可修改它；先点拍位再按数字可直接添加
  - 保存后写回当前乐谱并重新生成，播放和导出都会使用修改后的音符
  - 可放弃修改并重新加载上一次保存的版本
- **其他**
  - 「输入乐谱」旁的「快捷生成」按钮可直接生成谱面
  - 上传乐谱和背景图会在服务器内存 Session 中保留 60 分钟，方便改设置后继续生成
  - 平板/手机选择文件后会自动读取到文本框，绕过 Android 文件选择器权限问题

## 快速开始
https://safeness-supply-wildlife.ngrok-free.dev/

### 环境要求

- [.NET SDK 10.0 或以上](https://dotnet.microsoft.com/download)
- Windows（使用 `run.bat` 时；其他系统可用 `dotnet` 命令运行）

### 从源码运行

```powershell
git clone https://github.com/TeoMixx/Sky-notation-Converter.git
cd Sky-notation-Converter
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

## 使用说明

1. 上传 Sky Studio 的 `.txt` / `.json` 文件，或把乐谱 JSON / ABC1/5 文本粘贴到下方面板。
2. 选择拍号、每行小节数、谱面宽度等设置。
3. 点击 **生成谱面**，预览会显示在下方。
4. 点击 **导出 JPEG** 下载 `.jpeg` 图片，或点击 **打印** 打印谱面。

### 平板/手机使用

> 移动端暂未完整适配（页面顶部有灰色提示），建议使用手机浏览器的「桌面版网站」模式，或推荐直接在电脑上使用。

选择文件后，页面会自动读取文件内容到文本框。成功后会出现「已读取…到文本框」提示，此时再点「生成谱面」即可。

如果文件选择器仍然读取失败，可以直接用文本编辑器打开 `.txt`，全选复制，粘贴到「或直接粘贴 JSON / ABC1/5 文本」文本框中再生成。

### 常用设置

| 设置 | 默认值 | 说明 |
|---|---:|---|
| 拍号 | 4/4 | 支持 2/4、3/4、3/4 宽版（12 格）、4/4、3/8、8/8 |
| 每行小节数 | 4 | 1–8 |
| 谱面宽度 (px) | 700 | 320–3000；导出 JPEG 使用同一宽度 |
| 导出参考线 | 关 | 是否在预览和导出 JPEG 中显示每小节的列参考线 |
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

## 隐私说明

- 上传/粘贴的乐谱默认只在服务器内存中用于转换，不写入数据库或文件；只有主动点击「添加到乐谱」才会长期保存并公开展示。
- 站长模式通过本机的 HttpOnly Cookie 标记；游客添加到乐谱时填写的名称会随乐谱公开展示。
- 可选的背景图片保存在服务器内存 Session 中，Session 空闲约 60 分钟后过期，服务重启会清空。
- 本站只使用必要的 Session Cookie、防伪 Cookie 和站长模式 Cookie，不使用广告、统计或跟踪 Cookie。
- 导出的 JPEG 在浏览器中生成并下载，不会上传到服务器。
- 完整说明见网页内的 [Privacy.cshtml](Sky简谱转换/Pages/Privacy.cshtml)。

## 常见问题

### 上传大文件时浏览器一直加载或连接被断开

请使用发布后的 `publish\run.bat` 或 `dotnet run` 启动，不要使用 Visual Studio 的 F5 调试器启动；调试器环境可能对上传缓存目录的访问有限制。

### 平板提示「无法访问文件，可能被转移修改或删除了」

这是 Android 文件选择器的临时文件权限问题。新版在选中文件后会自动读取内容；请刷新页面后重试。若仍失败，请先把文件保存到平板的本地「下载」文件夹，再重新选择。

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
├─ docs/juebieshu-preview.jpeg   # README 预览图（《诀别书》前 52 小节）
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
