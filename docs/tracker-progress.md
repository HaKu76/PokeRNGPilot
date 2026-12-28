# 战斗面板剩余工作验收

从 7a76bee 后开始单独计数。拆分时原清单已勾选 47/53 项，这里只拆当时余下的六项，原清单仍负责记录完整范围和上游差异。每个编号等权，百分比表示验收项通过率，不估算工时。

逐屏项需对照上游，核对中英文、窄窗口、导航及返回。读取项需有独立样本或可核验的原版数据，合成测试单独记录。无样本不勾选。新增缺口追加编号，单列分母变化。

每轮运行 `python tools/tracker_progress.py`，按上轮已通过的编号报告新增、回退及百分点。重新运行相同测试不增加进度。

## GBA 主屏和导航

- [x] G01 主屏队伍和对手切换 | tests/TrackerGbaParty.cs，对照 Battle.togglePokemonViewed，五版中英文、300/355 宽。核对手柄切换、单打、双打交替、绿宝石剧情搭档、退战队首和空位。
- [x] G02 主屏招式、特性和道具的悬停与点击 | tests/TrackerGbaParty.cs，对照 TrackerScreen，四招分别悬停、进入详情、打开图鉴并返回。核对特性、携带道具提示、点击区域、复制内容和道具移除。测试不写系统剪贴板。
- [x] G03 主屏底栏和快捷键 | tests/TrackerGbaParty.cs，对照 TrackerScreen 和 Input，核对步数归零与恢复、道路、战后进度和到期、能力变化与上次受伤、手柄标记和键盘入口。
- [x] G04 队伍总览、队员详情和返回 | tests/TrackerGbaParty.cs，对照 TeamViewArea，检查蛋的隐藏、名牌、头像、属性、特性、招式详情、返回队伍和切换后清除提示。
- [x] G05 图鉴与进化链导航 | tests/TrackerGbaDex.cs，五版各两种语言与宽度。对照 LogTabPokemonDetails，检查图鉴筛选、前后翻页、进化头像和文字、前置开关及返回。分支并排放置，空间不足换行。
- [x] G06 训练家列表、队员和返回 | tests/TrackerGbaTrainers.cs，对照 LogTabTrainerDetails，五版验证队员切换、分类排序、种类、招式及特性反查、同队多目标高亮、可见范围和详情返回。
- [x] G07 道路资料与实测记录切换 | tests/TrackerRouteViews.cs，对照 Tracker.TrackRouteEncounter 和 InfoScreen，五版验证首次出现顺序、按遭遇方式隔离、未见问号、去重、切档回读、四种显示及图鉴返回。
- [x] G08 背包、徽章与设置入口 | tests/TrackerGbaBag.cs，对照 HealsInBagScreen，五版检查五类道具、状态和回复高亮、翻页循环、徽章四个位置及设置四页的窄窗换行。
- [x] G09 日版红蓝宝石地形识别 | tests/tracker_gba_terrain.py，在 36 组 GBA 游戏和修订版中分别用两处地形跳转表核对地址。日版红蓝宝石读取 0x030041D0。模拟步行、冲浪、潜水与钓鱼优先级。
- [x] G10 日版红蓝绿宝石碎岩识别 | 同一脚本按原版特殊变量表核对碎岩结果。日版红蓝宝石为 0x0202E630，日版绿宝石为 0x02037290，日版火红叶绿初版为 0x02037004。覆盖成功、失败、回退、计数跳变、跨档及未核验修订版。
- [x] G11 地区版本训练家出战位置核验 | tests/tracker_gba_positions.py，36 组地区版本共核对 470 处原版出战位置读取，分别验证原脚本回调的单打、双打、换位、重复与越界位置。
- [x] G12 打击面总览、选择属性与逐层返回 | tests/TrackerCoverage.cs 对照 GBA 和 NDS 两套页面，覆盖 24 款游戏、中英文、三种宽度，核对六格编辑、组别、翻页和返回。

## NDS 主屏和导航

