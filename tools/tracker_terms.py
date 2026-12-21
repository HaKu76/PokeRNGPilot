# Chinese labels for the original GBA and NDS tracker data.
# Keep source spellings (including upstream typos) as search aliases.
terms={}
def group(keys,values):
    keys,values=keys.split('|'),values.split('|')
    assert len(keys)==len(values),(keys,values)
    terms.update(zip(keys,values))

group("Roark|Gardenia|Maylene|Wake|Fantina|Byron|Candice|Volkner|Aaron|Bertha|Flint|Lucian|Cynthia",
      "瓢太|菜种|阿李|吉宪|梅丽莎|东瓜|小菘|电次|阿柳|菊野|大叶|悟松|竹兰")
group("Falkner|Bugsy|Whitney|Morty|Chuck|Jasmine|Pryce|Clair|Brock|Misty|Lt. Surge|Erika|Janine|Sabrina|Blaine|Blue|Will|Koga|Bruno|Karen|Lance|Red|Petrel|Archer",
      "阿速|阿笔|小茜|松叶|阿四|阿蜜|柳伯|小椿|小刚|小霞|马志士|莉佳|阿杏|娜姿|夏伯|青绿|一树|阿桔|希巴|梨花|阿渡|赤红|拉姆达|阿波罗")
group("Chili|Cress|Cilan|Lenora|Burgh|Elesa|Clay|Skyla|Brycen|Iris|Shauntal|Marshal|Grimsley|Caitlin|N|Ghetsis|Drayden|Cheren|Roxie|Marlon|Colres|Colress",
      "伯特|寇恩|天桐|芦荟|亚堤|小菊儿|菊老大|风露|哈奇库|艾莉丝|婉龙|连武|越橘|嘉德丽雅|N|魁奇思|夏卡|黑连|霍米加|西子伊|阿克罗玛|阿克罗玛")
group("Route 203|Hearthorne City|Pastoria City|Canalave City|Lab|Azalea Town|Burned Tower|Goldenrod|After Burgh|After Clay|Pre Tubeline|Striaton City|After Elesa|Accumula Town|Nacrene City|Nimbasa City|Chargestone|N's Castle|Floccesy Ranch|Plasma Frigate|Undella Town",
      "203号道路|家缘市|湿原市|水脉市|研究所|桧皮镇|烧焦塔|满金市|战胜亚堤后|战胜菊老大后|圆筒桥前|三曜市|战胜小菊儿后|唐草镇|七宝市|雷文市|电气石洞穴|N的城堡|算木牧场|等离子驱逐舰|涟漪镇")
group("Brawly|Flannery|Norman|Wattson|Roxanne|Winona|Tate & Liza|Wallace|Sidney|Phoebe|Glacia|Drake|Steven|Juan|Lorelei|Agatha|Champion|Jimmy",
      "藤树|亚莎|千里|铁旋|杜娟|娜琪|枫与南|米可利|花月|芙蓉|波妮|源治|大吾|亚当|科拿|菊子|冠军|吉米")
group("matt|archie|shelly|wally|tabitha|maxie|courtney|Giovanni Gym|Giovanni Hideout|Giovanni Silph Co.",
      "海潮|水梧桐|泉|满充|火村|赤焰松|火雁|坂木（道馆）|坂木（基地）|坂木（西尔佛公司）")
group("aroma-lady|twins|lady|rich-boy|sis-and-bro|young-couple|collector|interviewer|expert|ninja-boy|parasol-lady|pokemaniac|kindler|battle-girl|school-kid|sr-and-jr|pkmn-breeder|bug-maniac|guitarist|hex-maniac|gentleman|dragon-tamer|old-couple|unknown",
      "香氛姐姐|双胞胎|千金小姐|富家少爷|姐弟|情侣|收藏家|采访者|达人|忍者小子|撑伞姐姐|宝可梦狂|营火专家|对战少女|小学生|学姐与学妹|宝可梦培育家|昆虫狂|吉他手|灵异迷|绅士|驯龙师|老夫妇|未知训练家")
group("tamer|juggler|engineer|super-nerd|burglar|gamer|rocker|crush-kin|cue-ball|cool-couple|Dojo|crush-girl|painter",
      "驯兽师|杂耍艺人|工程师|理科男|小偷|赌徒|摇滚歌手|格斗兄妹|光头男|精英情侣|格斗道场|格斗少女|画家")
for i in range(1,8):
    terms[f"Rival {i}"]=f"劲敌战 {i}"
    terms[f"Wally {i}"]=f"满充 {i}"

group("Mauville City|Rustboro City|Fortree City|Littleroot Town|Oldale Town|Lavaridge Town|Fallarbor Town|Verdanturf City|Ever Grande City|Pewter City|Lavender Town|Indigo Plateau",
      "紫堇市|卡那兹市|茵郁市|未白镇|古玫镇|釜炎镇|秋叶镇|绿荫镇|彩悠市|深灰市|紫苑镇|石英高原")
