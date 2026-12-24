"""Check all packaged NDS trainer rosters without writing any assets."""
from pathlib import Path
import gzip
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1]/"tools"))
from tracker_teams import assets, ds_archive, ds_rosters, ds_learn

def verify(path):
    with path.open("rb") as f:
        header = f.read(32)
        code = header[12:16].decode("ascii","replace")
        game = code[:3]
        if game not in ("APA","ADA","CPU","IPK","IPG","IRB","IRA","IRE","IRD"):
            return None
        f.seek(0)
        _, archive = ds_archive(f)
        with gzip.open(assets/f"teams{game}.gz","rt") as rows:
            expected = [tuple(map(int,row.split())) for row in rows]
        ids = sorted({row[0] for row in expected})
        actual = list(ds_rosters(archive,game,ids,ds_learn(archive,game)))
        assert len(actual)==len(expected),(code,len(actual),len(expected))
        for got,want in zip(actual,expected):
            assert got==want,(code,header[30],got,want)
        return code,header[30],len(ids),len(actual)

if __name__=="__main__":
    files = [Path(s) for s in sys.argv[1:]] or Path("roms").rglob("*.nds")
    versions = {verify(path) for path in files} - {None}
    if not versions:
        raise SystemExit("No supported NDS ROMs found")
    print("NDS versions:",len(versions),"trainers:",sum(v[2] for v in versions),"members:",sum(v[3] for v in versions))
