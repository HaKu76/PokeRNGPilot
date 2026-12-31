"""Build the tracker database from PokeAPI b5b860c21d16c158c53cf5a26bc576fac17ea1e9."""
import csv
import gzip
import sys
from collections import defaultdict
from pathlib import Path

root = Path(sys.argv[1] if len(sys.argv)>1 else "work/pokeapi-data/data/v2/csv")
out = Path("assets/ironmon")
def rows(name):
    with (root/(name+".csv")).open(encoding="utf-8",newline="") as f:
        yield from csv.DictReader(f)

# Restore Gen V targeting before applying the cross-field move flag.
targets={int(r["id"]):int(r["target_id"]) for r in rows("moves") if int(r["id"])<=559}
for change in sorted(rows("move_changelog"),key=lambda r:-int(r["changed_in_version_group_id"])):
    move=int(change["move_id"])
    if move in targets and int(change["changed_in_version_group_id"])>14 and change["target_id"]:
        targets[move]=int(change["target_id"])
distance={int(r["move_id"]) for r in rows("move_flag_map") if r["move_flag_id"]=="12"}
(out/"range5.bin").write_bytes(bytes([0]+[22 if i in distance and targets[i] in (10,5) else targets[i] for i in range(1,560)]))

# The battle panel uses hectograms, indexed by National Dex number.
weights = {int(r["species_id"]):int(r["weight"]) for r in rows("pokemon")
           if r["is_default"]=="1" and int(r["species_id"])<=807}
(out/"weights.txt").write_bytes(("\n".join(str(weights[i]) for i in range(1,808))+"\n").encode())

versions = {int(r["id"]):int(r["generation_id"]) for r in rows("version_groups") if 5<=int(r["id"])<=18}
dex = {int(r["id"]):r for r in rows("pokemon_species") if int(r["generation_id"])<=7}
# Row zero maps National Dex numbers to one of the six growth curves.
curves = {i:[0]*101 for i in range(1,7)}
for row in rows("experience"):
    curves[int(row["growth_rate_id"])][int(row["level"])]=int(row["experience"])
assert all(all(a < b for a,b in zip(c[1:],c[2:])) for c in curves.values())
growth = [[0]+[int(dex[i]["growth_rate_id"]) for i in range(1,808)]]+list(curves.values())
(out/"growth.txt").write_bytes(("\n".join(" ".join(map(str,line)) for line in growth)+"\n").encode())

def names(name):
    return {(int(r[name+"_id"]),int(r["local_language_id"])):r["name"] for r in rows(name+"_names") if r["local_language_id"] in ("9","12")}
items, locations, types, mons, moves = map(names,("item","location","type","pokemon_species","move"))
learn = defaultdict(list)
for r in rows("pokemon_moves"):
    if r["pokemon_move_method_id"]!="1": continue
    v,p=int(r["version_group_id"]),int(r["pokemon_id"])
    if v in versions and (p in dex or p in (10001,10002,10003)):
        learn[v,p].append((int(r["level"]),int(r["order"] or 0),r["move_id"]))
evo=defaultdict(list)
for r in rows("pokemon_evolution"):
    p,v=int(r["evolved_species_id"]),int(r["version_group_id"] or 0)
    if p in dex and v<=18 and int(r["evolution_trigger_id"])<=4:
        evo[p].append((v,r))
