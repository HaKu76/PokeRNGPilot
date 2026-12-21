#include <initializer_list>
#include <lua.hpp>
#include <cstdint>
#include <cstring>
#include <cstdio>

namespace {
lua_State* vm=nullptr;
const uint8_t* snapshot=nullptr;
char output[4096];

template<int size> int readDS(lua_State* L){
    auto addr=luaL_checkinteger(L,1);
    if(!snapshot || addr<0x02000000 || addr>0x03000000-size)return luaL_error(L,"DS address out of range");
    auto off=addr&0x3fffff;
    if(off>0x400000-size)return luaL_error(L,"invalid DS read");
    uint32_t value=0;
    memcpy(&value,snapshot+off,size);
    lua_pushinteger(L,value);
    return 1;
}
void limit(lua_State* L,lua_Debug*){luaL_error(L,"Lua time limit");}
}
#define CAPTURE extern "C" __declspec(dllexport)
CAPTURE void endCapture(){
    if(vm)lua_close(vm);
    vm=nullptr;
}
CAPTURE int loadCapture(const char* source,int size){
    endCapture();
    vm=luaL_newstate();
    if(!vm)return 0;
    for(auto lib:{luaL_Reg{"_G",luaopen_base},luaL_Reg{"math",luaopen_math},
                  luaL_Reg{"string",luaopen_string},luaL_Reg{"table",luaopen_table}}){
        luaL_requiref(vm,lib.name,lib.func,1);lua_pop(vm,1);
    }
    lua_pushnil(vm);lua_setglobal(vm,"dofile");
    lua_pushnil(vm);lua_setglobal(vm,"loadfile");
    lua_sethook(vm,limit,LUA_MASKCOUNT,2000000);
    if(luaL_loadbufferx(vm,source,size,"capture","t") || lua_pcall(vm,0,1,0) || !lua_istable(vm,-1)){
        endCapture();return 0;
    }
    lua_getfield(vm,1,"capture");
    return lua_isfunction(vm,2);
}
CAPTURE const char* predictCapture(const uint8_t* ram,int length,int ball,int offset,int power,int dpSkip){
    if(power<0||power>3||dpSkip<0||dpSkip>255)return "invalid";
    if(!vm||!ram||length!=4194304||ball<1||ball>30||offset< -255||offset>255)return "invalid";
    lua_settop(vm,2);
    lua_pushvalue(vm,2);
    lua_pushcfunction(vm,readDS<1>);
    lua_pushcfunction(vm,readDS<2>);
    lua_pushcfunction(vm,readDS<4>);
    lua_pushinteger(vm,ball);lua_pushinteger(vm,offset);
    lua_pushinteger(vm,power);
    lua_pushinteger(vm,dpSkip);
    snapshot=ram;
    int err=lua_pcall(vm,7,1,0);
    snapshot=nullptr;
    const char* text=lua_tostring(vm,-1);
    snprintf(output,sizeof(output),"%s%s",err?"Lua: ":"",text?text:"invalid");
    return output;
}

CAPTURE const char* predictPlatinum(const uint8_t* ram,int length,int ball,int offset){
    return predictCapture(ram,length,ball,offset,0,0);
}

