using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

namespace LocalCompanion;

public static partial class Companion
{
    // Solo standard, The Gathering. Use the offered native menu. Child windows
    // are separate decisions, never a preselected follow-up or a hidden draw.
    private static TableAdvice TempoPlan(object table,object model,object[] choices)
    {
        string Code(object x)=>Value(x,"Code").TrimStart('c');
        var me=Property(model,"Me");
        var location=Property(model,"MyLocation");
        if(roster.Length!=1 || Code(me)!="01002" || location==null ||
           Value(model,"Difficulty")!="Standard" || Items(model,"Investigators").Length!=1 ||
           Str((JsonElement)Property(model,"Scenario"),"id").TrimStart('c')!="01104")return null;
        string stage=Code(Property(model,"Act")),area=Code(location),tag=Value(model,"QuestionTag");
        if(stage is not ("01109" or "01110") || area is not ("01112" or "01113" or "01114") ||
           tag is not ("PlayerWindowChooseOne" or "ChooseOne"))return null;
        int Count(object item,string field)=>Convert.ToInt32(Call(model,field,item));
        int Stat(string skill)=>Convert.ToInt32(Call(model,"SkillValue",me,skill));
        int At(Func<object,bool> match)=>Array.FindIndex(choices,c=>Property(c,"Enabled") is true && match(c));
        int Ability(string code,int index)=>At(c=>{
            var a=Part(CardRaw(c),"ability");
            return Str(a,"cardCode").TrimStart('c')==code && Number(a,"index")==index;
        });
        var ready=PublicItems(model,"EngagedWith",me).Where(x=>!PublicFlag(x,"exhausted")).ToArray();
        int hp=Count(me,"Health")-Count(me,"Damage"),san=Count(me,"Sanity")-Count(me,"Horror");
        int actions=Count(me,"Actions"),clues=Count(me,"Clues");
        if(hp<=0 || san<=0)return null;
        var inv=CardRaw(me);var effects=Part(inv,"modifiers");
        bool trace=System.Environment.GetEnvironmentVariable("ARKHAM_COMPANION_TRACE")=="1";
        void Observe(string rule,bool choose,string basis){
            if(trace)GD.Print($"COMPANION_TEMPO policy={rule} usable={choose} hp={hp} san={san} actions={actions} {basis}");
        }
        TableAdvice Choose(int i,string rule,string why){
            if(trace)GD.Print($"COMPANION_APPROACH phase={rule} hp={hp} sanity={san} actions={actions} pick={ActionId(i)} {why}");
            return new(stage,0,clues,0,ready.Length>0,new[]{new Advice(ActionId(i),158,why)});
        }
        if(stage=="01109" && tag=="PlayerWindowChooseOne" && area=="01112" && ready.Length==0 &&
           actions>=2 && clues>0 && Count(location,"Clues")==0){
            int goal=Convert.ToInt32(Call(table,"ActClueCost",model,Property(model,"Act")));
            var rooms=Items(model,"Locations");
            var attic=rooms.FirstOrDefault(x=>Code(x)=="01113");
            var cellar=rooms.FirstOrDefault(x=>Code(x)=="01114");
            int enter=Ability("01113",104);
            if(goal==clues+1 && enter>=0 && attic!=null && cellar!=null &&
               Convert.ToBoolean(Call(model,"Revealed",cellar)) && Count(cellar,"Clues")==0 &&
               !Convert.ToBoolean(Call(model,"Revealed",attic))){
                var enemies=Items(model,"Enemies").Where(e=>!PublicFlag(e,"exhausted") &&
                    Str(Part(CardRaw(e),"placement"),"tag")=="AtLocation" &&
                    Str(Part(CardRaw(e),"placement"),"contents")==Value(attic,"Id")).ToArray();
                if(enemies.Length==1 && Code(enemies[0])=="01118"){
                    int hit=Number(CardRaw(enemies[0]),"healthDamage")??0;
                    int fear=Number(CardRaw(enemies[0]),"sanityDamage")??0;
                    int evade=Count(enemies[0],"EnemyEvade");
                    // Count a missed evade and the entry horror before comparing
                    // another round of preparation. Don't promise a future clue.
                    var recent=Part(inv,"actionsTaken");
                    bool arrived=recent.ValueKind==JsonValueKind.Array && recent.EnumerateArray().Any(row=>
                        row.ValueKind==JsonValueKind.Array && row.EnumerateArray().Any(v=>v.ValueKind==JsonValueKind.String && v.GetString()=="Move"));
                    // Only intervene on arrival. A fresh turn with charged assets
                    // offers preparation lines different from a depleted kit.
                    bool prepared=PublicItems(model,"AssetsOf",me).Any(asset=>
                        (Code(asset)=="01060" && Tokens(asset,"Charge")>0) ||
                        (Code(asset)=="60233" && Tokens(asset,"Secret")>=4));
                    bool safe=arrived && !prepared && actions>=2+FirstActionSurcharge(inv,"Move") && hp>hit && san>fear+1 &&
                        Stat("agility")>evade && !ContainsTag(effects,"CannotTakeAction") &&
                        !ContainsTag(effects,"CannotEvade");
                    Observe("attictempo",safe,$"arrived={arrived} prepared={prepared} missing=1 attack={hit}/{fear} evade={evade}");
                    if(safe)return Choose(enter,"attictempo","还差一条线索，走廊和地窖都已查空。现在进阁楼还能试着躲开食肉者，算上进场恐惧也能承受一次失手。揭示后再决定怎样调查。");
                }
            }
            return null;
        }
        if(ready.Length==0)return null;
        var owned=PublicItems(model,"AssetsOf",me);
        object Asset(string code)=>owned.FirstOrDefault(x=>Code(x)==code);
        int Tokens(object card,string type){
            var ar=Part(CardRaw(card),"tokens");
            return ar.ValueKind==JsonValueKind.Array?ar.EnumerateArray().Where(x=>x[0].GetString()==type).Sum(x=>x[1].GetInt32()):0;
        }
        var hand=((IEnumerable<(string Id,string Code)>)Call(model,"Hand",me))
            .Select(h=>(h.Id,Code:Gathering.CoreCatalog.Normalize(h.Code))).ToArray();
        int Play(string code)=>At(c=>Value(c,"Tag")=="TargetLabel" &&
            hand.Any(h=>h.Code==code && h.Id==Value(c,"TargetId")) &&
            ContainsTag(Part(CardRaw(c),"messages"),"InitiatePlayCardWithWindows"));
        var lookup=table.GetType().Assembly.GetType("ArkhamUI.AiKnow").GetMethod("Icons",Flags);
        int Icons(string code,string skill)=>Convert.ToInt32(lookup.Invoke(null,new object[]{code,new[]{skill}}));
        var spell=Asset("01060");
        int charges=Tokens(spell,"Charge"),secrets=Tokens(Asset("60233"),"Secret");
        var priest=ready.FirstOrDefault(e=>Code(e)=="01116");
        int Life(object e)=>Count(e,"EnemyHealth")-Count(e,"Damage");
        if(tag=="ChooseOne" && Property(model,"InSkillTest") is true){
            var t=(JsonElement)Property(model,"SkillTest");
            if(Str(t,"step")!="CommitCardsFromHandToSkillTestStep" || Str(t,"action")!="Fight" ||
               Str(t,"investigator")!=Value(me,"Id") || Str(Part(t,"target"),"tag")!="EnemyTarget" ||
               Number(t,"modifiedSkillValue") is not int skill || Number(t,"modifiedDifficulty") is not int need ||
               skill>=need+4 || At(c=>Value(c,"Tag")=="StartSkillTestButton")<0)return null;
            var target=ready.FirstOrDefault(e=>Value(e,"Id")==Str(Part(t,"target"),"contents"));
            if(target==null)return null;
            var skills=TestSkills(t);
            if(skills.Length!=1)return null;
            var src=Part(t,"source");var args=Part(src,"contents");
            bool blade=false;
            if(Str(src,"tag")=="EventSource"){
                var game=(JsonElement)Property(model,"Game");
                var current=Part(Part(game,"events"),Str(src,"contents"));
                blade=Str(current,"cardCode").TrimStart('c')=="06201" ||
                    (effects.ValueKind==JsonValueKind.Array && effects.EnumerateArray().Any(m=>
                    Str(Part(Part(m,"card"),"contents"),"cardCode").TrimStart('c')=="06201" &&
                    Str(Part(m,"type"),"tag")=="AddSkillValue" && Str(Part(m,"type"),"contents")=="SkillWillpower"));
            }
            bool small=stage=="01109" && area!="01112" && blade && skills[0]=="SkillCombat" &&
                ready.Length==1 && Code(target) is "01160" or "01161" && Life(target)<=3 &&
                actions>=1 && hp>=3 && clues<3 && Count(location,"Clues")>0;
            int impact=blade?2:1;
            if(Str(src,"tag")=="AbilitySource" && args.ValueKind==JsonValueKind.Array && args.GetArrayLength()==2 &&
               Str(args[0],"tag")=="AssetSource"){
                string id=Str(args[0],"contents");
                if(spell!=null && id==Value(spell,"Id"))impact=2;
                var tome=owned.FirstOrDefault(x=>Code(x)=="07159" && Value(x,"Id")==id);
                if(tome!=null)impact=1+Tokens(tome,"Doom");
            }
            bool end=stage=="01110" && area=="01112" && Code(target)=="01116" &&
                Life(target)<=impact && secrets<2 && (hp<=4 || san<=4 || actions==0);
            if(!small && !end)return null;
            var used=((IEnumerable)Property(model,"CommittedCardIds")).Cast<object>().Select(Convert.ToString).ToHashSet();
            var faces=Items(model,"ChaosFaces").Select(o=>o.ToString()).ToArray();
            int ghouls=Items(model,"Enemies").Count(e=>Code(e) is "01116" or "01118" or "01119" or "01160" or "01161" &&
                Equals(Call(model,"LocationOf",e),Call(model,"LocationOf",me)));
            int Good(int value)=>DoorSuccess(faces,value-need,Math.Max(1,ghouls),Asset("01009")!=null);
            int currentCount=Good(skill),best=-1,gain=0;
            bool survives=end && hp>(Number(CardRaw(target),"healthDamage")??0) &&
                san>(Number(CardRaw(target),"sanityDamage")??0);
            string rule=small?"bladeicon":"lethalicon";
            foreach(var h in hand){
                if(used.Contains(h.Id) || (small && h.Code!="01035") ||
                   h.Code is "07032" or "05032" or "01065" or "06201" or "60233" or "07159")continue;
                int index=At(c=>Value(c,"Tag")=="TargetLabel" && Value(c,"TargetId")==h.Id &&
                    ContainsTag(Part(CardRaw(c),"messages"),"SkillTestCommitCard_"));
                if(index<0)continue;
                int n=Icons(h.Code,skills[0]);
                // Preserve medical support unless this single icon reaches
                // the -4 face in an early, non-boss fight.
                if(small && skill+n<need+4)continue;
                // Keep a future play at +3 if the counterattack is survivable.
                // When a miss is lethal, the last covered face is still valuable.
                if(survives && skill>=need+3 && actions>0)continue;
                if(n>gain && Good(skill+n)>currentCount){best=index;gain=n;}
            }
            Observe(rule,best>=0,$"value={skill}/{need} bonus={gain} directFaces={currentCount}/{Good(skill+gain)}");
            if(best>=0)return Choose(best,rule,(small?"利刃命中就能清敌，留一动调查。":"这一击能结束战斗，失手可能遭到反击。")+
                $"投入图标把 {skill} 对 {need} 提到 {skill+gain} 对 {need}，多覆盖 {Good(skill+gain)-currentCount} 枚直接通过的标记。");
            return null;
        }
        if(stage!="01110" || tag!="PlayerWindowChooseOne" || area!="01112" || priest==null ||
           actions<=0 || actions>3 || Asset("01117")!=null || secrets>=4 || Ability("60233",4)>=0 ||
           Ability("01116",100)<0)return null;
        int move=Ability("01115",104);
        int travel=1+FirstActionSurcharge(inv,"Move");
        int exit=travel+1+FirstActionSurcharge(inv,"Resign");
        int hitSum=ready.Sum(e=>Number(CardRaw(e),"healthDamage")??0);
        int fearSum=ready.Sum(e=>Number(CardRaw(e),"sanityDamage")??0);
        int buffer=owned.Sum(a=>Math.Max(0,(Number(CardRaw(a),"health")??0)-Count(a,"Damage")));
        bool canLeave=move>=0 && actions>=exit && hp>hitSum && san>fearSum &&
            !ContainsTag(effects,"CannotResign") && !ContainsTag(effects,"CannotTakeAction");
        int life=Life(priest),fight=Count(priest,"EnemyFight");
        int attack=Ability("07159",1),cast=Ability("01060",1),razor=Play("06201");
        int marks=owned.Where(t=>Code(t)=="07159" && !PublicFlag(t,"exhausted")).Select(t=>Tokens(t,"Doom")).DefaultIfEmpty(0).Max();
        int tomeHit=attack<0?0:Math.Min(4,marks+2);
        int aim=Stat("willpower")+hand.Sum(h=>Icons(h.Code,"SkillWillpower"));
        bool focus=ContainsTag(effects,"UseSkillInPlaceOf") || Play("01036")>=0;
        int basic=(focus?Stat("intellect"):Stat("combat"))+hand.Sum(h=>Icons(h.Code,focus?"SkillIntellect":"SkillCombat"));
        int cuts=Math.Max(0,actions-FirstActionSurcharge(inv,"Fight"));
        int casts=cast<0?0:Math.Min(charges,cuts);
        int ceiling=tomeHit+cuts+Math.Min(cuts,casts+(razor>=0?1:0));
        // Retain a legal damage cancellation for the trip after a failed hit.
        // Only rely on it against one attacker and with enough sanity for the horror.
        if(ready.Length==1 && move>=0 && actions>=exit && hp<=hitSum && san>fearSum &&
           life<=3 && attack<0 && razor<0 && secrets==0 && hand.Any(h=>h.Code=="05032") &&
           !owned.Any(a=>(Number(CardRaw(a),"health")??0)>Count(a,"Damage")) &&
           !ContainsTag(effects,"CannotPlay") && !ContainsTag(effects,"CannotPlayEvents") &&
           !ContainsTag(effects,"CannotTriggerAbility") && !ContainsTag(effects,"CannotTakeAction") &&
           !ContainsTag(effects,"CannotResign")){
            bool close=(life==1 && basic>=fight+1) ||
                (cast>=0 && charges>0 && life<=2 && aim>=fight+1);
            Observe("denyretreat",!close,$"life={life} bestSpell={aim} travel={travel} horror={fearSum}");
            if(!close)return Choose(move,"denyretreat","有《否决存在》可抵消祭司的借机伤害，理智足够承受恐惧。把余下行动留给进客厅和撤退，避免耗掉保命图标。");
        }
        // Two complementary attacks with disjoint icons. Spend the single
        // charge before adding doom if retreat cannot absorb the attacks.
        if(!canLeave && ready.Length>1 && life==5 && hp>2 && san>2 && actions>=2 && charges==1 &&
           cast>=0 && attack>=0 && marks>=1 && aim>=fight+1 && Stat("intellect")+marks+1>=fight+2 &&
           secrets==0 && cuts>=1 && razor<0 && !hand.Any(h=>h.Code=="07032")){
            Observe("spellsequence",true,$"will={aim} book={tomeHit} travel={travel}");
            return Choose(cast,"spellsequence","承受不起所有借机攻击。先用最后一次皱缩术争取两伤，保留就绪的典籍，结算后再评估能否补足三伤。");
        }
        if(!canLeave || secrets>=2 || Play("60233")>=0 || razor>=0 && life<=2)return null;
        bool risk=hp-hitSum<=2 || san-fearSum<=2;
        if(!risk)return null;
        string phase="";string basis="";
        if(ready.Length>1 && life>=4 && hp+buffer-hitSum<=1 && razor<0){
            bool supported=tomeHit>0 && ((cast>=0 && aim>=fight+1 && (tomeHit>=3 || aim>=fight+2 && casts>=2)) ||
                focus && Stat("intellect")>=fight+1 && tomeHit+cuts>=life);
            if(!supported){
                phase="crowdedexit";
                basis="同时被多个敌人缠住，失手反击后承受不起移动代价，现有连击把握不足。";
            }
        } else if(attack<0 && actions==exit && life>=3 && (ceiling<life || !focus && aim<=fight)){
            phase="lastdoor";basis="再试一次就会用掉本轮撤退所需的行动，眼下没有可靠的收尾路线。";
        } else if(attack<0 && life>=3 && cast<0 && razor<0 && Play("01060")>=0 &&
                  !focus && basic<fight+2 && hp<=2*hitSum && actions<=3){
            phase="equiprisk";basis="现在部署皱缩术就会挨打，还要连续命中两次。";
        } else if(attack<0 && life<=2 && actions==exit && razor<0 &&
                  (life==2 && (cast<0 || aim<fight) && basic<=fight || life==1 && basic<fight && (cast<0 || aim<fight))){
            phase="weakfinish";basis="补刀的检定或伤害不足，反击后可能走不出去。";
        }
        Observe("doorcheck",phase.Length>0,$"life={life} damage={hitSum}/{fearSum} cost={exit} maximum={ceiling} will={aim} basic={basic} reason={phase}");
        if(phase.Length>0)return Choose(move,phase,basis+$"进客厅预计承受 {hitSum} 伤、{fearSum} 恐惧，移动后还剩 {actions-travel} 动，届时再选谈判、攻击或撤退。");
        return null;
    }
}
