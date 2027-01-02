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
MACHOP = {("SN", 66): "Sun/machop/cc5bf4636f60605c", ("MN", 66): "Moon/machop/f289b4b80d0cd481"}
BOUNSWEET = {("SN", 761): "Sun/bounsweet/a98214c18e9e8c66", ("MN", 761): "Moon/bounsweet/13fcf18b650b9353"}
HAWLUCHA = {("US", 701): "US/hawlucha/e2bdafcb4b3ebb35", ("UM", 701): "UM/hawlucha/07879de9311778cf"}
NOIBAT = {("US", 714): "US/noibat/e8d5b6cf4c5089c9", ("UM", 714): "UM/noibat/61f894817916a486"}
POLIWHIRL = {("SN", 61): "Sun/poliwhirl/4c9f2ba9fffb4418", ("MN", 61): "Moon/poliwhirl/35d0c8d63e778f2a"}
BARBOACH = {("US", 339): "US/barboach/02ed5e04003d36b8", ("UM", 339): "UM/barboach/2e84965d9b2a4611"}
ARBOK = {("US", 24): "US/arbok/d5d2ba7478532030", ("UM", 24): "UM/arbok/a7e8da8566e429db"}
HAPPINY = {("SN", 440): "Sun/happiny/a050ae96faa691d6", ("MN", 440): "Moon/happiny/4813213707419d8d"}
TREVENANT = {("US", 709): "US/trevenant/6e02c80538bddcba", ("UM", 709): "UM/trevenant/ea27f339f5dda1c1"}
GOLEM = {("SN", 76): "Sun/golem/e222d519d3dbb155", ("MN", 76): "Moon/golem/2be9115f4bd1dda0"}
SHELLOS = {("US", 422): "US/shellos/da56e133674415d0", ("UM", 422): "UM/shellos/bf1c5210b5106447"}
STEENEE = {("SN", 762): "Sun/steenee/8277e7014a4d47bf", ("MN", 762): "Moon/steenee/2d18734a67875a98"}
TAUROS = {("US", 128): "US/tauros/e185b2af27df53e5", ("UM", 128): "UM/tauros/d3c6ec50ca51054c"}
TALONFLAME = {("SN", 663): "Sun/talonflame/91a52fb25a590e22", ("MN", 663): "Moon/talonflame/a05baafc3cb72fa3"}
for exchanges in (MACHOP, BOUNSWEET, POLIWHIRL, HAPPINY, GOLEM, STEENEE, TALONFLAME,
                  HAWLUCHA, NOIBAT, BARBOACH, ARBOK, TREVENANT, SHELLOS, TAUROS):
    TRADES.update(exchanges)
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
SPACE = {("AS", "space-352"): "AS/space/bb379796ce6a2188", ("OR", "space-352"): "OR/space/a90704a166d80113"}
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
SKY_PILLAR = {("AS", 386): "AS/sky386/fdb5f28ad8ca9e7b", ("OR", 386): "OR/sky386/c908402be1dcaf01",
              ("AS", 384): "AS/sky384/b20d2d1f5dcd986e", ("OR", 384): "OR/sky384/34f217fee817fdf4"}
GIGAS = {("AS", 486): "AS/gigas/b9a96ebe7b81ae5e", ("OR", 486): "OR/gigas/875a1271b201638c"}
REGI = {
    ("AS", 377): "AS/regi/b5a1275cd53a1efd",
    ("OR", 377): "OR/regi/a50d9115a87d5955",
    ("AS", 378): "AS/regi/a2a92b614239d625",
    ("OR", 378): "OR/regi/c86242933095522f",
    ("AS", 379): "AS/regi/b5493314ac7cf64d",
    ("OR", 379): "OR/regi/0362d6638c77c557",
}
STORMS = {
    ("AS", 642): "AS/soar642/8ac6e2c71d1aa145",
    ("OR", 641): "OR/soar641/74adbdd07c120571",
    ("AS", 645): "AS/soar645/4675c9003ed6872b",
    ("OR", 645): "OR/soar645/004ac2f3e4b313ee",
}
RIFTS = {
    ("AS", 483): "AS/soar483/c1312f92b8787e29",
    ("OR", 484): "OR/soar484/0f9f2e737da1b917",
    ("AS", 487): "AS/soar487/f7042789bf1fd5d7",
    ("OR", 487): "OR/soar487/1d34952759ec5116",
}
BELLS = {
    ("AS", 249): "AS/sea/769b35f3600a6582",
    ("OR", 250): "OR/sea/709965ef43e56e20",
}

RINGS = {
    ("AS", 485): "AS/ring167/b8f3151606b53b6f",
    ("OR", 485): "OR/ring167/74b4c8adcee870aa",
    ("AS", 488): "AS/ring467/f0800410ebe13802",
    ("OR", 488): "OR/ring467/737481240a93dc34",
    ("AS", 644): "AS/ring527/0fb26344d8ba447c",
    ("OR", 643): "OR/ring527/c3cac26f8c051de4",
    ("AS", 646): "AS/ring528/48186baf96cb7eb3",
    ("OR", 646): "OR/ring528/32a832f65291a4da",
    ("AS", 638): "AS/plain/a9ca0060f80c9d00",
    ("OR", 638): "OR/plain/8539a18d957ba85d",
    ("AS", 639): "AS/plain/a9ca0060f80c9d00",
    ("OR", 639): "OR/plain/8539a18d957ba85d",
    ("AS", 640): "AS/plain/a9ca0060f80c9d00",
    ("OR", 640): "OR/plain/8539a18d957ba85d",
    ("AS", 480): "AS/cavern/43034cf2bab3b36b",
    ("OR", 480): "OR/cavern/d6074e67981a4e9b",
    ("AS", 481): "AS/cavern/43034cf2bab3b36b",
    ("OR", 481): "OR/cavern/d6074e67981a4e9b",
    ("AS", 482): "AS/cavern/43034cf2bab3b36b",
    ("OR", 482): "OR/cavern/d6074e67981a4e9b",
    ("AS", 243): "AS/forest/afa7722d03e23f19",
    ("OR", 243): "OR/forest/fb5fcce27e6ac4e4",
    ("AS", 244): "AS/forest/afa7722d03e23f19",
    ("OR", 244): "OR/forest/fb5fcce27e6ac4e4",
    ("AS", 245): "AS/forest/afa7722d03e23f19",
    ("OR", 245): "OR/forest/fb5fcce27e6ac4e4",
}
PIKIPEK = {("SN", 731): "Sun/grass/bd8eaa71e7c9de55", ("MN", 731): "Moon/grass/44258287d4f05224"}
CAVE_ZYGARDE = {
    ("US", "cave-718"): "US/cave718/e57263af82c5774b",
    ("UM", "cave-718"): "UM/cave718/b7d2aa7e49a3ab00",
}
EXEGGUTOR = {
    ("SN", 103): "Sun/ex103/56470a6e3b3e8f25",
    ("MN", 103): "Moon/ex103/c4b654093589f97b",
}
EXEGGUTOR_SEEDS = {
    ("SN", 103): ("212F497B", {103: 6338}),
    ("MN", 103): ("A68F8F42", {103: 4350}),
}
ALTAR = {
    ("SN", 791): "Sun/altar791/3072311b93685459",
    ("MN", 792): "Moon/altar792/c18a57e8d2c10c40",
}
ALTAR_SEEDS = {
    ("SN", 791): ("A9FC377D", {791: 38870}),
    ("MN", 792): ("32EE4648", {792: 19602}),
}
TRAIL = {
    ("US", 791): "US/trail791/e9fe9620bc6f3183",
    ("UM", 792): "UM/trail792/5d070626e20e64b0",
}
TRAIL_SEEDS = {
    ("US", 791): ("FC9804B3", {791: 10638}),
    ("UM", 792): ("98125128", {792: 6328}),
}
NULL_GIFT = {
    ("US", 772): "US/path772/13cd478c76c1f0b7",
    ("UM", 772): "UM/path772/724851b566d0d7fb",
}
NULL_GIFT_SEEDS = {
    ("US", 772): ("2FD3B8AE", {772: 16879}),
    ("UM", 772): ("3D87B983", {772: 11017}),
}
POIPOLE = {
    ("US", 803): "US/poi803/5b2cd84f3724e851",
    ("UM", 803): "UM/poi803/62d1d04e53e42fe3",
}
POIPOLE_SEEDS = {
    ("US", 803): ("2CDD496F", {803: 146404}),
    ("UM", 803): ("5CB597BD", {803: 95616}),
}
SPACE_WILDS = {
    ("US", 150): "US/wild150/add62b8e7b1ad4ac",
    ("UM", 150): "UM/wild150/3176e392a52866f5",
    ("US", 695): "US/wild695/f63f244be05c255d",
    ("UM", 695): "UM/wild695/2f1858407f6d9007",
    ("US", 450): "US/wild450/e786194b653ecc51",
    ("UM", 450): "UM/wild450/1f5496bfb9b776bb",
    ("US", 561): "US/wild561/15e7f58e7a5ba9fa",
    ("UM", 561): "UM/wild561/80b7a3a906e65198",
    ("US", 618): "US/wild618/dffb38a83538145b",
    ("UM", 618): "UM/wild618/544419d9dd92c687",
}
SPACE_WILDS_SEEDS = {
    ("US", 150): ("93C7C5D6", {150: 2902}),
    ("UM", 150): ("8EBE2EE2", {150: 1923}),
    ("US", 695): ("436FF710", {695: 14756}),
    ("UM", 695): ("D573AFAF", {695: 2027}),
    ("US", 450): ("1A00DD11", {450: 2142}),
    ("UM", 450): ("C8142E73", {450: 1976}),
    ("US", 561): ("0739649C", {561: 1928}),
    ("UM", 561): ("B58B223E", {561: 2124}),
    ("US", 618): ("74D6F53E", {618: 1732}),
    ("UM", 618): ("2F85BD06", {618: 3074}),
}
TAPU = {
    ("SN", 785): "Sun/tapu785/282a28c29eeee981",
    ("MN", 785): "Moon/tapu785/e1ad0dd3b07cd81d",
    ("SN", 786): "Sun/tapu786/fb131aef0a1dadc5",
    ("MN", 786): "Moon/tapu786/1457929fd87b3201",
    ("SN", 787): "Sun/tapu787/7253970175f61986",
    ("MN", 787): "Moon/tapu787/f0eba6e8f9304ffa",
    ("SN", 788): "Sun/tapu788/665ccf6e3b37b36a",
    ("MN", 788): "Moon/tapu788/09b0325d1a448729",
    ("US", 785): "US/tapu785/fd65990186374e44",
    ("UM", 785): "UM/tapu785/fdf7006832276a37",
    ("US", 786): "US/tapu786/dbaae69ff3f08f1d",
    ("UM", 786): "UM/tapu786/1edf002760f00073",
    ("US", 787): "US/tapu787/f5b8d9dbdfbdb557",
    ("UM", 787): "UM/tapu787/68654ef7e7b9f0c5",
    ("US", 788): "US/tapu788/c8cf6692ef339a73",
    ("UM", 788): "UM/tapu788/29c927a5d11a372d",
}
TAPU_SEEDS = {
    ("SN", 785): ("E4380DB9", {785: 1586}),
    ("MN", 785): ("70A3DB10", {785: 1671}),
    ("SN", 786): ("6FC0AB9E", {786: 1731}),
    ("MN", 786): ("D89A59A6", {786: 1476}),
    ("SN", 787): ("6244C5E7", {787: 1735}),
    ("MN", 787): ("6FE61EB4", {787: 1647}),
    ("SN", 788): ("53101D1A", {788: 3026}),
    ("MN", 788): ("B362FFB1", {788: 2891}),
    ("US", 785): ("1A508095", {785: 2260}),
    ("UM", 785): ("BF1D6481", {785: 1730}),
    ("US", 786): ("B7D57494", {786: 1699}),
    ("UM", 786): ("89E0A54E", {786: 1727}),
    ("US", 787): ("059046DF", {787: 1733}),
    ("UM", 787): ("70AFC638", {787: 1573}),
    ("US", 788): ("FB931D0A", {788: 2772}),
    ("UM", 788): ("15D624C1", {788: 2735}),
}
UB_SCENES = {
    ("US", "first-794"): "US/first794/99b8e252d25f0d0f",
    ("UM", "first-797"): "UM/first797/d07fa9144f018387",
    ("US", "repeat-798"): "US/ub798/96a7f8db668239a1",
    ("UM", "repeat-797"): "UM/ub797/5f294518f59fd2e9",
    ("US", "repeat-794"): "US/ub794/86e06602e66f9449",
    ("UM", "repeat-795"): "UM/ub795/5b522d04a9b36f7e",
    ("US", "first-793"): "US/first793/17333da58db50c8d",
    ("UM", "first-793"): "UM/first793/6396a02b640a950a",
    ("US", "repeat-793"): "US/ub793/0553233ad9cbcbb3",
    ("UM", "repeat-793"): "UM/ub793/838273281f9583bf",
    ("US", "repeat-796"): "US/ub796/e7e13bd507cd5502",
    ("UM", "repeat-796"): "UM/ub796/fbeec777fb4c26d3",
    ("US", "repeat-799"): "US/ub799/8b5c9b4ca1bdbefd",
    ("UM", "repeat-799"): "UM/ub799/7bd90c1c5082ae43",
}
UB_SEEDS = {
    ("US", "first-794"): ("38D7CFA7", {794: 4857}),
    ("UM", "first-797"): ("F988CFC7", {797: 8366}),
    ("US", "repeat-798"): ("F67A2665", {798: 4941}),
    ("UM", "repeat-797"): ("C76DD2E7", {797: 9241}),
    ("US", "repeat-794"): ("0A74AB30", {794: 28731}),
    ("UM", "repeat-795"): ("8D8BCCFA", {795: 6778}),
    ("US", "first-793"): ("CCFC35F2", {793: 16689}),
    ("UM", "first-793"): ("B57EFC08", {793: 5424}),
    ("US", "repeat-793"): ("D1C89AFB", {793: 22309}),
    ("UM", "repeat-793"): ("D16A3A84", {793: 8746}),
    ("US", "repeat-796"): ("E87C42C0", {796: 18085}),
    ("UM", "repeat-796"): ("78EE90D3", {796: 5610}),
    ("US", "repeat-799"): ("A517958C", {799: 2923}),
    ("UM", "repeat-799"): ("C7DF19B3", {799: 4471}),
}
WILD = {**EXEGGUTOR, **ALTAR, **TRAIL, **SPACE_WILDS, **TAPU, **UB_SCENES, **CAVE_ZYGARDE, **PIKIPEK, **BELLS, **STORMS, **RIFTS, **RINGS, **SKY_PILLAR, **GIGAS, **REGI, **SPIRITOMB, **ORIGIN, **ELECTRODE, **SPACE, **LAVARIDGE, **KECLEON, **VOLTORB, **TICKETS, **NAV, **WURMPLE, **KALOS_LEGENDS, **MASCOTS, **ROUTE2, **BRIDGE}
FOSSIL_ORDER = (696, 698, 345, 347, 138, 140, 142, 410, 408, 564, 566)
FOSSILS = {(g, n): folder for n in FOSSIL_ORDER for g, folder in (
    ("US", "US/fossils/7aa64b544ea5b0df"),
    ("UM", "UM/fossils/0a73f5ca3a501ab0"),
    ("SN", "Sun/fossils/c545f978907cedc6"),
    ("MN", "Moon/fossils/e6e9530342622069"),
    ("AS", "AS/fossils/6fc601428219c764"),
    ("OR", "OR/fossils/5ff116ed09b4f470"),
    ("X", "X/fossils/912ddc421a761f5f"), ("Y", "Y/fossils/dc21d88bf93d3833"))}
