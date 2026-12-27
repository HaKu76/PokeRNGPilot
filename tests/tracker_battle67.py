"""Check the CTR battle reader offline with Citra layouts and public PKHeX fixtures.

Only in-memory test packets are created. The .pk6 samples have no party stats,
so that tail and the temporary battle overlays are synthetic, not RAM captures.
"""
import argparse
import ast
from base64 import b64encode
from itertools import permutations
import operator
import os
from pathlib import Path
import re
from struct import pack, pack_into, unpack_from
import subprocess
import tarfile
from tempfile import TemporaryDirectory


ROOT = Path(__file__).resolve().parents[1]
WORK = ROOT / "work"
GAMES = (("EKJ", "EK2"), ("ECR", "ECL"), ("BND", "BNE"), ("A2A", "A2B"))


def number(node, env):
    """Evaluate address arithmetic only. Never import or run the tracker."""
    if isinstance(node, ast.Constant):
        return node.value
    if isinstance(node, ast.Name):
        return env[node.id]
    op = {ast.Add: operator.add, ast.Sub: operator.sub, ast.Mult: operator.mul}[type(node.op)]
    return op(number(node.left, env), number(node.right, env))


def layouts():
    name = "Citra-Tracker-v2-main/citra-updater.py"
    source = (WORK / name).read_text(encoding="utf-8")
    with tarfile.open(WORK / "citra-src.tgz") as archive:
        assert source == archive.extractfile(name).read().decode("utf-8").replace("\r\n", "\n")
    constants = {}
    for line in re.findall(r"^(?:BLOCK_SIZE|SLOT_\w+|STAT_DATA_\w+) = .*", source, re.M):
        stmt = ast.parse(line).body[0]
        constants[stmt.targets[0].id] = number(stmt.value, constants)
    assert [constants[key] for key in ("SLOT_OFFSET", "SLOT_DATA_SIZE", "STAT_DATA_OFFSET",
                                      "STAT_DATA_SIZE")] == [484, 232, 112, 22]
    branch = ast.parse(source[source.index("def getaddresses"):source.index("def cls()")]).body[0].body[1]
    layouts = []
    while isinstance(branch, ast.If):
        env = {}
        for stmt in branch.body:
            env[stmt.targets[0].id] = number(stmt.value, env)
        layouts.append(env)
        branch = branch.orelse[0]
    assert len(layouts) == 4

    # CitraRNG targets XY 1.5, ORAS 1.4, SM/USUM 1.2. PKMN-NTR's PartyOffset
    # refers to these versions. Its WildOffset is a different copy of the foe.
    managers = WORK / "ref-CitraRNG/CitraRNG"
    lookup = (WORK / "PKMN-NTR-master/PKMN-NTR/Helpers/LookupTable.cs").read_text(encoding="utf-8")
    offsets = lookup.split("public static uint PartyOffset")[1].split("default:")[0]
    patched = [int(value, 16) for value in re.findall(r"return (0x[0-9a-fA-F]+);", offsets)]
    for i, game in enumerate(("xy", "oras", "sm", "usum")):
        manager = (managers / f"manager_{game}.py").read_text(encoding="utf-8")
        assert patched[i] == int(re.search(r"self.partyAddress = (0x[\da-fA-F]+)", manager)[1], 16)
        assert (patched[i] == layouts[i]["partyaddress"]) == (i >= 2)
        layouts[i]["patched"] = patched[i]
    return layouts


def samples():
    # Legal test records from PKHeX. Keep intact party stats where present.
    selected = {6: (35, 87, 97, 276, 295, 350, 665), 7: (230, 251, 267, 106, 213, 466, 700)}
    data = {}
    with tarfile.open(WORK / "pk-src.tgz") as archive:
        for member in archive:
            if member.size != 260 or "/Legal/" not in member.name or not member.name.endswith((".pk6", ".pk7")):
                continue
            gen = int(member.name[-1])
            raw = archive.extractfile(member).read(254)
            species = unpack_from("<H", raw, 8)[0]
            if species not in selected[gen] or gen == 7 and not raw[0xEC]:
                continue
            assert unpack_from("<H", raw, 6)[0] == sum(unpack_from("<112H", raw, 8)) & 65535
            if gen == 6:
                raw = raw[:232] + pack("<IB3x7H", 0, 70, 189, 245, 201, 152, 115, 190, 170)
            data[gen, species] = raw
    return {g: [data[g, mon] for mon in selected[g]] for g in selected}


