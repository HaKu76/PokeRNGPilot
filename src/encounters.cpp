// PokéFinder Gen 3 adapter. Keep it isolated from the ID bridge's PRK headers.
#include <Core/Enum/Encounter.hpp>
#include <Core/Enum/Game.hpp>
#include <Core/Enum/Item.hpp>
#include <Core/Enum/ShadowType.hpp>
#include <Core/Gen3/Generators/GameCubeGenerator.hpp>
#include <Core/Gen3/ShadowTemplate.hpp>
#include <Core/Gen3/Generators/PokeSpotGenerator.hpp>
#include <Core/Gen3/States/PokeSpotState.hpp>
#include <Core/Gen3/StaticTemplate3.hpp>
#include <Core/RNG/LCRNG.hpp>
#include <Core/Enum/Lead.hpp>
#include <Core/Gen3/Searchers/WildSearcher3.hpp>
#include <Core/Gen3/Searchers/GameCubeSearcher.hpp>
#include <thread>
#include <Core/Enum/Method.hpp>
#include <Core/Gen3/EncounterArea3.hpp>
#include <Core/Gen3/Encounters3.hpp>
#include <Core/Gen3/Generators/EggGenerator3.hpp>
#include <Core/Parents/PersonalLoader.hpp>
#include <Core/Util/Utilities.hpp>
#include <Core/Gen3/Generators/WildGenerator3.hpp>
#include <Core/Gen3/States/EggState3.hpp>
#include <Core/Parents/States/WildState.hpp>
#include <Core/Parents/Daycare.hpp>
#include <Core/Parents/Filters/StateFilter.hpp>
#include <algorithm>
#include <array>

#define API extern "C" __declspec(dllexport)
namespace {
constexpr Game games[]={Game::Ruby,Game::Sapphire,Game::Emerald,Game::FireRed,Game::LeafGreen,Game::Colosseum,Game::Gales};
constexpr Encounter terrain[]={Encounter::Grass,Encounter::Surfing,Encounter::OldRod,Encounter::GoodRod,Encounter::SuperRod,Encounter::RockSmash};
constexpr Method wild[]={Method::Method1,Method::Method2,Method::Method4};
constexpr Method eggs[]={Method::EBred,Method::EBredSplit,Method::EBredAlternate,
 Method::RSFRLGBred,Method::RSFRLGBredSplit,Method::RSFRLGBredAlternate,Method::RSFRLGBredMixed};
constexpr Lead leads[]={Lead::None,Lead::Static,Lead::MagnetPull,Lead::CuteCharmF,Lead::CuteCharmM,Lead::Pressure,Lead::SuctionCups};
struct Row {
 u32 frame,pid,dex,level,slot,ivs,pickup,ability,inheritance,gender;
};
static_assert(sizeof(Row)==40);
template<class T>
Row row(const T& s,u32 dex){
 Row r{s.getAdvances(),s.getPID(),dex,s.getLevel(),0,0,0,s.getAbilityIndex(),0,s.getGender()};
 for(int i=0;i<6;i++)r.ivs|=u32(s.getIV(i))<<(5*i);
 return r;
}
template<size_t N>
std::array<bool,N> choices(u32 mask){
 std::array<bool,N> bits;
 for(size_t i=0;i<N;i++)bits[i]=!mask||(mask&(1u<<i));
 return bits;
}
}
API int areaList(u32 version,u32 type,u32 feebas,u32 *out,int capacity) try{
 if(!out||capacity<0)return -1;
 if(version==6){
  auto list=Encounters3::getPokeSpotEncounters();
  if(list.size()>size_t(capacity))return -1;
  for(auto& area:list){
   *out++=area.getLocation();
   for(auto& slot:area.getPokemon())*out++=slot.getSpecie();
  }
  return int(list.size());
 }
 if(version>=5||type>=6)return -1;
 auto list=Encounters3::getEncounters(terrain[type],{feebas!=0},games[version]);
 int n=0;
 for(const auto& area:list){
  if(n==capacity)return -1;
  *out++=area.getLocation();
  // Packed UI slot: species, minimum level, maximum level.
  for(const auto& slot:area.getPokemon())
   *out++=u32(slot.getSpecie())|(u32(slot.getMinLevel())<<16)|(u32(slot.getMaxLevel())<<24);
  n++;
 }
 return n;
}catch(...){return -1;}

