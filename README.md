# PokeRNGPilot

Windows 上的宝可梦乱数工具，集成模拟器、乱数计算器和 Lua 脚本。

## 自动驾驶

- [绿宝石（日版）](docs/emerald.md) 支持表里 ID、定点生成与反查、自动按键
- [白金（日版）](docs/platinum.md) 支持野生单打捕捉预测

## 游戏列表

添加 GBA、NDS 和 GameCube 原始镜像（ISO、GCM）时自动校验文件。第三至第七世代正传、竞技场和 XD 可以从游戏列表启动。首次使用外部模拟器时选择对应的可执行文件。

启动绿宝石后，点击 **自动驾驶 → Ironmon Tracker**，即可在脚本与自动化窗口下方查看队伍信息。

## 构建

需要 Visual Studio 2022（桌面 C++）、.NET Framework 4.8 和 CMake 3.20+。

```powershell
cmake -S . -B build -G "Visual Studio 17 2022" -A x64
cmake --build build --config Release --target portable --parallel
```

日版绿宝石还需要 [mGBA Qt 前端](docs/mgba.md)。运行 `dist\PokeRNGPilot.exe`，自行添加 ROM。

[第三方项目与许可](CREDITS.md)
