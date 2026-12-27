"""Verify the Gen V pre-throw bag reader against local retail code and scratch RAM.

python -B tests/tracker_capture_menu5.py [roms or individual .nds paths]
Reads ARM9, two overlays and item data. Never boots a game or opens saves.
"""
from pathlib import Path
from struct import pack_into, unpack_from
import sys

from lupa.lua53 import LuaRuntime
from ndspy.codeCompression import decompress
from tracker_capture4 import archive
from tracker_field4 import literal, read_overlay


ROOT = Path(__file__).resolve().parents[1]
GAMES = ("IRB", "IRA", "IRE", "IRD")
REGIONS = "JDFIOS"
BALLS = [*range(1, 17), *range(492, 501), 576]


def target(data, offset):
    """Local destination of a Thumb BL/BLX (the BW task manager is ARM)."""
    hi, lo = unpack_from("<HH", data, offset)
    assert hi >> 11 == 30 and lo >> 11 in (29, 31)
    displacement = ((hi & 2047) << 12) | ((lo & 2047) << 1)
    result = offset + 4 + ((displacement ^ 0x400000) - 0x400000)
    return result if lo & 0x1000 else result & ~3


def inspect_rom(stream, header, bw):
    # Get addresses from the game's code, independently of the Lua profile.
    bag = read_overlay(stream, header, 197 if bw else 286)
    view = read_overlay(stream, header, 94 if bw else 168)
    offset, _, arm_base, size = unpack_from("<4I", header, 0x20)
    stream.seek(offset)
    arm = decompress(stream.read(size))
    data = bag.data

    def unique(block, pattern):
        marker = bytes.fromhex(pattern)
        assert block.count(marker) == 1, pattern
        return block.index(marker)

    # White 2 US 021F5BA4: allocate UI, call GetTaskManager(), add a task
    # with the UI pointer in r2, priority 100 and the Thumb callback in r1.
    start = unique(data, "f8b5061cb1200090324cb089324b211c01220127")
    get = bag.ramAddress + target(data, start + 26) - view.ramAddress
    assert view.data[get:get+8] == bytes.fromhex("0148006800687047")
    global_ptr = literal(view.data, get)
    assert global_ptr == view.ramAddress + len(view.data)
    assert data[start+32:start+36] == bytes.fromhex("2a1c6423")
    callback = literal(data, start + 30)
    register = bag.ramAddress + target(data, start + 36) - arm_base
    # The task manager has 32 entries, each with priority, data and callback
    # at offsets 12, 16 and 20. Its circular list starts at +16, sentinel +8.
    init = unique(view.data, "29684860296820204968" if bw else "39684860396820204968")
    assert view.data[init+6:init+8] == bytes.fromhex("2020")
    alloc = view.ramAddress + target(view.data, init+10) - arm_base
    # Initialization builds 0x1c-byte nodes after the header and free list.
    # Check BW's ARM instructions separately from B2W2's Thumb instructions.
    if bw:
        assert arm[alloc-12:alloc] == bytes.fromhex("8002a0e1380080e21eff2fe1")
        assert bytes.fromhex("1c10a0e3950104e0282090e5040082e7") in arm[alloc-256:alloc]
        assert arm[register+68:register+80] == bytes.fromhex("0c5080e5106080e5147080e5")
        assert bytes.fromhex("081091e5300094e5341084e5181090e5") in arm[register-128:register]
    else:
        assert arm[alloc-8:alloc-2] == bytes.fromhex("400138307047")
        assert bytes.fromhex("1c25231c866a6b43f718f050ba607a60") in arm[alloc-160:alloc]
        assert arm[register+42:register+48] == bytes.fromhex("c46007614661")
        assert bytes.fromhex("88686863286b8169002905d14269002a03d001699047") in arm[register-68:register]

    # Only state 6 dispatches to the two-option prompt. The same handler
    # commits the item on choice 0; A returns the cursor byte at +13.
    dispatch = callback - 1 - bag.ramAddress
    assert data[dispatch:dispatch+16] == bytes.fromhex("70b50c1c2268051c506a012807d10021")
    assert data[dispatch+30:dispatch+52] == bytes.fromhex("53263601a15d142905d08a000f49201c89588847a055")
    table = literal(data, dispatch+42) - bag.ramAddress
    prompt = unpack_from("<I", data, table + 6*4)[0] - 1 - bag.ramAddress
    cancelled = target(data, prompt+4)
    assert data[cancelled:cancelled+14] == bytes.fromhex("0268116a012905d10021d1820068")
    assert data[prompt+16:prompt+22] == bytes.fromhex("512080002058")
    poll = bag.ramAddress + target(data, prompt+22) - arm_base
    assert arm[poll+144:poll+152] == bytes.fromhex("0121084204d00020")
    assert arm[poll+156:poll+160] == bytes.fromhex("687b38bd")
    assert data[prompt+40:prompt+48] == bytes.fromhex("002812d001283ad0")
    assert literal(data, prompt+82) - 0x1a == 0x533
    assert data[prompt+92:prompt+110] == bytes.fromhex("291c1a39615c2268201c490052183021515e")
    assert data[prompt+114:prompt+120] == bytes.fromhex("21681a3dc882")
    assert data[prompt+300:prompt+304] == bytes.fromhex("a85d0228")
    assert data[prompt+306:prompt+314] == bytes.fromhex("201c283000780128")

    # Raw item ID and stack size are copied together, four bytes per record.
    # The item getter checks both using pocket*0x90 + (page*6+column)*4.
    item = target(data, prompt+110)
    assert literal(data, item+2) == 0x533
    assert data[item:item+58] == bytes.fromhex(
        "18b40e4a0468825c5300e4183823e45e06236343c9188c009021131c4b43c018"
        "02199020c030105a002803d0c231515a002900d1002018bc7047")
    assert data[item-0x110:item-0x110+42] == bytes.fromhex(
        "084212d021489024c05c158831184443c85d3419800000191524240105535588049c0553c85d401cc855")
    assert unpack_from("<III", data, item-0x88)[::2] == (0x535, 0x539)
    assert data[item-0xb2:item-0xae] == bytes.fromhex("401e0621")
    items = archive(stream, header, "a/0/2/4")
    assert [i for i, entry in enumerate(items) if entry[13] == 4] == BALLS
    return global_ptr, callback


