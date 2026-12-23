using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;
using System.Globalization;
using Godot;
namespace LocalCompanion;
public static partial class Companion
{
    // Input fields are public projections only. Opaque target ids are used only to look up visible card codes.
    private static object ArkhamNet(object model,object[] options,object original,string seq,string roundText,out string why)
    {
        why=null;
        int baseline=Array.IndexOf(options,original);
        if(baseline<0||options.Length<2||roster.Length!=1||Items(model,"Investigators").Length!=1||
           Value(model,"Difficulty")!="Standard"||Str((JsonElement)Property(model,"Scenario"),"id").TrimStart('c')!="01104")return original;
        var me=Property(model,"Me");if(me==null||Value(me,"Code").TrimStart('c')!="01002")return original;
        string C(object o)=>o==null?"":Value(o,"Code").TrimStart('c');
        var here=Property(model,"MyLocation");var raw=CardRaw(me);
        int Tk(object a,string k){
            if(a==null)return 0;
            var tok=Part(CardRaw(a),"tokens");
            return tok.ValueKind==JsonValueKind.Array?tok.EnumerateArray().Where(t=>t[0].GetString()==k).Sum(t=>t[1].GetInt32()):0;
        }
        int B(bool v)=>v?1:0;
        string Txt(JsonElement a)=>a.ValueKind==JsonValueKind.String?a.GetString():"";
        var hand=((IEnumerable<(string Id,string Code)>)Call(model,"Hand",me)).Select(k=>(k.Id,Code:Gathering.CoreCatalog.Normalize(k.Code))).ToArray();
        var own=PublicItems(model,"AssetsOf",me).Where(o=>Str(Part(CardRaw(o),"placement"),"tag") is "InPlayArea" or "InThreatArea").ToArray();
        var enemies=PublicItems(model,"EngagedWith",me);
        var priest=Items(model,"Enemies").FirstOrDefault(t=>C(t)=="01116");
        var ids=new Dictionary<string,string>();
        foreach(var t in hand)ids[t.Id]=t.Code;
        foreach(var t in own)ids[Value(t,"Id")]=C(t);
        string Label(object choice){
            var el=CardRaw(choice);var target=Part(el,"target");var ab=Part(el,"ability");
            string code=Str(ab,"cardCode").TrimStart('c');
            if(code==""&&ids.TryGetValue(Str(target,"contents"),out string k))code=k;
            var i=Part(ab,"index");var ms=Part(el,"messages");
            return string.Join("|",Str(el,"tag"),code,i.ValueKind==JsonValueKind.Number?i.GetInt32().ToString():"",
               Txt(Part(Part(Part(ab,"type"),"actions"),"contents")),Str(Part(el,"component"),"tokenType"),Str(target,"tag"),
               ms.ValueKind==JsonValueKind.Array&&ms.GetArrayLength()>0?Str(ms[0],"tag"):"");
        }
        string[] menu=options.Select(Label).ToArray();
        string tag=Value(model,"QuestionTag"),loc=C(here),act=C(Property(model,"Act"));
        int rd=int.TryParse(roundText,out int round)?round:0;
        int hp=(Number(raw,"health")??0)-Tk(me,"Damage"),san=(Number(raw,"sanity")??0)-Tk(me,"Horror");
        int n=(Number(raw,"remainingActions")??0),r=Tk(me,"Resource"),c=Tk(me,"Clue"),local=Tk(here,"Clue"),pr=priest==null?-1:Tk(priest,"Damage");
        var used=Part(raw,"usedAdditionalActions");bool spent=used.ValueKind==JsonValueKind.Array&&used.GetRawText().Contains("Tome");
        var keys=new List<string>{"q"+tag,"L"+loc,"T"+act,"R"+Math.Min(10,rd),"h"+hp,"s"+san,"n"+n,
            "c"+c,"m"+Math.Min(8,r),"l"+local,"p"+pr,"e"+enemies.Length,"u"+B(spent),"z"+hand.Length,"a"+own.Length,"b"+menu.Length};
        foreach(var h in hand)keys.Add("H"+h.Code);
        foreach(var t in own){
            string k=C(t);keys.Add("B"+k);keys.Add("X"+k+B(PublicFlag(t,"exhausted")));
            if(k=="60233")keys.Add("secret"+Tk(t,"Secret"));
            if(k=="01060")keys.Add("ammo"+Tk(t,"Charge"));
            if(Tk(t,"Damage")>0)keys.Add("hurt"+k);
        }
        foreach(var t in enemies){
            string k=C(t);keys.Add("E"+k);keys.Add("D"+k+":"+Tk(t,"Damage"));keys.Add("F"+k+B(PublicFlag(t,"exhausted")));
        }
        foreach(var lab in menu.Distinct())keys.Add("o"+lab);
        bool battle=pr>=0 && act=="01110";
        int CountOn(string code,string tok)=>own.Where(t=>C(t)==code).Sum(t=>Tk(t,tok));
        object Asset(string code)=>own.FirstOrDefault(t=>C(t)==code);
        int CardIcons(int ic)=>hand.Where(h=>h.Code!="07032").Sum(h=>CombatWeights.Icons.TryGetValue(h.Code,out var v)?v[ic]:0);
        int will=CardIcons(1),combat=CardIcons(2),agility=CardIcons(3);
        var lt=Asset("01117");var student=Asset("08083");
        int ally=B(lt!=null&&!PublicFlag(lt,"exhausted"));
        int soak=(lt==null?0:Math.Max(0,3-Tk(lt,"Damage")))+(student==null?0:Math.Max(0,1-Tk(student,"Damage")));
        int calm=(lt==null?0:Math.Max(0,3-CountOn("01117","Horror")))+(student==null?0:Math.Max(0,1-CountOn("08083","Horror")));
        int sec=Tk(Asset("60233"),"Secret"),doom=CountOn("07159","Doom"),gap=5-pr;
        var taken=Part(raw,"actionsTaken");
        int ev=taken.ValueKind==JsonValueKind.Array?taken.EnumerateArray().Count(turn=>turn.ValueKind==JsonValueKind.Array&&turn.EnumerateArray().Any(a=>Txt(a)=="Evade")):0;
        if(battle){
            keys.AddRange(new[]{"@e"+Math.Min(2,ev),"@d"+Math.Min(3,doom),"@c"+Math.Min(3,combat),"@w"+Math.Min(3,will),"@a"+Math.Min(2,agility)});
            bool exit=menu.Any(a=>a.Contains("|Resign|"));
            bool[] flags={ally!=0,soak>0,calm>0,hp+soak>2&&san+calm>2,hp+soak>4&&san+calm>4,menu.Any(a=>a.Contains("|Fight|")),exit,
              !exit&&menu.Any(a=>a.Contains("01115|104|Move"))&&n>=2,n==1,sec>0,sec>=2,gap<=2+ally,gap<=1+ally,gap<=1+ally+doom,
              menu.Any(a=>a.Contains("01060|1|Fight")),menu.Any(a=>a.Contains("07159|1|Fight"))};
            for(int i=0;i<flags.Length;i++)if(flags[i])keys.Add("@f"+i);
        }
        int[] Codes(IEnumerable<string> terms,Dictionary<string,int> map)=>terms.Where(map.ContainsKey).Select(t=>map[t]).OrderBy(t=>t).ToArray();
        int[] Encode(string label){
            string[] a=label.Split('|');var tokens=new List<string>{"!"+label,"g"+a[0]};
            for(int i=1;i<a.Length;i++)if(a[i]!="")tokens.Add("kivtym"[i-1]+a[i]);
            return Codes(tokens,battle?CombatWeights.action:ArkhamWeights.action);
        }
        var stateCodes=Codes(keys,battle?CombatWeights.state:ArkhamWeights.state);var moves=menu.Select(Encode).ToArray();
        var w=battle?CombatWeights.W:ArkhamWeights.W;
        int at=0;
        float[] Dense(float[] prev,int din,int size,bool relu){
            int matrix=at;at+=din*size;
            var outp=new float[size];
            if(prev==null){
                foreach(int i in stateCodes)for(int j=0;j<size;j++)outp[j]+=w[matrix+i*size+j];
            }else{
                for(int i=0;i<din;i++)if(prev[i]!=0)for(int j=0;j<size;j++)outp[j]+=prev[i]*w[matrix+i*size+j];
            }
            for(int j=0;j<size;j++){
                outp[j]+=w[at++];
                if(relu&&outp[j]<0)outp[j]=0;
            }
            return outp;
        }
        float[] one=Dense(null,battle?288:256,512,true),two=Dense(one,512,384,true),result=Dense(two,384,291,false);
        if(at+192*288!=w.Length)throw new InvalidOperationException("invalid ArkhamNet layout");
        double[] p=new double[menu.Length],q=new double[menu.Length],value=new double[]{result[288],result[289],result[290]};
        for(int i=0;i<moves.Length;i++){
            foreach(int row in moves[i]){
                int offset=at+row*288;
                for(int j=0;j<192;j++)p[i]+=w[offset+j]*result[j];
                for(int j=192;j<288;j++)q[i]+=w[offset+j]*result[j];
            }
        }
        void Soft(double[] x){
            double max=x.Max(),z=0;
            for(int i=0;i<x.Length;i++){x[i]=Math.Exp(x[i]-max);z+=x[i];}
            for(int i=0;i<x.Length;i++)x[i]/=z;
        }
        Soft(p);Soft(value);
        if(p.Concat(q).Concat(value).Any(t=>!double.IsFinite(t)))throw new InvalidOperationException("score");
        bool Has(string code)=>own.Any(t=>C(t)==code);
        bool Held(string code)=>hand.Any(t=>t.Code==code);
        int Find(string prefix)=>Array.FindIndex(menu,t=>t.StartsWith(prefix,StringComparison.Ordinal));
        (int,string) SelectMove(){
            if(tag!="PlayerWindowChooseOne")return (baseline,"timing");
            if(act!="01109"||pr>=0||c>=3)return (baseline,"stage");
            if(n<1||hp<3||san<3||enemies.Length>0||Has("01009"))return (baseline,"risk");
            bool ready=own.Any(t=>C(t)=="60233"&&Tk(t,"Secret")>=4||C(t)=="07159"&&!PublicFlag(t,"exhausted")||C(t)=="01060"&&Tk(t,"Charge")>0);
            int up=Find("AbilityLabel|01113|104|"),down=Find("AbilityLabel|01114|104|");
            if(loc=="01112"&&n==3&&c==0&&up>=0&&down>=0&&(baseline==up||baseline==down)){
                if(baseline==down&&r<=1&&san>=5&&!Held("08083")&&ready&&p[up]>=.12&&q[up]-q[baseline]>=.15)return(up,"lowCash");
                if(baseline==up&&hp==3&&r>=5&&!ready&&!spent&&!Has("02272")&&!Has("08083")&&Find("TargetLabel|02272|")>=0&&Find("TargetLabel|01035|")>=0&&p[down]>=.20)return(down,"guard");
                return (baseline,"door");
            }
            if(loc is not ("01113" or "01114")||local<=0)return (baseline,"place");
            int k=Find("AbilityLabel|"+loc+"|103|");
            if(k<0||baseline==k)return (baseline,"investigating");
            if(value[1]>.70)return (baseline,"survival");
            if(Array.IndexOf(p,p.Max())!=k)return (baseline,"policy");
            string b=menu[baseline];
            if(b.StartsWith("TargetLabel|01008|")){
                if(n>Math.Min(3-c,local)&&(r>2||spent||!Held("01035")||Has("01035")))return (baseline,"spare");
                bool Book(string a)=>a is "07159" or "60233" or "01031" or "01035" or "01009";
                if(hand.Count(t=>Book(t.Code))+own.Count(t=>Book(C(t)))>2)return (baseline,"hands");
                if(p[k]>=.55&&p[k]-p[baseline]>=.08&&(n>1||p[k]>=.85&&q[k]>q[baseline]+.05))return(k,"bag");
            }
            if(b.StartsWith("ComponentLabel|")&&(b.EndsWith("|DrawCards")||b.EndsWith("|TakeResources"))){
                if(c>=2)return(baseline,"lastClue");
                if(b.EndsWith("|TakeResources")){
                    if((r==1&&(Held("08083")||Held("07159")))||(r==2&&Held("01060")&&!ready))return (baseline,"fund");
                    if(n==1&&ready&&p[k]>=.58&&q[k]-q[baseline]>=.20)return (k,"lastTry");
                }
                if(loc=="01114"&&b.EndsWith("|DrawCards")&&!hand.Any(t=>t.Code is "07032" or "01090" or "01093" or "01008"))return(baseline,"icons");
                if(p[k]>=(n>1?.86:.95)&&q[k]>=q[baseline]&&(r>=1||n>1))return(k,"progress");
            }
            return(baseline,"margin");
        }
        bool trace=System.Environment.GetEnvironmentVariable("ARKHAM_COMPANION_TRACE")=="1";
        const bool neural=true;
        const bool shadow30=false;
        const bool audit30=false;
        bool Afflicted(string code)=>Items(model,"Treacheries").Any(t=>C(t)==code&&
            Str(Part(CardRaw(t),"placement"),"contents")==Value(me,"Id"));
        bool haunt=Afflicted("01098"),silenced=Afflicted("01165");
        // Deny Existence costs zero. Dissonant Voices prevents playing it, but
        // does not remove its wild icon. The native response remains decisive.
        bool canDeny=Held("05032")&&!silenced;
        bool reserveDeny=canDeny&&((hp+soak<=2)!=(san+calm<=2));
        bool Active(int i)=>i>=0&&i<options.Length&&Property(options[i],"Enabled") is true;
        string N(double t)=>t.ToString("G9",CultureInfo.InvariantCulture);
        int offered=-1,learned=-1,eligiblePairs=0;
        double advantage=0;int examples=0;
        string pairName="none",protection="none",explain="none";
        bool trusted=false;
        void Offer(int from,int to,string veto,bool allow){
            if(!Active(to)||!Active(from)||from==to)return;
            var test=Gate27.Compare(keys,menu,from,to);
            // This pair has fifteen fit seeds but zero different outcomes.
            // A nonzero margin here is wholly transferred from other pairs.
            if(veto=="none"&&test.pair=="boss-fight-priestEvade")veto="noContrast";
            bool supported=test.support>=15&&test.delta>=.10;
            string reason=veto!="none"?veto:test.support<15?"sample":test.delta<.10?"margin":"ok";
            if(trace)GD.Print($"COMPANION_PAIR27 seq={seq} from={from} to={to} pair={test.pair} delta={N(test.delta)} support={test.support} reason={reason} admit={B(allow)}");
            if(allow&&veto=="none"&&test.support>=15)eligiblePairs++;
            if(offered<0||test.delta>advantage){
                offered=to;advantage=test.delta;examples=test.support;pairName=test.pair;protection=reason;
            }
            if(allow&&supported&&veto=="none"&&
                (learned<0||test.delta>Gate27.Compare(keys,menu,from,learned).delta)){
                learned=to;trusted=true;
            }
        }
        
