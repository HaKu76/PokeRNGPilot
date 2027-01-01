"""Check all mushroom objects, including the two level 36 objects outside PF's list."""
import struct


# Map, level, (actor, hidden flag, X, Y, signed height).
SPOTS = {
    331: (29, ((17,929,113,371,0), (18,931,104,376,0), (19,930,153,378,0))),
    337: (36, ((14,932,117,268,0), (15,933,103,238,0))),
    365: (43, ((7,934,494,167,-5), (8,935,500,180,-5))),
    474: (47, ((15,936,741,134,-1), (16,937,716,141,-2))),
    475: (56, ((36,939,571,73,5), (37,940,596,90,5), (38,938,655,93,5))),
}


def check(code):
    from nds_bw2_birds import require
    from nds_bw2_jelly import read_archives
    headers, maps, scripts = read_archives(code)
    battle = 0x170 if code.endswith('J') else 0x174
    for index, dex in enumerate((590,591)):
        offset = 4*(index+1)
        start = offset + struct.unpack_from('<I', scripts[1273], offset-4)[0]
        event = scripts[1273][start:start+130]
        require(struct.pack('<4H',battle,dex,0x8020+index,1024) in event,
                f'{code} mushroom battle {dex}')
    found = set()
    for zone in range(len(headers)//48):
        area = maps[struct.unpack_from('<H',headers,zone*48+22)[0]]
        if not area:
            continue
        for i in range(area[5]):
            actor = struct.unpack_from('<17Hh',area,8+area[4]*20+i*36)
            if actor[5] in (10520,10521):
                found.add((zone,actor[5],actor[7],actor[0],actor[4],actor[14],actor[15],actor[17]))
    expected = {(zone,10520+int(level>36),level,*spot)
                for zone,(level,actors) in SPOTS.items() for spot in actors}
    require(found==expected,f'{code} unexpected mushroom objects {found ^ expected}')
    print(code, len(found), 'mushroom objects verified')


# Use the encounter level as the lab key. The actual PF indices overlap
# the office gifts, which have their own maps and battery files.
GATES = {29:(332,5,0,8),36:(343,5,0,8),43:(367,4,0,4),47:(231,61,0,12),56:(476,5,0,8)}
TEMPLATES = {29:6,36:0x10006,43:7,47:8,56:9}


def target(level):
    zone,spots=next((zone,spots) for zone,(n,spots) in SPOTS.items() if level==n)
    index,hide,x,y,z=spots[0]
    return zone,index,hide,10520+int(level>36),x,z&65535,y


if __name__=='__main__':
    from nds_bw2_birds import CODES
    for code in CODES:
        check(code)
