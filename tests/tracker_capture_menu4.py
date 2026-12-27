"""Offline cross-check of the Gen IV bag reader with retail ARM9/overlay helpers.

python -B tests/tracker_capture_menu4.py [roms or individual .nds paths]
Only runs isolated task, item, cursor and availability routines in scratch RAM.
Does not start a game or open save data.
"""
from pathlib import Path
from struct import pack, pack_into, unpack_from
import sys

from lupa.lua53 import LuaRuntime
from ndspy.codeCompression import decompress
from unicorn import Uc, UC_ARCH_ARM, UC_MODE_THUMB
from unicorn.arm_const import UC_ARM_REG_LR, UC_ARM_REG_PC, UC_ARM_REG_R0, UC_ARM_REG_SP

from tracker_capture4 import archive
from tracker_field4 import OVERLAY, literal, read_overlay
from tracker_records4 import branch_target, locations


ROOT = Path(__file__).resolve().parents[1]
BAGS = {11: 9, 16: 13, 12: 8}
ITEMS = {11: 'itemtool/itemdata/item_data.narc', 16: 'itemtool/itemdata/pl_item_data.narc', 12: 'a/0/1/7'}
BS, CTX, MGR, UI = 0x02300000, 0x02310000, 0x02320000, 0x02330000
ARGS, CURSOR, PARTY, PC = 0x02340000, 0x02341000, 0x02342000, 0x02350000
END = 0x023ff000


