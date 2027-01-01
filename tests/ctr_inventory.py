"""Generate the version-specific 3DS encounter checklist. Never open a live emulator profile."""
import argparse
import csv
import hashlib
import io
import json
from pathlib import Path
import re

ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / "work/ref-3DSRNGTool_CHN/3DSRNGTool"
CSV = ROOT / "docs/ctr-inventory.csv"
LAB = ROOT / "work/ctr-acceptance"
FILES = {
    "Gen6/PKM6.cs": "2540669ad3ce3be020d2050d4cefcbef008c06cee97c46beff554a2028554d0c",
    "Gen7/PKM7.cs": "200562a10d2db45c2dc9ac62f1b2d7cdcc7c207b59e115e5c8f2f4a322245778",
    "Gen7/PKMW7.cs": "dd389bd5eb5401d365e632f9d294251f667006b813314ad634f84928228e9703",
}
PAIRS = {"XY": ("X", "Y"), "ORAS": ("OR", "AS"), "SM": ("SN", "MN"), "USUM": ("US", "UM")}
ORDER = [v for group in PAIRS.values() for v in group]
GAME_CODES = dict(zip(ORDER, "EKJ EK2 ECR ECL BND BNE A2A A2B".split(), strict=True))
EXPECTED = dict(zip(ORDER, (58, 58, 70, 70, 108, 107, 180, 181), strict=True))
AUXILIARY = {"Poke Pelago", "Island Scan", "Pokemon Link", "Berry Tree", "Ambush Encounters"}
NAMES = (ROOT / "assets/gen3/species_zh.txt").read_text(encoding="utf-8-sig").splitlines()
# Ranges below are valid only for the three checked source hashes. Ties are provisional.
STAGES = {
    "XY": [
        (244, 246, "Vaniville → Aquacorde"), (235, 235, "Route 2"), (279, 279, "Santalune"),
        (248, 250, "Lumiose"), (236, 236, "Route 7"), (276, 277, "Kalos hotels / 需多日"),
        (258, 268, "Ambrette / 需化石"),
        (280, 280, "Cyllage"), (227, 227, "Tower of Mastery"), (226, 226, "Route 12"),
        (200, 201, "Team Flare HQ"), (281, 281, "Snowbelle"), (284, 288, "联盟后 / 交换"),
        (202, 208, "联盟后 / 传说"),
    ],
    "ORAS": [
        (155, 157, "Route 101"), (146, 146, "Route 101 / 初次遇敌"),
        (147, 147, "Route 101 / DexNav"), (130, 130, "Rustboro"),
        (122, 122, "Contest Spectacular"),
        (115, 115, "Lavaridge"), (177, 187, "Rustboro / 需化石"),
        (36, 37, "Southern Island / 剧情"), (39, 40, "Southern Island / Eon Ticket"),
        (144, 144, "New Mauville"), (119, 119, "Weather Institute"), (131, 131, "Fortree / 交换"),
        (140, 140, "Route 120"),
        (143, 143, "Team Hideout"),
        (132, 132, "Pacifidlog"), (42, 43, "Cave of Origin"), (141, 141, "Lavaridge / Devon Scope"), (116, 116, "Lavaridge / Togepi"),
        (145, 145, "Sea Mauville / Spiritomb"), (47, 98, "特殊条件 / Soaring 等"),
        (159, 161, "联盟后 / Johto"), (44, 45, "Delta Episode"),
        (163, 165, "Delta Episode 后 / Unova"), (117, 117, "Delta Episode 后 / Mossdeep"), (142, 142, "Mossdeep / Devon Scope"),
        (120, 121, "Battle Resort"), (167, 169, "联盟再战后 / Sinnoh"),
    ],
    "SM": [
        (366, 368, "Iki Town"), (357, 357, "Route 1"), (376, 376, "Route 2"),
        (349, 349, "Paniola Ranch"), (377, 377, "Route 5"), (428, 438, "Route 8 / 需化石"),
        (378, 378, "Konikoni City"), (379, 379, "Malie City"), (380, 380, "Tapu Village"),
        (338, 339, "Route 16 / 需细胞"), (347, 347, "Seafolk Village"),
        (381, 381, "Seafolk Village"), (358, 358, "Exeggutor Island"), (333, 334, "Altar"),
        (329, 332, "联盟后 / Tapu"), (335, 335, "联盟后 / Cosmog"),
        (336, 336, "联盟后 / Aether Paradise"), (348, 348, "联盟后 / Route 15"),
        (337, 337, "联盟后 / QR / Magearna"), (382, 382, "联盟后 / Poni Gauntlet"),
    ],
    "USUM": [
        (197, 199, "Route 1 / 御三家"), (207, 207, "Route 1 / Grubbin"),
        (208, 209, "Trainers' School"), (210, 211, "Hau'oli"), (258, 258, "Route 2"),
        (179, 189, "Heahea Beach / Totem Sticker"), (229, 229, "Pikachu Valley / QR"),
        (232, 232, "Paniola Ranch"), (259, 259, "Route 5"), (260, 260, "Royal Avenue"),
        (261, 261, "Route 8"), (240, 250, "Route 8 / 需化石"), (212, 212, "Route 9 / Ditto"),
        (213, 216, "Konikoni City / Ditto"),
        (262, 262, "Tapu Village"), (217, 218, "Ula'ula"),
        (231, 231, "Seafolk Village"), (263, 263, "Seafolk Village"),
        (219, 219, "Exeggutor Island / Pinsir"), (228, 228, "Heahea City / Mantine Surf"),
        (54, 54, "Ultra Megalopolis"),
        (44, 50, "Ultra Warp Ride / UB"), (272, 278, "Ultra Warp Ride / UB 初次"),
        (62, 140, "Ultra Warp Ride / 传说"), (152, 171, "Ultra Warp Ride / Wilds"),
        (40, 41, "Mahalo Trail"), (42, 42, "Mount Lanakila"), (34, 37, "联盟后 / Tapu"),
        (38, 38, "联盟后 / Cosmog"), (52, 52, "联盟后 / Ancient Poni Path"),
        (141, 144, "联盟后 / Zygarde"), (53, 53, "联盟后 / QR / Magearna"),
        (264, 264, "联盟后 / Poni Gauntlet"), (220, 220, "联盟后 / Team Rocket's Castle"),
        (230, 230, "Episode RR 后 / Route 15"),
    ],
}
# Native saves shared by the three choices of the same scene. Never infer a sibling's result.
ARCHIVES = {
    "X": "X/starter-table/a2b4ea4ed63f2ab0",
    "Y": "Y/starter-table/1549742bc3a51371",
    "OR": "OR/starter-bag/990cdb08f1791a26",
    "AS": "AS/starter-bag/8cf306c0db6e6f6b",
    "SN": "Sun/bridge/fda7d9f673b9d073",
    "MN": "Moon/bridge/6a04e70d1a9d9f67",
    "US": "US/starter-grass/a2bc2d76061b52f6",
    "UM": "UM/starter-grass/90c85bb0a92cb906",
}
# These encounters have a lead, and their successful result is a paused battle.
ROUTE2 = {
    ("X", 16): "X/route2-last-step/abc349364b560eb3",
    ("Y", 16): "Y/route2-last-step/176fb8f66c5fd02c",
}
LAB_GIFTS = {(game, n): path for n in (1, 4, 7) for game, path in (
    ("X", "X/lab-battle/29d1b7be8be4c75c"), ("Y", "Y/lab-battle/f13551ba7d0dff10"))}
