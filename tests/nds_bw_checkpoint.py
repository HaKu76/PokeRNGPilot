"""Exercise the private melonDS Slot 8 at the Unova starter Yes prompt."""
import hashlib
import json
import time

from nds_bw_route import ROOT, require


def private_slot(game):
    directory = game.directory
    require(directory.resolve().parent == (ROOT / "build/nds-lab").resolve()
            and directory.name.startswith(("bw-", "bw2-")), "Expected a private lab directory")
    config = (directory / "melonDS.toml").read_text("utf8")
    require(f"SavestatePath = {json.dumps(directory.as_posix())}" in config
            and "RelocSRAM = false" in config and "RelocSRAM = true" not in config,
            "Unsafe lab savestate settings")
    slot = directory / (game.code + ".ml8")
    require(not slot.exists() and not slot.is_symlink(), "Private Slot 8 already occupied")

    def request(action):
        require(game.owns(game.window) and not game.user.IsWindowVisible(game.window), "Lost lab game")
        marker = directory / ("test." + action)
        marker.touch(exist_ok=False)
        error = directory / "test.error"
        for _ in range(200):
            time.sleep(.04)
            require(game.process.poll() is None, "Game exited during Slot 8 request")
            if error.exists():
                raise RuntimeError(error.read_text("utf8"))
            if not marker.exists():
                if action == "load8":
                    return
                if slot.is_file() and not slot.is_symlink():
                    try:
                        with slot.open("rb") as state:
                            header = state.read(20)
                        if (header[:4] == b"MELN" and header[16:] == b"NDSG"
                                and int.from_bytes(header[8:12], "little") == slot.stat().st_size > 4194304):
                            return
                    except PermissionError:
                        pass
        raise TimeoutError("Slot 8 " + action)

    return slot, request


def save_checkpoint(game, confirmation):
    """Capture a new private Slot 8, optionally while a lab controller holds pause."""
    slot, request = private_slot(game)
    require(confirmation(game.shot()), "Lost confirmation before Slot 8 save")
    request("save8")
    return slot, request, hashlib.sha256(slot.read_bytes()).hexdigest()


def rollback(game, confirmation, checkpoints, *, pickup=None, party_slot=1, saved=None):
    directory = game.directory
    if saved is None:
        slot, request, digest = save_checkpoint(game, confirmation)
    else:
        slot, request, digest = saved
        require(slot == directory / (game.code + ".ml8") and not slot.is_symlink()
                and hashlib.sha256(slot.read_bytes()).hexdigest() == digest
                and confirmation(game.shot()), "Lost paused Slot 8 checkpoint")
    if pickup:
        pickup()
    else:
        game.press(75)
    game.wait(lambda frame: not confirmation(frame), 60)
    checkpoints["cancelled"] = game.snapshot(party_slot)
    require((checkpoints["cancelled"]["party"] != "-") == bool(pickup) and not confirmation(game.shot()),
            "B did not leave the starter confirmation")
    request("load8")
    game.wait(confirmation, 80)
    checkpoints["restored"] = game.snapshot(party_slot)
    require(checkpoints["restored"] == checkpoints["before"] and confirmation(game.shot()),
            f"Slot 8 prompt or RNG mismatch: {checkpoints['before']} -> {checkpoints['restored']}")
    require(hashlib.sha256(slot.read_bytes()).hexdigest() == digest, "Slot 8 changed")
    checkpoints["slot8_sha256"] = digest
    # Keep the just-created state inside this temporary lab until cleanup.
    slot.rename(directory / (digest + ".ml8.saved"))
