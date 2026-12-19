#include <algorithm>
#include <array>
#include <charconv>
#include <stdexcept>
static std::array<color_t,240*160> pixels;
static void step(unsigned key=0) {
    core->setKeys(core,key);
    core->runFrame(core);
}
static unsigned word(unsigned a){return core->busRead16(core,a);}
static unsigned seedAddress=0x03005AE0, blockAddress=0x03005AF0;
static unsigned rng(){return core->busRead32(core,seedAddress);}
static unsigned ids(){
    auto p=core->busRead32(core,blockAddress);
    return p>=0x02000000 && p<0x0203fff2 ? word(p+10)|(word(p+12)<<16) : 0;
}


static int hunt(unsigned tid,unsigned sid,lua_State* L){
    std::vector<char> state(core->stateSize(core));
    for(int i=1;i<2750;i++) step(i%10==0);
    for(int j=0;;j++){
        if(j%500==0) {printf("TID search +%d\n",j); fflush(stdout);}
        if(j>=300000 || !core->saveState(core,state.data())) return 3;
        step(1);
        for(int i=1;i<25;i++)step();
        if(word(0x2020000)==tid && rng()==tid) break;
        if(!core->loadState(core,state.data())) return 3;
        step();
    }
    printf("TID %05u OK\n",tid); fflush(stdout);
    for(int i=2775;i<=4100;i++) step(i<=3720 && i%10==0);
    auto start=PokeRNG::distance(tid,rng());
    if(start>5000) return 4;
    unsigned wait=0;
    for(;;wait+=100000){
        if(wait>=1000000) return 4;
        if(gen3id_generate(1,tid,start+78+wait,99999,FilterSID,0,sid,0)){
            auto hit=reinterpret_cast<const Id3PackedState*>(gen3id_result_ptr());
            wait=hit->advances-start-78;
            break;
        }
        if(gen3id_last_error()) return 4;
    }
    printf("SID wait %u\n",wait); fflush(stdout);
    for(unsigned i=0;i<wait;i++) step();
    step(1);
    for(int i=0;i<300;i++)step();
    auto actual=ids();
    lua_getglobal(L,"getTrainerIDs");
    if(lua_pcall(L,0,2,0))return luaError(L);
    printf("TID %05u   SID %05u\n",actual&65535,actual>>16);
    if(actual!=(tid|(sid<<16)) || lua_tointeger(L,-2)!=tid || lua_tointeger(L,-1)!=sid || !actual) return 5;
    if(!core->saveState(core,state.data()))return 6;
    std::ofstream out("roms/pilot-"+std::to_string(tid)+"-"+std::to_string(sid)+".state",std::ios::binary);
    out.write(state.data(),state.size());
    out.close();
    if(!out)return 6;
    puts("VERIFIED");
    return 0;
}
