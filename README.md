# PokeRNGPilot

Windows 版宝可梦乱数工具。读取模拟器的当前 Seed，计算目标帧，在指定时机自动按键。

[下载 Windows 便携包](https://github.com/HaKu76/PokeRNGPilot/releases/latest)　[绿宝石指南](docs/emerald.md)　[NDS 指南](docs/platinum.md)

## 开始使用

1. 在发布页下载 Windows x64 便携包（ZIP）。
2. 解压整个文件夹，运行 `PokeRNGPilot.exe`，点击 **添加 ROM**。
3. 选好版本，点击 **启动游戏**。在 mGBA 或 melonDS 中，随时可以从菜单栏的 **自动驾驶** 打开工具。
4. 在计算器里选中目标，按右侧提示停在对应画面，再点击 **自动确认**。

主窗口的 **速查** 可按游戏和宝可梦查询遇敌地点，也可查看偏移值和等待画面。点击图片可放大。备忘录里的数值仅供参考，本机校准值单独显示。

等待画面已内置。要替换图片，在程序目录按原文件名放一张 PNG，例如日版绿宝石的捕捉画面用 `assets\guides\BPEJ\capture.png`。重新打开对应工具即可查看，移走文件就能恢复内置图。其他文件名见[等待画面目录](https://github.com/HaKu76/PokeRNGPilot/tree/main/assets/guides)。从旧版升级时，旧目录里的同名图片也会优先显示，建议解压到新目录。

## 支持范围

| 游戏 | 模拟器 | 功能 |
| --- | --- | --- |
| 红宝石、蓝宝石、绿宝石、火红、叶绿 | mGBA | TID/SID、定点、野生、孵蛋、捕捉、遇敌查询 |
| 钻石、珍珠、白金、心金、魂银、黑、白、黑 2、白 2 | melonDS | TID/SID、定点、野生、孵蛋、捕捉、遇敌查询 |
| 圆形竞技场、XD 暗之旋风 | Dolphin | TID/SID、定点、暗影队伍、XD 的 Poké Spot |
| 第六、七世代正传 | Azahar | 启动游戏、队伍读取（需启用 RPC）、[3DSTimeFinder 定点乱数试用](docs/timefinder.md) |

红宝石、蓝宝石和绿宝石还支持宝可病毒乱数和丑丑鱼钓点查询。红蓝宝石可按 TID/SID 反查启动日期，时钟设置只对当前 mGBA 实例生效。

通过主程序启动圆形竞技场或 XD 后，海豚的「帮助」右侧会出现「自动驾驶」。在这里打开乱数工具或切换战斗面板。默认按 4∶3 适配游戏画面，取消「窗口适配画面」即可自由调整窗口。

Windows 便携包包含 mGBA、melonDS、Dolphin 和 Azahar。每次打包选用 Azahar 最新稳定版，版本号见 `azahar/release.txt`。已手动指定 Azahar 的用户仍沿用原路径。队伍面板参考 Ironmon Tracker，未包含完整的 BizHawk 插件。部分版本的偏移值和队伍读取仍待核对，XD 投食需手动操作。

## 游戏和存档

**3DS 安装版与更新**　关闭 Azahar，在 **添加 ROM** 选择 CIA，或右键 3DS 游戏选择 **安装 CIA 更新**。确认后由当前设置的 Azahar 安装，原 CIA 保留。主窗口自动识别其 SD 卡目录中支持的游戏本体，标为「已安装」。更新包不会单独列出。直读游戏安装对应更新后，仍从原来的游戏入口启动。

点击 **添加 ROM** 并确认后，程序把通过导入检查的游戏移到 PokeRNGPilot.exe 旁的 `roms` 文件夹，原位置不留副本。同名同内容时直接使用库里的文件，保留外部原件。同名但内容不同时不会覆盖。也可以直接把游戏放进 `roms`，程序会自动识别。移除游戏只从列表中移除，ROM 和存档都会保留。

| 目录 | 用途 |
| --- | --- |
| roms | 游戏文件 |
| screenshots | 截图，只分 GBA、NDS、GC 和 3DS 四个目录 |
| saves/3DS/Azahar/user | 便携模式的 Azahar 用户目录，包含 SDMC、NAND、更新、游戏存档和即时存档 |
| saves/Backups/3DS | 按游戏分别保存的 main 备份 |
| profiles/3DS | 逐版本保存的 3DSTimeFinder 参数 |
| saves/Backups | GBA、NDS 游戏内存档的多份备份，按平台和原文件名分开 |
| saves/GBA、saves/NDS | 游戏内保存的进度（.sav） |
| states/GBA、states/NDS | 模拟器即时存档（.ss0、.ml0 等） |

GBA、NDS 存档只分平台，文件名与 ROM 对应。同一平台的不同版本请使用不同的 ROM 文件名。首次添加或启动时，程序会从旧版游戏代码目录或原存档位置复制存档，保留原件。新目录里已有的同名文件不会被覆盖。升级时请保留这些目录。Dolphin 和 Azahar 继续使用各自的存档目录。

**3DS 存储**　选择第六或第七世代游戏，点击 **3DS 存档管理**。未添加游戏时，从全局 **存档管理** 的平台下拉框选择 **3DS**。默认沿用 Azahar 的用户目录和自定义 SDMC。启用便携模式会在软件目录创建独立的 Azahar 副本，不自动搬迁原有数据。切换前请退出模拟器。更新软件时保留整个 `saves` 和 `profiles`，请勿把个人使用的目录作为发行包分享。

管理窗口支持查看存档位置、备份、恢复、导入导出和打开即时存档目录。导入前先在游戏中保存一次。导入和恢复会检查文件大小，但同组游戏可能使用相同的大小，请核对版本。覆盖前自动备份现有 main。即时存档由 Azahar 管理，不与 main 混用。

## 存档与按键

点游戏列表下方的 **存档管理**，可按名称搜索全部 GBA 和 NDS 游戏内存档。列表只显示软件目录中保存的进度。点 **导入存档** 可多选 .sav。程序根据文件大小、文件名和游戏代码匹配平台与 ROM，匹配不明确时再手动选择。同一游戏已有存档时，新导入的文件会单独保存为备份，备注保留原文件名。选中备份后点 **恢复** 可切换进度，恢复前会自动备份当前存档。右键存档可打开所在位置，或确认后移到 Windows 回收站。需要恢复时，在回收站里还原文件。删除前请关闭正在使用该存档的游戏。旧位置的原件会保留，删除后不会自动重新导入。即时存档不参与管理。


**备份存档**　在游戏内保存并关闭模拟器，进入存档管理，右键当前存档选择「备份存档」，可以填写备注。每次备份单独保存。选择备份并确认恢复时，已有存档会先自动备份。即时存档不参与。

**Dolphin 自动过帧**　在按键设置中可以调整静音、命中提示音和 Windows 通知。默认静音并播放命中提示音，通知默认关闭。

选好版本，右键游戏名，点击 **打开存档位置**。更换电池存档前先关闭模拟器并备份原文件。NDS 使用与 ROM 同名的 512 KiB 原始 `.sav` 文件，写回实机尚未验证。

mGBA、melonDS 和随包版 Dolphin 共用 **按键设置**，重启模拟器后生效。NGC 和 3DS 也使用同一个截图键，默认 **F12**。从游戏列表启动时同步，图片由模拟器保存。首次修改 Azahar 的 qt-config.ini 时会在原目录备份为 qt-config.ini.before-pilot。右键游戏名选择 **打开截图位置**。mGBA 和 melonDS 直接写入截图目录，melonDS 保留上下双屏。Pilot 运行时会复制 Dolphin 和 Azahar 的新截图，原图仍保留在模拟器中。melonDS 默认用 Ctrl + F12 撤销读档。

## 构建

需要 Visual Studio 2022（桌面 C++）、.NET Framework 4.8 和 CMake 3.20+。

```powershell
cmake -S . -B build -G "Visual Studio 17 2022" -A x64
cmake --build build --config Release --target portable --parallel
./tools/bundle_melonds.ps1
python tools/bundle_azahar.py
```

melonDS 使用 MSYS2 UCRT64，[依赖列表](.github/workflows/windows.yml)与自动构建一致。本地构建还需准备 [mGBA Qt 前端](docs/mgba.md) 和 [Real96 Dolphin](.github/workflows/windows.yml)。运行 `dist\PokeRNGPilot.exe`，自行添加 ROM。

[第三方项目与许可](CREDITS.md)
