"""Offline rejection checks for recorded BW and B2/W2 starter trials."""
import json
from copy import deepcopy

from nds_acceptance import ROUTES, check_starter5


def main():
    routes = json.loads(ROUTES.read_text("utf8"))
    checked = 0
    codes = set()
    for key, route in routes.items():
        if not key.startswith("IR") or key.split("-")[2] != "0":
            continue
        check_starter5(key, route)
        codes.add(key[:3])
        for path, replacement in (
            (("checkpoints", "restored", "frame"), route["input_frame"] + 1),
            (("checkpoints", "cancelled", "party"), route["checkpoints"]["after"]["party"]),
            (("checkpoints", "after", "trainer"), 0),
            (("checkpoints", "after", "party"), "-"),
            (("checkpoints", "receipt", "seed"), "BAD"),
            (("checkpoints", "slot8_sha256"), "BAD"),
            (("trace", 1), "Accepted No cursor"),
            (("trace", 3), "No input"),
            (("trace", 5), "No pause"),
            (("pid",), f"{int(route['pid'], 16)^1:08X}"),
            (("party_ivs",), route["party_ivs"] ^ 1),
            (("paused_tick",), 0),
        ):
            changed = deepcopy(route)
            target = changed
            for field in path[:-1]:
                target = target[field]
            target[path[-1]] = replacement
            try:
                check_starter5(key, changed)
            except ValueError:
                checked += 1
            else:
                raise AssertionError(f"{key} accepted altered {path}")
    if codes != {"IRA", "IRB", "IRD", "IRE"}:
        raise AssertionError("Expected all four starter games")
    print(f"Rejected {checked} altered starter records")


if __name__ == "__main__":
    main()