group("Prof. Birch's Lab|Pokémon Center|PokéMart|Lavaridge Town PC|Pokémon League PC|Mt. Chimney|Seashore House|Southern Island|Faraway Island|Birth Island|Terra Cave|Marine Cave|Navel Rock Bot|Navel Rock Base|Navel Rock Summit",
      "小田卷博士研究所|宝可梦中心|友好商店|釜炎镇宝可梦中心|宝可梦联盟宝可梦中心|烟囱山|海之家|南方孤岛|遥远的孤岛|诞生之岛|陆之窟|海之窟|肚脐岩底部|肚脐岩下层|肚脐岩顶峰")
group("Dewford Gym|Petalburg Gym|Mauville Gym|Rustboro Gym|Fortree Gym|Mossdeep Gym|Cerulean Gym|Celadon Gym|Fuchsia Gym|Vermilion Gym|Pewter Gym|Saffron Gym|Cinnabar Gym|Viridian Gym",
      "武斗道馆|橙华道馆|紫堇道馆|卡那兹道馆|茵郁道馆|绿岭道馆|华蓝道馆|玉虹道馆|浅红道馆|枯叶道馆|深灰道馆|金黄道馆|红莲道馆|常青道馆")
group("Mom's House|Your Room|Rival's House|Rival's Room|Oak's Lab|Game Corner|Safari Rest House|Saffron City Conn.|Route 21 North|Route 21 South|Indigo Plateau PC",
      "妈妈的家|自己的房间|劲敌的家|劲敌的房间|大木博士研究所|游戏城|狩猎地带休息室|金黄市通道|21号道路北段|21号道路南段|石英高原宝可梦中心")
group("Three Island|Kindle Road|Treasure Beach|Cape Brink|Bond Bridge|Three Isle Port|Resort Gorgeous|Water Labyrinth|Five Isle Meadow|Memorial Pillar|Outcast Island|Green Path|Water Path|Ruin Valley|Canyon Entrance|Sevault Canyon|Tanoby Ruins|Berry Forest|One Island PC|Mt. Ember Base|Mt. Ember Summit|Rocket Warehouse|Pattern Bush|Altering Cave|Icefall Cave|Lost Cave",
      "第三岛|热气之路|宝物海滩|边缘海岬|牵绊桥|第三岛港口|豪华度假村|水之迷宫|第五岛空地|回忆之塔|外岛|绿之步道|水之步道|遗迹山谷|溪谷入口|七宝溪谷|七禾遗迹|树果森林|第一岛宝可梦中心|灯火山山脚|灯火山山顶|火箭队仓库|标志之林|变幻洞窟|冻瀑洞窟|不归之穴")
group("Tanoby Chambers|Monean Chamber|Liptoo Chamber|Weepth Chamber|Dilford Chamber|Scufib Chamber|Rixy Chamber|Viapois Chamber",
      "七禾石室|甲斤石室|乙齐石室|丙曲石室|丁缕石室|戊差石室|己松石室|庚罗石室")
group("Battle Dome L.|Battle Dome Hall|Battle Dome Pre|Battle Dome Room|Battle Frontier E.|Elite Four (Ever Grande City)",
      "对战巨蛋大厅|对战巨蛋会场|对战巨蛋准备室|对战巨蛋对战室|对战开拓区入口|彩悠市四天王")
for n in (124,126,127,128):
    terms[f"Route {n} Water"]=f"{n}号水路"
for key in "Sidney Phoebe Glacia Drake Champion Lorelei Bruno Agatha Lance".split():
    terms[key+"'s Room"]=terms[key]+"的房间"
for key,name in [("Brendan's House","小悠的家"),("May's House","小遥的家"),("Pokémon Center","宝可梦中心"),("Magma Hideout","熔岩队基地"),("Artisan Cave","工匠之穴"),("City Space Center","绿岭宇宙中心"),("Diglett's Cave","地鼠洞穴"),("Poké Mansion","宝可梦屋")]:
    for floor in ("1F","2F","3F","B1F","B2F"):
        terms[key+" "+floor]=name+" "+floor

suffixes=dict(zip("SE.|NE.|SW.|NW.|S-Ext.|N-Ext.|Rooms|Summit|Top|Ext.|Inner|Cpt|Back|Entrance|Steven|Deck|Hall|Uw1|Uw2".split("|"),
                  "东南区|东北区|西南区|西北区|南扩建区|北扩建区|客房|山顶|顶部|外部|内部|船长室|深处|入口|大吾所在处|甲板|大厅|水下一区|水下二区".split("|")))
for i in range(1,5):
    suffixes[f"Hi-{i}"]=f"涨潮区 {i}"
    suffixes[f"Lo-{i}"]=f"退潮区 {i}"

def localize(row):
    a=list(row)
    fields={"R":((2,3),(4,5)), "D":((1,7),(4,8),(3,9)), "T":((3,6),)}
    for source,target in fields.get(a[0],()):
        if target==len(a):a.append("")
        if a[source] in terms:a[target]=terms[a[source]]
        if a[source] and not a[target]:raise ValueError(a)
    if a[0]=="R":
        label=a[3].replace("迷失洞窟","不归之穴").replace("冰冻瀑布洞窟","冻瀑洞窟").replace(" Room "," 房间 ")
        prefix,sep,tail=label.rpartition(" ")
        a[3]=prefix+sep+suffixes.get(tail,tail)
    return a
