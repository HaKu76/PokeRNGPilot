"""Share immutable test copies only. Never link directly to a player's ROM."""
import hashlib
import os
import shutil
import sys
import tempfile
from pathlib import Path

LAB = Path(__file__).resolve().parents[1] / "build" / "nds-lab"


def digest(path):
    h = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(4194304), b""):
            h.update(block)
    return h.hexdigest()


def stage_rom(source, target):
    source, target = Path(source), Path(target).absolute()
    if (target.resolve() != target or target.parent.parent != LAB
            or source.suffix.lower() != ".nds" or target.suffix.lower() != ".nds"):
        raise ValueError("Expected a private NDS lab destination")
    key = digest(source)
    if target.exists():
        if target.samefile(source) or digest(target) != key:
            raise ValueError(f"Unexpected lab ROM: {target}")
        return
    cache = LAB / "rom-cache"
    if cache.resolve() != cache:
        raise ValueError("Unexpected cache location")
    cache.mkdir(exist_ok=True)
    shared = cache / (key + ".nds")
    if not shared.exists():
        if shutil.disk_usage(cache).free < 8 * 1024**3 + source.stat().st_size:
            raise OSError("Insufficient free space for NDS lab ROM")
        with tempfile.TemporaryDirectory(dir=cache) as tmp:
            copy = Path(tmp) / "copy.nds"
            shutil.copyfile(source, copy)
            if digest(copy) != key:
                raise ValueError("ROM changed during staging")
            try:
                os.link(copy, shared)
            except FileExistsError:
                pass
    if shared.resolve() != shared or shared.samefile(source) or digest(shared) != key:
        raise ValueError(f"Invalid ROM cache: {shared}")
    os.link(shared, target)


if __name__ == "__main__":
    stage_rom(*sys.argv[1:])
