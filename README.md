# 俄罗斯方块 · C# 课程设计最终代码版

使用 C#、.NET 10 和 Windows Forms 实现 12×16 方块游戏。整合两版的短按修复、独立回放、练习模式、七袋随机、暂存及碰撞检测优化，并完成 **SQLite 多局历史成绩与排行榜**、**文件录制回放（暂停、倍速）**。

本次交付范围为代码、测试与运行说明。`docs/` 报告、旧验证数据及完成情况表保留原稿，不能作为本版测试数量或最终交付进度的依据。

## 直接运行

拿到 Windows x64 的自包含发布版后，双击 `Tetris.exe`。本版发布版包含 .NET 10 运行时，适用于 Windows 10/11 x64。刚克隆仓库的开发者可以按下一节从源码运行或生成发布版。

首次打开默认为经典模式。在准备界面或一局结束后，可以点击“切换到练习模式”或“切换到经典模式”。按 Enter 或点击“开始游戏”开局。最高分显示为十六进制，例如 100 分显示 `0x64`，并在同一栏位右侧给出十进制对照。

## 从源码构建

开发环境为 Windows 10/11 和 .NET 10 SDK，具体版本选择见 `global.json`。界面使用 Windows Forms，SQLite 使用 `Microsoft.Data.Sqlite 10.0.16` 及随包发布的原生 SQLite 引擎，无需另装数据库服务。测试使用 xUnit、Microsoft.NET.Test.Sdk 和 coverlet.collector，首次还原需要联网。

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
dotnet publish src/Tetris.WinForms/Tetris.WinForms.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -o artifacts/publish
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
| 打开回放文件 / 导出回放文件 | 从磁盘读取已完成的整局，或另存为可分享的文件 |
| 回放时 P / Space | 暂停或继续回放；按住不会反复切换 |
| 回放倍速下拉框 | 0.25×、0.5×、1×、2×、4×、8× |
| 从头播放 | 从初始种子和原模式重新播放当前回放 |
| 历史成绩 / 排行榜 | 模式筛选、得分排名或最近完成排序、分页、回放选中对局 |

方向键短按一次就生效，左右同时按住时停止横移。同一方向的两套按键允许同时使用。失焦、拖动调整窗口时自动暂停正在进行的游戏，回来后需要主动继续。未知按键被忽略，Alt+F4 等系统快捷键正常可用。

## 明确的规则

- 棋盘为 **12 列 × 16 行**，无额外隐藏行，七种标准形状。
- 每次消除 k 行增加 **100 × k** 分；软降、硬降均不额外加分。
- 分数和历史最高分显示为 `0x` 前缀的大写十六进制，等级、消行数用十进制；同时提供十进制对照栏位（主界面“十进制 / DEC”与排行榜“得分 DEC”列），存档仍保存十进制数值。
- 初始等级为 1，每累计消除 10 行升一级，最高 20 级；间隔 `max(80, 800 - 40 × (等级 - 1))` 毫秒。
- 下落失败后立即锁定；新方块生成位置被占用即游戏结束。
- 旋转失败会完整回滚。使用有限的左右/向上踢墙尝试，不宣称实现完整 SRS。
- 经典模式独立随机抽取方块，允许连续重复。
- 练习模式每次洗牌七种方块，每袋七种各出现一次。首次暂存从预览中取下一块，后续暂存与暂存区交换。换入方块从初始位置和朝向生成，位置被占用时结束本局。练习成绩不计入经典模式的历史最高分。
- 快照同时复制棋盘、计时、随机状态、剩余袋序列与暂存状态。
- 浅色描边为落点预览，不占用棋盘格。

## 文件录制与完整回放

每局正常结束后自动保存回放文件。记录包括文件版本、规则版本、唯一对局 ID、模式、随机种子、生效的操作序列、每个逻辑时间步、结束时间及终局校验值。经典和练习模式都支持，暂存和交换也会重现。游戏暂停期间的等待会跳过。

点击“回放上一局”，或在重启后点击“打开回放文件”，也可从排行榜选择一局回放。播放时支持暂停/继续、0.25–8 倍速、从头播放与退出。调整倍速只缩放回放时钟，原始逻辑步长不变。失焦或拖动窗口时自动暂停回放，需要主动继续。

