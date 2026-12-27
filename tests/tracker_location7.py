"""Compare Gen VII field IDs against the game's own two map lookup functions.

Use installed application content only, never a save or an emulator process.
The two isolated ARM routines run in Unicorn with a synthetic field manager,
the original unmodified zone table, and no system calls or game boot.
"""
from argparse import ArgumentParser
from base64 import b64encode
import os
import subprocess
from tempfile import TemporaryDirectory
from pathlib import Path
from struct import iter_unpack, pack, unpack_from
import sys

from unicorn import Uc, UC_ARCH_ARM, UC_MODE_ARM
from unicorn.arm_const import UC_ARM_REG_LR, UC_ARM_REG_PC, UC_ARM_REG_R0, UC_ARM_REG_R1, UC_ARM_REG_SP

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools"))
from tracker_ctr_rom import SDMC, games, files, read, garc, lz11

CODE = 0x100000
# (PlayerGetZoneID, globals) for base and updated applications respectively.
REVISIONS = {
    False: ((0x3760FC, 0x63E290), (0x377138, 0x640290)),
    True: ((0x37FA38, 0x66F3DC), (0x380A98, 0x6713DC)),
}
FIELD = 0x33005000
CONTEXT, PLAYER, LOADER = 0x33001000, 0x33002000, 0x33003000
TABLE, CALL, STACK, END = 0x33010000, 0x33004000, 0x33030000, 0x700000


def executable(stream):
    stream.seek(0)
    header = stream.read(0x400)
    assert header[0x100:0x104] == b"NCCH" and header[0x18F] & 4
    assert not header[0x20D] & 1 and unpack_from("<I", header, 0x210)[0] == CODE
    pos, pages = unpack_from("<II", header, 0x1A0)
    stream.seek(pos * 512)
    name, off, size = unpack_from("<8sII", stream.read(16))
    assert name.rstrip(b"\0") == b".code" and off + size + 512 <= pages * 512
    stream.seek(pos * 512 + off + 512)
    binary = stream.read(size)
    assert len(binary) == size and CODE + size <= END
    return binary


def entry(binary, name):
    """Match a command name and its unaligned (name, function) table entry."""
    needle = name.encode("ascii") + b"\0"
    assert binary.count(needle) == 1, name
    pointer = pack("<I", CODE + binary.index(needle))
    candidates = []
    start = 0
    while (at := binary.find(pointer, start)) >= 0:
        start = at + 1
        fn = unpack_from("<I", binary, at + 4)[0]
        if CODE <= fn < CODE + len(binary) - 4 and fn % 4 == 0:
            if unpack_from("<I", binary, fn - CODE)[0] == 0xE92D4010:
                candidates.append(fn)
    assert len(candidates) == 1, (name, candidates)
    return candidates[0]


def zone_table(stream, index, ultra):
    # ZoneDataLoader holds the unpacked file, not the adjacent event archive.
    raw = lz11(next(garc(read(stream, index, "a/0/7/7"))))
    rows = list(iter_unpack("<42H", raw))
    assert len(rows) == (380 if ultra else 295)
    assert len({row[14] for row in rows}) == (106 if ultra else 88)
    assert all(6 <= row[14] <= (232 if ultra else 192) for row in rows)
    assert rows[0][14] == 6  # Zone zero is valid, on Route 1.
    return raw, rows


