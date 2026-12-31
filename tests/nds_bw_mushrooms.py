"""Check the six disguised encounters and the connecting map warps in BW."""
import binascii
import struct

from ndspy.narc import NARC
from ndspy.rom import NintendoDSRom

from nds_bw_castelia import warp
from nds_bw_route import CODES, ROOT, find_rom, require
from nds_haku import bw_haku


# Map, actor, hide flag, level, x, y, elevation
ACTORS = (
    (331, 15, 767, 20, 113, 371, 0),
    (331, 16, 768, 20, 104, 376, 0),
    (355, 9, 771, 30, 435, 115, 0),
    (355, 18, 772, 30, 430, 114, 0),
    (355, 14, 769, 40, 469, 104, 6),
    (355, 15, 770, 40, 463, 100, 6),
)


def positioned(raw, actor):
    """Keep the game's saved NPCs. Only move HAKU to the tile below the target."""
    require(actor in ACTORS, 'Unknown encounter')
    zone_id, index, flag, level, x, y, height = actor
    data = bytearray(bw_haku(raw))
    def crc(start, size):
        return binascii.crc_hqx(data[start:start+size], 65535).to_bytes(2, 'little')
    for base in (0, 0x24000):
        pos, world, table = base+0x19500, base+0x1e200, base+0x23f00
        require(crc(world,0x1400)==data[world+0x1402:world+0x1404]==data[table+82:table+84],
                'Overworld checksum mismatch')
        require(crc(pos,156)==data[pos+158:pos+160]==data[table+56:table+58]
                and struct.unpack_from('<H',data,pos+128)[0]==zone_id, 'Wrong saved location')
        actors = [world+80*i for i in range(64) if data[world+80*i] and data[world+80*i+8]==index]
        require(len(actors)==1, 'Missing or duplicate map actor')
        at = actors[0]
        require(struct.unpack_from('<H',data,at+16)[0]==zone_id and
                struct.unpack_from('<3H',data,at+22)==(flag,10510+int(level==40),level) and
                struct.unpack_from('<3H',data,at+32)==(x,height,y), 'Unexpected map actor')
        for offset,value in ((134,x),(138,height),(142,y+1)):
            struct.pack_into('<H',data,pos+offset,value)
        data[pos+158:pos+160] = data[table+56:table+58] = crc(pos,156)
        data[table+154:table+156] = crc(table,140)
    return bytes(data)


def check(code):
    rom = NintendoDSRom.fromFile(find_rom(code, ROOT/'roms'))
    headers = NARC(rom.getFileByName('a/0/1/2')).files[0]
    zones = NARC(rom.getFileByName('a/1/2/5')).files
    event = NARC(rom.getFileByName('a/0/5/7')).files[897]

    def zone(index):
        return zones[struct.unpack_from('<H', headers, index*48+22)[0]]

    for src, index, target, reverse, x, y in (
        (331, 2, 336, 0, 116, 361), (336, 0, 331, 2, 5, 9),
        (355, 0, 132, 1, 430, 127), (132, 1, 355, 0, 4, 1),
    ):
        require(warp(zone(src), index)[:4] == (target, reverse, x, y), f'{code} warp {src}')
    for src, index, flag, level, x, y, height in ACTORS:
        data = zone(src)
        actor = struct.unpack_from('<18H', data, 8+20*data[4]+36*index)
        kind = int(level == 40)
        require(actor[0] == index and actor[4:8] == (flag, 10510+kind, 1, level)
                and actor[14:16] == (x, y) and actor[17] == height, f'{code} actor {index}')
        opcode = 0x174 if code.endswith('J') else 0x178
        require(struct.unpack_from('<4H', event, 67+124*kind) ==
                (opcode, 590+kind, 0x8020+kind, 0), f'{code} battle script')
    print(code, '6 actors, 4 warps, 2 battle scripts')


if __name__ == '__main__':
    for code in sorted(CODES):
        check(code)
