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
struct DrawOp {
    int kind,x,y,w,h,ink,fill;
    char text[384];
};
using LanguageAccess=int (*)(const char*,int,char*);
using ThemeAccess=int (*)(const char*,int,int,const char*,char*);
constexpr int callbackCapacity=512;
static char callbackRoots;
struct ExtensionState {
    unsigned char callbackSlots[callbackCapacity]; // 0 free, 1 retained, 2 pending cleanup
    bool inCallback;
     lua_State* L; size_t used; int count; DrawOp ops[512];
    lua_Integer serial;
    ExtensionState* next;
    int pendingSize;
    lua_Integer options;
    ThemeAccess theme;
    LanguageAccess language;
    int screen,statAction;
    int picture;
    char pictureFolder[256];
    char pendingSettings[32768];
    char repository[2048];
};
// Extensions are owned and dispatched by the panel UI thread. Cached Lua
// closures carry a serial, never a pointer to a potentially closed VM.
thread_local ExtensionState* openExtensions=nullptr;
thread_local lua_Integer nextSerial=0;
thread_local int callsLeft=0;
int queueDrawing(lua_State* L){
    void* context=nullptr;
    lua_getallocf(L,&context);
    auto ext=static_cast<ExtensionState*>(context);
    if(ext->count>=int(sizeof(ext->ops)/sizeof(ext->ops[0])))return luaL_error(L,"Drawing limit exceeded");
    auto& op=ext->ops[ext->count++];
    op.kind=int(luaL_checkinteger(L,1));
    auto coordinate=[L](int idx){
        double n=luaL_checknumber(L,idx);
        if(!(n>=-4096 && n<=4096))luaL_error(L,"Invalid coordinate");
        return int(n);
    };
    op.x=coordinate(2)-240;op.y=coordinate(3);
    op.w=coordinate(4);op.h=coordinate(5);
    op.ink=int(luaL_optinteger(L,6,0));op.fill=int(luaL_optinteger(L,7,0));
    int bytes=snprintf(op.text,sizeof(op.text),"%s",luaL_optstring(L,8,""));
    // Keep the draw op ABI. An optional font follows the text terminator.
    if(op.kind==3&&bytes>=0&&bytes<int(sizeof(op.text))-1){
        const char* family=luaL_optstring(L,9,"");
        auto room=sizeof(op.text)-bytes-1;
        snprintf(op.text+bytes+1,room,"%s",strlen(family)<room?family:"");
    }
    return 0;
}
int saveTrackerSettings(lua_State* L){
    size_t length=0;
    auto bytes=luaL_checklstring(L,1,&length);
    void* context=nullptr;
    lua_getallocf(L,&context);
    auto ext=static_cast<ExtensionState*>(context);
    if(length>sizeof(ext->pendingSettings))return luaL_error(L,"Extension settings exceed 32 KB");
    memcpy(ext->pendingSettings,bytes,length);
    ext->pendingSize=int(length);
    return 0;
}
int panelOptions(lua_State* L){
    void* context=nullptr;
    lua_getallocf(L,&context);
    auto ext=static_cast<ExtensionState*>(context);
    if(lua_gettop(L)>0){
        auto value=luaL_checkinteger(L,1);
        if(ext->options<0||(ext->options&0x10000)||value<0||(value>>62)!=0||(value&0x10000))return 0;
        ext->options=value;
    }
    if(ext->options<0)return 0;
    lua_pushinteger(L,ext->options);
    return 1;
}
int panelScreen(lua_State* L){
    void* context=nullptr;
    lua_getallocf(L,&context);
    auto ext=static_cast<ExtensionState*>(context);
    if(ext->options<0||(ext->options&0x10000))return 0;
    if(lua_isinteger(L,3)){
        int action=int(lua_tointeger(L,3));
        if(action<0||action>6)return 0;
        ext->statAction=(ext->statAction&~15)|(action+1);
        if(action&&lua_toboolean(L,4))ext->statAction|=16<<action;
    }else if(lua_isinteger(L,2)){
        ext->picture=int(lua_tointeger(L,2));
        snprintf(ext->pictureFolder,sizeof(ext->pictureFolder),"%s",luaL_optstring(L,3,""));
    }
    else ext->screen=int(luaL_checkinteger(L,1));
    lua_pushboolean(L,1);
    return 1;
}
int panelLanguage(lua_State* L){
    void* context=nullptr;
    lua_getallocf(L,&context);
    auto ext=static_cast<ExtensionState*>(context);
    size_t length=0;
    auto key=luaL_checklstring(L,1,&length);
    if(!ext->language||length>128)return 0;
    char row[65536];
    int size=ext->language(key,int(length),row);
    if(size<=0||size>=65536)return 0;
    lua_pushlstring(L,row,size);
    return 1;
}
int panelRepository(lua_State* L){
    void* context=nullptr;
    lua_getallocf(L,&context);
    auto ext=static_cast<ExtensionState*>(context);
    size_t length=0;
    auto request=luaL_checklstring(L,1,&length);
    if(ext->options<0||(ext->options&0x10000)||!length||length>=sizeof(ext->repository)||memchr(request,0,length))return 0;
    memcpy(ext->repository,request,length+1);
    lua_pushboolean(L,true);
    return 1;
}
int panelTheme(lua_State* L){
    void* context=nullptr;
    lua_getallocf(L,&context);
    auto ext=static_cast<ExtensionState*>(context);
    if(!ext->theme||ext->options<0)return 0;
    size_t length=0,bytes=0;
    auto name=luaL_checklstring(L,1,&length);
    if(length>128)return 0;
    auto code=lua_isnoneornil(L,2)?nullptr:luaL_checklstring(L,2,&bytes);
    if(code&&(bytes!=80||(ext->options&0x10000)))return 0;
    char result[80]={};
    if(!ext->theme(name,int(length),lua_toboolean(L,3),code,result))return 0;
    lua_pushlstring(L,code?code:result,80);
    return 1;
}
constexpr char trackerPixels[]=
#include "TrackerPixels.inc"
;
constexpr char drawingAPI[]=R"lua(
local emit,storeSettings,panelOptions,panelTheme,panelScreen,panelLanguage,panelRepository = ...
Constants={SCREEN={WIDTH=240,HEIGHT=160,RIGHT_GAP=150,MARGIN=5,LINESPACING=11,BOTTOM_AREA=70},Font={SIZE=9,HEADERSIZE=15,FAMILY="Franklin Gothic Medium",STYLE="regular"}}
Constants.ButtonTypes={FULL_BORDER=1,NO_BORDER=2,CHECKBOX=3,COLORPICKER=4,IMAGE=5,PIXELIMAGE=6,
 POKEMON_ICON=7,STAT_STAGE=8,CIRCLE=9,ICON_BORDER=10,CHEVRON=11}
local currentButton
function PilotButton(id,x,y,left,top,w,h,kind,icon,selected,mx,my,page,text)
 local b={id=id,x=x,y=y,box={left,top,w,h},clickableArea={left,top,w,h},
  type=kind,isHighlighted=selected~=0,mouseX=mx,mouseY=my,page=page}
 currentButton=b
 b.text=text or ""
 if kind==Constants.ButtonTypes.CHECKBOX then b.toggleState=b.isHighlighted end
 function b:getText() return self.text end
 function b:isVisible() return true end
 if icon>0 then function b:getIconId() return icon end end
 return b
end
CustomCode={ExtensionLibrary={},EnabledExtensions={}}
TrackerAPI={}
local displayOptions={
 ["Allow sprites to walk"]=1<<60,["Determine friendship readiness"]=1<<61,
 ["Auto swap to enemy"]=1,["Show nicknames"]=2,["Show heals as whole number"]=4,
 ["Right justified numbers"]=8,["Show move effectiveness"]=16,["Count enemy PP usage"]=32,
 ["Show experience points bar"]=64,["Show Poke Ball catch rate"]=128,
 ["Display pedometer"]=256,["Allow carousel rotation"]=512,
 ["Animated Pokemon popout"]=8388608,["Display repel usage"]=4194304,["Display gender"]=8192,["Show physical special icons"]=16384,["Color stat numbers by nature"]=32768,
 ["Calculate variable damage"]=131072,["Show last damage calcs"]=262144
}
-- Nibbles 0..8 follow the host padBindings order. Masks describe shared input contexts.
local controls={["Toggle view"]=0,["Cycle through stats"]=1,["Mark stat"]=2,
 ["Previous page"]=6,["Next page"]=7,["Info shortcut"]=8}
local contexts={[0]=11,[1]=9,[2]=1,[6]=4,[7]=4,[8]=10}
local buttons={"A","B","Select","Start","Right","Left","Up","Down","R","L"}
local function boundButton(state,action) return (state>>(24+4*action))&15 end
local speeds={"1/2","1","2","3","4"}
local function safeFolder(value)
 if type(value)~="string" or #value>180 or value:find('[%c<>:"|?*]') then return end
 value=value:gsub("\\","/"):gsub("/+$","")
 if value:sub(1,1)=="/" or value:find("//") then return end
 for part in value:gmatch("[^/]+") do
  if part:find("[. ]$") then return end
 end
 return value
end
local function animatedFolder()
 local value=safeFolder(TrackerAPI.getExtensionSetting("Pilot","Animated Pokemon"))
 return value and value~="" and value or "pokemonAnimated"
end
function TrackerAPI.getOption(key)
 if key=="Animated Pokemon" then return safeFolder(TrackerAPI.getExtensionSetting("Pilot",key)) or "" end
 if key=="Language" then return Resources.currentLanguage.Key end
 local state=panelOptions()
 if not state then return nil end
 if controls[key] then return buttons[boundButton(state,controls[key])+1] end
 if key=="Pokemon icon set" then return ({[0]="1",[2]="2",[4]="3",[3]="4",[6]="5",[7]="6"})[(state>>19)&7] end
 if key=="CarouselSpeed" then return speeds[(state>>10)&7] end
 local flag=displayOptions[key]
 if flag then return state&flag~=0 end
end
function TrackerAPI.setOption(key,value,category)
 if category=="Overrides" and key=="Animated Pokemon" then
  local folder=safeFolder(value)
  if not folder then return false end
  TrackerAPI.saveExtensionSetting("Pilot",key,folder)
  if Drawing.AnimatedPokemon:isVisible() and not Drawing.AnimatedPokemon.hidden then Drawing.AnimatedPokemon:show() end
  return true
 end
 if key=="Language" then return TrackerAPI.setLanguage(value) end
 local state=panelOptions()
 if not state or state&0x10000~=0 then return false end
 if category=="CONTROLS" and controls[key] then
  local action=controls[key]
  for i,button in ipairs(buttons) do
   if button==value then
    for other,mask in pairs(contexts) do
     if other~=action and mask&contexts[action]~=0 and boundButton(state,other)==i-1 then return false end
    end
    local shift=24+4*action
    return panelOptions((state&~(15<<shift))|((i-1)<<shift))~=nil
   end
  end
  return false
 end
 if category~=nil then return false end
 if key=="Pokemon icon set" then
  local icon=({["1"]=0,["2"]=2,["3"]=4,["4"]=3,["5"]=6,["6"]=7})[value]
  return icon~=nil and panelOptions((state&~(7<<19))|(icon<<19))~=nil
 end
 if key=="CarouselSpeed" then
  for i,speed in ipairs(speeds) do
   if speed==value then return panelOptions((state&~(7<<10))|(i<<10))~=nil end
  end
  return false
 end
 local flag=displayOptions[key]
 if not flag or type(value)~="boolean" then return false end
 return panelOptions(value and (state|flag) or (state&~flag))~=nil
end
-- Ironmon Options.IconSetMap, with numeric and legacy string keys.
Options={IconSetMap={
 {name="Original",author="Besteon",folder="pokemon",extension=".gif",yOffset=0,adjustQuestionMark=true},
 {name="Stadium",author="AmberCyprian",folder="pokemonStadium",extension=".png",yOffset=4},
 {name="Gen 7+",author="kittenchilly",folder="pokemonUpdated",extension=".png",yOffset=2,adjustQuestionMark=true},
 {name="Explorers",author="Fellshadow",folder="pokemonMysteryDungeon",extension=".png",yOffset=4},
 {name="Virtual Pet",author="Ryastoise",folder="pokemonVPet",extension=".png",yOffset=2},
 {name="Walking Pals",author="UTDZac",folder="spritesWalkingPals",extension=".png",isAnimated=true,iconKey="WalkingPals"}
}}
for i,v in ipairs(Options.IconSetMap) do Options.IconSetMap[tostring(i)]=v end
function Options.getIconSet()
 return Options.IconSetMap[TrackerAPI.getOption("Pokemon icon set")] or Options.IconSetMap[1]