def replay(binary, ultra, update, table, rows):
    # The retail command name really does say "Form" here.
    get_zone = entry(binary, "PlayerGetZoneID")
    get_place = entry(binary, "GetPlaceNameIDFormZoneID")
    routine, global_pointer = REVISIONS[ultra][update]
    assert get_zone == routine
    flag, secondary = (0x124, 0x15CA) if ultra else (0x108, 0x141A)
    assert unpack_from("<III", binary, get_zone - CODE + 8) == (
        0xE590001C, 0xE5900024, 0xE5901000 + flag)
    arm = Uc(UC_ARCH_ARM, UC_MODE_ARM)
    arm.mem_map(CODE, END - CODE)
    arm.mem_write(CODE, binary)
    # All pointers here refer to scratch allocations. Fill only the fields
    # used by the proposed reader; incorrect offsets cannot pass by accident.
    arm.mem_map(0x33000000, 0x30000)
    arm.mem_write(global_pointer, pack("<I", CONTEXT))
    arm.mem_write(CONTEXT + 0x1C, pack("<I", PLAYER))
    arm.mem_write(PLAYER + 0x24, pack("<I", FIELD))
    arm.mem_write(FIELD + 0x54, pack("<I", LOADER))
    arm.mem_write(LOADER + 0x14, pack("<II", TABLE, len(table)))
    arm.mem_write(TABLE, table)

    def run(fn):
        arm.reg_write(UC_ARM_REG_R0, 0)
        arm.reg_write(UC_ARM_REG_R1, CALL)
        arm.reg_write(UC_ARM_REG_SP, STACK)
        arm.reg_write(UC_ARM_REG_LR, END)
        arm.emu_start(fn, END, count=160)
        assert arm.reg_read(UC_ARM_REG_PC) == END and arm.reg_read(UC_ARM_REG_SP) == STACK
        return arm.reg_read(UC_ARM_REG_R0)

    for zone_id, row in enumerate(rows):
        arm.mem_write(CALL + 0xC, pack("<I", zone_id))
        assert run(get_place) == row[14], zone_id
        for mode in (0, 1):
            arm.mem_write(FIELD + flag, pack("<I", mode))
            arm.mem_write(FIELD + 0x62, pack("<H", 0xFFFF if mode else zone_id))
            arm.mem_write(FIELD + secondary, pack("<H", zone_id if mode else 0xFFFF))
            assert run(get_zone) == zone_id, (zone_id, mode)
    return len(rows)


# Feed the reader the same raw .code signatures and place IDs used above.
# Only manager pointers, field state and invalid/transition cases are synthetic.
PROBE = r"""
using System;
using System.IO;
using System.Net.Sockets;
using System.Reflection;
class Probe {
    const int Heap = 0x33000000;
    static void Main(string[] args) {
        var type = Assembly.LoadFrom(args[0]).GetType("PartyReader", true);
        var method = type.GetMethod("CtrMap7", BindingFlags.Static | BindingFlags.NonPublic);
        var current = (Func<string, Func<int,int,byte[]>, int>)Delegate.CreateDelegate(
            typeof(Func<string, Func<int,int,byte[]>, int>), method);
        int passed = 0;
        string line;
        while ((line = Console.ReadLine()) != null) {
            var parts = line.Split();
            string code = parts[0];
            int command = int.Parse(parts[1]), literal = int.Parse(parts[2]), root = int.Parse(parts[3]);
            byte[] signature = Convert.FromBase64String(parts[4]);
            byte[] names = Convert.FromBase64String(parts[5]);
            bool ultra = code.StartsWith("A2");
            int flag = ultra ? 0x124 : 0x108, secondary = ultra ? 0x15ca : 0x141a;
            var ram = new byte[0x30000];
            Action<int,int> write = (at, x) => BitConverter.GetBytes(x).CopyTo(ram, at);
            write(0x101c, Heap+0x2000);
            write(0x2024, Heap+0x5000);
            write(0x5054, Heap+0x3000);
            write(0x3014, Heap+0x10000);
            write(0x3018, names.Length * 84);
            for (int i=0;i<names.Length;i++) ram[0x10000+i*84+28]=names[i];
            int roots = 0;
            string problem = "";
            Func<int,int,byte[]> read = (at,n) => {
                if (problem=="null") return null;
                if (problem=="socket") throw new SocketException();
                if (problem=="broken") throw new InvalidDataException();
                if (problem=="short") return new byte[n+15];
                var data = new byte[n+16];
                if (at==root) {
                    roots++;
                    int ctx = problem=="pointer" ? 0x70000000 : problem=="unaligned" ? Heap+1 : Heap+0x1000;
                    BitConverter.GetBytes(ctx).CopyTo(data,16);
                }
                else if (at==command && problem!="unknown") signature.CopyTo(data,16);
                else if (at==literal && problem!="literal") BitConverter.GetBytes(root).CopyTo(data,16);
                else if (at>=Heap && at<=Heap+ram.Length-n) {
                    Array.Copy(ram,at-Heap,data,16,n);
                    if (roots>1 && at==Heap+0x5054 && problem=="move") data[16+0x62-0x54]++;
                    if (roots>1 && at==Heap+0x5054 && problem=="state") data[16+flag-0x54]++;
                    if (roots>1 && at==Heap+0x10000+28 && problem=="place") data[16]+=2;
                }
                else if (at<0x100000 || at>=0x700000)
                    throw new Exception("Unexpected pointer "+at.ToString("X"));
                return data;
            };
            Action<int,string> check = (expected,kind) => {
                roots=0;
                problem=kind;
                int got=current(code,read);
                if(got!=expected) throw new Exception(code+" "+kind+" got "+got+" expected "+expected);
                passed++;
            };
            for (int zone=0;zone<names.Length;zone++) {
                write(0x5000+flag,0);
                write(0x5062,zone);
                write(0x5000+secondary,0xffff);
                check(zone,"primary");
                write(0x5000+flag,9);
                write(0x5062,0xffff);
                write(0x5000+secondary,zone);
                check(zone,"secondary");
            }
            write(0x5000+flag,0);
            write(0x5062,names.Length);
            check(-1,"outside");
            write(0x5062,0);
            write(0x5000+secondary,0);
            foreach(var key in new[]{"move","state","place","pointer","unaligned","unknown","literal",
                                      "short","socket","null","broken"}) check(-1,key);
            write(0x3018,84);
            check(-1,"wrong table");
            write(0x3018,names.Length*84);
            write(0x10000+28,7);
            check(-1,"invalid place");
            write(0x3014,0x3ffffffc);
            check(-1,"truncated table");
        }
        Console.WriteLine("CtrMap7 "+passed+" OK");
    }
}
"""