def slot(raw):
    """Citra read_party: 232 bytes, a gap which must be skipped, then 22 bytes."""
    ec = unpack_from("<I", raw)[0]

    def words(data):
        state = ec
        result = bytearray(data)
        for i in range(0, len(data), 2):
            state = (state * 0x41C64E6D + 0x6073) & 0xFFFFFFFF
            result[i] ^= (state >> 16) & 255
            result[i + 1] ^= state >> 24
        return result

    order = list(permutations(range(4)))[((ec >> 13) & 31) % 24]
    body = b"".join(raw[8 + i * 56:64 + i * 56] for i in order)
    checksum = sum(unpack_from("<112H", body)) & 65535
    return raw[:6] + pack("<H", checksum) + words(body) + bytes([0xA5]) * 112 + words(raw[232:])


def fields(raw):
    # PK6/PK7 and Citra Pokemon.getAtts use the canonical, unshuffled offsets.
    def u16(offset):
        return unpack_from("<H", raw, offset)[0]

    def u32(offset):
        return unpack_from("<I", raw, offset)[0]

    row = [u16(8), u32(0x18), raw[0xEC], u32(0x74) & 0x3FFFFFFF]
    row += [u16(i) for i in (0xF2, 0xF4, 0xF6, 0xFA, 0xFC, 0xF8, 0xF0)] + [raw[0x14]]
    for i in range(4):
        row += [u16(0x5A + 2*i), raw[0x62 + i]]
    row += [u16(10), raw[0x2B], raw[0x1C], *raw[30:33], *raw[34:36], raw[33],
            u32(12), raw[0xA2 if raw[0x93] else 0xCA], u32(16), raw[232], raw[29] >> 3]
    return row


def live(memory, gen, pp, packet, index, invalid=False):
    # Citra-Tracker-v2 reads current HP, level, types and ability relative to
    # the first move's PP. Item, status and stats come from the battle roster.
    raw = bytearray(packet)
    pack_into("<H", raw, 10, 300 + index)
    raw[232] = index % 5 + 1
    row = fields(raw)
    row[2], row[4], row[10] = 50 + index, 363 + index, 287 + index
    skill = (100 if gen == 6 else 200) + index
    memory[pp - (266 if gen == 6 else 496)] = pack("<HH4xBxB", row[4], row[10], skill, row[2])
    before = 2 * (gen + 6)
    battle = bytearray(68 if gen == 6 else 81)
    battle[:2] = bytes((17, 9))
    if gen == 7:
        battle[before + 54] = skill
    stages = [8, 1, 9, 2, 10, 3, 11]
    battle[before - 20:before - 13] = bytes(stages)
    for i in range(4):
        if row[12 + 2*i]:
            current = (0, 3, 7, 1)[i]
            pack_into("<BB", battle, before + i * 14, current, 20)
            if not invalid:
                row[13 + 2*i] = current
    if invalid:
        battle[before] = 21
    else:
        row[32:32] = stages
        row += [17, 9, skill]
    memory[pp - before] = battle
    return raw, row


PROBE = r"""
using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
class Probe {
    static void Main(string[] args) {
        var type = Assembly.LoadFrom(args[0]).GetType("PartyReader", true);
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        var empty = type.GetMethod("Empty", flags);
        var team = type.GetMethod("CtrTeam", flags);
        var opponent = type.GetMethod("CtrOpponent", flags);
        if (team == null) throw new MissingMethodException("Rebuild with CtrTeam");
        string line;
        while ((line = Console.ReadLine()) != null) {
            var parts = line.Split(' ');
            var memory = new Dictionary<int, byte[]>();
            for (int i = 2; i < parts.Length; i += 2)
                memory.Add(int.Parse(parts[i]), parts[i+1] == "!" ? null : Convert.FromBase64String(parts[i+1]));
            Func<int,int,byte[]> read = (address, size) => {
                byte[] body;
                if (!memory.TryGetValue(address, out body))
                    throw new Exception(parts[0] + " unexpected read at " + address.ToString("X"));
                if (body == null) throw new InvalidDataException();
                if (body.Length != size) throw new Exception("Read length at " + address.ToString("X"));
                var packet = new byte[16 + size];
                Buffer.BlockCopy(body, 0, packet, 16, size);
                return packet;
            };
            var rows = (string[])empty.Invoke(null, null);
            var genders = new int[7];
            var constants = new uint[7];
            team.Invoke(null, new object[]{parts[0], read, rows, genders, constants});
            var opts = new object[]{parts[0], read, rows, 255, 0u, false};
            if (parts[1] == "battle") rows[8] = (string)opponent.Invoke(null, opts);
            for (int i = 0; i < 6; i++)
                Console.Write((rows[i+2] == "-" ? "-" : genders[i]+" "+constants[i]+" "+rows[i+2])+"|");
            Console.WriteLine(opts[5]+" "+opts[3]+" "+opts[4]+" "+rows[8]);
        }
    }
}
"""