        int ruleIndex=baseline;
        bool eligible=false;
        Search30.Input mc30=null;
        bool locked30=false,chain30=false;
        int NearbyGhouls30(){
            bool Ghoul(object e)=>C(e) is "01116" or "01118" or "01119" or "01160" or "01161";
            var place=Part(raw,"placement");
            string locId=Str(place,"contents");
            // LocationOf can be null for an engaged enemy. Use its actual
            // visible placement and cross-check the native engagement list.
            int seen=Items(model,"Enemies").Count(e=>{
                if(!Ghoul(e))return false;
                var p30=Part(CardRaw(e),"placement");
                return Str(p30,"tag")=="InThreatArea"&&Str(p30,"contents")==Value(me,"Id")||
                    locId.Length>0&&Str(place,"tag")==Str(p30,"tag")&&Str(p30,"contents")==locId;
            });
            return Math.Max(seen,enemies.Count(Ghoul));
        }
        Search30.Input Public30(bool early){
            int gh=NearbyGhouls30();
            // The public 9 XP list after the paired basic weakness was assigned.
            // Never enumerate the live investigator deck. Only its visible count
            // is used to reject a projection with unaccounted public zones.
            var left30=new List<string>{"01031","60233","01008","01009","01098"};
            foreach(string id in new[]{"01035","01036","01039","01060","01065","01088","01090",
                "01093","06201","07032","07159","02272","05032","08083"}){left30.Add(id);left30.Add(id);}
            bool valid30=true;
            foreach(var h in hand)valid30&=left30.Remove(h.Code);
            foreach(var asset in own)if(C(asset)!="01117")valid30&=left30.Remove(C(asset));
            if(haunt)valid30&=left30.Remove("01098");
            var pile30=Part(raw,"discard");
            if(pile30.ValueKind==JsonValueKind.Array)
                foreach(var item in pile30.EnumerateArray())valid30&=left30.Remove(Str(item,"cardCode").TrimStart('c'));
            var count30=Part(raw,"deck");
            if(!valid30||count30.ValueKind!=JsonValueKind.Array||count30.GetArrayLength()!=left30.Count||
               hand.Length+left30.Distinct().Count()>30)left30.Clear();
            left30.Sort(StringComparer.Ordinal);
            var catalog30=hand.Select(h=>h.Code).Concat(left30.Distinct()).ToArray();
            return new Search30.Input{
                Faces=Items(model,"ChaosFaces").Select(o=>o.ToString()).ToArray(),
                Cards=catalog30,HandSize=hand.Length,
                Pool=left30.Select(code=>Array.IndexOf(catalog30,code,hand.Length)).ToArray(),
                Icons=catalog30.Select(code=>CombatWeights.Icons.TryGetValue(code,out var icons)?
                    icons.Select(i=>(int)i).ToArray():new int[4]).ToArray(),
                Hp=hp+soak,San=san+calm,Left=n,Gap=early?0:gap,Cash=r,Secrets=sec,
                Intellect=(Number(raw,"intellect")??5)-B(haunt),Will=3-B(haunt),
                Ghouls=gh,Tomes=own.Count(t=>C(t) is "01009" or "01031" or "01035" or "60233" or "07159"),
                Clues=c,Local=local,Round=rd,Attempts=ev,Ally=ally,BadSign=Has("01009"),Deny=canDeny,
                Free=!spent,Attic=loc=="01113",Early=early,HasSpell=CountOn("01060","Charge")>0,
                HasTome=Has("07159"),Silenced=silenced,Surcharge=FirstActionSurcharge(raw,"Move"),
                ResignCost=1+FirstActionSurcharge(raw,"Resign")
            };
        }
        (int,string) Early(){
            // Reach the hallway only after checking whether we can afford to
            // defend the next enemy phase. No unobserved card or encounter is read.
            if(tag=="PlayerWindowChooseOne"&&act=="01109"&&c>=3&&n>=1&&
                loc is "01113" or "01114"&&enemies.Length==0&&!silenced&&
                baseline==Find("AbilityLabel|01112|104|Move")&&sec<2){
                int tax=FirstActionSurcharge(raw,"Move");
                int Play(string card)=>Array.FindIndex(menu,v=>v.StartsWith("TargetLabel|"+card+"|")&&v.EndsWith("InitiatePlayCardWithWindows"));
                int medic=Play("08083"),grimoire=Play("60233"),abyss=Play("07159");
                int get=-1;
                // A last-action student heals on entering and can soak. Earlier in
                // the round, spending the same action can cost a genuine attack.
                if(n==1&&hp<=3&&student==null&&lt==null&&Active(medic))get=medic;
                else if(tax>0&&n==1+tax&&Active(grimoire)&&!Has("60233"))get=grimoire;
                else if(n>=2+tax&&CountOn("01060","Charge")==0&&!Has("07159")&&
                    !Has("01009")&&!(Held("06201")&&r>=2)&&Active(abyss))get=abyss;
                if(trace)GD.Print($"COMPANION_PREP27 seq={seq} move={baseline} pick={get} n={n} tax={tax} hp={hp} san={san} medic={medic} book={grimoire} tome={abyss}");
                if(get!=-1){ruleIndex=get;return(get,get==medic?"earlyMedic":get==grimoire?"earlyBook":"earlyTome");}
            }
            int cure=Find("AbilityLabel|01098|1|");
            if(cure>=0&&haunt&&tag=="PlayerWindowChooseOne"&&enemies.Length==0&&n>=2&&hp>=3&&san>=4&&
                (act=="01108"||act=="01109")&&c<3&&(Has("07159")||Has("01060"))&&
                (menu[baseline].Contains("|Investigate|")||menu[baseline].Contains("|Move|")))return(cure,"earlyClean");
            if(n==1&&c==0&&r<=1&&loc=="01114"&&menu[baseline].EndsWith("|TakeResources")&&sec>=2)
                return(baseline,"reserve");
            if(n==1&&r==0&&taken.ValueKind==JsonValueKind.Array&&taken.GetArrayLength()>0&&
                taken[taken.GetArrayLength()-1].ValueKind==JsonValueKind.Array&&
                taken[taken.GetArrayLength()-1].EnumerateArray().Any(v=>Txt(v)=="Investigate")&&Held("01036")&&menu[baseline].EndsWith("|TakeResources"))
                return(baseline,"reserveMind");
            var (proposal,reason)=SelectMove();
            if(proposal==baseline)return (baseline,reason);
            // A resource has option value when it immediately unlocks a play.
            // Check again after the action. Never enqueue an unconfirmed play.
            string fund="";
            bool LastWas(string verb)=>taken.ValueKind==JsonValueKind.Array&&taken.GetArrayLength()>0&&
                taken[taken.GetArrayLength()-1].ValueKind==JsonValueKind.Array&&
                taken[taken.GetArrayLength()-1].EnumerateArray().Any(v=>Txt(v)==verb);
            // Upkeep ordinarily supplies one resource before the next turn.
            // If we have no action left to equip, keep a promising first search.
            if(!silenced&&(n>=2||LastWas("Investigate"))&&menu[baseline].EndsWith("|TakeResources")){
                foreach(var (id,cost) in new[]{("08083",2),("01008",2),("02272",1),("07159",2),
                    ("01060",3),("01035",2),("01031",3),("60233",3)}){
                    if(Held(id)&&!Has(id)&&r+1==cost){fund=id;break;}
                }
            }
            bool stocked=hp>=4&&san>=4&&CountOn("01060","Charge")>0&&
                (Has("07159")||sec>=4||Held("07032"));
            string block=fund!=""?"pay"+fund:reason=="lowCash"&&stocked?"entry":"none";
            // The historical head did not separate doors or investigation
            // consistently. Keep the existing proposal only in unprotected states.
            Offer(baseline,proposal,block,false);
            bool keep=block=="none"&&(examples<15||advantage>=-.05);
            eligible=keep;explain=keep?"earlyAllowed":block=="none"?"negative":block;
            if(trace)GD.Print($"COMPANION_EARLY27 seq={seq} proposal={proposal} rule={baseline} reason={reason} safe={B(keep)} plan={explain} n={n} cash={r} hp={hp} actionsTax={FirstActionSurcharge(raw,"Move")}");
            return neural&&keep?(proposal,reason):(baseline,"earlyPreserve");
        }
        bool Spare32(string code)=>code is "08083" or "01031";
        bool Shield32(int after32)=>canDeny&&sec>0&&gap>=1&&gap<=2&&lt==null&&
            after32>=1&&(hp+soak<=4||san+calm<=4)&&san+calm>1&&
            enemies.Length==1&&C(enemies[0])=="01116"&&!PublicFlag(enemies[0],"exhausted")&&
            hand.Length<=12&&hand.Count(h=>h.Code=="05032")==1&&
            !hand.Any(h=>h.Code!="05032"&&!Spare32(h.Code)&&
               CombatWeights.Icons.TryGetValue(h.Code,out var glyph32)&&glyph32[1]>0);
        bool Plain32()=>loc=="01112"&&gap>0&&gap<=2&&lt==null&&!canDeny&&hand.Length<=12&&
            enemies.Length==1&&C(enemies[0])=="01116"&&!PublicFlag(enemies[0],"exhausted")&&NearbyGhouls30()==1&&
            !own.Any(o=>C(o)=="01060"&&Tk(o,"Charge")>0||C(o)=="07159"&&!PublicFlag(o,"exhausted"))&&
            !(r>=2&&Held("06201")&&!silenced);
        bool Mind33()=>loc=="01112"&&gap>0&&gap<=2&&lt==null&&!canDeny&&hand.Length<=12&&
            sec<4&&enemies.Length==1&&C(enemies[0])=="01116"&&!PublicFlag(enemies[0],"exhausted")&&
            NearbyGhouls30()==1&&!own.Any(o=>C(o)=="07159"&&!PublicFlag(o,"exhausted")||
                gap>1&&C(o)=="01060"&&Tk(o,"Charge")>0)&&!(r>=2&&Held("06201")&&!silenced);
        (int,string) Boss(){
            int exit=Find("AbilityLabel|01115|99|"),move=Find("AbilityLabel|01112|104|"),
                book=Find("AbilityLabel|07159|1|Fight"),spell=Find("AbilityLabel|01060|1|Fight"),
                basic=Find("AbilityLabel|01116|100|Fight"),avoid=Find("AbilityLabel|01116|101|Evade"),
                lita=Find("AbilityLabel|01117|1|"),skip=Find("SkipTriggersButton|");
            if(tag!="PlayerWindowChooseOne"){
                if(loc=="01112"&&baseline==skip&&Active(skip)&&canDeny&&n>=2&&hp+soak==3&&
                    san+calm<=2&&hand.Count(t=>t.Code=="05032")>=2&&
                    enemies.Length==1&&C(enemies[0])=="01116"&&!PublicFlag(enemies[0],"exhausted")&&
                    Property(model,"SkillTest") is JsonElement active32&&Str(active32,"action")=="Evade"&&
                    Str(Part(active32,"target"),"contents")==Value(priest,"Id")&&
                    FirstActionSurcharge(raw,"Move")==0){
                    for(int z32=0;z32<menu.Length;z32++){
                        if(!Active(z32)||!menu[z32].StartsWith("TargetLabel|05032|")||
                            !menu[z32].EndsWith("InitiatePlayCardWithWindows"))continue;
                        var calls32=Part(CardRaw(options[z32]),"messages");
                        if(calls32.ValueKind!=JsonValueKind.Array)continue;
                        foreach(var action32 in calls32.EnumerateArray()){
                            if(Str(action32,"tag")!="InitiatePlayCardWithWindows")continue;
                            var args32=Part(action32,"contents");
                            if(args32.ValueKind!=JsonValueKind.Array||args32.GetArrayLength()<5||
                                args32[4].ValueKind!=JsonValueKind.Array)continue;
                            foreach(var trigger32 in args32[4].EnumerateArray()){
                                var type32=Part(trigger32,"windowType");var data32=Part(type32,"contents");
                                if(Str(type32,"tag")!="WouldTakeDamageOrHorror"||data32.ValueKind!=JsonValueKind.Array||
                                   data32.GetArrayLength()!=4||Str(data32[0],"tag")!="ChaosTokenEffectSource"||
                                   Str(data32[0],"contents")!="Tablet"||Str(data32[1],"tag")!="InvestigatorTarget"||
                                   Str(data32[1],"contents")!=Value(me,"Id")||data32[2].ToString()!="1"||data32[3].ToString()!="0")continue;
                                if(trace)GD.Print($"COMPANION_TABLET32 seq={seq} left={n} hp={hp+soak} san={san+calm} use={z32} old={baseline}");
                                return(z32,"bossTablet32");
                            }
                        }
                    }
                }
                if(lita>=0&&skip>=0&&ally!=0&&enemies.Any(t=>C(t)=="01116"))return(baseline==skip?lita:baseline,"bossLita");
                if(menu.Any(a=>a.Contains("AssignAssetDamage"))){
                    if(ally!=0&&menu[baseline].StartsWith("ComponentLabel|")&&menu[baseline].EndsWith("InvestigatorMessage")){
                        string token=menu[baseline].Split('|')[4];
                        if(token=="DamageToken"&&hp==1||token=="HorrorToken"&&san==1){
                            int shield=Array.FindIndex(options,opt=>{
                                var label=CardRaw(opt);var comp=Part(label,"component");
                                return Str(comp,"assetId")==Value(lt,"Id")&&Str(comp,"tokenType")==token&&ContainsTag(Part(label,"messages"),"AssignAssetDamageDeferred");
                            });
                            if(shield>=0)return(shield,"bossShield");
                        }
                    }
                    return(baseline,"bossSoak");
                }
                bool Commit(int i)=>menu[i].StartsWith("TargetLabel|")&&ContainsTag(Part(CardRaw(options[i]),"messages"),"SkillTestCommitCard_");
                // A failed end-of-turn Frozen in Fear test costs a future action.
                // Throwing away the only answer to an incoming lethal attack
                // costs the rest of the game. Confirm the actual treachery source.
                if((n==0||Part(raw,"endedTurn").ValueKind==JsonValueKind.True)&&
                   reserveDeny&&enemies.Length==1&&C(enemies[0])=="01116"&&
                   !PublicFlag(enemies[0],"exhausted")&&Commit(baseline)&&menu[baseline].Split('|')[1]=="05032"&&
                   Property(model,"InSkillTest") is true&&Property(model,"SkillTest") is JsonElement endCheck){
                    var src=Part(endCheck,"source");var fields=Part(src,"contents");
                    int testNow=Find("StartSkillTestButton|");
                    if(Active(testNow)&&Str(src,"tag")=="AbilitySource"&&fields.ValueKind==JsonValueKind.Array&&
                       fields.GetArrayLength()>0&&Str(fields[0],"tag")=="TreacherySource"&&
                       Items(model,"Treacheries").Any(t=>C(t)=="01164"&&Value(t,"Id")==Str(fields[0],"contents")))
                        return(testNow,"bossReserve");
                }

                // Re-read the live test on every prompt. Never reuse a projected hand or pick a disabled option.
                if(priest!=null&&Property(model,"InSkillTest") is true&&Property(model,"SkillTest") is JsonElement active&&
                   Str(active,"action")=="Evade"&&Str(active,"investigator")==Value(me,"Id")&&
                   Str(Part(active,"target"),"contents")==Value(priest,"Id")&&
                   Number(active,"modifiedSkillValue") is int now&&Number(active,"modifiedDifficulty") is int dc){
                    int start=Find("StartSkillTestButton|"),boost=Find("AbilityLabel|60233|1|");
                    string attr=Txt(Part(Part(active,"type"),"contents"));
                    int column=attr=="SkillAgility"?3:attr=="SkillIntellect"?0:-1;
                    int goal=dc+2;
                    // One remaining move will not also cover resignation. Keep the book for next turn
                    // only when the ally can absorb the otherwise lethal attack.
                    if(n<2&&loc=="01112"&&sec>0&&hp<=2&&hp+soak>2&&san+calm>2&&enemies.Length==1&&
                       (baseline==skip||baseline==start))return(baseline,"bossHoldBook");
                    if(trace)GD.Print($"COMPANION_RECHECK seq={seq} skill={attr} now={now} need={dc} ev={ev} secret={sec} start={start} boost={boost}");
                    if(reserveDeny&&start>=0&&Commit(baseline)&&menu[baseline].Split('|')[1]=="05032"&&
                       (n==0||now+1<dc)&&enemies.Length==1&&Active(start))
                        return(start,"bossReserve");
                    if(column>=0&&now<goal){
                        if(boost>=0&&sec>0&&baseline==skip&&Str(active,"step")=="SkillTestFastWindow1"&&Property(options[boost],"Enabled") is true)
                            return(boost,"bossRetrySecret");
                        if(start>=0&&baseline==start){
                            int best=-1,rank=int.MaxValue;
                            for(int k=0;k<menu.Length;k++){
                                if(!Commit(k)||Property(options[k],"Enabled") is not true)continue;
                                var code=menu[k].Split('|')[1];
                                if(code=="05032"&&reserveDeny&&(n==0||now+1<dc||loc=="01112"&&n>=1))continue;
                                if(code=="07032"||!CombatWeights.Icons.TryGetValue(code,out var marks)||marks[column]<1)continue;
                                int cost=marks[column]+(code=="05032"?10:0);
                                if(cost<rank){best=k;rank=cost;}
                            }
                            if(best>=0)return(best,"bossRetryIcon");
                        }
                    }
                }
                // The parlor action menu says whether we can resign. While a
                // test is open, only the actual response menu is authoritative.
                // Compare a two-check budget and spend one secret per prompt.
                if(loc=="01115"&&priest!=null&&n<=1&&gap>0&&gap<=3&&
                   sec>=1&&sec<=4&&baseline==skip&&Active(skip)&&enemies.Length==1&&
                   C(enemies[0])=="01116"&&NearbyGhouls30()==1&&
                   Property(model,"InSkillTest") is true&&Property(model,"SkillTest") is JsonElement check33&&
                   Str(check33,"investigator")==Value(me,"Id")&&Str(check33,"step")=="SkillTestFastWindow2"&&
                   Number(check33,"modifiedSkillValue") is int now33&&Number(check33,"modifiedDifficulty")==4){
                    int pay33=Find("AbilityLabel|60233|1|");
                    var target33=Part(check33,"target");var origin33=Part(check33,"source");
                    string object33=Str(target33,"contents");
                    bool talk33=n==1&&lt==null&&hp>1&&san>1&&sec>=2&&gap==3&&
                        !haunt&&!silenced&&Held("06201")&&r>=2&&FirstActionSurcharge(raw,"Fight")==0&&
                        !ContainsTag(Part(raw,"modifiers"),"UseSkillInPlaceOf")&&
                        Str(check33,"action")=="Parley"&&Str(target33,"tag")=="AssetTarget"&&
                        Items(model,"Assets").Any(o=>C(o)=="01117"&&Value(o,"Id")==object33);
                    string hit33="";
                    if(n==0&&ally>0&&Str(check33,"action")=="Fight"&&
                       Str(target33,"tag")=="EnemyTarget"&&object33==Value(priest,"Id")){
                        if(Str(origin33,"tag")=="EventSource"){
                            string uid33=Str(origin33,"contents");
                            var game33=(JsonElement)Property(model,"Game");
                            var event33=Part(Part(game33,"events"),uid33);
                            if(!string.IsNullOrEmpty(uid33)&&Str(event33,"cardCode").TrimStart('c')=="06201")hit33="razor";
                        }else if(Str(origin33,"tag")=="AbilitySource"){
                            var source33=Part(origin33,"contents");
                            if(source33.ValueKind==JsonValueKind.Array&&source33.GetArrayLength()==2){
                                if(Str(source33[0],"tag")=="EnemySource"&&source33[1].ToString()=="100"&&
                                    Str(source33[0],"contents")==object33&&gap<=1+ally)hit33="fight";
                                if(Str(source33[0],"tag")=="AssetSource"&&source33[1].ToString()=="1"&&
                                    own.Any(o=>C(o)=="01060"&&Value(o,"Id")==Str(source33[0],"contents")))hit33="spell";
                            }
                        }
                    }
                    if(Active(pay33)&&(talk33||hit33!="")){
                        var faces33=Items(model,"ChaosFaces").Select(t=>t.ToString()).ToArray();
                        bool bad33=Has("01009");
                        // No speculative draw or uncommitted icon. Assume only
                        // the known 2 combat + 1 Lita + 3 willpower on a later
                        // Razor. The actual choice, card and value are checked
                        // again after recruiting, damage, and every payment.
                        (double goal,double live,double kill,double escape) Compare33(int count33){
                            var dist33=Bag30.Eval(faces33,now33+count33*2,4,1,bad33,hit33=="spell");
                            double live33=0,kill33=0,out33=0;
                            foreach(var q33 in dist33.Outcomes){
                                if(q33.Damage>=hp+soak||q33.BeforeHorror>=san+calm)continue;
                                if(!q33.Pass){
                                    if(talk33&&q33.Horror<san+calm)out33+=q33.P;
                                    continue;
                                }
                                live33+=q33.P;
                                if(!talk33){kill33+=q33.P;continue;}
                                var future33=Bag30.Eval(dist33.After(q33),6+2*(sec-count33),4,1,bad33);
                                kill33+=q33.P*future33.Pass;
                            }
                            return(kill33+.4*out33,live33,kill33,out33);
                        }
                        var hold33=Compare33(0);var chosen33=hold33;int spend33=0;
                        for(int cost33=1;cost33<=sec-(talk33?1:0);cost33++){
                            var q33=Compare33(cost33);
                            if(q33.goal>chosen33.goal+1e-8){chosen33=q33;spend33=cost33;}
                        }
                        int chosenIndex33=spend33>0?pay33:skip;
                        string kind33=talk33?"parley":hit33;
                        string F33(double d33)=>d33.ToString("G10",CultureInfo.InvariantCulture);
                        if(trace)GD.Print($"COMPANION_ROOM33 seq={seq} kind={kind33} hp={hp+soak} san={san+calm} left={n} gap={gap} skill={now33} sec={sec} use={spend33} p={F33(hold33.live)} after={F33(chosen33.live)} win={F33(hold33.kill)} best={F33(chosen33.kill)} out={F33(chosen33.escape)} base={baseline} pick={chosenIndex33}");
                        if(spend33>0)return(pay33,talk33?"bossRecruit33":"bossEnd33");
                    }
                }
                // Re-read the legal attack test after every commit and attribute substitution.
                if(priest!=null&&Property(model,"InSkillTest") is true&&Property(model,"SkillTest") is JsonElement strike&&
                    Str(strike,"action")=="Fight"&&Str(strike,"investigator")==Value(me,"Id")&&
                    Str(Part(strike,"target"),"contents")==Value(priest,"Id")&&
                    Number(strike,"modifiedSkillValue") is int power&&Number(strike,"modifiedDifficulty") is int target){
                    int play=Find("StartSkillTestButton|");
                    string skillName=Txt(Part(Part(strike,"type"),"contents"));
                    // A last-action basic finisher may have no legal combat
                    // commits. Spend only one actually offered secret and wait
                    // for the next native fast window to check the new value.
                    int boost29=Find("AbilityLabel|60233|1|");
                    // Bind to the current enemy's own fight ability, not a spell,
                    // tome, event or an intellect-substituted combat test.
                    var from32=Part(Part(strike,"source"),"contents");
                    string step32=Str(strike,"step");
                    // One live Deny is often the only legal cover for the
                    // counterattack. Only substitute real secrets for its icon
                    // on a lethal Shrivelling test with further actions.
                    // One remaining legal Deny can cancel a single damage or
                    // horror source. Cover only an unavoidable attack on one
                    // vulnerable axis after a nonlethal basic final action.
                    if(loc=="01112"&&n==0&&gap>1&&lt==null&&reserveDeny&&
                       hand.Count(c33=>c33.Code=="05032")==1&&
                       enemies.Length==1&&C(enemies[0])=="01116"&&!PublicFlag(enemies[0],"exhausted")&&
                       target==4&&skillName is "SkillIntellect" or "SkillCombat"&&
                       from32.ValueKind==JsonValueKind.Array&&from32.GetArrayLength()==2&&
                       Str(from32[0],"tag")=="EnemySource"&&Str(from32[0],"contents")==Value(priest,"Id")&&
                       from32[1].ToString()=="100"&&step32=="CommitCardsFromHandToSkillTestStep"&&
                       Active(play)&&Active(baseline)&&Commit(baseline)&&menu[baseline].Split('|')[1]=="05032"&&
                       !Part(strike,"committedCards").ToString().Contains("05032")){
                        int slot33=play;string alt33="start";
                        // A second in-hand copy can contribute the same icon
                        // without discarding the copy on the table.
                        for(int k33=0;k33<menu.Length&&power<target+2;k33++){
                            if(!Active(k33)||!Commit(k33))continue;
                            string code33=menu[k33].Split('|')[1];
                            if(code33=="07159"&&Has(code33)&&
                               CombatWeights.Icons.TryGetValue(code33,out var marks33)&&marks33[skillName=="SkillIntellect"?0:2]>=1){
                                slot33=k33;alt33="duplicate";break;
                            }
                        }
                        if(trace)GD.Print($"COMPANION_SHIELD33 seq={seq} gap={gap} hp={hp+soak} san={san+calm} attr={skillName} skill={power} old={baseline} pick={slot33} how={alt33}");
                        return(slot33,slot33==play?"bossKeep33":"bossCopy33");
                    }
                    bool spell32=skillName=="SkillWillpower"&&target==4&&
                        from32.ValueKind==JsonValueKind.Array&&from32.GetArrayLength()==2&&
                        Str(from32[0],"tag")=="AssetSource"&&
                        own.Any(o=>C(o)=="01060"&&Value(o,"Id")==Str(from32[0],"contents"));
                    if(spell32&&Shield32(n)&&power+2*sec>=6){
                        if(step32=="CommitCardsFromHandToSkillTestStep"&&Active(play)&&
                           (Commit(baseline)||baseline==play)){
                            var lockedSpell32=Part(strike,"committedCards").ToString();
                            if(!lockedSpell32.Contains("05032")){
                                int replace32=play;
                                if(power<8&&power+2*Math.Min(sec,1)<8){
                                    for(int k=0;k<menu.Length;k++){
                                        if(!Active(k)||!Commit(k))continue;
                                        string code32=menu[k].Split('|')[1];
                                        if(Spare32(code32)){replace32=k;break;}
                                    }
                                }
                                if(trace)GD.Print($"COMPANION_RESERVE32 seq={seq} type=commit skill={power} sec={sec} base={baseline} pick={replace32} left={n}");
                                return(replace32,replace32==baseline?"bossSameReserve32":"bossReserve32");
                            }
                        }
                        if(step32=="SkillTestFastWindow2"&&Active(skip)&&Active(boost29)&&
                            (baseline==boost29||baseline==skip)){
                            int fast32=power<8?boost29:skip;
                            if(trace)GD.Print($"COMPANION_RESERVE32 seq={seq} type=fast skill={power} sec={sec} base={baseline} pick={fast32} left={n}");
                            return(fast32,fast32==baseline?"bossSameReserve32":"bossReserve32");
                        }
                        if(step32=="SkillTestFastWindow1"&&Active(skip)&&Active(boost29)&&(baseline==skip||baseline==boost29)){
                            // Pay after committing, using the real modified value.
                            if(trace)GD.Print($"COMPANION_RESERVE32 seq={seq} type=wait skill={power} sec={sec} base={baseline} pick={skip} left={n}");
                            return(skip,skip==baseline?"bossSameReserve32":"bossReserve32");
                        }
                    }

                    bool payMind33=skillName=="SkillIntellect"&&Mind33();
                    if((payMind33||Plain32()&&skillName=="SkillCombat")&&target==4&&n+1>=gap&&n<=2&&
                       from32.ValueKind==JsonValueKind.Array&&from32.GetArrayLength()==2&&
                       Str(from32[0],"tag")=="EnemySource"&&Str(from32[0],"contents")==Value(priest,"Id")&&
                       from32[1].ToString()=="100"&&
                       (step32=="CommitCardsFromHandToSkillTestStep"&&Active(play)&&(Commit(baseline)||baseline==play)||
                       (step32=="SkillTestFastWindow1"||step32=="SkillTestFastWindow2")&&Active(skip)&&Active(boost29)&&
                       (baseline==skip||baseline==boost29))){
                        bool commit32=step32=="CommitCardsFromHandToSkillTestStep";
                        bool last32=step32=="SkillTestFastWindow2";
                        int remaining32=(1<<hand.Length)-1,allowed32=0,pending32=0;
                        bool courage32=false,promise32=false,ok32=true,study33=false;
                        var fixed32=Part(strike,"committedCards");
                        if(fixed32.ValueKind==JsonValueKind.Object){
                            foreach(var group32 in fixed32.EnumerateObject()){
                                if(group32.Value.ValueKind!=JsonValueKind.Array){ok32=false;break;}
                                foreach(var row32 in group32.Value.EnumerateArray()){
                                    var field32=Part(row32,"contents");
                                    var id32=Str(field32,"id");var code32=Str(field32,"cardCode").TrimStart('c');
                                    if(code32=="07032"){promise32=true;if(commit32)pending32++;}
                                    if(code32=="01090")study33=true;
                                    if(code32=="01093")courage32=true;
                                    int k32=Array.FindIndex(hand,h=>h.Id==id32);
                                    if(k32>=0)remaining32&=~(1<<k32);
                                    else if(!last32)ok32=false;
                                }
                            }
                        }else if(commit32)ok32=false;
                        int slot32(int i)=>Array.FindIndex(hand,h=>h.Id==Str(Part(CardRaw(options[i]),"target"),"contents"));
                        if(commit32){
                            for(int i=0;i<menu.Length;i++)if(Active(i)&&Commit(i)){
                                int pos32=slot32(i);if(pos32<0){ok32=false;break;}
                                allowed32|=1<<pos32;
                            }
                        }else if(!last32)allowed32=remaining32;
                        int printed32=(payMind33?(Number(raw,"intellect")??5):2)-B(haunt);
                        var engine32=new Strike32(Items(model,"ChaosFaces").Select(t=>t.ToString()).ToArray(),Has("01009"),
                            hand.Select(h=>h.Code).ToArray(),printed32,true,payMind33);
                        var spend32=ok32?engine32.Best(hp+soak,san+calm,gap,n+1,sec,power,
                            remaining32,allowed32,courage32,promise32,pending32,perception:study33):null;
                        if(spend32!=null&&spend32.Result.Win>1e-9){
                            int actual32=commit32?play:(spend32.Secrets>0?boost29:skip);
                            if(commit32&&spend32.Mask!=0){
                                actual32=-1;
                                for(int i=0;i<menu.Length;i++)if(Active(i)&&Commit(i)){
                                    int pos32=slot32(i);
                                    if(pos32>=0&&(spend32.Mask&(1<<pos32))!=0){actual32=i;break;}
                                }
                            }
                            if(Active(actual32)){
                                if(payMind33){
                                    if(trace)GD.Print($"COMPANION_SPEND33 seq={seq} step={step32} left={n} gap={gap} start={power} present={sec} locked={pending32} base={baseline} pick={actual32} {spend32.Text()}");
                                    return(actual32,actual32==baseline?"bossAgree33":commit32?"bossCommit33":"bossSecret33");
                                }
                                if(trace)GD.Print($"COMPANION_SPEND32 seq={seq} step={step32} left={n} gap={gap} start={power} present={sec} locked={pending32} base={baseline} pick={actual32} {spend32.Text()}");
                                return(actual32,actual32==baseline?"bossSame32":commit32?"bossCommit32":"bossSecret32");
                            }
                        }else if(trace)GD.Print($"COMPANION_SKIP32 seq={seq} step={step32} valid={B(ok32)}");
                    }

                    // The menu is still open after paying the first secret.
                    // Do not project a second payment unless that response
                    // actually exists. Re-evaluate on each new native prompt.
                    if(!shadow30&&gap>0&&gap<=2+ally&&sec>0&&baseline==skip&&Active(boost29)&&
                       skillName=="SkillWillpower"&&power<target+2&&
                       Str(strike,"step")=="SkillTestFastWindow2"&&
                       (hp+soak<=2||san+calm<=2||n==0)){
                        var source30=Part(strike,"source");var fields30=Part(source30,"contents");
                        bool isSpell30=Str(source30,"tag")=="AbilitySource"&&
                            fields30.ValueKind==JsonValueKind.Array&&fields30.GetArrayLength()>0&&
                            Str(fields30[0],"tag")=="AssetSource"&&
                            own.Any(o=>C(o)=="01060"&&Value(o,"Id")==Str(fields30[0],"contents"));
                        if(isSpell30){
                            var bag30=Items(model,"ChaosFaces").Select(t=>t.ToString()).ToArray();
                            int ghost30=NearbyGhouls30();
                            double Finish30(int skill){
                                var z=Bag30.Eval(bag30,skill,target,ghost30,Has("01009"),true);
                                return z.Outcomes.Where(o=>o.Pass&&o.Damage<hp+soak&&o.BeforeHorror<san+calm).Sum(o=>o.P);
                            }
                            double before=Finish30(power),after=Finish30(power+2);
                            if(after>before+1e-8){
                                if(trace)GD.Print($"COMPANION_PROB30 seq={seq} skill={power} dc={target} gap={gap} left={n} sec={sec} from={N(before)} to={N(after)} choice={boost29}");
                                return(boost29,"bossExactSecret");
                            }
                        }
                    }
                    // A basic fight can now use intellect. Do not treat it as a spell.
                    // One available activation at a time, re-evaluated in the next native window.
                    if (!shadow30 && n==0 && gap==1 && sec>0 && baseline==skip && Active(boost29) &&
                        skillName=="SkillIntellect" && Str(strike,"step")=="SkillTestFastWindow2" &&
                        !PublicFlag(priest,"exhausted") && (hp+soak<=2 || san+calm<=2))
                    {
                        var origin=Part(strike,"source");
                        var key=Part(origin,"contents");
                        if(Str(origin,"tag")=="AbilitySource" && key.ValueKind==JsonValueKind.Array && key.GetArrayLength()==2 &&
                           Str(key[0],"tag")=="EnemySource" && Str(key[0],"contents")==Value(priest,"Id") && key[1].ToString()=="100")
                        {
                            var publicFaces=Items(model,"ChaosFaces").Select(x=>x.ToString()).ToArray();
                            int localGhouls=NearbyGhouls30();
                            double finishChance(int v)
                            {
                                var dist=Bag30.Eval(publicFaces,v,target,localGhouls,Has("01009"));
                                return dist.Outcomes.Where(o=>o.Pass && o.Damage<hp+soak && o.BeforeHorror<san+calm).Sum(o=>o.P);
                            }
                            double live=finishChance(power),paid=finishChance(power+2);
                            if(trace)GD.Print($"COMPANION_LIVE30 seq={seq} power={power} target={target} secrets={sec} before={N(live)} after={N(paid)}");
                            if(paid>live+1e-8)return(boost29,"bossLiveIntellect");
                        }
                    }
                    if(n==0&&gap==1&&sec>0&&baseline==skip&&Active(boost29)&&
                       skillName=="SkillCombat"&&power<target+2&&power+2*sec>=target&&
                       Str(strike,"step") is "SkillTestFastWindow1" or "SkillTestFastWindow2"){
                        if(trace)GD.Print($"COMPANION_FINISH29 seq={seq} power={power} dc={target} secrets={sec} choice={boost29}");
                        return(boost29,"bossFinishSecret");
                    }
                    int suit=skillName switch{"SkillCombat"=>2,"SkillWillpower"=>1,"SkillIntellect"=>0,_=>-1};
                    int available=0,bestPick=-1,bestCost=int.MaxValue;
                    if(suit>=0&&play>=0)for(int m=0;m<menu.Length;m++){
                        if(!Commit(m)||Property(options[m],"Enabled") is not true)continue;
                        string id=menu[m].Split('|')[1];
                        if(!CombatWeights.Icons.TryGetValue(id,out var glyph)||glyph[suit]<=0||id=="07032")continue;
                        if(id=="05032"&&reserveDeny)continue;
                        int price=glyph[suit]+(id is "06201" or "01036" or "07159" or "01060"?8:0);
                        available+=glyph[suit];
                        if(price<bestCost){bestCost=price;bestPick=m;}
                    }
                    if(trace&&play>=0)GD.Print($"COMPANION_ATTACK26 seq={seq} attr={skillName} now={power} dc={target} available={available} last={n}");
                    // Only redistribute ordinary intellect attacks. The native commit
                    // menu is authoritative; the hand still lists committed cards here.
                    var src29=Part(Part(strike,"source"),"contents");
                    bool plain29=src29.ValueKind==JsonValueKind.Array&&src29.GetArrayLength()==2&&
                        Str(src29[0],"tag")=="EnemySource"&&src29[1].ToString()=="100";
                    if(plain29&&loc=="01112"&&suit==0&&target==4&&n>0&&gap>1+ally&&
                       sec==0&&!haunt&&Active(play)&&enemies.Length==1&&
                       (baseline==play||Commit(baseline))){
                        int move29=baseline;
                        // Do not burn a second card on the first roll at +2.
                        // Keep draw skills and commitments that enable other abilities.
                        if(power>=target+2&&Commit(baseline)&&
                           menu[baseline].Split('|')[1] is "01039" or "07159" or "01031" or "05032")
                            move29=play;
                        if(power==target+1&&baseline==play&&bestPick>=0&&bestCost<8&&
                           (available>=2||gap==2&&hp+soak>2&&san+calm>2))
                            move29=bestPick;
                        if(trace)GD.Print($"COMPANION_ICON29 seq={seq} left={n} gap={gap} power={power} pool={available} base={baseline} choice={move29}");
                        if(move29!=baseline)return(move29,"bossSplitIcons");
                    }
                    if(play==baseline&&bestPick>=0&&power<target+2&&power+available>=target-1&&
                       (gap<=1+ally||hp+soak<=2||san+calm<=2)&&!(bestCost>=8&&gap>2+ally&&n>=1))
                         return(bestPick,"bossStrikeIcon");
                }
                if(Commit(baseline)&&Property(model,"InSkillTest") is true&&priest!=null){
                    var test=(JsonElement)Property(model,"SkillTest");
                    string type=Txt(Part(Part(test,"type"),"contents"));
                    int col=type switch{"SkillCombat"=>2,"SkillWillpower"=>1,"SkillIntellect"=>0,_=>-1};
                    if(col>=0&&Str(test,"action")=="Fight"&&Str(Part(test,"target"),"contents")==Value(priest,"Id")){
                        string old=menu[baseline].Split('|')[1];
                        int stop=Find("StartSkillTestButton|");
                        bool cover31=canDeny&&hand.Count(h=>h.Code=="05032")==1&&loc=="01112"&&
                            !PublicFlag(priest,"exhausted")&&Safety31.Save(hp+soak,san+calm,n);
                        if(old=="05032"&&haunt&&stop>=0&&hp<=4&&canDeny&&n>=2&&loc=="01112")return(stop,"bossSaveDeny");
                        if(CombatWeights.Icons.TryGetValue(old,out var before)&&before[col]>0){
                            int top=-1;double best=double.NegativeInfinity;
                            for(int i=0;i<menu.Length;i++){
                                if(!Commit(i))continue;
                                string code=menu[i].Split('|')[1];
                                if(code==old||code is "07032" or "06201" or "60233" or "01036"||!CombatWeights.Icons.TryGetValue(code,out var icons)||icons[col]<before[col])continue;
                                if(cover31&&code=="05032"&&icons[col]==before[col]&&Active(baseline)&&Active(i)){
                                    if(trace)GD.Print($"COMPANION_DENY31 seq={seq} keep={baseline} spare={i} icons={icons[col]} hp={hp+soak} san={san+calm} left={n}");
                                    continue;
                                }
                                if(icons[1]>before[1]&&col!=1&&gap>2)continue;
                                if(icons[col]==before[col]&&old is not ("06201" or "01036" or "60233" or "07159"))continue;
                                double score=p[i]+.1*q[i];
                                if(score>best){top=i;best=score;}
                            }
                            if(top>=0){
                                eligible=true;
                                if(neural&&p[top]>p[baseline]+.08&&q[top]>=q[baseline]-.15)return(top,"bossIconSwap");
                                return(baseline,"bossIconKeep");
                            }
                        }
                    }
                }
                if(Find("StartSkillTestButton|")>=0||Find("AbilityLabel|60233|1|")>=0)return(baseline,"bossIcons");
                return(baseline,"bossTiming");
            }
            if(n<1||gap<=0)return(baseline,"bossDone");
            if(baseline==move&&exit>=0&&loc=="01115"&&n<=2&&(hp<=1||san<=1)&&enemies.Length==0)
                return(exit,"bossDoor");
            if(enemies.Length!=1||C(enemies[0])!="01116"||PublicFlag(enemies[0],"exhausted"))return(baseline,"bossTarget");
            int toward=Find("AbilityLabel|01115|104|");
            int charges=own.Where(a=>C(a)=="01060").Select(a=>Tk(a,"Charge")).DefaultIfEmpty(0).Max();
            int blade=Find("TargetLabel|06201|"),prep=Find("TargetLabel|01060|");
            if(exit>=0&&baseline==exit)return(baseline,"bossKeepExit");
            if(loc!="01112"||exit>=0)return(baseline,"bossParlor");
            if(sec>=4||hp<=0||san<=0)return(baseline,"bossFast");
            if(avoid<0||basic<0)return(baseline,"bossNoPair");
            int penalty=B(haunt);
            bool TomeAction(int k)=>Active(k)&&menu[k].StartsWith("AbilityLabel|07159|1|Fight");
            int[] books=Enumerable.Range(0,menu.Length).Where(TomeAction).ToArray();
            int UnitToken(int k,string id,string token){
                if(!Active(k))return 0;
                var src=Part(Part(CardRaw(options[k]),"ability"),"source");
                var instance=own.FirstOrDefault(v=>C(v)==id&&Value(v,"Id")==Str(src,"contents"));
                if(instance!=null)return Tk(instance,token);
                return own.Where(t=>C(t)==id&&!PublicFlag(t,"exhausted")).Select(t=>Tk(t,token)).DefaultIfEmpty(0).Min();
            }
            if(TomeAction(baseline))book=baseline;
            // The two copies can have different doom counts. Only the copy
            // selected by the offered ability can contribute to its own attack.
            var ink=books.ToDictionary(k=>k,k=>UnitToken(k,"07159","Doom"));
            int bookMask=(1<<books.Length)-1;
            // Only use the current investigator's active, public replacements.
            // Owning a card in hand or discard does not grant a substitute skill.
            bool Replaces(JsonElement value,string from){
                if(value.ValueKind==JsonValueKind.Array)
                    return value.EnumerateArray().Any(item=>Replaces(item,from));
                if(value.ValueKind!=JsonValueKind.Object)return false;
                if(Str(value,"tag")=="UseSkillInPlaceOf"){
                    var fields=Part(value,"contents");
                    return fields.ValueKind==JsonValueKind.Array&&fields.GetArrayLength()==2&&
                        Txt(fields[0])==from&&Txt(fields[1])=="SkillIntellect";
                }
                return value.EnumerateObject().Any(pair=>Replaces(pair.Value,from));
            }
            var modifiers=Part(raw,"modifiers");
            bool intellectHit=Replaces(modifiers,"SkillCombat"),intellectDodge=Replaces(modifiers,"SkillAgility");
            // The value head has its own features. The existing policy encoding
            // has already been built, so its input and weights are unchanged.
            keys.Add("#mind"+B(intellectHit));
            keys.Add("#haunt"+penalty);
            int intellect=Number(raw,"intellect")??5;
            int aim=intellectHit?intellect:2+B(lt!=null),hitCol=intellectHit?0:2;
            int evadeBase=intellectDodge?intellect:2,evadeCol=intellectDodge?0:3;
            int hitIcons=CardIcons(hitCol),evadeIcons=CardIcons(evadeCol);
            // Enumerate up to three decisions. Predictions never reserve a real action.
            // Each branch spends cards, charges, secrets and the once-only tome action.
            string rootLine="";
            string Fmt(double t)=>t.ToString("G9",CultureInfo.InvariantCulture);
            int handMask=(1<<Math.Min(hand.Length,20))-1;
            int denyPos=canDeny?Array.FindIndex(hand,h=>h.Code=="05032"):-1;
            // Public face counts only. One replacement draw for curses, no draw order.
            var faces=Items(model,"ChaosFaces").Select(o=>o.ToString()).ToArray();
            int ghosts=Math.Max(1,Items(model,"Enemies").Count(e=>C(e) is "01116" or "01118" or "01119" or "01160" or "01161" &&
                Equals(Call(model,"LocationOf",e),Call(model,"LocationOf",me))));
            if(!shadow30)ghosts=NearbyGhouls30();
            int curses=faces.Count(t=>t=="CurseToken");
            int Good(int skill)=>DoorSuccess(faces,skill-4,ghosts,Has("01009"));
            var chances30=new Dictionary<(int,int),double>();
            double Chance(int skill,int added=0){
                if(!shadow30){
                    if(chances30.TryGetValue((skill,added),out double got))return got;
                    var exact=Bag30.Eval(faces,skill,4,ghosts,Has("01009"),false,0,added);
                    if(exact.Valid)return chances30[(skill,added)]=exact.Pass;
                }
                return faces.Length==0?Math.Clamp(.14+.19*(skill-3),0,.9):
                    (Good(skill)+curses*(double)Good(skill-2)/Math.Max(1,faces.Length-1))/faces.Length;
            }
            // Match the actual optional doom decision in AdvancedTomes.
            int agendaRoom=Convert.ToInt32(Property(model,"DoomThreshold"))-
                Convert.ToInt32(Call(model,"AgendaDoomCount",Property(model,"Agenda")));
            int MarksFor(int k,int need,int room){
                if(!ink.TryGetValue(k,out int ownDoom))return 0;
                return ownDoom+B(ownDoom<3&&(room>=3||need==2+ownDoom+B(lt!=null)||
                    Safety31.Ink(ownDoom,room,need,ally,intellect-penalty,faces,ghosts,Has("01009"))));
            }
            int Marks(int need)=>MarksFor(book,need,agendaRoom);
            int extra=Math.Max(FirstActionSurcharge(raw,"Move"),FirstActionSurcharge(raw,"Fight"));
            bool chilled=extra>0;
            // Keep per-root estimates for risk checks. Recursive scores never
            // substitute for a live native prompt, even on an identical test.
            var prospects=new Dictionary<int,(int skill,double ok,double total,int damage)>();
            var cost30=new Dictionary<int,Search30.Forecast>();
            bool narrow32=(intellectHit?Mind33():Plain32())&&Active(basic)&&n-FirstActionSurcharge(raw,"Fight")>=gap;
            var solver32=narrow32?new Strike32(faces,Has("01009"),hand.Select(x=>x.Code).ToArray(),aim-penalty,Active(toward),intellectHit):null;
            var plan32=solver32?.Best(hp+soak,san+calm,gap,n-FirstActionSurcharge(raw,"Fight"),sec,aim-penalty);
            if(plan32!=null&&plan32.Result.Win<1e-9)plan32=null;
            double Roll(bool tax,int depth,int left,int need,int life,int mind,int mask,int secrets,int ammo,int availableBooks,int room,bool free,bool dodge,bool knife,int forced,out string line){
                line="end";
                if(need<=0)return 1;
                if(life<=0||mind<=0)return 0;
                bool deny=denyPos>=0&&(mask&(1<<denyPos))!=0;
                bool live=(life>2&&mind>2)||(deny&&(life>2||mind>2));
                double rest=(dodge||live?.14+.026*(5-need):.008);
                if(depth==0||left<1&&(availableBooks==0||!free))return rest;
                double best=forced<0?rest:-1;
                void Test(int action,string name,int attack,int skill,int col,int pay,bool evading=false,bool setup=false){
                    if(tax&&!setup)pay+=extra;
                    if(action<0||pay>left||forced>=0&&forced!=action)return;
                    int cards=mask,chargesLeft=secrets,h=life,s=mind;
                    bool spellHit=name=="spell",isBook=name=="tome";
                    bool Committed(string code)=>code is "01090" or "01093"&&
                        Enumerable.Range(0,Math.Min(hand.Length,20)).Any(j=>hand[j].Code==code&&((mask^cards)&(1<<j))!=0);
                    if(setup||action==blade){
                        int pos=Array.FindIndex(hand,t=>t.Code==(setup?"01060":"06201"));
                        if(pos<0||pos>=20||(cards&(1<<pos))==0)return;
                        cards^=1<<pos;
                    }
                    if(!setup){
                        skill-=penalty;
                        bool reserve=evading&&left-pay<2&&chargesLeft>0&&hp<=2&&life>2&&mind>2;
                        // Promise of Power is not a reusable passive +4. Consume it once on an
                        // unsupported agility test, then give the other icons to the next roll.
                        int wild=Array.FindIndex(hand,t=>t.Code=="07032");
                        if(evading&&!reserve&&skill<=2&&chargesLeft==0&&wild>=0&&wild<20&&(cards&(1<<wild))!=0){
                            cards^=1<<wild;skill+=4;
                        }
                        if(spellHit&&wild>=0&&wild<20&&(cards&(1<<wild))!=0&&skill<=3&&
                            (will<3||need<=attack&&curses<10)){
                            cards^=1<<wild;skill+=4;
                        }
                        if(action==basic&&intellectHit&&haunt&&deny&&life<=4&&left-pay>=2&&need>1+ally)reserve=true;
                        int ready=0;
                        if(spellHit||action==blade)for(int l=0;l<Math.Min(hand.Length,20);l++)
                            if((cards&(1<<l))!=0&&hand[l].Code!="07032"&&CombatWeights.Icons.TryGetValue(hand[l].Code,out var marks))ready+=marks[col];
                        // A nonlethal basic test under Mind over Matter often
                        // uses printed intellect and keeps the secret for the kill.
                        bool ordinaryMind=action==basic&&intellectHit&&skill>=4&&need>1+ally;
                        bool lateBoost=spellHit&&ready>0&&skill+ready<6&&chargesLeft>0&&need<=attack;
                        if(!isBook&&!reserve&&!ordinaryMind&&!lateBoost&&(!(spellHit||action==blade)||skill+ready<6))
                            while(skill<=5&&chargesLeft>0){chargesLeft--;skill+=2;}
                        // Native priority favours a multi-icon spell commit and protects
                        // expensive cards on evades, especially high-value intellect commits.
                        for(int pass=0;pass<5&&!reserve&&skill<6;pass++)
                        for(int l=0;l<Math.Min(hand.Length,20)&&skill<6;l++){
                            if((cards&(1<<l))==0||hand[l].Code=="07032"||!evading&&!(spellHit&&left-pay<2)&&hand[l].Code=="05032"&&live&&(life<=2||mind<=2))continue;
                            if(Committed(hand[l].Code))continue;
                            if(evading&&hand[l].Code=="05032"&&deny&&((life<=2)!=(mind<=2)))continue;
                            if(!CombatWeights.Icons.TryGetValue(hand[l].Code,out var icons)||icons[col]==0)continue;
                            int order=evading?Math.Min(3,icons[col]-1)+(hand[l].Code=="05032"?1:0):
                                (spellHit||action==blade||action==basic&&intellectHit)?5-Math.Min(5,icons[col]):Math.Min(4,icons[col]-1);
                            if(!evading&&hand[l].Code=="05032"&&deny&&Safety31.Save(life,mind,left-pay)&&
                               l==denyPos&&skill+icons[col]>=6&&Enumerable.Range(0,Math.Min(hand.Length,20)).Any(h31=>
                                  h31!=l&&(cards&(1<<h31))!=0&&hand[h31].Code is not ("07032" or "05032")&&
                                  !Committed(hand[h31].Code)&&CombatWeights.Icons.TryGetValue(hand[h31].Code,out var g31)&&g31[col]==icons[col]))
                                continue;
                            if(pass!=order)continue;
                            cards^=1<<l;skill+=icons[col];
                        }
                        // The second fast window is after commits, still before
                        // revealing tokens. Count the one secret actually needed.
                        if(lateBoost&&skill<6&&chargesLeft>0){skill+=2;chargesLeft--;}
                        if(evading&&intellectDodge&&!reserve&&skill>=6&&skill<=7&&!Committed("01090")){
                            int draw=Array.FindIndex(hand,t=>t.Code=="01090");
                            if(draw>=0&&draw<20&&(cards&(1<<draw))!=0){cards^=1<<draw;skill+=2;}
                        }
                    }
                    // Keep skill-card cycling and lethal icon commitments in the forecast.
                    // Their icons come out of the follow-up hand too.
                    if(!setup&&!evading){
                        bool finish=need<=attack&&chargesLeft<2&&(h<=4||s<=4||left==pay);
                        for(int l=0;l<Math.Min(hand.Length,20)&&skill<8;l++){
                            string code=hand[l].Code;
                            if((cards&(1<<l))==0||Committed(code)||!CombatWeights.Icons.TryGetValue(code,out var glyph)||glyph[col]<1)continue;
                            bool study=isBook&&code=="01090"&&skill<=7;
                            bool lethal=finish&&code is not ("07032" or "05032" or "01065" or "06201" or "60233" or "07159")&&
                                !(h>2&&s>2&&skill>=7&&left>pay)&&Good(skill+glyph[col])>Good(skill);
                            if(!study&&!lethal)continue;
                            cards^=1<<l;skill+=glyph[col];
                        }
                    }
                    if(plan32!=null&&action==basic&&left==n&&mask==handMask&&need==gap&&secrets==sec){
                        skill=plan32.Power;cards=mask&~plan32.Mask;chargesLeft=secrets-plan32.Secrets;
                    }
                    if(spellHit&&left==n&&mask==handMask&&secrets==sec&&need==gap&&
                       Shield32(left-pay)&&3-penalty+2*sec>=6){
                        skill=3-penalty;cards=mask;chargesLeft=secrets;
                        for(int z32=0;z32<hand.Length&&skill+2<8;z32++){
                            if((cards&(1<<z32))!=0&&Spare32(hand[z32].Code)){
                                skill++;cards&=~(1<<z32);
                            }
                        }
                        while(skill<8&&chargesLeft>0){skill+=2;chargesLeft--;}
                        if(trace&&forced==action)GD.Print($"COMPANION_COVER32 seq={seq} menu={action} skill={skill} mask={mask^cards} sec={secrets-chargesLeft} left={left-pay}");
                    }
                    int promised=0;
                    for(int j=0;j<Math.Min(hand.Length,20);j++)
                        if(((mask^cards)&(1<<j))!=0&&hand[j].Code=="07032")promised++;
                    double ok=setup?1:Chance(skill,promised);
                    double Branch(bool success){
                        int a=h,b=s,keep=cards;
                        // A failed engaged fight can trigger retaliation. A standard setup provokes.
                        if(!dodge&&(setup||(!success&&!evading))){
                            if(deny&&(keep&(1<<denyPos))!=0&&(a<=2||b<=2)){
                                keep^=1<<denyPos;if(a<=2)b-=2;else a-=2;
                            }else{a-=2;b-=2;}
                        }
                        if(a<=0||b<=0)return 0;
                        int dmg=success&&!evading&&!setup?attack:0;
                        int booksLeft=availableBooks,nextRoom=room;
                        if(isBook){
                            booksLeft&=~(1<<Array.IndexOf(books,action));
                            nextRoom-=MarksFor(action,need,room)-ink[action];
                        }
                        return Roll(tax&&setup,depth-1,left-pay,need-dmg,a,b,keep,chargesLeft,setup?4:ammo-B(spellHit),
                            booksLeft,nextRoom,free&&!isBook,dodge||evading&&success,knife&&action!=blade,-1,out _);
                    }
                    double hit=Branch(true),miss=setup?0:Branch(false);
                    double utility=ok*hit+(1-ok)*miss;
                    if(spellHit&&mind<=2)utility*=.86;
                    if(utility>best){best=utility;}
                    if(forced==action){
                        prospects[action]=(skill,ok,utility,attack);
                        cost30[action]=new Search30.Forecast(skill,mask^cards,secrets-chargesLeft,attack);
                        rootLine=name+"~"+skill+"~"+Fmt(ok)+"~"+Fmt(hit)+"~"+Fmt(miss);
                    }
                }
                for(int ib=0;ib<books.Length;ib++)if((availableBooks&(1<<ib))!=0){
                    int part=MarksFor(books[ib],need,room);
                    Test(books[ib],"tome",1+part+ally,intellect+part,0,free?0:1);
                }
                if(ammo>0)Test(spell>=0?spell:10000,"spell",2+ally,3,1,1);
                if(knife)Test(blade,"blade",2+ally,(!shadow30&&intellectHit?intellect+3:5+B(lt!=null))-penalty,
                    !shadow30&&intellectHit?0:2,1);
                Test(basic,"fight",1+ally,aim,hitCol,1);
                if(!dodge)Test(avoid,"evade",0,evadeBase,evadeCol,1,true);
                if(ammo==0&&r>=3&&prep>=0&&left>=2&&spell<0)Test(prep,"equip",0,0,0,1,false,true);
                if(toward>=0&&left>=1+(tax?extra:0)&&(forced<0||forced==toward)){
                    double escape=(dodge||live)?(left>=2+(tax?extra:0)?.43:.10):0;
                    if(escape>best)best=escape;
                    if(forced==toward)rootLine="move~0~1~"+Fmt(escape)+"~0";
                }
                line=rootLine;
                return best;
            }
            var rows=new List<(int id,double score,double bonus)>();
            var record=new List<string>();
            bool critical=hp+soak<=2||san+calm<=2;
            bool legalBlade=blade>=0&&menu[blade].EndsWith("InitiatePlayCardWithWindows")&&r>=2;
            bool exitReady=ev==0&&(evadeBase+evadeIcons-penalty>=4||Held("07032")||sec>=2);
            // Only credit an actual ready tome with a separate use still available.
            int readyMarks=ink.TryGetValue(book,out int points)?points:0;
            if(trace&&books.Length>0)GD.Print($"COMPANION_TOME27 seq={seq} active={book} uses={bookMask} room={agendaRoom} free={B(!spent)} board={doom} marks={string.Join(",",books.Select(i=>i+"~"+ink[i]+"~"+MarksFor(i,gap,agendaRoom)))}");
            int followDamage=1+Math.Min(3,readyMarks+1);
            // If even +1 cannot reach difficulty 4, do not protect another unsupported
            // evade against a lethal enemy phase. Require an actual kill line this turn.
            bool strandedRetry=ev>0&&baseline==avoid&&critical&&evadeBase+evadeIcons+2*sec-penalty<=2&&
                !Held("07032")&&!(Held("01036")&&!silenced&&r>=1)&&!canDeny&&sec==0;
            // An evasion before the free tome can turn off retaliation while still
            // leaving exactly two ordinary actions for moving and resigning.
            int dodgeReady=evadeBase-penalty+Math.Max(evadeIcons,Held("07032")?4:0)+2*sec;
            bool coverFirst=baseline==book&&!spent&&book>=0&&avoid>=0&&toward>=0&&ev==0&&
                !chilled&&n>=3&&gap>1+Marks(gap)+ally&&!legalBlade&&spell<0&&
                hp+soak>2&&san+calm>2&&(hp+soak<=3||san+calm<=3)&&dodgeReady>=4&&
                intellect+Marks(gap)-penalty>=6;
            bool chain=critical&&ev>0&&baseline==avoid&&book>=0&&!spent&&spell>=0&&charges>0&&
                san>=2&&gap>2+ally&&gap<=2+ally+followDamage&&
                3+will+2*sec-penalty>=5&&intellect+Math.Min(3,readyMarks+1)-penalty>=6;
            bool pursuit=intellectHit&&pr>0&&n>=2&&gap<=n*(1+ally)&&!critical&&
                aim-penalty>=4&&hitIcons+2*sec>=2;
            // When the ready tome leaves only one hit, keep enough combat
            // icons for that hit. Count the curse-bearing card at a discount.
            int reserveHit=aim-penalty+hitIcons+2*sec+(Held("07032")?3:0);
            bool tomeFirst=book>=0&&!spent&&readyMarks>=1&&n>=2&&baseline==avoid&&
                followDamage+ally<gap&&gap<=followDamage+ally+1+ally&&
                intellect+Math.Min(3,readyMarks+1)-penalty>=6&&reserveHit>=6;
            // If a basic attack cannot finish this round, do not give it an
            // inertia bonus just because a retreat is still possible on a hit.
            bool stranded=gap>n*(1+ally)&&pr==0;
            bool unsupported=aim-penalty<=4&&hitIcons+2*sec==0&&gap>1+ally;
            bool escapeLead=intellectDodge&&n>=3&&toward>=0&&(stranded||unsupported)&&
                !critical&&ev==0&&evadeBase-penalty>=4&&book<0&&baseline==basic;
            foreach(int idx in new[]{baseline,basic,book,spell,avoid,blade,prep,toward}.Where(j=>j>=0).Distinct()){
                rootLine="none";
                double score=Roll(chilled,3,n,gap,hp+soak,san+calm,handMask,sec,spell>=0?charges:0,bookMask,agendaRoom,!spent,false,legalBlade,idx,out var detail);
                string blocked="ok";
                if(idx==baseline)score=Math.Max(score,.06);
                else if(score<0||idx==toward||idx==prep||idx==blade)blocked="projection";
                else if(baseline!=avoid&&baseline!=toward&&baseline!=basic&&baseline!=spell&&baseline!=book)blocked="other";
                else if(coverFirst&&idx==avoid)blocked="cover";
                else if(idx==avoid&&baseline!=basic)blocked="committed";
                else if(strandedRetry&&score>0&&(
                    idx==basic&&aim+hitIcons-penalty>=3&&gap<=1+ally+(book>=0&&!spent?1+Marks(gap-1-ally):0)||
                    idx==spell&&charges>0&&san>1&&3+will-penalty>=3&&gap<=2+ally+(book>=0&&!spent?1+Marks(gap-2-ally):0)||
                    idx==book&&!Has("01009")&&gap<=1+Marks(gap)+ally))blocked="retryHit";
                else if(idx==basic&&(!pursuit&&gap>1+ally||aim+hitIcons+2*sec-penalty<4))blocked="short";
                else if(idx==spell&&(san<=1||gap>2+ally&&book<0&&charges<2))blocked="spell";
                else if(idx==book&&Has("01009")&&doom==0&&critical)blocked="weak";
                else if(critical&&hp<=1&&gap>2&&ev==0)blocked="lastHp";
                else if(critical&&gap>=3&&ev==0&&exitReady&&(idx!=book||hp<=2||n<3||spent))blocked="escape";
                else if(critical&&gap>2&&idx!=book&&!(chain&&idx==spell))blocked="exposed";
                else if(idx==book&&gap>2&&critical&&(spent||n<1||doom==0&&spell<0&&!legalBlade))blocked="follow";
                else if(baseline==toward&&(critical||gap>2+ally))blocked="route";
                else if((baseline==spell||baseline==book)&&idx!=book)blocked="keepHit";
                else if(score<.20)blocked="low";
                double prior=score+(idx==baseline?.15:0);
                if(idx==book&&!spent&&gap>2&&critical&&ev<2)prior-=.12;
                if(idx==avoid&&ev>0)prior-=.07*Math.Min(2,ev);
                // Do not give inertia for dodging when a supported final blow is ready.
                if(idx==baseline&&idx==avoid&&spell>=0&&charges>0&&gap<=2+ally&&san>1&&
                    3+will+2*sec-penalty>=5&&(evadeBase+evadeIcons+2*sec-penalty<4||
                    chilled&&n<=3&&critical&&evadeBase+evadeIcons-penalty<4&&sec>0&&3+will+2*sec-penalty>=6))prior-=.15;
                if(idx==baseline&&idx==avoid&&critical&&gap>=3&&ev<2)prior+=.10;
                // A free follow-up is lost if we spend the tome first while exposed.
                if(chain&&idx==spell)prior+=.10;
                if(chain&&idx==book)prior-=.10;
                if(escapeLead&&idx==basic)prior-=.15;
                if(escapeLead&&idx==avoid)prior+=.15;
                if(pursuit&&idx==basic&&baseline==basic)prior+=.06;
                if(tomeFirst&&idx==book)prior+=.12;
                double bonus=.50*Math.Clamp(p[idx]-p[baseline],-.65,.65)+.12*Math.Clamp(q[idx]-q[baseline],-.65,.65);
                if(chain||pursuit||escapeLead||tomeFirst)bonus=Math.Clamp(bonus,-.10,.10);
                if(coverFirst&&(idx==avoid||idx==baseline)){
                    // Both paths allow a clean exit on a dodge. Reduce incumbent bias,
                    // reward disabling the retaliate keyword when exposed.
                    if(idx==baseline)prior-=.15;
                    if(idx==avoid)prior+=.12*Chance(dodgeReady);
                    bonus=Math.Clamp(bonus,-.025,.025);
                    if(blocked=="cover")blocked="ok";
                }
                if(blocked=="retryHit"){
                    prior+=.28;bonus=Math.Clamp(bonus,-.05,.05);
                }
                if(blocked=="ok"||blocked=="retryHit")rows.Add((idx,prior,bonus));
                record.Add(idx+"~"+detail+"~"+Fmt(prior)+"~"+Fmt(bonus)+"~"+blocked);
            }
            int Pick(bool net)=>rows.OrderByDescending(t=>t.score+(net?t.bonus:0)).First().id;
            ruleIndex=Pick(false);
            bool viableLife=hp+soak>2&&san+calm>2||reserveDeny;
            bool canLeave=Active(toward)&&n>=2+extra&&viableLife;
            // An intervening fight (e.g. clearing another enemy) is not a
            // consecutive evade. Do not terminate a fresh decision on its basis.
            bool adjacentEvade=taken.ValueKind==JsonValueKind.Array&&taken.GetArrayLength()>0&&
                taken[taken.GetArrayLength()-1].ValueKind==JsonValueKind.Array&&
                taken[taken.GetArrayLength()-1].EnumerateArray().Any(t=>Txt(t)=="Evade");
            bool Strong(int i)=>prospects.TryGetValue(i,out var z)&&z.damage>=gap&&z.ok>=.54;
            bool Lethal(int i)=>prospects.TryGetValue(i,out var z)&&z.damage>=gap&&z.ok>0;
            double ChanceOf(int i)=>prospects.TryGetValue(i,out var z)?z.ok:0;
            bool choiceIsAttack(int i)=>i>=0&&(i==book||i==basic||i==spell||i==blade);
            int previous=Pick(true);
            double dodgeP=ChanceOf(avoid);
            string replan="keep";
            // Compare actual reachable plans after each prompt. A zero-probability
            // second evasion previously inherited the same bonus as a fresh one.
            if(ruleIndex==avoid&&dodgeP<=.10&&prospects.ContainsKey(avoid)){
                int mind=Find("TargetLabel|01036|");
                var hits=prospects.Where(z=>Active(z.Key)&&choiceIsAttack(z.Key)&&z.Value.ok>0&&
                    (z.Key!=spell||san+calm>1)&&z.Key!=avoid).OrderByDescending(z=>
                        z.Value.total+.05*z.Value.ok*z.Value.damage).Select(z=>z.Key).ToArray();
                int finish=hits.FirstOrDefault(Lethal,-1);
                bool doubleHit=canLeave&&n>=3&&!spent&&extra==0&&
                    prospects.TryGetValue(book,out var bookLine)&&bookLine.ok>=.65&&bookLine.total>=.45&&
                    Active(spell)&&charges>=1&&san+calm>2&&gap<=bookLine.damage+2+ally&&
                    3+will-penalty>=4&&bookLine.skill>=6;
                if(doubleHit){
                    ruleIndex=book;replan="twoHits";
                }else if(canLeave&&(dodgeP<=0||ev>0)&&!Strong(finish)){
                    ruleIndex=toward;replan="retreat";
                }else if(!intellectDodge&&Active(mind)&&menu[mind].EndsWith("InitiatePlayCardWithWindows")&&
                    !silenced&&r>=1&&intellect-penalty>=4){
                    ruleIndex=mind;replan="mind";
                }else if(finish>=0&&(!viableLife||ChanceOf(finish)>=.54||dodgeP==0&&n<2)){
                    ruleIndex=finish;replan="finish";
                }else if(!viableLife&&hits.Length>0&&dodgeP==0){
                    // No route survives this enemy phase. Prefer a line that can
                    // kill in the remaining budget, then expected damage.
                    ruleIndex=hits[0];replan="lastStand";
                }else if(dodgeP==0&&n==1&&viableLife&&bookMask==0&&
                    Active(Find("EndTurnButton|"))&&adjacentEvade&&enemies.Length==1){
                    ruleIndex=Find("EndTurnButton|");replan="hold";
                }else if(dodgeP==0)replan="noOut";
            }
            // An immediate sure escape is worth keeping against a low-odds
            // unassisted finishing try. Never convert an unreachable exit into a
            // promised safety net, especially with Dissonant Voices in play.
            if(canLeave&&baseline==toward&&choiceIsAttack(ruleIndex)&&
               ChanceOf(ruleIndex)<.30&&gap<=2+ally&&!Strong(ruleIndex)){
                ruleIndex=toward;replan="protect";
            }
            if(ruleIndex==basic&&basic>=0&&n==1&&extra==0&&bookMask==0&&
               enemies.Length==1&&!viableLife&&!canLeave&&gap>1+ally&&
               Active(avoid)&&dodgeP>0&&prospects.ContainsKey(basic)&&
               !prospects.Any(t=>Active(t.Key)&&choiceIsAttack(t.Key)&&Lethal(t.Key))){
                if(trace)GD.Print($"PROBE_LAST_TURN seq={seq} gap={gap} from={basic} to={avoid} dodge={Fmt(dodgeP)}");
                ruleIndex=avoid;replan="liveNext";
            }
            // A used tome contributes no attack this turn. Estimate only damage
            // from its visible doom, never a future card, extra doom or test commit.
            int sleeping=own.Where(t=>C(t)=="07159"&&PublicFlag(t,"exhausted"))
                .Select(t=>Math.Min(3,Tk(t,"Doom"))).DefaultIfEmpty(-1).Max();
            int nextDamage=sleeping<0?0:1+sleeping;
            double nextTest=sleeping<0?0:Chance(intellect+sleeping-penalty);
            bool loaded=agendaRoom>=2&&nextDamage>=gap&&nextTest>=.5;
            bool desperate=hp+soak<=4||san+calm<=4;
            bool exposed=ruleIndex==basic&&extra==0&&bookMask==0&&ev==0&&
                !canDeny&&gap>1+ally&&Active(avoid)&&dodgeP>=.45&&
                !prospects.Any(t=>Active(t.Key)&&choiceIsAttack(t.Key)&&Lethal(t.Key));
            double two=ChanceOf(basic)*Chance(aim-penalty);
            // The first miss risks retaliation before a second ordinary test.
            // Evade has no retaliation here. If it fails, plan anew with the
            // preserved health. A future tome is a contingency, not a command.
            if(exposed&&n==2&&canLeave&&desperate&&loaded&&two<.40&&
               dodgeP*nextTest>two&&ChanceOf(blade)<.45&&ChanceOf(spell)<.45){
                ruleIndex=avoid;replan="carryTome";
            }
            // With three actions and no ready or recovering tome, use the only
            // remaining evade-move-resign window if basic hits cannot finish.
            if(exposed&&n>=3&&!viableLife&&sleeping<0&&Active(toward)&&
               gap>n*(1+ally)&&ChanceOf(spell)<.25&&!legalBlade&&sec==0){
                ruleIndex=avoid;replan="escapeNow";
            }
            if(trace&&(sleeping>=0||exposed||replan=="liveNext"))
                GD.Print($"COMPANION_FUTURE28 seq={seq} nextDamage={nextDamage} nextTest={Fmt(nextTest)} room={agendaRoom} cash={r} two={Fmt(two)} dodge={Fmt(dodgeP)} loaded={B(loaded)} reason={replan} action={ruleIndex}");
            int choice=ruleIndex;
            bool locked=replan!="keep"&&replan!="noOut";
            // Compare reachable finish lines against surrendering this fight.
            // Preserve the existing success/failure tree, including its fallback
            // after retaliation. The extra test below is a successful path only.
            bool protect29=false;
            int ordinary29=n-FirstActionSurcharge(raw,"Fight");
            if(!locked&&ruleIndex==basic&&intellectHit&&ordinary29>=2&&gap>1+ally&&
               canLeave&&sec==0&&aim-penalty>=5&&hp+soak>2&&san+calm>2&&
               ChanceOf(basic)>=.60&&prospects.TryGetValue(basic,out var start29)){
                int remaining=gap,used29=0,mask29=handMask;
                double path29=1,best29=0,carry29=0;
                string route29="none",skills29="";
                for(int step29=1;step29<=Math.Min(ordinary29,3)&&remaining>0;step29++){
                    int power29=aim-penalty;
                    // At most one packet on each ordinary +1 test. An icon on
                    // a committed card cannot be allocated to another attack.
                    int pos29=-1,icons29=0;
                    for(int h29=0;h29<Math.Min(20,hand.Length)&&power29<6;h29++){
                        string id29=hand[h29].Code;
                        if((mask29&(1<<h29))==0||id29=="07032"||id29=="05032"&&reserveDeny||
                           !CombatWeights.Icons.TryGetValue(id29,out var glyph29))continue;
                        if(glyph29[0]>icons29){pos29=h29;icons29=glyph29[0];}
                    }
                    if(pos29>=0){mask29&=~(1<<pos29);power29+=icons29;used29++;}
                    // Never price the opener above the existing execution forecast.
                    if(step29==1)power29=Math.Min(power29,start29.skill);
                    path29*=Chance(power29);
                    skills29+=(step29==1?"":"-")+power29;
                    remaining-=1+ally;
                    if(remaining<=0){
                        if(path29>best29){best29=path29;route29="ordinary";}
                        break;
                    }
                    if(step29<3&&(step29<ordinary29||!spent)){
                        foreach(int bk29 in books){
                            int d29=MarksFor(bk29,remaining,agendaRoom);
                            if(remaining<=1+d29+ally){
                                double p29=path29*Chance(intellect+d29-penalty);
                                if(p29>best29){best29=p29;route29="book";}
                            }
                        }
                    }
                    // A tapped tome is only a next-round contingency. Require
                    // time for a dodge and a live enemy-phase damage budget.
                    if(step29==1&&step29<ordinary29&&nextDamage>=remaining&&agendaRoom>=2&&
                       nextTest>=.5&&Active(avoid))
                        carry29=path29*Chance(evadeBase-penalty)*nextTest;
                }
                protect29=(best29>=.40&&start29.total>=.42)||
                    (carry29>=.40&&best29>=.28&&start29.total>=.39);
                if(trace)GD.Print($"COMPANION_CHAIN29 seq={seq} left={n} budget={ordinary29} freeBook={B(!spent&&books.Length>0)} gap={gap} ordinary={skills29} cards={used29} line={route29} path={N(best29)} reserve={N(carry29)} value={N(start29.total)} keep={B(protect29)} basic={basic} door={toward}");
            }
            int[] alternatives=new[]{previous,toward,spell,book,basic,avoid}.Where(k=>Active(k)&&k!=ruleIndex).Distinct().ToArray();
            foreach(int k in alternatives){
                string whyNot="none";
                bool covered=rows.Any(z=>z.id==k);
                if(locked)whyNot="replanned";
                else if(!choiceIsAttack(ruleIndex)&&ruleIndex!=avoid&&ruleIndex!=toward)whyNot="other";
                else if(k==toward){
                    if(!canLeave)whyNot="unsafe";
                    else if(protect29)whyNot="attackChain";
                    else if(Strong(ruleIndex)||ruleIndex==basic&&Lethal(ruleIndex))whyNot="finish";
                    else if(ruleIndex==basic&&intellectHit&&n>=gap&&ChanceOf(ruleIndex)>=.5&&
                        hp+soak>2&&san+calm>2&&((hp+soak>4&&san+calm>4)||
                        (canDeny&&(hp+soak>4||san+calm>4))||Active(spell)&&charges>0||sec>0))whyNot="followup";
                    else if(ruleIndex==book&&!spent&&ChanceOf(book)>=.5)whyNot="freeHit";
                    else if(ruleIndex==avoid&&ev==0&&n>2+extra&&dodgeP>=.45)whyNot="cover";
                }else if(!prospects.ContainsKey(k)||ChanceOf(k)<=0)whyNot="unreachable";
                else if(ruleIndex==toward&&canLeave&&(!Strong(k)||!covered))whyNot="safeExit";
                else if(!covered)whyNot="route";
                else if(Strong(ruleIndex)&&!Strong(k))whyNot="lethal";
                else if(k==avoid&&ev>0&&dodgeP<.35)whyNot="retry";
                else if(k==spell&&(san+calm<=1||ChanceOf(k)<.30))whyNot="risk";
                Offer(ruleIndex,k,whyNot,true);
            }
            eligible=eligiblePairs>0;
            if(hand.Length<=20){
                locked30=locked;chain30=protect29;
                mc30=Public30(false);
                mc30.Mind=intellectHit;mc30.DodgeMind=intellectDodge;mc30.Ammo=charges;
                mc30.Room=agendaRoom;mc30.Combat=aim-penalty;mc30.Agility=evadeBase-penalty;
                foreach(var pair in cost30)mc30.Forecasts.Add(pair.Key,pair.Value);
                int fightTax=FirstActionSurcharge(raw,"Fight");
                if(plan32!=null){
                    mc30.Chain32=plan32;
                    mc30.Forecasts[basic]=new Search30.Forecast(plan32.Power,plan32.Mask,plan32.Secrets,1);
                    if(trace&&intellectHit)GD.Print($"COMPANION_MIND33 seq={seq} gap={gap} left={n} tax={fightTax} id={basic} door={toward} safe={B(canLeave)} {plan32.Text()}");
                    else if(trace)GD.Print($"COMPANION_CHAIN32 seq={seq} gap={gap} left={n} tax={fightTax} id={basic} door={toward} safe={B(canLeave)} {plan32.Text()}");
                }
                if(Active(avoid))mc30.Add(avoid,"evade",FirstActionSurcharge(raw,"Evade"));
                if(Active(basic))mc30.Add(basic,"fight",fightTax);
                if(Active(spell)&&charges>0)mc30.Add(spell,"spell",fightTax);
                foreach(int bk in books)if(bk<30){
                    var card30=Part(CardRaw(options[bk]),"ability");
                    var payment30=Part(Part(card30,"type"),"cost");
                    mc30.Add(bk,"tome",fightTax,ink[bk],Str(payment30,"tag")=="ExhaustCost");
                }
                if(legalBlade&&Active(blade)){
                    mc30.Add(blade,"blade",fightTax);
                    if(intellectHit&&intellect+3-2*penalty>=6){
                        int pos=Array.FindIndex(hand,t=>t.Code=="06201");
                        if(pos>=0)mc30.Forecasts[blade]=new Search30.Forecast(intellect+3-2*penalty,1<<pos,0,2+ally);
                    }
                }
                if(Active(toward))mc30.Add(toward,"parlor",mc30.Surcharge);
            }
            if(neural&&trusted)choice=learned;
            explain=locked?replan:trusted?"trained":protection;
            if(trace)GD.Print($"COMPANION_REPLAN27 seq={seq} prior={ev} left={n} tax={extra} hp={hp} body={soak} san={san} mind={calm} deny={B(canDeny)} shut={B(silenced)} held={B(reserveDeny)} toDoor={toward} safe={B(canLeave)} dodge={N(dodgeP)} gap={gap} legacy={previous} plan={replan} rule={ruleIndex} choice={choice}");
            if(trace)GD.Print($"COMPANION_PLAN seq={seq} depth=3 bag={faces.Length} cover={B(coverFirst)} retry={B(strandedRetry)} tax={B(chilled)} hp={hp} san={san} left={n} gap={gap} evade={ev} haunted={penalty} intelHit={B(intellectHit)} intelDodge={B(intellectDodge)} aim={aim-penalty} hitIcons={hitIcons} dodgeIcons={evadeIcons} pursuit={B(pursuit)} chain={B(chain)} tomeFirst={B(tomeFirst)} escapeLead={B(escapeLead)} routes={string.Join("/",record)}");
            if(locked)return(choice,replan switch{
                "mind"=>"bossMind","retreat"=>"bossRetreat","protect"=>"bossRetreat","hold"=>"bossHold",
                "twoHits"=>"bossChain","finish"=>"bossFinish","liveNext"=>"bossLastEvade",
                "carryTome"=>"bossCarryTome","escapeNow"=>"bossEscapeNow",_=>"bossLastStand"});
            if(trusted&&neural)return(choice,choice==toward?"bossNetDoor":choice==avoid?"bossNetCover":"bossNetAttack");
            if(!eligible&&choice==baseline)return(baseline,"bossProtected");
            if(coverFirst&&choice==avoid)return(choice,"bossCover");
            if(choice==baseline)return(baseline,choice!=ruleIndex?"bossVeto":"bossHold");
            return(choice,choice==spell?"bossSpell":choice==book?"bossTome":choice==avoid?"bossEscape":"bossFight");
        }
        var (selected,gate)=battle?Boss():Early();
        if(!eligible&&(battle||gate=="earlyClean"))ruleIndex=selected;
        if(!battle&&tag=="PlayerWindowChooseOne"&&act=="01109"&&loc is "01113" or "01114"&&
           enemies.Length==0&&local>0&&c<3&&n>=1&&n<=2&&hand.Length<=20){
            int cash30=Find("ComponentLabel||||ResourceToken||TakeResources");
            int investigate30=Find("AbilityLabel|"+loc+"|103|Investigate");
            if(Active(cash30)&&Active(investigate30)&&(selected==cash30||selected==investigate30)&&
                    (ruleIndex==cash30||ruleIndex==investigate30)){
                mc30=Public30(true);mc30.Shroud=Convert.ToInt32(Call(model,"Shroud",here));
                mc30.Add(cash30,"cash");mc30.Add(investigate30,"investigate");
            }
        }
        if(mc30!=null){
            var search=new Search30(mc30,t=>{if(trace)GD.Print(t);},audit30);
            if(search.Score(seq,selected,ruleIndex)){
                int before30=selected,ruleBefore30=ruleIndex;
                string why30="shadow";
                if(!shadow30){
                    var verdict30=Decision30.Decide(seq,mc30,search,ruleIndex,selected,locked30,chain30,
                        neural,t=>{if(trace)GD.Print(t);});
                    if(trace&&neural){
                        var prior33=Decision30.Decide(seq,mc30,search,ruleIndex,selected,locked30,chain30,true,_=>{},true);
                        GD.Print($"COMPANION_HEAD33 seq={seq} early={B(mc30.Early)} rule={verdict30.Rule} priorRule={prior33.Rule} candidate={verdict30.Choice} older={prior33.Choice} gate={verdict30.Reason} priorGate={prior33.Reason} allowed={B(verdict30.Eligible)} oldAllowed={B(prior33.Eligible)}");
                    }
                    ruleIndex=verdict30.Rule;selected=verdict30.Choice;
                    why30=verdict30.Reason;eligible|=verdict30.Eligible;
                    if(before30!=selected||ruleIndex!=ruleBefore30){
                        offered=selected;learned=selected!=ruleIndex?selected:-1;
                        explain="mc30"+why30;
                        gate=why30 switch{
                            "second32"=>"bossSecond32","out32"=>"bossOut32",
                            "finish33"=>"bossFinish33","stay31"=>"bossRoute31",
                            "fundResponse"=>"earlyMCFund","clueNow"=>"earlyMCClue","razor"=>"bossMCRazor",
                            "preserveExit"=>"bossMCDoor","covered"=>"bossMCCover",
                            "retryAttack" or "replan"=>"bossMCRetry","immediate"=>"bossMCFinish",
                            _=>battle?"bossMCReview":"earlyMCReview"};
                    }
                }
                if(trace)GD.Print($"COMPANION_DECISION30 seq={seq} orig={before30} baseRule={ruleBefore30} lock={B(locked30)} chain={B(chain30)} reason={why30} rule={ruleIndex} pick={selected} online={B(neural)}");
            }
        }
        if(!neural&&selected!=ruleIndex)throw new InvalidOperationException("OFF decision drift");
        if(selected!=baseline&&Property(options[selected],"Enabled") is not true){
            selected=baseline;gate="bossDisabled";eligible=false;ruleIndex=baseline;
        }
        string sourceKind=selected==ruleIndex?"rule":"neural";
        if(trace&&(offered>=0||battle&&tag=="PlayerWindowChooseOne"||selected!=baseline))
            GD.Print($"COMPANION_GATE27 seq={seq} base={baseline} rule={ruleIndex} best={offered} pair={pairName} delta={N(advantage)} support={examples} eligible={eligiblePairs} learned={learned} decision={explain} pick={selected} online={B(neural)}");
        
