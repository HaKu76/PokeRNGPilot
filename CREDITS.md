# PokeRNGPilot · 项目来源

直接使用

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
本地日版绿宝石盒封 BPEJ.jpg 源自 HaKu76/Haku76.github.io 的 project/public/images/games/GBA/Pokémon Emerald.jpg。图片版权归原权利人，本地封面不随开源代码发布。
