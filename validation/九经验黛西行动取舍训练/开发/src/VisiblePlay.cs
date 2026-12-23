using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace LocalCompanion;

public static partial class Companion
{
    private const string UnknownChoice = "这是当前可执行的选项。可见信息不足以判断它是否优于其他选项。";

    private static string RecommendPlay(object table,object model,object[] choices)
    {
        if (choices.Length == 0) return "当前没有可建议的操作。";
        var choice=ChooseVisiblePlay(table,model,choices,out string why,out var scores);
        string title=Value(choice,"Title");
        string extra=SuggestHandAlternative(model,choice,scores);
        return title+"。"+why+extra;
    }

    private static object ChooseVisiblePlay(object table,object model,object[] choices,out string why)
        => ChooseVisiblePlay(table,model,choices,out why,out _);

    private static object ChooseVisiblePlay(object table,object model,object[] choices,out string why,
        out (object choice,Advice score)[] ranked)
    {
        ranked=Array.Empty<(object,Advice)>();
        why=choices.Length==1 ? "当前只有这一项合法操作。" : UnknownChoice;
        if(choices.Length<2) return choices.FirstOrDefault();

        try
        {
            var visible=VisibleTactics(table,model,choices);
            var scenario=SpecializedTactics(table,model,choices);
            var scores=visible.actions.ToDictionary(a=>a.id);
            if(scenario!=null)
                foreach (var action in scenario.actions) scores[action.id]=action;

            ranked=choices.Select((choice,index)=>(choice,score:scores.GetValueOrDefault(ActionId(index))))
                .OrderByDescending(item=>item.score?.priority ?? 0).ToArray();
            var best=ranked[0];
            why=best.score?.reason ?? why;
            return best.choice;
        }
        catch
        {
            return choices[0];
        }
    }

    private static string SuggestHandAlternative(object model,object primary,(object choice,Advice score)[] ranked)
    {
        var me=Property(model,"Me");
        if(ranked.Length<2 || me==null) return "";
        string question=Value(model,"QuestionTag");
        var test=(JsonElement)Property(model,"SkillTest");
        bool committing=(bool)Property(model,"InSkillTest") &&
            (Str(test,"step")=="CommitCardsFromHandToSkillTestStep" ||
            ranked.Any(row=>Value(row.choice,"Tag")=="StartSkillTestButton"));
        if(!committing && question!="PlayerWindowChooseOne" && question!="WindowChooseOne") return "";

        var hand=((IEnumerable<(string Id,string Code)>)Call(model,"Hand",me)).ToArray();
        bool IsHandChoice(object choice) =>
            Property(choice,"Enabled") is true && Value(choice,"Tag")=="TargetLabel" &&
            Str(Part((JsonElement)Property(choice,"Raw"),"target"),"tag")=="CardIdTarget" &&
            hand.Any(card=>card.Id==Value(choice,"TargetId") && card.Code==Gathering.CoreCatalog.Normalize(Value(choice,"CardCode")));
        if(IsHandChoice(primary)) return "";
        if(Value(primary,"Tag")=="AbilityLabel")
        {
            var ability=Part((JsonElement)Property(primary,"Raw"),"ability");
            if(Part(ability,"basic").ValueKind!=JsonValueKind.True) return "";
        }
        var alternative=ranked.FirstOrDefault(row=>row.score!=null && IsHandChoice(row.choice));
        if(alternative.choice==null) return "";
        return " 如果你想"+(committing ? "投入手牌" : "现在打牌")+"，可选「"+Value(alternative.choice,"Title")+"」。"+alternative.score.reason;
    }

