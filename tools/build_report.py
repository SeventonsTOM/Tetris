"""从保留的课程模板生成报告初稿，仅替换正文包部件；不修改原模板。
依赖：python-docx附带的lxml、Pillow。先运行测试、UiChecks和Benchmarks生成证据。
"""
from pathlib import Path
from copy import deepcopy
from zipfile import ZipFile, ZIP_DEFLATED
import hashlib
import json
import re
from lxml import etree as E
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[1]
TEMPLATE = ROOT.parent / '课程设计报告模板.docx'
OUT = ROOT / 'docs/研究报告-第一版.docx'
EXPECTED_HASH = '8a0a98bc9e97dbf9bea7f72f8c989e9ab6f6fe990a6f930aeb6c4e1b17f4c882'
assert hashlib.sha256(TEMPLATE.read_bytes()).hexdigest() == EXPECTED_HASH, '模板已变化，请重新核对模板。'
W = 'http://schemas.openxmlformats.org/wordprocessingml/2006/main'
R = 'http://schemas.openxmlformats.org/officeDocument/2006/relationships'
PKG = 'http://schemas.openxmlformats.org/package/2006/relationships'
NS = {'w': W}
def w(tag): return '{' + W + '}' + tag
def elem(tag, **attrs):
    node = E.Element(w(tag))
    for k,v in attrs.items(): node.set(w(k), str(v))
    return node

metrics = json.loads((ROOT / 'artifacts/benchmark.json').read_text(encoding='utf-8-sig'))
coverage_files = sorted((ROOT / 'artifacts/TestResults').rglob('coverage.cobertura.xml'), key=lambda p:p.stat().st_mtime)
coverage = E.parse(str(coverage_files[-1])).getroot()
line_rate = float(coverage.get('line-rate')) * 100
branch_rate = float(coverage.get('branch-rate')) * 100