TOWER = {("X",448): "X/lucario/25bc973120920d3f", ("Y",448): "Y/lucario/ea7cba91dcfbcc9e"}
LAPRAS = {("X", 131): "X/lapras/c040c78e484a3841", ("Y", 131): "Y/lapras/2fdbb97ee66b1497"}
COSPLAY = {("OR", 25): "OR/cosplay/c6e18acd3040a9d8", ("AS", 25): "AS/cosplay/e424847c7bacffbc"}
LAVARIDGE_EGGS = {("OR", 175): "OR/togepi/35e125e8d80af016", ("AS", 175): "AS/togepi/7fcd0ab48c0915d2", ("OR", 360): "OR/wynaut/91b5a9f9ade9c7cc", ("AS", 360): "AS/wynaut/6458065c79ea6d60"}
ISLAND = {("AS", 380): "AS/island-story/c20426b13e6d65f2", ("OR", 381): "OR/island-story/548f52869a314f9b"}
RESORT = {(path[:2], n): path for path in ("AS/resort/619c6717216cbd25", "OR/resort/e9d2e8b95423e3ac") for n in (319, 323)}
BELDUM = {("AS", 374): "AS/beldum/b5dd5a376496c635", ("OR", 374): "OR/beldum/71c1f59420ae7727"}
CASTFORM = {("AS", 351): "AS/castform/351f7bdf9ed8203e", ("OR", 351): "OR/castform/3dad23f2c2b786d9"}
BIRCH = {
    ("AS", 152): "AS/birch0/8f9e5a90852a8167",
    ("OR", 152): "OR/birch0/5b59610f98843ef1",
    ("AS", 155): "AS/birch0/8f9e5a90852a8167",
    ("OR", 155): "OR/birch0/5b59610f98843ef1",
    ("AS", 158): "AS/birch0/8f9e5a90852a8167",
    ("OR", 158): "OR/birch0/5b59610f98843ef1",
    ("AS", 495): "AS/birch1/a7e83cf967bdd115",
    ("OR", 495): "OR/birch1/d2bdad798fc1b88f",
    ("AS", 498): "AS/birch1/a7e83cf967bdd115",
    ("OR", 498): "OR/birch1/d2bdad798fc1b88f",
    ("AS", 501): "AS/birch1/a7e83cf967bdd115",
    ("OR", 501): "OR/birch1/d2bdad798fc1b88f",
    ("AS", 387): "AS/birch2/fa9b5851c0942bb6",
    ("OR", 387): "OR/birch2/d9917e48c3437e1a",
    ("AS", 390): "AS/birch2/fa9b5851c0942bb6",
    ("OR", 390): "OR/birch2/d9917e48c3437e1a",
    ("AS", 393): "AS/birch2/fa9b5851c0942bb6",
    ("OR", 393): "OR/birch2/d9917e48c3437e1a",
}
NURSERY = {("US", 133): "US/nursery/1c7e94b0e5b7e497", ("UM", 133): "UM/nursery/2ada60097556eda1",
           ("SN", 133): "Sun/nursery/468f5c3ca478bbb6", ("MN", 133): "Moon/nursery/68b9b824db8425eb"}