def simulate(lua, menu, code, global_ptr, callback):
    # Place the active task last. The other 31 clients and the last-used
    # item must not be mistaken for the open prompt or its current selection.
    mem = bytearray(0x400000)
    base = 0x02000000
    view, mgr, ui, cursor, args = [base+i*0x1000 for i in range(1, 6)]
    first = mgr + 0xb8
    last = first + 31*28

    def put(address, form, *values):
        pack_into("<"+form, mem, address-base, *values)

    def read(form):
        def get(address):
            assert base <= address < base + len(mem), (code, hex(address))
            return unpack_from("<"+form, mem, address-base)[0]
        return get

    game = lua.table(code=code)
    reads = [read(x) for x in "IHB"]

    def expect(value):
        actual = menu(game, *reads)
        assert actual == value, (code, actual, value)

    put(global_ptr, "I", view)
    put(view, "I", mgr)
    put(mgr, "5I", 32, 32, mgr, last, first)
    put(mgr+0x24, "II", mgr+0x38, first)
    for task in range(first, last+1, 28):
        put(task, "7I", mgr, task-28 if task != first else mgr+8,
            task+28 if task != last else mgr+8, 100, ui,
            callback if task == last else callback+2, 0)
    put(ui, "I", args)
    put(ui+0x144, "I", cursor)
    put(ui+0x530, "B", 6)
    put(ui+0x533, "B", 2)
    put(ui+0x537, "B", 16)
    put(ui+0x53b, "B", 2)
    put(args+0x16, "H", 4)
    for index in range(16):
        put(ui+0x270+4*index, "HH", 16-index, index+1)
        put(args+0x34, "H", index % 6)
        put(args+0x3c, "H", index // 6)
        expect(16-index)
    slot = ui+0x270+4*15
    for address, form, bad in (
            (mgr, "I", 33), (mgr+4, "I", 0), (mgr+4, "I", 31), (mgr+4, "I", 33),
            (mgr+0x28, "I", first+4), (last, "I", cursor), (last+24, "I", 1),
            (last+20, "I", callback+2), (last+12, "I", 99), (last+16, "I", 0),
            (ui+0x530, "B", 5), (ui+0x533, "B", 1), (cursor+13, "B", 1),
            (args+0x20, "I", 1), (args+0x24, "I", 1), (args+0x28, "B", 3),
            (args+0x34, "H", 6), (args+0x3c, "H", 0xffff),
            (slot, "H", 0), (slot, "H", 17), (slot+2, "H", 0), (slot+2, "H", 1000),
            (ui+0x537, "B", 15), (ui+0x53b, "B", 1), (first+8, "I", first),
            (first+8, "I", mgr+8), (first+8, "I", first+1), (first+8, "I", last+28)):
        original = read(form)(address)
        put(address, form, bad)
        expect(0)
        put(address, form, original)
    expect(1)
    # Validate the other ball item IDs and the physical end of a pocket.
    # These are layout tests, not claims of normal in-game availability.
    put(ui+0x537, "B", 36)
    put(ui+0x53b, "B", 5)
    put(args+0x34, "H", 5)
    put(args+0x3c, "H", 5)
    for item in BALLS[16:]:
        put(ui+0x270+4*35, "HH", item, 999)
        expect(item)
    put(ui+0x537, "B", 37)
    put(ui+0x53b, "B", 6)
    expect(0)


def main(paths):
    lua = LuaRuntime()
    menu = lua.execute((ROOT/"scripts/capture/capture.lua").read_text("utf8")).menu5
    for game in GAMES:
        assert menu(lua.table(code=game+"K"), None, None, None) is None
    seen = set()
    for path in paths:
        for file in path.rglob("*.nds") if path.is_dir() else [path]:
            with file.open("rb") as stream:
                header = stream.read(0x58)
                code = header[12:16].decode("ascii", "replace")
                if code[:3] not in GAMES or code[-1] not in REGIONS:
                    continue
                addresses = inspect_rom(stream, header, code[2] in "BA")
            simulate(lua, menu, code, *addresses)
            seen.add(code)
    if not seen:
        raise SystemExit("No supported Gen V cartridges found")
    print("Gen V bag menu and Lua fixtures:", len(seen), "versions", *sorted(seen))


if __name__ == "__main__":
    main([Path(x) for x in sys.argv[1:]] or [ROOT/"roms"])
