#include <chrono>
#include <cstdio>
#include <fstream>
#include <vector>
#include <string>
#include <cstring>
#include <lua.hpp>
#include <gen3id_bridge.h>
#include <Core/RNG/LCRNG.hpp>
#include <mgba/core/core.h>
#include <mgba/core/log.h>
#include <mgba/gba/core.h>
#include <mgba-util/vfs.h>

static mCore* core;
template<int width> int readBus(lua_State* L) {
    auto addr = static_cast<uint32_t>(luaL_checkinteger(L, 2));
    auto read = width == 8 ? core->busRead8 : width == 16 ? core->busRead16 : core->busRead32;
    lua_pushinteger(L, read(core, addr));
    return 1;
}
static int luaError(lua_State* L) {
    fprintf(stderr, "%s\n", lua_tostring(L,-1));
    return 2;
}
#include "id.hpp"
int main(int argc, char** argv) {
    bool huntMode=argc==5 && !strcmp(argv[2],"id");
    if (!huntMode && argc != 4) {
        fprintf(stderr,"pilot ROM frames mode (0=native 1=seed 2=full 3=throttled)\n");
        return 1;
    }
    int frames = atoi(argv[2]), mode = atoi(argv[3]);
    if(huntMode) mode=1; else if(frames<1 || frames>10000000 || mode<0 || mode>3) return 1;
    std::ifstream file(argv[1], std::ios::binary | std::ios::ate);
    if (file.tellg()!=16777216) return 1;
    std::vector<char> rom(16777216);
    file.seekg(0);
    if (!file.read(rom.data(),rom.size()) || memcmp(rom.data()+172,"BPEJ",4)) return 1;
    mLogger quiet{[](mLogger*,int,mLogLevel,const char*,va_list){},nullptr};
    mLogSetDefaultLogger(&quiet);
    core=GBACoreCreate();
    if (!core || !core->init(core)) return 1;
    mCoreInitConfig(core,nullptr);
    if (!core->loadROM(core,VFileFromConstMemory(rom.data(),rom.size()))) return 1;
    core->reset(core);

    auto L=luaL_newstate();
    luaL_openlibs(L);
    if (mode) {
        if (luaL_dofile(L,"src/bench.lua")) return luaError(L);
        lua_getglobal(L,"emu");
        lua_pushcfunction(L,readBus<8>); lua_setfield(L,-2,"read8");
        lua_pushcfunction(L,readBus<16>); lua_setfield(L,-2,"read16");
        lua_pushcfunction(L,readBus<32>); lua_setfield(L,-2,"read32");
        lua_pop(L,1);
        if (luaL_dofile(L,"vendor/pokelua/E_RNG_mGBA.lua")) return luaError(L);
    }
    if(huntMode) return hunt(atoi(argv[3]),atoi(argv[4]),L);
    unsigned gaps=0, mismatch=0, changes=0, ticks=0, seed=0;
    auto frame=core->frameCounter(core);
    auto start=std::chrono::steady_clock::now();
    for(int i=0;i<frames;++i) {
        core->runFrame(core);
        auto next=core->frameCounter(core);
        gaps+=next!=frame+1;
        frame=next;
        auto current=core->busRead32(core,0x03005AE0);
        changes+=current!=seed;
        seed=current;
        if(mode) {
            lua_getglobal(L,"tick");
            lua_pushboolean(L,mode==2 || (mode==3 && i%30==0));
            if(lua_pcall(L,1,1,0)) return luaError(L);
            mismatch+=!lua_isinteger(L,-1) || uint32_t(lua_tointeger(L,-1))!=seed;
            lua_pop(L,1);
            ++ticks;
        }
    }
    double seconds=std::chrono::duration<double>(std::chrono::steady_clock::now()-start).count();
    printf("mode=%d frames=%d fps=%.1f gaps=%u lua=%u mismatch=%u changes=%u seed=%08X\n",
           mode,frames,frames/seconds,gaps,ticks,mismatch,changes,seed);
    lua_close(L);
    mCoreConfigDeinit(&core->config);
    core->deinit(core);
    return gaps || mismatch;
}


