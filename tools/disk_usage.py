"""Read-only workspace audit. Count hard links once across all folders."""
import os
import shutil
import stat
from collections import Counter
from pathlib import Path

root = Path(__file__).resolve().parents[1]
gib = 1024 ** 3
seen = set()
sizes = Counter()
skipped = 0


def scan(folder):
    global skipped
    try:
        with os.scandir(folder) as entries:
            for entry in entries:
                try:
                    info = entry.stat(follow_symlinks=False)
                    if getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT:
                        continue
                    if stat.S_ISDIR(info.st_mode):
                        scan(entry.path)
                    elif stat.S_ISREG(info.st_mode):
                        # Windows DirEntry can omit the link count and file ID.
                        if not info.st_nlink or not info.st_ino:
                            info = os.stat(entry.path, follow_symlinks=False)
                        if info.st_nlink > 1:
                            key = info.st_dev, info.st_ino
                            if key in seen:
                                continue
                            seen.add(key)
                        parts = Path(entry.path).relative_to(root).parts
                        sizes[str(Path(*parts[:2])) if len(parts)>2 else parts[0]] += info.st_size
                except OSError:
                    skipped += 1
    except OSError:
        skipped += 1


if __name__ == "__main__":
    scan(root)
    for folder, size in sizes.most_common(12):
        print(f"{size/gib:8.2f} GiB  {folder}")
    print(f"Unique file size: {sum(sizes.values())/gib:.2f} GiB, skipped errors: {skipped}")
    print(f"Free: {shutil.disk_usage(root).free/gib:.2f} GiB")
