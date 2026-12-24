"""Package original Ironmon extension images without changing their paths."""
from pathlib import Path
from zipfile import ZipFile, ZipInfo, ZIP_DEFLATED

root = Path("work/iron/ironmon_tracker/images")
folders = ("boxart", "buttons", "colorPicker", "icons", "player", "trainerPortraits", "trainers")
target = Path("assets/ironmon/images.zip")
with ZipFile(target.with_suffix(".tmp"), "w") as archive:
    for folder in folders:
        files = sorted((root / folder).glob("*.png"))
        if not files:
            raise FileNotFoundError(root / folder)
        for file in files:
            key = file.relative_to(root).as_posix()
            archive.writestr(ZipInfo(key), file.read_bytes(), compress_type=ZIP_DEFLATED)
    print(len(archive.namelist()), "extension images")
target.with_suffix(".tmp").replace(target)
