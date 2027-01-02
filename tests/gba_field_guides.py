"""Check the bundled Gen 3 GBA waiting screens against the Japanese routes."""
from pathlib import Path
from struct import unpack

ASSETS = Path(__file__).resolve().parents[1] / "assets"
GUIDES = ASSETS / "guides"
FIELD = {"sweet-scent", "fishing", "rock-smash", "egg-held", "egg-pickup"}
# Ship and tower handoffs contain no text and are shared with Japanese Emerald.
SHARED = {"tower-entry", "pier-southern", "pier-harbor", "pier-faraway"}
OPTIONAL = {"capture", "pokerus"}


def main():
    offsets = {}
    for row in (ASSETS / "gen3/offsets.txt").read_text(encoding="utf-8-sig").splitlines():
        parts = row.split("|")
        if len(parts) == 4 and parts[2] in ("TID/SID", "SID"):
            code, _, key, value = parts
            assert (code, key) not in offsets, row
            offsets[code, key] = int(value)
    checked = 0
    for game in ("AXV", "AXP", "BPE", "BPR", "BPG"):
        rs = game.startswith("AX")
        screens = {p.stem for p in (GUIDES / (game + "J")).glob("*.png")}
        screens -= OPTIONAL | SHARED
        screens |= FIELD | {"tid", "birch" if rs else "sid"}
        for language in "JEDFSI":
            code = game + language
            key = "TID/SID" if rs else "SID"
            assert 0 < offsets[code, key] <= 10000, code
            for screen in screens:
                path = GUIDES / code / (screen + ".png")
                if code == "AXPJ" and screen == "birch" and not path.exists():
                    path = GUIDES / "AXVJ/birch.png"
                with path.open("rb") as stream:
                    header = stream.read(24)
                assert header.startswith(b"\x89PNG\r\n\x1a\n"), path
                assert unpack(">II", header[16:24]) == (240, 160), path
                checked += 1
    for screen in SHARED:
        assert (GUIDES / "BPEJ" / (screen + ".png")).is_file(), screen
    print(f"30 GBA ROM codes, {checked} guide mappings, {len(SHARED)} shared handoffs")


if __name__ == "__main__":
    main()
