using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Gathering;
using Godot;

namespace LocalCompanion;

public static partial class Companion
{
    private sealed record PublicInvestigator(string Name,string Place,int Clues,int Resources,int Damage,int Horror,
        int Life,int Sanity,int Actions,bool Defeated,bool Resigned,string[] Threats,Dictionary<string,string> Assets);
    private sealed record PublicEnemy(string Name,int Damage,int Health,bool Exhausted);
    private sealed record PublicLocation(string Name,int Clues);
    private sealed record PublicTest(string Id,int? Skill,int? Difficulty,string Result,int? Margin,int Committed);
    private sealed record PublicBoard(string ActorId,int Round,string Phase,string Act,string ActName,int ActCost,int Doom,
        bool Over,Dictionary<string,PublicInvestigator> Investigators,Dictionary<string,PublicEnemy> Enemies,
        Dictionary<string,PublicLocation> Locations,PublicTest Test);
    private sealed record TestResolution(PlayInProgress Played,TableState Observed,PublicBoard Before,
        TableState Settled=null,PublicBoard After=null);
    private static TestResolution testResolution;

    private static JsonElement CardRaw(object entity) => Property(entity,"Raw") is JsonElement raw ? raw : default;
    private static bool PublicFlag(object entity,string flag) => Part(CardRaw(entity),flag).ValueKind == JsonValueKind.True;
    private static object[] PublicItems(object model,string method,object entity) =>
        ((IEnumerable)Call(model,method,entity)).Cast<object>().ToArray();

    private static PublicBoard CapturePublicBoard(object model,TableState state)
    {
        try
        {
            int Count(object entity,string field) => Convert.ToInt32(Call(model,field,entity));
            object LocationOf(object entity) => Call(model,"Location",Call(model,"LocationOf",entity));
            var actors = Items(model,"Investigators").ToDictionary(i=>Value(i,"Id"),i=>{
                var there = LocationOf(i);
                string place = there == null ? "" : IsRevealed(model,there) ? CallName(model,there) : "未揭示地点";
                var threats = PublicItems(model,"EngagedWith",i).Where(e=>!PublicFlag(e,"exhausted")).Select(e=>CallName(model,e)).ToArray();
                var assets = PublicItems(model,"AssetsOf",i)
                    .Where(a=>!PublicFlag(a,"facedown") && !PublicFlag(a,"faceDown") && Str(Part(CardRaw(a),"placement"),"tag")=="InPlayArea")
                    .ToDictionary(a=>Value(a,"Id"),a=>CallName(model,a));
                int damage = Count(i,"Damage"), horror = Count(i,"Horror");
                return new PublicInvestigator(CallName(model,i),place,Count(i,"Clues"),Count(i,"Resources"),damage,horror,
                    Count(i,"Health")-damage,Count(i,"Sanity")-horror,Count(i,"Actions"),PublicFlag(i,"defeated"),PublicFlag(i,"resigned"),threats,assets);
            });
            var foes = Items(model,"Enemies").ToDictionary(e=>Value(e,"Id"),
                e=>new PublicEnemy(CallName(model,e),Count(e,"Damage"),Count(e,"EnemyHealth"),PublicFlag(e,"exhausted")));
            var places = Items(model,"Locations").Where(l=>IsRevealed(model,l))
                .ToDictionary(l=>Value(l,"Id"),l=>new PublicLocation(CallName(model,l),Count(l,"Clues")));
            var act = Property(model,"Act");
            return new PublicBoard(Value(Property(model,"Me"),"Id"),state.Round,Value(model,"Phase"),Value(act,"Code"),
                CallName(model,act),act == null ? 0 : Convert.ToInt32(Call(screen,"ActClueCost",model,act)),
                Convert.ToInt32(Property(model,"TotalDoom")),Property(model,"IsOver") is true,actors,foes,places,ReadPublicTest(model));
        }
        catch (Exception e)
        {
            GD.Print("COMPANION_REVIEW_UNAVAILABLE "+e.GetBaseException().GetType().Name);
            return null;
        }
    }

