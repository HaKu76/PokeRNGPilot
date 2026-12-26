"""Export upstream Ironmon tracker reference tables. Requires lupa."""
from pathlib import Path
from lupa import LuaRuntime
from tracker_terms import localize
import gzip
import csv
from collections import defaultdict
locations=defaultdict(dict)
with open("work/pokeapi-data/data/v2/csv/location_names.csv",encoding="utf8") as f:
    for line in csv.DictReader(f):
        locations[line["location_id"]][line["local_language_id"]]=line["name"]
translated={a["9"]:a["12"] for a in locations.values() if a.get("9") and a.get("12")}
translated.update({
    "Abandoned Ship":"弃船","Aqua Hideout":"海洋队基地","Artisan Cave":"工匠之穴",
    "Cave of Origin":"觉醒祠堂","Cerulean Cave":"华蓝洞窟","Elite Four (Ever Grande City)":"彩悠市四天王",
    "Elite Four (Indigo Plateau)":"石英高原四天王","Granite Cave":"石之洞窟","Icefall Cave":"冻瀑洞窟",
    "Lavaridge Gym":"釜炎道馆","Lost Cave":"不归之穴","Magma Hideout":"熔岩队基地",
    "Meteor Falls":"流星瀑布","Mirage Tower":"幻影之塔","Mt. Moon":"月见山","Mt. Pyre":"送神山",
    "Navel Rock":"肚脐岩","New Mauville":"新紫堇","Oceanic Museum":"海之科学博物馆",
    "Poké Mansion (Cinnabar)":"红莲岛宝可梦屋","Pokémon Tower":"宝可梦塔","Rock Tunnel":"岩山隧道",
    "Rocket Hideout":"火箭队基地","Ruby Path":"红宝石之路","S.S. Anne":"圣特安努号",
    "S.S. Tidal":"破浪号","Safari Zone":"狩猎地带","Seafloor Cavern":"海底洞窟",
    "Seafoam Islands":"双子岛","Shoal Cave":"浅滩洞穴","Silph Co.":"西尔佛公司","Sky Pillar":"天空之柱",
    "Sootopolis Gym":"琉璃道馆","Space Center":"宇宙中心","Summit Path":"山顶之路",
    "Tanoby Chambers":"七禾石室","Trainer Tower":"训练家之塔","Trick House":"戏法屋",
    "Victory Road":"冠军之路","Weather Institute":"天气研究所",
    "cooltrainer":"精英训练家","swimmer-m":"泳裤小伙子","swimmer-f":"比基尼姐姐",
    "team-rocket-grunt":"火箭队手下","bird-keeper":"鸟类飞行员","picnicker":"野餐女孩",
    "psychic":"超能力者","fisherman":"垂钓者","youngster":"短裤小子","lass":"迷你裙",
    "hiker":"登山男","beauty":"大姐姐","bug-catcher":"捕虫少年","team-aqua-grunt":"海洋队手下",
    "triathlete":"铁人三项运动员","blackbelt":"空手道王","camper":"露营少年","team-magma-grunt":"熔岩队手下",
    "sailor":"水手","biker":"飙车族","channeler":"祈祷师","pkmn-ranger":"宝可梦巡护员",
    "tuber":"泳圈小孩","scientist":"研究员","pokefan":"宝可梦发烧友","ruin-maniac":"遗迹迷",
    "Gym Leaders":"道馆馆主","Elite 4":"四天王与冠军","Johto Gyms":"城都道馆","Kanto Gyms":"关都道馆",
    "Team Plasma":"等离子队","Elite 4 / Bosses":"四天王与首领","Cheren":"黑连","Bianca":"白露",
    "Barry":"阿驯","Hugh":"修","Silver":"小银"
})

gba=Path("work/iron/ironmon_tracker/data")
nds=Path("work/ndstracker/ironmon_tracker/constants")
def save(code,rows):
    data="\n".join("\t".join(map(str,localize(row))) for row in rows)
    if code in ("AXV","AXP","BPE","BPR","BPG"):
        from tracker_gba_routes import reconcile
        data=reconcile(code,data)
    (Path("assets/ironmon")/("routes"+code+".gz")).write_bytes(gzip.compress(data.encode(),mtime=0))
    print(code,len(rows))