def condition(r,lang):
    def t(c,e):return e if lang==9 else c
    def lookup(table,key):
        i=int(r[key])
        return table.get((i,lang),table.get((i,9),"#"+str(i)))
    bits=[]
    trigger=int(r["evolution_trigger_id"])
    if trigger==2 and not r["trade_species_id"]:bits.append(t("通信交换","Trade"))
    if trigger==4:bits.append(t("队伍留空位并备精灵球","Empty slot and Poke Ball"))
    if r["minimum_level"]:bits.append("Lv."+r["minimum_level"])
    if r["gender_id"]:bits.append("♀" if r["gender_id"]=="1" else "♂")
    if r["time_of_day"]:bits.append({"day":t("白天","Day"),"night":t("夜晚","Night"),"dusk":t("黄昏","Dusk")}.get(r["time_of_day"],r["time_of_day"]))
    for key,table,prefix in [("trigger_item_id",items,""),("held_item_id",items,t("携带","Hold ")),("location_id",locations,""),("known_move_id",moves,t("学会","Know ")),("known_move_type_id",types,t("招式属性","Move type ")),("party_type_id",types,t("同行属性","Party type ")),("party_species_id",mons,t("同行","Party ")),("trade_species_id",mons,t("交换对象","Trade for "))]:
        if r[key]:bits.append(prefix+lookup(table,key))
    for key,prefix in [("minimum_happiness",t("亲密度","Friendship ")),("minimum_beauty",t("美丽度","Beauty ")),("minimum_affection",t("友好度","Affection "))]:
        # The generic CSV uses the modern threshold. These games predate Gen VIII.
        if r[key]:bits.append(prefix+("220" if key=="minimum_happiness" else r[key]))
    if r["relative_physical_stats"]:bits.append(t("攻击","Atk")+{"1":">","0":"=","-1":"<"}[r["relative_physical_stats"]]+t("防御","Def"))
    if r["needs_overworld_rain"]=="1":bits.append(t("下雨","Rain"))
    if r["turn_upside_down"]=="1":bits.append(t("倒置主机","Upside down"))
    if trigger==1 and not r["minimum_level"]:bits.append(t("升级","Level up"))
    return " ".join(bits)
flavor=defaultdict(dict)
for kind in ["move","ability"]:
    for r in rows(kind+"_flavor_text"):
        v,l=int(r["version_group_id"]),int(r["language_id"])
        if l in (9,12) and v<=18:
            flavor[kind,int(r[kind+"_id"]),l][v]=" ".join(r["flavor_text"].split())
# Group IDs 12 and 13 are Gen III GameCube games, not Gen V.
def historical_descriptions():
    for kind in ("ability","move","move_effect"):
        notes={}
        if kind=="move_effect":
            notes={r["move_effect_changelog_id"]:" ".join(r["effect"].split())
                   for r in rows("move_effect_changelog_prose") if r["local_language_id"]=="9"}
        changes=defaultdict(list)
        for r in rows(kind+"_changelog"):
            if kind=="move" and not (r["effect_id"] or r["effect_chance"] or r["type_id"]):continue
            group=int(r["changed_in_version_group_id"])
            if 5<group<=17 and group not in (12,13):
                key=int(r["effect_id" if kind=="move_effect" else kind+"_id"])
                changes[key].append((group,notes.get(r.get("id"),"")))
        yield changes
ability_changes,move_changes,effect_changes=historical_descriptions()
move_effects={int(r["id"]):int(r["effect_id"]) for r in rows("moves") if r["effect_id"]}
def historical_text(kind,i,v):
    group=5 if v in (12,13) else v
    changes=ability_changes.get(i,[]) if kind=="ability" else move_changes.get(i,[])+effect_changes.get(move_effects[i],[])
    later=sorted(c for c in changes if c[0]>group)
    en=text(kind,i,9,v)
    if not later or not en:return [text(kind,i,12,v),en]
    # Do not present a later game's Chinese effect as a rule for this game.
    note=later[0][1]
    return ["",en+(" "+note if note else "")]
def text(kind,i,l,v):
    data=flavor[kind,i,l]
    if not data:return ""
    if v in (12,13) and v not in data:v=5
    ordered=[x for x in data if x<=v and x not in (12,13)]
    return data.get(v,data[max(ordered) if ordered else min(data)])
