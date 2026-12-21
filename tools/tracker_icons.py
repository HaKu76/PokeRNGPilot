"""Index the unmodified PNG sets from both local tracker checkouts."""
from pathlib import Path
import struct

root=Path("work/ndstracker/ironmon_tracker/images/pokemonIconSets")
gba=Path("work/iron/ironmon_tracker/images")
dest=Path("assets/ironmon/portraits.bin")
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
for style,folder in enumerate(("pokemonVPet","pokemonStadium","pokemonMysteryDungeon","pokemonUpdated"),6):
    for slot,dex in enumerate(species,1):
        if not dex:continue
        path=gba/folder/(str(slot)+".png")
        assert path.is_file(),path
        files[style*1000+dex]=path
with dest.open("wb") as f:
    f.write(struct.pack("<i",len(files)))
    pos=4+12*len(files)
    for key,path in files.items():
        size=path.stat().st_size
        f.write(struct.pack("<iii",key,pos,size))
        pos+=size
    for path in files.values():f.write(path.read_bytes())
print(len(files),dest.stat().st_size)
