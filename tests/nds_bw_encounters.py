"""Check BW map actors against the battle command and the return warp."""
import struct
import binascii
from nds_haku import bw_haku
from ndspy.narc import NARC
from ndspy.rom import NintendoDSRom
from nds_bw_castelia import warp
from nds_bw_route import CODES, ROOT, find_rom, require

STATUES = ((58,33),(59,35),(56,31),(63,34),(66,31))

# Species, level, map, actor, hide flag, script number, tile x/y
ACTORS = (
    (518,50,153,0,748,1,12,3),
    (637,70,182,0,810,1,16,4),
    (638,42,335,2,649,1,7,4),
    (639,42,229,0,650,1,5,4),
    (640,42,156,0,651,1,15,11),
    (646,75,234,0,801,1,15,12),
    (494,15,237,1,779,2,4,3),
)


def forest(raw, x=17):
    require(len(raw)==524288 and x in range(15,20),'Unknown forest entry')
    data=bytearray(bw_haku(raw))
    for base in (0,0x24000):
        pos,table=base+0x19500,base+0x23f00
        def crc(p,n):
            return binascii.crc_hqx(data[p:p+n],65535).to_bytes(2,'little')
        require(crc(pos,156)==data[pos+158:pos+160]==data[table+56:table+58] and
                struct.unpack_from('<H',data,pos+128)[0]==385 and data[base+0x20100]==1,'Wrong forest state')
        for offset,value in ((134,x),(138,0),(142,30)):
            struct.pack_into('<H',data,pos+offset,value)
        data[pos+158:pos+160]=data[table+56:table+58]=crc(pos,156)
        data[table+154:table+156]=crc(table,140)
    return bytes(data)


def positioned(raw, species, statue=None, *, castle=False):
    if species==571:return forest(raw)
    if castle:
        require(species in (643,644) and statue is None,'Unexpected castle target')
        dex,level,zone,index,flag,event,x,y=species,50,278,4,661,8,16,39
    elif species==645:
        require(statue is None,'Unexpected shrine target')
        dex,level,zone,index,flag,event,x,y=645,70,376,3,750,5,22,13
    elif species==555:
        require(isinstance(statue,int) and 0<=statue<len(STATUES),'Unknown statue')
        dex,level,zone,index,flag,event,x,y=(555,35,158,5+statue,663+statue,6+statue,*STATUES[statue])
    elif species in (643,644):
        require(statue is None,'Unexpected statue')
        dex,level,zone,index,flag,event,x,y=species,50,213,3,766,2,16,11
    else:
        require(statue is None,'Unexpected statue')
        dex,level,zone,index,flag,event,x,y=next(a for a in ACTORS if a[0]==species)
    data=bytearray(bw_haku(raw))
    def crc(start,size):
        return binascii.crc_hqx(data[start:start+size],65535).to_bytes(2,'little')
    for base in (0,0x24000):
        pos,world,table=base+0x19500,base+0x1e200,base+0x23f00
        require(crc(world,0x1400)==data[world+0x1402:world+0x1404]==data[table+82:table+84],
                'Unexpected NPC cache')
        require(crc(pos,156)==data[pos+158:pos+160]==data[table+56:table+58]
                and struct.unpack_from('<H',data,pos+128)[0]==zone,'Wrong room')
        actors=[world+80*i for i in range(64) if data[world+80*i] and data[world+80*i+8]==index]
        require(len(actors)==1,'Missing or duplicate actor')
        actor=struct.unpack_from('<22H',data,actors[0])
        if dex in (643,644):
            require(actor[9]==(212 if dex==643 else 214),'Wrong dragon model')
            if castle:require(data[base+0x2026c:base+0x2026e]==b'\x04\x00','Not before castle battle')
        if dex==645:require(data[base+0x2029c:base+0x2029e]==bytes((3,0)), "Unexpected shrine event")
        require(actor[8]==zone and actor[11:13]==(flag,event) and actor[19:22]==(x,5 if dex==645 else int(dex in (555,646)),y), 'Wrong NPC')
        if dex==555:
            inv=base+0x18400
            require(crc(inv,0x9c0)==data[inv+0x9c2:inv+0x9c4]==data[table+50:table+52],
                    'Inventory checksum mismatch')
            require(any(item==504 and count for item,count in struct.iter_unpack('<HH',data[inv:inv+0x9c0])),
                    'Missing RageCandyBar')
        # Dreamyard entrance faces left. Approach from the east.
        px,py=(x+1,y) if dex==518 else (x,y+1)
        for offset,value in ((134,px),(138,actor[20]),(142,py)):
            struct.pack_into('<H',data,pos+offset,value)
        data[pos+158:pos+160]=data[table+56:table+58]=crc(pos,156)
        data[table+154:table+156]=crc(table,140)
    return bytes(data)


