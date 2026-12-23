using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Godot;
using Gathering;

namespace LocalCompanion;

public static partial class Companion
{
    private static readonly HashSet<Guid> automatic = new();
    private static ClientSeat[] roster = Array.Empty<ClientSeat>(), seatOptions = Array.Empty<ClientSeat>();
    private static ClientSeat activeSeat;
    private static Guid selectedPlayer, contextPlayer;
    private static string sessionKey;
    private static int ownerVersion, sessionOwnerVersion;
    private static bool networkTable;
    private static OptionButton seatSelector;
    private static Button adviceButton;
    private static TableState chatBasis;
    private static int activeSeatNumber => activeSeat == null ? 0 : SeatNumber(activeSeat.Player);
    private static int SeatNumber(Guid player) => Array.FindIndex(roster,s=>s.Player == player)+1;
    private static string SeatName(int n) => n switch { 1=>"一席", 2=>"二席", 3=>"三席", 4=>"四席", _=>n+"席" };
    private static string CallName(object model,object entity) => entity == null ? "" : Convert.ToString(Call(model,"Name",entity));
    private static object[] LegalChoices(object model) => Items(Property(model,"Question"),"Choices").Where(c=>Property(c,"Enabled") is true).ToArray();
    private static object OnlineValue(string key) => online.GetProperty(key,Flags).GetValue(null);
    private static TableState ownershipBasis;
    private static void OwnersChanged()
    {
        // Lockstep also announces unchanged maps. Only invalidate an actual permission change.
        var basis = ownershipBasis;
        if (basis == null) return;
        try
        {
            if (basis.Seats.Where(s=>Owns(basis,s.Player)).Select(s=>s.Player).OrderBy(p=>p)
                .SequenceEqual(seatOptions.Select(s=>s.Player).OrderBy(p=>p))) return;
        }
        catch { /* An incomplete map invalidates pending decisions. */ }
        Interlocked.Increment(ref ownerVersion);
    }

    private static bool Owns(TableState state,Guid player)
    {
        if (player == Guid.Empty) return false;
        if (!(bool)OnlineValue("Active")) return !networkTable;
        if ((bool)OnlineValue("HostLost") || !Equals(OnlineValue("GameId"),state.Id) ||
            !(bool)online.GetMethod("ControlsAssignedSeat",Flags).Invoke(null,new object[]{player})) return false;
        string owner = (string)online.GetMethod("Owner",Flags).Invoke(null,new object[]{player});
        if (owner == null || owner == "*" || owner == "ai") return false;
        if ((bool)OnlineValue("IsHost")) return owner == "";
        var id = (string)online.GetField("localId",Flags).GetValue(null);
        return (bool)OnlineValue("IsGuest") && !string.IsNullOrWhiteSpace(id) && id == owner;
    }

    private static bool OwnQuestion(object table, TableState state, object model)
    {
        if (activeSeat?.Player != state.Player || !activeSeat.HasQuestion ||
            !ReferenceEquals(table,screen) || !ReferenceEquals(Field(table,"state"),state) ||
            !ReferenceEquals(Field(table,"model"),model) || !ReferenceEquals(Property(model,"State"),state) ||
            (bool)Property(model,"IsOver") || (bool)Field(table,"replaying") || (bool)Property(table,"InTutorial") ||
            sessionOwnerVersion != Volatile.Read(ref ownerVersion) || (bool)OnlineValue("Active") != networkTable || !Owns(state,state.Player)) return false;
        return !networkTable || (bool)table.GetType().GetMethod("CanAnswerOnlineView",Flags).Invoke(null,new[]{model});
    }

    private static void ForgetContext()
    {
        lastAction = lastReason = currentContext = visibleBoard = null;
        chatBasis = null;
        reply = null;
        history.Clear();
        if (panel == null || !GodotObject.IsInstanceValid(panel)) return;
        transcript?.Clear();
        if (sendButton != null) { sendButton.Text = "发送"; sendButton.Disabled = false; }
    }

    private static void SuspendSeat(string message)
    {
        CancelChoice();
        ClearPlayPacing();
        automatic.Clear();
        activeSeat = null;
        selectedPlayer = Guid.Empty;
        seatOptions = Array.Empty<ClientSeat>();
        sessionKey = submitted = null;
        ownershipBasis = null;
        tactic = "自主行动";
        ForgetContext();
        if (panel != null && GodotObject.IsInstanceValid(panel))
        {
            UpdateSeatControl();
            situation.Text = message;
        }
    }

