using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using Godot;

namespace LocalCompanion;
public static partial class Companion
{
    // One real menu, one proposal. The commit decision is made only after entering the skill test.
    private static object ClueValue19(object model, object[] choices, object baseline, string seq, string roundText, out string reason)
    {
        reason=null;
        var me=Property(model,"Me");var here=Property(model,"MyLocation");
        string Code(object o)=>Value(o,"Code").TrimStart('c');
        string question=Value(model,"QuestionTag"),stage=Code(Property(model,"Act"));
        if(me==null || here==null || question is not ("PlayerWindowChooseOne" or "ChooseOne") ||
           roster.Length!=1 || Items(model,"Investigators").Length!=1 || Code(me)!="01002" ||
           Value(model,"Difficulty")!="Standard" || stage is not ("01109" or "01110") ||
           Str((JsonElement)Property(model,"Scenario"),"id").TrimStart('c')!="01104")return baseline;
        int Count(object a,string name)=>Convert.ToInt32(Call(model,name,a));
        int b=Array.IndexOf(choices,baseline),cl=Count(me,"Clues"),act=Count(me,"Actions");
        string place=Code(here);
        if(stage=="01110"){
            // One horror cancellation, one engaged attacker and enough remaining actions for move + resign.
            if(question!="PlayerWindowChooseOne" || place!="01112" || act<2 || act>3 ||
               Count(me,"Sanity")-Count(me,"Horror")>2 || Count(me,"Health")-Count(me,"Damage")<=2)return baseline;
            var foes=PublicItems(model,"EngagedWith",me).Where(t=>!PublicFlag(t,"exhausted")).ToArray();
            if(foes.Length!=1 || Code(foes[0])!="01116" || Count(foes[0],"Damage")!=4 ||
               !Items(model,"Treacheries").Any(t=>Code(t)=="01098" && Str(Part(CardRaw(t),"placement"),"contents")==Value(me,"Id")))return baseline;
            var inv=CardRaw(me);var effects=Part(inv,"modifiers");
            if(act<2+FirstActionSurcharge(inv,"Move")+FirstActionSurcharge(inv,"Resign") ||
               new[]{"CannotPlay","CannotPlayEvents","CannotTriggerAbility","CannotTakeAction","CannotResign","UseSkillInPlaceOf"}.Any(tag=>ContainsTag(effects,tag)))return baseline;
            var reserve=((IEnumerable<(string Id,string Code)>)Call(model,"Hand",me)).Select(t=>(t.Id,Code:Gathering.CoreCatalog.Normalize(t.Code))).ToArray();
            if(reserve.Count(t=>t.Code=="05032")!=1 || reserve.Any(t=>!Learned13.Icons.ContainsKey(t.Code) ||
                (t.Code!="05032" && Learned13.Icons[t.Code][1]>0)) ||
                PublicItems(model,"AssetsOf",me).Any(t=>Code(t) is "08083" or "01117" or "60233"))return baseline;
            int FindAbility(string c,int key)=>Array.FindIndex(choices,t=>Property(t,"Enabled")is true &&
                Number(Part(CardRaw(t),"ability"),"index")==key && Str(Part(CardRaw(t),"ability"),"cardCode").TrimStart('c')==c);
            int exit=FindAbility("01115",104);
            if(b<0 || exit<0 || b!=FindAbility("01060",1) || FindAbility("07159",1)>=0 || FindAbility("60233",4)>=0 ||
               choices.Any(t=>Property(t,"Enabled") is true && reserve.Any(h=>(h.Code is "01036" or "06201") && h.Id==Value(t,"TargetId"))))return baseline;
            int life=Count(me,"Health")-Count(me,"Damage"),calm=Count(me,"Sanity")-Count(me,"Horror");
            reason="祭司只剩一血，但恶灵附身压低意志。投入最后一张否决也只有 3 对 4。先去客厅，保留取消恐惧的机会。";
            if(System.Environment.GetEnvironmentVariable("ARKHAM_COMPANION_TRACE")=="1"){
                GD.Print($"COMPANION_CLUESCORE seq={seq} hash={ClueWeights19.Digest} family=reserve base={ActionId(b)} pick={ActionId(exit)} kind=parlor gate=denyHorror slots={b},{exit} edge=-1 dir=0 q=0,0,0,0 votes=0,0,0,0 x={life},{calm},{act},4");
                GD.Print($"COMPANION_APPROACH phase=cluevalue base={ActionId(b)} pick={ActionId(exit)} seq={seq} kind=parlor gate=denyHorror gain=0 {reason}");
            }
            return choices[exit];
        }

