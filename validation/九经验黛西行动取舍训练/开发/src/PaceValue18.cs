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
    private static object PaceValue18(object model,object[] choices,object baseline,string seq,string roundText,out string reason)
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
        if(b<0 || act<1 || act>3 || place is not ("01112" or "01113" or "01114") ||
           PublicItems(model,"EngagedWith",me).Any() || !int.TryParse(roundText,out int round))return baseline;
        var investigatorData=CardRaw(me);var used=Part(investigatorData,"usedAdditionalActions");var acts=Part(investigatorData,"actionsTaken");
        bool free=!(used.ValueKind==JsonValueKind.Array && used.GetRawText().Contains("\"Tome\""));
        bool evaded=acts.ValueKind==JsonValueKind.Array && acts.EnumerateArray().Any(z=>z.ValueKind==JsonValueKind.Array &&
                    z.EnumerateArray().Any(t=>t.ValueKind==JsonValueKind.String && t.GetString()=="Evade"));
        int hp=Count(me,"Health")-Count(me,"Damage"),san=Count(me,"Sanity")-Count(me,"Horror"),cl=Count(me,"Clues");
        if(place=="01112"?cl!=0:hp!=1 || (act!=1 && act!=3) || !free)return baseline;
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
        int Investigate()=>Find(z=>{
            var a=Part(CardRaw(z),"ability");
            return Number(a,"index")==103 && Str(a,"cardCode").TrimStart('c')==place;
        });
        int med=Has("01035")?-1:Play("01035"),student=Has("08083")?-1:Play("08083");
        string family;int[] slots;
        if(place=="01112"){
            family="hall";
            slots=new[]{act==1 && free?Play("01031"):-1,Move("01113"),Move("01114")};
            if(slots[1]<0 || slots[2]<0)return baseline;
        }else if(act==1 && cl>=3 && b==Play("07159") && Move("01112")>=0){
            family="bank";slots=new[]{b,Move("01112")};
        }else if(act==3){
            var a=Part(CardRaw(baseline),"ability");
            if(cl>=3 || local<=0 || Number(a,"index")!=1 || Str(a,"cardCode").TrimStart('c')!="01035" || Investigate()<0)return baseline;
            family="delay";slots=new[]{b,Investigate()};
        }else{
            family="life";
            slots=new[]{Move("01112"),med,student,cl<3 && local>0?Investigate():-1};
            if(slots[0]<0 || (med<0 && student<0))return baseline;
        }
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
        bool wild=InHand("07032");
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
        if(family=="hall" && (rooms[0]!=-1 || rooms[1]!=-1))return baseline;
        bool armor=assets.Any(t=>Code(t)=="02272" && Tokens(t,"Damage")==0);
        bool aid=assets.Any(t=>Code(t)=="08083" && Tokens(t,"Damage")==0);
        bool shield=armor || aid;
        int ready=B(deep)+B(spell)+B(secrets>=4);
        int wilds=hand.Count(t=>t.Code=="07032");
        bool spare=intel>=2;
        int[] x={
            Math.Min(5,hp),Math.Min(9,san),Math.Min(7,cash),Math.Min(8,hand.Length),Math.Min(6,round),Math.Min(3,cl),Math.Min(2,local),B(place=="01113"),B(place=="01114"),B(evaded),
            books,B(full),B(bag),B(ally),B(coat),B(weak),B(deep),B(spell),Math.Min(5,secrets),B(armed),
            B(InHand("07159")),B(InHand("01060")),B(InHand("06201")),B(InHand("08083")),B(InHand("01035")),B(InHand("02272")),B(InHand("01065")),B(wild),
            Icons(2),intel,Icons(1),Icons(3),B(InHand("01088")),B(InHand("01090")),rooms[0],rooms[1],rooms[2],rooms[3],rooms[4],
            act,B(free),B(cash<=2),B(ready>=2),B(assets.Any(t=>Code(t)=="07159" && PublicFlag(t,"exhausted"))),
            hand.Count(t=>t.Code=="05032"),B(wild && (spare || wilds>1)),Math.Min(2,hand.Count(t=>t.Code is "01090" or "01093" or "07032")),B(shield),
            B(spare && !weak),B(cl>=2 && local>0),B(cl<3 && local==1),B(cash==2 && InHand("08083")),
            act>=2?Math.Max(wilds,B(spare)):0,B(armed || damage),B(armor || InHand("02272")),B(san<=3),
            B(armed && (damage || ready>1)),B(armed && shield),B(armed && act>=2),
            B(hp<4 || rooms[4]>0),B(cash>=5 && free),B(wild && cash>=4),B(!aid && InHand("08083") && cash>=2),
            B(wild && (damage || InHand("01088"))),B(ready>=2 && InHand("08083")),B(shield && local>0 && cl<3)
        };
        // All pairwise scores are computed from the same pre-action public state.
        // rooms = cellar minus attic. study = book minus the average of both routes.
        var fit=PaceWeights18.Fit;
        int bags=fit[0].Length;
        double[] q=new double[9],raw=new double[9];int[] votes=new int[9];
        if(family!="delay" && family!="bank")for(int n=0;n<bags;n++){
            for(int l=0;l<7;l++){
                var w=fit[l][n];
                if(w.Length!=x.Length+1)throw new InvalidOperationException("pace inputs");
                double y=w[0];for(int i=0;i<x.Length;i++)y+=w[i+1]*x[i];
                raw[l]=y;
            }
            raw[7]=raw[1]+.5*raw[0];raw[8]=raw[1]-.5*raw[0];
            for(int l=0;l<9;l++){
                if(!double.IsFinite(raw[l]))return baseline;
                if(raw[l]>1e-10)votes[l]++;
                q[l]+=raw[l];
            }
        }
        for(int l=0;l<9;l++)q[l]/=bags;
        (int,string,int,int) Stay(string why)=>(original,why,-1,0);
        (int,string,int,int) Decide(){
            bool Safe(int i)=>rooms[i+1]==0 && (i==1?san:hp)>1;
            if(family=="bank"){
                if(spell && InHand("05032") && cash<=2 && !weak && !evaded && rooms[4]==0 && san>=3)
                    return (1,"saveCash",-1,0);
                return Stay("equipment");
            }
            if(family=="delay"){
                if(weak || shield || evaded || rooms[place=="01113"?2:3]!=0)return Stay("exposed");
                if(armed)return (1,"progress",-1,0);
                return Stay("delayrisk");
            }
            if(family=="life"){
                if(weak || evaded || san<=1)return Stay("caution");
                if(cl>=3 && original==0 && student>=0 && ready>=2 && !shield && q[3]>=.10 && votes[3]>=64)
                    return (2,"soak",3,1);
                return Stay("continue");
            }
            if(rooms[4]!=0 || hp<3 || san<4)return Stay("hazard");
            if(original!=2 && act==1 && !armed && !weak && wild && (damage || InHand("01088")) && cash>=4 && hp>=4 && Safe(2)){
                if(original==0 && q[8]<=-.05 && votes[8]<=24)return (2,"prepared",8,-1);
                if(original==1 && q[0]>=-.04)return (2,"icons",-1,0);
            }
            if(original==2 && armed && !wild && Safe(1)){
                if(act==1 && evaded && q[0]<=-.03 && votes[0]<=24)return (1,"escape",0,-1);
                if((act==1 || (act==3 && cash<=2)) && q[0]<=-.10 && votes[0]<=16)return (1,"tempo",0,-1);
            }
            return Stay("retain");
        }
        var (winner,gate,edge,direction)=Decide();
        int selected=slots[winner];
        double gain=edge>=0?q[edge]*direction:0;
        string kind=family=="bank"?new[]{"deep","return"}[winner]:family=="delay"?new[]{"textbook","investigate"}[winner]:family=="hall"?new[]{"study","attic","cellar"}[winner]:new[]{"return","medical","student","investigate"}[winner];
        bool trace=System.Environment.GetEnvironmentVariable("ARKHAM_COMPANION_TRACE")=="1";
        string F(double val)=>val.ToString("F10",CultureInfo.InvariantCulture);
        if(trace)GD.Print($"COMPANION_PACESCORE seq={seq} hash={PaceWeights18.Digest} family={family} base={ActionId(b)} pick={ActionId(selected)} kind={kind} gate={gate} slots={string.Join(",",slots)} edge={edge} dir={direction} q={string.Join(",",q.Select(F))} votes={string.Join(",",votes)} x={string.Join(",",x)}");
        if(selected==b || selected<0 || Property(choices[selected],"Enabled")is not true)return baseline;
        string why=kind switch{
            "cellar"=>"手牌可以加强高难度调查，先去地窖，进场后再核对可投入的图标。",
            "attic"=>"先在阁楼调查，保留生命和手牌，再准备进入地窖。",
            "study"=>"先出智慧古书，等结算后再看能否用典籍行动找牌。",
            "student"=>"现有攻击手段足够，先让医学生治疗和承伤，避免一血遭遇反击。",
            "investigate"=>"治疗失败可能直接被击败，先调查，保留典籍行动并等结算后重算。",
            "medical"=>"先打出医学教科书，结算后再看是否能用典籍行动治疗。",
            _=>"保留手牌和资源，先回走廊。"
        };
        reason=$"余 {act} 动，{hp} 血，{cl} 线索。"+why;
        if(trace)GD.Print($"COMPANION_APPROACH phase=pacevalue base={ActionId(b)} pick={ActionId(selected)} seq={seq} kind={kind} gate={gate} gain={F(gain)} {reason}");
        return choices[selected];
    }
}