        string Format(double[] a)=>string.Join(",",a.Select(t=>t.ToString("G9",CultureInfo.InvariantCulture)));
        if(trace)GD.Print($"COMPANION_NETSCORE seq={seq} hash={CombatWeights.Digest} active={(battle?CombatWeights.Digest:ArkhamWeights.Digest)} eligible={B(eligible)} rule={ActionId(ruleIndex)} online={B(neural)} gate={gate} base={ActionId(baseline)} pick={ActionId(selected)} p={Format(p)} q={Format(q)} v={Format(value)} sx={string.Join(",",stateCodes)} ax={string.Join("/",moves.Select(t=>string.Join(",",t)))}");
        if(selected==baseline||Property(options[selected],"Enabled") is not true)return original;
        why=gate switch{
            "bossExactSecret"=>"皱缩术命中就能击杀。当前响应仍可花一个秘密提高成功率，支付后再核对检定值。",
            "earlyMCFund"=>"调查成功率低，先留资源给下一次快速响应。",
            "earlyMCClue"=>"这次调查把握较大，手头资源仍能支持后续行动，先拿线索。",
            "earlyMCReview"=>"推演显示现在改为调查的收益有限，保留下一次响应需要的资源。",
            "bossMCRazor"=>"心胜于物已生效。先用幽灵利刃补足伤害，结算后再评估余下行动。",
            "bossMCDoor"=>"当前打不完且反击风险高，趁行动足够先回客厅。",
            "bossMCCover"=>"闪避后即使失败也有余力进客厅撤退，成功则再比较进攻和撤退。",
            "bossMCRetry"=>"上一次闪避未能脱身，本次可投入的图标不足。改用现有攻击手段。",
            "bossMCFinish"=>"没有安全退路了。推演显示这次攻击有机会直接击杀祭司。",
            "bossMCReview"=>"根据剩余行动、承伤和实际检定机会复核后，保留原行动。",
            "earlyMedic"=>"只余一动。先让医学生治疗并准备分担伤害，再评估进走廊。",
            "earlyBook"=>"移动还要多花一动，先备好死灵之书，再按可用秘密重新规划。",
            "earlyTome"=>"手上没有可用的皱缩术充能，先出深渊典籍，仍有时间回走廊。",
            "bossKeep33"=>"这次普通攻击还打不倒祭司。留住最后一张《否决存在》，防备敌人阶段。",
            "bossCopy33"=>"手里多出的深渊典籍能提供相同图标。留住《否决存在》应对祭司反击。",
            "bossAgree33" or "bossCommit33"=>"心胜于物已生效。按学识图标分配这次与下一次攻击的投入。",
            "bossSecret33"=>"按实际检定值调整秘密消耗，支付后再核对下一步。",
            "bossFinish33"=>"普通攻击命中就能击杀。比较失败后的承伤和余下行动，先用学识攻击。",
            "bossRecruit33"=>"留一枚秘密给后续的幽灵利刃。先在谈判投入结算后花一枚，再看丽塔是否加入。",
            "bossEnd33"=>"本轮已无普通行动。丽塔能补足伤害，再花一枚秘密提高这次攻击的把握。",
            "bossReserve"=>"否决存在可以挡下致命一击，先留在手里。",
            "bossHold"=>"这次闪避无法通过，剩余行动不够进客厅再撤。保留承伤和防御手段应对敌人阶段。",
            "bossMind"=>"当前闪避缺少图标，先用心胜于物替换属性，再按实际检定重算。",
            "bossRetreat"=>"闪避或攻击把握低，算上借机伤害和行动费用，仍可回客厅撤退。",
            "bossFinish"=>"当前可以直接补足伤害，优先争取击杀。",
            "bossChain"=>"典籍不占本轮普通行动，命中后有皱缩术补伤。先发动典籍，随后重算风险。",
            "bossLastStand"=>"这次闪避没有可用的成功标记，退路也不够，改试攻击。",
            "bossNetDoor"=>"按同局面行动对比，回客厅更有利。移动后重新评估招募与撤退。",
            "bossSplitIcons"=>"按剩余攻击次数分配可投入图标，检定结算后再决定是否追击。",
            "bossReserve32" or "bossSameReserve32"=>"有秘密能提高这次法术检定，留下《否决存在》应对可能的反击。",
            "bossSecond32"=>"闪避后难以补足伤害。比较实际可用的法术和承伤后，先试有机会终结战斗的一击。",
            "bossOut32"=>"剩余伤害超过普通攻击能打出的上限，保留能实际击杀的选择。",
            "bossTablet32"=>"先取消这点石板伤害，留下另一张《否决存在》应对离开走廊时的恐惧。",
            "bossCommit32"=>"先把这一击需要的图标投够，剩下的留给补刀。检定结算后再决定攻撤。",
            "bossSecret32"=>"按当前检定值和余下行动分配秘密，留意下一击的代价。",
            "bossSame32"=>"当前选择符合余下攻击需要，检定后再判断退路。",
            "bossRoute31"=>"这轮有把握补足伤害，攻撤估值也支持继续。先打这一击，结算后再比较进攻和退路。",
            "bossLiveIntellect"=>"普通攻击改用智力，命中即可击杀。补付一个秘密，等下一次响应再核对。",
            "bossFinishSecret"=>"祭司只差一伤，末动按实际战力花一本书上的秘密，重新核对检定值。",
            "bossNetCover"=>"按同局面行动对比，先闪避保护后续行动。",
            "bossNetAttack"=>"按同局面行动对比，先发动攻击，结算后重算退路。",
            "bossStrikeIcon"=>"按当前攻击属性投入合法图标，再检查补刀和退路。",
            "bossHoldBook"=>"本轮无法走回并撤退，队友可承伤，保留秘密。",
            "bossRetrySecret"=>"闪避祭司前，按当前检定值花一个秘密。",
            "bossRetryIcon"=>"用合法图标补足闪避检定，再复核剩余投入。",
            "bossSaveDeny"=>"保留否决存在，失败后还有两动可以回客厅撤退。",
            "earlyClean"=>"未被缠住，先解除恶灵附身，恢复后续检定的属性。",
            "bossCover"=>"先闪避压住反击，保留典籍行动和回客厅撤退的两动。",
            "bossEscape"=>"回合内仍有退路，先闪避再按检定结果重算。",
            "bossSpell"=>$"祭司还差 {gap} 伤，剩 {n} 动。用皱缩术，检定后复查退路。",
            "bossIconSwap"=>"改用当前可投入的图标，保留后续攻击所需的手牌。",
            "bossShield"=>"黛西的生存余量不足，优先让丽塔承受当前这一点。",
            "bossFight"=>$"祭司还差 {gap} 伤，先普攻，结算后再比较追击和撤退。",
            "bossTome"=>$"祭司还差 {gap} 伤，优先发动深渊典籍，结算后重算承伤和余动。",
            "bossDoor"=>"现在能撤，离开客厅后没有足够行动打完再撤，保留生存。",
            "bossLita"=>"由丽塔响应本次攻击。",
            "lowCash"=>"已有攻击准备，资源不足，先去阁楼查线索。",
            "guard"=>"进地窖后还能穿华服，打出医学教科书并尝试治疗。",
            "lastTry"=>"已有攻击准备，最后一动优先尝试调查。",
            "bag"=>"现有手槽够用，先调查再看是否需要手提包。",
            _=>"当前可以调查，优先争取线索，检定后再看资源和手牌。"
        };
        if(trace)GD.Print($"COMPANION_APPROACH phase=arkhamnet base={ActionId(baseline)} pick={ActionId(selected)} seq={seq} kind={sourceKind} gate={gate} {why}");
        return options[selected];
    }
}



