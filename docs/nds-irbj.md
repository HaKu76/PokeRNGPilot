# 黑白御三家

以下按日版黑 IRBJ Rev 0 的画面说明。其他语言的确认画面见文末，点击对应的 PID 可查看。

## 从礼物盒前开始

1. 用尚未领取御三家的存档进入「继续游戏」。这份存档还没有聒噪鸟。到房间后先核对实际 PID 帧，再决定要不要存档过帧。打开礼物盒后就不能再通过菜单存档。
2. 要过帧时，按 X 打开菜单，确认光标停在「レポート」。这次实测第一次按 ↓ 只选中背包，第二次才到「レポート」。确认存档前先备份，游戏内存档会覆盖原进度。
3. 面向礼物盒按 A，读完信。三颗球出现后，等手形光标落到中间的球。没有光标时可按 A 聚焦。向左选藤藤蛇，中间选暖暖猪，向右选水水獭。
4. 按 A 打开确认框。上屏核对目标，下屏停在「はい」，先即时存档。下面的偏移值对应这个画面上按 A。
5. 看到「手に入れた！」后，等动画结束再按 A。过早按下可能没有反应。此时以队伍里新加入的宝可梦为准，核对 PID 和个体值。若错过目标，读回本次启动后、目标帧之前的即时存档，或按原计划重启。

## 三次独立领取

测试使用同一份早期电池存档的副本，TID 02175、SID 20937。每只单独启动，均未额外存档。三次的个体值帧均为 0，偏移值均为 0，实收等级均为 5。个体值按 HP、攻击、防御、特攻、特防、速度排列。

| 目标与等待画面 | 初始 Seed | PF 初始帧 | 按 A 时 PID 帧 | 入队后 PID 帧 | 实收 PID | 个体值 |
| --- | --- | ---: | ---: | ---: | --- | --- |
| [藤藤蛇](../assets/guides/IRBJ/static-0-0-0-495.png) | BCF981559C71F43A | 51 | 52 | 54 | 3B52355C | 4/9/26/1/15/5 |
| [暖暖猪](../assets/guides/IRBJ/static-0-0-1-498.png) | AC846DF317A9262C | 51 | 52 | 54 | BD872EC0 | 3/14/27/3/9/18 |
| [水水獭](../assets/guides/IRBJ/static-0-0-2-501.png) | 242B33AB0FF37099 | 45 | 46 | 48 | 93E66724 | 12/25/11/27/13/1 |

这份存档进房间时已经比 PF 初始帧多 1 帧。从房间、选球到出现领取文字，实时 Seed 与 PID 帧均保持不变。队伍写入后 PID 帧前进 2 帧。按 A 时的 PID 帧与实收 PID、六项个体值完全一致。

另用独立副本复测暖暖猪对应的初始 Seed。打开菜单仍为第 52 帧，游戏内存档一次后到第 53 帧，实时 Seed 从 59E005067D41ED70 变为 BD862EC0714A3BF3，电池存档也已更新。这次测试只测了存档过帧。

领取前在「是」处即时存档。若选错可按 B 返回，读回即时存档后核对当前 PID 帧和下屏光标。确认目标无误再点「自动确认」。看到领取文字后继续按 A，待队伍更新后核对结果。入队时 PID 帧前进 2 帧，是否命中以实收 PID 和个体值为准。

## 各版本等待画面与实收 PID

下表覆盖本机黑白的 12 份 Rev 0 ROM。每个目标都重新启动对应版本，使用同一份日版黑早期存档的独立副本。36 次领取分别核对了实时 Seed、等级、PID 和六项个体值。每次在确认框选中肯定答复后按 A，偏移值均为 0。此次存档在所有版本进房间时都已比 PF 初始帧多 1 帧。其他存档请以进房间后读取的实际帧数为准。

