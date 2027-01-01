"""Archive native HAKU lab saves without replacing any prior acceptance evidence."""
from pathlib import Path
import struct,argparse,hashlib,json,re,unicodedata
ROOT=Path(__file__).resolve().parents[1]
LAB=ROOT/'work/ctr-scenes'
GAMES={
    'X':('00055d00',0x65600,0x14000,24,1,0x48,0x2d),
    'Y':('00055e00',0x65600,0x14000,25,1,0x48,0x2d),
    'OR':('0011c400',0x76000,0x14000,27,1,0x48,0x2d),
    'AS':('0011c500',0x76000,0x14000,26,1,0x48,0x2d),
    'Sun':('00164800',0x6be00,0x1200,30,9,0x38,0x35),
    'Moon':('00175e00',0x6be00,0x1200,31,9,0x38,0x35),
    'US':('001b5000',0x6cc00,0x1400,32,9,0x38,0x35),
    'UM':('001b5100',0x6cc00,0x1400,33,9,0x38,0x35),
}

def describe(game,scene,data):
    title,size,start,version,language,name_offset,lang_offset=GAMES[game]
    if len(data)!=size:
        raise ValueError('Unexpected save size')
    status=data[start:start+192]
    name=status[name_offset:name_offset+26].decode('utf-16le').split(chr(0))[0]
    if (status[4]!=version or status[5]!=0 or status[lang_offset]!=language or
            unicodedata.normalize('NFKC',name)!='HAKU'):
        raise ValueError('Unexpected version, gender, language or trainer')
    record=dict(game=game,title=title,scene=scene,sha256=hashlib.sha256(data).hexdigest(),
                version_id=status[4],name=name,gender=status[5],
                language=language,TID=int.from_bytes(status[:2],'little'),SID=int.from_bytes(status[2:4],'little'))
    # PKHeX Situation6/7 and PokePartySave. USUM shifts the SM blocks by 0x200.
    if game in ('X','Y','OR','AS'):
        map_id,coords,party=0x1402,0x1410,0x14200
    else:
        map_id,coords,party=start-0x400,start-0x3f8,start+0x200
    x,z,y=struct.unpack_from('<3f',data,coords)
    record.update(map_id=struct.unpack_from('<H',data,map_id)[0],x=x,y=y,z=z,party=data[party+6*260])
    return record

def capture(game,scene):
    if not re.fullmatch('[a-z0-9][a-z0-9-]{0,63}',scene):
        raise ValueError(scene)
    title=GAMES[game][0]
    src,=(LAB/'user/sdmc').glob(f'Nintendo 3DS/*/*/title/00040000/{title}/data/00000001/main')
    data=src.read_bytes()
    record=describe(game,scene,data)
    if src.read_bytes()!=data:
        raise ValueError('Active write')
    dest=ROOT/'work/ctr-acceptance'/game/scene/record['sha256'][:16]
    dest.mkdir(parents=True,exist_ok=False)
    with (dest/'main').open('xb') as f:
        f.write(data)
    if (dest/'main').read_bytes()!=data:
        raise IOError(dest)
    (dest/'save.json').write_text(json.dumps(record,indent=2),encoding='utf8')
    print(dest,ascii(record))

def verify():
    """Read only pinned fixtures. Corrupt copies in memory, never in the lab."""
    for game,other,path in (
        ('X','Y','ctr-xy-prep/X/a2b4ea4ed63f2ab0'),
        ('Y','X','ctr-acceptance/Y/starter-table/1549742bc3a51371'),
        ('OR','AS','ctr-acceptance/OR/truck/72c5b24979fd68a3'),
        ('AS','OR','ctr-acceptance/AS/starter-bag/8cf306c0db6e6f6b'),
        ('Sun','Moon','ctr-acceptance/Sun/bridge/fda7d9f673b9d073'),
        ('Moon','Sun','ctr-sm-prep/Moon/6a04e70d1a9d9f67'),
        ('US','UM','ctr-acceptance/US/starter-grass/a2bc2d76061b52f6'),
        ('UM','US','ctr-acceptance/UM/starter-grass/90c85bb0a92cb906'),
    ):
        folder=ROOT/'work'/path
        data=(folder/'main').read_bytes()
        expected=json.loads((folder/'save.json').read_text(encoding='utf8'))
        if 'version_id' not in expected:
            expected['version_id']={'Y':25,'Sun':30}[game]  # Archived before version_id was recorded.
        scene=expected['scene']
        record=describe(game,scene,data)
        if any(expected[key]!=value for key,value in record.items()):
            raise AssertionError(game)
        _,_,start,_,_,name_offset,lang_offset=GAMES[game]
        invalid=[(other,data),(game,data[:-1])]
        for field in (5,lang_offset,name_offset):
            changed=bytearray(data)
            changed[start+field]^=1
            invalid.append((game,changed))
        for label,wrong in invalid:
            try:
                describe(label,scene,wrong)
            except ValueError:
                continue
            raise AssertionError(f'Unexpectedly accepted {game} as {label}')
        print(game,'OK',record['map_id'],record['x'],record['y'],record['z'],len(invalid),'rejected')

if __name__=='__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('--verify',action='store_true',help='Check local fixtures without archiving')
    parser.add_argument('game',choices=GAMES,nargs='?')
    parser.add_argument('scene',nargs='?')
    args=parser.parse_args()
    if args.verify and args.game is None:
        verify()
    elif not args.verify and args.game and args.scene:
        capture(args.game,args.scene)
    else:
        parser.error('Specify GAME SCENE or --verify')