// Preserve original template indices: multiple shadow teams can share a species.
API int cubeList(u32 version,u32 category,u32 *out,int capacity) try{
 if((version!=5&&version!=6)||!out||capacity<1)return -1;
 if(category>2)return -1;
 bool shadow=category==1;
 int count=0,n=0;
 const auto *locks=shadow?Encounters3::getShadowTeams(&count):nullptr;
 const auto *fixed=shadow?nullptr:Encounters3::getStaticEncounters(category==2?9:8,&count);
 for(int i=0;i<count;i++){
  const StaticTemplate& s=shadow?static_cast<const StaticTemplate&>(locks[i]):static_cast<const StaticTemplate&>(fixed[i]);
  if((s.getVersion()&games[version])==Game::None)continue;
  if(n>=capacity)return -1;
  *out++=i;*out++=s.getSpecie();*out++=s.getLevel();
  *out++=shadow&&(locks[i].getType()==ShadowType::SecondShadow||locks[i].getType()==ShadowType::Salamence);
  ++n;
 }
 return n;
}catch(...){return -1;}

// Common parameters 0..13, requested IVs 14..25, daycare / lead options 26..44.
API int encounters(const u32 *p,int fields,Row* out,int capacity) try{
 if(!p||!out||(fields!=45&&(fields!=47||p[1]!=1))||capacity<1||p[0]>=7||p[2]>=6||p[6]==0||p[6]>100000||(p[5]>1000000000&&!(p[0]==2&&p[1]==0)))return -1;
 const Game game=games[p[0]];
 Profile3 profile("Pilot",game,p[7]&65535,p[7]>>16,false);
 std::array<u8,6> lo,hi;
 for(int i=0;i<6;i++){
  if(p[14+i]>p[20+i]||p[20+i]>31)return -1;
  lo[i]=p[14+i];hi[i]=p[20+i];
 }
 auto nature=choices<25>(p[8]);auto power=choices<16>(p[9]&65535u);
 const u8 selectedGender=u8((p[9]>>16)-1),selectedAbility=u8((p[9]>>24)-1);
 u8 shiny=p[10]?p[10]:255;
 int n=0;
 // GameCube only. Zero keeps older callers unfiltered.
 if(p[0]>=5&&p[42]>3)return -1;
 const u8 cubeGender=p[42]?static_cast<u8>(p[42]-1):255;
 if(p[0]==6&&p[1]==2){
  auto areas=Encounters3::getPokeSpotEncounters();
  if(p[3]>=areas.size()||!p[41]||p[41]>100000/p[6]||p[40]>1000000000)return -1;
  auto& area=areas[p[3]];
  StackVector<bool,13> slots;
  for(auto& slot:area.getPokemon())slots.push_back(!p[12]||slot.getSpecie()==p[12]);
  WildStateFilter filter(cubeGender,selectedAbility,shiny,1,100,0,255,0,255,false,lo,hi,nature,power,slots);
  PokeSpotGenerator generator(p[5],p[6]-1,0,p[40],p[41]-1,0,profile,filter);
  for(auto& s:generator.generate(p[4],p[44],area)){
   if(n==capacity)break;
   out[n]=row(s,s.getSpecie());
   out[n].pickup=s.getEncounterAdvances();
   out[n].slot=XDRNG(p[44],s.getEncounterAdvances()).getSeed();
   out[n++].inheritance=s.getShiny();
  }
 }else if(p[0]>=5){
  if(p[2]>2)return -1;
  const bool shadow=p[2]==1,channel=p[2]==2;
  const Method method=channel?Method::Channel:Method::None;
  int size=0;
  const auto *locked=shadow?Encounters3::getShadowTeams(&size):nullptr;
  const auto *fixed=shadow?nullptr:Encounters3::getStaticEncounters(channel?9:8,&size);
  if(p[3]>=u32(size))return -1;
  const StaticTemplate &enc=shadow?static_cast<const StaticTemplate&>(locked[p[3]]):static_cast<const StaticTemplate&>(fixed[p[3]]);
  if((enc.getVersion()&game)==Game::None||enc.getSpecie()!=p[12])return -1;
  StateFilter filter(cubeGender,selectedAbility,shiny,1,100,0,255,0,255,false,lo,hi,nature,power);
  if(p[1]==4){
   unsigned long long combinations=1;
   for(int i=0;i<6;i++)combinations*=hi[i]-lo[i]+1;
   if(combinations>65536)return -2;
   GameCubeSearcher search(method,p[13]!=0,profile,filter);
   if(shadow)search.startSearch(lo,hi,locked+p[3]);else search.startSearch(lo,hi,fixed+p[3]);
   while(search.isSearching())std::this_thread::sleep_for(std::chrono::milliseconds(1));
   GameCubeGenerator verify(0,0,0,method,p[13]!=0,profile,filter);
   for(const auto &hit:search.getResults()){
    const auto seed=hit.getSeed();
    auto matches=shadow?verify.generate(seed,locked+p[3]):verify.generate(seed,fixed+p[3]);
    for(const auto &match:matches){
     if(match.getPID()!=hit.getPID())continue;
     bool same=true;
     for(int i=0;i<6;i++)if(match.getIV(i)!=hit.getIV(i))same=false;
     if(!same)continue;
     if(n==capacity)return -2;
     out[n]=row(match,enc.getSpecie());
     out[n].slot=seed;
     out[n++].inheritance=match.getShiny();
    }
   }
   return n;
  }
  GameCubeGenerator generator(p[5],p[6]-1,0,method,p[13]!=0,profile,filter);
  auto states=shadow?generator.generate(p[4],locked+p[3]):generator.generate(p[4],fixed+p[3]);
  for(const auto& s:states){
   if(n==capacity)break;
   out[n]=row(s,enc.getSpecie());
   out[n].slot=XDRNG(p[4],s.getAdvances()).getSeed();
   out[n++].inheritance=s.getShiny();
  }
 }else if(p[1]==0||p[1]==3){
  if(p[11]>=3||p[26]>=32)return -1;
  auto areas=Encounters3::getEncounters(terrain[p[2]],{p[13]!=0},game);
  if(p[3]>=areas.size())return -1;
  const auto& area=areas[p[3]];
  StackVector<bool,13> slots;
  for(auto& slot:area.getPokemon())slots.push_back(!p[12]||slot.getSpecie()==p[12]);
  WildStateFilter filter(selectedGender,selectedAbility,shiny,1,100,0,255,0,255,false,lo,hi,nature,power,slots);
  auto lead=p[26]<7?leads[p[26]]:static_cast<Lead>(p[26]-7);
  if(p[1]==3){
   WildSearcher3 search(wild[p[11]],p[26]>=7?Lead::Synchronize:lead,p[13]!=0,Item::None,area,profile,filter);
   search.startSearch(lo,hi);
   while(search.isSearching())std::this_thread::sleep_for(std::chrono::milliseconds(1));
   for(const auto& s:search.getResults()){
    if(n==capacity)return -2;
    WildGenerator3 check(0,0,0,wild[p[11]],lead,p[13]!=0,Item::None,area,profile,filter);
    for(const auto& match:check.generate(s.getSeed())){
     if(match.getPID()!=s.getPID()||match.getSpecie()!=s.getSpecie())continue;
     out[n]=row(match,match.getSpecie());out[n].slot=match.getEncounterSlot();
     out[n++].pickup=s.getSeed();break;
    }
   }
   return n;
  }
  WildGenerator3 generator(p[5],p[6]-1,0,wild[p[11]],lead,p[13]!=0,Item::None,area,profile,filter);
  for(auto& s:generator.generate(p[4])){
   if(n==capacity)break;
   out[n]=row(s,s.getSpecie());out[n++].slot=s.getEncounterSlot();
  }
 }else{
  if(!p[12]||p[12]>386||p[11]>=7||(p[11]<3)!=(game==Game::Emerald)||p[38]>100||p[39]>25||
     p[40]>1000000000||!p[41]||p[41]>100000||p[42]>255||p[43]>255)return -1;
  std::array<std::array<u8,6>,2> ivs;
  for(int i=0;i<12;i++){if(p[26+i]>31)return -1;ivs[i/6][i%6]=p[26+i];}
  Daycare parents(ivs,{0,0},{0,1},{0,u8(p[39]!=0)},{0,u8(p[39]?p[39]-1:0)},p[12],false,p[38]);
  StateFilter filter(selectedGender,selectedAbility,shiny,1,100,0,255,0,255,false,lo,hi,nature,power);
  const bool emerald=game==Game::Emerald;
  const u32 last=p[13]?p[13]:p[43];
  if(p[2]>2||last>255||last<p[43]||last-p[43]+1>1000000/p[6])return -1;
  const u32 heldOffset=fields==47?p[45]:0, pickupOffset=fields==47?p[46]:0;
  if(heldOffset>1000000000||pickupOffset>1000000000)return -1;
  EggGenerator3 generator(p[5],p[6]-1,heldOffset,p[40],p[41]-1,pickupOffset,p[42],p[43],last,eggs[p[11]],parents,profile,filter);
  generator.minimumPerfect=p[2]==0&&p[3]<=6?p[3]:0;
  generator.resultLimit=capacity;
  std::vector<EggState3> results;
  if(p[2]==1){
   results=emerald?generator.generateEmeraldHeld():generator.generateRSFRLGHeld(p[4]);
  }else if(p[2]==2){
   const u32 pid=p[3];
   if(!emerald&&pid>65535)return -1;
   const auto *info=PersonalLoader::getPersonal(game,p[12]);
   const auto gender=Utilities::getGender(pid,info);
   if(emerald){
    EggState3 held(0,0,pid,gender,Utilities::getShiny<true>(pid,(p[7]>>16)^(p[7]&65535)),info);
    results=generator.generateEmeraldPickup({held});
   }else{
    results=generator.generateRSFRLGPickup(p[44],{EggState3(0,u16(pid),gender,info)});
   }
  }else if(emerald){
   auto held=generator.generateEmeraldHeld();
   std::erase_if(held,[&](const EggState3 &s){
    return s.getAdvances()>1000000000||!filter.compareNature(s.getNature())||!filter.compareShiny(s.getShiny());
   });
   if(held.empty())return 0;
   results=generator.generateEmeraldPickup(held);
  }else results=generator.generate(p[4],p[44]);
  if(results.size()>capacity)results.erase(results.begin()+capacity,results.end());
  for(auto& s:results){
   if(p[2]==1&&emerald&&(!filter.compareNature(s.getNature())||!filter.compareShiny(s.getShiny())))continue;
   if(s.getAdvances()>1000000000||n==capacity)continue;
   u32 child=p[12];
   if(s.getPID()&0x8000){
    if(child==29)child=32;
    else if(child==314)child=313;
   }
   out[n]=row(s,child);out[n].level=s.getRedraws();
   if(p[2]!=1)out[n].pickup=s.getPickupAdvances();
   for(int i=0;i<6;i++)out[n].inheritance|=u32(s.getInheritance(i))<<(i*2);
   ++n;
  }
 }
 return n;
}catch(...){return -1;}
