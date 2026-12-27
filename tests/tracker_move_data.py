"""Offline move data checks using local upstream references in work/."""
import csv
from pathlib import Path

from tracker_navigation import run


def reference_flags(source):
    def table(file):
        with (source / file).open(encoding="utf8", newline="") as data:
            yield from csv.DictReader(data)

    # Only moves that can affect an opponent, through Ultra Sun / Ultra Moon.
    targets = {int(row["id"]) for row in table("moves.csv")
               if int(row["id"]) <= 728 and row["target_id"] not in ("7", "13")}
    flags = {row["identifier"]: row["id"] for row in table("move_flags.csv")}
    moves = list(table("move_flag_map.csv"))
    for flag in ("sound", "ballistics"):
        values = {int(row["move_id"]) for row in moves if row["move_flag_id"] == flags[flag]}
        yield ",".join(map(str, sorted(values & targets)))


if __name__ == "__main__":
    work = Path(__file__).resolve().parents[1] / "work"
    run("Power3", work / "iron/ironmon_tracker/data/MoveData.lua")
    run("PowerNds", Path("build/Nds").resolve(), work / "ndstracker/ironmon_tracker/constants/MoveData.lua")
    run("MoveFlags", *reference_flags(work / "pokeapi-data/data/v2/csv"))
