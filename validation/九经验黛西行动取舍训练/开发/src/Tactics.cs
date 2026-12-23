using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;

namespace LocalCompanion;

public static partial class Companion
{
    private sealed record Advice(string id,int priority,string reason);
    private sealed record TableAdvice(string act,int locationClues,int teamClues,int requiredClues,bool engaged,Advice[] actions);
    private static bool useExperience;
    private static string adviceKey;
    private static TableAdvice advice;
    private static readonly string StrategyEnv=System.Environment.GetEnvironmentVariable("ARKHAM_COMPANION_STRATEGY");

    private static void StrategyControl(HBoxContainer row)
    {
        string file=Path.Combine(Path.GetDirectoryName(preferenceFile),"companion-tactics.txt");
        string mode=StrategyEnv;
        if(mode==null && File.Exists(file)) { try { mode=File.ReadAllText(file).Trim(); } catch(IOException) { } }
        useExperience=mode=="candidate";
        adviceKey=null; advice=null;
        var toggle=new CheckButton { Text="战术经验", ButtonPressed=useExperience,TooltipText="评估当前行动的线索、推进机会和威胁。包含《聚集于此》的专用规则。" };
        row.AddChild(toggle);
        toggle.Toggled+=on=>{
            useExperience=on; adviceKey=null; advice=null; CancelChoice();
            if(StrategyEnv==null) { try { File.WriteAllText(file,on?"candidate":"baseline"); } catch(IOException) { } }
            GD.Print("COMPANION_STRATEGY mode="+(on?"candidate":"baseline"));
        };
        GD.Print("COMPANION_STRATEGY mode="+(useExperience?"candidate":"baseline"));
    }
    private static JsonElement Part(JsonElement e,string key) => e.ValueKind==JsonValueKind.Object && e.TryGetProperty(key,out var v) ? v : default;
    private static int? Number(JsonElement e,string key)
    {
        var value=Part(e,key);
        return value.ValueKind==JsonValueKind.Number && value.TryGetInt32(out int n) ? n : null;
    }
    private static string[] TestSkills(JsonElement test)
    {
        var skills=Part(test,"skills");
        if(skills.ValueKind==JsonValueKind.Array)
            return skills.EnumerateArray().Where(s=>s.ValueKind==JsonValueKind.String).Select(s=>s.GetString()).ToArray();
        string skill=Str(test,"skillType");
        return skill.Length==0 ? Array.Empty<string>() : new[] { skill };
    }
    private static bool ContainsTag(JsonElement e,string tag)
    {
        if(e.ValueKind==JsonValueKind.Array) return e.EnumerateArray().Any(x=>ContainsTag(x,tag));
        if(e.ValueKind!=JsonValueKind.Object) return false;
        return Str(e,"tag")==tag || e.EnumerateObject().Any(p=>ContainsTag(p.Value,tag));
    }
    private static void ReadTactics(string key,object table,object model,object state,object[] choices)
    {
        if(!useExperience) { advice=null; return; }
        if(key==adviceKey) return;
        adviceKey=key; advice=null;
        try
        {
            advice=SpecializedTactics(table,model,choices) ?? VisibleTactics(table,model,choices);
            GD.Print($"COMPANION_TACTICS seq={Value(state,"Sequence")} act={advice.act} clues={advice.locationClues} team={advice.teamClues} required={advice.requiredClues} engaged={advice.engaged} notes={advice.actions.Length}");
        }
        catch(Exception e) { GD.Print("COMPANION_TACTICS_UNAVAILABLE "+e.GetBaseException().GetType().Name); }
    }
    private static TableAdvice SpecializedTactics(object table,object model,object[] choices)
    {
            var books=DenyLethal(model,choices) ?? TempoPlan(table,model,choices) ?? HallwayPlan(table,model,choices) ?? ParlorPlan(table,model,choices) ?? AdvancedTomeTactics(model,choices);
            if(books!=null) return books;
            string tag=Value(model,"QuestionTag");
            if(tag!="PlayerWindowChooseOne" && tag!="WindowChooseOne") return null;
            var me=Property(model,"Me"); var here=Property(model,"MyLocation"); var act=Property(model,"Act");
            if(me==null || here==null || act==null) return null;
            string stage=Value(act,"Code").TrimStart('c');
            bool clueStage=stage=="01108" || stage=="01109";
            if(!clueStage && stage!="01110") return null;
            int Clues(object entity)=>Convert.ToInt32(Call(model,"Clues",entity));
            var foes=((IEnumerable)Call(model,"EngagedWith",me)).Cast<object>().ToArray();
            bool engaged=foes.Any(e=>Part((JsonElement)Property(e,"Raw"),"exhausted").ValueKind!=JsonValueKind.True);
            int clues=Clues(here),team=Items(model,"Investigators").Sum(Clues);
            int cost=Convert.ToInt32(Call(table,"ActClueCost",model,act));
            int mine=Clues(me);
            bool inHall=Value(here,"Code").TrimStart('c')=="01112";
            int inHallClues=0;
            if(stage=="01109" && cost>0 && team>=cost) {
                foreach(var inv in Items(model,"Investigators")) {
                    var loc=Call(model,"Location",Call(model,"LocationOf",inv));
                    if(Value(loc,"Code").TrimStart('c')=="01112") inHallClues+=Clues(inv);
                }
            }
            var actionsTaken=Part((JsonElement)Property(me,"Raw"),"actionsTaken");
            bool Repeated(string action) => actionsTaken.ValueKind==JsonValueKind.Array &&
                actionsTaken.EnumerateArray().Any(turn=>turn.ValueKind==JsonValueKind.Array &&
                    turn.EnumerateArray().Any(a=>a.ValueKind==JsonValueKind.String && a.GetString()==action));
            bool trueSolo=roster.Length==1 && Items(model,"Investigators").Count()==1;
            bool leaveAfterEvade=stage=="01109" && inHall && trueSolo &&
                clues==0 && team<cost && !engaged && Repeated("Evade") && Items(model,"Enemies").Any(enemy=>
                    PublicFlag(enemy,"exhausted") && Convert.ToString(Call(model,"LocationOf",enemy))==Value(here,"Id"));
            int hand=((IEnumerable)Call(model,"Hand",me)).Cast<object>().Count();
            int resources=Convert.ToInt32(Call(model,"Resources",me));
            // Once the hallway payment is ready, a spare action can protect a badly wounded fighter.
            // An exhausted enemy in the hallway will ready in upkeep. Daisy can use
            // her additional tome action after playing the Medical Texts with her last action.
            int wakingDamage=Repeated("Evade") && Convert.ToInt32(Call(model,"Actions",me))==1
                ? Items(model,"Enemies").Where(enemy=>PublicFlag(enemy,"exhausted") &&
                    Convert.ToString(Call(model,"LocationOf",enemy))==Value(here,"Id"))
                  .Sum(enemy=>Number(CardRaw(enemy),"healthDamage") ?? 0)
                : 0;
            bool prepareHealing=tag=="PlayerWindowChooseOne" && stage=="01109" && inHall && cost>0 && inHallClues>=cost && !engaged &&
                Convert.ToInt32(Call(model,"SkillValue",me,"intellect"))>=4 &&
                Items(model,"Investigators").Any(inv=>!PublicFlag(inv,"defeated") && !PublicFlag(inv,"resigned") &&
                    Convert.ToString(Call(model,"LocationOf",inv))==Value(here,"Id") &&
                    Convert.ToInt32(Call(model,"Health",inv))-Convert.ToInt32(Call(model,"Damage",inv))<=2+wakingDamage);
            string allyLocation="";
            bool litaMine=false, allyInCombat=false;
            bool safeForLita=stage=="01110" && !engaged &&
                Convert.ToInt32(Call(model,"Health",me))-Convert.ToInt32(Call(model,"Damage",me))>2 &&
                Convert.ToInt32(Call(model,"Sanity",me))-Convert.ToInt32(Call(model,"Horror",me))>2;
            if(safeForLita) {
                var partner=Items(model,"Investigators").Where(e=>Value(e,"Id")!=Value(me,"Id"))
                    .Where(e=> {
                        var raw=(JsonElement)Property(e,"Raw");
                        return Part(raw,"resigned").ValueKind!=JsonValueKind.True && Part(raw,"defeated").ValueKind!=JsonValueKind.True;
                    }).OrderByDescending(e=>((IEnumerable)Call(model,"EngagedWith",e)).Cast<object>().Any()).FirstOrDefault();
                if(partner!=null) {
                    allyLocation=Convert.ToString(Call(model,"LocationOf",partner));
                    allyInCombat=((IEnumerable)Call(model,"EngagedWith",partner)).Cast<object>().Any();
                }
                litaMine=((IEnumerable)Call(model,"AssetsOf",me)).Cast<object>().Any(e=>Value(e,"Code").TrimStart('c')=="01117");
            }
            var scored=new List<Advice>();
            var priest=stage=="01110" ? Items(model,"Enemies").FirstOrDefault(e=>Value(e,"Code").TrimStart('c')=="01116") : null;
            bool canAttackPriest=priest!=null && choices.Any(c=>
                Str(Part(CardRaw(c),"ability"),"cardCode").TrimStart('c')=="01116" && Convert.ToString(Call(model,"ActionVerb",c))=="Fight");
            bool priestOnMe=priest!=null && foes.Any(e=>Value(e,"Id")==Value(priest,"Id"));
            int priestLife=priest==null ? 0 : Convert.ToInt32(Call(model,"EnemyHealth",priest))-Convert.ToInt32(Call(model,"Damage",priest));
            bool allyAtRisk=priest!=null && Items(model,"Investigators").Any(inv=>
                Value(inv,"Id")!=Value(me,"Id") && PublicItems(model,"EngagedWith",inv).Any(e=>Value(e,"Id")==Value(priest,"Id")) &&
                (Convert.ToInt32(Call(model,"Health",inv))-Convert.ToInt32(Call(model,"Damage",inv))<=2 ||
                 Convert.ToInt32(Call(model,"Sanity",inv))-Convert.ToInt32(Call(model,"Horror",inv))<=2));
            var modifiers=Part(CardRaw(me),"modifiers");
            bool mindActive=modifiers.ValueKind==JsonValueKind.Array &&
                modifiers.EnumerateArray().Any(m=>m.GetRawText().Contains("SkillIntellect") && m.GetRawText().Contains("SkillCombat"));
            bool hasMindEffect=canAttackPriest && mindActive;
            bool coverWindow=tag=="PlayerWindowChooseOne" && priest!=null && Value(me,"Code").TrimStart('c')=="01002";
            var activePartners=Items(model,"Investigators").Where(inv=>Value(inv,"Id")!=Value(me,"Id") &&
                !PublicFlag(inv,"resigned") && !PublicFlag(inv,"defeated") && !PublicFlag(inv,"eliminated")).ToArray();
            var nearby=activePartners.FirstOrDefault(inv=>Convert.ToString(Call(model,"LocationOf",inv))==Value(here,"Id"));
            var theirFoes=nearby==null ? Array.Empty<object>() : PublicItems(model,"EngagedWith",nearby).Where(e=>!PublicFlag(e,"exhausted")).ToArray();
            var ready=foes.Where(e=>!PublicFlag(e,"exhausted")).ToArray();
            int Left(object inv,string capacity,string marked)=>Convert.ToInt32(Call(model,capacity,inv))-Convert.ToInt32(Call(model,marked,inv));
            int Hit(object enemy,string key)=>Number(CardRaw(enemy),key) ?? 0;
            int damage=ready.Sum(e=>Hit(e,"healthDamage")), horror=ready.Sum(e=>Hit(e,"sanityDamage"));
            int health=Left(me,"Health","Damage"), sanity=Left(me,"Sanity","Horror"), actions=Convert.ToInt32(Call(model,"Actions",me));
            var soloAssets=trueSolo ? PublicItems(model,"AssetsOf",me).ToArray() : Array.Empty<object>();
            bool prepareMachete=trueSolo && tag=="PlayerWindowChooseOne" && stage=="01109" && inHall && !engaged &&
                cost>0 && inHallClues>=cost && actions>0 && !soloAssets.Any(a=>Value(a,"Code").TrimStart('c')=="01020") &&
                soloAssets.Where(a=>Value(a,"Code").TrimStart('c') is "01006" or "01016")
                    .Sum(a=>Part(CardRaw(a),"tokens").EnumerateArray().Where(t=>t[0].GetString()=="Ammo").Sum(t=>t[1].GetInt32()))<=2;
            // With a single engaged enemy, the machete has the same target and improves combat and damage.
            bool soloMacheteFight=trueSolo && priestLife==1 && priestOnMe && foes.Length==1 && choices.Any(option=>
                Str(Part(CardRaw(option),"ability"),"cardCode").TrimStart('c')=="01020" &&
                Convert.ToString(Call(model,"ActionVerb",option))=="Fight");
            bool canSustain(int hits)=>health>hits*damage && sanity>hits*horror;
            bool theirDanger=nearby!=null && (theirFoes.Sum(e=>Hit(e,"healthDamage"))>=Left(nearby,"Health","Damage") ||
                theirFoes.Sum(e=>Hit(e,"sanityDamage"))>=Left(nearby,"Sanity","Horror"));
            bool armedPartner=nearby!=null && PublicItems(model,"AssetsOf",nearby).Any(a=>Value(a,"Code").TrimStart('c')=="01020" ||
                (Value(a,"Code").TrimStart('c') is "01006" or "01016") && Part(CardRaw(a),"tokens").EnumerateArray().Any(t=>t[0].GetString()=="Ammo" && t[1].GetInt32()>0));
            bool farFromKill=priestLife>(armedPartner ? 2 : 0)+actions*(PublicItems(model,"AssetsOf",me).Any(a=>Value(a,"Code").TrimStart('c')=="01117") ? 2 : 1);
            // Evading consumes one action and engaging the Priest consumes another.
            // A ready enemy can attack on the move to the Parlor. Resigning is exempt.
            bool parlorRoute=coverWindow && nearby!=null && inHall &&
                choices.Any(c=>Str(Part(CardRaw(c),"ability"),"cardCode").TrimStart('c')=="01115" &&
                    Convert.ToString(Call(model,"ActionVerb",c))=="Move");
            bool safeExit=parlorRoute && actions>=2 && canSustain(1);
            bool coveringSecondThreat=nearby!=null && Repeated("Engage") &&
                (damage>=Left(nearby,"Health","Damage") || horror>=Left(nearby,"Sanity","Horror"));
            int damagePerAttack=PublicItems(model,"AssetsOf",me).Any(a=>Value(a,"Code").TrimStart('c')=="01117") ? 2 : 1;
            bool costlyCover=safeExit && !priestOnMe && engaged && PublicFlag(nearby,"endedTurn") &&
                !coveringSecondThreat && priestLife>(actions-2)*damagePerAttack &&
                (health<=2*Hit(priest,"healthDamage")+damage || sanity<=2*Hit(priest,"sanityDamage")+horror);
            bool takeOpenExit=safeExit && !engaged && actions==2 && theirDanger && Repeated("Evade") &&
                PublicFlag(nearby,"endedTurn") && priestLife>damagePerAttack &&
                (health<=2*Hit(priest,"healthDamage") || sanity<=2*Hit(priest,"sanityDamage"));
            bool drawPriestAway=false;
            if(parlorRoute && priestOnMe && ready.Length==1 && actions==1 && PublicFlag(nearby,"endedTurn") &&
               canSustain(1) && !canSustain(2) && priestLife>damagePerAttack+(armedPartner ? 2 : 0)) {
                // Budget the partner's enemy phase and the opportunity attacks when leaving the hall.
                // An exhausted enemy there may ready and engage them before that move.
                var waking=Items(model,"Enemies").Where(e=>PublicFlag(e,"exhausted") &&
                    Convert.ToString(Call(model,"LocationOf",e))==Value(here,"Id")).ToArray();
                bool allyCanLeave(string capacity,string marked,string hit)=>
                    Left(nearby,capacity,marked)>2*theirFoes.Sum(e=>Hit(e,hit))+waking.Sum(e=>Hit(e,hit));
                bool priestBlocksAlly=Left(nearby,"Health","Damage")<=Hit(priest,"healthDamage")+theirFoes.Sum(e=>Hit(e,"healthDamage")) ||
                    Left(nearby,"Sanity","Horror")<=Hit(priest,"sanityDamage")+theirFoes.Sum(e=>Hit(e,"sanityDamage"));
                drawPriestAway=priestBlocksAlly && allyCanLeave("Health","Damage","healthDamage") &&
                    allyCanLeave("Sanity","Horror","sanityDamage");
            }
            bool soloDaisy=coverWindow && trueSolo;
            bool needsClueRoute=trueSolo && Value(me,"Code").TrimStart('c')=="01002" &&
                stage=="01109" && tag=="PlayerWindowChooseOne" && actions>0 && !engaged && clues==0 && team<cost;
            // Act II connects the attic and cellar through the hallway. Both room names
            // are public on their unrevealed sides. Only read clues on a revealed room.
            bool roomToSearch(object room) =>
                (Value(room,"Code").TrimStart('c') is "01113" or "01114") &&
                (!IsRevealed(model,room) || Clues(room)>0) &&
                !Items(model,"Enemies").Any(e=>!PublicFlag(e,"exhausted") &&
                    Convert.ToString(Call(model,"LocationOf",e))==Value(room,"Id"));
            bool hasLita=soloDaisy && soloAssets.Any(a=>Value(a,"Code").TrimStart('c')=="01117");
            bool spareMind=soloDaisy && ((IEnumerable<(string Id,string Code)>)Call(model,"Hand",me)).Any(h=>Gathering.CoreCatalog.Normalize(h.Code)=="01036");
            bool priestExhausted=soloDaisy && PublicFlag(priest,"exhausted");
            // Waiting brings the Hunter into the Parlor without spending an action to move.
            bool inParlor=Value(here,"Code").TrimStart('c')=="01115";
            // A Ghoul Minion left in another room does not hunt. Count any unknown enemy conservatively.
            bool loneHunter=soloDaisy && Items(model,"Enemies").All(e=>Value(e,"Id")==Value(priest,"Id") ||
                inParlor && Value(e,"Code").TrimStart('c')=="01160" &&
                Value(Call(model,"Location",Call(model,"LocationOf",e)),"Code").TrimStart('c')=="01112");
            bool priestInHall=soloDaisy && Value(Call(model,"Location",Call(model,"LocationOf",priest)),"Code").TrimStart('c')=="01112";
            bool prepareExit=soloDaisy && !hasLita && inHall && priestExhausted && priestInHall && hasMindEffect &&
                health>1 && ready.Length==1 && canSustain(2) && Items(model,"Enemies").Count()==2 &&
                (Value(ready[0],"Code").TrimStart('c') is "01159" or "01160");
            // Read the card just revealed in the legal Ward response window.
            bool manageableHorror=tag=="WindowChooseOne" && trueSolo && stage=="01110" && inParlor &&
                Value(me,"Code").TrimStart('c')=="01002" && priestOnMe && ready.Length==1 &&
                sanity>3+horror && health>damage && soloAssets.Any(a=>Value(a,"Code").TrimStart('c')=="01117") &&
                WardResponse(choices,"01163");
            bool awaitHunter=soloDaisy && hasLita && (spareMind || loneHunter) && !engaged && !canAttackPriest && !priestExhausted &&
                Value(here,"Code").TrimStart('c')=="01115" && health>2 && sanity>2 &&
                Value(Call(model,"Location",Call(model,"LocationOf",priest)),"Code").TrimStart('c')=="01112";
            // A Fight and a Resign do not provoke opportunity attacks. With the Priest engaged,
            // budget one retaliation and retain a full action at the exit. Also leave enough
            // health and sanity to take one simultaneous strike from all currently engaged enemies.
            bool extraMinion=priestOnMe && ready.Length==2 && ready.Any(e=>Value(e,"Code").TrimStart('c')=="01160");
            bool fightAtDoor=hasLita && inParlor && (loneHunter || extraMinion) && canAttackPriest;
            int fightCost=1+FirstActionSurcharge(CardRaw(me),"Fight");
            bool exitInReserve=actions>fightCost;
            // On a final action, a miss may trigger Retaliate and the enemy phase.
            bool safeFinalBlow=fightAtDoor && actions==fightCost && priestLife<=damagePerAttack &&
                ready.Length<=1 && (priestExhausted && !engaged || canSustain(2));
            bool atExit=fightAtDoor && (exitInReserve || safeFinalBlow) && health>1 &&
                (priestExhausted && !engaged || canSustain(1));
            var held=((IEnumerable<(string Id,string Code)>)Call(model,"Hand",me)).ToArray();
            int HeldIcons(string skill){
                var icons=table.GetType().Assembly.GetType("ArkhamUI.AiKnow").GetMethod("Icons",Flags);
                return held.Sum(h=>Convert.ToInt32(icons.Invoke(null,new object[]{Gathering.CoreCatalog.Normalize(h.Code),new[]{skill}})));
            }
            bool arrangeBook=soloDaisy && inParlor && !hasLita && !engaged && loneHunter && priestInHall &&
                health>2 && sanity>2 && actions>=2 && held.Any(h=>Gathering.CoreCatalog.Normalize(h.Code)=="01032") &&
                !soloAssets.Any(a=>Part(CardRaw(a),"slots").ValueKind==JsonValueKind.Array &&
                    Part(CardRaw(a),"slots").EnumerateArray().Any(s=>s.GetString()=="AllySlot")) && HeldIcons("combat")==0;
            bool bookFetched=soloDaisy && soloAssets.Any(a=>Value(a,"Code").TrimStart('c')=="01032") &&
                held.Any(h=>Gathering.CoreCatalog.Normalize(h.Code)=="01035");
            int combatReach=0;
            if(atExit || awaitHunter && actions==1){
                string skill=hasMindEffect ? "intellect" : "combat";
                string nativeSkill=hasMindEffect ? "SkillIntellect" : "SkillCombat";
                // The printed stat is unmodified. Apply the visible investigator modifiers once,
                // including Lita and Haunted, before adding legally matching cards in hand.
                int printed=Number(CardRaw(me),skill)??0;
                int adjustment=0;
                if(modifiers.ValueKind==JsonValueKind.Array)
                    foreach(var entry in modifiers.EnumerateArray()){
                        var m=Part(entry,"type");
                        if(m.ValueKind!=JsonValueKind.Object)m=entry;
                        string kind=Str(m,"tag");
                        if(Str(m,"skillType")==nativeSkill && (kind=="SkillModifier" ||
                            kind=="ActionSkillModifier" && Str(m,"action")=="Fight"))
                            adjustment+=Number(m,"value")??0;
                    }
                int icons=HeldIcons(skill);
                combatReach=printed+adjustment+icons;
                if(System.Environment.GetEnvironmentVariable("ARKHAM_COMPANION_TRACE")=="1")
                    GD.Print($"COMPANION_PRIEST_TEST_ESTIMATE skill={skill} printed={printed} modifiers={adjustment} icons={icons} total={combatReach}");
            }
            bool weaponAttack=soloDaisy && choices.Any(c=>Convert.ToString(Call(model,"ActionVerb",c))=="Fight" &&
                Part(Part(CardRaw(c),"ability"),"basic").ValueKind!=JsonValueKind.True);
            var catalog=CardLookup(table);
            bool PrintedFight(string code){
                var rules=Str(catalog(Gathering.CoreCatalog.Normalize(code)),"text");
                return rules.Contains("<b>攻击</b>") || rules.Contains("<b>Fight",StringComparison.OrdinalIgnoreCase);
            }
            bool playFightEvent(object option)=>Value(option,"Tag")=="TargetLabel" &&
                held.Any(h=>h.Id==Value(option,"TargetId")) &&
                Str(catalog(Gathering.CoreCatalog.Normalize(Value(option,"CardCode"))),"type_code")=="event" &&
                PrintedFight(Value(option,"CardCode"));
            bool publicAttackAlternative=fightAtDoor && (weaponAttack || choices.Any(playFightEvent));
            int difficulty=priest==null ? 0 : Convert.ToInt32(Call(model,"EnemyFight",priest));
            int neededMargin=safeFinalBlow ? 2 : priestLife<=damagePerAttack ? 0 : 1;
            bool unsupportedWait=awaitHunter && actions==1 && !spareMind && combatReach<difficulty &&
                !choices.Any(c=>Str(Part(CardRaw(c),"ability"),"cardCode").TrimStart('c')=="01031") &&
                !soloAssets.Any(a=>PrintedFight(Value(a,"Code"))) && !held.Any(h=>PrintedFight(h.Code));
            var lita=hasLita ? soloAssets.First(a=>Value(a,"Code").TrimStart('c')=="01117") : null;
            int SoakOneHit(string capacity,string mark,int hit)=>Math.Min(hit,Math.Max(0,
                (Number(CardRaw(lita),capacity)??0)-Convert.ToInt32(Call(model,mark,lita))));
            // A failed sortie used up the action that would have paid for resigning.
            // Move back only when one remaining soak plus Daisy covers both attacks.
            bool returnAfterFight=hasLita && inHall && priestOnMe && ready.Length==1 && actions==1 &&
                Repeated("Fight") && priestLife>damagePerAttack &&
                health>2*damage-SoakOneHit("health","Damage",damage) &&
                sanity>2*horror-SoakOneHit("sanity","Horror",horror);
            bool seekParlor=soloDaisy && inHall && !hasLita && !weaponAttack && priestLife>actions &&
                actions>=2+FirstActionSurcharge(CardRaw(me),"Move");
            string equippedCode(object asset)=>Value(asset,"Code").TrimStart('c');
            bool fightAsset(string code)=>code is "01060" or "05118" or "60407";
            int charges(object asset){
                var tokens=Part(CardRaw(asset),"tokens");
                return tokens.ValueKind==JsonValueKind.Array ? tokens.EnumerateArray()
                    .Where(t=>t[0].GetString()=="Charge").Sum(t=>t[1].GetInt32()) : 0;
            }
            bool battleGear=soloAssets.Any(a=>equippedCode(a)=="05118" ||
                fightAsset(equippedCode(a)) && charges(a)>0);
            bool equipForFight=trueSolo && tag=="PlayerWindowChooseOne" && Value(me,"Code").TrimStart('c')=="01002" &&
                !battleGear && !engaged && actions>0 &&
                (awaitHunter || stage=="01109" && inHall && cost>0 && inHallClues>=cost);
            // Only count combat tools that the native menu can actually play or activate.
            // Each event is a single strike. A spell needs a charge for each strike.
            var offense=new List<(object choice,int hit,int uses,int baseMargin,int margin)>();
            int hitBonus=hasLita ? 1 : 0;
            if(soloDaisy && canAttackPriest && actions>=fightCost && health>1 && (priestExhausted || canSustain(1))){
                int skill(string name)=>Convert.ToInt32(Call(model,"SkillValue",me,name));
                foreach(var option in choices){
                    var raw=CardRaw(option);
                    string sourceCode=Str(Part(raw,"ability"),"cardCode").TrimStart('c');
                    if(fightAsset(sourceCode) && Convert.ToString(Call(model,"ActionVerb",option))=="Fight"){
                        var asset=soloAssets.FirstOrDefault(a=>Value(a,"Id")==Str(Part(Part(raw,"ability"),"source"),"contents"));
                        if(asset==null)continue;
                        int uses=charges(asset); bool sword=sourceCode=="05118";
                        if(!sword && uses==0 || sourceCode=="01060" && sanity<=1 || sourceCode=="60407" && health<=1)continue;
                        string stat=sword ? "combat" : "willpower";
                        int boost=sword ? 1+(uses>0 ? 1 : 0) : 0;
                        int baseMargin=skill(stat)+boost-difficulty;
                        offense.Add((option,hitBonus+(sword && uses==0 ? 1 : 2),Math.Max(uses,sword ? 1 : 0),
                            baseMargin,baseMargin+HeldIcons(stat)));
                    }
                    if(Value(option,"Tag")=="TargetLabel" && Gathering.CoreCatalog.Normalize(Value(option,"CardCode"))=="06201" &&
                        held.Any(h=>h.Id==Value(option,"TargetId"))){
                        // The Ghoul Priest is Elite; Spectral Razor adds one damage against him.
                        int baseMargin=skill("combat")+skill("willpower")-difficulty;
                        offense.Add((option,2+hitBonus,1,baseMargin,baseMargin));
                    }
                    if(Value(option,"Tag")=="TargetLabel" && Gathering.CoreCatalog.Normalize(Value(option,"CardCode"))=="60217" &&
                        held.Any(h=>h.Id==Value(option,"TargetId"))){
                        int discard=Math.Min(Math.Max(0,held.Length-1),Math.Clamp(priestLife-1-hitBonus,1,2));
                        int baseMargin=skill("intellect")+discard-difficulty;
                        offense.Add((option,1+discard+hitBonus,1,baseMargin,baseMargin));
                    }
                }
            }
            var attacks=offense.Where(a=>a.margin>=0).OrderByDescending(a=>a.hit)
                .ThenByDescending(a=>a.margin).ThenByDescending(a=>a.uses).ToArray();
            var bestAttack=attacks.FirstOrDefault();
            // After the first test the committed hand cards may be gone. Count later
            // activations only at their uncommitted stat and consume the first charge/event.
            bool discardsForAttack=bestAttack.choice!=null && Value(bestAttack.choice,"Tag")=="TargetLabel" &&
                Gathering.CoreCatalog.Normalize(Value(bestAttack.choice,"CardCode"))=="60217";
            int potential=bestAttack.hit+attacks.Where(a=>a.baseMargin>=0 &&
                    (!discardsForAttack || Value(a.choice,"Tag")!="TargetLabel"))
                .SelectMany(a=>Enumerable.Repeat(a.hit,a.uses-(a.choice==bestAttack.choice ? 1 : 0)))
                .Take(Math.Max(0,actions-fightCost)).Sum();
            // A first strike in the hall can leave two actions to move and resign.
            // Count the Priest's retaliation and one attack of opportunity from
            // each ready enemy. Ordinary damage may be assigned to a single ally.
            bool coversHit(object asset,string stat,string mark,int assigned,int cost,int singleHit){
                int left=Math.Max(0,(Number(CardRaw(asset),stat)??0)-Convert.ToInt32(Call(model,mark,asset)));
                return assigned+Math.Min(left,singleHit)>cost;
            }
            int priestHit=priest==null || priestExhausted ? 0 : Hit(priest,"healthDamage");
            int priestHorror=priest==null || priestExhausted ? 0 : Hit(priest,"sanityDamage");
            string opener=bestAttack.choice==null ? "" : Str(Part(CardRaw(bestAttack.choice),"ability"),"cardCode").TrimStart('c');
            int fallBackDamage=damage+priestHit+(opener=="60407" ? 1 : 0);
            int fallBackHorror=horror+priestHorror+(opener=="01060" ? 1 : 0);
            bool openWithGear=inHall && bestAttack.choice!=null && bestAttack.uses>1 && bestAttack.hit>=2 &&
                actions>=fightCost+2 && bestAttack.margin>=1 &&
                (health>fallBackDamage && sanity>fallBackHorror || soloAssets.Any(a=>
                    coversHit(a,"health","Damage",health,fallBackDamage,priestHit) &&
                    coversHit(a,"sanity","Horror",sanity,fallBackHorror,priestHorror)));
            bool pursueWithGear=bestAttack.choice!=null && (potential>=priestLife || openWithGear ||
                inParlor && exitInReserve && bestAttack.margin>=1);
            if(soloDaisy && canAttackPriest && System.Environment.GetEnvironmentVariable("ARKHAM_COMPANION_TRACE")=="1")
                GD.Print($"COMPANION_PUBLIC_ATTACKS remaining={priestLife} actions={actions} options={string.Join(",",offense.Select(a=>$"{Value(a.choice,"Title")}:{a.hit}/{a.uses}/{a.baseMargin}/{a.margin}"))} ceiling={potential} reserve={openWithGear}");
            bool exitAfterGear=soloDaisy && inHall && priestOnMe && Repeated("Fight") && actions>=2 &&
                offense.Count>0 && potential<priestLife && canSustain(1) && !spareMind && !hasMindEffect &&
                !choices.Any(c=>playFightEvent(c) && Gathering.CoreCatalog.Normalize(Value(c,"CardCode"))!="06201");
            // Milan can take one ordinary damage from the Priest. Count him only
            // on a single attack, with enough sanity to take all its horror.
            bool milanCanCoverMove=seekParlor && ready.Length==1 && priestOnMe &&
                health==damage && sanity>horror && soloAssets.Any(a=>
                    Value(a,"Code").TrimStart('c')=="01033" &&
                    Number(CardRaw(a),"health")>Convert.ToInt32(Call(model,"Damage",a))+
                        (Number(CardRaw(a),"assignedHealthDamage")??0));
            for(int i=0;i<choices.Length;i++)
            {
                var c=choices[i]; var raw=(JsonElement)Property(c,"Raw"); var ability=Part(raw,"ability");
                bool basic=Part(ability,"basic").ValueKind==JsonValueKind.True;
                var verb=Convert.ToString(Call(model,"ActionVerb",c));
                string card=Str(ability,"cardCode").TrimStart('c');
                int points=0; string note=null;
                var source=Str(Part(ability,"source"),"contents");
                var otherEnemy=theirFoes.FirstOrDefault(e=>Value(e,"Id")==source && Value(e,"Code").TrimStart('c')!="01116");
                bool lethalOther=otherEnemy!=null && nearby!=null && (Hit(otherEnemy,"healthDamage")>=Left(nearby,"Health","Damage") ||
                    Hit(otherEnemy,"sanityDamage")>=Left(nearby,"Sanity","Horror"));
                if(trueSolo && stage=="01110" && Value(me,"Code").TrimStart('c')=="01002" && mindActive && Value(c,"Tag")=="TargetLabel" && Gathering.CoreCatalog.Normalize(Value(c,"CardCode"))=="01036")
                    (points,note)=(-80,"这轮已经可以用智力战斗和闪避，保留下一张《心胜于物》。");
                else if(prepareExit && actions>=2 && source==Value(ready[0],"Id") &&
                    (card=="01159" && verb=="Fight" && Convert.ToInt32(Call(model,"EnemyHealth",ready[0]))-
                        Convert.ToInt32(Call(model,"Damage",ready[0]))<=1 || card=="01160" && verb=="Evade"))
                    (points,note)=(123,card=="01159"
                        ? "祭司已横置。用智力攻击只剩1生命的鼠群，成功后它无法猎行追来，仍有一动可进客厅。"
                        : "祭司已横置。用智力闪避爪牙，再进客厅。爪牙没有猎手能力，留在走廊。");
                else if(soloDaisy && inHall && priestInHall && priestExhausted && actions==1 && card=="01115" && verb=="Move" &&
                    (!engaged || prepareExit))
                    (points,note)=(121,"最后一动进入客厅；下回合在出口行动。");
                else if(seekParlor && hasMindEffect && priestOnMe && actions>=3 && card=="01116" && verb=="Evade")
                    (points,note)=(118,"这轮徒手全中也无法击倒祭司。先用智力闪避，争取进入客厅谈判或撤退。");
                else if(seekParlor && card=="01115" && verb=="Move" &&
                    (!engaged && priestExhausted || (canSustain(1) || milanCanCoverMove) && (actions==2 || !hasMindEffect && !spareMind)))
                    (points,note)=(117,engaged
                        ? "徒手伤害不足，当前能承受移动引发的借机攻击，先进客厅争取撤退。"
                        : "祭司已经横置，趁现在进客厅，那里可以谈判或撤退。");
                else if(arrangeBook && Value(c,"Tag")=="TargetLabel" &&
                    (resources<2 && actions>=3 && Gathering.CoreCatalog.Normalize(Value(c,"CardCode"))=="01088" ||
                     resources>=2 && Gathering.CoreCatalog.Normalize(Value(c,"CardCode"))=="01032"))
                    (points,note)=(124,"手里没有战斗图标，盟友槽空着。先为研究馆员备好资源，请他查找能投入攻击的书，再与丽塔谈判。");
                else if(soloDaisy && !hasLita && !engaged &&
                    (priestExhausted && spareMind || loneHunter && health>2 && sanity>2 && priestInHall &&
                     (priestExhausted || actions>=2 || actions==1 && bookFetched)) &&
                    verb=="Parley" && card=="01115")
                    (points,note)=(117,"当前没有敌人交战，祭司在走廊。先在出口谈判，争取丽塔的攻击支援。");
                else if(manageableHorror && Value(c,"Tag")=="SkipTriggersButton")
                    (points,note)=(122,"《腐烂的尸体》至多造成3恐惧，当前还承受得起祭司反击。进行意志检定，保留《守护结界》的通配图标给首击。");
                else if(equipForFight && Value(c,"Tag")=="TargetLabel" && fightAsset(Gathering.CoreCatalog.Normalize(Value(c,"CardCode"))) &&
                    held.Any(h=>h.Id==Value(c,"TargetId")))
                    (points,note)=(117,"还没有可用的战斗支援。现在没有交战，先装备可合法打出的武器或法术，后面还有行动。");
                else if(pursueWithGear && ReferenceEquals(c,bestAttack.choice))
                    (points,note)=(128,"使用当前可发动的战斗牌。按充能、剩余行动和祭司生命计算，本轮有收尾机会，或失手后仍可撤退。");
                else if(exitAfterGear && card=="01115" && verb=="Move")
                    (points,note)=(129,"余下的攻击需要重复投入同一批手牌，难以打完。现在可以承受移走时的借机攻击，并用下一动撤退。");
                else if(returnAfterFight && card=="01115" && verb=="Move")
                    (points,note)=(129,"只剩一动且本击无法击倒祭司。丽塔和黛西可以承受移动及敌人阶段的两次攻击，先退回客厅。");
                else if(unsupportedWait && verb=="Resign")
                    (points,note)=(129,"猎手仍在走廊，手牌全投也够不到祭司的战斗难度。用最后一动撤退。");
                else if(atExit && Value(c,"Tag")=="TargetLabel" && !mindActive && Gathering.CoreCatalog.Normalize(Value(c,"CardCode"))=="01036")
                    (points,note)=(125,"出口就在脚下，先用快速事件把本轮战斗改为智力。");
                else if(atExit && !publicAttackAlternative && verb=="Fight" && card=="01116" && combatReach>=difficulty+neededMargin)
                    (points,note)=(121,exitInReserve
                        ? "丽塔在场。当前手牌支持这次攻击，失手后还能承受反击并用一动撤退。"
                        : "祭司已在一击范围，技能至少高出难度2。按可见敌人计算，失手也能撑过敌人阶段。");
                else if(fightAtDoor && !publicAttackAlternative && verb=="Resign" &&
                    (!atExit || !spareMind && combatReach<difficulty+neededMargin))
                    (points,note)=(124,"当前的攻击余量、剩余行动或承伤空间不足，在客厅撤退。");
                else if(awaitHunter && resources>=4 && !soloAssets.Any(a=>Value(a,"Code").TrimStart('c')=="01031") &&
                    Value(c,"Tag")=="TargetLabel" && Gathering.CoreCatalog.Normalize(Value(c,"CardCode"))=="01031")
                    (points,note)=(120,"黛西可以用额外书籍行动查找三张牌。趁猎手还在走廊装备《智慧古书》，留一资源给事件。");
                else if(awaitHunter && card=="01031" && !basic)
                    (points,note)=(120,"使用《智慧古书》查找本次公开的三张牌，准备客厅里的攻击。");
                else if(awaitHunter && actions>0 && Value(c,"Tag")=="ComponentLabel" && Str(Part(raw,"component"),"tag")=="InvestigatorDeckComponent" && hand<8)
                    (points,note)=(118,"丽塔已在场，祭司能从隔壁猎行过来。留在客厅抽牌，为下轮攻击准备投入。");
                else if(awaitHunter && hand>=8 && Value(c,"Tag")=="EndTurnButton")
                    (points,note)=(118,"手牌已满，留在出口等猎手靠近。");
                else if(awaitHunter && (verb=="Resign" || verb=="Move"))
                    (points,note)=(-50,"丽塔在场，当前能够承受猎手的一击，留在出口等待。");
                else if(prepareMachete && Value(c,"Tag")=="TargetLabel" && Gathering.CoreCatalog.Normalize(Value(c,"CardCode"))=="01020")
                    (points,note)=(94,"走廊的线索已经足够，推进前还有行动。趁没有敌人交战，装备不依赖弹药的大砍刀。");
                else if(takeOpenExit && card=="01115" && verb=="Move")
                    (points,note)=(114,"已摆脱身上的敌人，剩余两动可以进客厅并撤退。此时接住祭司会让你失去这条退路。");
                else if(coverWindow && verb=="Resign" && actions==1 && allyAtRisk && !engaged &&
                    Repeated("Evade") && Repeated("Move") && activePartners.All(inv=>PublicFlag(inv,"endedTurn")))
                    (points,note)=(114,"已经摆脱敌人并抵达客厅。同伴已经行动完，最后一动谈判也来不及带丽塔返回，趁现在撤退。");
                else if(drawPriestAway && card=="01115" && verb=="Move")
                    (points,note)=(114,"只余一动，已来不及自己移动再撤退。把祭司从走廊带走，同伴仍能耐受其余敌人的攻击并向客厅撤离。");
                else if(coverWindow && theirDanger && hasMindEffect && !engaged && actions>=3 && lethalOther && verb=="Engage" &&
                    theirFoes.Any(e=>Value(e,"Id")==Value(priest,"Id")) && priestLife>actions && health>Hit(priest,"healthDamage") &&
                    sanity>Hit(priest,"sanityDamage") && Convert.ToInt32(Call(model,"EnemyEvade",otherEnemy))<Convert.ToInt32(Call(model,"EnemyEvade",priest)))
                    (points,note)=(108,"同伴还承受不起第二只敌人。先接较容易闪避的敌人，留下一个行动接走祭司。");
                else if(coverWindow && theirDanger && hasMindEffect && actions>=2 && !priestOnMe && !costlyCover && verb=="Evade" &&
                    ready.Any(e=>Value(e,"Id")==source) && theirFoes.Any(e=>Value(e,"Id")==Value(priest,"Id")))
                    (points,note)=(108,"用本轮的智力加值闪避身上的敌人，空出最后一个行动接走同伴身上的祭司。");
                else if(coverWindow && theirDanger && !engaged && actions==1 && card=="01116" && verb=="Engage" &&
                    health>Hit(priest,"healthDamage") && sanity>Hit(priest,"sanityDamage") && priestLife>1)
                    (points,note)=(105,"同伴这轮已无法承受祭司，自己仍能承受它一击，用最后一个行动接敌。");
                else if(coverWindow && farFromKill && priestOnMe && otherEnemy!=null && card=="01101" && verb=="Parley")
                    (points,note)=(112,"祭司已转向你。支付打手的谈判费用可立即将他弃掉，让同伴行动时少受一次攻击。");
                else if(coverWindow && farFromKill && theirDanger && priestOnMe && verb=="Evade" && card=="01116" &&
                    theirFoes.Any(e=>Value(e,"Id")!=Value(priest,"Id")) && actions>=2)
                    (points,note)=(111,"同伴还被足以击败他的敌人缠住。先躲避祭司，成功后可再接走另一名敌人。");
                else if(coverWindow && farFromKill && theirDanger && !theirFoes.Any(e=>Value(e,"Id")==Value(priest,"Id")) && otherEnemy!=null && verb=="Engage" &&
                    canSustain(1) && health>2*damage+Hit(otherEnemy,"healthDamage") && sanity>2*horror+Hit(otherEnemy,"sanityDamage"))
                    (points,note)=(104,"接走足以击败同伴的敌人，给同伴留出下个行动窗口。当前能承受接敌和敌人阶段的攻击。");
                else if(coverWindow && farFromKill && verb=="Move" && card=="01115" &&
                    ((priestOnMe && nearby!=null && !theirDanger && canSustain(2)) ||
                     (activePartners.Length==0 && actions>=2 && canSustain(2))))
                    (points,note)=(103,"可承受转移时的攻击，向客厅出口移动。与你交战的敌人会随你离开原地点。");
                else if(coverWindow && farFromKill && verb=="Resign" && activePartners.Length==0)
                    (points,note)=(110,"同伴已经离场，当前攻击不足以击败祭司，使用客厅提供的撤退行动。");
                else
                if(prepareHealing && ((Value(c,"Tag")=="TargetLabel" && Gathering.CoreCatalog.Normalize(Value(c,"CardCode"))=="01035" &&
                    !PublicItems(model,"AssetsOf",me).Any(a=>Value(a,"Code").TrimStart('c')=="01035")) || card=="01035"))
                    (points,note)=(89,"走廊的线索已经够了。同地点有调查员受伤，趁没有准备好的敌人与你交战，准备或使用《医学教科书》。");
                else if(tag=="PlayerWindowChooseOne" && canAttackPriest && Value(c,"Tag")=="TargetLabel" &&
                    Gathering.CoreCatalog.Normalize(Value(c,"CardCode"))=="01036" &&
                    Convert.ToInt32(Call(model,"SkillValue",me,"intellect"))>Convert.ToInt32(Call(model,"SkillValue",me,"combat")))
                    (points,note)=(102,"同地点有可攻击的祭司。《心胜于物》是快速事件，这回合可以用较高的智力战斗。");
                else if(tag=="PlayerWindowChooseOne" && card=="01116" && verb=="Engage" && allyAtRisk && !engaged &&
                    Convert.ToInt32(Call(model,"Actions",me))>=2 && Convert.ToInt32(Call(model,"Health",me))-Convert.ToInt32(Call(model,"Damage",me))>2)
                    (points,note)=(95,"祭司的一击足以击败同伴。先接敌，再攻击或闪避，失手不会误伤同伴。");
                else if(tag=="PlayerWindowChooseOne" && priestOnMe && !soloMacheteFight && card=="01116" && verb=="Fight" && (priestLife==1 || hasMindEffect))
                    (points,note)=(98,priestLife==1 ? "祭司只剩1生命，成功一击即可完成本幕，且它与你交战，没有误伤队友的风险。"
                        : "已经接住祭司，这回合可用智力攻击。趁加值仍有效削减祭司生命。");
                else if(tag=="PlayerWindowChooseOne" && !string.IsNullOrEmpty(allyLocation) && !allyAtRisk && !litaMine &&
                    !Items(model,"Investigators").Any(inv=>PublicItems(model,"AssetsOf",inv).Any(a=>Value(a,"Code").TrimStart('c')=="01117")) &&
                    card=="01115" && verb=="Move" && Convert.ToInt32(Call(model,"Actions",me))>=2)
                    (points,note)=(86,"还有行动可进客厅谈判。争取让丽塔支援队友攻击祭司。");
                else if(tag=="PlayerWindowChooseOne" && !string.IsNullOrEmpty(allyLocation) && card=="01115" && verb=="Parley")
                    (points,note)=(85,"同伴仍在场，你未被敌人缠住。可尝试谈判取得丽塔，再带她到同伴处增强攻击。");
                else if(tag=="PlayerWindowChooseOne" && !string.IsNullOrEmpty(allyLocation) && litaMine && basic && verb=="Move" &&
                    Value(table.GetType().GetMethod("MoveDestination",Flags).Invoke(null,new[]{model,c}),"Id")==allyLocation)
                    (points,note)=(85,"带丽塔与同伴会合，同地点可增加战力，攻击怪物成功时可多造成1伤害。");
                else if(tag=="PlayerWindowChooseOne" && litaMine && allyInCombat && allyLocation==Value(here,"Id") && basic && verb=="Move")
                    (points,note)=(-50,"丽塔和正在交战的同伴同处一地；此时离开会失去她的战力和额外伤害支援。");
                else if(clueStage && card==stage && ContainsTag(Part(ability,"type"),"GroupClueCost"))
                    (points,note)=(100,"规则已提供当前目标的团队线索支付能力，可推进本幕。");
                else if(tag=="PlayerWindowChooseOne" && basic && verb=="Investigate")
                {
                    if(clues==0) (points,note)=(-90,"地点没有线索；普通调查成功也没有地点线索可拿。");
                    else if(!clueStage) (points,note)=(-55,"本幕靠击败食尸鬼祭司推进，额外线索不推进当前目标。");
                    else if(engaged) (points,note)=(-35,"正被未横置的敌人缠住，普通调查可能引发借机攻击。");
                    else (points,note)=(48,"当前地点还有 "+clues+" 个线索，可为本幕目标收集。");
                }
                else if(tag=="PlayerWindowChooseOne" && basic && verb=="Move" && !engaged)
                {
                    var dest=table.GetType().GetMethod("MoveDestination",Flags).Invoke(null,new[]{model,c});
                    if(dest!=null && clueStage)
                    {
                        bool revealed=(bool)Call(model,"Revealed",dest);
                        bool toHall=Value(dest,"Code").TrimStart('c')=="01112";
                        if(needsClueRoute && inHall && roomToSearch(dest))
                            (points,note)=(revealed ? 89 : 87,"走廊没有线索，本幕还不能推进。现在进入有线索或尚未探索的房间。");
                        else if(needsClueRoute && !inHall && toHall && Items(model,"Locations").Any(roomToSearch) &&
                            !Items(model,"Enemies").Any(e=>!PublicFlag(e,"exhausted") &&
                                Convert.ToString(Call(model,"LocationOf",e))==Value(dest,"Id")))
                            (points,note)=(87,"本房间的线索已经取完。经走廊前往另一间可调查的房间。");
                        else if(leaveAfterEvade && (!revealed || Clues(dest)>0) && !Items(model,"Enemies").Any(enemy=>
                            !PublicFlag(enemy,"exhausted") && Convert.ToString(Call(model,"LocationOf",enemy))==Value(dest,"Id")))
                            (points,note)=(revealed ? 92 : 90,"刚闪避的敌人还在走廊，下一轮会重整。趁现在离开无线索地点，继续调查。");
                        else if(stage=="01109" && !inHall && toHall && cost>0 && inHallClues<cost && inHallClues+mine>=cost)
                            (points,note)=(80,"移动后走廊内的调查员能凑齐线索，轮末可支付推进。");
                        else if(stage=="01109" && inHall && cost>0 && inHallClues>=cost && inHallClues-mine<cost)
                            (points,note)=(-65,"留在走廊才能凑齐本轮末支付所需的线索。");
                        else if(clues==0 && revealed && Clues(dest)>0)
                            (points,note)=(42,"本地无线索，目的地有 "+Clues(dest)+" 个公开线索。");
                        else if(clues==0 && !revealed)
                            (points,note)=(28,"本地无线索，可探索未揭示地点；目的地线索数未知。");
                    }
                }
                else if(engaged && basic && verb=="Evade") (points,note)=(34,"可闪避缠身敌人，降低后续行动和敌人阶段的受伤风险。");
                else if(tag=="PlayerWindowChooseOne" && Value(c,"Tag")=="ComponentLabel")
                {
                    string component=Str(Part(raw,"component"),"tag");
                    bool drawing=component=="InvestigatorDeckComponent";
                    bool taking=Str(Part(raw,"component"),"tokenType")=="ResourceToken";
                    if((drawing && hand>=5 && Repeated("Draw")) || (taking && resources>=5 && Repeated("Resource")))
                        (points,note)=(-32,"本回合已做过相同补给且存量充足；有推进或脱险机会时优先。");
                }
                if(note!=null) scored.Add(new Advice(ActionId(i),points,note));
            }
            return new(stage,clues,team,cost,engaged,scored.ToArray());
    }
    private static object ApplyTactics(object[] choices,object pick,object native,Func<object,bool> preferred,out string why)
    {
        why=null;
        if(advice==null || advice.actions.Length==0) return pick;
        Advice Hint(object choice)=>advice.actions.FirstOrDefault(a=>a.id==ActionId(Array.IndexOf(choices,choice)));
        int Score(object choice) => Hint(choice)?.priority ?? 0;
        var best=choices.OrderByDescending(Score).First();
        // A direct fight order remains decisive when a legal fight is available.
        if(preferred(pick) && tactic=="战斗优先") return pick;
        if(Score(best)>=80 || Score(pick)<0 || (Value(pick,"Tag")=="EndTurnButton" && Score(best)>0))
        {
            if(Score(best)<80 && native!=null && choices.Contains(native) && Score(native)>=0 && Value(native,"Tag")!="EndTurnButton")
                best=native;
            if(Score(best)>Score(pick) && !ReferenceEquals(best,pick))
            {
                why=(Hint(pick)?.reason ?? "")+" "+(Hint(best)?.reason ?? "采用原版 AI 的其他合法选择。");
                return best;
            }
        }
        return pick;
    }
}