TRADES = {("X", 83): "X/farfetchd/e88b2662aeb1d94a", ("Y", 83): "Y/farfetchd/a120b1dde45bac96"}
HOTELS = {
    ("X", 129): "X/magikarp/14b796d0009f9231", ("Y", 129): "Y/magikarp/4e04e57722972c15",
    ("X", 133): "X/eevee/6cf71600de3daf72", ("Y", 133): "Y/eevee/7390505faf97031f",
}
TRADES.update(HOTELS)
STEEL = {("X", 208): "X/steelix/7e25c428dbead979", ("Y", 208): "Y/steelix/96e3b0d1233ea522"}
TRADES.update(STEEL)
MAKU = {("OR", 296): "OR/makuhita/627327c3287106a7", ("AS", 296): "AS/makuhita/976c33c47b8e33e5"}
TRADES.update(MAKU)
CORSOLA = {("OR", 222): "OR/corsola/a49d2d94ac355f57", ("AS", 222): "AS/corsola/114dae763ef2b6a6"}
TRADES.update(CORSOLA)
SKITTY = {("AS", 300): "AS/skitty/4f9ae6d3f27c8bf2", ("OR", 300): "OR/skitty/1f230e0f32ff91fe"}
TRADES.update(SKITTY)
BISHARP = {("X", 625): "X/bisharp/5952c5c83e224ec0", ("Y", 625): "Y/bisharp/1951fc80b3ebf73e"}
TRADES.update(BISHARP)
RALTS = {("X", 280): "X/ralts/6531d655ae197bae", ("Y", 280): "Y/ralts/8ba39664218cdb94"}
TRADES.update(RALTS)
SHAUNA = {
    ("X", "shauna-656"): "X/shauna-656/dd56826546b9d254",
    ("X", "shauna-650"): "X/shauna-650/e10e43e21de890d1",
    ("X", "shauna-653"): "X/shauna-653/12a01caa423dd968",
    ("Y", "shauna-656"): "Y/shauna-656/a9aa423d2ab429f3",
    ("Y", "shauna-650"): "Y/shauna-650/56135e46f812af0f",
    ("Y", "shauna-653"): "Y/shauna-653/6a8c4438e05ad354",
}
TRADES.update(SHAUNA)
BRIDGE = {("X", 143): "X/snorlax/36e13dc675e0e6d8", ("Y", 143): "Y/snorlax/eb349800e7a68848"}
MASCOTS = {("X", 716): "X/xerneas/d48ac7d2f5135f4e", ("Y", 717): "Y/yveltal/0d525db4525151d5"}
KALOS_LEGENDS = {
    ("X", 144): "X/bird-144/4919f2805afd2f1e",
    ("X", 145): "X/bird-145/7d322e5babc8cfe0",
    ("X", 146): "X/bird-146/7a7318f2b6fe3bd4",
    ("Y", 144): "Y/bird-144/14788e832ddb2a3e",
    ("Y", 145): "Y/bird-145/1438a5514dc2e12d",
    ("Y", 146): "Y/bird-146/96be983947a624e1",
    ("X", 150): "X/mewtwo/e5f294974e84ab18",
    ("Y", 150): "Y/mewtwo/67fe5b14d880a9e4",
    ("X", 718): "X/zygarde/d0e23b7fc9406547",
    ("Y", 718): "Y/zygarde/0f93a7347dbf67e7",
}
WURMPLE = {("AS", 265): "AS/wurmple/662406fecf0f88e7", ("OR", 265): "OR/wurmple/b6befea94db2a731"}
NAV = {("AS", 261): "AS/dexnav-east/8b7bb3fd6eaba9c7", ("OR", 261): "OR/dexnav-east/23c8b95430506613"}
TICKETS = {("AS", 381): "AS/eon-ticket/6ca42af9bda62c88", ("OR", 380): "OR/eon-ticket/99983b6434cdfd57"}
VOLTORB_SITES = {
    "AS": (
        ("AS/voltorb-1/0bca2796dad69669", 206, "93618DD5", "F8D3BFE3", "18/4/17/31/1/9"),
        ("AS/voltorb-2/cc5e19918fdde721", 207, "328062A2", "EC2F4D38", "26/14/19/0/16/14"),
        ("AS/voltorb-3/682cc98fd356d7b1", 207, "0C39BDFE", "D55440A6", "13/19/4/17/25/13"),
        ("AS/voltorb-4/c03b5b0d4bcc6439", 207, "44185C31", "61D64579", "2/8/17/2/13/2"),
    ),
    "OR": (
        ("OR/voltorb-1/87b6c2ff4e3531c3", 209, "40E63A21", "410A321F", "25/5/3/1/0/21"),
        ("OR/voltorb-2/9f74c9186d00a401", 209, "80D4C841", "90F45F4C", "27/4/13/3/11/14"),
        ("OR/voltorb-3/97a5f730b8aae566", 207, "66558981", "D15156E1", "18/12/17/28/16/26"),
        ("OR/voltorb-4/57544d6edba8af04", 207, "DBBEE7FB", "54CC3B51", "12/5/19/8/30/17"),
    ),
}
VOLTORB = {(g, 100): sites[0][0] for g, sites in VOLTORB_SITES.items()}
KECLEON_SITES = {
    "AS": [
        ("AS/kecleon-bridge/651ac4b86b986292", 64, "13CEBDD8", "134A1397", "30/25/21/8/25/3"),
        ("AS/kecleon-north/27769ee112624e83", 62, "7FE19196", "FCE9C529", "19/13/1/21/11/6"),
        ("AS/kecleon-south/8212312713094f62", 62, "97676B00", "C27E2B4D", "30/31/1/14/30/10"),
    ],
    "OR": [
        ("OR/kecleon-bridge/9dfd9425fdeb3e4b", 64, "666EE3F1", "E29177A5", "11/30/26/14/5/28"),
        ("OR/kecleon-north/3f5250e53e4d53ab", 63, "EA754C10", "6B6E4DDA", "9/4/26/5/7/25"),
        ("OR/kecleon-south/7869d3fc8aff7ae1", 63, "D5913EDD", "5165CB70", "27/4/25/27/23/11"),
    ],
}
KECLEON = {(g, 352): sites[0][0] for g, sites in KECLEON_SITES.items()}
LAVARIDGE = {("AS", "lavaridge-352"): "AS/kecleon-lavaridge/6b0a650f8ad287f8", ("OR", "lavaridge-352"): "OR/kecleon-lavaridge/9db86b88b173ae85"}
ELECTRODE_SITES = {
    "AS": [
        ("AS/electrode-1/c8a5c14e05916461", 211, "E82DB526", "6B79B10C", "11/25/14/19/22/12"),
        ("AS/electrode-2/803b8c1528e8338f", 211, "72CB759D", "66EC1536", "2/31/18/3/16/18"),
    ],
    "OR": [
        ("OR/electrode-1/c121dbc877088fcf", 213, "38899573", "8CB1B542", "27/27/22/26/3/24"),
        ("OR/electrode-2/5cabee48878dbca8", 213, "B28CBBD6", "994BE0FC", "24/5/14/15/30/10"),
    ],
}
ELECTRODE = {(g, 101): sites[0][0] for g, sites in ELECTRODE_SITES.items()}
ORIGIN = {("OR", 383): "OR/origin/cf83f07335293552", ("AS", 382): "AS/origin/86cfb87c5c4f7f48"}
SPIRITOMB = {("AS", 442): "AS/spiritomb/6d197501e53aeb67", ("OR", 442): "OR/spiritomb/68708ad5b893c570"}
WILD = {**SPIRITOMB, **ORIGIN, **ELECTRODE, **LAVARIDGE, **KECLEON, **VOLTORB, **TICKETS, **NAV, **WURMPLE, **KALOS_LEGENDS, **MASCOTS, **ROUTE2, **BRIDGE}
FOSSIL_ORDER = (696, 698, 345, 347, 138, 140, 142, 410, 408, 564, 566)
FOSSILS = {(g, n): folder for n in FOSSIL_ORDER for g, folder in (
    ("AS", "AS/fossils/6fc601428219c764"),
    ("OR", "OR/fossils/5ff116ed09b4f470"),
    ("X", "X/fossils/912ddc421a761f5f"), ("Y", "Y/fossils/dc21d88bf93d3833"))}
