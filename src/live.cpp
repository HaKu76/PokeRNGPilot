#define main pilot_cli
#include "main.cpp"
#undef main
#include <filesystem>
#include <mgba/core/timing.h>
#define API extern "C" __declspec(dllexport)
static std::vector<char> imageData,checkpoint,trial;
static unsigned targetT,targetS,left,count;
static int stage;
static unsigned delayFrames=78;
static int probeFrames=48;
API unsigned sidDelay(){return delayFrames;}
API int setSidDelay(unsigned value){
    if(stage==1||stage==3||value>10000)return 0;
    delayFrames=value;
    return 1;
}
API int configureID(const char* source,size_t size){
    if(stage==1||stage==3)return 0;
    lua_State* L=luaL_newstate();
    if(!L)return 0;
    lua_sethook(L,[](lua_State* state,lua_Debug*){luaL_error(state,"configuration timeout");},LUA_MASKCOUNT,10000);
    bool ok=luaL_loadbufferx(L,source,size,"emerald_id","t")==0 && lua_pcall(L,0,0,0)==0;
    lua_getglobal(L,"sid_delay");lua_getglobal(L,"tid_window");
    auto delay=lua_tointeger(L,-2),window=lua_tointeger(L,-1);
    ok=ok&&lua_isinteger(L,-2)&&lua_isinteger(L,-1)&&delay>=0&&delay<=10000&&window>0&&window<=240;
    lua_close(L);
    if(ok){delayFrames=unsigned(delay);probeFrames=int(window);}
    return ok;
}
static unsigned lastCandidate, misses;
static std::array<color_t,240*160> beforeSearch;
API unsigned candidate(){return lastCandidate;}
API unsigned advances(){
    return core->busRead32(core,seedAddress==0x03005AE0?0x02024664:0x020249C0);
}
static bool tick(){
    if(stage==1){
        if(!core->saveState(core,trial.data()))return false;
        ++count;
        bool observed=false;
        // Emerald writes the initial seed and reseeds the main RNG on confirmation.
        // Watch for the transition instead of assuming a fixed 25-frame offset.
        for(int j=0;j<probeFrames;j++){
            const unsigned previous=rng();
            step(j==0);
            const unsigned value=word(0x02020000);
            if(rng()!=value || previous==value)continue;
            lastCandidate=value;
            observed=true;
            if(value==targetT || targetT==65536){stage=2;return true;}
            break;
        }
        misses=observed?0:misses+1;
        if(misses>=3)return false;
        if(!core->loadState(core,trial.data()) || count>=300000)return false;
        step();
    }else if(stage==3){
        if(left){step();--left;}
        else{
            step(1);
            for(int j=0;j<300;j++)step();
            if(ids()!=(targetT|(targetS<<16)) || !ids())return false;
            stage=4;
        }
    }
    return true;
}
// The launcher can use search workers before opening an embedded core.
// Install the same silent logger once, before any worker starts emulation.
static void quietWorkerLog(){
    static mLogger quiet{[](mLogger*,int,mLogLevel,const char*,va_list){},nullptr};
    static const bool configured=(mLogSetDefaultLogger(&quiet),true);
    (void)configured;
}
API int openGame(const wchar_t* path){
    if(core)return 0;
    std::ifstream f(std::filesystem::path(path),std::ios::binary|std::ios::ate);
    if(f.tellg()!=16777216 && f.tellg()!=33554432)return 0;
    imageData.resize(size_t(f.tellg()));
    f.seekg(0);
    if(!f.read(imageData.data(),imageData.size())||memcmp(imageData.data()+172,"BPE",3))return 0;
    const char lang=imageData[175];
    if(!lang || !strchr("JEDFIS",lang))return 0;
    if(lang!='J'){seedAddress=0x03005D80;blockAddress=0x03005D90;}
    quietWorkerLog();
    core=GBACoreCreate();
    if(!core || !core->init(core))return 0;
    mCoreInitConfig(core,nullptr);
    if(!core->loadROM(core,VFileFromConstMemory(imageData.data(),imageData.size())))return 0;
    core->setVideoBuffer(core,pixels.data(),240);
    core->reset(core);
    trial.resize(core->stateSize(core));checkpoint.resize(trial.size());
    return lang;
}
API int startSearch(int kind,unsigned t,unsigned s){
    if(!core || t>(kind==1?65536u:65535u) || s>65535 || (kind!=1 && kind!=3))return 0;
    if(kind==3){
        auto d=PokeRNG::distance(t,rng());
        if(word(0x2020000)!=t || d>10000000)return 0;
        unsigned first=d+delayFrames;
        for(left=0;left<1000000;left+=100000){
            if(gen3id_generate(1,t,first+left,99999,FilterSID,0,s,0)){
                left=reinterpret_cast<const Id3PackedState*>(gen3id_result_ptr())->advances-first;
                break;
            }
        }
        if(left>=1000000)return 0;
    }
    if(!core->saveState(core,checkpoint.data()))return 0;
    beforeSearch=pixels;lastCandidate=misses=0;
    stage=kind;targetT=t;targetS=s;count=0;
    return 1;
}
API void cancelSearch(){
    if(stage==1||stage==3){core->loadState(core,checkpoint.data());pixels=beforeSearch;}
    stage=0;
}
extern "C" void scriptFrame();
extern "C" int pilotRunScript(mCore*,const char*,size_t);
API int startLua(const char* source,size_t size){
    if(!core||stage==1||stage==3)return 0;
    return pilotRunScript(core,source,size);
}
API int run(int keys,int frames,unsigned* out,unsigned* info){
    if(stage==1 || stage==3){
        // The UI passes -1 for a longer search slice. Never skip an input candidate.
        const bool boost=frames==-1;
        const int savedSkip=core->opts.frameskip;
        if(boost){core->opts.frameskip=3;core->reloadConfigOption(core,nullptr,nullptr);}
        auto end=std::chrono::steady_clock::now()+std::chrono::milliseconds(boost?42:12);
        do{
            if(!tick()){cancelSearch();stage=misses>=3?-2:-1;break;}
        }while((stage==1||stage==3)&&std::chrono::steady_clock::now()<end);
        if(boost){core->opts.frameskip=savedSkip;core->reloadConfigOption(core,nullptr,nullptr);}
    }else if(frames>0){
        stage=0;
        for(int j=0;j<frames;j++){step(keys);scriptFrame();}
    }
    if(stage!=1)for(size_t i=0;i<pixels.size();i++){
        auto c=pixels[i];
        out[i]=((c&255)<<16)|(c&0xff00)|((c>>16)&255);
    }
    info[0]=rng();info[1]=ids();info[2]=stage==3?left:count;info[3]=word(0x2020000);
    return stage;
}
API int snapshotSize(){
    return int(trial.size()+sizeof(pixels));
}
API int snapshot(char* data,int size,int restore){
    if(!core || !data || size!=snapshotSize() || stage==1 || stage==3)return 0;
    char* video=data+trial.size();
    if(restore){
        if(!core->saveState(core,trial.data()))return 0;
        if(!core->loadState(core,data)){
            core->loadState(core,trial.data());
            return 0;
        }
        memcpy(pixels.data(),video,sizeof(pixels));
        core->setKeys(core,0);
        stage=0;
    }else{
        if(!core->saveState(core,data))return 0;
        memcpy(video,pixels.data(),sizeof(pixels));
    }
    return 1;
}
API unsigned frameNumber(){return core?core->frameCounter(core):0;}
API void reboot(){
    if(core && stage!=1 && stage!=3){stage=0;core->setKeys(core,0);core->reset(core);}
}
API int clockMode(int mode,int64_t ms){
    if(!core || mode<0 || mode>3 || stage==1 || stage==3)return 0;
    core->rtc.override=static_cast<mRTCGenericType>(mode);
    core->rtc.value=ms;
    return 1;
}
API int64_t gameTime(){
    if(!core)return 0;
    return int64_t(core->rtc.d.unixTime(&core->rtc.d));
}
API int battery(char* data,int size,int restore){
    if(!core || !data || stage==1 || stage==3 || size!=131072)return 0;
    if(restore)return core->savedataRestore(core,data,size,true);
    void* buffer=nullptr;
    auto length=core->savedataClone(core,&buffer);
    if(buffer && length==size)memcpy(data,buffer,size);
    free(buffer);
    return length==size;
}
API unsigned idDistance(unsigned tid,unsigned seed){return PokeRNG::distance(tid,seed);}
API int idRows(unsigned tid,unsigned first,unsigned length,int sid,int tsv,unsigned* rows){
    if(!rows || tid>65535 || !length || length>100000 || first>0xffffffffu-length ||
       sid>65535 || tsv>8191)return -1;
    auto n=gen3id_generate(1,tid,first,length-1,(sid>=0?FilterSID:0)|(tsv>=0?FilterTSV:0),0,
                           sid>=0?sid:0,tsv>=0?tsv:0);
    if(gen3id_last_error())return -1;
    static_assert(sizeof(Id3PackedState)==12);
    if(n)memcpy(rows,reinterpret_cast<void*>(gen3id_result_ptr()),12*n);
    return n;
}
// PRK/PokeFinder IDGenerator3: RS rolls SID first, XD/Colosseum TID first.
API int pairRows(unsigned gc,unsigned seed,unsigned first,unsigned count,int tid,int sid,unsigned* rows){
    if(!rows||!count||count>100000||first>0xffffffffu-count||tid>65535||sid>65535)return -1;
    unsigned state=gc?XDRNG(seed,first).getSeed():PokeRNG(seed,first).getSeed();
    unsigned n=0;
    for(unsigned i=0;i<count;i++){
        const unsigned a=gc?XDRNG(state).next():PokeRNG(state).next();
        const unsigned b=gc?XDRNG(a).next():PokeRNG(a).next();
        const unsigned pair=gc?((a>>16)|(b&0xffff0000)):((b>>16)|(a&0xffff0000));
        if((tid<0||(pair&65535)==unsigned(tid))&&(sid<0||(pair>>16)==unsigned(sid))){
            rows[3*n]=i+first;rows[3*n+1]=pair;rows[3*n+2]=state;++n;
        }
        state=a;
    }
    return n;
}
API int rsPidDates(unsigned tid,unsigned pid,unsigned* rows){
    if(!rows||tid>65535)return -1;
    auto n=gen3id_search(static_cast<unsigned>(Id3SearchMode::PID),tid,pid);
    if(gen3id_last_error()||n>128)return -1;
    if(n)memcpy(rows,reinterpret_cast<void*>(gen3id_result_ptr()),sizeof(Id3PackedSearchState)*n);
    return n;
}
API int rsDates(unsigned tid,unsigned sid,unsigned* rows){
    if(!rows||tid>65535||sid>65535)return -1;
    auto n=gen3id_search(0,tid,sid);
    if(gen3id_last_error()||n>16)return -1;
    static_assert(sizeof(Id3PackedSearchState)==24);
    if(n)memcpy(rows,reinterpret_cast<void*>(gen3id_result_ptr()),24*n);
    return n;
}
API int exactSid(unsigned tid,unsigned sid,unsigned advance){
    if(!core || stage==1 || stage==3 || word(0x02020000)!=tid || tid>65535 || sid>65535)return 0;
    auto d=PokeRNG::distance(tid,rng());
    if(d>10000000 || advance<d+delayFrames || advance>d+1000000+delayFrames)return 0;
    if(!gen3id_generate(1,tid,advance,0,FilterSID,0,sid,0))return 0;
    if(!core->saveState(core,checkpoint.data()))return 0;
    beforeSearch=pixels;lastCandidate=misses=0;
    stage=3;targetT=tid;targetS=sid;left=advance-d-delayFrames;count=0;
    return 1;
}
API int readTrainer(unsigned* info){
    if(!core||!info||stage==1||stage==3)return 0;
    info[0]=rng();
    info[1]=ids();
    info[3]=word(0x02020000);
    return 1;
}

