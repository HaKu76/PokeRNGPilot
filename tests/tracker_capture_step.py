"""Compile the actual melonDS paused-step gate and protocol against fake input.

Run python -B tests/tracker_capture_step.py [path to g++] without a ROM/Qt.
"""
from pathlib import Path
import subprocess
import sys
import tempfile

root = Path(__file__).resolve().parents[1]
patch = (root / "tools/patch_melonds.py").read_text("utf8")


def section(start, stop):
    offset = patch.index(start)
    return patch[offset:patch.index(stop, offset)]


protocol = section("struct PilotHistory {", "thread_local PilotHistory*")
gate = section("const bool ready=emuStatus==", "pilotStep=pilotHistory->poll(")
inputs = section("const unsigned pilotInput =", "emuInstance->nds->SetKeyMask(pilotInput)")
source = """
#include <atomic>
#include <cassert>
#include <cstddef>
#include <cstdint>
#include <vector>
using quint64=uint64_t;
using quint32=uint32_t;
""" + protocol + """
struct Console {
    bool running=true, closed=false, compiling=false;
    unsigned NumFrames=17;
    bool IsRunning() const { return running; }
    bool IsLidClosed() const { return closed; }
    bool NeedsShaderCompile() const { return compiling; }
    Console& GetRenderer3D() { return *this; }
    Console& GPU=*this;
} console;
struct Input {
    Console* nds=&console;
    unsigned inputMask=4095, hotkeyMask=0;
    bool isTouching=false;
} input;

int main() {
    PilotHistory history;
    assert(history.pairTag==0x50414931 && !history.upperDone && !history.upperRequest);
    assert(history.stepTag==0x43545031 && !history.stepReady && !history.stepRequest);
    auto* emuInstance=&input;
    const int emuStatus_Paused=1;
    int emuStatus=emuStatus_Paused, emuPauseStack=1;
    unsigned previousFrame=17, pilotHeld=8;
    bool emuActive=true, pilotCurrent=true, pilotGuard=false, videoSettingsDirty=false;
    std::vector<int> msgQueue;
    auto eligible=[&](){
""" + gate + """
        return ready;
    };
    auto keys=[&](PilotHistory::Step pilotStep){
""" + inputs + """
        return pilotInput;
    };
    assert(keys(PilotHistory::Confirm)==0xffe && keys(PilotHistory::Advance)==0xfff);
    using H=PilotHistory;
    const quint64 cursor=0x445400acffaacceeULL;
    const quint32 tick=quint32(cursor);
    const quint64 confirm=(0x80000064ULL<<32)|tick;
    const quint64 advance=(100ULL<<32)|tick;
    auto poll=[&](quint32 now=100){
        const auto result=history.poll(eligible(),tick,now);
        assert(!history.stepRequest);
        return result;
    };
    assert(poll()==H::Idle && !history.stepReady);
    history.cursor=cursor+1;
    assert(poll()==H::Idle && !history.stepReady);
    history.cursor=cursor;
    history.stepRequest=confirm; // written before the pause
    assert(poll()==H::Idle && history.stepReady==cursor);
    history.stepRequest=advance;
    assert(poll(349)==H::Advance && !history.stepReady);
    assert(poll()==H::Idle && history.stepReady==cursor);
    history.stepRequest=confirm;
    assert(poll(350)==H::Idle);
    history.stepRequest=confirm;
    assert(poll(99)==H::Idle); // future stamp
    history.stepRequest=confirm-1;
    assert(poll()==H::Idle);
    history.stepRequest=confirm;
    assert(poll()==H::Confirm && !history.stepReady);
    history.stepRequest=confirm;
    assert(poll()==H::Idle); // submitted while a step was in progress
    history.stepRequest=(0x7ffffff0ULL<<32)|tick;
    assert(poll(10)==H::Advance); // 31-bit clock wrap
    auto blocked=[&](){
        history.stepReady=cursor;
        history.stepRequest=confirm;
        assert(poll()==H::Idle && !history.stepReady);
    };
    emuStatus=0; blocked(); emuStatus=emuStatus_Paused;
    emuPauseStack=2; blocked(); emuPauseStack=1;
    emuActive=false; blocked(); emuActive=true;
    pilotCurrent=false; blocked(); pilotCurrent=true;
    pilotGuard=true; blocked(); assert(keys(H::Idle)==0xff7); pilotGuard=false;
    msgQueue.push_back(1); blocked(); msgQueue.clear();
    input.inputMask=0xffe; blocked(); input.inputMask=0xfff;
    input.hotkeyMask=1; blocked(); input.hotkeyMask=0;
    input.isTouching=true; blocked(); input.isTouching=false;
    input.nds=nullptr; blocked(); input.nds=&console;
    console.running=false; blocked(); console.running=true;
    console.closed=true; blocked(); console.closed=false;
    console.NumFrames=18; blocked(); console.NumFrames=17;
    videoSettingsDirty=true; blocked(); videoSettingsDirty=false;
    console.compiling=true; blocked(); console.compiling=false;
    assert(poll()==H::Idle && history.stepReady==cursor);
    history.stepRequest=confirm;
    history.cursor=cursor+(1ULL<<32);
    assert(poll()==H::Idle && history.stepReady==history.cursor.load());
}
"""

with tempfile.TemporaryDirectory() as folder:
    exe = Path(folder) / "capture-step.exe"
    compiler = sys.argv[1] if len(sys.argv) > 1 else "g++"
    subprocess.run([compiler, "-std=c++17", "-x", "c++", "-", "-o", str(exe)],
                   input=source, text=True, check=True)
    subprocess.run([str(exe)], check=True)
print("Paused frame-step protocol and input guards OK")
