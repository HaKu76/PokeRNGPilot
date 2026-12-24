"""Index the unmodified PNG sets from both local tracker checkouts."""
from pathlib import Path
import struct

root=Path("work/ndstracker/ironmon_tracker/images/pokemonIconSets")
gba=Path("work/iron/ironmon_tracker/images")
dest=Path("assets/ironmon/portraits.bin")
icons=dest.parent/"repel"
icons.mkdir(exist_ok=True)
(icons/"gba.png").write_bytes((gba/"icons/repel.png").read_bytes())
for name in ("Repel","SuperRepel","MaxRepel"):
    (icons/(name.lower()+".png")).write_bytes((root.parent/"icons"/(name+".png")).read_bytes())
species=[int(x.split()[0]) for x in (dest.parent/"species.txt").read_text().splitlines()]
files={}
for style,folder in enumerate(("defaultIconSet","stadiumSet","mysteryDungeonSet","updatedSet","hgsssprites"),1):
    for dex in range(1,650):
        for shiny in range(2 if style==5 else 1):
            name=f"{dex:03d}" + ("s" if shiny else "") if style==5 else str(dex)
            path=root/folder/(name+".png")
            if shiny and not path.exists():continue
            assert path.is_file(),path
            files[(style+10*shiny)*1000+dex]=path
# Keep the original sheet format. A separate key range prevents collisions
# with both the base portraits and the per-species shiny cache.
for line in (dest.parent/"forms/nds.txt").read_text(encoding="utf8").splitlines():
    version,form,_,_,number,*_=line.split()
    if version!="b2w2":continue
    for shiny in (0,1):
        name=number+("s" if shiny else "")+"_"+form+".png"
        path=root/"hgsssprites"/name
        if not path.exists():continue
        w,h=struct.unpack(">II",path.read_bytes()[16:24])
        assert w==h and w%4==0
        files[100000+shiny*100000+int(number)*32+int(form)]=path
for style,folder in enumerate(("pokemonVPet","pokemonStadium","pokemonMysteryDungeon","pokemonUpdated"),6):
    for slot,dex in enumerate(species,1):
        if not dex:continue
        path=gba/folder/(str(slot)+".png")
        assert path.is_file(),path
        files[style*1000+dex]=path
import re
misc=(gba.parent/"data/MiscData.lua").read_text(encoding="utf8")
items=misc[misc.index("MiscData.HealingItems = {"):misc.index("MiscData.OtherItems = {")]
for number,icon in re.findall(r'\[(\d+)\]\s*=\s*\{[^{}]*?icon\s*=\s*"([^"]+)"',items):
    files[300000+int(number)]=gba/"icons"/(icon+".png")
for number in range(73,80):
    files[300000+number]=gba/"icons/x-item.png"
with dest.open("wb") as f:
    f.write(struct.pack("<i",len(files)))
    pos=4+12*len(files)
    for key,path in files.items():
        size=path.stat().st_size
        f.write(struct.pack("<iii",key,pos,size))
        pos+=size
    for path in files.values():f.write(path.read_bytes())
print(len(files),dest.stat().st_size)

# Walking Pals uses internal GBA species slots, including the gap before Treecko.
import re
source=(gba.parent/"data/SpriteData.lua").read_text(encoding="utf8").split("SpriteData.WalkingPals = {",1)[1]
entries=[]
for line in source.splitlines():
    slot_match=re.search(r"^\s*\[(\d+)\] = \{",line)
    if slot_match:slot=int(slot_match[1])
    if "PokemonData and" in line:break
    frame=re.search(r"Types\.(\w+)\] = \{ w = (\d+), h = (\d+), .*durations = \{ (.*?) \}",line)
    if not frame or slot>len(species) or not species[slot-1]:continue
    state,w,h,delays=frame.groups()
    w,h=int(w),int(h)
    durations=list(map(int,delays.split(",")))
    image=(gba/"spritesWalkingPals"/state.lower()/f"{slot}.png").read_bytes()
    width,height=struct.unpack(">II",image[16:24])
    assert width>=w*len(durations) and height>=h*(8 if state=="Walk" else 1),(slot,state,width,height,w,h)
    key=slot+1000*("Idle","Walk","Sleep","Faint").index(state)
    entries.append((key,w,h,durations,image))
assert len(set(e[0] for e in entries))==len(entries)
with dest.with_name("walking.bin").open("wb") as f:
    f.write(struct.pack("<i",len(entries)))
    for key,w,h,durations,image in entries:
        f.write(struct.pack("<iiii",key,w,h,len(durations)))
        for delay in durations:f.write(struct.pack("<i",delay))
        f.write(struct.pack("<i",len(image)))
        f.write(image)
print("Walking Pals",len(entries))
