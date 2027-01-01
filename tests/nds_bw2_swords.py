"""B2/W2 Route 13, Route 22 and Route 11 battery fixtures. No file writes.

Walk Down (638), Right (639) or Left (640) from gate() into the route.
Save in game there. Only positioned() may use that native actor cache.
Each route's save supports both levels. Face Up after loading the result.
"""
import struct
from datetime import date
from typing import NamedTuple

from nds_bw2_birds import CODES, HAKU, gate as route4_gate, refresh, require, validate
from nds_bw2_jelly import flag, read_archives, set_flag


class Route(NamedTuple):
    dex: int
    entrance: tuple  # map, player X/Y, exit index, exit X/Y, width, height
    road: tuple      # map, return X/Y, width, height
    actor: tuple     # id, hide flag, event, native X/Z/Y after entry
    story: tuple     # completed introduction variable, expected value
    rematch: int
    captured: int


ROUTES = {
    18: Route(638, (371, 5, 8, 0, 5, 9, 3, 1), (370, 644, 207, 1, 1),
              (21, 802, 5, 684, 0, 190), (0x40db, 1), 302, 303),
    20: Route(639, (231, 61, 12, 3, 62, 12, 1, 1), (474, 709, 136, 1, 1),
              (6, 810, 2, 725, 0, 138), (0x40e3, 2), 329, 330),
    22: Route(640, (366, 2, 4, 0, 1, 4, 1, 3), (365, 503, 174, 1, 3),
              (0, 801, 4, 468, 0, 175), (0x40da, 1), 300, 301),
}


def route(code, slot):
    require(code in CODES and slot in range(18, 24), "Unexpected B2/W2 version or encounter")
    return ROUTES[slot & ~1]


def boot_date(code, slot=18):
    route(code, slot)
    return date(2026, 1, 1)


def check_story(data, base, target):
    variable, value = target.story
    require(struct.unpack_from("<H", data, base + 0x1ff00 + 2*(variable - 0x4000))[0] == value,
            f"Expected completed introduction for {target.dex}")
    require(not flag(data, base, target.actor[1]) and not flag(data, base, target.captured),
            f"{target.dex} hidden or already caught")


def gate(code, raw, slot=18):
    """Start one tile before the native warp. Keep both original parties."""
    target = route(code, slot)
    area, x, y = target.entrance[:3]
    pos = (x * 65536 + 32768, 0, y * 65536 + 32768)
    # Reuse the source hash, IDs, badges, HAKU names and rail cache cleanup.
    data = bytearray(route4_gate(code, raw))
    for base in (0, 0x26000):
        check_story(data, base, target)
        set_flag(data, base, 2774, flag(raw, base, 2774))
        set_flag(data, base, target.rematch, slot % 2)
        struct.pack_into("<4I", data, base + 0x19580, area, *pos)
        struct.pack_into("<H", data, base + 0x19504, area)
        struct.pack_into("<4I", data, base + 0x1950c, 0, *pos)
        refresh(data, base, (28, 45))
    validate(data, code)
    return bytes(data)


def positioned(code, raw, slot=18):
    """Reuse a native save for the other level only after verifying the actor."""
    target = route(code, slot)
    area = target.road[0]
    index, hide, event, x, z, y = target.actor
    data = bytearray(raw)
    validate(data, code)
    for base in (0, 0x26000):
        require(data[base+0x19404:base+0x1940e] == data[base+0x23ba4:base+0x23bae] == HAKU,
                "Unexpected player or rival")
        require(struct.unpack_from("<I", data, base + 0x19580)[0] == area, "Wrong route")
        check_story(data, base, target)
        actors = [p for p in range(base+0x1e200, base+0x1f600, 80)
                  if data[p] and data[p+8] == index and struct.unpack_from("<H", data, p+16)[0] == area]
        require(len(actors) == 1, f"Expected one actor for {target.dex} on map {area}")
        actor = struct.unpack_from("<22H", data, actors[0])
        require(actor[11:13] == (hide, event) and actor[19:22] == (x, z, y),
                f"Unexpected {target.dex} actor {actor}")
        for offset, value in ((0x86, x), (0x8a, z), (0x8e, y + 1)):
            struct.pack_into("<H", data, base + 0x19500 + offset, value)
        set_flag(data, base, target.rematch, slot % 2)
        refresh(data, base, (28, 45))
    validate(data, code)
    return bytes(data)


def check_rom(code):
    """Verify both warp directions, presence, level selection and respawn."""
    from nds_bw_castelia import warp
    headers, maps, scripts = read_archives(code)

    def field(area, offset):
        return struct.unpack_from("<H", headers, 48 * area + offset)[0]

    def words(*values):
        return struct.pack(f"<{len(values)}H", *values)

    def start(script, event):
        return 4 * event + struct.unpack_from("<I", script, 4*(event-1))[0]

    delta = 0 if code.endswith("J") else 4
    for target in ROUTES.values():
        dex, entrance, road, actor, story, rematch, captured = target
        source, _, _, door, *exit_tiles = entrance
        area, *return_tiles = road
        index, hide, event, x, z, y = actor
        room = maps[field(area, 22)]
        require(warp(maps[field(source, 22)], door) == (area, 0, *exit_tiles)
                and warp(room, 0) == (source, door, *return_tiles), f"{code} warp {source}")
        npc = struct.unpack_from("<18H", room, 8 + room[4]*20 + 36*index)
        initial = (468, 5, 170) if dex == 640 else (x, z, y)
        require(npc[0] == index and npc[4:6] == (hide, event)
                and (npc[14], npc[17], npc[15]) == initial, f"{code} actor {dex}")
        script = scripts[field(area, 6)]
        if dex == 640:
            # Route 11 repositions Virizion from the ledge on every arrival.
            arrival = script[start(script, 6):][:49]
            require(words(4, 6, 0) in scripts[field(area, 8)]
                    and arrival.startswith(words(9, story[0], 8, story[1], 17, 1, 16, hide, 8, 0))
                    and words(0x69 + delta, index, x, z, y, 3) in arrival,
                    f"{code} Virizion relocation")
        battle = script[start(script, event):][:260]
        require(words(0xa7 + delta, dex, 0, 0x4a, 0) + b"\x01" in battle[:24]
                and words(16, rematch, 8, 0, 17, 1) in battle[:64]
                and words(0x170 + delta, dex, 45, 0x8023) in battle
                and words(0x170 + delta, dex, 65, 0x8024) in battle
                and all(words(35, f) in battle for f in (hide, rematch, captured)),
                f"{code} encounter {dex}")
        require(words(16, hide, 8, 1, 17, 1, 16, captured, 8, 0, 17, 1, 17, 7) in scripts[1242]
                and words(36, hide) in scripts[1242], f"{code} respawn {dex}")


if __name__ == "__main__":
    for cartridge in ("IREJ", "IRDJ"):
        check_rom(cartridge)
        print(cartridge, "Route 13, Route 22 and Route 11 verified")