// V33. One-damage Fight using the actual skill column. One Perception and
// one Unexpected Courage per test. No provision for future card draws.
// Public, finite-horizon enumeration with no generator
// state, hidden card or actual draw is available here. One call per decision.
internal sealed class Strike32 {
    internal readonly record struct Result(double Win,double Loss,double Out,double Live) {
        internal double Score=>Win+.40*Out;
        public static Result operator +(Result x,Result y)=>new Result(x.Win+y.Win,x.Loss+y.Loss,x.Out+y.Out,x.Live+y.Live);
        public static Result operator *(Result x,double y)=>new Result(x.Win*y,x.Loss*y,x.Out*y,x.Live*y);
    }
    internal sealed class Plan {
        internal int Mask,Secrets,Power,Added;
        internal double Pass;
        internal Result Result;
        internal double Hit,Miss;
        internal int Friction;
        internal string Text(){
            string F(double v)=>v.ToString("G9",CultureInfo.InvariantCulture);
            return $"skill={Power} mask={Mask} sec={Secrets} curse={Added} p={F(Pass)} win={F(Result.Win)} loss={F(Result.Loss)} out={F(Result.Out)} open={F(Result.Live)} onHit={F(Hit)} onMiss={F(Miss)}";
        }
    }
    private readonly record struct Room(int HP,int San,int Need,int Attacks,int Mask,int Sec,int Curse);
    private readonly Dictionary<Room,Result> memo=new();
    private readonly Dictionary<(int,int),Bag30.Dist> bags=new();
    private readonly string[] ids,plain;
    private readonly int[] points;
    private readonly bool bad,canLeave;
    private readonly int printed;
    private readonly int usable;
    private readonly int startCurse;
    private readonly bool supported;
    private const int MaxCards=8;
    private static int B(bool b)=>b?1:0;
    internal Strike32(string[] faces,bool badSign,string[] cards,int printedCombat,bool exitOpen,bool viaIntellect=false){
        int glyphColumn=viaIntellect?0:2;
        ids=cards;bad=badSign;canLeave=exitOpen;printed=printedCombat;
        points=new int[ids.Length];
        plain=faces.Where(t=>t!="CurseToken").ToArray();
        startCurse=faces.Length-plain.Length;
        int count=0;
        for(int i=0;i<ids.Length&&i<20;i++){
            string code=ids[i];
            // Never spend Deny, Ward or the next Razor to boost an ordinary hit.
            if(code is "05032" or "01065" or "06201" or "01036")continue;
            if(!CombatWeights.Icons.TryGetValue(code,out var glyph)||glyph[glyphColumn]<=0)continue;
            points[i]=glyph[glyphColumn];usable|=1<<i;count++;
        }
        supported=ids.Length<=20&&count<=MaxCards&&printed>=1&&printed<=(viaIntellect?6:3)&&
            !plain.Contains("BlessToken")&&startCurse<=10&&Bag30.Eval(plain,printed,4,1,bad).Valid;
    }
    private Bag30.Dist Dist(int skill,int curse){
        if(!bags.TryGetValue((skill,curse),out var d)){
            var faces=plain.Concat(Enumerable.Repeat("CurseToken",curse)).ToArray();
            d=Bag30.Eval(faces,skill,4,1,bad);
            bags.Add((skill,curse),d);
        }
        return d;
    }
    private Result Next(Room r){
        if(r.HP<=0||r.San<=0)return new Result(0,1,0,0);
        if(r.Need<=0)return new Result(1,0,0,0);
        bool standing=r.HP>2&&r.San>2;
        if(r.Attacks<=0)return standing?new Result(0,0,0,1):new Result(0,1,0,0);
        bool exit=canLeave&&r.Attacks>=2&&standing;
        if(memo.TryGetValue(r,out var known))return known;
        var best=Solve(r,printed,r.Mask,false,false,0,r.Sec);
        var val=best.Result;
        if(exit&&val.Score<.40)val=new Result(0,0,1,0);
        memo.Add(r,val);
        return val;
    }
    private Plan Solve(Room r,int initial,int legal,bool courage,bool promised,int pending,int maxSpend,bool perception=false){
        Plan best=null;
        int all=legal&r.Mask;
        for(int sub=all;;sub=(sub-1)&all){
            int icons=0,uses=0,wild=0,study=0,fee=0;
            for(int i=0;i<ids.Length;i++)if((sub&(1<<i))!=0){
                icons+=points[i];study+=B(ids[i]=="01090");uses+=B(ids[i]=="01093");wild+=B(ids[i]=="07032");
                fee+=1+3*B(ids[i] is "07159" or "01060")+B(ids[i]=="01008");
            }
            int cur=r.Curse+pending+wild;
            if(study+B(perception)<=1&&uses+B(courage)<=1&&wild+B(promised)<=1&&cur<=10){
                for(int cost=0;cost<=Math.Min(r.Sec,maxSpend);cost++){
                    int power=initial+icons+2*cost;
                    if(cost>0&&power-2>=8+2*cur)break;
                    var bag=Dist(power,cur);if(!bag.Valid)continue;
                    Result total=default;double hit=0,miss=0;
                    foreach(var t in bag.Outcomes){
                        bool passed=t.Pass;
                        var next=new Room(r.HP-t.Damage-(passed?0:2),r.San-t.Horror-(passed?0:2),
                            r.Need-B(passed),r.Attacks-1,r.Mask&~sub,r.Sec-cost,cur-t.Curse);
                        var end=Next(next);
                        total+=end*t.P;
                        if(passed)hit+=t.P*end.Win;else miss+=t.P*end.Win;
                    }
                    int price=fee+cost+wild;
                    if(best==null||total.Score>best.Result.Score+1e-9||
                       Math.Abs(total.Score-best.Result.Score)<1e-9&&(
                         total.Loss<best.Result.Loss-1e-9||
                         Math.Abs(total.Loss-best.Result.Loss)<1e-9&&
                          (bag.Pass>best.Pass+1e-9||Math.Abs(bag.Pass-best.Pass)<1e-9&&price<best.Friction))){
                        best=new Plan{Mask=sub,Secrets=cost,Power=power,Pass=bag.Pass,Result=total,
                            Added=pending+wild,Friction=price,Hit=hit,Miss=miss};
                    }
                }
            }
            if(sub==0)break;
        }
        return best;
    }
    // left includes the test already being resolved. A pending Promise adds a
    // curse only after the commit window. Already-committed IDs are excluded
    // from this AND later attacks even if they still appear in the public hand.
    internal Plan Best(int hp,int san,int need,int left,int sec,int livePower,
        int held=-1,int legal=-1,bool courage=false,bool promised=false,int pending=0,int maxSpend=4,bool perception=false){
        if(!supported||need<=0||need>2||left<1||left>3||sec<0||sec>4||
           startCurse+pending>10||livePower<1||hp<1||san<1)return null;
        var room=new Room(hp,san,need,left,held&usable,sec,startCurse);
        return Solve(room,livePower,legal,courage,promised,pending,maxSpend,perception);
    }
}

