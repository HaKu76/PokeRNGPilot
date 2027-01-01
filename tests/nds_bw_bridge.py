"""Verify the native Route 18 and Marvelous Bridge gifts in each Black/White ROM."""
import struct
from ndspy.narc import NARC
from ndspy.rom import NintendoDSRom
from nds_bw_castelia import warp
from nds_bw_route import CODES, ROOT, find_rom, require


def check(code):
    rom = NintendoDSRom.fromFile(find_rom(code, ROOT/'roms'))
    headers = NARC(rom.getFileByName('a/0/1/2')).files[0]
    zones = NARC(rom.getFileByName('a/1/2/5')).files
    scripts = NARC(rom.getFileByName('a/0/5/7')).files

    def field(zone, offset):
        return struct.unpack_from('<H', headers, zone*48+offset)[0]

    def area(zone):
        return zones[field(zone, 22)]

    for zone, index, target in ((387,0,(388,0,636,737)), (388,0,(387,0,3,10)),
                                (384,1,(263,0,20,3)), (263,0,(384,1,14,31))):
        require(warp(area(zone),index)[:4] == target, f'{code} warp {zone}')
    for zone, index, event, x, y, op, species in (
            (388,0,1,3,5,0x10b,636), (263,5,4,38,31,0x108,129)):
        data = area(zone)
        actor = struct.unpack_from('<18H',data,8+20*data[4]+36*index)
        require((actor[0],actor[5],*actor[14:16])==(index,event,x,y),f'{code} actor {zone}')
        script = scripts[field(zone,6)]
        off = (event-1)*4
        start = off+4+struct.unpack_from('<I',script,off)[0]
        opcode = op if code.endswith('J') else op+4
        pattern = struct.pack('<4H',opcode,0x8010,species,0)
        if species == 129:
            pattern += struct.pack('<H',5)
        require(script.count(pattern)==1 and pattern in script[start:start+400],f'{code} gift {species}')
    print(code, '4 warps, 2 actors, 2 gifts')


if __name__ == '__main__':
    for code in sorted(CODES):
        check(code)
