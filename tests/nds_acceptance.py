"""Check NDS static scenes against the native calculator. No emulator or save writes.

Run python tests/nds_acceptance.py. The CSV is disposable, tests/nds-scenes.json
holds the observations. Each key is the path relative to assets/guides without
.png. Record the live Seed immediately before input and the resulting party/foe
IV word in game order. For Gen 5 also record initial_seed, pid_advances relative
to the initial PID frame (before input), iv_frame, memory_link and shiny_charm.
The calculator, observed encounter and application workflows are separate checks.
Optional automation_log and retry_log take {"file": "relative/run.log",
"sha256": "..."} under build/nds-lab. These are references for manual review.
"""
from nds_lab_storage import lab_runtime
import argparse
import csv
import ctypes as ct
import hashlib
import json
import re
from datetime import datetime
from pathlib import Path

from nds_static import ROOT, U, inventory, rows as native_rows
from nds_bw2_mushrooms import TEMPLATES as FUNGI, target as mushroom_target
import nds_bw2_lakes as lakes
import nds_bw2_chambers as chambers
FIELD_LEGENDS = {**lakes.FACING, **chambers.FACING, 485: None, 488: (0,130,0,33), 380: (3,47,4,12), 381: (3,47,4,12), 643:(0,16,0,12), 644:(0,16,0,12), 646:(0,14,0,15)}


def rows(dll,version,code,rev):
    for row in native_rows(dll,version,code,rev):
        yield row
        if version in (7,8) and row[2:6]==(3,6,590,29):
            yield code,rev,3,FUNGI[36],590,36,*row[6:]


SCENES = Path(__file__).with_name("nds-scenes.json")
ROUTES = Path(__file__).with_name("nds-routes.json")
REPORT = ROOT / "build/nds-acceptance.csv"
LAB = ROOT / "build/nds-lab"
GAMES = "钻石 珍珠 白金 心金 魂银 黑 白 黑2 白2".split()
CATEGORIES = (
    "御三家 化石 礼物 游戏城 定点 传说 配信 游走".split(),
    "御三家 化石 礼物 定点 传说 配信 游走 阿铁 琉璃".split(),
)
PENDING = "待验收"


