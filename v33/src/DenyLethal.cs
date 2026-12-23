using System;
using System.Linq;
using System.Text.Json;
using Godot;

namespace LocalCompanion;

public static partial class Companion
{
    // A response and a subsequent ResolveEvent prompt are separate legal decisions.
    // A second copy may be offered again for the exact same pending effect.
    // Match the previously submitted public choice, not merely its recommendation.
    private static (string Key,string Title,string Window) lastDenyOffer;
    private static TableAdvice DenyLethal(object model,object[] choices)
    {
        string tag=Value(model,"QuestionTag");
        if(tag is not ("WindowChooseOne" or "ChooseOne") || roster.Length!=1 ||
           Value(model,"Difficulty")!="Standard" || Items(model,"Investigators").Length!=1 ||
           Str((JsonElement)Property(model,"Scenario"),"id").TrimStart('c')!="01104")return null;
        var me=Property(model,"Me");
        if(Value(me,"Code").TrimStart('c')!="01002")return null;
        string id=Value(me,"Id");
        bool play=tag=="WindowChooseOne";
        int damage=0,horror=0,deny=-1,cancelDamage=-1,cancelHorror=-1;
        string resolving=null,trigger=null;
        for(int i=0;i<choices.Length;i++){
            var c=choices[i];
            if(Property(c,"Enabled") is not true)continue;
            var raw=CardRaw(c);
            string label=Str(raw,"label");
            if(play ? Value(c,"Tag")!="TargetLabel" :
                !(label.StartsWith("$label.cancelDamage ",StringComparison.Ordinal) ||
                  label.StartsWith("$label.cancelHorror ",StringComparison.Ordinal)))continue;
            var messages=Part(raw,"messages");
            if(messages.ValueKind!=JsonValueKind.Array)continue;
            foreach(var message in messages.EnumerateArray()){
                if(Str(message,"tag")!=(play?"InitiatePlayCardWithWindows":"ResolveEvent"))continue;
                var a=Part(message,"contents");
                if(a.ValueKind!=JsonValueKind.Array || a.GetArrayLength()<(play?5:4) ||
                   a[0].ValueKind!=JsonValueKind.String || a[0].GetString()!=id)continue;
                if(play){
                    var card=Part(a[1],"contents");
                    if(Str(card,"cardCode").TrimStart('c')!="05032" ||
                       Str(card,"id")!=Str(Part(raw,"target"),"contents"))continue;
                }else{
                    if(a[1].ValueKind!=JsonValueKind.String)continue;
                    if(resolving!=null && resolving!=a[1].GetString())return null;
                    resolving=a[1].GetString();
                }
                var windows=a[play?4:3];
                if(windows.ValueKind!=JsonValueKind.Array)continue;
                foreach(var w in windows.EnumerateArray()){
                    var type=Part(w,"windowType");var v=Part(type,"contents");
                    if(Str(w,"windowTiming")!="When" || v.ValueKind!=JsonValueKind.Array || v.GetArrayLength()<3 ||
                       Str(v[1],"tag")!="InvestigatorTarget" || Str(v[1],"contents")!=id ||
                       v[2].ValueKind!=JsonValueKind.Number || !v[2].TryGetInt32(out int n) || n<0)continue;
                    if(play && Str(type,"tag")=="WouldTakeDamageOrHorror" && v.GetArrayLength()>=4 &&
                       v[3].ValueKind==JsonValueKind.Number && v[3].TryGetInt32(out int h) && h>=0 && deny<0){
                        damage=n; horror=h; deny=i;trigger=type.GetRawText();
                    }
                    if(!play && Str(type,"tag")=="WouldTakeDamage" &&
                        label.StartsWith("$label.cancelDamage ",StringComparison.Ordinal)){damage=n;cancelDamage=i;}
                    if(!play && Str(type,"tag")=="WouldTakeHorror" &&
                        label.StartsWith("$label.cancelHorror ",StringComparison.Ordinal)){horror=n;cancelHorror=i;}
                }
            }
        }
        if(play ? deny<0 : cancelDamage<0 || cancelHorror<0)return null;
        int Count(object a,string field)=>Convert.ToInt32(Call(model,field,a));
        int hp=Count(me,"Health")-Count(me,"Damage"),san=Count(me,"Sanity")-Count(me,"Horror");
        if(hp<=0 || san<=0 || damage<hp && horror<san)return null;
        var assets=PublicItems(model,"AssetsOf",me);
        int Soak(string max,string token)=>assets.Sum(a=>Math.Max(0,(Number(CardRaw(a),max)??0)-Count(a,token)));
        int health=hp+Soak("health","Damage"),sanity=san+Soak("sanity","Horror");
        bool loseHealth=damage>=health,loseSanity=horror>=sanity;
        // One copy prevents only one type. Don't promise survival if both are fatal.
        if(loseHealth==loseSanity)return null;
        int pick=play?deny:loseHealth?cancelDamage:cancelHorror;
        string phase=play?"denyfatal":"denykind";
        string note=loseHealth?
            $"这次会受 {damage} 点伤害，算上可分担的支援也只剩 {health} 点生命。":
            $"这次会受 {horror} 点恐惧，算上可分担的支援也只剩 {sanity} 点理智。";
        note+=(play?"打出《否决存在》":"本次选择")+(loseHealth?"取消伤害。":"取消恐惧。");
        if(play){
            bool repeat=lastDenyOffer.Key!=null && submitted==lastDenyOffer.Key &&
                        lastAction==lastDenyOffer.Title && trigger==lastDenyOffer.Window;
            lastDenyOffer=(adviceKey,Value(choices[deny],"Title"),trigger);
            if(repeat){
                int skip=Array.FindIndex(choices,c=>Property(c,"Enabled") is true && Value(c,"Tag")=="SkipTriggersButton");
                if(skip<0)return null;
                pick=skip;phase="denyonce";
                note="刚已打出《否决存在》处理同一笔伤害或恐惧。保留第二张。";
            }
        }
        else if(lastDenyOffer.Key!=null && submitted==lastDenyOffer.Key &&
                lastAction==lastDenyOffer.Title && !string.IsNullOrEmpty(lastDenyOffer.Window)){
            using var prior=JsonDocument.Parse(lastDenyOffer.Window);
            var v=Part(prior.RootElement,"contents");
            var messages=Part(CardRaw(choices[pick]),"messages");
            if(v.ValueKind==JsonValueKind.Array && v.GetArrayLength()==4 &&
               v[2].TryGetInt32(out var d) && d==damage && v[3].TryGetInt32(out var h) && h==horror &&
               messages.ValueKind==JsonValueKind.Array){
                foreach(var message in messages.EnumerateArray()){
                    var args=Part(message,"contents");
                    if(Str(message,"tag")!="ResolveEvent" || args.ValueKind!=JsonValueKind.Array ||
                       args.GetArrayLength()<4 || args[3].ValueKind!=JsonValueKind.Array)continue;
                    foreach(var window in args[3].EnumerateArray()){
                        var type=Part(window,"windowType");
                        var values=Part(type,"contents");
                        if(Str(type,"tag")!=(loseHealth?"WouldTakeDamage":"WouldTakeHorror") ||
                            values.ValueKind!=JsonValueKind.Array || values.GetArrayLength()<3 ||
                            values[0].GetRawText()!=v[0].GetRawText() || values[1].GetRawText()!=v[1].GetRawText())continue;
                        lastDenyOffer=(adviceKey,Value(choices[pick],"Title"),lastDenyOffer.Window);
                    }
                }
            }
        }
        if(System.Environment.GetEnvironmentVariable("ARKHAM_COMPANION_TRACE")=="1")
            GD.Print($"COMPANION_APPROACH phase={phase} hp={hp} sanity={san} actions={Count(me,"Actions")} pick={ActionId(pick)} {note}");
        return new(Value(Property(model,"Act"),"Code").TrimStart('c'),0,Count(me,"Clues"),0,
            PublicItems(model,"EngagedWith",me).Length>0,new[]{new Advice(ActionId(pick),166,note)});
    }
}