internal static class Safety31 {
    public static bool Save(int hp,int san,int left) =>
        left>=2&&hp>2&&san>2&&((hp<=4)!=(san<=4));
    public static bool Ink(int marks,int room,int gap,int ally,int intellect,string[] bag,int ghouls,bool bad) {
        if(room!=2||marks>=3||gap<=0||gap>1+marks+ally||intellect+marks<6||ghouls!=1)return false;
        var before=Bag30.Eval(bag,intellect+marks,4,ghouls,bad);
        var after=Bag30.Eval(bag,intellect+marks+1,4,ghouls,bad);
        return before.Valid&&after.Valid&&after.Pass>before.Pass+1e-8;
    }
}

// The Gathering 01104 Standard, solo 01002. Input is the public bag multiset
// BEFORE the reveal, never the engine's draw order, random stream or seed.
public static class Bag30
{
    public readonly struct Outcome
    {
        // Face is printed. A 01009 ElderSign has EffectiveFace AutoFail.
        public readonly string Face;
        public readonly double P;
        public readonly bool Pass, AutoFail;
        public readonly int Curse, Bless, Modifier, Value, Damage, Horror, Draw, BeforeHorror, AfterHorror;
        public string EffectiveFace => AutoFail ? "AutoFail" : Face;
        public bool SpawnGhoul => false; // not a Standard 01104 symbol effect
        public Outcome(string face,double p,int curse,int bless,int mod,int skill,int difficulty,
            int ghouls,bool badSign,bool shrivelling,int tomes,int overflowHorror)
        {
            Face=face;P=p;Curse=curse;Bless=bless;
            AutoFail=face=="AutoFail"||(face=="ElderSign"&&badSign);
            Modifier=mod+2*(bless-curse);
            Value=AutoFail ? 0 : Math.Max(0,skill+Modifier);
            Pass=!AutoFail&&Value>=difficulty;
            Damage=face=="Tablet"&&ghouls>0 ? 1 : 0;
            // Native 1.0.67 triggers 01060 on the printed face, not on a
            // transformed 01009 ElderSign (see the V29 native replay audit).
            BeforeHorror=overflowHorror+
                (shrivelling&&(face is "AutoFail" or "Skull" or "Cultist" or "Tablet") ? 1 : 0);
            AfterHorror=face=="Cultist"&&!Pass ? 1 : 0;
            Horror=BeforeHorror+AfterHorror;
            Draw=face=="ElderSign"&&Pass ? tomes : 0;
        }
    }
    public sealed class Dist
    {
        public readonly Outcome[] Outcomes;
        public readonly double Pass;
        public readonly int AddedCurse, OverflowHorror;
        public bool Valid => Outcomes.Length>0;
        private readonly string[] fixedFaces;
        private readonly int curses,blesses;
        internal Dist(Outcome[] outcomes,string[] fixedFaces,int curses,int blesses,int added,int overflow)
        {
            Outcomes=outcomes;this.fixedFaces=fixedFaces;this.curses=curses;this.blesses=blesses;
            AddedCurse=added;OverflowHorror=overflow;
            double sum=0;foreach(var item in outcomes)if(item.Pass)sum+=item.P;
            Pass=Valid ? Math.Min(1,sum) : double.NaN;
        }
        public Outcome Sample(double u)
        {
            if(!Valid)throw new InvalidOperationException("Unsupported Standard bag.");
            if(!(u>=0&&u<1))throw new ArgumentOutOfRangeException(nameof(u));
            // The first non-recursive token is uniform among the fixed tokens
            // and independent of the recursive prefix. Choose its physical slot
            // first, so even a u exactly on a boundary is paired across bags.
            double position=u*fixedFaces.Length;
            int slot=Math.Min(fixedFaces.Length-1,(int)position),group=0;
            for(int i=1;i<=slot;i++)if(fixedFaces[i]!=fixedFaces[i-1])group++;
            int size=(curses+1)*(blesses+1),start=group*size;
            if(size==1)return Outcomes[start];
            int multiplicity=0;
            foreach(string f in fixedFaces)if(f==fixedFaces[slot])multiplicity++;
            double q=(position-slot)*multiplicity/fixedFaces.Length;
            for(int i=start;i<start+size;i++){if(q<Outcomes[i].P)return Outcomes[i];q-=Outcomes[i].P;}
            return Outcomes[start+size-1]; // floating point roundoff only
        }
        // Only consumed bless/curse tokens stay out. All other faces return.
        public string[] After(Outcome item)
        {
            if(!Valid||item.Curse>curses||item.Bless>blesses||item.P<=0)
                throw new ArgumentException("Outcome incompatible with bag.");
            int n=fixedFaces.Length,cc=curses-item.Curse,bb=blesses-item.Bless;
            var result=new string[n+cc+bb];Array.Copy(fixedFaces,result,n);
            for(int i=n;i<n+cc;i++)result[i]="CurseToken";
            for(int i=n+cc;i<result.Length;i++)result[i]="BlessToken";
            return result;
        }
    }
    private static readonly Dist invalid=new Dist(Array.Empty<Outcome>(),Array.Empty<string>(),0,0,0,0);
    // Canonical order keeps the same terminal symbol paired for a common u
    // across otherwise identical tests with different numbers of curses.
    private static readonly string[] names={"PlusOne","Zero","MinusOne","MinusTwo","MinusThree",
        "MinusFour","Skull","Cultist","Tablet","ElderSign","AutoFail"};
    private static readonly int[] deltas={1,0,-1,-2,-3,-4,0,-1,-2,0,0};
    // skill already includes executable commits, effects and paid boosts.
    // extraCurse counts newly forecast 07032 commits not yet in faces.
    public static Dist Eval(string[] faces,int skill,int difficulty,int ghouls,
        bool badSign=false,bool shrivelling=false,int tomes=0,int extraCurse=0)
    {
        if(faces==null||difficulty<0||ghouls<0||tomes<0||extraCurse<0||extraCurse>10)return invalid;
        int[] freq=new int[names.Length];int c=0,b=0,unique=0;
        foreach(string face in faces){
            if(face=="CurseToken"){c++;continue;}
            if(face=="BlessToken"){b++;continue;}
            int pos=Array.IndexOf(names,face);
            if(pos<0)return invalid;
            if(freq[pos]++==0)unique++;
        }
        if(c>10||b>10||unique==0)return invalid;
        int n=faces.Length-c-b,added=Math.Min(extraCurse,10-c),overflow=2*(extraCurse-added);
        c+=added;
        // reach[i,j] = mass after exactly i curses and j blessings and no
        // terminal face. Coalesce all equivalent permutations, no draw limit.
        var reach=new double[c+1,b+1];reach[0,0]=1;
        for(int i=0;i<=c;i++)for(int j=0;j<=b;j++){
            double perToken=reach[i,j]/(n+c+b-i-j);
            if(i<c)reach[i+1,j]+=perToken*(c-i);
            if(j<b)reach[i,j+1]+=perToken*(b-j);
            reach[i,j]=perToken;
        }
        var result=new Outcome[unique*(c+1)*(b+1)];var fixedFaces=new string[n];
        int at=0,w=0;
        for(int k=0;k<names.Length;k++){
            if(freq[k]==0)continue;
            string f=names[k];int mod=f=="Skull" ? -ghouls : deltas[k];
            for(int j=0;j<freq[k];j++)fixedFaces[w++]=f;
            for(int i=0;i<=c;i++)for(int j=0;j<=b;j++)
                result[at++]=new Outcome(f,reach[i,j]*freq[k],i,j,mod,skill,difficulty,
                    ghouls,badSign,shrivelling,tomes,overflow);
        }
        return new Dist(result,fixedFaces,c,b,added,overflow);
    }
}

