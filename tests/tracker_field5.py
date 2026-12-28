"""Offline field layout check. Uses local ROMs only and never writes game data.

Use --require-korean to require all four original Korean cartridges and the
compiled reader. Other regions and synthetic RAM do not satisfy that check.
"""
import argparse
import hashlib
from pathlib import Path
import struct
import subprocess
from tracker_reader import reader
import tempfile

import ndspy.rom
from ndspy.narc import NARC
import ndspy.codeCompression


FIXED_REGIONS = "JDFIOS"
KOREAN = {"IRBK": "Black", "IRAK": "White", "IREK": "Black 2", "IRDK": "White 2"}


def game_code(path):
    with path.open("rb") as f:
        return f.read(16)[12:16].decode("ascii", errors="replace")


def korean_cartridges(paths):
    catalog = {title: digest for digest, title in
               (row.split("\t", 1) for row in Path("assets/roms.tsv").read_text("utf8").splitlines())}
    found = {}
    for path in paths:
        code = game_code(path)
        if code not in KOREAN or code in found:
            continue
        # Do not accept a renamed or region-patched copy as an independent sample.
        title = f"Pocket Monsters - {KOREAN[code]} (Korea) (NDSi Enhanced).nds"
        digest = hashlib.sha1()
        with path.open("rb") as f:
            for block in iter(lambda: f.read(1 << 20), b""):
                digest.update(block)
        if digest.hexdigest() != catalog[title]:
            print(code, "skipped non-catalog ROM", path.name)
            continue
        found[code] = path
    return found.values()


def require_all_korean(verified):
    missing = sorted(KOREAN.keys() - set(verified))
    if missing:
        raise SystemExit("Korean field verification incomplete. Missing original ROMs: " + " ".join(missing))


def verify_field_references(overlay, tick, field, code):
    # Independent of the team's address and of the flag getter used at runtime.
    # The weather getters, setter and countdown use the same global object.
    # Check each Thumb wrapper's function pointer against the routine it calls.
    data = overlay.data
    bss = overlay.ramAddress + len(data)
    assert bss <= field and field + 0x168 <= bss + overlay.bssSize, code
    assert data[tick-0x28:tick-0x8] == bytes.fromhex(
        "00680006000e70470168002901d0406870470020704700000160426070470000"
    ), code
    for literal, target in ((-0x144, -0x28), (-0x134, -0x20), (-0x120, -0x10), (-0x110, 0)):
        at = tick + literal
        wrapper = "191c0148014b1847" if target == -0x10 else "0148024b1847c046"
        assert data[at-8:at] == bytes.fromhex(wrapper), code
        obj, handler = struct.unpack_from("<II", data, at)
        assert obj == field and handler == overlay.ramAddress + tick + target + 1, code
    # Initialisation and the seven remaining field-condition wrappers.
    for literal in (-0x154, -0xec, -0xe0, -0xcc, -0xbc, -0xa0, -0x90, -0x80):
        assert struct.unpack_from("<I", data, tick + literal)[0] == field, (code, literal)


