# PokéFinder 功能核对表

对照 [HaKu76/PokeFinder_CHN 98e82116](https://github.com/HaKu76/PokeFinder_CHN/tree/98e82116b93ea7be5c77d45fcceef230e4cf8033) 的 Form、Model、共用控件、中文翻译和 Core。范围为三至五代及 NGC。下表记录源码差异，不能代替实机或模拟器验收。表中缺项均保留，未获确认的独立工具暂缓开发。

## 已确认取舍

- 偏移值只由自动化管理。初始帧、最大帧数和 Delay 仍属于计算器。
- 复用存档管理。右键已关联 ROM 的普通存档，选「存档信息管理」。GBA 打开对应定点乱数并读取存档，NDS 打开检索设置。TID/SID 按存档文件名和游戏代码隔离，主机参数仍按代码保存。没有写回游戏存档。未关联 ROM 和 GC 记忆卡尚无此入口。
- 结果表右键支持 TXT 和 CSV。导出当前结果的可见列，按表内列顺序排列。
- 不做 Spinda Painter 和 Researcher。Dolphin 可直接读取时不另做 GameCube Seed Finder。

## 共用控件与结果表

| PF 位置 | 已有 | 仍需补齐或核对 |
| --- | --- | --- |
| Filter、IVFilter | 六项个体值范围、性格、异色、觉醒力量、性别、特性。通用表的特性按 1、2 等栏位选择 | 野生独立 Slot 多选和等级范围、显示能力值、IV Calculator、取消筛选。个别专用工具未共用全部条件 |
| TabWidget | 部分页面可带入生成器，保留两种模式的结果 | 逐页区分 Transfer Filters 和 Transfer Settings |
| TableView、Model | TXT、CSV、部分页面可由 PID 检索 TID/SID | 按具体 Model 补 Characteristic、Chatot、Needle、能力值、遗传来源等。现有列随页面不同 |
| Advance Finder、IVToPID、遇敌查找 | 有遇敌查找和部分 PID 联动 | 独立 IVToPID、Advance Finder 及对应右键，核对各版本遇敌表和条件 |
| Profile | 存档联动与 NDS 主机参数 | 多套硬件切换、GC 记忆卡联动、五代 ProfileCalibrator5 尚未等价 |

## 三代与 NGC

| PF 页面 | 当前覆盖 | 仍需补齐或核对 |
| --- | --- | --- |
| Static3 | 生成、检索、性别、按特性名筛选 | Seed to Time 右键、显示能力值和全部模板逐项验证 |
| Wild3 | 生成、检索、队首、丑丑鱼钓点 | Item 当前固定 None，独立 Slot、等级、Seed to Time |
| Eggs3 | 绿宝石与其他版本的生蛋及领取 | 对照双亲、遗传、各生成方式。PF 此页分游戏流程，不能按缺少独立检索器判错 |
| IDs3 | 分游戏的 TID/SID 流程 | 逐版本核对 PID 联动和 Seed 反查 |
| GameCube、PokeSpot | 普通、暗影、Channel 生成及检索，PokeSpot 双帧生成 | PokeSpot 性别实测、结果列及右键逐项验证 |
| JirachiAdvancer | Channel 结果右键「基拉祈帧数查询」，带入目标 Seed | 起始 Seed 需来自 Pokémon Channel。只规划操作，未自动执行 |
| PIDToIV、SeedToTime3 | 有局部计算和 RTC 联动 | 独立入口和结果联动待核对 |

## 四代

| PF 页面 | 当前覆盖 | 仍需补齐或核对 |
| --- | --- | --- |
| Static4、Wild4 | 生成、检索、Delay、Seed to Time | Advance Finder。野生还缺双插槽、宝可追踪、广播、替换和狩猎地带区块等条件 |
| Eggs4 | 生成、生蛋与领取参数 | 独立检索、Pokétch、Advance Finder、结果带入 Seed to Time |
| IDs4、SeedToTime4 | TID/SID 规划、时间换算 | 对照 Seed Finder、Roamer Map、Search Calls、Search Coin Flips |
| ChainedSID | 钻石、珍珠、白金野生生成器顶部「连锁异色查询SID」。同一 TID 多条记录逐条推算，清空后可换 TID | 一组候选对应八个 SID，不能据此确定最低三位。暂未接入自动采集 |
| Event4 | 未找到等价独立页 | 生成、检索、右键及结果列 |

## 五代

| PF 页面 | 当前覆盖 | 仍需补齐或核对 |
| --- | --- | --- |
| Static5 | 生成、按日期和启动按键检索、先选 PID | Pass Power、Advance Finder、Adjacent Seeds 及缓存适用范围 |
| Wild5 | 生成、季节、大量出现 | 按日期检索、Pass Power、Advance Finder、Adjacent Seeds |
| Eggs5 | 生成 | 独立检索、Advance Finder 及版本条件 |
| IDs5 | 初始 Seed、PID 联动、启动计划 | 独立 Seed Finder 和检索字段逐项复核 |
| DreamRadar | 黑 2／白 2 野生页的「AR搜寻器乱数」，按传送顺序填 Slot 和徽章，生成最后一只 | 日期检索、完整筛选和自动化 |
| HiddenGrotto | 同一入口区的「隐藏洞穴」，仅列有效刷新，双击宝可梦生成个体值，可选同步 | 独立选 Group 和 Slot、道具名称、日期检索、完整筛选、Adjacent Seeds、Advance Finder 和自动化 |
| Event5、Phenomenon | 未找到等价独立页 | 核对适用场景后接入 |
| IVCacheFinder、SHA1CacheFinder | 有部分五代缓存导入 | 独立构建工具、复用范围和缓存命中提示 |

PF 的 Gen8 工具不在当前三至五代验收范围。此核对不代表已覆盖 3DSRNGTool。

## 回归

运行 `python tests/pf_terms.py`、`python tests/cube_search.py` 和 `python tests/pf_tools.py`。最后一项读取 work/pf-latest/Test 的参考数据。Windows PowerShell 以 STA 运行 tests/result-export.ps1、tests/save-manager.ps1、tests/calculator-layout.ps1，布局再加 -English 复测。布局计数只覆盖测试脚本枚举的页面和模式。
