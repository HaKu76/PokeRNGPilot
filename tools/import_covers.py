"""Import local blog covers without publishing the artwork."""
import sys
from pathlib import Path
from shutil import copyfile
root = Path(sys.argv[1])
out = Path(__file__).resolve().parents[1] / 'assets' / 'covers'
out.mkdir(parents=True, exist_ok=True)
games = {
    'GBA': 'Ruby|Sapphire|Emerald|FireRed|LeafGreen',
    'NGC': 'Colosseum|XD',
    'NDS': 'Diamond|Pearl|Platinum|HeartGold|SoulSilver|Black|White|Black 2|White 2',
    '3DS': 'X|Y|Omega Ruby|Alpha Sapphire|Sun|Moon|Ultra Sun|Ultra Moon'
}
for platform, titles in games.items():
    for title in titles.split('|'):
        folder = root / platform
        src = folder / ('Pokémon '+title+'.jpg')
        if not src.exists():
            src = folder / (title+'.jpg')
        dest = out / {'Emerald':'BPEJ.jpg','Platinum':'CPUJ.jpg'}.get(title,src.name)
        if platform == 'NGC':
            src = folder / ('Pokémon '+title+' - 副本.jpg')
        copyfile(src,dest)
        assert src.read_bytes()==dest.read_bytes()
    print(platform,len(titles.split('|')))
