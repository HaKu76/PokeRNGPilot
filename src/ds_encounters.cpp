// PokéFinder DS adapters. Keep template indices intact across versions.
#include <Core/Enum/Game.hpp>
#include <Core/Enum/Encounter.hpp>
#include <Core/Enum/Lead.hpp>
#include <Core/Gen4/Searchers/WildSearcher4.hpp>
#include <Core/Gen4/Searchers/StaticSearcher4.hpp>
#include <Core/RNG/SHA1.hpp>
#include <Core/Util/DateTime.hpp>
#include <thread>
#include <Core/Enum/PassPower.hpp>
#include <Core/Enum/Method.hpp>
#include <Core/Enum/Language.hpp>
#include <Core/Enum/DSType.hpp>
#include <Core/Parents/Daycare.hpp>
#include <Core/Parents/Filters/StateFilter.hpp>
#include <Core/Gen4/Generators/EggGenerator4.hpp>
#include <Core/Gen4/Generators/StaticGenerator4.hpp>
#include <Core/Gen4/Generators/WildGenerator4.hpp>
#include <Core/Gen4/Encounters4.hpp>
#include <Core/Gen4/States/EggState4.hpp>
#include <Core/Gen4/States/State4.hpp>
#include <Core/Gen4/States/WildState4.hpp>
#include <Core/Gen5/Generators/EggGenerator5.hpp>
#include <Core/Gen5/Generators/StaticGenerator5.hpp>
#include <Core/Util/Utilities.hpp>
#include <Core/RNG/MT.hpp>
#include <Core/Gen5/Generators/WildGenerator5.hpp>
#include <Core/Gen5/Encounters5.hpp>
#include <Core/Gen5/States/EggState5.hpp>
#include <Core/Gen5/States/State5.hpp>
#include <Core/Gen5/States/WildState5.hpp>

