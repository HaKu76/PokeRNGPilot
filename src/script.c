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
