"""Verify the airport, flight and Nature Preserve encounter in each B2/W2 ROM."""
import struct
from nds_bw2_birds import CODES, require
from nds_bw2_jelly import read_archives
from nds_bw_castelia import warp


def check(code):
    headers, maps, scripts = read_archives(code)

    def field(zone, offset):
        return struct.unpack_from('<H', headers, zone*48+offset)[0]

    def event(zone, index, expected):
        area = maps[field(zone,22)]
        actor = struct.unpack_from('<17Hh',area,8+area[4]*20+index*36)
        require((actor[0],actor[1],*actor[4:6],*actor[14:])==expected, f'{code} actor {zone}')
        script = scripts[field(zone,6)]
        entry = actor[5]*4
        return script[entry+struct.unpack_from('<I',script,entry-4)[0]:]

    shift = 0 if code.endswith('J') else 4
    require(warp(maps[field(107,22)],3)==(111,1,92,295,1,1),f'{code} airport door')
    clerk = event(111,6,(6,76,0,6,14,17,0,0))
    require(struct.pack('<3H',630,1,0x8020) in clerk and
            struct.pack('<6H',0xc0+shift,584,21,0,31,0) in clerk, f'{code} Permit or flight')
    battle = event(584,1,(1,344,946,1,41,35,0,0))
    require(struct.pack('<4H',0x293+shift,612,60,0) in battle and
            struct.pack('<HH',35,946) in battle, f'{code} Haxorus')
    print(code,'airport and preserve verified')


if __name__=='__main__':
    for code in CODES:
        check(code)
