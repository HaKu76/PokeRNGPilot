# 黑 2、白 2 御三家

## 高台上选球

在高台面对白露时先做游戏内存档。若按选定时间启动，进入游戏后再做一次即时存档，留作对话前的回退点。与白露交谈，答应领取宝可梦和图鉴。手形光标落在中间的球上后，左边是藤藤蛇，中间是暖暖猪，右边是水水獭。

按 A 打开确认框，停在「是」。看上屏核对宝可梦，看下屏核对光标。此时检查 **当前 PID 帧**。帧数已到目标再点 **自动确认**。如果超出目标，读回对话前的即时存档，或重新选择可到达的目标。收到宝可梦的文字出现后，等动画结束，再按 A 让队伍更新。

## 日版黑 2 Rev 1

三次从白露面前的游戏内存档进入，个体值帧和偏移值均为 0。点击宝可梦名查看两屏确认画面。

| 宝可梦 | 高台 PID 帧 | 确认时 PID 帧 | 入队后 PID 帧 | 实收 PID | HP / 攻击 / 防御 / 特攻 / 特防 / 速度 |
| --- | ---: | ---: | ---: | --- | --- |
| [藤藤蛇](../assets/guides/IREJ/static-1-0-0-495.png) | 62 | 62 | 64 | 123A6A45 | 13 / 19 / 9 / 24 / 13 / 3 |
| [暖暖猪](../assets/guides/IREJ/static-1-0-1-498.png) | 53 | 55 | 57 | F842C259 | 21 / 24 / 26 / 11 / 9 / 23 |
| [水水獭](../assets/guides/IREJ/static-1-0-2-501.png) | 56 | 56 | 58 | 4D0A944A | 16 / 22 / 14 / 31 / 6 / 26 |

暖暖猪这次从高台到确认多走了 2 帧。另两次没有变化。领取文字出现时队伍仍为空，继续按 A 后三次都比确认时多了 2 帧，实收结果与确认时的预测一致。

黑 2、白 2 共 12 个版本的 36 次实收中，从高台到确认画面有 21 次 PID 帧未变，6 次增加 1 帧，9 次增加 2 帧。不能把这段变化直接填进偏移值。36 次入队后的 PID 帧均比确认时多 2 帧。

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
./tests/nds-static-route.ps1 -BuildOnly
python -B tests/nds_bw2_route.py --save build/nds-lab/IREJ-run/HAKU-before-Bianca.bak --pilot --jit --slot 1 IRDJ
```

日版白 2 暖暖猪的回退测试中，初始 Seed 为 `3E667B4C16040440`。在 PID 帧 52 存入 Slot 8，按 B 取消，再读回 Slot 8，核对 Seed、PID 帧和队伍。面板拒绝了「否」，回到「是」后确认成功，入队时 PID 帧为 54，实收 PID 为 `34BECDBB`，个体值帧为 0，模拟帧停在 4847。此次测试使用现场目标，预选时间启动仍需单独验收。

核对日版白 2 三只御三家的完整记录时，先运行上方构建命令，再执行以下命令。恢复中断的测试会重新检查已有截图。

```powershell
python -B tests/nds_bw2_route.py --save build/nds-lab/IREJ-run/HAKU-before-Bianca.bak --pilot --jit --resume IREJ
python -B tests/nds_acceptance.py --collect-starters5 IREJ
```
