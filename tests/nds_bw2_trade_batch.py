"""Serial, resumable private B2/W2 Ferris wheel trials. Run disk_usage first."""
from nds_lab_storage import lab_runtime
import argparse
import ctypes as ct
import json
import os
import shutil
from PIL import Image
from nds_acceptance import default_offsets, verify_generation
from nds_bw2_field import CODES, ROOT, LAB, trial, field_directory, require


def references(codes,categories,indices):
    """Install only measured zero offsets with matching native screenshots."""
    dll=ct.CDLL(str(lab_runtime() / "pilot_pf3.dll"))
    source=ROOT/'src/DsField.cs'
    original=source.read_bytes()
    offsets=default_offsets()
    added=[]
    for code in codes:
        for cat in categories:
            for index in indices:
                folder=field_directory(code,1064)/'exchange'/f'{cat}-{index}'
                if not (folder/'measured.json').exists():
                    continue
                item=json.loads((folder/'measured.json').read_text())
                check=json.loads((folder/'checkpoints.json').read_text())
                before,after=check['before'],check['cancelled']
                party=list(map(int,after['party'].split()))
                rev=int(code.endswith('J'))
                key=f"{code}/static-{rev}-{cat}-{index}-{party[0]}"
                require(item['key']==key and before==check['restored'] and before['map']==64
                        and before['initial']==item['initial_seed'] and before['seed']==item['seed_at_input']
                        and before['frame']==item['confirm_frame']==after['frame']-2
                        and before['trainer']==item['tid']+(item['sid']<<16)
                        and party[1:4]==[int(item['pid'],16),50,item['party_ivs']]
                        and party[29]==(54118 if cat==7 else 10303)
                        and item['offset']==offsets.get(key,0)==0,'Unverified exchange '+key)
                verify_generation(dll,7+int(code[2]=='D'),(code,rev,cat,index,party[0],50,0,0),item)
                shot=folder/'waiting.png'
                with Image.open(shot) as image:
                    require(image.size==(256,192) and
                            sum(image.crop((12,6,220,36)).convert('L').histogram()[225:])>4200,
                            'Missing upper dialogue '+key)
                target=ROOT/'assets/guides'/(key+'.png')
                if not target.exists():
                    with target.open('xb') as out:
                        out.write(shot.read_bytes())
                require(target.read_bytes()==shot.read_bytes(),'Reference changed '+key)
                if key not in offsets:
                    added.append(('   {"'+key+'",0},').encode())
    if added:
        anchor=b'   {"IREJ/static-1-7-0-56",0},'
        nl=b'\r\n' if b'\r\n' in original else b'\n'
        require(original.count(anchor)==1 and source.read_bytes()==original,'DsField changed')
        source.write_bytes(original.replace(anchor,nl.join([anchor]+added)))
    print('New references:',len(added))


def run(codes, categories, indices, planned):
    # On Windows an active DLL also locks hard links in another trial's folder.
    # Keep only the lab ROM shared when running overlapping batches.
    os.environ.pop('PRP_LAB_LINK_RUNTIME',None)
    routes=json.loads((ROOT/'tests/nds-routes.json').read_text('utf8'))
    errors=[]
    for code in codes:
        for cat in categories:
            for index in indices:
                prefix=f"{code}/static-{int(code.endswith('J'))}-{cat}-{index}-"
                if any(k.startswith(prefix) and 'launch' in v for k,v in routes.items()):
                    continue
                folder=field_directory(code,1064)/'exchange'/f'{cat}-{index}'
                measured=folder/'measured.json'
                checkpoint=folder/'planned/checkpoints.json'
                if not planned and measured.exists():
                    continue
                if planned:
                    require(measured.is_file(), 'Missing measurement for '+prefix)
                    if checkpoint.exists() and 'after' in json.loads(checkpoint.read_text()):
                        continue
                    key=json.loads(measured.read_text())['key']
                    require(key.startswith(prefix) and (ROOT/'assets/guides'/(key+'.png')).is_file(),
                            'Install verified reference before planned run')
                require(shutil.disk_usage(LAB).free>9*1024**3,'Insufficient space for next isolated trial')
                print('Start',prefix,flush=True)
                try:
                    trial(code,'ride',bird=True,slot=1064,planned=planned,trade=(cat,index))
                except Exception as error:
                    print('Failed',prefix,repr(error),flush=True)
                    errors.append(prefix)
                    if len(errors)>=3:
                        raise
    if errors:
        raise RuntimeError(errors)


if __name__=='__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('codes',nargs='+',choices=CODES)
    parser.add_argument('--categories',nargs='+',type=int,choices=(7,8),default=[7,8])
    parser.add_argument('--indices',nargs='+',type=int,choices=range(12),default=range(12))
    parser.add_argument('--planned',action='store_true')
    parser.add_argument('--references',action='store_true')
    args=parser.parse_args()
    if args.references:
        references(args.codes,args.categories,args.indices)
    else:
        run(args.codes,args.categories,args.indices,args.planned)