def probe(assembly, commands):
    compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    with TemporaryDirectory() as folder:
        source = Path(folder) / "Probe.cs"
        source.write_text(PROBE, encoding="utf8")
        exe = source.with_suffix(".exe")
        subprocess.run([compiler, "/nologo", "/out:" + str(exe), source], check=True)
        subprocess.run([exe, assembly.resolve()], input="".join(commands), text=True, cwd=folder, check=True)


def main(root, assembly):
    commands = []
    installs = games(root), games(root, updates=True)
    total = 0
    for code in ("BND", "BNE", "A2A", "A2B"):
        ultra = code.startswith("A2")
        with installs[0][code].open("rb") as stream:
            table, rows = zone_table(stream, files(stream), ultra)
        for update, titles in enumerate(installs):
            with titles[code].open("rb") as stream:
                if update:
                    assert "a/0/7/7" not in files(stream)
                binary = executable(stream)
                count = replay(binary, ultra, update, table, rows)
                command, pointer = REVISIONS[ultra][update]
                opcodes = binary[command - CODE:command - CODE + 44]
                literal = command + 12 + 4 * (unpack_from("<I", opcodes, 4)[0] & 0xFFFFFF) + 0x30
                assert unpack_from("<I", binary, literal - CODE)[0] == pointer
                sig = b64encode(opcodes).decode()
                names = b64encode(bytes(r[14] for r in rows)).decode()
                commands.append(f"{code} {command} {literal} {pointer} {sig} {names}\n")
            total += count
            print(code, "update" if update else "base", count, "zones,", len({r[14] for r in rows}), "places")
    if assembly:
        probe(assembly, commands)
    print("PlayerGetZoneID", 2 * total, "GetPlaceNameIDFormZoneID", total, "OK")


if __name__ == "__main__":
    parser = ArgumentParser(description=__doc__)
    parser.add_argument("--sdmc", type=Path, default=SDMC)
    parser.add_argument("--assembly", type=Path, help="also verify CtrMap7 using this local build")
    args = parser.parse_args()
    main(args.sdmc, args.assembly)