- [x] N01 主屏队伍、对手和双打位置切换 | tests/TrackerNdsBattlers.cs，对照 Program 和 BattleHandlerBase，九版中英文、300/355 宽。核对每侧站位、首位空缺、选中高亮、锁定对手、换人和五代三打。
- [x] N02 招式详情、目标与返回 | tests/TrackerNdsMoves.cs，对照 MainScreen，检查四招、PP、属性一致加成、觉醒力量、目标倍率和威力、三打射程、空位和图鉴返回。
- [x] N03 属性防御和特性悬停 | tests/TrackerNdsHover.cs，对照 MainScreen 和 PokémonStatScreen，检查主屏特性开关、图鉴头像和形态的纯属性防御、四倍与免疫、跨世代说明和断开清理。
- [x] N04 道路实测与遇敌表切换 | tests/TrackerRouteViews.cs，对照 MainScreen 和 HoverFrameFactory，九版验证悬停、左键切表、滚轮、右键进道路、返回、固定对手及训练家战清除。实测保留具体等级与次数。
- [x] N05 图鉴搜索、收藏与翻页 | tests/TrackerNdsDex.cs，对照 PokemonOverviewScreen 和 SearchKeyboard，九版检查名称前缀、键盘空格、按编号、招式和特性查询、收藏和不同档案间的导航。
- [x] N06 训练家反查及分支切换 | tests/TrackerTrainerBranches.cs，对照 SearchScreen、RivalOverviewScreen，九版核对自动及全部分支、跨档隔离、招式和特性反查、多头像跳转和返回。
- [x] N07 背包与徽章页 | tests/TrackerNdsBag.cs，对照 MainScreen、Program 和 MemoryAddresses，九版检查药品、树果、翻页、窄窗和徽章。心金魂银以合成内存验证联盟事件和地区切换，未作实机验证。
- [x] N08 统计记录与设置页 | tests/TrackerNdsRecords.cs，对照 StatisticsScreen、TrackedPokemonScreen 和设置页。九版中英文、300/355 宽验证记录前缀查找、悬停更新、统计图翻页和下钻、图鉴返回、设置缩放与取消、TSV 去重和训练家切换。
- [x] N09 四代捕捉操作与实际 RNG 调用次数核对 | tests/tracker_capture4.py 和 tracker_capture_menu4.py 核对 20 个原盘修订版，29,524 个投球用例，含后续位置、圆柑球和大师球。TrackerCapture.cs 回放白金连续三次变化及中断重试。仅测投球函数和菜单，整回合以实测为准。
- [x] N10 五代捕捉操作与实际 RNG 调用次数核对 | tests/tracker_capture5.py 和 tracker_capture_menu5.py 核对 24 个非韩版原盘的 1,536 个投球用例、暴击分支、菜单光标和库存。战斗参数为构造值。未核对的版本只提示玩家手动确认。
- [x] N11 捕捉自动过帧与误操作保护 | tests/tracker_capture_step.py 检查暂停单步、输入互斥、读档与过期请求。tests/TrackerCapture.cs 回放钻石珍珠逐帧复核和停手，九版中英文检查投球前球种、对手、未捕获及入队。仅钻石珍珠在使用画面自动过帧，投球另行确认。

## NGC 和 3DS 面板

