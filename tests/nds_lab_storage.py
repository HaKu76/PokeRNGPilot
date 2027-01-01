"""Share immutable test copies only. Never link directly to a player's ROM."""
import hashlib
import os
import shutil
import sys
import tempfile
from functools import lru_cache
from pathlib import Path

LAB = Path(__file__).resolve().parents[1] / "build" / "nds-lab"
DIST = LAB.parents[1] / "dist"


@lru_cache(None)
def lab_runtime(melon=False):
    """Publish immutable snapshots. Never load or hardlink a DLL from dist."""
    source = DIST / "melonDS" if melon else DIST
    files = sorted(source.glob("*.dll")) if melon else [
        source / "pilot_pf3.dll", source / "pilot_desktop.dll"]
    if not files:
        raise FileNotFoundError(source)
    hashes = {p.name: digest(p) for p in files}
    key = hashlib.sha256(repr(hashes).encode()).hexdigest()
    cache = LAB / "runtime"
    cache.mkdir(parents=True, exist_ok=True)
    target = cache / key
    if not target.exists():
        if shutil.disk_usage(cache).free < 8 * 1024**3 + sum(p.stat().st_size for p in files):
            raise OSError("Insufficient free space for NDS runtime")
        with tempfile.TemporaryDirectory(dir=cache) as tmp:
            staging = Path(tmp) / "files"
            staging.mkdir()
            for p in files:
                shutil.copyfile(p, staging / p.name)
                if digest(staging / p.name) != hashes[p.name]:
                    raise OSError(f"Runtime changed during copy: {p.name}")
            try:
                staging.rename(target)
            except OSError:
                if not target.is_dir():
                    raise
    for p in files:
        copy = target / p.name
        if copy.samefile(p) or digest(copy) != hashes[p.name]:
            raise ValueError(f"Invalid lab runtime: {copy}")
    return target


def digest(path):
    h = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(4194304), b""):
            h.update(block)
    return h.hexdigest()


def previous_lab_copy(source, key):
    # Old trials can still share an isolated image after its cache name
    # has been retired. Only consider known lab paths for this revision.
    with source.open("rb") as f:
        header = f.read(32)
    if len(header) != 32 or not header[12:16].isalnum():
        return None
    version = f"{header[12:16].decode('ascii')}-{header[30]}"
    for path in LAB.glob(f"*-{version}/lake.nds"):
        if (path.resolve() != path or not path.is_file() or path.samefile(source)
                or path.stat().st_size != source.stat().st_size):
            continue
        if digest(path)==key:
            return path
    return None


def stage_rom(source, target, *, trial_bytes=0):
    source, target = Path(source), Path(target).absolute()
    if (target.resolve() != target or target.parent.parent not in (LAB, LAB / "black-roam")
            or source.suffix.lower() != ".nds" or target.suffix.lower() != ".nds" or trial_bytes < 0):
        raise ValueError("Expected a private NDS lab destination")
    minimum = 8 * 1024**3 + trial_bytes
    if shutil.disk_usage(LAB).free < minimum:
        raise OSError("Insufficient free space for NDS trial")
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
        existing = previous_lab_copy(source,key)
        if existing is not None:
            try:
                os.link(existing,shared)
            except FileExistsError:
                pass
    if not shared.exists():
        if shutil.disk_usage(cache).free < minimum + source.stat().st_size:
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
    if shutil.disk_usage(cache).free < minimum:
        raise OSError("Insufficient free space after staging NDS lab ROM")
    os.link(shared, target)


if __name__ == "__main__":
    if sys.argv[1:] == ["--native"]:
        print(lab_runtime())
    elif sys.argv[1:] == ["--runtime"]:
        print(os.pathsep.join(map(str, (lab_runtime(), lab_runtime(True)))))
    else:
        stage_rom(*sys.argv[1:])
