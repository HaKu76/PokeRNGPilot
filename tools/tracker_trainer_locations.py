"""Match trainer event scripts to PF encounter sections across local DS cartridges."""
import gzip
from collections import defaultdict
from pathlib import Path
from struct import unpack_from

from tracker_teams import assets, ds_archive


families = dict(ADA="dp", APA="dp", CPU="pt", IPK="hgss", IPG="hgss",
                IRB="bw", IRA="bw", IRE="bw2", IRD="bw2")


def event_links(game, archive):
    family = families[game]
    fifth = family in ("bw", "bw2")
    folder = Path("work/pf-latest/Core/Resources/EncounterTables")
    headers = (folder / ("Gen5" if fifth else "Gen4") / family / "mapheaders.bin").read_bytes()
    try:
        zones = archive({"hgss":"a/0/3/2", "bw":"a/1/2/5", "bw2":"a/1/2/6"}.get(
            family, "fielddata/eventdata/zone_event.narc"))
    except FileNotFoundError:
        if family != "dp":
            raise
        zones = archive("fielddata/eventdata/zone_event_release.narc")
    stride, event_offset = (48, 22) if fifth else (24, 16)
    links = defaultdict(set)
    with gzip.open(assets / f"wild{game}.gz", "rt", encoding="utf8") as areas:
        for line in areas:
            if not line.startswith("A\t"):
                continue
            _, en, zh, maps, *_ = line.rstrip("\n").split("\t")
            for field in maps.split(","):
                if not field.isdigit():
                    continue
                index = unpack_from("<H", headers, int(field)*stride + event_offset)[0]
                if index == 65535:
                    continue
                zone = zones[index]
                # Background events precede object events. Gen IV stores counts
                # before each section, Gen V packs four counts into the header.
                if fifth:
                    offset, count, size = 8 + zone[4]*20, zone[5], 36
                else:
                    offset = 8 + unpack_from("<I", zone)[0]*20
                    count, size = unpack_from("<I", zone, offset-4)[0], 32
                assert offset + count*size <= len(zone), (game, field, index)
                for slot in range(count):
                    kind, script = unpack_from("<H2xH", zone, offset + slot*size + 6)
                    if kind and 3000 <= script < 4000:
                        tid = script - (3000 if fifth else 2999)
                        links[tid].add((en, zh))
    return dict(links)


def verified_links():
    records = {}
    versions = set()
    for file in sorted(Path("roms").rglob("*.nds")):
        with file.open("rb") as rom:
            rom.seek(12)
            game = rom.read(3).decode("ascii", "ignore")
            if game not in families:
                continue
            rom.seek(0)
            header, archive = ds_archive(rom)
            version = (header[12:16], header[30])
            links = event_links(game, archive)
            if records.setdefault(game, links) != links:
                raise ValueError(f"Inconsistent trainer locations: {version}")
            versions.add(version)
    if records.keys() != families.keys():
        raise ValueError(f"Missing cartridges: {families.keys()-records.keys()}")
    for one, two in (("ADA","APA"),("IPK","IPG")):
        assert records[one] == records[two]
    print(len(versions), "cartridge versions checked")
    return records


if __name__ == "__main__":
    for game, links in verified_links().items():
        print(game, len(links), "events", sum(len(v)>1 for v in links.values()), "multiple sections")