#define EXPORT extern "C" __declspec(dllexport)
namespace {
constexpr Game games[]={Game::Diamond,Game::Pearl,Game::Platinum,Game::HeartGold,Game::SoulSilver,Game::Black,Game::White,Game::Black2,Game::White2};
constexpr Encounter four[]={Encounter::Grass,Encounter::Surfing,Encounter::OldRod,Encounter::GoodRod,Encounter::SuperRod,Encounter::RockSmash,Encounter::BugCatchingContest,Encounter::Headbutt,Encounter::HeadbuttAlt,Encounter::HeadbuttSpecial};
constexpr Encounter five[]={Encounter::Grass,Encounter::GrassDark,Encounter::GrassRustling,Encounter::Surfing,Encounter::SurfingRippling,Encounter::SuperRod,Encounter::SuperRodRippling};
constexpr Lead leads[]={Lead::None,Lead::Static,Lead::MagnetPull,Lead::CuteCharmF,Lead::CuteCharmM,Lead::Pressure,Lead::SuctionCups};
struct Row {
 u32 frame,pid,dex,level,slot,ivs,second,ability,shiny,gender,nature;
};
static_assert(sizeof(Row)==44);
template<class T>
Row row(const T& s,u32 dex,u32 slot=0,u32 second=0){
 Row r{s.getAdvances(),s.getPID(),dex,s.getLevel(),slot,0,second,s.getAbilityIndex(),s.getShiny(),s.getGender(),s.getNature()};
 for(int i=0;i<6;i++)r.ivs|=u32(s.getIV(i))<<(5*i);
 return r;
}
template<size_t N>
std::array<bool,N> choices(u32 mask){
 std::array<bool,N> bits;
 for(size_t i=0;i<N;i++)bits[i]=!mask||(mask&(1u<<i));
 return bits;
}
Profile5 profile5(const u32* q){
 return Profile5("Pilot",games[q[0]],q[7]&65535,q[7]>>16,"","",0,{},0,0,0,false,0,0,q[45]&1,false,false,q[45]&2,DSType::DS,Language::English);
}
// Bit 2 requests the Johto-only Bug Catching Contest table.
bool nationalDex(const u32* q){return !(q[0]>=3&&q[0]<5&&q[1]==1&&q[2]==6&&(q[13]&4));}
auto areas4(const u32* q,const Profile4& profile){
 EncounterSettings4 settings{};
 settings.time=q[11];settings.swarm=q[13]&1;
 if(q[0]<3)settings.dppt.feebasTile=q[13]&2;
 else settings.hgss=HGSSSettings{};
 return Encounters4::getEncounters(four[q[2]],settings,&profile);
}
auto areas5(const u32* q,const Profile5& profile){
 return Encounters5::getEncounters(five[q[2]],{bool(q[13]&1),u8(q[11])},&profile);
}
template<class T> int listStatic(Game game,const T* entries,int count,u32* out,int capacity){
 int n=0;
 for(int i=0;i<count;i++){
  auto& e=entries[i];
  if((game&e.getVersion())==Game::None)continue;
  if(n==capacity)return -1;
  *out++=i;*out++=e.getSpecie();*out++=e.getLevel();++n;
 }
 return n;
}
template<class T> int listAreas(const T& areas,u32* out,int capacity){
 if(areas.size()>size_t(capacity))return -1;
 for(auto& area:areas){
  *out++=area.getLocation();
  // Packed UI slot: species, minimum level, maximum level.
  for(const auto& slot:area.getPokemon())
   *out++=u32(slot.getSpecie())|(u32(slot.getMinLevel())<<16)|(u32(slot.getMaxLevel())<<24);
 }
 return int(areas.size());
}
bool valid(const u32* q){
 return q[0]<9&&q[1]<=2&&q[11]<(q[0]<5?3u:4u)&&
  (q[1]==2||q[2]<(q[1]==0?(q[0]<5?8u:9u):(q[0]<3?5u:q[0]<5?10u:7u)));
}
}
// q: game, mode, category, area, seed low, first, count, trainer id,
// nature mask, power mask, shiny, season/time, dex, swarm/Feebas,
// lower and upper IVs, parent IVs, lead, nature, second frame/count,
// seed high, pickup seed, international, profile flags, parent ability.
EXPORT int dsChoices(const u32* q,int fields,u32* out,int capacity) try {
 if(!q||!out||fields!=47||capacity<=0||!valid(q)||q[1]==2)return -1;
 auto g=games[q[0]];
 int size=0;
 if(q[1]==0){
  if(q[0]<5){
   auto entries=Encounters4::getStaticEncounters(q[2],&size);
   return listStatic(g,entries,size,out,capacity);
  }
  auto entries=Encounters5::getStaticEncounters(q[2],&size);
  return listStatic(g,entries,size,out,capacity);
 }
 if(q[0]<5)return listAreas(areas4(q,Profile4("Pilot",g,0,0,nationalDex(q))),out,capacity);
 return listAreas(areas5(q,profile5(q)),out,capacity);
}catch(...){return -1;}

