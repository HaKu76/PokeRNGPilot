"""B2/W2 Relic Castle, Undella Bay and Castelia fixtures. Never writes a file.

Only modify independent copies. Walk through the entrance and save in game
before calling positioned(), so the game builds the target area's actors.
"""
import struct
import nds_bw2_mushrooms as mushrooms
import nds_bw2_lakes as lakes
import nds_bw2_chambers as chambers
from datetime import date
from nds_bw2_birds import (CODES, FLAGS, HAKU, gate as route4_gate,
                           refresh, require, rom_for, validate)


def boot_date(code, slot=14):
    require(code in CODES and slot in (*lakes.SITES,*lakes.GATES,*mushrooms.GATES,4, 5, 8, 9, 14, 15, 16, 17, 117, 1064, 1377, 1380, 1643, 643, 644, 646, 380, 381, 485, 488, 1485, 1486, *chambers.FACING, 6 if code.startswith("IRE") else 7,
                                       10 if code.startswith("IRE") else 11),
            "Unexpected B2/W2 version or encounter")
    # Monday in Black 2, Thursday in White 2. Volcarona has no weekday check.
    return date(2026, 1, 5 if slot == 10 else 1)


def flag(data, base, index):
    return bool(data[base + FLAGS + index // 8] & 1 << (index % 8))


def set_flag(data, base, index, value):
    pos = base + FLAGS + index // 8
    mask = 1 << (index % 8)
    data[pos] = (data[pos] & ~mask) | (mask if value else 0)


def check_eevee(data, base):
    # Hall of Fame, already introduced, Eevee not yet received.
    require(flag(data, base, 2400) and flag(data, base, 2411) and not flag(data, base, 394)
            and 0 < data[base + 0x18e04] < 6, "Unexpected Castelia gift prerequisites")


def gate(code, raw, slot=14):
    """Prepare the shrine door, bay exit or Castelia Medal Office elevator."""
    boot_date(code, slot)
    # Reuse source validation, HAKU names and removal of stale rail actors.
    data = bytearray(route4_gate(code, raw))
    for base in (0, 0x26000):
        set_flag(data, base, 2774, flag(raw, base, 2774))
        if slot == 1064:
            # Field command 0x262 reads block 66 + 0xb4 + 0x10.
            # Invite for a trade before loading the Ferris wheel rider.
            # 3 returns the Dropped Item. 2 enables the post-ride offer.
            data[base+0x23bc4] = 2
            # Command 0x1c3 checks bit 0 in block 54 before the offer.
            require(data[base+0x21404] & 1, "Ferris wheel trade unavailable")
            refresh(data, base, (66,))
            zone,x,z,y=62,435,1,462
        elif slot == 1643:
            zone,x,z,y=212,8,0,24
            set_flag(data,base,667,False)
        elif slot == 646:
            zone,x,z,y=234,16,0,2
            set_flag(data,base,1004,False)
            set_flag(data,base,249,False)
        elif slot == 1380:
            zone,x,z,y=152,46,4,12
            set_flag(data,base,853,True)
            set_flag(data,base,497,False)
            struct.pack_into('<H',data,base+0x20118,5)
        elif slot == 485:
            zone,x,z,y=(533 if code.startswith('IRE') else 539),40,0,50
            require(not flag(raw,base,380),'Heatran already captured')
            set_flag(data,base,900,True)
            struct.pack_into('<H',data,base+0x1ffe8,1)
        elif slot == 1485:
            zone,x,z,y=461,654,65529,295
        elif slot == 1486:
            zone,x,z,y=203,13,0,6
            set_flag(data,base,924,False)
        elif slot == 1377:
            zone,x,z,y=508,27,0,40
        elif slot in chambers.ROOMS:
            raise ValueError('Use the native hall battery')
        elif slot in lakes.GATES:
            zone,x,z,y=lakes.SITES[lakes.GATES[slot]][0]
        elif slot in mushrooms.GATES:
            zone,x,z,y=mushrooms.GATES[slot]
            set_flag(data,base,mushrooms.target(slot)[2],False)
        elif slot == 117:
            zone, x, z, y = 107, 92, 0, 296
            require(struct.unpack_from('<H',data,base+0x1ff00+2*0xcb)[0]==2, 'Airport unavailable')
            if code.startswith('IRE'):
                permit = base+0x18400+323*4
                require(data[permit:permit+4]==bytes(4),'Occupied key item slot')
                struct.pack_into('<HH',data,permit,630,1)
                refresh(data,base,(25,))
            require(not flag(data,base,946),'Haxorus hidden')
        elif slot == 16:
            zone, x, z, y = 516, 9, 1, 15
            require(flag(raw, base, 368), "Missing Colress Machine event")
            set_flag(data, base, 868, False)
        elif slot in (14, 15):
            # 404 is set only by the Volcarona battle script. Leave all
            # progression flags unchanged. 403 means captured, 928 hidden.
            zone, x, z, y = 181, 6, 0, 2
            require(not flag(raw, base, 403) and not flag(raw, base, 928),
                    "Expected an unclaimed Volcarona")
            set_flag(data, base, 404, slot == 15)
        elif slot == 4:
            check_eevee(data, base)
            zone, x, z, y = 56, 6, 0, 2
        elif slot == 5:
            zone, x, z, y = 331, 135, 0, 370
            set_flag(data,base,426,False)
        elif slot in (6,7):
            zone, x, z, y = 439, 107, 0, 662
            require(not flag(data,base,996) and struct.unpack_from("<H",data,base+0x1ff00+2*0x144)[0]==1,
                    "Expected unlocked Benga gift")
        elif slot == 8:
            zone, x, z, y = 321, 679, 0, 599
            set_flag(data,base,436,False)
            set_flag(data,base,437,False)
        elif slot == 9:
            zone, x, z, y = 384, 20, 0, 4
            set_flag(data,base,250,False)
        else:
            zone, x, z, y = 515, 6, 3, 55
            # Let the bay's arrival script perform the weekday check.
            set_flag(data, base, 903, True)
            set_flag(data, base, 2775, False)
        pos = tuple(n * 65536 + (32768 if i != 1 else 0) for i, n in enumerate((x, z, y)))
        struct.pack_into("<4I", data, base + 0x19580, zone, *pos)
        struct.pack_into("<H", data, base + 0x19504, zone)
        struct.pack_into("<4I", data, base + 0x1950c, 0, *pos)
        refresh(data, base, (28, 45))
    validate(data, code)
    return bytes(data)


def positioned(code, raw, slot=14):
    """Place the player below the native actor in a freshly saved map copy."""
    boot_date(code, slot)
    if slot in lakes.GATES or slot in lakes.SITES:
        return lakes.position(code,raw,slot)
    data = bytearray(raw)
    validate(data, code)
    if slot==1380:
        for base in (0,0x26000):
            require(struct.unpack_from('<I',data,base+0x19580)[0]==152
                    and tuple(struct.unpack_from('<H',data,base+p)[0] for p in (0x19586,0x1958a,0x1958e))==(46,4,12)
                    and struct.unpack_from('<H',data,base+0x20118)[0]==5
                    and flag(data,base,853) and not flag(data,base,497)
                    and data[base+0x19404:base+0x1940e]==HAKU,'Wrong final chase checkpoint')
        return bytes(data)
    if slot==1064:
        zone,index,hide,event,x,z,y=64,1,0,10510,54,1,15
    elif slot==1643:
        zone,index,hide,event,x,z,y=213,0,667,3,16,0,11
    elif slot==646:
        zone,index,hide,event,x,z,y=604,8,1004,9,14,0,14
    elif slot==488:
        # The live actor moves from row 31 to the player's row during arrival.
        zone,index,hide,event,x,z,y=263,2,897,5,130,0,32
    elif slot==485:
        zone,index,hide,event,x,z,y=(534 if code.startswith('IRE') else 540),0,900,3,10,(65531 if code.startswith('IRE') else 65535),12
    elif slot==1486:
        zone,index,hide,event,x,z,y=509,3,924,1,14,0,5
    elif slot==1377:
        zone,index,hide,event,x,z,y=565,0,0,7,13,0,10
    elif slot in chambers.ROOMS:
        zone,hide,*_=chambers.ROOMS[slot]
        index,event,x,z,y=0,6,15,0,14
    elif slot in mushrooms.GATES:
        zone,index,hide,event,x,z,y=mushrooms.target(slot)
    elif slot == 117:
        zone, index, hide, event, x, z, y = 111, 6, 0, 6, 14, 0, 17
    elif slot == 17:
        zone, index, hide, event, x, z, y = 584, 1, 946, 1, 41, 0, 35
    elif slot == 16:
        zone, index, hide, event, x, z, y = 515, 9, 868, 6, 29, 3, 10
    elif slot in (14, 15):
        zone, index, hide, event, x, z, y = 182, 0, 928, 1, 16, 0, 5
    elif slot == 4:
        zone, index, hide, event, x, z, y = 494, 1, 0, 5, 4, 0, 9
    elif slot == 5:
        zone, index, hide, event, x, z, y = 332, 8, 0, 8, 5, 0, 1
    elif slot in (6,7):
        zone, index, hide, event, x, z, y = 440, 3, 996, 7, 8, 0, 3
    elif slot == 8:
        zone, index, hide, event, x, z, y = 27, 3, 0, 5, 6, 0, 7
    elif slot == 9:
        zone, index, hide, event, x, z, y = 263, 0, 0, 2, 38, 0, 31
    else:
        # The map object starts at -6, but the game saves the actor at -5.
        zone, index, hide, event, x, z, y = 240, 8, 903, 2, 777, 65531, 308
    for base in (0, 0x26000):
        require(data[base+0x19404:base+0x1940e] == data[base+0x23ba4:base+0x23bae] == HAKU,
                "Unexpected player or rival")
        require(struct.unpack_from("<I", data, base + 0x19580)[0] == zone, "Wrong field")
        if slot == 1064:
            gender = data[base+0x19421]
            rider, trade = struct.unpack_from("<HH", data, base+0x20210)
            model = struct.unpack_from("<H", data, base+0x1ff40)[0]
            require(data[base+0x21404] & 1 and data[base+0x23bc4] == 2 and rider == 2 and trade < 12
                    and gender in (0, 1) and model == 290 - gender,
                    "Wrong Ferris wheel rider or trade invitation")
        require(not hide or not flag(data, base, hide), "Target hidden")
        if slot in mushrooms.GATES:
            require(not flag(data,base,hide),"Mushroom hidden")
        elif slot==1377:
            require(not flag(data,base,922),'Regirock already hidden')
        elif slot in (485,1064,1486,1643,646) or slot in chambers.ROOMS:
            require(not flag(data,base,hide),'Chamber encounter hidden')
        elif zone in (111,584):
            require(struct.unpack_from('<HH',data,base+0x18400+(323 if code.startswith('IRE') else 319)*4)==(630,1),'Missing Permit')
        elif zone == 515:
            require(flag(data, base, 368), "Missing Colress Machine event")
        elif zone == 182:
            require(not flag(data, base, 403) and flag(data, base, 404) == (slot == 15),
                    "Wrong Volcarona encounter")
        elif zone == 494:
            check_eevee(data, base)
        elif zone == 332:
            require(not flag(data,base,426) and 0<data[base+0x18e04]<6,"Unexpected Deerling prerequisites")
        elif zone == 440:
            require(0<data[base+0x18e04]<6,"Party full for Benga gift")
        elif zone == 27:
            require(not flag(data,base,437) and 0<data[base+0x18e04]<6,"Unexpected Happiny prerequisites")
        elif slot==488:
            require(struct.unpack_from('<H',data,base+0x1ffe6)[0]==2 and not flag(data,base,379),'Expected Cresselia on bridge')
        elif zone == 263:
            require(not flag(data,base,250) and 0<data[base+0x18e04]<6,"Unexpected Magikarp prerequisites")
        else:
            require(not flag(data, base, 2775), "Jellicent already encountered")
        actors = [p for p in range(base+0x1e200, base+0x1f600, 80)
                  if data[p] and data[p+8] == index and struct.unpack_from("<H", data, p+16)[0] == zone]
        require(len(actors) == 1, "Expected one field actor")
        actor = struct.unpack_from("<22H", data, actors[0])
        if slot == 1064:
            require(actor[9] == model, "Saved rider differs from the invitation")
        if slot==485:
            require(actor[9]==349 and actor[20]==z
                    and struct.unpack_from('<H',data,base+0x1ffe8)[0]==2,'Expected awakened Heatran')
        if zone == 240:
            require(actor[9] == (323 if slot == 10 else 324), "Unexpected Jellicent model")
        require(actor[11:13] == (hide, event) and actor[19:22] == (x, z, y),
                f"Unexpected field actor {actor}")
        # At the airport leave the counter tile between HAKU and the clerk.
        for offset, value in ((0x86, x), (0x8a, z), (0x8e, y + (2 if slot==117 else 1))):
            struct.pack_into("<H", data, base + 0x19500 + offset, value)
        refresh(data, base, (28,))
    validate(data, code)
    return bytes(data)


def ferris_trade(code, raw, category, index):
    """Prepare one of script 1272's offers on an independent battery copy."""
    require(category in (7, 8) and 0 <= index < 12, "Unknown Ferris wheel offer")
    data = bytearray(positioned(code, raw, 1064))
    gender = int(category == 7)
    for base in (0, 0x26000):
        require(struct.unpack_from("<H", data, base+0x1e218)[0] == 10510,
                "Rider is not in the expected actor slot")
        data[base+0x19421] = gender
        for address in (0x1ff40, 0x1e212):
            struct.pack_into("<H", data, base+address, 290-gender)
        struct.pack_into("<H", data, base+0x20212, index)
        refresh(data, base, (27, 41, 45))
    validate(data, code)
    return bytes(data)


def shoreline(code, raw, slot, donor=None):
    from nds_bw2_birds import TABLE, crc
    require(code in ("IREJ","IRDJ") and slot in (10,11), "Unexpected bay source")
    data = bytearray(positioned(code, raw, slot))
    if slot == 11:
        validate(donor, "IREJ")
    for base in (0, 0x26000):
        struct.pack_into("<H", data, base+0x19586, 773)
        struct.pack_into("<H", data, base+0x1958e, 305)
        if slot == 11:
            # This party has no Surf user. Bring the first Black 2 member
            # into the empty fourth slot of the private White 2 fixture.
            p = base+0x18e00
            tag = base+TABLE+52
            for src,count in ((data,3),(donor,4)):
                require(src[p+4]==count and crc(src,p,0x534)==src[p+0x536:p+0x538]==src[tag:tag+2],
                        "Unexpected bay party")
            data[p+8+3*220:p+8+4*220] = donor[p+8:p+228]
            data[p+4] = 4
            data[p+0x536:p+0x538] = data[tag:tag+2] = crc(data,p,0x534)
        refresh(data,base,(28,))
    validate(data,code)
    return bytes(data)


def surfing(code, raw, slot):
    require(slot in (10,11), "Expected the bay")
    for base in (0,0x26000):
        require(raw[base+0x1959b]==2 and raw[base+0x18e04]==4, "Expected a Surf save")
    return positioned(code,raw,slot)


def read_archives(code):
    """Load only header, actor and script archives, not the entire cartridge."""
    from ndspy import fnt
    from ndspy.narc import NARC

    with rom_for(code, int(code.endswith("J"))).open("rb") as rom:
        rom.seek(0x40)
        offset, size, allocation, length = struct.unpack("<4I", rom.read(16))
        rom.seek(offset)
        names = fnt.load(rom.read(size))

        def archive(path):
            index = names.idOf(path)
            require(index is not None and index * 8 + 8 <= length, "Bad archive index")
            rom.seek(allocation + 8 * index)
            start, end = struct.unpack("<II", rom.read(8))
            require(0 < end - start < 32 * 1024**2, "Bad archive size")
            rom.seek(start)
            return NARC(rom.read(end - start)).files

        return archive("a/0/1/2")[0], archive("a/1/2/6"), archive("a/0/5/6")


def check_rom(code):
    from nds_bw_castelia import warp
    headers, maps, scripts = read_archives(code)

    def field(zone, offset):
        return struct.unpack_from("<H", headers, 48 * zone + offset)[0]

    def check_event(source, entrance, dest, exit_pos, index, coords, hide, event):
        first = maps[field(source, 22)]
        room = maps[field(dest, 22)]
        require(warp(first, entrance[0]) == (dest, 0, *entrance[1:]) and
                warp(room, 0) == (source, entrance[0], *exit_pos), f"{code} warp {source}")
        actor = struct.unpack_from("<18H", room, 8 + room[4]*20 + 36*index)
        require(actor[0] == index and actor[4:6] == (hide, event)
                and (actor[14], actor[15], actor[17]) == coords, f"{code} actor {dest}")
        script = scripts[field(dest, 6)]
        pos = 4 * event + struct.unpack_from("<I", script, 4*(event-1))[0]
        return script[:pos], script[pos:]

    def words(*values):
        return struct.pack(f"<{len(values)}H", *values)

    battle = 0x170 if code.endswith("J") else 0x174
    _, shrine = check_event(181, (2, 6, 1, 1, 1), 182, (16, 27, 1, 1),
                            0, (16, 5, 0), 928, 1)
    require(words(16, 404, 8, 0, 17, 1) in shrine[:42]
            and words(battle, 637, 35, 1, 30, 8, 0, battle, 637, 65, 1) in shrine
            and words(35, 928, 35, 404) in shrine and words(35, 403) in shrine,
            f"{code} first battle and rematch")
    require([i for i, s in enumerate(scripts) if words(35, 404) in s] == [field(182, 6)],
            f"{code} flag 404 also set elsewhere")
    require(any(words(16, 928, 8, 1, 17, 1, 16, 403, 8, 0, 17, 1, 17, 7) in s
                and words(36, 928) in s for s in scripts), f"{code} respawn")
    entry, bay = check_event(515, (0, 6, 56, 1, 1), 240, (782, 262, 2, 1),
                             8, (777, 308, 65530), 903, 2)
    require(scripts[field(240, 8)].startswith(words(2, 1))
            and words(35, 903, 35, 2775) in bay, f"{code} bay trigger")
    for game, slot, day, model, param, sex in ((23, 10, 1, 323, 0x8025, 32), (22, 11, 4, 324, 0x8026, 64)):
        require(words(8, game, 17, 1, 9, 0x8023, 8, day, 17, 1, 16, 2775, 8, 0) in entry
                and words(36, 903, 40, 0x4020, model) in entry
                and words(19, param, sex, battle, 593, 40, param) in bay, f"{code} version branch")
        if slot == (10 if code.startswith("IRE") else 11):
            require(boot_date(code, slot).isoweekday() == day, f"{code} weekday")
    require(warp(maps[field(31, 22)], 3) == (56, 0, 6, 32, 1, 3)
            and warp(maps[field(56, 22)], 0) == (31, 3, 6, 12, 3, 1), f"{code} lobby")
    for zone in (56, 494):
        room = maps[field(zone, 22)]
        objects = [struct.unpack_from("<10H", room, 8 + 20*i) for i in range(room[4])]
        require((10409, 0, 0, 0, 6, 0, 1, 0, 0, 0) in objects, f"{code} elevator")
    require(words(1, 56, 7, 0, 0, 2, 57, 7, 0, 0, 3, 494, 7, 0, 0, 65535) in scripts[1264],
            f"{code} elevator floors")
    giver = struct.unpack_from("<18H", room, 8 + room[4]*20 + 36)
    require(giver[0] == 1 and giver[4:6] == (0, 5) and giver[14:16] == (4, 9), f"{code} gift NPC")
    event = scripts[field(494, 6)]
    event = event[20 + struct.unpack_from("<I", event, 16)[0]:]
    require(words(35, 2411, 16, 2400, 8, 1) in event and words(16, 394, 8, 1) in event
            and words(battle - 0x66, 0x8010, 133, 0, 10, 3) in event and words(35, 394) in event,
            f"{code} Eevee")
    _, deer = check_event(331,(0,135,369,1,1),332,(5,9,3,1),8,(5,1,0),0,8)
    require(words(16,426,8,0) in deer[:30] and words(35,426) in deer
            and all(words(battle-0x66,0x8010,585,form,30,3) in deer for form in range(4)),
            f"{code} Deerling")
    # BW2 keeps the bridge but moves the salesman from actor 5/event 4 to 0/2.
    _, sale = check_event(384,(1,20,3,1,1),263,(14,31,1,1),0,(38,31,0),0,2)
    require(words(16,250,8,0) in sale[:20] and words(35,250) in sale[:398]
            and words(battle-0xcb,1304,battle-0x7a,500) in sale[:300]
            and words(battle-0x68,0x8010,129,0,5) in sale[:300],
            f"{code} Magikarp sale")
    _, egg = check_event(321,(0,678,598,1,3),27,(15,4,1,3),3,(6,7,0),0,5)
    require(words(16,437,8,0) in egg[:20] and words(16,436,8,1) in egg[:60]
            and words(35,436) in egg and words(battle-0x65,0x8010,440,0) in egg
            and words(35,437) in egg, f"{code} Happiny Egg")
    _, benga = check_event(439,(3,107,661,1,1),440,(5,12,3,1),3,(8,3,0),996,7)
    require(words(9,0x8028,8,23,17,1) in benga[:100] and words(35,996) in benga
            and all(words(battle-0x66,0x8029,dex,0,1,0,0,1,216,4) in benga for dex in (443,147))
            and any(words(40,0x4144,1,36,996) in script for script in scripts),f"{code} Benga gift")
    print(code, "Relic Castle, Undella Bay, Castelia, Route 6, Marvelous Bridge, Happiny and Benga verified")


if __name__ == "__main__":
    for cartridge in CODES:
        check_rom(cartridge)
