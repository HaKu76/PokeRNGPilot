"""Inventory installed ROM revisions and check the actual desktop static generator.
This checks calculator coverage only, never claims emulator verification.
"""
from nds_lab_storage import lab_runtime
import csv
import ctypes as ct
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
GAMES = "ADA APA CPU IPK IPG IRB IRA IRE IRD".split()
U = ct.c_uint32


def inventory():
    versions = set()
    for path in (ROOT / "roms").rglob("*.nds"):
        with path.open("rb") as f:
            h = f.read(32)
        if len(h) < 32 or h[12:15].decode("ascii", "ignore") not in GAMES:
            continue
        code = h[12:16].decode("ascii")
        versions.add((GAMES.index(code[:3]), code, h[30]))
    if not versions:
        raise RuntimeError("No supported NDS ROMs")
    return sorted(versions, key=lambda v: (v[0], v[1][-1] != 'J', v[1], v[2]))


def rows(dll, version, code, rev):
    q = (U * 47)()
    q[0], q[4], q[42] = version, 0x070A6F54, 0x678A809B
    q[6] = q[41] = 1
    q[20:26] = [31] * 6
    choices = (U * (512 * 3))()
    output = (U * 11)()
    for category in range(8 if version < 5 else 9):
        q[2] = category
        count = dll.dsChoices(q, 47, choices, 512)
        if not 0 <= count <= 512:
            raise RuntimeError((code, rev, category, count))
        for index in range(count):
            template, species, level = choices[index*3:index*3+3]
            q[3] = template
            n = dll.dsGenerate(q, 47, output, 1)
            if n != 1 or output[2] != species or output[3] != level:
                raise RuntimeError((code, rev, category, template, species, level, n, list(output)))
            yield code, rev, category, template, species, level, f"{output[1]:08X}", f"{output[5]:08X}"


def pearl_capture(dll, template, seed, pid, party):
    # APAJ Rev 6. Final Yes prompt, party slot 1 observed after one A.
    q = (U * 47)()
    q[0], q[3], q[4], q[7] = 1, template, seed, 59476 | (15168 << 16)
    q[6], q[41] = 2, 1
    q[20:26] = [31] * 6
    out = (U * 22)()
    assert dll.dsGenerate(q, 47, out, 2) == 2
    assert (out[1], out[2], out[3]) == (pid, 387+3*template, 5)
    assert out[12] != out[1]
    assert [(out[5] >> (5*i)) & 31 for i in range(6)] == [
        (party >> (5*i)) & 31 for i in (0, 1, 2, 4, 5, 3)]


if __name__ == "__main__":
    dll = ct.CDLL(str(lab_runtime() / "pilot_pf3.dll"))
    versions = inventory()
    pearl_capture(dll, 0, 0x040A029D, 0x3885A77D, 967462425)
    pearl_capture(dll, 1, 0x040A0291, 0x18E69231, 629360692)
    pearl_capture(dll, 2, 0x070A1105, 0x6A067F57, 435519615)
    results = [row for v in versions for row in rows(dll, *v)]
    report = ROOT / "build/nds-static.csv"
    report.parent.mkdir(exist_ok=True)
    with report.open("w", newline="", encoding="utf8") as f:
        writer = csv.writer(f)
        writer.writerow("code revision category template species level test_pid test_ivs".split())
        writer.writerows(results)
    print(len(versions), "ROM versions,", len(results), "calculator checks,", report)