EXPORT int dsGenerate(const u32* q,int fields,Row* out,int capacity) try {
 if(!q||fields!=47||!out||!valid(q)||!q[6]||q[6]>100000||q[5]>1000000||q[40]>1000000||
    !q[41]||q[41]>100000/q[6]||capacity<int(q[6]*q[41])||q[38]>=34||q[39]>25||q[46]>2)return -1;
 Game g=games[q[0]];
 // Keep 7..31 reserved for Synchronize in nature order.
 auto lead=q[38]==32?Lead::CompoundEyes:q[38]==33?Lead::ArenaTrap:
           q[38]<7?leads[q[38]]:static_cast<Lead>(q[38]-7);
 auto nature=choices<25>(q[8]);auto power=choices<16>(q[9]&65535u);
 const u8 selectedGender=u8((q[9]>>16)-1),selectedAbility=u8((q[9]>>24)-1);
 u8 shiny=q[10]?q[10]:255;
 std::array<u8,6> lo,hi;
 std::array<std::array<u8,6>,2> ivs{};
 for(int i=0;i<6;i++){
  if(q[14+i]>q[20+i]||q[20+i]>31||q[26+i]>31||q[32+i]>31)return -1;
  lo[i]=q[14+i];hi[i]=q[20+i];ivs[0][i]=q[26+i];ivs[1][i]=q[32+i];
 }
 StateFilter filter(selectedGender,selectedAbility,shiny,1,100,0,255,0,255,false,lo,hi,nature,power);
 Profile4 p4("Pilot",g,q[7]&65535,q[7]>>16,nationalDex(q));
 auto p5=profile5(q);
 u64 seed=(u64(q[42])<<32)|q[4];
 int size=0,n=0;
 u32 start=q[5],last=q[6]-1;
 if(q[1]==0){
  if(q[0]<5){
   auto entries=Encounters4::getStaticEncounters(q[2],&size);
   if(q[3]>=u32(size))return -1;
   const auto& t=entries[q[3]];
   if((t.getVersion()&g)==Game::None)return -1;
   if(q[45]&4){
    if(q[43]>q[40]||q[40]>65535)return -1;
    StaticSearcher4 search(start,start+last,q[43],q[40],t.getMethod(),q[38]>=7&&q[38]<32?Lead::Synchronize:lead,p4,filter);
    search.startSearch(lo,hi,&t);
    while(search.isSearching())std::this_thread::sleep_for(std::chrono::milliseconds(1));
    for(const auto& s:search.getResults()){
     StaticGenerator4 check(s.getAdvances(),0,0,t.getMethod(),lead,t,p4,filter);
     for(const auto& match:check.generate(s.getSeed())){
      if(match.getPID()!=s.getPID())continue;
      if(n>=capacity)return -2;
      out[n++]=row(match,t.getSpecie(),0,s.getSeed());break;
     }
    }
    return n;
   }
   StaticGenerator4 gen(start,last,0,t.getMethod(),lead,t,p4,filter);
   for(auto& s:gen.generate(q[4]))out[n++]=row(s,t.getSpecie());
  }else{
   auto entries=Encounters5::getStaticEncounters(q[2],&size);
   if(q[3]>=u32(size))return -1;
   const auto& t=entries[q[3]];
   if((t.getVersion()&g)==Game::None)return -1;
   // Pilot's optional count of stats in the 30-31 range, before PID enumeration.
   filter.minimumHighIVs = (q[45] >> 8) & 7;
   StaticGenerator5 gen(start,last,0,Method::Method5,lead,PassPower::None,t,p5,filter);
   auto states=gen.generate(seed,q[40],q[41]-1);
   if(!states.empty()){
    const auto base=Utilities5::initialAdvances(seed,p5);
    // Static rows have no encounter slot. Store relative PID advances there.
    for(auto& s:states)out[n++]=row(s,t.getSpecie(),s.getAdvances()-base,s.getIVAdvances());
   }
  }
 }else if(q[1]==1){
  auto makeFilter=[&](auto& area){
   StackVector<bool,13> slots;
   for(auto& slot:area.getPokemon())slots.push_back(!q[12]||slot.getSpecie()==q[12]);
   return WildStateFilter(selectedGender,selectedAbility,shiny,1,100,0,255,0,255,false,lo,hi,nature,power,slots);
  };
  if(q[0]<5){
   auto areas=areas4(q,p4);
   if(q[3]>=areas.size())return -1;
   auto& area=areas[q[3]];
   auto wf=makeFilter(area);
   if(q[45]&4){
    if(q[43]>q[40]||q[40]>65535)return -1;
    auto method=q[0]<3?Method::MethodJ:Method::MethodK;
    WildSearcher4 search(start,start+last,q[43],q[40],method,q[38]>=7&&q[38]<32?Lead::Synchronize:lead,q[13]&2,false,false,0,area,p4,wf);
    search.startSearch(lo,hi,0);
    while(search.isSearching())std::this_thread::sleep_for(std::chrono::milliseconds(1));
    for(const auto& s:search.getResults()){
     if(n==capacity)return -2;
     WildGenerator4 check(s.getAdvances(),0,0,method,lead,q[13]&2,false,false,0,area,p4,wf);
     for(const auto& match:check.generate(s.getSeed(),0)){
      if(!match.isValid()||match.getPID()!=s.getPID()||match.getSpecie()!=s.getSpecie())continue;
      out[n++]=row(match,match.getSpecie(),match.getEncounterSlot(),s.getSeed());break;
     }
    }
    return n;
   }
   WildGenerator4 gen(start,last,0,q[0]<3?Method::MethodJ:Method::MethodK,lead,q[13]&2,false,false,0,area,p4,wf);
   for(auto& s:gen.generate(q[4],0))if(s.isValid())out[n++]=row(s,s.getSpecie(),s.getEncounterSlot());
  }else{
   auto areas=areas5(q,p5);
   if(q[3]>=areas.size())return -1;
   auto& area=areas[q[3]];
   auto wf=makeFilter(area);
   WildGenerator5 gen(start,last,0,Method::Method5,lead,PassPower::None,area,p5,wf);
   for(auto& s:gen.generate(seed,q[40],q[41]-1))if(s.isValid())out[n++]=row(s,s.getSpecie(),s.getEncounterSlot(),s.getIVAdvances());
  }
 }else{
  if(!q[12]||q[12]>(q[0]<5?493u:649u))return -1;
  Daycare parents(ivs,{0,u8(q[46])},{0,1},{0,u8(q[39]!=0)},{0,u8(q[39]?q[39]-1:0)},q[12],q[44]!=0,70);
  auto species=[&](const auto& s){
   if(q[12]==29||(q[0]>=5&&q[12]==32))return s.getGender()==0?32u:29u;
   if(q[12]==314||(q[0]>=5&&q[12]==313))return s.getGender()==0?313u:314u;
   return q[12];
  };
  if(q[0]<5){
   EggGenerator4 gen(start,last,0,q[40],q[41]-1,0,parents,p4,filter);
   for(auto& s:gen.generate(q[4],q[43]))out[n++]=row(s,species(s),0,s.getPickupAdvances());
  }else{
   EggGenerator5 gen(start,last,0,parents,p5,filter);
   for(auto& s:gen.generate(seed))out[n++]=row(s,species(s));
  }
 }
 return n;
}catch(...){return -1;}