sections = [
[
('title', '一、项目简介'),
('h', '摘要'),
('p', '本项目面向C#课程设计，使用.NET 10与Windows Forms实现12列、16行的俄罗斯方块基础版本。程序支持七种方块的下落、移动、双向旋转、连续消行、等级加速、暂停和结束判定，分数采用十六进制显示，高分以XML保存。设计将游戏状态、规则、输入重复控制与窗口绘制分离，通过深复制保护运行状态，并对损坏、占用及不可写存档提供恢复提示。验证包含43个单元测试、五万次随机输入以及程序内部界面检查，记录了覆盖率和纯逻辑耗时。本报告如实说明AI参与、已经修复的问题和尚待人工验收的范围。本版不含扩展玩法，成员信息、跨日期开发记录和演示视频需小组继续补齐。'),
('h', '第一章 引言'),
('h', '1.1 项目背景与目标'),
('p', '俄罗斯方块的规则易于理解，但完整实现涉及离散网格、坐标变换、实时输入和状态转移。课程要求特别强调健壮性与实际理解，因此本版目标不仅是让方块落下，还要使每次移动、消行和文件访问都有明确边界，并能用独立测试说明规则正确。界面采用深色棋盘与分色方块，右侧集中显示分数、等级、消行数和下一块，下方提供操作提示与存档状态。'),
('h', '1.2 技术选择与范围'),
('p', '开发环境为Windows与.NET 10 SDK，运行界面采用Windows Forms，发布为Windows x64自包含程序。游戏运行仅依赖框架自带库，测试使用xUnit与coverlet。第一版专注必选功能，为同学协作提供可运行、可阅读和可验证的基础；双人、AI玩家、录制回放、可配置玩法与SQLite排行榜均未实现，不作为已完成得分项。'),
('h', '第二章 需求理解与假设'),
('h', '2.1 必须精确遵守的条件'),
('p', '棋盘固定为12列、16行，不沿用常见的10列棋盘，也不增加隐藏行。一次消除k行仅增加100×k分，软降和硬降不增加额外分数。内部以整数保存成绩，界面转换为带0x前缀的大写十六进制，例如十进制400显示0x190；等级和消行数保留十进制，便于阅读。XML只保存历史最高分，而非整盘进度，因此暂停状态不会跨程序重启恢复。'),
('h', '2.2 未指定规则的处理'),
('p', '需求没有规定具体速度曲线、锁定延迟、随机发牌和踢墙标准。本版初始等级1，每累计10行升级，上限20级，下落间隔为max(80,800−40×(等级−1))毫秒。下移受阻后立即锁定，新方块生成位置冲突即结束。随机抽取七种方块，允许重复；旋转尝试有限的水平和向上偏移，失败完整回滚，不宣称实现完整SRS。以上决定均写入README，避免演示时规则口径不一致。'),
('h', '2.3 评分与提交边界'),
('p', '评分中的可选功能占15分，本次按任务范围排除，因而不能声称已取得总分100分。报告初稿具备章节、代码、图示、量化数据和AI声明，但姓名、学号与贡献比必须由成员如实填写。至少四个日期、十二次Git提交需要真实协作积累，不能通过修改时间戳补造。演示视频和现场答辩也应在人工试玩、理解代码之后完成。'),
],
[
('title', '二、详细设计'),
('h', '第三章 设计与实现'),
('h', '3.1 模块划分与数据流'),
('p', '解决方案分为Core、WinForms、Tests和验证工具。Core负责GameState、GameSession、Piece、InputRepeater与XmlHighScoreStore，不引用窗口类型。WinForms负责按键映射、计时、绘制、按钮和后台存储协调。测试直接构造状态，无需启动窗口。IHighScoreStore只定义高分读写，窗口测试可使用内存实现模拟失败；它不是可配置新增玩法的扩展功能。图1概括一轮更新的数据流，任何候选操作都必须先通过碰撞检查。'),
('flow', ''),
('caption', '图1 基础游戏循环的数据流（方块操作失败时保留原状态）'),
('h', '3.2 状态与复制'),
('p', '棋盘使用16×12的二维字节数组，0表示空格，1至7表示方块类型。活动方块是包含类型、旋转、位置的值对象。GameState另存分数、消行数、状态、重力累计时间和随机状态。Clone复制二维数组及所有标量，GameSession构造时再复制传入状态，Snapshot也返回副本。这样修改快照不会影响原局，而且从同一状态复制出的两局，在相同操作下会获得一致的后续方块序列。只复制棋盘而遗漏随机数或计时，会使复制失去这种含义。'),
('code', 'board = (byte[,])source.board.Clone();\nRandomState = source.RandomState;\nGravityElapsed = source.GravityElapsed;'),
('h', '3.3 碰撞、旋转与消行'),
('p', 'Piece.Cells将形状的局部坐标旋转后平移到棋盘坐标，O块保持不变。Fits先判断四个单元是否越界，再访问数组判断占用，利用短路求值避免边界异常。旋转先构造候选块，依次尝试有限偏移，只在Fits成功后替换活动块。锁定后从底向上扫描，用read和write两个行指针压缩：满行跳过，非满行复制到write行，最后清空顶部。一次扫描即可消除相邻或不相邻的多行，不会因边移动边删除漏扫。'),
('code', 'if (full) { cleared++; continue; }\nstate.Score += 100L * cleared;'),
('p', '上述计分行展示常规范围内的规则；实际源码还对整数上限做饱和保护。测试分别构造一次消除1、2、3、4行的棋盘，并检查顶部清空和原有格子的相对位置。落点预览通过在临时值对象上反复尝试下移得到，不写入棋盘，也不增加得分。'),
('h', '3.4 游戏循环与输入'),
('p', '窗口使用Timer触发更新，并由Stopwatch计算实际经过时间；Timer适合窗口事件循环，但触发不等于精确帧率[1]。输入由按下集合去重，方向键长按采用独立延时和重复间隔，旋转及硬降每次按下只触发一次。左右同时按住抵消，同方向别名键释放一个时保留另一个。失焦或拖动窗口时清空按键并暂停，暂停恢复时重置重力计时；对异常长帧限幅，避免窗口卡顿后突然补落多格。', 1),
('h', '3.5 XML持久化与异常恢复'),
('p', '窗口线程是运行状态的唯一写入者，后台任务只接收一个分数数值并返回存储结果，不直接访问棋盘。这样无需让绘制和移动争用同一个锁。保存过程设置忙碌标记，避免同一窗口同时提交多个写入；若保存期间产生更高分，任务完成后的状态刷新会再次检查并补存。退出时先暂停并等待已有任务，再保存最新值。这个约束减少了竞态，但不保证不同程序进程同时写同一文件时有严格事务隔离，课堂演示应只开一个使用同一路径的实例。'),
('p', '高分默认保存在当前用户的本地应用数据目录，程序目录即使不可写也不影响正常使用。后台任务先序列化到同目录临时文件并刷盘，再替换有效主文件并保留备份；File.Replace提供替换与备份操作[2]。读档限制长度、版本和非负分数，明确禁止DTD并关闭外部解析[3]。主档损坏时尝试备份，失败则以零分继续；锁定或权限异常显示可重试提示，内存最高分不清除。界面不等待磁盘操作，不把一次写入失败升级为整个游戏退出。', 2, 3),
],
[
('title', '三、系统实现'),
('h', '第四章 分析'),
('h', '4.1 实现效果与验证范围'),
('p', '图2为本程序通过DrawToBitmap得到的运行状态离屏渲染，显示活动块、已落定方块、落点预览和右侧信息区。程序内部界面检查验证了开始、暂停、恢复、长按去重、失焦暂停、缩放、存档错误按钮和异步关闭。外部桌面交互检查被物理Esc中止，因此这些结果不能代替实际键盘输入、多显示器切换和长时间试玩；人工验收表已单独列出。'),
('screen', ''),
('caption', '图2 程序内部界面检查产生的离屏渲染，非人工试玩截图'),
('h', '4.2 自动测试与量化数据'),
('p', f'使用dotnet test执行xUnit测试[4]，最终43个用例全部通过、零跳过，覆盖碰撞、七种方块四次旋转、踢墙回滚、1至4行计分、压缩、加速、暂停、结束和深复制。固定种子的五万次随机操作持续检查棋盘范围、单元值和活动块合法性。覆盖率采集针对Tetris.Core，行覆盖率{line_rate:.2f}%，分支覆盖率{branch_rate:.2f}%；不包含WinForms，也不能说明所有真实用户行为已被覆盖。原始TRX与Cobertura文件随工程提供。', 4),
('p', f'性能测量使用Release构建，.NET 10.0.12，固定种子42，预热2000次后采样50000次。每次包含一次Apply、Advance(16ms)和Snapshot，结束时含重开成本。均值{metrics["meanMicroseconds"]:.3f}微秒，P95为{metrics["p95Microseconds"]:.1f}微秒，最大{metrics["maxMicroseconds"]:.1f}微秒。测量不含绘图和文件IO，不能将均值解释为界面帧率或硬件无关指标；系统负载、GC和计时精度会影响重复结果。工具保留原始JSON及重测命令，便于同学在各自设备上比较。'),
('h', '4.3 异常场景与恢复效果'),
('p', '存储测试覆盖缺失目录、非XML、负分、未知版本、整数溢出、DTD、超大文件、备份恢复、独占锁、只读文件及拒绝创建文件的目录。权限测试仅操作随机临时目录，并在finally移除自己添加的规则。故障期间Save返回结果和提示，不抛到窗口；解除锁定或权限后重新保存成功。若用户在权限未恢复时退出，尚未持久化的内存高分仍会丢失，报告明确保留这一限制，不把失败提示等同于已经保存。'),
('h', '第五章 开发过程与反思'),
('h', '5.1 测试发现的问题'),
('p', '第一轮测试为39通过、4失败。AI初稿将大部分文件异常放入过滤条件，却漏掉InvalidDataException；负分、版本和超大文件测试因此直接抛错。根据堆栈定位到统一读取校验函数后补全类型，回归通过。另外，只读目录测试保存了一份原ACL后直接恢复，但该方式未实际移除本次拒绝规则，导致恢复后的写入仍失败；改为finally移除具体规则，确认失败和恢复两个阶段都能验证。'),
('h', '5.2 界面设计的修正'),
('p', '初稿按设计像素缩放整张画布，却使用Point字体，在高DPI环境中又放大一次，标题与副标题重叠。离屏图片使问题可复现；改用Pixel字体并按96/72换算后，检查最小、默认和较大尺寸。界面检查工具还曾因引用项目与自身生成的ApplicationConfiguration同名而编译失败，改为显式初始化测试工具。以上均属于AI输出需要人工或测试证据纠正的实例，不能仅凭代码看似完整就宣称满足需求。'),
('h', '5.3 协作与技术认识'),
('p', '规则测试还应检查棋盘和前后状态；故障测试还应验证成绩未降低、重试后可读。界面检查使用窗口类创建自己的离屏实例，不向当前窗口注入输入；它不能证明真实长按消息正确，必须结合人工观察。'),
('p', '本次首版发生在同一天，不能把实现步骤冒充至少四天的Git历史。小组后续应分别复核算法、执行物理输入验收、补报告和录视频，每次真实修改都记录原因与测试。技术上，逻辑分离让故障可通过构造状态复现；状态复制应覆盖未来行为，异常恢复应验证解除故障后的再次成功；覆盖率只说明执行路径，仍需有意义的断言。这些经验比增加未经验证的界面选项更能支撑现场答辩。'),
],
[
('title', '四、总结'),
('h', '第六章 结论'),
('h', '6.1 当前成果'),
('p', '本版完成基础俄罗斯方块所需玩法、XML高分、逻辑与绘制分离、状态复制和异常处理，并提供自动测试、界面渲染检查、量化性能工具与自包含发布程序。工程可直接交由同学阅读和继续开发。设计将可预期的输入与文件问题限制在对应模块，避免因单次错误破坏整局状态。报告与README明确了原题未指定规则的处理方式，使实现、测试和演示采用同一标准。'),
('h', '6.2 不足与下一步'),
('p', '第一版尚不含任何可选扩展，不存在网络重连、AI评估或数据库异常的完成声明。小组仍需填写真实成员信息和不完全相同的贡献比例，完成至少四个日期的十二次Git提交、两至三分钟含异常场景的视频和人工验收。未来可在掌握当前算法后选择一项扩展，先制定可验证的完成条件，再实现并更新报告。课程组织上建议在最终答辩前安排一次短的异常测试互查，帮助各组发现只在理想路径上可用的问题。'),
('h', '参考文献（访问日期：2026-12-08）'),
('p', '[1] Microsoft Learn. Timer Class (Windows Forms). https://learn.microsoft.com/en-us/dotnet/api/system.windows.forms.timer?view=windowsdesktop-10.0'),
('p', '[2] Microsoft Learn. File.Replace Method. https://learn.microsoft.com/en-us/dotnet/api/system.io.file.replace?view=net-10.0'),
('p', '[3] Microsoft Learn. XmlReaderSettings.DtdProcessing Property. https://learn.microsoft.com/en-us/dotnet/api/system.xml.xmlreadersettings.dtdprocessing?view=net-10.0'),
('p', '[4] Microsoft Learn. Unit testing C# with dotnet test and xUnit. https://learn.microsoft.com/en-us/dotnet/core/testing/unit-testing-csharp-with-xunit'),
('h', '附录：《AI使用声明》'),
('p', '本项目使用OpenAI Codex辅助需求分析、C#代码、测试、异常定位和本报告初稿。AI参与了本版大部分初稿工作，不声明为完全手写。已修改的偏差包括XML异常类型遗漏、只读目录测试恢复失效、高DPI重复放大及测试工具初始化冲突，均在第五章说明。成员应在实际运行、理解和修改后补充自己的贡献及使用的其他工具，对最终提交和答辩负责。姓名、学号、组名与贡献比暂留待填写，不代替真实分工。'),
]
]