end
Options.Overrides=setmetatable({},{__metatable=false,__index=function(_,k) if k=="Animated Pokemon" then return TrackerAPI.getOption(k) end end})
Options.CONTROLS=setmetatable({},{__metatable=false,__index=function(_,k) if controls[k] then return TrackerAPI.getOption(k) end end})
setmetatable(Options,{__metatable=false,__index=function(_,k) return TrackerAPI.getOption(k) end})
function TrackerAPI.getExtensionSelf(name)
 local item=CustomCode.ExtensionLibrary[name]
 return item and item.selfObject
end
function TrackerAPI.isExtensionEnabled(name)
 local item=CustomCode.ExtensionLibrary[name]
 return item and item.isEnabled or false
end
do
 local function field(v) return type(v)=="string" and not v:find("[%c]") end
 Utils=Utils or {}
 function Utils.isNewerVersion(a,b)
  local function parts(v)
   local x,y,z=tostring(v):match("(%d+)%.(%d+)%.?(%d*)")
   return tonumber(x) or 0,tonumber(y) or 0,tonumber(z) or 0
  end
  local x,y,z=parts(a)
  local i,j,k=parts(b)
  return x>i or x==i and (y>j or y==j and z>k)
 end
 local release,source,invalid
 function Utils.checkForVersionUpdate(url,current,pattern,compare)
  if not release or type(url)~="string" or url:lower()~=source then invalid=true;return false end
  local latest=release:match(pattern)
  if not latest then invalid=true;return false end
  if type(compare)=="function" then return compare(current,latest) end
  return current~=latest
 end
 function PilotCheckRelease(payload)
  source,release=nil,nil
  local url,body=payload:match("^([^%s]+)%s(.+)$")
  if not url or not body or not body:match('"tag_name"%s*:%s*"[^"]+"') then return "invalid" end
  source,release,invalid=url:lower(),body:gsub('"tag_name"%s*:%s*','"tag_name": ',1),false
  local new=PilotExtension.checkForUpdates()
  release,source=nil,nil
  if invalid or type(new)~="boolean" then return "invalid" end
  return new and "new" or "current"
 end
 local function exclusions(t)
  if t==nil then return "" end
  if type(t)~="table" then return nil end
  local a={}
  for _,v in ipairs(t) do
   if not field(v) or v:find("[/\\]") then return nil end
   a[#a+1]=v
  end
  return table.concat(a,"\t")
 end
 function TrackerAPI.installNewExtension(repo,folders,files,branch)
  local f,n=exclusions(folders),exclusions(files)
  branch=branch or "main"
  if not f or not n or not field(repo) or repo=="" or not field(branch) then return false end
  -- User approval happens after the callback, so do not report an installed package yet.
  if panelRepository(table.concat({repo,branch,f,n},"\n")) then return false,"pending" end
  return false
 end
 function TrackerAPI.updateExtension(name,folders,files,branch)
  if type(name)~="string" or name=="" then return false end
  local ext=TrackerAPI.getExtensionSelf(name)
  if not ext and PilotExtension and (PilotExtension.name==name or PilotExtension.key==name) then ext=PilotExtension end
  if not ext then return false end
  local repo=ext.url
  if not repo or repo=="" then repo=ext.github end
  return TrackerAPI.installNewExtension(repo,folders,files,branch)
 end
end
local settings={}
local function settingsKey(name,key)
 return tostring(name):gsub(" ","_").."_"..tostring(key):gsub(" ","_")
end
function PilotRestoreSettings(bytes)
 local loaded={}
 if bytes:sub(1,4)~="PRP1" then return end
 local pos=5
 while pos<=#bytes do
  local k,v
  k,v,pos=string.unpack("<s2s2",bytes,pos)
  local tag=v:sub(1,1)
  if tag=="b" then loaded[k]=v=="b1"
  elseif tag=="n" then loaded[k]=tonumber(v:sub(2))
  elseif tag=="s" then loaded[k]=v:sub(2)
  else return end
 end
 settings=loaded
end
function TrackerAPI.getExtensionSetting(name,key)
 if name==nil or key==nil then return end
 local value=settings[settingsKey(name,key)]
 return tonumber(value) or value
end
function TrackerAPI.saveExtensionSetting(name,key,value)
 if name==nil or key==nil or value==nil then return end
 local t=type(value)
 if t~="string" and t~="number" and t~="boolean" then return end
 local k=settingsKey(name,key)
 if settings[k]==value then return end
 settings[k]=value
 local parts={"PRP1"}
 for id,v in pairs(settings) do
  local kind=type(v)
  local data=kind=="boolean" and (v and "b1" or "b0") or
   kind=="number" and ("n"..string.format("%.17g",v)) or ("s"..v)
  parts[#parts+1]=string.pack("<s2s2",id,data)
 end
 storeSettings(table.concat(parts))
end
gui={}
Drawing={allowCachedImages=true}
local popup={POPUP_WIDTH=250,POPUP_HEIGHT=250,TRANSPARENCY_COLOR="Magenta"}
Drawing.AnimatedPokemon=popup
function popup:isVisible() return self.formWindow~=nil and TrackerAPI.getOption("Animated Pokemon popout")==true end
function popup:show()
 if TrackerAPI.getOption("Animated Pokemon popout") and panelScreen(nil,self.pokemonID or -1,animatedFolder()) then
  self.formWindow=true self.hidden=false
 end
end
function popup:create() self:show() end
function popup:hide()
 if self.formWindow and panelScreen(nil,-2) then self.hidden=true end
end
function popup:destroy()
 if self.formWindow then panelScreen(nil,-3) end
 self.formWindow=nil self.pokemonID=nil self.hidden=false
end
function popup:setPokemon(id)
 if math.type(id)~="integer" or id<1 or id>411 or not TrackerAPI.getOption("Animated Pokemon popout") then return end
 self.pokemonID=id
 if not self.hidden then self:show() end
end
function popup:relocatePokemon()
 if self.formWindow and not self.hidden then self:show() end
end
function Drawing.setupAnimatedPictureBox() popup:create() end
function Drawing.setAnimatedPokemon(id) popup:setPokemon(id) end
function Drawing.relocateAnimatedPokemon() popup:relocatePokemon() end
Constants.BLANKLINE="---"
Theme={COLORS={},DRAW_TEXT_SHADOWS=true,MOVE_TYPES_ENABLED=true}
-- Keep these IDs aligned with the panel's menu actions.
local screenIds={[Theme]=109}
for id,key in pairs({
 [100]="TrackerScreen",[16]="NavigationMenu",[22]="TypeDefensesScreen",
 [23]="CoverageCalcScreen",[24]="TeamViewArea",[26]="MoveHistoryScreen",
 [29]="BattleDetailsScreen",[7]="HealsInBagScreen",[70]="CatchRatesScreen",
 [101]="InfoScreen",[102]="TrainersOnRouteScreen",[103]="StatsScreen",
 [104]="StatMarkingScoreSheet",[105]="SetupScreen",[106]="GameOptionsScreen",
 [107]="TrainerInfoScreen",[108]="ExtrasScreen"
}) do
 local screen={}
 _G[key]=screen
 screenIds[screen]=id
end
function TrackerAPI.changeScreen(screen)
 if type(screen)~="table" then return false end
 local id=screenIds[screen]
 if not id and type(screen.drawScreen)~="function" then return false end
 if not panelScreen(id or 110) then return false end
 if not id and type(screen.refreshButtons)=="function" then screen:refreshButtons() end
 Program.currentScreen=screen
 return true
end
InfoScreen.Screens={POKEMON_INFO=1,MOVE_INFO=2,ABILITY_INFO=3,ROUTE_INFO=4}
RouteData={EncounterArea={LAND="Walking",SURFING="Surfing",UNDERWATER="Underwater",STATIC="Static",
 ROCKSMASH="RockSmash",SUPERROD="Super Rod",GOODROD="Good Rod",OLDROD="Old Rod",TRAINER="Trainer"}}
local areaIndex={Walking=1,Surfing=2,Underwater=3,Static=4,RockSmash=5,["Super Rod"]=6,["Good Rod"]=7,["Old Rod"]=8,Trainer=9}
function InfoScreen.clearScreenData()
 InfoScreen.viewScreen,InfoScreen.prevScreen,InfoScreen.infoLookup,InfoScreen.prevScreenInfo=0,0,0,0
end
InfoScreen.clearScreenData()
function InfoScreen.changeScreenView(kind,info)
 if math.type(kind)~="integer" or kind<1 or kind>4 then return false end
 local id,area=info,0
 if kind==4 then
  if type(info)~="table" then return false end
  id=info.mapId
  if info.encounterArea then area=areaIndex[info.encounterArea] end
 end
 if not area or math.type(id)~="integer" or id<1 or id>65535 then return false end
 if kind==1 and (id>411 or id>251 and id<277) or kind==2 and id>354 or kind==3 and id>77 then return false end
 if not panelScreen((kind<<20)|(area<<16)|id) then return false end
 InfoScreen.prevScreen,InfoScreen.prevScreenInfo=InfoScreen.viewScreen,InfoScreen.infoLookup
 InfoScreen.viewScreen,InfoScreen.infoLookup=kind,info
 Program.currentScreen=InfoScreen
 return true
end
function PilotPalette(bg,box,border,fg,dim,gold,green,red,lowerText,lowerBorder,lowerBox,heading,types,shadows)
 local c=Theme.COLORS
 c["Main background"]=bg
 c["Upper box background"],c["Lower box background"]=box,box
 c["Upper box border"],c["Lower box border"]=border,border
 c["Default text"],c["Lower box text"],c["Header text"]=fg,fg,fg
 c["Positive text"],c["Negative text"],c["Intermediate text"]=green,red,gold
 c["Dim text"]=dim
 c["Lower box text"],c["Lower box border"],c["Lower box background"]=lowerText or fg,lowerBorder or border,lowerBox or box
 c["Header text"]=heading or fg
 Theme.MOVE_TYPES_ENABLED,Theme.DRAW_TEXT_SHADOWS=types~=0,shadows~=0
end
PilotPalette(0xff111113,0xff212123,0xff97979c,0xffffffff,0xffb9b9c0,0xffffe464,0xff7cf65a,0xffff6161)
)lua"
#include "TrackerThemes.inc"
R"lua(
function Theme.exportThemeToText()
 local fields={}
 for i,key in ipairs(Constants.OrderedLists.THEMECOLORS) do
  fields[i]=string.format("%06X",Theme.COLORS[key]&0xffffff)
 end
 fields[12]=Theme.MOVE_TYPES_ENABLED and "1" or "0"
 fields[13]=Theme.DRAW_TEXT_SHADOWS and "1" or "0"
 return table.concat(fields," ")
end
function TrackerAPI.getTheme(name)
 if not name or name=="Active Theme (Custom)" then return Theme.exportThemeToText() end
 if type(name)~="string" then return "" end
 local custom=panelTheme(name)
 if custom then return custom end
 if name=="Default Theme" then return "FFFFFF FFFFFF 00FF00 FF0000 FFFF00 FFFFFF AAAAAA 222222 AAAAAA 222222 000000 1 1" end
 return Constants.PreloadedThemes[name] or ""
end
function TrackerAPI.setTheme(code,name,save)
 if not code and not name then return false end
 if name and type(name)~="string" then return false end
 code=code or TrackerAPI.getTheme(name)
 if type(code)~="string" or #code>256 then return false end
 local fields={}
 for token in code:gmatch("%S+") do fields[#fields+1]=token:upper() end
 if #fields==11 and fields[11]:match("^[01]$") then table.insert(fields,1,fields[1]) end
 if #fields==12 then fields[13]="1" end
 if #fields~=13 then return false end
 for i=1,11 do if #fields[i]~=6 or fields[i]:find("[^%x]") then return false end end
 for i=12,13 do if not fields[i]:match("^[01]$") then return false end end
 if not panelTheme(save and (name or "") or "",table.concat(fields," "),not not save) then return false end
 for i,key in ipairs(Constants.OrderedLists.THEMECOLORS) do Theme.COLORS[key]=0xff000000|tonumber(fields[i],16) end
 Theme.MOVE_TYPES_ENABLED,Theme.DRAW_TEXT_SHADOWS=fields[12]=="1",fields[13]=="1"
 return true
end
local function ink(c)
 return type(c)=="number" and c or Theme.COLORS[c] or Theme.COLORS["Default text"]
end
function gui.drawImage(file,x,y,w,h)
 if not file or file=="" then return end
 local id=file:match("^ironmon_tracker/images/[%w_]+/(%d+)%.%a+$")
 if id and file==Drawing.ImagePaths.PokemonIcon:getDefaultPath(id) then
  emit(4,x,y,w or 32,h or 32,tonumber(id),5)
  return
 end
 if not w or not h then w,h=0,0 end
 emit(5,x,y,w,h,0,0,file)
end
function gui.drawImageRegion(file,sx,sy,sw,sh,x,y,w,h)
 if not file or file=="" or sx<0 or sy<0 or sw<=0 or sh<=0 or sx+sw>4096 or sy+sh>4096 then return end
 if not w or not h then w,h=sw,sh end
 emit(6,x,y,w,h,(sx<<16)|sy,(sw<<16)|sh,file)
end
function gui.clearImageCache() emit(7,240,0,0,0) end
function Drawing.drawImage(...) if Drawing.allowCachedImages then gui.drawImage(...) end end
function Drawing.drawImageRegion(...) if Drawing.allowCachedImages then gui.drawImageRegion(...) end end
Program={Frames={Others={}},clientFpsMultiplier=1,currentScreen=TrackerScreen}
Program.changeScreenView=TrackerAPI.changeScreen
local function step(self)
 if self.paused or self.finished then return end
 self.framesElapsed=self.framesElapsed+(self.scaled and 1/Program.clientFpsMultiplier or 1)
 if self.framesElapsed+1e-9<self.maxFrames then return end
 self.framesElapsed=0
 if type(self.callFunc)=="function" then
  self.timesExecuted=self.timesExecuted+1
  if self.maxExecutions and self.timesExecuted>=self.maxExecutions then self.finished=true end
  self.callFunc()
 end
end
function Program.addFrameCounter(label,frames,fn,limit,scaled)
 if label==nil or (frames or 0)<=0 then return end
 local t={framesElapsed=0,maxFrames=frames,callFunc=fn,timesExecuted=0,maxExecutions=limit,
  finished=false,paused=false,scaled=scaled,step=step,
  pause=function(self) self.paused=true end,unpause=function(self) self.paused=false end}
 Program.Frames.Others[label]=t
 return t
end
function Program.removeFrameCounter(label)
 if label~=nil then Program.Frames.Others[label]=nil end
end
-- NDS Tracker counters are driven by their owner, unlike Program timers.
function FrameCounter(frames,callback,params,sync)
 local counter={}
 local remaining,paused=frames,false
 function counter.reset()
  remaining=sync and math.floor(frames*math.max(1,Program.clientFpsMultiplier)) or frames
 end
 function counter.pause() paused=true end
 function counter.resume() paused=false end
 function counter.setFrames(n) frames=n counter.reset() end
 function counter.decrement()
  remaining=remaining-1
  if remaining<=0 then
   counter.reset()
   if not paused then callback(params) end
  end
 end
 return counter
end
local clearPending=false
function Drawing.clearImageCache(frames,scaled)
 if type(frames)=="number" and frames>0 then
  Program.addFrameCounter("ClearImageCache",frames,function() clearPending=true end,1,scaled)
 else gui.clearImageCache() end
end
local previousJoypad,currentJoypad
local mask=0
joypad={}
function joypad.get()
 local state={}
 for i,k in ipairs{"A","B","Select","Start","Right","Left","Up","Down","R","L","X","Y","Touch"} do
  state[k]=(mask & (1<<(i-1)))~=0
 end
 return state
end
joypad.getimmediate=joypad.get
local mouseX,mouseY,buttonsHeld,wheel,dual=-1,-1,0,0,false
local mouse,previousMouse
local deliveredWheel=0
input={}
function input.getmouse()
 return {X=mouseX,Y=dual and mouseY*2-384 or mouseY,Wheel=wheel,
  Left=buttonsHeld&1~=0,Right=buttonsHeld&2~=0,Middle=buttonsHeld&4~=0}
end
-- Native mouse events and panel shortcuts already run once at their source.
-- Consume the extension hook once, even if it calls checkForInput itself.
local pendingPad,pendingBiz,activityFrames=nil,nil,0
local function resetInputHistory()
 pendingPad,pendingBiz,activityFrames=nil,nil,0
 Input.joypadUsedRecently=false
 previousJoypad,currentJoypad,Input.prevJoypadInput=nil,nil,{}
end
function PilotAdvance(count,ms,keys,ext,platform)
 if ms<0 then resetInputHistory()
 mouseX,mouseY,buttonsHeld,wheel,dual=-1,-1,0,0,false
 mouse,previousMouse=nil,nil
 deliveredWheel=0 end
 mask=keys
 if count==0 then return end
 Program.clientFpsMultiplier=ms>0 and count*1000/(60*ms) or 1
 local timers=Program.Frames.Others
 local check=ext.inputCheckBizhawk
 if platform==1 and ext.inputCheckMGBA then check=ext.inputCheckMGBA end
 for i=1,count do
  previousJoypad,currentJoypad=currentJoypad,joypad.get()
  Input.prevJoypadInput=previousJoypad or {}
  if platform==1 then pendingPad=check else pendingBiz=check end
  Input.checkForInput()
  if ext.afterEachFrame then ext.afterEachFrame() end
  if Input.resumeMouse then Input.resumeMouse=false Input.allowMouse=true end
  if Input.resumeJoypad then Input.resumeJoypad=false Input.allowJoypad=true end
  deliveredWheel=wheel
  Input.updateMouse()
  activityFrames=activityFrames+1
  if activityFrames>=180 then activityFrames=0 Input.joypadUsedRecently=false end
  local pending={}
  for key,t in pairs(timers) do if not t.paused then pending[key]=t end end
  for key,t in pairs(pending) do
   if timers[key]==t then
    t:step()
    if t.finished and timers[key]==t then timers[key]=nil end
   end
  end
 end
end
function PilotResetTimers()
 Program.Frames.Others={}
 clearPending=false
 mask=0
 resetInputHistory()
 mouseX,mouseY,buttonsHeld,wheel,dual=-1,-1,0,0,false
 mouse,previousMouse=nil,nil
 deliveredWheel=0
end
PokemonData={Types={EMPTY=""}}
for name in ("normal fighting flying poison ground rock bug ghost steel fire water grass electric psychic ice dragon dark fairy unknown"):gmatch("%a+") do
 PokemonData.Types[name:upper()]=name
end
 )lua" R"lua(
local typeNames={}
for _,v in ipairs{"normal","fighting","flying","poison","ground","rock","bug","ghost","steel","fire","water","grass","electric","psychic","ice","dragon","dark","fairy","unknown"} do
 typeNames[#typeNames+1]=v
end
Party={}
local rosterSize,faintedMask,kanto=0,0,false
local active,enemy,viewed,trainer,badgeMask={},{},1,0,0
local statKeys={"hp","atk","def","spa","spd","spe"}
local shifts={0,5,10,20,25,15}
local mapId,bag,outcome=0,{},nil
)lua" R"lua(
local reference={}
function PilotReference(data)
 reference={}
 for key,row in data:gmatch("([LAMPRT]+%d+) ([^\n]+)\n") do reference[key]=row end
end
local function readRow(row)
 local nextToken=row:gmatch("([^\t]+)")
 local function read(depth)
  if depth>10 then error("Invalid reference nesting") end
  local token=nextToken()
  local tag,value=token:sub(1,1),token:sub(2)
  if tag=="n" then return tonumber(value) end
  if tag=="s" then return value end
  if tag=="b" then return value=="1" end
  if tag~="t" then error("Invalid reference field") end
  local fields={}
  for i=1,tonumber(value) do
   local k=read(depth+1)
   fields[k]=read(depth+1)
  end
  return fields
 end
 return read(0)
end
)lua" R"lua(
local meta=setmetatable
local languages={}
for i,row in ipairs{{"English","English"},{"Spanish","Espa\195\177ol"},{"German","Deutsch"},{"French","Fran\195\167ais"},{"Italian","Italiano"},{"Chinese","\228\184\173\230\150\135"},{"Japanese","\230\151\165\230\156\172\232\170\158"}} do
 local key=row[1]:upper()
 languages[key]={Key=key,DisplayName=row[2],FileName=row[1]..".lua",Ordinal=i,RequiresUTF16=i>5 or nil}
end
Resources={Languages=languages}
local function section(key,name)
 local raw=panelLanguage(key.."."..name)
 if raw then return readRow(raw) end
end
local function gameField(key,field,id)
 local name="Game."..field.."."..id
 local value=section(key,name)
 if value==nil and key~="ENGLISH" then value=section("ENGLISH",name) end
 return value
end
local function localized(key,name)
 local t=key~="ENGLISH" and section(key,name)
 if key=="ENGLISH" then return section("ENGLISH",name) end
 local en=section("ENGLISH",name)
 if t and en then return meta(t,{__index=en}) end
 return t or en
end
local defaultChinese
local function selectLanguage(lang)
 local key=type(lang)=="table" and lang.Key or lang
 if type(key)~="string" then return false end
 key=key:upper()
 if not languages[key] then return false end
 Resources.currentLanguage=languages[key]
 Resources.Data=meta({},{__index=function(t,k)
  if type(k)~="string" then return end
  local data
  if k=="Game" then
   data=meta({},{__index=function(game,field)
    if type(field)~="string" then return end
    local values=localized(key,"Game."..field)
    game[field]=values
    return values
   end})
  else data=localized(key,k) end
  t[k]=data
  return data
 end})
 return true
end
meta(Resources,{__index=function(_,key) return languages[key] or Resources.Data[key] end})
function TrackerAPI.getLanguage(key)
 if type(key)=="string" then return languages[key:upper()] end
 return Resources.currentLanguage
end
function TrackerAPI.setLanguage(lang)
 if not selectLanguage(lang) then return false end
 TrackerAPI.saveExtensionSetting("Pilot","Language",Resources.currentLanguage.Key)
 return true
end
Resources.changeLanguageSetting=TrackerAPI.setLanguage
function PilotLanguage(default)
 defaultChinese=default=="CHINESE"
 selectLanguage("ENGLISH")
 Resources.Default=meta({Language=languages.ENGLISH,Data=Resources.Data},{__index=Resources.Data})
 if not selectLanguage(TrackerAPI.getExtensionSetting("Pilot","Language")) then selectLanguage(default) end
end

)lua" R"lua(
local function lookup(kind,id)
 if math.type(id)~="integer" or id<=0 then return nil end
 local key=kind..id
 local row=reference[key]
 if not row then return nil end
 local info=readRow(row)
 local translated=reference["L"..key]
 local language=Resources.currentLanguage.Key
 if language=="CHINESE" and translated then
  local name,description=translated:match("^([^\t]+)\t?(.*)$")
  info.name=name or info.name
  if description and description~="" then info[kind=="M" and "summary" or "description"]=description end
 elseif language~="ENGLISH" and (kind=="P" or kind=="M" or kind=="A") then
  local base=kind=="P" and "Pokemon" or kind=="M" and "Move" or "Ability"
  info.name=gameField(language,base.."Names",id) or info.name
  if kind~="P" then
   local row=gameField(language,base.."Descriptions",id)
   if type(row)=="table" then
    if row.Description then info[kind=="M" and "summary" or "description"]=row.Description end
    if row.DescriptionEmerald then info.descriptionEmerald=row.DescriptionEmerald end
   end
  end
 end
 return info
end
function TrackerAPI.getPokemonInfo(id) return lookup("P",id) end
function TrackerAPI.getMoveInfo(id) return lookup("M",id) end
function TrackerAPI.getAbilityInfo(id) return lookup("A",id) end
local function mapIconPath(self)
 return "ironmon_tracker/images/maps/"..self.filename..".png"
end
function TrackerAPI.getRouteInfo(id)
 local route=lookup("R",id)
 if route and route.icon then route.icon.getIconPath=mapIconPath end
 return route
end
function TrackerAPI.getTrainerInfo(id)
 return lookup("T",id) or {class={filename="unknown"}}
end
local directory,wins="",""
function PilotDirectory(data) directory="\n"..data end
local function numbers(s)
 local values={}
 for token in s:gmatch("%d+") do values[#values+1]=tonumber(token) end
 return values
end
function TrackerAPI.hasDefeatedTrainer(id)
 if math.type(id)~="integer" or id<=0 or id>=864 then return false end
 return ((wins:byte(1+(id//8)*4) or 0)&(1<<(id%8)))~=0
end
function TrackerAPI.getTrainerGameData(id)
 id=id or TrackerAPI.getOpponentTrainerId()
 if math.type(id)~="integer" or id<=0 then return nil end
 local row=directory:match("\nT "..id.." ([^\n]+)")
 if not row then return nil end
 local profile=numbers(row:match("^[^|]+"))
 local t={trainerId=id,defeated=TrackerAPI.hasDefeatedTrainer(id),doubleBattle=profile[1]==1,
  aiFlags=profile[2],items={},party={}}
 local flags,pic,gender,class,name=directory:match("\nI "..id.." (%d+)\t(%d+)\t(%d+)\t([^\t\n]*)\t([^\n]*)")
 if flags then
  t.partyFlags,t.trainerPic,t.gender=tonumber(flags),tonumber(pic),tonumber(gender)
  t.trainerClass,t.trainerName=class,name
 end
 for i=1,4 do t.items[i]=profile[i+3] or 0 end
 for member in row:gmatch("|([^|]+)") do
  local m=numbers(member)
  t.party[#t.party+1]={pokemonID=m[1],level=m[2],heldItem=m[3],ivs=m[4],moves={m[5] or 0,m[6] or 0,m[7] or 0,m[8] or 0}}
 end
 t.partySize=#t.party
 return t
end
function TrackerAPI.getTrainersOnRoute(id)
 id=id or mapId
 local list={}
 if math.type(id)~="integer" or id<=0 then return list end
 for _,trainerId in ipairs(numbers(directory:match("\nR "..id.." ([^\n]*)") or "")) do
  list[#list+1]=TrackerAPI.getTrainerGameData(trainerId)
 end
 return list
end
function TrackerAPI.getMoveIdFromTMHMNumber(n,hm)
 if math.type(n)~="integer" or n<1 or n>(hm and 8 or 50) then return 0 end
 return tonumber(directory:match(("\n%s%02d (%%d+)"):format(hm and "HM" or "TM",n))) or 0
end
local recovery={[13]=20,[19]=-100,[20]=-100,[21]=200,[22]=50,[26]=50,[27]=60,[28]=80,[29]=100,[30]=50,[31]=200,[44]=20,[139]=10,[142]=30,[175]=-12.5}
for id=143,147 do recovery[id]=-12.5 end
local playerTile=0
function Program.getPlayerMapTile()
 if playerTile==0 then return nil end
 return {x=playerTile&511,y=(playerTile>>9)&511}
end
function Program.readFlashLevel() return playerTile==0 and 8 or (playerTile>>18)-1 end
function RouteData.canSeeDarkArea(id)
 return not directory:find("\nDARK "..(id or mapId).."\n",1,true) or Program.readFlashLevel()<=1
end
TrainerMapData={}
function TrainerMapData.getTrainerIdFromMapTile(x,y)
 if math.type(x)~="integer" or math.type(y)~="integer" then return end
 return tonumber(directory:match("\nTILE "..mapId.." "..x.." "..y.." (%d+)") or "")
end
local function readInventory(word,hp)
 local base=9+9*48
 mapId=word(base)&1023
 playerTile=word(base)>>10
 bag={PokeBalls={},HPHeals={},StatusHeals={},PPHeals={},EvoStones={},Other={},healingTotal=0,healingPercentage=0,healingValue=0}
 for id=1,376 do
  local qty=word(base+id)
  if qty>0 then
   local amount=recovery[id]
   if amount then
    bag.HPHeals[id]=qty
    if hp>0 then
     local pct=qty*(amount<0 and -amount or math.min(100,amount/hp*100))
     bag.healingTotal=bag.healingTotal+qty
     bag.healingPercentage=bag.healingPercentage+pct
     bag.healingValue=bag.healingValue+math.floor(pct*hp/100+0.5)
    end
   end
   if id<=12 then bag.PokeBalls[id]=qty
   elseif id>=14 and id<=19 or id==23 or id==32 or id==38 or id>=133 and id<=137 or id==140 or id==141 then bag.StatusHeals[id]=qty
   elseif id>=34 and id<=37 or id==138 then bag.PPHeals[id]=qty
   elseif id>=93 and id<=98 then bag.EvoStones[id]=qty
   elseif not amount then bag.Other[id]=qty end
  end
 end
end
function TrackerAPI.getBattleOutcome() return outcome end
function TrackerAPI.hasGameStarted() return mapId~=0 end
function TrackerAPI.getGymTMs(n)
 local rewards=numbers(directory:match("\nG ([^\n]*)") or "")
 if type(n)=="number" then return rewards[n] end
 return rewards
end
function TrackerAPI.getItemName(id,english)
 if math.type(id)~="integer" or id<0 then return nil end
 local localized,original=directory:match("\nN "..id.." ([^\t\n]*)\t([^\n]*)")
 if english then return original or gameField("ENGLISH","ItemNames",id) end
 if Resources.currentLanguage.Key=="CHINESE" and localized and defaultChinese then return localized end
 return gameField(Resources.currentLanguage.Key,"ItemNames",id) or localized
end
function TrackerAPI.getMapId() return mapId end
function TrackerAPI.getBagItems() return bag end
function PilotParty(bytes)
 local function word(index) return (string.unpack("<I4",bytes,1+index*4)) end
 local outcomeIndex=9+9*48+377+108
 outcome=word(outcomeIndex)
 if outcome>255 then outcome=nil end
 wins=bytes:sub(1+(9+9*48+377)*4,outcomeIndex*4)
 local left,partner,third=word(0),word(1),word(2)
 local selection=word(3)
 viewed,trainer,badgeMask=selection&255,word(4)&65535,word(7)
 local repel=Program.ActiveRepel
 repel.stepCount=(word(4)>>16)&255
 repel.duration=word(4)>>24
 repel.inUse=repel.stepCount>0 and repel.stepCount<=repel.duration and repel.duration<=250
 if not repel.inUse then repel.stepCount,repel.duration=0,100 end
 local highlighter=Input.StatHighlighter
 local selected=(selection>>8)&7
 if selected>=1 and selected<=6 then
  highlighter.statIndex=selected
  highlighter.framesSinceInput=(selection>>11)&255
  highlighter.panelWidth=selection>>19
 else
  highlighter.statIndex=selected==7 and ((selection>>11)&7) or 1
  highlighter.framesSinceInput=150
 end
 local roster=word(8)
 rosterSize,faintedMask,kanto=(roster>>8)&7,(roster>>16)&63,(roster&0x1000000)~=0
 active,enemy={},{}
 for slot,p in pairs(Party) do
  local base=9+(slot-1)*48
  local function get(i) return word(base+i) end
  p.gender=word(outcomeIndex+slot)
  p.pokemonID,p.personality,p.curHP=get(0),p.pid,p.hp
  p.trainerID,p.heldItem,p.nature=get(29)&65535,get(20),get(22)
  p.hasPokerus,p.isShiny,p.isEgg=get(21)>0,get(43)==1,(get(3)>>30)&1
  p.friendship,p.experience,p.currentExp,p.totalExp=get(30),get(31),get(45),get(46)
  p.status,p.sleep_turns,p.abilityNum,p.abilityId=get(39),get(44),get(47),get(42)
  p.types={typeNames[get(40)+1] or "",typeNames[get(41)+1] or ""}
  p.stats,p.statStages,p.moves,p.ivs,p.evs={},{hp=6,acc=get(37),eva=get(38)},{},{},{}
  for j,k in ipairs(statKeys) do
   p.stats[k]=get(3+j)
   p.ivs[k]=(get(3)>>shifts[j])&31
   p.evs[k]=get(22+j)
   if j>1 then p.statStages[k]=get(30+j) end
  end
  for j=1,4 do p.moves[j]={id=get(10+j*2),pp=get(11+j*2),level=1} end
 end
 if Party[7] then
  active={Party[left],Party[7],Party[partner],Party[8],Party[third],Party[9]}
  enemy[word(5)]=Party[7]
  if Party[8] then enemy[word(6)]=Party[8] end
  if Party[9] then enemy[3]=Party[9] end
 end
 local lead=active[1] or Party[1]
 readInventory(word,lead and lead.stats.hp or 0)
end
function TrackerAPI.getPlayerPokemon(n)
 if not n then return active[1] or Party[1] end
 if type(n)=="number" and n>=1 and n<=6 then return Party[n] end
end
function TrackerAPI.getEnemyPokemon(n)
 if not n then return active[2] end
 return enemy[n]
end
function TrackerAPI.getActiveBattlePokemon() return {table.unpack(active,1,6)} end
function TrackerAPI.getBadgeList()
 local result={}
 for n=1,8 do result[n]=badgeMask~=0xffffffff and (badgeMask & (1<<(n-1)))~=0 end
 return result
end
function TrackerAPI.inActiveBattle() return Party[7]~=nil end
function TrackerAPI.getOpponentTrainerId() return Party[7] and trainer or 0 end
function TrackerAPI.getAbilityIdOfPokemon(p) return p and p.abilityId or 0 end
function TrackerAPI.getPokemonTypes(own,left)
 local p
 if Party[7] then p=active[(own==false and 2 or 1)+(left==false and 2 or 0)]
 else p=Party[viewed] end
 return p and p.types or {"",""}
end
function TrackerAPI.isShiny(n,foe)
 local p=(foe and TrackerAPI.getEnemyPokemon or TrackerAPI.getPlayerPokemon)(n)
 return p and p.isShiny or false
end
function TrackerAPI.hasPokerus(n,foe)
 local p=(foe and TrackerAPI.getEnemyPokemon or TrackerAPI.getPlayerPokemon)(n)
 return p and p.hasPokerus or false
end
MiscData={StatusType={None=0,Sleep=1,Poison=2,Burn=3,Freeze=4,Paralyze=5,Toxic=6,Confusion=30,Faint=50,All=100},
 StatusCodeMap={[0]="","SLP","PSN","BRN","FRZ","PAR","PSN",[50]="FNT"}}
Program.ActiveRepel={inUse=false,stepCount=0,duration=100}
function Program.ActiveRepel:shouldDisplay()
 return self.inUse and TrackerAPI.getOption("Display repel usage")~=false and
  not TrackerAPI.inActiveBattle() and not Program.inStartMenu and Program.currentScreen==TrackerScreen
end
function Program.ActiveRepel:draw()
 if self:shouldDisplay() then Drawing.drawRepelUsage() end
end
function Drawing.drawRepelUsage(x,y)
 local r=Program.ActiveRepel
 if not r.inUse or r.duration<=0 then return end
 x,y=x or (Constants.SCREEN.WIDTH+198),y or 4
 local ratio=math.min(1,r.stepCount/r.duration)
 local h=math.floor(21*ratio+0.5)
 local key=ratio<=0.25 and "Negative text" or ratio<=0.5 and "Intermediate text" or "Positive text"
 Drawing.drawImage(Drawing.getImagePath("Repel"),x,y)
 gui.drawRectangle(x+18,y+1,4,21,0xff000000,ink("Upper box background"))
 if h>0 then gui.drawRectangle(x+18,y+22-h,4,h,0,ink(key)) end
end
FileManager={slash="/",Folders={TrackerCode="ironmon_tracker",Images="images",Trainers="trainers",
 TrainersPortraits="trainerPortraits",Badges="badges",Icons="icons",AnimatedPokemon="pokemonAnimated",Custom="extensions"},
 Files={Other={REPEL="repelUsage.png",ANIMATED_POKEMON="AnimatedPokemon.gif"}},Extensions={ANIMATED_POKEMON=".gif"}}
function FileManager.buildImagePath(folder,name,ext)
 return "ironmon_tracker/images/"..tostring(folder).."/"..tostring(name)..(ext or "")
end
function FileManager.buildSpritePath(state,name,ext)
 return FileManager.buildImagePath(Options.getIconSet().folder.."/"..tostring(state),name,ext)
end
local function defaultImagePath(kind,value)
 if kind=="PokemonIcon" and math.type(value)=="integer" then value=tostring(value) end
 if kind=="AnimatedPokemon" and type(value)=="string" and not value:find("[/\\:]") and value~="" then return animatedFolder().."/"..value..".gif" end
 if kind=="Repel" then return "ironmon_tracker/images/icons/repel.png" end
 if type(value)~="string" or value=="" then return end
 if kind=="PokemonIcon" then
  if not value:match("^%d+$") or tonumber(value)<1 or tonumber(value)>411 then return end
  local style=Options.getIconSet()
  return "ironmon_tracker/images/"..style.folder.."/"..value..style.extension
 end
 if kind=="PokemonType" then
  local name=value:lower()
  local base=name:gsub("_empty$","")
  if not PokemonData.Types[base:upper()] or base=="empty" then return end
  if base~=name and (base=="fairy" or base=="unknown") then return end
  return "ironmon_tracker/images/types/"..name..".png"
 elseif kind=="PokemonStatus" then
  for _,code in pairs(MiscData.StatusCodeMap) do
   if code==value:upper() then return "ironmon_tracker/images/status/"..code..".png" end
  end
 end
end
Drawing.ImagePaths={}
for _,kind in ipairs{"PokemonIcon","PokemonType","PokemonStatus","AnimatedPokemon","Repel"} do
 Drawing.ImagePaths[kind]={getDefaultPath=function(_,value)return defaultImagePath(kind,value) end}
end
function Drawing.getImagePath(kind,value)
 local path=Drawing.ImagePaths[kind]
 if not path then return end
 if type(path.getOverridePath)=="function" and
    (path.shouldUseOverride==nil or type(path.shouldUseOverride)=="function" and path:shouldUseOverride(value)) then
  local override=path:getOverridePath(value)
  if type(override)=="string" and override~="" then return override end
 end
 if type(path.getDefaultPath)=="function" then return path:getDefaultPath(value) end
end
function Drawing.drawTypeIcon(name,x,y)
 Drawing.drawImage(Drawing.getImagePath("PokemonType",name),x,y,30,12)
end
function Drawing.drawStatusIcon(status,x,y)
 Drawing.drawImage(Drawing.getImagePath("PokemonStatus",status),x,y,16,8)
end
function Drawing.drawBackgroundAndMargins(x,y,w,h,c)
 gui.drawRectangle(x or 240,y or 0,w or 390,h or 160,0,ink(c or "Main background"))
end
function gui.drawRectangle(x,y,w,h,border,fill) emit(1,x,y,w,h,border,fill) end
function gui.drawLine(x,y,r,b,color) emit(2,x,y,r-240,b,color or 0xffffffff) end
function gui.drawPixel(x,y,color) emit(1,x,y,1,1,0,color) end
local fontStyles={regular=0,bold=1,italic=2,underline=4,strikethrough=8,strikeout=8}
function gui.drawText(x,y,text,fg,bg,size,family,style,horizontal,vertical)
 local flags=fontStyles[string.lower(tostring(style))] or 0
 flags=flags+(horizontal=="center" and 16 or horizontal=="right" and 32 or 0)
 flags=flags+(vertical=="middle" and 64 or vertical=="bottom" and 128 or 0)
 emit(3,x,y,size or Constants.Font.SIZE,flags,fg or 0xffffffff,bg,tostring(text),family)
end
function Drawing.drawText(x,y,text,color,shadow,size,family,style)
 if text==nil or text=="" then return end
 family=family or Constants.Font.FAMILY
 if shadow and Theme.DRAW_TEXT_SHADOWS and size==nil then gui.drawText(x+1,y+1,text,ink(shadow),nil,size,family,style) end
 gui.drawText(x,y,text,ink(color),nil,size,family,style)
end
)lua" R"lua(
function Drawing.drawTransparentTextbox(x,y,text,color,bg,shadow)
 if text==nil or text=="" then return end
 local base=ink(bg or "Upper box background")
 -- Let the host measure the actual glyphs, including double-width text.
 gui.drawText(x,y,text,0,math.max(0,base-0x40000000),Constants.Font.SIZE,Constants.Font.FAMILY)
 Drawing.drawText(x,y,text,color,shadow or 0x80000000)
end
function Drawing.drawTrackerThemePreview(x,y,colors,bars)
 local function c(k) return ink(colors and colors[k] or k) end
 local function box(dx,dy,w,h,edge,fill)
  gui.drawRectangle(x+dx,y+dy,w,h,c(edge),fill and c(fill) or 0)
 end
 local function line(dx,dy,w,k)
  gui.drawLine(x+dx,y+dy,x+dx+w-1,y+dy,c(k))
 end
 box(-2,-2,54,54,"Main background","Main background")
 box(0,0,50,23,"Upper box border","Upper box background")
 box(0,0,36,23,"Upper box border")
 box(0,17,36,6,"Upper box border")
 box(0,28,50,22,"Lower box border","Lower box background")
 box(0,46,50,4,"Lower box border")
 for i=0,6 do
  local k=i==1 and "Positive text" or i==4 and "Negative text" or "Default text"
  line(37,2+i*3,5,k) line(45,2+i*3,3,k)
 end
 for i,w in ipairs{21,11,11,16,21} do
  line(10,2+(i-1)*3,w,i>3 and "Intermediate text" or "Default text")
 end
 line(2,19,14,"Default text")
 line(1,25,47,"Header text")
 for i=0,3 do
  local dy=30+4*i
  if bars then gui.drawRectangle(x+2,y+dy-1,2,3,0,c("Intermediate text")) end
  line(5,dy,16,"Lower box text")
  for j=0,2 do line(27+j*8,dy,5,"Lower box text") end
 end
 for i=0,7 do line(2+i*6,48,3,"Lower box text") end
end
function Drawing.drawHeader(x,y,text,color,shadow,size,...) Drawing.drawText(x,y,text,color,shadow,size or Constants.Font.HEADERSIZE,...) end
function Drawing.drawNumber(x,y,n,spacing,...)
 if Options["Right justified numbers"] then Drawing.drawRightJustifiedNumber(x,y,n,spacing,...)
 else Drawing.drawText(x,y,n,...) end
end
function Drawing.drawRightJustifiedNumber(x,y,n,spacing,...)
 local dx=n==Constants.BLANKLINE and 8 or ((spacing or 3)-#tostring(n))*5
 Drawing.drawText(x+dx,y,n,...)
end
function Drawing.drawUnderline(b,color)
 if not b or not b.box then return end
 local x,y,w,h=table.unpack(b.box)
 gui.drawLine(x+2,y+h-1,x+w-1,y+h-1,ink(color or b.textColor))
end
function Drawing.drawChevron(x,y,w,h,t,dir,color)
 w,h,t=w or 4,h or 3,t or 1
 local vertical=dir=="up" or dir=="down"
 local sign=(dir=="up" or dir=="left") and -1 or 1
 local depth=vertical and h or w
 for i=0,t-1 do
  local edge=(sign<0 and depth+t+1 or t+2)+sign*i
  local tip=edge+sign*depth
  if vertical then
   gui.drawLine(x,y+edge,x+w/2,y+tip,ink(color))
   gui.drawLine(x+w/2,y+tip,x+w,y+edge,ink(color))
  else
   gui.drawLine(x+edge,y,x+tip,y+h/2,ink(color))
   gui.drawLine(x+tip,y+h/2,x+edge,y+h,ink(color))
  end
 end
end
function Drawing.drawChevronsVerticalIntensity(x,y,v,max,w,h,t,spacing)
 for i=0,math.min(max,math.abs(v))-1 do
  local color=math.abs(v)>max+i and (v>0 and "Positive text" or "Negative text") or "Default text"
  Drawing.drawChevron(x,y-i*spacing,w,h,t,v>0 and "up" or "down",color)
 end
end
function Drawing.drawMoveEffectiveness(x,y,v)
 if v==2 or v==4 then
  Drawing.drawChevron(x,y+4,4,2,1,"up","Positive text")
  if v==4 then Drawing.drawChevron(x,y+2,4,2,1,"up","Positive text") end
 elseif v==0.5 or v==0.25 then
  Drawing.drawChevron(x,y,4,2,1,"down","Negative text")
  if v==0.25 then Drawing.drawChevron(x,y+2,4,2,1,"down","Negative text") end
 end
end
function Drawing.drawLShape(x,y,r,color,t,n)
 local right,bottom=r==1 or r==2,r>=2
 gui.drawRectangle(right and x-n+1 or x,bottom and y-t+1 or y,n,t,0,ink(color))
 gui.drawRectangle(right and x-t+1 or x,bottom and y-n+1 or y,t,n,0,ink(color))
end
function Drawing.drawSelectionIndicators(x,y,w,h,c,t,n,p)
 p=p+t-1
 for r=0,3 do
  Drawing.drawLShape((r==1 or r==2) and x+w+p or x-p,r>=2 and y+h+p or y-p,r,c,t,n)
 end
end
function Drawing.drawImageAsPixels(m,x,y,colors,shadow)
 if not m then return end
 colors=colors or (m.getColors and m:getColors()) or m.iconColors or ink()
 if type(colors)~="table" then colors={colors} end
 for row,line in ipairs(m) do
  local col=1
  while col<=#line do
   local start=col
   repeat col=col+1 until col>#line or line[col]~=line[start]
   local c=colors[line[start]]
   if c then
    if shadow and Theme.DRAW_TEXT_SHADOWS then gui.drawRectangle(x+start,y+row,col-start,1,0,ink(shadow)) end
    gui.drawRectangle(x+start-1,y+row-1,col-start,1,0,ink(c))
   end
  end
 end
end
function Drawing.drawPercentageBar(x,y,w,h,p,c,rtl)
 c=c or {}
 local fill=math.max(0,math.min(w,math.floor(w*p+.5)))
 local border=ink(c[2] or 'Upper box border')
 gui.drawLine(x+1,y,x+w-1,y,border)
 gui.drawLine(x+1,y+h,x+w-1,y+h,border)
 gui.drawLine(x,y+1,x,y+h-1,border)
 gui.drawLine(x+w,y+1,x+w,y+h-1,border)
 if fill>0 then gui.drawRectangle(x+(rtl and w-fill or 0),y,fill,h,0,ink(c[1])) end
end
SpriteData={Types={Idle="idle",Walk="walk",Sleep="sleep",Faint="faint"},DefaultType="idle",DefaultIconSetIndex=6}
local spriteMode={idle=1,walk=2,sleep=3,faint=4,None=5}
function Drawing.drawPokemonIcon(id,x,y,w,h,kind)
 if type(id)~="number" or id<=0 then return end
 local mode=spriteMode[kind] or 0
 if mode==2 then mode=mode+8*(Input.getSpriteFacingDirection(kind)-1) end
 local style=Options.getIconSet()
 if not style.isAnimated or kind=="None" then
  local path=Drawing.getImagePath("PokemonIcon",tostring(id))
  if path~=defaultImagePath("PokemonIcon",id) then
   Drawing.drawImage(path,x+(style.xOffset or 0),y+(style.yOffset or 0),w or 32,h or 32)
   return
  end
 end
 emit(4,x+(style.xOffset or 0),y+(style.yOffset or 0),w or 32,h or 32,id,mode)
end
function Drawing.drawSpriteIcon(x,y,id,kind)
 Drawing.drawPokemonIcon(id,x,y,32,32,kind)
end
TrackerScreen.PokeBalls={
 ColorList={0xff000000,0xfff04037,0xffffffff},
 ColorListFainted={0xff000000,0x22f04037,0x44ffffff},
 ColorListMasterBall={0xff000000,0xffa040b8,0xffffffff,0xfff86088,0xffcb5c95}
}
function Drawing.drawTrainerTeamPokeballs(x,y,shadow)
 local id=TrackerAPI.getOpponentTrainerId()
 local master=kanto and id>=348 and id<=350
 local image=master and Constants.PixelImages.MASTERBALL_SMALL or Constants.PixelImages.POKEBALL_SMALL
 local colors=TrackerScreen.PokeBalls
 local started=false
 for i=6,1,-1 do
  local mon=TrackerAPI.getEnemyPokemon(i)
  local known=id>0 and i<=rosterSize
  if known or (rosterSize==0 and mon and mon.pokemonID>0) then
   local fainted=(known and (faintedMask & (1<<(i-1)))~=0) or (not known and mon.curHP==0)
   local palette=fainted and colors.ColorListFainted or master and colors.ColorListMasterBall or colors.ColorList
   Drawing.drawImageAsPixels(image,x,y,palette,shadow)
   started=true
  end
  if started then x=x+9 end
 end
end
function Drawing.createUIElementBackButton(fn,color)
 local x,y=Constants.SCREEN.WIDTH+Constants.SCREEN.MARGIN+124,Constants.SCREEN.MARGIN+137
 return {type=Constants.ButtonTypes.PIXELIMAGE,image=Constants.PixelImages.BACK_ARROW,
  textColor=color,box={x,y,12,12},clickableArea={x-2,y,16,12},onClick=fn}
end
function gui.drawEllipse(x,y,w,h,border,fill) emit(8,x,y,w,h,border,fill) end
Constants.STAT_STATES={[0]={text=" ",textColor="Default text"},{text="+",textColor="Positive text"},
 {text="--",textColor="Negative text"},{text="=",textColor="Default text"}}
local buttons={}
function PilotClearButtons()
 buttons={}
 if clearPending then clearPending=false gui.clearImageCache() end
end
Input={MOUSE_SCROLL_THRESHOLD=100,prevJoypadInput={},NO_KEY_MAPPING="NOTBOUND",
 OrderedControllerInputs={"A","B","Select","Start","Right","Left","Up","Down","R","L"}}
function Input.checkJoypadInput()
 local callback=pendingPad
 pendingPad=nil
 if not Input.allowJoypad then return end
 if callback then callback() end
 if mask&1023~=0 then Input.joypadUsedRecently=true end
end
function Input.checkForInput()
 local callback=pendingBiz
 pendingBiz=nil
 Input.checkJoypadInput()
 if callback then callback() end
end
function Input.initialize()
 Input.joypadUsedRecently=false
 Input.allowMouse,Input.allowJoypad=true,true
 Input.resumeMouse,Input.resumeJoypad=false,false
end
Input.initialize()
function Input.infoShortcutPressed()
 -- The host checks the live page, since native overlays may close without a Lua screen change.
 if not screenIds[Program.currentScreen] or Input.StatHighlighter:isActive() then return false end
 return panelScreen(111) or false
end
function Input.checkMouseWheel(delta)
 local screen=Program.currentScreen
 if not screen then return false end
 if type(screen.checkWheelInput)=="function" then
  screen.checkWheelInput(delta)
  return true
 end
 local pager=screen.Pager
 if type(pager)~="table" then return false end
 if delta<=-Input.MOUSE_SCROLL_THRESHOLD and type(pager.nextPage)=="function" then
  pager:nextPage()
 elseif delta>Input.MOUSE_SCROLL_THRESHOLD and type(pager.prevPage)=="function" then
  pager:prevPage()
 else return false end
 return true
end
Input.StatHighlighter={statIndex=1,framesSinceInput=150,framesHighlightMax=150,framesToHighlight=30}
function Input.StatHighlighter:getSelectedStat()
 self.statIndex=math.max(1,math.min(6,self.statIndex))
 return ({"hp","atk","def","spa","spd","spe"})[self.statIndex]
end
function Input.StatHighlighter:isActive() return viewed>=7 and self.framesSinceInput<self.framesHighlightMax end
function Input.StatHighlighter:cycleToNextStat()
 if viewed<7 then return end
 local i=self:isActive() and self.statIndex%6+1 or self.statIndex
 if panelScreen(nil,nil,i) then self.statIndex,self.framesSinceInput=i,0 end
end
function Input.StatHighlighter:markSelectedStat()
 if self:isActive() and panelScreen(nil,nil,self.statIndex,true) then self.framesSinceInput=0 end
end
function Input.StatHighlighter:resetSelectedStat()
 self.statIndex,self.framesSinceInput=1,self.framesHighlightMax
 panelScreen(nil,nil,0)
end
function Input.StatHighlighter:incrementHighlightedFrames()
 if self:isActive() then self.framesSinceInput=self.framesSinceInput+1/(Program.clientFpsMultiplier>0 and Program.clientFpsMultiplier or 1) end
end
function Input.StatHighlighter:shouldDisplay()
 return self:isActive() and self.framesSinceInput%(self.framesToHighlight*2)<self.framesToHighlight
end
function Drawing.initialize() Drawing.allowCachedImages=true end
function Drawing.clearGUI()
 gui.drawRectangle(Constants.SCREEN.WIDTH,0,Constants.SCREEN.WIDTH+Constants.SCREEN.RIGHT_GAP,Constants.SCREEN.HEIGHT,0xff000000,0xff000000)
end
function Drawing.drawInputOverlay()
 local h=Input.StatHighlighter
 if not h:shouldDisplay() then return end
 local button=TrackerScreen.Buttons and TrackerScreen.Buttons[h:getSelectedStat()]
 local box=button and button.box
 local x,y,w,height=Constants.SCREEN.WIDTH+(h.panelWidth or Constants.SCREEN.RIGHT_GAP)-121,36+14*(h.statIndex-1),38,14
 if box then x,y,w,height=table.unpack(box) end
 gui.drawRectangle(x,y,w,height,Theme.COLORS["Intermediate text"])
end
Constants.SCREEN.UP_GAP=0
function Input.updateMouse()
 previousMouse,mouse=mouse,input.getmouse()
 Input.prevMouseInput=previousMouse or mouse
end
Input.updateMouse()
function Input.getMouse() return mouse or input.getmouse() end
function Input.getMousePosition() return {x=mouseX,y=mouseY} end
function Input.getScrollWheelChange()
 return wheel-deliveredWheel
end
function PilotMouse(x,y,held,delta,nds)
 mouseX,mouseY,buttonsHeld,wheel,dual=x,y,held,wheel+delta,nds
 Input.updateMouse()
 if not Input.allowMouse then return "" end
 if delta~=0 and Input.checkMouseWheel(delta) then return "hover" end
 for _,b in ipairs(buttons) do
  if (not b.isVisible or b:isVisible()) and Input.isMouseInArea(x,y,table.unpack(b.clickableArea or b.box)) then
   return "hover"
  end
 end
 return ""
end
Input.getJoypadInputFormatted=joypad.get
function SpriteData.screenCanControlWalking(screen)
 return screen==TrackerScreen and Party[1]~=nil and TrackerAPI.getOption("Allow sprites to walk")~=false
end
function Input.getSpriteFacingDirection(kind)
 if kind~=SpriteData.Types.Walk or not SpriteData.screenCanControlWalking(Program.currentScreen) then return 1 end
 local pad=Input.getJoypadInputFormatted()
 if pad.Right and pad.Down then return 2 end
 if pad.Right and pad.Up then return 4 end
 if pad.Left and pad.Up then return 6 end
 if pad.Left and pad.Down then return 8 end
 if pad.Down then return 1 end
 if pad.Right then return 3 end
 if pad.Up then return 5 end
 return pad.Left and 7 or 1
end
function Input.getClickedScreenTile(x,y)
 if Input.isMouseInArea(x,y,0,0,Constants.SCREEN.WIDTH,Constants.SCREEN.HEIGHT) then
  return {x=x//16,y=(8+y)//16}
 end
end
function Input.checkAnyTrainersClicked(x,y)
 if TrackerAPI.inActiveBattle() or mapId==0 or x>=240 or y>=160 then return false end
 local pos,tile=Program.getPlayerMapTile(),Input.getClickedScreenTile(x,y)
 if not pos or not tile then return false end
 local dx,dy=tile.x-7,tile.y-5
 local id=TrainerMapData.getTrainerIdFromMapTile(pos.x+dx,pos.y+dy)
 if id and (RouteData.canSeeDarkArea() or math.max(math.abs(dx),math.abs(dy))<=1) and TrackerAPI.getTrainerGameData(id) then
  if not panelScreen((5<<20)|id) then return false end
  if Program.currentScreen~=TrainerInfoScreen then TrainerInfoScreen.previousScreen=Program.currentScreen end
  Program.currentScreen=TrainerInfoScreen
  return true
 end
 if Program.currentScreen==TrainerInfoScreen then TrackerAPI.changeScreen(TrainerInfoScreen.previousScreen or TrackerScreen) end
 return false
end
function Input.updateJoypad()
 -- PilotAdvance owns the frame boundary, including replayed input samples.
 if not currentJoypad then currentJoypad=joypad.get() end
end
function Input.getPreviousJoypad() return previousJoypad end
function Input.getJoypad() return currentJoypad end
function Input.isMouseInArea(mx,my,x,y,w,h)
 return mx>=x and mx<=x+w and my>=y and my<=y+h
end
)lua" R"lua(
Tracker={}
function Tracker.getViewedPokemon() return Party[viewed] end
function Input.checkAnyMovesClicked(x,y)
 local p=Tracker.getViewedPokemon()
 if not p or not p.moves then return false end
 local b=currentButton
 local slot
 if b and (x==b.mouseX and y==b.mouseY or x==b.x and y==b.y) then
  -- The native panel has taller rows, and may be scaled or docked.
  if b.page~="Home" or b.id<10 or b.id>13 then return false end
  slot=b.id-9
 else
  for i=1,4 do
   if Input.isMouseInArea(x,y,Constants.SCREEN.WIDTH+7,95+10*(i-1),75,10) then slot=i break end
  end
 end
 local move=slot and p.moves[slot]
 return move~=nil and move.id>0 and InfoScreen.changeScreenView(InfoScreen.Screens.MOVE_INFO,move.id) or false
end
function PilotEndClick() currentButton=nil end
function Drawing.drawButton(b,shadow)
 if not b or not b.box or (b.isVisible and not b:isVisible()) then return end
 if b.onClick and #buttons<128 then buttons[#buttons+1]=b end
 local x,y,w,h=table.unpack(b.box)
 local c=b.boxColors or {"Upper box border","Upper box background"}
 local t=Constants.ButtonTypes
 if b.type==t.FULL_BORDER or b.type==t.CHECKBOX or b.type==t.ICON_BORDER or b.type==t.STAT_STAGE then
  if shadow and not b.noShadowBorder then gui.drawRectangle(x+1,y+1,w,h,ink(shadow),ink(c[2])) end
  gui.drawRectangle(x,y,w,h,ink(c[1]),ink(c[2]))
 end
 local text=b.text or ""
 if type(b.getText)=="function" then text=b:getText() or "" end
 local color=ink(b.textColor)
 local icons={}
 for i,k in ipairs(b.iconColors or {}) do
  icons[i]=type(k)=="number" and k or Theme.COLORS[k] or color
 end
 if #icons==0 then icons[1]=color end
 if b.type==t.POKEMON_ICON and b.getIconId then
  local id,kind=b:getIconId()
  Drawing.drawPokemonIcon(id,x,y,w,h,kind)
 elseif b.type==t.CHECKBOX then
  Drawing.drawText(x+w+1,y-2,text,b.disabled and "Negative text" or color,shadow)
  if b.toggleState then
   local mark=ink(b.disabled and "Negative text" or b.toggleColor or "Positive text")
   gui.drawLine(x+1,y+1,x+w-1,y+h-1,mark)
   gui.drawLine(x+1,y+h-1,x+w-1,y+1,mark)
  end
 elseif b.type==t.COLORPICKER then
  if b.themeColor then
   local value=ink(b.themeColor)
   gui.drawEllipse(x-1,y,w,h,0xff000000,value)
   Drawing.drawText(x+w+1,y-2,string.format("%06X",value & 0xffffff),color,shadow)
   Drawing.drawText(x+w+37,y-2,text,color,shadow)
  end
 elseif b.type==t.IMAGE then Drawing.drawImage(b.image,x,y)
 elseif b.type==t.PIXELIMAGE then
  Drawing.drawImageAsPixels(b.image,x,y,icons,shadow)
  Drawing.drawText(x+w+1,y,text,color,shadow)
 elseif b.type==t.STAT_STAGE then
  Drawing.drawText(x,y-((text=="--" or text=="=") and 2 or 1),text,color,shadow)
 elseif b.type==t.CIRCLE then
  if shadow then gui.drawEllipse(x+1,y+1,w,h,ink(shadow),ink(c[2])) end
  gui.drawEllipse(x,y,w,h,ink(c[1]),ink(c[2]))
  local shift=(w<10 or y<10) and 1 or 0
  Drawing.drawText(x+1-shift,y-shift,text,color,shadow)
 elseif b.type==t.ICON_BORDER then
  Drawing.drawText(x+17,y+math.max(0,(h-Constants.SCREEN.LINESPACING)//2),text,color,shadow)
  if b.image and b.image[1] then
   Drawing.drawImageAsPixels(b.image,x+1+math.max(0,(16-#b.image[1])//2),y+1+math.max(0,(16-#b.image)//2),icons,shadow)
  end
 elseif b.type==t.CHEVRON and not b.draw then Drawing.drawChevron(x,y,w,h,1,b.direction or "right",color)
 else Drawing.drawText(x+1,y,text,color,shadow) end
 if b.draw then b:draw(shadow) end
end
function PilotScreenEvent(ext,event)
 local screen=Program.currentScreen
 if event=="@leaveScreen" then
  buttons={}
  if not screenIds[screen] then Program.currentScreen=TrackerScreen end
 elseif event=="@padNext" or event=="@padPrev" or event=="@padBack" then
  if not Input.allowJoypad then return end
  if event=="@padBack" then return PilotScreenEvent(ext,"@screenBack") end
  local pager=screen.Pager
  local fn=pager and pager[event=="@padNext" and "nextPage" or "prevPage"]
  if type(fn)=="function" then fn(pager) end
 elseif event=="@screenBack" then
  local back=screen.Buttons and (screen.Buttons.Back or screen.Buttons.BackTop)
  if back and type(back.onClick)=="function" then back:onClick()
  else TrackerAPI.changeScreen(TrackerScreen) end
 else
  PilotClearButtons()
  if type(screen.drawScreen)~="function" then return end
  screen.drawScreen()
  if type(ext.afterRedraw)=="function" then ext.afterRedraw() end
  if type(screen.drawAnimations)=="function" then screen.drawAnimations() end
 end
end
local function dispatchButtons(ext,x,y,items,iterator)
 local queue={}
 for _,b in iterator(items) do
  if not b.isVisible or b:isVisible() then
   local area=b.clickableArea or b.box
   if area and b.onClick and Input.isMouseInArea(x,y,table.unpack(area)) then
    queue[#queue+1]=b
   end
  end
 end
 for _,b in ipairs(queue) do
  if ext.onButtonClicked then ext.onButtonClicked(b) end
  b:onClick()
 end
 return #queue>0 and "clicked" or ""
end
function Input.checkButtonsClicked(x,y,items)
 dispatchButtons(PilotExtension,x,y,items,pairs)
end
function Input.checkMouseInput(x,y)
 local screen=Program.currentScreen
 if screen and type(screen.checkInput)=="function" then
  screen.checkInput(x,y)
  return true
 end
 return dispatchButtons(PilotExtension,x,y,buttons,ipairs)=="clicked"
end
function PilotPointer(ext,x,y)
 return Input.allowMouse and Input.checkMouseInput(x,y) and "clicked" or ""
end
)lua";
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
        lua_pushvalue(L,1);lua_setglobal(L,"PilotExtension");
    }
    const auto event=static_cast<const char*>(lua_touserdata(L,2));
    if(!strncmp(event,"@extensionKey:",14)){
        lua_getglobal(L,"CustomCode");
        lua_getfield(L,-1,"ExtensionLibrary");
        lua_newtable(L);
        lua_pushvalue(L,1);lua_setfield(L,-2,"selfObject");
        lua_pushboolean(L,true);lua_setfield(L,-2,"isEnabled");
        lua_setfield(L,-2,event+14);
        lua_pushvalue(L,1);lua_pushnil(L);
        return 2;
    }
    bool reference=!strncmp(event,"@reference:",11);
    if(reference||!strncmp(event,"@catalog:",9)){
        lua_getglobal(L,reference?"PilotReference":"PilotDirectory");
        lua_pushstring(L,event+(reference?11:9));
        lua_call(L,1,0);
        lua_pushvalue(L,1);lua_pushnil(L);
        return 2;
    }
    if(!strcmp(event,"@theme14")){
        auto colors=static_cast<const int*>(lua_touserdata(L,3));
        lua_getglobal(L,"PilotPalette");
        for(int i=0;i<14;i++)lua_pushinteger(L,uint32_t(colors[i]));
        lua_call(L,14,0);
        lua_pushvalue(L,1);lua_pushnil(L);
        return 2;
    }
    int mouseX=0,mouseY=0,held=0,wheel=0,dual=0;
    if(sscanf(event,"@mouse:%d:%d:%d:%d:%d",&mouseX,&mouseY,&held,&wheel,&dual)==5){
        lua_pushvalue(L,1);
        lua_getglobal(L,"PilotMouse");
        for(int value:{mouseX,mouseY,held,wheel})lua_pushinteger(L,value);
        lua_pushboolean(L,dual);
        lua_call(L,5,1);
        return 2;
    }
    if(sscanf(event,"@pointer:%d:%d",&mouseX,&mouseY)==2){
        lua_pushvalue(L,1);
        lua_getglobal(L,"PilotPointer");
        lua_pushvalue(L,1);
        lua_pushinteger(L,mouseX);
        lua_pushinteger(L,mouseY);
        lua_call(L,3,1);
        return 2;
    }
    if(!strcmp(event,"@drawScreen")||!strcmp(event,"@leaveScreen")||!strcmp(event,"@screenBack")||
       !strcmp(event,"@padPrev")||!strcmp(event,"@padNext")||!strcmp(event,"@padBack")){
        lua_pushvalue(L,1);
        lua_getglobal(L,"PilotScreenEvent");
        lua_pushvalue(L,1);
        lua_pushstring(L,event);
        lua_call(L,2,0);
        lua_pushnil(L);
        return 2;
    }
    if(!strcmp(event,"afterRedraw")){
        lua_getglobal(L,"PilotClearButtons");
        lua_call(L,0,0);
    }
    if(!strncmp(event,"@release:",9)){
        lua_pushvalue(L,1);
        lua_getglobal(L,"PilotCheckRelease");
        lua_pushstring(L,event+9);
        if(lua_pcall(L,1,1,0)!=LUA_OK){
            lua_pop(L,1);
            lua_pushliteral(L,"invalid");
        }
        return 2;
    }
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
    lua_getglobal(L,"PilotParty");
    lua_pushlstring(L,reinterpret_cast<const char*>(data+45),(9+9*48+377+108+1+9)*sizeof(int));
    lua_call(L,1,0);
    int elapsed=0,ms=0,keysHeld=0;
    int platform=0;
    if(sscanf(event,"frames:%d:%d:%d:%d",&elapsed,&ms,&keysHeld,&platform)>=3){
        lua_getglobal(L,"PilotAdvance");
        lua_pushinteger(L,elapsed);
        lua_pushinteger(L,ms);
        lua_pushinteger(L,keysHeld);
        lua_pushvalue(L,1);
        lua_pushinteger(L,platform);
        lua_call(L,5,0);
    }
    int id=0,x=0,y=0,left=0,top=0,w=1,h=1,type=2,icon=0,selected=0,mx=0,my=0;
    char page[32]={};
    int fields=sscanf(event,"onButtonClicked:%d:%d:%d:%d:%d:%d:%d:%d:%d:%d:%d:%d:%31[^:]",
                      &id,&x,&y,&left,&top,&w,&h,&type,&icon,&selected,&mx,&my,page);
    bool click=fields==3||fields==13;
    if(fields==3){left=mx=x;top=my=y;}
    lua_getfield(L,1,click?"onButtonClicked":event);
    if(lua_isfunction(L,-1)){
        if(click){
            lua_getglobal(L,"PilotButton");
            for(int value:{id,x,y,left,top,w,h,type,icon,selected,mx,my})lua_pushinteger(L,value);
            lua_pushstring(L,page);
            const char* label=event;
            for(int i=0;i<14&&label;i++){
                label=std::strchr(label,':');
                if(label)++label;
            }
            lua_pushstring(L,label?label:"");
            lua_call(L,14,1);
        }
        lua_call(L,click?1:0,0);
        if(click){lua_getglobal(L,"PilotEndClick");lua_call(L,0,0);}
    }else lua_pop(L,1);
    lua_pushvalue(L,1);
    if(!strcmp(event,"unload")){
        lua_getglobal(L,"PilotResetTimers");
        lua_call(L,0,0);
    }
    lua_getfield(L,1,"status");
    return 2;
}
// Copy only plain data between isolated states. The caller owns both Lua
// stacks, and restores them even if the recipient runs out of memory.
int callDependency(lua_State* L);
int invokeCallback(lua_State*);
struct ExportPath{lua_Integer serial;int keys[5];int argument;};
struct CallbackToken { lua_Integer owner; int index; };
ExtensionState* extensionById(lua_Integer id){
    auto ext=openExtensions;
    while(ext&&ext->serial!=id)ext=ext->next;
    return ext;
}
int releaseCallback(lua_State* L){
    auto token=static_cast<CallbackToken*>(lua_touserdata(L,1));
    auto owner=extensionById(token->owner);
    if(owner)owner->callbackSlots[token->index]=2;
    return 0;
}
// The destination owns only a serial and slot. Keep the argument (including
// the receiver for nested methods) in a preallocated table in the source VM.
void retainCallback(lua_State* src,lua_State* dst,int argument){
    void* context=nullptr;
    lua_getallocf(src,&context);
    auto owner=static_cast<ExtensionState*>(context);
    int i=0;
    while(i<callbackCapacity&&owner->callbackSlots[i]==1)++i;
    if(i==callbackCapacity){
        // A provider may replace its handler every frame. Reclaim discarded
        // proxies before refusing a new one, without invalidating live handles.
        lua_gc(dst,LUA_GCCOLLECT,0);
        i=0;
        while(i<callbackCapacity&&owner->callbackSlots[i]==1)++i;
        if(i==callbackCapacity)luaL_error(dst,"Too many retained callbacks");
    }
    auto token=static_cast<CallbackToken*>(lua_newuserdata(dst,sizeof(CallbackToken)));
    *token={owner->serial,i};
    luaL_setmetatable(dst,"PilotCallback");
    lua_rawgetp(src,LUA_REGISTRYINDEX,&callbackRoots);
    lua_pushvalue(src,argument);
    lua_rawseti(src,-2,i+1);
    lua_pop(src,1);
    owner->callbackSlots[i]=1;
}
void sweepCallbacks(ExtensionState* owner){
    auto L=owner->L;
    lua_rawgetp(L,LUA_REGISTRYINDEX,&callbackRoots);
    for(int i=0;i<callbackCapacity;i++)if(owner->callbackSlots[i]==2){
        lua_pushnil(L);lua_rawseti(L,-2,i+1);
        owner->callbackSlots[i]=0;
    }
    lua_pop(L,1);
}
bool copyValue(lua_State* src,lua_State* dst,int index,int depth,int& budget,ExportPath* path=nullptr){
    switch(lua_type(src,index)){
    case LUA_TNIL: lua_pushnil(dst);return true;
    case LUA_TBOOLEAN: lua_pushboolean(dst,lua_toboolean(src,index));return true;
    case LUA_TNUMBER:
        if(lua_isinteger(src,index))lua_pushinteger(dst,lua_tointeger(src,index));
        else lua_pushnumber(dst,lua_tonumber(src,index));
        return true;
    case LUA_TSTRING:{
        size_t len=0;
        auto s=lua_tolstring(src,index,&len);
        if(len>16384)return false;
        lua_pushlstring(dst,s,len);return true;
    }
    case LUA_TTABLE:{
        if(depth>=5)return false;
        index=lua_absindex(src,index);
        lua_newtable(dst);
        lua_pushnil(src);
        while(lua_next(src,index)){
            if(--budget<0){lua_pop(src,2);break;}
            if(!lua_istable(src,-2)&&copyValue(src,dst,-2,depth+1,budget)){
                // Capture the receiver and exact keys, never a pointer into another VM.
                bool exportable=path&&(path->argument||lua_type(src,-2)!=LUA_TSTRING||lua_rawlen(src,-2)<=256);
                if(exportable)path->keys[depth]=lua_absindex(src,-2);
                if(exportable&&lua_isfunction(src,-1)){
                    if(path->argument)retainCallback(src,dst,path->argument);
                    else lua_pushinteger(dst,path->serial);
                    if(path->argument)lua_pushinteger(dst,path->argument);
                    lua_pushvalue(dst,path->argument?-4:-3);
                    for(int j=0;j<=depth;j++)copyValue(src,dst,path->keys[j],0,budget);
                    if(path->argument)lua_pushcclosure(dst,invokeCallback,depth+4);
                    else lua_pushcclosure(dst,callDependency,depth+3);
                    lua_rawset(dst,-3);
                }
                else if(copyValue(src,dst,-1,depth+1,budget,exportable?path:nullptr))lua_rawset(dst,-3);
                else lua_pop(dst,1);
            }
            lua_pop(src,1);
        }
        return true;
    }
    default:return false;
    }
}
// Run each allocation in the destination VM under its own protected call.
// Nested callbacks resolve the original receiver and key path on each use.
struct CallbackScope{lua_State* caller;lua_State* target;};
thread_local CallbackScope currentCallback{};
int runCallback(lua_State* caller){
    auto src=static_cast<lua_State*>(lua_touserdata(caller,2));
    int budget=512,n=lua_gettop(src);
    luaL_checkstack(caller,64,"callback arguments");
    // Resolve inside the protected call so a removed entry cannot corrupt either stack.
    lua_pushvalue(caller,1);
    bool method=false;
    for(int j=4;j<=8&&!lua_isnone(src,lua_upvalueindex(j));j++){
        luaL_checktype(caller,-1,LUA_TTABLE);
        lua_copy(caller,-1,1);
        if(!copyValue(src,caller,lua_upvalueindex(j),0,budget))
            return luaL_error(caller,"Invalid callback key");
        lua_rawget(caller,-2);
        lua_remove(caller,-2);
        method=true;
    }
    luaL_checktype(caller,-1,LUA_TFUNCTION);
    for(int i=1;i<=n;i++){
        if(method&&i==1&&lua_rawequal(src,1,lua_upvalueindex(3)))lua_pushvalue(caller,1);
        else if(!copyValue(src,caller,i,0,budget)||budget<0)
            return luaL_error(caller,"Invalid callback argument");
    }
    lua_call(caller,n,LUA_MULTRET);
    return lua_gettop(caller)-2;
}
int copyResults(lua_State*);
int invokeCallback(lua_State* L){
    auto token=static_cast<CallbackToken*>(lua_touserdata(L,lua_upvalueindex(1)));
    auto owner=extensionById(token->owner);
    if(!owner||owner->callbackSlots[token->index]!=1)return luaL_error(L,"Callback expired");
    if(--callsLeft<0)return luaL_error(L,"Dependency call limit");
    auto caller=owner->L;
    if(owner->inCallback||caller==L||(caller!=currentCallback.caller&&lua_gettop(caller)!=1))
        return luaL_error(L,"Callback busy");
    int top=lua_gettop(caller),n=lua_gettop(L);
    if(n>16||!lua_checkstack(caller,64))return luaL_error(L,"Invalid callback arguments");
    luaL_checkstack(L,64,"callback results");
    lua_pushcfunction(caller,runCallback);
    lua_rawgetp(caller,LUA_REGISTRYINDEX,&callbackRoots);
    lua_rawgeti(caller,-1,token->index+1);
    lua_remove(caller,-2);
    lua_pushlightuserdata(caller,L);
    auto previous=currentCallback;
    currentCallback={caller,L};
    owner->inCallback=true;
    int failed=lua_pcall(caller,2,LUA_MULTRET,0);
    owner->inCallback=false;
    currentCallback=previous;
    if(failed){
        char msg[256];
        snprintf(msg,sizeof(msg),"%s",lua_type(caller,-1)==LUA_TSTRING?lua_tostring(caller,-1):"Call failed");
        lua_settop(caller,top);
        return luaL_error(L,"Callback: %s",msg);
    }
    lua_pushcfunction(L,copyResults);
    lua_pushlightuserdata(L,caller);
    lua_pushinteger(L,top);
    int rc=lua_pcall(L,2,LUA_MULTRET,0);
    lua_settop(caller,top);
    if(rc)return lua_error(L);
    return lua_gettop(L)-n;
}
int invokeExport(lua_State* dst){
    auto caller=static_cast<lua_State*>(lua_touserdata(dst,2));
    luaL_checkstack(dst,64,"dependency arguments");
    int depth=int(lua_tointeger(dst,3));
    int keyBudget=5;
    for(int j=0;j<depth;j++){
        luaL_checktype(dst,1,LUA_TTABLE);
        if(!copyValue(caller,dst,lua_upvalueindex(3+j),0,keyBudget))
            return luaL_error(dst,"Invalid method key");
        lua_rawget(dst,1);
        if(j+1<depth)lua_replace(dst,1);
    }
    luaL_checktype(dst,-1,LUA_TFUNCTION);
    int budget=512,n=lua_gettop(caller);
    for(int i=1;i<=n;i++){
        if(i==1 && lua_toboolean(dst,4))lua_pushvalue(dst,1);
        else if(lua_isfunction(caller,i)){
            retainCallback(caller,dst,i);
            lua_pushinteger(dst,i);
            lua_pushcclosure(dst,invokeCallback,2);
        }
        else{
            ExportPath path{0,{},i};
            if(!copyValue(caller,dst,i,0,budget,&path)||budget<0)
                return luaL_error(dst,"Invalid dependency argument");
        }
    }
    lua_call(dst,n,LUA_MULTRET);
    return lua_gettop(dst)-4;
}
int copyResults(lua_State* caller){
    auto dst=static_cast<lua_State*>(lua_touserdata(caller,1));
    int base=int(luaL_optinteger(caller,2,1));
    int budget=512,n=lua_gettop(dst)-base;
    if(n>16)return luaL_error(caller,"Too many dependency results");
    luaL_checkstack(caller,64,"dependency results");
    for(int i=base+1;i<=n+base;i++){
        if(!copyValue(dst,caller,i,0,budget)||budget<0)
            return luaL_error(caller,"Invalid dependency result");
    }
    return n;
}
int callDependency(lua_State* L){
    if(--callsLeft<0)return luaL_error(L,"Dependency call limit");
    auto base=openExtensions;
    auto id=lua_tointeger(L,lua_upvalueindex(1));
    while(base&&base->serial!=id)base=base->next;
    if(!base)return luaL_error(L,"Dependency closed");
    auto dst=base->L;
    int n=lua_gettop(L);
    if(base->inCallback||dst==currentCallback.target||n>16||lua_gettop(dst)!=1||!lua_checkstack(dst,64))
        return luaL_error(L,"Dependency busy or too many arguments");
    luaL_checkstack(L,64,"dependency call");
    lua_pushcfunction(dst,invokeExport);
    lua_pushvalue(dst,1);
    lua_pushlightuserdata(dst,L);
    int depth=0;
    while(depth<5&&!lua_isnone(L,lua_upvalueindex(3+depth)))++depth;
    lua_pushinteger(dst,depth);
    lua_pushboolean(dst,n>0&&lua_rawequal(L,1,lua_upvalueindex(2)));
    auto previous=currentCallback;
    currentCallback={L,dst};
    int rc=lua_pcall(dst,4,LUA_MULTRET,0);
    currentCallback=previous;
    if(rc){
        char msg[256];
        snprintf(msg,sizeof(msg),"%s",lua_type(dst,-1)==LUA_TSTRING?lua_tostring(dst,-1):"Call failed");
        lua_settop(dst,1);
        return luaL_error(L,"Dependency: %s",msg);
    }
    lua_pushcfunction(L,copyResults);
    lua_pushlightuserdata(L,dst);
    rc=lua_pcall(L,1,LUA_MULTRET,0);
    lua_settop(dst,1);
    if(rc)return lua_error(L);
    return lua_gettop(L)-n;
}
int importDependency(lua_State* L){
    auto src=static_cast<lua_State*>(lua_touserdata(L,1));
    auto key=static_cast<const char*>(lua_touserdata(L,2));
    luaL_checkstack(L,32,"dependency");
    lua_getglobal(L,"CustomCode");
    luaL_checktype(L,-1,LUA_TTABLE);
    lua_getfield(L,-1,"ExtensionLibrary");
    luaL_checktype(L,-1,LUA_TTABLE);
    lua_getfield(L,-2,"EnabledExtensions");
    luaL_checktype(L,-1,LUA_TTABLE);
    lua_getfield(L,-2,key);
    bool fresh=!lua_istable(L,-1);
    if(fresh){lua_pop(L,1);lua_newtable(L);}
    lua_pushstring(L,key);lua_setfield(L,-2,"key");
    lua_pushboolean(L,1);lua_setfield(L,-2,"isEnabled");
    lua_pushboolean(L,1);lua_setfield(L,-2,"isLoaded");
    int budget=512;
    void* owner=nullptr;
    lua_getallocf(src,&owner);
    ExportPath path{static_cast<ExtensionState*>(owner)->serial,{},0};
    if(!copyValue(src,L,1,0,budget,&path))return luaL_error(L,"Missing dependency data");
    lua_setfield(L,-2,"selfObject");
    if(fresh){
        lua_pushvalue(L,-1);lua_rawseti(L,-3,lua_rawlen(L,-3)+1);
        lua_setfield(L,-3,key);
    }
    return 0;
}
}
CAPTURE int syncTrackerDependency(ExtensionState* ext,ExtensionState* base,const char* key){
    if(!ext||!base||ext==base||!key||!lua_checkstack(base->L,32))return 0;
    auto dst=ext->L;
    int top=lua_gettop(base->L);
    lua_pushcfunction(dst,importDependency);
    lua_pushlightuserdata(dst,base->L);
    lua_pushlightuserdata(dst,const_cast<char*>(key));
    int rc=lua_pcall(dst,2,0,0);
    lua_settop(base->L,top);
    if(rc)lua_pop(dst,1);
    return rc==0;
}
CAPTURE void closeTrackerExtension(ExtensionState* ext){
    if(!ext)return;
    auto link=&openExtensions;
    while(*link&&*link!=ext)link=&(*link)->next;
    if(*link)*link=ext->next;
    if(ext->L)lua_close(ext->L);
    delete ext;
}
CAPTURE const char* takeTrackerSettings(ExtensionState* ext,int* size){
    *size=ext->pendingSize;
    ext->pendingSize=0;
    return ext->pendingSettings;
}
CAPTURE ExtensionState* openTrackerLocalized(const char* src,int size,const char* settings,int length,LanguageAccess language,int english){
    auto ext=new ExtensionState{};
    ext->language=language;
    auto L=ext->L=lua_newstate(extensionAlloc,ext);
    if(!L){delete ext;return nullptr;}
    for(auto lib:{luaL_Reg{"_G",luaopen_base},luaL_Reg{"math",luaopen_math},
                  luaL_Reg{"string",luaopen_string},luaL_Reg{"table",luaopen_table}}){
        luaL_requiref(L,lib.name,lib.func,1);lua_pop(L,1);
    }
    for(auto name:{"load","loadfile","dofile","pcall","xpcall","print","warn","collectgarbage"}){
        lua_pushnil(L);lua_setglobal(L,name);
    }
    lua_createtable(L,callbackCapacity,0);
    lua_rawsetp(L,LUA_REGISTRYINDEX,&callbackRoots);
    luaL_newmetatable(L,"PilotCallback");
    lua_pushcfunction(L,releaseCallback);lua_setfield(L,-2,"__gc");
    lua_pop(L,1);
    if(luaL_loadbufferx(L,drawingAPI,sizeof(drawingAPI)-1,"drawing","t")){closeTrackerExtension(ext);return nullptr;}
    lua_pushcfunction(L,queueDrawing);
    lua_pushcfunction(L,saveTrackerSettings);
    lua_pushcfunction(L,panelOptions);
    lua_pushcfunction(L,panelTheme);
    lua_pushcfunction(L,panelScreen);
    lua_pushcfunction(L,panelLanguage);
    lua_pushcfunction(L,panelRepository);
    ext->options=-1;
    if(lua_pcall(L,7,0,0)){closeTrackerExtension(ext);return nullptr;}
    lua_pushnil(L);lua_setglobal(L,"setmetatable");
    if(luaL_loadbufferx(L,trackerPixels,sizeof(trackerPixels)-1,"pixels","t")||lua_pcall(L,0,0,0)){
        closeTrackerExtension(ext);return nullptr;
    }
    if(settings&&length>0&&length<=32768){
        lua_getglobal(L,"PilotRestoreSettings");
        lua_pushlstring(L,settings,length);
        if(lua_pcall(L,1,0,0))lua_pop(L,1);
    }
    lua_pushnil(L);lua_setglobal(L,"PilotRestoreSettings");
    lua_getglobal(L,"PilotLanguage");lua_pushstring(L,english?"ENGLISH":"CHINESE");
    if(lua_pcall(L,1,0,0)){closeTrackerExtension(ext);return nullptr;}
    lua_pushnil(L);lua_setglobal(L,"PilotLanguage");
    if(luaL_loadbufferx(L,src,size,"tracker","t")){closeTrackerExtension(ext);return nullptr;}
    ext->serial=++nextSerial;ext->next=openExtensions;openExtensions=ext;
    return ext;
}
CAPTURE int tickTrackerExtension(ExtensionState* ext,const char* event,const int* party,char* result,int capacity){
    auto L=ext->L;
    sweepCallbacks(ext);
    callsLeft=64;
    ext->count=0;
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

CAPTURE int tickTrackerPanelUI64(ExtensionState* ext,const char* event,const int* party,char* result,int capacity,lua_Integer* options,ThemeAccess theme,int* screen){
    ext->screen=0;ext->picture=0;ext->statAction=0;
    ext->theme=theme;
    ext->options=*options;
    int rc=tickTrackerExtension(ext,event,party,result,capacity);
    ext->theme=nullptr;
    *screen=rc?0:ext->screen;
    if(!rc)*options=ext->options;
    ext->options=-1;
    return rc;
}

CAPTURE int takeTrackerRepository(ExtensionState* ext,char* output,int capacity){
    int size=int(strlen(ext->repository));
    if(size<=0||size>capacity)return 0;
    memcpy(output,ext->repository,size);
    ext->repository[0]=0;
    return size;
}
CAPTURE int trackerStatAction(ExtensionState* ext){return ext->statAction;}
CAPTURE const char* trackerPictureFolder(ExtensionState* ext){return ext->pictureFolder;}
CAPTURE int trackerPicture(ExtensionState* ext){return ext->picture;}
CAPTURE const DrawOp* trackerDrawOps(ExtensionState* ext,int* count){
    *count=ext->count;
    return ext->ops;
}
