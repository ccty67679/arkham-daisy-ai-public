using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

namespace LocalCompanion;

public static partial class Companion
{
    // Inspect only the encounter card revealed in this optional response.
    private static bool WardResponse(object[] choices,string code)
    {
        foreach(var c in choices){
            if(Value(c,"Tag")!="TargetLabel" || Gathering.CoreCatalog.Normalize(Value(c,"CardCode"))!="01065")continue;
            var messages=Part(CardRaw(c),"messages");
            if(messages.ValueKind!=JsonValueKind.Array)continue;
            foreach(var message in messages.EnumerateArray()){
                var args=Part(message,"contents");
                if(Str(message,"tag")!="InitiatePlayCardWithWindows" || args.ValueKind!=JsonValueKind.Array ||
                    args.GetArrayLength()<5 || args[4].ValueKind!=JsonValueKind.Array)continue;
                foreach(var window in args[4].EnumerateArray()){
                    var type=Part(window,"windowType"); var draw=Part(type,"contents");
                    if(Str(type,"tag")=="DrawCard" && draw.ValueKind==JsonValueKind.Array && draw.GetArrayLength()>1 &&
                        Str(Part(draw[1],"contents"),"cardCode").TrimStart('c')==code)return true;
                }
            }
        }
        return false;
    }