with ZipFile(TEMPLATE) as z:
    source = {n:z.read(n) for n in z.namelist()}
document = E.fromstring(source['word/document.xml'])
table = document.find('.//w:body/w:tbl', NS)
rows = table.findall('w:tr',NS)
pattern = rows[8].find('w:tc/w:p',NS)

def paragraph(text, role='p'):
    p = deepcopy(pattern)
    for child in list(p):
        if child.tag != w('pPr'): p.remove(child)
    pp = p.find(w('pPr'))
    if pp is None: pp=elem('pPr');p.insert(0,pp)
    for tag in ['numPr','ind','spacing','jc','rPr','keepNext','pageBreakBefore']:
        for old in pp.findall(w(tag)): pp.remove(old)
    pp.append(elem('spacing', line=240, lineRule='auto', before=0, after=80))
    # 大段正文位于模板的大单元格内，Word会把keepNext传播到表格行，造成整页留白。
    pp.append(elem('keepNext', val=0))
    pp.append(elem('widowControl', val=1))
    if role=='p': pp.append(elem('ind', firstLine=480))
    if role=='caption': pp.append(elem('jc',val='center'))
    r = elem('r');rp=elem('rPr')
    rp.append(elem('rFonts', ascii='Times New Roman', hAnsi='Times New Roman', eastAsia='宋体', cs='Times New Roman'))
    rp.append(elem('sz',val=20 if role in ('caption','code') else 24))
    if role in ('h','title'):rp.append(elem('b'))
    r.append(rp)
    for i,line in enumerate(text.split('\n')):
        if i:r.append(elem('br'))
        t=elem('t');t.set('{http://www.w3.org/XML/1998/namespace}space','preserve');t.text=line;r.append(t)
    p.append(r)
    return p