AERO_GIFTS = {
    ("SN", "gift-142"): "Sun/aero/021f9528e8729f51",
    ("MN", "gift-142"): "Moon/aero/f50d74185e305380",
    ("US", "gift-142"): "US/aero/e3a8b14f9ec8316d",
    ("UM", "gift-142"): "UM/aero/dda7e6f525fd3a00",
}
AERO_SEEDS = {
    "SN": ("276665D1", {142: 11023}),
    "MN": ("21D85C9E", {142: 5184}),
    "US": ("B94BFF66", {142: 5173}),
    "UM": ("2340F9F7", {142: 3348}),
}
PORYGON = {
    ("SN", 137): "Sun/pory/7107acae99cda3c0",
    ("MN", 137): "Moon/pory/0156f600e279d4d5",
    ("US", 137): "US/pory/3ab7970c7330c209",
    ("UM", 137): "UM/pory/d85a2b65d4a90e9c",
}
PORYGON_SEEDS = {
    "SN": ("2CFBF11B", {137: 5155}),
    "MN": ("7032A82C", {137: 29130}),
    "US": ("163A0886", {137: 31351}),
    "UM": ("867633B4", {137: 32530}),
}
CAP_GIFTS = {
    ("US", "cap-25"): "US/cap/696f315cacb4675c",
    ("UM", "cap-25"): "UM/cap/68a9124743b9e318",
}
CAP_GIFTS_SEEDS = {
    "US": ("9B214091", {25: 75835}),
    "UM": ("4CFF9414", {25: 37858}),
}
SURF_GIFTS = {
    ("US", "surf-25"): "US/surf/acfe30ccf4e5e76a",
    ("UM", "surf-25"): "UM/surf/a3eabc73e0ac08d1",
}
SURF_GIFTS_SEEDS = {
    "US": ("59DDD76E", {25: 17233}),
    "UM": ("C7F6AB07", {25: 23400}),
}
MAGEARNA = {
    ("SN", 801): "Sun/mage/23788fda5b003f0c",
    ("MN", 801): "Moon/mage/4338c18c93524fe4",
    ("US", 801): "US/mage/6fa730a25da57733",
    ("UM", 801): "UM/mage/11eb28fa54397ab5",
}
MAGEARNA_SEEDS = {
    "SN": ("FBAF68E0", {801: 57315}),
    "MN": ("60704360", {801: 10607}),
    "US": ("C8033AED", {801: 21427}),
    "UM": ("CACB0D19", {801: 9432}),
}
DEXIO = {
    ("US", "dex-718"): "US/dex718/828c0b215d1161ac",
    ("UM", "dex-718"): "UM/dex718/9eec06e2b6bf4efa",
}
DEXIO_SEEDS = {
    "US": ("EF613CE7", {718: 33164}),
    "UM": ("C604AF5A", {718: 28374}),
}
CELLS = {
    ("US", "cell-10"): "US/cell10/3052eabf00fa2beb",
    ("UM", "cell-10"): "UM/cell10/b4edc045adf8e92a",
    ("US", "cell-50"): "US/cell50/46a6360ac54e8858",
    ("UM", "cell-50"): "UM/cell50/f0be367149aebc5e",
    ("SN", "cell-10"): "Sun/cell10/01a6a858bbf4584a",
    ("MN", "cell-10"): "Moon/cell10/61ec1dd7bc94867f",
    ("SN", "cell-50"): "Sun/cell50/d3f4c34fdc90a0f8",
    ("MN", "cell-50"): "Moon/cell50/7487bd0be5030435",
}
CELLS_SEEDS = {
    ("US", "cell-10"): ("01A5CD2A", {718: 15658}),
    ("UM", "cell-10"): ("A080C9CF", {718: 10702}),
    ("US", "cell-50"): ("FFD302C0", {718: 17467}),
    ("UM", "cell-50"): ("F8F72057", {718: 19705}),
    ("SN", "cell-10"): ("D59D58A1", {718: 10696}),
    ("MN", "cell-10"): ("96B70F98", {718: 11140}),
    ("SN", "cell-50"): ("FF6B96AF", {718: 60686}),
    ("MN", "cell-50"): ("3317030D", {718: 10064}),
}
EXTRA = {**NULL_GIFT, **POIPOLE, **DEXIO, **CELLS, **MAGEARNA, **SURF_GIFTS, **CAP_GIFTS, **PORYGON, **AERO_GIFTS, **NURSERY, **BIRCH, **RESORT, **BELDUM, **CASTFORM, **ISLAND, **LAVARIDGE_EGGS, **COSPLAY, **LAPRAS, **TOWER, **WILD, **TRADES, **LAB_GIFTS, **FOSSILS}
ROUTE2_RELOAD = {
    "X": ("43781D4B", "497301EC", "15/14/15/8/17/0"),
    "Y": ("59C73E9A", "270B3ED8", "20/31/31/7/24/31"),
}
TITLES = {
    "X": "00055d00", "Y": "00055e00", "OR": "0011c400", "AS": "0011c500",
    "SN": "00164800", "MN": "00175e00", "US": "001b5000", "UM": "001b5100",
}
GEN6 = PAIRS["XY"] + PAIRS["ORAS"]
ALOLA_FOSSIL_SEEDS = {
    "US": ("38CF678C", {138: 3122, 140: 3169, 142: 3216, 345: 3274, 347: 3322, 408: 3370, 410: 3425, 564: 3445, 566: 3456, 696: 3500, 698: 3542}),
    "UM": ("B950BE5B", {138: 2342, 140: 2382, 142: 2415, 345: 2443, 347: 2479, 408: 2512, 410: 2560, 564: 2603, 566: 2604, 696: 2644, 698: 2680}),
    "SN": ("A425585D", {138: 3210, 140: 3254, 142: 3319, 345: 3366, 347: 3410, 408: 3456, 410: 3491, 564: 3519, 566: 3566, 696: 3606, 698: 3636}),
    "MN": ("5D76BA8B", {138: 14842, 140: 7111, 142: 7144, 345: 7184, 347: 7230, 408: 7258, 410: 7296, 564: 7330, 566: 7363, 696: 7404, 698: 7458}),
}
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
    ("UM", "repeat-793"): "142 / 144",
    ("UM", "repeat-799"): "164 / 165",
    ("MN", 138): "2 / 44",
    ("MN", 761): "26 / 27",
    ("MN", 133): "24 / 25",
    ("MN", 66): "20 / 25",
    ("MN", 731): "111 / 112",
    ("OR", 250): "80 / 82",
    ("AS", 642): "152 / 153",
    ("AS", 645): "152 / 153",
    ("AS", 483): "152 / 153",
    ("AS", 487): "152 / 153",
    ("AS", 386): "362 / 363",
    ("AS", 384): "62 / 63",
    ("AS", "space-352"): "62 / 63",
    ("OR", 319): "3/2",
    ("AS", 152): "2",
    ("OR", 152): "2",
    ("AS", 155): "3",
    ("OR", 155): "2",
    ("AS", 158): "2",
    ("OR", 158): "3",
    ("AS", 495): "2",
    ("OR", 495): "3",
    ("AS", 498): "2",
    ("OR", 498): "2",
    ("AS", 501): "3",
    ("OR", 501): "2",
    ("AS", 387): "3",
    ("OR", 387): "3",
    ("AS", 390): "2",
    ("OR", 390): "2",
    ("AS", 393): "3",
    ("OR", 393): "2",
    ("AS", 485): "78 / 79",
    ("OR", 485): "78 / 79",
    ("AS", 488): "77 / 78",
    ("OR", 488): "78 / 79",
    ("AS", 644): "78",
    ("OR", 643): "78",
    ("AS", 646): "77 / 78 / 79",
    ("OR", 646): "77 / 78",
    ("AS", 638): "77 / 78 / 79",
    ("OR", 638): "77 / 78 / 79",
    ("AS", 639): "77 / 78 / 79",
    ("OR", 639): "77 / 78 / 79",
    ("AS", 640): "78 / 79",
    ("OR", 640): "78 / 79",
    ("AS", 480): "78 / 79",
    ("OR", 480): "77 / 78 / 79",
    ("AS", 481): "77 / 78 / 79",
    ("OR", 481): "78 / 79",
    ("AS", 482): "78 / 79",
    ("OR", 482): "77 / 78",
    ("AS", 243): "78 / 79",
    ("OR", 243): "77 / 78 / 79",
    ("AS", 244): "78 / 79",
    ("OR", 244): "77 / 78 / 79",
    ("AS", 245): "77 / 78 / 79",
    ("OR", 245): "78 / 79",
    ("AS", 377): "251 / 252 / 253",
    ("OR", 377): "252 / 253",
    ("AS", 378): "245 / 246 / 247",
    ("OR", 378): "245 / 246 / 247",
    ("AS", 379): "226 / 227",
    ("OR", 379): "226 / 227",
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
    ("US", 150): ("A2A150.sfmt", 229, "683A8674", "08C16F2B", "31/31/23/29/31/14"),
    ("UM", 150): ("A2B150.sfmt", 269, "F7ABEE8F", "E2C69002", "10/31/31/8/31/8"),
    ("US", 695): ("A2A695.sfmt", 197, "581756C0", "70348E3D", "9/31/31/16/30/31"),
    ("UM", 695): ("A2B695.sfmt", 212, "428D63C3", "212CF985", "31/3/14/31/3/31"),
    ("US", 450): ("A2A450.sfmt", 212, "BFA69214", "3138B877", "13/19/31/31/16/31"),
    ("UM", 450): ("A2B450.sfmt", 193, "5570E3C3", "66704747", "31/26/5/31/2/31"),
    ("US", 561): ("A2A561.sfmt", 229, "942EFB56", "F40F1321", "31/5/31/2/31/28"),
    ("UM", 561): ("A2B561.sfmt", 229, "D8D45C73", "6B1FF6E4", "31/28/22/20/31/31"),
    ("US", 618): ("A2A618.sfmt", 206, "FFAC78F4", "CD46A99E", "17/28/31/11/31/31"),
    ("UM", 618): ("A2B618.sfmt", 171, "730459B0", "A9D10624", "5/31/31/3/20/31"),
    ("US", 803): ("A2A803.sfmt", 84, "1C8D102E", "00720B95", "28/31/31/11/31/27"),
    ("UM", 803): ("A2B803.sfmt", 78, "D4B84A49", "62B96E92", "24/31/30/31/6/31"),
    ("US", 772): ("A2A772.sfmt", 24, "90F88D64", "BC64694F", "31/31/23/31/31/16"),
    ("UM", 772): ("A2B772.sfmt", 48, "AE8C0B09", "DCF8802F", "31/2/16/31/26/31"),
    ("US", 791): ("A2A791.sfmt", 667, "5FC284D4", "77261B01", "28/12/31/31/31/2"),
    ("UM", 792): ("A2B792.sfmt", 527, "18E53B40", "030FC73A", "31/31/10/31/2/11"),
    ("SN", 103): ("BND103.sfmt", 242, "16BAD88C", "2A537692", "2/24/26/0/31/29"),
    ("MN", 103): ("BNE103.sfmt", 165, "84727D18", "151CB266", "14/5/31/2/2/16"),
    ("SN", 791): ("BND791.sfmt", 301, "434ED7C0", "2DA4C480", "31/20/31/31/28/0"),
    ("MN", 792): ("BNE792.sfmt", 311, "17A2BCA1", "CFBA8DB8", "23/31/25/31/31/26"),
    ("SN", 785): ("BND785.sfmt", 61, "5025D8A0", "762DA112", "8/31/31/31/9/31"),
    ("MN", 785): ("BNE785.sfmt", 67, "5BFA9622", "C739DF6C", "31/12/13/29/31/31"),
    ("SN", 786): ("BND786.sfmt", 62, "C1402F44", "F875FEFA", "31/31/14/20/31/14"),
    ("MN", 786): ("BNE786.sfmt", 61, "F4006D50", "1AF7AB93", "16/13/31/31/31/4"),
    ("SN", 787): ("BND787.sfmt", 66, "D8372B5B", "0440B063", "17/10/31/31/26/31"),
    ("MN", 787): ("BNE787.sfmt", 66, "E4EAE42E", "9367795B", "13/31/31/31/9/17"),
    ("SN", 788): ("BND788.sfmt", 73, "01D1AC78", "D11F73EF", "0/31/31/7/24/31"),
    ("MN", 788): ("BNE788.sfmt", 66, "2A0FDAC4", "CDC7BF44", "20/31/6/31/31/28"),
    ("US", 785): ("A2A785.sfmt", 66, "0590C53E", "DEA0C7E4", "22/31/8/13/31/31"),
    ("UM", 785): ("A2B785.sfmt", 66, "8A176FD8", "1925CAE4", "31/3/31/29/16/31"),
    ("US", 786): ("A2A786.sfmt", 61, "44CEB7F7", "157B1B94", "29/17/24/31/31/31"),
    ("UM", 786): ("A2B786.sfmt", 66, "1B1A0613", "74E143F3", "15/31/17/20/31/31"),
    ("US", 787): ("A2A787.sfmt", 66, "A221A40E", "5617A0DE", "16/31/31/11/31/1"),
    ("UM", 787): ("A2B787.sfmt", 67, "C72E0024", "50142CCC", "31/17/31/20/31/16"),
    ("US", 788): ("A2A788.sfmt", 73, "B57C1311", "880B7AED", "1/22/21/31/31/31"),
    ("UM", 788): ("A2B788.sfmt", 62, "65E2969E", "76520361", "24/31/31/23/1/31"),
    ("US", "first-794"): ("A2A794.sfmt", 1370, "34BDE7AF", "EEDEB97A", "31/3/31/5/31/27"),
    ("UM", "first-797"): ("A2B797.sfmt", 839, "3B0E3F06", "3017FBA4", "31/31/7/31/7/26"),
    ("US", "repeat-798"): ("A2A798.sfmt", 173, "857BE353", "1885A661", "25/30/31/31/31/17"),
    ("UM", "repeat-797"): ("A2B797.sfmt", 225, "CE877FDB", "81EF87A9", "31/31/6/17/13/31"),
    ("US", "repeat-794"): ("A2A794.sfmt", 181, "035C829A", "25A82113", "31/31/12/11/31/22"),
    ("UM", "repeat-795"): ("A2B795.sfmt", 219, "11A7B418", "749D3F1C", "31/14/31/31/15/11"),
    ("US", "first-793"): ("A2A793.sfmt", 644, "03DFD5AD", "D92E12AF", "31/31/11/31/17/26"),
    ("UM", "first-793"): ("A2B793.sfmt", 600, "9239FB0B", "3DCB8FBC", "31/31/31/26/31/1"),
    ("US", "repeat-793"): ("A2A793.sfmt", 179, "A43B8543", "A9BB9A25", "31/23/4/31/31/3"),
    ("UM", "repeat-793"): ("A2B793.sfmt", 142, "76305CDF", "49A92205", "19/11/31/7/31/31"),
    ("US", "repeat-796"): ("A2A796.sfmt", 199, "8A2AF98C", "2D382C71", "31/7/25/31/26/31"),
    ("UM", "repeat-796"): ("A2B796.sfmt", 184, "D99B7B52", "6B7BE57D", "31/2/9/30/31/31"),
    ("US", "repeat-799"): ("A2A799.sfmt", 198, "C1E40AF4", "C4C9A973", "25/28/13/31/31/31"),
    ("UM", "repeat-799"): ("A2B799.sfmt", 165, "9C08E54D", "0E745DC0", "8/31/31/9/31/31"),
    ("US", "dex-718"): ("A2A718.sfmt", 86, "5C467A46", "C9688E1E", "1/31/31/10/25/31"),
    ("UM", "dex-718"): ("A2B718.sfmt", 63, "C4CCBA68", "75DEEA85", "4/31/31/24/4/31"),
    ("US", "cave-718"): ("A2A718.sfmt", 73, "8536A26A", "0CC0CF08", "10/31/15/12/31/31"),
    ("UM", "cave-718"): ("A2B718.sfmt", 73, "AEFB612E", "64B2850E", "31/31/31/23/10/31"),
    ("US", "cell-10"): ("A2A718.sfmt", 119, "59FB75E6", "D6931409", "0/31/25/29/31/31"),
    ("UM", "cell-10"): ("A2B718.sfmt", 90, "25DC1810", "1239C4A0", "25/3/31/31/31/17"),
    ("US", "cell-50"): ("A2A718.sfmt", 123, "34126AB5", "3002C43A", "31/31/9/31/5/18"),
    ("UM", "cell-50"): ("A2B718.sfmt", 191, "08715012", "6EA7E5AE", "6/0/31/21/31/31"),
    ("SN", "cell-10"): ("BND718.sfmt", 98, "42A3F3FF", "DE74D436", "31/10/31/27/31/9"),
    ("MN", "cell-10"): ("BNE718.sfmt", 152, "AA60F5F4", "81D4AABA", "31/22/31/31/31/1"),
    ("SN", "cell-50"): ("BND718.sfmt", 69, "4B3DC29E", "243A356D", "26/31/7/5/31/31"),
    ("MN", "cell-50"): ("BNE718.sfmt", 156, "3C420021", "F2C978BE", "31/31/17/31/10/18"),
    ("SN", 801): ("BND801.sfmt", 129, "E3BD6BBE", "2D125BB5", "2/31/31/30/5/31"),
    ("MN", 801): ("BNE801.sfmt", 123, "5B085976", "D09E028D", "24/23/0/31/31/31"),
    ("US", 801): ("A2A801.sfmt", 72, "9BCA6A37", "EEE1DA03", "31/31/31/31/24/26"),
    ("UM", 801): ("A2B801.sfmt", 62, "F43DB250", "A16BB320", "31/14/26/31/22/31"),
    ("US", "surf-25"): ("A2A25.sfmt", 22, "972D1ACC", "154A063A", "31/25/31/10/31/15"),
    ("UM", "surf-25"): ("A2B25.sfmt", 28, "2F80EEE1", "812E421B", "24/20/31/31/31/2"),
    ("US", "cap-25"): ("A2A25.sfmt", 93, "CFDF40D3", "0AF722C6", "24/6/9/14/14/14"),
    ("UM", "cap-25"): ("A2B25.sfmt", 100, "96450918", "64C6A2D5", "11/14/25/0/25/9"),
    ("SN", 137): ("BND137.sfmt", 40, "39F55514", "1AA3D21B", "20/16/18/19/0/14"),
    ("MN", 137): ("BNE137.sfmt", 60, "7A2299D9", "D7F0233A", "10/15/6/29/18/9"),
    ("US", 137): ("A2A137.sfmt", 53, "6F8840C2", "3E010204", "11/0/19/26/30/9"),
    ("UM", 137): ("A2B137.sfmt", 55, "D2BBA18C", "9659C479", "19/24/18/19/18/18"),
    ("SN", "gift-142"): ("BND142.sfmt", 57, "66AFF54A", "5F56BBBD", "16/7/12/25/18/21"),
    ("MN", "gift-142"): ("BNE142.sfmt", 80, "AB9514CF", "EBBD0FB1", "8/6/21/3/14/9"),
    ("US", "gift-142"): ("A2A142.sfmt", 28, "235828AA", "B3254EF3", "10/9/27/9/2/3"),
    ("UM", "gift-142"): ("A2B142.sfmt", 43, "969D2699", "7A824C17", "11/20/6/10/2/6"),
    ("US", 128): ("A2A128.sfmt", 20, "6870104C", "EFF9FAA9", "6/8/29/26/14/31"),
    ("UM", 128): ("A2B128.sfmt", 20, "CA5C9E77", "94BF77C2", "0/5/13/5/6/31"),
    ("SN", 663): ("BND663.sfmt", 15, "52AFD1A4", "DE079AF6", "24/11/18/20/31/31"),
    ("MN", 663): ("BNE663.sfmt", 20, "A806365D", "695AA47B", "20/29/10/27/18/31"),
    ("US", 422): ("A2A422.sfmt", 5, "333D612E", "79D664DE", "5/3/31/26/17/3"),
    ("UM", 422): ("A2B422.sfmt", 5, "78CBBC6C", "6275266D", "3/31/31/17/4/20"),
    ("SN", 762): ("BND762.sfmt", 15, "5D76162A", "99C8FEDC", "13/30/6/28/31/7"),
    ("MN", 762): ("BNE762.sfmt", 20, "A63E4F1B", "08806647", "25/23/10/3/31/8"),
    ("US", 709): ("A2A709.sfmt", 30, "58B87380", "D33A18E5", "16/1/25/11/31/23"),
    ("UM", 709): ("A2B709.sfmt", 24, "9E280FE1", "1B8EC23C", "27/3/1/2/31/9"),
    ("SN", 76): ("BND76.sfmt", 18, "C6DDD7AF", "C603B45B", "20/11/31/17/3/16"),
    ("MN", 76): ("BNE76.sfmt", 40, "E5CE0EDA", "080450D5", "26/27/31/5/12/3"),
    ("US", 24): ("A2A24.sfmt", 35, "F6C8819E", "1C275FAF", "19/8/31/25/1/29"),
    ("UM", 24): ("A2B24.sfmt", 29, "79306F0D", "77948DFF", "13/25/31/29/8/4"),
    ("SN", 440): ("BND440.sfmt", 35, "2CE091D3", "B94B7952", "11/4/24/31/11/27"),
    ("MN", 440): ("BNE440.sfmt", 24, "11838F80", "D5030CE5", "30/21/9/31/17/20"),
    ("US", 339): ("A2A339.sfmt", 30, "AA717387", "1E0ECF78", "31/5/7/30/24/22"),
    ("UM", 339): ("A2B339.sfmt", 23, "67181174", "AD8D2ABA", "31/18/7/14/14/17"),
    ("SN", 61): ("BND61.sfmt", 35, "12E9ADCB", "8305EE46", "31/11/23/6/15/17"),
    ("MN", 61): ("BNE61.sfmt", 24, "64050E3B", "27EFEB95", "31/10/4/28/21/21"),
    ("US", 714): ("A2A714.sfmt", 31, "66EB4579", "D1BCCC13", "4/13/27/31/19/16"),
    ("UM", 714): ("A2B714.sfmt", 29, "B5932E24", "98868E3D", "28/17/2/31/31/6"),
    ("US", 138): ("A2A138.sfmt", 32, "7D1498AB", "74D3CE0D", "7/3/5/1/23/25"),
    ("US", 140): ("A2A140.sfmt", 32, "1E51B999", "B06493BD", "5/3/3/25/26/6"),
    ("US", 142): ("A2A142.sfmt", 32, "087B5150", "E8E9C574", "2/23/15/9/28/19"),
    ("US", 345): ("A2A345.sfmt", 30, "23A4B85B", "73A1DE3C", "22/25/31/24/21/18"),
    ("US", 347): ("A2A347.sfmt", 32, "AB2571DF", "C55FC149", "27/29/22/16/12/28"),
    ("US", 408): ("A2A408.sfmt", 32, "A7F9E392", "A02A5D1C", "17/4/6/1/29/13"),
    ("US", 410): ("A2A410.sfmt", 16, "16932C8B", "0A7D0BAC", "3/8/25/5/23/14"),
    ("US", 564): ("A2A564.sfmt", 6, "CD83EAC3", "D8A9BB2F", "25/2/8/31/26/28"),
    ("US", 566): ("A2A566.sfmt", 18, "7ACF8627", "900CB66B", "20/11/24/10/27/28"),
    ("US", 696): ("A2A696.sfmt", 30, "FDB61586", "A81DEEE8", "5/4/19/30/31/1"),
    ("US", 698): ("A2A698.sfmt", 32, "AF95BE6B", "34148CEB", "5/15/19/11/3/13"),
    ("UM", 138): ("A2B138.sfmt", 20, "ADDA8843", "5EEA8DB5", "20/10/7/16/20/19"),
    ("UM", 140): ("A2B140.sfmt", 25, "0BD909D4", "89D2F122", "16/15/10/18/20/3"),
    ("UM", 142): ("A2B142.sfmt", 16, "30406367", "BDCE6BAE", "18/24/28/13/5/15"),
    ("UM", 345): ("A2B345.sfmt", 24, "94B9B213", "CB2C273B", "17/29/16/14/10/11"),
    ("UM", 347): ("A2B347.sfmt", 19, "3D192488", "E21D620F", "9/2/8/17/14/16"),
    ("UM", 408): ("A2B408.sfmt", 32, "2B89B368", "3C6841A9", "25/31/20/16/9/1"),
    ("UM", 410): ("A2B410.sfmt", 30, "0B939D00", "010AA7B1", "23/26/29/5/7/27"),
    ("UM", 564): ("A2B564.sfmt", 1, "5FCA824D", "FE1AAA5B", "14/20/22/18/21/4"),
    ("UM", 566): ("A2B566.sfmt", 18, "0E0DD35A", "CA9876B2", "4/12/5/2/20/21"),
    ("UM", 696): ("A2B696.sfmt", 27, "1330947C", "83833622", "13/20/29/11/8/9"),
    ("UM", 698): ("A2B698.sfmt", 16, "6C4FA1A4", "498F7A6E", "7/25/9/16/26/24"),
    ("SN", 138): ("BND138.sfmt", 46, "7F6E649C", "2A4FD493", "22/16/12/2/17/7"),
    ("SN", 140): ("BND140.sfmt", 44, "E121E450", "441AC097", "14/1/27/5/2/28"),
    ("SN", 142): ("BND142.sfmt", 44, "59EB7ED9", "F343889D", "28/17/28/10/28/9"),
    ("SN", 345): ("BND345.sfmt", 46, "917431BB", "5328E5A3", "29/2/29/0/9/21"),
    ("SN", 347): ("BND347.sfmt", 46, "F2E4DE68", "12D8EA1F", "16/24/24/28/3/0"),
    ("SN", 408): ("BND408.sfmt", 32, "94297C7E", "2B8B9675", "26/19/31/5/26/17"),
    ("SN", 410): ("BND410.sfmt", 24, "3B499ECD", "AE33E916", "30/1/6/25/16/25"),
    ("SN", 564): ("BND564.sfmt", 46, "52BE28B6", "872A6552", "2/31/13/20/0/30"),
    ("SN", 566): ("BND566.sfmt", 35, "7FAB51CC", "56E2ADAF", "21/23/28/24/16/7"),
    ("SN", 696): ("BND696.sfmt", 23, "4A2BB3F0", "D71C78B6", "21/20/18/16/1/1"),
    ("SN", 698): ("BND698.sfmt", 44, "28CEC90D", "92D20AF8", "27/13/25/17/21/18"),
    ("MN", 138): ("BNE138.sfmt", 2, "07A696D7", "F2E5C842", "13/30/14/19/9/1"),
    ("MN", 140): ("BNE140.sfmt", 31, "5EACE8AB", "18869639", "29/4/25/17/27/5"),
    ("MN", 142): ("BNE142.sfmt", 30, "2C8D8FD0", "F0ABD274", "23/8/25/29/23/24"),
    ("MN", 345): ("BNE345.sfmt", 44, "0748CFF3", "640DCCF0", "30/31/5/5/11/11"),
    ("MN", 347): ("BNE347.sfmt", 29, "EED876A0", "DC0CEF4F", "5/14/19/16/6/5"),
    ("MN", 408): ("BNE408.sfmt", 29, "7E5CE893", "3DB06A11", "25/29/24/6/12/8"),
    ("MN", 410): ("BNE410.sfmt", 35, "2CFDDE73", "435C1716", "17/29/7/20/16/11"),
    ("MN", 564): ("BNE564.sfmt", 24, "15A29F39", "F213D68B", "30/13/24/23/20/4"),
    ("MN", 566): ("BNE566.sfmt", 44, "6D45778D", "27348A7F", "6/4/12/22/12/20"),
    ("MN", 696): ("BNE696.sfmt", 46, "165F3825", "CB75EE6E", "6/21/29/16/0/26"),
    ("MN", 698): ("BNE698.sfmt", 35, "24DDE22E", "F59B1DCC", "30/10/25/12/17/3"),
    ("SN", 761): ("BND761.sfmt", 30, "A498F2E7", "760BAD95", "9/31/27/21/23/27"),
    ("MN", 761): ("BNE761.sfmt", 26, "76286BFE", "D34862DF", "28/31/28/2/15/6"),
    ("US", 701): ("A2A701.sfmt", 31, "88B4C742", "1D07BA63", "12/31/7/8/21/21"),
    ("UM", 701): ("A2B701.sfmt", 24, "DFAE51AD", "73344E98", "15/31/26/23/6/13"),
    ("US", 133): ("A2A133.sfmt", 28, "918FD92D", "0BD14BA7", "16/7/7/22/11/7"),
    ("UM", 133): ("A2B133.sfmt", 30, "D95E6EFC", "B4BAC450", "17/29/30/16/5/9"),
    ("SN", 133): ("BND133.sfmt", 21, "4FF90AD9", "F951FED6", "20/0/27/8/31/28"),
    ("MN", 133): ("BNE133.sfmt", 25, "3459C7FE", "84E9C5E8", "31/11/27/18/14/28"),
    ("SN", 66): ("BND66.sfmt", 30, "5A78D6F4", "D2DFFA6D", "26/31/6/21/31/9"),
    ("MN", 66): ("BNE66.sfmt", 25, "82152F9F", "F3B4D41E", "13/31/20/14/23/27"),
    ("SN", 731): ("BND731.sfmt", 151, "E6949785", "5415B0D5", "14/14/21/3/16/1"),
    ("MN", 731): ("BNE731.sfmt", 111, "E986B968", "15C49344", "8/15/22/13/25/1"),
    ("AS", 249): ("ECL249.mt", 80, "A6FF73E8", "7BE02CAF", "31/10/16/12/31/31"),
    ("OR", 250): ("ECR250.mt", 80, "BEC0CF82", "F945BFBF", "9/31/31/3/9/31"),
    ("AS", 642): ("ECL642.mt", 152, "F6B8F037", "1EE0C328", "26/31/0/31/23/31"),
    ("OR", 641): ("ECR641.mt", 152, "0C63BFFA", "362789C5", "31/27/31/30/31/11"),
    ("AS", 645): ("ECL645.mt", 153, "15A98BFB", "E2233930", "31/31/31/29/15/24"),
    ("OR", 645): ("ECR645.mt", 153, "77349ED2", "A874D9C7", "31/7/31/22/25/31"),
    ("AS", 483): ("ECL483.mt", 153, "37003A67", "00231B78", "2/31/31/15/31/11"),
    ("OR", 484): ("ECR484.mt", 152, "7F1371DB", "4F2BC47B", "1/31/7/31/12/31"),
    ("AS", 487): ("ECL487.mt", 153, "59909958", "221C75BD", "29/31/10/31/9/31"),
    ("OR", 487): ("ECR487.mt", 152, "6ECD2453", "8BBC216E", "31/1/9/31/31/19"),
    ("AS", 152): ("ECL152.mt", 2, "C9F16FB8", "2E54E0E4", "22/15/23/29/23/26"),
    ("OR", 152): ("ECR152.mt", 2, "7F50826C", "E85C1E71", "17/1/4/13/27/25"),
    ("AS", 155): ("ECL155.mt", 3, "5964E325", "3BA511F3", "29/0/19/25/19/8"),
    ("OR", 155): ("ECR155.mt", 2, "4241B9C3", "1D1E9C22", "25/16/17/6/30/23"),
    ("AS", 158): ("ECL158.mt", 2, "954466B4", "753AE373", "20/28/31/8/11/17"),
    ("OR", 158): ("ECR158.mt", 3, "5BBAFBC9", "C4807714", "7/21/15/29/17/1"),
    ("AS", 495): ("ECL495.mt", 2, "0EE290E1", "A512198B", "18/17/30/9/12/23"),
    ("OR", 495): ("ECR495.mt", 3, "6AB335D9", "173DBEAB", "20/14/11/19/16/8"),
    ("AS", 498): ("ECL498.mt", 2, "F9360FFF", "18A51418", "1/20/18/17/30/9"),
    ("OR", 498): ("ECR498.mt", 2, "F6D0F403", "916F6A53", "20/24/1/26/13/18"),
    ("AS", 501): ("ECL501.mt", 3, "DC5DA485", "640C98D3", "14/24/5/0/4/26"),
    ("OR", 501): ("ECR501.mt", 2, "0D97E895", "D1AE4A64", "13/18/1/23/13/27"),
    ("AS", 387): ("ECL387.mt", 3, "BDDA1303", "81F148F4", "5/24/18/30/17/31"),
    ("OR", 387): ("ECR387.mt", 3, "6657C9AF", "02113D56", "31/28/28/5/24/2"),
    ("AS", 390): ("ECL390.mt", 2, "9235F879", "F755C8CA", "17/31/8/9/24/15"),
    ("OR", 390): ("ECR390.mt", 2, "1EBE9A93", "BA0B7F85", "23/2/30/13/9/14"),
    ("AS", 393): ("ECL393.mt", 3, "F5518CC0", "7368A1E3", "14/15/31/9/3/27"),
    ("OR", 393): ("ECR393.mt", 2, "4E490F0A", "724DC246", "20/9/3/16/7/31"),
    ("AS", 485): ("ECL485.mt", 78, "30BFBD1F", "0866B934", "31/25/4/31/31/4"),
    ("OR", 485): ("ECR485.mt", 79, "F2E8362D", "163C7C58", "16/31/11/31/14/31"),
    ("AS", 488): ("ECL488.mt", 78, "DB136884", "73E85150", "31/12/31/12/31/12"),
    ("OR", 488): ("ECR488.mt", 79, "24624B4C", "89DB501E", "10/31/31/1/27/31"),
    ("AS", 644): ("ECL644.mt", 78, "D43CD959", "AA5FE58F", "31/17/31/10/31/10"),
    ("OR", 643): ("ECR643.mt", 78, "4852D49B", "852BCEAB", "25/31/31/26/31/17"),
    ("AS", 646): ("ECL646.mt", 79, "FB1962A9", "EB863610", "6/3/2/31/31/31"),
    ("OR", 646): ("ECR646.mt", 78, "239FB2EF", "201B023F", "11/1/31/31/2/31"),
    ("AS", 638): ("ECL638.mt", 78, "B7C1D924", "703740B6", "12/31/31/31/19/19"),
    ("OR", 638): ("ECR638.mt", 79, "274B09B9", "EFE0449F", "31/31/10/29/16/31"),
    ("AS", 639): ("ECL639.mt", 79, "3A0A54B1", "2A4325A8", "16/31/4/31/26/31"),
    ("OR", 639): ("ECR639.mt", 78, "2A7BD590", "CF4D5EEE", "31/31/31/8/3/7"),
    ("AS", 640): ("ECL640.mt", 79, "DE797C69", "38F9071E", "21/8/31/23/31/31"),
    ("OR", 640): ("ECR640.mt", 79, "304C3BD9", "DA3AD2E1", "13/31/27/8/31/31"),
    ("AS", 480): ("ECL480.mt", 79, "42716F90", "2120B76A", "31/3/31/18/31/19"),
    ("OR", 480): ("ECR480.mt", 78, "9BC34A7E", "10D01A85", "31/18/31/21/31/0"),
    ("AS", 481): ("ECL481.mt", 79, "6CC4AB20", "1C1A1EC8", "0/4/24/31/31/31"),
    ("OR", 481): ("ECR481.mt", 78, "D77F3314", "56438B3B", "31/31/21/30/31/2"),
    ("AS", 482): ("ECL482.mt", 78, "25315D09", "C469F90B", "31/24/17/31/31/31"),
    ("OR", 482): ("ECR482.mt", 78, "6620C110", "846CB9FD", "2/31/31/18/31/19"),
    ("AS", 243): ("ECL243.mt", 78, "1A16C72E", "591DBC5C", "25/31/31/21/4/31"),
    ("OR", 243): ("ECR243.mt", 79, "41E0A48A", "50FE6677", "0/31/4/20/31/31"),
    ("AS", 244): ("ECL244.mt", 79, "551AC89C", "C2A9D911", "13/31/14/31/31/31"),
    ("OR", 244): ("ECR244.mt", 79, "0FE9162F", "55D3676A", "23/31/31/31/12/14"),
    ("AS", 245): ("ECL245.mt", 79, "BDE079E1", "555470AA", "26/10/31/4/31/31"),
    ("OR", 245): ("ECR245.mt", 79, "0C2989AE", "9456B27B", "31/8/17/31/6/31"),
    ("AS", 377): ("ECL377.mt", 252, "E4A726B6", "B7AFFA3D", "31/31/0/23/31/22"),
    ("OR", 377): ("ECR377.mt", 252, "4BB4FFA2", "3B2D0159", "9/31/26/8/31/31"),
    ("AS", 378): ("ECL378.mt", 247, "AE4AB2B3", "9D4494A1", "9/21/19/31/31/31"),
    ("OR", 378): ("ECR378.mt", 246, "886C3408", "A393796D", "29/31/8/31/31/5"),
    ("AS", 386): ("ECL386.mt", 363, "EBE51DD6", "2A599090", "31/18/11/10/31/31"),
    ("OR", 386): ("ECR386.mt", 362, "553143E6", "C80FAFED", "4/31/0/1/31/31"),
    ("AS", 384): ("ECL384.mt", 62, "010CFFBA", "C51F24A8", "13/31/31/11/2/31"),
    ("OR", 384): ("ECR384.mt", 62, "F5332F58", "4155282A", "31/22/31/31/17/18"),
    ("AS", 486): ("ECL486.mt", 62, "2B5128B3", "5B530217", "31/10/4/30/31/31"),
    ("OR", 486): ("ECR486.mt", 62, "9213C2CE", "2E2439E1", "24/10/31/31/21/31"),
    ("AS", 379): ("ECL379.mt", 227, "70198C5E", "7EB947CB", "17/12/31/31/31/9"),
    ("OR", 379): ("ECR379.mt", 227, "E54E4039", "BDC3C823", "26/2/31/22/31/31"),
    ("AS", 442): ("ECL442.mt", 63, "35540EC9", "83F751C0", "30/16/0/7/6/0"),
    ("OR", 442): ("ECR442.mt", 62, "76E79F83", "99A7E31D", "8/10/16/19/3/11"),
    ("AS", 175): ("ECL175.mt", 3, "33A7F58C", "843912EC", "20/2/2/21/16/9"),
    ("OR", 175): ("ECR175.mt", 3, "B5667BB1", "E74AC6C6", "13/15/25/4/0/15"),
    ("OR", 383): ("ECR383.mt", 3920, "963481B4", "A2A0D3CA", "31/31/31/1/15/5"),
    ("AS", 382): ("ECL382.mt", 3935, "5E7E8E32", "743C025B", "31/31/31/21/5/11"),
    ("OR", 222): ("ECR222.mt", 3, "1504C39F", "B4EA8552", "31/2/13/15/31/5"),
    ("AS", 222): ("ECL222.mt", 3, "75538A93", "24B8AC19", "31/11/17/7/31/28"),
    **{(g, 101): (GAME_CODES[g] + "101.mt", *sites[0][1:]) for g, sites in ELECTRODE_SITES.items()},
    ("AS", "space-352"): ("ECL352.mt", 62, "9A75ECEF", "BEE1B0E6", "5/10/17/4/5/10"),
    ("OR", "space-352"): ("ECR352.mt", 62, "4832EDB3", "F048CA2B", "5/25/1/10/29/6"),
    ("AS", "lavaridge-352"): ("ECL352.mt", 63, "AD3E8D8E", "E15C59BD", "11/14/16/5/0/27"),
    ("OR", "lavaridge-352"): ("ECR352.mt", 62, "7F3FC3CD", "6CF905DA", "14/11/1/17/28/31"),
    **{(g, 352): (GAME_CODES[g] + "352.mt", *sites[0][1:]) for g, sites in KECLEON_SITES.items()},
    ("AS", 300): ("ECL300.mt", 2, "8239D313", "091C614F", "4/9/13/22/9/31"),
    ("OR", 300): ("ECR300.mt", 3, "4999AB89", "BEB78F77", "13/8/23/11/12/31"),
    ("AS", 319): ("ECL319.mt", 2, "EAA411EE", "D2F6CBE6", "20/8/20/8/19/2"),
    ("AS", 323): ("ECL323.mt", 3, "48CCD4DC", "42932C0C", "10/13/2/6/20/2"),
    ("OR", 319): ("ECR319.mt", 3, "3BACF860", "45C2AAEE", "30/27/10/14/0/16"),
    ("OR", 323): ("ECR323.mt", 3, "A7253C57", "D67016ED", "19/15/1/31/5/24"),
    ("AS", 374): ("ECL374.mt", 3, "411C546B", "85D6D2B4", "22/15/31/29/31/22"),
    ("OR", 374): ("ECR374.mt", 3, "CA39730B", "85C148FC", "14/6/31/24/31/11"),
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
    if (game, species, int(line)) == ("US", 794, 273):
        return game, "first-794"
    if (game, species, int(line)) == ("UM", 797, 276):
        return game, "first-797"
    if (game, species, int(line)) in (("US", 794, 45), ("UM", 795, 46), ("US", 798, 49), ("UM", 797, 48)):
        return game, f"repeat-{species}"
    if game in PAIRS["USUM"] and species == 793 and int(line) == 272:
        return game, "first-793"
    if game in PAIRS["USUM"] and species == 793 and int(line) == 44:
        return game, "repeat-793"
    if game in PAIRS["USUM"] and species == 796 and int(line) == 47:
        return game, "repeat-796"
    if game in PAIRS["USUM"] and species == 799 and int(line) == 50:
        return game, "repeat-799"
    if game in PAIRS["USUM"] and species == 718 and int(line) == 141:
        return game, "cave-718"
    if game in PAIRS["USUM"] and species == 718 and int(line) == 142:
        return game, "dex-718"
    if game in PAIRS["USUM"] and species == 718 and int(line) in (143, 144):
        return game, "cell-10" if int(line) == 143 else "cell-50"
    if game in PAIRS["SM"] and species == 718 and int(line) in (338, 339):
        return game, "cell-10" if int(line) == 338 else "cell-50"
    if game in PAIRS["USUM"] and species == 25 and int(line) == 228:
        return game, "surf-25"
    if game in PAIRS["USUM"] and species == 25 and int(line) == 229:
        return game, "cap-25"
    if game not in GEN6 and species == 142 and group == "In-Game Gift":
        return game, "gift-142"
    if game in PAIRS["ORAS"] and species == 352 and int(line) == 141:
        return game, "lavaridge-352"
    if game in PAIRS["ORAS"] and species == 352 and int(line) == 142:
        return game, "space-352"
    # The same three species appear as both starters and postgame trades.
    if game in PAIRS["XY"] and group == "In-Game Trade" and species in XY_POSITIONS:
        return game, f"shauna-{species}"
    return game, species


