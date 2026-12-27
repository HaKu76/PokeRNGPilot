"""Offline CTR record checks against PKHeX source and its public SM test data.

Requires PKHeX-master, pk-src.tgz, Citra-Tracker-v2-main and PKMN-NTR-master
under work/. Only relevant slices of SM Project 802.main are read. No emulator,
network service, game or local save is needed.
"""
import argparse
from base64 import b64encode
import os
from pathlib import Path
import re
from struct import pack, unpack, unpack_from
import subprocess
import tarfile
from tempfile import TemporaryDirectory


ROOT = Path(__file__).resolve().parents[1]
GAMES = (("EKJ", "EK2"), ("ECR", "ECL"), ("BND", "BNE"), ("A2A", "A2B"))
# Existing wire order for the overview and first three detail pages.
CORE = {
    6: [1, 0, 4, 5, 6, 7, 9, 10, 8, 11, 25, 27, 12, 13, 14, 15, 16, 17, 18, 19,
        20, 21, 22, 23, 24, 26, 28, 29, 30, 31, 34, 35, 32, 33, 59, 60, 61, 62],
    7: [1, 0, 3, 4, 5, 6, 8, 9, 7, 10, 19, 20, 11, 12, 13, 14, 15, 16, 17,
        21, 22, 23, 29, 27, 28, 24, 33, 34, 35, 25, 26, 30, 31, 32, 36, 37, 38],
}
UNAVAILABLE = (
    set(range(79, 91)) | set(range(168, 200)),
    set(range(37, 59)) | {72, 73, 75, 76, 77} | set(range(123, 146)) | set(range(156, 167)),
    set(range(70, 100)) | set(range(188, 200)),
    set(),
)

# Invoke only the two static readers. Dictionary lookups check the address and
# length of every read, and supply a dummy 16-byte transport header.
PROBE = r"""
using System;
using System.Collections.Generic;
using System.Reflection;
class Probe {
    static void Main(string[] args) {
        var type = Assembly.LoadFrom(args[0]).GetType("PartyReader", true);
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        var limit = type.GetMethod("CtrRecordLimit", flags);
        var summary = type.GetMethod("CtrSummary", flags);
        if (limit == null || summary == null) throw new MissingMethodException("Rebuild PokeRNGPilot");
        string line;
        while ((line = Console.ReadLine()) != null) {
            string[] parts = line.Split(' ');
            if (parts.Length == 1) {
                var limits = new List<uint>();
                for (int i = -1; i <= 200; i++)
                    limits.Add((uint)limit.Invoke(null, new object[]{parts[0], i}));
                Console.WriteLine(String.Join(" ", limits));
                continue;
            }
            var memory = new Dictionary<int, byte[]>();
            for (int i = 1; i < parts.Length; i += 2)
                memory.Add(int.Parse(parts[i]), Convert.FromBase64String(parts[i + 1]));
            Func<int,int,byte[]> read = (address, size) => {
                var payload = memory[address];
                if (payload.Length != size) throw new Exception("Incorrect length at " + address.ToString("X"));
                var packet = new byte[size + 16];
                Buffer.BlockCopy(payload, 0, packet, 16, size);
                return packet;
            };
            string[] rows = new string[10];
            var stats = summary.Invoke(null, new object[]{parts[0], rows, read});
            Console.WriteLine(rows[1] + " " + rows[9] + " " + stats);
        }
    }
}
"""


def reference():
    path = ROOT / "work/PKHeX-master/PKHeX.Core/Saves/Substructures"
    records = (path / "Records.cs").read_text(encoding="utf-8")
    blocks = (path / "Gen6/RecordBlock6.cs").read_text(encoding="utf-8")

    def array(source, name):
        values = re.search(name + r"\s*=>\s*\[([^\]]+)\]", source)[1]
        return [int(n) for n in re.findall(r"\d[\d_]*", values)]

    maximum = array(records, "MaxByType")
    limits = []
    for version in ("XY", "AO", "SM", "USUM"):
        types = array(blocks, "MaxType_" + version)
        assert len(types) == 200, version
        limits.append([maximum[t] for t in types])

    order = {}
    for gen in (6, 7):
        entries = records.split(f"RecordList_{gen} = new()")[1].split("};")[0]
        known = [int(k) for k, v in re.findall(r'\{(\d+),\s*"([^"]+)"', entries) if "?" not in v]
        # Poké Miles (63) is already emitted with the wallet on Gen VI.
        extra = [i for i in known if i not in CORE[gen] and not (gen == 6 and i == 63)]
        assert len(extra) == (133 if gen == 6 else 132)
        order[gen] = CORE[gen] + extra
    return limits, order


