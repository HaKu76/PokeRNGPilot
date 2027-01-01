"""Check the Seaside Cave stairs and the Crustle script in every B2/W2 ROM."""
import struct
from nds_bw2_birds import CODES, require
from nds_bw2_jelly import read_archives
from nds_bw_castelia import warp


def check(code):
    headers, maps, scripts = read_archives(code)
    def field(zone, offset):
        return struct.unpack_from('<H', headers, zone * 48 + offset)[0]

    cave = maps[field(515, 22)]
    stairs = maps[field(516, 22)]
    require(warp(stairs, 0) == (515, 3, 9, 14, 1, 1)
            and warp(cave, 3) == (516, 0, 16, 15, 1, 1), f'{code} stairs')
    actor = struct.unpack_from('<17Hh', cave, 8 + cave[4] * 20 + 9 * 36)
    require(actor[:2] == (9, 326) and actor[4:6] == (868, 6)
            and actor[14:] == (29, 10, 0, 3), f'{code} Crustle actor')
    script = scripts[field(515, 6)]
    start = 24 + struct.unpack_from('<I', script, 20)[0]
    event = script[start:]
    battle = 0x170 if code.endswith('J') else 0x174
    require(event[6:10] == struct.pack('<HH', 16, 368)
            and event.count(struct.pack('<4H', battle, 558, 42, 128)) == 1
            and struct.pack('<HH', 35, 868) in event, f'{code} Crustle event')
    print(code, 'Seaside Cave verified')


if __name__ == '__main__':
    for code in CODES:
        check(code)
