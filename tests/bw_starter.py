"""Offline Black starter regression. No emulator or save file is used."""
import ctypes as c
import os
from pathlib import Path

dll = c.CDLL(str(Path(os.getenv("PILOT_PF_DLL", "dist/pilot_pf3.dll")).resolve()))
q = (c.c_uint32 * 47)()
out = (c.c_uint32 * 110)()
q[0] = 5
q[4], q[42] = 0x1CE2AE17, 0x86BA7E53
q[7] = (20937 << 16) | 2175
q[41] = 1
for i in range(6):
    q[20 + i] = 31

for start in (0, 1, 5, 9):
    q[5], q[6] = start, 10
    assert dll.dsGenerate(q, len(q), out, 10) == 10
    for i in range(10):
        frame, pid, species, level, saves = out[i * 11:i * 11 + 5]
        assert (species, level) == (495, 5)
        assert saves == start + i
        assert frame == 48 + saves
        if saves == 0:
            assert pid == 0xE3D8BA6C and out[8] == 1
            ivs = out[5]
        assert out[i * 11 + 5] == ivs
print("Black starter PID frames and IV spread OK")