base={(int(r["pokemon_id"]),int(r["stat_id"])):r["base_stat"] for r in rows("pokemon_stats")}
past=sorted((int(r["generation_id"]),int(r["pokemon_id"]),int(r["stat_id"]),r["base_stat"]) for r in rows("pokemon_stats_past") if r["base_stat"])
abilities={(int(r["pokemon_id"]),int(r["slot"])):r["ability_id"] for r in rows("pokemon_abilities")}
ability_past=sorted((int(r["generation_id"]),int(r["pokemon_id"]),int(r["slot"]),r["ability_id"]) for r in rows("pokemon_abilities_past"))
# The species CSV gives one rate across games. Earlier titles use their
# own personal data, also present in the Colosseum and XD species tables.
pre_oras_rates={382:5,383:5,384:3,483:30,484:30,643:45,644:45}
sm_rates={794:25,795:255,796:30,797:25,798:255,799:15,800:3}
for file_id in [*versions,107]:
    v=7 if file_id==107 else file_id
    g=versions[v]
    rates=pre_oras_rates if v<16 else sm_rates if v==17 else {}
    lines=[]
    stats=base.copy()
    skills=abilities.copy()
    for gen,p,i,value in reversed(ability_past):
        if gen>=g:skills[p,i]=value
    for gen,p,i,value in reversed(past):
        if gen>=g:stats[p,i]=value
    table=out/("species"+(str(g) if g>3 else "")+".txt")
    for line in table.read_text(encoding="utf8").splitlines():
        if line=="0":continue
        number,_,_,_,first,second=line.split()
        skills[int(number),1]=first
        skills[int(number),2]=second if second!=first else ""
        if g<5 or (g<=7 and int(number) in (109,110)):skills[int(number),3]=""
    for p,r in dex.items():
        if int(r["generation_id"])>g or p>(802 if v==17 else 807):continue
        parent=r["evolves_from_species_id"] or "0"
        if int(parent) and int(dex[int(parent)]["generation_id"])>g:parent="0"
        group=5 if v in (12,13) else v
        form={6:10003,7:10001,107:10002}.get(file_id,p) if p==386 else p
        levels=learn[v,form] or learn[group,form]
        lines.append(["P",p,rates.get(p,r["capture_rate"]),parent," ".join(stats[form,i] for i in (1,2,3,4,5,6)),",".join(str(a)+":"+m for a,b,m in sorted(levels)),",".join(skills.get((p,i),"") for i in (1,2,3))])
        if parent=="0":continue
        # Evolution rows describe the first version group for a method.
        # Remakes may lack the required map or clock, even within one generation.
        if v==13 and p in (196,197):
            shard="Sun Shard" if p==196 else "Moon Shard"
            lines.append(["E",p,f"背包中有 {shard}，亲密度220 升级",f"Friendship 220, level up with {shard} in the Bag"])
            continue
        if v in (7,12) and p in (196,197):
            lines.append(["E",p,"本作无法进化，需传至红蓝宝石或绿宝石","Trade to Ruby, Sapphire or Emerald to evolve"])
            continue
        if v==10 and p in (462,470,471,476):
            lines.append(["E",p,"需传至钻石、珍珠或白金进化","Trade to Diamond, Pearl or Platinum to evolve"])
            continue
        if p==292:
            lines.append(["E",p,"土居忍士 Lv.20 起进化时队伍留空位"+("，包中备精灵球" if g>=4 else ""),
                          "Evolve Nincada at Lv.20+ with an open slot"+(" and a Poké Ball in the Bag" if g>=4 else "")])
            continue
        if p in (266,268):
            key="PID" if g<=5 else "EC"
            digits="0–4" if p==266 else "5–9"
            lines.append(["E",p,"Lv.7 – "+key+" 高 16 位的十进制尾数为 "+digits,
                          "Lv.7 – Last decimal digit of upper 16 bits of "+key+": "+digits])
            continue
        if p==678:
            # Both sexes evolve at the same level, only the resulting form differs.
            lines.append(["E",p,"Lv.25","Lv.25"])
            continue
        if p in (791,792):
            names=(("太阳","Sun"),("月亮","Moon")) if v==17 else (("究极之日","Ultra Sun"),("究极之月","Ultra Moon"))
            zh,en=names[p-791]
            lines.append(["E",p,"Lv.53 – "+zh,"Lv.53 – "+en])
            continue
        if p==745:
            lines.append(["E",p,"Lv.25 白天（太阳版，白昼形态）","Lv.25 daytime (Sun, Midday Form)"] if v==17 else
                         ["E",p,"Lv.25 白天（究极之日，白昼形态）","Lv.25 daytime (Ultra Sun, Midday Form)"])
            lines.append(["E",p,"Lv.25 夜晚（月亮版，黑夜形态）","Lv.25 night (Moon, Midnight Form)"] if v==17 else
                         ["E",p,"Lv.25 夜晚（究极之月，黑夜形态）","Lv.25 night (Ultra Moon, Midnight Form)"])
            if v==18:lines.append(["E",p,"Lv.25 我行我素 – 游戏内 17:00–17:59（黄昏形态）","Lv.25 Own Tempo, 17:00–17:59 in game (Dusk Form)"])
            continue
        choices=[(x,e) for x,e in evo[p] if x<=group and x not in (12,13)]
        if choices:
            latest=max(x for x,e in choices)
            for x,e in choices:
                if p==350:
                    if x==11 and g>=5:pass
                    elif x==5 and (g<5 or v!=16):pass
                    elif x==16 and v==16:pass
                    else:continue
                elif x!=latest:continue
                if v==17 and e["location_id"]=="771":continue
                zh,en=condition(e,12),condition(e,9)
                if p==350 and x==5 and g>=5:
                    zh="传入时已有美丽度170，再升级"
                    en="Level up with Beauty 170 from a prior game"
                if e["location_id"]:
                    places={8:"百代森林",10:"天冠山",48:"217号道路",375:"矢车森林",379:"电气石洞穴",380:"罗斯山",
                            629:"13号道路",640:"冰结洞窟",650:"20号道路",438:"橙华森林",445:"浅滩洞穴",446:"新紫堇"}
                    loc=int(e["location_id"])
                    if loc in places:zh=places[loc]+" 升级"
                    if p in (470,471):
                        zh=zh.replace(" 升级",(" 青苔岩石" if p==470 else " 冰之岩石")+"附近升级")
                        en+= " near the Moss Rock" if p==470 else " near the Ice Rock"
                # Several forms (e.g. Vivillon patterns) share one evolution.
                if ["E",p,zh,en] not in lines:lines.append(["E",p,zh,en])
    # X/Y and Sun/Moon precede additional moves and abilities in their generation.
    limits={15:(617,188),16:(621,191),17:(719,232),18:(728,233)}
    counts=limits[v] if v in limits else [(354,77),(467,123),(559,164)][g-3]
    for kind,limit in zip(("move","ability"),counts):
        if v in limits:
            assert all(v in flavor[kind,i,9] for i in range(1,limit+1))
            assert v not in flavor[kind,limit+1,9]
        for i in range(1,limit+1):
            lines.append([kind[0].upper(),i,*historical_text(kind,i,v)])
    keys={line[0]+str(line[1]) for line in lines}
    for line in lines:
        if line[0]!="P":continue
        assert line[5] and all("M"+part.split(":")[1] in keys for part in line[5].split(",")),line
        assert all("A"+i in keys for i in line[6].split(",") if i and i!="0"),line
        assert line[3]=="0" or "E"+str(line[1]) in keys,line
    data="\n".join("\t".join(map(str,line)) for line in lines)
    (out/("dex"+str(file_id)+".gz")).write_bytes(gzip.compress(data.encode(),mtime=0))
    print(v,len(lines),sum(1 for l in lines if l[0]=="P" and l[5]))
