#include <mgba/core/core.h>
#include <mgba/core/log.h>
#include <mgba/core/scripting.h>
#include <mgba/script/context.h>
#include <mgba/internal/script/lua.h>
#include <mgba-util/vfs.h>
#include <stdio.h>
static struct mScriptContext ctx;
static struct mScriptEngineContext* engine;
static char text[16384];
static void logText(struct mLogger* logger,int cat,enum mLogLevel level,const char* fmt,va_list args){
    size_t len=strlen(text);
    if(len>12000){text[0]=0;len=0;}
    vsnprintf(text+len,4000,fmt,args);
    strcat(text,"\r\n");
}
static struct mLogger logger={logText,NULL};
__declspec(dllexport) void stopLua(void){
    if(!engine)return;
    mScriptContextDetachCore(&ctx);
    mScriptContextDeinit(&ctx);
    engine=NULL;
}
__declspec(dllexport) const char* luaText(void){return text;}
__declspec(dllexport) int luaStatus(void){return engine!=NULL;}
void scriptFrame(void){
    if(engine)mScriptContextTriggerCallback(&ctx,"frame");
}
int pilotRunScript(struct mCore* core,const char* script,size_t len){
    stopLua();text[0]=0;
    mScriptContextInit(&ctx);
    mScriptContextAttachStdlib(&ctx);
    engine=mScriptContextRegisterEngine(&ctx,mSCRIPT_ENGINE_LUA);
    if(!engine){mScriptContextDeinit(&ctx);return 0;}
    mScriptContextAttachLogger(&ctx,&logger);
    mScriptContextAttachCore(&ctx,core);
    struct VFile* vf=VFileFromConstMemory(script,len);
    bool ok=engine->load(engine,"pilot.lua",vf);
    vf->close(vf);
    if(!ok||!engine->run(engine)){
        const char* error=engine->getError(engine);
        snprintf(text,sizeof(text),"%s",error?error:"Lua error");
        stopLua();return 0;
    }
    return 1;
}

// Real96's Gen 5 scripts have a separate VM per window. The borrowed 4 MiB
// DS snapshot is valid only inside the synchronous calls below.
#include <lua.h>
#include <lauxlib.h>
#include <lualib.h>
static int dsRead(lua_State* L){
    unsigned addr=(unsigned)luaL_checkinteger(L,1);
    unsigned width=(unsigned)lua_tointeger(L,lua_upvalueindex(1));
    const unsigned char* ram=lua_touserdata(L,lua_upvalueindex(2));
    if(addr<0x02000000 || addr>=0x03000000)return luaL_error(L,"Invalid DS RAM address");
    unsigned value=0;
    for(unsigned i=0;i<width;i++)value|=(unsigned)ram[(addr+i)&0x3fffff]<<(8*i);
    lua_pushinteger(L,value);
    return 1;
}
static void dsMemory(lua_State* L,unsigned char* ram){
    const char* names[]={"readbyte","readword","readdwordunsigned"};
    lua_newtable(L);
    for(int i=0;i<3;i++){
        lua_pushinteger(L,1<<i);
        lua_pushlightuserdata(L,ram);
        lua_pushcclosure(L,dsRead,2);
        lua_setfield(L,-2,names[i]);
    }
    lua_setglobal(L,"memory");
}
__declspec(dllexport) lua_State* dsLuaOpen(const char* src,int length,unsigned char* ram){
    lua_State* L=luaL_newstate();
    if(!L)return NULL;
    luaL_requiref(L,"_G",luaopen_base,1);
    luaL_requiref(L,"math",luaopen_math,1);
    luaL_requiref(L,"table",luaopen_table,1);
    luaL_requiref(L,"string",luaopen_string,1);
    lua_settop(L,0);
    lua_pushnil(L);lua_setglobal(L,"dofile");
    lua_pushnil(L);lua_setglobal(L,"loadfile");
    dsMemory(L,ram);
    if(luaL_loadbufferx(L,src,length,"PokeLua Gen5","t")||lua_pcall(L,0,0,0)){
        lua_close(L);return NULL;
    }
    return L;
}
__declspec(dllexport) int dsLuaSample(lua_State* L,unsigned char* ram,uint64_t origin,int frame,int block,uint32_t* output){
    // Refresh globals cached by the original script after managed array moves.
    dsMemory(L,ram);
    const char* names[]={"readbyte","readword","readdwordunsigned"};
    const char* globals[]={"read8Bit","read16Bit","read32Bit"};
    lua_getglobal(L,"memory");
    for(int i=0;i<3;i++){lua_getfield(L,-1,names[i]);lua_setglobal(L,globals[i]);}
    lua_pop(L,1);
    lua_getglobal(L,"pilotSample");
    lua_pushinteger(L,origin>>32);lua_pushinteger(L,(uint32_t)origin);
    lua_pushinteger(L,frame);lua_pushinteger(L,block);
    int rc=lua_pcall(L,4,6,0);
    if(!rc)for(int i=0;i<6;i++)output[i]=(uint32_t)lua_tointeger(L,i+1);
    lua_settop(L,0);
    return rc==0;
}
__declspec(dllexport) void dsLuaClose(lua_State* L){if(L)lua_close(L);}
