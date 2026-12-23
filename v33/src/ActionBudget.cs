using System;
using System.Linq;
using System.Text.Json;

namespace LocalCompanion;

public static partial class Companion
{
    // The engine emits one modifier per source. They apply to the first
    // action in their own group, even when another action paid the cost.
    private static int FirstActionSurcharge(JsonElement investigator, string verb)
    {
        var mods=Part(investigator,"modifiers");
        var taken=Part(investigator,"actionsTaken");
        if(mods.ValueKind!=JsonValueKind.Array)return 0;
        bool Done(string name)=>taken.ValueKind==JsonValueKind.Array &&
            taken.EnumerateArray().Any(row=>row.ValueKind==JsonValueKind.Array &&
                row.EnumerateArray().Any(item=>item.ValueKind==JsonValueKind.String && item.GetString()==name));
        int total=0;
        foreach(var mod in mods.EnumerateArray()){
            var type=Part(mod,"type");
            if(type.ValueKind!=JsonValueKind.Object)type=mod;
            if(Str(type,"tag")!="AdditionalActionCostOf")continue;
            var args=Part(type,"contents");
            if(args.ValueKind!=JsonValueKind.Array || args.GetArrayLength()!=2 ||
               Str(args[0],"tag")!="FirstOneOfPerformed" || args[1].ValueKind!=JsonValueKind.Number ||
               !args[1].TryGetInt32(out var n) || n<=0)continue;
            var verbs=Part(args[0],"contents");
            if(verbs.ValueKind!=JsonValueKind.Array)continue;
            var group=verbs.EnumerateArray().Where(v=>v.ValueKind==JsonValueKind.String).Select(v=>v.GetString()).ToArray();
            if(group.Contains(verb) && !group.Any(Done))total+=n;
        }
        return total;
    }

    // The treachery itself must be the public source of this test. Prefer a
    // spare printed will icon while preserving replacement attacks and wilds.
    private static int ClearStackedFear(object table,object model,object me,object[] choices,
                                      (string Id,string Code)[] hand)
    {
        if(Property(model,"InSkillTest") is not true)return -1;
        var t=(JsonElement)Property(model,"SkillTest");
        if(Str(t,"step")!="CommitCardsFromHandToSkillTestStep" || Str(t,"investigator")!=Value(me,"Id") ||
           Str(Part(t,"type"),"contents")!="SkillWillpower" ||
           Number(t,"modifiedSkillValue") is not int value || Number(t,"modifiedDifficulty") is not int need ||
           value>need || value<need-1)return -1;
        var src=Part(t,"source");var args=Part(src,"contents");
        if(Str(src,"tag")!="AbilitySource" || args.ValueKind!=JsonValueKind.Array || args.GetArrayLength()!=2 ||
           Str(args[0],"tag")!="TreacherySource" || args[1].ValueKind!=JsonValueKind.Number || args[1].GetInt32()!=1)return -1;
        var threats=Items(model,"Treacheries").Where(a=>Value(a,"Code").TrimStart('c')=="01164" &&
            Str(Part(CardRaw(a),"placement"),"tag")=="InThreatArea" &&
            Str(Part(CardRaw(a),"placement"),"contents")==Value(me,"Id")).ToArray();
        if(threats.Length<2 || !threats.Any(a=>Value(a,"Id")==Str(args[0],"contents")))return -1;
        var icons=table.GetType().Assembly.GetType("ArkhamUI.AiKnow").GetMethod("Icons",Flags);
        int Icons(string code,string skill)=>Convert.ToInt32(icons.Invoke(null,new object[]{code,new[]{skill}}));
        int best=-1,lead=-1;
        foreach(var h in hand){
            if(h.Code is "07032" or "07159" or "60233" or "01060" or "06201" or "01065" or "05032")continue;
            int idx=Array.FindIndex(choices,c=>Property(c,"Enabled") is true && Value(c,"Tag")=="TargetLabel" &&
                Value(c,"TargetId")==h.Id && ContainsTag(Part(CardRaw(c),"messages"),"SkillTestCommitCard_"));
            if(idx<0)continue;
            int n=Icons(h.Code,"SkillWillpower");
            if(n>lead && n>0 && value+n>=need && Icons(h.Code,"SkillCombat")==0 && Icons(h.Code,"SkillAgility")==0){
                best=idx;lead=n;
            }
        }
        return best;
    }
}