// Fixed local state estimator. Input order is shared with Leaf30.json.
internal static class Leaf30
{
    internal static (double win,double defeat,double resign) Predict(int hp,int san,int gap,int left,bool parlor,bool evaded,bool tome,bool spell,bool mind,bool canResign,bool canEscape,int cash,int secrets)
    {
        double hpVal=System.Math.Clamp((double)hp,0d,8d)/8d;
        double sanVal=System.Math.Clamp((double)san,0d,12d)/12d;
        double gapVal=System.Math.Clamp((double)gap,0d,5d)/5d;
        double leftVal=System.Math.Clamp((double)left,0d,3d)/3d;
        double parlorVal=(parlor?1d:0d);
        double evadedVal=(evaded?1d:0d);
        double tomeVal=(tome?1d:0d);
        double spellVal=(spell?1d:0d);
        double mindVal=(mind?1d:0d);
        double canResignVal=(canResign?1d:0d);
        double canEscapeVal=(canEscape?1d:0d);
        double cashVal=System.Math.Clamp((double)cash,0d,6d)/6d;
        double secretsVal=System.Math.Clamp((double)secrets,0d,6d)/6d;
        double empty=(left<=0?1d:0d);
        double twoMoves=(left>=2?1d:0d);
        double full=(left>=3?1d:0d);
        double body=(hp>=3?1d:0d);
        double calm=(san>=3?1d:0d);
        double canTake=body*calm;
        double oneSecret=(secrets>=1?1d:0d);
        double doubleSecret=(secrets>=2?1d:0d);
        double fourSecrets=(secrets>=4?1d:0d);
        double z0=-0.69641555517853093d
            +(2.7503026312472212d)*hpVal
            +(-0.48459323944539628d)*sanVal
            +(-3.6396977502220542d)*gapVal
            +(0.35834595554063453d)*leftVal
            +(-0.60766904136923539d)*parlorVal
            +(0.69702622762234845d)*evadedVal
            +(1.4491737910106217d)*tomeVal
            +(0.22252958413197416d)*spellVal
            +(0.47275238657105151d)*mindVal
            +(2.2490053468841897d)*canResignVal
            +(-0.91611163705454179d)*canEscapeVal
            +(-0.19297973460554979d)*cashVal
            +(1.194252184208251d)*secretsVal
            +(0.77845100442785309d)*empty
            +(0.2782416321680708d)*twoMoves
            +(0.37581372218556452d)*full
            +(0.07340735787990596d)*body
            +(1.1519252154272814d)*calm
            +(0.49948696029330675d)*canTake
            +(-0.43020258527765282d)*oneSecret
            +(0.47675469643991752d)*doubleSecret
            +(1.7758436075473349d)*fourSecrets;
        double z1=2.9430338037970176d
            +(-1.4825231906607497d)*hpVal
            +(0.31921473916623566d)*sanVal
            +(-0.059694155446258487d)*gapVal
            +(-0.48943365601277822d)*leftVal
            +(-1.2583724932711715d)*parlorVal
            +(-1.5450027673631173d)*evadedVal
            +(0.22909230173283615d)*tomeVal
            +(0.20069320099176258d)*spellVal
            +(0.24267364934807339d)*mindVal
            +(-1.6437625783374517d)*canResignVal
            +(-0.99014825552156616d)*canEscapeVal
            +(0.60735676801287286d)*cashVal
            +(-0.19035384352166521d)*secretsVal
            +(-0.158024680799286d)*empty
            +(-0.31029255845335618d)*twoMoves
            +(-0.31851380551695674d)*full
            +(-0.011880980764558196d)*body
            +(-1.1501983656971364d)*calm
            +(-0.61945872970903759d)*canTake
            +(0.35508609835051153d)*oneSecret
            +(-0.81150363540730108d)*doubleSecret
            +(0.025263925888007764d)*fourSecrets;
        double z2=-2.246618248773939d
            +(-1.2677794405864617d)*hpVal
            +(0.16537850027916795d)*sanVal
            +(3.6993919056683069d)*gapVal
            +(0.13108770047215348d)*leftVal
            +(1.8660415346404038d)*parlorVal
            +(0.84797653974076892d)*evadedVal
            +(-1.6782660927434516d)*tomeVal
            +(-0.4232227851237359d)*spellVal
            +(-0.71542603591915177d)*mindVal
            +(-0.60524276854674208d)*canResignVal
            +(1.9062598925761109d)*canEscapeVal
            +(-0.41437703340733728d)*cashVal
            +(-1.0038983406865927d)*secretsVal
            +(-0.62042632362855865d)*empty
            +(0.032050926285291638d)*twoMoves
            +(-0.05729991666861025d)*full
            +(-0.061526377115346746d)*body
            +(-0.0017268497301384568d)*calm
            +(0.11997176941573139d)*canTake
            +(0.075116486927154599d)*oneSecret
            +(0.33474893896736646d)*doubleSecret
            +(-1.8011075334353455d)*fourSecrets;
        double max=System.Math.Max(z0,System.Math.Max(z1,z2));
        double a=System.Math.Exp(z0-max), b=System.Math.Exp(z1-max), c=System.Math.Exp(z2-max);
        double total=a+b+c;
        return (a/total,b/total,c/total);
    }
}

// Fixed local state estimator. Input order is shared with Early30.json.
internal static class Early30
{
    internal static (double win,double defeat,double resign) Predict(int hp,int san,int clues,int local,int left,bool attic,int cash,int secrets,bool tome,bool spell,bool blade,bool mind,int round)
    {
        double hpVal=System.Math.Clamp((double)hp,0d,8d)/8d;
        double sanVal=System.Math.Clamp((double)san,0d,12d)/12d;
        double cluesVal=System.Math.Clamp((double)clues,0d,3d)/3d;
        double localVal=System.Math.Clamp((double)local,0d,3d)/3d;
        double leftVal=System.Math.Clamp((double)left,0d,3d)/3d;
        double atticVal=(attic?1d:0d);
        double cashVal=System.Math.Clamp((double)cash,0d,6d)/6d;
        double secretsVal=System.Math.Clamp((double)secrets,0d,6d)/6d;
        double tomeVal=(tome?1d:0d);
        double spellVal=(spell?1d:0d);
        double bladeVal=(blade?1d:0d);
        double mindVal=(mind?1d:0d);
        double roundVal=System.Math.Clamp((double)round,0d,10d)/10d;
        double empty=(left<=0?1d:0d);
        double twoMoves=(left>=2?1d:0d);
        double full=(left>=3?1d:0d);
        double body=(hp>=3?1d:0d);
        double calm=(san>=3?1d:0d);
        double canTake=body*calm;
        double oneSecret=(secrets>=1?1d:0d);
        double doubleSecret=(secrets>=2?1d:0d);
        double fourSecrets=(secrets>=4?1d:0d);
        double oneClue=(clues>=1?1d:0d);
        double lastClue=(clues>=2?1d:0d);
        double canAdvance=(clues>=3?1d:0d);
        double cleared=(local<=0?1d:0d);
        double twoLocal=(local>=2?1d:0d);
        double oneCash=(cash>=1?1d:0d);
        double twoCash=(cash>=2?1d:0d);
        double threeCash=(cash>=3?1d:0d);
        double late=(round>=6?1d:0d);
        double veryLate=(round>=8?1d:0d);
        double payMind=mindVal*oneCash;
        double payBlade=bladeVal*twoCash;
        double bothTools=tomeVal*spellVal;
        double boostMagic=spellVal*oneSecret;
        double earlyClear=cleared*leftVal;
        double door=canAdvance*leftVal;
        double atticClear=atticVal*cleared;
        double lateLocal=late*localVal;
        double lastEmpty=lastClue*empty;
        double lastSecret=lastClue*doubleSecret;
        double prep=threeCash*leftVal;
        double lateWeak=late*canTake;
        double lastRoom=lastClue*cleared;
        double emptyIncome=empty*cashVal;
        double z0=-2.1459625742177897d
            +(0.46779352726156098d)*hpVal
            +(0.020119501892494954d)*sanVal
            +(0.0731228390927815d)*cluesVal
            +(0.012629663448723596d)*localVal
            +(0.055288184200177191d)*leftVal
            +(-0.089207810421234893d)*atticVal
            +(-0.24037509503287513d)*cashVal
            +(0.37634370598931932d)*secretsVal
            +(0.86790724264303032d)*tomeVal
            +(0.35264907342604107d)*spellVal
            +(0.1644901422135617d)*bladeVal
            +(-0.061250622105368989d)*mindVal
            +(0.0037741747981270999d)*roundVal
            +(-0.087413894874092374d)*empty
            +(0.017366442117842339d)*twoMoves
            +(-0.00067108986493869384d)*full
            +(0.065552506230262347d)*body
            +(0.23214815575864531d)*calm
            +(0.092468063856975619d)*canTake
            +(-0.094320053354805727d)*oneSecret
            +(-0.09286615955654505d)*doubleSecret
            +(0.62305500741501607d)*fourSecrets
            +(0.058909838667130031d)*oneClue
            +(0.043212076754255091d)*lastClue
            +(0.028036455199219133d)*canAdvance
            +(-0.021927226559551812d)*cleared
            +(-0.0039607597883085949d)*twoLocal
            +(0.15089444188388931d)*oneCash
            +(0.065225390843041478d)*twoCash
            +(-0.066969525562066354d)*threeCash
            +(0.044614657018643131d)*late
            +(-0.29434639759955356d)*veryLate
            +(-0.089719174160972928d)*payMind
            +(0.17088920931157286d)*payBlade
            +(-0.16292836623561818d)*bothTools
            +(0.28959421236561211d)*boostMagic
            +(0.0063069240056361784d)*earlyClear
            +(0.1093859689893068d)*door
            +(-0.10729824547879015d)*atticClear
            +(0.12723821405952648d)*lateLocal
            +(0.067606358463641353d)*lastEmpty
            +(0.18036474596914287d)*lastSecret
            +(0.092554873666034446d)*prep
            +(-0.3823980290949423d)*lateWeak
            +(-0.021927226559551812d)*lastRoom
            +(0.015227571010121741d)*emptyIncome;
        double z1=2.1994793854227548d
            +(-0.83662835266538838d)*hpVal
            +(-0.26998000560150376d)*sanVal
            +(-0.38338498744557159d)*cluesVal
            +(-0.12770788636920871d)*localVal
            +(-0.10370248584194462d)*leftVal
            +(0.030650814548085856d)*atticVal
            +(0.36326785831411623d)*cashVal
            +(-0.13003111312396651d)*secretsVal
            +(-0.4634161280246103d)*tomeVal
            +(-0.21459592625092336d)*spellVal
            +(0.0011911676145830226d)*bladeVal
            +(-0.16987446674541601d)*mindVal
            +(0.64839352754087998d)*roundVal
            +(0.044539229232375466d)*empty
            +(-0.086304894662999398d)*twoMoves
            +(-0.07190528514383436d)*full
            +(-0.20834522448578424d)*body
            +(-0.50473061883290293d)*calm
            +(-0.23526085156893839d)*canTake
            +(-0.096249008138363137d)*oneSecret
            +(-0.10993424747328313d)*doubleSecret
            +(-0.13053902730049954d)*fourSecrets
            +(-0.18251583641310729d)*oneClue
            +(-0.26470562891458121d)*lastClue
            +(-0.25886665763676042d)*canAdvance
            +(0.029196059381659249d)*cleared
            +(-0.08087593789363931d)*twoLocal
            +(-0.082838880792610148d)*oneCash
            +(-0.098774404678873703d)*twoCash
            +(-0.01402544003321549d)*threeCash
            +(0.25563398809409876d)*late
            +(0.48935733084797162d)*veryLate
            +(0.0010882196433802411d)*payMind
            +(-0.08303288627037464d)*payBlade
            +(0.33474714264402211d)*bothTools
            +(0.087162780792747863d)*boostMagic
            +(0.05087869435269822d)*earlyClear
            +(-0.0014202151018529743d)*door
            +(0.35408632209394231d)*atticClear
            +(-0.021509887303539112d)*lateLocal
            +(0.047799946935171513d)*lastEmpty
            +(0.0022560220047548553d)*lastSecret
            +(-0.028142507864976286d)*prep
            +(0.13404497721886502d)*lateWeak
            +(0.029196059381659249d)*lastRoom
            +(0.16846109872609155d)*emptyIncome;
        double z2=-0.053516812359603705d
            +(0.36883482540382717d)*hpVal
            +(0.249860503709008d)*sanVal
            +(0.31026214835279065d)*cluesVal
            +(0.11507822292048471d)*localVal
            +(0.048414301641767903d)*leftVal
            +(0.058556995873149248d)*atticVal
            +(-0.12289276328124044d)*cashVal
            +(-0.24631259286535132d)*secretsVal
            +(-0.4044911146184203d)*tomeVal
            +(-0.13805314717511794d)*spellVal
            +(-0.16568130982814602d)*bladeVal
            +(0.2311250888507842d)*mindVal
            +(-0.65216770233900789d)*roundVal
            +(0.042874665641716332d)*empty
            +(0.068938452545156903d)*twoMoves
            +(0.072576375008773467d)*full
            +(0.14279271825552015d)*body
            +(0.2725824630742576d)*calm
            +(0.14279278771196294d)*canTake
            +(0.19056906149316918d)*oneSecret
            +(0.20280040702983049d)*doubleSecret
            +(-0.49251598011451447d)*fourSecrets
            +(0.12360599774597783d)*oneClue
            +(0.2214935521603261d)*lastClue
            +(0.23083020243754002d)*canAdvance
            +(-0.0072688328221076452d)*cleared
            +(0.084836697681947848d)*twoLocal
            +(-0.068055561091279582d)*oneCash
            +(0.033549013835832579d)*twoCash
            +(0.080994965595281396d)*threeCash
            +(-0.30024864511274107d)*late
            +(-0.19501093324841706d)*veryLate
            +(0.088630954517593619d)*payMind
            +(-0.08785632304119681d)*payBlade
            +(-0.17181877640840393d)*bothTools
            +(-0.37675699315836098d)*boostMagic
            +(-0.057185618358334564d)*earlyClear
            +(-0.1079657538874539d)*door
            +(-0.24678807661515142d)*atticClear
            +(-0.10572832675598763d)*lateLocal
            +(-0.11540630539881264d)*lastEmpty
            +(-0.18262076797389767d)*lastSecret
            +(-0.06441236580105815d)*prep
            +(0.24835305187607831d)*lateWeak
            +(-0.0072688328221076452d)*lastRoom
            +(-0.18368866973621339d)*emptyIncome;
        double max=System.Math.Max(z0,System.Math.Max(z1,z2));
        double a=System.Math.Exp(z0-max), b=System.Math.Exp(z1-max), c=System.Math.Exp(z2-max);
        double total=a+b+c;
        return (a/total,b/total,c/total);
    }
}