- [x] P01 圆形竞技场 · 对手及换人 | tests/tracker_gc_opponent.py 核对 GC6J、GC6E 光盘中的双方队伍、战斗副本和出战位。tests/tracker_gc_field.lua 与 tests/TrackerCube.cs 复测换人、同种对手、左右交换、后备浏览和锁定。
- [x] P02 圆形竞技场 · 徽章或对应进度与背包 | tests/tracker_gc_inventory.py 核对日、美版的道具袋和 Strategy Memo。tests/cube_snapshot.py 只读回放四份日版快照，核对八种道具和两条登记记录。进度用登记种数。
- [x] P03 圆形竞技场 · 地图与训练家读取 | tests/tracker_gc_battle.py 对照日、美版光盘的战斗编号、训练家和场景栈。tests/cube_snapshot.py 回放四份日版快照，tests/tracker_gc_field.lua 检查场景返回、战斗副本和失效。
- [x] P04 XD · 对手及换人 | tests/tracker_gc_opponent.py 核对 GXXJ、GXXE 出战位和副本。tests/tracker_gc_field.lua 与 tests/TrackerCube.cs 复测双打换位、残留指针、队伍浏览和旧脚本。
- [x] P05 XD · 徽章或对应进度与背包 | tests/tracker_gc_inventory.py 核对日、美版运行时道具袋及 Strategy Memo。tests/cube_stats.lua 检查树果、进化石、Sun Shard 与 Moon Shard、异常数量和重复记录。进度用登记种数。
- [x] P06 XD · 地图与训练家读取 | tests/tracker_gc_battle.py 核对 XD 日、美版光盘的战斗编号、阵容表及场景栈。tests/tracker_gc_field.lua 检查训练家编号、场景切换和异常指针。动态队伍不匹配时隐藏入口。
- [x] P07 X/Y · 对手及换人 | tests/tracker_battle67.py 核对 X/Y 的野生、训练家六个位置及 1.5 备用队伍。tests/TrackerCtrOpponent.cs 回放换人、同种冲突与数据失效。宝可梦数据来自 PKHeX，战斗状态为构造值。
- [x] P08 X/Y · 徽章或对应进度与背包 | tests/tracker_records67.py 按 Citra-Tracker-v2、PKMN-NTR 和 PlayerBag6XY 核对徽章、药品和末格树果，tests/TrackerCtrRecords.cs 检查两版徽章回退和背包异常。
- [x] P09 X/Y · 地图与训练家读取 | tests/tracker_ctr_maps.py 逐项核对原盘区域及地图编号边界。tests/TrackerCtrOpponent.cs 和 TrackerCtrField.cs 模拟位置、队伍过渡和退战。X/Y每版 228 支可唯一识别，3 支重合，不显示推测结果。
- [x] P10 欧米伽红宝石／阿尔法蓝宝石 · 对手及换人 | tests/tracker_battle67.py 核对欧米伽红宝石、阿尔法蓝宝石的对手和 1.4 备用队伍。tests/TrackerCtrOpponent.cs 检查队伍中途重排、位置错配与退战。使用 PKHeX 样本和合成 RPC。
- [x] P11 欧米伽红宝石／阿尔法蓝宝石 · 徽章或对应进度与背包 | tests/tracker_records67.py 按 Citra-Tracker-v2、PKMN-NTR 和 PlayerBag6AO 核对徽章和偏移 0x970 的药品栏，tests/TrackerCtrRecords.cs 检查两版徽章和背包。
- [x] P12 欧米伽红宝石／阿尔法蓝宝石 · 地图与训练家读取 | tests/tracker_ctr_maps.py 逐项核对原盘区域及地图编号边界。tests/TrackerCtrOpponent.cs 和 TrackerCtrField.cs 模拟位置、队伍过渡和退战。欧米伽红宝石／阿尔法蓝宝石每版 373 支可唯一识别，16 支重合，不显示推测结果。
- [x] P13 日月 · 对手及换人 | tests/tracker_battle67.py 对照 Citra-Tracker-v2 的日月地址及 PKHeX 样本。tests/TrackerCtrOpponent.cs 用合成 RPC 检查六个位置、同种复活、换人和异常 HP。
- [x] P14 日月 · 徽章或对应进度与背包 | tests/tracker_records67.py 比对公开 SM Project 802 样本的 6 枚 Stamps 和 30 种回复道具。tests/TrackerCtrRecords.cs 核对日月两版、双语、300/355 宽度及丢失数据后的恢复。
- [x] P15 日月 · 地图与训练家读取 | tests/tracker_location7.py 离线回放原盘及更新版地图函数。tests/TrackerCtrOpponent.cs 和 TrackerCtrField.cs 模拟位置、队伍过渡和退战。太阳／月亮每版 180 支可唯一识别，0 支重合，不显示推测结果。
- [x] P16 究极日月 · 对手及换人 | tests/tracker_battle67.py 对照究极日月的野生和训练家位置、PKHeX 样本及种类上限。tests/TrackerCtrOpponent.cs 用合成 RPC 检查换人和队伍复读冲突。
- [x] P17 究极日月 · 徽章或对应进度与背包 | tests/tracker_records67.py 按 PKHeX Misc7、PlayerBag7USUM 及 PKMN-NTR 核对 15 位 Stamps、60 格药品与 67 格树果。tests/TrackerCtrRecords.cs 检查两版双语导航和异常降级。
- [x] P18 究极日月 · 地图与训练家读取 | tests/tracker_location7.py 离线回放原盘及更新版地图函数。tests/TrackerCtrOpponent.cs 和 TrackerCtrField.cs 模拟位置、队伍过渡和退战。究极之日／究极之月每版 233 支可唯一识别，6 支重合，不显示推测结果。