def identity(raw):
    return [(0, 254, 255)[(raw[29] >> 1) & 3], unpack_from("<I", raw)[0]]


def scenario(game, layout, party, kind="", active=0, variant=""):
    gen = 6 if game[:2] in ("EK", "EC") else 7
    base = layout["partyaddress"]
    memory = {}
    expected = ["-"] * 6
    # Vary both positions. Opposing slot + own count must not stay constant.
    count = (2, 4, 1, 5, 3, 6)[active] if kind else 6 - active
    for i in range(6):
        memory[base + 484*i] = bytes(366)
    if variant in ("patch", "error"):
        if variant == "error":
            # Discard even valid partial rows before reading the new roster.
            memory[base] = slot(party[-1])
            memory[base + 484] = None
        base = layout["patched"]
    for i, raw in enumerate(party[:count]):
        memory[base + 484*i] = slot(raw)
        expected[i] = [*identity(raw), *fields(raw)]
    for i in range(count, 6):
        memory[base + 484*i] = bytes(366)
    foe = [False, 255, 0, "-"]
    if kind:
        pp = layout[kind + "ppadd"]
        gap = layout["mongap"]
        for mode in ("wild", "trainer"):
            memory[layout[mode + "ppadd"]] = bytes([5])
            memory[layout["battle" + mode + "oppadd"]] = bytes(366)
        # Reverse the party to make binding by slot instead of identity fail.
        for i in range(count):
            j = count - i - 1
            raw, row = live(memory, gen, pp + gap*i, party[j], i)
            memory[layout["battle" + kind + "partyadd"] + 484*i] = slot(raw)
            expected[j] = [*identity(raw), *row]
        enemy = layout["battle" + kind + "oppadd"]
        for i in range(active):
            memory[enemy + 484*i] = slot(party[i])
        # Gen VI starts foes after our party. Gen VII reserves two full teams.
        index = active + (count if gen == 6 else 12)
        raw, row = live(memory, gen, pp + gap*index, party[-1], index, variant == "invalid-pp")
        memory[enemy + 484*active] = slot(raw)
        if active < 5:
            memory[enemy + 484*(active + 1)] = bytes(366)
        memory[layout["curoppadd"]] = pack("<H", row[0])
        foe = [kind == "wild" and variant != "invalid-pp", *identity(raw), *row]
    label = f"{game} {kind or 'team'} slot {active + 1} {variant}"
    command = game + (" battle" if kind else " team")
    for addr, data in memory.items():
        command += f" {addr} " + ("!" if data is None else b64encode(data).decode("ascii"))
    return label, command, [" ".join(map(str, row)) for row in [*expected, foe]]


def cases():
    parties = samples()
    for i, layout in enumerate(layouts()):
        party = parties[6 if i < 2 else 7]
        for game in GAMES[i]:
            yield scenario(game, layout, party)
            if i < 2:
                for variant in ("patch", "error"):
                    yield scenario(game, layout, party, active=2, variant=variant)
            for kind in ("wild", "trainer"):
                for active in range(6):
                    yield scenario(game, layout, party, kind, active)
            yield scenario(game, layout, party, "wild", variant="invalid-pp")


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
        if expected != line.split("|"):
            for i, (want, got) in enumerate(zip(expected, line.split("|"))):
                if want != got:
                    raise AssertionError(f"{label}, member {i}: expected {want}, got {got}")
            raise AssertionError(label)
    print(f"CTR battle OK: {len(tests)} cases, 8 games, 6 slots per wild/trainer roster, 14 PKHeX samples.")


if __name__ == "__main__":
    main()
