# 黑 2、白 2 御三家

## 高台上选球

1. 在高台面对白露，先做游戏内存档。选好目标和时间，按计划启动。进入游戏后核对初始 Seed，**在对话前即时存档并过帧**。此时还没有 C-Gear。
2. 与白露交谈，答应领取宝可梦和图鉴。手形光标最初落在中间的球上。左边是藤藤蛇，中间是暖暖猪，右边是水水獭。
3. 按 A 打开确认框，停在「是」。看上屏核对宝可梦，看下屏核对光标。**当前 PID 帧与目标相同时再点「自动确认」**，偏移值为 0。看到领取文字后，等动画结束，再按一次 A 让队伍更新。

若确认时还差几帧或已超过目标，读回对话前的即时存档，调整开始交谈的时机。没有即时存档时可按计划重启。入队后看实收 PID 和个体值，勿用此时的 PID 帧判断是否错过目标。

## 现场核对 · 日版黑 2 Rev 1

三次从白露面前的游戏内存档进入，个体值帧和偏移值均为 0。点击宝可梦名查看两屏确认画面。

| 宝可梦 | 高台 PID 帧 | 确认时 PID 帧 | 入队后 PID 帧 | 实收 PID | HP / 攻击 / 防御 / 特攻 / 特防 / 速度 |
| --- | ---: | ---: | ---: | --- | --- |
| [藤藤蛇](../assets/guides/IREJ/static-1-0-0-495.png) | 62 | 62 | 64 | 123A6A45 | 13 / 19 / 9 / 24 / 13 / 3 |
| [暖暖猪](../assets/guides/IREJ/static-1-0-1-498.png) | 53 | 55 | 57 | F842C259 | 21 / 24 / 26 / 11 / 9 / 23 |
| [水水獭](../assets/guides/IREJ/static-1-0-2-501.png) | 56 | 56 | 58 | 4D0A944A | 16 / 22 / 14 / 31 / 6 / 26 |

暖暖猪这次从高台到确认多走了 2 帧。另两次没有变化。领取文字出现时队伍仍为空，继续按 A 后三次都比确认时多了 2 帧，实收结果与确认时的预测一致。

这组现场记录覆盖黑 2、白 2 共 12 个版本。从高台到确认画面，36 次中有 21 次 PID 帧未变，6 次增加 1 帧，9 次增加 2 帧。按计划启动时还可能在高台等待过帧，两组记录分开统计。不能把这段变化直接填进偏移值。

同一个初始 Seed `AA53CACFF46452FE` 下，从取名一路走到高台直接选藤藤蛇时，确认时 PID 帧为 4188，实收 PID 为 `3926C55C`，个体值帧为 21。用高台存档重启后，个体值帧为 0。检索时需区分起点。

## 复测

使用高台存档副本，角色和劲敌均为 HAKU。脚本核对存档哈希、空队伍、训练家、按键前的 Seed、入队物种、等级、PID 和个体值。日版使用 Rev 1，其他本地语言使用 Rev 0。每个目标使用一次独立启动。

```powershell
python -B tests/nds_bw2_route.py --save build/nds-lab/IREJ-run/HAKU-before-Bianca.bak IRDJ IREO
python tests/nds_acceptance.py
```

现场记录写到 `build/nds-lab/<ROM 代码>-overlook`，复测不会替换项目中的截图和实测记录。实收核对、自动确认和整条启动流程分开验收。脚本默认关闭 JIT。复测特定记录时查看 `tests/nds-scenes.json` 中的 `jit`，为 true 时加上 `--jit`。改变此设置后应重新读取启动参数并核对初始 Seed。

## 从选球到命中暂停

以下命令额外启动隐藏的自动化面板。测试脚本负责进入游戏、对话和选球。面板使用最终确认时的实际 PID 帧生成目标。先把光标移到「否」，检查没有发送 A，再回到「是」触发自动确认。看到领取文字后由测试脚本继续按 A。面板检查实收记录并发出暂停请求，测试读取模拟帧计数确认游戏已经暂停。

```powershell
./tests/nds-static-route.ps1 -BuildOnly -RunnerName RouteBW2
python -B tests/nds_bw2_route.py --save build/nds-lab/IREJ-run/HAKU-before-Bianca.bak --pilot --jit --slot 1 IRDJ
```

## 从预选时间启动到命中暂停

黑 2、白 2 各 6 个版本，每版 3 只，**36/36 项均按计划启动并命中暂停**。每项核对初始 Seed、最终确认时的 PID 帧、实收 PID 和六项个体值。36 次入队后的 PID 帧均比确认时多 2 帧，个体值帧和偏移值均为 0。

复测脚本在最终确认时存入 Slot 8，按 B 取消，再读回 Slot 8，核对 Seed、PID 帧和队伍。面板在「否」上不按 A，回到「是」后才确认。以下两次暖暖猪的结果来自按计划启动，与上方现场记录分开列出。

| 游戏 | 初始 Seed | 确认时 PID 帧 | 入队后 PID 帧 | 实收 PID |
| --- | --- | ---: | ---: | --- |
| 黑 2 IREJ Rev 1 | `3E667B4C16040440` | 52 | 54 | `34BECDBB` |
| 白 2 IRDJ Rev 1 | `0C9270BD4739D2FF` | 57 | 59 | `75621739` |

复测时先运行上方构建命令。测试程序在高台对话前按目标等待，进入对话后仍要复核最终帧数。超过目标就停止本轮，不会把较晚的结果当作命中。恢复中断的测试会重新检查已有截图。

```powershell
python -B tests/nds_bw2_boot.py IREJ IRDJ
python -B tests/nds_bw2_route.py --save build/nds-lab/IREJ-run/HAKU-before-Bianca.bak --planned --pilot --jit --resume IREJ IRDJ
python -B tests/nds_acceptance.py --collect-planned-starters IREJ IRDJ
```
