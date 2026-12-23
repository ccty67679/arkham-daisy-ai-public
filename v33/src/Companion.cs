using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;

namespace LocalCompanion;

public static partial class Companion
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static object screen;
    private static Type online;
    private static double elapsed;
    private static string submitted, lastAction, lastReason, currentContext, visibleBoard, tactic = "自主行动", lastError;
    private static Task pending;
    private static string trace;
    private static PanelContainer panel;
    private static bool controlling => activeSeat != null && automatic.Contains(activeSeat.Player);
    private static Button controlSwitch;
    private static Label situation;
    private static RichTextLabel transcript;
    private static LineEdit input;
    private static Button sendButton;
    private static readonly List<object> history = new();
    private static readonly System.Net.Http.HttpClient http = new() { Timeout = TimeSpan.FromSeconds(100) };
    private static Task<(bool Ok,string Text)> reply;

    private static object Field(object owner, string name) => owner.GetType().GetField(name, Flags).GetValue(owner);
    private static object Property(object owner, string name) => owner?.GetType().GetProperty(name, Flags)?.GetValue(owner);
    private static string Value(object owner, string name) => Property(owner, name)?.ToString() ?? "";
    private static object Call(object owner, string name, params object[] args) =>
        owner.GetType().GetMethods(Flags).First(m => m.Name == name && !m.IsStatic && m.GetParameters().Length == args.Length).Invoke(owner, args);
    private static object[] Items(object owner, string name) => ((IEnumerable)Property(owner, name))?.Cast<object>().ToArray() ?? Array.Empty<object>();

    public static void Tick(object table, double delta)
    {
        elapsed += delta;
        if (elapsed < PlayPollInterval) return;
        elapsed = 0;
        try
        {
            if (!PrepareSeats(table,out var state,out var model)) return;
            if (reply?.IsCompleted == true)
            {
                var response = reply.GetAwaiter().GetResult();
                reply = null;
                sendButton.Text = "发送";
                sendButton.Disabled = false;
                Say("队友", response.Text);
                if (response.Ok) history.Add(new { role = "assistant", content = response.Text });
                else if (history.Count > 0) history.RemoveAt(history.Count-1);
                GD.Print(response.Ok ? "COMPANION_CHAT reply" : "COMPANION_CHAT unavailable");
            }
            var view = activeSeat;
            bool over = (bool)Property(model,"IsOver");
            string tag = Value(model,"QuestionTag");
            bool busy = (bool)Field(table,"busy");
            bool nativeAuto = (bool)Field(table,"autoplaying");
            if (!busy && pending?.IsCompleted == true)
            {
                var done = pending;
                pending = null;
                done.GetAwaiter().GetResult();
                ReviewPlayedChoice(table,state,model);
            }
            if (!busy && pending == null) ObserveTestResolution(table,state,model);
            UpdatePlayNotice();
            if (view == null) { CancelChoice(); return; }
            var question = Property(model,"Question");
            var choices = LegalChoices(model);
            bool allowed = OwnQuestion(table,state,model);
            currentContext = $"第 {state.Round} 轮 · {SeatName(activeSeatNumber)} · 战术：{tactic}。";
            if (over) currentContext += " 本局已结束。";
            else if (allowed) currentContext += " 当前问题：" + Value(question,"Title");
            else currentContext += " 等待可操作的问题。";
            situation.Text = currentContext;
            chatBasis = state;
            string PublicStatus(object i) => $"{CallName(model,i)}：线索{Call(model,"Clues",i)}、资源{Call(model,"Resources",i)}、伤害{Call(model,"Damage",i)}、恐惧{Call(model,"Horror",i)}、剩余行动{Call(model,"Actions",i)}";
            visibleBoard = " 各席公开状态：" + string.Join("；",state.Seats.Select((seat,index)=>(seat,index)).Select(item=>
            { var investigator=Call(table,"SeatInvestigator",item.index); return SeatName(SeatNumber(item.seat.Player))+" "+(investigator==null ? "等待调查员入场" : PublicStatus(investigator)); })) + "。当前调查员：" + CallName(model,Property(model,"Me")) +
                "。位置：" + CallName(model,Property(model,"MyLocation")) +
                "。场上敌人：" + string.Join("、",Items(model,"Enemies").Select(e=>CallName(model,e))) +
                "。当前可选操作：" + string.Join("、",allowed ? choices.Take(12).Select(c=>Value(c,"Title")) : Array.Empty<string>());
            if (lastAction != null) visibleBoard += "。上一项操作：" + lastAction + "。理由：" + lastReason;
            if (System.Environment.GetEnvironmentVariable("ARKHAM_COMPANION_TRACE") == "1")
            {
                string status = $"seq={Value(state,"Sequence")} tag={tag} seat={activeSeatNumber} actionable={allowed} hasQuestion={view.HasQuestion} choices={choices.Length} busy={Field(table,"busy")} pending={pending?.Status} playing={Field(table,"autoplaying")} submitted={submitted?.Split('|')[1]}";
                if (trace != status) { GD.Print("COMPANION_TRACE " + status); trace = status; }
            }
            string key = string.Join("|",Value(state,"Id"),Value(state,"Sequence"),Value(state,"Revision"),Value(state,"Player"),tag,
                string.Join(",",choices.Select(c=>Value(c,"Index")+":"+Value(c,"Group")+":"+Value(c,"Title")+":"+Value(c,"Raw"))));
            if ((requested != null && requested.Key != key) ||
                (announcedPlay != null && (announcedPlay.Key != key || !ReferenceEquals(announcedPlay.State,state))) ||
                !allowed || !controlling || over || nativeAuto) CancelChoice();
            if (automatic.Count == 0 || busy || nativeAuto || pending != null || WaitingForPlayReview) return;

            if (!networkTable && !over && !view.HasQuestion && choices.Length == 0 && submitted != key)
            {
                var nextHuman = state.Seats.FirstOrDefault(s=>s.HasQuestion && !automatic.Contains(s.Player));
                var next = nextHuman ?? state.Seats.FirstOrDefault(s=>s.HasQuestion && automatic.Contains(s.Player));
                if (next != null && (controlling || nextHuman == null))
                {
                    submitted = key;
                    Call(table,"ViewSeat",next.Player);
                }
                return;
            }
            if (!controlling || !allowed || submitted == key) return;
            if (ResumeAnnouncedPlay(table,state,model,choices)) return;
            if (tag == "ChooseAmounts" || tag == "ChoosePaymentAmounts")
            {
                var values = SuggestedAmounts(table,state,tag,out string description);
                SchedulePlay(table,state,model,choices,new PlannedPlay(key,state,tag,-1,values,
                    "分配 " + description,"按当前题目的数量与上限分配","amounts",null,false));
                return;
            }
            if (choices.Length == 0) return;
            ReadTactics(key,table,model,state,choices);
            object pick = null;
            string reason = null;
            string source = choices.Length == 1 ? "single" : selected == Rules ? "rules" : "model";
            bool matched = false;
            if (source == "model")
            {
                if (!ResolveModel(key,table,model,state,choices,activeSeatNumber.ToString(),out pick,out reason)) return;
                if (pick == null) source = "fallback";
            }
            if (source == "single") pick = choices[0];
            string verb = tactic == "调查优先" ? "Investigate" : tactic == "战斗优先" ? "Fight" : "";
            bool Preferred(object c) => tag == "PlayerWindowChooseOne" && verb.Length != 0 &&
                (string.Equals(Convert.ToString(Call(model,"ActionVerb",c)),verb,StringComparison.OrdinalIgnoreCase)
                || verb == "Fight" && (Value(c,"Tag") == "FightLabel" || Value(c,"Tag") == "FightLabelWithSkill"));
            string visibleReason = null;
            string choiceReason = null;
            if (pick == null && networkTable) pick = ChooseVisiblePlay(table,model,choices,out visibleReason) ?? choices[0];
            if (pick == null)
            {
                try
                {
                    var decision = Call(Field(table,"brain"),"Decide",model);
                    pick = choices.FirstOrDefault(Preferred) ?? Property(decision,"Choice");
                    if (pick == null || !choices.Contains(pick)) pick = Call(table,"Pick",model);
                    choiceReason = pick != null && Preferred(pick) ? "执行战术指令“"+tactic+"”" : Value(decision,"Why");
                    if(useExperience && pick!=null)
                    {
                        var previous=pick;
                        pick=ApplyTactics(choices,pick,Property(decision,"Choice"),Preferred,out string basis);
                        if(basis!=null) {
                            choiceReason=basis;
                            GD.Print($"COMPANION_REVISED seq={Value(state,"Sequence")} original={Value(previous,"Title")} choice={Value(pick,"Title")} basis={basis}");
                        }
                    }
                }
                catch { choiceReason="规则评分暂不可用，采用首个合法选项"; }
                if (pick == null || !choices.Contains(pick)) pick = choices[0];
            }
            else choiceReason = source=="single" ? "只有一项合法选择" : visibleReason ?? selected.Name+"从当前合法操作中选择";
            if (!controlling || !OwnQuestion(table,state,model)) { CancelChoice(); return; }
            if(useExperience && !networkTable && source=="rules" && tactic=="自主行动" && pick!=null) {
                try {
                    var ranked=ValueChoice13(model,choices,pick,Value(state,"Sequence"),out string learned);
                    if(learned!=null && ranked!=null && choices.Contains(ranked)){
                        pick=ranked;
                        choiceReason=learned;
                    }
                } catch(Exception err) {
                    GD.Print("COMPANION_VALUE_ERROR "+err.GetBaseException().GetType().Name);
                }
            }
            if(useExperience && !networkTable && source=="rules" && tactic=="自主行动" && pick!=null) {
                try {
                    var early=EarlyValue14(model,choices,pick,Value(state,"Sequence"),out string update);
                    if(update!=null && early!=null && choices.Contains(early)){
                        pick=early;
                        choiceReason=update;
                    }
                } catch(Exception err) {
                    GD.Print("COMPANION_EARLY_ERROR "+err.GetBaseException().GetType().Name);
                }
            }
            if(useExperience && !networkTable && source=="rules" && tactic=="自主行动" && pick!=null) {
                try {
                    var early=TomeValue15(model,choices,pick,Value(state,"Sequence"),Value(state,"Round"),out string update);
                    if(update!=null && early!=null && choices.Contains(early)){
                        pick=early;
                        choiceReason=update;
                    }
                } catch(Exception err) {
                    GD.Print("COMPANION_TOME_ERROR "+err.GetBaseException().GetType().Name);
                }
            }
            object routePrior17=pick;
            if(useExperience && !networkTable && source=="rules" && tactic=="自主行动" && pick!=null) {
                try {
                    var early=RecoveryValue16(model,choices,pick,Value(state,"Sequence"),Value(state,"Round"),out string update);
                    if(update!=null && early!=null && choices.Contains(early)){
                        pick=early;
                        choiceReason=update;
                    }
                } catch(Exception err) {
                    GD.Print("COMPANION_RECOVERY_ERROR "+err.GetBaseException().GetType().Name);
                }
            }
            if(useExperience && !networkTable && source=="rules" && tactic=="自主行动" && pick!=null) {
                try {
                    var early=RouteValue17(model,choices,pick,routePrior17,Value(state,"Sequence"),Value(state,"Round"),out string update);
                    if(update!=null && early!=null && choices.Contains(early)){
                        pick=early;
                        choiceReason=update;
                    }
                } catch(Exception err) {
                    GD.Print("COMPANION_ROUTE_ERROR "+err.GetBaseException().GetType().Name);
                }
            }
            if(useExperience && !networkTable && source=="rules" && tactic=="自主行动" && pick!=null) {
                try {
                    var early=PaceValue18(model,choices,pick,Value(state,"Sequence"),Value(state,"Round"),out string update);
                    if(update!=null && early!=null && choices.Contains(early)){
                        pick=early;
                        choiceReason=update;
                    }
                } catch(Exception err) {
                    GD.Print("COMPANION_PACE_ERROR "+err.GetBaseException().GetType().Name);
                }
            }
            if(useExperience && !networkTable && source=="rules" && tactic=="自主行动" && pick!=null) {
                try {
                    var early=ClueValue19(model,choices,pick,Value(state,"Sequence"),Value(state,"Round"),out string update);
                    if(update!=null && early!=null && choices.Contains(early)){
                        pick=early;
                        choiceReason=update;
                    }
                } catch(Exception err) {
                    GD.Print("COMPANION_CLUE_ERROR "+err.GetBaseException().GetType().Name);
                }
            }
            if(useExperience && !networkTable && source=="rules" && tactic=="自主行动" && pick!=null) {
                try {
                    var early=RoomValue20(model,choices,pick,Value(state,"Sequence"),Value(state,"Round"),out string update);
                    if(update!=null && early!=null && choices.Contains(early)){
                        pick=early;
                        choiceReason=update;
                    }
                } catch(Exception err) {
                    GD.Print("COMPANION_ROOM_ERROR "+err.GetBaseException().GetType().Name);
                }
            }
            if(useExperience && !networkTable && source=="rules" && tactic=="自主行动" && choices.Length>1 && pick!=null) {
                try {
                    var early=ArkhamNet(model,choices,pick,Value(state,"Sequence"),Value(state,"Round"),out string update);
                    if(update!=null && early!=null && choices.Contains(early)){
                        pick=early;
                        choiceReason=update;
                    }
                } catch(Exception err) {
                    GD.Print("COMPANION_NET_ERROR "+err.GetBaseException().GetType().Name);
                }
            }
            matched = Preferred(pick);
            if (requested != null)
            {
                requested.Cancel.Dispose();
                requested=null;
            }
            SchedulePlay(table,state,model,choices,new PlannedPlay(key,state,tag,Array.IndexOf(choices,pick),null,
                Value(pick,"Title"),choiceReason,source,reason,matched));
        }
        catch (Exception e)
        {
            SuspendSeat("席位状态不可用，已暂停托管。");
            string detail = e.GetBaseException().Message;
            if (lastError != detail) GD.PrintErr("COMPANION_ERROR " + e.GetBaseException());
            lastError = detail;
        }
    }

    public static IEnumerable<(string,Action)> MenuEntries(IEnumerable<(string,Action)> original,object table)
    {
        var entries = original.ToList();
        if (entries.Count == 0 || !ReferenceEquals(table,screen) || panel == null || !GodotObject.IsInstanceValid(panel)) return entries;
        if (panel.Visible) panel.Hide();
        Action resume = entries[0].Item2;
        entries.Insert(1,("AI 托管",() => {
            resume();
            panel.Show();
            GD.Print("COMPANION_PANEL open");
        }));
        return entries;
    }

    private static void ToggleControl()
    {
        if (!PrepareSeats(screen,out _,out _) || !seatOptions.Any(s=>s.Player == selectedPlayer)) return;
        bool enabled = automatic.Add(selectedPlayer);
        if (!enabled)
        {
            automatic.Remove(selectedPlayer);
            ForgetSeatReview(selectedPlayer);
        }
        CancelChoice();
        UpdateSeatControl();
        int number = SeatNumber(selectedPlayer);
        modelStatus.Text = enabled ? SeatName(number)+"已交给 "+selected.Name : SeatName(number)+"已交还玩家。";
        Say("托管",modelStatus.Text);
        GD.Print($"COMPANION_CONTROL seat={number} enabled={enabled}");
    }

    private static void BuildPanel(Control board)
    {
        var layer=new CanvasLayer {Name="CompanionCanvas",Layer=120};
        board.AddChild(layer);
        var bounds=new Control {Name="ViewportBounds",MouseFilter=Control.MouseFilterEnum.Ignore};
        layer.AddChild(bounds);
        bounds.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        panel = new PanelContainer { Name="CompanionChat",Visible=false, MouseFilter=Control.MouseFilterEnum.Stop };
        bounds.AddChild(panel);
        var ui=board.GetType().Assembly.GetType("ArkhamUI.Ui");
        var style=(StyleBox)ui.GetMethod("PanelBox",Flags).Invoke(null,new object[]{12,.98f});
        panel.AddThemeStyleboxOverride("panel",style);
        void PositionPanel()
        {
            var size=bounds.Size;
            float width=Math.Min(Math.Clamp(size.X*.43f,550,780),Math.Max(280,size.X-32));
            panel.AnchorLeft=1; panel.AnchorRight=1; panel.AnchorTop=0; panel.AnchorBottom=0;
            panel.OffsetLeft=-width-16; panel.OffsetRight=-16;
            panel.OffsetTop=68; panel.OffsetBottom=Math.Min(size.Y-14,625);
        }
        PositionPanel(); bounds.Resized += PositionPanel;
        BuildPlayNotice(board,bounds,style);
        var box = new VBoxContainer {Theme=board.Theme};
        panel.AddChild(box);
        var head=new HBoxContainer(); box.AddChild(head);
        var title=new Label {Text="AI 托管", SizeFlagsHorizontal=Control.SizeFlags.ExpandFill};
        title.AddThemeFontSizeOverride("font_size",22); head.AddChild(title);
        controlSwitch = new Button {Text="开启二席托管",Name="SeatControl"};
        head.AddChild(controlSwitch); controlSwitch.Pressed += () => { if (ReferenceEquals(screen,board)) ToggleControl(); };
        var close=new Button {Text="收起聊天",Name="HideCompanion"};
        head.AddChild(close); close.Pressed+=()=>{ panel.Hide(); GD.Print("COMPANION_PANEL close"); };
        situation = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        box.AddChild(situation);
        BuildSeatControls(box);
        ModelPanel(board,box);
        BuildPlaySpeed(box);
        var row = new HBoxContainer(); box.AddChild(row);
        foreach (var command in new[] {"调查优先","战斗优先","自主行动"})
        {
            var button = new Button { Text = command };
            row.AddChild(button);
            button.Pressed += () => SetTactic(command);
        }
        StrategyControl(row);
        transcript = new RichTextLabel { ScrollFollowing = true, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        transcript.AddThemeColorOverride("default_color",new Color(.96f,.92f,.83f));
        box.AddChild(transcript);
        Say("队友","当前由你手动操作。点“出牌建议”可以先看可选行动和理由。");
        var entry = new HBoxContainer(); box.AddChild(entry);
        input = new LineEdit { PlaceholderText = "和队友说点什么……", MaxLength = 600, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        input.AddThemeColorOverride("font_color",new Color(.99f,.95f,.88f));
        entry.AddChild(input);
        sendButton = new Button { Text = "发送" }; entry.AddChild(sendButton);
        sendButton.Pressed += Send; input.TextSubmitted += _ => Send();
        void MatchTableType(Node node)
        {
            if (node is RichTextLabel rich) rich.AddThemeFontSizeOverride("normal_font_size",21);
            else if (node is Control text && (text is Label || text is Button || text is LineEdit))
                text.AddThemeFontSizeOverride("font_size",ReferenceEquals(text,title) ? 25 : 21);
            foreach (var child in node.GetChildren()) MatchTableType(child);
        }
        MatchTableType(box);
        if (System.Environment.GetCommandLineArgs().Any(s=>s.StartsWith("--script=",StringComparison.Ordinal)))
        {
            var actions = (Dictionary<string,Func<string,Task>>)board.GetType().Assembly.GetType("ArkhamUI.QaScript").GetField("Actions",Flags).GetValue(null);
            actions["companion-qa-seat"] = value => { if (int.TryParse(value,out int n)) SelectSeat(n); return Task.CompletedTask; };
            actions["companion-qa-advice"] = _ => { Preview(); return Task.CompletedTask; };
            actions["companion-qa-model"] = name => { int i=profiles.FindIndex(p=>p.Name==name); if(i>=0) ChooseProfile(i); return Task.CompletedTask; };
            actions["companion-qa-speed"] = name => { if (Enum.TryParse<PlaySpeed>(name,true,out var speed) && Enum.IsDefined(speed)) ChoosePlaySpeed(speed); return Task.CompletedTask; };
            actions["companion-qa-wait-notice"] = async text => {
                ulong end = PlayClock + 60000;
                while (PlayClock < end && (!playNotice.Visible || !playNoticeBody.Text.Contains(text,StringComparison.Ordinal)))
                    await board.ToSignal(board.GetTree(),SceneTree.SignalName.ProcessFrame);
                if (!playNotice.Visible || !playNoticeBody.Text.Contains(text,StringComparison.Ordinal))
                    throw new TimeoutException("No AI play notice matched "+text);
            };
            actions["companion-qa-text"] = text => { if(panel.Visible) input.Text = text; return Task.CompletedTask; };
        }
    }
    private static void Say(string who, string value) => transcript.AddText(who + "：" + value + "\n");
    private static void SetTactic(string command)
    {
        if (tactic != command) CancelChoice();
        tactic = command;
        Say("队友",command == "自主行动" ? "收到，我会根据局面判断。" : selected == Rules ? "收到，有合法的对应行动时，我会按“"+command+"”行动。" : "收到，"+selected.Name+" 会在选牌时考虑“"+command+"”这个偏好。");
        GD.Print("COMPANION_TACTIC " + command);
        if (panel.Visible) input.GrabFocus();
    }
    private static void Send()
    {
        if (!PrepareSeats(screen,out var chatState,out _) || activeSeat == null || chatState.Player != activeSeat.Player || !ReferenceEquals(chatBasis,chatState) || currentContext == null) { Say("队友","请先切换到所选席位，再询问当前局势。"); return; }
        string msg = input.Text.Trim();
        if (msg.Length == 0) return;
        if (reply != null) { Say("队友","等我回完上一句就好。"); return; }
        input.Clear(); Say("你", msg);
        if (new[] {"调查优先","战斗优先","自主行动"}.Contains(msg)) { SetTactic(msg); return; }
        var messages = new List<object> { new {role="system",content="你是诡镇奇谈的牌桌队友，用自然简短的简体中文聊天。依据可见局势回答，未知信息不要编造。聊天本身不会改变战术，战术由玩家点按钮决定。当前局势：" + currentContext + visibleBoard} };
        history.Add(new { role="user", content=msg });
        if (history.Count > 8) history.RemoveRange(0,2);
        messages.AddRange(history);
        sendButton.Text = "回复中…";
        sendButton.Disabled = true;
        reply = Chat(messages);
    }
    private static async Task<(bool,string)> Chat(List<object> messages)
    {
        try
        {
            if (!await EnsureLocal().ConfigureAwait(false)) return (false,"本机聊天服务未启动，请稍后再试。");
            var body = JsonSerializer.Serialize(new { model = "companion", messages, stream = false, max_tokens = 220 });
            using var content = new StringContent(body, Encoding.UTF8, "application/json");
            using var response = await http.PostAsync("http://127.0.0.1:18743/v1/chat/completions",content).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
            return (true,json.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString().Trim());
        }
        catch (Exception) { return (false,"本机聊天服务还没有回应。稍后再发一次即可，战术按钮可以继续使用。"); }
    }
}
