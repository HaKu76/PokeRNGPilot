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


def collect_routes(routes):
    """Import only completed runs of NdsStaticRoute. Never read ROM or save contents here."""
    for log in sorted(LAB.glob("*/test-profile/*.log"), key=lambda p: p.name):
        text = log.read_text(encoding="utf-8-sig")
        start = re.match(r"(A[DP]A[EJ]) ([0-9A-F]{8}) Delay (\d+) desired PID ([0-9A-F]{8}) frame 0\n", text)
        prompt = re.search(r"Prompt: (static-\d+-0-\d+-\d+) ([0-9A-F]{8}), TID (\d+) +SID (\d+)", text)
        pickup = re.search(r"Pickup: .*? (\d+) (\d+) 5 (\d+) ", text)
        end = re.search(r"Passed\. Paused at tick (\d+)\s*\Z", text)
        if not (start and prompt and pickup and end):
            continue
        code, seed, delay, pid = start.groups()
        if not all(s in text for s in ("Correctly rejected overworld", "Correctly rejected No cursor",
                                       f"Boot: 已命中 {seed}   Delay {delay} ", f"Sent A at {seed} ")):
            continue
        scene, live, tid, sid = prompt.groups()
        dex, actual, ivs = map(int, pickup.groups())
        if live != seed or int(pid, 16) != actual or not scene.endswith(f"-{dex}"):
            raise ValueError(f"Contradictory hit in {log}")
        key = code + "/" + scene
        retry = "Correctly rejected cancelled choice" in text and "Reopened the same choice after B" in text
        if routes.get(key, {}).get("cancel_retry") and not retry:
            continue
        routes[key] = dict(seed_at_input=seed, delay=int(delay), pid=pid, party_ivs=ivs,
                           tid=int(tid), sid=int(sid), paused_tick=int(end[1]), cancel_retry=retry,
                           log_sha256=hashlib.sha256(log.read_bytes()).hexdigest())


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
            ivs = ""
            field = PENDING
            if key in offsets or image.is_file():
                field = "缺少现场记录"
            automation = retry = PENDING
            if key in scenes:
                try:
                    ivs = verify_scene(dll, version, row, item, image)
                    if item["button"] == "A" and offsets.get(key) != item["offset"]:
                        raise ValueError("Observed A offset missing or different in DsField")
                    field = "已核对"
                    automation = log_reference(item, "automation_log")
                    retry = log_reference(item, "retry_log")
                    if key in routes:
                        route = routes[key]
                        # The lake fixture always requests 2026-01-01 10:00:06.
                        if (not code.startswith(("ADA", "APA")) or cat != 0 or
                                hex_value(route, "seed_at_input", 8) != 0x070A0000 + 26 + number(route, "delay", 65535) or
                                not number(route, "paused_tick", 0xffffffff) or
                                not re.fullmatch("[0-9a-f]{64}", route["log_sha256"])):
                            raise ValueError("Invalid lake route")
                        verify_scene(dll, version, row, {**item, **route}, image)
                        automation = "已核对"
                        if route["cancel_retry"] is True:
                            retry = "按 B 取消后重试已核对"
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
                         "高台 PID 帧", "确认时 PID 帧", "入队后 PID 帧"])
        writer.writerows(report)
    print(f"{len(versions)} ROM versions, {len(report)} calculator checks, "
          f"{len(scenes)} verified scene records, {len(routes)} routes to pause, "
          f"{sum(r['cancel_retry'] for r in routes.values())} cancel retries. {REPORT}")


if __name__ == "__main__":
    main()
