"""Measure B2/W2 startup parameters on an isolated, hidden copy of the overlook save."""
from nds_lab_storage import lab_runtime
import argparse
import ctypes as ct
import hashlib
import json
import tempfile
import time
from datetime import datetime
from pathlib import Path

from nds_bw_route import Game, LAB, ROOT, require, stage
from nds_bw2_route import CODES, BATTERY, rom_for


def profile(code):
    battery = (LAB/"IREJ-run/HAKU-before-Bianca.bak").read_bytes()
    require(hashlib.sha256(battery).hexdigest()==BATTERY, "Wrong starter save")
    with tempfile.TemporaryDirectory(prefix="bw2-profile-",dir=LAB) as tmp:
        directory = Path(tmp)
        stage(directory,rom_for(code,int(code.endswith("J"))),battery,code,jit=True)
        game = Game(directory,code,50)
        try:
            game.connect()
            boot = directory/"test.boot"
            for _ in range(400):
                if boot.is_file():
                    break
                require(game.process.poll() is None, "Unexpected exit")
                time.sleep(.05)
            mac, timer, hw = boot.read_text().splitlines()
            require(mac=="0009bf112233" and 0<int(timer)<65536 and int(hw)>0,"Invalid boot parameters")
            require((directory/f"{code}.sav").read_bytes()==battery,"Battery changed")
            print(code, mac, timer, hw, flush=True)
            path=LAB/"bw2-profiles"/(code+".json")
            path.parent.mkdir(exist_ok=True)
            path.write_text(json.dumps([mac,int(timer),int(hw)]))
        finally:
            game.close()


def plan(directory, code, category, slot, dex, *, day="2026-01-01", item=None, hardware=None):
    sequel=code in CODES
    require(sequel or (code[:3] in ('IRA','IRB') and hardware is not None),'Missing BW profile')
    rev = int(sequel and code.endswith("J"))
    scene = f"static-{rev}-{category}-{slot}-{dex}"
    if item is None:
        item = json.loads((ROOT/"tests/nds-routes.json").read_text("utf8"))[code+"/"+scene]
    mac, timer, hw = hardware or json.loads((LAB/"bw2-profiles"/(code+".json")).read_text())
    timer,hw=int(timer),int(hw)
    require(mac=="0009bf112233" and 0<=item["iv_frame"]<32,"Unmatched hardware or IV frame")
    dll=ct.CDLL(str(lab_runtime() / "pilot_pf3.dll"))
    seeds=(ct.c_uint64*60)()
    julian=2451545+(datetime.fromisoformat(day)-datetime(2000,1,1)).days
    version=7+int(code[2]=="D") if sequel else 5+int(code[2]=="A")
    n=dll.dsBootKeys(0,version,"OFDIJKS".index(code[3]),
                     ct.c_uint64(int(mac,16)),timer,hw,julian,35940,60,seeds)
    seed=int(item["initial_seed"],16)
    require(n==60 and seed in seeds, f"Measured profile does not reproduce {code}/{scene}")
    second=list(seeds).index(seed)
    (directory/"expected.seed").write_text(item["initial_seed"])
    (directory/"expected.slot").write_text(str(slot))
    (directory/"expected.clock").write_text(f"{day}T09:59:{second:02}")
    (directory/"expected.plan").write_text("\n".join(map(str,(
        timer,hw,item["pid_advances"],item["party_ivs"],item["pid"],category,dex,
        item["tid"] | (item["sid"]<<16),scene,item["iv_frame"],item["shiny_charm"]))))
    return item


if __name__=="__main__":
    parser=argparse.ArgumentParser()
    parser.add_argument("codes",choices=CODES,nargs="+")
    for cartridge in parser.parse_args().codes:
        profile(cartridge)