def check(code):
    rom = NintendoDSRom.fromFile(find_rom(code, ROOT/'roms'))
    headers = NARC(rom.getFileByName('a/0/1/2')).files[0]
    zones = NARC(rom.getFileByName('a/1/2/5')).files
    scripts = NARC(rom.getFileByName('a/0/5/7')).files
    def field(zone, offset):
        return struct.unpack_from('<H', headers, zone*48+offset)[0]
    def area(zone):
        return zones[field(zone, 22)]
    opcode = 0x174 if code.endswith('J') else 0x178
    woods=area(385)
    trigger=8+woods[4]*20+woods[5]*36+woods[6]*20
    require(woods[7]==1 and struct.unpack_from('<9H',woods,trigger)==(2,1,0x4000,0,0,15,29,5,1)
            and warp(woods,0)[:2]==(383,2) and warp(area(383),2)[:2]==(385,0),f'{code} forest entrance')
    script=scripts[field(385,6)]
    require(script.count(struct.pack('<3H',opcode,571,25))==1,f'{code} forest battle')
    # Each of the five entry tiles dispatches a separate walk to the same dialogue.
    for x in range(15,20):
        pos=script.index(struct.pack('<3H',0x19,0x802e,x))
        move=script.index(struct.pack('<HH',0x60 if code.endswith('J') else 0x64,255),pos,pos+32)
        pointer=move+8+struct.unpack_from('<i',script,move+4)[0]
        px,py=x,29
        for _ in range(5):
            cmd,count=struct.unpack_from('<HH',script,pointer)
            pointer+=4
            if cmd==0xfe:break
            require(cmd in (12,14,15),f'{code} unknown forest step')
            if cmd==12:py-=count
            else:px+=count if cmd==15 else -count
        require(cmd==0xfe and (px,py)==(16,23),f'{code} forest path from {x}')
    shrine=area(376)
    genie=struct.unpack_from('<18H',shrine,8+shrine[4]*20+3*36)
    require(genie[4:6]==(750,5) and warp(shrine,1)[:2]==(377,0) and warp(area(377),0)[:2]==(376,1),f'{code} shrine')
    require(scripts[field(376,6)].count(struct.pack('<3H',opcode,645,70))==1,f'{code} Landorus')
    tower=area(213)
    dragon=struct.unpack_from('<18H',tower,8+tower[4]*20+3*36)
    require(dragon[0]==3 and dragon[4:6]==(766,2) and dragon[14:16]==(16,11)
            and warp(tower,0)[:2]==(212,1) and warp(area(212),1)[:2]==(213,0),f'{code} tower')
    for zone in (213,278):
        script=scripts[field(zone,6)]
        for species in (643,644):
            require(script.count(struct.pack('<3H',opcode,species,50))==1,f'{code} dragon {zone}')
    for dex,level,zone,index,flag,event,x,y in ACTORS:
        data=area(zone)
        actor=struct.unpack_from('<18H',data,8+data[4]*20+index*36)
        require((actor[0],actor[4],actor[5],*actor[14:16])==(index,flag,event,x,y),
                f'{code} actor {dex}')
        script=scripts[field(zone,6)]
        require(script.count(struct.pack('<3H',opcode,dex,level))==1, f'{code} battle {dex}')
        for i in range(data[6]):
            other,reverse=warp(data,i)[:2]
            # Both Giant Chasm map variants enter through warp 1.
            require(warp(area(other),reverse)[:2]==(zone,1 if zone==234 else i),f'{code} return {zone} {i}')
    desert=area(158)
    script=scripts[field(158,6)]
    require(warp(area(159),1)[:2]==(158,0) and warp(desert,0)[:2]==(159,1), 'Desert gate')
    for i,tile in enumerate(STATUES):
        npc=struct.unpack_from('<18H',desert,8+desert[4]*20+(5+i)*36)
        require(npc[1]==186 and npc[4:6]==(663+i,6+i) and npc[14:16]==tile, f'{code} statue {i}')
        off=4*(5+i)
        start=off+4+struct.unpack_from('<I',script,off)[0]
        event=script[start:start+180]
        require(struct.pack('<3H',opcode,555,35) in event and
                event.count(struct.pack('<2H',504,1))==2, f'{code} item and battle {i}')
    print(code, len(ACTORS), 'actors and battle commands, 5 statues')


if __name__=='__main__':
    for code in sorted(CODES):
        check(code)
