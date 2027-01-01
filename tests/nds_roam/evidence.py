"""Replay Route 7 observations without loading a save or running melonDS."""
import ctypes as ct
import hashlib
import json
import re
import struct

from nds_static import ROOT
from nds_haku import bw_haku


SAVE = ROOT / "dist/saves/NDS/POKEMON_W_IRAJ01_00.sav"
SAVE_HASH = "ae730c27006e83c50f1e4637a772789b2177ec28bd1bc5598a8aa3443ddd354c"
DEX = {"IR" + group + lang: 641 if group == "B" else 642 for group in "BA" for lang in "JODFIS"}


def require(ok, reason):
    if not ok:
        raise ValueError(reason)


def battery(path=SAVE):
    data = path.read_bytes()
    require(hashlib.sha256(data).hexdigest() == SAVE_HASH, "Expected the known Route 7 save")
    return bw_haku(data)


def match_record(lib, code, start, state):
    raw = bytes.fromhex(state["raw"].replace("-", ""))
    route, nature, iv, pid, species, hp, level, status, active = struct.unpack_from("<HBxIIHHBBB", raw)
    require(state["event"] == 3 and state["spot"] == 337 and species == DEX[code] and active == 1
            and level == 40 and hp == 50 + (158 + (iv & 31)) * 40 // 100 and not status,
            "Unexpected generation state")
    require(route == 65535 or state["roam"] == [f"roam {species} {route} 337 40 {hp} 0 {nature} {pid} {iv}"],
            "PartyReader rejected an assigned route")
    require(start["initial"] == state["initial"] and start["trainer"] == state["trainer"], "Session changed")
    initial = int(start["initial"], 16)
    size = 8192
    u32 = ct.c_uint32
    q = (u32 * 47)()
    q[0], q[2], q[3] = (5, 6, 0) if code.startswith("IRB") else (6, 6, 1)
    q[4], q[42] = initial & 0xffffffff, initial >> 32
    q[6], q[7], q[41] = size, start["trainer"], 1
    q[20:26] = [31] * 6
    out = (u32 * (11 * size))()
    count = lib.dsGenerate(q, len(q), out, size)
    hits = [out[i] for i in range(0, 11 * count, 11) if (out[i+1], out[i+10], out[i+5]) == (pid, nature, iv)]
    require(len(hits) == 1, "Missing or ambiguous PID/nature/IV match")
    result = dict(species=species, route=route, pid=f"{pid:08X}", nature=nature, frame=hits[0],
                  ivs=[(iv >> (i * 5)) & 31 for i in range(6)])
    return result, out[0]


def advance(initial, count):
    require(0 <= count <= 10000, "Unexpected PID frame")
    seed = int(initial, 16)
    for _ in range(count):
        seed = (seed * 0x5D588B656C078965 + 0x269EC3) & 0xffffffffffffffff
    return f"{seed:016X}"


def party_word(ivs):
    return sum(ivs[j] << (5*i) for i,j in enumerate((0,1,2,5,3,4)))


