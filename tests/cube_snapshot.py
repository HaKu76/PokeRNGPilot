"""Replay the GC6J Japanese starter-pair fixtures (empty daycare) against the tracker without running a game.

Usage: python tests/cube_snapshot.py dist/states/GC6J
Requires lupa and lz4. No snapshot bytes or trainer identifiers are persisted.
"""
from pathlib import Path
import struct
import sys

from lupa.lua53 import LuaRuntime
from lz4.block import decompress


def memory(path):
    raw = path.read_bytes()
    assert raw[:6] == b"GC6J01"
    # Dolphin State.cpp WriteHeadersToFile, followed by one LZ4 block.
    pos = 32 + struct.unpack_from("<I", raw, 28)[0]
    version, codec, extra, size = struct.unpack_from("<HHIQ", raw, pos)
    assert version == codec == 1 and size <= 256 * 1024 * 1024
    pos += 16 + extra
    length = struct.unpack_from("<I", raw, pos)[0]
    assert length == len(raw) - pos - 4
    payload = decompress(raw[pos + 4:], uncompressed_size=size)
    assert len(payload) == size
    # Memmap.cpp MemoryManager::DoState, with 32 MiB physical RAM.
    header = struct.pack("<II?I?I", 1 << 25, 1 << 18, True, 1 << 25, False, 0)
    start = payload.index(header + raw[:6]) + len(header)
    return memoryview(payload)[start:start + (1 << 25)]


def replay(ram, script):
    lua = LuaRuntime()
    env = lua.globals()
    env.ReadValue8 = lambda i: ram[i]
    env.ReadValue16 = lambda i: struct.unpack_from(">H", ram, i)[0]
    env.ReadValue32 = lambda i: struct.unpack_from(">I", ram, i)[0]
    lua.execute("""
        output = ""
        function GetGameID() return "GC6J01" end
        function GetFrameCount() return 1 end
        os = {getenv=function(key) return key=="PRP_CODE" and "GC6J" or "fixture" end}
        io = {open=function(_, mode)
            if mode=="w" then
                return {write=function(_,s) output=output..s end,close=function() end}
            end
        end}
    """)
    lua.execute(script)
    env.onScriptStart()
    env.onScriptUpdate()
    rows = env.output.splitlines()
    assert rows[0].split()[3] == "GC6J"
    if env.ReadValue32(0x464360 - 0x178) == 912:
        assert rows[2:9] == ["-"] * 7 and len(rows) == 10
        return "hidden"
    # Locate the save block by its config marker and starter pair,
    # independently of the script's live pointer chain.
    data = bytes(ram)
    marker = bytes.fromhex("0b030101")
    candidates = []
    pos = data.find(marker)
    while pos >= 0:
        base = pos - 8
        if base >= 0 and base + 0x8170 < len(data):
            if (env.ReadValue16(base + 0xA8), env.ReadValue16(base + 0x1E0)) == (197, 196):
                candidates.append(base)
        pos = data.find(marker, pos + 1)
    base, = [b for b in candidates if env.ReadValue32(b + 0xA4) == int(rows[1])]
    assert [int(line.split()[0]) for line in rows[2:4]] == [197, 196]
    # CK3 offsets from PKHeX, including physical / special stat ordering.
    for index, line in enumerate(rows[2:4]):
        mon = base + 0xA8 + index * 0x138
        fields = list(map(int, line.split()))
        assert fields[1] == env.ReadValue32(mon + 4)
        assert fields[2] == ram[mon + 0x60]
        assert fields[4:10] == list(struct.unpack_from(">6H", ram, mon + 0x8C))
        assert fields[10] == env.ReadValue16(mon + 0x8A)
        assert fields[20] == env.ReadValue16(mon + 0x88)
        ivs = struct.unpack_from(">6H", ram, mon + 0xA4)
        assert [fields[3] >> shift & 31 for shift in (0, 5, 10, 20, 25, 15)] == list(ivs)
    pouch = dict(struct.iter_unpack(">HH", ram[base + 0x7F8:base + 0x848]))
    bag = list(map(int, rows[9].split()))
    pouch.pop(0, None)
    assert bag[2] == len(pouch) and len(bag) == 3 + 3 * len(pouch)
    assert {bag[i]: bag[i + 1] for i in range(3, len(bag), 3)} == pouch
    seconds = struct.unpack_from(">f", ram, base + 0x28)[0]
    wallet = struct.unpack_from(">III", ram, base + 0xAFC)
    count = env.ReadValue16(base + 0x82B0)
    entries = {env.ReadValue16(base + 0x82B4 + i * 12) & 0x3fff for i in range(count)}
    assert entries == {196, 197} and count == 2
    assert rows[10].split() == ["stats", *map(str, wallet), str(int(seconds)), str(count)]
    entry = env.ReadValue32(0x466380) - 0x80000000
    scene = env.ReadValue32(env.ReadValue32(entry) - 0x80000000 + 12)
    assert env.ReadValue32(entry + 4) == scene + 0x5001
    assert [line for line in rows if line.startswith("location ")] == ([f"location {scene}"] if 0 < scene < 900 else [])
    assert ram[base + 0x8170] == 0 and rows[12] == "care 0 0 0 0"
    return "intro" if seconds < 1 else "field"


if __name__ == "__main__":
    script = Path("scripts/dolphin.lua").read_text(encoding="utf-8")
    results = [replay(memory(path), script) for path in Path(sys.argv[1]).glob("GC6J-TID*-*.sav")]
    assert set(results) == {"hidden", "intro", "field"}
    print("GC6J samples", len(results), sorted(results))
