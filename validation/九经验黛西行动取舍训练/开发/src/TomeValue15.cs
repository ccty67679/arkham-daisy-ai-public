using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using Godot;

namespace LocalCompanion;
public static partial class Companion
{
    // Each invocation compares actions on the current player menu only. A tome activation
    // is a separate decision after costs, attacks of opportunity and slots are resolved.
    private static object TomeValue15(object model, object[] choices, object baseline, string sequence, string roundText, out string explanation)
    {
        explanation=null;
        string Code(object t)=>Value(t,"Code").TrimStart('c');
        var me=Property(model,"Me");var here=Property(model,"MyLocation");
        string loc=Code(here);
        if(roster.Length!=1 || Code(me)!="01002" || here==null || Items(model,"Investigators").Length!=1 ||
           Value(model,"QuestionTag")!="PlayerWindowChooseOne" || Value(model,"Difficulty")!="Standard" ||
           Code(Property(model,"Act"))!="01109" || loc is not ("01112" or "01113" or "01114") ||
           Str((JsonElement)Property(model,"Scenario"),"id").TrimStart('c')!="01104")return baseline;
        int Count(object t,string key)=>Convert.ToInt32(Call(model,key,t));
        int idx=Array.IndexOf(choices,baseline),n=Count(me,"Actions");
        if(idx<0 || n<1 || n>3)return baseline;
        var raw=CardRaw(me);
        var spent=Part(raw,"usedAdditionalActions");
        bool available=spent.ValueKind!=JsonValueKind.Array || !spent.GetRawText().Contains("\"Tome\"");
        var enemies=PublicItems(model,"EngagedWith",me);
        var ready=enemies.Where(t=>!PublicFlag(t,"exhausted")).ToArray();
        int clues=Count(me,"Clues"),local=Count(here,"Clues");
        bool last=n==1 && loc!="01112" && available && clues<3 && !enemies.Any();
        bool minion=n>=2 && ready.Length==1 && Code(ready[0])=="01160";
        if(!last && !minion)return baseline;
        var hand=((IEnumerable<(string Id,string Code)>)Call(model,"Hand",me)).Select(h=>(h.Id,Code:Gathering.CoreCatalog.Normalize(h.Code))).ToArray();
        if(hand.Any(t=>!Learned13.Icons.ContainsKey(t.Code)))return baseline;
        bool Held(string card)=>hand.Any(t=>t.Code==card);
        int Find(Func<object,bool> f)=>Array.FindIndex(choices,c=>Property(c,"Enabled") is true && f(c));
        int Ability(string card,int index)=>Find(c=>{
            var a=Part(CardRaw(c),"ability");
            return Str(a,"cardCode").TrimStart('c')==card && Number(a,"index")==index;
        });
        int Play(string card)=>Find(c=>Value(c,"Tag")=="TargetLabel" && hand.Any(t=>t.Id==Value(c,"TargetId") && t.Code==card)
                && ContainsTag(Part(CardRaw(c),"messages"),"InitiatePlayCardWithWindows"));
        var candidates=new List<(string kind,string code,int left,int right)>();
        void Offer(string k,string c,int left){
            int right=Play(c);
            if(left>=0 && right>=0 && left!=right && (idx==left || idx==right))candidates.Add((k,c,left,right));
        }
        if(last)Offer("study","01031",idx);
        if(minion){
            int evade=Ability("01160",101);
            Offer("deep","07159",evade);Offer("spell","01060",evade);
        }
        if(candidates.Count==0 || !int.TryParse(roundText,out int round))return baseline;
        int B(bool value)=>value?1:0;
        int hp=Count(me,"Health")-Count(me,"Damage"),san=Count(me,"Sanity")-Count(me,"Horror"),cash=Count(me,"Resources");
        var assets=PublicItems(model,"AssetsOf",me);
        bool Has(string c)=>assets.Any(t=>Code(t)==c);
        bool IsBook(object a)=>Code(a) is "07159" or "01031" or "01035" or "01009" or "60233";
        int Tokens(object a,string label){
            var tokens=Part(CardRaw(a),"tokens");
            return tokens.ValueKind==JsonValueKind.Array?tokens.EnumerateArray().Where(x=>x[0].GetString()==label).Sum(x=>x[1].GetInt32()):0;
        }
        int secrets=assets.Where(t=>Code(t)=="60233").Sum(t=>Tokens(t,"Secret"));
        int charges=assets.Where(t=>Code(t)=="01060").Sum(t=>Tokens(t,"Charge"));
        bool deep=assets.Any(t=>Code(t)=="07159" && !PublicFlag(t,"exhausted"));
        int books=assets.Count(IsBook),tomes=assets.Count(t=>IsBook(t)&&!PublicFlag(t,"exhausted"));
        bool weak=Has("01009"), occupied=assets.Any(t=>Code(t) is "01031" or "07159" or "01035" or "60233");
        bool active=ContainsTag(Part(raw,"modifiers"),"UseSkillInPlaceOf");
        bool noWeapon=!(deep || charges>0 || secrets>=4 || Held("06201"));
        bool dark=IsRevealed(model,here) && Count(here,"Shroud")>(loc=="01114"?4:1);
        var rooms=Items(model,"Locations").Where(t=>Code(t) is "01113" or "01114").ToArray();
        bool pressure=Items(model,"Enemies").Any(t=>{
            var placement=Part(CardRaw(t),"placement");
            return !PublicFlag(t,"exhausted") && Str(placement,"tag")=="AtLocation" && rooms.Any(y=>Str(placement,"contents")==Value(y,"Id"));
        });
        bool cast=Ability("01060",1)>=0,attack=cast || Ability("07159",1)>=0 || Ability("60233",4)>=0;
        bool razor=Play("06201")>=0,mind=Play("01036")>=0,promise=Held("07032"),soak=hp>3 && san>3;
        bool trace=System.Environment.GetEnvironmentVariable("ARKHAM_COMPANION_TRACE")=="1";
        string F(double a)=>a.ToString("F10",CultureInfo.InvariantCulture);
        string bestKind="";int winner=idx;double best=0;bool cancel=false;
        foreach(var (kind,code,left,right) in candidates){
            int Icon(int i)=>Math.Min(4,hand.Where(t=>t.Code!="07032" && t.Code!=code).Sum(t=>Learned13.Icons[t.Code][i]));
            int intel=Icon(0),will=Icon(1),combat=Icon(2),agility=Icon(3);
            var refAbility=Part(CardRaw(choices[left]),"ability");
            bool study=kind=="study",invest=Number(refAbility,"index")==103,leave=Number(refAbility,"index")==104;
            bool avoidable=kind=="deep" && available && (agility>=2 || promise) && !active;
            bool strong=kind=="spell" && (will>=2 || promise) && hp>3 && n>=3;
            bool reverse=idx==right;
            int[] x={
                Math.Min(5,hp),Math.Min(9,san),Math.Min(8,cash),Math.Min(7,hand.Length),n,B(available),Math.Min(3,clues),Math.Min(2,local),
                B(loc=="01114"),B(loc=="01113"),B(dark),Math.Min(7,round),Math.Min(3,tomes),books,Math.Min(6,secrets),Math.Min(4,charges),
                B(Held("07159")),B(Held("01060")),B(Held("06201")),B(Held("01036")),B(Held("01065")),B(Held("05032")),B(Held("08083")),
                B(Held("01035")),B(Held("02272")),B(Held("01008")),B(Held("01039")),B(promise),B(Held("01093")),intel,will,agility,combat,B(active),
                B(soak),B(cast),B(deep),B(noWeapon),B(weak),B(occupied),B(pressure),B(attack),B(razor),B(mind),
                B(study),B(kind=="deep"),B(kind=="spell"),
                B(study && invest),B(study && leave),B(study && !invest && !leave),B(study && clues==2),
                B(study && invest && loc=="01113" && !dark),B(study && local==0),B(study && noWeapon),B(study && round>=5),
                B(study && available && noWeapon && clues>=1 && hp<=3),B(study && (deep || charges>=2 || secrets>=4 || Held("01060") || Held("07159"))),
                B(!study && n>=3 && soak && !attack),B(avoidable),B(strong),B(!available || weak)
            };
            string Guard(){
                if(study){
                    if(!available || weak)return "occupied";
                    if(!invest && !leave)return "asset";
                    if(deep || charges>=2 || secrets>=4)return "ready";
                    if(round==1 || (invest && clues==2))return "progress";
                }else if(reverse){
                    if(strong)return "spell";
                }else{
                    if(n<3 || !soak || attack || razor || mind || active)return "risk";
                    if(avoidable)return "evade";
                }
                return "";
            }
            double Estimate(double[] row){
                if(row.Length!=x.Length+1)throw new InvalidOperationException("Unexpected model width");
                double a=row[0];for(int i=0;i<x.Length;i++)a+=x[i]*row[i+1];
                return Math.Clamp(a,0d,1d);
            }
            int votes=0;double q0=0,q1=0;
            foreach(var pair in TomeWeights15.Pairs){
                double u=Estimate(pair[reverse?1:0]),v=Estimate(pair[reverse?0:1]);
                q0+=u;q1+=v;if(v>u)votes++;
            }
            q0/=TomeWeights15.Pairs.Length;q1/=TomeWeights15.Pairs.Length;
            if(!double.IsFinite(q0) || !double.IsFinite(q1))return baseline;
            string gate=Guard();int k=Array.IndexOf(TomeWeights15.Kinds,kind);
            if(gate=="")gate=TomeWeights15.Support[k]<TomeWeights15.Minimum?"few":q1<=q0?"agree":
                votes<TomeWeights15.Quorum?"uncertain":q1-q0<TomeWeights15.Margin?"close":"change";
            int alt=reverse?left:right;
            if(gate=="change" && q1-q0>best){winner=alt;best=q1-q0;bestKind=kind;cancel=reverse;}
            if(trace)GD.Print($"COMPANION_TOME seq={sequence} hash={TomeWeights15.Digest} base={ActionId(idx)} alt={ActionId(alt)} kind={kind} q0={F(q0)} q1={F(q1)} votes={votes} gate={gate} x={string.Join(",",x)}");
        }
        if(winner==idx)return baseline;
        string reason=bestKind=="study"?"最后一动出智慧古书。典籍专用行动还在，出书结算后再看能否发动。":
            cancel?"先尝试躲开爪牙，减少装备时的借机伤害。":"先装备解围，核对借机伤害后再选攻击。";
        explanation=$"余 {n} 动，{hp} 血，{san} 理智。"+reason;
        if(trace)GD.Print($"COMPANION_APPROACH phase=tomevalue base={ActionId(idx)} pick={ActionId(winner)} seq={sequence} kind={bestKind} gain={F(best)} {explanation}");
        return choices[winner];
    }
}
