# 俄罗斯方块 · C# 课程设计

使用 C# 和 Windows Forms 实现 12×16 方块游戏，支持经典模式、练习模式、XML 高分和上一局回放。

## 直接运行

拿到 Windows x64 的自包含发布版后，双击 `Tetris.exe`。本版发布版包含 .NET 10 运行时，适用于 Windows 10/11 x64。刚克隆仓库的开发者可以按下一节从源码运行或生成发布版。

首次打开默认为经典模式。在准备界面或一局结束后，可以点击“切换到练习模式”或“切换到经典模式”。按 Enter 或点击“开始游戏”开局。最高分显示为十六进制，例如 100 分显示 `0x64`。

## 从源码构建

开发环境为 Windows 10/11 和 .NET 10 SDK，具体版本选择见 `global.json`。界面使用 Windows Forms。游戏运行不依赖第三方包，测试项目使用 xUnit、Microsoft.NET.Test.Sdk 和 coverlet.collector，首次还原测试包需要联网。

在本文件所在目录运行：

```powershell
dotnet restore Tetris.sln
dotnet build Tetris.sln -c Release
dotnet run --project src/Tetris.WinForms -c Release
```

测试与发布：

```powershell
dotnet test Tetris.sln -c Release --logger "trx;LogFileName=tests.trx" --results-directory artifacts/TestResults --collect:"XPlat Code Coverage"
dotnet run --project tools/Tetris.UiChecks -c Release -- artifacts/ui-checks
dotnet run --project tools/Tetris.Benchmarks -c Release
dotnet publish src/Tetris.WinForms/Tetris.WinForms.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -o artifacts/publish
```

最后一条命令生成 `artifacts/publish/Tetris.exe`，可以作为课程交付的 Windows 可执行文件。重新发布前先退出正在运行的旧版本。

也可以用 Visual Studio 2026（含 .NET 桌面开发工作负载）打开 `Tetris.sln`，启动项目选 `Tetris.WinForms`。

## 操作

| 按键 | 功能 |
| --- | --- |
| Enter | 准备界面开始；结束后开始新一局 |
| ← / A、→ / D | 左移、右移；支持长按 |
| ↓ / S | 加速下落；支持长按 |
| ↑ / X、Z | 顺时针、逆时针旋转；每次按下旋转一次 |
| Space | 直接落地；每次按下生效一次 |
| C | 练习模式中暂存或换回方块；每个方块落地前可操作一次 |
| P / Esc | 暂停、继续 |
| R | 重新开始；进行中的一局会询问是否放弃 |
| 回放上一局 / Esc | 游戏结束后点击按钮回放，按 Esc 或点击退出回放返回结算 |

方向键短按一次就生效，左右同时按住时停止横移。同一方向的两套按键允许同时使用。失焦、拖动调整窗口时自动暂停正在进行的游戏，回来后需要主动继续。未知按键被忽略，Alt+F4 等系统快捷键正常可用。

## 明确的规则

- 棋盘为 **12 列 × 16 行**，无额外隐藏行，七种标准形状。
- 每次消除 k 行增加 **100 × k** 分；软降、硬降均不额外加分。
- 分数和历史最高分显示为 `0x` 前缀的大写十六进制，等级、消行数用十进制。
- 初始等级为 1，每累计消除 10 行升一级，最高 20 级；间隔 `max(80, 800 - 40 × (等级 - 1))` 毫秒。
- 下落失败后立即锁定；新方块生成位置被占用即游戏结束。
- 旋转失败会完整回滚。使用有限的左右/向上踢墙尝试，不宣称实现完整 SRS。
- 经典模式独立随机抽取方块，允许连续重复。
- 练习模式每次洗牌七种方块，每袋七种各出现一次。首次暂存从预览中取下一块，后续暂存与暂存区交换。换入方块从初始位置和朝向生成，位置被占用时结束本局。练习成绩不计入经典模式的历史最高分。
- 快照同时复制棋盘、计时、随机状态、剩余袋序列与暂存状态。
- 浅色描边为落点预览，不占用棋盘格。

## 回放上一局

游戏结束后点击「回放上一局」，程序使用当局的模式、随机种子、操作和有效游戏时间重建棋盘，练习模式的暂存和交换也会重现。暂停期间的等待会跳过。播放期间可以随时退出，播完会停在最终棋盘。回放在独立会话中运行，使用当前程序内存保存最近完成的一局，退出程序后这段记录会清除。

## XML 存档及异常恢复

默认存档：`%LOCALAPPDATA%\CourseTetris\highscore.xml`，备份为同目录的 `highscore.xml.bak`。不向程序安装目录写入，便于从只读目录运行。第一次没有存档时从 0 开始，获得高分后写入；保存的是数值，显示时才转十六进制。

```xml
<HighScore>
  <Version>1</Version>
  <Score>400</Score>
</HighScore>
```

获得新高分后后台保存；关闭前等待当前写入并补存最新成绩。先写同目录临时文件、刷盘，再替换目标；有效旧存档保留为备份。主文件损坏时尝试备份，均不可用则以 0 开始并显示提示。本局高分仍保留在内存中，解除占用或权限限制后点击“重试保存”。退出程序前仍未恢复写入能力时，本局未保存成绩无法跨重启保留。

可指定独立的测试路径，不影响真实成绩：

```powershell
.\artifacts\publish\Tetris.exe --save-path "$env:TEMP\CourseTetrisDemo\highscore.xml"
```

路径必须指向 XML **文件**；不支持的启动参数会显示说明后正常退出。文件缺失、损坏、非法数值、超大 XML、DTD、被占用、目录不可写均有自动测试。

## 结构与协作入口

```text
俄罗斯方块/
  Tetris.sln
  src/Tetris.Core/          状态、玩法、输入重复控制、XML 存储
  src/Tetris.WinForms/      窗口、绘制、按键映射、后台保存协调
  tests/Tetris.Tests/       规则、输入、练习模式、回放和存档的 xUnit 测试
  tools/Tetris.Benchmarks/  可重复的纯逻辑性能测量
  tools/Tetris.UiChecks/    程序内部的界面集成检查与离屏渲染
  tools/build_report.py     按原模板生成报告初稿（需模板、验证产物及 python-docx）
  docs/                    报告初稿、AI声明、协作验收说明、验证证据
  artifacts/               可重新生成的构建、覆盖率与渲染中间产物
```

核心库不引用 Windows Forms。`GameState.Clone()` 复制整局状态，`GameSession(GameState)` 再复制传入状态，外部快照不会修改正在运行的游戏。`IHighScoreStore` 抽象高分读写，便于模拟存档故障。

同学可以分别负责核心测试、界面人工验收、报告修改和真实开发日志；修改后先跑测试再合并。详见 `docs/协作与验收.md`。**报告是初稿**，成员姓名、学号、组名、贡献比需按实际补齐。小组仍需核对扩展评分细则，完成至少跨4天的12次真实提交、演示视频和现场答辩。

程序内部集成检查覆盖短按、窗口状态切换、暂存和回放。物理键盘长按、系统缩放切换和长时间试玩请按验收表复核。
