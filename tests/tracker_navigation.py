"""Run the offline battle-panel UI tests from a desktop build tree."""
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from tempfile import TemporaryDirectory
import os
import subprocess


tests = Path(__file__).resolve().parent
suites = (
    "GbaParty", "GbaBag", "GbaDex", "GbaTrainers", "NdsBattlers",
    "NdsMoves", "NdsHover", "NdsDex", "NdsBag", "TrainerBranches",
    "RouteViews", "EncounterNavigation", "Roamers", "NdsRecords", "Cube", "CtrRecords",
    "Weather", "Field4", "Field5", "Forms3", "Forms4", "Forms5", "Immunity",
    "CtrOpponent", "CtrBattle", "CtrField", "CtrRoutes", "Capture", "Catch3", "SharedRecords", "Coverage",
)


def run(name, *args):
    source = tests / ("Tracker" + name + ".cs")
    compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    with TemporaryDirectory(prefix="prp-nav-") as folder:
        binary = Path(folder) / (source.stem + ".exe")
        subprocess.run([compiler, "/nologo", "/codepage:65001", "/out:" + str(binary),
                        source], check=True, timeout=60)
        # Each process initializes its own language and isolated record directory.
        for language in ("zh", "en"):
            result = subprocess.run([binary, language, *args], stdout=subprocess.PIPE, timeout=180)
            if result.returncode:
                raise RuntimeError(f"{name} {language} failed after {result.stdout!r}")
            print(name, language, "OK", flush=True)


if __name__ == "__main__":
    if not Path("build/Nds/PokeRNGPilot.exe").is_file():
        raise SystemExit("Build the desktop target first.")
    with ThreadPoolExecutor(max_workers=3) as pool:
        list(pool.map(run, suites))
