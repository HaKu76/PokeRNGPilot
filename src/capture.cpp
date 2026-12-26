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
