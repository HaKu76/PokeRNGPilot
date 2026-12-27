"""Orre field rooms, matched by the internal FSYS resource name on both discs.

Each value is (room id, FSYS stem). The English key is the existing route
entry, not a translated place name. See tests/tracker_gc_rooms.py for the
read-only common_rel check. A room need not distinguish exits or encounters.
"""

ROOMS = {
    "GC6": {
        "Outskirt Stand · Outside": [(1, "S1_out")],
        "Phenac City · Mayor's House": [(5, "M1_houseA_1F"), (6, "M1_houseA_2F")],
        # Script locations and public floor names are not interchangeable.
        # Some rematches use rooms shared with a second route section.
        "Snagem Hideout · 1F": [(132, "S2_building_1F_2"), (133, "S2_building_2F_2"),
                                (134, "S2_building_3F_2")],
        "Shadow Pokémon Lab · B2F": [(69, "D1_labo_B3"), (67, "D1_labo_B1")],
        "Phenac City · West Exit": [(3, "M1_out")],
        "Phenac City · East Exit": [(3, "M1_out")],
        "Phenac City · South Exit": [(3, "M1_out")],
        "Pyrite Town · Duel Square": [(15, "M2_out")],
        "Pyrite Town · Entrance": [(15, "M2_out")],
        "Pyrite Bldg · 1F": [(25, "M2_building_1F")],
        "Pyrite Cave · Miror's Hideout": [(30, "M2_cave_1F_2")],
        "Pyrite Bldg · 4F": [(28, "M2_building_4F")],
        "Pyrite Cave · Outside": [(15, "M2_out")],
        "Pyrite Cave · South Sewers": [(29, "M2_cave_1F_1")],
        "Pyrite Cave · B1F": [(31, "M2_cave_2F_1")],
        "Pyrite Cave · B1F (Post Sewers)": [(32, "M2_cave_2F_2")],
        "Realgam Tower": [(102, "D4_out")] +
                         [(102+n, f"D4_dome_{n}") for n in range(1, 12)] +
                         [(113+n, f"D4_tower_1F_{n}") for n in range(1, 4)] +
                         [(117, "D4_tower_2F")],
        "Pyrite Town · Duking's House": [(20, "M2_guild_1F_1"), (21, "M2_guild_1F_2")],
        "Shadow Pokémon Lab · B1F": [(67, "D1_labo_B1"), (68, "D1_labo_B2")],
        "Agate Village · Relic Forest": [(39, "M3_shrine_1F")],
        "The Under · Deep Colosseum": [(64, "M4_bottom_colo")],
        "Mt. Battle · 10F": [(76, "D2_valley_1")],
        "The Under": [(47, "M4_out")],
        "The Under · TV Studio": [(55, "M4_houseA_1F")],
        "The Under · Subway": [(57, "M4_subway_B1"), (58, "M4_subway_B2_1"),
                               (59, "M4_subway_B2_2"), (60, "M4_subway_B3")],
        "Snagem Hideout · 2F": [(133, "S2_building_2F_2"), (132, "S2_building_1F_2")],
        "Realgam Tower · Colosseum": [(118, "D4_casino_colo")],
        "Mt. Battle · 100F": [(95, "D2_crater_colo")],
        "Phenac City · Card E Room": [(128, "M1_carde_1")],
    },
    "GXX": {
        "Rock": [(90, "esaba_A")],
        "Oasis": [(91, "esaba_B")],
        "Cave": [(92, "esaba_C")],
        "Pokemon Hq Lab · Pokemon HQ Lab": [(140, "M5_labo_1F"), (141, "M5_labo_2F"),
                                           (142, "M5_labo_B1")],
        "Pokemon Hq Lab · Pokemon HQ Lab (Outside)": [(143, "M5_out")],
        "Gateon Port · Across Bridge": [(153, "M6_out")],
        "Gateon Port · Lighthouse Top": [(162, "M6_tower_top")],
        "Cipher Lab · Outside": [(11, "D1_out")],
        "Cipher Lab · B2F": [(10, "D1_labo_B3")],
        "Cipher Lab · B1F": [(8, "D1_labo_B1"), (9, "D1_labo_B2")],
        "ONBS · 2F": [(109, "M2_building_2F")],
        "ONBS · 3F": [(110, "M2_building_3F")],
        "ONBS · Roof": [(119, "M2_out")],
        "ONBS · 4F": [(111, "M2_building_4F")],
        "Phenac City · Mayor's House": [(96, "M1_houseA_1F"), (97, "M1_houseA_2F")],
        "Phenac City · Prestige Precept Center": [(94, "M1_gym_1F")],
        "Phenac City · Stadium (Outside)": [(100, "M1_out")],
        "Phenac City · Stadium": [(107, "M1_water_colo_field")],
        "Pyrite Town · Colosseum": [(112, "M2_earth_colo")],
        "Cipher Key Lair · Outside": [(71, "D5_out")],
        **{f"Cipher Key Lair · {n}F": [(63+n, f"D5_factory_{n}F")] for n in range(1, 5)},
        "Cipher Key Lair · Roof": [(70, "D5_factory_top")],
        "Cipher Key Lair · 5F": [(69, "D5_factory_hat")],
        "Citadark Isle · Outside": [(88, "D6_out_foot")],
        "Citadark Isle · 1F": [(76, "D6_fort_1F")],
        "Citadark Isle · B1F": [(85, "D6_fort_B1")],
        "Citadark Isle · 2F": [(76+n, f"D6_fort_2F_{n}") for n in (1, 2, 3)],
        "Citadark Isle · 3F": [(79+n, f"D6_fort_3F_{n}") for n in (1, 2)],
        "Citadark Isle · 6F": [(84, "D6_fort_6F")],
        "Citadark Isle · Dome Exterior": [(87, "D6_out_dome")],
        "Citadark Isle · Dome B1F": [(75, "D6_dome_B1")],
        "Citadark Isle · Dome 1F": [(73, "D6_dome_1F")],
        "Citadark Isle · Dome 2F": [(74, "D6_dome_2F")],
        "Outskirt Stand · Inside": [(164, "S1_shop_1F")],
        "Pyrite Town · Duking's House": [(115, "M2_guild_1F_1"), (116, "M2_guild_1F_2")],
        "Mt. Battle · Lobby": [(21, "D2_pc_1F")],
        "Realgam Tower · Colosseum": [(45, "D4_casino_colo")],
    },
}


def room_ids(code, area):
    return ",".join(str(room) for room, _ in ROOMS[code].get(area, ()))