def verify(path, profiles, folder=None):
    code = game_code(path)
    if code not in profiles or code[:3] not in ("IRB", "IRA", "IRE", "IRD"):
        return None
    bw = code[2] in "BA"
    key = 93 if bw else 167
    rom = ndspy.rom.NintendoDSRom.fromFile(str(path))
    arm = ndspy.codeCompression.decompress(rom.arm9)
    # SWAN IRDO BtlSetup_SetNet1v1Single/Double, SetNetTriple/Rotation.
    # Locate the four wrappers independently of the tracker profile. All
    # pass their style in r2 to the same Thumb BtlSetup_SetNetImpl.
    calls = []
    for style in range(4):
        marker = bytes.fromhex("0097019402900aa80088311c") + bytes([style, 0x22]) + bytes.fromhex("0390281c0023")
        pos = arm.index(marker) + len(marker)
        assert arm.count(marker) == 1, code
        hi, lo = struct.unpack_from("<HH", arm, pos)
        assert hi & 0xf800 == 0xf000 and lo & 0xf800 == 0xf800, code
        calls.append(pos + 4 + ((hi & 2047) - 2048) * 4096 + (lo & 2047) * 2)
    assert len(set(calls)) == 1 and 0 < calls[0] < pos, code
    if code == "IRDO":
        assert calls[0] + rom.arm9RamAddress == 0x20181a4

    if not bw:
        # PlayerSave_GetNowSpawnZone returns the block base. Next spawn,
        # escape and return use offsets 0x38, 0x54 and 0x70 respectively.
        start = arm.index(bytes.fromhex("70470000383070475430704770307047"))
        assert arm[start-40:start-36] == bytes.fromhex("a8207047"), code
    # Check the packaged target categories against each game's move table.
    # DecideMoveTargetAutoForClient checks flag 11 for cross-field moves.
    moves = NARC(rom.getFileByName("a/0/2/1")).files
    target_ids = (10, 5, 3, 2, 9, 11, 4, 7, 12, 8, 12, 6, 4, 1)
    ranges = Path("assets/ironmon/range5.bin").read_bytes()
    assert len(ranges) == 560 and len(moves) >= 560
    for move in range(1, 560):
        record = moves[move]
        target = target_ids[record[20]]
        if target in (5, 10) and record[33] & 8:
            target = 22
        assert ranges[move] == target, (code, move, ranges[move], target)
    # Condition ID, kind and min/max duration in the Gen V move table.
    for move, ident, kind, low, high in (
        (213, 7, 3, 0, 0), (171, 9, 1, 0, 0), (259, 12, 1, 0, 0),
        (281, 14, 2, 2, 2), (377, 15, 2, 5, 5), (73, 18, 1, 0, 0),
        (195, 20, 2, 4, 4), (275, 21, 1, 0, 0),
        *((m, 17, 1, 0, 0) for m in (193, 316, 357)),
        *((m, 8, 4, 5, 6) for m in (20, 35, 83, 128, 250, 328, 463)),
    ):
        record = moves[move]
        assert record[8:10] == bytes([ident, 0]) and record[11:14] == bytes([kind, low, high]), (code, move)
    overlays = rom.loadArm9Overlays([key,key+2])
    overlay = overlays[key]
    # SWAN IRDO HandlerPersimBerry and its use callback pass condition 6.
    # The default berry dispatcher calls CheckCondition, which indexes
    # BattleMon + 0x1c + 4 * condition and tests the low three bits.
    data = overlay.data
    # SWAN IRDO SetMoveCondition writes the word and clears its elapsed byte.
    # Condition_GetParam extracts bits 15..30 for binding (kind 4).
    assert bytes.fromhex("a00029180698c86128190021ac300170") in data, code
    assert bytes.fromhex("042905d14000000c0004000c") in data, code
    # GetMonID and Condition_GetMonID (kinds 3 and 4 use different bit fields).
    assert bytes.fromhex("407e704780897047") in data, code
    assert bytes.fromhex("0fb4009a5007430fd005810e5004800e032b03d10806000e04b07047042b03d10006000e04b07047") in data, code
    # HandlerForesight / HandlerMiracleEye pass Ghost / Dark to the same setter.
    eye = data.index(bytes.fromhex("009000a8072100f084fc00991e20"))
    assert data[eye+56:eye+70] == bytes.fromhex("009000a8102100f068fc00991e20"), code
    # HandlerCurse, HandlerGastroAcid and HandlerSmackDown construct a
    # permanent condition with IDs 10, 16 and 31. Aqua Ring uses 35.
    for pattern in ("061cf7730a207060", "e57310206060", "061cf4731f207060", "23212327"):
        assert bytes.fromhex(pattern) in data, (code, pattern)
    berry = bytes.fromhex("08b5062300f032f808bd000008b5062300f04ef808bd0000")
    check = bytes.fromhex("89004018c0694007400f01d00120704700207047")
    assert data.count(berry) == data.count(check) == 1, code
    branch = data.index(berry) + 0x13e
    hi, lo = struct.unpack_from("<HH", data, branch)
    assert hi & 0xf800 == 0xf000 and lo & 0xf800 == 0xf800, code
    dest = branch + 4 + ((hi & 2047) - 2048) * 4096 + (lo & 2047) * 2
    assert dest == data.index(check), code
    side = overlays[key+2]
    assert side.ramAddress == 0x06898020 and side.bssSize == 0x1c0, code
    assert side.data[0xbfc:0xc08] == bytes.fromhex("e0214143244a280151180c18"), code
    base = struct.unpack_from("<I",side.data,0xc94)[0]
    assert base == side.ramAddress+len(side.data) and base in (0x689e7c0,0x689e7e0,0x689e960), code
    assert bytes.fromhex("68684007400f022816d1a868401ca8606968c905890e88420ed3") in side.data, code
    table = struct.unpack_from("<I",side.data,0xc98)[0]-side.ramAddress
    for index,limit in enumerate((1,1,1,1,1,1,3,2,1,1,1,1,1,1)):
        effect,handler,layers=struct.unpack_from("<III",side.data,table+12*index)
        assert (effect,layers)==(index,limit),code
    # Condition_CheckFloating: grounding checks 21/31, then lifting checks 32/30.
    assert bytes.fromhex("10b50c1c201c152100f022f8002803d04120012100f024f8201c1f2100f028f8002803d04120012100f02af8201c202100f02ef8002805d1201c1e2100f030f8002803d05120012100f032f8") in side.data, code
    data = overlay.data
    # SWAN IRDO 0219C198, triple target list. A center attacker
    # (positions 2/3) gets all three opponents. An edge gets column 1
    # followed by 0 -> 2 or 2 -> 0. Check the actual target converter
    # reached by BL too, since the other trainer numbers from their left.
    def branch(at):
        hi, lo = struct.unpack_from("<HH", data, at)
        assert hi & 0xf800 == 0xf000 and lo & 0xf800 == 0xf800, code
        return at + 4 + ((hi & 0x7ff) - ((hi & 0x400) << 1)) * 4096 + (lo & 0x7ff) * 2

    edge = data.index(bytes.fromhex("e805020e01d1022202e0022a00d100220220291c"))
    assert data[edge-8:edge-6] == bytes.fromhex("0122"), code
    opposite = branch(edge+20)
    assert data[opposite:opposite+22] == bytes.fromhex("0120084204d15000401c0006000e70475006000e7047"), code
    center = branch(edge-100)
    assert data[center:center+16] == bytes.fromhex("022801d0032801d10120704700207047"), code
    assert [data[edge-d] for d in (48,36,24)] == [0,1,2], code
    # TransformCheck at IRDO 021BC594 extracts bit 5 from byte 0x1b.
    check = bytes.fromhex("c07e8006c00f7047")
    assert data.count(check) == 1, (code, data.count(check))
    if code == 'IRDO':
        assert overlay.ramAddress + data.index(check) == 0x21bc594
        assert overlay.ramAddress + edge == 0x219c208

    # SWAN IRDO IsSubstituteActive 021BC5BC tests BattleMon +0x1f2 (u16).
    assert bytes.fromhex("0349405a002801d00120704700207047f2010000") in data, code
    # IsIllusionEnabled and TransformCheck read bits 6 and 5 at +0x1b.
    assert bytes.fromhex("c07e4006c00f7047") in data, code
    # SWAN IRDO TransformSet 021BC490, TransformCheck 021BC594.
    # Save 29 pairs of words plus one word (0xec), copy 63 pairs
    # (0x1f8), then restore the prefix including the species at +0xc.
    check = data.index(check)
    transform = data[check-260:check]
    assert transform[46:58] == bytes.fromhex("1d2203cd03c3521efbd12868"), code
    assert transform[68:80] == bytes.fromhex("3f22844603cb03c5521efbd1"), code
    assert transform[84:96] == bytes.fromhex("1d2503cb03c26d1efbd11868"), code
    assert transform[222:230] == bytes.fromhex("e17e20200843e076"), code
    assert bytes.fromhex("8089704705218901405c7047") in data[check-0x2000:check], code
    # BattleMon stat writes in panel order. SWAN poke_param.h
    # defines PF_ATK, PF_DEF, PF_SPA, PF_SPD and PF_SPE.
    start = data.index(bytes.fromhex("a2210022"), check-0x2000, check)
    for n, field_id in enumerate((0xa2, 0xa3, 0xa5, 0xa6, 0xa4)):
        at = start + 16*n
        assert data[at:at+4] == bytes([field_id, 0x21, 0, 0x22]), code
        dest = bytes([0xee+2*n, 0x31, 8, 0x80]) if n < 4 else bytes.fromhex("f6352880")
        assert data[at+(10 if n < 4 else 8):][:4] == dest, code
    # SWAN IRDO 021D5B3C. The countdown skips 255 and clears weather at zero.
    tick = bytes.fromhex("0268002a0bd04168ff2908d0491e416005d111060a0e00210160101c70470020")
    assert bytes.fromhex("89004018c06970474018ac3000787047") in data, code
    assert bytes.fromhex("ac35285d401c2855295d01988142") in data, code
    assert data.count(tick) == 1, code
    wrapper = data.index(tick) - 0x88
    assert data[wrapper:wrapper+8] == bytes.fromhex("011c0148014b1847"), code
    field, getter = struct.unpack_from("<II", data, wrapper+8)
    verify_field_references(overlay, wrapper+0x88, field, code)
    offset = getter - 1 - overlay.ramAddress
    assert field % 4 == 0 and 0x02000000 <= field <= 0x02400000 - 0x168, code
    assert getter & 1 and 0 <= offset <= len(data) - 12, code
    # The field flag table is indexed by four-byte words at field + 0x148.
    assert data[offset:offset+12] == bytes.fromhex("890041185220800008587047"), code
    # IRDO 021D5B9C: set the flag, store the condition at +0x28 and
    # clear elapsed turns at +0x48. Follow the actual calls from the
    # eight-slot update loop, not offsets specific to the English game.
    setter = bytes.fromhex("0120a100b8516a1808984a21906200209064")
    assert data[wrapper+0xe8:wrapper+0xe8+len(setter)] == setter, code
    loop = bytes.fromhex("1dd0a0003518281c28300068")
    assert data.count(loop) == 1, code
    update = data.index(loop)
    assert branch(update-6) == offset, code
    duration = branch(update+12)
    # Kinds 2 and 4 return duration bits 3..8.
    assert data[duration:duration+36] == bytes.fromhex(
        "0fb400984107c005490f800e022903d10006000e04b07047042903d10006000e04b07047"
    ), code
    # Increment elapsed, compare it to duration, and clear the condition,
    # counter and flag together on expiry.
    assert data[update+16:update+30] == bytes.fromhex("002814d0a96c491ca96481420fd3"), code
    clear = branch(update+48)
    assert data[clear+18:clear+34] == bytes.fromhex("a91988624a208c6480000c5020300c50"), code
    if folder is not None:
        # Pass only the loaded overlay to the compiled reader, never a save.
        name = f"{code}_{overlay.ramAddress-0x2000000}_{profiles[code]-0x2000000}_{field-0x2000000}_{wrapper}.bin"
        (folder / name).write_bytes(data)
    delta = profiles[code] - field
    if code[3] in FIXED_REGIONS:
        expected = (0x3E600 if bw else 0x40AE4) if code[3] == "J" else (0x3E5C0 if bw else 0x40B04)
        assert delta == expected, (code, hex(delta))
    else:
        print(code, "dynamic locator, field", hex(field), "observed ROM delta", hex(delta))
    return code


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--reader", action="store_true")
    parser.add_argument("--require-korean", action="store_true")
    parser.add_argument("roms", type=Path, nargs="*")
    args = parser.parse_args()
    lines = Path("assets/ironmon/nds.txt").read_text().splitlines()
    profiles = {s.split()[0]: int(s.split()[2]) for s in lines if s.startswith("IR")}
    files = args.roms or (path for root in (Path("roms"), Path("dist/roms"))
                          for path in root.rglob("*.nds") if path.is_file())
    if args.require_korean:
        files = korean_cartridges(files)
    with tempfile.TemporaryDirectory() as tmp:
        folder = Path(tmp) if args.reader or args.require_korean else None
        verified = [code for path in files if (code := verify(path, profiles, folder))]
        if not verified:
            if args.require_korean:
                require_all_korean(verified)
            raise SystemExit("No supported local Gen V ROMs found")
        print("Gen V ROM layouts checked:", len(verified), " ".join(sorted(verified)))
        print("Fixed field offsets checked:", sum(code[3] in FIXED_REGIONS for code in verified), flush=True)
        if folder:
            subprocess.run([reader(), "field", tmp], check=True)
        if args.require_korean:
            print("Verified Korean cartridges:", len(verified), "/ 4", *sorted(verified), flush=True)
            require_all_korean(verified)
