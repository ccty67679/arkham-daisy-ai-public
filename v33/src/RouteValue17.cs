using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using Godot;

namespace LocalCompanion;
public static partial class Companion
{
    // Use only this public question and the two in-process proposals on its menu.
    // Never queue an ability or advance a turn from the same evaluation.
    private static object RouteValue17(object model,object[] choices,object baseline,object earlier,string seq,string roundText,out string reason)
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
        int b=Array.IndexOf(choices,baseline),p=Array.IndexOf(choices,earlier);
        if(b<0 || p<0 || Count(me,"Actions")!=1 || place is not ("01112" or "01113" or "01114") ||
           PublicItems(model,"EngagedWith",me).Any() || !int.TryParse(roundText,out int round))return baseline;
        var raw=CardRaw(me);var used=Part(raw,"usedAdditionalActions");var acts=Part(raw,"actionsTaken");
        if(used.ValueKind==JsonValueKind.Array && used.GetRawText().Contains("\"Tome\""))return baseline;
        bool evaded=acts.ValueKind==JsonValueKind.Array && acts.EnumerateArray().Any(z=>z.ValueKind==JsonValueKind.Array &&
                    z.EnumerateArray().Any(t=>t.ValueKind==JsonValueKind.String && t.GetString()=="Evade"));
        int hp=Count(me,"Health")-Count(me,"Damage"),san=Count(me,"Sanity")-Count(me,"Horror"),cl=Count(me,"Clues");
        if(hp>2 && (place!="01112" || cl>=3))return baseline;
        int cash=Count(me,"Resources"),local=Count(here,"Clues");
        var hand=((IEnumerable<(string Id,string Code)>)Call(model,"Hand",me)).Select(t=>(t.Id,Code:Gathering.CoreCatalog.Normalize(t.Code))).ToArray();
        if(hand.Any(t=>!Learned13.Icons.ContainsKey(t.Code)))return baseline;
        var assets=PublicItems(model,"AssetsOf",me);
        bool Has(string c)=>assets.Any(t=>Code(t)==c);
        bool InHand(string c)=>hand.Any(t=>t.Code==c);
        int Find(Func<object,bool> test)=>Array.FindIndex(choices,z=>Property(z,"Enabled")is true && test(z));
        int Play(string c)=>Find(z=>Value(z,"Tag")=="TargetLabel" && hand.Any(t=>t.Id==Value(z,"TargetId") && t.Code==c)
                       && ContainsTag(Part(CardRaw(z),"messages"),"InitiatePlayCardWithWindows"));
        int Move(string c)=>Find(z=>{
            var a=Part(CardRaw(z),"ability");
            return Number(a,"index")==104 && Str(a,"cardCode").TrimStart('c')==c;
        });
        int med=Play("01035"),student=Has("08083")?-1:Play("08083"),attackBook=Play("07159");
        int[] slots;string family;
        if(hp<=2 && b==med && b!=p){family="setup";slots=new[]{p,b,-1};}
        else if(place=="01112" && cl<3) {
            family="hall";slots=new[]{Play("01031"),Move("01113"),Move("01114")};
            if(slots.Any(i=>i<0))return baseline;
        }else if(place!="01112" && hp==1){
            family="heal";slots=new[]{Move("01112"),Has("01035")?-1:med,student};
            if(slots[0]<0 || (slots[1]<0 && slots[2]<0))return baseline;
        }else return baseline;
        int original=Array.IndexOf(slots,b);
        if(original<0)return baseline;
        int Tokens(object a,string key){
            var tok=Part(CardRaw(a),"tokens");
            return tok.ValueKind==JsonValueKind.Array?tok.EnumerateArray().Where(z=>z[0].GetString()==key).Sum(z=>z[1].GetInt32()):0;
        }
        bool deep=assets.Any(t=>Code(t)=="07159" && !PublicFlag(t,"exhausted"));
        bool spell=assets.Any(t=>Code(t)=="01060" && Tokens(t,"Charge")>0);
        int secrets=assets.Where(t=>Code(t)=="60233").Sum(t=>Tokens(t,"Secret"));
        bool armed=deep || spell || secrets>=4,damage=InHand("07159") || InHand("01060") || InHand("06201");
        int books=assets.Count(t=>Code(t) is "07159" or "01031" or "01035" or "01009" or "60233");
        bool bag=Has("01008"),ally=Has("08083"),coat=Has("02272"),weak=Has("01009"),full=books>=(bag?4:2);
        bool opening=place=="01112" && cl==0, wild=InHand("07032"),bookOption=med>=0 && !Has("01035");
        int Icons(int key)=>Math.Min(4,hand.Where(t=>t.Code is not ("07032" or "01031" or "01035")).Sum(t=>Learned13.Icons[t.Code][key]));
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
        int[] x={
            Math.Min(5,hp),Math.Min(9,san),Math.Min(7,cash),Math.Min(8,hand.Length),Math.Min(6,round),Math.Min(3,cl),Math.Min(2,local),B(place=="01113"),B(place=="01114"),B(evaded),
            books,B(full),B(bag),B(ally),B(coat),B(weak),B(deep),B(spell),Math.Min(5,secrets),B(armed),
            B(InHand("07159")),B(InHand("01060")),B(InHand("06201")),B(InHand("08083")),B(InHand("01035")),B(InHand("02272")),B(InHand("01065")),B(wild),
            Icons(2),intel,Icons(1),Icons(3),B(InHand("01088")),B(InHand("01090")),rooms[0],rooms[1],rooms[2],rooms[3],rooms[4],
            B(cash>=5),B(cl==2),B(opening),B(opening && (armed || damage)),B(opening && cash>=3 && (intel>=2 || wild)),B(cl>=2 && armed),
            B(cash<=3 && !armed),B(ally || coat),B(ally && intel>=2),B(InHand("01088") && cash<=3),
            B(deep && cl>=3),B(cl>=3 && (ally || coat)),B(weak && cl>=3),B(armed && cl>=3),B(!armed && !damage),
            B(cl>=3 && hp==1),B(intel>=2 && !weak),B(bookOption && student<0),B(student>=0 && !bookOption)
        };
        double[] q=new double[3];int[] votes=new int[3];int[] pairs=new int[9];
        if(family!="setup"){
            var fit=RouteWeights17.Fit[family=="hall"?0:1];
            double ValueOf(double[] c){
                if(c.Length!=x.Length+1)throw new InvalidOperationException("route inputs");
                double y=c[0];for(int k=0;k<x.Length;k++)y+=x[k]*c[k+1];
                return y;
            }
            foreach(var row in fit){
                double a=ValueOf(row[0]),c=ValueOf(row[1]),e=ValueOf(row[2]);
                var scores=new double[]{0,slots[1]<0?0:a,slots[2]<0?0:c};
                if(slots[1]>=0 && slots[2]>=0){scores[1]=(2*a+c-e)/3;scores[2]=(a+2*c+e)/3;}
                for(int i=0;i<3;i++){
                    q[i]+=scores[i];bool best=slots[i]>=0;
                    for(int j=0;j<3;j++){
                        if(scores[i]-scores[j]>1e-10)pairs[3*i+j]++;
                        if(slots[j]>=0 && scores[j]-scores[i]>1e-10)best=false;
                    }
                    if(best)votes[i]++;
                }
            }
            for(int i=0;i<3;i++){q[i]/=fit.Length;if(!double.IsFinite(q[i]))return baseline;}
        }
        bool RoomSafe(int i)=>(i==1?san:hp)>1 && rooms[i-1]!=0 && rooms[i+1]==0;
        (int,string) Stay(string tag)=>(original,tag);
        (int,string) Decide(){
            if(family=="setup"){
                if(weak || evaded)return Stay("risk");
                if(hp==2 && (ally || coat) && !armed && (p==attackBook || p==Play("01060") || p==Play("60233")))return (0,"equipment");
                if(hp==2 && cl==2 && (ally || coat) && armed &&
                   (p==Move("01113") && RoomSafe(1) || p==Move("01114") && RoomSafe(2)))return (0,"lastmove");
                if(full && armed && cl==2 && local>0 && Number(Part(CardRaw(earlier),"ability"),"index")==103)return (0,"lastclue");
                return Stay("outside");
            }
            if(family=="hall"){
                if(weak || full || evaded)return Stay("occupied");
                if(armed && cl>=2)return Stay("progress");
                var eligible=new[]{1,2}.Where(RoomSafe).ToArray();
                if(eligible.Length==0)return Stay("blocked");
                if(original==0){
                    var good=eligible.Where(i=>q[i]>=.045 && pairs[3*i]>=60).ToArray();
                    if(good.Length==0)return Stay("uncertain");
                    if(wild && !(ally && intel>=2) && cl==0)return Stay("reserve");
                    if(good.Length>1 && Math.Abs(q[1]-q[2])<.055)return (hp*9<=san*5?1:2,"health");
                    return (good.OrderByDescending(i=>q[i]).First(),"advance");
                }
                int alt=3-original;
                if(q[original]<=-.042 && pairs[original]>=60 && (!eligible.Contains(alt) || q[alt]<.045 || pairs[3*alt]<60))return (0,"study");
                if(eligible.Contains(alt) && q[alt]>.04 && q[alt]-q[original]>.12 && pairs[3*alt+original]>=68 && pairs[3*alt]>=61)return (alt,"room");
                return Stay("retain");
            }
            if(evaded || weak || cl<3)return Stay("route");
            if(original!=0)return Stay("treated");
            bool canBook=slots[1]>=0 && !full,canAlly=slots[2]>=0;
            if(san<=1)return Stay("sanity");
            if(canAlly && !armed && !damage && q[2]>=-.01 && pairs[6]>=48 && (!canBook || pairs[7]>=56))return (2,"buffer");
            if(canBook && canAlly){
                if(armed && q[1]>=.02 && pairs[3]>=56)return (1,"ready");
                if(!armed && q[2]>=.02 && pairs[6]>=56)return (2,"cover");
            }
            if(cash<=2 && armed)return Stay("reserve");
            var valid=new[]{1,2}.Where(i=>(i==1?canBook:canAlly) && q[i]>=.10 && pairs[3*i]>=80).ToArray();
            if(valid.Length>0)return (valid.OrderByDescending(i=>q[i]).First(),"survive");
            return Stay("low");
        }
        var (winner,gate)=Decide();int selected=slots[winner];
        string kind=family=="setup"?"preserve":family=="hall"?new[]{"study","attic","cellar"}[winner]:new[]{"return","medical","student"}[winner];
        bool trace=System.Environment.GetEnvironmentVariable("ARKHAM_COMPANION_TRACE")=="1";
        string F(double v)=>v.ToString("F10",CultureInfo.InvariantCulture);
        if(trace)GD.Print($"COMPANION_ROUTESCORE seq={seq} hash={RouteWeights17.Digest} family={family} prior={ActionId(p)} base={ActionId(b)} pick={ActionId(selected)} kind={kind} gate={gate} slots={string.Join(",",slots)} q={string.Join(",",q.Select(F))} votes={string.Join(",",votes)} pairs={string.Join(",",pairs)} x={string.Join(",",x)}");
        if(selected==b || selected<0 || Property(choices[selected],"Enabled") is not true)return baseline;
        string why=gate switch{
            "lastclue"=>"两个手部槽都在用，先争取最后一条线索，保留攻击手段。",
            "lastmove"=>"已有攻击和承伤手段，先去取最后一条线索。",
            "equipment"=>"已有承伤手段，先补攻击能力。",
            _=>kind switch{
                "study"=>"移动的收益不稳，先出智慧古书，再看本轮能否发动。",
                "attic"=>"先去阁楼，保留资源和下轮的调查行动。",
                "cellar"=>"先去地窖，结算进场效果后重算调查机会。",
                "student"=>"先出医学生，恢复生命并让同伴分担风险。",
                _=>"先出医学教科书，保留典籍行动尝试治疗。"
            }
        };
        reason=$"余 1 动，{hp} 血，{cl} 线索。"+why;
        if(trace)GD.Print($"COMPANION_APPROACH phase=routevalue base={ActionId(b)} pick={ActionId(selected)} seq={seq} kind={kind} gate={gate} gain={F(q[winner]-q[original])} {reason}");
        return choices[selected];
    }
}

