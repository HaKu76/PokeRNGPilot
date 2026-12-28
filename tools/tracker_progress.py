"""Report accepted tracker checks without mixing old milestones into new progress."""
from pathlib import Path
import re

text = (Path(__file__).resolve().parents[1]/"docs/tracker-progress.md").read_text("utf8")
items = {}
unsupported = []
group = ""
for line in text.splitlines():
    if line.startswith("## "):
        group = line[3:]
    if not line.startswith("- ["):
        continue
    state, key, label = re.fullmatch(r"- \[([ x])\] ([GNPRSB]\d+) (.+)", line).groups()
    if key in items or state == "x" and " | " not in label:
        raise ValueError(line)
    items[key] = (group, state == "x")
    if state == " " and label.startswith("空缺（暂未适配）"):
        unsupported.append(key)
done = {key for key, (_, passed) in items.items() if passed}
for group in dict.fromkeys(g for g, _ in items.values()):
    values = [passed for g, passed in items.values() if g == group]
    print(group, f"{sum(values)}/{len(values)}")
history = []
for row in text.split("## 每轮记录")[1].splitlines():
    if not row.startswith("| "):
        continue
    columns = row.split("|")
    if not columns[3].strip().isdigit():
        continue
    passed = set(re.findall(r"[GNPRSB]\d+", columns[2]))
    previous = history[-1][0] if history else set()
    if (len(passed-previous), len(previous-passed)) != (int(columns[4]), int(columns[5])):
        raise ValueError(row)
    history.append((passed, int(columns[3])))
if history[-1] != (done, len(items)):
    raise ValueError("Update round history: " + str(sorted(done ^ history[-1][0])))
previous, total = history[-2]
if unsupported:
    print("暂未适配", ", ".join(unsupported), "待验收", len(items)-len(done)-len(unsupported))
print("New", sorted(done-previous), "Reopened", sorted(previous-done))
if total != len(items):
    print("Scope", total, "->", len(items))
current = 100*len(done)/len(items)
print(f"{len(done)}/{len(items)} = {current:.2f}% ({current-100*len(previous)/total:+.2f} pp)")
