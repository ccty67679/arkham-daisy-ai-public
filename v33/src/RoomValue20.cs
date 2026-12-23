using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using Godot;

namespace LocalCompanion;
public static partial class Companion
{
    // Use only this public question and the current selection on its menu.
    // Never queue an ability or advance a turn from the same evaluation.
    private static object RoomValue20(object model,object[] choices,object baseline,string seq,string roundText,out string reason)
    {
        reason=null;
        string Code(object o)=>Value(o,"Code").TrimStart('c');
        var me=Property(model,"Me");var here=Property(model,"MyLocation");
        if(me==null || here==null || roster.Length!=1 || Items(model,"Investigators").Length!=1 ||
           Code(me)!="01002" || Value(model,"QuestionTag")!="PlayerWindowChooseOne" ||
           Value(model,"Difficulty")!="Standard" || Code(Property(model,"Act"))!="01109" ||
           Str((JsonElement)Property(model,"Scenario"),"id").TrimStart('c')!="01104")return baseline;
        int Count(object a,string name)=>Convert.ToInt32(Call(model,name,a));
        string place=Code(here);
        int b=Array.IndexOf(choices,baseline),act=Count(me,"Actions");
        if(b<0 || act<1 || act>3 || place!="01112" ||
           PublicItems(model,"EngagedWith",me).Any() || !int.TryParse(roundText,out int round))return baseline;
        var investigatorData=CardRaw(me);var used=Part(investigatorData,"usedAdditionalActions");var acts=Part(investigatorData,"actionsTaken");
        bool free=!(used.ValueKind==JsonValueKind.Array && used.GetRawText().Contains("\"Tome\""));
        bool evaded=acts.ValueKind==JsonValueKind.Array && acts.EnumerateArray().Any(z=>z.ValueKind==JsonValueKind.Array &&
                    z.EnumerateArray().Any(t=>t.ValueKind==JsonValueKind.String && t.GetString()=="Evade"));
        int hp=Count(me,"Health")-Count(me,"Damage"),san=Count(me,"Sanity")-Count(me,"Horror"),cl=Count(me,"Clues");
        if(cl!=0)return baseline;
        int cash=Count(me,"Resources");
        var hand=((IEnumerable<(string Id,string Code)>)Call(model,"Hand",me)).Select(t=>(t.Id,Code:Gathering.CoreCatalog.Normalize(t.Code))).ToArray();
        if(hand.Any(t=>!Learned13.Icons.ContainsKey(t.Code)))return baseline;
        var assets=PublicItems(model,"AssetsOf",me);
        bool Has(string c)=>assets.Any(t=>Code(t)==c);
        bool InHand(string c)=>hand.Any(t=>t.Code==c);
        int Find(Func<object,bool> test)=>Array.FindIndex(choices,z=>Property(z,"Enabled")is true && test(z));
        int Move(string c)=>Find(z=>{
            var a=Part(CardRaw(z),"ability");
            return Number(a,"index")==104 && Str(a,"cardCode").TrimStart('c')==c;
        });
        int[] slots={Move("01113"),Move("01114")};
        int original=Array.IndexOf(slots,b);
        if(slots[0]<0 || slots[1]<0 || original<0)return baseline;
        int Tokens(object a,string key){
            var tok=Part(CardRaw(a),"tokens");
            return tok.ValueKind==JsonValueKind.Array?tok.EnumerateArray().Where(z=>z[0].GetString()==key).Sum(z=>z[1].GetInt32()):0;
        }
        bool deep=assets.Any(t=>Code(t)=="07159" && !PublicFlag(t,"exhausted"));
        bool spell=assets.Any(t=>Code(t)=="01060" && Tokens(t,"Charge")>0);
        int secrets=assets.Where(t=>Code(t)=="60233").Sum(t=>Tokens(t,"Secret"));
        int books=assets.Count(t=>Code(t) is "07159" or "01031" or "01035" or "01009" or "60233");
        bool bag=Has("01008"),weak=Has("01009"),full=books>=(bag?4:2);
        bool wild=InHand("07032");
        int Icons(int key)=>Math.Min(3,hand.Where(t=>t.Code is not ("07032" or "01031" or "01035")).Sum(t=>Learned13.Icons[t.Code][key]));
        int intel=Icons(0);
        int B(bool v)=>v?1:0;
        var locations=Items(model,"Locations");
        int Room(string id){
            var room=locations.FirstOrDefault(t=>Code(t)==id);
            return room==null || !IsRevealed(model,room)?-1:Math.Min(2,Count(room,"Clues"));
        }
        int Enemy(string id){
            var room=locations.FirstOrDefault(t=>Code(t)==id);
            return B(room!=null && Items(model,"Enemies").Any(t=>!PublicFlag(t,"exhausted") &&
                     Convert.ToString(Call(model,"LocationOf",t))==Value(room,"Id")));
        }
        int[] rooms={Room("01113"),Room("01114"),Enemy("01113"),Enemy("01114"),Enemy("01112")};
        if(rooms[0]!=-1 || rooms[1]!=-1 || rooms[2]+rooms[3]+rooms[4]!=0)return baseline;
        bool shield=assets.Any(t=>(Code(t) is "02272" or "08083") && Tokens(t,"Damage")==0);
        bool necro=secrets>=4;
        int ready=B(deep)+B(necro)+B(spell),n=act-1;
        bool book=free && assets.Any(t=>Code(t)=="01031" && !PublicFlag(t,"exhausted"));
        bool spareBook=!full && InHand("07159") && !Has("07159");
        bool spareSpell=InHand("01060") && !Has("01060");
        int cost=spareBook?2:spareSpell || (!full && InHand("60233") && !Has("60233"))?3:99;
        bool prep=n>=1+Math.Max(0,cost-cash);
        bool bank=InHand("01088") || InHand("01031") || book;
        bool exposed=n==0 && ready==0 && !shield && !book;
        bool resilient=hp>=5 || (hp>=4 && shield);
        bool tapped=assets.Any(t=>Code(t)=="07159" && PublicFlag(t,"exhausted"));
        bool bagPlay=!bag && Find(z=>Value(z,"Tag")=="TargetLabel" && hand.Any(t=>t.Id==Value(z,"TargetId") && t.Code=="01008")
                    && ContainsTag(Part(CardRaw(z),"messages"),"InitiatePlayCardWithWindows"))>=0;
        bool attack=InHand("06201") && cash>=2;
        int[] x={n,B(n==0),B(n==2),Math.Max(0,hp-1),Math.Max(0,Math.Min(san-1,5)),B(shield),B(weak),B(book),
            B(ready>0),ready,B(necro),B(deep),B(spell),B(bank),intel,B(wild),B(InHand("01065")),B(InHand("05032")),
            B(attack),B(spareBook),B(spareSpell),B(prep),B(prep && cash<cost),B(ready>0 && prep),
            B(exposed),B(n==0 && wild),B(n==0 && ready>0),B(n>0 && (intel>=2 || wild)),
            B(InHand("08083") && n>=1+Math.Max(0,2-cash)),B(hp<4 && !shield),
            B(prep && ready==0),B(prep && ready>0 && resilient),B(evaded),B(n==2 && ready==0),
            B(n==2 && ready>0),B(n==2 && wild),B(n==2 && intel>=2),B(tapped),B(bagPlay)};
        var models=RoomWeights20.Fit;
        double[] q=new double[models.Length];int[] votes=new int[models.Length];
        for(int r=0;r<models.Length;r++){
            foreach(var w in models[r]){
                if(w.Length!=x.Length+1)throw new InvalidOperationException("room inputs");
                double term=0;
                for(int i=0;i<x.Length;i++)term+=w[i+1]*x[i];
                double y=w[0]+term;
                if(!double.IsFinite(y))return baseline;
                if(y>1e-10)votes[r]++;
                q[r]+=y;
            }
            q[r]/=models[r].Length;
            if(r>=3)q[r]=n==0?0:Math.Clamp(q[r],0.0,2.0);
        }
        (int,string) Decide(){
            if(hp<3 || san<5 || weak || evaded)return (original,"caution");
            double gap=q[3]-q[4];
            if(original==1 && exposed && !bank && wild && (attack || spareSpell || spareBook)
                 && q[0]<=.025 && q[1]<=.04 && votes[0]<64)return (0,"reserve");
            if(original==0 && n==2 && prep && resilient && ready==1 && cash<cost && spareBook && free
                 && gap<=.75 && q[1]>=-.15 && q[0]>=-.12)return (1,"equip");
            if(tapped && (!bagPlay || prep))return (original,"refresh");
            if(original==1 && n==2 && ready==0 && !shield && gap>=.5 && q[0]<0
                 && q[1]<=-.06 && votes[1]<=24)return (0,"survey");
            return (original,"retain");
        }
        var (winner,gate)=Decide();
        int selected=slots[winner],dir=winner==1?1:-1;
        string kind=winner==0?"attic":"cellar";
        bool trace=System.Environment.GetEnvironmentVariable("ARKHAM_COMPANION_TRACE")=="1";
        string F(double val)=>val.ToString("F10",CultureInfo.InvariantCulture);
        if(trace)GD.Print($"COMPANION_ROOMSCORE seq={seq} hash={RoomWeights20.Digest} family=hall base={ActionId(b)} pick={ActionId(selected)} kind={kind} gate={gate} slots={string.Join(",",slots)} edge=0 dir={dir} q={string.Join(",",q.Select(F))} votes={string.Join(",",votes)} x={string.Join(",",x)}");
        if(selected==b || selected<0 || Property(choices[selected],"Enabled")is not true)return baseline;
        string why=gate switch{
            "reserve"=>"这一步进房后没有普通行动，手里的攻击牌还没出。上阁楼承受恐惧，先保留生命。",
            "equip"=>"已有攻击手段，进地窖后还剩两动，有机会补资源再装备。进房后再看实际菜单。",
            _=>"场上还没有就绪的攻击手段。先上阁楼保留生命，争取用剩下的行动调查。"
        };
        reason=$"余 {act} 动，{hp} 血，{san} 理智。"+why;
        if(trace)GD.Print($"COMPANION_APPROACH phase=roomvalue base={ActionId(b)} pick={ActionId(selected)} seq={seq} kind={kind} gate={gate} gain={F(dir*q[0])} {reason}");
        return choices[selected];
    }
}
