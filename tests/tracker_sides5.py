"""Offline test of the exact melonDS side-condition sampler with synthetic VRAM."""
from pathlib import Path
import subprocess
import sys
import tempfile

patch = Path("tools/patch_melonds.py").read_text(encoding="utf8")
sample = patch[patch.index("quint64 packed=0;"):patch.index("history->sides.store")]
source = """
#include <cassert>
#include <cstdint>
using quint64=uint64_t;
unsigned bank[0x8000/4];
unsigned& read(unsigned address) {
    assert(address>=0x06898000 && address<0x068a0000 && address%4==0);
    return bank[(address-0x06898000)/4];
}
quint64 sample(){
""" + sample + """
    return packed;
}
int main(){
    const unsigned bases[]={0x0689e7c0,0x0689e7e0,0x0689e960};
    for(unsigned base:bases){
        for(auto &word:bank)word=0;
        read(0x06898cb4)=base;
        read(base)=1; read(base+4)=8*8+2; read(base+8)=3; read(base+12)=1;
        assert(sample()==0);
        read(0x06898c1c)=0x434121e0;
        assert(sample()==5);
        read(base+8)=8;
        assert(sample()==0);
        unsigned spikes=base+0xe0+16*6;
        read(spikes)=1; read(spikes+12)=3;
        assert(sample()==((3ULL*9*9*6*6*5*6)<<30));
        read(spikes+12)=4;
        assert(sample()==0);
        unsigned wind=base+16*4;
        read(wind)=1; read(wind+4)=4*8+2; read(wind+8)=3; read(wind+12)=1;
        assert(sample()==(1ULL*9*9*6*6));
        read(wind)=0;
        unsigned guard=base+16*9;
        read(guard)=1; read(guard+4)=10; read(guard+12)=1;
        assert(sample()==9*9*6*6*5*6*4*3*2);
        read(guard+8)=1;
        assert(sample()==0);
        const unsigned limits[]={8,8,5,5,4,5,3,2,1,1,1,4,4,4};
        for(unsigned side=0;side<2;++side)for(unsigned id=0;id<14;++id){
            unsigned pos=base+side*224+id*16;
            read(pos)=1;read(pos+4)=limits[id]*8+2;read(pos+8)=0;
            read(pos+12)=(id>=6&&id<=8)?limits[id]:1;
        }
        assert(sample()==(1049759999ULL|(1049759999ULL<<30)));
        read(0x06898cb4)=0;
        assert(sample()==0);
    }
}
"""
with tempfile.TemporaryDirectory() as folder:
    exe = Path(folder)/"sides.exe"
    subprocess.run([sys.argv[1] if len(sys.argv)>1 else "g++", "-std=c++17", "-x", "c++", "-", "-o", str(exe)], input=source, text=True, check=True)
    subprocess.run([str(exe)], check=True)
print("Side sampler OK")
