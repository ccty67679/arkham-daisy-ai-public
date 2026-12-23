using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace LocalCompanion;

public static partial class Companion
{
    private static TableAdvice AdvancedTomeTactics(object model, object[] choices)
    {
        const string abyss = "07159", necro = "60233", priest = "01116";
        var me = Property(model, "Me");
        string Code(object entity) => Value(entity, "Code").TrimStart('c');
        string stage = Code(Property(model, "Act"));
        if (roster.Length != 1 || Code(me) != "01002" || stage is not ("01108" or "01109" or "01110")) return null;

        var owned = PublicItems(model, "AssetsOf", me).ToArray();
        var tome = owned.FirstOrDefault(asset => Code(asset) == abyss);
        var grimoire = owned.FirstOrDefault(asset => Code(asset) == necro);
        bool isBook(string code) => code is abyss or necro;
        string card(object choice) => Gathering.CoreCatalog.Normalize(Value(choice, "CardCode"));
        if (stage == "01108" && Value(model, "QuestionTag") == "PlayerWindowChooseOne" &&
            Convert.ToInt32(Call(model, "Actions", me)) >= 2 && owned.Length == 0 &&
            !PublicItems(model, "EngagedWith", me).Any())
        {
            var hand = ((System.Collections.Generic.IEnumerable<(string Id,string Code)>)Call(model, "Hand", me))
                .Select(c => Gathering.CoreCatalog.Normalize(c.Code)).ToHashSet();
            // Deduction can take both Study clues in one test. Use the spare
            // action for a soak ally when no combat asset or attack event is ready.
            if (hand.Contains("01039") && !hand.Overlaps(new[]{"07159","60233","01060","05118","06201"}))
            {
                int medic = Array.FindIndex(choices, c => card(c) == "08083" &&
                    ContainsTag(Part(CardRaw(c), "messages"), "InitiatePlayCardWithWindows"));
                if (medic >= 0) return new(stage, 0, 0, 0, false, new[]{
                    new Advice(ActionId(medic), 128, "《推理》有机会一次拿齐书房线索，手里没有战斗工具。先下医学生，进下一间房时可以分担伤害或恐惧。")});
            }
        }
        if (tome == null && grimoire == null && !choices.Any(choice => isBook(card(choice)))) return null;

        int count(object entity, string field) => Convert.ToInt32(Call(model, field, entity));
        int token(object asset, string kind)
        {
            var tokens = Part(CardRaw(asset), "tokens");
            return tokens.ValueKind == JsonValueKind.Array
                ? tokens.EnumerateArray().Where(t => t[0].GetString() == kind).Sum(t => t[1].GetInt32()) : 0;
        }
        var here = Property(model, "MyLocation");
        var enemies = PublicItems(model, "EngagedWith", me).ToArray();
        var local = Items(model, "Enemies").Where(e => Equals(Call(model, "LocationOf", e), Call(model, "LocationOf", me))).ToArray();
        var target = enemies.Concat(local).Distinct().OrderByDescending(e => Code(e) == priest)
            .ThenByDescending(e => Number(CardRaw(e), "healthDamage") ?? 0).FirstOrDefault();
        int life(object enemy) => count(enemy, "EnemyHealth") - count(enemy, "Damage");
        bool dangerous = enemies.Any(e => !PublicFlag(e, "exhausted"));
        int hp = count(me, "Health") - count(me, "Damage");
        int sanity = count(me, "Sanity") - count(me, "Horror");
        // Bind this public response to the explicit target of PlaceTokens_.
        // A different exhausted tome can be in play. Never infer order from a previous turn.
        if (tome != null && owned.Count(a => Code(a)==abyss)>1 && Value(model,"QuestionTag")=="ChooseOne")
        {
            var placements = choices.Select(CardRaw).Where(row =>
                Str(row,"label")=="$cards.label.abyssalTome2.placeDoom").ToArray();
            if(placements.Length==1)
            {
                var steps=Part(placements[0],"messages");
                if(steps.ValueKind==JsonValueKind.Array && steps.GetArrayLength()==1 && Str(steps[0],"tag")=="TokenMessage")
                {
                    var spec=Part(steps[0],"contents");
                    var fields=Part(spec,"contents");
                    if(Str(spec,"tag")=="PlaceTokens_" && fields.ValueKind==JsonValueKind.Array && fields.GetArrayLength()==4 &&
                       Str(fields[1],"tag")=="AssetTarget" && fields[2].ToString()=="Doom" && fields[3].ToString()=="1")
                    {
                        string id=Str(fields[1],"contents");
                        var ability=Part(fields[0],"contents");
                        bool same=Str(fields[0],"tag")=="AbilitySource" &&
                            ability.ValueKind==JsonValueKind.Array && ability.GetArrayLength()==2 &&
                            Str(ability[0],"tag")=="AssetSource" && Str(ability[0],"contents")==id &&
                            ability[1].ToString()=="1";
                        var matches=owned.Where(a=>Code(a)==abyss && Value(a,"Id")==id).ToArray();
                        if(same && id.Length>0 && matches.Length==1)
                        {
                            var source=matches[0];
                            Godot.GD.Print($"COMPANION_BIND30 first={token(tome,"Doom")} used={token(source,"Doom")}");
                            tome=source;
                        }
                    }
                }
            }
        }
        int doom = tome == null ? 0 : token(tome, "Doom");
        int secrets = grimoire == null ? 0 : token(grimoire, "Secret");
        int agendaRoom = Convert.ToInt32(Property(model, "DoomThreshold")) -
            Convert.ToInt32(Call(model, "AgendaDoomCount", Property(model, "Agenda")));
        bool hasLita = owned.Any(e => Code(e) == "01117");
        bool monster = target != null && (Code(target) == priest || Convert.ToString(Call(model, "Name", target)).Contains("食尸鬼"));
        int hit = 1 + doom + (hasLita && monster ? 1 : 0);
        bool immediateKill = target != null && life(target) <= hit + 1;
        // One doom will also be placed in the next mythos phase. Spend that
        // last round only when the extra damage can finish the immediate threat.
        bool addDoom = doom < 3 && (agendaRoom >= 3 || immediateKill && life(target) > hit);
        bool edge31=false;
        if (!addDoom && tome!=null && target!=null && Code(target)==priest && stage=="01110" &&
            agendaRoom==2 && doom<3 && life(target)<=hit &&
            enemies.Concat(local).Select(e=>Value(e,"Id")).Distinct().Count()==1)
        {
            bool haunted31=Items(model,"Treacheries").Any(t=>Code(t)=="01098"&&
                Str(Part(CardRaw(t),"placement"),"contents")==Value(me,"Id"));
            int base31=(Number(CardRaw(me),"intellect")??5)-(haunted31?1:0);
            var bag31=Items(model,"ChaosFaces").Select(o=>o.ToString()).ToArray();
            bool bad31=owned.Any(e=>Code(e)=="01009");
            int bonus31=owned.Any(e=>Code(e)=="01117"&&!PublicFlag(e,"exhausted"))?1:0;
            edge31=Safety31.Ink(doom,agendaRoom,life(target),bonus31,base31,bag31,1,bad31);
            if (choices.Any(o=>Str(CardRaw(o),"label")=="$cards.label.abyssalTome2.placeDoom"))
            {
                double p0=Bag30.Eval(bag31,base31+doom,4,1,bad31).Pass;
                double p1=Bag30.Eval(bag31,base31+doom+1,4,1,bad31).Pass;
                Godot.GD.Print($"COMPANION_INK31 marks={doom} room={agendaRoom} skill={base31+doom} gap={life(target)} before={p0} after={p1} add={edge31}");
            }
            addDoom=edge31;
        }
        string tag = Value(model, "QuestionTag");
        int actions = count(me, "Actions");
        var lita = Items(model, "Assets").FirstOrDefault(a => Code(a) == "01117");
        bool atExit = Code(here) == "01115" && stage == "01110" && target != null && Code(target) == priest &&
            life(target) <= 2 && enemies.Count(e => !PublicFlag(e, "exhausted")) <= 1 && hp > 1;
        bool canAbsorbMiss = atExit && hasLita && hp + (Number(CardRaw(lita), "health") ?? 0) - count(lita, "Damage")
            > 2 * (Number(CardRaw(target), "healthDamage") ?? 0) &&
            sanity + (Number(CardRaw(lita), "sanity") ?? 0) - count(lita, "Horror")
            > 2 * (Number(CardRaw(target), "sanityDamage") ?? 0);
        var test = (JsonElement)Property(model, "SkillTest");
        string skillAction = Str(test, "action");
        var skillTarget = Part(test, "target");
        bool talking = skillAction == "Parley" && lita != null && Str(skillTarget,"contents") == Value(lita,"Id");
        bool fighting = skillAction == "Fight" && target != null && Str(skillTarget,"contents") == Value(target,"Id");
        bool canTakeRetaliation = target != null && (PublicFlag(target, "exhausted") ||
            hp > (Number(CardRaw(target), "healthDamage") ?? 0) && sanity > (Number(CardRaw(target), "sanityDamage") ?? 0));
        var taken = Part(CardRaw(me), "actionsTaken");
        // The first Tome activation uses Daisy's extra action. If a legal
        // Razor can finish the enemy, this leaves all three normal actions.
        bool tomeAndRazor = tome != null && tag == "PlayerWindowChooseOne" && stage == "01109" &&
            actions >= 3 && taken.ValueKind == JsonValueKind.Array && taken.GetArrayLength() == 0 &&
            here != null && count(here, "Clues") == 0 && enemies.Length == 1 && target == enemies[0] &&
            Code(target) is ("01118" or "01119" or "01160" or "01161") && life(target) <= hit + 3 &&
            choices.Any(c => card(c) == "06201" && ContainsTag(Part(CardRaw(c),"messages"), "InitiatePlayCardWithWindows"));
        bool discardBag = tag == "ChooseOne" && stage == "01110" && tome != null &&
            !PublicFlag(tome,"exhausted") && target != null && Code(target) == priest && enemies.Contains(target) &&
            life(target) <= hit && choices.Any(c => Str(Part(CardRaw(c),"target"),"contents") == Value(tome,"Id") &&
                ContainsTag(Part(CardRaw(c),"messages"),"Discard")) &&
            owned.Sum(a => {
                var slots = Part(CardRaw(a), "slots");
                return slots.ValueKind == JsonValueKind.Array ? slots.EnumerateArray().Count(s=>s.GetString()=="HandSlot") : 0;
            }) <= 2;
        var advice = new List<Advice>();
        for (int i = 0; i < choices.Length; i++)
        {
            var option = choices[i];
            var raw = CardRaw(option);
            var ability = Part(raw, "ability");
            string code = Str(ability, "cardCode").TrimStart('c');
            int index = Number(ability, "index") ?? 0;
            string label = Str(raw, "label");
            var messages = Part(raw, "messages");
            string kind = Value(option, "Tag");
            void prefer(int priority, string why) => advice.Add(new Advice(ActionId(i), priority, why));

            if (discardBag && kind == "TargetLabel" && ContainsTag(messages,"Discard") &&
                Str(Part(raw,"target"),"tag") == "AssetTarget" && owned.Any(a => Code(a) == "01008" &&
                    Value(a,"Id") == Str(Part(raw,"target"),"contents")))
                prefer(151, "祭司已进入就绪典籍的伤害范围。当前支援最多占两个手部槽，舍弃手提包后仍可保住书籍和最后一击。");
            else if (atExit && tag == "PlayerWindowChooseOne" && !hasLita && actions >= 2 && secrets >= 2 &&
                Convert.ToString(Call(model,"ActionVerb",option)) == "Parley" && code == "01115")
                prefer(148, "还有两动和两个秘密。谈判不会引发借机攻击，谈成后还可用丽塔的加伤击倒祭司，失败仍可撤退。");
            else if (atExit && tag == "PlayerWindowChooseOne" && hasLita && canAbsorbMiss && secrets >= 1 &&
                code == priest && Convert.ToString(Call(model,"ActionVerb",option)) == "Fight" &&
                Convert.ToInt32(Call(model,"SkillValue",me,"combat")) + 2 * secrets >= count(target,"EnemyFight"))
                prefer(148, "祭司已在普通攻击加丽塔响应的伤害范围内。秘密能提高本次技能，丽塔和黛西也能承受失手后的攻击。");
            else if (atExit && code == necro && index == 1 && Str(test,"step") == "SkillTestFastWindow1" &&
                ((talking && secrets >= 2) || (fighting && hasLita && secrets >= 1)) &&
                (Number(test,"modifiedSkillValue") ?? 0) < (Number(test,"modifiedDifficulty") ?? 4) + 2)
                prefer(149, talking ? "为谈判加两点技能，并留下至少一个秘密给后续攻击。" : "花一个秘密给收尾攻击加两点技能。");
            else if (grimoire != null && code == necro && index == 4 && enemies.Any(e =>
                Code(e) == priest || life(e) is 2 or 3 && !PublicFlag(e, "exhausted")))
                prefer(146, "花四个秘密直接造成三点伤害，立即处理已交战的威胁。");
            else if (tome != null && code == abyss && index == 1 && target != null &&
                (canTakeRetaliation || immediateKill) && (Code(target) == priest || life(target) <= hit + (addDoom ? 1 : 0) || tomeAndRazor) &&
                !(Code(here) == "01115" && dangerous && !canTakeRetaliation && !immediateKill))
                prefer(140, "典籍已就绪，按目前的毁灭数用最强属性攻击。黛西可能还有专用书籍行动。");
            else if (tome != null && tag == "ChooseOne" && (label == "$cards.label.abyssalTome2.placeDoom" && addDoom ||
                label == "$cards.label.abyssalTome2.doNotPlaceDoom" && !addDoom))
                prefer(142, edge31 ? "伤害已够击杀，按公开混沌袋，多加一个毁灭还能提高这次命中率。" : addDoom ? "公开议程尚有时间，或多一点伤害即可击败眼前的敌人。" : "保留本轮议程余量，使用书上现有的毁灭。");
            else if (tome != null && tag == "ChooseOne" && label.StartsWith("Use {") && label.EndsWith("}") &&
                ContainsTag(messages, "ChooseFightEnemy_") && owned.Any(a => Code(a) == abyss && Value(a, "Id") is { Length: > 0 } id && messages.GetRawText().Contains(id)))
            {
                string skill = label.Substring(5, label.Length - 6);
                if (skill is "intellect" or "willpower" or "combat")
                    prefer(135 + Convert.ToInt32(Call(model, "SkillValue", me, skill)), "按当前公开技能值挑选这本书的攻击属性。");
            }
            else if (tag == "PlayerWindowChooseOne" && !dangerous && kind == "TargetLabel" && isBook(card(option)) &&
                ContainsTag(messages, "InitiatePlayCardWithWindows") && (actions <= 1 || here != null && count(here,"Clues") == 0) &&
                (card(option) == necro && grimoire == null || card(option) == abyss && tome == null))
                prefer(card(option) == necro ? 112 : 110, "当前可安全装备手中的战斗用书，保留后续书籍动作或快速能力。");
            else if (secrets >= 4 && tag == "ChooseOne" && kind == "TargetLabel" && ContainsTag(messages, "Discard") &&
                Str(Part(raw,"target"),"tag") == "AssetTarget" && Value(grimoire,"Id") != Str(Part(raw,"target"),"contents") &&
                choices.Any(c => Str(Part(CardRaw(c),"target"),"contents") == Value(grimoire,"Id") && ContainsTag(Part(CardRaw(c),"messages"),"Discard")))
                prefer(116, "本次必须弃掉一张支援，保住还有四个以上秘密的高阶死灵之书。");
        }
        return advice.Count == 0 ? null : new(stage, 0, 0, 0, dangerous, advice.ToArray());
    }
}
