# 心金、魂银 · 树才怪

## 36 号道路

取得杰尼龟喷壶后，在挡路的树旁保存游戏。测试从东侧关卡走到树的右侧，向左面对树才怪。未触发战斗时可以稍后再来。这里的流程只验证了首次战斗。

1. 在定点乱数中选择 20 级树才怪，按所选时间启动。在「继续游戏」命中 Seed 后，留意道路上的 NPC。进入对话前，实际帧数可能已经变化。
2. 调查树，选择「是」浇水。继续按 A，直到文字提示树扑了过来。在这句停下，先即时存档。
3. 核对当前帧和目标帧，再点「自动确认」。偏移值为 0。战斗开始后，脚本核对对手的 PID 和六项个体值，命中即暂停，捕捉由你操作。

若已超过目标，读回**对话前**的即时存档或按计划重启。若只想重试最后一次按键，可以读回最后一句的即时存档。测试副本的第 6 帧只适用于这组启动条件。

## 按 A 前的上屏

| 语言 | 心金 | 魂银 |
| --- | --- | --- |
| 日版 | ![日版 K](../assets/guides/IPKJ/static-0-4-12-185.png) | ![日版 G](../assets/guides/IPGJ/static-0-4-12-185.png) |
| 美版 | ![美版 K](../assets/guides/IPKE/static-0-4-12-185.png) | ![美版 G](../assets/guides/IPGE/static-0-4-12-185.png) |
| 美版 Rev 10 | ![美版 Rev 10 K](../assets/guides/IPKE/static-10-4-12-185.png) | ![美版 Rev 10 G](../assets/guides/IPGE/static-10-4-12-185.png) |
| 法版 | ![法版 K](../assets/guides/IPKF/static-0-4-12-185.png) | ![法版 G](../assets/guides/IPGF/static-0-4-12-185.png) |
| 德版 | ![德版 K](../assets/guides/IPKD/static-0-4-12-185.png) | ![德版 G](../assets/guides/IPGD/static-0-4-12-185.png) |
| 意版 | ![意版 K](../assets/guides/IPKI/static-0-4-12-185.png) | ![意版 G](../assets/guides/IPGI/static-0-4-12-185.png) |
| 西版 | ![西版 K](../assets/guides/IPKS/static-0-4-12-185.png) | ![西版 G](../assets/guides/IPGS/static-0-4-12-185.png) |
