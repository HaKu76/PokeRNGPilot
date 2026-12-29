"""Check user-facing terminology across platforms. Optional argument: PF Chinese TS file."""
from pathlib import Path
import re
import sys
import xml.etree.ElementTree as ET

root = Path(__file__).resolve().parents[1]
sources = [root / name for name in ("README.md", "CREDITS.md", "assets/gen3/offsets.txt")]
for folder in ("src", "tools", "scripts", "docs", "tests"):
    sources.extend(p for p in (root / folder).rglob("*")
                   if p.suffix in {".cs", ".cpp", ".py", ".lua", ".ps1", ".md", ".h", ".ui"}
                   and p.resolve() != Path(__file__).resolve())
legacy = re.compile(r"表里\s*ID|[表里裏]\s*ID|Trainer IDs?\b|Secret ID\b|推进|偏移量|(?<!妙蛙)(?<!向日)(?<!寄生)(?<!烦恼)种子(?!机关枪|炸弹|闪光|铁球)|[| ](?:赠送|活动|游戏厅)[| ]")
terms = {
    "EggSettings": {"Parent A": "父母A", "Parent B": "父母B"},
    "Static3": {"Initial Advances": "初始帧", "Max Advances": "最大帧数",
                "Offset": "Offset", "Gifts": "礼物", "Events": "配信", "Game Corner": "游戏城"},
    "Filter": {"Star": "星星", "Square": "方块", "Star/Square": "星星/方块"},
    "Wild3": {"Static": "静电", "Cute Charm": "迷人身躯"},
    "MainWindow": {"Seed to Time": "Seed查询时间"},
    "SeedToTime4": {"Delay": "Delay", "Gen 4 Seed to Time": "第四世代Seed查询时间"},
    "WildGeneratorModel3": {"Slot": "Slot"},
}
for name in ("StaticGeneratorModel3", "WildGeneratorModel3", "IDModel3"):
    terms.setdefault(name, {})["Advances"] = "帧数"
labels = {key: value for items in terms.values() for key, value in items.items()
          if key not in {"Static", "Slot", "Offset", "Advances"}}
labels.update({"Seed": "Seed", "Generate": "生成", "Method": "生成方式"})
errors = []
for path in sources:
    for i, line in enumerate(path.read_text(encoding="utf-8-sig").splitlines(), 1):
        for zh, en in re.findall(r'\bT\("([^"]*)",\s*"([^"]*)"\)', line):
            if "Offset" in zh:
                errors.append(f"{path.relative_to(root)}:{i} use 偏移值 in Chinese UI")
            if en in labels and zh != labels[en]:
                errors.append(f"{path.relative_to(root)}:{i} {en} expected {labels[en]}, got {zh}")
        if path.suffix == ".md" and "Offset" in line:
            errors.append(f"{path.relative_to(root)}:{i} use 偏移值 in Chinese docs")
        match = legacy.search(line)
        if match:
            errors.append(f"{path.relative_to(root)}:{i} {match.group()}")
if len(sys.argv) > 1:
    for context in ET.parse(sys.argv[1]).findall("context"):
        name = context.findtext("name")
        if name not in terms:
            continue
        translations = {}
        for message in context.findall("message"):
            tr = message.find("translation")
            if tr is not None and tr.get("type") not in ("obsolete", "vanished"):
                key = message.findtext("source")
                translations[key] = key if tr.get("type") == "unfinished" else tr.text
        for key, expected in terms.pop(name).items():
            if translations.get(key) != expected:
                errors.append(f"{name}/{key}: {translations.get(key)!r} != {expected}")
    errors.extend(f"Missing context: {name}" for name in terms)
if errors:
    sys.exit("\n".join(errors))
print(f"Checked {len(sources)} files")