for code,color,game,group in [('AXV','Ruby',1,'RS'),('AXP','Sapphire',1,'RS'),('BPE','Emerald',2,'Emerald'),('BPR','FireRed',3,'FRLG'),('BPG','LeafGreen',3,'FRLG')]:
    lua=LuaRuntime()
    lua.execute("Constants={BLANKLINE=''}; Utils={inlineIf=function(a,b,c) if a then return b else return c end end}; GameSettings={}")
    env=lua.globals()
    env.GameSettings.game=game
    env.GameSettings.versioncolor=color
    for file in ('RouteData','TrainerData'):
        lua.execute((gba/(file+".lua")).read_text(encoding="utf-8-sig"))
    routes=env.RouteData
    trainers=env.TrainerData
    if game==3:routes.setupRouteInfoAsFRLG()
    else:routes.setupRouteInfoAsRSE()
    trainers["setupTrainersAs"+("RubySapphire" if game==1 else group)]()
    # FRLG 666 is class 73, overlapping Beauty and BirdKeeper in the upstream ranges.
    if game == 3:
        env.TrainerData.Trainers[666]["class"] = env.TrainerData.Classes.Beauty
    tiles=lua.execute((gba/(group+"TrainerRouteData.lua")).read_text(encoding="utf-8-sig"))
    labels={n:key for key,ids in trainers.CommonTrainers.items() for n in ids.values()}
    index=routes.getIndexForGameVersion()
    def value(x):
        return x if isinstance(x,(int,float)) else x[index] if x else 0
    result=[]
    for area,entry in sorted(routes.Info.items()):
        if not entry.name:continue
        result.append(("R",area,entry.name,entry.area.name if entry.area else ""))
        for kind in routes.OrderedEncounters.values():
            if not entry[kind]:continue
            for row in entry[kind].values():
                pid=value(row.pokemonID)
                if pid and 0<pid<=386:
                    result.append(("W",area,kind,pid,value(row.minLv),value(row.maxLv),round(value(row.rate)*100,3)))
        positions={tile.id:(tile.x,tile.y) for tile in tiles[area].values()} if tiles[area] else {}
        ids=list(entry.trainers.values()) if entry.trainers else []
        for tid in dict.fromkeys(ids+list(positions)):
            if tid<=0:continue
            tr=trainers.Trainers[tid]
            name=labels.get(tid) or (tr["class"].filename if tr and tr["class"] else "")
            valid=tid in ids and tr is not None and tid < (693 if game==1 else 864 if game==2 else 768)
            result.append(("T",area,tid,name,*positions.get(tid,("","")),int(valid),tr.whichRival if tr and tr.whichRival else ""))
    stem="frlg" if game==3 else "e" if game==2 else "rs"
    def places(lang):
        return dict(x.split(",",1) for x in Path("assets/gen3",stem+"_"+lang+".txt").read_text(encoding="utf-8-sig").splitlines() if "," in x)
    zh=places("zh")
    names={name:zh[i] for i,name in places("en").items() if i in zh}
    for i,row in enumerate(result):
        if row[0]=="R":
            title=names.get(row[2],translated.get(row[2],""))
            region=translated.get(row[3],"")
            if not title and region and row[2].startswith(row[3]+" "):
                title=region+row[2][len(row[3]):]
            result[i]=(*row[:3],title,row[3],region)
        elif row[0]=="T":result[i]=(*row[:6],translated.get(row[3],""),*row[6:])
    save(code,result)
lua=LuaRuntime()
lua.execute((nds/"TrainerData.lua").read_text(encoding="utf-8-sig"))
for key,data in lua.globals().TrainerData.TRAINERS.items():
    code=key.to_bytes(4,"little")[:3].decode()
    rows=[]
    for group in data.IMPORTANT_GROUPS.values():
        for stage in range(1,len(group.battles)+1):
            encounter=group.battles[stage]
            variants=[encounter] if encounter.ids else [encounter[i] for i in range(1,len(encounter)+1)]
            for choice,battle in enumerate(variants,1):
                for index in range(1,len(battle.ids)+1):
                    # The first BW gym branches on the leader, rivals on team ID.
                    branch=choice if len(variants)==3 else index if len(battle.ids)==3 else 0
                    rows.append(("D",group.groupName,battle.ids[index],battle.name or "",battle.location or "",
                                 battle.iv if battle.iv is not None else "",battle.badgeNumber or "",
                                 translated.get(group.groupName,""),translated.get(battle.location,""),"",stage,branch))
    save(code,rows)