// Standard DS boot with no keys held. One seed for each second of the selected day.
// First IV spread for BW/BW2 starters, in StaticGenerator5 stat order.
EXPORT int dsStarterIVs(u32 version,const u64* seeds,u32 count,u32* out){
 if(version<5||version>8||!seeds||!out||count>86400)return -1;
 const u32 skip=version>=7?2:0;
 for(u32 i=0;i<count;i++){
  MTFast rng(u32(seeds[i]>>32),skip,skip+9,true);
  u32 packed=0;
  for(int stat=0;stat<6;stat++)packed|=rng.next()<<(5*stat);
  out[i]=packed;
 }
 return count;
}

EXPORT int dsBootKeys(u32 buttons,u32 version,u32 language,u64 mac,u32 timer,u32 hardware,u32 day,u32 start,u32 count,u64 *out) try{
 if(!out||version<5||version>8||language>6||mac>>48||timer>65535||start>=86400||count>86400-start||
    day<2451545||day>=2488070)return -1;
 SHA1 hash(games[version],Language(language),DSType::DS,mac,(hardware>>8)&255,(hardware>>16)&255);
 hash.setTimer0(timer,hardware&255);
 hash.setDate(Date(day));
 auto beta=hash.precompute();
 if(buttons>4095)return -1;
 // DS input bits A..Down occupy the high byte in PokéFinder's key word.
 hash.setButton(0xff2f0000u-((buttons&255)<<24)-((buttons>>8)<<16));
 for(u32 i=0;i<count;i++){
  hash.setTime(start+i,DSType::DS);
  out[i]=hash.hashSeed(beta);
 }
 return count;
}catch(...){return -1;}

EXPORT int dsBootSeeds(u32 version,u32 language,u64 mac,u32 timer,u32 hardware,u32 day,u32 start,u32 count,u64 *out){
 return dsBootKeys(0,version,language,mac,timer,hardware,day,start,count,out);
}

#include <Core/Gen3/Tools/JirachiPattern.hpp>
#include <Core/RNG/LCRNG.hpp>
#include <Core/Parents/PersonalLoader.hpp>
#include <Core/Gen4/Tools/ChainedSIDCalc.hpp>
#include <Core/Gen5/Generators/DreamRadarGenerator.hpp>
#include <Core/Gen5/Generators/HiddenGrottoGenerator.hpp>
#include <Core/Gen5/States/DreamRadarState.hpp>
#include <Core/Gen5/States/HiddenGrottoState.hpp>