// Each tracker owns its Lua states independently of the capture calculator.
#include <cstdlib>
namespace {
struct ExtensionState { lua_State* L; size_t used; };
void* extensionAlloc(void* ctx,void* ptr,size_t old,size_t size){
    auto& used=static_cast<ExtensionState*>(ctx)->used;
    if(!ptr)old=0;
    if(!size){free(ptr);used-=old;return nullptr;}
    if(size>4*1024*1024-(used-old))return nullptr;
    void* result=realloc(ptr,size);
    if(result)used=used-old+size;
    return result;
}
int extensionEvent(lua_State* L){
    // Boot the factory once, then dispatch lifecycle callbacks inside pcall.
    if(lua_isfunction(L,1)){
        lua_pushvalue(L,1);lua_call(L,0,1);
        if(lua_isfunction(L,-1))lua_call(L,0,1);
        luaL_checktype(L,-1,LUA_TTABLE);
        lua_replace(L,1);
    }
    const auto event=static_cast<const char*>(lua_touserdata(L,2));
    if(event[0]=='@'){
        lua_pushvalue(L,1);
        lua_getfield(L,1,event+1);
        if(!strcmp(event,"@requiredExtKeys") && !lua_isnil(L,-1)){
            luaL_checktype(L,-1,LUA_TTABLE);
            char keys[2048]={};
            size_t used=0;
            lua_pushnil(L);
            while(lua_next(L,-2)){
                size_t len=0;
                const char* key=luaL_checklstring(L,-1,&len);
                if(len){
                    if(len>=sizeof(keys)-used || memchr(key,'\n',len) || memchr(key,0,len))
                        return luaL_error(L,"Invalid extension dependency list");
                    memcpy(keys+used,key,len);
                    used+=len;
                    keys[used++]='\n';
                }
                lua_pop(L,1);
            }
            lua_pop(L,1);
            lua_pushlstring(L,keys,used?used-1:0);
        }
        else if(lua_isfunction(L,-1)){lua_pop(L,1);lua_pushliteral(L,"enabled");}
        else if(lua_isnumber(L,-1))lua_tolstring(L,-1,nullptr);
        return 2;
    }
    lua_newtable(L);
    auto data=static_cast<const int*>(lua_touserdata(L,3));
    const char* keys[]={"species","level","hp","maxHP","pid"};
    for(int i=0;i<9;i++)if(data[i*5]){
        lua_newtable(L);
        for(int k=0;k<5;k++){
            lua_pushinteger(L,static_cast<uint32_t>(data[i*5+k]));
            lua_setfield(L,-2,keys[k]);
        }
        lua_rawseti(L,-2,i+1);
    }
    lua_setglobal(L,"Party");
    int id=0,x=0,y=0;
    bool click=sscanf(event,"onButtonClicked:%d:%d:%d",&id,&x,&y)==3;
    lua_getfield(L,1,click?"onButtonClicked":event);
    if(lua_isfunction(L,-1)){
        if(click){
            lua_newtable(L);
            lua_pushinteger(L,id);lua_setfield(L,-2,"id");
            lua_pushinteger(L,x);lua_setfield(L,-2,"x");
            lua_pushinteger(L,y);lua_setfield(L,-2,"y");
        }
        lua_call(L,click?1:0,0);
    }else lua_pop(L,1);
    lua_pushvalue(L,1);
    lua_getfield(L,1,"status");
    return 2;
}
}
CAPTURE void closeTrackerExtension(ExtensionState* ext){
    if(ext){if(ext->L)lua_close(ext->L);delete ext;}
}
CAPTURE ExtensionState* openTrackerExtension(const char* src,int size){
    auto ext=new ExtensionState{};
    auto L=ext->L=lua_newstate(extensionAlloc,ext);
    if(!L){delete ext;return nullptr;}
    for(auto lib:{luaL_Reg{"_G",luaopen_base},luaL_Reg{"math",luaopen_math},
                  luaL_Reg{"string",luaopen_string},luaL_Reg{"table",luaopen_table}}){
        luaL_requiref(L,lib.name,lib.func,1);lua_pop(L,1);
    }
    for(auto name:{"load","loadfile","dofile","pcall","xpcall","print","warn","collectgarbage","setmetatable"}){
        lua_pushnil(L);lua_setglobal(L,name);
    }
    if(luaL_loadbufferx(L,src,size,"tracker","t")){closeTrackerExtension(ext);return nullptr;}
    return ext;
}
CAPTURE int tickTrackerExtension(ExtensionState* ext,const char* event,const int* party,char* result,int capacity){
    auto L=ext->L;
    lua_sethook(L,limit,LUA_MASKCOUNT,200000);
    lua_pushcfunction(L,extensionEvent);
    lua_pushvalue(L,1);
    lua_pushlightuserdata(L,const_cast<char*>(event));
    lua_pushlightuserdata(L,const_cast<int*>(party));
    int rc=lua_pcall(L,3,2,0);
    const char* text=lua_type(L,-1)==LUA_TSTRING?lua_tostring(L,-1):"";
    snprintf(result,capacity,"%s",text);
    lua_pop(L,1);
    if(!rc)lua_replace(L,1);
    return rc;
}