def replace_cell(cell, text):
    paragraphs = cell.findall(w('p'))
    first = paragraphs[0]
    for p in paragraphs[1:]:cell.remove(p)
    # 保留已有段落与直接字体设置，仅替换文字；空槽从邻近模板段落复制格式。
    runs=first.findall(w('r'))
    if runs:
        for r in runs:
            for child in list(r):
                if child.tag != w('rPr'):r.remove(child)
        t=elem('t');t.text=text;runs[0].append(t)
    else:
        clone=paragraph(text)
        first.append(deepcopy(clone.find(w('r'))))

replace_cell(rows[1].findall(w('tc'))[1], '俄罗斯方块基础版（.NET 10）')
replace_cell(rows[2].findall(w('tc'))[1], '组名及成员待填写；初稿日期：2026年12月8日')
for row in rows[4:8]:
    for cell in row.findall(w('tc')):replace_cell(cell,'待填写')

assets = ROOT / 'docs/images';assets.mkdir(parents=True,exist_ok=True)
flow = Image.new('RGB',(1400,180),'white'); draw=ImageDraw.Draw(flow)
font=ImageFont.truetype('C:/Windows/Fonts/simsun.ttc',30)
labels=['输入去重','碰撞与旋转','下落判定','锁定并消行','计分与生成','快照与重绘']
for i,label in enumerate(labels):
    x=8+i*233
    draw.rectangle((x,35,x+206,135),fill='#eef4f9',outline='#42566d',width=2)
    draw.text((x+103,85),label,font=font,fill='#17283a',anchor='mm')
    if i<5:
        draw.line((x+208,85,x+230,85),fill='#42566d',width=3)
        draw.polygon([(x+230,85),(x+223,80),(x+223,90)],fill='#42566d')
