"""Generate Pilot DS tables from the same PokéFinder checkout as vendor/pf3."""
from pathlib import Path
from tempfile import TemporaryDirectory
import shutil, sys, re

src = Path(sys.argv[1]).resolve() / "Core"
resources = src / "Resources"
target = Path("vendor/pf3/Core")
sys.path[:0] = [str(resources / "EncounterTables"), str(resources)]
from Embed.embed_personal import embed_personal
from Embed.embed_util import write_data
from Gen4.gen4 import create_encounters as gen4
from Gen5.gen5 import create_encounters as gen5

with TemporaryDirectory() as tmp:
    out = Path(tmp)
    for g in ("Gen3", "Gen4", "Gen5"):
        shutil.copytree(resources/"Personal"/g, out/"Personal"/g)
    embed_personal(out, target/"Resources")
    for g, create in [(4, gen4), (5, gen5)]:
        tables = out/str(g)
        tables.mkdir()
        create(tables, False)
        # Gen III also embeds raw encounter tables, avoiding a zstd DLL.
        code = (resources/f"Embed/embed_gen{g}.py").read_text()
        code = code.replace("import compression.zstd as zstd", "").replace("from .embed_util import write_data", "")
        code = code.replace("data = zstd.compress(data, 22)", "")
        scope = {"write_data": write_data}
        exec(code, scope)
        scope[f"embed_encounters{g}"](resources, tables, target/"Resources")

seen = set()
def add(name):
    if name in seen or name.startswith("Resources/") or name=="Config.hpp":
        return
    seen.add(name)
    data = (src/name).read_text(encoding="utf-8-sig")
    if name == "RNG/MT.cpp":
        # Bounded frame ranges. Use upstream advance to avoid a separate polynomial library.
        data = data.replace("#include <Core/RNG/Jump.hpp>", "")
        data = data[:data.index("constexpr u8 POLY")] + data[data.index("MT::MT()"):]
        data = data[:data.index("void MT::jump")] + "void MT::jump(u32 advances) { advance(advances); }\n\n" + data[data.index("void MT::nextState"):]
    if name == "Util/Utilities.cpp":
        data = data.replace("#include <zstd.h>", "#include <cstring>")
        data = data.replace("ZSTD_getFrameContentSize(compressedData, compressedSize)", "compressedSize")
        data = data.replace("ZSTD_decompress(data, size, compressedData, compressedSize)", "std::memcpy(data, compressedData, compressedSize)")
    if name == "Parents/PersonalLoader.cpp":
        data = data[:data.index("        else if ((version & Game::SwSh")] + "        return PERSONAL_RSEFRLG.data();\n" + data[data.index("    }\n\n    const PersonalInfo *getPersonal(Game version, u16"):]
    if name == "Gen5/HiddenGrottoArea.cpp":
        data = re.sub(r"return Translator::.*;", "return {}; // Rendered by Pilot", data.replace("#include <Core/Util/Translator.hpp>", ""))
    if name == "Gen5/EncounterArea5.cpp":
        data = data.replace("#include <Core/Util/Translator.hpp>", "").replace("return Translator::getItems(getUniqueItems(bw));", "return {}; // Rendered by Pilot")
    dest = target/name
    dest.parent.mkdir(exist_ok=True, parents=True)
    data = "\n".join(line.rstrip() for line in data.splitlines()).rstrip()+"\n"
    dest.write_text(data, encoding="utf-8")
    for include in re.findall(r"#include <Core/([^>]+)>", data):
        add(include)
    for include in re.findall(r'#include "([^"]+)"', data):
        add((Path(name).parent/include).as_posix())

for gen in (4,5):
    for basename in ("Profile","EncounterArea","Encounters","Generators/StaticGenerator","Generators/WildGenerator","Generators/EggGenerator"):
        add(f"Gen{gen}/{basename}{gen}.cpp")
for source in ("RNG/MT.cpp","Gen5/DreamRadarTemplate.hpp","Gen5/HiddenGrottoArea.cpp","Parents/PersonalLoader.cpp","Util/Utilities.cpp","Util/DateTime.cpp"):
    add(source)
for lang in ("zh","en"):
    for category in ("dppt","hgss","bw","bw2"):
        f = f"{category}_{lang}.txt"
        text = (resources/"i18n"/lang/f).read_text(encoding="utf-8")
        (Path("assets/gen3")/f).write_text("\n".join(row.rstrip() for row in text.splitlines())+"\n", encoding="utf-8")
for file in ("EncounterData4.hpp","EncounterData5.hpp","Personal.hpp"):
    path = target/"Resources"/file
    path.write_text(path.read_text().rstrip()+"\n")