def evidence(game, species, group, line):
    key = sample_key(game, species, group, line)
    wild = key in WILD
    if key in KECLEON and int(line) != 140:
        return ["待测"] + [""] * 13
    ring_group = "Johto Legendary" if species <= 250 else "Sinnoh Legendary" if species <= 488 else "Unova Legendary"
    if key not in SAMPLES or group != ("Kanto Legendary" if key in SPACE_WILDS and species == 150 else "Ultra Space Wilds" if key in SPACE_WILDS else "UB (First Encounter)" if key in UB_SCENES and key[1].startswith("first-") else "Alola Legendary" if key in UB_SCENES else "Kalos Legendary" if key in DEXIO or key in CAVE_ZYGARDE or key in CELLS and game in PAIRS["USUM"] else ("Alola Legendary" if game in PAIRS["USUM"] else "Legendary") if key in MAGEARNA or key in TAPU or key in ALTAR or key in TRAIL or key in NULL_GIFT or key in POIPOLE else ring_group if key in BELLS or key in RINGS or key in RIFTS or key in STORMS else "Sinnoh Legendary" if key in GIGAS else "Hoenn Legendary" if key in ISLAND or key in ORIGIN or key in SKY_PILLAR or key in REGI or key in TICKETS else "Legendary" if key in CELLS or key in MASCOTS or key in KALOS_LEGENDS else "In-Game Gift" if key in SURF_GIFTS or key in CAP_GIFTS or key in PORYGON or key in AERO_GIFTS or key in NURSERY or key in TOWER or key in LAPRAS or key in COSPLAY or key in LAVARIDGE_EGGS or key in RESORT or key in BELDUM or key in CASTFORM else "Fossils" if key in FOSSILS else "In-Game Trade" if key in TRADES else "Normal Stationary" if wild else "Starters"):
        return ["待测"] + [""] * 13
    archive = EXTRA.get(key, ARCHIVES[game])
    six = game in GEN6
    inputs = "等待 → 按住 A 单步 3 次 → 松开"
    if key in NURSERY:
        version = "1.2"
        message = "得到了蛋！" if game in PAIRS["USUM"] else "获得了蛋！"
        inputs = f"寄放屋柜台 → 选择「是」 → 「{message}」按住 A 单步 5 次 → 松开"
    elif key in TAUROS or key in TALONFLAME:
        version = "1.2"
        inputs = f"波尼险路 → 选择队伍第 2 位的穿着熊 → 「是穿着熊和{NAMES[species - 1]}的新旅程哦！」按住 A 单步 5 次 → 松开"
    elif key in SHELLOS or key in STEENEE:
        version = "1.2"
        inputs = f"海上居民之村 → 选择队伍第 2 位的布鲁皇 → 「{NAMES[species - 1]}就拜托你了哦。」按住 A 单步 5 次 → 松开"
    elif key in GOLEM or key in TREVENANT:
        version = "1.2"
        offer, message = ("鬼斯通", "进行一下宝可梦交换吧？") if key in GOLEM else ("小木灵", "腐烂的树桩上变成的……")
        inputs = f"Tapu Village 宝可梦中心 → 选择队伍第 2 位的{offer} → 「{message}」按住 A 单步 5 次 → 松开"
    elif key in ARBOK:
        version = "1.2"
        inputs = "8 号道路宝可梦中心 → 选择队伍第 2 位的喇叭啄鸟 → 「喇叭啄鸟，你好！」按住 A 单步 5 次 → 松开"
    elif key in HAPPINY:
        version = "1.2"
        inputs = "Malie City → 选择队伍第 2 位的顽皮熊猫 → 「顽皮熊猫，你好。」按住 A 单步 5 次 → 松开"
    elif key in BARBOACH:
        version = "1.2"
        inputs = "Royal Avenue 宝可梦中心 → 选择队伍第 2 位的玛瑙水母 → 「泥泥鳅也拜托你了！」按住 A 单步 5 次 → 松开"
    elif key in POLIWHIRL:
        version = "1.2"
        inputs = "Konikoni City 宝可梦中心 → 选择队伍第 2 位的超音蝠 → 「蚊香君也拜托你了！」按住 A 单步 5 次 → 松开"
    elif key in BOUNSWEET or key in NOIBAT:
        version = "1.2"
        inputs = "5 号道路宝可梦中心 → 选择队伍第 2 位的小约克 → 「嗯，交换吧！」按住 A 单步 5 次 → 松开"
    elif key in MACHOP or key in HAWLUCHA:
        version = "1.2"
        inputs = f"2 号道路宝可梦中心 → 选择队伍第 2 位的烈雀 → 「{NAMES[species - 1]}也拜托你了！」按住 A 单步 5 次 → 松开"
    elif key in PIKIPEK:
        version = "1.2"
        inputs = "1 号道路捕捉教学后 → 草丛入口读档 → 摇杆向上单步 110 次 → 松开 → 命中暂停后自行捕捉"
    elif key in KALOS_LEGENDS and species in (144, 145, 146):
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
    elif key in UB_SCENES and key[1] == "first-794":
        version = "1.2"
        inputs = "初次遭遇 → 藤蔓上面朝上停下 → 向上推摇杆单步 180 次 → 松开 → 命中暂停后自行捕捉"
    elif key in UB_SCENES and key[1] == "first-797":
        version = "1.2"
        inputs = "初次遭遇 → 面朝发光的竹笋，在土堆前停下 → 按住 A 单步 5 次 → 松开 → 命中暂停后自行捕捉"
    elif key in UB_SCENES and key[1] == "first-793":
        version = "1.2"
        inputs = "初次遭遇 → 石头前等 A 提示 → 按住 A 单步 5 次 → 松开 → 命中暂停后自行捕捉"
    elif key in UB_SCENES:
        version = "1.2"
        inputs = f"再次遭遇 → 面朝{NAMES[species - 1]}走到正前方 → 按住 A 单步 5 次 → 松开 → 命中暂停后自行捕捉"
    elif key in DEXIO:
        version = "1.2"
        inputs = "16 号道路 → 战胜德克希欧 → 「得到了基格尔德！」按住 A 单步 5 次 → 松开 → 自动跳过昵称 → 命中暂停"
    elif key in EXEGGUTOR:
        version = "1.2"
        inputs = "向前走触发剧情 → 莉莉艾惊呼并喊出玩家名字时按住 A 单步 5 次 → 松开 → 命中暂停后自行捕捉"
    elif key in ALTAR:
        version = "1.2"
        inputs = "剧情结束后走到目标正前方，面朝它停下 → 按住 A 单步 5 次 → 松开 → 命中暂停后自行捕捉"
    elif key in TRAIL:
        version = "1.2"
        inputs = "走到目标正前方，面朝它停下 → 按住 A 单步 5 次 → 松开 → 命中暂停后自行捕捉"
    elif key in NULL_GIFT:
        version = "1.2"
        inputs = "停在「得到了属性：空！」 → 按住 A 单步 5 次 → 松开 → 命中暂停"
    elif key in POIPOLE:
        version = "1.2"
        inputs = "返回后与调查队员对话 → 选择「我知道了」 → 停在「得到了毒贝比！」 → 按住 A 单步 5 次 → 松开 → 命中暂停"
    elif key in SPACE_WILDS:
        version = "1.2"
        inputs = "在图示位置面朝上，读档后原地等待 → 按住摇杆上单步 110 次 → 松开 → 命中暂停后自行捕捉"
    elif key in TAPU:
        version = "1.2"
        inputs = "调查遗迹里的石像 → 叫声对话按住 A 单步 5 次 → 松开 → 命中暂停后自行捕捉"
    elif key in CAVE_ZYGARDE:
        version = "1.2"
        inputs = "洞窟 → 调查基格尔德 → 叫声对话按住 A 单步 5 次 → 松开 → 命中暂停后自行捕捉"
    elif key in CELLS:
        version = "1.2"
        form = "10" if key[1] == "cell-10" else "50"
        inputs = f"16 号道路 → 合成 → 仅基格尔德多面体 → {form}% 形态对话按住 A 单步 5 次 → 松开单步 35 次 → 核对入球画面 → 按住 A 单步 5 次后松开 → 自动跳过图鉴和昵称"
    elif key in MAGEARNA:
        version = "1.2"
        verb = "得到了" if game in PAIRS["USUM"] else "获得了"
        inputs = f"商场二楼 → 「{verb}玛机雅娜！」按住 A 单步 5 次 → 松开 → 自动跳过昵称 → 命中暂停"
    elif key in SURF_GIFTS:
        version = "1.2"
        inputs = "Heahea City → 刷新 4 个冲浪点的纪录 → 选择是 → 「得到了皮卡丘！」按住 A 单步 5 次 → 松开 → 命中暂停"
    elif key in CAP_GIFTS:
        version = "1.2"
        inputs = "皮卡丘山谷 → 「得到了皮卡丘！」按住 A 单步 5 次 → 松开 → 命中暂停"
    elif key in PORYGON:
        version = "1.2"
        verb = "得到了" if game in PAIRS["USUM"] else "获得了"
        choice = " → 选择是" if game in PAIRS["USUM"] else ""
        inputs = f"15 号道路 Aether House 右侧房间{choice} → 「{verb}多边兽！」按住 A 单步 5 次 → 松开 → 自动跳过图鉴和昵称"
    elif key in AERO_GIFTS:
        version = "1.2"
        verb = "得到了" if game in PAIRS["USUM"] else "获得了"
        inputs = f"Seafolk Village 西南船屋 → 选择是 → 「{verb}化石翼龙！」按住 A 单步 5 次 → 松开 → 自动跳过图鉴和昵称"
    elif key in FOSSILS and game not in GEN6:
        version = "1.2"
        inputs = f"8 号道路 → 选择对应化石 → 「获得了{NAMES[species - 1]}！」按住 A 单步 5 次 → 松开 → 自动跳过图鉴和昵称"
    elif key in FOSSILS:
        version = "1.4" if game in PAIRS["ORAS"] else "1.5"
        inputs = f"选择对应化石 → 研究员返回后说出名字时{inputs}"
    elif key in BIRCH:
        version = "1.4"
        inputs = f"101 号道路 → 背包选择{NAMES[species - 1]} → 博士发放前最后一句 → 按住 A 单步 5 次 → 松开"
    elif key in LAB_GIFTS:
        version = "1.5"
        inputs = f"下屏 ({80 + 80 * ((species - 1) // 3)},125) → A → 确认 → 博士念名字时{inputs}"
    elif key in HOTELS:
        version = "1.5"
        guest = "登山男 / 暴鲤龙" if species == 129 else "女仆 / 掘掘兔"
        inputs = f"旅馆 {guest} → 队伍第 2 位 → 确认 → 最后一句对话{inputs}"
    elif key in SPACE:
        version = "1.4"
        inputs = "Mossdeep Space Center 一楼 → 从宇航服正下方向上调查 → 选择是 → 「おそいかかってきた！」 → 按住 A 单步 5 次 → 松开 → 命中暂停后自行捕捉"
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
    elif key in STORMS:
        version = "1.4"
        party = "龙卷云、雷电云" if species == 645 else "飘浮泡泡"
        inputs = f"带上{party} → 从 120 号道路起飞 → 向北直飞进入黑云 → 「はい」按住 A 单步 5 次 → 松开 → 命中暂停后自行捕捉"
    elif key in RIFTS:
        version = "1.4"
        party = "帝牙卢卡、帕路奇亚" if species == 487 else "由克希、艾姆利多、亚克诺姆"
        inputs = f"带上{party} → 从 120 号道路起飞 → 西南海面调查裂缝 → 「はい」按住 A 单步 5 次 → 松开 → 命中暂停后自行捕捉"
    elif key in BELLS:
        version = "1.4"
        inputs = ("水下确认冲浪，向下退到楼梯外侧，再沿中央向上触发光环" if species == 249 else "从船舱向上出门，沿斜梁走到光环前") + " → 对话至「はい」按住 A 单步 5 次 → 松开 → 命中暂停后自行捕捉"
    elif key in RINGS:
        version = "1.4"
        location = ("Trackless Forest" if 243 <= species <= 245 else "Nameless Cavern" if 480 <= species <= 482
                    else "Pathless Plain" if 638 <= species <= 640 else NAMES[species - 1])
        inputs = f"{location} → 与光环互动 → 「はい」按住 A 单步 5 次 → 松开 → 命中暂停后自行捕捉"
    elif key in SKY_PILLAR:
        version = "1.4"
        prompt = "直走到烈空坐面前按 A → 叫声画面" if species == 384 else "再战时调查黑色三角形 → 第二页石板文本"
        inputs = f"塔顶向下走 → 下梯子再原路返回 → {prompt} → 按住 A 单步 5 次 → 松开 → 命中暂停后自行捕捉"
    elif key in GIGAS:
        version = "1.4"
        inputs = "白天带齐三只前置宝可梦，雷吉艾斯有昵称并携带不融冰 → 进入内室 → 冰面中央 → 地鸣后按 A → 「ズッ　ズッ！！」 → 按住 A 单步 5 次 → 松开 → 命中暂停后自行捕捉"
    elif key in REGI:
        version = "1.4"
        inputs = "穿过石门 → 直走到目标正下方面朝上 → 按住 A 单步 5 次 → 松开 → 命中暂停后自行捕捉"
    elif key in SPIRITOMB:
        version = "1.4"
        inputs = f"海紫堇 → 「……」按 A → 「ユラーッ！」{inputs} → 命中暂停后自行捕捉"
    elif key in ORIGIN:
        version = "1.4"
        inputs = f"觉醒祠最深处平台前端正中间，面朝上{inputs} → 等待剧情 → 命中暂停后自行捕捉"
    elif key in TICKETS:
        version = "1.4"
        inputs = f"南方孤岛瀑布前 → A → 叫声对话框{inputs} → 命中暂停，自行捕捉"
    elif key in RESORT:
        version = "1.4"
        side, name = ("右", "サメハダー") if species == 319 else ("左", "バクーダ")
        inputs = f"进屋 → 从下方与{side}侧 NPC 对话 → 「はい」 → 「{name}を　うけとった！」 → 按住 A 单步 5 次 → 松开"
    elif key in BELDUM:
        version = "1.4"
        inputs = "进屋 → 调查桌上精灵球 → 「はい」 → 「ダンバルを　てもちに　くわえた！」 → 按住 A 单步 5 次 → 松开"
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
        wild = key in WILD
        if key in UB_SCENES and (configured["level"] != 60 or configured["shiny_locked"] or r["Gift"]):
            raise ValueError(r["ID"])
        if key in DEXIO and (configured["level"] != 63 or not configured["shiny_locked"]
                             or r["Forme"] != "2" or r["Gift"] != "true"):
            raise ValueError(r["ID"])
        if key in EXEGGUTOR and (configured["level"] != 40 or not configured["shiny_locked"] or r["Forme"] != "1" or r["Gift"]):
            raise ValueError(r["ID"])
        if key in ALTAR and (configured["level"] != 55 or not configured["shiny_locked"] or r["Forme"] or r["Gift"]):
            raise ValueError(r["ID"])
        if key in TRAIL and (configured["level"] != 60 or not configured["shiny_locked"] or r["Forme"] or r["Gift"]):
            raise ValueError(r["ID"])
        if key in NULL_GIFT and (configured["level"] != (60 if game in PAIRS["USUM"] else 40) or configured["shiny_locked"] or r["Forme"] or r["Gift"] != "true"):
            raise ValueError(r["ID"])
        if key in POIPOLE and (configured["level"] != 40 or configured["shiny_locked"] or r["Forme"] or r["Gift"] != "true"):
            raise ValueError(r["ID"])
        if key in SPACE_WILDS and (configured["level"] != 60 or configured["shiny_locked"] != (species != 150) or r["Forme"] or r["Gift"]):
            raise ValueError(r["ID"])
        if key in TAPU and (configured["level"] != 60 or not configured["shiny_locked"] or r["Forme"] or r["Gift"]):
            raise ValueError(r["ID"])
        if key in CAVE_ZYGARDE and (configured["level"] != 60 or not configured["shiny_locked"]
                                    or configured["npc"] != int(r["NPC"]) or r["Forme"] or r["Gift"]):
            raise ValueError(r["ID"])
        if key in CELLS:
            ultra = game in PAIRS["USUM"]
            if (species != 718 or r["Forme"] != {"cell-10": "1", "cell-50": "3"}[key[1]]
                    or r["分类"] != ("Kalos Legendary" if ultra else "Legendary")
                    or configured["species"] != species or not configured["shiny_locked"]
                    or configured["delay"] != int(r["Delay"]) or configured["npc"] != int(r["NPC"])):
                raise ValueError(f"Wrong Zygarde assembly reference at {r['ID']}")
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
    targets = [r for r in rows if r["范围"] in ("定点与礼物", "野生 UB")]
    if len(targets) != 536:
        raise ValueError(f"Unexpected 3DS target count {len(targets)}")
    done = sum(r["状态"] != "待测" for r in targets)
    print(f"3DS {done}/{len(targets)} ({done / len(targets):.2%}), remaining {len(targets) - done}")
    for game in ORDER:
        group = [r for r in targets if r["版本"] == game]
        measured = sum(r["状态"] != "待测" for r in group)
        print(f"  {game} {measured}/{len(group)} ({measured / len(group):.2%})")
    if verify_drivers:
        print("verified driver logs", verified_logs)


