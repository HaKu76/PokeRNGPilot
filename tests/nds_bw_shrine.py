"""Reproduce the BW shrine interaction using only independent lab batteries."""
import base64, binascii, struct, subprocess
from nds_bw_route import ROOT, require


def summon_battery(version,source=None):
    require(version in ('Black','White','Foreign','Raikou'),'Unknown pair')
    beast=version=='Raikou'
    slots=[21] if beast else [18,19]
    pair=base64.b64decode(subprocess.check_output([
        'pwsh','-NoProfile','-File',str(ROOT/'tests/nds-shrine-team.ps1'),version
    ],cwd=ROOT).strip(),validate=True)
    b=bytearray(source if beast else (ROOT/'build/map377-summon.sav').read_bytes())
    require(len(pair)==220*len(slots) and len(b)==524288,'Unexpected fixture')
    def crc(p,n):
        return binascii.crc_hqx(b[p:p+n],65535).to_bytes(2,'little')
    for base in (0,0x24000):
        table=base+0x23f00
        pos,box,party=base+0x19500,base+0x400,base+0x18e00
        blocks=((1,box,0xff0),(26,party,0x534),(28,pos,156))
        require(b[party+4]==5 and (beast or b[base+0x2029c]==2),'Wrong stage')
        for idx,p,n in blocks:
            tag=table+2*idx
            require(crc(p,n)==b[tag:tag+2]==b[p+n+2:p+n+4],'Invalid source')
        for i,idx in enumerate(slots):
            target=party+8+220*(i+3)
            slot=box+136*idx
            b[slot:slot+136]=b[target:target+136]
            b[target:target+220]=pair[i*220:(i+1)*220]
        for off,v in (() if beast else ((134,22),(138,5),(142,13))):
            struct.pack_into('<H',b,pos+off,v)
        for idx,p,n in blocks:
            tag=table+2*idx
            b[tag:tag+2]=b[p+n+2:p+n+4]=crc(p,n)
        b[table+154:table+156]=crc(table,140)
    return bytes(b)