def locations():
    ntr = (ROOT / "work/PKMN-NTR-master/PKMN-NTR/Helpers/LookupTable.cs").read_text(encoding="utf-8")
    tracker = (ROOT / "work/Citra-Tracker-v2-main/citra-updater.py").read_text(encoding="utf-8")
    badges = [int(v, 16) for v in re.findall(r"badgeaddress\s*=\s*(0x\w+)", tracker)]
    assert len(badges) == 2

    def address(name):
        switch = ntr.split("public static uint " + name, 1)[1].split("default:", 1)[0]
        return [int(v, 16) for v in re.findall(r"return (0x\w+);", switch)]

    bags = ROOT / "work/PKHeX-master/PKHeX.Core/Items/Bags"
    pockets = []
    for start, game in zip(address("ItemsOffset"), ("6XY", "6AO", "7SM", "7USUM"), strict=True):
        source = (bags / f"PlayerBag{game}.cs").read_text(encoding="utf-8")
        def pocket(name):
            pos, count = re.search(r"new\((0x\w+), (\d+), .*?, " + name + r"\)", source).groups()
            return int(pos, 16), 64 if game.startswith("6") else int(count)
        meds, n = pocket("Medicine")
        berries, m = pocket("Berries")
        assert meds + 4 * n == berries
        pockets.append((start + meds, 4 * (n + m)))
    return badges, pockets, address("TrainerMoneyOffset"), address("TrainerBPOffset")


def sample():
    # SaveBlockAccessor7SM blocks 0 (MyItem), 9 (Misc7), 16, 21 (JoinFesta7), 28.
    with tarfile.open(ROOT / "work/pk-src.tgz") as archive:
        with archive.extractfile("PKHeX-master/Tests/PKHeX.Core.Tests/TestData/SM Project 802.main") as file:
            def get(offset, length):
                file.seek(offset)
                return file.read(length)

            bag = get(0xB48, 136 * 4)
            wallet = get(0x4004, 0x11C)
            clock = get(0x40C00, 4)
            fc = get(0x50800 + 0x508, 8)
            block = get(0x69C00, 600)
    values = list(unpack("<100I100H", block))
    assert unpack("<II", fc) == (0, 0) and values[38] == 0
    assert [values[i] for i in (0, 1, 3, 4, 5, 6)] == [110955, 43, 337, 196, 140, 38]
    assert (unpack_from("<I", wallet, 4)[0] >> 4) & 0x7FFF == 0x3F
    return wallet, clock, fc, values, bag


