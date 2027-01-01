"""Recover private Gen 4 batteries from the lab runs named by nds-routes.json."""
from contextlib import redirect_stdout
from functools import lru_cache
import hashlib
import io
from pathlib import Path
import re
import struct
from tempfile import TemporaryDirectory

import nds_fossil_fixture
import nds_haku


ROOT = Path(__file__).resolve().parents[1]
LAB = ROOT / "build/nds-lab"
OUTPUT = ROOT / "work/NDS-acceptance"
FOSSILS = (138, 140, 142, 345, 347, 408, 410)
_RUNNER = (ROOT / "tests/nds-static-route.ps1").read_text("utf-8-sig")
_HASHES = set(re.findall(r"\b[0-9A-F]{64}\b", _RUNNER))


def _sha(data):
    return hashlib.sha256(data).hexdigest()


@lru_cache(maxsize=None)
def _log_folders(version):
    result = {}
    for log in LAB.glob(f"*-{version}/test-profile/*.log"):
        digest = _sha(log.read_bytes())
        folder = log.parent.parent
        if digest in result and result[digest] != folder:
            result[digest] = None
        else:
            result[digest] = folder
    return result


def battery(route, code, rev, dex):
    """Reapply the test runner's fossil and HAKU steps on a separate copy."""
    version = f"{code}-{rev}"
    dex = int(dex)
    if not re.fullmatch(r"(?:IP[KG][JEFDSI]-(?:0|10)|CPU[JE]-0|A[DP]A[JE]-[056])", version):
        raise ValueError(f"Invalid Gen 4 version {version}")
    folder = _log_folders(version).get(route["log_sha256"])
    if not folder:
        raise ValueError(f"Missing or ambiguous test log for {version} #{dex}")
    tested = folder / "lake.sav"
    if tested.resolve().parent.parent != LAB:
        raise ValueError(f"Unexpected lab path {tested}")
    raw = tested.read_bytes()
    if len(raw) != 524288:
        raise ValueError(f"Wrong battery size for {tested}")
    with TemporaryDirectory(dir=LAB, prefix=f"story-{dex}-export-", suffix=f"-{version}") as tmp:
        copy = Path(tmp) / "lake.sav"
        copy.write_bytes(raw)
        if dex in FOSSILS:
            # The HGSS museum input also needs the NPC position adjustment.
            source = (ROOT / "build/johto-next/pewter3/IPGJ-0.sav" if code.startswith("IP")
                      else LAB / f"story-408-{version}/lake.sav")
            nds_fossil_fixture.stage(source, copy, dex)
            if copy.read_bytes() != raw:
                raise ValueError(f"Wrong pending fossil in {tested}")
        elif _sha(raw).upper() not in _HASHES:
            raise ValueError(f"Unrecognized route battery {tested}")
        with redirect_stdout(io.StringIO()):
            nds_haku.stage(copy, _sha(raw))
        data = copy.read_bytes()
    trainer = struct.pack("<10H", 0xb3, 0xac, 0xb6, 0xc0, 0xffff, 0, 0, 0,
                          route["tid"], route["sid"])
    offset = 0x68 if code.startswith("CPU") else 0x64
    if not any(data.startswith(trainer, base + offset) for base in (0, 0x40000)):
        raise ValueError(f"Trainer mismatch for {tested}")
    return data


def publish(path: Path, data: bytes):
    """Create an independent raw .sav or verify a previous export without replacing it."""
    path = Path(path)
    if (path.suffix != ".sav" or len(data) != 524288
            or not path.resolve().is_relative_to(OUTPUT)):
        raise ValueError(f"Invalid battery destination {path}")
    path.parent.mkdir(parents=True, exist_ok=True)
    if not path.exists():
        with path.open("xb") as out:
            out.write(data)
    if path.stat().st_nlink != 1 or path.read_bytes() != data:
        raise ValueError(f"Conflicting export, left untouched: {path}")