def acceptance_entries(row):
    game = row["版本"]
    if game in PAIRS["USUM"] and row["来源"] in ("Gen7/PKM7.cs#44", "Gen7/PKM7.cs#272"):
        encounter = "初次" if row["来源"].endswith("#272") else "再次遭遇"
        yield dict(row, 宝可梦=f"{row['宝可梦']} ({encounter})")
        return
    if game in PAIRS["USUM"] and row["来源"] in ("Gen7/PKM7.cs#141", "Gen7/PKM7.cs#142"):
        level = 60 if row["来源"].endswith("#141") else 63
        yield dict(row, 宝可梦=f"{row['宝可梦']} (Lv. {level})")
        return
    if int(row["编号"]) == 718 and row["Forme"] in ("1", "3") and game not in GEN6:
        form = {"1": "10%", "3": "50%"}[row["Forme"]]
        yield dict(row, 宝可梦=f"{row['宝可梦']} ({form})")
        return
    if row["来源"] == "Gen6/PKM6.cs#142" and int(row["编号"]) == 352:
        yield dict(row, 宝可梦=f"{row['宝可梦']} (Mossdeep Space Center)")
        return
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
    if key in UB_SCENES:
        expected = {
            793: (1, 244, 2115, 1940, 0),
            794: (1, 253, 4273, 690, 2506),
            795: (1, 251, 2259, 2470, 0),
            796: (1, 249, 2050, 1930, 500),
            797: (1, 250, 2364, 3180, 868),
            798: (1, 252, 2394, 2020, 300),
            799: (1, 255, 2039, 1590, 0),
        }[species]
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != expected:
            raise ValueError(f"Wrong UB position at {folder}")
    elif key in DEXIO:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (1, 173, 743, 1620, 0):
            raise ValueError(f"Wrong Dexio position at {folder}")
    elif key in EXEGGUTOR:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (1, 185, 2802, 7600, 200):
            raise ValueError(f"Wrong Exeggutor Island position at {folder}")
    elif key in ALTAR:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (1, 177 if game == "SN" else 179, 2440, 5380, 100):
            raise ValueError(f"Wrong altar at {folder}")
    elif key in TRAIL:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (1, 7, 2050, 6930, 0):
            raise ValueError(f"Wrong trail at {folder}")
    elif key in NULL_GIFT:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (1, 197, 26200, 17729, -1200):
            raise ValueError(f"Wrong Type: Null gift at {folder}")
    elif key in POIPOLE:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (1, 248, 2140, 1616, 1266):
            raise ValueError(f"Wrong Poipole gift at {folder}")
    elif key in SPACE_WILDS:
        location, height = {618: (259, 4), 695: (257, 0), 450: (258, -311), 561: (256, 444), 150: (257, 0)}[species]
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (1, location, 2100, 1190.2996826171875, height):
            raise ValueError(f"Wrong Ultra Space Wilds position at {folder}")
        raw = (folder / "main").read_bytes()
        if (int.from_bytes(raw[0x1002:0x1004], "little") != location + 77 or
                int.from_bytes(raw[0x25d0:0x25d2], "little") & 0xfffe != (0xfffc if species == 150 else 0xdffe) or
                raw[0x4535] != 0):
            raise ValueError(f"Wrong Ultra Space Wilds encounter at {folder}")
    elif key in TAPU:
        maps = (11, 62, 127, 211) if game in PAIRS["USUM"] else (7, 52, 107, 182)
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (1, maps[species - 785], 1250, 1480, 338):
            raise ValueError(f"Wrong Tapu shrine at {folder}")
    elif key in CAVE_ZYGARDE:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (1, 213, 4219, 2555, 208):
            raise ValueError(f"Wrong Zygarde cave at {folder}")
    elif key in CELLS:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (1, 173 if game in PAIRS["USUM"] else 149, 956, 1550, 0):
            raise ValueError(f"Wrong Zygarde position or party at {folder}")
    elif key in MAGEARNA:
        expected = (1, 41, 3516, 1060, 210) if game in PAIRS["USUM"] else (1, 35, 3511.697998046875, 1057.66748046875, 188.5)
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != expected:
            raise ValueError(f"Wrong Magearna position or party at {folder}")
    elif key in SURF_GIFTS:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (1, 109, 2123, 2272, 0):
            raise ValueError(f"Wrong Surf Pikachu position or party at {folder}")
    elif key in CAP_GIFTS:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (1, 110, 2538, 3495, 0):
            raise ValueError(f"Wrong Pikachu Valley position or party at {folder}")
    elif key in PORYGON:
        expected = (1, 169 if game in PAIRS["USUM"] else 145, 17166, 374, 0)
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != expected:
            raise ValueError(f"Wrong Porygon position or party at {folder}")
    elif key in AERO_GIFTS:
        expected = (1, 217 if game in PAIRS["USUM"] else 186, 916, 567, 0)
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != expected:
            raise ValueError(f"Wrong Aerodactyl position or party at {folder}")
    elif key in FOSSILS:
        if game in GEN6:
            expected = (2, 287, 225, 459, 2) if game in PAIRS["ORAS"] else (2, 49, 369, 261, 3)
        else:
            expected = (1, 101 if game in PAIRS["USUM"] else 86, 2000, 1525, 0)
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != expected:
            raise ValueError(f"Wrong fossil position or party at {folder}")
    elif key in LAB_GIFTS:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (2, 85, 81, 171, 3):
            raise ValueError(f"Wrong lab position or party at {folder}")
    elif key in HOTELS:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"]) != (2, 18, 171, 405 if species == 129 else 387):
            raise ValueError(f"Wrong hotel position or party at {folder}")
    elif key in SPACE:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (2, 19, 4797, 2745, 146):
            raise ValueError(f"Wrong Mossdeep approach at {folder}")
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
    elif key in BIRCH:
        stage = int(archive.split("/")[1][-1])
        raw = (folder / "main").read_bytes()
        work = lambda i: int.from_bytes(raw[0x14A00+2*i:0x14A02+2*i], "little")
        if ((meta["map_id"], meta["x"], meta["y"], meta["z"], meta["party"]) != (223, 279, 315, 2, 2)
                or raw[0x1406] != 1 or work(247) != 1+3*stage or work(123) != 3*stage):
            raise ValueError(f"Wrong Birch stage at {folder}")
    elif key in STORMS:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (4 if species == 645 else 3, 48, 2115, 2079, -52):
            raise ValueError(f"Wrong storm takeoff at {folder}")
    elif key in RIFTS:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (4 if species == 487 else 5, 48, 2115, 2079, -52):
            raise ValueError(f"Wrong rift takeoff at {folder}")
    elif key in BELLS:
        raw = (folder / "main").read_bytes()
        position = (154, 351, 261, -58) if species == 249 else (146, 369, 45, 198)
        def active(flag):
            return raw[0x14CF0 + flag // 8] & (1 << (flag % 8))
        if (meta["party"] != 2 or (meta["map_id"], meta["x"], meta["y"], meta["z"]) != position
                or not active(179) or not active(301) or active(2910 if species == 249 else 2911)):
            raise ValueError(f"Wrong Sea Mauville save at {folder}")
    elif key in RINGS:
        raw = (folder / "main").read_bytes()
        fixed = {
            485: ((167, 261, 135, 0), 2917), 488: ((467, 171, 189, 45), 2920),
            643: ((527, 387, 369, 27), 2926), 644: ((527, 387, 369, 27), 2927),
            646: ((528, 369, 153, -45), 2929),
        }
        if species in fixed:
            position, event = fixed[species]
        elif species <= 245:
            position, event = (468, 369, 117, -36), 2907 + species - 243
        elif species <= 482:
            position, event = (526, 369, 153, -45), 2912 + species - 480
        else:
            position, event = (469, 135, 135, 72), 2921 + species - 638
        if ((meta["map_id"], meta["x"], meta["y"], meta["z"]) != position
                or raw[0x1406] != 0 or raw[0x14CF0 + event // 8] & (1 << (event % 8))
                or int.from_bytes(raw[8198:8200], "little") != position[0]
                or int.from_bytes(raw[8200:8202], "little") != 8277):
            raise ValueError(f"Wrong ring or event at {folder}")
    elif key in SKY_PILLAR:
        raw = (folder / "main").read_bytes()
        y, stage, flag = (495, 8, 940) if species == 384 else (531, 9, 1041)
        if ((meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (2, 181, 729, y, 92)
                or raw[0x14CF0 + flag // 8] & (1 << (flag % 8))
                or raw[0x14A00 + 410] != stage or raw[0x14A00 + 418] != stage - 5):
            raise ValueError(f"Wrong Sky Pillar stage at {folder}")
    elif key in GIGAS:
        raw = (folder / "main").read_bytes()
        if ((meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (5, 158, 225, 99, 2)
                or raw[0x14CF0 + 366] & 112 != 112 or raw[0x14CF0 + 43] & 16 or raw[0x14CF0 + 364] & 64):
            raise ValueError(f"Wrong Regigigas approach at {folder}")
    elif key in REGI:
        i = species - 377
        raw = (folder / "main").read_bytes()
        if ((meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (2, (77, 158, 159)[i], 225, 99, 2)
                or raw[0x1406] or raw[0x14CF0 + 131] & (16 << i)
                or not raw[0x14CF0 + 375] & (16 << i) or raw[0x14CF0 + 366] & (16 << i)):
            raise ValueError(f"Wrong cave or event at {folder}")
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
    elif key in RESORT:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (2, 211, 1467, 1089, 74):
            raise ValueError(f"Wrong Battle Resort approach at {folder}")
    elif key in BELDUM:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (2, 19, 3555, 2691, 38):
            raise ValueError(f"Wrong Beldum approach at {folder}")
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
    elif key in NURSERY and game in PAIRS["USUM"]:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (1, 102, 2100, 2075, 0):
            raise ValueError(f"Wrong USUM Nursery save at {folder}")
    elif key in NURSERY:
        if (meta["party"] != 1 or meta["map_id"] != 87 or abs(meta["x"]-2099.952)>0.01
                or abs(meta["y"]-2037.732)>0.01 or meta["z"] != 5):
            raise ValueError(f"Wrong Nursery save at {folder}")
    elif key in POLIWHIRL:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (2, 94, 1587, 2302, 0):
            raise ValueError(f"Wrong Konikoni trade at {folder}")
    elif key in TAUROS or key in TALONFLAME:
        expected = (2, 197 if key in TAUROS else 168, 25900, 3618, -1200)
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != expected:
            raise ValueError(f"Wrong Poni Gauntlet trade at {folder}")
        offset, zone = (0x1002, 270) if key in TAUROS else (0xE02, 237)
        if int.from_bytes((folder / "main").read_bytes()[offset:offset+2], "little") != zone:
            raise ValueError(f"Wrong Poni Gauntlet zone at {folder}")
    elif key in SHELLOS or key in STEENEE:
        expected = (2, 197, 18675, 16879, -1250) if key in SHELLOS else (2, 168, 17765, 19002, -1250)
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != expected:
            raise ValueError(f"Wrong Seafolk trade at {folder}")
    elif key in GOLEM or key in TREVENANT:
        expected = (2, 163 if key in GOLEM else 192, 1761, 2504, 0)
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != expected:
            raise ValueError(f"Wrong Tapu Village trade at {folder}")
    elif key in ARBOK or key in HAPPINY:
        expected = (2, 113, 1696, 2440, 0) if key in ARBOK else (2, 139, 2666, 2328, 0)
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != expected:
            raise ValueError(f"Wrong trade position or party at {folder}")
    elif key in BARBOACH:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (2, 112, 2859, 2211, 0):
            raise ValueError(f"Wrong Royal Avenue trade at {folder}")
    elif key in NOIBAT:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (2, 116, 1732, 2167, 0):
            raise ValueError(f"Wrong Route 5 trade at {folder}")
    elif key in HAWLUCHA:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (2, 57, 2534, 2425, 0):
            raise ValueError(f"Wrong Route 2 trade at {folder}")
    elif key in BOUNSWEET:
        if (meta["party"], meta["map_id"], meta["x"], meta["y"], meta["z"]) != (2, 96, 1602, 2210, 0):
            raise ValueError(f"Wrong Route 5 trade at {folder}")
    elif key in MACHOP:
        if (meta["party"] != 2 or meta["map_id"] != 48 or abs(meta["x"]-2566.39)>0.01
                or abs(meta["y"]-2412.96)>0.01 or meta["z"] != 3.9375):
            raise ValueError(f"Wrong Route 2 trade at {folder}")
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
    elif key in PIKIPEK:
        if (meta["party"] != 1 or meta["map_id"] != 0 or abs(meta["x"] - 28503.6) > 0.01
                or abs(meta["y"] - 15592.3) > 0.01 or meta["z"] != -820.25):
            raise ValueError(f"Wrong Route 1 save at {folder}")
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
        if key in NURSERY and game in PAIRS["USUM"]:
            seed, frames = ("CB32D1CC", {133: 10695}) if game == "US" else ("423FCD7A", {133: 40964})
        elif key in NURSERY:
            seed, frames = ("9B7E015A", {133: 7550}) if game == "SN" else ("A741AC48", {133: 123120})
        elif key in BOUNSWEET:
            seed, frames = ("B6D28E18", {761: 8102}) if game == "SN" else ("C53A126B", {761: 58157})
        elif key in TAUROS:
            seed, frames = ("06AE7785", {128: 19280}) if game == "US" else ("42AB22C4", {128: 6549})
        elif key in TALONFLAME:
            seed, frames = ("143E3B84", {663: 12921}) if game == "SN" else ("16F725F6", {663: 33441})
        elif key in SHELLOS:
            seed, frames = ("B351256B", {422: 19248}) if game == "US" else ("F4F0006B", {422: 3064})
        elif key in STEENEE:
            seed, frames = ("2B8688EC", {762: 20232}) if game == "SN" else ("7B5BAA97", {762: 10397})
        elif key in GOLEM:
            seed, frames = ("5F8EE272", {76: 6719}) if game == "SN" else ("5A47EE6E", {76: 25062})
        elif key in TREVENANT:
            seed, frames = ("3DA00FE1", {709: 64847}) if game == "US" else ("62A47EF3", {709: 7065})
        elif key in ARBOK:
            seed, frames = ("6DF35550", {24: 15226}) if game == "US" else ("92ECD289", {24: 9453})
        elif key in HAPPINY:
            seed, frames = ("1C1953D4", {440: 14339}) if game == "SN" else ("F91B213E", {440: 6758})
        elif key in BARBOACH:
            seed, frames = ("5B1DA80D", {339: 19604}) if game == "US" else ("BF5C7CF9", {339: 4485})
        elif key in NOIBAT:
            seed, frames = ("212338B8", {714: 13484}) if game == "US" else ("9643FAD0", {714: 4477})
        elif key in POLIWHIRL:
            seed, frames = ("1D3E9873", {61: 5236}) if game == "SN" else ("E1B020DA", {61: 25529})
        elif key in HAWLUCHA:
            seed, frames = ("9EC108C1", {701: 21698}) if game == "US" else ("8311A01F", {701: 7790})
        elif key in MACHOP:
            seed, frames = ("291B6141", {66: 9900}) if game == "SN" else ("9E7E0077", {66: 94548})
        elif key in PIKIPEK:
            seed, frames = ("FACB58D9", {731: 626}) if game == "SN" else ("8DF7F19E", {731: 2624})
        elif key in EXEGGUTOR:
            seed, frames = EXEGGUTOR_SEEDS[key]
        elif key in ALTAR:
            seed, frames = ALTAR_SEEDS[key]
        elif key in TRAIL:
            seed, frames = TRAIL_SEEDS[key]
        elif key in NULL_GIFT:
            seed, frames = NULL_GIFT_SEEDS[key]
        elif key in POIPOLE:
            seed, frames = POIPOLE_SEEDS[key]
        elif key in SPACE_WILDS:
            seed, frames = SPACE_WILDS_SEEDS[key]
        elif key in TAPU:
            seed, frames = TAPU_SEEDS[key]
        elif key in UB_SCENES:
            seed, frames = UB_SEEDS[key]
        elif key in DEXIO:
            seed, frames = DEXIO_SEEDS[game]
        elif key in CAVE_ZYGARDE:
            seed, frames = ("E2B4F5A7", {718: 2541}) if game == "US" else ("4DDF9F98", {718: 14889})
        elif key in CELLS:
            seed, frames = CELLS_SEEDS[key]
        elif key in MAGEARNA:
            seed, frames = MAGEARNA_SEEDS[game]
        elif key in SURF_GIFTS:
            seed, frames = SURF_GIFTS_SEEDS[game]
        elif key in CAP_GIFTS:
            seed, frames = CAP_GIFTS_SEEDS[game]
        elif key in PORYGON:
            seed, frames = PORYGON_SEEDS[game]
        elif key in AERO_GIFTS:
            seed, frames = AERO_SEEDS[game]
        elif key in FOSSILS:
            seed, frames = ALOLA_FOSSIL_SEEDS[game]
        else:
            seed, frames = DRIVER_SEEDS[game]
        if log.splitlines()[1] != f"Seed {seed} advances {frames[species]}":
            raise ValueError(f"Unexpected driver Seed or frame at {folder}")
    if log.count("distance after restore 0") < 3 or "cancelled" not in log:
        raise ValueError(f"Missing rollback checks at {folder}")
    trial, attempts = log.split("\nhit EC ")
    predicted = attempts.splitlines()[0]
    action = "遇敌" if key in WILD else "实收"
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
    prefix = folder.parents[1].name + {129: "fish", 133: "maid", 143: "snor", 16: "pidgey", 83: "door", 208: "steel", 625: "bish", 280: "ral", 448: "luca", 131: "lap", 716: "leg", 717: "leg", 718: "zy", 150: "mew", 144: "144", 145: "145", 146: "146"}.get(species, "")
    if row["实验室目录"].split("/")[1].startswith("shauna-"):
        prefix += f"sha{species}"
    key = sample_key(row["版本"], species, row["分类"], row["来源"].split("#")[1])
    if key in FOSSILS:
        prefix += "fossil"
    if (row["版本"], species) in LAB_GIFTS:
        prefix += "lab"
    suffixes = ("Title", "ReloadBattle" if (row["版本"], species) in LAB_GIFTS else "Reload")
    if (row["版本"], species) in FOSSILS and row["版本"] in PAIRS["ORAS"]:
        suffixes = ("Reload", "Menu")
    wild = key in WILD
    if key in TRAIL or key in ALTAR or key in EXEGGUTOR:
        prefix = folder.parents[1].name + ("Trail" if key in TRAIL else "Ex" if key in EXEGGUTOR else "AltarStory")
        suffixes = ("Far", "Talk", "Call", "Hit") if key in EXEGGUTOR else ("Away" if key in TRAIL else "Far", "Wait", "Hit")
        guide = ROOT / "assets/guides" / (GAME_CODES[row["版本"]] + "A") / f"static-{species}.png"
        wait = (folder / row["等待截图"]).read_bytes()
        if any(p.read_bytes() != wait for p in (guide, folder / f"{prefix}{suffixes[-2]}.png", folder / str(species) / "wait.png")):
            raise ValueError(f"Encounter wait mismatch at {folder}")
    elif key in TAPU:
        prefix = folder.parents[1].name + f"Tapu{species}"
        suffixes = ("Near", "Touch", "Cry", "Hit")
        guide = ROOT / "assets/guides" / (GAME_CODES[row["版本"]] + "A") / f"static-{species}.png"
        wait = (folder / row["等待截图"]).read_bytes()
        if any(p.read_bytes() != wait for p in (guide, folder / f"{prefix}Cry.png", folder / str(species) / "wait.png")):
            raise ValueError(f"Tapu cry mismatch at {folder}")
    elif key in UB_SCENES and species == 793:
        prefix = folder.parents[1].name + ("NFirst" if key[1] == "first-793" else "N")
        suffixes = ("Arrival", "Far", "Wait", "Hit")
    elif key in UB_SCENES and species in (794, 795, 797, 798):
        prefix = folder.parents[1].name + {794: "BFirst" if key[1] == "first-794" else "Buzz", 795: "Phero", 797: "CeleFirst" if key[1] == "first-797" else "Cele", 798: "Karta"}[species]
        suffixes = ("Arrival", "Far", "Wait", "Hit")
    elif key in UB_SCENES and species == 796:
        prefix = folder.parents[1].name + "X"
        suffixes = ("Arrival", "Wait", "Hit")
    elif key in UB_SCENES:
        prefix = folder.parents[1].name + "799Repeat"
        suffixes = ("Wait", "Hit")
    elif key in DEXIO:
        prefix = folder.parents[1].name + "Dex"
        suffixes = ("Challenge", "Win", "Before", "Wait", "Hit")
    elif key in CAVE_ZYGARDE:
        prefix = folder.parents[1].name + "Cave"
        suffixes = ("Cry", "Hit")
    elif key in CELLS:
        prefix = folder.parents[1].name + "Cell" + key[1].split("-")[1]
        suffixes = ("Ask", "Yes", "Wait", "Form", "Ball", "Hit")
    if key in SPACE_WILDS:
        prefix = folder.parents[1].name + f"Wild{species}"
        suffixes = ("Wait", "Hit")
        guide = ROOT / "assets/guides" / (GAME_CODES[row["版本"]] + "A") / f"static-{species}.png"
        if guide.read_bytes() != (folder / f"{prefix}Wait.png").read_bytes():
            raise ValueError(f"Wrong Ultra Space Wilds guide at {folder}")
    if key in NULL_GIFT:
        prefix = folder.parents[1].name + "NullGift"
        suffixes = ("Intro", "Wait", "Hit")
    if key in POIPOLE:
        prefix = folder.parents[1].name + "Poi"
        suffixes = ("Intro", "Ask", "Wait", "Hit")
    if key in MAGEARNA:
        prefix += "Mage"
        suffixes = ("Ask", "Before", "Wait", "Hit")
    if key in SURF_GIFTS:
        prefix += "Surf"
        suffixes = ("Ask", "Before", "Last", "Yes", "Wait", "Hit")
    if key in CAP_GIFTS:
        prefix += "Cap"
        suffixes = ("Ask", "Before", "Wait", "Hit")
    if key in PORYGON:
        prefix += "Pory"
        suffixes = ("Ask", "Before", "Yes", "Wait", "Hit") if row["版本"] in PAIRS["USUM"] else ("Ask", "Before", "Wait", "Hit")
    if key in AERO_GIFTS:
        prefix += "Aero"
        suffixes = ("Ask", "Yes", "Wait", "Hit")
    if key in FOSSILS and row["版本"] not in GEN6:
        prefix = folder.parents[1].name + str(species)
        suffixes = ("Revived", "Wait", "Hit")
    if (row["版本"], species) in RESORT:
        prefix += str(species)
        suffixes = ("Door", "Before", "Yes", "Wait", "After", "Hit")
    if (row["版本"], species) in BELDUM:
        prefix += str(species)
        suffixes = ("Door", "Wait", "After", "Hit")
    if row["来源"] == "Gen6/PKM6.cs#142" and species == 352:
        prefix += "Space"
        suffixes = ("Door", "Before", "Yes", "Scope", "Reveal", "Wait", "Battle", "Hit")
    elif (row["版本"], species) in KECLEON or (row["版本"], species) in CASTFORM or (row["版本"], species) in ISLAND or (row["版本"], species) in COSPLAY or (row["版本"], species) in LAVARIDGE_EGGS:
        prefix += str(species)
        suffixes = ("Reload", "Before", "Wait", "Hit")
    if (row["版本"], species) in SKITTY:
        suffixes = ("skittyRoom", "skittyYes", "300Wait", "300Hit")
    if (row["版本"], species) in CORSOLA:
        suffixes = ("corsolaRoom", "corsolaYes", "222Wait", "222Hit")
    if (row["版本"], species) in MAKU:
        suffixes = ("makuRoom", "makuYes", "296Wait", "296Hit")
    if (row["版本"], species) in BIRCH:
        stage = int(folder.parent.name[-1])
        for tag in ("Door", "Route", "Menu"):
            if not (folder / f"{prefix}Birch{stage}{tag}.png").is_file():
                raise ValueError(f"Missing Birch {tag} at {folder}")
        prefix += str(species)
        suffixes = ("Choice", "Wait", "After", "Hit")
    if (row["版本"], species) in STORMS:
        prefix += str(species)
        suffixes = ("Field", "Flute", "Sky", "Time", "Wait", "Hit", "Battle", "No")
    if (row["版本"], species) in RIFTS:
        prefix += str(species)
        suffixes = ("Field", "Flute", "Sky", "Time", "Wait", "Hit", "Battle") + (("No",) if species == 487 else ())
    if (row["版本"], species) in BELLS:
        prefix += str(species)
        suffixes = ("Ring", "Sense", "Prompt", "No", "Wait", "Battle", "Hit")
    if (row["版本"], species) in RINGS:
        prefix += str(species)
        suffixes = ("Ring", "Talk", "Ask", "Wait", "Hit", "Battle")
    if (row["版本"], species) in SKY_PILLAR:
        prefix += str(species)
        suffixes = ("Field", "Ladder", "Door", "Before", "Wait", "Hit", "Battle") + (("Talk1",) if species == 386 else ())
    if (row["版本"], species) in GIGAS:
        prefix += str(species)
        suffixes = ("Door", "Room", "Talk1", "Wait", "Hit", "Battle")
    if (row["版本"], species) in REGI:
        prefix += str(species)
        suffixes = ("Door", "Wait", "Hit", "Battle")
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
    if (row["版本"], species) in NURSERY:
        prefix = folder.parents[1].name + str(species)
        suffixes = ("Ask", "Yes", "No", "Wait", "Hit")
        if row["版本"] in PAIRS["USUM"]:
            suffixes += ("Refused",)
    if (row["版本"], species) in GOLEM:
        prefix += str(species)
        suffixes = ("Ask", "Yes", "Rock", "Wait", "Hit")
    if (row["版本"], species) in TREVENANT:
        prefix += str(species)
        suffixes = ("Ask", "Story", "Wait", "Hit")
    if (row["版本"], species) in NOIBAT:
        prefix += str(species)
        suffixes = ("Ask", "Wait", "Hit") + (("Party",) if row["版本"] == "UM" else ())
    if any((row["版本"], species) in sites for sites in (HAWLUCHA, POLIWHIRL, BARBOACH, SHELLOS, STEENEE)):
        prefix += str(species)
        suffixes = ("Ask", "Thanks", "Wait", "Hit")
    if any((row["版本"], species) in sites for sites in (MACHOP, BOUNSWEET, ARBOK, HAPPINY, TAUROS, TALONFLAME)):
        prefix += str(species)
        suffixes = ("Ask", "Wait", "Hit")
    if (row["版本"], species) in PIKIPEK:
        prefix += str(species)
        suffixes = ("Wait", "Hit")
    for suffix in suffixes:
        screenshot = folder / f"{prefix}{suffix}.png"
        if not screenshot.read_bytes().startswith(b"\x89PNG\r\n\x1a\n"):
            raise ValueError(f"Invalid screenshot at {screenshot}")
    if row["版本"] in PAIRS["USUM"] and row["分类"] == "Starters":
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