// Bounded, public-information decision tree. No reference to Game, deck, seed,
// choice IDs outside this prompt, or the game's random number generator.
internal sealed class Search30
{
    public readonly struct Forecast {
        public readonly int Skill,Used,Secrets,Damage;
        public Forecast(int skill,int used,int secrets,int damage) {
            Skill=skill;Used=used;Secrets=secrets;Damage=damage;
        }
    }
    public readonly record struct Move(int Id,string Kind,int Tax,int Doom=0,bool ExhaustOnly=false);
    public sealed class Input {
        public string[] Faces,Cards;
        public int HandSize;
        public int[] Pool;
        public int[][] Icons;
        public int Hp,San,Left,Gap,Cash,Secrets,Ammo,Room,Intellect,Combat,Agility,Will,Ghouls,Tomes;
        public int Clues,Local,Round,Shroud,Attempts,Ally;
        public bool BadSign,Deny,Mind,DodgeMind,Free,Attic,Early,HasSpell,HasTome,Silenced;
        public int Surcharge,ResignCost=1;
        internal Strike32.Plan Chain32;
        public readonly List<Move> Moves=new List<Move>();
        public readonly Dictionary<int,Forecast> Forecasts=new Dictionary<int,Forecast>();
        public void Add(int id,string kind,int tax=0,int doom=0,bool exhaust=false){
            if(id>=0&&!Moves.Any(a=>a.Id==id))Moves.Add(new Move(id,kind,tax,doom,exhaust));
        }
    }
    // Mask refers to the current hand only; books are attached to separate
    // menu entries. No hypothetical draw is made usable in a subsequent roll.
    private record struct State(int H,int S,int Left,int Need,int Cash,int Sec,int Ammo,
        int Mask,int Books,int Room,int Clues,int Local,int Curses,int Bless,
        bool Free,bool Tax,bool Evaded,bool Parlor,int Depth,bool Drew=false,bool Bad=false,bool CurseSkill=false);
    private readonly record struct End(double Win,double Loss,double Resign) {
        public double V=>Win+.40*Resign;
    }
    private sealed class Branch {
        public Move Move;
        public State Paid;
        public Bag30.Dist Bag;
        public int Power,Damage,Used,Spent;
        public bool IsTest=>Bag!=null;
    }
    private readonly Input c;
    private readonly State root;
    private readonly int curse0,bless0;
    private readonly string[] plain;
    private readonly Dictionary<(int,int,int,bool,int,bool),Bag30.Dist> dists=new();
    private readonly Dictionary<State,End> leaves=new();
    private readonly Dictionary<State,Branch> follow=new();
    private readonly Dictionary<int,Branch> roots=new();
    private readonly bool audit;
    private readonly Action<string> log;
    private readonly long start=System.Diagnostics.Stopwatch.GetTimestamp();
    private int evaluations;
    private long tokenSamples,cardSamples;
    private readonly (int Slot,double Weight)[] cardOutcomes;
    private static string F(double v)=>v.ToString("G10",CultureInfo.InvariantCulture);
    private static int B(bool v)=>v?1:0;
    public Search30(Input input,Action<string> logger,bool reference=false){
        c=input;log=logger;audit=reference;
        // Public counts, canonical order only. No draw-order information is used.
        plain=c.Faces.Where(t=>t!="CurseToken"&&t!="BlessToken").OrderBy(t=>t,StringComparer.Ordinal).ToArray();
        curse0=c.Faces.Count(t=>t=="CurseToken");bless0=c.Faces.Count(t=>t=="BlessToken");
        int books=0;
        foreach(var m in c.Moves)if(m.Kind=="tome"&&m.Id<30)books|=1<<m.Id;
        root=new State(c.Hp,c.San,c.Left,c.Gap,c.Cash,c.Secrets,c.Ammo,
            (1<<c.HandSize)-1,books,c.Room,c.Clues,c.Local,curse0,bless0,c.Free,true,false,false,0);
        cardOutcomes=c.Pool.GroupBy(i=>i).Select(g=>(g.Key,g.Count()/(double)c.Pool.Length)).ToArray();
    }
    private Bag30.Dist Dist(State s,int power,bool spell,int extra){
        var key=(s.Curses,s.Bless,power,spell,extra,s.Bad);
        if(!dists.TryGetValue(key,out var d)){
            var bag=plain.Concat(Enumerable.Repeat("CurseToken",s.Curses))
                         .Concat(Enumerable.Repeat("BlessToken",s.Bless)).ToArray();
            d=Bag30.Eval(bag,power,c.Early?c.Shroud:4,c.Ghouls,c.BadSign||s.Bad,spell,c.Tomes,extra);
            dists.Add(key,d);
        }
        return d;
    }
    private int Position(int mask,string id){
        for(int k=0;k<c.Cards.Length;k++)if((mask&(1<<k))!=0&&c.Cards[k]==id)return k;
        return -1;
    }
    private bool Held(State s,string id)=>Position(s.Mask,id)>=0;
    private bool Absorbs(State s)=>s.H>2&&s.S>2;
    private bool CanDeny(State s)=>!c.Silenced&&Held(s,"05032");
    private bool CanBook(State s)=>s.Books!=0&&c.Moves.Any(m=>m.Kind=="tome"&&(s.Books&(1<<m.Id))!=0&&
        s.Left+B(s.Free)>=B(!m.ExhaustOnly)+(s.Tax?m.Tax:0));
    private bool Tank(State s)=>Absorbs(s)||CanDeny(s)&&(s.H>2||s.S>2);
    private bool Safe(State s)=>s.Left>=1+c.ResignCost+(s.Tax?c.Surcharge:0)&&
        c.Moves.Any(m=>m.Kind=="parlor")&&(s.Evaded||Tank(s));
    private State Harm(State s,int damage,int horror,bool cancel){
        if(cancel&&CanDeny(s)&&(s.H<=damage||s.S<=horror)){
            s.Mask&=~(1<<Position(s.Mask,"05032"));
            if(s.H<=damage)damage=0;else horror=0;
        }
        s.H-=damage;s.S-=horror;return s;
    }
    private bool Terminal(State s,out End e){
        e=default;
        if(s.H<=0||s.S<=0){e=new End(0,1,0);return true;}
        if(c.Early)return false;
        if(s.Need<=0){e=new End(1,0,0);return true;}
        if(s.Parlor&&s.Left>=c.ResignCost){e=new End(0,0,1);return true;}
        if(!s.Evaded&&s.Left<=0&&!CanBook(s)&&!Tank(s)){
            e=new End(0,1,0);return true;
        }
        return false;
    }
    private End Leaf(State s){
        if(Terminal(s,out var e))return e;
        if(leaves.TryGetValue(s,out e))return e;
        var pred=c.Early?
            Early30.Predict(s.H,s.S,s.Clues,s.Local,s.Left,c.Attic,s.Cash,s.Sec,
                c.HasTome,c.HasSpell,Held(s,"06201"),Held(s,"01036"),c.Round):
            Leaf30.Predict(s.H,s.S,s.Need,s.Left,s.Parlor,s.Evaded,s.Books!=0,
                s.Ammo>0,c.Mind,s.Parlor&&s.Left>=c.ResignCost,Safe(s)&&(s.Evaded||Absorbs(s)),s.Cash,s.Sec);
        e=new End(pred.Item1,pred.Item2,pred.Item3);
        leaves.Add(s,e);return e;
    }
    // Spend a real card once. Do not consume a second identical limited skill
    // on one test, or silently spend a saved defensive event.
    private void Commit(ref State s,int column,ref int power,int target,bool keepDeny,bool allowPromise){
        int used=0;
        while(power<target){
            int best=-1,rank=-1;
            for(int k=0;k<c.Cards.Length;k++){
                if((s.Mask&(1<<k))==0)continue;
                string code=c.Cards[k];
                if(code=="05032"&&keepDeny||code=="07032"&&!allowPromise)continue;
                if((code is "01090" or "01093")&&Position(used,code)>=0)continue;
                int points=code=="07032"?4:c.Icons[k][column];
                if(points<=0)continue;
                int value=10*points-B(code is "06201" or "05032" or "07159")
                    -B(code=="05032"&&CanDeny(s)&&Safety31.Save(s.H,s.S,s.Left));
                if(value>rank){rank=value;best=k;}
            }
            if(best<0)break;
            used|=1<<best;s.Mask&=~(1<<best);
            power+=c.Cards[best]=="07032"?4:c.Icons[best][column];
        }
    }
    private Branch Prepare(State s,Move move){
        string m=move.Kind;bool first=s.Depth==0;
        bool tome=m=="tome",spell=m=="spell",fight=m=="fight",blade=m=="blade";
        if(tome&&(s.Books&(1<<move.Id))==0||spell&&s.Ammo<=0||
           blade&&(s.Cash<2||!Held(s,"06201")||c.Silenced)||m=="evade"&&s.Evaded)return null;
        int rawCost=B(!tome||!move.ExhaustOnly)+(s.Tax?move.Tax:0);
        int cost=rawCost-B(tome&&s.Free&&rawCost>0);
        if(cost>s.Left||s.Parlor)return null;
        if(m=="investigate"&&(s.Local<=0||s.Clues>=3))return null;
        var t=s;t.Left-=cost;t.Depth++;
        // Frozen in Fear taxes only the first Move/Fight/Evade, not a resource.
        if(!c.Early)t.Tax=false;
        if(m=="parlor"){
            if(!s.Evaded)t=Harm(t,2,2,true);
            t.Parlor=true;
            return new Branch{Move=move,Paid=t};
        }
        if(m=="cash"){t.Cash++;return new Branch{Move=move,Paid=t};}
        int power=0,damage=0,col=0;
        if(tome){
            int more=B(move.Doom<3&&(s.Room>=3||s.Need==2+move.Doom+c.Ally||
                Safety31.Ink(move.Doom,s.Room,s.Need,c.Ally,c.Intellect-B(s.CurseSkill),c.Faces,c.Ghouls,c.BadSign||s.Bad)));
            power=c.Intellect+move.Doom+more;damage=move.Doom+more+1+c.Ally;
            t.Room-=more;t.Books&=~(1<<move.Id);if(rawCost>0)t.Free=false;
        }else if(blade){
            t.Cash-=2;t.Mask&=~(1<<Position(s.Mask,"06201"));
            power=c.Combat+c.Will;damage=2+c.Ally;col=c.Mind?0:2;
        }else if(spell){
            t.Ammo--;power=c.Will;damage=2+c.Ally;col=1;
        }else if(fight){
            power=c.Combat;damage=1+c.Ally;col=c.Mind?0:2;
        }else if(m=="evade"){power=c.Agility;col=c.DodgeMind?0:3;}
        else if(m=="investigate"){power=c.Intellect;col=0;}
        else return null;
        if(s.CurseSkill)power-=blade?2:1;
        bool guard=CanDeny(t)&&((s.H<=2)!=(s.S<=2));
        if(first&&c.Forecasts.TryGetValue(move.Id,out var fc)){
            int wild=Position(s.Mask,"07032");
            if(wild>=0&&(tome||fight&&c.Mind&&c.Chain32==null)&&power<6&&fc.Secrets==0&&s.Curses<10){
                power+=4;t.Mask&=~(1<<wild);
            }else{
                power=fc.Skill;t.Mask&=~fc.Used;t.Sec-=fc.Secrets;damage=fc.Damage;
                if(spell&&s.Need<=damage&&(s.H<=2||s.S<=2||t.Left==0))
                    while(power<6&&t.Sec>0){power+=2;t.Sec--;}
            }
            if(t.Sec<0||fc.Secrets<0)return null;
        }else if(fight&&c.Chain32!=null&&!s.CurseSkill&&!s.Evaded&&t.Left+1>=s.Need){
            var more32=new Strike32(plain.Concat(Enumerable.Repeat("CurseToken",s.Curses)).ToArray(),
                c.BadSign||s.Bad,c.Cards.Take(c.HandSize).ToArray(),c.Combat,c.Moves.Any(a=>a.Kind=="parlor"),c.Mind);
            var p32=more32.Best(s.H,s.S,s.Need,t.Left+1,s.Sec,power,s.Mask);
            if(p32==null)return null;
            power=p32.Power;t.Mask&=~p32.Mask;t.Sec-=p32.Secrets;
        }else if(c.Early){
            // No free boost inferred merely from holding a book. Only assume
            // a visible investigation commit if the current test needs it.
            int margin=power-c.Shroud;
            int useful=Math.Min(s.Local,3-s.Clues);
            string id=margin<2&&Held(t,"07032")?"07032":
                (useful>=2||margin==1&&!Held(t,"01090"))&&Held(t,"01039")?"01039":
                margin>=-1&&margin<=1&&Held(t,"01090")?"01090":"";
            int pos=Position(t.Mask,id);
            if(pos>=0){t.Mask&=~(1<<pos);power+=id=="07032"?4:c.Icons[pos][0];}
            else if(margin<0)Commit(ref t,0,ref power,c.Shroud+1,true,false);
        }else{
            bool ordinary=fight&&c.Mind&&s.Need>damage;
            if(!tome&&!ordinary&&power<5&&t.Sec>0&&(!fight||t.Left==0||s.Need>1)){
                while(t.Sec>0&&power<6){power+=2;t.Sec--;}
            }
            if(!tome||power<6)Commit(ref t,col,ref power,6,guard,!tome&&power<=3);
        }
        int mask=s.Mask&~t.Mask;
        int curses=0;
        for(int k=0;k<c.Cards.Length;k++)if((mask&(1<<k))!=0&&c.Cards[k]=="07032")curses++;
        var d=Dist(s,power,spell,curses);
        if(!d.Valid)return null;
        return new Branch{Move=move,Paid=t,Bag=d,Power=power,Damage=damage,Used=mask,Spent=s.Sec-t.Sec};
    }
    private State Resolve(Branch b,Bag30.Outcome outcome){
        var t=b.Paid;
        if(!b.IsTest)return t;
        t.Curses+=b.Bag.AddedCurse-outcome.Curse;t.Bless-=outcome.Bless;
        if(outcome.Damage>0){
            int cover32=Position(t.Mask,"05032");
            bool spare32=b.Move.Kind=="evade"&&t.Left>=1+c.ResignCost&&t.H==3&&t.S<=2&&
                CanDeny(t)&&cover32>=0&&Position(t.Mask&~(1<<cover32),"05032")>=0;
            if(spare32)t.Mask&=~(1<<cover32);
            else t=Harm(t,outcome.Damage,0,true);
        }
        if(outcome.BeforeHorror>0)t=Harm(t,0,outcome.BeforeHorror,false);
        if(t.H<=0||t.S<=0)return t;
        if(outcome.Pass){
            if(b.Move.Kind=="evade")t.Evaded=true;
            else if(c.Early){
                int gain=Math.Min(t.Local,1+B(Position(b.Used,"01039")>=0));
                t.Clues+=gain;t.Local-=gain;
            }else t.Need-=b.Damage;
        }else if(b.Damage>0&&!t.Evaded)t=Harm(t,2,2,true);
        if(t.H>0&&t.S>0)t=Harm(t,0,outcome.AfterHorror,false);
        return t;
    }
    // A continuation is selected using the expected result at that new public
    // state. No sampled future symbol can influence the choice of the action.
    private Branch Next(State s){
        if(follow.TryGetValue(s,out var known))return known;
        if(s.Parlor||s.Depth>=3||s.Left==0&&!CanBook(s)||c.Early&&(s.Local==0||s.Clues>=3))return null;
        double best=-1,finishValue=-1;Branch pick=null,finish=null;
        foreach(var m in c.Moves){
            var b=Prepare(s,m);if(b==null)continue;
            double u=0,kills=0,fatal=0;
            if(!b.IsTest)u=Leaf(b.Paid).V;
            else foreach(var o in b.Bag.Outcomes){
                var after=Resolve(b,o);
                u+=o.P*Leaf(after).V;
                if(!c.Early&&after.H>0&&after.S>0&&after.Need<=0)kills+=o.P;
                if(after.H<=0||after.S<=0)fatal+=o.P;
            }
            // In the real client a ready, accurate, non-fatal lethal strike
            // takes precedence over a fresh dodge. Do not let a high learned
            // cutoff on an exhausted enemy replace this executable finisher.
            if(!c.Early&&b.Damage>=s.Need&&kills>=.50&&fatal<=.08&&
                (s.Evaded||Tank(s))&&kills+.05*u>finishValue){
                finishValue=kills+.05*u;finish=b;
            }
            if(u>best+1e-9){best=u;pick=b;}
        }
        if(finish!=null)pick=finish;
        follow.Add(s,pick);return pick;
    }


    // Counter-based random numbers. Disjoint domains for pilot, decision and
    // independent diagnostics. No Random.Shared, game state, UUID or seed.
    private ulong publicKey;
    private static ulong Mix(ulong x){
        unchecked {
            x+=0x9e3779b97f4a7c15UL;
            x=(x^(x>>30))*0xbf58476d1ce4e5b9UL;
            x=(x^(x>>27))*0x94d049bb133111ebUL;
            return x^(x>>31);
        }
    }
    private ulong Stream(){
        ulong key=0x2247922a24bc019fUL;
        void Add(int v)=>key=Mix(key^unchecked((uint)v));
        foreach(int v in new[]{c.Hp,c.San,c.Left,c.Gap,c.Cash,c.Secrets,c.Ammo,c.Room,c.Intellect,
            c.Combat,c.Agility,c.Will,c.Ghouls,c.Tomes,c.Clues,c.Local,c.Round,c.Shroud,c.Attempts,c.Ally,
            B(c.BadSign),B(c.Deny),B(c.Mind),B(c.Free),B(c.Attic),B(c.Early),c.Surcharge,c.ResignCost,curse0,bless0})Add(v);
        foreach(string str in plain.Concat(c.Cards.OrderBy(a=>a,StringComparer.Ordinal))){
            foreach(char ch in str)Add(ch);Add(-1);
        }
        return key;
    }
    private double U(int domain,int i,int step){
        ulong x=publicKey^((ulong)domain<<48)^((ulong)(uint)i<<8)^(uint)step;
        return (Mix(x)>>11)*(1.0/9007199254740992.0);
    }
    // One newly drawn card can be credited within the turn. It comes from
    // the public multiset, with no use of the actual order. For multi-draw
    // effects the marginal of the first card is exact and later cards are
    // ignored. Never add a currently unavailable ability to the root menu.
    private bool DrawPossible(Branch b,Bag30.Outcome o,State s)=>
        o.Pass&&!s.Drew&&s.Depth<3&&c.Pool.Length>0&&(o.Draw>0||Position(b.Used,"01090")>=0)&&
        (s.Left>0||CanBook(s))&&s.H>0&&s.S>0&&(c.Early?s.Clues<3&&s.Local>0:s.Need>0);
    private State DrawCard(State s,int slot){
        s.Drew=true;
        if(c.Cards[slot]=="01098")s.CurseSkill=true;
        else if(c.Cards[slot]=="01009")s.Bad=true;
        else s.Mask|=1<<slot;
        return s;
    }
    private End Path(Branch b,int domain,int trial){
        int test=0;evaluations++;
        while(true){
            State s=b.Paid;
            if(b.IsTest){
                tokenSamples++;
                var o=b.Bag.Sample(U(domain,trial,test++));
                s=Resolve(b,o);
                if(DrawPossible(b,o,s)){
                    cardSamples++;
                    s=DrawCard(s,c.Pool[(int)(U(domain,trial,16)*c.Pool.Length)]);
                }
            }
            if(Terminal(s,out End value))return value;
            b=Next(s);if(b==null)return Leaf(s);
        }
    }
    // Same capped policy, integrated exactly over the public bag. Used only
    // for checking the independent simulation, never fed into the live gate.
    private readonly Dictionary<State,End> referenceCache=new();
    private End Tree(State s){
        if(Terminal(s,out var e))return e;
        if(referenceCache.TryGetValue(s,out e))return e;
        var b=Next(s);e=b==null?Leaf(s):Tree(b);referenceCache.Add(s,e);return e;
    }
    private End Tree(Branch b){
        if(!b.IsTest)return Tree(b.Paid);
        double w=0,d=0,r=0;
        foreach(var o in b.Bag.Outcomes)if(o.P>0){
            var s=Resolve(b,o);
            if(DrawPossible(b,o,s)){
                foreach(var card in cardOutcomes){
                    var e=Tree(DrawCard(s,card.Slot));double q=card.Weight*o.P;
                    w+=q*e.Win;d+=q*e.Loss;r+=q*e.Resign;
                }
            }else{
                var e=Tree(s);w+=o.P*e.Win;d+=o.P*e.Loss;r+=o.P*e.Resign;
            }
        }
        return new End(w,d,r);
    }
    public sealed class Entry {
        public int Id,Skill,Damage,Used,Secrets,Cost;
        public string Kind;
        public double W,D,R,SE,Pass,Kill,Dead,Exit;
        public double Score=>W+.40*R;
        public double[] Draws,Defeats;
        public double Paired(Entry other,bool risk=false){
            double sum=0,sq=0;
            int n=Draws.Length;
            for(int i=0;i<n;i++){
                double v=risk?Defeats[i]-other.Defeats[i]:Draws[i]-other.Draws[i];sum+=v;sq+=v*v;
            }
            return Math.Sqrt(Math.Max(0,sq-sum*sum/n)/(n*(n-1.0)));
        }
        public string Values()=>F(W)+"~"+F(D)+"~"+F(R)+"~"+F(SE);
        public string Label()=>Id+"~"+Kind+"~"+Skill+"~"+Damage+"~"+Used+"~"+Secrets+"~"+Cost+"~"+F(Pass)+"~"+Values();
    }
    private Entry Run(Branch b,int domain,int count){
        var e=new Entry{Id=b.Move.Id,Kind=b.Move.Kind,Skill=b.Power,Damage=b.Damage,Used=b.Used,Secrets=b.Spent,
            Cost=root.Left-b.Paid.Left,Pass=b.IsTest?b.Bag.Pass:1,Draws=new double[count],Defeats=new double[count]};
        double sq=0;
        for(int t=0;t<count;t++){
            var v=Path(b,domain,t);
            e.W+=v.Win;e.D+=v.Loss;e.R+=v.Resign;
            if(v.Win==1)e.Kill++;
            if(v.Loss==1)e.Dead++;
            if(v.Resign==1)e.Exit++;
            e.Draws[t]=v.V;e.Defeats[t]=v.Loss;sq+=v.V*v.V;
        }
        e.W/=count;e.D/=count;e.R/=count;e.Kill/=count;e.Dead/=count;e.Exit/=count;
        e.SE=Math.Sqrt(Math.Max(0,sq/count-e.Score*e.Score)/(count-1));
        return e;
    }
    public readonly Dictionary<int,Entry> Scores=new();
    public bool ExitAvailable=>Safe(root);
    public int Best=-1;
    public bool Score(string seq,int original,int rule){
        publicKey=Stream();
        foreach(var m in c.Moves){
            var branch=Prepare(root,m);if(branch!=null)roots.Add(m.Id,branch);
        }
        if(roots.Count<2||!roots.ContainsKey(original)||!roots.ContainsKey(rule)){
            log($"COMPANION_MCSKIP30 seq={seq} count={roots.Count} orig={original} rule={rule} bag={c.Faces.Length}");
            return false;
        }
        int pilot=c.Early?32:48;
        var quick=roots.Values.Select(t=>Run(t,1,pilot)).OrderByDescending(a=>a.Score).ToArray();
        double diff=quick[0].Score-quick[1].Score;
        bool close=diff<.08+quick[0].Paired(quick[1]);
        bool critical=!c.Early&&(c.Hp<=2||c.San<=2||c.Gap<=2||c.Attempts>0);
        int n=c.Early?(close?256:96):(critical&&close?768:critical||close?384:128);
        foreach(var item in roots)Scores.Add(item.Key,Run(item.Value,2,n));
        var top=Scores.Values.OrderByDescending(e=>e.Score).ThenBy(e=>e.Id==original?0:1).First();
        Best=top.Id;
        var details=Scores.Values.Select(e=>e.Label()+"~"+F(e.Paired(Scores[original]))+"~"+F(e.Paired(top)));
        double micros=1e6*(System.Diagnostics.Stopwatch.GetTimestamp()-start)/System.Diagnostics.Stopwatch.Frequency;
        log($"COMPANION_MC30 seq={seq} kind={(c.Early?"early":"boss")} hp={c.Hp} san={c.San} left={c.Left} gap={c.Gap} ev={c.Attempts} sec={c.Secrets} cash={c.Cash} dc={(c.Early?c.Shroud:4)} ghosts={c.Ghouls} curse={curse0} bad={B(c.BadSign)} blade={B(Held(root,"06201"))} mind={B(c.Mind)} ally={c.Ally} book={B(c.Free&&root.Books!=0)} safe={B(Safe(root))} n={n} pilot={pilot} paths={evaluations} draws={tokenSamples} micros={F(micros)} orig={original} rule={rule} best={Best} routes={string.Join("/",details)}");
        log($"COMPANION_DRAWS30 seq={seq} pool={c.Pool.Length} seen={c.HandSize} cards={cardSamples} branches={cardOutcomes.Length}");
        log($"COMPANION_DEPTH30 seq={seq} routes={string.Join("/",Scores.Values.Select(z=>z.Id+"~"+F(z.Kill)+"~"+F(z.Dead)+"~"+F(z.Exit)))}");
        if(audit){
            var begin=System.Diagnostics.Stopwatch.GetTimestamp();
            int livePaths=evaluations;long liveDraws=tokenSamples;
            const int v=4096;
            var independent=roots.Values.Select(b=>Run(b,3,v)).ToDictionary(e=>e.Id);
            var detail=new List<string>();
            foreach(var item in roots){
                var e=independent[item.Key];var r=Tree(item.Value);
                detail.Add(e.Id+"~"+e.Values()+"~"+F(e.Paired(independent[original]))+"~"+F(e.Paired(independent[Best]))+"~"+F(r.Win)+"~"+F(r.Loss)+"~"+F(r.Resign));
            }
            double us=1e6*(System.Diagnostics.Stopwatch.GetTimestamp()-begin)/System.Diagnostics.Stopwatch.Frequency;
            log($"COMPANION_MCEVAL30 seq={seq} n={v} paths={evaluations-livePaths} draws={tokenSamples-liveDraws} micros={F(us)} routes={string.Join("/",detail)}");
        }
        return true;
    }
}

