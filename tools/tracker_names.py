"""Export nickname alphabets from the two tracker checkouts. Requires lupa."""
from pathlib import Path
from lupa import LuaRuntime

lua = LuaRuntime()
lua.execute("Constants={HIDDEN_INFO='?'}")
gba = Path("work/iron/ironmon_tracker/GameSettings.lua").read_text(encoding="utf-8-sig")
latin = lua.execute("return " + gba.split("GameSettings.GameCharMap = ", 1)[1].split("\n}", 1)[0] + "\n}")
# Japanese kana at 0x01..0xA0, pret/pokeemerald charmap.txt
kana = " あいうえおかきくけこさしすせそたちつてとなにぬねのはひふへほまみむめもやゆよらりるれろわをんぁぃぅぇぉゃゅょがぎぐげござじずぜぞだぢづでどばびぶべぼぱぴぷぺぽっアイウエオカキクケコサシスセソタチツテトナニヌネノハヒフヘホマミムメモヤユヨラリルレロワヲンァィゥェォャュョガギグゲゴザジズゼゾダヂヅデドバビブベボパピプペポッ"
japanese = {i: ch for i, ch in enumerate(kana)}
japanese.update({0xAB:"！",0xAC:"？",0xAD:"。",0xAE:"ー",0xB0:"‥"})
lua.execute(Path("work/ndstracker/ironmon_tracker/constants/CharMap.lua").read_text(encoding="utf-8-sig"))
nds = lua.globals().CharMap
lines = []
for name, mapping in [("L",latin),("J",japanese),("D",nds.CHARS),("U",nds.GEN5_NONSTANDARD)]:
    for code, value in sorted(mapping.items()):
        if value and (value.isprintable() or value == "　"):
            lines.append(f"{name}{code:04X}={value};")
Path("assets/ironmon/nicknames.txt").write_bytes(("\n".join(lines)+"\n").encode())