flow.save(assets/'flow.png')
(assets/'running.png').write_bytes((ROOT/'artifacts/ui-checks/running.png').read_bytes())

rels = E.fromstring(source['word/_rels/document.xml.rels'])
for rid,target,typ in [('rIdCourseFlow','media/course-flow.png','image'),('rIdCourseScreen','media/course-screen.png','image'),('rIdCourseNotes','footnotes.xml','footnotes')]:
    E.SubElement(rels,'{'+PKG+'}Relationship',Id=rid,Type=R+'/'+typ,Target=target)

def picture(path,rid,index):
    image=Image.open(path); width=5.4*914400;height=width*image.height/image.width
    p=paragraph('', 'caption')
    for run in p.findall(w('r')):p.remove(run)
    drawing=E.fromstring(f'''<w:r xmlns:w="{W}" xmlns:r="{R}" xmlns:wp="http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:pic="http://schemas.openxmlformats.org/drawingml/2006/picture"><w:drawing><wp:inline><wp:extent cx="{int(width)}" cy="{int(height)}"/><wp:docPr id="{index}" name="Course figure {index}" descr="{path.stem}"/><a:graphic><a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/picture"><pic:pic><pic:nvPicPr><pic:cNvPr id="{index}" name="{path.name}"/><pic:cNvPicPr/></pic:nvPicPr><pic:blipFill><a:blip r:embed="{rid}"/><a:stretch><a:fillRect/></a:stretch></pic:blipFill><pic:spPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="{int(width)}" cy="{int(height)}"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom></pic:spPr></pic:pic></a:graphicData></a:graphic></wp:inline></w:drawing></w:r>''')
    p.append(drawing);return p

for row,blocks in zip(rows[8:12],sections):
    trp=row.find(w('trPr'))
    if trp is not None:
        for h in trp.findall(w('trHeight')):trp.remove(h)
        trp.append(elem('cantSplit', val=0))
    cell=row.find(w('tc'))
    for child in list(cell):
        if child.tag != w('tcPr'):cell.remove(child)
    for role,text,*notes in blocks:
        if role=='screen': p=picture(assets/'running.png','rIdCourseScreen',2)
        elif role=='flow': p=picture(assets/'flow.png','rIdCourseFlow',1)
        else:
            p=paragraph(text,role)
            for note in notes:
                r=elem('r');rp=elem('rPr');rp.append(elem('vertAlign',val='superscript'));r.append(rp);r.append(elem('footnoteReference',id=note));p.append(r)
        cell.append(p)

