# NDS 定点验收

按游戏内剧情顺序测试。每个版本使用独立的电池存档副本和即时存档。新取名统一为 HAKU，已有角色保留原名。区分最早领取时点和能否延后领取。记录触发前的完整画面、实际按键、偏移值、命中后的 PID 和六项个体值。单独验收启动、过帧、自动确认、命中暂停、失败回退与重试。没有实测记录的环节均待验收。

## 本地 ROM 清单

| 游戏 | ROM 代码和 Rev | 版本数 | 定点模板数合计 |
| --- | --- | ---: | ---: |
| 钻石 | ADAJ 0、ADAE 5 | 2 | 52 |
| 珍珠 | APAJ 6、APAE 5 | 2 | 52 |
| 白金 | CPUJ 0、CPUE 0 | 2 | 74 |
| 心金 | IPKJ、IPKF、IPKD、IPKI、IPKS、IPKE 各 0，另有 IPKE 10 | 7 | 392 |
| 魂银 | IPGJ、IPGF、IPGD、IPGI、IPGS、IPGE 各 0，另有 IPGE 10 | 7 | 392 |
| 黑 | IRBJ、IRBF、IRBD、IRBI、IRBS、IRBO 各 0 | 6 | 198 |
| 白 | IRAJ、IRAF、IRAD、IRAI、IRAS、IRAO 各 0 | 6 | 198 |
| 黑 2 | IREJ 1，IREF、IRED、IREI、IRES、IREO 各 0 | 6 | 414 |
| 白 2 | IRDJ 1，IRDF、IRDD、IRDI、IRDS、IRDO 各 0 | 6 | 414 |

运行 `python tests/nds_static.py` 生成 `build/nds-static.csv`。按 ROM 代码、Rev、PF 分类、模板编号和物种区分目标。2,186 项均为计算器检查，包含同一目标的不同版本和模板。四代还需验证「继续游戏」的 Seed 和 Delay，五代还需验证启动参数、PID 帧和个体值帧。

运行 `python tests/nds_acceptance.py` 生成逐项验收表 `build/nds-acceptance.csv`。表中分开记录生成器、等待画面、实收、从启动到命中暂停和读回即时存档重试。心金、魂银的自动确认在选球前结束，实收另测。实收记录来自 `tests/nds-scenes.json`，脚本重新计算 PID 和个体值，并检查截图哈希与默认偏移值。完整流程记录来自 `tests/nds-routes.json`。测试用 ROM、电池存档和即时存档均不随项目分发。

## 御三家

| 游戏 | 何时自动确认 | 实测和注意事项 |
| --- | --- | --- |
| [日版钻石](nds-adaj.md)、[美版钻石](nds-adae.md)、日版珍珠、[美版珍珠](nds-apae.md) | 选中目标，确认光标停在「是」 | 四个版本各三只均已从计划启动验证到实收及自动暂停。进湖和选球由测试脚本操作。 |
| [白金](nds-cpuj.md) | 201 号道路的行李箱内，确认光标停在「是」 | 日美两版六项均已核对计划启动、命中暂停和回退。箱外等待会影响帧数。 |
| [心金、魂银](nds-ipkj.md) | 研究所内面对机器，进入机器之前 | 14 个版本共 42 项。三只同时生成，面板显示各自的 PID 和异色。命中暂停后由用户选球。 |
| [黑、白](nds-irbj.md) | 礼物盒内选中目标，光标停在「是」 | 12 个版本共 36 次实收，领取文字出现后还要按 A 才写入队伍。 |
| [黑 2、白 2](nds-irej.md) | 在高台与白露对话，选球后下屏停在「是」 | 12 个版本共 36 次实收。日版白 2 暖暖猪另测了自动确认、拒绝「否」和命中暂停。 |

## 四代化石与礼物

[化石与礼物的领取位置与等待上屏](nds-sinnoh-gifts.md)列出了每个场景的触发条件、能否延后和重试方法。钻石、珍珠、白金的 42 组化石、4 组小福蛋、2 组波克比蛋、6 组伊布、6 组利欧路蛋和 2 组多边兽均已从「继续游戏」实测到自动确认和命中暂停。每项拒绝过早的按键，手动领取一次，读回 Slot 8，再由程序确认。小福蛋另外核对了「否」光标。队伍满时不会领取。