TOWER = {("X",448): "X/lucario/25bc973120920d3f", ("Y",448): "Y/lucario/ea7cba91dcfbcc9e"}
LAPRAS = {("X", 131): "X/lapras/c040c78e484a3841", ("Y", 131): "Y/lapras/2fdbb97ee66b1497"}
COSPLAY = {("OR", 25): "OR/cosplay/c6e18acd3040a9d8", ("AS", 25): "AS/cosplay/e424847c7bacffbc"}
LAVARIDGE_EGGS = {("OR", 175): "OR/togepi/35e125e8d80af016", ("AS", 175): "AS/togepi/7fcd0ab48c0915d2", ("OR", 360): "OR/wynaut/91b5a9f9ade9c7cc", ("AS", 360): "AS/wynaut/6458065c79ea6d60"}
ISLAND = {("AS", 380): "AS/island-story/c20426b13e6d65f2", ("OR", 381): "OR/island-story/548f52869a314f9b"}
CASTFORM = {("AS", 351): "AS/castform/351f7bdf9ed8203e", ("OR", 351): "OR/castform/3dad23f2c2b786d9"}
EXTRA = {**CASTFORM, **ISLAND, **LAVARIDGE_EGGS, **COSPLAY, **LAPRAS, **TOWER, **WILD, **TRADES, **LAB_GIFTS, **FOSSILS}
ROUTE2_RELOAD = {
    "X": ("43781D4B", "497301EC", "15/14/15/8/17/0"),
    "Y": ("59C73E9A", "270B3ED8", "20/31/31/7/24/31"),
}
TITLES = {
    "X": "00055d00", "Y": "00055e00", "OR": "0011c400", "AS": "0011c500",
    "SN": "00164800", "MN": "00175e00", "US": "001b5000", "UM": "001b5100",
}
GEN6 = PAIRS["XY"] + PAIRS["ORAS"]
DRIVER_SEEDS = {
    "SN": ("5FC4637F", {722: 291211, 725: 261833, 728: 257054}),
    "MN": ("842F3D5F", {722: 62122, 725: 54472, 728: 54544}),
    "US": ("56927882", {722: 32669, 725: 30888, 728: 29846}),
    "UM": ("1647D556", {722: 19045, 725: 19075, 728: 19078}),
}
XY_POSITIONS = {650: "80,125", 653: "160,125", 656: "240,125"}
ORAS_POSITIONS = {252: "95,115", 255: "160,133", 258: "222,114"}
# Old Y/Sun snapshots predate the independent driver logs. Keep these values paired
# with their own frames, separate from the three-step input used by the driver.
OBSERVED_OFFSETS = {
    ("AS", 442): "61 / 62 / 63",
    ("OR", 442): "61 / 62 / 63",
    ("OR", 383): "3919 / 3920",
    ("AS", 382): "3933 / 3935",
    ("AS", 222): "2 / 3",
    ("AS", "lavaridge-352"): "62 / 63",
    ("AS", 696): "82 / 83",
    ("AS", 360): "2 / 3",
    ("AS", 25): "4 / 5",
    ("AS", 261): "68 / 69 / 70 / 71",
    ("OR", 261): "68 / 71",
    ("AS", 265): "103 / 104 / 105",
    ("OR", 265): "103 / 104 / 105",
    ("X", 144): "176 / 177",
    ("X", 145): "176 / 177",
    ("X", 146): "176 / 177",
    ("Y", 144): "176 / 177",
    ("Y", 145): "176 / 177",
    ("Y", 146): "176 / 177",
    ("X", 150): "64 / 65", ("Y", 150): "64 / 65",
    ("X", 718): "62 / 63", ("Y", 718): "62 / 63",
    ("X", 280): "2 / 3",
    ("X", 625): "2 / 3",
    ("X", 131): "20 / 21",
    ("X", 448): "20 / 21",
    ("X", 208): "2 / 3",
    ("X", 129): "2 / 3", ("X", 133): "2 / 3",
    ("X", 1): "4 / 5",
    ("X", 83): "2 / 3",
    ("Y", 650): "272/272", ("Y", 653): "272/274", ("Y", 656): "322/319",
    ("X", 16): "76/77", ("Y", 16): "76/77",
}
SAMPLES = {
    ("AS", 442): ("ECL442.mt", 63, "35540EC9", "83F751C0", "30/16/0/7/6/0"),
    ("OR", 442): ("ECR442.mt", 62, "76E79F83", "99A7E31D", "8/10/16/19/3/11"),
    ("AS", 175): ("ECL175.mt", 3, "33A7F58C", "843912EC", "20/2/2/21/16/9"),
    ("OR", 175): ("ECR175.mt", 3, "B5667BB1", "E74AC6C6", "13/15/25/4/0/15"),
    ("OR", 383): ("ECR383.mt", 3920, "963481B4", "A2A0D3CA", "31/31/31/1/15/5"),
    ("AS", 382): ("ECL382.mt", 3935, "5E7E8E32", "743C025B", "31/31/31/21/5/11"),
    ("OR", 222): ("ECR222.mt", 3, "1504C39F", "B4EA8552", "31/2/13/15/31/5"),
    ("AS", 222): ("ECL222.mt", 3, "75538A93", "24B8AC19", "31/11/17/7/31/28"),
    **{(g, 101): (GAME_CODES[g] + "101.mt", *sites[0][1:]) for g, sites in ELECTRODE_SITES.items()},
    ("AS", "lavaridge-352"): ("ECL352.mt", 63, "AD3E8D8E", "E15C59BD", "11/14/16/5/0/27"),
    ("OR", "lavaridge-352"): ("ECR352.mt", 62, "7F3FC3CD", "6CF905DA", "14/11/1/17/28/31"),
    **{(g, 352): (GAME_CODES[g] + "352.mt", *sites[0][1:]) for g, sites in KECLEON_SITES.items()},
    ("AS", 300): ("ECL300.mt", 2, "8239D313", "091C614F", "4/9/13/22/9/31"),
    ("OR", 300): ("ECR300.mt", 3, "4999AB89", "BEB78F77", "13/8/23/11/12/31"),
    ("AS", 351): ("ECL351.mt", 3, "898A22E9", "73B02C90", "16/25/21/31/3/23"),
    ("OR", 351): ("ECR351.mt", 3, "953B87E7", "7903261E", "16/26/7/31/14/2"),
    **{(g, 100): (GAME_CODES[g] + "100.mt", *sites[0][1:]) for g, sites in VOLTORB_SITES.items()},
    ("AS", 381): ("ECL381.mt", 63, "229046E6", "E69A12EF", "31/1/31/10/5/31"),
    ("OR", 380): ("ECR380.mt", 63, "53620C51", "F9B67BE3", "19/0/31/31/31/1"),
    ("AS", 380): ("ECL380.mt", 2, "F1A90656", "77A96D1A", "7/8/31/31/31/17"),
    ("OR", 381): ("ECR381.mt", 3, "FBA5A0AE", "7DB47419", "12/31/21/15/31/31"),
    ("OR", 696): ("ECR696.mt", 83, "7931D166", "61C3C55B", "22/19/13/17/23/24"),
    ("OR", 698): ("ECR698.mt", 83, "230EA465", "653490E0", "3/23/30/4/5/7"),
    ("OR", 345): ("ECR345.mt", 82, "6A698FE0", "BA5679E3", "19/4/2/11/30/6"),
    ("OR", 347): ("ECR347.mt", 83, "4AEC82C9", "DE30F62B", "21/31/27/21/18/25"),
    ("OR", 138): ("ECR138.mt", 82, "66C4DECF", "78C8176D", "0/22/31/1/20/12"),
    ("OR", 140): ("ECR140.mt", 82, "90369D1C", "8DE49A6E", "31/11/6/20/1/26"),
    ("OR", 142): ("ECR142.mt", 82, "DB3B41A7", "AA579CB0", "26/19/20/30/19/31"),
    ("OR", 410): ("ECR410.mt", 83, "15226E5A", "C4C8295B", "9/31/15/1/13/2"),
    ("OR", 408): ("ECR408.mt", 83, "7379196F", "261EE0C4", "31/20/1/26/7/27"),
    ("OR", 564): ("ECR564.mt", 82, "3CA400FB", "F1662B57", "17/1/4/13/3/31"),
    ("OR", 566): ("ECR566.mt", 83, "3CA400FB", "F1662B57", "17/1/4/13/3/31"),
    ("AS", 696): ("ECL696.mt", 83, "9F7AB602", "146D7867", "17/22/26/14/24/10"),
    ("AS", 698): ("ECL698.mt", 82, "133B24A1", "DDE3A114", "4/2/8/25/14/9"),
    ("AS", 345): ("ECL345.mt", 83, "9827E07A", "8FB1FB2F", "10/3/24/24/18/30"),
    ("AS", 347): ("ECL347.mt", 83, "C20EA9C6", "F1CD4385", "2/24/11/11/13/5"),
    ("AS", 138): ("ECL138.mt", 82, "A022EE1B", "9A416A7C", "30/20/18/19/2/17"),
    ("AS", 140): ("ECL140.mt", 83, "2496AAA8", "01A772B7", "14/10/5/29/4/2"),
    ("AS", 142): ("ECL142.mt", 83, "E351FA31", "99DD425E", "22/18/3/22/8/29"),
    ("AS", 410): ("ECL410.mt", 83, "2496AAA8", "01A772B7", "14/10/5/29/4/2"),
    ("AS", 408): ("ECL408.mt", 83, "77047150", "DA4FFA62", "14/22/23/25/17/10"),
    ("AS", 564): ("ECL564.mt", 83, "C98543FA", "18CF02E3", "7/0/12/28/30/30"),
    ("AS", 566): ("ECL566.mt", 82, "3C178456", "3836A25D", "16/27/15/21/13/28"),
    ("OR", 360): ("ECR360.mt", 3, "BDDA88DF", "F30C68C9", "30/31/3/19/12/21"),
    ("AS", 360): ("ECL360.mt", 3, "E824A9A4", "E86AD09C", "31/19/6/10/10/8"),
    ("OR", 25): ("ECR25.mt", 5, "4C9EE08B", "E3A50774", "31/31/9/5/18/31"),
    ("AS", 25): ("ECL25.mt", 5, "FA778906", "EC3C25E5", "11/1/31/11/31/31"),
    ("OR", 296): ("ECR296.mt", 2, "737A84B3", "B060BDFA", "3/31/18/7/28/30"),
    ("AS", 296): ("ECL296.mt", 3, "C130C10E", "1C3A92F7", "3/31/17/2/17/24"),
    ("AS", 261): ("ECL261.mt", 69, "67CB5BD0", "AE07679E", "8/14/2/9/21/29"),
    ("OR", 261): ("ECR261.mt", 71, "269F3688", "B171B28F", "19/18/17/23/1/2"),
    ("AS", 265): ("ECL265.mt", 105, "BBA22398", "E6429CBD", "27/25/20/21/24/24"),
    ("OR", 265): ("ECR265.mt", 105, "D7A7D91C", "BCCE282D", "18/23/3/9/21/23"),
    ("X", 144): ("EKJ144.mt", 177, "18579A0E", "862D8718", "21/6/17/31/31/31"),
    ("X", 145): ("EKJ145.mt", 176, "7FFC9729", "F28A4715", "31/31/7/1/31/27"),
    ("X", 146): ("EKJ146.mt", 177, "4C436F4C", "54625CB8", "29/31/31/31/30/7"),
    ("Y", 144): ("EK2144.mt", 177, "3599542A", "A29E574E", "28/31/31/15/31/17"),
    ("Y", 145): ("EK2145.mt", 177, "A288C97B", "343B192A", "31/31/2/31/14/13"),
    ("Y", 146): ("EK2146.mt", 176, "0B974233", "CC6132BA", "2/3/31/31/31/20"),
    ("X", 150): ("EKJ150.mt", 65, "2A8E0A06", "5BEB95A5", "14/31/14/31/16/31"),
    ("Y", 150): ("EK2150.mt", 65, "083FDB86", "6E7D4C9A", "1/9/31/22/31/31"),
    ("X", 718): ("EKJ718.mt", 63, "BE48A20C", "4A6F3A37", "16/31/3/31/9/31"),
    ("Y", 718): ("EK2718.mt", 62, "1B4E2203", "5E37AC7A", "31/1/19/31/12/31"),
    ("X", 280): ("EKJ280.mt", 3, "45ACD37A", "706B91E9", "20/20/20/31/20/31"),
    ("Y", 280): ("EK2280.mt", 2, "60EC3735", "2E1200D2", "20/20/20/31/20/31"),
    ("X", "shauna-656"): ("EKJ656.mt", 3, "66D156FD", "C9FB8D01", "20/20/20/20/20/31"),
    ("X", "shauna-650"): ("EKJ650.mt", 3, "022B2C0F", "32E6FD42", "20/31/20/20/20/20"),
    ("X", "shauna-653"): ("EKJ653.mt", 3, "2A0B2871", "8F8D7608", "20/20/20/31/20/20"),
    ("Y", "shauna-656"): ("EK2656.mt", 3, "26CCAFE5", "89DC89EA", "20/20/20/20/20/31"),
    ("Y", "shauna-650"): ("EK2650.mt", 3, "F49C7ADD", "FCBDDDAD", "20/31/20/20/20/20"),
    ("Y", "shauna-653"): ("EK2653.mt", 3, "ECBA82BF", "F94F4B81", "20/20/20/31/20/20"),
    ("X", 625): ("EKJ625.mt", 3, "EB2F6774", "B3683DB9", "0/31/6/26/5/6"),
    ("Y", 625): ("EK2625.mt", 3, "81609B76", "FAE406F5", "23/31/5/11/3/0"),
    ("X", 716): ("EKJ716.mt", 221, "B8630862", "1F932ED8", "31/31/8/17/23/31"),
    ("Y", 717): ("EK2717.mt", 271, "ED803729", "7CB24F13", "31/13/1/31/31/21"),
    ("X", 131): ("EKJ131.mt", 21, "02949BC6", "7FD8CF91", "31/20/20/20/20/20"),
    ("Y", 131): ("EK2131.mt", 21, "DB77145E", "076754A7", "31/20/20/20/20/20"),
    ("X", 448): ("EKJ448.mt", 21, "B2E72F67", "CFBB4FE4", "6/25/16/25/19/31"),
    ("Y", 448): ("EK2448.mt", 21, "41ED8F06", "7C978C2B", "6/25/16/25/19/31"),
    ("X", 208): ("EKJ208.mt", 3, "20D841DF", "12C23BA5", "29/29/31/1/21/30"),
    ("Y", 208): ("EK2208.mt", 3, "A10B89DA", "94DE5FAC", "7/11/31/17/12/29"),
    ("X", 696): ("EKJ696.mt", 83, "E9C3C984", "2B3B71E0", "22/29/17/19/22/19"),
    ("X", 698): ("EKJ698.mt", 83, "D28A79E4", "6B3AC732", "28/2/28/2/17/27"),
    ("X", 345): ("EKJ345.mt", 83, "73F86068", "E684F4C5", "8/0/23/24/29/9"),
    ("X", 347): ("EKJ347.mt", 83, "F6093B04", "465436D5", "16/23/29/8/4/17"),
    ("X", 138): ("EKJ138.mt", 83, "440EA91C", "202666AE", "9/4/12/0/19/30"),
    ("X", 140): ("EKJ140.mt", 83, "44F526D2", "E9D52018", "17/31/20/14/14/16"),
    ("X", 142): ("EKJ142.mt", 83, "181FF577", "E52FB50C", "6/2/21/2/30/25"),
    ("X", 410): ("EKJ410.mt", 83, "F420B3ED", "1A5791DB", "2/3/29/2/24/9"),
    ("X", 408): ("EKJ408.mt", 83, "6576998A", "B0F9448D", "26/29/11/24/19/15"),
    ("X", 564): ("EKJ564.mt", 83, "D7FC8B52", "4C77A2DD", "13/12/0/8/3/1"),
    ("X", 566): ("EKJ566.mt", 83, "8301A3D8", "4A8FA930", "29/31/27/29/17/26"),
    ("Y", 696): ("EK2696.mt", 83, "D0D03C6E", "41B8EF97", "12/29/7/16/12/16"),
    ("Y", 698): ("EK2698.mt", 83, "719E35B3", "77132B23", "10/28/1/5/8/3"),
    ("Y", 345): ("EK2345.mt", 83, "6A41D0BB", "4A49D2E1", "3/23/4/4/15/29"),
    ("Y", 347): ("EK2347.mt", 83, "1444585F", "1D527010", "1/18/6/30/21/29"),
    ("Y", 138): ("EK2138.mt", 83, "6AE2EEFA", "6F77B897", "27/9/5/27/25/5"),
    ("Y", 140): ("EK2140.mt", 83, "9E3192B0", "C90C0B94", "23/8/5/2/11/31"),
    ("Y", 142): ("EK2142.mt", 83, "1B4482DF", "80C3BEE7", "21/11/7/21/17/13"),
    ("Y", 410): ("EK2410.mt", 83, "AC2A2661", "72F7BEC8", "10/25/4/7/17/18"),
    ("Y", 408): ("EK2408.mt", 83, "32A7CBB6", "E61513AF", "24/27/12/29/29/13"),
    ("Y", 564): ("EK2564.mt", 83, "00A871AE", "7D159FF8", "15/16/1/13/30/11"),
    ("Y", 566): ("EK2566.mt", 83, "70B61A1F", "5C24374F", "23/12/11/6/19/14"),
    ("X", 129): ("EKJ129.mt", 2, "68563190", "A7EC1A5F", "24/31/11/31/12/26"),
    ("Y", 129): ("EK2129.mt", 2, "64AE37FC", "28D513E7", "28/31/18/31/0/3"),
    ("X", 133): ("EKJ133.mt", 3, "D36854D6", "F5B5246B", "2/15/15/30/18/8"),
    ("Y", 133): ("EK2133.mt", 2, "E96B282D", "7DC5F45A", "8/3/19/4/1/28"),
    ("X", 143): ("EKJ143.mt", 63, "6AE364F7", "D04C5A5A", "28/30/0/31/14/13"),
    ("Y", 143): ("EK2143.mt", 63, "17006629", "238DAB40", "30/15/25/14/12/4"),
    ("X", 1): ("EKJ1.mt", 5, "766D00D7", "419FEADE", "26/12/13/15/23/14"),
    ("X", 4): ("EKJ4.mt", 5, "FF216C59", "34255122", "9/0/16/11/21/28"),
    ("X", 7): ("EKJ7.mt", 5, "6A13017E", "9E3B7C64", "5/8/8/13/20/9"),
    ("Y", 1): ("EK21.mt", 4, "B798EFAD", "D8D71E23", "5/8/21/16/16/17"),
    ("Y", 4): ("EK24.mt", 5, "E3899F79", "637344A2", "14/17/0/14/30/30"),
    ("Y", 7): ("EK27.mt", 4, "8E1E0AA3", "0506905C", "8/28/24/24/18/19"),
    ("X", 83): ("EKJ83.mt", 3, "3C731D68", "3B2E2383", "24/11/23/11/6/31"),
    ("Y", 83): ("EK283.mt", 3, "15C54501", "D2BCAC65", "29/16/1/10/3/31"),
    ("X", 650): ("EKJ650.mt", 280, "FA6973E2", "15743DDB", "28/2/17/7/29/1"),
    ("X", 653): ("EKJ653.mt", 274, "8917AAD6", "6C97408F", "26/0/11/27/29/23"),
    ("X", 656): ("EKJ656.mt", 320, "F4870CC4", "D153AAD2", "19/31/26/28/3/26"),
    ("X", 16): ("EKJ16.mt", 77, "7C2936CD", "725F6AE3", "15/8/17/0/15/14"),
    ("Y", 650): ("650b.mt", 272, "BD192D23", "E57E5653", "2/24/24/13/15/27"),
    ("Y", 653): ("653b.mt", 274, "7DC6364A", "DF823C8E", "15/28/28/16/24/6"),
    ("Y", 656): ("656b.mt", 319, "9FB34355", "714E7714", "13/25/11/3/18/9"),
    ("Y", 16): ("EK216.mt", 77, "A46809C5", "FD150FF5", "31/7/24/31/1/0"),
    ("OR", 252): ("ECR252.mt", 189, "AD174280", "1D52CB3B", "0/7/12/16/6/4"),
    ("OR", 255): ("ECR255.mt", 140, "31050C1E", "8A08ACCE", "2/22/27/15/7/9"),
    ("OR", 258): ("ECR258.mt", 141, "C76995A0", "8A11FAC0", "16/17/31/12/21/11"),
    ("AS", 252): ("ECL252.mt", 189, "1CB2F6C7", "8D90FDF2", "13/3/1/2/17/6"),
    ("AS", 255): ("ECL255.mt", 140, "8080BA78", "50EA5312", "5/21/21/22/26/14"),
    ("AS", 258): ("ECL258.mt", 140, "8080BA78", "50EA5312", "5/21/21/22/26/14"),
    ("SN", 722): ("snap722.sfmt", 115, "5CCF33A1", "245C1D27", "31/14/20/15/28/4"),
    ("SN", 725): ("snap725.sfmt", 107, "C27F0410", "7C9DF63D", "15/11/12/21/26/11"),
    ("SN", 728): ("snap728.sfmt", 118, "3224B107", "5390C367", "18/20/14/9/10/2"),
    ("MN", 722): ("BNE722.sfmt", 96, "3C85409F", "30CDB3D5", "25/20/22/31/20/19"),
    ("MN", 725): ("BNE725.sfmt", 97, "89B5AE68", "11B1A34D", "0/28/23/23/30/13"),
    ("MN", 728): ("BNE728.sfmt", 78, "EA8DACD7", "F2C9C6BF", "1/4/13/9/21/19"),
    ("US", 722): ("A2A722.sfmt", 11, "03CC3466", "16A90516", "21/6/29/10/29/11"),
    ("US", 725): ("A2A725.sfmt", 25, "E8EF6A3B", "22A02A27", "2/28/8/30/31/24"),
    ("US", 728): ("A2A728.sfmt", 13, "F7B1928D", "91E5E44D", "9/17/4/11/27/9"),
    ("UM", 722): ("A2B722.sfmt", 24, "070FE1A2", "3B3D2E95", "18/12/12/2/4/11"),
    ("UM", 725): ("A2B725.sfmt", 13, "31A6DEE7", "D38F2152", "18/21/17/30/22/23"),
    ("UM", 728): ("A2B728.sfmt", 13, "9FE035F5", "B447DB91", "30/22/23/27/24/9"),
}

