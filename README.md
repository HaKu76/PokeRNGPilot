# PokeRNGPilot

Windows 上的宝可梦乱数工具，集成模拟器、乱数计算器和 Lua 脚本。

## 自动驾驶

- [绿宝石（日版）](docs/emerald.md) 支持表里 ID、定点生成与反查、自动按键
- 红蓝宝石支持按表里 ID 反查启动日期，时间只作用于当前 mGBA 实例。竞技场和 XD 支持表里 ID、定点与暗影队伍。XD 的 Poké Spot 支持投食和遇敌两组帧数计算，投食需手动操作。两组游戏的偏移值均待校准。
- GBA 五作可计算野生、孵蛋和捕捉目标。红蓝宝石和绿宝石另有宝可病毒。新增流程的按键偏移值待校准。
- [NDS 九作](docs/platinum.md) 提供表里 ID、定点、野生、孵蛋、捕捉和队伍面板。部分步骤需手动推进，偏移值待校准。

## 游戏列表

添加 GBA、NDS 和 GameCube 原始镜像（ISO、GCM）时自动校验文件。第三至第七世代正传、竞技场和 XD 可以从游戏列表启动。Windows 便携包包含 mGBA、melonDS 和 Dolphin。首次启动 3DS 游戏时选择 Azahar。

## 按键

mGBA、melonDS、随包版 Dolphin 共用按键预设，重新启动模拟器生效。GameCube 的主摇杆对应方向键，Z 对应 Select。默认截图为 F12，Dolphin 撤销读档改用 Ctrl + F12。已绑定的实体手柄保留原配置。

## 队伍面板

- GBA 在 mGBA 的自动驾驶菜单打开，面板附在脚本下方。
- NDS、竞技场和 XD 从游戏列表打开。日版白金与捕捉计算器共用窗口。
- 3DS 预接 Azahar RPC v2，需在模拟器中启用 RPC。支持队伍读取，暂不支持对手。

面板按 Ironmon Tracker 的布局实现，未运行完整的 BizHawk 插件。NDS、GameCube 和 3DS 读取尚待游戏内确认。

## 构建

需要 Visual Studio 2022（桌面 C++）、.NET Framework 4.8 和 CMake 3.20+。

```powershell
cmake -S . -B build -G "Visual Studio 17 2022" -A x64
cmake --build build --config Release --target portable --parallel
./tools/bundle_melonds.ps1
```

melonDS 使用 MSYS2 UCRT64，[依赖列表](.github/workflows/windows.yml)与自动构建一致。本地构建还需准备 [mGBA Qt 前端](docs/mgba.md) 和 [Real96 Dolphin](.github/workflows/windows.yml)。运行 `dist\PokeRNGPilot.exe`，自行添加 ROM。

[第三方项目与许可](CREDITS.md)