回放在独立会话运行，不更新 XML 最高分、不新增排行榜记录；退出后恢复原游戏（进行中的游戏保持暂停）。导入文件在后台校验版本、范围、操作合法性及完整终局；文件损坏、缺失、锁定、权限不足时显示提示，原游戏仍可继续。导出使用同目录临时文件、刷盘后替换，失败保留原文件并清理临时文件。

单文件限制为64MB，单局最多记录100万个逻辑步骤（普通帧率下可录制数小时）；达到录制容量限制后游戏仍可继续，仍保存成绩，界面会提示本局无法生成回放。

## SQLite 历史成绩与排行榜

默认数据位置：

```text
%LOCALAPPDATA%/CourseTetris/
  highscore.xml                     经典模式最高分，保留原题要求的 XML
  history.db                        SQLite 多局成绩
  replays/<对局ID>.tetris.json        完整回放
```

每个正常结束的对局保存模式、分数、消行、等级、有效时长和 UTC 结束时间，界面按本地时间显示。主动重开或中途关闭的未完成对局不计入历史。排行榜默认只显示经典模式，可筛选练习或全部模式，按得分或最近完成排序，每页20条。分数同时显示十六进制（HEX）与十进制（DEC）两列，经典和练习最高分互不混用。

数据库按需创建，使用参数化 SQL、事务、约束和索引；每次操作独立连接，锁等待最多1秒。唯一对局 ID 防止重试、重启恢复、反复查看回放造成重复成绩。文件写入、查询和回放校验均在后台进行。

数据库损坏、占用、只读、目录无权限或不支持的版本不会导致游戏退出，也不会自动删除原数据库。失败对局留在当前程序的重试队列中；点击“重试成绩和回放保存”可补存全部失败项。若回放文件已成功保存，数据库故障修复后重启也可从回放恢复成绩。若磁盘和数据库均无法写入，退出前需先解除限制并重试，内存中尚未保存的数据无法跨进程保留。损坏数据库可先另行备份或重命名，再重试，由有效回放恢复历史。

可用独立目录演示异常，不影响真实数据：

```powershell
.\artifacts\publish\Tetris.exe --data-dir "$env:TEMP\TetrisFinalDemo"
```

`--data-dir` 指定整套数据目录，`--save-path` 可单独覆盖 XML 文件位置；只传 `--save-path` 时，扩展数据与 XML 放在同一目录。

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
  src/Tetris.Core/          状态、玩法、输入控制、回放、XML/SQLite 存储与归档接口
  src/Tetris.WinForms/      窗口、绘制、按键映射、后台保存协调
  tests/Tetris.Tests/       规则、输入、练习、回放文件、SQLite 与故障恢复的 xUnit 测试
  tools/Tetris.Benchmarks/  可重复的纯逻辑性能测量
  tools/Tetris.UiChecks/    程序内部的界面集成检查与离屏渲染
  tools/build_report.py     按原模板生成报告初稿（需模板、验证产物及 python-docx）
  docs/                    报告初稿、AI声明、协作验收说明、验证证据
  artifacts/               可重新生成的构建、覆盖率与渲染中间产物
```

核心库不引用 Windows Forms。`GameState.Clone()` 复制整局状态，`GameSession(GameState)` 再复制传入状态，外部快照不会修改正在运行的游戏。`IHighScoreStore` 抽象高分读写，便于模拟存档故障。

同学可以分别负责核心测试、界面人工验收、报告修改和真实开发日志；修改后先跑测试再合并。详见 `docs/协作与验收.md`。**报告是初稿**，成员姓名、学号、组名、贡献比需按实际补齐。小组仍需核对扩展评分细则，完成至少跨4天的12次真实提交、演示视频和现场答辩。

程序内部集成检查覆盖短按、窗口状态切换、暂存、文件回放、暂停倍速、排行榜筛选分页、归档故障重试及离屏渲染。物理键盘长按、系统缩放切换和长时间试玩请按验收表复核。
