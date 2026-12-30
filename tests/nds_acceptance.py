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
import argparse
import csv
import ctypes as ct
import hashlib
import json
import re
from datetime import datetime
from pathlib import Path

from nds_static import ROOT, U, inventory, rows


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
    if hashlib.sha256(image.read_bytes()).hexdigest() != item["screenshot_sha256"].lower():
        raise ValueError("Waiting image does not match the observation")
    if item["button"] not in ("A", "Up", "Down", "Left", "Right"):
        raise ValueError("Unknown input")
    offset = number(item, "offset", 10000)
    q = (U * 47)()
    q[0], q[2], q[3] = version, category, template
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
        if "overlook_frame" in item:
            confirm = number(item, "confirm_frame", 1000000)
            if (version not in (7, 8) or category != 0 or type(item["jit"]) is not bool
                    or number(item, "overlook_frame", 1000000) > confirm
                    or confirm != out[0] - offset or number(item, "party_frame", 1000002) != confirm + 2):
                raise ValueError("Unexpected B2/W2 starter timing")
    if out[2] != species or out[3] != level or number(item, "level", 100) != level:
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
    blocked = ["before cry"]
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
    johto = code.startswith("IP") and not gift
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
        prompt = one(r"Cry: (static-(\d+)-[4567]-\d+-(377|378|379|425|442|479|480|482|483|484|485|486|487|491|492|481|488|144|145|146)) ([0-9A-F]{8}), TID (\d+) SID (\d+)")
        scene, rev, dex, live, tid, sid = prompt.groups()
        if code.startswith("CPU") and dex == "484" and "After Dialga capture: " not in text:
            return None
        variant = "chain-" if code.startswith("CPU") and dex == "484" else "origin-" if scene.endswith("-5-15-487") else ""
        if dex in ("483", "484") and log.parent.parent.name == f"story-{dex}-first-{code}-{rev}":
            variant = "first-"
        if log.parent.parent.name != f"story-{dex}-{variant}{code}-{rev}":
            raise ValueError("Unexpected battle fixture")
        bird = dex in ("144", "145", "146")
        current = int(frame) - (146 - int(dex)) * 5 if bird else frame
    elif gift:
        if "Past target: " not in text:
            return None  # Older probes did not record the post-pickup Seed.
        prompt = one(r"Gift prompt: (static-(\d+)-[1236]-\d+-(\d+)) ([0-9A-F]{8}), TID (\d+) +SID (\d+)")
        scene, rev, dex, live, tid, sid = prompt.groups()
        folder = "story-" + ("" if dex == "175" else dex + "-")
        if egg_pid:
            if not scene.endswith("-6-1-490"):
                raise ValueError("Expected the second Manaphy template")
            folder += "egg-"
        if scene.split("-")[2] == "3" and dex in ("122","133","137"):
            folder += "celadon-"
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

    def recovery(reason):
        # Saved, just before load and just after load, as observed in emulator RAM.
        recovered = event(rf"Restored {reason}: Slot 8 Seed {live} Delay (\d+)/(\d+)/(\d+) RTC ([\d:]+)/([\d:]+)")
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
        for reason in blocked:
            event("Correctly rejected " + reason)
        order.append(prompt.start())
        if release != (bird or dex in ("481", "488")):
            raise ValueError("Wrong result source")
        if release:
            if int(entry[2]) != (0 if bird else 4) or entry_frame != int(bird or code.startswith("CPU") and dex == "488"):
                raise ValueError("Unexpected release advances")
            manual = event(r"Manual release: (\d+(?: \d+){3})")[1]
            restores = {"released": recovery("released")}
        else:
            manual = event(r"Manual opponent: (\d+(?: \d+){29,})")[1]
            restores = {"battle started": recovery("battle started")}
    elif gift:
        if repeat:
            event("Declined first offer")
        event("Correctly rejected previous page")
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
    event(rf"WaitDs left=0 prev=0 waiting=False seed={live} target={target_seed:08X}(?=\nSent A at )")
    previous = r"\d+(?: \d+){29,}" if battle or gift and (code.startswith(("CPU", "IP")) or dex in ("440", "133", "447", "490")) else "-"
    # Reject an extra press even if it used a different Seed or party.
    one(r"Sent A at .*")
    event(rf"Sent A at {live} waiting=False party before={previous}")
    preview = []
    level = 5
    if battle:
        pickup = event(r"Auto release: (\d+(?: \d+){3})")[1] if release else event(r"Auto opponent: (\d+(?: \d+){29,})")[1]
        if pickup != manual:
            raise ValueError("Manual and automatic opponents differ")
        party = list(map(int, pickup.split()))
        platinum = code.startswith("CPU")
        level = {"377": 30, "378": 30, "379": 30, "425": 15 if platinum else 22, "442": 25, "479": 20 if platinum else 15,
                 "480": 50, "482": 50, "483": 70 if platinum else 47, "484": 70 if platinum else 47, "485": 50 if platinum else 70,
                 "486": 1 if platinum else 70, "487": 47 if platinum else 70, "491": 50, "492": 30, "481": 50, "488": 50, "144": 60, "145": 60, "146": 60}[dex]
    elif gift:
        pickup = event(r"Gift pickup: (\d+(?: \d+){29,})")[1]
        if pickup != manual:
            raise ValueError("Manual and automatic pickups differ")
        party = list(map(int, pickup.split()))
        level = 15 if scene.split("-")[2] == "3" else 25 if dex == "137" else 1 if dex in ("490", "175", "440", "447", "179", "194", "218") else 5 if dex == "133" and not code.startswith("CPU") else 20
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
    return code + "/" + scene, dict(
        target_time="2026-01-01 21:00:06" if battle and dex == "479" else "2026-01-02 10:00:06" if battle and dex == "425" else prefix[1] if prefix else "2026-01-01 10:00:06", press_delay=int(native[1]),
        initial_seed=initial, delay=int(delay), input_frame=int(current), target_frame=int(frame),
        seed_at_input=live, pid=pid, party_ivs=party[3], tid=int(tid), sid=int(sid),
        paused_tick=int(end[1]), cancel_retry=not (johto or gift or battle), restores=restores,
        log_sha256=hashlib.sha256(raw).hexdigest(),
        **({"declined_first": True} if repeat else {}),
        **({"party_slot_6": captured} if battle and variant == "chain-" else {}),
        **({("roamer" if release else "opponent"): party[:4], "blocked": blocked} if battle else
           {"overrun_seed": overrun, "overrun_advances": count}),
        **({"preview": [[f"{mon[1]:08X}", mon[3]] for mon in preview], "party_count": 0,
            "input": ["A"], "blocked": ["open menu", "facing away"]} if johto else {}))