EXPORT int channelRoute(u32 start,u32 target,u32 limit,u8* out,int cap){
 target=JirachiPattern::computeJirachiSeed(target);
 if(XDRNG::distance(start,target)>limit)return -1;
 auto actions=JirachiPattern::calculateActions(start,target,limit);
 if(actions.size()>size_t(cap))return -2;
 std::copy(actions.begin(),actions.end(),out);
 return int(actions.size());
}
EXPORT int chainCandidates(u32 tid,const u32* records,int count,u32* out){
 ChainedSIDCalc calc(u16(tid & 65535));
 for(int i=0;i<count;i++,records+=10){
  auto r=records;
  if(!r[0]||r[0]>493)return -1;
  auto info=PersonalLoader::getPersonal(Game::DPPt,r[0]);
  if(count==1 && r[9]==255){
    out[0]=info->getAbility(0);out[1]=info->getAbility(1);out[2]=info->getGender();return 3;
  }
  calc.addEntry(r[1],r[2],r[3],r[4],r[5],r[6],r[7],r[8],r[9],info);
 }
 auto ids=calc.getSIDs();
 std::copy(ids.begin(),ids.end(),out);
 return int(ids.size());
}
// Modes 0/1 list templates. 2 generates Radar, 3 grotto contents, 4 a grotto encounter.
EXPORT int bwExtras(int mode,u64 seed,const u32* q,u32* out,int cap){
 if(q[0]<7||q[0]>8||cap<1)return -1;
 int size=0,n=0;
 auto radar=Encounters5::getDreamRadarEncounters(&size);
 auto areas=Encounters5::getHiddenGrottoEncounters();
 if(mode==0){
  if(size>cap)return -1;
  for(int i=0;i<size;i++){
   *out++=radar[i].getSpecie();*out++=radar[i].getGender();*out++=radar[i].getInfo()->getGender();
  }
  return size;
 }
 if(mode==1){
  if(areas.size()>size_t(cap))return -1;
  for(auto& area:areas)*out++=area.getLocation();
  return int(areas.size());
 }
 if(q[2]>=u32(cap)||q[1]>0xffffffffu-q[2])return -1;
 auto profile=profile5(q);
 std::array<u8,6> lo{},hi{};hi.fill(31);
 StateFilter filter(255,255,255,1,100,0,255,0,255,false,lo,hi,choices<25>(0),choices<16>(0));
 auto rows=reinterpret_cast<Row*>(out);
 if(mode==2){
  if(q[3]>8||!q[4]||q[4]>6)return -1;
  std::vector<DreamRadarTemplate> slots;
  for(u32 i=0;i<q[4];i++){
   if(q[10+i]>=u32(size))return -1;
   slots.push_back(radar[q[10+i]]);
   if(slots.back().getGender()==255)slots.back().setGender(q[16+i]);
  }
  DreamRadarGenerator gen(q[1],q[2],q[3],slots,profile,filter);
  for(auto& s:gen.generate(seed))rows[n++]=row(s,slots.back().getSpecie(),s.getNeedle());
 }else{
  if(q[3]>=areas.size()||q[4]>4)return -1;
  auto& area=areas[q[3]];
  if(mode==3){
   HiddenGrottoFilter f(choices<11>(0),choices<2>(0),choices<4>(0));
   HiddenGrottoSlotGenerator gen(q[1],q[2],0,PassPower(q[4]),area,profile,f);
   for(auto& s:gen.generate(seed)){
    if(!s.isValid())continue;
    rows[n++]={s.getAdvances(),s.getGroup(),s.getData(),u32(s.getItem()),s.getSlot(),0,s.getNeedle(),s.getChatot(),0,s.getGender(),0};
   }
  }else{
   if(q[5]>3||q[6]>2||q[8]>1||q[22]>25)return -1;
   auto slot=area.getPokemon(q[5],q[6]);
   HiddenGrottoGenerator gen(q[1],q[2],0,q[22]?Lead(q[22]-1):Lead::None,q[8],slot,profile,filter);
   for(auto& s:gen.generate(seed,q[9],0))rows[n++]=row(s,slot.getSpecie(),s.getNeedle());
  }
 }
 return n;
}