[心金、魂银的三颗蛋](nds-ipkj.md#桔梗市的三颗蛋)使用独立的领取条件。三个物种共用最后一句台词，仅凭等待上屏无法确定是哪颗蛋。14 个版本共 42 项均已核对领取结果、命中暂停和读回 Slot 8 后重试。

[心金、魂银的玛纳霏蛋和伊布](nds-ipkj.md#桔梗市商店的玛纳霏蛋)均在最后一页对话按 A，偏移值为 0。两处的 NPC 都可能在开始对话前消耗帧数。按 A 后正常消耗 4 帧，核对入队数据。

## 黑、白游走

[7 号道路自动确认与实测记录](nds-bw-roam.md) 单独核对游走记录。生成时宝可梦不在队伍中，路线编号也可能尚未分配。

### 后台测试

测试只运行单独目录中的游戏与存档副本。启动时设置音量 0 和 SDL 无声输出。测试版窗口隐藏，模拟器按键发给本次创建的窗口，截图通过测试会话文件请求。错误写入测试目录，命中后保留暂停，关闭声音和桌面通知。日常启动不传入测试标记。使用 Windows 下的本地测试环境，需要先运行 `tools/patch_melonds.py` 并编译对应的测试用 melonDS。

运行 `./tests/nds-static-route.ps1 -CheckPanel -Version APAJ-6,APAE-5,ADAJ-0,ADAE-5` 可在不启动游戏的情况下检查生成器、时间计划和静音暂停请求。

### 四代御三家的流程回归

在 Windows 下从项目根目录运行以下命令。需要已修补的 melonDS、桌面 DLL、本地 ROM 和对应地点的电池存档副本。脚本校验副本哈希，将 ROM 和电池存档复制到独立目录，检查模拟器存档路径，单独启动隐藏测试进程。测试名称使用原存档已有角色名。

```powershell
.\tests\nds-static-route.ps1 -Version APAJ-6,ADAJ-0 -Delay 1701
.\tests\nds-static-route.ps1 -Version ADAE-5 -Slot 0,1 -Delay 1720
.\tests\nds-static-route.ps1 -Version APAE-5 -Slot 0,1 -Delay 1700
.\tests\nds-static-route.ps1 -Version ADAE-5,APAE-5 -Slot 2 -Delay 1724
.\tests\nds-static-route.ps1 -Version CPUJ-0,CPUE-0 -Delay 1700 -Advances 31
.\tests\nds-static-route.ps1 -Version IPKJ-0,IPKS-0,IPGD-0,IPGE-0,IPGE-10,IPGF-0,IPGI-0,IPGS-0 -Delay 1700
.\tests\nds-static-route.ps1 -Version IPKD-0,IPKE-0,IPKE-10,IPKF-0,IPKI-0 -Delay 1701
.\tests\nds-static-route.ps1 -Version IPGJ-0 -ShinyJohto
python tests/nds_acceptance.py --collect-routes
```

除日版魂银的异色测试外，计划时间为 2026-01-01 10:00:06。上面的 Delay 和白金的第 31 帧仅适用于对应测试存档。测试程序单独创建进程，使用应用的定点生成器、启动计划、按键与结果核对代码，未测试主菜单的启动按钮。

- 钻石、珍珠、白金由脚本走到选球确认画面。核对在地图、选错目标、按 B 取消及光标停在「否」时不会发送 A。分别在选错和错过帧数后读回 Slot 8，再用自动确认领取，核对入队记录和暂停。
- 心金、魂银先检查开着菜单和背对机器时不会发送 A。再测试离开机器和提前打开机器，分别读回 Slot 8。自动确认只打开机器。读取这次自动确认至暂停之间的模拟器输入记录，要求只有一次 A 按下和松开，没有其他按键或触屏输入。逐只核对 PID 和个体值，确认队伍为空、模拟帧停止增长。后续选球由玩家操作。

### 洛托姆

在森之洋馆二楼电视机前面朝上，先在游戏内存档。钻石、珍珠为 Lv.15，需通关并取得全国图鉴。白金为 Lv.20，电视事件不检查这两项条件。能进入房间后可以稍后再调查。测试副本预设了事件条件，未实跑从取得居合斩到进洋馆的剧情。

1. 选「定点乱数 → 定点 → 洛托姆」。调查电视时游戏内时间应在 20:00 至次日 03:59。建议直接选夜间目标，避开时段交界。白天出现普通电视文字时，不要连续按 A。
2. 按计划启动并核对 Seed、Delay。在调查前完成过帧。调查电视，继续到询问是否敲电视，选择「是」。停在主角敲了电视的文字页，先即时存档。
3. 点击「自动确认」。程序在电视前、第一段文字和「是／否」选择页都会拒绝代按。开战后核对洛托姆的 PID、等级与个体值，命中即暂停。捕捉由玩家操作。想调整过帧时，读回调查前的即时存档或重启。

[日版钻石](../assets/guides/ADAJ/static-0-4-2-479.png) · [美版钻石](../assets/guides/ADAE/static-5-4-2-479.png) · [日版珍珠](../assets/guides/APAJ/static-6-4-2-479.png) · [美版珍珠](../assets/guides/APAE/static-5-4-2-479.png) · [日版白金](../assets/guides/CPUJ/static-0-4-3-479.png) · [美版白金](../assets/guides/CPUE/static-0-4-3-479.png)

六版均从走廊进房后保存的副本启动，目标时间 21:00:06。钻石、珍珠实测第 0 帧，白金第 1 帧，偏移值均为 0。每版核对了手动开战、读回 Slot 8 和自动开战后的同一只对手。日版珍珠和白金另测了凌晨可开战、白天只显示普通电视文字。额外过帧和时段交界未实跑。

### 钻石、珍珠、白金 · 游走 · 艾姆利多和克雷色利亚

在目标面前保存游戏，选择「定点乱数 → 游走」。按计划启动并核对 Seed、Delay。查看面板的实际帧数，**剩余 4 帧时调查**。若要用聒噪鸟，在调查之前完成过帧。剩余不足 4 帧时请读回更早的即时存档或重新检索。

| 目标 | 调查后停在哪里 | 白金日版 | 白金美版 |
| --- | --- | --- | --- |
| 艾姆利多 | 立绘出现后按一次 A，停在叫声文字页 | [日版](../assets/guides/CPUJ/static-0-7-0-481.png) | [美版](../assets/guides/CPUE/static-0-7-0-481.png) |
| 克雷色利亚 | 停在立绘页，再按 A 就会开始游走 | [日版](../assets/guides/CPUJ/static-0-7-1-488.png) | [美版](../assets/guides/CPUE/static-0-7-1-488.png) |

钻石、珍珠的立绘与白金不同。请核对当前版本的上屏。

| 游戏 | 艾姆利多 | 克雷色利亚 |
| --- | --- | --- |
| 钻石 | [日版](../assets/guides/ADAJ/static-0-7-0-481.png) · [美版](../assets/guides/ADAE/static-5-7-0-481.png) | [日版](../assets/guides/ADAJ/static-0-7-1-488.png) · [美版](../assets/guides/ADAE/static-5-7-1-488.png) |
| 珍珠 | [日版](../assets/guides/APAJ/static-6-7-0-481.png) · [美版](../assets/guides/APAE/static-5-7-0-481.png) | [日版](../assets/guides/APAJ/static-6-7-1-488.png) · [美版](../assets/guides/APAE/static-5-7-1-488.png) |

「鹦鹉自动过帧」为这两只预留 4 帧。例如打开第一只聒噪鸟的能力查看后还剩 10 帧，只需要再过 6 帧。退出菜单后再核对剩余帧数，避免重复调查。

到对应画面后即时存档，再点击「自动确认」。两者在此处的偏移值均为 0。程序直接读取游走记录核对 PID 和六项个体值，命中暂停，无需追到草丛里开战。已开始游走时请读回生成前的即时存档。

日、美版均使用定位到目标面前的副本，未测试前置剧情。白金两份副本在相同 Seed 070A06BF、Delay 1701 下进入地图时帧数不同。艾姆利多副本从第 0 帧调查，第 4 帧生成 PID 5CFCA0AA。克雷色利亚副本已有艾姆利多游走，从第 1 帧调查，第 5 帧生成 PID 1DB25CFC。钻石、珍珠的测试副本从第 0 帧调查，第 4 帧生成，日版 Delay 1701，美版 Delay 1702。请以自己的实际帧数为准。十二条路线均验证了提前确认拦截、手动生成、Slot 8 回退及自动生成后暂停。

### 白金 · 大木博士首次放出三只游走宝可梦

适用于大木博士已在百代市屋内、尚未首次放出三只宝可梦的存档。在博士面前保存游戏，背包留出领取道具的位置。在「定点乱数 → 游走」中选一只作为核对目标。三只会在同一段对话中生成。

1. 按计划启动并核对 Seed 和 Delay。对话前完成过帧，按面板的按键帧操作。这里无需另外为调查预留 4 帧。
2. 与博士对话，领到道具后听他说明通信进化。停在[日版最后一句](../assets/guides/CPUJ/static-0-7-4-146.png)或[美版最后一句](../assets/guides/CPUE/static-0-7-4-146.png)。此时还没有提到三只鸟的名字。
3. 即时存档，点击「自动确认」。程序读取选中目标的游走记录，核对 PID 和六项个体值。若已经开始游走，请读回生成之前的即时存档。

| 生成顺序 | 目标 | 通常的偏移值 | 以第 1 帧按 A 为例 |
| --- | --- | --- | --- |
| 1 | 火焰鸟 | 0 | 第 1 帧 |
| 2 | 闪电鸟 | 5 | 第 6 帧 |
| 3 | 急冻鸟 | 10 | 第 11 帧 |

游戏为每只宝可梦选择游走路线时可能重抽，影响后续目标。程序检查前面几只的路线选择，预计重抽时会显示多过的帧数并拦截确认。读回最后一句的即时存档会再次遇到相同的重抽。请读回对话前的存档，换一个目标帧再过帧。没有即时存档时，选择新目标后按计划重启。首次放出后再次出现的情况不在此流程内。

测试使用大木博士已在屋内的副本，未覆盖邀请博士的前置剧情。实测 Seed 070A06BF，Delay 1701，进入屋内存档时已有艾姆利多游走。日、美版六条路线都验证了对话前及上一页拦截、手动生成、Slot 8 回退、自动生成和核对后暂停。另在日、美版各实测三组重抽，包括连续重抽两次。程序拦截自动确认后，测试脚本手动按 A 核对实际 PID，再读回 Slot 8，确认同一目标仍被拦截。

| 选中目标 | Seed | Delay | 预计帧 → 实际帧 | 实际 PID |
| --- | --- | --- | --- | --- |
| 闪电鸟 | 070A06C1 | 1703 | 6 → 7 | D594EFA5 |
| 闪电鸟 | 070A141F | 5125 | 6 → 8 | 8B59662A |
| 急冻鸟 | 070A06DB | 1729 | 11 → 12 | DC2BA7AC |

本地测试副本可用时，运行以下命令复测。

```powershell
./tests/nds-static-route.ps1 -BirdRedraw -Gift 145 -Version CPUJ-0,CPUE-0 -Delay 1703 -Advances 6
./tests/nds-static-route.ps1 -BirdRedraw -Gift 145 -Version CPUJ-0,CPUE-0 -Delay 5125 -Advances 6
./tests/nds-static-route.ps1 -BirdRedraw -Gift 144 -Version CPUJ-0,CPUE-0 -Delay 1729 -Advances 11
```

### 钻石、珍珠、白金 · 配信 · 玛纳霏的蛋

测试使用已在祝庆市商店、下一份礼物为玛纳霏的蛋的存档副本。两个模板共用同一等待画面。核对领取时蛋的原始 PID 请选「玛纳霏 #2」。#1 会对符合当前 TID/SID 异色条件的 PID 重新计算，两者在普通样本上可能给出相同结果。命中只确认蛋入队时的 PID 和个体值，未测试从《宝可梦巡护员》传送及交换孵化。

1. 队伍留一个空位，面朝配送员保存游戏。按计划启动后核对 Seed、Delay。店中 NPC 会移动，注意实际帧数。
2. 对话出现收到蛋的提示时再按一次 A，停在配送员的告别语。等整句显示完再对照下表的上屏。此时蛋还没入队。
3. 即时存档，点击「自动确认」。偏移值为 0。错过目标时读回对话前的存档或按计划重启。

| 版本 | 日版 | 美版 |
| --- | --- | --- |
| 钻石 | [Rev 0](../assets/guides/ADAJ/static-0-6-0-490.png) | [Rev 5](../assets/guides/ADAE/static-5-6-0-490.png) |
| 珍珠 | [Rev 6](../assets/guides/APAJ/static-6-6-0-490.png) | [Rev 5](../assets/guides/APAE/static-5-6-0-490.png) |
| 白金 | [Rev 0](../assets/guides/CPUJ/static-0-6-0-490.png) | [Rev 0](../assets/guides/CPUE/static-0-6-0-490.png) |

六版均拦截上一页，手动领取后读回 Slot 8，第 10 帧自动按 A，核对入队结果并暂停。以下为测试副本的实测值。

**#1**

| 版本 | Seed | Delay | PID | 个体值 |
| --- | --- | --- | --- | --- |
| 钻石、珍珠日版和白金日、美版 | 070A06BF | 1701 | 950215CD | 31/8/12/2/24/28 |
| 钻石、珍珠美版 | 070A06C0 | 1702 | 5D3570A5 | 0/20/15/10/26/26 |

**#2** 使用符合领取者异色条件的 PID，逐版验证两个模板的差别。运行路线测试时添加 `-Gift 490 -ManaphyEgg -Advances 10`，按表指定版本和 Delay。

| 版本 | Seed | Delay | PID | 个体值 |
| --- | --- | --- | --- | --- |
| 钻石、珍珠日版 | 270A0B05 | 2795 | 3FC1ECD6 | 10/26/30/22/27/25 |
| 钻石、珍珠美版 | 050A070A | 1776 | DA010915 | 1/19/24/6/20/24 |
| 白金日、美版 | 060A082D | 2067 | 9D30A19B | 4/0/29/22/8/25 |

### 白金 · 配信 · 达克莱伊和谢米

适用于已经能看到目标的存档。先在目标面前保存游戏，核对 Seed 和 Delay，在调查之前完成过帧。按 A 调查，停在下表的文字页，即时存档后再点「自动确认」。过了目标帧时，读回更早的存档。

| 目标 | 等级 | 等待画面 | 日版 | 美版 |
| --- | --- | --- | --- | --- |
| 达克莱伊 | 50 | 水池中，两行省略号 | [日版](../assets/guides/CPUJ/static-0-6-2-491.png) | [美版](../assets/guides/CPUE/static-0-6-2-491.png) |
| 谢米 | 30 | 花丛中，叫声文字 | [日版](../assets/guides/CPUJ/static-0-6-3-492.png) | [美版](../assets/guides/CPUE/static-0-6-3-492.png) |

测试仅在存档副本中设置配信条件和位置。日、美版各两场均验证了调查前拦截、文字页手动开战、Slot 8 回退和自动开战。面板同时核对地图和文字页。偏移值为 0，核对 PID 和六项个体值后自动暂停。实测 Seed 070A06BF、Delay 1701、第 1 帧，四场均为 PID E05C311F，个体值 15/20/4/1/7/11。未覆盖前置剧情。

### 雪峰神殿B5F · 雷吉奇卡斯

首次唤醒前，把雷吉洛克、雷吉艾斯、雷吉斯奇鲁都放进队伍。缺少其中一只时仍然可以读碑文，但不会开战。面板读全队伍后才会提示第一只缺少的宝可梦。已经唤醒过的存档仍以实际叫声画面为准。

从 [B5F 楼梯口下方一格](../assets/guides/APAJ/temple-stairs.png)出发，向左走一格，向下滑到[深色地砖](../assets/guides/APAJ/temple-stone.png)。再向下一格，靠岩石停住。依次向右、上、左、下、右滑行，每次停稳再换方向。到达[雕像下方](../assets/guides/APAJ/temple-under.png)后，向上走三格到[雕像前](../assets/guides/APAJ/temple-statue.png)。

1. 在雷吉奇卡斯正下方面向上保存游戏。核对 Seed 和 Delay，在调查前完成过帧。
2. 调查雕像，读完碑文。[日版省略号](../assets/guides/CPUJ/temple-ellipsis.png)或[美版省略号](../assets/guides/CPUE/temple-ellipsis.png)出现后再按一次 A，等雕像晃动结束，停在下表对应的叫声文字上。
3. 即时存档后点「自动确认」。如已过目标帧，读回较早的存档重试。省略号页会拦截自动确认。

| 游戏 | 等级 | 日版叫声 | 美版叫声 |
| --- | --- | --- | --- |
| 钻石 | 70 | [日版](../assets/guides/ADAJ/static-0-5-11-486.png) | [美版](../assets/guides/ADAE/static-5-5-11-486.png) |
| 珍珠 | 70 | [日版](../assets/guides/APAJ/static-6-5-11-486.png) | [美版](../assets/guides/APAE/static-5-5-11-486.png) |
| 白金 | 1 | [日版](../assets/guides/CPUJ/static-0-5-12-486.png) | [美版](../assets/guides/CPUE/static-0-5-12-486.png) |

六版均用临时队伍从 B5F 楼梯口走到雕像前，保存并重新进入游戏后开战，核对了 PID 和六项个体值。未测试 1F 至 B4F。自动确认另用雕像前的存档副本测试。六版均验证省略号处拦截、手动开战、Slot 8 回退、自动开战及核对 PID 与六项个体值后暂停。钻石、珍珠实测第 0 帧，白金第 1 帧，叫声处偏移值均为 0。日版珍珠、白金另测了缺少雷吉斯奇鲁的情况。

### 白金三神柱

通关后带上符合活动条件的雷吉奇卡斯。在「定点乱数 → 传说」中选择对应的 Lv.30 目标。三处的等待画面都是调查雕像后的叫声。

**进洞先看地面。** 如果没有七个圆点，先退出，确认队伍里有符合活动条件的雷吉奇卡斯，再重新进洞。仅持有普通雷吉奇卡斯无法进入对应遗迹。自动化面板会提示是否走错房间或尚未激活雕像。

| 目标 | 入口位置 | 未满足条件时 |
| --- | --- | --- |
| 雷吉洛克 | [228号道路](../assets/guides/CPUJ/ruins-377-door.png) | [普通房间](../assets/guides/CPUJ/ruins-377-plain.png) |
| 雷吉艾斯 | [天冠山](../assets/guides/CPUJ/ruins-378-door.png) | [普通房间](../assets/guides/CPUJ/ruins-378-plain.png) |
| 雷吉斯奇鲁 | [钢铁岛B3F](../assets/guides/CPUJ/ruins-379-door.png) | [普通房间](../assets/guides/CPUJ/ruins-379-plain.png) |

1. 从入口向上走，踩遍七个圆点。下表是一种走法，方向以画面为准，允许重复踩点。看到[空气变化的提示](../assets/guides/CPUJ/ruins-379-air.png)时先关闭对话。
2. 走到雕像正下方，面向上保存游戏。重新进入后核对 Seed 和 Delay，在调查之前完成过帧。
3. 按 A 调查雕像，停在下表对应的叫声，先即时存档，再点「自动确认」。未命中可读回该即时存档。若读回时已过目标帧，需从更早的位置重试。

| 目标 | 踩点顺序 | 日版叫声 | 美版叫声 |
| --- | --- | --- | --- |
| [雷吉洛克](../assets/guides/CPUJ/ruins-377-start.png) | 从左下向上踩完左列，横穿到右上，向下踩完右列，最后踩中心 | [日版](../assets/guides/CPUJ/static-0-5-0-377.png) | [美版](../assets/guides/CPUE/static-0-5-0-377.png) |
| [雷吉艾斯](../assets/guides/CPUJ/ruins-378-start.png) | 下方、中心、向左走到底，再向右走到底，回中心后向上 | [日版](../assets/guides/CPUJ/static-0-5-1-378.png) | [美版](../assets/guides/CPUE/static-0-5-1-378.png) |
| [雷吉斯奇鲁](../assets/guides/CPUJ/ruins-379-start.png) | 左下、最左、左上、右上、最右、右下、中心 | [日版](../assets/guides/CPUJ/static-0-5-2-379.png) | [美版](../assets/guides/CPUE/static-0-5-2-379.png) |

[雷吉洛克激活提示](../assets/guides/CPUJ/ruins-377-air.png) · [雷吉艾斯激活提示](../assets/guides/CPUJ/ruins-378-air.png)

测试副本用临时队伍成员模拟活动条件。日美版分别从三处洞口外进洞，以相同队伍切换雷吉奇卡斯的活动标记，12 次均在进洞后保存并核对地图编号。踩点和开战使用独立副本。日版逐格踩点，保存于雕像前。日美版均从这些存档重新进入，实测第 1 帧、偏移值 0。未验证活动宝可梦的取得及抵达洞口前的路线。事件条件可对照[雕像脚本](https://github.com/pret/pokeplatinum/blob/main/res/field/maps/iron_ruins/scripts.s)。

### 枪之柱（钻石、珍珠）

钻石选帝牙卢卡，珍珠选帕路奇亚，等级均为 47。首次剧情和再次触发都停在同一句叫声。首次剧情中，博士和助手仍在身后时就可以存档，位置见[钻石](../assets/guides/ADAJ/pillar-before.png)和[珍珠](../assets/guides/APAJ/pillar-before.png)。

1. 在两根柱子中间面向上方，靠近之前先存档。核对 Seed 和 Delay，完成过帧。
2. 向上走，角色会自动走到目标面前。看到下图中的叫声时停手，不要再按 A。
3. 先即时存档，再点「自动确认」。程序核对对手的 PID 和六项个体值，命中后暂停。未命中可读回即时存档核对帧数。如果存档时已过目标，需读更早的存档或重新启动。

[日版钻石](../assets/guides/ADAJ/static-0-5-5-483.png) · [美版钻石](../assets/guides/ADAE/static-5-5-5-483.png) · [日版珍珠](../assets/guides/APAJ/static-6-5-6-484.png) · [美版珍珠](../assets/guides/APAE/static-5-5-6-484.png)

测试副本分别预设博士对话结束后的首次开战进度和再次触发进度，未从赤日战连续跑完前置剧情。分别进入钻石和珍珠的枪之柱，在坐标 (31, 28) 保存。实测走到 (31, 26) 触发事件，停在叫声时 Seed 与出发时一致。四版叫声处的偏移值均为 0。两种进度都验证了第 0 帧手动开战、读回 Slot 8、自动确认、对手 PID 与六项个体值及命中暂停。首次剧情回归在对应版本的测试命令中加 `-FirstPillar`。

### 枪之柱（白金）

两只都是 Lv.70。通关后，在神和镇北边的房子里和[长老](../assets/guides/CPUJ/pillar-elder.png)对话。再从[天冠山六楼出口](../assets/guides/CPUJ/pillar-exit.png)进入枪之柱。入口外观相同，面板会在地图与目标不符时提示并禁用自动确认。

| 想遇到的宝可梦 | 进入前准备 | 等待位置 |
| --- | --- | --- |
| 帝牙卢卡 | 带金刚宝珠，帝牙卢卡事件仍可触发 | [蓝色裂缝](../assets/guides/CPUJ/pillar-blue.png) |
| 帕路奇亚 | 带白玉宝珠。如果两只都还没打，先放下金刚宝珠，队伍中也不要让宝可梦携带它 | [粉色裂缝](../assets/guides/CPUJ/pillar-pink.png) |

两颗宝珠都有且两只均可挑战时，优先出现蓝色裂缝。捕获帝牙卢卡后，[蓝色裂缝仍会留在原地](../assets/guides/CPUJ/pillar-back.png)。沿中央通道向下走，回到[天冠山六楼](../assets/guides/CPUJ/pillar-inside.png)，再从同一洞口返回，走到山顶右侧找[粉色裂缝](../assets/guides/CPUJ/pillar-newtop.png)。在粉色裂缝前重新保存游戏，再为帕路奇亚选择 Seed 和时间。

1. 在裂缝前保存游戏，核对 Seed 和 Delay，在调查前完成过帧。
2. 面向裂缝按 A，读完两页介绍。在是否挑战的选项中手动选「是」。等叫声文字完整出现后停手，先即时存档。
3. 对照下方等待图点「自动确认」。如果点得太早，程序会拦截。命中后暂停，未命中先读回即时存档核对当前帧。

| 目标 | 日版 | 美版 |
| --- | --- | --- |
| 帝牙卢卡 | [叫声](../assets/guides/CPUJ/static-0-5-7-483.png) | [叫声](../assets/guides/CPUE/static-0-5-7-483.png) |
| 帕路奇亚 | [叫声](../assets/guides/CPUJ/static-0-5-8-484.png) | [叫声](../assets/guides/CPUE/static-0-5-8-484.png) |

分段验收使用独立存档副本。日版确认通关后长老对话设置解锁标记，六楼出口分别验证未解锁、两颗宝珠齐全、已捕获帝牙卢卡三种情况。美版验证只带白玉宝珠、两颗都不带、帝牙卢卡事件已结束三种情况。队伍携带判定依据[六楼事件脚本](https://github.com/pret/pokeplatinum/blob/main/res/field/maps/mt_coronet_6f/scripts.s)，未单独实跑。未连续走完神和镇至山顶。日版已从枪之柱入口连续走到蓝色裂缝，捕获帝牙卢卡后折返六楼，重新登顶并触发帕路奇亚战斗。日美版均用折返后队伍已满的副本重新验证帕路奇亚自动确认。

开战测试从各自裂缝前的存档开始。四次验证使用 Seed 070A06BF、Delay 1701，读档到第 1 帧。从调查到叫声处帧数保持不变，偏移值均为 0。已验证介绍两页和挑战选择题的拦截、手动开战、读回 Slot 8、自动开战、对手 PID 和六项个体值及命中暂停。

### 骑拉帝纳（归途洞窟）

在「定点乱数 → 传说」选「骑拉帝纳 (别种形态)」。钻石、珍珠为 Lv.70，白金为 Lv.47。白金另一条同等级的「起源形态」对应不同事件，不能用本页等待图。

1. 走过三间有柱子的房间后，从第三间的另一个出口进入目标房间。确认骑拉帝纳在场，在它正下方面朝上保存游戏。不要只在柱子房存档后反复读档，测试中这样走回了入口。
2. 按计划启动，核对初始 Seed 和 Delay。若要过帧，在对话前完成。按一次 A，停在下方对应的叫声文字页，先即时存档。
3. 点击「自动确认」。程序核对文字后按 A，进入战斗读取对手的种类、等级、PID 和个体值。命中时暂停，捕捉由玩家决定。要调整帧数时，读回对话前的即时存档或重新启动。

[日版钻石](../assets/guides/ADAJ/static-0-5-13-487.png) · [美版钻石](../assets/guides/ADAE/static-5-5-13-487.png) · [日版珍珠](../assets/guides/APAJ/static-6-5-13-487.png) · [美版珍珠](../assets/guides/APAE/static-5-5-13-487.png) · [日版白金](../assets/guides/CPUJ/static-0-5-14-487.png) · [美版白金](../assets/guides/CPUE/static-0-5-14-487.png)

测试副本预设前两根柱子进度和传送目的地，通过游戏载入第三间柱子房，再实际走进目标房间并保存。六版均验证对话前拦截、手动开战、读回 Slot 8、自动开战及命中暂停。钻石、珍珠实测第 0 帧，白金第 1 帧，偏移值均为 0。未实跑完整进洞路线和额外过帧。

### 骑拉帝纳（白金起源形态）

选择「骑拉帝纳 (起源形态)」Lv.47。沿浮台向上走，结束自动出现的对话，在骑拉帝纳正下方面朝上保存游戏。重新进入后先核对当前帧，完成过帧再按 A。停在[日版叫声](../assets/guides/CPUJ/static-0-5-15-487.png)或[美版叫声](../assets/guides/CPUE/static-0-5-15-487.png)，先即时存档，再点「自动确认」。如果已过目标，读回较早的即时存档或重新选目标。

测试副本从骑拉帝纳所在地图的入口开始，未实跑此前的赤日战。两版在 Seed 070A06BF、Delay 1701 下读档到第 12 帧，这是该副本的实测值。叫声处按 A 的偏移值为 0。

### 席多蓝恩

在「定点乱数 → 传说」选择席多蓝恩。钻石、珍珠为 Lv.70，白金为 Lv.50。先完成通关、全国图鉴和严酷山的相关剧情。若最深处没有席多蓝恩，先核对剧情并离开房间再进。看到席多蓝恩后可以先在它正下方面朝上存档。

1. 按计划启动，核对初始 Seed 和 Delay。在对话前完成过帧。
2. 按一次 A，等画面出现下方对应版本的叫声，停在这一页即时存档。
3. 点「自动确认」。开战后程序核对种类、等级、PID 和个体值。命中后暂停，由玩家决定如何捕捉。若要调整帧数，应读回对话前的即时存档。

[日版钻石](../assets/guides/ADAJ/static-0-5-9-485.png) · [美版钻石](../assets/guides/ADAE/static-5-5-9-485.png) · [日版珍珠](../assets/guides/APAJ/static-6-5-9-485.png) · [美版珍珠](../assets/guides/APAE/static-5-5-9-485.png) · [日版白金](../assets/guides/CPUJ/static-0-5-10-485.png) · [美版白金](../assets/guides/CPUE/static-0-5-10-485.png)

测试副本预设剧情条件，实际走出最深处并返回，在席多蓝恩面前用游戏内存档。六版均验证叫声前拦截、手动开战、读回 Slot 8、自动开战及命中暂停。钻石、珍珠第 0 帧，白金第 1 帧，偏移值均为 0。未实跑前置剧情和额外过帧。

### 由克希和亚克诺姆

在「定点乱数 → 传说」中选定 Lv.50 的目标。由克希在睿智湖，亚克诺姆在立志湖。两只的等待位置都是洞内宝可梦的正下方，面朝上。

1. 在对话前保存游戏。按计划启动，核对「继续游戏」时的 Seed 和 Delay。需要过帧时，在对话前完成并核对当前帧。
2. 按一次 A，等上屏显示下表对应的叫声，先即时存档。此时手动再按 A 就会进入战斗。
3. 点「自动确认」。程序核对叫声后按 A，进入战斗读取对手的种类、等级、PID 和个体值。命中后暂停，捕捉由玩家操作。若选错对象，核对目标和等待图。若已过帧，读回过帧前的即时存档或按计划重启。

| 版本 | 由克希 | 亚克诺姆 |
| --- | --- | --- |
| 日版钻石 | [等待上屏](../assets/guides/ADAJ/static-0-5-3-480.png) | [等待上屏](../assets/guides/ADAJ/static-0-5-4-482.png) |
| 美版钻石 | [等待上屏](../assets/guides/ADAE/static-5-5-3-480.png) | [等待上屏](../assets/guides/ADAE/static-5-5-4-482.png) |
| 日版珍珠 | [等待上屏](../assets/guides/APAJ/static-6-5-3-480.png) | [等待上屏](../assets/guides/APAJ/static-6-5-4-482.png) |
| 美版珍珠 | [等待上屏](../assets/guides/APAE/static-5-5-3-480.png) | [等待上屏](../assets/guides/APAE/static-5-5-4-482.png) |
| 日版白金 | [等待上屏](../assets/guides/CPUJ/static-0-5-3-480.png) | [等待上屏](../assets/guides/CPUJ/static-0-5-4-482.png) |
| 美版白金 | [等待上屏](../assets/guides/CPUE/static-0-5-3-480.png) | [等待上屏](../assets/guides/CPUE/static-0-5-4-482.png) |

本轮在存档副本中预设了洞内事件条件，从洞口出去再进入，让游戏加载宝可梦，走到面前使用游戏内存档。未实跑此前的主线剧情。12 项均实测偏移值 0，钻石、珍珠使用第 0 帧，白金使用第 1 帧。每项均验证对话前拦截、手动开战、读回 Slot 8、自动开战和命中暂停。额外过帧未在这组路线中验收。

### 花岩怪

1. 先在 209 号道路确认塔已能触发战斗。测试副本已设置放入道具和地下对话计数达到 32 的条件，未实跑地下交流。
2. 在塔的南侧面朝上。先完成过帧，再按 A 调查。等叫声文字全部显示，留在这一页即时存档。此时再次按 A 会开始战斗。
3. 点击「自动确认」。程序核对叫声画面，读取对手的种类、等级、PID 和个体值，命中后暂停，捕捉由玩家操作。若要调整帧数，读回调查前的即时存档。

六个版本实测均为 Lv.25，偏移值 0。钻石、珍珠验证第 0 帧，白金验证第 1 帧。均测试过调查前拒绝按键、开战后读回 Slot 8、再次触发并核对同一对手。

[日版钻石](../assets/guides/ADAJ/static-0-4-4-442.png) · [美版钻石](../assets/guides/ADAE/static-5-4-4-442.png) · [日版珍珠](../assets/guides/APAJ/static-6-4-4-442.png) · [美版珍珠](../assets/guides/APAE/static-5-4-4-442.png) · [日版白金](../assets/guides/CPUJ/static-0-4-4-442.png) · [美版白金](../assets/guides/CPUE/static-0-4-4-442.png)

### 飘飘球

击败发电厂里的银河队干部后，可在之后的周五到发电厂外找飘飘球。若在周五打完，需等下一个周五。修改启动日期后，从室内走出来刷新地图。不要读回其他日期已经加载室外地图的即时存档。日期条件见[白金室内剧情](https://github.com/pret/pokeplatinum/blob/e57ce1b02786345c7f8f21adde44befb5820a96d/res/field/maps/valley_windworks_building/scripts.s#L96-L114)和[室外事件](https://github.com/pret/pokeplatinum/blob/e57ce1b02786345c7f8f21adde44befb5820a96d/res/field/maps/valley_windworks_outside/scripts.s#L19-L35)。本轮实测为周五出现，未实跑当日击败干部与非周五的反例。

1. 从发电厂门口向下四格、向左两格，面朝下，在飘飘球正上方存档。选「定点乱数 → 定点 → 飘飘球」。钻石、珍珠为 Lv.22，白金为 Lv.15。本轮队首没有同步或迷人之躯。
2. 选周五的时间启动，在「继续游戏」核对 Seed 和 Delay。进地图后看实际帧数，在对话前完成过帧。按 A，等叫声结束，保留文本框。此时先即时存档，再点「自动确认」。偏移值为 0。
3. 命中会在战斗中暂停。只核对新出现的对手，检查物种、等级、PID 和六项个体值。要重试可读回叫声画面的即时存档。若对话前就已错过目标，需读回更早的存档或重新启动。

| 等待画面 | 本次 Delay | 本次按 A 帧数 |
| --- | ---: | ---: |
| [日版钻石](../assets/guides/ADAJ/static-0-4-0-425.png)、[日版珍珠](../assets/guides/APAJ/static-6-4-0-425.png) | 1701 | 0 |
| [美版钻石](../assets/guides/ADAE/static-5-4-0-425.png)、[美版珍珠](../assets/guides/APAE/static-5-4-0-425.png) | 1702 | 0 |
| [日版白金](../assets/guides/CPUJ/static-0-4-1-425.png)、[美版白金](../assets/guides/CPUE/static-0-4-1-425.png) | 1701 | 1 |

测试时间为 2026-01-02 10:00:06。以上数值只对应测试副本。六版分别验证了叫声之前拒绝按键、手动开战、读回 Slot 8、自动开战并暂停。两次对手数据须一致。进入战斗后的 Seed 不用于反推触发帧。复测使用 `tests/nds-static-route.ps1 -Gift 425`，传入对应的 `-Version`、`-Delay` 和 `-Advances`。

### 四代化石与礼物的流程回归

测试脚本只操作独立测试副本，按哈希识别所在位置。单独准备副本时可用 `-Fixture` 指定位置。各目标对应的哈希在 `tests/nds-static-route.ps1`。下列帧数是实测用例，NPC 的移动可能使对话开始时的帧数变化，错过后测试停止。

```powershell
.\tests\nds-static-route.ps1 -Version CPUJ-0,CPUE-0 -Gift 175 -Delay 1700 -Advances 44
.\tests\nds-static-route.ps1 -Version CPUJ-0,CPUE-0 -Gift 133 -Delay 1700 -Advances 26
.\tests\nds-static-route.ps1 -Version ADAJ-0,APAJ-6 -Gift 133 -Delay 1701 -Advances 30
.\tests\nds-static-route.ps1 -Version ADAE-5,APAE-5 -Gift 133 -Delay 1702 -Advances 30
.\tests\nds-static-route.ps1 -Version ADAJ-0,APAJ-6 -Gift 447 -Delay 1701 -Advances 0
.\tests\nds-static-route.ps1 -Version ADAE-5,APAE-5 -Gift 447 -Delay 1702 -Advances 0
.\tests\nds-static-route.ps1 -Version CPUJ-0,CPUE-0 -Gift 447 -Delay 1701 -Advances 1
.\tests\nds-static-route.ps1 -Version ADAJ-0,ADAE-5,APAJ-6,APAE-5 -Gift 440 -Delay 1700 -Advances 30
foreach ($dex in 138,140,142,345,347,408,410) {
    .\tests\nds-static-route.ps1 -Version ADAJ-0,ADAE-5,APAJ-6,APAE-5 -Gift $dex -Delay 1700 -Advances 0
    .\tests\nds-static-route.ps1 -Version CPUJ-0,CPUE-0 -Gift $dex -Delay 1700 -Advances 17
}
foreach ($dex in 175,179,194,218) {
    .\tests\nds-static-route.ps1 -Version IPKJ-0,IPKS-0,IPGD-0,IPGE-0,IPGE-10,IPGF-0,IPGI-0,IPGS-0 -Gift $dex -Delay 1700 -Advances 17
    .\tests\nds-static-route.ps1 -Version IPGJ-0,IPKD-0,IPKE-0,IPKE-10,IPKF-0,IPKI-0 -Gift $dex -Delay 1701 -Advances 17
}
foreach ($delay in 1700,1701) {
    $versions = if ($delay -eq 1700) { 'IPKJ-0','IPKS-0','IPGD-0','IPGE-0','IPGE-10','IPGF-0','IPGI-0','IPGS-0' } else { 'IPGJ-0','IPKD-0','IPKE-0','IPKE-10','IPKF-0','IPKI-0' }
    .\tests\nds-static-route.ps1 -Version $versions -Gift 175 -Delay $delay -Advances 17 -RepeatAide
}
.\tests\nds-gift-egg4.ps1
python tests/nds_acceptance.py --collect-routes
```

白金头盖龙另有第 11 帧的记录。复活化石的回归存档已在柜台前，脚本在副本中只切换待领种类与校验值。心金、魂银的短语输入使用 TID 15333 对应的测试存档，按键序列只供测试，实际使用由玩家输入。

## 珍珠 APAJ Rev 6

从已有电池存档的「继续游戏」进入神事湖畔。跟随同伴进湖，剧情结束后在箱子里选球。看到宝可梦和「この ポケモンに しますか？」时，光标停在「はい」。按 B 可返回重选。选球和确认领取分两次按 A。

| 目标 | 确认画面 | 最后按键 | 偏移值 | 现场结果 |
| --- | --- | --- | --- | --- |
| 草苗龟 | static-6-0-0-387.png | A | 0 | Seed 040A029D，PID 3885A77D，25/16/19/26/28/20 |
| 小火焰猴 | static-6-0-1-390.png | A | 0 | Seed 040A0291，PID 18E69231，20/1/18/24/18/6 |
| 波加曼 | static-6-0-2-393.png | A | 0 | PID 和个体值一致 |

波加曼实测使用 TID 59476、SID 15168，按 A 前两次读取 Seed 均为 070A1105。第 0 帧预测和队伍首位实收均为 Lv.5、PID 6A067F57、个体值 31/3/0/31/12/11（HP、攻击、防御、特攻、特防、速度）。第 1 帧 PID 不同。另用 Delay 1701 实测从计划启动至波加曼入队，命中 Seed 070A06BF、PID D788C40D，应用自动暂停。

三只分别在独立进程从电池存档副本进入，确认后读取队伍首位，实际 PID 和六项个体值均符合按键前第 0 帧。另测过按 B 取消和切换选球。钻石、珍珠四个版本使用同一份日版珍珠的早期存档副本；白金另用 HAKU 开档。

## 心金、魂银游戏城

[操作步骤与上屏截图](nds-ipkj.md#游戏城)。满金市使用日版地图 183、其他版本地图 536，玉虹市使用地图 382。对照脚本中的待发奖品和等级，并验证上一页不能触发。手动兑换后读回 Slot 8，再自动兑换，核对 PID、个体值与暂停状态。生成消耗 4 次 RNG 调用，按键偏移值为 0。

满金市复测用 `-Gift 63`、`-Gift 23`（心金）、`-Gift 27`（魂银）或 `-Gift 147`。玉虹市复测用 `-Celadon` 搭配 `-Gift 122`、`-Gift 133` 或 `-Gift 137`，单独记录日志，避免与其他来源的伊布和多边兽混用。逐版本结果以 `tests/nds-routes.json` 为准。
