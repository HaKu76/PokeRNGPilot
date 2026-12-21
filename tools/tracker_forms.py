"""Export NDS alternate personal records and matching tracker portraits."""
from pathlib import Path
import shutil
import sys

personal, tracker = map(Path, sys.argv[1:])
out = Path("assets/ironmon/forms")
out.mkdir(exist_ok=True)
names = {
    351: "sunny:太阳 rainy:雨水 snowy:雪云",
    386: "attack:攻击 defense:防御 speed:速度",
    413: "sandy:砂土蓑衣 trash:垃圾蓑衣",
    479: "heat:加热 wash:清洗 frost:结冰 fan:旋转 mow:切割",
    487: "origin:起源", 492: "sky:天空", 550: "blue-striped:蓝条纹",
    555: "zen:达摩", 641: "therian:灵兽", 642: "therian:灵兽",
    645: "therian:灵兽", 646: "white:焰白 black:暗黑",
    647: "resolution:觉悟", 648: "pirouette:舞步",
}
# Gen IV has fixed slots after the two egg records.
fixed = {386: 496, 413: 499, 487: 501, 492: 502, 479: 503}
rows = []
for game, size in [("d",44), ("pt",44), ("hgss",44), ("bw",60), ("b2w2",76)]:
    gen = 4 if size == 44 else 5
    raw = (personal / f"Gen{gen}/personal_{game}.bin").read_bytes()
    for dex, variants in names.items():
        base = raw[dex*size:(dex+1)*size]
        first = fixed.get(dex,0) if gen == 4 else int.from_bytes(base[28:30],"little")
        if not first or first*size >= len(raw):
            continue
        if gen == 5:
            assert len(variants.split()) == base[32]-1
        for form, pair in enumerate(variants.split(),1):
            slug, zh = pair.split(":")
            i = first+form-1
            data = raw[i*size:(i+1)*size]
            assert len(data)==size and sum(data[:6])>0
            types = [t-int(gen==4 and t>9) for t in data[6:8]]
            portrait = f"{dex}-{slug}.png"
            shutil.copyfile(tracker/"images/pokemonIconSets/defaultIconSet"/portrait,out/portrait)
            ability = 22 if gen == 4 else 24
            rows.append(" ".join(map(str,[game,form,zh,slug,dex,sum(data[:6]),*types,
                data[ability],data[ability+1] or data[ability],*(data[j] for j in (0,1,2,4,5,3))])))
(out/"nds.txt").write_text(chr(10).join(rows)+chr(10),encoding="utf-8")
