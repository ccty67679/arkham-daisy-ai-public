using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Godot;

namespace LocalCompanion;
public static partial class Companion
{
    // No plans are queued. Rebuild today's two choices from each native question.
    private static object ValueChoice13(object model,object[] choices,object baseline,string sequence,out string explanation)
    {
        explanation=null;
        string Code(object x)=>Value(x,"Code").TrimStart('c');
        var me=Property(model,"Me");var location=Property(model,"MyLocation");
        if(roster.Length!=1 || Code(me)!="01002" || location==null || Code(location) is not ("01112" or "01115") ||
           Value(model,"Difficulty")!="Standard" || Items(model,"Investigators").Length!=1 ||
           Code(Property(model,"Act"))!="01110" || Value(model,"QuestionTag")!="PlayerWindowChooseOne" ||
           Str((JsonElement)Property(model,"Scenario"),"id").TrimStart('c')!="01104")return baseline;
        int Count(object c,string method)=>Convert.ToInt32(Call(model,method,c));
        int Find(Func<object,bool> pred)=>Array.FindIndex(choices,c=>Property(c,"Enabled") is true && pred(c));
        int Ability(string code,int index)=>Find(c=>{
            var a=Part(CardRaw(c),"ability");
            return Str(a,"cardCode").TrimStart('c')==code && Number(a,"index")==index;
        });
        bool here=Code(location)=="01115";
        int move=Ability("01115",here?99:104),basic=Ability("01116",100),original=Array.IndexOf(choices,baseline);
        if(move<0 || basic<0 || original<0)return baseline;
        var ready=PublicItems(model,"EngagedWith",me).Where(a=>!PublicFlag(a,"exhausted")).ToArray();
        var priest=ready.FirstOrDefault(e=>Code(e)=="01116");
        if(priest==null)return baseline;
        var raw=CardRaw(me);var mods=Part(raw,"modifiers");
        int tax=FirstActionSurcharge(raw,"Fight"),travel=here?0:1+FirstActionSurcharge(raw,"Move");
        int n=Count(me,"Actions"),left=n-travel-1-FirstActionSurcharge(raw,"Resign");
        if(left<0 || n>3 || n<1 || ContainsTag(mods,"CannotResign") || ContainsTag(mods,"CannotTakeAction"))return baseline;
        var assets=PublicItems(model,"AssetsOf",me).ToArray();
        int Tokens(object card,string type){
            var t=Part(CardRaw(card),"tokens");
            return t.ValueKind==JsonValueKind.Array?t.EnumerateArray().Where(x=>x[0].GetString()==type).Sum(x=>x[1].GetInt32()):0;
        }
        int secrets=assets.Where(t=>Code(t)=="60233").Sum(t=>Tokens(t,"Secret"));
        bool lita=assets.Any(t=>Code(t)=="01117");
        if(secrets>=4 || (!here && lita))return baseline;
        int life=Count(priest,"EnemyHealth")-Count(priest,"Damage");
        if(life<1 || life>5 || (here && (life==5 || (!lita && n<2))))return baseline;
        var hand=((IEnumerable<(string Id,string Code)>)Call(model,"Hand",me))
            .Select(h=>(h.Id,Code:Gathering.CoreCatalog.Normalize(h.Code))).ToArray();
        int Play(string code)=>Find(c=>Value(c,"Tag")=="TargetLabel" &&
            hand.Any(h=>h.Code==code && h.Id==Value(c,"TargetId")) &&
            ContainsTag(Part(CardRaw(c),"messages"),"InitiatePlayCardWithWindows"));
        if(Play("60233")>=0 || hand.Any(h=>!Learned13.Icons.ContainsKey(h.Code)))return baseline;
        int[] options={Ability("07159",1),Play("06201"),Ability("01060",1),Play("01036"),basic,Ability("01116",101),Ability("01115",1)};
        int kind=Array.IndexOf(options,original);
        if(here && !lita) {
            if((original!=move && original!=options[6]) || options[6]<0)return baseline;
            kind=6;
        } else if(here) {
            if(original==move){
                kind=-1;
                foreach(int t in new[]{1,0,2,4})
                    if(options[t]>=0 && life<=(t==4?2:3)){kind=t;break;}
            }
            if(kind is not (0 or 1 or 2 or 4) || life>(kind==4?2:3) || n<=tax)return baseline;
        } else if(original==move)kind=Array.FindIndex(options,i=>i>=0);
        if(kind<0 || options[kind]<0 || (!here && kind==6))return baseline;
        int hp=Count(me,"Health")-Count(me,"Damage"),san=Count(me,"Sanity")-Count(me,"Horror");
        int cover=assets.Sum(a=>Math.Max(0,(Number(CardRaw(a),"health")??0)-Count(a,"Damage")));
        int shield=assets.Sum(a=>Math.Max(0,(Number(CardRaw(a),"sanity")??0)-Count(a,"Horror")));
        int room=hp+cover-ready.Sum(e=>Number(CardRaw(e),"healthDamage")??0);
        int calm=san+shield-ready.Sum(e=>Number(CardRaw(e),"sanityDamage")??0);
        if(!here && (room<=0 || calm<=0))return baseline;
        var books=assets.Where(t=>Code(t)=="07159").ToArray();
        var marks=books.Where(t=>!PublicFlag(t,"exhausted")).Select(t=>Tokens(t,"Doom")).ToArray();
        int mark=marks.DefaultIfEmpty(0).Max(), tome=options[0]<0?0:Math.Min(4,2+mark);
        int charge=options[2]<0 ? 0 : assets.Where(t=>Code(t)=="01060").Sum(t=>Tokens(t,"Charge"));
        int B(bool y)=>y?1:0;
        int dedicated=B(tome>0 && !ContainsTag(Part(raw,"usedAdditionalActions"),"TraitRestrictedAdditionalAction"));
        int Icon(int i)=>hand.Where(c=>c.Code!="07032").Sum(c=>Learned13.Icons[c.Code][i]);
        int intel=Icon(0),will=Icon(1),fist=Icon(2),agi=Icon(3);
        int talkIcons=hand.Where(c=>c.Code is not ("07032" or "06201" or "60233" or "01036")
            && Learned13.Icons[c.Code][1]==0 && Learned13.Icons[c.Code][2]==0).Sum(c=>Learned13.Icons[c.Code][0]);
        int talkLead=1+talkIcons+2*Math.Max(0,secrets-1)+(assets.Any(t=>Code(t)=="02272")?2:0);
        int blade=B(options[1]>=0),mind=B(options[3]>=0),strikes=Math.Max(0,n-tax);
        bool active=ContainsTag(mods,"UseSkillInPlaceOf"),surplus=room>2 && calm>2;
        int most=Math.Max(tome,charge>0 || blade==1?2:1),second=charge>0 || blade==1 || marks.Length>1?2:1;
        int ceiling=strikes+Math.Min(strikes,charge+blade)+dedicated*tome;
        if(dedicated==0 && strikes>0)ceiling=Math.Max(ceiling,tome+strikes-1+Math.Min(strikes-1,charge+blade));
        if(lita)ceiling+=strikes+dedicated;
        bool canTalk=!lita && left>=1 && (here?hp:room)>1 && (here?san:calm)>1 && ready.Length==1;
        int hit=kind switch{0=>tome,1 or 2=>2,5 or 6=>0,_=>1};
        if(lita && hit>0)hit++;
        int lead=kind switch{0=>2+mark+intel,1=>fist+B(lita),2=>will-1,3=>1+intel,4=>active?1+intel:fist-2+B(lita),
                 5=>active?1+intel:agi-2,_=>talkLead};
        int after=kind==6?n-1:n-1-tax+(kind==0?dedicated:0);
        bool lethal=room<=0 || calm<=(kind==2?1:0),reserve=after>=(here?1:2);
        bool weak=assets.Any(t=>Code(t)=="01009");
        int[] x={
            hp,san,n,life,left,Math.Min(4,room),Math.Min(5,calm),B(ready.Length>1),Math.Min(2,cover),B(hand.Any(t=>t.Code=="05032")),
            Math.Min(3,secrets),Math.Min(3,charge),tome,blade,mind,B(active),Math.Min(4,intel),Math.Min(4,will),Math.Min(4,fist),B(weak),
            Math.Min(8,hand.Length),Math.Clamp(ceiling-life,-3,3),B(surplus),B(charge>0 && tome>0),B(here),B(lita),Math.Min(2,books.Length),
            Math.Min(2,marks.Length),dedicated,tax,B(ready.Any(t=>Code(t)=="01159")),B(canTalk),Math.Min(4,talkLead),B(most+1>=life),
            B(n-travel>=2),B(life<5),B(blade==1 || charge>0 || tome>0),B(tome>0 && tome+second>=life),second,B(canTalk && most+1>=life),B(secrets>0),
            B(kind==0),B(kind==1),B(kind==2),B(kind==3),B(kind==4),B(kind==5),B(kind==6),hit,Math.Min(4,lead),B(hit>=life),Math.Max(0,life-hit),
            after,B(reserve && (here?!lethal:surplus)),B(lethal),B(!reserve),B(hit>=life && lead>=1)
        };
        double Expected(double[][] weights,out double win,out double defeat){
            double Dot(double[] row){
                double sum=row[0];for(int i=1;i<row.Length;i++)sum+=row[i]*x[i-1];return sum;
            }
            double a=Dot(weights[0]),b=Dot(weights[1]),high=Math.Max(0,Math.Max(a,b));
            double d=Math.Exp(-high),r=Math.Exp(a-high),w=Math.Exp(b-high);
            win=w/(w+r+d);defeat=d/(w+r+d);
            return (w+Learned13.Resign*r)/(w+r+d);
        }
        double qm=0,qa=0,parlorWin=0,saferBy=0;int moves=0,attacks=0,saferVotes=0;
        foreach(var pair in Learned13.Ensemble){
            double m=Expected(pair[0],out var win,out var miss),a=Expected(pair[1],out _,out var fail);
            if(here){m=Learned13.Resign;miss=0;win=0;}
            parlorWin+=win;saferBy+=fail-miss;if(miss<fail)saferVotes++;
            qm+=m;qa+=a;
            if(a>m)attacks++;else if(a<m)moves++;
        }
        qm/=Learned13.Ensemble.Length;qa/=Learned13.Ensemble.Length;
        parlorWin/=Learned13.Ensemble.Length;saferBy/=Learned13.Ensemble.Length;
        if(!double.IsFinite(qm) || !double.IsFinite(qa))return baseline;
        bool attack=qa>qm;
        int votes=attack?attacks:moves, best=attack?options[kind]:move;
        string gate=Learned13.Support[kind]<Learned13.Minimum?"sparse":Learned13.Reject[kind]?"validation":
            votes<Learned13.Quorum?"uncertain":Math.Abs(qa-qm)<Learned13.Margin?"close":best==original?"agree":"rank";
        if(gate=="rank"){
            if(lita){
                if(!attack || hit<life || ready.Length>1 || room<=2 || calm<=2+(kind==2?1:0) || lead<1)gate="reserve";
            } else if(kind==6){
                if(!attack || !canTalk || most+1<life || life>3 || tax!=0 || (tome==0 && charge==0 && blade==0 && life>2))gate="reserve";
            } else if(!attack){
                bool keepBook=kind==0 && (tome+second>=life || marks.Length>1 || ready.Any(t=>Code(t)=="01159") ||
                       (dedicated==1 && tome>0 && charge>0 && (mind==1 || active || tax>0)));
                bool follow=life<5 && active && second==2 && n>=3 && lead>=1;
                bool repeat=kind==2 && hit>=life && charge>=2 && after>=1 && lead>=0 && !lethal && ready.Length==1;
                if((hit>=life && lead>=1) || keepBook || follow || repeat)gate="continuation";
            } else if(kind is not (0 or 1 or 2 or 4) || lethal || ready.Length>1 || lead<1 ||
                     (hit<life && !(reserve && surplus && tome>0 && tome+second>=life)))gate="reserve";
        }
        if(!here && original!=move && life<5 && canTalk && most+1>=life &&
           (kind==1 || (kind==4 && !active)) && !Learned13.Reject[kind] && Learned13.Support[kind]>=Learned13.Minimum &&
           Math.Abs(qm-qa)<Learned13.Margin && parlorWin>.5 && saferBy>=.10 && saferVotes>=Learned13.Quorum)
            gate="safer";
        int chosen=gate=="safer"?move:gate=="rank"?best:original;
        bool trace=System.Environment.GetEnvironmentVariable("ARKHAM_COMPANION_TRACE")=="1";
        string F(double a)=>a.ToString("F9",CultureInfo.InvariantCulture);
        if(trace)GD.Print($"COMPANION_VALUE seq={sequence} hash={Learned13.Digest} base={ActionId(original)} move={ActionId(move)} act={ActionId(options[kind])} kind={Learned13.Types[kind]} qm={F(qm)} qa={F(qa)} votes={votes} gate={gate} best={ActionId(best)} pick={ActionId(chosen)} saferVotes={saferVotes} winMove={F(parlorWin)} drop={F(saferBy)} x={string.Join(",",x)}");
        if(chosen==original)return baseline;
        string route=here?"直接撤退":"进客厅";
        explanation=$"祭司余 {life} 血，{route}估值 {qm:F2}，{Value(choices[options[kind]],"Title")} {qa:F2}。"+
            (gate=="safer"?"两路接近，进客厅仍有击杀机会，预估落败风险更低。":chosen==move?"进客厅后按余下行动再看谈判或撤退。":kind==6?"先谈判，失败还可撤退。":"有收尾机会，等检定后再判断。");
        if(trace)GD.Print($"COMPANION_APPROACH phase=actionvalue base={ActionId(original)} pick={ActionId(chosen)} seq={sequence} {explanation}");
        return choices[chosen];
    }
}