    private static PublicTest ReadPublicTest(object model)
    {
        if (Property(model,"InSkillTest") is not true || Property(model,"SkillTest") is not JsonElement raw) return null;
        var result = Part(raw,"result");
        string tag = Str(result,"tag");
        int? margin = null;
        if (tag is "SucceededBy" or "FailedBy")
        {
            margin = ClientDisplay.SkillMargin(result,Part((JsonElement)Property(model,"Game"),"skillTestResults"));
            if (margin is int value) margin = tag=="FailedBy" ? -Math.Abs(value) : Math.Abs(value);
        }
        var committed = (IEnumerable)Property(model,"CommittedCardIds");
        return new PublicTest(Str(raw,"id"),Number(raw,"modifiedSkillValue"),Number(raw,"modifiedDifficulty"),tag,margin,
            committed?.Cast<object>().Count() ?? 0);
    }

    private static string PublicChoiceBasis(object table,object model,object[] choices,int index)
    {
        string fallback = choices.Length == 1 ? "当前牌桌只有这一项合法操作。" : "当前规则允许这项操作，具体效果以牌桌结算为准。";
        try
        {
            string id = ActionId(index);
            return SpecializedTactics(table,model,choices)?.actions.FirstOrDefault(a=>a.id==id)?.reason
                ?? VisibleTactics(table,model,choices).actions.FirstOrDefault(a=>a.id==id)?.reason
                ?? fallback;
        }
        catch
        {
            return fallback;
        }
    }

    private static string PublicPlayTitle(object table,object model,object choice,string title)
    {
        if (choice == null) return title;
        try
        {
            if (Convert.ToString(Call(model,"ActionVerb",choice))=="Move")
            {
                var dest = table.GetType().GetMethod("MoveDestination",Flags).Invoke(null,new[]{model,choice});
                if (dest != null && !IsRevealed(model,dest)) return "前往未揭示地点";
            }
        }
        catch { }
        return title;
    }

    private static void ReviewPlayedChoice(object table,TableState state,object model)
    {
        var played = playInProgress;
        playInProgress = null;
        if (played == null || playSpeed != PlaySpeed.Thinking || played.Plan.State.Id != state.Id ||
            played.Plan.State.Sequence > state.Sequence || !Owns(state,played.Plan.State.Player)) return;
        if (played.Plan.State.Sequence == state.Sequence && Equals(played.Plan.State.Revision,state.Revision))
        {
            reviewUntil = PlayClock + 2400;
            ShowPlayNotice(played.Actor+" · 等待确认","牌桌尚未确认本步产生变化。后续以牌桌显示为准。");
            GD.Print($"COMPANION_PACE_UNCONFIRMED seq={state.Sequence} at={PlayClock}");
            return;
        }
        var after = CapturePublicBoard(model,state);
        if (after?.Test != null)
        {
            // The native client can apply revealed results without another companion submission.
            testResolution = new TestResolution(played,state,after with { ActorId=played.Before?.ActorId ?? after.ActorId });
        }
        else if (after != null && played.Before?.Test != null) testResolution = null;
        ShowPlayReview(table,state,model,played,played.Before,after,false);
    }

    private static void ObserveTestResolution(object table,TableState state,object model)
    {
        var test = testResolution;
        if (test == null || state.Id != test.Observed.Id || !Owns(state,test.Played.Plan.State.Player)) return;
        if (test.Settled == null && state.Sequence > test.Observed.Sequence)
        {
            var current = ReadPublicTest(model);
            if (current != null && current.Id == test.Before.Test.Id)
            {
                if (current.Result is "SucceededBy" or "FailedBy")
                    testResolution = test with { Observed=state,Before=test.Before with { Test=current } };
                return;
            }
            var snapshot = CapturePublicBoard(model,state);
            if (snapshot == null) return;
            testResolution = test = test with { Settled=state,After=snapshot with { Test=null } };
        }
        if (test.Settled == null || WaitingForPlayReview) return;
        testResolution = null;
        ShowPlayReview(table,test.Settled,model,test.Played,test.Before,test.After,true);
    }