# 原生Word脚注，包含可核查的标题链接；不依赖Word自动识别裸链接。
notes=E.Element(w('footnotes'),nsmap={'w':W,'r':R})
for ident,kind in [(-1,'separator'),(0,'continuationSeparator')]:
    f=elem('footnote',id=ident,type=kind);p=elem('p');r=elem('r');r.append(elem(kind));p.append(r);f.append(p);notes.append(f)
note_rels=E.Element('{'+PKG+'}Relationships',nsmap={None:PKG})
references=[
('Microsoft Learn, “Timer Class (Windows Forms),” 访问于2026年12月8日。','https://learn.microsoft.com/en-us/dotnet/api/system.windows.forms.timer?view=windowsdesktop-10.0'),
('Microsoft Learn, “File.Replace Method,” 访问于2026年12月8日。','https://learn.microsoft.com/en-us/dotnet/api/system.io.file.replace?view=net-10.0'),
('Microsoft Learn, “XmlReaderSettings.DtdProcessing Property,” 访问于2026年12月8日。','https://learn.microsoft.com/en-us/dotnet/api/system.xml.xmlreadersettings.dtdprocessing?view=net-10.0'),
('Microsoft Learn, “Unit testing C# with dotnet test and xUnit,” 访问于2026年12月8日。','https://learn.microsoft.com/en-us/dotnet/core/testing/unit-testing-csharp-with-xunit')]
for i,(title,url) in enumerate(references,1):
    f=elem('footnote',id=i);p=paragraph('','caption');p.find(w('pPr')).find(w('jc')).set(w('val'),'left')
    r=p.find(w('r'));r.append(elem('footnoteRef'))
    link=elem('hyperlink');link.set('{'+R+'}id',f'rId{i}')
    r=elem('r');rp=elem('rPr');rp.append(elem('rFonts',ascii='Times New Roman',hAnsi='Times New Roman',eastAsia='宋体'));rp.append(elem('sz',val=18));r.append(rp);t=elem('t');t.text=' '+title;r.append(t);link.append(r);p.append(link);f.append(p);notes.append(f)
    E.SubElement(note_rels,'{'+PKG+'}Relationship',Id=f'rId{i}',Type=R+'/hyperlink',Target=url,TargetMode='External')

types=E.fromstring(source['[Content_Types].xml']);ct='{http://schemas.openxmlformats.org/package/2006/content-types}'
if not any(x.get('Extension')=='png' for x in types):E.SubElement(types,ct+'Default',Extension='png',ContentType='image/png')
E.SubElement(types,ct+'Override',PartName='/word/footnotes.xml',ContentType='application/vnd.openxmlformats-officedocument.wordprocessingml.footnotes+xml')
def xml_bytes(node):return E.tostring(node,xml_declaration=True,encoding='UTF-8',standalone=True)
patched={
    'word/document.xml':xml_bytes(document),'word/_rels/document.xml.rels':xml_bytes(rels),
    '[Content_Types].xml':xml_bytes(types),'word/footnotes.xml':xml_bytes(notes),
    'word/_rels/footnotes.xml.rels':xml_bytes(note_rels),
    'word/media/course-flow.png':(assets/'flow.png').read_bytes(),
    'word/media/course-screen.png':(assets/'running.png').read_bytes()}
OUT.parent.mkdir(parents=True,exist_ok=True)
with ZipFile(OUT,'w',ZIP_DEFLATED) as z:
    for name,data in source.items():z.writestr(name,patched.get(name,data))
    for name,data in patched.items():
        if name not in source:z.writestr(name,data)
with ZipFile(OUT) as z:
    assert all(z.read(n)==v for n,v in source.items() if n not in patched), '不应改写保留部件'
body_text=''.join(text for blocks in sections for role,text,*_ in blocks if role=='p' and not text.startswith('['))
summary={'templateSha256':EXPECTED_HASH,'bodyChineseCharactersIncludingAbstract':len(re.findall('[\u4e00-\u9fff]',body_text)),
         'output':str(OUT),'preserveOnlyPartsIdentical':True,'nativeFootnotes':4}
(ROOT/'artifacts/report-build.json').write_text(json.dumps(summary,ensure_ascii=False,indent=2),encoding='utf-8')
print(json.dumps(summary,ensure_ascii=False,indent=2))