// Generated by 行动校准30.py, for the signed difference between two legal actions.
// Generated by 训练32.py. Use differences between legal actions in one state.
internal static class Fit32 {
    private static readonly double[] boss=new double[]{0.25398504078056683d,-0.37000089079568443d,0d,0d,0d,0d,0d,0d,0d,0d,0d,0d,0d,0d,0d,0d,0d,0d,0d,0d,0d,0d};
    private static readonly double[] early=new double[]{-0.00010584016661821676d,3.9338477935370183e-05d,0d,0d,0d,0d,0d,0d,0d};
    private static int B(bool yes)=>yes?1:0;
    internal static double Value(Search30.Input c,Search30.Entry e,bool safe){
        double h=B(e.Damage>0),q=B(e.Kind=="investigate"),p=e.Pass;
        int f=B(safe),ev=B(e.Kind=="evade"),r=c.Gap-e.Damage,retry=B(c.Attempts>0);
        var x=c.Early?new double[]{
            e.W,e.D,q,q*(p-.6),q*B(c.Cash==0),q*B(c.Left==1),q*B(c.Cash>=2),
            q*B(c.Secrets==1),q*B(e.Used!=0)
        }:new double[]{
            e.W,e.D,h*p,h*p*B(r<=0),h*B(e.Cost==0),B(e.Kind=="parlor"),ev*p,ev*(1-p),
            f*e.W,f*e.D,f*h*B(r>0),h*B(r>0)*B(e.Cost>=c.Left),
            h*(1-p)*B(System.Math.Min(c.Hp,c.San)<=2),h*retry,ev*retry,h*p*B(r==1),
            h*B(e.Secrets>0&&e.Secrets==c.Secrets),h*B(e.Used!=0),h*B(c.Ally>0),
            B(e.Kind=="blade"),B(e.Kind=="spell"),B(e.Kind=="fight")
        };
        var b=c.Early?early:boss;
        double y=0;
        for(int i=0;i<b.Length;i++)y+=x[i]*b[i];
        return y;
    }
}


// Generated by 训练33.py. Relative utility within one public decision.
// The caller retains the legal menu, vetoes and model-enable switch.
internal static class Fit33 {
    internal static double Value(Search30.Input c,Search30.Entry e,bool safe,bool verifiedPair=false){
        if(c.Early)return -0.00010584016661821676d*e.W + 3.9338477935370183e-05d*e.D;
        bool attack=e.Damage>0, lethal=attack&&e.Damage>=c.Gap, door=e.Kind=="parlor";
        int left=c.Left-e.Cost;
        bool tight=!verifiedPair&&safe&&!door&&left<2&&e.Cost>0;
        double v=0.25492622169886514d*e.W + -0.39975145822482672d*e.D;
        if(tight&&!lethal)v-=0.15275422612442108d;
        if(tight&&lethal)v+=0.25d*e.Pass;
        if(safe&&attack&&e.Cost==0)v+=0d*e.Pass;
        if(safe&&door&&left>=2&&c.Gap<=2&&c.Ally==0)v+=0d;
        if(lethal)v+=0d*e.Pass;
        if(safe&&e.Kind=="evade")v-=0d*(1-e.Pass);
        if(attack&&System.Math.Min(c.Hp,c.San)<=2)v-=0d*(1-e.Pass);
        if(attack&&!lethal&&e.Secrets>0&&e.Secrets==c.Secrets)v-=0d;
        return v;
    }
}

internal static class Decision30 {
    internal readonly record struct Pick(int Rule,int Choice,string Reason,bool Eligible);
    private static int B(bool b)=>b?1:0;
    private static string F(double x)=>x.ToString("G9",CultureInfo.InvariantCulture);
    public static Pick Decide(string seq,Search30.Input c,Search30 tree,int originalRule,int previous,
        bool locked,bool chain,bool online,Action<string> trace,bool prior33=false){
        var moves=tree.Scores;
        var initial=moves[originalRule];
        bool safe=tree.ExitAvailable;
        var door=moves.Values.FirstOrDefault(x=>x.Kind=="parlor"&&x.Exit==1);
        var dodge=moves.Values.FirstOrDefault(x=>x.Kind=="evade");
        bool attack(Search30.Entry a)=>a.Damage>0;
        bool lethal(Search30.Entry a)=>attack(a)&&a.Damage>=c.Gap;
        bool fresh(Search30.Entry a)=>a.Kind=="tome"&&a.Cost==0;
        bool better(Search30.Entry a,Search30.Entry b,double margin)=>
            a.Score-b.Score>margin+2.5*a.Paired(b);
        bool strong(Search30.Entry a)=>lethal(a)&&a.Pass>=.55;
        var current=initial;string reason="preserve";
        var paired=moves.Values.ToDictionary(e=>e.Id,e=>prior33?Fit32.Value(c,e,safe):Fit33.Value(c,e,safe));
        double Diff(Search30.Entry x,Search30.Entry y)=>paired[x.Id]-paired[y.Id];
        var proposed=moves[previous];
        bool permit=false;
        bool critical=c.Hp<=2||c.San<=2;
        bool direct=c.Left>=2&&c.Gap<=3;
        var cash=moves.Values.FirstOrDefault(a=>a.Kind=="cash");
        var clue=moves.Values.FirstOrDefault(a=>a.Kind=="investigate");
        bool has(string code)=>c.Cards.Take(c.HandSize).Contains(code);
        bool reserve=c.Cash==0&&has("01036")&&!c.Silenced;
        // All choices in this section are deterministic functions of the
        // public state, rule and independent search. No fitted pair scores.
        if(locked||chain)reason=locked?"locked":"chain";
        else if(c.Early){
            if(current==cash&&clue!=null&&c.Left==1&&!reserve&&c.Cash>=1&&
              clue.Pass>=.80&&clue.D<=cash.D&&better(clue,cash,.035)){
                current=clue;reason="clueNow";
            }else if(current==clue&&cash!=null&&reserve&&c.Left==1&&clue.Pass<.30&&
              better(cash,clue,.025)){
                current=cash;reason="fundResponse";
            }
        }else{
            // Make a finish only if the real menu offers it. End-of-horizon
            // values are insufficient: a direct simulated kill must be common.
            var finish=moves.Values.Where(a=>strong(a)&&a.Kill>=.55&&a.D<=current.D+.025&&
                better(a,current,.08)).OrderByDescending(a=>a.Score).FirstOrDefault();
            if(finish!=null&&!strong(current)&&!safe&&current!=door){
                current=finish;reason="immediate";
            }else if(!safe&&current==dodge&&c.Attempts>0&&dodge.Pass<.20){
                var swap=moves.Values.Where(a=>attack(a)&&a.Pass>=.35&&a.D<=dodge.D&&
                    a.Kill>=.20&&better(a,dodge,.055)).OrderByDescending(a=>a.Score).FirstOrDefault();
                if(swap!=null){current=swap;reason="retryAttack";}
            }else if(safe&&door!=null&&attack(current)&&!lethal(current)&&!fresh(current)&&
                 current.D>.48&&current.Kill<.12&&better(door,current,.10)){
                current=door;reason="preserveExit";
            }
        }
        if(!c.Early&&!safe&&!chain&&c.Left==1&&dodge!=null&&dodge.Pass<=0&&
            current.Kind=="fight"&&current.Cost==c.Left&&!lethal(current)&&
            (c.Hp<=2||c.San<=2)&&!c.Deny&&!moves.Values.Any(fresh)){
            var terminal32=moves.Values.Where(x=>lethal(x)&&x.Cost<=c.Left&&x.Pass>0&&
                x.Kill>0&&x.Kill>current.Kill&&x.D<=current.D).OrderByDescending(x=>x.Kill).FirstOrDefault();
            if(terminal32!=null){
                trace($"COMPANION_LAST32 seq={seq} old={current.Id} move={terminal32.Id} kill={F(terminal32.Kill)} oldDmg={current.Damage} gap={c.Gap}");
                current=terminal32;reason="out32";
            }
        }
        int common=current.Id;
        // The original network proposal is considered again in the new state.
        // Do not swap to a promising line on the basis of an optimistic cutoff
        // alone. The empirically fitted residual can veto an unsupported switch.
        var result=current;
        if(!locked&&!chain){
            if(previous!=originalRule&&common==originalRule){
                permit=true;
                bool veto=false;
                if(c.Early){
                    // The early leaf has weak action discrimination. A zero-cash
                    // ally/spell response is worth preserving under a close call.
                    veto=initial==cash&&proposed==clue&&reserve&&c.Left==1&&
                         clue.Pass<.75&&!better(clue,cash,.035);
                }else{
                    veto=proposed.Kind!="parlor"&&!strong(proposed)&&Diff(proposed,current)<-.005&&
                        !better(proposed,current,.04)&&proposed.D>=current.D-.05;
                    if(safe&&proposed.Kind!="parlor"&&current==door&&proposed.D>.20)veto=true;
                    // A nonlethal first hit can leave the investigator exposed
                    // on the follow-up. Use paired rollout variability as a
                    // conservative margin, not as a calibrated confidence bound.
                    if(safe&&current==dodge&&attack(proposed)&&!lethal(proposed)&&proposed.D>.25&&
                       Diff(proposed,current)<proposed.Paired(current)){
                        veto=true;
                        trace($"COMPANION_COVER31 seq={seq} keep={current.Id} reject={proposed.Id} gap={c.Gap} hit={proposed.Damage} d={F(proposed.D)} diff={F(Diff(proposed,current))} se={F(proposed.Paired(current))}");
                    }
                }
                if(veto)reason="veto";
                else {result=proposed;reason="legacyNet";}
            }
            if(!c.Early){
                // Mind over Matter changes both the attribute and eligible icons.
                // A first Razor is useful when it still leaves a real action and
                // paired risk is clearly smaller than the attack already chosen.
                // This is never allowed to replace a door or a protected plan.
                var razor=moves.Values.FirstOrDefault(a=>a.Kind=="blade");
                if(razor!=null&&current.Kind=="fight"&&result==current&&c.Mind&&direct&&
                   !critical&&!lethal(current)&&razor.Cost<c.Left&&razor.Damage>current.Damage&&
                   razor.Pass>=.90&&razor.Kill>=.5&&razor.D+2.5*razor.Paired(current,true)<current.D&&
                   better(razor,current,.06)){
                    permit=true;
                    if(Diff(razor,current)>.035){result=razor;reason="razor";}
                }
                // Reserve a complete move + resignation AFTER the attempt,
                // even on a cultist failure or tablet damage. This test is
                // intentionally stricter than the current Safe predicate.
                bool backup=dodge!=null&&door!=null&&safe&&c.Left-dodge.Cost>=1+c.ResignCost&&
                    c.Hp>=4&&c.San>=4&&c.Attempts==0&&c.Mind&&dodge.Pass>=.65;
                if(backup&&result==door&&current.Kind=="fight"&&!lethal(current)&&
                   dodge.D<=.15&&better(dodge,current,.06)&&better(dodge,door,.15)){
                    permit=true;
                    if(Diff(dodge,current)>.035){result=dodge;reason="covered";}
                }
                // Preserve the free book and the guaranteed exit if the
                // alternative is only a correlation in the learned leaf.
                if(common==originalRule&&current==dodge&&!safe&&c.Attempts>0&&dodge.Pass<=.30&&
                   result==dodge){
                    var retry=moves.Values.Where(a=>attack(a)&&a.Kill>.25&&a.Pass>.35&&
                        a.D<=dodge.D&&better(a,dodge,.03)).OrderByDescending(a=>a.Score).FirstOrDefault();
                    if(retry!=null){
                        permit=true;
                        if(Diff(retry,current)>.02){result=retry;reason="replan";}
                    }
                }
            }
        }
        if(!c.Early&&!locked&&!chain&&!safe&&current==dodge&&result==dodge&&
            c.Left>=1&&c.Left<=2&&c.Gap<=2&&c.Attempts==0){
            var strike32=moves.Values.Where(x=>lethal(x)&&x.Cost<=c.Left&&x.Pass>=.50&&
                    x.Kill>=.35&&x.D<=dodge.D&&x.Dead<=.65&&better(x,dodge,.09))
                .OrderByDescending(x=>Diff(x,dodge)).FirstOrDefault();
            if(strike32!=null){
                permit=true;
                double delta32=Diff(strike32,dodge);
                bool take32=delta32>.035+1.5*strike32.Paired(dodge);
                if(take32){result=strike32;reason="second32";}
                trace($"COMPANION_SECOND32 seq={seq} left={c.Left} gap={c.Gap} prior={dodge.Id} move={strike32.Id} kill={F(strike32.Kill)} d={F(strike32.D)} diff={F(delta32)} se={F(strike32.Paired(dodge))} propose={B(take32)} online={B(online)}");
            }
        }
        // Do not count a truncated favorable state as a kill. Require direct
        // simulated kills as well as an advantage after prediction uncertainty.
        if(!c.Early&&safe&&door!=null&&result==door&&!(c.Mind&&c.Chain32!=null&&c.Gap==1)){
            var choices31=moves.Values.Where(x=>attack(x)&&x.Cost<=c.Left).ToArray();
            string why31="noAttack";
            Search30.Entry best31=null;
            double margin31=double.NegativeInfinity;
            foreach(var x in choices31){
                // A successful opening hit can leave a real choice to move and
                // resign. Only take that option into account when both actions
                // and enough body/mind remain even on a Tablet. Never assume
                // a guaranteed retreat following a FAILED attack.
                bool bridge32=x.Kind=="fight"&&c.Chain32!=null&&!lethal(x)&&
                    c.Left-x.Cost>=1+c.ResignCost&&c.Hp>=4&&c.San>=4&&
                    c.Chain32.Pass>=.75&&c.Chain32.Hit>=.75*c.Chain32.Pass&&
                    c.Chain32.Result.Win>=2*c.Chain32.Result.Loss&&
                    c.Chain32.Result.Win>=.5;
                if(x.Kind=="fight"&&c.Chain32!=null)
                    trace($"COMPANION_BRIDGE32 seq={seq} room={c.Left-x.Cost} cost={1+c.ResignCost} ok={B(bridge32)} first={F(c.Chain32.Pass)} both={F(c.Chain32.Hit)} d={F(c.Chain32.Result.Loss)} online={B(online)}");
                // A commitment has no guaranteed exit. Require two strong
                // payable attacks, a clear kill advantage even under the
                // short exact calculation, an independent rollout, and a
                // larger paired margin than the route that keeps an exit.
                bool commit32=x.Kind=="fight"&&c.Chain32!=null&&!lethal(x)&&
                    !bridge32&&c.Left>x.Cost&&c.Left-x.Cost<1+c.ResignCost&&
                    c.Hp>=4&&c.San>=4&&c.Attempts==0&&!locked&&!chain&&
                    c.Chain32.Pass>=.80&&c.Chain32.Hit>=.80*c.Chain32.Pass&&
                    c.Chain32.Result.Win>=2.0/3&&c.Chain32.Result.Loss<=1.0/3&&
                    x.Kill>=2.0/3&&x.Dead<=.15&&x.D<=.20;
                if(commit32){
                    // This exact attack passed both the two-paid-hit check
                    // and the independent, low-risk rollout. Do not charge
                    // the generic one-action-without-a-finisher penalty again.
                    // Retain the same paired uncertainty margin and vetoes.
                    if(!prior33){
                        double beforePair33=paired[x.Id];
                        paired[x.Id]=Fit33.Value(c,x,safe,true);
                        trace($"COMPANION_PAIR33 seq={seq} id={x.Id} cost={x.Cost} remaining={c.Left-x.Cost} first={F(c.Chain32.Pass)} both={F(c.Chain32.Result.Win)} kill={F(x.Kill)} dead={F(x.Dead)} before={F(beforePair33)} after={F(paired[x.Id])} online={B(online)}");
                    }
                    double slack32=Diff(x,door)-1.5*x.Paired(door);
                    commit32=slack32>=.10;
                    trace($"COMPANION_COMMIT32 seq={seq} id={x.Id} door={door.Id} margin={F(slack32)} checked={B(commit32)} online={B(online)}");
                }
                var why=locked||chain?"protected":
                    critical||c.Attempts>0?"fragile":
                    x.Kind=="fight"&&c.Chain32!=null&&c.Chain32.Result.Loss>.25&&!bridge32&&!commit32?"chainRisk":
                    x.Pass<.70&&!(x.Kind=="fight"&&lethal(x)&&c.Left>x.Cost&&c.Chain32!=null&&
                        c.Chain32.Miss>.05&&c.Chain32.Result.Win>=.75)||!lethal(x)&&c.Left<=x.Cost?"accuracy":
                    x.Kill<.5||x.Dead>.20||x.D>.25?"risk":
                    Diff(x,door)<.07+1.5*x.Paired(door)?"uncertain":"supported";
                double margin=Diff(x,door)-1.5*x.Paired(door);
                if(why=="supported"&&margin>margin31){best31=x;margin31=margin;}
                trace($"COMPANION_ROUTE31 seq={seq} door={door.Id} attack={x.Id} p={F(x.Pass)} kill={F(x.Kill)} dead={F(x.Dead)} d={F(x.D)} diff={F(Diff(x,door))} margin={F(margin)} gate={why} online={B(online)}");
                why31=why;
            }
            if(best31!=null){permit=true;result=best31;reason="stay31";why31="stay31";}
            trace($"COMPANION_EXIT31 seq={seq} door={door.Id} common={common} forecast={result.Id} gate={why31} online={B(online)}");
        }

        // Re-evaluate one actual basic Fight against a more expensive lethal
        // spell or a safe exit. Use a conservative bound that ignores draws and
        // spells on a retry. Never extend an encounter beyond this turn.
        if(!c.Early&&c.Mind&&c.Chain32!=null&&c.Gap==1){
            var hit33=moves.Values.FirstOrDefault(a=>a.Kind=="fight");
            var path33=c.Chain32;
            if(hit33!=null){
                var old33=result;
                bool exit33=old33==door&&safe;
                bool spell33=old33.Kind=="spell"&&lethal(old33);
                double diff33=Diff(hit33,old33),se33=hit33.Paired(old33);
                double lower33=diff33-1.5*se33;
                bool canRepeat33=c.Left>hit33.Cost&&c.Hp>2&&c.San>2&&path33.Miss>.05;
                string gate33=locked||chain||c.Attempts>0?"protected":
                    old33==hit33?"already":
                    !exit33&&!spell33?"alternate":
                    !lethal(hit33)||hit33.Cost>c.Left||Math.Abs(path33.Pass-hit33.Pass)>1e-7?"forecast":
                    exit33&&(!canRepeat33||path33.Pass<.50||path33.Result.Win<.78||
                        path33.Result.Loss>.22||hit33.Kill<.72||hit33.Dead>.23||hit33.D>.25)?"exitRisk":
                    spell33&&(hit33.Pass<old33.Pass+.12||hit33.Kill<old33.Kill+.04||
                        hit33.Dead>old33.Dead||hit33.D>old33.D||!better(hit33,old33,.025))?"spellRisk":"open";
                if(gate33=="open"){
                    permit=true;
                    if(lower33>=(exit33?.07:.02)){result=hit33;reason="finish33";gate33="take";}
                    else gate33="uncertain";
                }
                trace($"COMPANION_FINISH33 seq={seq} old={old33.Id} kind={old33.Kind} id={hit33.Id} p={F(hit33.Pass)} next={F(path33.Miss)} total={F(path33.Result.Win)} kill={F(hit33.Kill)} dead={F(hit33.Dead)} diff={F(diff33)} se={F(se33)} gate={gate33} pick={result.Id} online={B(online)}");
            }
        }
        string line=string.Join("/",moves.Values.Select(a=>a.Id+"~"+F(paired[a.Id])+"~"+F(Diff(a,initial))+"~"+F(a.Paired(initial))+"~"+F(a.Paired(initial,true))));
        trace($"COMPANION_VOTE30 seq={seq} rule0={originalRule} old={previous} common={common} forecast={result.Id} admit={B(permit)} online={B(online)} reason={reason} values={line}");
        return new Pick(common,online?result.Id:common,reason,permit);
    }
}