def verify(module, stream, header):
    code = header[12:16].decode("ascii")
    k = OVERLAY[header[12:15]]
    jp = int(code in ("ADAJ", "APAJ"))
    bag = read_overlay(stream, header, BAGS[k])
    battle = read_overlay(stream, header, k)
    offset, _, base, size = unpack_from("<4I", header, 32)
    stream.seek(offset)
    arm = decompress(stream.read(size))
    data, addr = bag.data, bag.ramAddress

    # The UI allocation literal sits next to the Thumb callback and state offset.
    assert data.count(pack("<I", 0x115c)) == 1
    z = data.index(pack("<I", 0x115c))
    callback = literal(data, z-144)
    assert callback == unpack_from("<I", data, z-4)[0] and literal(data, z-142) == 0x115c
    assert b"\x64\x22" in data[z-140:z-136]  # priority 100
    hook = addr + branch_target(data, z-136) - base
    creator = branch_target(arm, hook+44+6*jp)
    system = literal(arm, creator+4+6*jp)
    assert arm[creator+10+2*jp:creator+12+2*jp] == b"\x80\x69"  # system+0x18
    site, = [i for i in locations(arm, b"\x88\x61") if i%2 == 0 and arm[i-1] == 0x49 and literal(arm, i-2) == system]
    assert arm[site-8:site-6] == b"\xa0\x20"
    init = branch_target(arm, site-6)

    # State 3 handles Use/Cancel. On A, read the selected index at +0x27+pocket,
    # then the page in the item lookup helper. The output halfword is written last.
    dispatch = callback - 1 - addr
    assert literal(data, dispatch+2+2*jp) == 0x114a
    assert unpack_from("<H", data, dispatch+24+3*2)[0] == 0x40
    prompt = branch_target(data, dispatch+92)
    assert data[prompt+20+2*jp:prompt+22+2*jp] == b"\x68\x6b"
    poll = branch_target(data, prompt+22+2*jp)
    select = branch_target(data, prompt+76+2*jp)
    check = branch_target(data, prompt+104+2*jp)
    assert bytes.fromhex("27310978") in data[prompt+64:prompt+78]
    assert b"\x88\x83" in data[prompt+80:prompt+88]
    for field in (0x22, 0x23, 0x24):
        assert bytes((field, 0x30, 0, 0x78, 1, 0x28)) in data[check+288:check+420]
    size_pos = data.index(pack("<I", 0x114f), select-24, select+320)
    assert pack("<I", 0x1154) in data[size_pos+4:size_pos+12]
    count = check + (454 if jp else 434)
    assert data[count:count+2] == b"\x06\x28"  # full party
    boxes = addr + branch_target(data, count+6)

    # Decode the item table: HGSS uses different archive indices for Johto balls.
    items = archive(stream, header, ITEMS[k])
    table = arm.index(bytes.fromhex("010002000300010002000400050002000300060007000300")) - 8
    balls = list(range(1, 17)) + (list(range(492, 500)) if k == 12 else [])
    assert [unpack_from("<H", arm, table+8*i)[0] for i in balls] == [
        i for i, row in enumerate(items) if row[11] == 1]

    cpu = Uc(UC_ARCH_ARM, UC_MODE_THUMB)
    cpu.mem_map(base, 0x400000)
    cpu.mem_write(base, bytes(arm))
    cpu.mem_write(addr, bytes(data))
    cpu.mem_write(battle.ramAddress, bytes(battle.data))

    def call(address, *args):
        for i, arg in enumerate(args):
            cpu.reg_write(UC_ARM_REG_R0+i, arg)
        cpu.reg_write(UC_ARM_REG_SP, END-4096)
        cpu.reg_write(UC_ARM_REG_LR, END+1)
        cpu.emu_start(address | 1, END, count=15000000)
        assert cpu.reg_read(UC_ARM_REG_PC) == END, hex(address)
        return cpu.reg_read(UC_ARM_REG_R0)

    def put(p, form, *values):
        cpu.mem_write(p, pack("<"+form, *values))

    def r(p):
        return int.from_bytes(cpu.mem_read(p, 4), "little")

    def w(p):
        return int.from_bytes(cpu.mem_read(p, 2), "little")

    def b(p):
        if 0x02fffe00 <= p < 0x02fffe00+len(header):
            return header[p-0x02fffe00]
        return cpu.mem_read(p, 1)[0]

    g = module.identify(b)
    assert g.pointer == system+4, code

    def expect(value):
        result = module.menu4(g, r, w, b)
        assert result == value, (code, result, value)

    # Let the native allocator and creator build the circular list. Include
    # unrelated tasks before and after the bag; inactive pool entries don't count.
    assert call(base+init, 160, MGR) == MGR
    put(system+0x18, "I", MGR)
    call(base+creator, callback+4, 0, 10)
    task = call(base+creator, callback, UI, 100)
    call(base+creator, callback+8, 0, 200)
    put(system+4, "I", BS)
    put(system+0x48, "I", 1)  # A
    put(BS+0x30, "I", CTX)
    put(BS+0x44, "I", 2)
    put(BS+0x64, "II", PC, PARTY)
    put(PARTY, "II", 6, 1)
    put(CTX, "B", 7)
    put(CTX+8, "I", 5)
    put(UI, "I", ARGS)
    put(UI+0x34, "I", CURSOR)
    put(UI+0x114a, "B", 3)
    put(UI+0x114d, "B", 2)
    put(UI+0x1151, "B", len(balls))
    put(UI+0x1156, "B", (len(balls)-1)//6)
    put(ARGS, "I", BS)
    put(ARGS+0x1c, "H", 999)
    put(ARGS+0x20, "H", 999)
    put(CURSOR+8, "BB", 1, 0)
    assert call(addr+poll, CURSOR) == 0
    assert call(addr+check, UI) == 13
    for index, item in enumerate(balls):
        slot = UI + 0x15c + 4*index
        put(slot, "HH", item, 999)
        put(ARGS+0x29, "B", index % 6)
        put(ARGS+0x2e, "B", index // 6)
        assert call(addr+select, UI, index % 6) == item
        expect(item)
    put(CURSOR+9, "B", 1)
    assert call(addr+poll, CURSOR) == 1
    expect(0)
    put(CURSOR+9, "B", 0)
    put(slot+2, "H", 0)
    assert call(addr+select, UI, index % 6) == 0
    expect(0)
    put(slot+2, "H", 1)
    expect(item)

    for address, form, bad in (
            (callback-1, "I", 0), (system+4, "I", 0), (system+0x18, "I", END),
            (BS+0x2c, "I", 32), (BS+0x44, "I", 4), (BS+0x30, "I", 0), (CTX+8, "I", 6),
            (MGR, "H", 159), (MGR+2, "H", 0), (MGR+2, "H", 2), (MGR+2, "H", 161),
            (MGR+0xc, "I", 0), (MGR+0x20, "I", 0), (MGR+0x24, "I", 0),
            (task, "I", 0), (task+4, "I", task), (task+8, "I", task),
            (task+12, "I", 99), (task+16, "I", END), (task+20, "I", callback+4), (task+24, "I", 1),
            (UI, "I", 1), (UI+0x34, "I", 0), (UI+0x114a, "B", 2), (UI+0x114d, "B", 1),
            (UI+0x1151, "B", len(balls)-1), (UI+0x1151, "B", 37), (UI+0x1156, "B", 0),
            (ARGS, "I", CTX), (ARGS+0x10, "I", 1), (ARGS+0x22, "B", 1), (ARGS+0x23, "B", 1),
            (ARGS+0x24, "B", 1), (ARGS+0x26, "B", 1), (ARGS+0x29, "B", 6), (ARGS+0x2e, "B", 6),
            (CURSOR+8, "B", 0), (slot, "H", 0), (slot, "H", 17), (slot, "H", 500),
            (slot+2, "H", 1000), (BS+0x68, "I", 0), (PARTY+4, "I", 0), (PARTY+4, "I", 7)):
        original = {"I": r, "H": w, "B": b}[form](address)
        put(address, form, bad)
        expect(0)
        put(address, form, original)
    if g.dp:
        put(CTX, "B", 6)
        expect(0)
        put(CTX, "B", 7)
    if k != 12:
        put(slot, "H", 492)
        expect(0)
        put(slot, "H", item)
    assert module.menu4(g, r, w, lambda p: 255 if p == 0x02fffe1e else b(p)) is None
    expect(item)

    # Full party: never treat unread/zero RAM as free storage. Construct the
    # encrypted empty record produced by ZeroBoxMonData, using only scratch data.
    put(PARTY+4, "I", 6)
    expect(0)
    def boxed(species):
        # PID 0 gives ABCD order. Species is the only nonzero data halfword.
        block = bytearray(136)
        pack_into("<H", block, 6, species)
        state = species
        for i in range(64):
            state = (state*0x41c64e6d + 0x6073) & 0xffffffff
            pack_into("<H", block, 8+2*i, (state >> 16) ^ (species if i == 0 else 0))
        return bytes(block)

    empty, full = boxed(0), boxed(1)
    box, stride, current = (PC, 0x1000, PC+0x12000) if k == 12 else (PC+4, 0xff0, PC)
    for n in range(18):
        cpu.mem_write(box+n*stride, full*30)
    assert call(boxes, PC) == 18
    expect(0)
    for n in (0, 17):
        put(current, "I", n)
        record = box + n*stride
        cpu.mem_write(record, empty)
        assert call(boxes, PC) == n
        assert call(addr+check, UI) == 13
        expect(item)
        cpu.mem_write(record, full)
        expect(0)
    cpu.mem_write(box+17*stride+29*136, empty)
    assert call(boxes, PC) == 17
    expect(item)
    put(current, "I", 18)
    expect(0)


def main(paths):
    lua = LuaRuntime()
    module = lua.execute((ROOT/"scripts/capture/capture.lua").read_text("utf8"))
    for game in OVERLAY:
        assert module.menu4(lua.table(code=game.decode()+"K"), None, None, None) is None
    seen = set()
    for path in paths:
        for file in path.rglob("*.nds") if path.is_dir() else [path]:
            with file.open("rb") as stream:
                header = stream.read(0x160)
                if header[12:15] not in OVERLAY:
                    continue
                verify(module, stream, header)
                seen.add(f"{header[12:16].decode()}-r{header[0x1e]}")
    if not seen:
        raise SystemExit("No supported Gen IV cartridges found")
    print("Gen IV bag menu and Lua fixtures:", len(seen), "revisions", *sorted(seen))


if __name__ == "__main__":
    main([Path(x) for x in sys.argv[1:]] or [ROOT/"roms"])