## 道路资料

- [x] R01 圆形竞技场 · 地图编号与当前位置关联 | tests/tracker_gc_rooms.py 核对日、美版 195 个房间编号，47 个房间覆盖 29/29 个资料小节。tests/TrackerCube.cs 复测同房多地点、跨区域名称及离开后清空。
- [x] R02 圆形竞技场 · 当地训练家和队伍关联 | tests/tracker_gc6_teams.py 对照日、美版原盘核对 467 场、1,523 个队伍位置。255 场关联资料小节，212 场按区域列出。tests/TrackerCube.cs 核对 DOKEN 的队伍、地点、筛选返回与失效。
- [x] R03 XD · 地图编号与当前位置关联 | tests/tracker_gc_rooms.py 核对日、美版 283 个房间编号，48 个房间覆盖 40/40 个资料小节。tests/tracker_gc_field.lua 检查四层场景栈和异常指针。
- [x] R04 XD · 当地训练家和队伍关联 | tests/tracker_gxx_teams.py 核对日、美版 427 场、1,509 个队伍位置。172 场关联资料小节，184 场按区域列出，71 场无可靠房间编号。另核对 62 组模拟对战队伍及 136 个队伍位置。tests/TrackerCube.cs 检查 NEXIR、暗影招式、双语窄窗口与模拟战斗切换。
- [x] R05 X/Y · 地图编号与当前位置关联 | tests/tracker_ctr_maps.py 核对每版 360 个编号，其中 53 个可关联遇敌页。tests/TrackerCtrRoutes.cs 验证中英文底栏、分区和返回。
- [x] R06 X/Y · 当地训练家和队伍关联 | tests/tracker_ctr_teams.py 核对每版 784 支队伍，231 支有地点，其余供查询。tests/TrackerCtrRoutes.cs 验证当地队伍、队员、招式与编号检索。
- [x] R07 欧米伽红宝石／阿尔法蓝宝石 · 地图编号与当前位置关联 | tests/tracker_ctr_maps.py 核对每版 536 个编号，其中 149 个可关联遇敌页。tests/TrackerCtrRoutes.cs 验证中英文底栏、分区和返回。
- [x] R08 欧米伽红宝石／阿尔法蓝宝石 · 当地训练家和队伍关联 | tests/tracker_ctr_teams.py 核对每版 949 支队伍，389 支有地点，其余供查询。tests/TrackerCtrRoutes.cs 验证当地队伍、队员、招式与编号检索。
- [x] R09 日月 · 地图编号与当前位置关联 | tests/tracker_ctr_maps.py 核对每版 295 个编号，其中 81 个可关联遇敌页。tests/TrackerCtrRoutes.cs 验证中英文底栏、分区和返回。
- [x] R10 日月 · 当地训练家和队伍关联 | tests/tracker_ctr_teams.py 核对每版 484 支队伍，180 支有地点，其余供查询。tests/TrackerCtrRoutes.cs 验证当地队伍、队员、招式与编号检索。
- [x] R11 究极日月 · 地图编号与当前位置关联 | tests/tracker_ctr_maps.py 核对每版 380 个编号，其中 88 个可关联遇敌页。tests/TrackerCtrRoutes.cs 验证中英文底栏、分区和返回。
- [x] R12 究极日月 · 当地训练家和队伍关联 | tests/tracker_ctr_teams.py 核对每版 652 支队伍，239 支有地点，其余供查询。tests/TrackerCtrRoutes.cs 验证当地队伍、队员、招式与编号检索。
- [x] R13 四代游走地点与异常数据清除 | tests/tracker_roamer_maps.py 对照 20 份四代 ROM 的 ARM9 地点表。tests/TrackerRoamers.cs 核对 37 组四代读取配置，验证神奥两处非道路地点、同路不同段、选择保留、槽失效、异常高位、换档和断开。
- [x] R14 五代游走地点与异常数据清除 | 同一组测试核对 12 份黑白 ROM 中的 16 个有效游走地点及结束符。覆盖黑白七种语言、黑白 2 不套用、HP 与异常地点校验。四代和黑白详情均验证中英文、300/355 宽、异色、觉醒力量及重连。

