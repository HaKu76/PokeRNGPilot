# 3DSTimeFinder 试用

在游戏列表中选择第六、七世代正传，点击工具区的 **3DSTimeFinder**，也可以从游戏右键菜单打开。也可在仓库根目录用 Windows PowerShell 离线启动，参数可选 XY、ORAS、SM、USUM。

```powershell
powershell.exe -NoProfile -File .\Pilot.ps1 -TimeFinder USUM
```

## 先复现一组 6V

以下为算法测试数据，无需打开游戏。启动时间设为 2000-01-01 00:00:00，秒数填 1，初始帧填 0，保底 31 个数填 3，至少 31 个数填 6。参数均为示例，不能直接当作本机实测值。

| 版本 | 参数 | 最大帧数 | Seed | EC | PID |
|---|---|---:|---|---|---|
| XY | Save Variable 0，Time Variable 1571（十六进制） | 96582 | 00001571 | F2B57DA3 | E2F97071 |
| USUM | Tick 043B1CF3（十六进制），偏移值 56 ms | 116452 | 3430E321 | 17DD3673 | 74596E50 |

## 从已测 Seed 复现

以下结果来自随包 Azahar 2127.1.1 的隔离测试。使用 100% CPU 时钟、新建的模拟器用户目录和已安装的游戏更新，无 3GX 插件或玩家存档，冷启动时不按键。表中的 Seed 是实际读取值，6V 是按保底 3 项、单次 PID 生成计算的候选，尚未通过游戏内领取验证。

| 游戏 | 启动时间 | Seed | 6V 候选的 EC 帧数 |
|---|---|---|---:|
| 究极之日、究极之月 | 2025-01-01 12:34:56 | B3A89151 | 7352 |
| 究极之日 | 2025-01-01 12:35:56 | F08774D7 | 35176 |
| 太阳、月亮 | 2025-01-01 12:34:56 | B0A73F5C | 38421 |

1. 在游戏列表打开对应版本的 3DSTimeFinder。填入记录的启动时间，勾选 **按 Seed 检索**，输入十六进制 Seed。也可以先按启动时间启动，再点 **Azahar RPC** 读取本机的 Seed。
2. 将初始帧设为 805，最大帧数设为 50000，保底 31 个数设为 3，至少 31 个数设为 6。点 **检索**。按 Seed 检索只算这一条 RNG 序列，不会验证输入的时间是否与 Seed 对应。
3. 选择一行，退出当前游戏后点 **按所选时间启动**。再点 **Azahar RPC** 对照实际 Seed。如果不一致，先在相同设置下记录本机结果，不要沿用原来的候选。
4. 跨秒检索需要取消勾选 **按 Seed 检索**，并使用另行验证过的 Tick 和偏移值。随附的旧版 Citra 参数不能直接复现上表。

## 在 Azahar 核对

1. 在设置区填写启动时间，点击 **按启动时间启动**。从 PowerShell 单独打开时，请手动在模拟器里设置相同的固定 RTC。参考版本为 XY 1.5、ORAS 1.4、SM 1.2、USUM 1.2。只打开一个启用 RPC 的 Azahar 实例。支持 v2 和旧版 v1。
2. 输入同一启动时间。点击 Azahar RPC 读取一次，程序会核对 Seed 与 MT 或 SFMT 状态，最多查到 100 万 RNG 帧数。若状态持续变化，可暂停后重试。也可手填初始 Seed。六代沿用 CitraRNG 的补丁地址。无补丁时可以选中检索结果或手填 Seed，用实际 MT 状态核对候选。未匹配不会报告成功。
3. 六代需确认 Save Variable，成功读取时会自动填入。点击校准推算 Time Variable。七代可参考 PokeReader 的 Seed ticks、Seed date、Seed time、Time offset。校准从 Tick 和偏移值两侧查找，只有一个结果时才更新参数。初次可小范围尝试，必要时将 Tick ± 扩大到 50000000，耗时可能很长。若有多解可缩窄范围。更换模拟器或插件配置后应重新核对。
4. 用另一次固定 RTC 启动验证。将秒数填 1，两个帧数均填 0，至少 31 个数填 0，点击检索，再读取状态核对 Seed。若有夏令时差异，检查相差一小时的时间。确认后点 **保存参数**，下次打开同一版本时会自动载入。
5. 设定秒数和帧数区间，按目标调整保底和最低 31 个数。六项个体值分别设置最小值和最大值。按启动时间、帧数顺序最多返回 500 条。选中结果，关闭当前游戏后点 **按所选时间启动**。进入游戏后点击 Azahar RPC 核对 Seed 和距 EC 的帧数。

仅从 3DSTimeFinder 启动时，程序才会临时固定 RTC、将模拟器初始 Tick 设为 0 并开启 Force deterministic async operations。模拟器退出时恢复这些配置。模拟器初始 Tick 和游戏生成 Seed 时的 Tick 是两个不同的值。如果启动器异常退出，下次通过本软件启动 Azahar 时会先恢复。此功能不修改 Windows 系统时间。RPC 仅用于读取，不写入游戏内存。

## 适用范围

仅算从 EC 开始、一次 PID 生成、无固定单项个体值的普通定点乱数。未处理闪光锁、额外 PID 判定、同步前置消耗、NPC、Timeline 和 Delay。EC 对应的 RNG 帧数不能直接用于按 A。六代和七代分别使用 MT 和 SFMT64，游戏内结果仍待实测。

## 参考

- [Azahar 初始化 Tick 的实现](https://github.com/azahar-emu/azahar/blob/2127.1.1/src/core/core_timing.cpp) 与 [异步文件读取计时](https://github.com/azahar-emu/azahar/blob/2127.1.1/src/core/hle/service/fs/file.cpp)。
- [Gen 7 Initial Seed RNG](https://gist.github.com/zaksabeast/49e11ff55c63fe528792eaca6a40afd7) 对 Citra 启动时间和 Tick 波动的记录。

- [3DSTimeFinder 99f4015](https://github.com/Admiral-Fish/3DSTimeFinder/tree/99f4015/Source/Core) 的启动时间、校准与定点检索逻辑。
- [3DSRNGTool_CHN 359bdd7](https://github.com/HaKu76/3DSRNGTool_CHN/tree/359bdd7/3DSRNGTool) 的定点生成顺序与同步处理。
- [CitraRNG a44530b](https://github.com/Admiral-Fish/CitraRNG/tree/a44530b) 与 [PokeReader c861159](https://github.com/zaksabeast/PokeReader/tree/c861159/src/games) 的内存布局及状态比对。六代 TinyMT 另参考 [TinyFinder 上游](https://github.com/Bambo-Rambo/TinyFinder)，本窗口未实现 TinyMT 检索。
- Pokémon RNG 的 [SM 时间教程](https://www.pokemonrng.com/zh-emulator-sm-time-finder/)、[USUM 时间教程](https://www.pokemonrng.com/zh-emulator-usum-time-finder/) 与 [USUM 定点教程](https://www.pokemonrng.com/retail-usum-stationary/)。
