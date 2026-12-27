"""Compare packaged tracker tables with local Gen III–V ROMs, read-only."""
import gzip
from pathlib import Path
import shutil
import sys
import tempfile

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools"))
import tracker_teams as teams


def contents(path):
    data = path.read_bytes()
    return gzip.decompress(data) if path.suffix == ".gz" else data


def verify(path, source):
    with path.open("rb") as rom:
        rom.seek(172 if path.suffix.lower()==".gba" else 12)
        code=rom.read(4).decode("ascii","ignore")
        game=code[:3]
        if code!=game+"J" or game not in (*teams.bases,"ADA","APA","CPU","IPK","IPG","IRA","IRB","IRE","IRD"):
            return 0
        rom.seek(0)
        with tempfile.TemporaryDirectory(prefix="tracker-tables-") as folder:
            target=Path(folder)
            (target/"forms").mkdir()
            for ref in ["nicknames.txt","forms/nds.txt",*(p.name for p in source.glob("routes*.gz"))]:
                shutil.copyfile(source/ref,target/ref)
            try:
                teams.assets=target
                teams.export(rom,game)
            finally:
                teams.assets=source
            files=[f for f in target.iterdir() if f.name.startswith(("teams","rosters","machines","profiles","identities","variants"))]
            if not (target/f"teams{game}.gz").exists():
                raise AssertionError(code)
            for f in files:
                if contents(f)!=contents(source/f.name):
                    raise AssertionError(f"{code} differs: {f.name}")
            return len(files)


if __name__=="__main__":
    root=Path(sys.argv[1]) if len(sys.argv)>1 else Path("roms")
    total=sum(verify(p,teams.assets) for p in sorted(root.rglob("*")) if p.suffix.lower() in (".gba",".nds") and p.is_file())
    if not total:
        raise SystemExit("No supported Japanese cartridges")
    print("Compared tables:",total)
