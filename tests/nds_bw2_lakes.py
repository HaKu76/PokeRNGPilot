"""B2/W2 lake guardians. Keep the encounter hidden until the in-game prompt."""
import struct

# gate, encounter map, before prompt, actor id, event, actor tile
SITES = {
    480: ((22,5,0,9),16,(644,0,586),0,6,(644,0,584)),
    481: ((341,14,0,10),342,(16,5,19),0,4,(16,5,22)),
    482: ((476,5,0,8),475,(586,6,80),16,3,(584,6,80)),
}
GATES = {dex+1000:dex for dex in SITES}


FACING = {480:(0,644,0,584),481:(1,16,5,21),482:(2,584,6,80)}


def check(code):
    from nds_bw2_birds import require
    from nds_bw2_jelly import read_archives
    headers,maps,scripts=read_archives(code)
    for dex,zone,index,event,x,z,y,tx,ty,height in (
            (480,16,0,6,644,0,584,644,585,1),
            (481,342,0,4,16,5,22,16,20,1),
            (482,475,16,3,584,6,80,585,80,2)):
        area=maps[struct.unpack_from('<H',headers,zone*48+22)[0]]
        script=scripts[struct.unpack_from('<H',headers,zone*48+6)[0]]
        actor=struct.unpack_from('<17Hh',area,8+20*area[4]+36*index)
        hidden=dex+438
        variable=0x4116+dex-480
        require((actor[0],actor[1],*actor[4:6],*actor[14:])==
                (index,dex+4149,hidden,event,x,y,0,z),f'{code} actor {dex}')
        tile=struct.unpack_from('<11H',area,8+20*area[4]+36*area[5]+20*area[6])
        require(tile==(event-1,1,variable,0,0,tx,ty,1,height,16*z,0),f'{code} tile {dex}')
        def start(n):
            return 4*n+struct.unpack_from('<I',script,4*n-4)[0]
        prompt=script[start(event-1):start(event)]
        battle=script[start(event):start(event)+128]
        require(struct.pack('<5H',36,hidden,40,variable,2) in prompt and
                struct.pack('<4H',0x170 if code.endswith('J') else 0x174,dex,65,1) in battle and
                struct.pack('<5H',35,hidden,40,variable,3) in battle,f'{code} script {dex}')
    print(code,'three lake events verified')


def position(code, raw, slot):
    from nds_bw2_birds import HAKU, refresh, require, validate
    from nds_bw2_jelly import flag
    data = bytearray(raw)
    validate(data,code)
    dex = GATES.get(slot,slot)
    _,zone,approach,index,event,(x,z,y) = SITES[dex]
    hidden = slot in GATES
    hide = dex+438
    for base in (0,0x26000):
        require(data[base+0x19404:base+0x1940e]==data[base+0x23ba4:base+0x23bae]==HAKU,
                'Wrong player or rival')
        require(struct.unpack_from('<I',data,base+0x19580)[0]==zone,'Wrong lake map')
        state = struct.unpack_from('<H',data,base+0x1ff00+2*(0x116+dex-480))[0]
        require(state==(1 if hidden else 2) and flag(data,base,hide)==hidden,
                f'Unexpected lake event {dex}: {state}, hidden={flag(data,base,hide)}')
        if not hidden:
            actors = [struct.unpack_from('<22H',data,p) for p in range(base+0x1e200,base+0x1f600,80)
                      if data[p] and data[p+8]==index and struct.unpack_from('<H',data,p+16)[0]==zone]
            require(len(actors)==1 and actors[0][11:13]==(hide,event) and actors[0][16:19]==(x,z,y),
                    f'Wrong lake actor {actors}')
            # The introduction moves Uxie north and Azelf west.
            require(actors[0][19:22]==(x-int(dex==482),z,y-int(dex==480)), f'Unexpected final tile {actors}')
        for offset,value in zip((0x86,0x8a,0x8e),approach if hidden else FACING[dex][1:]):
            struct.pack_into('<H',data,base+0x19500+offset,value)
        refresh(data,base,(28,))
    validate(data,code)
    return bytes(data)


if __name__=='__main__':
    from nds_bw2_birds import CODES
    for code in CODES:
        check(code)
