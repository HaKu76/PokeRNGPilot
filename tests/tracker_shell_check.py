"""Tracker tests must never start a nested PowerShell process."""
from pathlib import Path
import re

root = Path(__file__).resolve().parents[1]
for folder in ("tests", "tools", "src"):
    for path in (root / folder).glob("[Tt]racker*"):
        if path == Path(__file__).resolve() or path.suffix.lower() not in {".cs", ".py", ".ps1", ".lua"}:
            continue
        if re.search(r"\b(?:powershell|pwsh|executionpolicy)\b", path.read_text(encoding="utf-8-sig"), re.I):
            raise AssertionError(path)
print("Tracker shell check passed")