# These two independent captures have identical MT, EC, PID and IVs. Pin the
# received records separately so swapping them also fails in the Python test.
RECORD_HASHES = {
    ("AS", 255): "1016a03d461555fc6391147f7cbdafeaba00fe8cfe094d6d2e9303de01bdfa57",
    ("AS", 258): "12fa0bc47b0264659d7d82e76a6ea7fb932761bacf30fdc4f7ac6ef89c0a1898",
}


# PKM6 source lines. These windows apply on entry, not when pressing A.
ORAS_ENTRY = {
    57: "Trackless Forest / 每小时 00–19 分",
    58: "Trackless Forest / 每小时 20–39 分",
    59: "Trackless Forest / 每小时 40–59 分",
    70: "Nameless Cavern / 20:00–20:59",
    71: "Nameless Cavern / 04:00–19:59",
    72: "Nameless Cavern / 21:00–次日 03:59",
    88: "Pathless Plain / 周三、周五、周日",
    89: "Pathless Plain / 周二、周六",
    90: "Pathless Plain / 周一、周四",
}


def stage(pair, file, line, group):
    if file.endswith("PKMW7.cs"):
        if group == "UB":
            return 80 + line, "联盟后 / " + ("UB" if line != 34 else "Necrozma")
        first = 45 if pair == "SM" else 136
        island = ("Melemele", "Akala", "Ula'ula", "Poni")[(line - first) // 9]
        return 120 + line, "Island Scan / " + island
    for i, (start, end, name) in enumerate(STAGES[pair], 1):
        if start <= line <= end:
            if pair == "ORAS" and line in ORAS_ENTRY:
                return i, ORAS_ENTRY[line]
            return i, name
    return 999, "时点待核"


def timing(pair, line, group, game):
    if pair == "ORAS" and line == 141:
        return "固拉多剧情后" if game == "OR" else "盖欧卡剧情后", "待核"
    if pair == "ORAS" and line == 142:
        return "Delta Episode 后", "待核"
    if pair == "XY" and line in (248, 249, 250):
        return "密阿雷市研究所 / 战胜博士后", "待核"
    if pair == "XY" and line == 236:
        return "7 号道路 / 吹笛后", "待核"
    if pair == "XY" and line in (276, 277):
        return "旅馆 / 同一旅客第 4 次对话（修改次数实测）", "可拒绝后再对话" if line == 276 else "待核"
    if pair == "XY" and 258 <= line <= 268:
        return "化石研究所 / 已开放复活且持有对应化石", "待核"
    if pair == "XY" and line == 226:
        return "塔顶超级进化对战后 / 12 号道路", "待核"
    if pair == "XY" and line == 227:
        return "塔顶超级进化对战后", "可拒绝后再次对话"
    if pair == "XY" and line in (284, 285, 286):
        return "联盟后 / 家门口", "可拒绝后再次对话"
    if pair == "XY" and line == 288:
        return "联盟后 / 密阿雷市", "待核"
    if pair == "XY" and line == 281:
        return "映雪市 / 持有胖丁", "待核"
    if pair == "XY" and line == 280:
        return "遥香市 / 持有爱心鱼", "待核"
    if pair == "XY" and line == 279:
        return "白檀市 / 持有掘掘兔（零徽章实测）", "待核"
    if pair == "XY" and line == 235 and (game, 16) in ROUTE2:
        return "2 号道路首次遇敌 / 捕捉教学前", "首次剧情仅一次"
    if group == "Starters" and (pair in ("SM", "USUM") or line in range(155, 158) or line in range(244, 247)):
        return "开局剧情", "剧情必选"
    if group in AUXILIARY or group == "UB":
        return "待核", "待核"
    if pair == "USUM" and line == 54:
        return "战胜究极奈克洛兹玛后", "可拒绝后返回"
    if (pair, line) in {("SM", 337), ("USUM", 53)}:
        return "成为冠军并扫描 QR 后", "待核"
    if pair == "ORAS":
        if line == 147 and (game, 261) in NAV:
            return "获得图鉴后返回 101 号道路", "待核"
        if line == 146 and (game, 265) in WURMPLE:
            return "取得最初的宝可梦后首次进入 101 号道路草丛", "待核"
        if line in (116, 145):
            return "Cave of Origin 剧情后", "待核"
        if 159 <= line <= 161:
            return "首次进入名人堂并遇见 Zinnia 后", "待核"
        if 163 <= line <= 165:
            return "Delta Episode 后且已领 Johto 御三家", "待核"
        if 167 <= line <= 169:
            return "联盟再战后且已领 Unova 御三家", "待核"
        if line in (117, 120, 121):
            return "Delta Episode 后", "待核"
    return "待核", "待核"


def array(code, key):
    match = re.search(rf"{key}\s*=\s*new\s*(?:byte)?\[\]\s*{{([^}}]*)}}", code)
    return [int(s) for s in match[1].split(",") if s.strip()] if match else []


def sample_key(game, species, group, line):
    if game in PAIRS["ORAS"] and species == 352 and int(line) == 141:
        return game, "lavaridge-352"
    # The same three species appear as both starters and postgame trades.
    if game in PAIRS["XY"] and group == "In-Game Trade" and species in XY_POSITIONS:
        return game, f"shauna-{species}"
    return game, species


def evidence(game, species, group, line):
    key = sample_key(game, species, group, line)
    wild = key in WILD
    if key in KECLEON and int(line) != 140:
        return ["待测"] + [""] * 13
    if key not in SAMPLES or group != ("Hoenn Legendary" if key in ISLAND or key in ORIGIN or key in TICKETS else "Legendary" if key in MASCOTS or key in KALOS_LEGENDS else "In-Game Gift" if key in TOWER or key in LAPRAS or key in COSPLAY or key in LAVARIDGE_EGGS or key in CASTFORM else "Fossils" if key in FOSSILS else "In-Game Trade" if key in TRADES else "Normal Stationary" if wild else "Starters"):
        return ["待测"] + [""] * 13
    archive = EXTRA.get(key, ARCHIVES[game])
    six = game in GEN6
    inputs = "等待 → 按住 A 单步 3 次 → 松开"
    if key in KALOS_LEGENDS and species in (144, 145, 146):
        version = "1.5"
        inputs = "海神之穴 → 游走结束后在触发格下方一格面朝上 → 按住方向键上单步 9 次 → 松开 → 命中暂停后自行捕捉"
    elif key in KALOS_LEGENDS:
        version = "1.5"
        location = "终结洞窟" if species == 718 else "超梦所在洞窟"
        inputs = f"{location} → 对话 → 叫声出现后{inputs} → 命中暂停后自行捕捉"
    elif key in MASCOTS:
        version = "1.5"
        inputs = f"闪焰队基地 → 再次挑战 → 正前方面朝上{inputs} → 命中暂停后自行捕捉"
    elif key in BRIDGE:
        version = "1.5"
        inputs = f"同意吹笛 → 卡比兽睁开眼睛时{inputs} → 命中暂停后自行捕捉"
    elif key in ROUTE2:
        version = "1.5"
        inputs = "第一片草丛正中走入一格，面朝上 → 按住方向键上单步 9 次 → 松开 → 命中暂停后自行捕捉"
    elif key in FOSSILS:
        version = "1.4" if game in PAIRS["ORAS"] else "1.5"
        inputs = f"选择对应化石 → 研究员返回后说出名字时{inputs}"
    elif key in LAB_GIFTS:
        version = "1.5"
        inputs = f"下屏 ({80 + 80 * ((species - 1) // 3)},125) → A → 确认 → 博士念名字时{inputs}"
    elif key in HOTELS:
        version = "1.5"
        guest = "登山男 / 暴鲤龙" if species == 129 else "女仆 / 掘掘兔"
        inputs = f"旅馆 {guest} → 队伍第 2 位 → 确认 → 最后一句对话{inputs}"
    elif key in LAVARIDGE:
        version = "1.4"
        inputs = "釜炎镇温泉 → 面朝上调查 → 选择是 → 「おそいかかってきた！」 → 按住 A 单步 5 次 → 松开 → 命中暂停后自行捕捉"
    elif key in KECLEON:
        version = "1.4"
        inputs = "120 号道路桥上与大吾对话，桥北和南段向上调查 → 选择是 → 「おそいかかってきた！」 → 按住 A 单步 3 次 → 松开 → 命中暂停后自行捕捉"
    elif key in ELECTRODE:
        version = "1.4"
        inputs = "基地房间 → 站在目标下方面朝上（上排需先拾取下方道具） → 按住 A 单步 5 次 → 松开 → 命中暂停后自行捕捉"
    elif key in VOLTORB:
        version = "1.4"
        inputs = "New Mauville / 1–4 → 站在球的右侧面朝左 → 按 A → 命中暂停后自行捕捉"
    elif key in SPIRITOMB:
        version = "1.4"
        inputs = f"海紫堇 → 「……」按 A → 「ユラーッ！」{inputs} → 命中暂停后自行捕捉"
    elif key in ORIGIN:
        version = "1.4"
        inputs = f"觉醒祠最深处平台前端正中间，面朝上{inputs} → 等待剧情 → 命中暂停后自行捕捉"
    elif key in TICKETS:
        version = "1.4"
        inputs = f"南方孤岛瀑布前 → A → 叫声对话框{inputs} → 命中暂停，自行捕捉"
    elif key in CASTFORM:
        version = "1.4"
        inputs = f"天气研究所二楼 → A 对话 → A → 「ポワルンを　もらった！」 → 按住 A 单步 {5 if game == 'OR' else 3} 次 → 松开"
    elif key in ISLAND:
        version = "1.4"
        inputs = f"南方孤岛向上走 → 双打选择地震{'，再用火花' if game == 'OR' else ''} → 「てもちに　くわわった！」{inputs}"
    elif key in LAVARIDGE_EGGS:
        version = "1.4"
        inputs = f"釜炎镇沙浴旁 → 与婆婆对话 → はい → 「タマゴを　もらった！」{inputs}"
    elif key in COSPLAY:
        version = "1.4"
        inputs = f"秋叶镇会场 → 向右一格 → A × 10 → 「ゆうしょう　まちがいなし！」{inputs}"
    elif key in LAPRAS:
        version = "1.5"
        inputs = f"12 号道路 → 面向路牌旁男子 → A × 5 → 「わかった」{inputs}"
    elif key in TOWER:
        version = "1.5"
        inputs = f"战后拒绝 → 面向路卡利欧 → A × 4 → 「はい」{inputs}"
    elif key in SHAUNA:
        version = "1.5"
        inputs = f"家门口 → 莎娜 → 选择队伍第 2 位 → 确认 → 「やった！」{inputs}"
    elif key in RALTS:
        version = "1.5"
        inputs = f"密阿雷市 → 卡露妮 → 选择队伍第 2 位 → 确认 → 再翻一页{inputs}"
    elif key in BISHARP:
        version = "1.5"
        inputs = f"映雪市民居 → 选择队伍第 2 位的胖丁 → 确认 → 最后一句对话{inputs}"
    elif key in STEEL:
        version = "1.5"
        inputs = f"遥香市宝可梦中心 → 选择队伍第 2 位的爱心鱼 → 确认 → 最后一句对话{inputs}"
    elif key in SKITTY:
        version = "1.4"
        inputs = f"茵郁市宝可梦中心右侧树屋 → 选择队伍第 2 位的晃晃斑 → 确认 → 跳过「ありがとう！！」 → 按住 A 单步 {5 if game == 'OR' else 3} 次 → 松开"
    elif key in CORSOLA:
        version = "1.4"
        inputs = "暮水镇东南民宅 → 选择队伍第 2 位的美丽花 → 确认 → 停在「じゃあ　こうかん　しよっか！」 → 按住 A 单步 5 次 → 松开"
    elif key in MAKU:
        version = "1.4"
        inputs = f"卡那兹市道馆东侧民宅 → 与男孩交谈 → 选择懒人獭（队伍第 2 位） → 确认 → 「でへへ！」{inputs}"
    elif key in TRADES:
        version = "1.5"
        inputs = f"登山男 → 选择队伍第 2 位的掘掘兔 → 确认 → 最后一句对话{inputs}"
    elif game in PAIRS["XY"]:
        version = "1.5"
        inputs = f"下屏 ({XY_POSITIONS[species]}) → A → {inputs}"
    elif key in NAV:
        version = "1.4"
        inputs = "向上两格 → 小遥喊「こっちこっち！」时按 A 单步 3 次 → 松开 → 命中暂停后继续对话，轻推摇杆向左再向上潜行"
    elif key in WURMPLE:
        version = "1.4"
        inputs = "101 号道路初次遇敌前 → 左侧草丛右边面朝左 → 按住方向键左单步 36 次 → 松开 → 命中暂停"
    elif game in PAIRS["ORAS"]:
        version = "1.4"
        inputs = f"背包 A → 下屏 ({ORAS_POSITIONS[species]}) → A → 「はい」{inputs}"
    else:
        version = "1.2"
        if game in PAIRS["USUM"]:
            inputs = f"选择「是」→ 抱起后在「决定选{NAMES[species - 1]}！」{inputs}"
        inputs += " → 昵称 B"
    snapshot, sample_offset, ec, pid, iv = SAMPLES[key]
    return ["实测遇敌" if wild else "实测样本", version, "日语" if six else "简体中文",
            OBSERVED_OFFSETS.get(key, str(sample_offset)), "MT" if six else "SFMT", inputs,
            archive, f"{species}.png" if six else f"{species}-wait.png",
            snapshot, str(sample_offset), ec, pid, iv,
            f"{archive}/{species}"]


COLUMNS = ["ID", "版本", "游戏代码", "组", "范围", "顺序", "剧情参考", "最早领取", "可延后", "分类", "编号", "宝可梦",
           "Forme", "Location", "Rate", "Delay", "DelayType", "Unstable", "NPC", "Gift", "NumOfPkm", "来源",
           "状态", "更新", "语言", "实测偏移值", "RNG", "按键", "实验室目录", "等待截图",
           "RNG 快照", "样本偏移值", "EC", "PID", "个体值", "独立验收目录"]


def generate(source):
    result = []
    for file, digest in FILES.items():
        content = (source / file).read_text(encoding="utf8")
        if hashlib.sha256(content.encode()).hexdigest() != digest:
            raise ValueError(f"{file} changed. Review branch and story line mappings before regenerating.")
        pair = group = None
        for line, raw in enumerate(content.splitlines(), 1):
            code = raw.partition("//")[0]
            if part := re.search(r"Species_(\w+) =", code):
                pair = part[1]
            if label := re.search(r'Text = "([^"]+)"', code):
                group = label[1]
            if pair not in PAIRS or "new PKM" not in code or "Conceptual" in code:
                continue
            fields = {k: v.strip() for k, v in re.findall(r"(\w+)\s*=\s*([^,}]+)", code)}
            species = int(fields["Species"])
            versions = PAIRS[pair]
            if "Version" in fields:
                game = fields["Version"].split(".")[-1]
                if game not in versions:
                    raise ValueError(raw)
                versions = [game]
            locations, rates = array(code, "Location"), array(code, "Rate")
            if rates and len(locations) != len(rates):
                raise ValueError(raw)
            if file.endswith("PKMW7.cs") and not locations:
                raise ValueError(raw)
            order, phase = stage(pair, file, line, group)
            for game in versions:
                for i, location in enumerate(locations or [""]):
                    key = f"{game}-{Path(file).stem}-{line}" + (f"-{location}" if location else "")
                    scope = "辅助" if group in AUXILIARY else "野生 UB" if group == "UB" else "定点与礼物"
                    values = [key, game, GAME_CODES[game], pair, scope, order, phase, *timing(pair, line, group, game),
                              group, species, NAMES[species - 1],
                              fields.get("Forme", ""), location, rates[i] if rates else "",
                              *[fields.get(k, "") for k in ("Delay", "DelayType", "Unstable", "NPC", "Gift", "NumOfPkm")],
                              f"{file}#{line}", *evidence(game, species, group, line)]
                    result.append(dict(zip(COLUMNS, map(str, values), strict=True)))
    return sorted(result, key=lambda r: (ORDER.index(r["版本"]), int(r["顺序"]),
                                         int(r["来源"].split("#")[1])))


def validate(rows, verify_files, verify_drivers=False):
    if len(set(r["ID"] for r in rows)) != len(rows):
        raise ValueError("Duplicate encounter ID")
    seen = set()
    verified_logs = 0
    counts = {}
    references = json.loads((ROOT / "tests/ctr-starter-reference.json").read_text(encoding="utf-8-sig"))
    ref = {(r["game"], r.get("scene", r["species"])): r for r in references["scenes"]}
    previous = (-1, -1)
    for r in rows:
        game, species = r["版本"], int(r["编号"])
        order = ORDER.index(game), int(r["顺序"])
        if order < previous:
            raise ValueError(f"Out of order at {r['ID']}")
        previous = order
        counts[game] = counts.get(game, 0) + 1
        if (game not in PAIRS[r["组"]] or not 1 <= species <= len(NAMES) or
                NAMES[species - 1] != r["宝可梦"] or GAME_CODES[game] != r["游戏代码"]):
            raise ValueError(r["ID"])
        file, line = r["来源"].split("#")
        expected = f"{game}-{Path(file).stem}-{line}" + ("-" + r["Location"] if r["Location"] else "")
        if expected != r["ID"] or file not in FILES:
            raise ValueError(r["ID"])
        if stage(r["组"], file, int(line), r["分类"]) != (int(r["顺序"]), r["剧情参考"]):
            raise ValueError(f"Story stage mismatch at {r['ID']}")
        if timing(r["组"], int(line), r["分类"], game) != (r["最早领取"], r["可延后"]):
            raise ValueError(f"Timing mismatch at {r['ID']}")
        if r["范围"] != "辅助" and r["顺序"] == "999":
            raise ValueError(f"Story stage missing at {r['ID']}")
        if [r[k] for k in COLUMNS[COLUMNS.index("状态"):]] != evidence(game, species, r["分类"], line):
            raise ValueError(r["ID"])
        if r["状态"] == "待测":
            continue
        key = sample_key(game, species, r["分类"], line)
        if key in seen:
            raise ValueError(r["ID"])
        configured = ref[r["游戏代码"], key[1]]
        wild = (game, species) in WILD
        if key in WURMPLE and (r["更新"] != "1.4" or "方向键左单步 36 次" not in r["按键"]
                                or configured.get("level") != 3 or not configured.get("shiny_locked")):
            raise ValueError(f"Wrong Route 101 instructions at {r['ID']}")
        if (game, species) in BRIDGE and (r["来源"] != "Gen6/PKM6.cs#236" or configured["level"] != 15 or not configured["shiny_locked"]):
            raise ValueError(r["ID"])
        if (game, species) in ROUTE2 and (r["来源"] != "Gen6/PKM6.cs#235" or configured.get("level") != 3
                     or configured.get("ability") != 1 or configured.get("shiny_locked") is not True):
            raise ValueError(f"Unexpected Route 2 reference at {r['ID']}")
        if (int(r["Delay"] or 0) != configured["delay"] or int(r["DelayType"] or 0) != configured.get("delay_type", 0)
                or int(r["NPC"] or 0) != configured.get("npc", 0)
                or (r["Unstable"] == "true") != configured.get("unstable", False)):
            raise ValueError(f"Reference mismatch at {r['ID']}")
        seen.add(key)
        if verify_drivers:
            for site in acceptance_entries(r):
                verify_driver(LAB / site["独立验收目录"], species, game, key)
                verified_logs += 1
        if verify_files:
            folder = LAB / r["实验室目录"]
            meta = json.loads((folder / "save.json").read_text(encoding="utf-8-sig"))
            digest = hashlib.sha256((folder / "main").read_bytes()).hexdigest()
            if digest != meta["sha256"] or digest[:16] != folder.name:
                raise ValueError(f"Save hash mismatch at {folder}")
            verify_scene(meta, game, folder, species, key)
            if not (folder / r["等待截图"]).read_bytes().startswith(b"\x89PNG\r\n\x1a\n"):
                raise ValueError(r["ID"])
            if not (folder / r["RNG 快照"]).stat().st_size:
                raise ValueError(r["ID"])
            verify_log(folder, species, r)
            if key in VOLTORB or key in KECLEON or key in ELECTRODE:
                for site in list(acceptance_entries(r))[1:]:
                    extra = LAB / site["实验室目录"]
                    verify_recording(extra, species, site)
            # Newer scenes keep a single state per choice under the driver folder.
            states = folder / str(species) if key in EXTRA or game in PAIRS["USUM"] else folder
            if (wild or game != "Y") and not (states / f"{species}.cst").stat().st_size:
                raise ValueError(r["ID"])
    if (seen != set(SAMPLES) or counts != EXPECTED or
            {(GAME_CODES[g], n) for g, n in seen} != set(ref) or len(ref) != len(references["scenes"])):
        raise ValueError((seen, counts))
    for species, group, versions in [
        (716, "Legendary", ["X"]), (717, "Legendary", ["Y"]),
        (380, "Hoenn Legendary", ["OR", "AS", "UM"]), (381, "Hoenn Legendary", ["OR", "AS", "US"]),
        (383, "Hoenn Legendary", ["OR", "US"]), (382, "Hoenn Legendary", ["AS", "UM"]),
        (801, "Legendary", ["SN", "MN"]), (801, "Alola Legendary", ["US", "UM"]),
        (798, "UB", ["SN"] * 3), (797, "UB", ["MN"] * 2),
        (806, "UB", ["US"]), (805, "UB", ["UM"]),
    ]:
        actual = [r["版本"] for r in rows if int(r["编号"]) == species and r["分类"] == group]
        if actual != versions:
            raise ValueError((species, group, actual, versions))
    print(len(rows), counts, "samples", len(seen))
    if verify_drivers:
        print("verified driver logs", verified_logs)


def acceptance_entries(row):
    game = row["版本"]
    if row["来源"] == "Gen6/PKM6.cs#141" and int(row["编号"]) == 352:
        yield dict(row, 宝可梦=f"{row['宝可梦']}（釜炎镇）")
        return
    if (game, int(row["编号"])) in KECLEON and row["来源"] == "Gen6/PKM6.cs#140":
        for label, (path, offset, ec, pid, iv) in zip(("桥上", "桥北", "南段"), KECLEON_SITES[game], strict=True):
            steps = "5" if game == "OR" else "3（重试 5）"
            inputs = row["按键"].replace("单步 3 次", f"单步 {steps} 次") if label == "桥北" else row["按键"]
            yield dict(row, 按键=inputs, 宝可梦=f"{row['宝可梦']}（{label}）", 实验室目录=path, 独立验收目录=path + "/352",
                       实测偏移值=str(offset), 样本偏移值=str(offset), EC=ec, PID=pid, 个体值=iv)
        return
    if (game, int(row["编号"])) in ELECTRODE:
        labels = ("左上", "右下") if game == "AS" else ("右上", "左下")
        for label, (path, offset, ec, pid, iv) in zip(labels, ELECTRODE_SITES[game], strict=True):
            yield dict(row, 宝可梦=f"{row['宝可梦']}（{label}）", 实验室目录=path, 独立验收目录=path + "/101",
                       实测偏移值=str(offset), 样本偏移值=str(offset), EC=ec, PID=pid, 个体值=iv)
        return
    if (game, int(row["编号"])) not in VOLTORB:
        yield row
        return
    for i, (path, offset, ec, pid, iv) in enumerate(VOLTORB_SITES[game], 1):
        yield dict(row, 宝可梦=f"{row['宝可梦']} {i}", 实验室目录=path, 独立验收目录=path + "/100",
                   实测偏移值=str(offset), 样本偏移值=str(offset), EC=ec, PID=pid, 个体值=iv)


def verify_scene(meta, game, folder, species, key):
    archive = EXTRA.get(key, ARCHIVES[game])
    if key in KECLEON:
        archive = next(a for a, *_ in KECLEON_SITES[game] if a.endswith("/" + meta["sha256"][:16]))
    if key in ELECTRODE:
        archive = next(a for a, *_ in ELECTRODE_SITES[game] if a.endswith("/" + meta["sha256"][:16]))
    if key in VOLTORB:
        archive = next(a for a, *_ in VOLTORB_SITES[game] if a.endswith("/" + meta["sha256"][:16]))
    title, scene, _ = archive.split("/")
    if (meta["game"] != title or meta["scene"] != scene or meta["title"].lower() != TITLES[game]
            or meta["language"] != (1 if game in GEN6 else 9)):
        raise ValueError(f"Unexpected scene at {folder}")
    if key in FOSSILS:
        expected = (2, 287, 225, 459, 2) if game in PAIRS["ORAS"] else (2, 49, 369, 261, 3)
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != expected:
            raise ValueError(f"Wrong fossil position or party at {folder}")
    elif key in LAB_GIFTS:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (2, 85, 81, 171, 3):
            raise ValueError(f"Wrong lab position or party at {folder}")
    elif key in HOTELS:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"]) != (2, 18, 171, 405 if species == 129 else 387):
            raise ValueError(f"Wrong hotel position or party at {folder}")
    elif key in LAVARIDGE:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (2, 9, 1503, 2403, 74):
            raise ValueError(f"Wrong Lavaridge position at {folder}")
    elif key in KECLEON:
        pos = {"kecleon-bridge": (1917, 2169, 2), "kecleon-north": (2115, 2079, -52), "kecleon-south": (2259, 3195, 2)}
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (2, 48, *pos[scene]):
            raise ValueError(f"Wrong Route 120 position at {folder}")
    elif key in ELECTRODE:
        i = int(scene[-1]) - 1
        pos = (97, 513 + i*18) if game == "AS" else (174, 261 - i*18)
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (2, *pos, 909 + i*18, 2):
            raise ValueError(f"Wrong hideout position at {folder}")
    elif key in VOLTORB:
        i = int(scene[-1]) - 1
        x, y = ((243, 369), (459, 405), (531, 405), (567, 135))[i]
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (2, 139, x, y, 2):
            raise ValueError(f"Wrong New Mauville position at {folder}")
        raw = (folder / "main").read_bytes()
        if raw[0x1406:0x1408] != bytes((2, 0)) or raw[0x14CF0 + (927+i)//8] & (1 << ((927+i)%8)):
            raise ValueError(f"Wrong ball at {folder}")
    elif key in SPIRITOMB:
        raw = (folder / "main").read_bytes()
        if ((meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (2, 155, 27, 423, -202)
                or raw[0x1406] != 3 or raw[0x14CF0 + 37] & 224 != 32 or not raw[0x14CF0 + 115] & 4):
            raise ValueError(f"Wrong Sea Mauville save at {folder}")
    elif key in ORIGIN:
        flag = 743 if game == "AS" else 744
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (2, 121 if game == "AS" else 122, 387, 387, -142 if game == "AS" else -70):
            raise ValueError(f"Wrong Cave of Origin position at {folder}")
        if (folder / "main").read_bytes()[0x14CF0 + flag//8] & (1 << (flag%8)):
            raise ValueError(f"Cave of Origin encounter missing at {folder}")
    elif key in TICKETS:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (2, 215, 369, 333, 38):
            raise ValueError(f"Wrong Eon Ticket position at {folder}")
        if (folder / "main").read_bytes()[0x14B50:0x14B52] != bytes((1, 0)):
            raise ValueError(f"Wrong Eon Ticket progress at {folder}")
    elif key in CASTFORM:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (2, 393, 153, 297, 2):
            raise ValueError(f"Wrong Weather Institute position at {folder}")
    elif key in ISLAND:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (2, 215, 369, 603, 38):
            raise ValueError(f"Wrong Southern Island approach at {folder}")
        if (folder / "main").read_bytes()[0x14B4E:0x14B52] != bytes((2, 0, 0, 0)):
            raise ValueError(f"Wrong Southern Island progress at {folder}")
    elif key in LAVARIDGE_EGGS:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (2, 9, 1629, 2529, 74):
            raise ValueError(f"Wrong egg position at {folder}")
        raw = (folder / "main").read_bytes()
        first, second, story = [bool(raw[0x14CF0+i//8] & (1 << (i%8))) for i in (147, 187, 301)]
        if second or first != (species == 175) or (species == 175 and not story):
            raise ValueError(f"Wrong Lavaridge egg at {folder}")
    elif key in COSPLAY:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"]) != (2, 242, 423, 261):
            raise ValueError(f"Wrong Contest Hall at {folder}")
        if (folder / "main").read_bytes()[0x14BB2:0x14BB4] != bytes((1, 0)):
            raise ValueError(f"Wrong contest progress at {folder}")
    elif key in LAPRAS:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"]) != (2, 270, 9675, 9135):
            raise ValueError(f"Wrong Route 12 position or party at {folder}")
    elif key in TOWER:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"]) != (2, 182, 423, 279):
            raise ValueError(f"Wrong tower position or party at {folder}")
    elif key in SHAUNA:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"]) != (2, 0, 8415, 10809):
            raise ValueError(f"Wrong Shauna position or party at {folder}")
        if int.from_bytes((folder / "main").read_bytes()[0x14A60:0x14A62], "little") != (656, 650, 653).index(species):
            raise ValueError(f"Wrong starter branch at {folder}")
    elif key in RALTS:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"]) != (2, 125, 135, 81):
            raise ValueError(f"Wrong cafe position or party at {folder}")
    elif key in BISHARP:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"]) != (2, 229, 207, 135):
            raise ValueError(f"Wrong Snowbelle position or party at {folder}")
    elif key in STEEL:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"]) != (2, 159, 297 if game == "X" else 279, 441):
            raise ValueError(f"Wrong Cyllage position or party at {folder}")
    elif key in SKITTY:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"]) != (2, 303, 153, 225):
            raise ValueError(f"Wrong Fortree trade at {folder}")
    elif key in CORSOLA:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"]) != (2, 256, 189, 99):
            raise ValueError(f"Wrong Pacifidlog trade at {folder}")
    elif key in MAKU:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"]) != (2, 296, 351, 297):
            raise ValueError(f"Wrong Makuhita trade position at {folder}")
    elif key in TRADES:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (2, 60, 117, 63, 3):
            raise ValueError(f"Wrong trade position or party at {folder}")
    elif key in KALOS_LEGENDS:
        if species in (144, 145, 146):
            raw = (folder / "main").read_bytes()
            if (int.from_bytes(raw[0x17E1C:0x17E1E], "little") & 1023 != species
                    or raw[0x17E23] >> 4 != 2 or raw[0x14BCC:0x14BCE] != bytes((1, 0))
                    or meta["z"] != -51):
                raise ValueError(f"Wrong roamer at {folder}")
        position = {144: (2, 351, 333, 333), 145: (2, 351, 333, 333), 146: (2, 351, 333, 333), 718: (2, 346, 765, 621), 150: (2, 319, 351, 315)}
        if (meta["party"], meta["map_id"], meta["x"], meta["y"]) != position[species]:
            raise ValueError(f"Wrong cave position or party at {folder}")
    elif key in MASCOTS:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"]) != (2, 341, 711, 747):
            raise ValueError(f"Wrong Team Flare HQ position or party at {folder}")
    elif key in BRIDGE:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (2, 264, 10719, 9243, 2):
            raise ValueError(f"Wrong bridge position or party at {folder}")
    elif key in NAV:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (1, 23, 1899, 2403, 2):
            raise ValueError(f"Wrong DexNav position at {folder}")
    elif key in WURMPLE:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (1, 23, 1719, 2691, 2):
            raise ValueError(f"Wrong Route 101 position at {folder}")
    elif key in ROUTE2:
        if meta["party"] < 1 or (meta["map_id"], meta["x"], meta["y"], meta["z"]) != (259, 8289, 8649, 72):
            raise ValueError(f"Wrong Route 2 position or missing lead at {folder}")
    elif meta["name"] not in ("HAKU", "ＨＡＫＵ") or meta["gender"] != 0 or meta["party"] != 0:
        raise ValueError(f"Unexpected starter scene at {folder}")


def verify_driver(folder, species, game, key):
    for name in ("main", "wait.png", f"{species}.cst", "driver.log", "save.json", "复测说明.txt"):
        path = folder / name
        if not path.is_file() or not path.stat().st_size:
            raise ValueError(f"Missing or empty driver evidence at {path}")
    meta = json.loads((folder / "save.json").read_text(encoding="utf-8-sig"))
    verify_scene(meta, game, folder, species, key)
    if meta["species"] != species:
        raise ValueError(f"Unexpected species at {folder}")
    if meta["sha256"] != meta["files"]["main"] or meta["sha256"][:16] != folder.parent.name:
        raise ValueError(f"Wrong source save at {folder}")
    for name in ("main", "wait.png", f"{species}.cst", "driver.log", "复测说明.txt"):
        path = folder / name
        digest = hashlib.sha256()
        with path.open("rb") as stream:
            for chunk in iter(lambda: stream.read(1024 * 1024), b""):
                digest.update(chunk)
        if digest.hexdigest() != meta["files"][name]:
            raise ValueError(f"Changed evidence at {path}")
    with (folder / f"{species}.cst").open("rb") as f:
        if f.read(4) != b"CST\x1b" or int.from_bytes(f.read(8), "little") != int("00040000" + meta["title"], 16):
            raise ValueError(f"Wrong game in state at {folder}")
    log = (folder / "driver.log").read_text(encoding="utf-8-sig")
    if not log.startswith(f"species {species} TID {meta['TID']} SID {meta['SID']} "):
        raise ValueError(f"Trainer mismatch at {folder}")
    if game in DRIVER_SEEDS:
        seed, frames = DRIVER_SEEDS[game]
        if log.splitlines()[1] != f"Seed {seed} advances {frames[species]}":
            raise ValueError(f"Unexpected driver Seed or frame at {folder}")
    if log.count("distance after restore 0") < 3 or "cancelled" not in log:
        raise ValueError(f"Missing rollback checks at {folder}")
    trial, attempts = log.split("\nhit EC ")
    predicted = attempts.splitlines()[0]
    action = "遇敌" if (game, species) in WILD else "实收"
    if (not attempts.rstrip().endswith(f"hit=True paused=True actual={meta['frame']}") or
            attempts.splitlines()[-2] != f"{action}  {meta['frame']}   EC {predicted}" or
            not re.search(r"hit=False paused=True actual=\d+\ndistance after restore 0\ncancel EC", trial)):
        raise ValueError(f"Outcome mismatch at {folder}")
    for marker in ("hit=True paused=True", "hit=False paused=True", "distance after restore 0"):
        if not re.search(r"(?<!\S)" + re.escape(marker) + r"(?!\S)", log):
            raise ValueError(f"Missing '{marker}' in {folder / 'driver.log'}")


def verify_log(folder, species, row):
    if sample_key(row["版本"], species, row["分类"], row["来源"].split("#")[1]) in EXTRA or row["版本"] not in ("Y", "SN"):
        verify_recording(folder, species, row)
        return
    y = row["版本"] == "Y"
    if y:
        name = "ctr-trial.log"
    else:
        name = "sun-replay.log" if species == 722 else f"sun-{species}.log"
    log = (folder / name).read_text(encoding="utf-8-sig").lower().splitlines()
    values = row["个体值"].replace("/", ", ")
    result = f"{species} 0x{row['EC']} 0x{row['PID']} [{values}]".lower()
    offset = row["样本偏移值"]
    marker = f"ec offset {offset} pid " if y else f"'{offset}', '{row['EC']}'".lower()
    matches = [i for i, entry in enumerate(log[:-1]) if result in entry and marker in log[i + 1]]
    if not matches or (species == 722 and len(matches) != 2):
        raise ValueError(f"Missing result in {name} for {species}")
    if species == 653:
        retry = (folder / "ctr-retry.log").read_text(encoding="utf-8-sig").lower()
        if (re.findall(r"ec offset (\d+) pid", retry) != ["272"] * 4 + ["274"]
                or "653 0xbc18d682 0xa4b04351 [6, 15, 22, 4, 22, 6]" not in retry
                or not re.search(r"target reached try5 \d+ paused", retry)):
            raise ValueError("Missing Y retry evidence")


def verify_recording(folder, species, row):
    wild = (row["版本"], species) in WILD
    prefix = folder.parents[1].name + {129: "fish", 133: "maid", 143: "snor", 16: "pidgey", 83: "door", 208: "steel", 625: "bish", 280: "ral", 448: "luca", 131: "lap", 716: "leg", 717: "leg", 718: "zy", 150: "mew", 144: "144", 145: "145", 146: "146"}.get(species, "")
    if row["实验室目录"].split("/")[1].startswith("shauna-"):
        prefix += f"sha{species}"
    if (row["版本"], species) in FOSSILS:
        prefix += "fossil"
    if (row["版本"], species) in LAB_GIFTS:
        prefix += "lab"
    suffixes = ("Title", "ReloadBattle" if (row["版本"], species) in LAB_GIFTS else "Reload")
    if (row["版本"], species) in FOSSILS and row["版本"] in PAIRS["ORAS"]:
        suffixes = ("Reload", "Menu")
    if (row["版本"], species) in KECLEON or (row["版本"], species) in CASTFORM or (row["版本"], species) in ISLAND or (row["版本"], species) in COSPLAY or (row["版本"], species) in LAVARIDGE_EGGS:
        prefix += str(species)
        suffixes = ("Reload", "Before", "Wait", "Hit")
    if (row["版本"], species) in SKITTY:
        suffixes = ("skittyRoom", "skittyYes", "300Wait", "300Hit")
    if (row["版本"], species) in CORSOLA:
        suffixes = ("corsolaRoom", "corsolaYes", "222Wait", "222Hit")
    if (row["版本"], species) in MAKU:
        suffixes = ("makuRoom", "makuYes", "296Wait", "296Hit")
    if (row["版本"], species) in SPIRITOMB:
        prefix += str(species)
        suffixes = ("Room", "Wait", "Hit", "Battle")
    if (row["版本"], species) in ELECTRODE or (row["版本"], species) in VOLTORB or (row["版本"], species) in ORIGIN or (row["版本"], species) in TICKETS:
        prefix += str(species)
        suffixes = ("Reload", "Wait", "Hit")
    if (row["版本"], species) in NAV:
        prefix += str(species)
        suffixes = ("Reload", "Wait", "Hit")
        if (folder / "battle.pk").read_bytes() != (folder / row["RNG 快照"]).with_suffix(".pk").read_bytes():
            raise ValueError(f"Different battle data at {folder}")
    if (row["版本"], species) in WURMPLE:
        prefix += str(species)
        suffixes = ("Wait", "Hit")
    for suffix in suffixes:
        screenshot = folder / f"{prefix}{suffix}.png"
        if not screenshot.read_bytes().startswith(b"\x89PNG\r\n\x1a\n"):
            raise ValueError(f"Invalid screenshot at {screenshot}")
    if row["版本"] in PAIRS["USUM"]:
        wait = (folder / row["等待截图"]).read_bytes()
        yes = (folder / f"{species}-yes.png").read_bytes()
        if wait == yes or wait != (folder / str(species) / "wait.png").read_bytes():
            raise ValueError(f"Wrong USUM waiting screen at {folder} for {species}")
    log = (folder / str(species) / "driver.log").read_text(encoding="utf-8-sig")
    snapshot = folder / row["RNG 快照"]
    if row["RNG"] == "MT":
        data = snapshot.read_bytes()
        if len(data) != 2504 or f"MT {data[:16].hex('-').upper()}\n" not in log:
            raise ValueError(f"Wrong MT snapshot at {snapshot}")
    elif snapshot.stat().st_size != 2500:
        raise ValueError(f"Wrong SFMT snapshot at {snapshot}")
    result = snapshot.with_suffix(".pk").read_bytes()
    if len(result) != 232 or int.from_bytes(result[:4], "little") != int(row["EC"], 16):
        raise ValueError(f"Wrong received EC at {folder} for {species}")
    expected_hash = RECORD_HASHES.get((row["版本"], species))
    if expected_hash and hashlib.sha256(result).hexdigest() != expected_hash:
        raise ValueError(f"Wrong received record at {folder} for {species}")
    prediction = f"EC {row['EC']}   PID {row['PID']}   {row['个体值']}"
    offset = row["样本偏移值"]
    action = "遇敌" if wild else "实收"
    if (f"hit {prediction}\n" not in log or not log.rstrip().endswith(
            f"{action}  {offset}   {prediction}\nhit=True paused=True actual={offset}")):
        raise ValueError(f"Wrong driver sample at {folder} for {species}")
    if (row["版本"], species) in ROUTE2:
        verify_route2_reload(folder, row["版本"])


def verify_route2_reload(folder, game):
    # A second MT read after a native reload. Only Y also has a caught record.
    prefix = GAME_CODES[game] + "-r2-reload"
    ec, pid, iv = ROUTE2_RELOAD[game]
    log = (folder / f"{prefix}.log").read_text(encoding="utf-8-sig")
    data = (folder / f"{prefix}.mt").read_bytes()
    index = int.from_bytes(data[4:8], "little")
    if (len(data) != 2504 or not log.splitlines()[0].endswith(f" index {index}")
            or f"EC {ec}   PID {pid}   {iv}\nprediction 76 {ec} {pid} {iv}\n" not in log
            or not log.rstrip().endswith(" 16 event 0")):
        raise ValueError(f"Missing {game} Route 2 native encounter")
    records = [f"{prefix}-81FF744.pk"]
    if game == "Y":
        records.append("EK2-r2-caught.pk")
    for name in records:
        pk = (folder / name).read_bytes()
        if len(pk) != 232 or int.from_bytes(pk[:4], "little") != int(ec, 16):
            raise ValueError(f"Wrong Route 2 record at {name}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, help="require the specified 3DSRNGTool source directory")
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--write", action="store_true")
    mode.add_argument("--check", action="store_true", help="check CSV only, independent of local checkout")
    parser.add_argument("--evidence", action="store_true", help="also check lab saves and wait screenshots")
    parser.add_argument("--drivers", action="store_true", help="also check independent driver folders and logs")
    args = parser.parse_args()
    if args.check and args.source:
        parser.error("--check cannot be combined with --source")
    if args.write or args.source or (not args.check and SOURCE.exists()):
        rows = generate(args.source or SOURCE)
        validate(rows, args.evidence, args.drivers)
        stream = io.StringIO(newline="")
        writer = csv.DictWriter(stream, fieldnames=COLUMNS, lineterminator="\n")
        writer.writeheader()
        writer.writerows(rows)
        if args.write:
            CSV.write_bytes(stream.getvalue().encode("utf-8-sig"))
        elif stream.getvalue() != CSV.read_text(encoding="utf-8-sig"):
            raise ValueError("Inventory differs from pinned source")
    else:
        with CSV.open(encoding="utf-8-sig", newline="") as f:
            reader = csv.DictReader(f)
            if reader.fieldnames != COLUMNS:
                raise ValueError("Inventory schema changed")
            validate(list(reader), args.evidence, args.drivers)


if __name__ == "__main__":
    main()
