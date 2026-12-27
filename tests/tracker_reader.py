from pathlib import Path
from functools import lru_cache
import os
import subprocess

@lru_cache(None)
def reader():
    root = Path(__file__).resolve().parents[1]
    output = root / "build/tests/TrackerReader.exe"
    output.parent.mkdir(parents=True, exist_ok=True)
    compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    subprocess.run([compiler, "/nologo", "/out:" + str(output), Path(__file__).with_name("TrackerReader.cs")], check=True)
    return output
