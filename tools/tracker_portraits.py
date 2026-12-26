"""Resolve Ironmon TrainerData.getPortraitIcon for our shipped GBA teams."""
import gzip
from pathlib import Path
import shutil

assets = Path("assets/ironmon")
source = Path("work/iron/ironmon_tracker/images/trainerPortraits")
dest = assets / "trainerPortraits"
dest.mkdir(exist_ok=True)
icons = set()
for code in ("AXV", "AXP", "BPE", "BPR", "BPG"):
    with gzip.open(assets / f"identities{code}.gz", "rt", encoding="utf8") as stream:
        ids = {int(line.split()[0]) for line in stream}
    index = {}
    with gzip.open(assets / f"api{code}.gz", "rt", encoding="utf8") as stream:
        for line in stream:
            if not line.startswith("T"):
                continue
            key, data = line.rstrip().split(" ", 1)
            number = int(key[1:])
            if number not in ids:
                continue
            fields = data.split("\t")
            filename = fields[fields.index("sfilename") + 1]
            assert filename.startswith("s")
            prefix = "frlg-" if code in ("BPR", "BPG") else "rse-"
            suffix = ""
            if "shasPostfix" in fields and fields[fields.index("shasPostfix") + 1] == "b1":
                suffix = {"AXV": "-rs", "AXP": "-rs", "BPE": "-e"}.get(code, "")
            icon = prefix + filename[1:] + suffix + ".png"
            assert (source / icon).is_file(), icon
            index[number] = icon
            icons.add(icon)
    assert set(index) == ids, (code, ids - set(index))
    (dest / f"{code}.txt").write_bytes(
        "".join(f"{i} {index[i]}\n" for i in sorted(index)).encode("ascii")
    )
    print(code, len(index))
for icon in sorted(icons):
    shutil.copyfile(source / icon, dest / icon)
print(len(icons), "portraits")