    private static TableAdvice VisibleTactics(object table,object model,object[] choices)
    {
        var me=Property(model,"Me");
        var here=Property(model,"MyLocation");
        var act=Property(model,"Act");
        string tag=Value(model,"QuestionTag");
        int clues=IsRevealed(model,here) ? Count(here,"Clues") : 0;
        int resources=Count(me,"Resources");
        int remainingActions=Count(me,"Actions");
        int team=Items(model,"Investigators").Sum(i=>Count(i,"Clues"));
        int cost=act==null ? 0 : Convert.ToInt32(Call(table,"ActClueCost",model,act));
        var engagedEnemies=me==null ? Array.Empty<object>() : ((IEnumerable)Call(model,"EngagedWith",me)).Cast<object>().ToArray();
        bool engaged=engagedEnemies.Any(e=>Part((JsonElement)Property(e,"Raw"),"exhausted").ValueKind!=JsonValueKind.True);
        var hand=me==null ? Array.Empty<(string Id,string Code)>() : ((IEnumerable<(string Id,string Code)>)Call(model,"Hand",me)).ToArray();
        var handIds=hand.Select(h=>h.Id).ToHashSet(StringComparer.Ordinal);
        var test=(JsonElement)Property(model,"SkillTest");
        int? testValue=Number(test,"modifiedSkillValue"), testDifficulty=Number(test,"modifiedDifficulty");
        var testSkills=TestSkills(test);
        string testStep=Str(test,"step");
        bool commitWindow=(bool)Property(model,"InSkillTest") &&
            (testStep=="CommitCardsFromHandToSkillTestStep" || choices.Any(c=>Value(c,"Tag")=="StartSkillTestButton"));
        bool mulligan=choices.Any(c=>ContainsTag(Part((JsonElement)Property(c,"Raw"),"messages"),"FinishedWithMulligan"));
        var openingCodes=mulligan ? hand.Select(h=>Gathering.CoreCatalog.Normalize(h.Code)).ToArray() : Array.Empty<string>();
        bool keepRazor=mulligan && roster.Length==1 && Items(model,"Investigators").Count()==1 &&
            Value(me,"Code").TrimStart('c')=="01002" &&
            Str((JsonElement)Property(model,"Scenario"),"id").TrimStart('c')=="01104" &&
            openingCodes.Count(c=>c=="06201")==1 &&
            (openingCodes.Contains("60233") || openingCodes.Contains("07159") &&
             openingCodes.Distinct().Count(c=>c is "07159" or "01060" or "05118" or "60407")<2);
        // Only lift our protection of the last Razor. Native mulligan order
        // still applies, so another card can be replaced before this event.
        if(keepRazor && Value(model,"Difficulty")=="Standard" && openingCodes.Contains("07159") &&
            (openingCodes.Contains("01093") || openingCodes.Contains("60233") && openingCodes.Contains("01060")))
            keepRazor=false;
        bool playerWindow=tag=="PlayerWindowChooseOne";
        var know=table.GetType().Assembly.GetType("ArkhamUI.AiKnow");
        var lookup=CardLookup(table);
        var stage=Value(act,"Code").TrimStart('c');
        bool lastHealth=tag=="ChooseOne" && stage=="01110" && roster.Length==1 &&
            Items(model,"Investigators").Count()==1 && Value(me,"Code").TrimStart('c')=="01002" &&
            Count(me,"Health")-Count(me,"Damage")-(Number(CardRaw(me),"assignedHealthDamage")??0)==1;
        bool staging=stage=="01110" || stage=="01109" && cost>0 && team>=cost;
        var equipped=staging && me!=null ? PublicItems(model,"AssetsOf",me).Select(a=>Value(a,"Code").TrimStart('c')).ToHashSet() : null;
        var exitLita=tag=="ChooseOne" && stage=="01110" && roster.Length==1 && Items(model,"Investigators").Count()==1 &&
            Value(me,"Code").TrimStart('c')=="01002" && Value(here,"Code").TrimStart('c')=="01115"
            ? PublicItems(model,"AssetsOf",me).FirstOrDefault(a=>Value(a,"Code").TrimStart('c')=="01117") : null;
        bool reserveMind=staging && hand.Any(h=>Gathering.CoreCatalog.Normalize(h.Code)=="01036") &&
            choices.Any(c=>ContainsTag(Part(CardRaw(c),"messages"),"DiscardCard") &&
                Part(CardRaw(c),"messages").GetRawText().Contains("DiscardDownToHandSize"));
        var target=Part(test,"target");
        bool soloEscape=commitWindow && roster.Length==1 && Items(model,"Investigators").Count()==1 &&
            stage=="01109" && cost>team && clues==0 && remainingActions>0 && engaged &&
            Str(test,"action")=="Evade" && Str(test,"investigator")==Value(me,"Id") &&
            Str(target,"tag")=="EnemyTarget" && engagedEnemies.Any(e=>Value(e,"Id")==Str(target,"contents")) &&
            !((IEnumerable)Property(model,"CommittedCardIds")).Cast<object>().Any();
        bool priestFight=commitWindow && stage=="01110" && Str(test,"action")=="Fight" &&
            Str(test,"investigator")==Value(me,"Id") && Str(target,"tag")=="EnemyTarget" &&
            Items(model,"Enemies").Any(e=>Value(e,"Id")==Str(target,"contents") && Value(e,"Code").TrimStart('c')=="01116");
        int dangerCapacity=int.MaxValue;
        if(commitWindow && roster.Length==1 && stage is ("01108" or "01109" or "01110") &&
            Value(me,"Code").TrimStart('c')=="01002" && Str(test,"investigator")==Value(me,"Id") &&
            !((IEnumerable)Property(model,"CommittedCardIds")).Cast<object>().Any())
        {
            var source=Part(test,"source");
            var hazard=Str(source,"tag")=="TreacherySource" ? Items(model,"Treacheries")
                .FirstOrDefault(t=>Value(t,"Id")==Str(source,"contents")) : null;
            string hazardCode=Value(hazard,"Code").TrimStart('c');
            if(hazardCode is "01162" or "01163")
            {
                bool physical=hazardCode=="01162";
                string stat=physical ? "Health" : "Sanity", mark=physical ? "Damage" : "Horror";
                int soak=PublicItems(model,"AssetsOf",me).Sum(a=>Math.Max(0,
                    (Number(CardRaw(a),physical ? "health" : "sanity")??0)-Count(a,mark)));
                int danger=engagedEnemies.Where(e=>!PublicFlag(e,"exhausted"))
                    .Sum(e=>Number(CardRaw(e),physical ? "healthDamage" : "sanityDamage")??0);
                dangerCapacity=Count(me,stat)-Count(me,mark)+soak-danger;
            }
        }
        bool litaParley=commitWindow && stage=="01110" && roster.Length==1 && Items(model,"Investigators").Count()==1 &&
            Value(me,"Code").TrimStart('c')=="01002" && Str(test,"investigator")==Value(me,"Id") &&
            Str(test,"action")=="Parley" && Str(target,"tag")=="AssetTarget" &&
            Items(model,"Assets").Any(a=>Value(a,"Id")==Str(target,"contents") && Value(a,"Code").TrimStart('c')=="01117");
        string commitPlan="";
        if(commitWindow && testValue.HasValue && testDifficulty.HasValue && cost>team && clues>0 &&
            Value(act,"Code").TrimStart('c') is "01108" or "01109" && Str(test,"investigator")==Value(me,"Id") &&
            Str(test,"action")=="Investigate" && BasicLocalInvestigation(test,Value(here,"Id")) &&
            !((IEnumerable)Property(model,"CommittedCardIds")).Cast<object>().Any() &&
            choices.Any(c=>Value(c,"Tag")=="StartSkillTestButton"))
        {
            var legal=choices.Where(c=>Value(c,"Tag")=="TargetLabel" && handIds.Contains(Value(c,"TargetId")) &&
                ContainsTag(Part((JsonElement)Property(c,"Raw"),"messages"),"SkillTestCommitCard_"))
                .Select(c=>Gathering.CoreCatalog.Normalize(Value(c,"CardCode"))).ToHashSet();
            if(legal.All(code=>Str(lookup(code),"type_code")!="skill" || code is "01039" or "01090" or "01093"))
                commitPlan=InvestigationPlan.Choose(testValue.Value-testDifficulty.Value,Math.Min(clues,cost-team),
                    legal.Contains("01039"),legal.Contains("01090"));
        }
        var scored=new List<Advice>();
        for(int i=0;i<choices.Length;i++)
        {
            var result=Assess(choices[i]);
            if(result.reason!=null) scored.Add(new Advice(ActionId(i),result.priority,result.reason));
        }
        return new(Value(act,"Code"),clues,team,cost,engaged,scored.ToArray());

        int Count(object entity,string field) => entity==null ? 0 : Convert.ToInt32(Call(model,field,entity));
        int Skill(string skill) => me==null ? 0 : Convert.ToInt32(Call(model,"SkillValue",me,skill));
        string Name(object entity) => Convert.ToString(Call(model,"Name",entity));
        bool IsPreferred(string verb) => playerWindow && (tactic=="战斗优先" && verb=="Fight" || tactic=="调查优先" && verb=="Investigate");

        (int priority,string reason) Assess(object choice)
        {
            string kind=Value(choice,"Tag");
            var raw=(JsonElement)Property(choice,"Raw");
            var ability=Part(raw,"ability");
            string verb=kind switch {
                "FightLabel" or "FightLabelWithSkill"=>"Fight",
                "EvadeLabel" or "EvadeLabelWithSkill"=>"Evade",
                _=>Convert.ToString(Call(model,"ActionVerb",choice))
            };
            bool basic=Part(ability,"basic").ValueKind==JsonValueKind.True;
            bool fromHand=kind=="TargetLabel" && handIds.Contains(Value(choice,"TargetId"));
            string code=fromHand ? Gathering.CoreCatalog.Normalize(Value(choice,"CardCode")) : "";
            string anchor=Convert.ToString(Call(model,"Anchor",choice));
            var component=Part(raw,"component");
            if(tag=="ChooseOne" && stage=="01110" && roster.Length==1 && Items(model,"Investigators").Count()==1 &&
                Value(me,"Code").TrimStart('c')=="01002" && (kind is "FightLabel" or "FightLabelWithSkill") &&
                Items(model,"Enemies").Any(e=>Value(e,"Id")==Str(raw,"enemyId") && Value(e,"Code").TrimStart('c')=="01116") &&
                (ContainsTag(Part(raw,"messages"),"AssetSource") || ContainsTag(Part(raw,"messages"),"EventSource")))
                return (128,"这次武器或法术攻击已支付费用，祭司是合法目标。将本次命中用于推进本幕。");
            if(tag=="ChooseN" && kind=="TargetLabel" && roster.Length==1 && stage=="01110" &&
                Value(me,"Code").TrimStart('c')=="01002" && Value(here,"Code").TrimStart('c')=="01115" &&
                equipped.Contains("01032") && !equipped.Contains("01117") &&
                Gathering.CoreCatalog.Normalize(Value(choice,"CardCode"))=="01035" &&
                ContainsTag(Part(raw,"messages"),"AddFocusedToHand"))
                return (125,"《医学教科书》是本次查找公开的可选书籍，取入手牌可为攻击投入一个战斗图标。");
            if(exitLita!=null && kind=="ComponentLabel" && Str(component,"tag")=="InvestigatorComponent" &&
                Str(component,"investigatorId")==Value(me,"Id") && ContainsTag(Part(raw,"messages"),"InvestigatorDamage_"))
            {
                bool physical=Str(component,"tokenType")=="DamageToken";
                string capacity=physical ? "health" : "sanity", marks=physical ? "Damage" : "Horror";
                string pending=physical ? "assignedHealthDamage" : "assignedSanityDamage";
                int remaining=(Number(CardRaw(exitLita),capacity)??0)-Count(exitLita,marks)-(Number(CardRaw(exitLita),pending)??0);
                int personal=Count(me,physical ? "Health" : "Sanity")-Count(me,marks)-(Number(CardRaw(me),pending)??0);
                if(remaining==1 && personal>2 && choices.Any(option=>{
                    var alt=Part(CardRaw(option),"component");return Str(alt,"assetId")==Value(exitLita,"Id") &&
                        Str(alt,"tokenType")==Str(component,"tokenType");
                })) return (122,"这一点分给丽塔会使她离场。黛西仍有余量，亲自承担，保住出口旁的攻击加成。");
            }
            if(lastHealth && kind=="ComponentLabel" && Str(component,"tag")=="AssetComponent" &&
                Str(component,"tokenType")=="DamageToken" && ContainsTag(Part(raw,"messages"),"AssignAssetDamageDeferred") &&
                ContainsTag(Part(raw,"messages"),"DamageAny"))
                return (119,"这一点普通伤害会击败黛西，分给当前可承受伤害的资产。");

            if(kind=="SkillTestApplyResultsButton") return (90,"检定已经结算，可以应用公开结果并继续。");
            if(kind=="EndTurnButton") return remainingActions>0
                ? (-35,"仍有 "+remainingActions+" 个行动，可先做调查、准备或补给。")
                : (38,"常规行动已经用完，可以结束回合。");
            if(kind=="SkipTriggersButton") return (13,"保留手牌和资源，跳过这次可选的响应。");
            if(kind=="AbilityLabel" && anchor=="act" && ContainsTag(Part(ability,"type"),"GroupClueCost"))
                return (94,"当前已有合法的团队线索支付选项，可以推进《"+Name(act)+"》。");
            if(kind=="AbilityLabel" && anchor=="act" && verb.Length==0 && act!=null)
                return (56,"这是当前幕《"+Name(act)+"》提供的场景能力，使用前可核对牌面上的效果与费用。");
            if(reserveMind && fromHand && ContainsTag(Part(raw,"messages"),"DiscardCard"))
            {
                if(code=="01036") return (-65,"保留《心胜于物》，进第三幕后能用智力战斗一整个回合。");
                if(code=="01031" && equipped.Contains(code)) return (91,"已经装备《智慧古书》，超手牌时可弃掉备用本，保留战斗事件。");
            }
            if(exitLita!=null && fromHand && ContainsTag(Part(raw,"messages"),"DiscardCard") &&
                Part(raw,"messages").GetRawText().Contains("DiscardDownToHandSize") &&
                hand.Any(h=>Gathering.CoreCatalog.Normalize(h.Code)=="01093") &&
                (code=="01031" && equipped.Contains(code) ||
                 code=="01059" && hand.Count(h=>Gathering.CoreCatalog.Normalize(h.Code)==code)>1))
                return (96,"保留《绝处逢生》的两个通配图标，弃掉重复的支援。");

            if(commitWindow && (kind=="StartSkillTestButton" || fromHand))
            {
                int? margin=testValue-testDifficulty;
                if(litaParley && margin>=2 && kind=="StartSkillTestButton")
                    return (119,"目前至少高出谈判难度 2，开始检定，保留其他牌给祭司。");
                if(commitPlan=="start" && kind=="StartSkillTestButton")
                    return (86,$"调查只需要这 1 条线索，现有技能已高出难度 {margin}。直接检定，保留手牌给下次使用。");
                if(fromHand && commitPlan.Length>0 && code==commitPlan)
                    return (88,code=="01039"
                        ? $"地点有 {clues} 条线索，本幕还缺 {cost-team} 条。投入《推理》，成功时可一次发现 2 条。"
                        : $"技能 {testValue} 对难度 {testDifficulty}。投入《洞察力》增加 2 个图标，成功后还能补抽一张牌。");
                if(kind=="StartSkillTestButton") return (30,margin is int m
                    ? $"当前技能 {testValue} 对难度 {testDifficulty}，差值 {m:+0;-0;0}。可以按现有数值进行检定，省下手牌。"
                    : "可以按现有数值开始检定，保留手牌。");
                int icons=code.Length==0 || testSkills.Length==0 ? 0
                    : Convert.ToInt32(know.GetMethod("Icons",Flags).Invoke(null,new object[]{code,testSkills}));
                if(dangerCapacity<=4 && icons>0 && margin is int threatGap &&
                    threatGap<(dangerCapacity<=2 ? 2 : 0) && code!="05032" &&
                    (dangerCapacity<=2 || code is not ("01036" or "06201" or "07159" or "01060" or "60233")) &&
                    ContainsTag(Part(raw,"messages"),"SkillTestCommitCard_"))
                    return (104+Math.Min(icons,3),"这张诡计按检定失败差值造成伤害或恐惧。考虑可承伤支援和眼前敌人，投入一张牌减轻后果，保留《否决存在》作响应。");
                if(litaParley && icons>0 && margin is int lead && lead<2 &&
                    ContainsTag(Part(raw,"messages"),"SkillTestCommitCard_")){
                    int CombatIcons(string card)=>Convert.ToInt32(know.GetMethod("Icons",Flags).Invoke(null,new object[]{card,new[]{"combat"}}));
                    int combatIcons=CombatIcons(code);
                    // A three-point lead from one card reduces the risk of spending another action on a retry.
                    // Preserve the only flexible combat icon when there is no other attack support.
                    var committed=((IEnumerable)Property(model,"CommittedCardIds")).Cast<object>().Select(Convert.ToString).ToHashSet();
                    bool backedUp=combatIcons==0 || hand.Any(h=>h.Id!=Value(choice,"TargetId") && !committed.Contains(h.Id) &&
                        CombatIcons(Gathering.CoreCatalog.Normalize(h.Code))>0);
                    if(lead+icons>=3 && backedUp)
                        return (112+Math.Min(icons,3-lead)+(combatIcons==0 ? 2 : 0),
                            $"这一张牌能让谈判技能高出难度 {lead+icons}，可降低花下一动重试的风险。");
                    int fit=Math.Min(icons,2-lead);
                    return (100+(combatIcons==0 ? 8 : 0)+2*fit+(code=="01039" ? 1 : 0),
                        $"谈判前为 {testValue} 对 {testDifficulty}。投入 {icons} 个适用图标，优先把通配留给之后的战斗。");
                }
                // Dodge can cancel a whole attack for one resource, even after a failed evade.
                if(soloEscape && code=="01023" && Value(me,"Code").TrimStart('c')=="01001" &&
                    resources>=1 && margin>=0 && ContainsTag(Part(raw,"messages"),"SkillTestCommitCard_"))
                    return (8,"当前闪避技能已达到难度，留住《闪躲》和 1 资源，可在敌人实际攻击时取消该次攻击。");
                if(soloEscape && icons>0 && margin is int escapeGap && escapeGap<2 && escapeGap+icons>=0 &&
                    ContainsTag(Part(raw,"messages"),"SkillTestCommitCard_"))
                    return (90+Math.Min(icons,2-escapeGap),"本地没有线索，成功闪避后还有行动离开。投入适用图标，提高这次脱身的机会。");
                if(priestFight && icons>0 && margin is int attackGap && attackGap<2 &&
                    ContainsTag(Part(raw,"messages"),"SkillTestCommitCard_"))
                    return (90+icons,$"这次攻击针对祭司。投入 {icons} 个适用图标，尽量让战斗检定高出难度 2。");
                if(icons>0 && margin is int gap && gap<3 && gap+icons>=-1)
                    return (38+6*icons,$"这张牌有 {icons} 个适用图标。投入前技能 {testValue} 对难度 {testDifficulty}，可把差值提高到 {gap+icons:+0;-0;0}。");
                if(icons>0) return (8,$"这张牌有 {icons} 个适用图标，可以提高本次技能值。先衡量是否值得用掉这张牌。");
                return (3,"游戏允许投入这张牌，可查看牌面上的检定效果。");
            }
            if(mulligan && ContainsTag(Part(raw,"messages"),"FinishedWithMulligan"))
                return (18,"保留现有起手牌并开始游戏。");
            if(keepRazor && fromHand && code=="06201")
                return (-85,"已有可造成伤害的高阶书籍，保留唯一一张《幽灵利刃》。它能在书籍就绪前攻击普通敌人，或在之后补伤。");
            if(fromHand && code.Length>0 && (mulligan || playerWindow || tag=="WindowChooseOne"))
                return AssessHandCard(code,mulligan);

            var foe=engagedEnemies.FirstOrDefault(e=>anchor=="enemy:"+Value(e,"Id"));
            if(foe==null && anchor.StartsWith("enemy:",StringComparison.Ordinal))
                foe=Items(model,"Enemies").FirstOrDefault(e=>anchor=="enemy:"+Value(e,"Id"));
            if(verb=="Fight" || verb=="Evade")
            {
                bool fight=verb=="Fight";
                int score=engaged ? (fight ? 53 : 56) : (fight ? 29 : 20);
                if(foe!=null)
                {
                    string skill=fight ? "combat" : "agility";
                    int difficulty=Count(foe,fight ? "EnemyFight" : "EnemyEvade");
                    score+=Math.Clamp(Skill(skill)-difficulty,-4,4)*4;
                    if(fight && Count(foe,"EnemyHealth")-Count(foe,"Damage")<=1) score+=14;
                    if(!fight && engagedEnemies.Contains(foe)) score+=12;
                    return (score,$"目标是{ Name(foe) }。{(fight ? "攻击可削减其生命并消除威胁。" : "闪避成功可让敌人横置并脱离交战。")}");
                }
                if(!basic) score+=5;
                return (score+(IsPreferred(verb) ? 18 : 0),fight
                    ? "这个选项发动攻击。若目标与队友交战，先核对失败时是否会伤到队友。"
                    : "闪避成功可暂时摆脱敌人，给调查或移动留出空间。");
            }
            if(playerWindow && verb=="Investigate")
            {
                if(basic && clues==0) return (-70,"此处没有地点线索，普通调查成功也拿不到地点线索。");
                if(engaged) return (-30,"你正与未横置的敌人交战，进行普通调查可能引发借机攻击。");
                if(clues>0) return (48+(IsPreferred(verb) ? 18 : 0),$"当前地点有 {clues} 个线索。调查成功可发现线索，当前地点遮蔽为 {Count(here,"Shroud")}。");
            }
            if(playerWindow && verb=="Move")
            {
                if(engaged) return (-26,"你正与未横置的敌人交战，普通移动可能引发借机攻击。");
                var dest=table.GetType().GetMethod("MoveDestination",Flags).Invoke(null,new[]{model,choice});
                if(dest==null) return (16,"可以离开当前位置，推进下一步探索。");
                if(!IsRevealed(model,dest)) return (clues==0 ? 29 : 15,"这一步能探索未揭示的地点。");
                int there=Count(dest,"Clues");
                if(there>0) return (clues==0 ? 43 : 19,$"目的地{ Name(dest) }还有 {there} 个公开线索，可过去调查。");
                return (12,"可以改变位置。目的地没有公开线索，适合会合同伴或继续赶路。");
            }
            if(playerWindow && kind=="ComponentLabel")
            {
                bool drawing=Str(Part(raw,"component"),"tag")=="InvestigatorDeckComponent";
                bool gaining=Str(Part(raw,"component"),"tokenType")=="ResourceToken";
                if(drawing || gaining)
                {
                    if(engaged) return (-25,"你正与未横置的敌人交战，常规补给可能引发借机攻击。");
                    if(drawing) return (hand.Length<3 ? 31 : 9,$"手上有 {hand.Length} 张牌，可抽牌准备后续行动。");
                    return (resources<3 ? 32 : 8,$"目前有 {resources} 个资源，可补一个资源供后续打牌。");
                }
            }
            return (0,null);
        }

        (int priority,string reason) AssessHandCard(string code,bool replacing)
        {
            var card=lookup(code);
            string type=Str(card,"type_code");
            int price=Number(card,"cost") ?? 0;
            if(replacing && price>resources+1)
                return (26,$"这张起手牌需要 {price} 资源，较难早期打出。换牌有机会抽到能马上用的牌。");
            if(replacing) return (0,null);
            if(engaged && !Str(card,"text").StartsWith("快速",StringComparison.Ordinal) && !Str(card,"text").StartsWith("Fast.",StringComparison.OrdinalIgnoreCase))
                return (-20,"你正与未横置的敌人交战。打牌前先确认这张牌是否会引发借机攻击。");
            if(type=="asset")
            {
                bool weapon=Convert.ToBoolean(know.GetMethod("IsWeapon",Flags).Invoke(null,new object[]{code}));
                bool twoLater=remainingActions>=2;
                return (weapon && tactic=="战斗优先" ? 53 : twoLater ? 32 : 24,
                    weapon ? "可以把武器打进场，为之后的攻击做准备。" : "可以把这张支援牌打进场，为后续行动提供牌面上的能力。");
            }
            return (20,price>0 ? $"当前可以支付 {price} 资源打出此牌。按牌面评估这次效果是否值得。" : "当前可以打出此牌并执行牌面效果。");
        }
    }

    private static bool BasicLocalInvestigation(JsonElement test,string location)
    {
        var target=Part(test,"target");
        var source=Part(test,"source");
        var parts=Part(source,"contents");
        if(Str(target,"tag")!="LocationTarget" || Str(target,"contents")!=location ||
            Str(source,"tag")!="AbilitySource" || parts.ValueKind!=JsonValueKind.Array || parts.GetArrayLength()!=2)
            return false;
        return Str(parts[0],"tag")=="LocationSource" && Str(parts[0],"contents")==location &&
            parts[1].ValueKind==JsonValueKind.Number && parts[1].TryGetInt32(out int ability) && ability==103;
    }
}
