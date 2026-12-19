# PokeRNGPilot

Windows 上的宝可梦乱数工具，集成模拟器、乱数计算器和 Lua 脚本。

## 支持游戏

- [绿宝石（日版）](docs/emerald.md) · 表里 ID 搜索、指定推进、自动按键

## 构建

需要 Visual Studio 2022（桌面 C++）、.NET Framework 4.8 和 CMake 3.20+。

```powershell
cmake -S . -B build -G "Visual Studio 17 2022" -A x64
cmake --build build --config Release --target portable --parallel
```

运行 `dist\PokeRNGPilot.exe`，自行添加 ROM。

[第三方项目与许可](CREDITS.md)
