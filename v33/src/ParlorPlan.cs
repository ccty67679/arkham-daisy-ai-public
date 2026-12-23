using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

namespace LocalCompanion;

public static partial class Companion
{
    private sealed record DoorAttack(int Index, string Title, int Cost, int Damage, string Skill,
        int Value, string SpentCard = "", int Horror = 0, int Preparation = -1);
    private sealed record DoorLine(int Choice,string First,string Reason,double Score);

    // Standard Gathering, first face only. Count a curse (draw again at -2),
    // bless or unknown modifier as no success. No order or token identity is used.
    private static int DoorSuccess(IEnumerable<string> faces, int lead, int ghouls, bool badSign)
        => faces.Count(f => f switch {
            "PlusOne" => lead >= -1,
            "Zero" => lead >= 0,
            "ElderSign" => !badSign && lead >= 0,
            "MinusOne" or "Cultist" => lead >= 1,
            "Skull" => lead >= ghouls,
            "MinusTwo" or "Tablet" => lead >= 2,
            "MinusThree" => lead >= 3,
            "MinusFour" => lead >= 4,
            _ => false
        });

    // Rebuild from the public menu on every decision. Plans are projections,
    // never a queue: recruitment, costs and damage may change later choices.
    private static TableAdvice ParlorPlan(object table, object model, object[] choices)
    {
        string Code(object x) => Value(x,"Code").TrimStart('c');
        var me = Property(model,"Me");
        if (roster.Length!=1 || Code(me)!="01002" || Code(Property(model,"Act"))!="01110" ||
            Code(Property(model,"MyLocation"))!="01115" || Value(model,"Difficulty")!="Standard" ||
            Items(model,"Investigators").Length!=1 ||
            Str((JsonElement)Property(model,"Scenario"),"id").TrimStart('c')!="01104") return null;

        var owned=PublicItems(model,"AssetsOf",me);
        var hand=((IEnumerable<(string Id,string Code)>)Call(model,"Hand",me))
            .Select(h=>(h.Id,Code:Gathering.CoreCatalog.Normalize(h.Code))).ToArray();
        bool book(string id)=>id is "60233" or "07159";
        if(!owned.Any(a=>book(Code(a))) && !hand.Any(h=>book(h.Code)))return null;
        var ready=PublicItems(model,"EngagedWith",me).Where(e=>!PublicFlag(e,"exhausted")).ToArray();
        var priest=ready.FirstOrDefault(e=>Code(e)=="01116");
        if(priest==null)return null;
        int Count(object e,string name)=>Convert.ToInt32(Call(model,name,e));
        int Stat(string skill)=>Convert.ToInt32(Call(model,"SkillValue",me,skill));
        int life=Count(priest,"EnemyHealth")-Count(priest,"Damage");
        int hp=Count(me,"Health")-Count(me,"Damage"), san=Count(me,"Sanity")-Count(me,"Horror");
        int actions=Count(me,"Actions"), difficulty=Count(priest,"EnemyFight");
        int Tokens(object a,string token){
            var ts=Part(CardRaw(a),"tokens");
            return ts.ValueKind==JsonValueKind.Array?ts.EnumerateArray().Where(x=>x[0].GetString()==token).Sum(x=>x[1].GetInt32()):0;
        }
        object Asset(string code)=>owned.FirstOrDefault(a=>Code(a)==code);
        int secrets=Tokens(Asset("60233"),"Secret");
        var lita=Asset("01117");
        bool hasLita=lita!=null;
        int At(Func<object,bool> match)=>Array.FindIndex(choices,c=>Property(c,"Enabled") is true && match(c));
        JsonElement Ability(object c)=>Part(CardRaw(c),"ability");
        string Card(object c)=>Gathering.CoreCatalog.Normalize(Value(c,"CardCode"));
        int Power(string code,int idx)=>At(c=>Str(Ability(c),"cardCode").TrimStart('c')==code && Number(Ability(c),"index")==idx);
        int Play(string id)=>At(c=>Value(c,"Tag")=="TargetLabel" && Card(c)==id &&
            hand.Any(h=>h.Id==Value(c,"TargetId")) && ContainsTag(Part(CardRaw(c),"messages"),"InitiatePlayCardWithWindows"));
        int Exit()=>At(c=>Str(Ability(c),"cardCode").TrimStart('c')=="01115" && Convert.ToString(Call(model,"ActionVerb",c))=="Resign");
        var icons=table.GetType().Assembly.GetType("ArkhamUI.AiKnow").GetMethod("Icons",Flags);
        int Icons(string id,string skill)=>Convert.ToInt32(icons.Invoke(null,new object[]{id,new[]{skill}}));
        // Reserve combat/willpower cards and attack events during a parley.
        // Promise of Power changes the bag and can cost horror; do not price it as a free icon.
        // When a playable Razor already has +2 after recruitment, a wild
        // icon can safely move to the parley. Do not assume it is playable
        // through Dissonant Voices or when its cost is unaffordable.
        bool razorReady=hand.Any(h=>h.Code=="06201") && Count(me,"Resources")>=2 &&
            !ContainsTag(Part(CardRaw(me),"modifiers"),"CannotPlay") &&
            Stat("combat")+Stat("willpower")+1>=difficulty+2;
        bool ForTalk(string code)=>Icons(code,"intellect")>0 && code is not ("01036" or "07032" or "06201" or "60233") &&
            (razorReady || Icons(code,"combat")==0 && Icons(code,"willpower")==0);
        int talkDiff=Asset("02272")==null?4:2;
        int talkIcons=0;
        foreach(int icon in hand.Where(h=>ForTalk(h.Code)).Select(h=>Icons(h.Code,"intellect")).OrderByDescending(x=>x)){
            if(Stat("intellect")+talkIcons>=talkDiff+2)break;
            talkIcons+=icon;
        }
        int Need(int lead)=>Math.Max(0,(3-lead)/2);
        TableAdvice Select(int index,string reason,string details=""){
            if(System.Environment.GetEnvironmentVariable("ARKHAM_COMPANION_TRACE")=="1")
                GD.Print($"COMPANION_PARLOR hp={hp}/{san} actions={actions} priest={life} secrets={secrets} lita={hasLita} pick={ActionId(index)} {reason} {details}");
            return new("01110",0,0,0,true,new[]{new Advice(ActionId(index),160,reason)});
        }

        int hit(object e)=>Number(CardRaw(e),"healthDamage")??0;
        int fear(object e)=>Number(CardRaw(e),"sanityDamage")??0;
        int damage=ready.Sum(hit),horror=ready.Sum(fear);
        int money=Count(me,"Resources");
        int bookCost=Number(CardLookup(table)("60233"),"cost")??3;
        bool safeEquip=hp>damage && san>horror;
        bool reserveBook=actions>=1 && life>3 && money>=bookCost && safeEquip && hand.Any(h=>h.Code=="60233");
        var test=(JsonElement)Property(model,"SkillTest");
        if(Property(model,"InSkillTest") is true){
            var target=Str(Part(test,"target"),"contents");
            bool talk=Str(test,"action")=="Parley" && Items(model,"Assets").Any(a=>Code(a)=="01117" && Value(a,"Id")==target);
            bool fight=Str(test,"action")=="Fight" && target==Value(priest,"Id");
            if(!talk && !fight)return null;
            if(Number(test,"modifiedSkillValue") is not int current || Number(test,"modifiedDifficulty") is not int diff)return null;
            int boost=Power("60233",1);
            if(boost>=0 && Str(test,"step")=="SkillTestFastWindow1"){
                int leave=talk?1:0;
                if(secrets>leave && current+(talk?talkIcons:0)<diff+2)
                    return Select(boost,talk?$"谈判 {current} 对 {diff}，用一秘密加 2，保留至少一秘密给攻击。":
                        $"攻击 {current} 对 {diff}，用一秘密加 2。技能达到难度加 2 后停手。");
                int pass=At(c=>Value(c,"Tag")=="SkipTriggersButton");
                if(pass>=0)return Select(pass,talk?"保留最后的战斗秘密，谈判投入只用不影响后续攻击的图标。":"技能加值已够，留住其余秘密。");
            }
            int start=At(c=>Value(c,"Tag")=="StartSkillTestButton");
            if(start<0)return null;
            var skill=TestSkills(test).FirstOrDefault();
            if(skill==null)return null;
            var can=Enumerable.Range(0,choices.Length).Where(i=>{
                var c=choices[i];
                return Value(c,"Tag")=="TargetLabel" && ContainsTag(Part(CardRaw(c),"messages"),"SkillTestCommitCard_") &&
                    hand.Any(h=>h.Id==Value(c,"TargetId")) && !(reserveBook && Card(c)=="60233") && (talk?ForTalk(Card(c)):Card(c)!="07032") && Icons(Card(c),skill)>0;
            }).OrderByDescending(i=>Icons(Card(choices[i]),skill)).ToArray();
            if(current<diff+2 && can.Length!=0)
                return Select(can[0],$"{(talk?"谈判":"攻击")} {current} 对 {diff}，投入 {Icons(Card(choices[can[0]]),skill)} 个合法图标。"+
                    (talk?"保留预定用于攻击的牌。":reserveBook?"保留高阶死灵之书，命中后可考虑快速补 3 伤。":"争取高出难度 2。"));
            return Select(start,$"{(talk?"谈判":"攻击")} {current} 对 {diff}。"+(current>=diff+2?"已达到两点余量。":
                talk?"保留攻击图标，结算后重看退路。":"没有其余无附加代价的适用图标。"));
        }
        if(Value(model,"QuestionTag")!="PlayerWindowChooseOne" || actions<1 || actions>3)return null;
        int exit=Exit();
        if(exit<0)return null;
        var faces=Items(model,"ChaosFaces").Select(f=>f.ToString()).ToArray();
        if(faces.Length==0)return null;
        var here=Call(model,"LocationOf",me);
        var local=Items(model,"Enemies").Where(e=>Equals(Call(model,"LocationOf",e),here)).ToArray();
        int ghouls=Math.Max(1,local.Count(e=>Code(e)=="01116" || Convert.ToString(Call(model,"Name",e)).Contains("食尸鬼")));
        int Pass(int lead)=>DoorSuccess(faces,lead,ghouls,Asset("01009")!=null);
        int parley=Power("01115",1), basic=Power("01116",100), blade=Play("06201");
        int spell=Power("01060",1), tome=Power("07159",1), mind=Play("01036");
        int fast=Power("60233",4);
        if(fast>=0 && secrets>=4)return Select(fast,"已交战，可用四秘密快速打出 3 伤，不耗撤退行动。结算后按剩余生命再选。");
        int equip=Play("60233");
        if(equip>=0 && safeEquip && life<=3 && ready.Length==1)
            return Select(equip,$"祭司余 {life} 血，装备死灵之书先受借机 {damage} 伤 {horror} 恐惧。黛西能承受，随后可用快速能力补 3 伤。若未能装备，重看退路。");
        var mods=Part(CardRaw(me),"modifiers");
        var taken=Part(CardRaw(me),"actionsTaken");
        bool Done(string verb)=>taken.ValueKind==JsonValueKind.Array && taken.EnumerateArray().Any(turn=>
            turn.ValueKind==JsonValueKind.Array && turn.EnumerateArray().Any(a=>a.ValueKind==JsonValueKind.String && a.GetString()==verb));
        int surcharge=FirstActionSurcharge(CardRaw(me),"Fight");
        int cost=1+surcharge;
        bool active=mods.ValueKind==JsonValueKind.Array && mods.EnumerateArray()
            .Any(m=>m.GetRawText().Contains("SkillIntellect") && m.GetRawText().Contains("SkillCombat"));
        bool extraBook=!Done("Activate") && !ContainsTag(Part(CardRaw(me),"usedAdditionalActions"),"TraitRestrictedAdditionalAction") && ContainsTag(mods,"TraitRestrictedAdditionalAction");
        bool allySlot=owned.Any(a=>{
            var slots=Part(CardRaw(a),"slots");
            return slots.ValueKind==JsonValueKind.Array && slots.EnumerateArray().Any(s=>s.GetString()=="AllySlot");
        });
        var recruit=Items(model,"Assets").FirstOrDefault(a=>Code(a)=="01117");
        bool canTalk=!hasLita && !allySlot && recruit!=null && parley>=0 && actions>=2 && hp>1 && san>1;
        int soak(object a,string capacity,string loss)=>a==null?0:Math.Max(0,(Number(CardRaw(a),capacity)??0)-Count(a,loss));
        // Only count Lita. An occupied ally slot can force a discard. Further assets,
        // optional cancels and unknown future cards are never necessary for a new line.
        int intellect=Stat("intellect"),combat=Stat("combat"),will=Stat("willpower");
        int talkSecrets=Math.Min(Math.Max(0,secrets-1),Need(intellect+talkIcons-talkDiff));
        int talkLead=intellect+talkIcons+2*talkSecrets-talkDiff;
        int talkPass=Pass(talkLead);
        var attacks=new List<DoorAttack>();
        if(basic>=0)attacks.Add(new(basic,"普通攻击",cost,1,active?"intellect":"combat",active?intellect:combat));
        if(mind>=0 && !active && basic>=0 && intellect>combat)
            attacks.Add(new(basic,"心胜于物再攻击",cost,1,"intellect",intellect,"01036",0,mind));
        if(blade>=0)attacks.Add(new(blade,"幽灵利刃",cost,2,"combat",combat+will,"06201"));
        if(spell>=0 && Tokens(Asset("01060"),"Charge")>0)
            attacks.Add(new(spell,"皱缩术",cost,2,"willpower",will,"",1));
        if(tome>=0 && Asset("07159")!=null && !PublicFlag(Asset("07159"),"exhausted")){
            int doom=Tokens(Asset("07159"),"Doom");
            int room=Convert.ToInt32(Property(model,"DoomThreshold"))-Convert.ToInt32(Call(model,"AgendaDoomCount",Property(model,"Agenda")));
            int existing=1+doom+(hasLita?1:0);
            if(doom<3 && (room>=3 || life==existing+1))doom++;
            attacks.Add(new(tome,"深渊典籍",cost-(extraBook?1:0),1+doom,"intellect",intellect+doom));
        }
        var routes=new List<DoorLine>();
        var report=new List<string>{"撤退=现在可用"};
        if(!canTalk)report.Add(allySlot&&!hasLita?"谈判=盟友槽已占":"谈判=已招募或行动、承伤不足");
        if(Play("60233")>=0 || Play("07159")>=0 || Play("01060")>=0)
            report.Add($"装备=先受借机{damage}/{horror}且耗1动");
        bool farEnemy(object e){
            if(PublicFlag(e,"exhausted") || ready.Any(r=>Value(r,"Id")==Value(e,"Id")))return false;
            // A Ghoul Minion or Ravenous Ghoul in the attic/cellar cannot reach
            // the Parlor in one move; do not assume an unknown foe is harmless.
            string room=Code(Call(model,"Location",Call(model,"LocationOf",e)));
            return !(Code(e)=="01160" && room=="01112" ||
                Code(e) is ("01160" or "01161") && room is ("01113" or "01114"));
        }
        bool external=Items(model,"Enemies").Any(farEnemy);
        foreach(var attack in attacks.OrderByDescending(a=>a.Value)){
            int ordinary=attack.Damage+(hasLita?1:0);
            int first=attack.Preparation>=0?attack.Preparation:attack.Index;
            int payment=attack.SpentCard==""?0:Number(CardLookup(table)(attack.SpentCard),"cost")??(attack.SpentCard=="01036"?1:2);
            // Attack -> equip -> fast 3. Save a real action even if the
            // projected first test fails. Rediscover the play in the new menu.
            if(equip>=0 && ready.Length==1 && reserveBook && life-ordinary is >=1 and <=3 &&
                money>=bookCost+payment && actions>attack.Cost && san>horror+attack.Horror){
                int spare=hand.Where(h=>h.Code!="60233" && h.Code!="07032" && h.Code!=attack.SpentCard).Sum(h=>Icons(h.Code,attack.Skill));
                int margin=attack.Value+Math.Min(spare,Math.Max(0,difficulty+2-attack.Value))-difficulty;
                int p=Pass(margin);
                report.Add($"{attack.Title}后装备书={ordinary}+3伤，首击预计首抽{p}/{faces.Length}");
                if(margin>=0 && p>0)routes.Add(new(first,attack.Title+"后装备死灵之书",
                    $"{attack.Title}预计首抽 {p}/{faces.Length} 可过，先打 {ordinary} 伤，保留高阶死灵之书。"+
                    $"命中后若能承受装备借机 {damage} 伤 {horror} 恐惧，可快速再打 3 伤。失手还留 {actions-attack.Cost} 动重看退路。",
                    (double)p/faces.Length-0.025));
            }
            // Two strikes: only reuse an ordinary attack or a charged spell.
            // No first-test icons, paid events, or secrets are counted again.
            if(ordinary<life && actions>attack.Cost && hp>hit(priest) && san>fear(priest)+attack.Horror){
                foreach(var next in attacks.Where(n=>n.Index==basic && n.Preparation<0 ||
                    n.Index==spell && Tokens(Asset("01060"),"Charge")>=(attack.Index==spell?2:1))){
                    int lastCost=next.Cost-surcharge;
                    int spareActions=actions-attack.Cost-lastCost;
                    int total=ordinary+next.Damage+(hasLita?1:0);
                    if(spareActions<0 || total<life || next.Value<difficulty ||
                        spareActions==0 && (external || hp<=damage+hit(priest) || san<=horror+fear(priest)+attack.Horror+next.Horror))continue;
                    int spare=hand.Where(h=>h.Code!=attack.SpentCard && h.Code!="07032" && !(reserveBook&&h.Code=="60233")).Sum(h=>Icons(h.Code,attack.Skill));
                    int margin=attack.Value+Math.Min(spare,Math.Max(0,difficulty+2-attack.Value))-difficulty;
                    if(margin<0)continue;
                    int p=Pass(margin),q=Pass(next.Value-difficulty);
                    routes.Add(new(first,attack.Title+"再"+next.Title,
                        $"先{attack.Title}，命中后可考虑{next.Title}，合计 {total} 伤。预计首抽分别 {p}/{faces.Length}、{q}/{faces.Length}。首击失手余 {actions-attack.Cost} 动，受反击后再决定。",
                        (double)p*q/(faces.Length*faces.Length)-(spareActions==0?0.055:0)));
                }
            }
            foreach(bool talk in new[]{false,true}){
                if(talk&&!canTalk)continue;
                string name=(talk?"谈判后":"")+attack.Title;
                int left=actions-attack.Cost-(talk?1:0);
                int deal=attack.Damage+(hasLita||talk?1:0);
                if(left<0 || deal<life){report.Add($"{name}={deal}伤/余{left}动，不足");continue;}
                var shield=talk?recruit:lita;
                int cushion=soak(shield,"health","Damage"), calm=soak(shield,"sanity","Horror");
                // Payment for a failed Fight includes Retaliate. With no action left,
                // also count every ready engaged enemy's normal attack. A damaged ally
                // that dies in the first hit cannot absorb more in the second.
                int d=hit(priest)+(left==0?damage:0),h=fear(priest)+(left==0?horror:0)+attack.Horror;
                if(left==0 && (cushion<=hit(priest) || calm<=fear(priest))){
                    cushion=Math.Min(cushion,hit(priest));calm=Math.Min(calm,fear(priest));
                }
                bool offsite=left==0 && external;
                string skip=attack.SpentCard;
                int commits=0;
                foreach(var card in hand){
                    if(card.Code==skip){skip="";continue;}
                    if(card.Code=="07032" || talk && ForTalk(card.Code))continue;
                    commits+=Icons(card.Code,attack.Skill);
                }
                int raw=attack.Value+(talk && attack.Skill=="combat"?1:0);
                int boost=Math.Min(secrets-(talk?talkSecrets:0),Need(raw-difficulty));
                int add=raw+2*boost>=difficulty+2?0:Math.Min(commits,Math.Max(0,difficulty+2-raw-2*boost));
                int lead=raw+2*boost+add-difficulty;
                int wins=Pass(lead);
                bool narrow=hp+cushion<=d+1 || san+calm<=h+1;
                string block=offsite?"场外威胁未排除":hp+cushion<=d || san+calm<=h?"承伤不足":
                    lead<0?"加值后仍低于难度":wins==0 || left==0 && wins*5<faces.Length?"末动预计低于两成":"";
                report.Add($"{name}={deal}伤/{raw}+{add}+{2*boost}对{difficulty}，预计首抽{wins}/{faces.Length}，失手{d}/{h}，余{left}动 {block}");
                if(block!="")continue;
                double score=(double)wins/faces.Length*(talk?(double)talkPass/faces.Length:1);
                if(left==0)score-=0.055;
                if(narrow)score-=0.04;
                int selected=talk?parley:first;
                string why=talk?$"谈判按 {intellect}+{talkIcons} 图标+{2*talkSecrets} 加值对 {talkDiff}，预计首抽 {talkPass}/{faces.Length} 可过。失败留 {actions-1} 动撤，成功再看{attack.Title}。":"";
                why+=$"{attack.Title}可打 {deal} 伤，按 {raw}+{add} 图标+{2*boost} 加值对 {difficulty}，预计首抽 {wins}/{faces.Length} 可过。";
                why+=left>0?$"失手预计 {d} 伤 {h} 恐惧，仍余 {left} 动。":$"末动失手按反击及敌阶段共 {d} 伤 {h} 恐惧，不能本轮撤。";
                if(narrow)why+=lead<2?"预计失手余量小，石板等额外代价可能致败。":"按当前估算单抽石板仍可通过，重抽或额外代价仍有风险。";
                routes.Add(new(selected,name,why,score));
            }
        }
        string details=$"袋{faces.Length}，首抽不含重抽。承伤仅计黛西及丽塔，余{soak(lita,"health","Damage")}/{soak(lita,"sanity","Horror")}。"+
            string.Join("；",report);
        if(routes.Count!=0){
            var best=routes.OrderByDescending(r=>r.Score).First();
            return Select(best.Choice,best.Reason,details);
        }
        // Do not suppress an established line needing two independent attacks when
        // a single-test approximation has no answer.
        int availableHits=Math.Max(0,actions-surcharge)+(extraBook && attacks.Any(a=>a.Index==tome)?1:0);
        if(availableHits>=2 && attacks.Count>0 && attacks.Max(a=>a.Damage+(hasLita?1:0))*availableHits>=life &&
           life>attacks.Max(a=>a.Damage+(hasLita?1:0)) && hp>hit(priest) && san>fear(priest))return null;
        string danger=actions<=cost?$"末动失手按反击和敌阶段至少 {hit(priest)+damage} 伤 {fear(priest)+horror} 恐惧，无法本轮撤。":
            $"攻后要承受反击 {hit(priest)} 伤 {fear(priest)} 恐惧。";
        return Select(exit,$"祭司余 {life} 血，当前 {actions} 动。{danger}未找到能承受失手且把握足够的收尾，现在撤退免借机攻击。",details);
    }
}
