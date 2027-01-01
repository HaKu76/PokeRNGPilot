"""Check the Castelia event and both sides of the entrance in each BW ROM."""
from nds_lab_storage import lab_runtime
import base64
import binascii
import ctypes
import struct
import subprocess

from ndspy.narc import NARC
from ndspy.rom import NintendoDSRom

from nds_bw_route import CODES, ROOT, find_rom, require
from nds_acceptance import verify_generation
from nds_haku import bw_haku


def battery():
    record = base64.b64decode(subprocess.check_output([
        'pwsh', '-NoProfile', '-File', str(ROOT/'tests/nds-castelia-fixture.ps1'), '-PartyRecord'
    ], cwd=ROOT).strip(), validate=True)
    source = ROOT/'work/pansage/before-gift.sav.bak'
    data = bytearray(bw_haku(source.read_bytes()))
    def crc(pos, length):
        return binascii.crc_hqx(data[pos:pos+length], 65535).to_bytes(2, 'little')
    for base in (0, 0x24000):
        table = base + 0x23f00
        blocks = [(1, base+0x400, 0xff0), (26, base+0x18e00, 0x534), (28, base+0x19500, 0x9c)]
        for index, pos, size in blocks:
            tag = table + 2*index
            require(crc(pos, size) == data[pos+size+2:pos+size+4] == data[tag:tag+2], 'Invalid source block')
        box, party = base+0x400+20*136, base+0x18e08+4*220
        require(len(record)==220 and record[:136] == data[box:box+136], 'Wrong event member')
        data[box:box+136] = data[party:party+136]
        data[party:party+220] = record
        # Stand one tile west of the street entrance. Enter through the map warp.
        for offset, value in ((128,34),(134,24),(142,46)):
            struct.pack_into('<H', data, base+0x19500+offset, value)
        for index, pos, size in blocks:
            tag = table + 2*index
            data[pos+size+2:pos+size+4] = data[tag:tag+2] = crc(pos, size)
        data[table+154:table+156] = crc(table,140)
    require(len(data)==524288,'Invalid battery length')
    return bytes(data)


def warp(zone, index):
    objects, actors, warps = zone[4:7]
    require(index < warps, 'Missing warp')
    pos = 8 + objects * 20 + actors * 36 + index * 20
    target, exit_index, _, _, x, _, y, width, height, _ = struct.unpack_from('<10H', zone, pos)
    return target, exit_index, x // 16, y // 16, width, height


def check(code):
    rom = NintendoDSRom.fromFile(find_rom(code, ROOT/'roms'))
    headers = NARC(rom.getFileByName('a/0/1/2')).files[0]
    zones = NARC(rom.getFileByName('a/1/2/5')).files
    scripts = NARC(rom.getFileByName('a/0/5/7')).files
    def field(zone, offset):
        return struct.unpack_from('<H', headers, zone * 48 + offset)[0]
    street = zones[field(34, 22)]
    lobby = zones[field(47, 22)]
    require(warp(street, 1) == (47, 0, 25, 46, 1, 3), code+' entrance')
    require(warp(lobby, 0) == (34, 1, 6, 12, 3, 1), code+' exit')
    event = scripts[field(47, 6)]
    shift = 0 if code.endswith('J') else 4
    require(struct.pack('<HH', 0x21c+shift, 251) in event and
            struct.pack('<HH', 0xa7+shift, 570) in event, code+' event')
    start = 8 + lobby[4] * 20
    actors = [struct.unpack_from('<18H', lobby, start + i*36) for i in range(lobby[5])]
    require([(a[5],a[14],a[15]) for a in actors[:2]] == [(1,4,6),(2,5,6)], code+' NPCs')
    print(code, 'Castelia entrance, exit, NPC positions and event checked')


if __name__ == '__main__':
    battery()
    # IRBJ, event Celebi in slot 5. Last sample during the ball animation.
    sample = dict(button='A', offset=0, tid=65424, sid=27819,
                  initial_seed='8784E506C1583342', seed_at_input='7264EA503AED9353',
                  pid_advances=274, iv_frame=0, memory_link=0, shiny_charm=0,
                  level=10, pid='6E8568B0', party_ivs=319731937)
    print(verify_generation(ctypes.CDLL(str(lab_runtime() / "pilot_pf3.dll")), 5,
                            (0,0,2,10,570,10,0,0), sample))
    for code in sorted(CODES):
        check(code)