def unique_items(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError(f"Duplicate entry: {key}")
        result[key] = value
    return result


def number(record, field, maximum):
    value = record[field]
    if type(value) is not int or not 0 <= value <= maximum:
        raise ValueError(f"Invalid {field}: {value!r}")
    return value


def hex_value(record, field, width):
    value = record[field]
    if not isinstance(value, str) or not re.fullmatch(r"[0-9A-Fa-f]{%d}" % width, value):
        raise ValueError(f"Invalid {field}: {value!r}")
    return int(value, 16)


def default_offsets():
    # Keys must be PF template indices, never the positions of filtered controls.
    source = (ROOT / "src/DsField.cs").read_text(encoding="utf-8-sig")
    block = re.search(r"\bStaticOffsets\s*=\s*new[^{}]*\{(.*?)\};", source, re.S)
    if not block:
        raise ValueError("Update default_offsets() for the current DsField storage format")
    pairs = re.findall(r'\{\s*"([^"]+)"\s*,\s*(\d+)\s*\}', block[1])
    return unique_items((key, int(value)) for key, value in pairs)


def log_reference(item, field):
    if field not in item:
        return PENDING
    evidence = item[field]
    path = (LAB / evidence["file"]).resolve()
    relative = path.relative_to(LAB.resolve())
    if not path.is_file() or not path.stat().st_size:
        raise ValueError(f"Missing or empty {field}: {relative}")
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    if digest.hexdigest() != evidence["sha256"].lower():
        raise ValueError(f"{field} changed: {relative}")
    return f"待复核 build/nds-lab/{relative.as_posix()}"


def verify_scene(dll, version, row, item, image):
    _, _, category, template, species, level, _, _ = row
    # These waiting dialogues print the trainer name in the native game font.
    shows_name = (version < 3 and (category == 1 or species in (133, 137, 479))
                  or version in (3, 4) and species == 175 and image.stem.endswith("-repeat")
                  and image.parent.name[-1] in "DEIJ")
    if shows_name and item.get("trainer_name") != "HAKU":
        raise ValueError(f"Recapture with HAKU: {image}")
    if hashlib.sha256(image.read_bytes()).hexdigest() != item["screenshot_sha256"].lower():
        raise ValueError("Waiting image does not match the observation")
    return verify_generation(dll, version, row, item)


def verify_generation(dll, version, row, item):
    _, _, category, template, species, level, _, _ = row
    if item["button"] not in ("A", "Up", "Down", "Left", "Right"):
        raise ValueError("Unknown input")
    offset = number(item, "offset", 10000)
    q = (U * 47)()
    local36=version in (7,8) and (category,template,species,level)==(3,FUNGI[36],590,36)
    q[0], q[2], q[3] = version, category, 6 if local36 else template
    q[6] = q[41] = 1
    q[7] = number(item, "tid", 65535) | (number(item, "sid", 65535) << 16)
    q[20:26] = [31] * 6
    if "lead" in item:
        q[38] = number(item, "lead", 33)
    if version < 5:
        q[4], q[5] = hex_value(item, "seed_at_input", 8), offset
    else:
        seed = hex_value(item, "initial_seed", 16)
        q[4], q[42] = seed & 0xffffffff, seed >> 32
        q[5] = number(item, "pid_advances", 1000000 - offset) + offset
        q[40] = number(item, "iv_frame", 1000000)
        q[45] = number(item, "memory_link", 1) | (number(item, "shiny_charm", 1) << 1)

    out = (U * 11)()
    if dll.dsGenerate(q, len(q), out, 1) != 1:
        raise ValueError("Generator did not return the target")
    if version >= 5:
        # PF returns the absolute PID frame. Validate the live stream separately
        # so a matching PID from the wrong start or trigger frame cannot pass.
        if out[0] < offset or out[6] != q[40]:
            raise ValueError("Unexpected PID or IV frame")
        for _ in range(out[0] - offset):
            seed = (seed * 0x5D588B656C078965 + 0x269EC3) & 0xffffffffffffffff
        if seed != hex_value(item, "seed_at_input", 16):
            raise ValueError("Live Gen 5 Seed mismatch")
        if "confirm_frame" in item and item["confirm_frame"] != out[0] - offset:
            raise ValueError("Confirmation does not match the generated PID frame")
        if "overlook_frame" in item:
            confirm = number(item, "confirm_frame", 1000000)
            if (version not in (7, 8) or category != 0 or type(item["jit"]) is not bool
                    or number(item, "overlook_frame", 1000000) > confirm
                    or confirm != out[0] - offset or number(item, "party_frame", 1000002) != confirm + 2):
                raise ValueError("Unexpected B2/W2 starter timing")
    if out[2] != species or out[3] != (29 if local36 else level) or number(item, "level", 100) != level:
        raise ValueError("Species or level mismatch")
    if out[1] != hex_value(item, "pid", 8):
        raise ValueError(f"PID mismatch, expected {out[1]:08X}")
    # PartyReader puts Speed fourth, the desktop calculator displays it last.
    word = number(item, "party_ivs", (1 << 30) - 1)
    ivs = [(word >> (5 * i)) & 31 for i in (0, 1, 2, 4, 5, 3)]
    if ivs != [(out[5] >> (5 * i)) & 31 for i in range(6)]:
        raise ValueError("IV mismatch")
    return "/".join(map(str, ivs))


def advance4(seed, advances):
    for _ in range(advances):
        seed = (seed * 0x41C64E6D + 0x6073) & 0xffffffff
    return seed


def recovery_cases(johto):
    return ("away from the machine", "machine already opened") if johto else ("wrong starter", "past frame")


def battle_guards(dex, platinum):
    if dex in (243, 244):
        return ["wrong facing"]
    if dex in (144, 145, 146, 150, 245) and not platinum:
        return ["facing away from " + {144: "Articuno", 145: "Zapdos", 146: "Moltres", 150: "Mewtwo", 245: "Suicune"}[dex]]
    if dex in (74, 100, 109):
        return ["facing away from trap"]
    if dex == 131:
        return ["Lapras out of reach"]
    if dex == 130:
        return ["Gyarados out of reach"]
    if dex == 101:
        return ["facing away from Electrode"]
    blocked = ["before cry"]
    if dex == 185:
        blocked.extend(["watering", "before attack text"])
    if dex in (144, 145, 146):
        blocked.append("before final line")
    if dex == 481:
        blocked.append("portrait")
    if dex == 486:
        blocked.append("statue ellipsis")
    if dex == 479:
        blocked.extend(["TV introduction", "TV question"])
    if platinum and dex in (483, 484):
        blocked.extend(["rift introduction", "rift name", "rift question"])
    return blocked


def parse_route(log):
    """Require a complete Gen IV run and every checkpoint for its scenario."""
    raw = log.read_bytes()
    text = raw.decode("utf-8-sig").replace("\r\n", "\n")
    shiny = re.match(r"Shiny fixture IPGJ (2026-01-01 10:00:\d\d)\n", text)
    egg_pid = re.match(r"Egg fixture (2026-01-01 10:00:\d\d)\n", text)
    prefix = shiny or egg_pid
    if prefix:
        text = text[prefix.end():]
    start = re.match(r"(A[DP]A[EJ]|CPU[EJ]|IP[KG][JEFDSI]) ([0-9A-F]{8}) Delay (\d+) "
                     r"desired PID ([0-9A-F]{8}) frame (\d+)\n", text)
    end = re.search(r"^Passed\. Paused at tick (\d+)\s*\Z", text, re.M)
    if not (start and end) or "Restored " not in text:
        return None  # Includes old runs that only pressed B to cancel.

    def one(pattern):
        found = list(re.finditer("^" + pattern + "$", text, re.M))
        if len(found) != 1:
            raise ValueError(f"Expected exactly one line matching {pattern}")
        return found[0]

    code, initial, delay, pid, frame = start.groups()
    battle = "Cry: " in text
    release = battle and "Manual release:" in text
    gift = "Gift prompt: " in text
    repeat = "Declined first offer" in text
    if repeat and not (gift and code.startswith("IP") and "-2-10-175 " in text):
        raise ValueError("Unexpected second offer")
    johto = code.startswith("IP") and not gift and not battle
    if "Native Continue A at Delay " not in text or (johto and "正在启动游戏" not in text and "Launching game" not in text):
        return None
    if johto and "Machine input: one A, released" not in text:
        return None  # Older runs lacked input guards or continued past the machine.
    if shiny and code != "IPGJ":
        raise ValueError("Shiny fixture requires Japanese SoulSilver")
    native = one(r"Native Continue A at Delay (\d+), observed (\d+)")
    if int(native[1]) != int(delay) - (21 if code.startswith(("ADA", "APA")) else 22) or int(native[2]) < int(native[1]):
        raise ValueError("Continue was not sent at the planned Delay")
    boot = one(rf"Boot: (?:已命中|Matched) +{initial} +Delay {delay} \d+ {initial}")
    if battle:
        prompt = one(r"Cry: (static-(\d+)-[4567]-\d+-(74|100|101|109|130|131|143|185|377|378|379|380|381|382|383|384|425|442|479|480|482|483|484|485|486|487|491|492|481|488|144|145|146|150|243|244|245|249|250)) ([0-9A-F]{8}), TID (\d+) SID (\d+)")
        scene, rev, dex, live, tid, sid = prompt.groups()
        if code.startswith("CPU") and dex == "484" and "After Dialga capture: " not in text:
            return None
        variant = "chain-" if code.startswith("CPU") and dex == "484" else "origin-" if scene.endswith("-5-15-487") else ""
        vermilion = dex in ("380","381") and "-7-" in scene
        if vermilion:
            variant = "release-"
        if dex == "245" and code.startswith("IP") and log.parent.parent.name == f"story-245-tower-{code}-{rev}":
            variant = "tower-"
        if dex in ("483", "484") and log.parent.parent.name == f"story-{dex}-first-{code}-{rev}":
            variant = "first-"
        if dex == "101" and code.startswith("IP"):
            for z in (14, 16):
                if log.parent.parent.name == f"story-101-z{z}-{code}-{rev}":
                    variant = f"z{z}-"
        if log.parent.parent.name != f"story-{dex}-{variant}{code}-{rev}":
            raise ValueError("Unexpected battle fixture")
        if dex == "185":
            if "Route 36 locked frame " in text:
                return None  # Live-frame calibration run, not a preselected target.
            if not code.startswith("IP"):
                raise ValueError("Invalid Route 36 version")
        bird = code.startswith("CPU") and dex in ("144", "145", "146")
        tower = code.startswith("IP") and dex in ("243", "244")
        current = int(frame) - 5 if tower and dex == "244" else int(frame) - (146 - int(dex)) * 5 if bird else frame
    elif gift:
        if "Past target: " not in text:
            return None  # Older probes did not record the post-pickup Seed.
        prompt = one(r"Gift prompt: (static-(\d+)-[012356]-\d+-(\d+)) ([0-9A-F]{8}), TID (\d+) +SID (\d+)")
        scene, rev, dex, live, tid, sid = prompt.groups()
        folder = "story-" + ("" if dex == "175" else dex + "-")
        if egg_pid:
            if not scene.endswith("-6-1-490"):
                raise ValueError("Expected the second Manaphy template")
            folder += "egg-"
        if scene.split("-")[2] == "3" and dex in ("122","133","137"):
            folder += "celadon-"
        if scene.endswith("-2-8-147"):
            folder += "shrine-"
        if log.parent.parent.name != f"{folder}{code}-{rev}":
            raise ValueError("Unexpected gift fixture")
        current = frame  # This fixture must reach the target without an offset.
    else:
        prompt = one(r"Prompt: (static-(\d+)-0-\d+-(\d+)) ([0-9A-F]{8}), TID (\d+) +SID (\d+)\n"
                     rf"(?:初始 Seed|Initial Seed) +{initial} +(?:当前帧|Frame) +(\d+)\n"
                     r"(?:第 (\d+) 帧按 A +剩余 0|A at (\d+) +Remaining 0)")
        scene, rev, dex, live, tid, sid, current, frame_zh, frame_en = prompt.groups()
        if log.parent.parent.name not in (f"route-{code}-{rev}", f"johto-{code}-{rev}"):
            raise ValueError("ROM revision does not match the test folder")
        if int(current) != int(frame_zh or frame_en):
            raise ValueError("Unexpected target or input frame")
    if int(frame) > 1000000:
        raise ValueError("Invalid target frame")
    target_seed = advance4(int(initial, 16), int(frame))
    order = [native.start(), boot.start()]

    def event(pattern):
        match = one(pattern)
        order.append(match.start())
        return match

    def recovery(reason, checkpoint=live):
        # Saved, just before load and just after load, as observed in emulator RAM.
        recovered = event(rf"Restored {reason}: Slot 8 Seed {checkpoint} Delay (\d+)/(\d+)/(\d+) RTC ([\d:]+)/([\d:]+)")
        before, after = (datetime.strptime(t, "%H:%M:%S") for t in recovered.groups()[3:])
        if (after - before).total_seconds() not in (0, 1):
            raise ValueError("RTC did not return to the checkpoint")
        return list(map(int, recovered.groups()[:3]))

    entry = event(rf"Field seed ([0-9A-F]{{8}}) remaining (\d+) TID {tid} +SID {sid}")
    entry_frame = int(current) - int(entry[2])
    if not 0 <= entry_frame <= int(frame) or advance4(int(initial, 16), entry_frame) != int(entry[1], 16):
        raise ValueError("Field Seed does not match the remaining advances")
    if battle:
        blocked = battle_guards(int(dex), code.startswith("CPU"))
        if variant == "chain-":
            captured = list(map(int, one(r"After Dialga capture: (483 3965448345 70 212152678) .*")[1].split()))
        if vermilion:
            outside = event(r"Outside fan club ([0-9A-F]{8})")[1]
            portrait = event(r"Steven portrait ([0-9A-F]{8})")[1]
            if entry_frame != 0 or int(current) < 4 or advance4(int(initial,16),int(current)-4) != int(outside,16) or portrait != live:
                raise ValueError("Unexpected advances outside fan club")
        for reason in blocked:
            event("Correctly rejected " + reason)
        order.append(prompt.start())
        if release != (vermilion or tower or bird or dex in ("481", "488")):
            raise ValueError("Wrong result source")
        if release:
            if int(entry[2]) != (int(current) if vermilion else 0 if bird or tower else 4) or entry_frame != int(bird or code.startswith("CPU") and dex == "488"):
                raise ValueError("Unexpected release advances")
            manual = event(r"Manual release: (\d+(?: \d+){3})")[1]
            restores = {"released": recovery("released")}
        else:
            manual = event(r"Manual opponent: (\d+(?: \d+){29,})")[1]
            if dex == "131":
                checkpoint = one(r"Surf checkpoint ([0-9A-F]{8})")[1]
                if not code.startswith("IP") or checkpoint != entry[1] or entry_frame >= int(current):
                    raise ValueError("Unexpected Union Cave checkpoint")
                restores = {"lake approach": recovery("lake approach", checkpoint)}
            elif dex == "130":
                if not code.startswith("IP") or int(current) <= 8:
                    raise ValueError("Invalid Lake of Rage checkpoint")
                checkpoint = f"{advance4(int(initial, 16), 8):08X}"
                restores = {"lake approach": recovery("lake approach", checkpoint)}
            else:
                restores = {"battle started": recovery("battle started")}
    elif gift:
        if repeat:
            event("Declined first offer")
        event("Correctly rejected previous page")
        if code.startswith("IP") and scene.split("-")[2] == "5":
            if dex not in ("483", "484", "487"):
                raise ValueError("Unexpected Sinjoh species")
            event(f"Mystri choice {dex}")
        if dex == "440" or dex == "175" and code.startswith("IP"):
            event("Correctly rejected No cursor")
        if repeat:
            event("Confirmed second offer")
        if scene.split("-")[2] == "3":
            event(f"Pending prize {dex}")
        if code.startswith("IP") and dex in ("175", "179", "194", "218"):
            event(f"Pending egg {dex}")
        order.append(prompt.start())
        manual = event(r"Manual (?:egg|gift): (\d+(?: \d+){29,})")[1]
        if dex == "490" and code.startswith("IP"):
            snapshot = one(r"Egg snapshot: (.+)")[1]
            if snapshot == "-":
                return None  # The party count changed before the egg record was readable.
            if snapshot != manual:
                raise ValueError("Johto delivery snapshot differs from the received egg")
        overrun = event(rf"Past target: {live} -> ([0-9A-F]{{8}}), advanced 4")[1]
        count = 4
        reason = "egg received" if "Restored egg received:" in text else "gift received"
        restores = {"gift received": recovery(reason)}
    else:
        first, second = recovery_cases(johto)
        if johto:
            order.append(prompt.start())
            event("Correctly rejected open menu")
            event("Correctly rejected facing away")
        else:
            event("Correctly rejected overworld")
        event("Correctly rejected " + first)
        restores = {first: recovery(first)}
        if johto:
            overrun = event(r"Rejected past target at ([0-9A-F]{8})")[1]
            count = 12
        else:
            event("Correctly rejected cancelled choice")
            event("Reopened the same choice after B")
            event("Correctly rejected No cursor")
            missed = event(rf"Past target: {live} -> ([0-9A-F]{{8}}), advanced (\d+)")
            overrun, count = missed[1], int(missed[2])
        restores[second] = recovery(second)
        if not johto:
            order.append(prompt.start())
    # A blocked input can also start at distance zero. Only the attempt
    # immediately preceding the sole key event is the real input.
    trigger = "Left" if battle and tower else "Up" if battle and dex in ("100", "109", "74") else "A"
    event(rf"WaitDs left=0 prev=0 waiting=False seed={live} target={target_seed:08X}(?=\nSent {trigger} at )")
    if trigger == "Up" and re.search(r"^Sent Up at .* party before=-$", text, re.M):
        return None  # Missing party snapshot. Only a complete rerun counts.
    previous = r"\d+(?: \d+){29,}" if battle or gift and (code.startswith(("CPU", "IP")) or dex in ("440", "133", "447", "490")) else "-"
    # Reject an extra press even if it used a different Seed or party.
    one(r"Sent (?:A|Up|Left) at .*")
    event(rf"Sent {trigger} at {live} waiting=False party before={previous}")
    preview = []
    level = 5
    if battle:
        pickup = event(r"Auto release: (\d+(?: \d+){3})")[1] if release else event(r"Auto opponent: (\d+(?: \d+){29,})")[1]
        if pickup != manual:
            raise ValueError("Manual and automatic opponents differ")
        party = list(map(int, pickup.split()))
        platinum = code.startswith("CPU")
        level = {"74": 21, "100": 23, "101": 23, "130": 30, "131": 20, "109": 21, "143": 50, "185": 20, "377": 30, "378": 30, "379": 30, "380": 35 if vermilion else 40, "381": 35 if vermilion else 40, "382": 50, "383": 50, "384": 50, "425": 15 if platinum else 22, "442": 25, "479": 20 if platinum else 15,
                 "480": 50, "482": 50, "483": 70 if platinum else 47, "484": 70 if platinum else 47, "485": 50 if platinum else 70,
                 "486": 1 if platinum else 70, "487": 47 if platinum else 70, "491": 50, "492": 30, "481": 50, "488": 50, "249": 70 if code.startswith("IPK") else 45, "250": 45 if code.startswith("IPK") else 70, "243": 40, "244": 40, "245": 40, "150": 70, "144": 60 if platinum else 50, "145": 60 if platinum else 50, "146": 60 if platinum else 50}[dex]
    elif gift:
        pickup = event(r"Gift pickup: (\d+(?: \d+){29,})")[1]
        if pickup != manual:
            raise ValueError("Manual and automatic pickups differ")
        party = list(map(int, pickup.split()))
        level = 10 if dex == "236" else 15 if scene.split("-")[2] == "3" or dex in ("147", "72") else 25 if dex == "137" else 1 if dex in ("483", "484", "487", "490", "175", "440", "447", "179", "194", "218") else 5 if dex in ("1", "4", "7", "133", "252", "255", "258") and not code.startswith("CPU") else 20
    elif johto:
        event(rf"Machine: {overrun} after 12 advances")
        for slot in range(3):
            values = list(map(int, event(rf"Preview {slot}: (\d+(?: \d+){{29,}})")[1].split()))
            if values[0] != 152 + 3 * slot or values[2] != 5 or values[29] != (int(tid) | (int(sid) << 16)):
                raise ValueError("Invalid starter or trainer in the machine")
            preview.append(values)
        party = preview[(int(dex) - 152) // 3]
        event("Machine input: one A, released")
        event(r"No selection\. Party empty\. (?:已命中|Matched) .+")
        if "Pickup:" in text or "before final A" in text:
            raise ValueError("Selection must remain with the player")
    else:
        pickup = event(r"Pickup: .*? (\d+(?: \d+){29,})")
        party = list(map(int, pickup[1].split()))
    if (order != sorted(order) or party[:3] != [int(dex), int(pid, 16), level]
            or not release and party[29] != (int(tid) | (int(sid) << 16))):
        raise ValueError("Unexpected event sequence, trainer or party record")
    fixture_time = prefix[1] if prefix else "2026-01-01 10:00:06"
    if battle:
        year = 2015 if dex in ("130", "131") and int(delay) == 1712 else 2026
        day = 2 if dex in ("131", "425") else 1
        hour = 21 if dex == "479" else 10
        fixture_time = f"{year}-01-{day:02d} {hour}:00:06"
    return code + "/" + scene, dict(
        target_time=fixture_time, press_delay=int(native[1]),
        initial_seed=initial, delay=int(delay), input_frame=int(current), target_frame=int(frame),
        seed_at_input=live, pid=pid, party_ivs=party[3], tid=int(tid), sid=int(sid),
        paused_tick=int(end[1]), cancel_retry=not (johto or gift or battle), restores=restores,
        log_sha256=hashlib.sha256(raw).hexdigest(),
        **({"electrode_z": int(variant[1:3]) if variant else 12} if battle and dex == "101" else {}),
        **({"declined_first": True} if repeat else {}),
        **({"party_slot_6": captured} if battle and variant == "chain-" else {}),
        **({("roamer" if release else "opponent"): party[:4], "blocked": blocked} if battle else
           {"overrun_seed": overrun, "overrun_advances": count}),
        **({"preview": [[f"{mon[1]:08X}", mon[3]] for mon in preview], "party_count": 0,
            "input": ["A"], "blocked": ["open menu", "facing away"]} if johto else {}))


def collect_routes(routes):
    for log in sorted(LAB.glob("*/test-profile/*.log"), key=lambda p: ("-first-" in p.parent.parent.name, p.name)):
        if log.parent.parent.name.startswith("story-245-tower-"):
            continue  # Collected separately, without replacing the Route 25 run.
        try:
            result = parse_route(log)
        except ValueError as exc:
            raise ValueError(f"{log}: {exc}") from exc
        if result:
            key, route = result
            if route.get("electrode_z") in (14, 16):
                routes.setdefault(key, {}).setdefault("other_electrodes", {})[str(route["electrode_z"])] = route
            elif "-first-" in log.parent.parent.name:
                if key not in routes or not key.endswith(("-5-5-483", "-5-6-484")):
                    raise ValueError("Missing return visit at Spear Pillar")
                routes[key]["first_pillar"] = route
            elif route.get("declined_first"):
                if key not in routes:
                    raise ValueError("Verify first offer before repeat")
                routes[key]["repeat_offer"] = route
            else:
                if "first_pillar" in routes.get(key, {}):
                    route["first_pillar"] = routes[key]["first_pillar"]
                if "repeat_offer" in routes.get(key, {}):
                    route["repeat_offer"] = routes[key]["repeat_offer"]
                if "other_electrodes" in routes.get(key, {}):
                    route["other_electrodes"] = routes[key]["other_electrodes"]
                if "burned_tower" in routes.get(key,{}):
                    route["burned_tower"] = routes[key]["burned_tower"]
                routes[key] = route


TOWER_GUIDE = ROOT/"assets/guides/IPGJ/static-0-5-20-245-alternate.png"


def collect_tower(routes):
    from PIL import Image, ImageChops
    with Image.open(TOWER_GUIDE) as guide:
        reference = guide.convert("RGB")
    if reference.size != (256,192):
        raise ValueError("Expected the tower upper screen")
    digest = hashlib.sha256(TOWER_GUIDE.read_bytes()).hexdigest()
    for directory in LAB.glob("story-245-tower-IP*/test-profile"):
        code,rev = directory.parent.name.split("-")[-2:]
        key = f"{code}/static-{rev}-5-20-245"
        logs = sorted(directory.glob("*.log"))
        if key not in routes or not logs:
            raise ValueError("Missing Route 25 or tower log for "+key)
        result = parse_route(logs[-1])
        if not result or result[0]!=key or result[1]["target_frame"]!=0:
            raise ValueError("Incomplete tower run for "+key)
        with Image.open(directory/"step-302.png") as shot:
            if shot.size!=reference.size or ImageChops.difference(reference,shot.convert("RGB")).getbbox():
                raise ValueError("Unexpected tower screen for "+key)
        routes[key]["burned_tower"] = dict(result[1],screenshot_sha256=digest)


FOSSILS5 = (138,140,142,345,347,408,410,564,566)


def check_gift5(key, route):
    code, scene = key.split("/")
    _, rev, category, template, dex = scene.split("-")
    state = route["checkpoints"]
    before, after = state["before"], state["after"]
    frame = number(route, "input_frame", 1000000)
    trainer = route["tid"] | route["sid"] << 16
    choices = {"1": FOSSILS5, "2": (511,513,515)}.get(category, ())
    zorua = (category, template, dex) == ("2", "10", "570")
    extra = category=="2" and (template,dex) in (("3","636"),("9","129"))
    sequel=code[:3] in ("IRE","IRD")
    office=sequel and (category,template,dex) in (("2","4","133"),("2","5","585"),("2","9","129"),("2","8","440"),("2","6","443"),("2","7","147"))
    calls = 3 if zorua or dex in ("636","133","440","443","147") else 2
    if (not re.fullmatch(r"IR[ABDE][JODFIS]",code) or rev != str(int(sequel and code.endswith("J")))
            or sequel and (category!="1" and not office or route.get("party_slot")!=(5 if code[2]=="E" else 4)
                            or route["shiny_charm"]!=int(code[2]=="D"))
            or not office and not zorua and not extra and (int(template), int(dex)) not in enumerate(choices)
            or category == "1" and route.get("before_arrow") != 60
            or before != dict(initial=route["initial_seed"], seed=route["seed_at_input"],
                              party="-", trainer=trainer, frame=frame)
            or state["restored"] != before or state["cancelled"] != after
            or not re.fullmatch("[0-9a-f]{64}", state["slot8_sha256"])
            or route["restores"] != {"pickup":state["slot8_sha256"]}
            or route["cancel_retry"] or route["button"] != "A" or route["offset"] != 0
            or route["confirm_frame"] != frame or route["target_frame"] != frame):
        raise ValueError("Gift trigger or rollback mismatch")
    member = list(map(int, after["party"].split()))
    seed = int(before["seed"], 16)
    for _ in range(calls):
        seed = (seed * 0x5D588B656C078965 + 0x269EC3) & 0xffffffffffffffff
    if (len(member) < 30 or member[29] != trainer
            or member[:4] != [int(dex),hex_value(route,"pid",8),25 if category=="1" else {"443":1,"147":1,"440":1,"636":1,"129":5,"585":30}.get(dex,10),route["party_ivs"]]
            or after != dict(before,frame=frame+calls,seed=f"{seed:016X}",party=after["party"])):
        raise ValueError("Gift pickup mismatch")
    trace = route["trace"]
    if (len(trace) != 6 or trace[0] != f"Target {scene} {before['initial']} {frame} {route['pid']}"
            or trace[1] not in (["Correctly rejected No cursor"] if dex=="440" else
                                ["Correctly rejected previous gift page"] + (["Correctly rejected No cursor"] if dex=="636" else []))
            or trace[2] != f"WaitDs left=0 prev=0 waiting=False seed={int(before['seed'],16):X} target={int(before['seed'],16):X}"
            or not trace[3].startswith(f"Sent A at {int(before['seed'],16):X} waiting=False party before=")
            or trace[4] != "Pickup: PID 和个体值已核对 "+after["party"]
            or trace[5] != "Passed. Paused at tick "+str(route["paused_tick"]) or not route["paused_tick"]
            or hashlib.sha256(("\n".join(trace)+"\n").encode()).hexdigest() != route["log_sha256"]):
        raise ValueError("Missing gift confirmation or pause")


def check_starter5(key, route):
    code, scene = key.split("/")
    _, rev, category, slot, dex = scene.split("-")
    if (code[:3] not in ("IRA", "IRB", "IRD", "IRE") or category != "0"
            or slot not in ("0", "1", "2") or int(dex) != 495 + int(slot) * 3):
        raise ValueError("Not a Gen 5 starter")
    state = route["checkpoints"]
    before, after = state["before"], state["after"]
    frame = number(before, "frame", 1000000)
    trainer = route["tid"] | route["sid"] << 16
    expected = dict(initial=route["initial_seed"], seed=route["seed_at_input"],
                    party="-", trainer=trainer, frame=frame)
    if (before != expected or state["restored"] != before or state["receipt"] != before
            or state["cancelled"]["party"] != "-" or route["rollback"] != "slot8"
            or route["restores"] != {"cancel": state["slot8_sha256"]}
            or not route["cancel_retry"] or route["button"] != "A" or route["offset"] != 0):
        raise ValueError("Starter confirmation or Slot 8 mismatch")
    hex_value(state, "slot8_sha256", 64)
    field = state["field"]
    sequel = code[2] in "DE"
    if (field["trainer"] != trainer or field["initial"] != before["initial"] or field["party"] != "-"
            or field["frame"] > frame or (not sequel and field != before)
            or field["frame"] != route["overlook_frame" if sequel else "room_frame"]):
        raise ValueError("Unexpected field state")
    for sample in (field, state["cancelled"], after):
        seed = hex_value(before, "initial", 16)
        for _ in range(number(sample, "frame", 1000002)):
            seed = (seed * 0x5D588B656C078965 + 0x269EC3) & 0xffffffffffffffff
        if (sample["initial"] != before["initial"] or sample["trainer"] != trainer
                or hex_value(sample, "seed", 16) != seed):
            raise ValueError("Unexpected Gen 5 stream")
    party = list(map(int, after["party"].split()))
    if (frame != route["confirm_frame"] or frame != route["target_frame"] or frame != route["input_frame"]
            or after["frame"] != frame+2 or route["party_frame"] != frame+2
            or len(party)<30 or party[29] != trainer
            or party[:4] != [int(dex), hex_value(route,"pid",8), 5, route["party_ivs"]]):
        raise ValueError("Wrong Gen 5 pickup")
    trace = route["trace"]
    if (len(trace) != 6 or trace[0] != f"Target {scene} {before['initial']} {frame} {route['pid']}"
            or trace[1] != "Correctly rejected No cursor"
            or trace[2] != f"WaitDs left=0 prev=0 waiting=False seed={int(before['seed'],16):X} target={int(before['seed'],16):X}"
            or trace[3] != f"Sent A at {int(before['seed'],16):X} waiting=False party before=-"
            or not trace[4].startswith("Pickup: ") or not trace[4].endswith(" "+after["party"])
            or trace[5] != f"Passed. Paused at tick {number(route,'paused_tick',0xffffffff)}"
            or not route["paused_tick"]):
        raise ValueError("Unverified Gen 5 input or pause")
    hex_value(route, "log_sha256", 64)
    hex_value(route, "capture_sha256", 64)
    if hashlib.sha256(("\r\n".join(trace)+"\r\n").encode()).hexdigest() != route["log_sha256"]:
        raise ValueError("Changed Gen 5 trace")
    if sequel and route["capture_sha256"] != route["screenshot_sha256"]:
        raise ValueError("Changed B2/W2 confirmation")


def collect_starters5(routes, scenes, codes, planned=False):
    for code in codes:
        if not re.fullmatch("IR[ABDE][JODFIS]", code):
            raise ValueError("Invalid Gen 5 ROM code")
        base = LAB / (code + ("-plan5" if planned else "-pilot5"))
        records = json.loads((base / "scenes.json").read_text("utf8"), object_pairs_hook=unique_items)
        for slot in range(3):
            rev = int(code[2] in "DE" and code[3]=="J")
            key = f"{code}/static-{rev}-0-{slot}-{495+3*slot}"
            fixture = base / str(slot)
            raw = (fixture/"pilot.log").read_bytes()
            trace = raw.decode("utf-8-sig").splitlines()
            checkpoints = json.loads((fixture/"checkpoints.json").read_text("utf8"), object_pairs_hook=unique_items)
            capture = hashlib.sha256((fixture/"yes.png").read_bytes()).hexdigest()
            entry = records[key]
            if code[2] in "DE":
                if entry["screenshot_sha256"] != capture:
                    raise ValueError(f"Stale capture for {key}")
            else:
                from nds_bw_route import Screens, pilot_record
                if pilot_record(fixture, scenes[key], Screens(ROOT/"assets/guides"/(key+".png"))) != entry:
                    raise ValueError(f"Stale BW observation for {key}")
            route = dict(entry, checkpoints=checkpoints, capture_sha256=capture,
                         log_sha256=hashlib.sha256(raw).hexdigest(), trace=trace,
                         paused_tick=int(trace[-1].split()[-1]), cancel_retry=True,
                         restores={"cancel": checkpoints["slot8_sha256"]},
                         input_frame=entry["confirm_frame"], target_frame=entry["confirm_frame"])
            check_starter5(key, route)
            if planned:
                route["launch"] = json.loads((fixture/"launch.json").read_text("utf8"), object_pairs_hook=unique_items)
            elif "launch" in routes.get(key, {}):
                raise ValueError("Use --collect-planned-starters to replace a planned launch")
            routes[key] = route


def check_launch5(dll, code, version, route):
    launch = route["launch"]
    if "attempts" in launch:
        attempts = launch["attempts"]
        if (not 1 <= len(attempts) <= 6 or attempts[-1] != route["pid_advances"]
                or attempts[-1] in attempts[:-1] or any(type(n) != int or n < 0 for n in attempts)):
            raise ValueError("Invalid pre-dialogue attempts")
    game, stamp, keys, seed, frame, pid, iv = launch["selection"].split()
    mac, timer, hardware = launch["hardware"]
    clock = datetime.strptime(stamp, "%Y-%m-%dT%H:%M:%S")
    if (game, keys, seed, int(frame), pid, int(iv), mac) != (
            code, "0", route["initial_seed"], route["input_frame"], route["pid"],
            route["party_ivs"], "0009bf112233"):
        raise ValueError("Boot selection differs from observed pickup")
    day = 2451545 + (clock - datetime(2000, 1, 1)).days
    second = clock.hour * 3600 + clock.minute * 60 + clock.second
    computed = ct.c_uint64()
    if dll.dsBootKeys(0, version, "OFDIJKS".index(code[3]), ct.c_uint64(int(mac, 16)),
                      int(timer), int(hardware), day, second, 1, ct.byref(computed)) != 1 or computed.value != int(seed, 16):
        raise ValueError("Boot parameters do not reproduce initial Seed")


def field_record(scene, raw, image, wait=0):
    before, after, trace = raw["before"], raw["after"], raw["trace"]
    frame, seed, trainer = before["frame"], before["seed"], before["trainer"]
    shift=4 if scene=="static-0-3-4-555" else 0
    start=seed
    frame+=wait
    for _ in range(wait):
        seed=f"{(int(seed,16)*0x5D588B656C078965+0x269EC3)&0xffffffffffffffff:016X}"
    member = list(map(int,after["party"].split()))
    pid = f"{member[1]:08X}"
    tick = int(trace[-1].split()[-1])
    if (not tick or before["party"]!="-" or len(member)<30 or member[29]!=trainer
            or member[0]!=int(scene.split("-")[-1]) or trace!=[
                f"Target {scene} {before['initial']} {frame+shift} {pid}",
                f"Battle A {seed}", f"Restored {start}", f"Battle A {seed}",
                "Opponent "+after["party"], f"Passed. Paused at tick {tick}"]):
        raise ValueError("Unexpected opponent, rollback or pause")
    calls=after["frame"]-frame
    if not 1<=calls<=100:
        raise ValueError("Unexpected battle frame")
    state=int(seed,16)
    for _ in range(calls):
        state=(state*0x5D588B656C078965+0x269EC3)&0xffffffffffffffff
    if after!=dict(before,party=after["party"],seed=f"{state:016X}",frame=frame+calls):
        raise ValueError("Unexpected battle Seed")
    return dict(initial_seed=before["initial"],seed_at_input=seed,tid=trainer&65535,sid=trainer>>16,
                level=member[2],pid=pid,party_ivs=member[3],button="A",offset=shift,iv_frame=0,
                pid_advances=raw["step"]+wait,memory_link=0,shiny_charm=0,confirm_frame=frame,
                input_frame=frame,target_frame=frame+shift,paused_tick=tick,cancel_retry=False,
                restores={"battle":start},observation=raw,screenshot_sha256=hashlib.sha256(image).hexdigest(),
                log_sha256=hashlib.sha256(("\n".join(trace)+"\n").encode()).hexdigest())


def desert_wait(scene, raw, pixels):
    wait=int(raw["trace"][0].split()[3])-raw["before"]["frame"]-4
    if scene!="static-0-3-4-555" or not 1<=wait<=200:
        raise ValueError("Invalid sand advance")
    return field_record(scene,raw,pixels,wait)


def bird_record(code, scene, raw, pixels):
    white = code.startswith("IRD")
    rev = int(code.endswith("J"))
    target = "12-628" if white else "13-630"
    if not re.fullmatch(r"IR[DE][JODFIS]", code) or scene != f"static-{rev}-3-{target}":
        raise ValueError("Wrong Route 4 version or template")
    before = raw["before"]
    wait = int(raw["trace"][0].split()[3]) - before["frame"]
    if not (1 <= wait <= 200 if white else wait == 0):
        raise ValueError("Unexpected Route 4 wait")
    actor = [1, 431, 65533, 544] if white else [0, 414, 0, 570]
    players = [list(map(int, line.split())) for line in before["actor"]]
    if (before["map"] != (551 if white else 326) or
            sum(p[1:3] == [255, 0] and p[5:] == actor for p in players) != 1):
        raise ValueError("Wrong Route 4 position or facing")
    trace = raw["trace"]
    # After a deliberate wrong PID, White 2 can retry one and two ticks
    # earlier before restoring the original checkpoint. Only count a direct
    # hit for the calibration of the default Offset.
    retries = [line for line in trace if line.startswith("Retry ")]
    if retries:
        if not white or trace[2:2+len(retries)] != retries or len(retries) > 2:
            raise ValueError("Expected retries only during the negative trial")
        state = int(before["seed"], 16)
        near = set()
        for n in range(wait):
            if wait-n <= 12:
                near.add(f"{state:016X}")
            state = (state * 0x5D588B656C078965 + 0x269EC3) & 0xffffffffffffffff
        for i, line in enumerate(retries, 1):
            if line not in {f"Retry {i} A {seed}" for seed in near}:
                raise ValueError("Invalid retry point")
        direct = dict(raw, trace=trace[:2]+trace[2+len(retries):])
        record = field_record(scene, direct, pixels, wait)
        record["observation"] = raw
        record["log_sha256"] = hashlib.sha256(("\n".join(trace)+"\n").encode()).hexdigest()
    else:
        record = field_record(scene, raw, pixels, wait)
    record["shiny_charm"] = int(white)
    item = {k: v for k, v in record.items() if k not in (
        "observation", "restores", "cancel_retry", "log_sha256", "paused_tick", "input_frame", "target_frame")}
    return item, record


def relic_record(code, scene, raw, pixels):
    from nds_bw2_sword_entry import player
    bay = f"static-{int(code.endswith('J'))}-3-{10 if code.startswith('IRE') else 11}-593"
    choices = {f"static-{int(code.endswith('J'))}-3-{slot}-637":level
               for slot, level in [(14,35), (15,65)]}
    fungi={battle_key(code,n,False).split('/')[1]:n for n in FUNGI}
    crab=battle_key(code,16,False).split('/')[1]
    preserve=battle_key(code,17,False).split('/')[1]
    guardians={battle_key(code,n,False).split('/')[1]:n for n in FIELD_LEGENDS}
    if not re.fullmatch(r"IR[DE][JODFIS]",code) or scene not in choices and scene not in (bay,crab,preserve) and scene not in fungi and scene not in guardians:
        raise ValueError("Unexpected Relic Castle encounter")
    record = field_record(scene,raw,pixels)
    if scene==bay:
        actors=[list(map(int,line.split())) for line in raw["before"]["actor"]]
        if (record["level"]!=40 or raw["before"]["map"]!=240 or
                not any(a[1:5] in ([255,0,233,0],[255,0,242,0]) and a[5:]==[0,777,65531,309] for a in actors) or
                player(raw["before"],code)!=(0,777,65531,309)):
            raise ValueError("Unexpected Jellicent level, map or facing")
    elif guardians.get(scene)==485:
        area,tile=chambers.heatran(code)
        if record["level"]!=68 or raw["before"]["map"]!=area or player(raw["before"],code)!=tile:
            raise ValueError("Wrong Heatran, map or facing")
    elif scene in guardians:
        dex=guardians[scene]
        area = 604 if dex==646 else 213 if dex in (643,644) else 152 if dex in (380,381) else 263 if dex==488 else 509 if dex==486 else chambers.ROOMS[dex][0] if dex in chambers.ROOMS else lakes.SITES[dex][1]
        if record["level"]!=(70 if dex in (643,644,646) else 68 if dex in (380,381,486,488) else 65) or raw["before"]["map"]!=area or player(raw["before"],code)!=FIELD_LEGENDS[dex]:
            raise ValueError("Wrong legendary encounter, map or facing")
    elif scene==preserve:
        pid=int(record["pid"],16)
        if (record["level"]!=60 or raw["before"]["map"]!=584 or player(raw["before"],code)!=(0,41,0,36)
                or (record["tid"] ^ record["sid"] ^ (pid>>16) ^ (pid&65535))>=8):
            raise ValueError("Unexpected Haxorus level, map, facing or shiny PID")
    elif scene==crab:
        if record["level"]!=42 or raw["before"]["map"]!=515 or player(raw["before"],code)!=(0,29,3,11):
            raise ValueError("Unexpected Crustle level, map or facing")
    elif scene in fungi:
        zone,_,_,_,x,z,y=mushroom_target(fungi[scene])
        if record["level"]!=fungi[scene] or raw["before"]["map"]!=zone or player(raw["before"],code)!=(0,x,z,y+1):
            raise ValueError("Unexpected mushroom level, map or facing")
    elif record["level"] != choices[scene] or raw["before"]["map"] != 182:
        raise ValueError("Unexpected Volcarona level or location")
    record["shiny_charm"] = int(code.startswith("IRD"))
    item = {k:v for k,v in record.items() if k not in (
        "observation","restores","cancel_retry","log_sha256","paused_tick","input_frame","target_frame")}
    return item,record


def sword_record(code, scene, raw, pixels):
    from nds_bw2_swords import route
    from nds_bw2_sword_entry import player
    slot = int(scene.split("-")[3])
    target = route(code,slot)
    if scene != f"static-{int(code.endswith('J'))}-4-{slot}-{target.dex}":
        raise ValueError("Unexpected B2/W2 legendary template")
    record = field_record(scene,raw,pixels)
    x,z,y = target.actor[3:]
    if (record["level"] != (65 if slot%2 else 45)
            or raw["before"]["map"] != target.road[0]
            or player(raw["before"],code) != (0,x,z,y+1)):
        raise ValueError("Unexpected B2/W2 legendary encounter or facing")
    record["shiny_charm"] = int(code.startswith("IRD"))
    item = {k:v for k,v in record.items() if k not in (
        "observation","restores","cancel_retry","log_sha256","paused_tick","input_frame","target_frame")}
    return item,record


def battle_key(code, slot, swords):
    if not swords and slot in (643,644,646):
        return f"{code}/static-{int(code.endswith('J'))}-4-{26 if slot==646 else slot-619}-{slot}"
    if not swords and slot in (380,381):
        return f"{code}/static-{int(code.endswith('J'))}-4-{slot-370}-{slot}"
    if not swords and slot==488:
        return f"{code}/static-{int(code.endswith('J'))}-4-17-488"
    if not swords and slot==485:
        return f"{code}/static-{int(code.endswith('J'))}-4-15-485"
    if not swords and slot==486:
        return f"{code}/static-{int(code.endswith('J'))}-4-16-486"
    if not swords and slot in chambers.ROOMS:
        return f"{code}/static-{int(code.endswith('J'))}-4-{chambers.ROOMS[slot][2]}-{slot}"
    if not swords and slot in lakes.FACING:
        return f"{code}/static-{int(code.endswith('J'))}-4-{slot-468}-{slot}"
    if not swords and slot==17:
        return f"{code}/static-{int(code.endswith('J'))}-3-17-612"
    if not swords and slot==16:
        return f"{code}/static-{int(code.endswith('J'))}-3-16-558"
    if not swords and slot in FUNGI:
        return f"{code}/static-{int(code.endswith('J'))}-3-{FUNGI[slot]}-{590 if slot<=36 else 591}"
    if not swords and slot in (10,11):
        return f"{code}/static-{int(code.endswith('J'))}-3-{slot}-593"
    template = f"4-{slot}-{638+(slot-18)//2}" if swords else f"3-{slot}-637"
    return f"{code}/static-{int(code.endswith('J'))}-{template}"


def collect_battles2(routes,scenes,swords=False):
    folder = "swords" if swords else "relic"
    observe = sword_record if swords else relic_record
    for path in (LAB/folder).glob("IR??/*/hit.json"):
        code = path.parent.parent.name
        key = battle_key(code, int(path.parent.name), swords)
        raw = json.loads(path.read_text("utf8"), object_pairs_hook=unique_items)
        pixels = path.with_name("waiting.png").read_bytes()
        item,record = observe(code,key.split("/")[1],raw,pixels)
        if pixels != (ROOT/"assets/guides"/(key+".png")).read_bytes():
            raise ValueError("Wrong field reference "+key)
        if "launch" not in routes.get(key,{}):
            scenes[key],routes[key] = item,record


def collect_planned_battles2(routes,swords=False,birds=False):
    folder = "planned-route4" if birds else "planned-swords" if swords else "planned-relic"
    for path in (LAB / folder).glob("IR??/*.json"):
        code, slot = path.parent.name, int(path.stem)
        if birds and (code[:3],slot) not in (("IRE",13),("IRD",12)):
            raise ValueError("Unexpected Route 4 encounter")
        species = 628 if slot==12 else 630
        key = f"{code}/static-{int(code.endswith('J'))}-3-{slot}-{species}" if birds else battle_key(code,slot,swords)
        base = path.with_suffix("")
        record = json.loads(path.read_text("utf8"), object_pairs_hook=unique_items)
        launch = record["launch"]
        if "talk_trials" in launch and (not (birds or not swords and slot in (10,11)) or not launch["talk_trials"] or
                launch["talk_trials"] != json.loads((base/"talk.json").read_text("utf8"))):
            raise ValueError("Stale dialogue evidence for " + key)
        frames = (base/"frames.tsv").read_bytes()
        if (hashlib.sha256(frames).hexdigest() != launch["frames_sha256"]
                or hashlib.sha256((base/"waiting.png").read_bytes()).hexdigest() != launch["waiting_sha256"]
                or launch["selection"] != (base/"boot.txt").read_text("utf-8-sig").splitlines()[-1]
                or launch["hardware"] != (base/"test.boot").read_text().splitlines()
                or launch["plan"] != json.loads((base/"expected.json").read_text("utf8"))
                or record["observation"] != json.loads((base/"hit.json").read_text("utf8"))):
            raise ValueError("Stale launch evidence for " + key)
        buttons = []
        previous = ""
        for line in frames.decode("ascii").splitlines()[1:]:
            tick,seed,_,button = line.split("\t")
            if button and button != previous:
                buttons.append([int(tick),seed.upper(),button])
            previous = button
        if (buttons != launch["keys"] or any(record[k] != routes[key][k] for k in (
                "initial_seed","input_frame","pid","party_ivs","level","tid","sid","shiny_charm"))):
            raise ValueError("Changed target or inputs for " + key)
        routes[key] = record


def collect_birds(routes, scenes, codes):
    for code in codes:
        if not re.fullmatch(r"IR[DE][JODFIS]", code):
            raise ValueError("Expected B2/W2 ROM code")
        base = LAB / "route4" / code
        raw = json.loads((base / "hit.json").read_text("utf8"), object_pairs_hook=unique_items)
        scene = raw["trace"][0].split()[1]
        pixels = (base / "waiting.png").read_bytes()
        item, record = bird_record(code, scene, raw, pixels)
        key = f"{code}/{scene}"
        if pixels != (ROOT / "assets/guides" / (key + ".png")).read_bytes():
            raise ValueError("Wrong Route 4 reference " + key)
        if "launch" in routes.get(key, {}):
            raise ValueError("Cannot replace a planned launch with a field trial")
        scenes[key], routes[key] = item, record


def collect_fields(routes, scenes):
    for path in [*(LAB/"cry").glob("IR??/*.json"), *(LAB/"desert").glob("IR??/0.json")]:
        dex=555 if path.parent.parent.name=="desert" else int(path.stem)
        cat,template={571:(5,1),645:(4,5),643:(4,3),644:(4,4),555:(3,4),518:(3,0),494:(5,0),646:(4,6),637:(3,5),638:(4,0),639:(4,1),640:(4,2)}[dex]
        scene=f"static-0-{cat}-{template}-{dex}"
        key=f"{path.parent.name}/{scene}"
        raw=json.loads(path.read_text("utf8"),object_pairs_hook=unique_items)
        pixels=path.with_suffix(".png").read_bytes()
        if pixels!=(ROOT/"assets/guides"/(key+".png")).read_bytes():
            raise ValueError("Wrong cry reference "+key)
        previous=routes.get(key,{})
        routes[key]=record=field_record(scene,raw,pixels)
        scenes[key]={k:v for k,v in record.items() if k not in (
            "observation","restores","cancel_retry","log_sha256","paused_tick","input_frame","target_frame")}
        if dex==645:
            sample=LAB/"summon"/path.parent.name/path.name
            if sample.is_file():
                record["summon"]=field_record(scene,json.loads(sample.read_text("utf8"),object_pairs_hook=unique_items),pixels)
            elif "summon" in previous:
                record["summon"]=previous["summon"]
        if dex in (643,644):
            sample=LAB/"castle"/path.parent.name/path.name
            if sample.is_file():
                guide=(ROOT/"assets/guides"/(key+"-alternate.png")).read_bytes()
                if guide!=sample.with_suffix(".png").read_bytes() or pixels==guide:
                    raise ValueError("Wrong castle reference "+key)
                record["castle"]=field_record(scene,json.loads(sample.read_text("utf8"),object_pairs_hook=unique_items),guide)
            elif "castle" in previous:
                record["castle"]=previous["castle"]
        if dex==555:
            sample=LAB/"desert-wait"/path.parent.name/"0.json"
            if sample.exists():
                record["auto_wait"]=desert_wait(scene,json.loads(sample.read_text("utf8")),pixels)
            elif "auto_wait" in previous:
                record["auto_wait"]=previous["auto_wait"]
            sites=dict(previous.get("statues",{}))
            for i in range(1,5):
                sample=LAB/"desert-wait"/path.parent.name/f"{i}.json"
                if sample.exists():
                    sites[str(i)]=desert_wait(scene,json.loads(sample.read_text("utf8")),pixels)
            if sites:
                record["statues"]=sites
    for folder in (LAB/"field").glob("IR??"):
        for t in (1,2,3):
            scene=f"static-0-3-{t}-{591 if t==3 else 590}"
            key=f"{folder.name}/{scene}"
            paths=[folder/f"{i}.json" for i in (2*t-2,2*t-1)]
            if not all(p.is_file() for p in paths):
                continue
            pair=[]
            for i,path in enumerate(paths):
                pixels=path.with_suffix(".png").read_bytes()
                pair.append(field_record(scene,json.loads(path.read_text("utf8")),pixels))
                target=ROOT/"assets/guides"/(key+("-alternate" if i else "")+".png")
                if target.exists() and target.read_bytes()!=pixels:
                    raise ValueError("Existing guide differs "+key)
                if not target.exists():
                    target.write_bytes(pixels)
            previous=routes.get(key,{})
            routes[key]=dict(pair[0],alternate=pair[1])
            for path,label in zip(paths,("auto_wait","alternate_wait")):
                wait_path=LAB/"field-wait"/folder.name/path.name
                if wait_path.is_file():
                    record=field_record(scene,json.loads(wait_path.read_text("utf8")),
                                        path.with_suffix(".png").read_bytes(),6)
                    routes[key][label]=record
                elif label in previous:
                    routes[key][label]=previous[label]
            scenes[key]={k:v for k,v in pair[0].items() if k not in (
                "observation","restores","cancel_retry","log_sha256","paused_tick","input_frame","target_frame")}


def battle_keys(events, route, species, trials=()):
    # The deliberate wrong PID in W2 can cause two earlier A presses.
    # frames.tsv samples after the tick, the desktop trace before it.
    retries = [line for line in route["observation"]["trace"] if line.startswith("Retry ")]
    if len(retries)>2 or (retries and species!=628):
        raise ValueError("Unexpected battle retries")
    if trials:
        if (species not in (593,628,630) or len(trials)>48 or
                trials[-1][2]!=route["observation"]["before"]["frame"]):
            raise ValueError("Unexpected field dialogue")
        stride = trials[1][0] if species==628 and len(trials)>1 else 3
        for n,(delay,talk,seen,result) in enumerate(trials):
            if (stride not in (3,15) or delay!=(stride*n if species==628 else 1+6*n) or not 0<=talk<=seen<=result or
                    (result==route["input_frame"])!=(n==len(trials)-1)):
                raise ValueError("Invalid field dialogue retry")
    attempts=0 if species in (590,591) else 3 if species==486 else 2 if species==558 or species in chambers.ROOMS else max(1,len(trials))
    keys = events[-(5+attempts+len(retries)):]
    expected = ["B","A",{628:"Down",481:"Down",482:"Left"}.get(species,"Up")]+["A"]*(attempts+2+len(retries))
    if species in (380,381):
        keys=events[-len(expected)-1:]
        expected[2:3]=["Right","Right"]
        attempts+=1
    if ([event[2] for event in keys]!=expected or
            any(a[0]>=b[0] for a,b in zip(keys,keys[1:])) or
            any(keys[i][1]!=route["seed_at_input"] for i in (3+attempts,-1)) or
            species==637 and keys[3][1]!=route["seed_at_input"]):
        raise ValueError("Invalid field launch or retry sequence")
    if trials:
        state=int(route["initial_seed"],16)
        frame=0
        for event,(_,talk,_,_) in zip(keys[3:],trials):
            if not frame<=talk<=route["input_frame"]:
                raise ValueError("Invalid pre-dialogue frame")
            while frame<talk:
                state=(state*0x5D588B656C078965+0x269EC3)&0xffffffffffffffff
                frame+=1
            if int(event[1],16)!=state:
                raise ValueError("Dialogue Seed differs from the observed A press")
    for event,line in zip(keys[4+attempts:-1],retries):
        state=int(line.split()[-1],16)
        for _ in range(5):
            if state==int(event[1],16):
                break
            state=(state*0x5D588B656C078965+0x269EC3)&0xffffffffffffffff
        else:
            raise ValueError("Unexpected sand retry state")


def verify_exchange_pages(folder, key, earlier):
    from PIL import Image

    def text(path):
        with Image.open(path) as frame:
            if frame.size!=(256,192):
                raise ValueError(f"Unexpected exchange screen: {path}")
            screen=frame.convert("RGB")
            return (screen.crop((10,5,228,40)).tobytes(),
                    screen.crop((120,58,136,70)).tobytes())

    expected=text(ROOT/"assets/guides"/(key+".png"))
    if text(folder/"waiting.png")!=expected:
        raise ValueError(f"Waiting dialogue changed: {key}")
    if type(earlier) is not int or not 0<=earlier<=2:
        raise ValueError(f"Invalid exchange page count: {key}")
    for index in range(earlier):
        if text(folder/f"previous-{index}.png")[0]==expected[0]:
            raise ValueError(f"Earlier dialogue matches final page: {key}")


def verify_exchange_trace(folder, checks):
    lines=(folder/'frames.tsv').read_text('utf8').splitlines()
    rows=[line.split('\t') for line in lines[1:]]
    if not rows or any(len(row)!=4 for row in rows):
        raise ValueError(f'Incomplete exchange trace: {folder}')
    old=checks['before']['seed'].lower()
    new=checks['after']['seed'].lower()
    hits=[i for i in range(1,len(rows))
          if rows[i-1][1]==old and rows[i][1:3]==[new,'2']]
    if (len(hits)!=2 or sum(row[1:3]==[old,'-'] for row in rows[hits[0]+1:hits[1]])!=1
            or any(not any(row[1]==old and row[3]=='A' for row in rows[max(0,i-4):i])
                   for i in hits)):
        raise ValueError(f'Expected two A presses and one exchange rollback: {folder}')


def collect_ferris(routes, scenes):
    for path in (ROOT/'build/nds-lab/relic').glob('IR??/1064/exchange/**/planned/checkpoints.json'):
        folder=path.parent
        read=lambda name:json.loads((folder/name).read_text('utf8'))
        checks=read('checkpoints.json')
        if 'after' not in checks:
            continue
        launch=read('launch.json')
        item=read('expected.json')
        key=item['code']+'/'+item['scene']
        # The unmodified battery has no offer subdirectory.
        base=folder.parent
        offer=None if base.name=='exchange' else base.name
        code=(base if offer is None else base.parent).parents[1].name
        if (not re.fullmatch(r'IR[DE][A-Z]',code)
                or not re.fullmatch(fr'{code}/static-{int(code.endswith("J"))}-[78]-(?:[0-9]|1[01])-[0-9]+',key)
                or offer is not None and offer!='-'.join(item['scene'].split('-')[2:4])):
            raise ValueError(f'Exchange folder does not match target: {folder} vs {key}')
        if launch['plan']!=item or launch['hardware']!=(folder/'test.boot').read_text().splitlines() or (
                launch['selection']!=(folder/'boot.txt').read_text('utf-8-sig').splitlines()[-1]):
            raise ValueError('Inconsistent Ferris wheel launch')
        verify_exchange_pages(folder,key,checks.get('earlier_pages',0))
        verify_exchange_trace(folder,checks)
        raw=(folder/'exchange.log').read_bytes()
        log=raw.decode('utf8')
        tick=int(re.search(r'Passed\. Paused at tick (\d+)',log)[1])
        scenes[key]=item
        routes[key]=dict(item,launch=launch,checkpoints=checks,trace=log,paused_tick=tick,cancel_retry=False,
                         restores={'pickup':checks['slot8_sha256']},log_sha256=hashlib.sha256(raw).hexdigest())


def verify_route(dll, version, row, item, image, route):
    if version in (7,8) and row[2] in (7,8):
        check_launch5(dll,row[0],version,route)
        c=route['checkpoints']
        old,end=c['before'],c['after']
        log=route['trace']
        fields=list(map(int,end['party'].split()))
        # Both exchanges must consume exactly two calls and replace only
        # the offered member. A matching PID alone cannot prove rollback.
        state=int(old['seed'],16)
        for _ in range(2):
            state=(state*0x5D588B656C078965+0x269EC3)&0xffffffffffffffff
        if (route['launch']['plan']!=item or any(route[k]!=v for k,v in item.items())
                or item['scene']!=image.stem or item['code']!=row[0] or item['slot']!=row[3]
                or item['clock']!=route['launch']['selection'].split()[1]
                or c['restored']!=old or old['party']==end['party'] or old['map']!=64
                or old['trainer']!=(item['tid'] | item['sid']<<16)
                or old['seed']!=item['seed_at_input'] or old['initial']!=item['initial_seed']
                or old['frame']!=item['input_frame'] or old['frame']!=item['target_frame']
                or c['cancelled']!=end or len(fields)<30
                or end!=dict(old,frame=old['frame']+2,seed=f'{state:016X}',party=end['party'])
                or fields[:4]!=[row[4],int(item['pid'],16),row[5],item['party_ivs']]
                or fields[29]!=(54118 if row[2]==7 else 10303)
                or not re.fullmatch('[0-9a-f]{64}',c['slot8_sha256'])
                or route['restores']!={'pickup':c['slot8_sha256']}
                or hashlib.sha256(log.encode()).hexdigest()!=route['log_sha256']
                or c.get('earlier_pages',0) not in (0,1,2)
                or log.count('Correctly rejected earlier exchange text')!=c.get('earlier_pages',0)
                or 'Correctly rejected previous gift page' not in log
                or 'Sent A at '+old['seed'] not in log or 'Pickup: PID 和个体值已核对 '+end['party'] not in log
                or not log.rstrip().endswith('Passed. Paused at tick '+str(route['paused_tick']))):
            raise ValueError('Invalid Ferris wheel exchange evidence')
        return verify_generation(dll,version,row,route)
    swords = row[2]==4 and row[4] in (638,639,640)
    bird = row[2]==3 and row[4] in (628,630)
    if version in (7,8) and (swords or bird or row[2]==4 and row[4] in FIELD_LEGENDS or row[2]==3 and row[4] in (558,590,591,593,612,637)):
        original = route.copy()
        if "launch" in original:
            launch = original.pop("launch")
            check_launch5(dll, row[0], version, route)
            plan = {k:route[k] for k in (
                "initial_seed","seed_at_input","tid","sid","pid","party_ivs","pid_advances","iv_frame",
                "button","offset","level","shiny_charm","memory_link","input_frame","target_frame")}
            plan.update(scene=image.stem, slot=row[3], code=row[0], clock=launch["selection"].split()[1])
            if row[4]==593 and datetime.fromisoformat(plan["clock"]).isoweekday()!=(1 if version==7 else 4):
                raise ValueError("Wrong weekday for Jellicent")
            if launch["plan"] != plan:
                raise ValueError("Unexpected field launch target")
            battle_keys(launch["keys"],route,row[4],launch.get("talk_trials",()))
        observe = sword_record if swords else bird_record if bird else relic_record
        if (item,original)!=observe(row[0],image.stem,route["observation"],image.read_bytes()):
            raise ValueError("Inconsistent field observation")
        return verify_generation(dll,version,row,route)
    if version in (5,6) and row[2]==6:
        from nds_roam.evidence import replay
        scene, observed = replay(dll, row[0], route["observation"])
        if "launch" in route:
            # The search selects the generated roamer, not the last A press.
            check_launch5(dll,row[0],version,dict(route,input_frame=observed["target_frame"]))
            observed["launch"]=route["launch"]
        if item != scene or route != observed:
            raise ValueError("Inconsistent Route 7 replay")
        return verify_generation(dll,version,row,route)
    if version in (5,6) and row[4] in (494,518,555,571,637,638,639,640,643,644,645,646):
        route=dict(route)
        if "launch" in route:
            check_launch5(dll,row[0],version,dict(route,input_frame=route["target_frame"]))
            launch=route.pop("launch")
            if "drive" in launch:
                drive=launch["drive"]
                raw=drive["observation"]
                wait=route["input_frame"]-raw["before"]["frame"]
                if row[4]!=518 or not 1<=wait<=100:
                    raise ValueError("Invalid pre-dialogue advance count")
                check_launch5(dll,row[0],version,dict(route,launch=drive))
                advanced=field_record(image.stem,raw,image.read_bytes(),wait)
                if any(advanced[k]!=route[k] for k in ("initial_seed","input_frame","seed_at_input","pid",
                        "tid","sid","party_ivs","level","pid_advances","target_frame")):
                    raise ValueError("Different target after automatic dialogue")
                verify_generation(dll,version,row,advanced)
            replayed=field_record(image.stem,launch["observation"],image.read_bytes())
            if any(replayed[k]!=route[k] for k in ("initial_seed","input_frame","seed_at_input","pid",
                      "tid","sid","party_ivs","level","pid_advances","iv_frame","offset","target_frame")):
                raise ValueError("Planned encounter differs from observed BW target")
            verify_generation(dll,version,row,replayed)
        if "summon" in route:
            summon=route.pop("summon")
            if row[4]!=645 or summon!=field_record(image.stem,summon["observation"],image.read_bytes()):
                raise ValueError("Inconsistent shrine observation")
            verify_generation(dll,version,row,summon)
        if "castle" in route:
            castle=route.pop("castle")
            guide=image.with_stem(image.stem+"-alternate").read_bytes()
            if (row[4]!=638+version or guide==image.read_bytes()
                    or castle!=field_record(image.stem,castle["observation"],guide)):
                raise ValueError("Inconsistent castle observation")
            verify_generation(dll,version,row,castle)
        sites=route.pop("statues",{})
        if sites and (row[4]!=555 or not set(sites)<=set("1234")):
            raise ValueError("Invalid statue index")
        logs={route["log_sha256"]}
        for sample in sites.values():
            if sample!=desert_wait(image.stem,sample["observation"],image.read_bytes()) or sample["log_sha256"] in logs:
                raise ValueError("Changed or duplicated statue observation")
            logs.add(sample["log_sha256"])
            verify_generation(dll,version,row,sample)
        if "auto_wait" in route:
            wait=route.pop("auto_wait")
            if wait!=desert_wait(image.stem,wait["observation"],image.read_bytes()):
                raise ValueError("Sand advance changed")
            verify_generation(dll,version,row,wait)
        if route!=field_record(image.stem,route["observation"],image.read_bytes()) or any(
                route[k]!=v for k,v in item.items()):
            raise ValueError("Inconsistent cry result")
        return verify_generation(dll,version,row,route)
    if version in (5,6) and row[2]==3 and row[4] in (590,591):
        primary=dict(route)
        secondary=primary.pop("alternate")
        if "launch" in primary:
            check_launch5(dll,row[0],version,primary)
            raw=primary.pop("launch")["observation"]
            advances=primary["input_frame"]-raw["before"]["frame"]
            if not 0<=advances<100:
                raise ValueError("Unexpected field advance count")
            actual=field_record(image.stem,raw,image.read_bytes(),advances)
            if any(actual[k]!=primary[k] for k in ("initial_seed","seed_at_input","pid","tid","sid",
                    "level","pid_advances","party_ivs","target_frame")):
                raise ValueError("Planned mushroom target changed")
            verify_generation(dll,version,row,actual)
        for label,guide in (("auto_wait",image),("alternate_wait",image.with_stem(image.stem+"-alternate"))):
            wait=primary.pop(label,None)
            if wait is not None:
                if wait!=field_record(image.stem,wait["observation"],guide.read_bytes(),6):
                    raise ValueError("Automatic field advance changed")
                verify_generation(dll,version,row,wait)
        if primary["log_sha256"]==secondary["log_sha256"] or any(primary[k]!=v for k,v in item.items()):
            raise ValueError("Duplicate or inconsistent field observation")
        for record,guide in ((primary,image),(secondary,image.with_stem(image.stem+"-alternate"))):
            if record!=field_record(image.stem,record["observation"],guide.read_bytes()):
                raise ValueError("Field observation changed")
            verify_generation(dll,version,row,record)
        return verify_generation(dll,version,row,primary)
    if version >= 5:
        if "launch" in route:
            check_launch5(dll, image.parent.name, version, route)
        check = check_gift5 if row[2] in (1,2) else check_starter5
        check(image.parent.name + "/" + image.stem, route)
        if row[2] in (1,2) and (route["screenshot_sha256"] != item["screenshot_sha256"]
                            or route["party_frame"] != route["checkpoints"]["after"]["frame"]
                            or item["party_frame"] != item["confirm_frame"] + (3 if row[4] in (133,570,636,440,443,147) else 2)):
            raise ValueError("Gift reference or receipt frame changed")
        if (item["tid"], item["sid"]) != (route["tid"], route["sid"]):
            raise ValueError("Unexpected starter trainer")
        # The guide was checked independently. Pilot can use a different launch Seed.
        return verify_generation(dll, version, row, route)
    johto = version in (3, 4) and row[2] == 0 and row[4] in (152, 155, 158)
    template = tuple(row[2:5])
    gift = ((version in (3, 4) and template in ((3, 0, 122), (3, 1, 133), (3, 2, 137), (3, 3, 63), (3, 4, 23) if version == 3 else (3, 5, 27), (3, 6, 147)))
            or (version <= 4 and template in ((6, 0, 490), (6, 1, 490)))
            or (version == 2 and template in ((2, 3, 175), (2, 1, 133), (2, 2, 137)))
            or (version <= 4 and row[2] == 1)
            or (version <= 2 and template == (2, 5, 447))
            or (version < 2 and template in ((2, 4, 440), (2, 0, 133)))
            or (version in (3, 4) and template in ((5, 30, 483), (5, 31, 484), (5, 32, 487), (0, 3, 1), (0, 4, 4), (0, 5, 7), (0, 9, 252), (0, 10, 255), (0, 11, 258), (2, 6, 72), (2, 7, 133), (2, 8, 147), (2, 9, 236), (2, 10, 175), (2, 11, 179), (2, 12, 194), (2, 13, 218))))
    battle = version <= 2 and template in ((4, int(version == 2), 425), (4, 2 + int(version == 2), 479), (4, 4, 442), (5, 3, 480), (5, 4, 482),
                                         (5, 9 + int(version == 2), 485), (5, 11 + int(version == 2), 486), (5, 13 + int(version == 2), 487))
    battle = battle or (version in (0, 1) and template == (5, 5 + version, 483 + version))
    battle = battle or (version == 2 and template in ((5, 0, 377), (5, 1, 378), (5, 2, 379), (5, 7, 483), (5, 8, 484), (5, 15, 487), (6, 2, 491), (6, 3, 492), (7, 2, 144), (7, 3, 145), (7, 4, 146)))
    battle = battle or (version <= 2 and template in ((7, 0, 481), (7, 1, 488)))
    battle = battle or (version in (3, 4) and template in ((4, 12, 185), (4, 11, 143)))
    trap = version in (3, 4) and template in ((4, 5, 100), (4, 6, 74), (4, 7, 109))
    battle = battle or trap or (version in (3, 4) and template in ((7, 7, 380) if version == 3 else (7, 8, 381), (7, 5, 243), (7, 6, 244), (5, 21, 249) if version == 3 else (5, 22, 249), (5, 23, 250) if version == 3 else (5, 24, 250), (5, 25, 381) if version == 3 else (5, 26, 380), (5, 27, 382) if version == 3 else (5, 28, 383), (5, 29, 384), (5, 16, 144), (5, 17, 145), (5, 18, 146), (5, 19, 150), (5, 20, 245), (4, 10, 101), (4, 8, 130), (4, 9, 131)))
    release = battle and row[2] == 7
    if version == 2 and template == (5, 8, 484) and route.get("party_slot_6") != [483, 3965448345, 70, 212152678]:
        raise ValueError("Missing captured Dialga after re-entry")
    tower = release and row[4] in (243, 244)
    expected_offset = 5 if tower and row[4] == 244 else (146 - row[4]) * 5 if release and row[4] in (144, 145, 146) else 0
    if battle and (item["offset"] != expected_offset or route["tid"] != item["tid"] or route["sid"] != item["sid"]):
        raise ValueError("Unexpected battle fixture or offset")
    if version >= 5 or (row[2] != 0 and not gift and not battle) or item["button"] != ("Left" if tower else "Up" if trap else "A"):
        raise ValueError("Unsupported Gen IV route")
    if gift and (route["overrun_advances"] != 4 or item["offset"] != 0
                 or route["tid"] != item["tid"] or route["sid"] != item["sid"]):
        raise ValueError("Unexpected gift fixture, offset or advances")
    # The extra shiny scenarios use different RTC seconds for the same save.
    when = datetime.strptime(route["target_time"], "%Y-%m-%d %H:%M:%S")
    year = 2015 if template in ((4, 8, 130), (4, 9, 131)) and route["delay"] == 1712 else 2026
    if when.replace(second=6) != datetime(year, 1, 2 if battle and row[4] in (425, 131) else 1, 21 if battle and row[4] == 479 else 10, 0, 6):
        raise ValueError("Unexpected fixture time")
    if template == (6, 1, 490):
        pid = hex_value(route, "pid", 8)
        if (route["tid"] ^ route["sid"] ^ (pid >> 16) ^ (pid & 65535)) >= 8:
            raise ValueError("Expected an egg PID distinguishing the two Manaphy templates")
    elif when.second != 6:
        pid = hex_value(route, "pid", 8)
        if (version != 4 or image.parent.name != "IPGJ" or route["tid"] != 41097 or route["sid"] != 46542
                or (route["tid"] ^ route["sid"] ^ (pid >> 16) ^ (pid & 65535)) >= 8):
            raise ValueError("Expected a shiny starter for the SoulSilver fixture")
    initial = hex_value(route, "initial_seed", 8)
    live = hex_value(route, "seed_at_input", 8)
    current = number(route, "input_frame", 1000000)
    target = number(route, "target_frame", 1000000)
    if (initial != ((when.day + when.second) << 24) + (when.hour << 16) + (when.year - 2000) + number(route, "delay", 65535)
            or number(route, "press_delay", 65535) != route["delay"] - (21 if version < 2 else 22)
            or advance4(initial, current) != live or target != current + item["offset"]
            or not number(route, "paused_tick", 0xffffffff)
            or not re.fullmatch("[0-9a-f]{64}", route["log_sha256"])):
        raise ValueError("Inconsistent Gen IV launch, input or pause")
    if battle:
        # The field stream is replaced in battle. Compare the actual opponent
        # before and after rollback, never a distance into the battle stream.
        if (route["roamer" if release else "opponent"] != [row[4], hex_value(route, "pid", 8), row[5], route["party_ivs"]]
                or route["blocked"] != battle_guards(row[4], version == 2)):
            raise ValueError("Inconsistent opponent or missing rejection")
    else:
        count = number(route, "overrun_advances", 1000000)
        if (count <= item["offset"] or johto and count != 12
                or advance4(live, count) != hex_value(route, "overrun_seed", 8)):
            raise ValueError("Inconsistent missed frame")
    cancelled = not (johto or gift or battle)
    required = {"released"} if release else {"lake approach"} if battle and row[4] in (130, 131) else {"battle started"} if battle else {"gift received"} if gift else set(recovery_cases(johto))
    if route["cancel_retry"] is not cancelled or set(route["restores"]) != required:
        raise ValueError("Wrong recovery scenarios")
    for values in route["restores"].values():
        if (not isinstance(values, list) or len(values) != 3
                or not all(type(v) is int and 0 < v <= 0xffffffff for v in values)
                or not values[0] <= values[2] <= values[0] + 24 or values[1] <= values[0] + 30):
            raise ValueError("Checkpoint Delay did not move forward and back")
    observed = item.copy()
    for field in ("seed_at_input", "pid", "party_ivs", "tid", "sid"):
        observed[field] = route[field]
    if johto:
        preview = route["preview"]
        if (route["party_count"] != 0 or len(preview) != 3
                or route.get("input") != ["A"] or route.get("blocked") != ["open menu", "facing away"]
                or preview[item["offset"] // 4] != [route["pid"], route["party_ivs"]]):
            raise ValueError("Expected all three starters and an empty party")
        for slot, (pid, ivs) in enumerate(preview):
            sample = dict(observed, offset=4 * slot, pid=pid, party_ivs=ivs)
            other = list(row)
            other[3:5] = [6 + slot, 152 + 3 * slot]
            verify_scene(dll, version, other, sample, image)
    return verify_scene(dll, version, row, observed, image)


def make_report(dll, versions, scenes, offsets, routes):
    names = (ROOT / "assets/gen3/species_zh.txt").read_text(encoding="utf-8-sig").splitlines()
    seen = set()
    report = []
    for version, code, rev in versions:
        before = len(report)
        for row in rows(dll, version, code, rev):
            _, _, cat, template, dex, level, _, _ = row
            key = f"{code}/static-{rev}-{cat}-{template}-{dex}"
            if key in seen:
                raise ValueError(f"Duplicate calculator row: {key}")
            seen.add(key)
            image = ROOT / f"assets/guides/{key}.png"
            roaming = version in (5,6) and cat == 6
            if roaming:
                image = image.with_name("roam-door.png")
            item = scenes.get(key, {})
            ivs = auto_ivs = ""
            field = PENDING
            if key in offsets or image.is_file():
                field = "缺少现场记录"
            automation = retry = PENDING
            if key in scenes:
                try:
                    ivs = verify_scene(dll, version, row, item, image)
                    if version in (3, 4) and (cat, template, dex) == (2, 10, 175):
                        second = item["repeat_offer"]
                        if any(second[field] != item[field] for field in ("tid", "sid", "button", "offset")):
                            raise ValueError("Second offer parameters differ")
                        verify_scene(dll, version, row, second, image.with_name(image.stem + "-repeat.png"))
                    if not roaming and offsets.get(key) != item["offset"]:
                        raise ValueError("Observed trigger offset missing or different in DsField")
                    field = "已核对"
                    automation = log_reference(item, "automation_log")
                    retry = log_reference(item, "retry_log")
                    if key in routes:
                        route = routes[key]
                        auto_ivs = verify_route(dll, version, row, item, image, route)
                        if route.get("declined_first"):
                            raise ValueError("Expected first offer")
                        if "repeat_offer" in route:
                            repeated = route["repeat_offer"]
                            if (version not in (3, 4) or (cat, template, dex) != (2, 10, 175)
                                    or repeated.get("declined_first") is not True):
                                raise ValueError("Invalid second offer")
                            verify_route(dll, version, row, second, image.with_name(image.stem + "-repeat.png"), repeated)
                        if dex == 101 and version in (3, 4):
                            extra = route.get("other_electrodes", {})
                            if route.get("electrode_z") != 12 or set(extra) != {"14", "16"}:
                                raise ValueError("Missing generator-room position")
                            for z, other in extra.items():
                                if other.get("electrode_z") != int(z):
                                    raise ValueError("Incorrect Electrode position")
                                verify_route(dll, version, row, item, image, other)
                        automation = "自动确认至命中暂停已核对，按计划启动待测" if version >= 5 else "已核对"
                        if version >= 5 and "launch" in route:
                            automation = "隔离环境按计划启动、自动确认、命中暂停已核对"
                        retry = "Slot 8 两次读档已核对" if len(route["restores"]) == 2 else "Slot 8 读档已核对"
                        if roaming:
                            retry = "未命中已回退至屋内，按实测 PID 帧重试命中"
                        if "battle" in route["restores"]:
                            retry = "已验证未命中自动回退"
                        if "alternate" in route:
                            retry = "两处定点均已验证未命中自动回退"
                        if "repeat_offer" in route:
                            retry = "首次与拒绝后再领均已读回 Slot 8 核对"
                        if "first_pillar" in route:
                            if version not in (0, 1) or (cat, template, dex) != (5, 5 + version, 483 + version):
                                raise ValueError("Unexpected Spear Pillar fixture")
                            verify_route(dll, version, row, item, image, route["first_pillar"])
                            retry = "首次与再次触发均已读回 Slot 8 核对"
                        if "burned_tower" in route:
                            if version not in (3,4) or (cat,template,dex)!=(5,20,245):
                                raise ValueError("Unexpected tower rematch")
                            other=route["burned_tower"]
                            rematch=dict(item, **{field:other[field] for field in (
                                "screenshot_sha256","seed_at_input","tid","sid","pid","party_ivs")})
                            verify_route(dll,version,row,rematch,TOWER_GUIDE,other)
                            retry = "25 号道路与烧焦塔均已读回 Slot 8 核对"
                except (KeyError, TypeError, ValueError, OSError, AttributeError) as exc:
                    raise ValueError(f"{key}: {exc}") from exc
            # Neither a manual hit nor a standalone pause tests the full application.
            report.append([
                GAMES[version], code, rev, cat, CATEGORIES[version >= 5][cat],
                6 if template==FUNGI[36] else template, dex, names[dex - 1], level, key,
                "已核对", image.name if image.is_file() else PENDING,
                offsets.get(key, ""), field,
                item.get("button", ""), item.get("offset", ""), item.get("seed_at_input", ""),
                item.get("pid", ""), ivs, automation, retry,
                item.get("overlook_frame", ""), item.get("confirm_frame", ""), item.get("party_frame", ""),
                *(routes.get(key, {}).get(field, "") for field in (
                    "initial_seed", "delay", "input_frame", "seed_at_input", "target_frame", "pid", "paused_tick")),
                (routes[key]["launch"]["selection"].split()[1].replace("T"," ")
                 if version>=5 and "launch" in routes.get(key,{}) else routes.get(key,{}).get("target_time","")),
                routes.get(key,{}).get("press_delay",""),
                auto_ivs,
            ])
        if len(report) == before:
            raise ValueError(f"No PF templates: {code} Rev {rev}")
    if missing := set(scenes) - seen:
        raise ValueError(f"Scenes absent from ROM inventory or PF templates: {sorted(missing)}")
    return report


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--require-complete',action='store_true',
                        help='Fail if any installed ROM target lacks full route evidence')
    parser.add_argument("--collect-routes", action="store_true")
    parser.add_argument("--collect-tower", action="store_true")
    parser.add_argument("--collect-starters5", nargs="+")
    parser.add_argument("--collect-planned-starters", nargs="+")
    parser.add_argument("--collect-planned-museum", action="store_true")
    parser.add_argument("--collect-planned-gifts", action="store_true")
    parser.add_argument("--collect-museum", action="store_true")
    parser.add_argument("--collect-museum2", action="store_true")
    parser.add_argument("--collect-castelia", action="store_true")
    parser.add_argument("--collect-bridge", action="store_true")
    parser.add_argument("--collect-fields", action="store_true")
    parser.add_argument("--collect-birds", nargs="+")
    parser.add_argument("--collect-relic", action="store_true")
    parser.add_argument("--collect-planned-relic", action="store_true")
    parser.add_argument("--collect-ferris", action="store_true")
    parser.add_argument("--collect-bw-field-plan", action="store_true")
    parser.add_argument("--collect-swords", action="store_true")
    parser.add_argument("--collect-planned-swords", action="store_true")
    parser.add_argument("--collect-planned-birds", action="store_true")
    parser.add_argument("--collect-roam", nargs="+", type=Path)
    args = parser.parse_args()
    scenes = json.loads(SCENES.read_text(encoding="utf-8-sig"), object_pairs_hook=unique_items)
    routes = json.loads(ROUTES.read_text(encoding="utf8"), object_pairs_hook=unique_items) if ROUTES.exists() else {}
    if args.collect_routes:
        collect_routes(routes)
    if args.collect_tower:
        collect_tower(routes)
    if args.collect_museum or args.collect_museum2 or args.collect_castelia or args.collect_bridge:
        paths = list((LAB / "museum").glob("IR*/*.json")) if args.collect_museum else []
        if args.collect_museum2:
            paths.extend((LAB / "museum2").glob("IR*/*.json"))
        if args.collect_bridge:
            paths.extend((LAB / "bridge").glob("IR*/*.json"))
        if args.collect_castelia:
            paths.extend((LAB / "castelia").glob("IR*/570.json"))
            paths.extend((LAB / "office").glob("IR[DE]?/*.json"))
        for path in paths:
            dex = int(path.stem)
            gifts = {443:6,147:7,440:8,570:10,636:3,129:9,133:4,585:5}
            suffix = f"2-{gifts[dex]}" if dex in gifts else f"1-{FOSSILS5.index(dex)}"
            rev = int(path.parent.name[2] in "ED" and path.parent.name.endswith("J"))
            key = f"{path.parent.name}/static-{rev}-{suffix}-{dex}"
            record = json.loads(path.read_text("utf8"), object_pairs_hook=unique_items)
            check_gift5(key, record)
            if "launch" in routes.get(key,{}):
                continue
            routes[key] = record
            if key not in scenes:
                scenes[key] = {k: record[k] for k in (
                    "button", "offset", "tid", "sid", "initial_seed", "seed_at_input",
                    "pid_advances", "iv_frame", "memory_link", "shiny_charm", "confirm_frame",
                    "pid", "party_ivs", "screenshot_sha256", "level", "party_frame")}
    if args.collect_starters5:
        collect_starters5(routes, scenes, args.collect_starters5)
    if args.collect_planned_starters:
        collect_starters5(routes, scenes, args.collect_planned_starters, planned=True)
    if args.collect_planned_museum:
        for path in [*(LAB/"planned-museum").glob("IR*/*.json"), *(LAB/"planned-museum2").glob("IR*/*.json")]:
            dex = int(path.stem)
            rev = int(path.parent.name[2] in "ED" and path.parent.name.endswith("J"))
            key = f"{path.parent.name}/static-{rev}-1-{FOSSILS5.index(dex)}-{dex}"
            new = json.loads(path.read_text("utf8"), object_pairs_hook=unique_items)
            if "launch" not in new or any(new[k] != routes[key][k] for k in (
                    "pid", "party_ivs", "initial_seed", "input_frame", "pid_advances",
                    "iv_frame", "tid", "sid", "shiny_charm", "memory_link", "offset", "seed_at_input")):
                raise ValueError("Unexpected fossil plan for " + key)
            routes[key] = new
    if args.collect_planned_gifts:
        for path in [*(LAB / "planned-dreamyard").glob("IR*/*.json"),
                     *(LAB / "planned-bridge").glob("IR[AB]?/*.json"),
                     *(LAB / "planned-castelia").glob("IR[AB]?/*.json"),
                     *(LAB / "planned-office").glob("IR[DE]?/*.json")]:
            dex = int(path.stem)
            code=path.parent.name
            rev=int(code[:3] in ("IRE","IRD") and code.endswith("J"))
            template={443:6,147:7,440:8,133:4,585:5,129:9,636:3,570:10}.get(dex,(dex-511)//2)
            key = f"{code}/static-{rev}-2-{template}-{dex}"
            new = json.loads(path.read_text("utf8"), object_pairs_hook=unique_items)
            if "launch" not in new or any(new[k] != routes[key][k] for k in (
                    "pid", "party_ivs", "initial_seed", "input_frame", "pid_advances",
                    "iv_frame", "seed_at_input", "tid", "sid", "shiny_charm", "memory_link")):
                raise ValueError("Unexpected plan for " + key)
            routes[key] = new
    if args.collect_fields:
        collect_fields(routes, scenes)
    if args.collect_birds:
        collect_birds(routes, scenes, args.collect_birds)
    if args.collect_relic:
        collect_battles2(routes,scenes)
    if args.collect_planned_relic:
        collect_planned_battles2(routes)
    if args.collect_ferris:
        collect_ferris(routes,scenes)
    if args.collect_bw_field_plan:
        for path in (LAB/'planned-bw-field').glob('IR[AB]?/static-*.json'):
            key=path.parent.name+'/'+path.stem
            routes[key]['launch']=json.loads(path.read_text('utf8'))
        for path in (LAB/'dream-drive').glob('IR[AB]?/static-0-3-0-518.json'):
            key=path.parent.name+'/'+path.stem
            routes[key]['launch']['drive']=json.loads(path.read_text('utf8'))
    if args.collect_swords:
        collect_battles2(routes,scenes,True)
    if args.collect_planned_birds:
        collect_planned_battles2(routes,birds=True)
    if args.collect_planned_swords:
        collect_planned_battles2(routes,True)
    if args.collect_roam:
        from nds_roam.evidence import collect
        collect(ct.CDLL(str(lab_runtime() / "pilot_pf3.dll")), args.collect_roam, routes, scenes)
    if routes.keys() - scenes.keys():
        raise ValueError("Route missing its scene")
    runs = list(routes.values()) + [r["repeat_offer"] for r in routes.values() if "repeat_offer" in r]
    repeats=len(runs)-len(routes)
    first_pillar = [r["first_pillar"] for r in routes.values() if "first_pillar" in r]
    runs.extend(first_pillar)
    runs.extend(other for r in routes.values() for other in r.get("other_electrodes", {}).values())
    rematches = [r["burned_tower"] for r in routes.values() if "burned_tower" in r]
    runs.extend(rematches)
    runs.extend(other for r in routes.values() for other in r.get("statues", {}).values())
    runs.extend(r["castle"] for r in routes.values() if "castle" in r)
    runs.extend(r["summon"] for r in routes.values() if "summon" in r)
    runs.extend(r[k] for r in routes.values() for k in ("alternate","auto_wait","alternate_wait") if k in r)
    if len({route["log_sha256"] for route in runs}) != len(runs):
        raise ValueError("One log cannot verify two routes")
    dll = ct.CDLL(str(lab_runtime() / "pilot_pf3.dll"))
    versions = inventory()
    report = make_report(dll, versions, scenes, default_offsets(), routes)
    if args.collect_ferris or args.collect_museum or args.collect_museum2 or args.collect_castelia or args.collect_bridge or args.collect_fields or args.collect_roam or args.collect_birds or args.collect_relic or args.collect_swords:
        SCENES.write_text(json.dumps(dict(sorted(scenes.items())), indent=2) + "\n", encoding="utf8")
    if any(value for name,value in vars(args).items() if name.startswith('collect_')):
        ROUTES.write_text(json.dumps(dict(sorted(routes.items())), indent=2) + "\n", encoding="utf8")
    REPORT.parent.mkdir(exist_ok=True)
    columns = ["游戏", "ROM", "Rev", "分类编号", "分类", "PF 模板", "编号", "宝可梦",
                         "等级", "目标", "生成器（宝可梦和等级）", "等待画面", "默认偏移值",
                         "现场核对", "按键", "实测偏移值", "按键前 Seed", "实收 PID",
                         "个体值（HP/攻击/防御/特攻/特防/速度）", "启动到命中暂停", "失败回退与重试",
                         "高台 PID 帧", "确认时 PID 帧", "入队后 PID 帧",
                         "自动确认初始 Seed", "Delay", "按键帧数", "按键时 Seed", "目标帧", "自动确认核对 PID", "暂停模拟帧",
                         "目标时间", "继续游戏按 A 的 Delay", "自动确认核对个体值（HP/攻击/防御/特攻/特防/速度）"]
    generation = {(code, rev): 4 if version < 5 else 5 for version, code, rev in versions}
    for gen in (4, 5, None):
        group = [row for row in report if gen is None or generation[row[1], row[2]] == gen]
        if not group:
            continue
        total = len(group)
        checked = sum(row[9] in scenes for row in group)
        paused = sum(row[9] in routes for row in group)
        time_column = columns.index("目标时间")
        planned = sum(bool(row[time_column]) for row in group)
        path = REPORT.with_name(f"{REPORT.stem}-gen{gen}.csv") if gen else REPORT
        # The overlook and party transition columns belong to Gen 5 only.
        omit = {"高台 PID 帧", "确认时 PID 帧", "入队后 PID 帧"} if gen==4 else set()
        keep = [i for i,name in enumerate(columns) if name not in omit]
        with path.open("w", encoding="utf-8-sig", newline="") as f:
            writer = csv.writer(f)
            writer.writerow([columns[i] for i in keep])
            writer.writerows([row[i] for i in keep] for row in group)
        label = f"Gen {gen}" if gen else "All"
        print(f"{label}: scenes {checked}/{total} ({checked/total:.2%}), "
              f"routes to pause {paused}/{total} ({paused/total:.2%}), "
              f"planned boots to pause {planned}/{total} ({planned/total:.2%})")
    if args.require_complete:
        if not report or len({row[9] for row in report})!=len(report):
            raise ValueError('Empty or duplicate target inventory')
        missing=[]
        common = [columns.index(name) for name in (
            "等待画面", "现场核对", "按键", "实测偏移值", "按键前 Seed", "实收 PID",
            "个体值（HP/攻击/防御/特攻/特防/速度）", "启动到命中暂停", "失败回退与重试",
            "自动确认初始 Seed", "按键帧数", "按键时 Seed", "目标帧", "自动确认核对 PID",
            "暂停模拟帧", "目标时间", "自动确认核对个体值（HP/攻击/防御/特攻/特防/速度）")]
        gen4 = common + [columns.index("Delay"), columns.index("继续游戏按 A 的 Delay")]
        for row in report:
            key=row[9]
            required=gen4 if generation[row[1],row[2]]==4 else common
            if (key not in scenes or key not in routes or not routes[key].get('restores')
                    or any(row[i] in (None,'',PENDING) for i in required)):
                missing.append(key)
        if missing:
            raise SystemExit(f'{len(missing)} incomplete targets. First: {missing[0]}')
    print(f"{len(versions)} ROM versions, {len(report)} calculator checks, "
          f"{len(scenes)} verified scene records, {len(routes)} routes to pause, "
          f"{sum(r['cancel_retry'] for r in routes.values())} cancel retries, "
          f"{repeats} repeat offers, {len(first_pillar)} first pillar events, "
          f"{len(rematches)} Burned Tower rematches, "
          f"{sum('auto_wait' in r or 'alternate_wait' in r for r in routes.values())} field advance checks, "
          f"{sum(len(r.get('statues',{})) for r in routes.values())} additional statue checks, "
          f"{sum('castle' in r for r in routes.values())} castle checks, "
          f"{sum('summon' in r for r in routes.values())} shrine summons, "
          f"{sum(len(r['restores']) for r in runs)} checkpoint restores. {REPORT}")


if __name__ == "__main__":
    main()