    // Only visible cards and the current native menu are used. Never enqueue
    // the second action: paying for the first can change cost, soak and targets.
    private static TableAdvice HallwayPlan(object table,object model,object[] choices)
    {
        string Code(object x)=>Value(x,"Code").TrimStart('c');
        var me=Property(model,"Me");
        var location=Property(model,"MyLocation");
        if(roster.Length!=1 || Code(me)!="01002" || location==null ||
            Value(model,"Difficulty")!="Standard" || Items(model,"Investigators").Length!=1 ||
            Str((JsonElement)Property(model,"Scenario"),"id").TrimStart('c')!="01104")return null;
        var stage=Code(Property(model,"Act"));
        bool hall=Code(location)=="01112";
        if(stage is not ("01109" or "01110") || !hall && (stage=="01110" || Code(location) is not ("01113" or "01114")))return null;
        string tag=Value(model,"QuestionTag");
        var owned=PublicItems(model,"AssetsOf",me);
        var hand=((IEnumerable<(string Id,string Code)>)Call(model,"Hand",me))
            .Select(h=>(h.Id,Code:Gathering.CoreCatalog.Normalize(h.Code))).ToArray();
        bool Tool(string c)=>c is "07159" or "60233" or "01060" or "06201";
        bool hasTool=owned.Any(c=>Tool(Code(c))) || hand.Any(c=>Tool(c.Code));
        int Count(object item,string field)=>Convert.ToInt32(Call(model,field,item));
        int Stat(string skill)=>Convert.ToInt32(Call(model,"SkillValue",me,skill));
        object Asset(string code)=>owned.FirstOrDefault(x=>Code(x)==code);
        int Tokens(object a,string type){
            var raw=Part(CardRaw(a),"tokens");
            return raw.ValueKind==JsonValueKind.Array ? raw.EnumerateArray()
                .Where(x=>x[0].GetString()==type).Sum(x=>x[1].GetInt32()) : 0;
        }
        int At(Func<object,bool> match)=>Array.FindIndex(choices,c=>Property(c,"Enabled") is true && match(c));
        JsonElement Ability(object c)=>Part(CardRaw(c),"ability");
        int AbilityOf(string code,int n)=>At(c=>Str(Ability(c),"cardCode").TrimStart('c')==code &&
            Number(Ability(c),"index")==n);
        int Play(string code)=>At(c=>Value(c,"Tag")=="TargetLabel" &&
            hand.Any(h=>h.Code==code && h.Id==Value(c,"TargetId")) &&
            ContainsTag(Part(CardRaw(c),"messages"),"InitiatePlayCardWithWindows"));
        var ready=PublicItems(model,"EngagedWith",me).Where(x=>!PublicFlag(x,"exhausted")).ToArray();
        int hp=Count(me,"Health")-Count(me,"Damage"),san=Count(me,"Sanity")-Count(me,"Horror"),actions=Count(me,"Actions");
        TableAdvice Pick(int i,string phase,string reason){
            if(System.Environment.GetEnvironmentVariable("ARKHAM_COMPANION_TRACE")=="1")
                GD.Print($"COMPANION_APPROACH phase={phase} hp={hp} sanity={san} actions={actions} pick={ActionId(i)} {reason}");
            return new(stage,0,Count(me,"Clues"),0,ready.Length>0,new[]{new Advice(ActionId(i),158,reason)});
        }
        if(hall && tag=="ChooseOne" && Property(model,"InSkillTest") is true){
            int card=ClearStackedFear(table,model,me,choices,hand);
            if(card>=0)return Pick(card,"clearfear","两张呆若木鸡叠加，下轮首次移动要用三动。投入意志图标，争取解除一张，给进客厅后留出撤退行动。");
        }
        if(!hasTool && !(hall && tag=="PlayerWindowChooseOne"))return null;
        var tome=Asset("07159");var book=Asset("60233");var spell=Asset("01060");
        int secrets=Tokens(book,"Secret"),charges=Tokens(spell,"Charge");
        // Insert inside HallwayPlan. Compare public outcomes only, never a queue.
        if(ready.Length==1 && hp>0 && san>0){
            var foe10=ready[0]; string code10=Code(foe10);
            bool small10=!hall && stage=="01109" && code10 is "01160" or "01161";
            int hit10=Number(CardRaw(foe10),"healthDamage")??0;
            int fear10=Number(CardRaw(foe10),"sanityDamage")??0;
            int left10=Count(foe10,"EnemyHealth")-Count(foe10,"Damage");
            int clues10=Count(me,"Clues");
            // In this solo scenario there are three clues to pay at the end of round.
            int goal10=small10?Convert.ToInt32(Call(table,"ActClueCost",model,Property(model,"Act"))):0;
            double Odds10(int lead){
                var bag=Items(model,"ChaosFaces").Select(f=>f.ToString()).ToArray();
                int localGhouls=1+Items(model,"Enemies").Count(e=>Value(e,"Id")!=Value(foe10,"Id") &&
                    Code(e) is "01160" or "01161" or "01116" or "01118" or "01119" &&
                    Equals(Call(model,"LocationOf",e),Call(model,"LocationOf",me)));
                // Unsupported extra draws are scored as misses. One curse is expanded exactly.
                int pass(int n)=>DoorSuccess(bag,n,localGhouls,Asset("01009")!=null);
                int extra=bag.Count(f=>f=="CurseToken");
                if(bag.Length<2)return 0;
                return (pass(lead)+(extra==1?(double)pass(lead-2)/(bag.Length-1):0))/bag.Length;
            }
            bool trace10=System.Environment.GetEnvironmentVariable("ARKHAM_COMPANION_TRACE")=="1";
            if(small10 && tag=="PlayerWindowChooseOne" && actions==2 && goal10>0 &&
                Part(CardRaw(me),"actionsTaken").ValueKind==JsonValueKind.Array &&
                Part(CardRaw(me),"actionsTaken").EnumerateArray().Any(a=>a.ValueKind==JsonValueKind.Array &&
                    a.EnumerateArray().Any(v=>v.ValueKind==JsonValueKind.String && v.GetString()=="Evade")) &&
                AbilityOf(code10,101)>=0){
                bool investigate10=clues10<goal10 && Count(location,"Clues")>0;
                int step10=investigate10?AbilityOf(Code(location),103):AbilityOf("01112",104);
                bool fits10=step10>=0 && FirstActionSurcharge(CardRaw(me),investigate10?"Investigate":"Move")==0;
                int knife10=Play("06201");
                bool alternative10=AbilityOf("07159",1)>=0 || AbilityOf("01060",1)>=0 ||
                    AbilityOf("60233",4)>=0 || Play("01036")>=0;
                bool reserve10=hp>hit10 && san>fear10 && hit10+fear10>0;
                int power10=Stat("combat")+Stat("willpower");
                int vs10=Count(foe10,"EnemyFight");
                var attack10=Odds10(power10-vs10);
                var dodge10=Odds10(Stat("agility")-Count(foe10,"EnemyEvade"));
                // A miss leaves one retry. Compare two unassisted evades against
                // knife + an evade, accounting for one exposure on double miss.
                double harm10=(double)hit10/hp+(double)fear10/san;
                double Score10(double p)=>p-(1-p)*(1-dodge10)*harm10;
                bool pick10=knife10>=0 && Count(me,"Resources")>=2 && !alternative10 && fits10 &&
                    left10 is >=2 and <=3 && clues10<goal10 && reserve10 && power10>=vs10 &&
                    FirstActionSurcharge(CardRaw(me),"Fight")==0 && Score10(attack10)>Score10(dodge10)+0.15;
                if(trace10)GD.Print($"COMPANION_BREAKOUT policy=breakout usable={pick10} blade={knife10} other={alternative10} next={step10} attack={attack10:F3} evade={dodge10:F3} hit={hit10}/{fear10} projected={Score10(attack10):F3}/{Score10(dodge10):F3}");
                if(pick10)return Pick(knife10,"breakout",$"躲避后仍被缠住，剩两动。利刃 {power10} 对 {vs10}，命中能清掉敌人，留一动{(investigate10?"调查":"回走廊")}。直接行动会挨打，失手再看能否躲开。");
            }
            if(tag=="WindowChooseOne" && Property(model,"InSkillTest") is true && secrets is 2 or 3 &&
                AbilityOf("60233",1) is int boost10 && boost10>=0){
                var test10=(JsonElement)Property(model,"SkillTest");
                var src10=Part(test10,"source"); var args10=Part(src10,"contents");
                if(Str(test10,"step")=="SkillTestFastWindow2" &&
                    Str(Part(test10,"target"),"contents")==Value(foe10,"Id") &&
                    Str(src10,"tag")=="AbilitySource" && args10.ValueKind==JsonValueKind.Array &&
                    args10.GetArrayLength()==2 && Str(args10[0],"tag")=="EnemySource" &&
                    Str(args10[0],"contents")==Value(foe10,"Id") && args10[1].ValueKind==JsonValueKind.Number &&
                    Number(test10,"modifiedSkillValue") is int now10 && Number(test10,"modifiedDifficulty") is int need10){
                    bool escape10=small10 && args10[1].GetInt32()==101 && Str(test10,"action")=="Evade" &&
                        goal10>0 && clues10>=goal10 && actions>=1 && hp<=2*hit10 && san>fear10 &&
                        FirstActionSurcharge(CardRaw(me),"Move")==0;
                    bool finish10=hall && stage=="01110" && code10=="01116" && left10==1 && actions==0 &&
                        args10[1].GetInt32()==100 && Str(test10,"action")=="Fight" &&
                        (hp<=2*hit10 || san<=2*fear10);
                    if(escape10 || finish10){
                        double before10=Odds10(now10-need10),after10=Odds10(now10+2-need10);
                        var phase10=escape10?"escapecharge":"finalcharge";
                        bool use10=after10>before10 && after10>=0.5;
                        if(trace10)GD.Print($"COMPANION_BREAKOUT policy={phase10} usable={use10} check={now10}/{need10} before={before10:F3} after={after10:F3} secrets={secrets}");
                        if(use10)return Pick(boost10,phase10,(escape10?"线索已够，脱身后要留行动回走廊。":"祭司剩一血，这是本轮最后一击，失手可能承受反击和敌人阶段攻击。")+
                            $"图标已投入，{now10} 对 {need10}。用一个秘密加 2，余 {secrets-1} 个。");
                    }
                }
            }
        }

        if(stage=="01109"){
            if(tag!="PlayerWindowChooseOne")return null;
            int cost=Convert.ToInt32(Call(table,"ActClueCost",model,Property(model,"Act")));
            if(cost<=0)return null;
            bool spare=hall && Count(me,"Clues")>=cost;
            if(hall && ready.Length==0 && actions>0){
                int stop=At(c=>Value(c,"Tag")=="EndTurnButton");
                if(spare && hp==1 && secrets>=2 && stop>=0 && AbilityOf("01035",1)>=0 &&
                   Play("08083")<0 && owned.Where(a=>Code(a)=="07159")
                       .OrderByDescending(a=>Tokens(a,"Doom")).Take(2).Sum(a=>1+Tokens(a,"Doom"))>=5)
                    return Pick(stop,"nobookrisk","走廊线索已够，场上典籍的现有伤害足以威胁祭司，还有秘密强化检定。只剩一血，医学教科书失手就会被击败，结束回合。");
                if(!spare && san>1 && AbilityOf("01114",104)>=0 && AbilityOf("01113",104)>=0){
                    var rooms=Items(model,"Locations");
                    var cellar=rooms.FirstOrDefault(x=>Code(x)=="01114");
                    var attic=rooms.FirstOrDefault(x=>Code(x)=="01113");
                    bool impeded=cellar!=null && Items(model,"Treacheries").Any(t=>Code(t)=="01168" &&
                        Str(Part(CardRaw(t),"placement"),"contents")==Value(cellar,"Id"));
                    if(cellar!=null && attic!=null && Convert.ToBoolean(Call(model,"Revealed",cellar)) &&
                       !Convert.ToBoolean(Call(model,"Revealed",attic)) && (hp==1 || impeded && Count(me,"Clues")+Count(cellar,"Clues")<cost) &&
                       !Items(model,"Enemies").Any(e=>!PublicFlag(e,"exhausted") && Convert.ToString(Call(model,"LocationOf",e))==Value(attic,"Id")))
                        return Pick(AbilityOf("01113",104),"attic",hp==1?
                           "地窖已揭示，再进要受伤。只剩一血且理智足够，优先去尚未探索的阁楼。":
                           "地窖有附着的障碍，剩余线索也不够推进。先探索阁楼，避免重复入场受伤。");
                }
            }
            if(ready.Length==1 && Code(ready[0])=="01119" && AbilityOf("01119",100)>=0 &&
               Count(ready[0],"EnemyHealth")-Count(ready[0],"Damage")==4 && actions>0 &&
               Stat("combat")<Count(ready[0],"EnemyFight") && AbilityOf("07159",1)<0 && AbilityOf("01060",1)<0){
                int direct=AbilityOf("60233",4);
                if(direct>=0 && secrets>=4 && Play("06201")>=0)
                    return Pick(direct,"ice","冰封食尸鬼剩四血，普攻每次只有一伤。先花四个秘密快速打三伤，保留普通行动和利刃，再看怎样补最后一伤。");
                if(hp<=2 && Play("06201")>=0 && Stat("combat")+Stat("willpower")>=Count(ready[0],"EnemyFight")+1)
                    return Pick(Play("06201"),"ice","冰封食尸鬼本轮的攻击可能致命。先用幽灵利刃提高攻击检定，命中后再决定如何补伤。");
            }
            // Do not take the last action needed to return to the hallway.
            if(actions!=1 || !hasTool)return null;
            if(spare && ready.Length==1 && Code(ready[0])=="01161" &&
                tome!=null && !PublicFlag(tome,"exhausted") && Play("06201")>=0 &&
                Stat("intellect")>=Count(ready[0],"EnemyFight")+1){
                int open=AbilityOf("07159",1);
                if(open>=0)return Pick(open,"clear","已带齐线索，走廊还有饥饿的食尸鬼。先用就绪的典籍攻击，结算后再看是否需要利刃。");
            }
            if(ready.Length!=0 || Asset("08083")!=null || Play("60233")>=0 ||
                hp>2 && !(hp==3 && spare && tome!=null && Tokens(tome,"Doom")>0))return null;
            bool exposed=!hall && Count(me,"Clues")<cost && Count(location,"Clues")>0 &&
                Items(model,"Enemies").Any(e=>PublicFlag(e,"exhausted") &&
                Equals(Call(model,"LocationOf",e),Call(model,"LocationOf",me)));
            if(!spare && !exposed)return null;
            int medic=Play("08083");
            if(medic>=0 && (tome!=null || charges>0 || book!=null) && !owned.Any(a=>{
                var slots=Part(CardRaw(a),"slots");
                return slots.ValueKind==JsonValueKind.Array && slots.EnumerateArray().Any(s=>s.GetString()=="AllySlot");
            }))return Pick(medic,"medic",spare?"已带齐线索回走廊。用最后一动打出医学生治疗并准备分担伤害。":
                "这里只有一动，仍需搜集线索，同地的敌人即将重整。先打出医学生治疗，准备分担伤害。");
            return null;
        }
        var priest=ready.FirstOrDefault(e=>Code(e)=="01116");
        if(priest==null)return null;
        int life=Count(priest,"EnemyHealth")-Count(priest,"Damage");
        int fight=Count(priest,"EnemyFight"),evade=Count(priest,"EnemyEvade");
        string pid=Value(priest,"Id");
        int damage=ready.Sum(e=>Number(CardRaw(e),"healthDamage")??0);
        int horror=ready.Sum(e=>Number(CardRaw(e),"sanityDamage")??0);
        bool safeMove=hp>damage && san>horror;
        var medicAlly=Asset("08083");
        if(!safeMove && medicAlly!=null && ready.Length==1)
            safeMove=hp+Math.Max(0,(Number(CardRaw(medicAlly),"health")??0)-Count(medicAlly,"Damage"))>damage &&
                san+Math.Max(0,(Number(CardRaw(medicAlly),"sanity")??0)-Count(medicAlly,"Horror"))>horror;

        // The grimoire has already paid four secrets. Preserve a lethal or
        // two-hit line, but keep the existing minion-clear + free tome line.
        if(tag=="ChooseOne" && book!=null && ready.Length>1 &&
            (life<=3 || (life<=5 && actions>=2 && charges>=1 && (tome==null || PublicFlag(tome,"exhausted")) &&
                Stat("willpower")+2*secrets>=fight && san>1))){
            int target=At(c=>{
                var raw=CardRaw(c);var msg=Part(raw,"messages");
                return Str(Part(raw,"target"),"contents")==pid &&
                    ContainsTag(msg,"DealDamage_") && msg.GetRawText().Contains(Value(book,"Id"));
            });
            if(target>=0)return Pick(target,"direct",life<=3?"已支付四个秘密。把这 3 伤给祭司就能结束战斗。":
                "已支付四个秘密。先把祭司压到 2 血，场上的皱缩术还有充能，可以接着收尾。");
        }
        if(Asset("01117")!=null)return null;
        // Choose only after the target and icons are committed. Leave one
        // secret for a retry. Never spend a secret on a nonlethal spell here.
        if(Property(model,"InSkillTest") is true && life is 1 or 2 && spell!=null && secrets is 2 or 3){
            var t=(JsonElement)Property(model,"SkillTest");
            var src=Part(t,"source");var args=Part(src,"contents");
            int boost=AbilityOf("60233",1);
            if(boost>=0 && Str(t,"step")=="SkillTestFastWindow2" && Str(t,"action")=="Fight" &&
                Str(Part(t,"target"),"contents")==pid && Str(src,"tag")=="AbilitySource" &&
                args.ValueKind==JsonValueKind.Array && args.GetArrayLength()==2 &&
                Str(args[0],"tag")=="AssetSource" && Str(args[0],"contents")==Value(spell,"Id") &&
                args[1].ValueKind==JsonValueKind.Number && args[1].GetInt32()==1 &&
                Number(t,"modifiedSkillValue") is int current && Number(t,"modifiedDifficulty") is int difficulty){
                if(System.Environment.GetEnvironmentVariable("ARKHAM_COMPANION_TRACE")=="1")
                    GD.Print($"COMPANION_LETHAL value={current} difficulty={difficulty} secrets={secrets}");
                if(current<difficulty+2)
                    return Pick(boost,"close",$"祭司剩 {life} 血，皱缩术可收尾。目前 {current} 对 {difficulty}，花一个秘密加 2，保留 {secrets-1} 个。");
            }
        }
        int move=At(c=>Str(Ability(c),"cardCode").TrimStart('c')=="01115" && Convert.ToString(Call(model,"ActionVerb",c))=="Move");
        int tax=Items(model,"Treacheries").Count(t=>Code(t)=="01164" &&
            Str(Part(CardRaw(t),"placement"),"tag")=="InThreatArea");
        int travel=1+FirstActionSurcharge(CardRaw(me),"Move");
        // A second evade would spend the action needed to resign. Only count
        // a single hit from the priest and allow for the movement surcharge.
        if(tag=="PlayerWindowChooseOne" && hall && life==5 && ready.Length==1 &&
           move>=0 && travel==1 && actions==travel+1 && hp>0 && hp<=damage && san>horror &&
           damage==2 && horror==2 && hand.Any(h=>h.Code=="05032") &&
           secrets==0 && Stat("agility")<evade && Play("01036")<0 &&
           (AbilityOf("07159",1)<0 || tome!=null && Tokens(tome,"Doom")==0 &&
            !owned.Any(a=>Code(a)=="07159" && Tokens(a,"Doom")>0)) && AbilityOf("60233",4)<0 &&
           !hand.Any(h=>h.Code=="07032") && !safeMove &&
           !owned.Any(a=>(Number(CardRaw(a),"health")??0)>Count(a,"Damage"))){
            var restrictions=Part(CardRaw(me),"modifiers");
            var spent=Part(CardRaw(me),"actionsTaken");
            bool tried=spent.ValueKind==JsonValueKind.Array && spent.EnumerateArray().Any(row=>
                row.ValueKind==JsonValueKind.Array && row.EnumerateArray().Any(v=>v.ValueKind==JsonValueKind.String && v.GetString()=="Evade"));
            if(tried && !ContainsTag(restrictions,"CannotPlay") && !ContainsTag(restrictions,"CannotPlayEvents") &&
               !ContainsTag(restrictions,"CannotTriggerAbility") && !ContainsTag(restrictions,"CannotTakeAction") &&
               !ContainsTag(restrictions,"CannotResign") && FirstActionSurcharge(CardRaw(me),"Resign")==0)
                return Pick(move,"denydoor","闪避后只剩两动，祭司仍满血。现在进客厅，借机攻击时用《否决存在》取消伤害，承受两点恐惧，留最后一动撤退。");
        }
        if(tag=="PlayerWindowChooseOne" && ready.Length==1 && AbilityOf("60233",4)<0){
            int strike=AbilityOf("07159",1);
            bool canBook=strike>=0 && tome!=null && !PublicFlag(tome,"exhausted");
            bool earlyBook=actions>0 && life>2 && hp<=damage && medicAlly!=null &&
                Stat("agility")+1<evade && travel==1 && secrets==0 && Play("06201")<0 &&
                AbilityOf("01060",1)<0 && Play("01036")<0 && !ContainsTag(Part(CardRaw(me),"modifiers"),"UseSkillInPlaceOf");
            if((actions==0 || earlyBook) && canBook && At(c=>Value(c,"Tag")=="EndTurnButton")>=0 &&
               Stat("intellect")>=fight && damage>0 && horror>0 && safeMove){
                int marks=Tokens(tome,"Doom");
                int time=Convert.ToInt32(Property(model,"DoomThreshold"))-Convert.ToInt32(Call(model,"AgendaDoomCount",Property(model,"Agenda")));
                int first=1+marks+(marks<3 && (time>=3 || life==marks+2)?1:0);
                if(life<=first || (time>=3 && marks<3 && life<=2*first+1 &&
                    (hp<=damage*2 || san<=horror*2) && !hand.Any(h=>h.Code=="07032")))
                    return Pick(strike,"sparetome",earlyBook?
                        $"医学生能分担一次伤害，闪避基础值不足。先用典籍争取 {first} 伤，命中后再规划下一轮。反击和敌人阶段连续受伤仍可能被击败。":life<=first?
                        "普通行动用完了，菜单仍允许发动深渊典籍。命中有机会直接击杀，失手会遭反击。":
                        $"普通行动已用完，仍能发动深渊典籍。现在争取 {first} 伤，承受敌人阶段攻击后再判断下一击。若失手反击，可能撑不到下一轮。");
            }
            if(actions==3 && life==5 && travel==1 && canBook && secrets is 2 or 3 && move>=0 &&
               !safeMove && san>horror && Play("06201")>=0 && AbilityOf("01116",101)>=0 &&
               Stat("agility")+2*secrets>=evade+2 && Stat("intellect")>=fight+1 &&
               Stat("combat")+Stat("willpower")>=fight+1 && !hand.Any(h=>h.Code=="07032") &&
               !ContainsTag(Part(CardRaw(me),"usedAdditionalActions"),"TraitRestrictedAdditionalAction") &&
               Convert.ToInt32(Property(model,"DoomThreshold"))-Convert.ToInt32(Call(model,"AgendaDoomCount",Property(model,"Agenda")))>=3){
                var read=table.GetType().Assembly.GetType("ArkhamUI.AiKnow").GetMethod("Icons",Flags);
                if(hand.Any(h=>h.Code!="06201" && Convert.ToInt32(read.Invoke(null,new object[]{h.Code,new[]{"SkillCombat"}}))>0))
                    return Pick(Play("06201"),"strikefirst","直接移动会被击败。利刃有战力图标可投入，还能用秘密强化闪避、用典籍补伤。先攻失手可能致命，命中后再判断能否脱身。");
            }
            if(move>=0 && actions>=1 && life>=4 && !canBook && secrets==0 && Play("60233")<0 &&
               AbilityOf("01116",100)>=0 && safeMove && !hand.Any(h=>h.Code=="07032")){
                int hits=Math.Max(0,actions-FirstActionSurcharge(CardRaw(me),"Fight"));
                int casts=AbilityOf("01060",1)>=0?Math.Min(hits,charges):0;
                bool hasBlade=Play("06201")>=0;
                int maximum=hits+Math.Min(hits,casts+(hasBlade?1:0));
                if(travel>=actions && travel>=3 && maximum<life && AbilityOf("01116",101)>=0 &&
                   hp>damage && san>horror && (hp<=damage*2 || san<=horror*2))
                    return Pick(AbilityOf("01116",101),"blocked",$"首次移动需要 {travel} 动，进客厅后无法本轮撤退。先闪避，失手仍可承受一次敌人阶段攻击。");
                if(actions>travel && travel>1 && maximum<life && hp>damage && san>horror)
                    return Pick(move,"reserve",$"首次移动需要 {travel} 动，余 {actions-travel} 动能撤退。现有攻击本轮最多打 {maximum} 伤，祭司剩 {life} 血。");
                bool intellectFight=ContainsTag(Part(CardRaw(me),"modifiers"),"UseSkillInPlaceOf") &&
                    Part(CardRaw(me),"modifiers").GetRawText().Contains("SkillCombat");
                if(actions>travel && intellectFight && !hasBlade && casts>0 && !hand.Any(h=>h.Code=="06201") &&
                   hp>damage && san>horror && (hp<=2*damage || san<=2*horror)){
                    int required=Math.Max(0,life-hits);
                    int will=Stat("willpower");
                    var icons=table.GetType().Assembly.GetType("ArkhamUI.AiKnow").GetMethod("Icons",Flags);
                    int available=hand.Sum(h=>Convert.ToInt32(icons.Invoke(null,new object[]{h.Code,new[]{"SkillWillpower"}})));
                    if(required>casts || required*Math.Max(0,fight-will)>available)
                        return Pick(move,"reserve",$"普攻不足以收尾，至少需要 {required} 次法术命中。现有图标无法让每次都达到难度，失手反击会断掉退路。进客厅还能留 {actions-travel} 动。");
                }
            }
        }
        if(!hasTool)return null;
        if(tag=="PlayerWindowChooseOne" && actions is >=1 and <=3 && AbilityOf("60233",4)<0 &&
            AbilityOf("01116",100)>=0 && AbilityOf("07159",1)<0){
            int blade=Play("06201");
            // Mind can apply intellect to the combat part of the event.
            // Re-evaluate the next action after resolving the actual attack.
            if(ready.Length>1 && blade>=0 && tax==0 && Stat("intellect")>=fight &&
               Stat("intellect")+Stat("willpower")>=fight+2 && san>1 &&
               ((life==3 && actions>=2) ||
                (life==4 && actions==2 && charges>0 && AbilityOf("01060",1)>=0))){
                var effects=Part(CardRaw(me),"modifiers");
                bool replace=effects.ValueKind==JsonValueKind.Array && effects.EnumerateArray().Any(m=>
                    ContainsTag(m,"UseSkillInPlaceOf") && m.GetRawText().Contains("SkillIntellect") &&
                    m.GetRawText().Contains("SkillCombat"));
                if(replace)return Pick(blade,"sequence",life==3?
                    "祭司还剩 3 血，同时有其他敌人交战。心胜于物生效，先用利刃争取 2 伤，再看能否用智力普攻收尾。":
                    "两动普攻打不完 4 血。心胜于物生效，先用利刃，命中后再比较皱缩术和普攻。");
            }
            if(blade>=0 && Stat("combat")+Stat("willpower")>=fight && life==2 && actions==1 && !safeMove)
                return Pick(blade,"last","只剩一动，祭司还有 2 血。普攻只能打 1 伤，利刃命中能击杀，直接移动承受不起。");
            if(blade>=0 && ready.Length>1 && life==3 && actions==3 && charges>=1 && tax==0 &&
                AbilityOf("01060",1)>=0 && Stat("combat")+Stat("willpower")>fight && san>1)
                return Pick(blade,"order","祭司余 3 血，多名敌人阻路。先用利刃打 2 伤，保留皱缩术。命中后再选普攻或法术。");
            if(move>=0 && safeMove && actions==3 && tax<=1 && life>2 && Play("60233")<0){
                if(ready.Length>1 && charges==0 && blade<0 && Play("01060")>=0 && Play("01036")<0)
                    return Pick(move,"cross","有多个敌人交战，装备皱缩术也会触发借机攻击。先承受一次借机攻击进客厅，留出撤退行动。");
                if(ready.Length==1 && life==5 && charges>0 && (tax==1 ||
                    charges==1 && blade>=0 && Play("01036")<0 && secrets==0)){
                    return Pick(move,"budget",tax==1?"首次移动或攻击多花一动，剩下的两次攻击不足以打完 5 血。现在进客厅还能留一动撤退。":
                        "皱缩术只剩一次充能，利刃和法术合计 4 伤。现在能承受借机攻击，进客厅后再判断。");
                }
            }
        }
        if(ready.Length!=1)return null;
        if(tag=="ChooseOne" && life is 3 or 4 && !safeMove && hp<=damage && san>1 &&
            actions>=1 && charges>=1 && spell!=null && !PublicFlag(spell,"exhausted") &&
            secrets==0 && tax==0 && medicAlly==null && Property(model,"InSkillTest") is true){
            var plan=FollowupCommit(table,model,choices,me,spell,pid,fight,Stat("willpower"),hand);
            if(plan.HasValue)return Pick(plan.Value.index,"balance",plan.Value.reason);
        }
        // With three actions, even a taxed Move plus Resign is affordable.
        // Paying Ward's horror here would remove the margin for the move.
        if(tag=="WindowChooseOne" && tax==0 && hp>damage && san==horror+1 && actions>=3 &&
            !Items(model,"Enemies").Any(e=>Code(e)!="01116") &&
            WardResponse(choices,"01164")){
            int pass=At(c=>Value(c,"Tag")=="SkipTriggersButton");
            if(pass>=0)return Pick(pass,"ward",$"剩 {san} 理智。打守护结界会失去承受 {horror} 恐惧的余量。保留通配图标，预留两动进客厅和一动撤退。");
        }
        if(Property(model,"InSkillTest") is true){
            var test=(JsonElement)Property(model,"SkillTest");
            if(Str(test,"step")!="SkillTestFastWindow1" || Str(Part(test,"target"),"contents")!=pid ||
                secrets==0 || secrets>=4 || Number(test,"modifiedSkillValue") is not int skill ||
                Number(test,"modifiedDifficulty") is not int diff || skill>=diff+2)return null;
            int boost=AbilityOf("60233",1);
            if(boost<0)return null;
            if(Str(test,"action")=="Evade" && !safeMove && actions>=1 &&
                skill+2*secrets>=diff && !hand.Any(c=>c.Code=="07032"))
                return Pick(boost,"escape",$"直接移动会被击败。闪避 {skill} 对 {diff}，花一个秘密加 2，过检后还有行动离开。");
            return null;
        }
        if(tag!="PlayerWindowChooseOne" || actions<=0 || actions>3 || AbilityOf("60233",4)>=0)return null;
        int door=move;
        if(door<0 || AbilityOf("01116",100)<0)return null;
        var mods=Part(CardRaw(me),"modifiers");
        bool mind=mods.ValueKind==JsonValueKind.Array && mods.EnumerateArray().Any(m=>
            m.GetRawText().Contains("SkillIntellect") && m.GetRawText().Contains("SkillCombat"));
        if(mind && !safeMove && actions==3 && life>=4 && tax==0 && tome!=null &&
            !PublicFlag(tome,"exhausted") && AbilityOf("07159",1)>=0 && Stat("intellect")>=fight)
            return Pick(AbilityOf("07159",1),"lead","只用心胜于物普攻三次伤害不足。先用典籍争取额外伤害，再按剩余行动和生命选下一击。");
        if(mind || Play("01036")>=0)return null;

        var readIcons=table.GetType().Assembly.GetType("ArkhamUI.AiKnow").GetMethod("Icons",Flags);
        int Icons(string skill)=>hand.Sum(h=>Convert.ToInt32(readIcons.Invoke(null,new object[]{h.Code,new[]{skill}})));
        int agility=Stat("agility");
        if(agility>=evade || hand.Any(c=>c.Code=="07032") && actions>=2)return null;
        int cast=charges>0 ? AbilityOf("01060",1) : -1,razor=Play("06201"),attack=AbilityOf("07159",1);
        int spellValue=Stat("willpower")+Icons("willpower");
        // An evade route funded by secrets does not make an unboosted basic
        // attack a good alternative to a lethal, supported spell.
        if(!safeMove && hp<=damage && san>horror && life is 1 or 2 && actions>=2 &&
           cast>=0 && spell!=null && !PublicFlag(spell,"exhausted") && attack<0 && razor<0 &&
           secrets is 2 or 3 && !hand.Any(h=>h.Code=="07032") &&
           spellValue+2>=fight+1 && Stat("combat")<fight &&
           !ContainsTag(Part(CardRaw(me),"modifiers"),"CannotCommitCards") &&
           !ContainsTag(Part(CardRaw(me),"modifiers"),"CannotTriggerAbility"))
            return Pick(cast,"spellclose",$"祭司只剩 {life} 血，皱缩术命中即可结束。还有 {secrets} 个秘密可补强检定。移动或反击都可能致命，先用法术，投入后再决定是否花秘密。");
        bool hasFollowup=cast>=0 && spellValue>=fight-1 || razor>=0;
        // A spell on the table does not by itself mean that Daisy can
        // finish the priest. Reserve a move and a real exit before evading.
        bool extra=travel>1;
        bool canRepeat=cast>=0 && charges>=2 && Stat("willpower")>=fight;
        bool insuredShot=hp>damage*2 && san>horror*2+1 && actions>=travel+2 && spellValue>=fight+1;
        if(safeMove && actions>travel && attack<0 && cast>=0 && life>2 && razor<0 &&
            !canRepeat && !insuredShot && agility+1<evade && !hand.Any(c=>c.Code=="07032"))
            return Pick(door,"exit",$"闪避基础 {agility} 对 {evade}，皱缩术单次 2 伤不够收尾。进客厅预计承受 {damage} 伤、{horror} 恐惧，保留撤退行动再决定。");
        // A ready, unmarked tome alone cannot cover a full-health priest
        // in two hits. Require a visible third attack before trying.
        if(!safeMove && life==5 && attack>=0 && tome!=null && !PublicFlag(tome,"exhausted") &&
            actions==3 && tax==0 && !extra && cast>=0 && san>1 && Stat("intellect")>=fight &&
            Tokens(tome,"Doom")==0 && (razor>=0 || charges>=2) && agility+1<evade &&
            secrets==0 && !hand.Any(h=>h.Code=="07032"))
            return Pick(attack,"series","移动会被击败。先用深渊典籍，再从可用的利刃和法术中选两次补伤。要连续命中，失手有反击风险。");
        // At low health a fatal miss is still possible. Prefer the extra
        // tome attack to an unsupported evade only with a realistic follow-up.
        int doom=Tokens(tome,"Doom");
        int room=Convert.ToInt32(Property(model,"DoomThreshold"))-Convert.ToInt32(Call(model,"AgendaDoomCount",Property(model,"Agenda")));
        int expected=1+doom+(doom<3 && (room>=3 || life==2+doom)?1:0);
        if(!safeMove && attack>=0 && tome!=null && !PublicFlag(tome,"exhausted") && hasFollowup &&
            Stat("intellect")+doom>=fight && actions>=2 &&
            life<=expected+2 && !hand.Any(c=>c.Code=="07032"))
            return Pick(attack,"tome",$"移动要受 {damage} 伤、{horror} 恐惧，当前承受不起。典籍可先用智力攻击，另有补伤手段。失手反击可能致败。");
        // Do not spend all three actions on unboosted evasion if there is
        // a visible three-hit line and neither moving nor a miss is safe.
        if(!safeMove && attack<0 && !extra && life>2 && actions>=((life+1)/2) &&
            cast>=0 && san>1 && Stat("willpower")>=fight-1 && agility+1<evade &&
            secrets==0 && !hand.Any(c=>c.Code=="07032")){
            if(razor>=0 && charges*2+2>=life && Stat("combat")+Stat("willpower")>=fight)
                return Pick(razor,"chain",$"直接移动会被击败。利刃先打 2 伤，皱缩术还有 {charges} 次充能，需要连续命中。失手有被击败的风险。");
            if(charges*2>=life && life<=4 && spellValue>=fight-1)
                return Pick(cast,"chain",$"祭司剩 {life} 血，当前移动会被击败。皱缩术有 {charges} 次充能，争取连续命中。失手反击可能致败。");
        }
        if(!safeMove && life<=2 && hasFollowup && (actions==1 || agility+Icons("agility")+2*secrets<evade)){
            if(razor>=0 && Stat("combat")+Stat("willpower")>=fight)
                return Pick(razor,"finish","祭司剩余生命已在利刃伤害范围内。当前移动会被击败，尝试直接收尾。");
            if(cast>=0 && san>1)return Pick(cast,"finish",$"祭司只剩 {life} 血。移动会被击败，皱缩术有机会直接取胜。失手反击可能致败。");
        }
        return null;
    }
}