    private static void ShowPlayReview(object table,TableState state,object model,PlayInProgress played,
        PublicBoard before,PublicBoard after,bool nativeResolution)
    {
        var changes = ComparePublicBoards(before,after).ToArray();
        bool ongoing = !nativeResolution && after?.Test != null;
        string details = before == null || after == null ? "这一步完成，暂时读不到完整的牌桌变化。"
            : changes.Length == 0 ? "这一步完成，暂未看到线索、伤势或场上牌变化。" : string.Join("；",changes.Take(4))+"。";
        string next = ReviewNextStep(table,state,model,before,ongoing || after == null ? after : after with { Test=null },played.Plan);
        string heading = played.Actor+(ongoing ? " · 检定进行中" : nativeResolution ? " · 检定结算复盘" : " · 出牌复盘");
        string summary = details+"\n"+next;
        string message = Short(played.Plan.Title,55)+"\n"+summary;
        ShowPlayNotice(heading,message);
        ulong now = PlayClock, hold = ReadingTime(message,changes.Length > 0 ? 3400 : 2700);
        reviewUntil = now + hold;
        if (played.Remember && changes.Length > 0 && automatic.Contains(played.Plan.State.Player))
            playReviews[played.Plan.State.Player] = summary.Replace("\n"," ");
        GD.Print($"COMPANION_PACE_REVIEW seat={SeatNumber(played.Plan.State.Player)} from={played.Plan.State.Sequence} seq={state.Sequence} at={now} hold={hold} ongoing={ongoing} changes={changes.Length} choice={played.Plan.Title} summary={summary.Replace("\n"," ")}");
    }

    private static IEnumerable<string> ComparePublicBoards(PublicBoard before,PublicBoard after)
    {
        if (before == null || after == null) yield break;
        var test = after.Test;
        var previousTest = before.Test;
        if (test != null && test.Result is "SucceededBy" or "FailedBy" &&
            (previousTest == null || test.Id!=previousTest.Id || test.Result!=previousTest.Result || test.Margin!=previousTest.Margin))
        {
            string outcome = test.Result=="SucceededBy" ? "成功" : "失败";
            string margin = test.Margin is int m ? $"（差值 {m:+0;-0;0}）" : "";
            yield return "本次检定公开结果为"+outcome+margin+"，仍待应用效果";
        }
        else if (test != null && (previousTest == null || test.Id!=previousTest.Id))
            yield return test.Skill is int skill && test.Difficulty is int difficulty
                ? $"进入检定，当前技能 {skill} 对难度 {difficulty}" : "进入技能检定";
        else if (test != null && previousTest != null && (test.Committed!=previousTest.Committed || test.Skill!=previousTest.Skill))
        {
            if (test.Committed!=previousTest.Committed) yield return $"投入牌数 {previousTest.Committed}→{test.Committed}";
            if (test.Skill!=previousTest.Skill && test.Skill is int changedSkill)
                yield return test.Difficulty is int target ? $"技能值变为 {changedSkill}，难度 {target}" : $"技能值变为 {changedSkill}";
        }
        else if (test == null && previousTest != null)
            yield return previousTest.Result switch {
                "SucceededBy" => "技能检定成功，检定窗口已结束",
                "FailedBy" => "技能检定失败，检定窗口已结束",
                _ => "技能检定窗口已结束"
            };

        if (before.Act != after.Act && after.ActName.Length>0) yield return "幕推进至《"+after.ActName+"》";
        foreach (var (id,inv) in after.Investigators.OrderByDescending(row=>row.Key==before.ActorId))
        {
            if (!before.Investigators.TryGetValue(id,out var old)) continue;
            if (old.Clues!=inv.Clues) yield return $"{inv.Name}的线索 {old.Clues}→{inv.Clues}";
            if (!old.Defeated && inv.Defeated) yield return inv.Name+"被击败";
            if (!old.Resigned && inv.Resigned) yield return inv.Name+"已撤退";
            if (old.Place!=inv.Place && inv.Place.Length>0) yield return inv.Name+"到达"+inv.Place;
            if (old.Damage!=inv.Damage) yield return $"{inv.Name}的伤害 {old.Damage}→{inv.Damage}";
            if (old.Horror!=inv.Horror) yield return $"{inv.Name}的恐惧 {old.Horror}→{inv.Horror}";
            foreach (var asset in inv.Assets.Where(a=>!old.Assets.ContainsKey(a.Key)))
                yield return $"{inv.Name}将《{asset.Value}》置入场上";
        }
        foreach (var (id,enemy) in before.Enemies)
        {
            if (!after.Enemies.TryGetValue(id,out var current)) yield return enemy.Name+"已离开场上";
            else
            {
                if (enemy.Damage!=current.Damage) yield return $"{current.Name}的伤害 {enemy.Damage}→{current.Damage}";
                if (!enemy.Exhausted && current.Exhausted) yield return current.Name+"已横置";
                if (enemy.Exhausted && !current.Exhausted) yield return current.Name+"已重置";
            }
        }
        foreach (var (id,enemy) in after.Enemies)
            if (!before.Enemies.ContainsKey(id)) yield return enemy.Name+"进入场上";
        foreach (var (id,place) in after.Locations)
        {
            if (!before.Locations.TryGetValue(id,out var old)) yield return $"{place.Name}已揭示，有 {place.Clues} 个线索";
            else if (old.Clues!=place.Clues) yield return $"{place.Name}的地点线索 {old.Clues}→{place.Clues}";
        }
        if (before.Investigators.TryGetValue(before.ActorId,out var actorBefore) && after.Investigators.TryGetValue(before.ActorId,out var actorAfter))
        {
            if (actorBefore.Resources!=actorAfter.Resources) yield return $"{actorAfter.Name}的资源 {actorBefore.Resources}→{actorAfter.Resources}";
            if (actorBefore.Actions!=actorAfter.Actions) yield return $"{actorAfter.Name}的剩余行动 {actorBefore.Actions}→{actorAfter.Actions}";
        }
        if (before.Doom!=after.Doom) yield return $"牌桌毁灭 {before.Doom}→{after.Doom}";
        if (before.Round!=after.Round) yield return $"进入第 {after.Round} 轮";
    }