## 游戏统计

- [x] S01 红蓝宝石统计输出比对 | tests/tracker_samples_gba.py，红蓝宝石 4 槽，三组合计 692 个字段
- [x] S02 绿宝石统计输出比对 | tests/tracker_samples_gba.py，绿宝石 2 槽，三组合计 692 个字段
- [x] S03 火红叶绿统计输出比对 | tests/tracker_samples_gba.py，火红叶绿 4 槽，三组合计 692 个字段
- [x] S04 钻石珍珠统计输出比对 | tests/tracker_samples.py，ADAJ 32、APAJ 96 个字段
- [x] S05 白金统计输出比对 | tests/tracker_samples.py，CPUJ 128 个字段
- [x] S06 心金统计输出比对 | tests/tracker_samples.py，IPKJ 53 个字段
- [x] S07 魂银统计输出比对 | tests/tracker_records4.py 在 7 份魂银原盘上逐项对照 371 个值，包括总步数、骑车、战斗及训练家资料。
- [x] S08 黑白统计输出比对 | tests/tracker_samples.py，IRAJ 228、IRBJ 798 个字段
- [x] S09 黑２白２统计输出比对 | tests/tracker_samples.py，IREJ 228、IRDJ 228 个字段
- [x] S10 四代其他地区与后期事件 | tests/tracker_records4.py 在 20 份四代原盘上核对统计输出和名人堂、大赛、奖章等事件。tests/TrackerNdsRecords.cs 补充白金及心金魂银上限测试。
- [x] S11 五代其他地区与后期事件 | tests/tracker_records5.py 核对 24 份原盘每日结转前后 4,128 个值，检查通关时间、对战与垂钓。无韩版原盘，韩版场地单列 B03。
- [x] S12 六代记录区与版本差异 | tests/tracker_records67.py 按 PKHeX 核对 XY 和重制版各 200 个计数上限、各页字段、版本过滤及末尾 16 位项。tests/TrackerCtrRecords.cs 检查中英文列表与寄放屋切换。
- [x] S13 七代记录区与版本差异 | tests/tracker_records67.py 覆盖日月和究极日月各 200 个计数上限、版本过滤和未消费圆庆币时的记录定位。公开 SM 样本在 0、84、168 三处对齐位置均通过，多解时仅保留概览。
- [x] S14 NGC 统计字段与缺失值 | tests/tracker_gc_inventory.py 核对日、美版钱包上限、时钟、寄放和 Strategy Memo。tests/cube_stats.lua 和 tests/TrackerCube.cs 检查缺失、合法零值和逐项失效。
- [x] S15 累计对战等剩余记录 | tests/tracker_records4.py 回放 20 份四代原盘，核对 1,014 项。钻石、珍珠补本地和网络交换。白金补本地和网络对战总数、平局与弃权。tests/TrackerNdsRecords.cs 覆盖旧报文与异常回退。
- [x] S16 多窗口对战记录合并与训练家隔离 | tests/TrackerSharedRecords.cs 在 24 个版本交错记录两套面板的遭遇、收藏和标记，核对 TSV 导出、旧文件重新导入、文件解锁后重试以及匿名队伍隔离。
- [x] S17 对战记录的等级和特性 | tests/TrackerSharedRecords.cs 核对同一个体最新等级和特性检索，旧数据缺特性显示「—」。中英文列表分别在 708 和 920 像素宽下检查。

## 战斗分析