    private static bool PrepareSeats(object table,out TableState state,out object model)
    {
        state = null; model = null;
        if (table is not Control board || !GodotObject.IsInstanceValid(board) || !board.IsInsideTree()) return false;
        if (!ReferenceEquals(screen,table))
        {
            screen = table;
            panel = null;
            SuspendSeat("");
            pending = null;
            networkTable = false;
            lastError = trace = null;
            online = table.GetType().Assembly.GetType("ArkhamUI.OnlineGame",true);
            var changed = online.GetEvent("OwnersChanged",Flags);
            Action callback = OwnersChanged;
            changed.GetAddMethod(true).Invoke(null,new object[]{callback});
            board.TreeExiting += () => {
                changed.GetRemoveMethod(true).Invoke(null,new object[]{callback});
                if (!ReferenceEquals(screen,board)) return;
                SuspendSeat("");
                screen = null; panel = null;
            };
        }
        bool connected = (bool)OnlineValue("Active");
        networkTable |= connected; // A disconnected network screen never becomes a hotseat table.
        state = Field(table,"state") as TableState;
        model = Field(table,"model");
        if (state?.Seats == null || state.Id == Guid.Empty || model == null ||
            (bool)Field(table,"replaying") || (bool)Property(table,"InTutorial") ||
            (networkTable && (!connected || !Equals(OnlineValue("GameId"),state.Id))))
        { SuspendSeat("当前牌桌不可操作。"); return false; }
        if (!ReferenceEquals(Property(model,"State"),state)) { CancelChoice(); return false; }
        var snapshot = state;
        ownershipBasis = networkTable ? state : null;
        roster = state.Seats.OrderBy(s=>s.Number).ToArray();
        if (roster.Length == 0 || roster.Any(s=>s.Player == Guid.Empty) ||
            roster.Select(s=>s.Player).Distinct().Count()!=roster.Length || roster.Select(s=>s.Number).Distinct().Count()!=roster.Length)
        { SuspendSeat("等待牌桌确认席位。"); return false; }
        int version = Volatile.Read(ref ownerVersion);
        seatOptions = roster.Where(s=>Owns(snapshot,s.Player)).ToArray();
        string scenario = Property(model,"Scenario") is System.Text.Json.JsonElement info ? Str(info,"id") : "";
        string identity = state.Id + "|" + scenario + "|" + (networkTable ? ((bool)OnlineValue("IsHost") ? "host" : "guest:" + online.GetField("localId",Flags).GetValue(null)) : "local") + "|" + string.Join(",",roster.Select(s=>s.Player))
            + "|" + string.Join(",",seatOptions.Select(s=>s.Player));
        if (sessionKey != identity || version != sessionOwnerVersion)
        {
            CancelChoice();
            ClearPlayPacing();
            automatic.Clear();
            ForgetContext();
            lastError = submitted = null;
            tactic = "自主行动";
            sessionKey = identity;
            sessionOwnerVersion = version;
            selectedPlayer = networkTable ? (seatOptions.FirstOrDefault(s=>s.Player == snapshot.Player) ?? seatOptions.FirstOrDefault())?.Player ?? Guid.Empty
                : roster[Math.Min(1,roster.Length-1)].Player;
            if (panel != null) UpdateSeatControl();
        }
        activeSeat = seatOptions.FirstOrDefault(s=>s.Player==snapshot.Player);
        if (contextPlayer != state.Player)
        {
            CancelChoice();
            if (networkTable) ForgetContext();
            contextPlayer = state.Player;
        }
        if (panel == null)
        {
            table.GetType().Assembly.GetType("ArkhamUI.AiHostGodot").GetMethod("Install",Flags).Invoke(null,null);
            BuildPanel(board);
            UpdateSeatControl();
            GD.Print("COMPANION_READY");
        }
        if (activeSeat == null)
        {
            situation.Text = seatOptions.Length == 0 ? "当前没有已确认归你控制的席位。" : "当前显示其他玩家的席位，等待你自己的视角。";
            currentContext = visibleBoard = null;
            chatBasis = null;
        }
        return true;
    }

    private static void BuildSeatControls(VBoxContainer box)
    {
        var row = new HBoxContainer();
        box.AddChild(row);
        row.AddChild(new Label{Text="托管席位"});
        seatSelector = new OptionButton{Name="CompanionSeat",SizeFlagsHorizontal=Control.SizeFlags.ExpandFill};
        row.AddChild(seatSelector);
        seatSelector.ItemSelected += index => SelectSeat(seatSelector.GetItemId((int)index));
        adviceButton = new Button{Name="CompanionAdvice",Text="出牌建议"};
        row.AddChild(adviceButton);
        adviceButton.Pressed += Preview;
    }