def collect_routes(routes):
    for log in sorted(LAB.glob("*/test-profile/*.log"), key=lambda p: ("-first-" in p.parent.parent.name, p.name)):
        try:
            result = parse_route(log)
        except ValueError as exc:
            raise ValueError(f"{log}: {exc}") from exc
        if result:
            key, route = result
            if "-first-" in log.parent.parent.name:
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
                routes[key] = route


def verify_route(dll, version, row, item, image, route):
    johto = version in (3, 4) and row[2] == 0
    template = tuple(row[2:5])
    gift = ((version in (3, 4) and template in ((3, 0, 122), (3, 1, 133), (3, 2, 137), (3, 3, 63), (3, 4, 23) if version == 3 else (3, 5, 27), (3, 6, 147)))
            or (version <= 4 and template in ((6, 0, 490), (6, 1, 490)))
            or (version == 2 and template in ((2, 3, 175), (2, 1, 133), (2, 2, 137)))
            or (version <= 2 and (row[2] == 1 or template == (2, 5, 447)))
            or (version < 2 and template in ((2, 4, 440), (2, 0, 133)))
            or (version in (3, 4) and template in ((2, 7, 133), (2, 10, 175), (2, 11, 179), (2, 12, 194), (2, 13, 218))))
    battle = version <= 2 and template in ((4, int(version == 2), 425), (4, 2 + int(version == 2), 479), (4, 4, 442), (5, 3, 480), (5, 4, 482),
                                         (5, 9 + int(version == 2), 485), (5, 11 + int(version == 2), 486), (5, 13 + int(version == 2), 487))
    battle = battle or (version in (0, 1) and template == (5, 5 + version, 483 + version))
    battle = battle or (version == 2 and template in ((5, 0, 377), (5, 1, 378), (5, 2, 379), (5, 7, 483), (5, 8, 484), (5, 15, 487), (6, 2, 491), (6, 3, 492), (7, 2, 144), (7, 3, 145), (7, 4, 146)))
    battle = battle or (version <= 2 and template in ((7, 0, 481), (7, 1, 488)))
    release = battle and row[2] == 7
    if version == 2 and template == (5, 8, 484) and route.get("party_slot_6") != [483, 3965448345, 70, 212152678]:
        raise ValueError("Missing captured Dialga after re-entry")
    expected_offset = (146 - row[4]) * 5 if release and row[4] in (144, 145, 146) else 0
    if battle and (item["offset"] != expected_offset or route["tid"] != item["tid"] or route["sid"] != item["sid"]):
        raise ValueError("Unexpected battle fixture or offset")
    if version >= 5 or (row[2] != 0 and not gift and not battle) or item["button"] != "A":
        raise ValueError("Unsupported Gen IV route")
    if gift and (route["overrun_advances"] != 4 or item["offset"] != 0
                 or route["tid"] != item["tid"] or route["sid"] != item["sid"]):
        raise ValueError("Unexpected gift fixture, offset or advances")
    # The extra shiny scenarios use different RTC seconds for the same save.
    when = datetime.strptime(route["target_time"], "%Y-%m-%d %H:%M:%S")
    if when.replace(second=6) != datetime(2026, 1, 2 if battle and row[4] == 425 else 1, 21 if battle and row[4] == 479 else 10, 0, 6):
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
    if (initial != ((when.day + when.second) << 24) + (when.hour << 16) + 26 + number(route, "delay", 65535)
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
    required = {"released"} if release else {"battle started"} if battle else {"gift received"} if gift else set(recovery_cases(johto))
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
                    if item["button"] == "A" and offsets.get(key) != item["offset"]:
                        raise ValueError("Observed A offset missing or different in DsField")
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
                        automation = "已核对"
                        retry = "Slot 8 两次读档已核对" if len(route["restores"]) == 2 else "Slot 8 读档已核对"
                        if "repeat_offer" in route:
                            retry = "首次与拒绝后再领均已读回 Slot 8 核对"
                        if "first_pillar" in route:
                            if version not in (0, 1) or (cat, template, dex) != (5, 5 + version, 483 + version):
                                raise ValueError("Unexpected Spear Pillar fixture")
                            verify_route(dll, version, row, item, image, route["first_pillar"])
                            retry = "首次与再次触发均已读回 Slot 8 核对"
                except (KeyError, TypeError, ValueError, OSError, AttributeError) as exc:
                    raise ValueError(f"{key}: {exc}") from exc
            # Neither a manual hit nor a standalone pause tests the full application.
            report.append([
                GAMES[version], code, rev, cat, CATEGORIES[version >= 5][cat],
                template, dex, names[dex - 1], level, key,
                "已核对", image.name if image.is_file() else PENDING,
                offsets.get(key, ""), field,
                item.get("button", ""), item.get("offset", ""), item.get("seed_at_input", ""),
                item.get("pid", ""), ivs, automation, retry,
                item.get("overlook_frame", ""), item.get("confirm_frame", ""), item.get("party_frame", ""),
                *(routes.get(key, {}).get(field, "") for field in (
                    "initial_seed", "delay", "input_frame", "seed_at_input", "target_frame", "pid", "paused_tick",
                    "target_time", "press_delay")),
                auto_ivs,
            ])
        if len(report) == before:
            raise ValueError(f"No PF templates: {code} Rev {rev}")
    if missing := set(scenes) - seen:
        raise ValueError(f"Scenes absent from ROM inventory or PF templates: {sorted(missing)}")
    return report


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--collect-routes", action="store_true")
    args = parser.parse_args()
    scenes = json.loads(SCENES.read_text(encoding="utf-8-sig"), object_pairs_hook=unique_items)
    routes = json.loads(ROUTES.read_text(encoding="utf8"), object_pairs_hook=unique_items) if ROUTES.exists() else {}
    if args.collect_routes:
        collect_routes(routes)
    if routes.keys() - scenes.keys():
        raise ValueError("Route missing its scene")
    runs = list(routes.values()) + [r["repeat_offer"] for r in routes.values() if "repeat_offer" in r]
    first_pillar = [r["first_pillar"] for r in routes.values() if "first_pillar" in r]
    runs.extend(first_pillar)
    if len({route["log_sha256"] for route in runs}) != len(runs):
        raise ValueError("One log cannot verify two routes")
    dll = ct.CDLL(str(ROOT / "dist/pilot_pf3.dll"))
    versions = inventory()
    report = make_report(dll, versions, scenes, default_offsets(), routes)
    if args.collect_routes:
        ROUTES.write_text(json.dumps(dict(sorted(routes.items())), indent=2) + "\n", encoding="utf8")
    REPORT.parent.mkdir(exist_ok=True)
    with REPORT.open("w", encoding="utf-8-sig", newline="") as f:
        writer = csv.writer(f)
        writer.writerow(["游戏", "ROM", "Rev", "分类编号", "分类", "PF 模板", "编号", "宝可梦",
                         "等级", "目标", "生成器（宝可梦和等级）", "等待画面", "A 默认偏移值",
                         "现场核对", "按键", "实测偏移值", "按键前 Seed", "实收 PID",
                         "个体值（HP/攻击/防御/特攻/特防/速度）", "启动到命中暂停", "失败回退与重试",
                         "高台 PID 帧", "确认时 PID 帧", "入队后 PID 帧",
                         "自动确认初始 Seed", "Delay", "按 A 帧数", "按 A 时 Seed", "目标帧", "自动确认核对 PID", "暂停模拟帧",
                         "目标时间", "继续游戏按 A 的 Delay", "自动确认核对个体值（HP/攻击/防御/特攻/特防/速度）"])
        writer.writerows(report)
    generation = {(code, rev): 4 if version < 5 else 5 for version, code, rev in versions}
    for gen in (4, 5, None):
        group = [row for row in report if gen is None or generation[row[1], row[2]] == gen]
        if not group:
            continue
        total = len(group)
        checked = sum(row[9] in scenes for row in group)
        paused = sum(row[9] in routes for row in group)
        label = f"Gen {gen}" if gen else "All"
        print(f"{label}: scenes {checked}/{total} ({checked/total:.2%}), "
              f"routes to pause {paused}/{total} ({paused/total:.2%})")
    print(f"{len(versions)} ROM versions, {len(report)} calculator checks, "
          f"{len(scenes)} verified scene records, {len(routes)} routes to pause, "
          f"{sum(r['cancel_retry'] for r in routes.values())} cancel retries, "
          f"{len(runs)-len(routes)-len(first_pillar)} repeat offers, {len(first_pillar)} first pillar events, "
          f"{sum(len(r['restores']) for r in runs)} checkpoint restores. {REPORT}")


if __name__ == "__main__":
    main()