- [x] B01 GBA 场地与天气失效 | tests/tracker_gba_weather.py 核对 38 份 GBA ROM、36 组版本和四个出战位置。tests/TrackerWeather.cs 验证气闸、无关天气、天气球与命中变化、永久天气清计时及鼠标停留时提示刷新。
- [x] B02 四代场地及剩余回合 | tests/tracker_field4.py 与 tests/TrackerField4.cs，20 份 ROM、37 个配置。检查天气、雾、重力、戏法空间、无效组合、双打只剩右侧对手时的回合数。
- [ ] B03 空缺（暂未适配） | 韩版黑、白、黑 2、白 2（IRBK、IRAK、IREK、IRDK）缺少原盘。天气、重力、空间效果不启用，队伍及对手读取保留。动态定位仅供离线验证。以后可用 `python tests/tracker_field5.py --require-korean` 核对原盘。
- [x] B04 五代其他地区场地失效 | tests/tracker_field5.py --reader 校验 24 份非韩版 ROM 的倒计时与场地更新。tests/TrackerField5.cs 验证场地过期、中途覆盖与恢复。韩版以合成数据验证不输出场地状态，B03 单列为空缺。
- [x] B05 GBA 战斗形态切换还原 | tests/tracker_forms3.py 核对 36 组版本的飘浮泡泡形态。tests/TrackerForms3.cs 检查五版的变身、特性变化、天气抑制、代欧奇希斯版本差异和离场恢复。
- [x] B06 四代战斗形态切换还原 | tests/tracker_forms4.py 校验 20 份 ROM 的变身复制范围及形态位。tests/TrackerForms4.cs 验证变身、锁定对手、换人和解除后还原，个体记录保留原本的形态、能力值、道具、特性与招式。
- [x] B07 五代战斗形态切换还原 | tests/tracker_forms5.py 核对 24 份非韩版 ROM 的形态写入。tests/TrackerForms5.cs 核对 28 个配置的合成数据，验证达摩狒狒、美洛耶塔、飘浮泡泡、樱花儿、洛托姆、队伍副本同步变化和退战还原。
- [x] B08 NGC 战斗形态与状态失效 | tests/tracker_gc_opponent.py 读取四版光盘的转换例程和出战位。tests/tracker_gc_field.lua 与 tests/TrackerCube.cs 检查六种状态、变身、能力和招式还原、临时属性及失效。双打测试使用模拟数据。
- [x] B09 六代战斗形态与状态失效 | tests/tracker_forms67.py 核对 X/Y、重制版 1,442 条基础资料及 429 条形态声明。tests/TrackerCtrBattle.cs 检查两种超级喷火龙、临时特性与属性、退战和记录回读。
- [x] B10 七代战斗形态与状态失效 | tests/tracker_forms67.py 核对日月、究极日月 1,609 条基础资料及 606 条形态声明。tests/TrackerCtrBattle.cs 检查 Totem、谜拟丘、换人失效与记录回读。
- [x] B11 动态威力与原版标记逐项核对 | tests/tracker_move_data.py 读取两套原版 MoveData.lua。核对 GBA 25 项、四代 18 个和五代 23 个动态威力标记。tests/TrackerPower3.cs、tests/TrackerPowerNds.cs 复测开关、未见目标、换位、濒死、亲密度阈值、异常个体值与 PP，以及列表、悬停和详情。
- [x] B12 特性免疫、失效与逐目标详情核对 | tests/TrackerImmunity.cs 在十四款 GBA、NDS 游戏的中英文界面和 300/355 宽度下检查属性免疫、特性生效与失效、无视特性、双打两侧及逐目标详情。tests/TrackerMoveFlags.cs 另对 24 款游戏逐招核对 PokeAPI 声音和球类标记。
- [x] B13 GBA 捕获率预估和实际 HP 切换 | tests/TrackerCatch3.cs 核对 1 HP、百分比步进、库存变化、异常状态和新回合重置。第 15 轮追加同 HP 换对手、狩猎区捕获系数变化、切回普通战斗及战斗结束后自动返回。
- [x] B14 狩猎区剩余球数 | tests/tracker_gba_terrain.py 在 38 份 GBA 原盘核对发放和投球地址，回放有无我方出战位、过期对手。tests/TrackerCatch3.cs 验证计数单独变化、零值、异常值、旧脚本和退出狩猎区。

## 每轮记录

