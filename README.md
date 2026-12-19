<div align="center">

# GPT 小龙娘桌宠 · 小白

**Windows 独立桌宠 × Codex 智能体桌宠**

关掉 Codex，小白也能陪你。打开 Codex，她会用动作和气泡告诉你智能体正在做什么。

<img src="docs/screenshots/status.png" alt="小白在读文件、跑测试、完成任务时的工作气泡" width="715">

**[下载 Windows x64 便携版](https://github.com/selfXing/Xiaobai-Companion/releases/download/v1.0.1/Xiaobai-Companion-1.0.1-windows-x64.zip)**　·　[看演示](#演示视频)　·　[联动 Codex](#联动-codex)　·　[安装本机模型](docs/第三方组件.md)　·　[玩法手册](docs/使用说明.md)

</div>

小白是一只白发紫瞳、长着一对小翅膀的 GPT 小龙娘。把她拎到屏幕上方松手，她会滑翔下来。你打字时，她跟着节奏攒魔力。工作告一段落，她会抱着有鳞片的小尾巴打盹。

| 独立运行 | 联动 Codex 智能体 |
| --- | --- |
| 直接打开 `Xiaobai.exe` 就能玩。不需要安装 Codex，也不用登录账号。 | 同一个程序会识别兼容的 Codex 桌面客户端和本机任务事件。无需再启动另一个桌宠。 |
| 鼠标跟随、魔法、衣橱、好感、专注和小窝都能用。装好可选组件后，还可以离线聊天、听她说话。 | 智能体读文件时她翻书，改代码时敲键盘，等你确认时递出信封。关掉客户端后，她继续独立陪伴。 |

## 演示视频

点击下方动图打开完整 MP4。紫色背景是演示用的布景，实际桌宠周围透明。

| [日常与变身](docs/videos/daily.mp4) | [龙族魔法](docs/videos/magic.mp4) | [语聊与月光小窝](docs/videos/voice.mp4) |
| :---: | :---: | :---: |
| [![小白展开法阵换上长裙](docs/screenshots/daily.gif)](docs/videos/daily.mp4) | [![小白吐出紫色龙焰](docs/screenshots/magic.gif)](docs/videos/magic.mp4) | [![小白侧耳听你说话](docs/screenshots/voice.gif)](docs/videos/voice.mp4) |
| 55 秒 · 无声 | 37 秒 · 无声 | 35 秒 · 含中文语音 |

[分段介绍和视频下载](docs/演示.md) · [九种 Codex 工作动作](docs/videos/codex.gif)

## 联动 Codex

1. 运行小白，打开兼容的 Codex Windows 桌面客户端。右键系统托盘中的小白头像，确认「识别 Codex 新任务事件」已开启。
2. 在 Codex 里开始一次任务，比如让它阅读一份项目说明。小白会根据可识别的事件切换动作。想直接看效果，在托盘菜单中点「预览动作」。
3. 如果已经有名为「小白」或「GPT 娘」的兼容原生伙伴，程序会跟随它的位置和大小。没有匹配的原生伙伴时，可以保留独立窗口，仍能响应可识别的本机任务事件。
4. 双击小白打开聊天。「自动切换」会尝试使用 Codex 的模型，关掉 Codex 主窗口后改用本机模型。缺少本地组件时会使用简单问答。小白的聊天使用单独的临时会话，工作任务仍由 Codex 处理。

<details>
<summary>展开查看工作动作与小气泡</summary>

<p align="center"><img src="docs/videos/codex.gif" alt="思考、编写代码、执行命令、阅读文件、查找资料、排查错误、等待确认、任务完成和空闲打盹" width="545"></p>

悬停不会打断动作。把鼠标移到气泡上才会出现关闭按钮，点一下可以收起本次任务的气泡。工作动作来自事件分类，无法识别的命令可能只显示通用动作。客户端升级后，事件或窗口的格式变化可能影响联动。

</details>

## 开始使用

**[Windows 便携版](https://github.com/selfXing/Xiaobai-Companion/releases/tag/v1.0.1)**　完整解压 `Xiaobai-Companion-1.0.1-windows-x64.zip`，双击 `Xiaobai.exe`。一个 Windows 会话只运行一只小白。试用另一个版本前，请先从托盘退出已经运行的版本。

**[从源码构建](https://github.com/selfXing/Xiaobai-Companion/releases/download/v1.0.1/Xiaobai-Companion-1.0.1-source.zip)**　在包含 `build.cmd` 的目录打开 PowerShell，运行下面两行。构建使用 Windows 自带的 .NET Framework x64 编译器，不需要 NuGet、Visual Studio 或网络。

```powershell
.\build.cmd
.\dist\Xiaobai.exe
```

适用于 Windows 10/11 x64，建议使用已更新的 Windows 11 和 .NET Framework 4.8 或更高版本。程序无需管理员权限，默认关闭开机启动。便携程序未做代码签名，下载后可对照 [SHA-256 校验值](https://github.com/selfXing/Xiaobai-Companion/releases/download/v1.0.1/SHA256SUMS.txt) 检查文件。首次运行请留意屏幕右下角的白发头像。

> [!IMPORTANT]
> **第一次聊天前先选好模式。** 默认「自动切换」会尝试把普通聊天交给已打开的 Codex 主窗口对应的模型服务，可能消耗账号额度。只想在电脑上使用时，先点聊天窗底部的模式按钮，切换到「只用本机」或「简单模式」。不装模型也能玩桌宠、记约定和使用固定问答。

## 先试这几个动作

| 操作 | 小白的反应 |
| --- | --- |
| 拖到屏幕上方再放开 | 如果下方空间足够，她会张开小翅膀滑下来 |
| 右键 → 龙族魔法 | 试试紫焰龙息、龙鳞守护，或让她传送到别处 |
| 连续打字 | 她会跟着节奏积攒魔力。只估计输入节奏，不收集你敲的字 |
| 双击 → 聊天 | 输入「明天有面试」，核对她给出的日期，点「记住」可保存约定 |
| 右键 → 月光小窝 | 换摆件、回窝休息，或者让她研究水晶球 |
| 右键托盘头像 | 放慢待机节奏、暂停动画、调整互动频率或退出 |

<p align="center"><img src="docs/screenshots/tricks.gif" width="550" alt="摸摸头、喂草莓蛋糕和抽星愿签的动画"></p>

## 聊天和陪伴

| 能力 | 需要准备什么 |
| --- | --- |
| 透明桌宠、魔法、衣橱、好感、专注、简单问答 | 基础程序即可 |
| 思考、查文件、执行命令、等待确认等工作状态 | 兼容的 Codex 桌面客户端和可识别的本地事件。原生伙伴关联需匹配「小白」或「GPT 娘」 |
| 通过 Codex 聊天 | 已登录并打开兼容的 Codex Windows 桌面客户端。小白使用独立的临时对话 |
| 完全本机的生成式闲聊 | 可选的 Qwen2.5 0.5B 和 llama.cpp CPU 组件 |
| 中文朗读、唤醒和连续语聊 | 可选的 Kokoro 及离线识别组件。按住说话使用 Windows 简体中文语音识别 |

模型与运行库按需准备，基础程序不会自动下载。可先查看[组件来源、占用空间和安装命令](docs/第三方组件.md)。

<details>
<summary>查看技能、聊天、性格和小窝界面</summary>

下面的聊天窗口使用测试台词和可选的本机模型。展示图的底色仅用于演示，桌面上的角色背景透明。

<p align="center">
  <img src="docs/screenshots/skills.png" width="36%" alt="互动技能面板">
  <img src="docs/screenshots/chat.png" width="49%" alt="本地聊天与约定的确认按钮">
</p>
<p align="center">
  <img src="docs/screenshots/character.png" width="41%" alt="性格与陪伴设置">
  <img src="docs/screenshots/nest.png" width="41%" alt="月光小窝面板">
</p>

![月光小窝中的小白](docs/screenshots/moonlight.png)

</details>

## 隐私和本机数据

- **工作状态**　默认在本机识别 Codex 的新任务事件，可能读取工具名和部分命令文本来选择动作。右键托盘头像，取消「识别 Codex 新任务事件」即可停止读取会话文件。重启后保留选择。关联原生伙伴时仍会通过 Windows UI 自动化读取窗口状态。
- **聊天**　自动切换时，在线请求可包含本句、最多三轮在线问答及角色语气提示。小白不会把本机记忆清单或工作事件附在请求中。云端处理遵循你所用服务的规则。
- **语音**　默认关麦。连续语聊会在本机识别麦克风输入，只有选择允许云端回答的模式才可能发送识别文字。等待唤醒时麦克风仍开着，选择「结束语聊」可关麦。
- **存档**　位置、偏好和进度保存在 `%LOCALAPPDATA%\GPTNiangCompanion`。确认保存的记忆使用 Windows 当前账户保护。关闭聊天窗会清空小白自己的本次聊天。详见[隐私说明](docs/隐私说明.md)。

## 开发和授权

[贡献指南](CONTRIBUTING.md)介绍了源码结构、离线测试和打包方法。[安全反馈](SECURITY.md)说明了如何报告问题，以及哪些个人信息需要先删掉。

本项目由 [T7moris/GPT-Niang](https://github.com/T7moris/GPT-Niang) 的角色与桌面陪伴创意衍生，是独立开发的 Windows 版本，与 OpenAI 和上游维护者没有官方关联。**代码和一般文档使用 [MIT 许可](LICENSE)。角色、图片、图标、动画、演示视频和示例截图另有使用限制。** 分发时保留[素材声明及来源](NOTICE.md)，不要把美术单独打包或据此用于商业用途。

---

**English** · Xiaobai is a white dragon desktop pet for Windows. Run her standalone or link her to Codex to see agent activity through animations and speech bubbles. Local chat and Chinese speech are optional. Run `build.cmd` and open `dist\Xiaobai.exe`. The UI is in Simplified Chinese. Code is MIT licensed. Character artwork is excluded and has [separate terms](NOTICE.md).
