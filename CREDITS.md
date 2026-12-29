# PokeRNGPilot 项目来源

直接使用

音频与手柄输入使用 [SDL 2](https://github.com/libsdl-org/SDL/tree/release-2.32.10)，运行库版本 2.32.10。

日版绿宝石前端改动见 tools/patch_mgba.py，使用 [Qt 5.15.2](https://www.qt.io/) 和 [libepoxy 1.5.10](https://github.com/anholt/libepoxy)。

• mGBA 0.10.5 · GBA 模拟与即时状态 · MPL-2.0
https://github.com/mgba-emu/mgba/tree/0.10.5

• HaKu76 / PokeRNGKit · Gen 3 ID 接口和测试 · GPL-3.0-or-later
https://github.com/HaKu76/PokeRNGKit/tree/1f844f90edef7a5774c23fe0eb76b2f1a0ac02d5

• Admiral-Fish / PokeFinder 4.3.2 · 经 PRK 引入 ID 生成、筛选和 LCRNG
https://github.com/Admiral-Fish/PokeFinder · GPL-3.0-or-later

• Real96 / PokeLua · 日版与欧美版地址、命名确认流程、命令行脚本
https://github.com/Real96/PokeLua/blob/main/Gen%203/mGBA/E_RNG_mGBA.lua
原脚本及 GPLv3 许可保留在 vendor/pokelua。窗口采用原生逐帧控制。

• Lua 5.4.8 · 命令行脚本运行时 · MIT
https://www.lua.org/ftp/lua-5.4.8.tar.gz

流程与脚本参考

• Pokémon RNG Guides · 绿宝石 Shiny Starter 取名及博士对话
https://github.com/zaksabeast/PokemonRNGGuides
https://github.com/HaKu76/PokemonRNGGuides_CHN

• DevonStudios / LuaScripts · VBA 绿宝石脚本对照
https://github.com/DevonStudios/LuaScripts

完整许可见 licenses、vendor/prk/LICENSE 和 vendor/pokelua/LICENSE。
桌面界面参考 PokeFinder Gen 3 IDs、mGBA 和 BizHawk https://github.com/TASEmulators/BizHawk
窗口和程序图标复用 HaKu76/PokeRNGKit 的 public/favicon.ico，保留原始 32×32 PNG 数据并封装为 Windows ICO。
步骤交互参考 Pokémon RNG Guides 的 src/components/stepper/stepper.tsx。桌面脚本使用 mGBA 原生 Lua 引擎与 Lua 5.4.8。
游戏封面取自 [HaKu76/Haku76.github.io](https://github.com/HaKu76/Haku76.github.io) 的 project/public/images/games，随便携包提供，图片版权归原权利人。

白金捕捉预测改自项目维护者提供的 G4G5_Capture_RNG.zip 及其测试。内存布局参考 [melonDS 1.1](https://github.com/melonDS-emu/melonDS/tree/1.1) 的 ARMJIT_Memory.h 与 MemConstants.h。
野生反查使用 PokéFinder 的 [WildSearcher3](https://github.com/Admiral-Fish/PokeFinder/blob/98e82116b93ea7be5c77d45fcceef230e4cf8033/Core/Gen3/Searchers/WildSearcher3.cpp) 和 [WildSearcher4](https://github.com/Admiral-Fish/PokeFinder/blob/98e82116b93ea7be5c77d45fcceef230e4cf8033/Core/Gen4/Searchers/WildSearcher4.cpp)。

119 号道路钓点参考 [pokeemerald 地图](https://github.com/pret/pokeemerald/tree/master/data/layouts/Route119) 和 [VBA 钓点脚本](https://github.com/Wi-Fi-Labs/PokeRNG-LuaScripts/tree/main/GEN%203/VBA/Side)。

第三世代投球判定参考 [pokeemerald](https://github.com/pret/pokeemerald/blob/master/src/battle_script_commands.c) 和 [战斗指令](https://github.com/pret/pokeemerald/blob/master/src/battle_controllers.c)。

第四世代参考了 [PokéFinder Seed查询时间](https://github.com/Admiral-Fish/PokeFinder/blob/master/Core/Gen4/Tools/SeedToTimeCalculator4.cpp)、 [Real96 的 DeSmuME 地址表](https://github.com/Real96/PokeLua)、[白金捕获处理](https://github.com/pret/pokeplatinum/blob/main/src/battle/battle_script.c)和[心金战斗结构](https://github.com/pret/pokeheartgold/blob/master/include/battle/battle.h)。第五世代参考了[捕获公式和取整说明](https://www.dragonflycave.com/mechanics/gen-v-capturing/)、[战斗个体结构](https://github.com/fuddlesworth/pokebw2/blob/main/include/battle/battle_pokemon_param.h)及[战斗设置结构](https://github.com/fuddlesworth/pokebw2/blob/main/include/system/battle/battle_setup.h)。基础捕获率来自 [PokeFinder 物种数据](https://github.com/Admiral-Fish/PokeFinder/tree/master/Core/Resources/Personal)。

绿宝石定点乱数
[PokéFinder · StaticGenerator3](https://github.com/Admiral-Fish/PokeFinder/blob/98e82116b93ea7be5c77d45fcceef230e4cf8033/Core/Gen3/Generators/StaticGenerator3.cpp) · Method 1 和 Method 4，性别比例和中文名称参考同版本 Personal 和 i18n 数据。
[PokéFinder · EncounterTableGenerator](https://github.com/Admiral-Fish/EncounterTableGenerator/blob/aef8b9f4b9c4234fa3b647e32f0b0e7060feb38e/Gen3/encounters.json) · 绿宝石定点物种与等级
[Pokémon RNG Guides · Shiny Starter](https://github.com/zaksabeast/PokemonRNGGuides/blob/main/guides/Gen%203/Emerald/Shiny%20Starter.mdx) · 背包确认流程
[Real96 · PokeLua](https://github.com/Real96/PokeLua/blob/main/Gen%203/mGBA/E_RNG_mGBA.lua) · 队伍与 Seed 地址

[PokéFinder · StaticSearcher3](https://github.com/Admiral-Fish/PokeFinder/blob/98e82116b93ea7be5c77d45fcceef230e4cf8033/Core/Gen3/Searchers/StaticSearcher3.cpp) · 定点检索流程与测试样例。

- [No-Intro GBA DAT](https://github.com/mgba-emu/mgba/blob/0.10.5/res/nointro.dat) (20240104-012251)

[Ironmon Tracker](https://github.com/besteon/Ironmon-Tracker/tree/41e671124fbc1e944480adfe62fc62dac26fd5b8) 的队伍图标、训练家与主角图片、道具、按钮、配色工具图片、封面缩略图、属性与异常状态图标、徽章、种族值、战斗地址和招式表。面板与 mGBA 读取逻辑由本项目实现。属性倍率来自 [PokéAPI](https://github.com/PokeAPI/pokeapi/blob/master/data/v2/csv/type_efficacy.csv)，第三至五世代另计钢属性对幽灵和恶的抗性。图像权利归原权利人。

[Fusion Pixel Font](https://github.com/TakWolf/fusion-pixel-font) 2026.11.10 简中 12px，许可随字体分发。

[PSPCN 网页汉化补丁](https://github.com/HaKu76/PSPCN/tree/97f8a6a71308db3913d9bd92143f3fd3fc8de2e6/tools/web-patcher) 的分步导航设计。

模拟器 [Dolphin](https://github.com/dolphin-emu/dolphin)、[Real96 Dolphin](https://github.com/Real96/dolphin) 和 [Azahar](https://github.com/azahar-emu/azahar)。

[libretro-database](https://github.com/libretro/libretro-database) 的 [Nintendo DS](https://github.com/libretro/libretro-database/blob/master/metadat/no-intro/Nintendo%20-%20Nintendo%20DS.dat)（2026.11.14）与 [GameCube](https://github.com/libretro/libretro-database/blob/master/dat/Nintendo%20-%20GameCube.dat)（2026.11.15）校验记录。仅保留相关游戏的名称和 SHA-1。

三代游戏资料来自 [PokéFinder 翻译与种族数据](https://github.com/Admiral-Fish/PokeFinder/tree/98e82116b93ea7be5c77d45fcceef230e4cf8033/Core/Resources) 和 [EncounterTableGenerator](https://github.com/Admiral-Fish/EncounterTableGenerator/blob/aef8b9f4b9c4234fa3b647e32f0b0e7060feb38e/Gen3/encounters.json)。

红蓝宝石与火红叶绿的游戏地址参考 [PokeLua](https://github.com/Real96/PokeLua/tree/main/Gen%203/mGBA)，红蓝宝石 PID 反查参考 [RS TID SID Frame Finder](https://github.com/HaKu76/RS-TID-SID-Frame-Finder_CHN)，TID/SID 计算参考 [PokeRNGKit](https://github.com/HaKu76/PokeRNGKit) 和 [PokéFinder IDGenerator3](https://github.com/Admiral-Fish/PokeFinder/blob/98e82116b93ea7be5c77d45fcceef230e4cf8033/Core/Gen3/Generators/IDGenerator3.cpp)。

游戏列表头像来自 [Pokémon RNG Guides](https://github.com/zaksabeast/PokemonRNGGuides/tree/main/src/assets/pokemon/source)，保留原图。

第四代出战成员字段参考 [pret/pokeplatinum 的 BattleMon 定义](https://github.com/pret/pokeplatinum/blob/main/include/battle/battle_mon.h) 和 NDS Ironmon Tracker 的 BattleHandlerGen4。

四、五代形态属性和种族值由 tools/tracker_forms.py 从 PokéFinder 的 Personal 数据导出，形态头像取自 NDS Ironmon Tracker 默认头像集。

队伍面板参考 [NDS Ironmon Tracker](https://github.com/Brian0255/NDS-Ironmon-Tracker/tree/05a0be0d8e21ea1e976c11646582a782bda2edde/ironmon_tracker) 的招式、徽章、队伍图标、未选中属性图标和字段定义，[PKHeX](https://github.com/kwsch/PKHeX/tree/master/PKHeX.Core/Resources/text/items) 的道具名称及 [PokeLua](https://github.com/Real96/PokeLua) 的游戏地址。

[Real96 Dolphin 4f31abb82e](https://github.com/Real96/dolphin/tree/4f31abb82e) 使用 [PokeLua](https://github.com/Real96/PokeLua/tree/main/Gen%203/Dolphin) 的游戏地址。宝可梦字段参考 PKHeX 的 [CK3](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/PKM/CK3.cs) 与 [XK3](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/PKM/XK3.cs)。

Windows 包附带 [Azahar 官方稳定版](https://github.com/azahar-emu/azahar/releases/latest)。对应版本、源码链接与原包摘要见 `azahar/release.txt`，许可见 `azahar/GPL-3.0.txt`。

3DS 队伍读取参考 [Citra Tracker](https://github.com/kcblack42/Citra-Tracker-v2) 和 [Azahar RPC](https://github.com/azahar-emu/azahar/tree/master/src/core/rpc)。种族与招式数据来自 [PKHeX](https://github.com/kwsch/PKHeX/tree/master/PKHeX.Core/Resources/byte/personal) 和 [PokéAPI](https://github.com/PokeAPI/pokeapi/tree/master/data/v2/csv)，头像来自 [Pokémon RNG Guides](https://github.com/zaksabeast/PokemonRNGGuides/tree/main/src/assets/pokemon/source)。

三代野生和孵蛋使用 [PokéFinder Gen 3](https://github.com/Admiral-Fish/PokeFinder/tree/98e82116b93ea7be5c77d45fcceef230e4cf8033/Core/Gen3/Generators) 的 WildGenerator3 和 EggGenerator3。vendor/pf3 保留三至五代所需源码及生成的数据表，采用未压缩的遇敌表和精简的 PersonalLoader。许可见 [GPL-3.0](licenses/PokeFinder.txt)。培育屋标记、步数和蛋 PID 参考 [Real96 PokeLua](https://github.com/Real96/PokeLua/tree/main/Gen%203/mGBA)。

三代捕捉参考 [Wi-Fi Labs 收录的 VBA 脚本](https://github.com/Wi-Fi-Labs/PokeRNG-LuaScripts/tree/main/GEN%203/VBA)、[pret 捕捉判定](https://github.com/pret/pokeemerald/blob/master/src/battle_script_commands.c) 和 [Ironmon 战斗地址](https://github.com/besteon/Ironmon-Tracker/tree/main/ironmon_tracker/GameAddresses)。捕获率表提取自 PokéFinder 的 personal_rsefrlg.bin。

火红、叶绿的初始 Seed 反查参考 lincoln-lm [Ten Lines](https://github.com/lincoln-lm/ten-lines/blob/fbd089b55e9a2a894cfa31d7da39f39febeb196a/src/wasm/src/initial_seed.cpp) 的排序索引思路。继续游戏菜单的按键流程参考 [Pokémon RNG](https://www.pokemonrng.com/frlg-seeding-bot/) 和 Real96 PokeLua。候选由本机 mGBA 回放验证。

TID 候选帧预测参考 BZL 的[绿宝石计时器研究](https://blog.bzl-web.com/entry/2020/12/06/000000)和[实机操作记录](https://blog.bzl-web.com/entry/2020/03/12/230036)。

SID 生成和新档判定参考 [火红叶绿](https://github.com/pret/pokefirered/blob/master/src/new_game.c#L51-L55) 和 [绿宝石](https://github.com/pret/pokeemerald/blob/master/src/new_game.c#L80-L84)。

红蓝宝石开局状态参考 [pret/pokeruby](https://github.com/pret/pokeruby/blob/master/src/new_game.c#L152-L196) 和 [搬家车地图](https://github.com/pret/pokeruby/blob/master/data/maps/map_groups.json)。

宝可病毒参考 [绿宝石模拟器教程](https://www.pokemonrng.com/zh-emerald-pokerus-emu/)、[战斗结束流程](https://github.com/pret/pokeemerald/blob/master/src/battle_main.c#L4925-L4937)、[RainingChain 与 Real96 的脚本](https://github.com/RainingChain/pk_emu_scripts/blob/main/Gen3/pokerus.lua) 和 [pret 队伍感染判定](https://github.com/pret/pokeemerald/blob/master/src/pokemon.c#L5816-L5845)。

竞技场和 XD 使用 [PokéFinder GameCubeGenerator](https://github.com/Admiral-Fish/PokeFinder/blob/98e82116b93ea7be5c77d45fcceef230e4cf8033/Core/Gen3/Generators/GameCubeGenerator.cpp) 、PokeSpotGenerator 和同版本的暗影队伍资料。队伍读取参考 [Real96 PokeLua 的 Dolphin 脚本](https://github.com/Real96/PokeLua/tree/main/Gen%203/Dolphin)。

NDS 计算使用 [PokéFinder 第四世代](https://github.com/Admiral-Fish/PokeFinder/tree/98e82116b93ea7be5c77d45fcceef230e4cf8033/Core/Gen4)、[第五世代](https://github.com/Admiral-Fish/PokeFinder/tree/98e82116b93ea7be5c77d45fcceef230e4cf8033/Core/Gen5) 和 [遭遇表](https://github.com/Admiral-Fish/EncounterTableGenerator/tree/aef8b9f4b9c4234fa3b647e32f0b0e7060feb38e)。导入脚本为 tools/import_pf_nds.py。MT 在限定帧范围内使用原库的 advance。ID 偏移与时钟读取参考 [Real96 PokeLua](https://github.com/Real96/PokeLua)。

Dolphin 键位参考 [GCPadEmu](https://github.com/Real96/dolphin/blob/4f31abb82e/Source/Core/Core/HW/GCPadEmu.cpp) 和 [HotkeyManager](https://github.com/Real96/dolphin/blob/4f31abb82e/Source/Core/Core/HotkeyManager.cpp)。

[melonDS 1.1 Windows x64](https://github.com/melonDS-emu/melonDS/releases/tag/1.1) 随附 [GPL-3.0](licenses/melonDS-GPL-3.0.txt)。[对应源码](https://github.com/melonDS-emu/melonDS/tree/1.1)。

[Real96 PokeLua 五代 DeSmuME 脚本](https://github.com/Real96/PokeLua/tree/main/Gen%205/DeSmuMe) 由 scripts/real96 适配至 Lua 5.4，保留 RNG 读取，使用 Pilot 提供的内存快照与窗口，移除模拟器重置与绘图注册。许可见 scripts/real96/LICENSE。


六、七代的 48 个 Mega、2 个 Primal、18 个 Alolan Form 和其他 32 个形态图标来自 [PokéAPI sprites](https://github.com/PokeAPI/sprites/tree/d7b009d97244ac1454f6ef44ed808ad5b9f8edab/sprites/pokemon/versions/generation-vii/icons)。

战斗面板图鉴由 `tools/tracker_dex.py` 从 [PokéAPI 数据表](https://github.com/PokeAPI/pokeapi/tree/b5b860c21d16c158c53cf5a26bc576fac17ea1e9/data/v2/csv) 整理。圆形竞技场和 XD 的地点与遭遇类型来自同一版 PokéAPI，等级和异色限制优先使用 PokéFinder 的 Gen3/encounters.json。《XD》的宝可地点由 `tools/tracker_xd_routes.py` 读取 PokéFinder 的 `xd.bin`，占比依据 `PokeSpotGenerator.cpp`。上述 PokéAPI 版本的地点、遭遇类型、条件和等级由 `tools/tracker_ctr_routes.py` 整理为 3DS 道路资料。收录各版本升级招式、进化条件、种族值与招式和特性说明。旧版缺少简体中文说明时参考第七世代文本。

战斗面板的道路、训练家坐标和重要战斗列表来自两套 Ironmon Tracker 的 RouteData、TrainerRouteData 与 TrainerData，地点名称另参考 PokéAPI location_names。

头像集沿用两套 Ironmon Tracker 的原图。默认头像由 Besteon 等整理，竞技场头像来自 AmberCyprian，探险队头像由 Fellshadow 基于 PMD Sprite Repository 整理，新版由 kittenchilly 基于 PokéSprite 整理，电子宠物来自 Ryastoise。心金魂银动态图集沿用 NDS Tracker 的 hgsssprites。同行伙伴（Walking Pals）沿用 Ironmon Tracker 中 UTDZac 整理的 [PMD Sprite Repository](https://sprites.pmdcollab.org/) 图集及 SpriteData 帧时长。

## 特别鸣谢

- 逼人弃了甲（群友） · KFCV50 支持
- 差生文具多（群友） · 提供存档测试，并提供 KFCV50 支持
- 拂晓（群友） · KFCV50 支持
- 厉害啊（群友） · KFCV50 支持
- 千一（群友） · AI Token 支持
- 天地间的小草（群友） · 提供圆形竞技场存档，协助测试
- 图图犬（群友） · 提供圆形竞技场存档，协助测试
- 炫夜鳞 · 提供五代存档测试
- 余裕（群友） · 提供圆形竞技场存档，协助测试，并提供 AI Token 支持