def cases():
    limits, order = reference()
    badges, pockets, wallets, points = locations()
    for g, names in enumerate(GAMES):
        for game in names:
            yield game + " limits (-1..200)", game, [0, *limits[g], 0]

    def check(game, label, wallet, clock, reward, values, shift=0, keep=None, bag=None, supplies=()):
        g = next(i for i, names in enumerate(GAMES) if game in names)
        gen = 6 if g < 2 else 7
        assert len(wallet) == points[g] - wallets[g] + 4
        pocket, length = pockets[g]
        memory = {
            (0x8C79C3C, 0x8C81340, 0x330D67D0, 0x33012818)[g]: pack("<I", 0x01020304),
            (0x8CE2814, 0x8CFBD88, 0x34197648, 0x33F8127C)[g]: clock,
            wallets[g]: wallet,
            pocket: bag if bag is not None else bytes(length),
        }
        address = (0x8C82BA0, 0x8C8B36C, 0x33124D58, 0x33061168)[g]
        memory[address] = reward
        raw = pack("<100I100H", *values)
        if gen == 6:
            memory[badges[g]] = pack("<H", 0xFFA5)
            mask = 0xA5
            memory[address - 63 * 4] = raw
            bp = unpack_from("<H", wallet, len(wallet) - 4)[0]
        else:
            mask = (unpack_from("<I", wallet, 4)[0] >> 4) & 0x7FFF
            memory[address - 0x508 + 0x18D74] = bytes(shift) + raw + bytes(168 - shift)
            bp = unpack_from("<I", wallet, 0x118)[0]
        h, m, s = unpack("<HBB", clock)
        expected = [0x01020304, -1, mask, len(supplies), *(v for row in supplies for v in row),
                    "stats", h * 3600 + m * 60 + s,
                    unpack_from("<I", wallet)[0], bp, *unpack("<I" if gen == 6 else "<II", reward)]
        expected += [0 if i in UNAVAILABLE[g] else values[i] for i in order[gen][:keep]]
        command = game + "".join(f" {addr} {b64encode(data).decode('ascii')}" for addr, data in memory.items())
        return game + " " + label, command, expected

    wallet, clock, fc, original, bag = sample()
    supplies = [(17,9,20),(22,3,0),(18,2,0),(852,4,0),(591,1,0),(26,7,60),(38,2,0),
                (19,3,0),(54,1,0),(36,3,0),(39,1,0),(24,4,-8),(504,1,0),(40,2,0),
                (27,2,0),(23,16,-8),(30,1,30),(21,2,0),(41,2,0),(25,16,120),(35,1,120),
                (155,4,10),(151,3,0),(150,3,0),(156,1,0),(153,1,0),(149,1,0),
                (158,2,-2),(154,1,0),(157,1,0)]
    for shift in (0, 84, 168):
        yield check("BND", f"SM Project 802 +{shift}", wallet, clock, fc, original, shift,
                    bag=bag, supplies=supplies)
    duplicate = [0] * 200
    duplicate[:7] = duplicate[21:28] = original[:7]
    yield check("BND", "two zero-spend alignments", wallet, clock, fc, duplicate, keep=0)
    yield check("BNE", "unspent nonzero FC", wallet, clock, pack("<II", 12, 12), original)
    for key, value in ((3, 335), (6, 4), (1, 0), (126, 1000)):
        bad = original.copy()
        bad[key] = value
        yield check("BND", f"weak anchor, invalid {key}", wallet, clock, fc, bad, keep=0)

    # Nonzero, distinguishable counters exercise columns left blank in SM.
    for g, names in enumerate(GAMES):
        values = [min(101 + i, maximum) for i, maximum in enumerate(limits[g])]
        if g < 2:
            cash = pack("<I", 123) + bytes((0x34, 0x28)[g] - 4) + pack("<HH", 99, 0xFFFF)
            reward = pack("<I", values[63])
            yield check(names[0], "stale anchor", cash, clock, pack("<I", 1), values, keep=0)
        else:
            cash = pack("<II", 123, 0xFFF8000F | (0x6421 << 4)) + bytes(0x110) + pack("<I", 99)
            values[3], values[6], values[12], values[15] = 400, 110, 300, 500
            reward = pack("<II", 44, 44 + values[38])
            ambiguous = values.copy()
            ambiguous[39] = values[38]
            yield check(names[0], "ambiguous FC", cash, clock, reward, ambiguous, keep=0)
        for game in names:
            yield check(game, "all columns", cash, clock, reward, values, shift=84)
            items = [(35,2,200 if g < 2 else 120),(504,4,20 if g < 2 else 0),
                     (708,1,0),(709,2,0),(158,999,-2)]
            bag = bytearray(pockets[g][1])
            for i, (item, count, _) in enumerate(items):
                slot = -4 if item == 158 else i * 4
                entry = item | (count << 16) if g < 2 else item | (count << 10) | 0xfff00000
                bag[slot:slot+4 if slot >= 0 else None] = pack("<I", entry)
            yield check(game, "medicine and last berry", cash, clock, reward, values,
                        bag=bag, supplies=items)
        key = 121 if g < 2 else 126
        values[key] = limits[g][key] + 1
        yield check(names[0], "extra out of range", cash, clock, reward, values, keep=38 if g < 2 else 37)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--assembly", type=Path, default=ROOT / "build/Nds/PokeRNGPilot.exe")
    args = parser.parse_args()
    tests = list(cases())
    compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    with TemporaryDirectory() as temp:
        (Path(temp) / "Probe.cs").write_text(PROBE, encoding="ascii")
        subprocess.run([compiler, "/nologo", "Probe.cs"], cwd=temp, check=True)
        lines = subprocess.check_output([Path(temp) / "Probe.exe", args.assembly.resolve()],
                                        input="".join(cmd + "\n" for _, cmd, _ in tests),
                                        text=True, cwd=temp).splitlines()
    assert len(lines) == len(tests)
    for (label, _, expected), line in zip(tests, lines):
        actual = line.split()
        assert len(actual) == len(expected), f"{label}: {len(actual)} fields, expected {len(expected)}"
        for i, value in enumerate(expected):
            if actual[i] != str(value):
                raise AssertionError(f"{label} field {i}: {actual[i]}, expected {value}")
    print(f"CTR records OK: 4 x 200 PKHeX limits across 8 games, {len(tests)-8} summaries, "
          "SM Project 802 FC 0/0 at +0/+84/+168.")


if __name__ == "__main__":
    main()
