"""Generate an offline index only after verifying the local 3DS evidence."""
import csv
from html import escape
from pathlib import Path
from urllib.parse import quote

from ctr_inventory import CSV, LAB, ORDER, acceptance_entries, validate

GAMES = dict(zip(ORDER, ("X", "Y", "欧米伽红宝石", "阿尔法蓝宝石", "太阳", "月亮", "究极之日", "究极之月"), strict=True))


def entry(row):
    folder = Path(row["独立验收目录"])
    if not (LAB / folder).resolve().is_relative_to(LAB.resolve()):
        raise ValueError(folder)
    game = row["版本"]
    number = row["编号"]
    url = quote(folder.as_posix())
    files = (("main", "游戏存档"), (number + ".cst", "即时存档"),
             ("复测说明.txt", "复测说明"), ("driver.log", "日志"))
    links = "".join(f'<a href="{url}/{quote(file)}">{label}</a>' for file, label in files)
    return f"""<article data-game="{game}">
    <a href="{url}/wait.png"><img src="{url}/wait.png" loading="lazy" width="120" height="144" alt="等待截图"></a>
    <div><small>{GAMES[game]} · {escape(row['更新'])} · {escape(row['语言'])} · {escape(row['分类'])}</small>
    <h2>{escape(row['宝可梦'])} <small>#{number}</small></h2>
    <p>偏移值 {escape(row['实测偏移值'])}　·　个体值 {escape(row['个体值'])}</p>
    <code>EC {row['EC']}　PID {row['PID']}</code>
    <nav>{links}</nav></div></article>"""


def main():
    with CSV.open(encoding="utf-8-sig", newline="") as stream:
        rows = list(csv.DictReader(stream))
    validate(rows, True, True)
    targets = [row for row in rows if row["范围"] in ("定点与礼物", "野生 UB")]
    tested = sum(bool(row["独立验收目录"]) for row in targets)
    progress = (f"定点与礼物、野生 UB 实测进度　{tested}/{len(targets)}"
                f"　{tested / len(targets):.2%}")
    cards = [entry(site) for row in rows if row["独立验收目录"] for site in acceptance_entries(row)]
    options = "".join(f'<option value="{key}">{name}</option>' for key, name in GAMES.items())
    html = """<!doctype html><html lang="zh-CN"><meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>3DS 自动驾驶 · 复测存档</title>
<style>
*{box-sizing:border-box}body{margin:0 auto;padding:24px;max-width:1320px;background:#f3f6fa;color:#18283d;font:15px/1.55 system-ui}
h1{margin:0;font-size:26px}header,nav{display:flex;gap:12px;align-items:center;flex-wrap:wrap}
header{position:sticky;top:0;padding:14px 0;background:#f3f6fa}select,input{font:inherit;padding:7px 10px;border:1px solid #a5b6c9;border-radius:6px;max-width:100%}
main{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,450px),1fr));gap:14px}
article{display:flex;gap:18px;align-items:center;padding:16px;border-radius:10px;background:white;border:1px solid #dce5ee}
article[hidden]{display:none}img{display:block;border-radius:4px}h2,p{margin:4px 0}small,output{color:#52667f;font-size:14px}
code{font-size:13px}nav{margin-top:10px}a{color:#005ca8;text-underline-offset:3px}
@media(max-width:490px){article{flex-direction:column;align-items:start}body{padding:12px}}
</style><body><h1>3DS 自动驾驶 · 复测存档</h1>
<p><strong>""" + progress + """</strong></p>
<p>以下样本已通过自动测试，待人工验收。请使用独立模拟器目录，保留玩家原存档。点击截图查看原图。</p>
<header><select aria-label="游戏版本"><option value="">全部版本</option>""" + options + """
</select><input type="search" aria-label="查找样本" placeholder="宝可梦、编号、EC 或 PID"><output></output></header>
<main>""" + "".join(cards) + """</main>
<script>
const game=document.querySelector('select'), query=document.querySelector('input');
function filter(){
 let hits=0;
 for(const item of document.querySelectorAll('article')){
  item.hidden=!!(game.value && item.dataset.game!==game.value) ||
    !item.textContent.toLowerCase().includes(query.value.trim().toLowerCase());
  if(!item.hidden)hits++;
 }
 document.querySelector('output').textContent=hits+' 份样本';
}
game.onchange=query.oninput=filter;
filter();
</script></body></html>"""
    (LAB / "index.html").write_text(html, encoding="utf-8")


if __name__ == "__main__":
    main()
