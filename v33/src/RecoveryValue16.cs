using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using Godot;

namespace LocalCompanion;
public static partial class Companion
{
    // One legal action at a time. In particular, equipping a tome does not schedule an activation.
    private static object RecoveryValue16(object model, object[] choices, object baseline, string sequence, string roundText, out string explanation)
    {
        explanation=null;
        string Code(object t)=>Value(t,"Code").TrimStart('c');
        var me=Property(model,"Me");var here=Property(model,"MyLocation");
        if(me==null || here==null || roster.Length!=1 || Items(model,"Investigators").Length!=1 || Code(me)!="01002" ||
           Value(model,"QuestionTag")!="PlayerWindowChooseOne" || Value(model,"Difficulty")!="Standard" ||
           Code(Property(model,"Act"))!="01109" || Str((JsonElement)Property(model,"Scenario"),"id").TrimStart('c')!="01104")return baseline;
        int Count(object t,string key)=>Convert.ToInt32(Call(model,key,t));
        string loc=Code(here);
        int idx=Array.IndexOf(choices,baseline),n=Count(me,"Actions");
        if(idx<0 || n<1 || n>3 || loc is not ("01112" or "01113" or "01114"))return baseline;
        var raw=CardRaw(me);var taken=Part(raw,"actionsTaken");var spent=Part(raw,"usedAdditionalActions");
        int ev=taken.ValueKind==JsonValueKind.Array?taken.EnumerateArray().Count(turn=>turn.ValueKind==JsonValueKind.Array &&
               turn.EnumerateArray().Any(a=>a.ValueKind==JsonValueKind.String && a.GetString()=="Evade")):0;
        bool free=spent.ValueKind!=JsonValueKind.Array || !spent.GetRawText().Contains("\"Tome\"");
        var foes=PublicItems(model,"EngagedWith",me);
        var ready=foes.Where(a=>!PublicFlag(a,"exhausted")).ToArray();
        int hp=Count(me,"Health")-Count(me,"Damage"),san=Count(me,"Sanity")-Count(me,"Horror"),cash=Count(me,"Resources");
        int clues=Count(me,"Clues"),local=Count(here,"Clues");
        bool retry=ready.Length==1 && Code(ready[0])=="01160" && ev>0;
        bool hall=loc=="01112" && n==1 && !foes.Any() && free && clues<3;
        bool med=!foes.Any() && free && hp<=2;
        if(!(retry || hall || med) || !int.TryParse(roundText,out int round))return baseline;
        var hand=((IEnumerable<(string Id,string Code)>)Call(model,"Hand",me)).Select(h=>(h.Id,Code:Gathering.CoreCatalog.Normalize(h.Code))).ToArray();
        if(hand.Any(t=>!Learned13.Icons.ContainsKey(t.Code)))return baseline;
        var assets=PublicItems(model,"AssetsOf",me);
        bool Has(string c)=>assets.Any(t=>Code(t)==c);
        bool Held(string card)=>hand.Any(t=>t.Code==card);
        int Find(Func<object,bool> f)=>Array.FindIndex(choices,c=>Property(c,"Enabled") is true && f(c));
        int Ability(string card,int number)=>Find(c=>{
            var a=Part(CardRaw(c),"ability");
            return Str(a,"cardCode").TrimStart('c')==card && Number(a,"index")==number;
        });
        int Play(string card)=>Find(c=>Value(c,"Tag")=="TargetLabel" && hand.Any(t=>t.Id==Value(c,"TargetId") && t.Code==card)
                && ContainsTag(Part(CardRaw(c),"messages"),"InitiatePlayCardWithWindows"));
        var candidates=new List<(string kind,string code,int left,int right)>();
        void Offer(string k,string c,int left,int right){
            if(left>=0 && right>=0 && left!=right && (idx==left || idx==right))candidates.Add((k,c,left,right));
        }
        if(retry && Ability("01160",101)==idx){
            Offer("deep","07159",idx,Play("07159"));Offer("spell","01060",idx,Play("01060"));Offer("razor","06201",idx,Play("06201"));
            if(candidates.Count==0 && n==2)Offer("basic","",idx,Ability("01160",100));
        }
        if(hall){
            int book=Play("01031");
            Offer("cellar","01031",Ability("01114",104),book);Offer("attic","01031",Ability("01113",104),book);
        }
        if(med){
            int heal=Ability("01035",1);
            if(heal>=0)Offer("heal","",idx,heal);
            if(n==1 && !Has("01035"))Offer("medical","01035",idx,Play("01035"));
        }
        if(candidates.Count==0)return baseline;
        int B(bool t)=>t?1:0;
        int Tokens(object a,string label){
            var tokens=Part(CardRaw(a),"tokens");
            return tokens.ValueKind==JsonValueKind.Array?tokens.EnumerateArray().Where(x=>x[0].GetString()==label).Sum(x=>x[1].GetInt32()):0;
        }
        int secrets=assets.Where(t=>Code(t)=="60233").Sum(t=>Tokens(t,"Secret"));
        int charges=assets.Where(t=>Code(t)=="01060").Sum(t=>Tokens(t,"Charge"));
        bool deep=assets.Any(t=>Code(t)=="07159" && !PublicFlag(t,"exhausted"));
        bool promise=Held("07032"),boost=ContainsTag(Part(raw,"modifiers"),"UseSkillInPlaceOf");
        bool attack=Ability("01060",1)>=0 || Ability("07159",1)>=0 || Ability("60233",4)>=0;
        bool hasPower=deep || charges>0 || secrets>=4,armed=hasPower || Held("07159") || Held("01060") || Held("06201");
        bool trace=System.Environment.GetEnvironmentVariable("ARKHAM_COMPANION_TRACE")=="1";
        string F(double a)=>a.ToString("F10",CultureInfo.InvariantCulture);
        string bestKind="";int winner=idx;double best=0;bool toRoom=false;
        foreach(var (kind,code,left,right) in candidates){
            int k=Array.IndexOf(RecoveryWeights16.Kinds,kind),g=k<4?0:k<6?1:2;
            bool risk=g==0,path=g==1,heal=g==2,early=path && clues==0,late=path && clues>0,reverse=idx==right;
            int Icon(int i)=>Math.Min(4,hand.Where(t=>t.Code!="07032" && t.Code!=code).Sum(t=>Learned13.Icons[t.Code][i]));
            int intel=Icon(0),will=Icon(1),combat=Icon(2),dodge=Icon(3);
            var a=Part(CardRaw(choices[left]),"ability");
            bool inv=Number(a,"index")==103,move=Number(a,"index")==104;
            bool equipPower=Play("07159")==left || Play("01060")==left || Play("60233")==left;
            int[] x={
                Math.Min(5,hp),Math.Min(9,san),Math.Min(7,cash),Math.Min(8,hand.Length),n,B(free),Math.Min(ev,2),Math.Min(clues,3),Math.Min(local,2),
                B(loc=="01113"),B(loc=="01114"),Math.Min(6,round),Math.Min(2,ready.Length),B(deep),Math.Min(4,charges),Math.Min(5,secrets),
                B(Has("02272")),B(Has("08083")),B(Has("01009")),B(Held("07159")),B(Held("01060")),B(Held("06201")),B(Held("01035")),B(Held("01065")),
                B(Held("01093")),B(Held("05032")),B(promise),will,intel,combat,dodge,B(boost),B(attack),
                B(k==0),B(k==1),B(k==2),B(k==3),B(k==4),B(k==5),B(k==6),B(k==7),
                B(risk && n>=2),B(risk && ev>=2),B(risk && n==2 && hp>=3 && san>=3 && !attack),B(risk && (dodge>=2 || promise)),
                B(kind=="spell" && (will>=2 || promise)),B(kind=="deep" && free),B(risk && n==1 && (!free || kind=="spell")),B(risk && Held("06201")),
                B(early),B(early && Held("01035")),B(early && Held("01060")),B(early && promise),B(early && armed),
                B(late && !armed),B(late && armed),B(late && clues==2),B(path && hp<=2),
                B(heal && move),B(heal && inv),B(heal && !move && !inv),B(heal && hasPower),B(heal && hp==1),B(kind=="heal" && free),
                B(heal && move && Str(a,"cardCode").TrimStart('c')=="01114"),B(heal && equipPower)
            };
            string Guard(){
                if(risk){
                    if(attack || boost)return "active";
                    if(kind=="deep" || kind=="spell"){
                        if(hp<2 || san<2)return "exposed";
                        if(kind=="deep" && !free || kind=="spell" && n<2)return "timing";
                    }
                    if(kind=="basic" && !(combat>=2 || promise))return "icons";
                }else if(path){
                    if(Has("01009"))return "occupied";
                    if(reverse){
                        if(kind=="cellar" && hp<=1 || kind=="attic" && san<=1)return "exposed";
                    }else if(clues==0)return "opening";
                }else if(Has("01009") || cash<2 && kind=="medical")return "occupied";
                if(heal && Play("08083")==left)return "student";
                if(heal && hp>=2 && clues>=2 && inv)return "finish";
                if(path && !reverse && clues>=2 && (deep || secrets>=4))return "tome";
                if(path && reverse && early && promise)return "pledge";
                if(heal){
                    if(move && Str(a,"cardCode").TrimStart('c')=="01112" && (clues>=3 || ev>0))return "route";
                    if(hp>=2){
                        if(kind=="heal" && free && move)return "defer";
                        if(Play("01031")==left || equipPower && hasPower)return "setup";
                    }
                }
                return "";
            }
            double Estimate(double[] row){
                if(row.Length!=x.Length+1)throw new InvalidOperationException("Unexpected recovery model width");
                double y=row[0];for(int i=0;i<x.Length;i++)y+=x[i]*row[i+1];
                return Math.Clamp(y,0d,1d);
            }
            int votes=0;double q0=0,q1=0;
            var models=RecoveryWeights16.Pairs[g];
            foreach(var pair in models){
                double u=Estimate(pair[reverse?1:0]),v=Estimate(pair[reverse?0:1]);
                q0+=u;q1+=v;if(v>u)votes++;
            }
            q0/=models.Length;q1/=models.Length;
            if(!double.IsFinite(q0) || !double.IsFinite(q1))return baseline;
            string gate=Guard();
                if(gate=="" && risk && n==1 && q1>q0 && q1-q0<.05)gate="last";
            if(gate=="")gate=RecoveryWeights16.Support[k]<RecoveryWeights16.Minimum?"few":q1<=q0?"agree":
                votes<RecoveryWeights16.Quorum?"uncertain":q1-q0<RecoveryWeights16.Margin?"close":"change";
            int alt=reverse?left:right;
            if(gate=="change" && q1-q0>best){winner=alt;best=q1-q0;bestKind=kind;toRoom=reverse;}
            if(trace)GD.Print($"COMPANION_RECOVERY seq={sequence} hash={RecoveryWeights16.Digest} base={ActionId(idx)} alt={ActionId(alt)} kind={kind} q0={F(q0)} q1={F(q1)} votes={votes} gate={gate} x={string.Join(",",x)}");
        }
        if(winner==idx)return baseline;
        string reason=bestKind switch{
            "deep"=>"闪避后仍被缠住，先出深渊典籍，承伤后再检查能否用典籍行动攻击。",
            "spell"=>"闪避未脱身，先出皱缩术，结算后再检查能否攻击。",
            "basic" or "razor"=>"闪避后仍在缠斗，本次尝试直接清敌。",
            "heal"=>"先用医学教科书尝试恢复，检定后再决定去哪。",
            "medical"=>"用最后一动出医学教科书，留典籍行动尝试治疗。",
            _=>toRoom?"保留出书的资源，先进入调查地点。":"本轮先出智慧古书，结算后再查看发动选项。"
        };
        explanation=$"余 {n} 动，{hp} 血，{clues} 线索。"+reason;
        if(trace)GD.Print($"COMPANION_APPROACH phase=recoveryvalue base={ActionId(idx)} pick={ActionId(winner)} seq={sequence} kind={bestKind} gain={F(best)} {explanation}");
        return choices[winner];
    }
}