def replay(lib, code, observation):
    start, end, trace = (observation[k] for k in ("door", "caught", "trace"))
    initial, trainer = start["initial"], start["trainer"]
    require(start["spot"] == 344 and start["event"] == 2 and start["roam"] == ["roam 0"]
            and start["slot"] == end["slot"] and start["team"] == end["team"]
            and start["other"] == end["other"] and bytes.fromhex(start["raw"].replace("-", "")) == bytes(20),
            "Wrong door or active slot")
    for state in (start, end):
        require(state["seed"] == advance(initial, state["frame"]), "Unexpected live Seed")
    match, basis = match_record(lib, code, start, end)
    frame, pid, nature = (match[k] for k in ("frame", "pid", "nature"))
    ivs = match["ivs"]
    iv = sum(v << (5*i) for i,v in enumerate(ivs))
    # The roamer slot uses PF order, unlike the party word in nds-scenes.
    party = party_word(ivs)
    split = f"PASS restored {start['seed']} measured={frame}"
    require(trace.count(split) == 1 and trace[0].startswith(f"seed={initial} ")
            and trace[-1] == "PASS matched and paused", "Missing rollback or hit")
    tick = int(re.fullmatch(r"paused tick=(\d+)", trace[-2])[1])
    require(tick > 0, "Missing pause")
    first, second = trace[1:trace.index(split)], trace[trace.index(split)+1:-2]
    press = None
    for attempt, hit in ((first, False), (second, True)):
        goal = int(re.match(r"start goal=(\d+) ", attempt[0])[1])
        require((goal == frame) == hit, "Expected one miss and a successful retry")
        phases = [int(line[6]) for line in attempt if line.startswith("scene=")]
        require(phases == ([1,3] if code.endswith("I") else [1,2,3]), "Wrong dialogue sequence")
        inputs = [line.split() for line in attempt if line.startswith("input ")]
        require(len(inputs) == 1, "Ambiguous final A")
        current = int(inputs[0][1])
        require(start["frame"] < current <= frame <= end["frame"] and current >= basis
                and inputs[0][2] == advance(initial, current) and press in (None, current),
                "Unexpected final A")
        press = current
        require(attempt[-2] == f"wait=0 A={press} now={end['frame']} got={frame} PID={pid} "
                f"nature={nature} IV={iv:08X} target={goal}", "Generation did not repeat")
        expected = f"end goal={goal} map=337 event=3 PID={pid} status=PID" if hit else (
            f"end goal={goal} map=344 event=2 PID=00000000 status=未命中")
        require(attempt[-1].startswith(expected), "Unexpected result or map")
    guide = ROOT / "assets/guides" / code
    phases = ["door", "cry", "final"] + ([] if code.endswith("I") else ["penultimate"])
    hashes = {p:hashlib.sha256((guide/f"roam-{p}.png").read_bytes()).hexdigest() for p in phases}
    scene = dict(button="A", offset=frame-press, tid=trainer & 65535, sid=trainer >> 16,
                 initial_seed=initial, seed_at_input=advance(initial,press), pid_advances=press-basis,
                 iv_frame=0, memory_link=0, shiny_charm=0, confirm_frame=press, pid=pid,
                 party_ivs=party, level=40, screenshot_sha256=hashes["door"])
    route = dict(scene, input_frame=press, target_frame=frame, paused_tick=tick,
                 cancel_retry=False, restores={"door":start["seed"]}, observation=observation,
                 dialogue_sha256=hashes, log_sha256=hashlib.sha256(("\n".join(trace)+"\n").encode()).hexdigest())
    return scene, route


def collect(lib, folders, routes, scenes):
    from nds_bw_route import load, match
    seen = set()
    for path in folders:
        def read(name):
            return json.loads((path/f"{name}.json").read_text("utf8"))
        ready = read("ready")
        code = ready["code"]
        require(code in DEX and code not in seen and ready["phase"] == "door" and not ready["running"]
                and path.name.startswith("evidence-"+code+"-"), "Duplicate or unrelated run")
        seen.add(code)
        require(match(load(path/"door.png"),load(ROOT/"assets/guides"/code/"roam-door.png"),
                      (59,19,178,107),12), "Wrong starting room")
        trace = (path/"driver.log").read_text("utf-8-sig").splitlines()
        raw = dict(door=read("door"), caught=read("caught"), trace=trace)
        require(read("verified") == match_record(lib,code,raw["door"],raw["caught"])[0], "Result mismatch")
        dex = DEX[code]
        key = f"{code}/static-0-6-{dex-641}-{dex}"
        scene, route = replay(lib, code, raw)
        if (path/"expected.plan").exists():
            selection=(path/"boot.txt").read_text("utf-8-sig").splitlines()[-1]
            hardware=(path/"test.boot").read_text().splitlines()
            plan=(path/"expected.plan").read_text().splitlines()
            require(plan==[hardware[1],hardware[2],str(route["pid_advances"]+route["offset"]),
                           str(route["party_ivs"]),route["pid"],"6",str(dex),
                           str(route["tid"] | route["sid"]<<16),key.split("/")[1],"0","0"],
                    "Roamer differs from preselected target")
            route["launch"]=dict(selection=selection,hardware=hardware)
            if "door_ticks" in ready:
                from PIL import Image
                ticks=ready["door_ticks"]
                with Image.open(path/"entry.png") as entry:
                    require(type(ticks) is int and 300<=ticks<=1200 and entry.size==(256,192)
                            and match(entry.convert("RGB"),load(path/"door.png"),(59,19,178,107),12),
                            "Door changed between controlled entry and handoff")
                route["launch"]["door_ticks"]=ticks
        scenes[key], routes[key] = scene, route
