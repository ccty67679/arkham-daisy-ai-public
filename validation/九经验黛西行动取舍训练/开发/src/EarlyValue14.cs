using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using Godot;

namespace LocalCompanion;
public static partial class Companion
{
    // Only current public decisions. No simulated draws, seed, campaign ID or future menu.
    private static object EarlyValue14(object model, object[] choices, object baseline, string sequence, out string explanation)
    {
        explanation = null;
        string Code(object t) => Value(t,"Code").TrimStart('c');
        var me=Property(model,"Me");
        var here=Property(model,"MyLocation");
        string stage=Code(Property(model,"Act")), loc=Code(here);
        if(roster.Length!=1 || Code(me)!="01002" || here==null || Items(model,"Investigators").Length!=1 ||
           Value(model,"QuestionTag")!="PlayerWindowChooseOne" || Value(model,"Difficulty")!="Standard" ||
           stage is not ("01109" or "01110") || loc is not ("01112" or "01113" or "01114") ||
           Str((JsonElement)Property(model,"Scenario"),"id").TrimStart('c')!="01104") return baseline;
        int Count(object t,string key)=>Convert.ToInt32(Call(model,key,t));
        int idx=Array.IndexOf(choices,baseline), n=Count(me,"Actions");
        if(idx<0 || n<1 || n>3)return baseline;
        var ready=PublicItems(model,"EngagedWith",me).Where(t=>!PublicFlag(t,"exhausted")).ToArray();
        var raw=CardRaw(me);var mods=Part(raw,"modifiers");
        bool active=ContainsTag(mods,"UseSkillInPlaceOf");
        int Find(Func<object,bool> f)=>Array.FindIndex(choices,c=>Property(c,"Enabled") is true && f(c));
        JsonElement AbilityOf(object t)=>Part(CardRaw(t),"ability");
        int Ability(string code,int index)=>Find(c=>{
            var a=AbilityOf(c);
            return Str(a,"cardCode").TrimStart('c')==code && Number(a,"index")==index;
        });
        var path=AbilityOf(baseline);
        string source=Str(path,"cardCode").TrimStart('c');
        int index=Number(path,"index")??-1;
        bool enter=index==104, dodge=index==101, basic=index==100, seeking=index==103;
        bool component=Value(baseline,"Tag")=="ComponentLabel";
        object foe=ready.FirstOrDefault(t=>Code(t)=="01116") ?? ready.FirstOrDefault();
        string enemy=foe==null?"":Code(foe);
        if(stage=="01110" && !(loc=="01112" && source=="01116" && basic && n>=2 && active && enemy=="01116"))return baseline;
        int hp=Count(me,"Health")-Count(me,"Damage"), san=Count(me,"Sanity")-Count(me,"Horror");
        int clues=Count(me,"Clues"), local=Count(here,"Clues");
        var owned=PublicItems(model,"AssetsOf",me);
        bool Has(string code)=>owned.Any(t=>Code(t)==code);
        var hand=((IEnumerable<(string Id,string Code)>)Call(model,"Hand",me)).Select(h=>(h.Id,Code:Gathering.CoreCatalog.Normalize(h.Code))).ToArray();
        if(hand.Any(h=>!Learned13.Icons.ContainsKey(h.Code)))return baseline;
        string Card(object choice)=>Value(choice,"Tag")=="TargetLabel"?
            hand.FirstOrDefault(h=>h.Id==Value(choice,"TargetId")).Code??"":"";
        int Play(string code)=>Find(c=>Card(c)==code && ContainsTag(Part(CardRaw(c),"messages"),"InitiatePlayCardWithWindows"));
        int hpEnemy=foe==null?0:Math.Max(0,Count(foe,"EnemyHealth")-Count(foe,"Damage"));
        int hit=ready.Sum(t=>Number(CardRaw(t),"healthDamage")??0), horror=ready.Sum(t=>Number(CardRaw(t),"sanityDamage")??0);
        int evade=foe==null?0:Count(foe,"EnemyEvade");
        int book=Ability("07159",1), cast=Ability("01060",1), knife=Play("06201"), focus=Play("01036"),
            clean=Ability("01098",1), exit=Ability("01115",104);
        string played=Card(baseline);
        var rooms=Items(model,"Locations").Where(t=>Code(t) is "01113" or "01114").ToArray();
        bool unarmed=!new[]{"01060","07159","60233","06201"}.Any(k=>Has(k)||hand.Any(h=>h.Code==k));
        var candidates=new List<(string Kind,int Id)>();
        void Consider(string k,int j){if(j>=0 && j!=idx)candidates.Add((k,j));}
        if(stage=="01110"){
            if(hpEnemy>=2 && hp>2 && san>2)Consider("exit",exit);
        }else if(ready.Length==1 && n>=2 && enemy is "01118" or "01119" or "01159" or "01160" or "01161"){
            if((dodge || basic) && source==enemy && !active){
                if(enemy!="01159" && book>=0)Consider("tome",book);
                else if(enemy!="01159" && knife>=0)Consider("razor",knife);
                else if(focus>=0)Consider("mind",focus);
                else if(enemy!="01159" && cast>=0)Consider("cast",cast);
                else if(dodge && enemy=="01160")Consider("fight",Ability(enemy,100));
                if(enemy!="01159" && focus<0 && book<0 && cast<0 && knife<0){
                    int put=Play("07159");
                    if(put>=0)Consider("book",put);else Consider("spell",Play("01060"));
                }
            }else if(enemy!="01159" && source=="60233" && index==4)Consider("keep",knife);
        }else if(ready.Length==0 && clues<3){
            if(clean>=0 && n>=2)Consider("clean",clean);
            else if(local>0 && loc!="01112" && (component || played is "01008" or "01035" or "01031" or "02272" || (enter && source=="01112")))
                Consider("invest",Ability(loc,103));
            if(loc=="01112" && n<=2 && clues==0 && enter && source is "01113" or "01114" && unarmed &&
               rooms.Length==2 && rooms.All(t=>!IsRevealed(model,t))){
                int study=Play("01031");
                if(study>=0)Consider("study",study);
                else Consider("draw",Find(c=>Str(Part(CardRaw(c),"component"),"tag")=="InvestigatorDeckComponent"));
            }
        }
        if(candidates.Count==0)return baseline;
        int Token(object card,string token){
            var list=Part(CardRaw(card),"tokens");
            return list.ValueKind==JsonValueKind.Array?list.EnumerateArray().Where(x=>x[0].GetString()==token).Sum(x=>x[1].GetInt32()):0;
        }
        int secrets=owned.Where(t=>Code(t)=="60233").Sum(t=>Token(t,"Secret"));
        int charges=owned.Where(t=>Code(t)=="01060").Sum(t=>Token(t,"Charge"));
        int mark=owned.Where(t=>Code(t)=="07159" && !PublicFlag(t,"exhausted")).Select(t=>Token(t,"Doom")).DefaultIfEmpty(0).Max();
        int tome=book>=0?Math.Min(4,mark+2):0;
        int Icon(int i)=>Math.Min(4,hand.Where(h=>h.Code!="07032").Sum(h=>Learned13.Icons[h.Code][i]));
        bool pressure=Items(model,"Enemies").Any(t=>{
            var placement=Part(CardRaw(t),"placement");
            return !PublicFlag(t,"exhausted") && Str(placement,"tag")=="AtLocation" &&
                rooms.Any(y=>Str(placement,"contents")==Value(y,"Id"));
        });
        bool dark=IsRevealed(model,here) && Count(here,"Shroud")>(loc=="01114"?4:1);
        int fightTax=FirstActionSurcharge(raw,"Fight"),exitTax=FirstActionSurcharge(raw,"Move")+FirstActionSurcharge(raw,"Resign");
        bool blocked=ContainsTag(mods,"CannotResign") || ContainsTag(mods,"CannotTakeAction");
        var past=Part(raw,"actionsTaken");
        bool drew=past.ValueKind==JsonValueKind.Array && past.EnumerateArray().Any(t=>t.ValueKind==JsonValueKind.Array &&
            t.EnumerateArray().Any(x=>x.ValueKind==JsonValueKind.String && x.GetString()=="Draw"));
        bool searched=false;
        if(past.ValueKind==JsonValueKind.Array)foreach(var row in past.EnumerateArray()){
            if(row.ValueKind!=JsonValueKind.Array)continue;
            if(row.EnumerateArray().Any(t=>t.ValueKind==JsonValueKind.String && t.GetString()=="Move"))searched=false;
            if(row.EnumerateArray().Any(t=>t.ValueKind==JsonValueKind.String && t.GetString()=="Investigate"))searched=true;
        }
        bool reach=exit>=0 && hp>hit && san>horror && n>=2;
        bool promise=hand.Any(t=>t.Code=="07032");
        int B(bool yes)=>yes?1:0;
        int[] state={
          Math.Min(5,hp),Math.Min(7,san),n,Math.Min(3,clues),Math.Min(2,local),Math.Min(5,Count(me,"Resources")),Math.Min(7,hand.Length),
          B(loc=="01114"),B(loc=="01113"),B(dark),B(clean>=0),B(Has("01009")),B(active),
          hpEnemy,hit,horror,evade,B(ready.Length>1),B(hp>hit+2 && san>horror+2),B(n==1),B(clues==2),
          Math.Min(6,secrets),Math.Min(4,charges),tome,B(knife>=0),B(focus>=0),B(hand.Any(t=>t.Code=="05032")),
          B(hand.Any(t=>t.Code=="01039")),B(Play("08083")>=0),B(Has("08083") || Has("01117")),
          Icon(0),Icon(1),Icon(2),Icon(3),B(enter),B(dodge),B(seeking),B(played=="01008"),B(component),
          B(clean>=0 && n>=3 && ready.Length==0),B(local>0 && clues<3),B(tome>=2 && n>=2),B(reach),B(pressure),B(unarmed),
          B(Play("01031")>=0),B(Play("07159")>=0 || Play("01060")>=0),B(hp<=2*hit || san<=2*horror),B(clues>=3),
          B(hand.Any(t=>t.Code=="01065")),B(enemy=="01160"),B(enemy=="01159"),B(enemy=="01161"),B(enemy=="01119"),B(enemy=="01118"),
          fightTax,exitTax,B(drew),B(blocked),B(promise),B(searched)
        };
        if(state.Length!=EarlyWeights.StateCount)throw new InvalidOperationException("Feature size");
        string Guard(string k){
            if((k is "clean" or "invest") && (Count(me,"Resources")==0 || (component && Count(me,"Resources")<2)))return "reserve";
            if(k=="clean" && n<3)return "budget";
            if(k=="clean" && ((enter && loc=="01112" && clues>0) || (clues==2 && local>0)))return "tempo";
            if(k=="clean" && (seeking || played=="01008" || (enter && loc=="01114" && (dark || clues==2))))return "tempo";
            if(k=="invest" && (clues>=3 || local==0))return "budget";
            if(k=="invest" && component && (dark || (n==1 && clues!=2)))return "setup";
            if(k=="invest" && (played=="01008" || searched || (dark && Icon(0)<2)))return "tempo";
            if(k is "draw" or "study" && (drew || pressure || hp<=2))return "setup";
            if(k is "spell" or "book"){
                if(hp<=hit+1 || san<=horror+1)return "health";
                if(n<2+fightTax || hpEnemy>2)return "budget";
                if(k=="spell" && !promise && Icon(1)<2 && (hp<=2*hit+1 || san<=2*horror+1))return "retry";
            }
            if(k is "tome" or "cast" or "razor" or "fight" or "mind" or "book" or "spell"){
                if(evade<=1 && clues>=3)return "easyEvade";
                if(ready.Length>1 || n<=fightTax)return "budget";
            }
            if(k=="keep" && hpEnemy<=3)return "sureDamage";
            if(k=="exit"){
                if(!reach || n<2+exitTax || blocked)return "noExit";
                if(ready.Length<=1 && (promise || secrets>=2))return "reserve";
                if(hpEnemy<n || Icon(0)>=2 || tome>=2)return "finish";
            }
            return "";
        }
        bool trace=System.Environment.GetEnvironmentVariable("ARKHAM_COMPANION_TRACE")=="1";
        string F(double a)=>a.ToString("F10",CultureInfo.InvariantCulture);
        int chosen=idx;double gain=0;string selected="";
        foreach(var (kind,option) in candidates){
            int k=Array.IndexOf(EarlyWeights.Kinds,kind);
            var x=new int[state.Length+EarlyWeights.Kinds.Length+3];
            state.CopyTo(x,0);x[state.Length+k]=1;
            bool canLeave=kind=="exit" && reach && tome==0;
            x[^3]=B((kind is "book" or "spell") && hpEnemy<=2 && n>=3 && hp>2*hit+1 && san>2*horror+1);
            x[^2]=B(canLeave && hpEnemy>n && Icon(0)<2);
            x[^1]=B(canLeave && ready.Length>1);
            double Estimate(double[] row){
                double y=row[0];for(int j=0;j<x.Length;j++)y+=x[j]*row[j+1];
                return Math.Clamp(y,0d,1d);
            }
            double q0=0,q1=0;int votes=0;
            foreach(var pair in EarlyWeights.Pairs){
                double a=Estimate(pair[0]),b=Estimate(pair[1]);
                q0+=a;q1+=b;if(b>a)votes++;
            }
            q0/=EarlyWeights.Pairs.Length;q1/=EarlyWeights.Pairs.Length;
            if(!double.IsFinite(q0) || !double.IsFinite(q1))return baseline;
            string gate=Guard(kind);
            if(gate=="")gate=EarlyWeights.Support[k]<EarlyWeights.Minimum?"sparse":EarlyWeights.Skip[k]?"validation":
                q1<=q0?"agree":votes<EarlyWeights.Quorum?"uncertain":q1-q0<EarlyWeights.Margin?"close":"change";
            if(gate=="change" && q1-q0>gain){chosen=option;gain=q1-q0;selected=kind;}
            if(trace)GD.Print($"COMPANION_EARLY seq={sequence} hash={EarlyWeights.Digest} base={ActionId(idx)} alt={ActionId(option)} kind={kind} q0={F(q0)} q1={F(q1)} votes={votes} gate={gate} x={string.Join(",",x)}");
        }
        if(chosen==idx)return baseline;
        string reason=selected switch{
            "clean"=>"花两动解除全属性减值，余下行动再看调查或移动。",
            "invest"=>"本地还有线索，先调查，结算后再决定是否准备资产。",
            "book" or "spell"=>"能承受这次借机攻击，装备后还有行动解围。",
            "keep"=>"先尝试用事件处理高生命敌人，留住秘密应付后续威胁。",
            "draw" or "study"=>"进房前缺少解围手段，先找牌，结算后再判断。",
            "exit"=>"继续攻击会消耗撤退需要的行动。先到客厅，再比较招募和撤退。",
            "mind"=>"先用智力代替较弱的技能，再按剩余行动选择攻防。",
            "tome"=>"先用已就绪的典籍攻击，留出本轮其余行动。",
            _=>"先尝试解除缠斗，结算后再比较调查和移动。"
        };
        explanation=$"余 {n} 动，{hp} 血，{san} 理智。"+reason;
        if(trace)GD.Print($"COMPANION_APPROACH phase=earlyvalue base={ActionId(idx)} pick={ActionId(chosen)} seq={sequence} kind={selected} gain={F(gain)} {explanation}");
        return choices[chosen];
    }
}