// Each worker runs a private ROM view with no battery file. Return a candidate frame, never a state.
// A speculative lane learns the gap between Timer 1 at the input frame and
// the counter sampled by the game. See BZL's Emerald timing study (CREDITS).
// Use fresh samples per snapshot. Never reject frames in the exhaustive lanes.
using TidTrace = void (*)(int,uint64_t,int,int,int,int,int);
static int searchLane(const unsigned char* rom,int length,const char* initial,int size,
                int target,int lane,int stride,int limit,int (*cancelled)(),bool predict,TidTrace trace,const unsigned char* origins){
    if(!rom || length!=16777216 || !initial ||
       size<=0 || target<0 || target>65535 || lane<0 || lane>=stride || stride>16 ||
       limit<1 || limit>300000 || !cancelled)return -1;
    bool kanto=!memcmp(rom+172,"BPR",3)||!memcmp(rom+172,"BPG",3);
    if(!kanto&&memcmp(rom+172,"BPE",3))return -1;
    const unsigned addr=kanto?(rom[175]=='J'?(rom[188]==1?0x3004fa0:0x3005040):rom[175]=='E'?0x3005000:0x3004f50)
                            :(rom[175]=='J'?0x3005ae0:0x3005d80);
    try{
        quietWorkerLog();
        // The emulated cartridge can update GPIO bytes in its mapped ROM.
        std::vector<unsigned char> image(rom,rom+length);
        auto dispose=[](mCore* c){mCoreConfigDeinit(&c->config);c->deinit(c);};
        auto raw=GBACoreCreate();
        if(!raw || !raw->init(raw))return -1;
        mCoreInitConfig(raw,nullptr);
        std::unique_ptr<mCore,decltype(dispose)> worker(raw,dispose);
        auto file=VFileFromConstMemory(image.data(),length);
        if(!file)return -1;
        if(!raw->loadROM(raw,file)){file->close(file);return -1;}
        std::vector<color_t> screen(240*160);
        raw->setVideoBuffer(raw,screen.data(),240);
        raw->reset(raw);
        const auto bytes=raw->stateSize(raw);
        if(size_t(size)<bytes || !raw->loadState(raw,initial))return -1;
        raw->opts.mute=true;
        raw->opts.frameskip=60;
        raw->reloadConfigOption(raw,nullptr,nullptr);
        std::vector<char> saved(bytes);
        auto frame=[raw](int key){raw->setKeys(raw,key);raw->runFrame(raw);};
        if(origins){
            if(!kanto)return -1;
            // FRLG: keep original lanes; predictors explore later title inputs. Save the
            // second A prompt so the B transition is shared by all probes.
            auto timer=[raw](){return (raw->busRead16(raw,0x04000106)&128)!=0;};
            std::vector<char> menu(bytes);
            // TitleScreenScene_Cry samples TM1 after the cry and palette fade.
            // Learn that gap separately for each A position, from this state only.
            // Circular prefix counts handle multiple targets and Timer 1 wrap.
            std::vector<unsigned> prefix;
            const int width=predict?2048:128;
            std::vector<unsigned> gap(width),valid(width);
            if(predict){
                prefix.resize(65537);
                for(int k=0;k<65536;k++)prefix[k+1]=prefix[k]+(origins[k]!=0);
            }
            for(int base=0;base<limit;base+=width){
                if(cancelled() || timer() || !raw->saveState(raw,menu.data()))return -1;
                for(int j=0;j<39;j++)frame(j<34?2:j==34?1:0);
                if(!timer())return -1;
                for(int j=0;j<lane;j++)frame(0);
                for(int i=lane;i<width && base+i<limit;i+=stride){
                    if(cancelled() || !timer())return -1;
                    unsigned tm=predict?raw->busRead16(raw,0x04000104):0;
                    if(predict && valid[i] && ((base/width+i)%37)!=0){
                        unsigned center=(tm+gap[i])&65535;
                        unsigned lo=(center-512)&65535,hi=(center+512)&65535;
                        unsigned hits=prefix[hi+1]-prefix[lo]+(hi<lo?prefix.back():0);
                        if(!hits){
                            for(int j=0;j<stride;j++)frame(0);
                            continue;
                        }
                    }
                    if(!raw->saveState(raw,saved.data()))return -1;
                    for(int j=0;j<200;j++){
                        frame(j==0);
                        if(!timer()){
                            unsigned seed=raw->busRead16(raw,0x02020000);
                            if(predict){gap[i]=(seed-tm)&65535;valid[i]=1;}
                            if(origins[seed])return predict && base+i>=128?300000+base+i:base+i;
                            break;
                        }
                    }
                    if(!raw->loadState(raw,saved.data()))return -1;
                    for(int j=0;j<stride;j++)frame(0);
                }
                if(!raw->loadState(raw,menu.data()))return -1;
                frame(0);
            }
            return -1;
        }
        if(predict && (lane!=0 || stride!=1))return -1;
        // At most 128 * 193 bins can be marked, even after a long run.
        std::vector<unsigned char> likely(predict?65536:0);
        unsigned recent[128]={},samples=0;
        for(int i=0;i<lane;i++)frame(0);
        for(int i=lane;i<limit;i+=stride){
            if(cancelled())return -1;
            unsigned timer=0,delta=0;
            uint64_t cycles=0;
            int pcm=-1;
            bool sample=false;
            if(predict){
                // Enabled, CPU clock, no cascade. busRead16 refreshes TM1CNT_L.
                if((raw->busRead16(raw,0x04000106)&0x87)!=0x80)return -1;
                timer=raw->busRead16(raw,0x04000104);
                delta=(unsigned(target)-timer)&65535;
                // Sample across the entire run, avoiding lockstep with the
                // 1024-frame timer period. Candidate probes never bias training.
                sample=i<64 || i%97==0;
                if(!sample && !likely[delta]){frame(0);continue;}
                if(trace){
                    cycles=mTimingGlobalTime(raw->timing);
                    // Optional MP2K mixer phase, not the music track position.
                    unsigned sound=raw->busRead32(raw,0x03007ff0);
                    if(((sound>=0x02000000 && sound<0x0203fffc) ||
                        (sound>=0x03000000 && sound<0x03007ffc)) &&
                        raw->busRead32(raw,sound)==0x68736d53)
                        pcm=raw->busRead8(raw,sound+4);
                }
            }
            if(!raw->saveState(raw,saved.data()))return -1;
            bool seen=false;
            for(int j=0;j<48;j++){
                uint32_t before=raw->busRead32(raw,addr);
                frame(j==0);
                uint32_t value=raw->busRead32(raw,addr);
                if(value==before || value>65535 || raw->busRead16(raw,0x02020000)!=value)continue;
                if(predict){
                    unsigned observed=(value-timer)&65535;
                    if(sample){
                        // Widen by a small cycle window for interrupt jitter.
                        unsigned& oldest=recent[samples%128];
                        for(int d=-96;d<=96;d++){
                            if(samples>=128)--likely[(oldest+d)&65535];
                            ++likely[(observed+d)&65535];
                        }
                        oldest=observed;
                        ++samples;
                    }
                    if(trace)trace(i,cycles,timer,pcm,sample?1:0,value,j+1);
                }
                if(value==uint32_t(target))return i;
                seen=true;
                break;
            }
            if(!seen || !raw->loadState(raw,saved.data()))return -1;
            for(int j=0;j<stride;j++)frame(0);
        }
    }catch(...){return -1;}
    return -1;
}

API int tidSearchLane(const unsigned char* rom,int length,const char* initial,int size,
                int target,int lane,int stride,int limit,int (*cancelled)(),bool predict,TidTrace trace){
    return searchLane(rom,length,initial,size,target,lane,stride,limit,cancelled,predict,trace,nullptr);
}
API int frlgSeedLane(const unsigned char* rom,int length,const char* initial,int size,
                const unsigned char* mask,int maskSize,int lane,int stride,int limit,int (*cancelled)()){
    if(!mask || maskSize!=65536)return -1;
    return searchLane(rom,length,initial,size,0,lane,stride,limit,cancelled,false,nullptr,mask);
}
API int frlgPredictSeedLane(const unsigned char* rom,int length,const char* initial,int size,
                const unsigned char* mask,int maskSize,int lane,int stride,int limit,int (*cancelled)()){
    if(!mask || maskSize!=65536)return -1;
    return searchLane(rom,length,initial,size,0,lane,stride,limit,cancelled,true,nullptr,mask);
}
