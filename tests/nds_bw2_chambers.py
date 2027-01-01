"""Underground Ruins, per-room checks on private B2/W2 copies."""
import struct
import json
import hashlib

# species: map, hide flag, PF template, chamber selection, unlocked key
# Save layout and selection constants from PKHeX KeySystem5.ActiveChamber.
ROOMS = {
    377: (611,922,7,0,None),
    378: (612,921,8,0x38569,(0x4c,0xb3818)),
    379: (613,923,9,0x81963,(0x48,0xab031)),
}


FACING = {dex: (0, 15, 0, 15) for dex in ROOMS}
def heatran(code):
    return (534, (0,10,65531,13)) if code.startswith('IRE') else (540, (0,10,65535,13))


FACING[486] = (0, 14, 0, 6)


TEAM_HASHES = {
    ('IREJ',377): '218904d6d18a4fac3c71b7d625959044f7d8ed1bb05811ccbebeef10ea4b1df8',
    ('IREJ',378): 'aa12122cbe83a72624ed335aa0c40654fd2d705d9287bcade42ba0c494c3aa1a',
    ('IREJ',379): 'd4374e347a81c38990e5e2cf04e3b1a0e53218b4c8396df0a61ae59e8d052501',
    ('IRDJ',377): '9b0f2bd48752dc32a07424ccb7c66fbb2155118d7c163a9d52a996b3a9651bd9',
    ('IRDJ',378): '0ea1e879305e0816dc1e1325a6574b52aa65db42ed930dd3f8bb3d286bdf9e1b',
    ('IRDJ',379): 'f8c869cb4d1c10267ae3a882270000f6c5eae43897283a29ab460089bdc020cf',
}


def team(code, source):
    """Fill slots 4–6 only on the private Regigigas fixture."""
    from nds_bw2_birds import refresh, require, validate
    from nds_bw2_jelly import positioned
    data = bytearray(positioned(code, (source/'1486'/'room.sav').read_bytes(), 1486))
    members = bytearray()
    for dex in ROOMS:
        folder = source/str(dex)/'team'
        raw = (folder/'opponent.pk5.bin').read_bytes()
        hit = json.loads((folder/'hit.json').read_text())
        fields = hit['after']['party'].split()
        require(len(raw)==220 and int(fields[0])==dex and int(fields[2])==65
                and int(fields[1])==struct.unpack_from('<I',raw)[0]
                and hashlib.sha256(raw).hexdigest()==TEAM_HASHES[source.name,dex],
                'Unexpected chamber party sample')
        members.extend(raw)
    for base in (0,0x26000):
        at = base + 0x18e00
        require(data[at]==6 and data[at+4] in (3,4), 'Unexpected party')
        data[at+4]=6
        data[at+8+3*220:at+8+6*220]=members
        refresh(data,base,(26,))
    validate(data,code)
    return bytes(data)


def select(data, base, dex):
    from nds_bw2_birds import refresh, require
    from nds_bw2_jelly import flag
    _,hide,_,selection,unlock=ROOMS[dex]
    require(not flag(data,base,hide),'Chamber encounter already hidden')
    offset=base+0x25800
    require(struct.unpack_from('<I',data,offset+0x58)[0]==0,'Unexpected default chamber')
    if unlock:
        key=struct.unpack_from('<I',data,offset+0x5c)[0]
        pos,value=unlock
        struct.pack_into('<I',data,offset+pos,value^key)
        struct.pack_into('<I',data,offset+0x58,selection^key)
        refresh(data,base,(69,))
    # The floor switch overrides the selected room while active.
    struct.pack_into('<H',data,base+0x1ff02,int(dex==377))


def door(code, raw, dex):
    from nds_bw2_birds import refresh, validate
    from nds_bw2_jelly import positioned
    data = bytearray(positioned(code, raw, 1377))
    for base in (0, 0x26000):
        select(data, base, dex)
        for offset, value in ((0x86, 15), (0x8a, 0), (0x8e, 3)):
            struct.pack_into('<H', data, base+0x19500+offset, value)
        refresh(data, base, (28, 45))
    validate(data, code)
    return bytes(data)


def check(code):
    from nds_bw2_birds import require
    from nds_bw2_jelly import read_archives
    headers,maps,scripts=read_archives(code)
    def field(zone,offset):
        return struct.unpack_from('<H',headers,zone*48+offset)[0]
    hall=maps[field(565,22)]
    door=scripts[field(565,6)]
    tile=struct.unpack_from('<11H',hall,8+20*hall[4]+36*hall[5]+20*hall[6])
    require(tile[0]==4 and tile[5:9]==(13,2,5,1),f'{code} door')
    shift=0 if code.endswith('J') else 4
    for dex,(zone,hide,*_) in ROOMS.items():
        require(struct.pack('<6H',192+shift,zone,15,0,61,0) in door,f'{code} destination {zone}')
        area=maps[field(zone,22)]
        actor=struct.unpack_from('<17Hh',area,8+area[4]*20)
        require((actor[0],actor[1],*actor[4:6],*actor[14:])==(0,dex-27,hide,6,15,14,0,0),
                f'{code} actor {dex}')
        script=scripts[field(zone,6)]
        start=24+struct.unpack_from('<I',script,20)[0]
        event=script[start:start+240]
        require(struct.pack('<4H',0x170+shift,dex,65,1) in event and
                struct.pack('<HH',35,hide) in event,f'{code} battle {dex}')
    print(code,'three chambers verified')


if __name__=='__main__':
    from nds_bw2_birds import CODES
    for code in CODES:
        check(code)