        bool commit=question=="ChooseOne";
        if(b<0 || cl is not (1 or 2) || place is not ("01113" or "01114") ||
           Count(here,"Clues")<1 || !int.TryParse(roundText,out int round))return baseline;
        int hp=Count(me,"Health")-Count(me,"Damage"),san=Count(me,"Sanity")-Count(me,"Horror"),cash=Count(me,"Resources");
        if(commit){
            if(place!="01114" || cl!=2 || Value(baseline,"Tag")!="StartSkillTestButton")return baseline;
            var test=(JsonElement)Property(model,"SkillTest");
            var cards=Part(test,"committedCards");
            if(Str(test,"step")!="CommitCardsFromHandToSkillTestStep" || Str(test,"action")!="Investigate" ||
               Str(test,"investigator")!=Value(me,"Id") || Str(Part(test,"type"),"contents")!="SkillIntellect" ||
               (cards.ValueKind==JsonValueKind.Object && cards.EnumerateObject().Any()))return baseline;
        }else if(act<1 || act>3 || (cl==1 && (act!=1 || place!="01113" || hp>2)))return baseline;
        var hand=((IEnumerable<(string Id,string Code)>)Call(model,"Hand",me)).Select(t=>(t.Id,Code:Gathering.CoreCatalog.Normalize(t.Code))).ToArray();
        if(hand.Any(t=>!Learned13.Icons.ContainsKey(t.Code)))return baseline;
        int Find(Func<object,bool> test)=>Array.FindIndex(choices,z=>Property(z,"Enabled") is true && test(z));
        int Card(string c,string op)=>Find(z=>Value(z,"Tag")=="TargetLabel" && hand.Any(t=>t.Id==Value(z,"TargetId") && t.Code==c)
                        && ContainsTag(Part(CardRaw(z),"messages"),op));
        int Ability(string c,int index)=>Find(z=>{
            var a=Part(CardRaw(z),"ability");
            return Number(a,"index")==index && Str(a,"cardCode").TrimStart('c')==c;
        });
        var engaged=PublicItems(model,"EngagedWith",me);
        if(engaged.Any()){
            if(commit || place!="01114" || cl!=2 || act<2 || engaged.Length!=1 || Code(engaged[0])!="01119" ||
               PublicFlag(engaged[0],"exhausted") || b!=Ability("01119",101) || !hand.Any(t=>t.Code=="07032"))return baseline;
            int wounds=Count(engaged[0],"Damage"),razor=Card("06201","InitiatePlayCardWithWindows");
            if(wounds<1 || wounds>=4 || razor<0 ||
               !Items(model,"Treacheries").Any(t=>Code(t)=="01168" && Str(Part(CardRaw(t),"placement"),"contents")==Value(here,"Id")) ||
               Items(model,"Treacheries").Any(t=>Code(t)=="01098" && Str(Part(CardRaw(t),"placement"),"contents")==Value(me,"Id")))return baseline;
            reason="冰封食尸鬼剩余生命不超过三点。先用幽灵利刃争取清敌，把允诺力量留给迷雾中的调查。";
            if(System.Environment.GetEnvironmentVariable("ARKHAM_COMPANION_TRACE")=="1"){
                GD.Print($"COMPANION_CLUESCORE seq={seq} hash={ClueWeights19.Digest} family=ice base={ActionId(b)} pick={ActionId(razor)} kind=razor gate=savePromise slots={b},{razor} edge=-1 dir=0 q=0,0,0,0 votes=0,0,0,0 x={hp},{san},{act},{wounds}");
                GD.Print($"COMPANION_APPROACH phase=cluevalue base={ActionId(b)} pick={ActionId(razor)} seq={seq} kind=razor gate=savePromise gain=0 {reason}");
            }
            return choices[razor];
        }
        int alt=-1;string item="",original="",family;
        if(commit){
            family="commit";
            foreach(var c in new[]{"01008","01039","01065","01093"}){
                if(c=="01093" && act!=0)continue;
                alt=Card(c,"SkillTestCommitCard_");if(alt>=0){item=c;break;}
            }
        }else if(cl==1){
            if(Ability(place,103)!=b)return baseline;
            family="life";alt=Card("08083","InitiatePlayCardWithWindows");
        }else{
            family="progress";
            alt=Ability(place,103);
            if(b==alt)return baseline;
            if(Value(baseline,"Tag")=="ComponentLabel")original="ComponentLabel";
            else if(b==Ability("01112",104))original="move";
            else foreach(string c in new[]{"01008","01060","07159","60233","01035","01031","02272","08083"}){
                if(Card(c,"InitiatePlayCardWithWindows")==b){original=c;break;}
            }
            if(original=="")return baseline;
        }
        if(alt<0 || alt==b)return baseline;
        var assets=PublicItems(model,"AssetsOf",me);
        bool Has(string c)=>assets.Any(t=>Code(t)==c);
        bool Hold(string c)=>hand.Any(t=>t.Code==c);
        int Tokens(object a,string key){
            var tok=Part(CardRaw(a),"tokens");
            return tok.ValueKind==JsonValueKind.Array?tok.EnumerateArray().Where(z=>z[0].GetString()==key).Sum(z=>z[1].GetInt32()):0;
        }
        int B(bool v)=>v?1:0;
        var actions=Part(CardRaw(me),"actionsTaken");var spent=Part(CardRaw(me),"usedAdditionalActions");
        bool Used(string name)=>actions.ValueKind==JsonValueKind.Array && actions.EnumerateArray().Any(z=>z.ValueKind==JsonValueKind.Array &&
                   z.EnumerateArray().Any(t=>t.ValueKind==JsonValueKind.String && t.GetString()==name));
        bool used=spent.ValueKind==JsonValueKind.Array && spent.GetRawText().Contains("\"Tome\"");
        var trouble=Items(model,"Treacheries");
        int fog=trouble.Count(t=>Code(t)=="01168" && Str(Part(CardRaw(t),"placement"),"contents")==Value(here,"Id"));
        bool burden=trouble.Any(t=>Code(t)=="01098" && Str(Part(CardRaw(t),"placement"),"contents")==Value(me,"Id"));
        bool book=assets.Any(t=>Code(t)=="07159" && !PublicFlag(t,"exhausted"));
        bool spell=assets.Any(t=>Code(t)=="01060" && Tokens(t,"Charge")>0);
        int secrets=assets.Where(t=>Code(t)=="60233").Sum(t=>Tokens(t,"Secret"));
        int ready=B(book)+B(spell)+B(secrets>=4);
        bool armed=ready>0,two=ready>=2,shield=assets.Any(t=>Code(t) is ("08083" or "02272") && Tokens(t,"Damage")==0);
        bool full=assets.Count(t=>Code(t) is "07159" or "01031" or "01035" or "01009" or "60233")>=(Has("01008")?4:2);
        int intel=hand.Where(t=>t.Code!="07032").Sum(t=>Learned13.Icons[t.Code][0]);
        int icons=commit?Learned13.Icons[item][0]:0,excess=Math.Max(0,Math.Min(4,intel-icons));
        bool fight=Hold("07159") || Hold("01060") || Hold("06201");
        var rooms=Items(model,"Locations");
        var cellar=rooms.FirstOrDefault(t=>Code(t)=="01114");var hall=rooms.FirstOrDefault(t=>Code(t)=="01112");
        bool visit=cellar==null || !IsRevealed(model,cellar);
        bool risk=hall!=null && Items(model,"Enemies").Any(t=>!PublicFlag(t,"exhausted") &&
                   Convert.ToString(Call(model,"LocationOf",t))==Value(hall,"Id"));
        bool last=act==(commit?0:1),searched=Used("Investigate"),evaded=Used("Evade"),weak=Has("01009");
        bool bag=original=="01008",equip=original is "01060" or "07159" or "60233",protect=original is "02272" or "08083" or "01035";
        bool study=original=="01031",economy=original=="ComponentLabel",leave=original=="move";
        int[] x={
            Math.Min(5,hp),Math.Min(9,san),Math.Min(7,cash),act,Math.Min(8,round),Math.Min(8,hand.Length),Math.Min(2,Count(here,"Clues")),B(place=="01113"),
            fog,B(burden),B(used),B(searched),B(evaded),B(last),
            B(book),B(spell),Math.Min(6,secrets),B(armed),B(two),B(shield),B(Has("08083")),B(weak),B(full),B(Hold("08083")),B(Hold("02272")),B(Hold("05032")),B(fight),B(Hold("06201")),
            Math.Min(5,intel),B(Hold("07032")),B(Hold("01093")),B(intel>=2),excess,B(armed && fight),B(visit),B(risk),
            B(bag),B(equip),B(protect),B(study),B(economy),B(leave),B(item=="01008"),B(item=="01065"),B(item=="01093"),icons,
            B(last && armed),B(last && intel>=2),B(cash<=2),B(last && fog>0)
        };
        var fit=ClueWeights19.Fit;
        int[] votes=new int[4];double[] q=new double[4];
        if(family!="life")for(int l=0;l<4;l++){
            foreach(var w in fit[l]){
                if(w.Length!=x.Length+1)throw new InvalidOperationException("clue inputs");
                double y=w[0];for(int i=0;i<x.Length;i++)y+=x[i]*w[i+1];
                if(!double.IsFinite(y))return baseline;
                if(y>1e-10)votes[l]++;
                q[l]+=y;
            }
            q[l]/=fit[l].Length;
        }
        int draw=Find(z=>Str(Part(CardRaw(z),"component"),"tag")=="InvestigatorDeckComponent");
        var attic=rooms.FirstOrDefault(t=>Code(t)=="01113");
        bool emptyAttic=attic!=null && IsRevealed(model,attic) && Count(attic,"Clues")==0;
        (bool,string,int) Stay(string why)=>(false,why,-1);
        (bool,string,int) Decide(){
            if(family=="life"){
                if(hp==2 && san>=3 && visit && armed && !(shield || Has("08083") || evaded || weak || risk))return (true,"beforeCellar",-1);
                return Stay("lifeReserve");
            }
            if(hp<2 || san<3 || weak || risk)return Stay("defense");
            if(commit){
                if(fog>0 || burden || evaded || !armed || icons<2)return Stay("protect");
                if(item=="01008" && full)return Stay("slots");
                if(item=="01093" && (hp<3 || san<4 || !(excess>0 || two || Hold("08083") || shield || Hold("02272"))))return Stay("wild");
                if(last && q[1]>=.05 && votes[1]>=72 && q[3]>=0)return (true,"commitNow",1);
                return Stay("hold");
            }
            if(study && fog>0 && searched && last && hp==2 && armed && place=="01114" && !evaded && !Has("08083") && !shield){
                int ally=Card("08083","InitiatePlayCardWithWindows");
                if(ally>=0){family="care";alt=ally;return (true,"afterMiss",-1);}
            }
            if(leave && fog>0 && burden && act>=2 && hp>=3 && armed && !evaded && intel<=1 && !Hold("07032") &&
               emptyAttic && draw>=0 && !Used("Draw") && hand.Length<7){
                family="prepare";alt=draw;return (true,"findIcons",-1);
            }
            if(place=="01113" || hp<=2 || evaded || !armed || protect || equip)return Stay("setup");
            if(fog>0){
                if(last && leave && intel>=4 && !burden && shield && q[0]>-.04)return (true,"fogExit",-1);
                return Stay("fog");
            }
            if(searched || (burden && !(two && economy && act>=2)) || leave)return Stay("recover");
            if(bag && full && !two)return Stay("hands");
            if(q[0]<=-.03 || votes[0]<40)return Stay("outcomeRisk");
            if(last && (bag || economy) && q[2]>=.30 && votes[2]>=76)return (true,"lastSearch",2);
            if(two && economy && act>=2 && q[0]>=.015 && votes[0]>=60 && q[2]>=.06)return (true,"avoidDelay",2);
            if((bag || economy || study) && q[0]>=.075 && votes[0]>=70)return (true,"advance",0);
            return Stay("retain");
        }
        var (change,gate,edge)=Decide();
        int selected=change?alt:b;
        string kind=!change?"retain":commit?"commit":(family=="life" || family=="care")?"student":family=="prepare"?"draw":"investigate";
        bool trace=System.Environment.GetEnvironmentVariable("ARKHAM_COMPANION_TRACE")=="1";
        string F(double z)=>z.ToString("F10",CultureInfo.InvariantCulture);
        if(trace)GD.Print($"COMPANION_CLUESCORE seq={seq} hash={ClueWeights19.Digest} family={family} base={ActionId(b)} pick={ActionId(selected)} kind={kind} gate={gate} slots={b},{alt} edge={edge} dir={B(edge>=0)} q={string.Join(",",q.Select(F))} votes={string.Join(",",votes)} x={string.Join(",",x)}");
        if(!change)return baseline;
        reason=gate switch{
            "beforeCellar"=>"还要去地窖，当前只有两点生命且没有人能分担伤害。最后一动先出医学生。",
            "afterMiss"=>"刚调查过，仍缺一条线索。只剩两血和最后一动，先用医学生治疗并准备承伤。",
            "findIcons"=>"阁楼已没有线索。迷雾和恶灵附身同时生效，先抽一张找知识图标，避免来回走动再受伤。",
            "fogExit"=>"还差一条线索。手里有足够的知识图标，还有防护，回走廊前先调查一次。",
            "commitNow"=>"这是本轮最后一次普通调查，投入两枚图标争取拿齐线索，保留场上的攻击手段。",
            _=>$"还差一条线索，剩 {act} 动，已有攻击手段。先调查地窖，等检定开始再选投入的牌。"
        };
        if(trace)GD.Print($"COMPANION_APPROACH phase=cluevalue base={ActionId(b)} pick={ActionId(selected)} seq={seq} kind={kind} gate={gate} gain={F(edge<0?0:q[edge])} {reason}");
        return choices[selected];
    }
}