    private static string ReviewNextStep(object table,TableState state,object model,PublicBoard before,PublicBoard after,PlannedPlay plan)
    {
        if (after == null || before == null) return "下一步以牌桌给出的合法操作为准。";
        if (after.Over) return "本局已结束，查看场景结局。";
        if (after.Test is PublicTest test)
        {
            if (test.Result is "SucceededBy" or "FailedBy") return "接下来应用检定效果，再核对线索、伤害或场景进度。";
            if (test.Skill is int skill && test.Difficulty is int difficulty)
                return skill<=difficulty ? "当前技能余量偏低。有投入或加值机会时，先衡量本次检定的收益。"
                    : "当前技能高于难度，留意混沌标记和可用响应，再看最终结果。";
            return "等待检定完成，再按进入场上的实际效果判断。";
        }
        bool sameSeat = state.Player==plan.State.Player && OwnQuestion(table,state,model);
        string future = sameSeat ? "下一步" : "该调查员下次行动时";
        var actor = after.Investigators.GetValueOrDefault(before.ActorId);
        if (actor == null || actor.Resigned || actor.Defeated) return "后续由仍在场的调查员处理。";
        if (actor.Life<=1 || actor.Sanity<=1) return future+"先避开会造成伤害或恐惧的行动，留意队友支援。";
        if (actor.Threats.Length>0) return future+"先处理"+actor.Threats[0]+"，再考虑可能触发借机攻击的操作。";
        if (before.Act!=after.Act) return future+"核对新幕目标与当前场上威胁。";
        if (sameSeat && Value(model,"QuestionTag")!="PlayerWindowChooseOne" && LegalChoices(model).Length>0)
            return "牌桌还有后续选择，先处理本步的响应或费用。";
        if (sameSeat && actor.Actions==0 && Value(model,"QuestionTag")=="PlayerWindowChooseOne")
            return "常规行动已用完，核对可用免费能力或准备结束回合。";
        if (after.ActCost>0 && after.Investigators.Values.Where(i=>!i.Resigned && !i.Defeated).Sum(i=>i.Clues)>=after.ActCost)
            return $"团队线索已达 {after.ActCost}。{future}核对当前幕的支付时机和位置要求。";
        var old = before.Investigators.GetValueOrDefault(before.ActorId);
        if (before.Test?.Result=="FailedBy" && old!=null && old.Clues==actor.Clues)
            return future+"若要再试同类检定，可先准备加值、争取队友投入，或者改做更稳妥的行动。";
        var asset = old == null ? null : actor.Assets.FirstOrDefault(a=>!old.Assets.ContainsKey(a.Key)).Value;
        if (asset != null) return future+"可按《"+asset+"》的牌面能力安排后续行动。";
        var place = after.Locations.Values.FirstOrDefault(l=>l.Name==actor.Place);
        if (place?.Clues>0 && after.ActCost>0) return $"{future}还可考虑调查{place.Name}的 {place.Clues} 个线索。";
        if (place?.Clues==0 && after.ActCost>0) return future+"优先看有线索的地点或当前幕能力。";
        return future+"依据当前目标和剩余行动决定是否准备、移动或补给。";
    }
}
