using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace LocalCompanion;

public static partial class Companion
{
    // Only compare the next two checks when moving now cannot save Daisy.
    // The live menu handles costs for the current hit. The next Shrivelling
    // is an estimate with the charge and ordinary actions left after payment.
    private static (int index, string reason)? FollowupCommit(
        object table, object model, object[] choices, object me, object spell,
        string enemyId, int fight, int remainingWill, (string Id,string Code)[] hand)
    {
        var t=(JsonElement)Property(model,"SkillTest");
        if(Str(t,"step")!="CommitCardsFromHandToSkillTestStep" || Str(t,"action")!="Fight" ||
           Str(t,"investigator")!=Value(me,"Id") || Str(Part(t,"target"),"tag")!="EnemyTarget" ||
           Str(Part(t,"target"),"contents")!=enemyId ||
           Number(t,"modifiedSkillValue") is not int current ||
           Number(t,"modifiedDifficulty") is not int difficulty || difficulty!=fight ||
           current>=difficulty+2 || current<difficulty-1 || remainingWill<fight-1)return null;
        int start=Array.FindIndex(choices,c=>Property(c,"Enabled") is true && Value(c,"Tag")=="StartSkillTestButton");
        if(start<0)return null;
        var src=Part(t,"source");
        var mods=Part(CardRaw(me),"modifiers");
        if(ContainsTag(mods,"UseSkillInPlaceOf") || ContainsTag(mods,"CannotTriggerAbility") ||
           ContainsTag(mods,"CannotTakeAction") || ContainsTag(mods,"AdditionalActionCostOf") ||
           ContainsTag(mods,"CannotCommitCards") || ContainsTag(mods,"ActionSkillModifier"))return null;
        bool razor=false;
        if(Str(src,"tag")=="EventSource"){
            // Resolve this specific public event. Never inspect another card zone.
            string id=Str(src,"contents");
            if(id.Length==0)return null;
            var game=(JsonElement)Property(model,"Game");
            var card=Part(Part(game,"events"),id);
            razor=Str(card,"cardCode").TrimStart('c')=="06201";
            if(!razor && mods.ValueKind==JsonValueKind.Array)
                razor=mods.EnumerateArray().Any(m=>
                    Str(Part(Part(m,"card"),"contents"),"cardCode").TrimStart('c')=="06201" &&
                    Str(Part(m,"type"),"tag")=="AddSkillValue" &&
                    Str(Part(m,"type"),"contents")=="SkillWillpower");
            if(!razor)return null;
        } else {
            var args=Part(src,"contents");
            if(Str(src,"tag")!="AbilitySource" || args.ValueKind!=JsonValueKind.Array || args.GetArrayLength()!=2 ||
               Str(args[0],"tag")!="AssetSource" || Str(args[0],"contents")!=Value(spell,"Id") ||
               args[1].ValueKind!=JsonValueKind.Number || args[1].GetInt32()!=1)return null;
        }
        var skills=TestSkills(t);
        // The model returns SkillCombat/SkillWillpower. AiKnow accepts
        // the same skill names as the normal commit-card scorer.
        if(skills.Length!=1 || skills[0]!=(razor?"SkillCombat":"SkillWillpower"))return null;
        var used=((IEnumerable)Property(model,"CommittedCardIds")).Cast<object>()
            .Select(Convert.ToString).ToHashSet();
        var read=table.GetType().Assembly.GetType("ArkhamUI.AiKnow").GetMethod("Icons",Flags);
        int Icons(string code,string skill)=>Convert.ToInt32(read.Invoke(null,new object[]{code,new[]{skill}}));
        int will=remainingWill;
        var options=new List<(int index,int attack,int later)>();
        var seen=new HashSet<string>();
        foreach(var h in hand){
            if(used.Contains(h.Id) || !seen.Add(h.Id))continue;
            // Promise of Power changes the bag. Avoid treating it as free.
            if(h.Code=="07032")return null;
            int n=Array.FindIndex(choices,c=>Property(c,"Enabled") is true && Value(c,"Tag")=="TargetLabel" &&
                Value(c,"TargetId")==h.Id && ContainsTag(Part(CardRaw(c),"messages"),"SkillTestCommitCard_"));
            int future=Icons(h.Code,"SkillWillpower");
            if(future>0 && h.Code=="01093" && hand.Count(x=>x.Code==h.Code)>1)return null;
            if(n<0 && future>0 && Icons(h.Code,skills[0])>0)return null;
            will+=future;
            if(n<0)continue;
            int now=Icons(h.Code,skills[0]);
            if(now>0)options.Add((n,now,future));
        }
        if(options.Count==0 || options.Count>8)return null;
        // Compare legal subsets. Improve the weaker check first. Once both
        // reach +2, do not spend more cards. Prefer the current hit on ties.
        int best=-1,leadNow=int.MinValue,leadNext=int.MinValue,bestCount=int.MaxValue;
        for(int mask=0;mask<(1<<options.Count);mask++){
            int a=current,b=will,count=0;
            for(int i=0;i<options.Count;i++){
                if((mask&(1<<i))==0)continue;
                a+=options[i].attack; b-=options[i].later; count++;
            }
            a=Math.Min(2,a-difficulty);b=Math.Min(2,b-fight);
            int lower=Math.Min(a,b),prev=Math.Min(leadNow,leadNext);
            if(lower>prev || lower==prev && (a>leadNow || a==leadNow &&
                (b>leadNext || b==leadNext && count<bestCount))){
                best=mask;leadNow=a;leadNext=b;bestCount=count;
            }
        }
        // Leave one-shot decisions and weak, unbalanced lines to the normal
        // policy. Do not override it merely to exchange equivalent cards.
        if(best<0 || leadNow<0 || leadNext<0)return null;
        if(best==0){
            if(!options.Any(o=>o.later>0) || options.Any(o=>o.later==0))return null;
            return (start,$"这次 {current} 对 {difficulty}。把图标留给下一击，皱缩术预计可到 {will} 对 {fight}。现在开始检定，命中后再看余量。");
        }
        int choice=Enumerable.Range(0,options.Count).Where(i=>(best&(1<<i))!=0)
            .OrderBy(i=>options[i].later).ThenByDescending(i=>options[i].attack).First();
        var selected=options[choice];
        if(!options.Any(o=>o.later>selected.later && o.attack>=selected.attack))return null;
        return (selected.index,$"这张牌让当前攻击增加 {selected.attack}。保留更适合意志检定的牌，给下一次皱缩术补强。");
    }
}