| 轮次 | 累计通过编号 | 总项数 | 新增 | 回退 |
| --- | --- | --- | --- | --- |
| 拆分基线 | 无 | 81 | 0 | 0 |
| 01 统计输出 | S01 S02 S03 S04 S05 S06 S08 S09 | 81 | 8 | 0 |
| 02 进化、道路与训练家 | G05 G07 N04 N06 S01 S02 S03 S04 S05 S06 S08 S09 | 81 | 4 | 0 |
| 03 主屏、队伍与图鉴 | G01 G02 G03 G04 G05 G06 G07 G08 N01 N02 N03 N04 N05 N06 N07 S01 S02 S03 S04 S05 S06 S08 S09 | 81 | 11 | 0 |
| 04 GBA 地形、站位与 NDS 游走 | G01 G02 G03 G04 G05 G06 G07 G08 G09 G10 G11 N01 N02 N03 N04 N05 N06 N07 R13 R14 S01 S02 S03 S04 S05 S06 S08 S09 | 81 | 5 | 0 |
| 05 记录、场上状态与形态切换 | G01 G02 G03 G04 G05 G06 G07 G08 G09 G10 G11 N01 N02 N03 N04 N05 N06 N07 N08 R13 R14 S01 S02 S03 S04 S05 S06 S08 S09 B01 B02 B04 B05 B06 B07 | 81 | 7 | 0 |
| 06 招式威力和特性免疫 | G01 G02 G03 G04 G05 G06 G07 G08 G09 G10 G11 N01 N02 N03 N04 N05 N06 N07 N08 R13 R14 S01 S02 S03 S04 S05 S06 S08 S09 B01 B02 B04 B05 B06 B07 B11 B12 | 81 | 2 | 0 |
| 07 圆形竞技场与 XD 的出战位、地点和统计 | G01 G02 G03 G04 G05 G06 G07 G08 G09 G10 G11 N01 N02 N03 N04 N05 N06 N07 N08 P01 P02 P04 P05 R01 R03 R13 R14 S01 S02 S03 S04 S05 S06 S08 S09 S14 B01 B02 B04 B05 B06 B07 B08 B11 B12 | 81 | 8 | 0 |
| 08 圆形竞技场与 XD 的训练家、队伍与地点关联 | G01 G02 G03 G04 G05 G06 G07 G08 G09 G10 G11 N01 N02 N03 N04 N05 N06 N07 N08 P01 P02 P03 P04 P05 P06 R01 R02 R03 R04 R13 R14 S01 S02 S03 S04 S05 S06 S08 S09 S14 B01 B02 B04 B05 B06 B07 B08 B11 B12 | 81 | 4 | 0 |
| 09 四至七代游戏统计、徽章、Stamps 和背包 | G01 G02 G03 G04 G05 G06 G07 G08 G09 G10 G11 N01 N02 N03 N04 N05 N06 N07 N08 P01 P02 P03 P04 P05 P06 P08 P11 P14 P17 R01 R02 R03 R04 R13 R14 S01 S02 S03 S04 S05 S06 S07 S08 S09 S10 S11 S12 S13 S14 B01 B02 B04 B05 B06 B07 B08 B11 B12 | 81 | 9 | 0 |
| 10 3DS 对手、换人及战斗形态 | G01 G02 G03 G04 G05 G06 G07 G08 G09 G10 G11 N01 N02 N03 N04 N05 N06 N07 N08 P01 P02 P03 P04 P05 P06 P07 P08 P10 P11 P13 P14 P16 P17 R01 R02 R03 R04 R13 R14 S01 S02 S03 S04 S05 S06 S07 S08 S09 S10 S11 S12 S13 S14 B01 B02 B04 B05 B06 B07 B08 B09 B10 B11 B12 | 81 | 6 | 0 |
| 11 3DS 地图与当地训练家、四代累计对战和交换 | G01 G02 G03 G04 G05 G06 G07 G08 G09 G10 G11 N01 N02 N03 N04 N05 N06 N07 N08 P01 P02 P03 P04 P05 P06 P07 P08 P09 P10 P11 P12 P13 P14 P15 P16 P17 P18 R01 R02 R03 R04 R05 R06 R07 R08 R09 R10 R11 R12 R13 R14 S01 S02 S03 S04 S05 S06 S07 S08 S09 S10 S11 S12 S13 S14 S15 B01 B02 B04 B05 B06 B07 B08 B09 B10 B11 B12 | 81 | 13 | 0 |
| 12 四五代捕捉判定与投球保护 | G01 G02 G03 G04 G05 G06 G07 G08 G09 G10 G11 N01 N02 N03 N04 N05 N06 N07 N08 N09 N10 N11 P01 P02 P03 P04 P05 P06 P07 P08 P09 P10 P11 P12 P13 P14 P15 P16 P17 P18 R01 R02 R03 R04 R05 R06 R07 R08 R09 R10 R11 R12 R13 R14 S01 S02 S03 S04 S05 S06 S07 S08 S09 S10 S11 S12 S13 S14 S15 B01 B02 B04 B05 B06 B07 B08 B09 B10 B11 B12 | 81 | 3 | 0 |
| 13 对战记录多窗口、等级和特性（新增两项） | G01 G02 G03 G04 G05 G06 G07 G08 G09 G10 G11 N01 N02 N03 N04 N05 N06 N07 N08 N09 N10 N11 P01 P02 P03 P04 P05 P06 P07 P08 P09 P10 P11 P12 P13 P14 P15 P16 P17 P18 R01 R02 R03 R04 R05 R06 R07 R08 R09 R10 R11 R12 R13 R14 S01 S02 S03 S04 S05 S06 S07 S08 S09 S10 S11 S12 S13 S14 S15 S16 S17 B01 B02 B04 B05 B06 B07 B08 B09 B10 B11 B12 | 83 | 2 | 0 |
| 14 GBA 打击面、HP 预估和狩猎球（新增三项） | G01 G02 G03 G04 G05 G06 G07 G08 G09 G10 G11 G12 N01 N02 N03 N04 N05 N06 N07 N08 N09 N10 N11 P01 P02 P03 P04 P05 P06 P07 P08 P09 P10 P11 P12 P13 P14 P15 P16 P17 P18 R01 R02 R03 R04 R05 R06 R07 R08 R09 R10 R11 R12 R13 R14 S01 S02 S03 S04 S05 S06 S07 S08 S09 S10 S11 S12 S13 S14 S15 S16 S17 B01 B02 B04 B05 B06 B07 B08 B09 B10 B11 B12 B13 B14 | 86 | 3 | 0 |
| 15 捕获率预估重置回归 | G01 G02 G03 G04 G05 G06 G07 G08 G09 G10 G11 G12 N01 N02 N03 N04 N05 N06 N07 N08 N09 N10 N11 P01 P02 P03 P04 P05 P06 P07 P08 P09 P10 P11 P12 P13 P14 P15 P16 P17 P18 R01 R02 R03 R04 R05 R06 R07 R08 R09 R10 R11 R12 R13 R14 S01 S02 S03 S04 S05 S06 S07 S08 S09 S10 S11 S12 S13 S14 S15 S16 S17 B01 B02 B04 B05 B06 B07 B08 B09 B10 B11 B12 B13 B14 | 86 | 0 | 0 |
| 16 五代场地逐版核验 | G01 G02 G03 G04 G05 G06 G07 G08 G09 G10 G11 G12 N01 N02 N03 N04 N05 N06 N07 N08 N09 N10 N11 P01 P02 P03 P04 P05 P06 P07 P08 P09 P10 P11 P12 P13 P14 P15 P16 P17 P18 R01 R02 R03 R04 R05 R06 R07 R08 R09 R10 R11 R12 R13 R14 S01 S02 S03 S04 S05 S06 S07 S08 S09 S10 S11 S12 S13 S14 S15 S16 S17 B01 B02 B04 B05 B06 B07 B08 B09 B10 B11 B12 B13 B14 | 86 | 0 | 0 |
| 17 韩版场地列为空缺，保留原分母 | G01 G02 G03 G04 G05 G06 G07 G08 G09 G10 G11 G12 N01 N02 N03 N04 N05 N06 N07 N08 N09 N10 N11 P01 P02 P03 P04 P05 P06 P07 P08 P09 P10 P11 P12 P13 P14 P15 P16 P17 P18 R01 R02 R03 R04 R05 R06 R07 R08 R09 R10 R11 R12 R13 R14 S01 S02 S03 S04 S05 S06 S07 S08 S09 S10 S11 S12 S13 S14 S15 S16 S17 B01 B02 B04 B05 B06 B07 B08 B09 B10 B11 B12 B13 B14 | 86 | 0 | 0 |
