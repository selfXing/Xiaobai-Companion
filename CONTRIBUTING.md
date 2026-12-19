# 参与开发

小白使用 Windows Forms、GDI+ 和 Windows 原生窗口接口。为兼容 Windows 自带的 .NET Framework C# 编译器，请使用 C# 5 兼容语法。用 `build.cmd` 构建，常规检查运行 `.\tools\test.ps1`。不需要下载模型即可给桌面互动、动画或文档提交修改。

## 从哪里读起

| 入口 | 作用 |
| --- | --- |
| `src/Studio.cs`、`Residence.cs` | 程序入口、托盘、原生伙伴定位、独立窗口和设置 |
| `src/Activity.cs`、`Work.cs`、`PetMask.cs` | 工作事件、状态气泡和原生窗口显示区域的恢复 |
| `src/Gesture.cs`、`Play.cs`、`Magic.cs`、`Arcana.cs` | 鼠标交互、技能、特效、能量消耗 |
| `src/Daily.cs`、`Wardrobe.cs`、`Nest*.cs` | 日常动作、衣橱、月光小窝 |
| `src/Chat.cs`、`ChatRoute.cs`、`CodexTalk.cs`、`LocalBrain.cs` | 聊天界面、模型路由、临时在线对话、离线推理与存档 |
| `src/Heart*.cs`、`Dialogue.cs` | 性格、约定、记忆和本机口令 |
| `src/Voice*.cs`、`HearingLink.cs`、`src/helpers` | 朗读和语音识别的父子进程，语音数据校验 |
| `assets`、`tools/compiler.rsp` | 透明图集、图标和编译时资源逻辑名称 |
| `tests`、`examples` | [隔离测试与演示](docs/测试说明.md) |

## 提交修改

1. 请把一个改动和验证它的测试放在一起。新增可选组件时，同步更新锁定的版本、哈希、许可和安装说明。
2. 说明验证过的 Windows 版本、缩放比例与是否安装模型。界面问题欢迎附合成的示例截图。
3. 保留「只用本机」的发送边界、语音显式开启、任务识别开关，以及异常退出后原生伙伴的显示恢复。
4. 不提交个人聊天、账号文件、语音录音、模型权重、生成的可执行文件和整个本机存档目录。素材修改请附来源并遵循 [NOTICE.md](NOTICE.md)。

## 维护者本地打包

确认修改已提交到本地 Git，工作区干净，检查 `src/AssemblyInfo.cs` 中的版本号。从仓库根目录运行 `.\tools\package.ps1`。脚本从当前提交导出源码，在新的临时目录重建并运行基础测试，生成带顶层目录的源码 ZIP、Windows x64 便携 ZIP 和 `SHA256SUMS.txt`。输出位于 `release` 下的新目录。脚本不建立远程连接。

发布前检查变更列表与包内文件，特别是截图、隐私默认值和第三方声明。Windows 包未做代码签名。哈希可用于传输校验，不能证明发布者身份。