| 语言 | 版本 | 藤藤蛇 | 暖暖猪 | 水水獭 |
| --- | --- | --- | --- | --- |
| 日语 | 黑 IRBJ | [3B52355C](../assets/guides/IRBJ/static-0-0-0-495.png) | [BD872EC0](../assets/guides/IRBJ/static-0-0-1-498.png) | [93E66724](../assets/guides/IRBJ/static-0-0-2-501.png) |
| 日语 | 白 IRAJ | [45140BA9](../assets/guides/IRAJ/static-0-0-0-495.png) | [649DF892](../assets/guides/IRAJ/static-0-0-1-498.png) | [E59B7C06](../assets/guides/IRAJ/static-0-0-2-501.png) |
| 英语 | 黑 IRBO | [75A920A1](../assets/guides/IRBO/static-0-0-0-495.png) | [B3149A54](../assets/guides/IRBO/static-0-0-1-498.png) | [E249EB5B](../assets/guides/IRBO/static-0-0-2-501.png) |
| 英语 | 白 IRAO | [7BA689B4](../assets/guides/IRAO/static-0-0-0-495.png) | [C64AED74](../assets/guides/IRAO/static-0-0-1-498.png) | [C8DFE990](../assets/guides/IRAO/static-0-0-2-501.png) |
| 德语 | 黑 IRBD | [1FD605E5](../assets/guides/IRBD/static-0-0-0-495.png) | [64DBF450](../assets/guides/IRBD/static-0-0-1-498.png) | [F0C6A234](../assets/guides/IRBD/static-0-0-2-501.png) |
| 德语 | 白 IRAD | [6CBF6CED](../assets/guides/IRAD/static-0-0-0-495.png) | [9C666F5B](../assets/guides/IRAD/static-0-0-1-498.png) | [D29E25D7](../assets/guides/IRAD/static-0-0-2-501.png) |
| 法语 | 黑 IRBF | [ACED5B13](../assets/guides/IRBF/static-0-0-0-495.png) | [79029FCA](../assets/guides/IRBF/static-0-0-1-498.png) | [53B27526](../assets/guides/IRBF/static-0-0-2-501.png) |
| 法语 | 白 IRAF | [36B5CD4C](../assets/guides/IRAF/static-0-0-0-495.png) | [2C7C712F](../assets/guides/IRAF/static-0-0-1-498.png) | [290EBF10](../assets/guides/IRAF/static-0-0-2-501.png) |
| 意大利语 | 黑 IRBI | [3017DAC9](../assets/guides/IRBI/static-0-0-0-495.png) | [DEDC01FC](../assets/guides/IRBI/static-0-0-1-498.png) | [7612A168](../assets/guides/IRBI/static-0-0-2-501.png) |
| 意大利语 | 白 IRAI | [70A6D107](../assets/guides/IRAI/static-0-0-0-495.png) | [AE36EDF9](../assets/guides/IRAI/static-0-0-1-498.png) | [0074A79A](../assets/guides/IRAI/static-0-0-2-501.png) |
| 西班牙语 | 黑 IRBS | [FFFBA93E](../assets/guides/IRBS/static-0-0-0-495.png) | [F608F8E4](../assets/guides/IRBS/static-0-0-1-498.png) | [6CD40B1A](../assets/guides/IRBS/static-0-0-2-501.png) |
| 西班牙语 | 白 IRAS | [B5554DA8](../assets/guides/IRAS/static-0-0-0-495.png) | [310CC443](../assets/guides/IRAS/static-0-0-1-498.png) | [0F24C71F](../assets/guides/IRAS/static-0-0-2-501.png) |

## 复测

在 Windows 项目根目录运行，需要 64 位 Python、Pillow 和已构建的 `dist`。默认离线检查 36 张确认画面与对应的生成器结果，并核对错误 PID、个体值和 Seed 能否被拒绝。此模式不读取 ROM 和存档。

```powershell
python -B tests/nds_bw_route.py
```

要实跑日版黑藤藤蛇，把示例中的路径换成本次测试使用的早期存档副本。脚本只接受这份与记录相符的存档，其 SHA-256 为 `2ed77130f474eb6942bfcd24124f2881d91346676a65ad8da6c362ad0c7958fb`。ROM 和存档须在本地准备。

```powershell
python -B tests/nds_bw_route.py --live --save "early.sav" --code IRBJ --dex 495
```

验证日版黑三只御三家的自动确认、Slot 8 回退和命中暂停时使用以下命令。测试从隔离副本启动，按实际初始 Seed 核对目标。应用内预选时间启动需另外测试。

```powershell
./tests/nds-static-route.ps1 -BuildOnly -RunnerName RouteBW
python -B tests/nds_bw_route.py --live --pilot --save "early.sav" --code IRBJ
python -B tests/nds_acceptance.py --collect-starters5 IRBJ
```

`--rom-dir` 默认指向项目的 `roms`。可重复指定 `--code` 或 `--dex`。两者均省略时，逐个启动 12 版各 3 次。每次在独立临时目录中复制运行库、模拟器、ROM 和存档，静音加速运行。脚本通过后台截图核对房间、确认框和领取文字，检查实际入队结果，退出时只关闭本次实例并清理该临时目录。