    private static void UpdateSeatControl()
    {
        seatSelector.Clear();
        foreach (var s in seatOptions)
        {
            int n = SeatNumber(s.Player);
            seatSelector.AddItem(SeatName(n)+(automatic.Contains(s.Player) ? " · 托管" : " · 手动"),n);
            if (s.Player == selectedPlayer) seatSelector.Select(seatSelector.ItemCount-1);
        }
        seatSelector.Disabled = seatOptions.Length <= 1;
        controlSwitch.Disabled = seatOptions.Length == 0;
        adviceButton.Disabled = seatOptions.Length == 0;
        int number = SeatNumber(selectedPlayer);
        controlSwitch.Text = selectedPlayer == Guid.Empty ? "等待本人席位" : automatic.Contains(selectedPlayer) ? "交还"+SeatName(number) : "开启"+SeatName(number)+"托管";
    }

    private static void SelectSeat(int n)
    {
        if (!PrepareSeats(screen,out _,out _)) return;
        var seat = seatOptions.FirstOrDefault(s=>SeatNumber(s.Player)==n);
        if (seat == null) return;
        selectedPlayer = seat.Player;
        UpdateSeatControl();
    }

    private static Dictionary<string,int> SuggestedAmounts(object table,TableState state,string tag,out string description)
    {
        var raw = ClientQuestions.Unwrap(state.Question);
        var rows = ClientQuestions.AmountRows(raw);
        var values = (Dictionary<string,int>)table.GetType().GetMethod("SuggestAmounts",Flags).Invoke(null,new object[]{raw,rows,tag=="ChoosePaymentAmounts"});
        var model=Field(table,"model");
        if(tag=="ChoosePaymentAmounts" && rows.Count==1 && SoloPriestPayment(model)){
            var row=rows[0];
            var me=Property(model,"Me");
            var here=Call(model,"LocationOf",me);
            var targets=PublicItems(model,"EngagedWith",me).Concat(Items(model,"Enemies")
                .Where(e=>Equals(Call(model,"LocationOf",e),here))).ToArray();
            // This native UI helper identifies the card named by the payment dialog.
            string source=Convert.ToString(Call(table,"AmountPaymentSourceCode",model,raw,row.Id)).TrimStart('c');
            if(System.Environment.GetEnvironmentVariable("ARKHAM_COMPANION_TRACE")=="1")
                GD.Print($"COMPANION_PUBLIC_PAYMENT row={row.Id} source={source} targets={string.Join(",",targets.Select(e=>Value(e,"Code")))}");
            if(targets.Any(e=>Value(e,"Code").TrimStart('c')=="01116") && (source is "05118" or "60217")){
                int targetHP=targets.Where(e=>Value(e,"Code").TrimStart('c')=="01116")
                    .Max(e=>Convert.ToInt32(Call(model,"EnemyHealth",e))-Convert.ToInt32(Call(model,"Damage",e)));
                int baseDamage=PublicItems(model,"AssetsOf",me).Any(a=>Value(a,"Code").TrimStart('c')=="01117") ? 2 : 1;
                int want=source=="05118" ? 1 : Math.Clamp(targetHP-baseDamage,1,2);
                values[row.Id]=Math.Clamp(want,row.Minimum,row.Maximum);
            }
        }
        description = string.Join("、",rows.Where(r=>values.ContainsKey(r.Id)).Select(r=>(string.IsNullOrWhiteSpace(r.Label) ? r.Id : r.Label)+" "+values[r.Id]));
        return values;
    }

    private static bool SoloPriestPayment(object model)=>useExperience && roster.Length==1 &&
        Value(Property(model,"Me"),"Code").TrimStart('c')=="01002" &&
        Value(Property(model,"Act"),"Code").TrimStart('c')=="01110";

    private static void Preview()
    {
        if (!PrepareSeats(screen,out var state,out var model)) return;
        string answer = "当前视角没有可建议的本人操作。";
        if (!(bool)Field(screen,"busy") && !(bool)Field(screen,"autoplaying") && OwnQuestion(screen,state,model))
        {
            string tag = Value(model,"QuestionTag");
            if (tag=="ChooseAmounts" || tag=="ChoosePaymentAmounts")
            {
                SuggestedAmounts(screen,state,tag,out string amounts);
                answer = "建议分配 "+amounts+"。这组数值依据本题各项的数量和上限生成。";
            }
            else
            {
                var choices = LegalChoices(model);
                if (choices.Length > 0) answer = RecommendPlay(screen,model,choices);
            }
        }
        Say("出牌建议",answer);
        GD.Print($"COMPANION_ADVICE seat={activeSeatNumber} seq={state.Sequence} choice={answer}");
    }
}
