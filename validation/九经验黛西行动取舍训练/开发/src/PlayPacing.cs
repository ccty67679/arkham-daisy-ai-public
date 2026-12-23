using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Gathering;
using Godot;

namespace LocalCompanion;

public static partial class Companion
{
    private enum PlaySpeed { Original, Fast, Thinking }

    private sealed record PlannedPlay(string Key,TableState State,string Tag,int Index,
        Dictionary<string,int> Amounts,string Title,string Basis,string Source,string ModelError,bool MatchesTactic);
    private sealed record PlayInProgress(PlannedPlay Plan,string Actor,PublicBoard Before,bool Remember=true);
    private static PlaySpeed playSpeed;
    private static OptionButton speedSelector;
    private static string speedPreferenceFile;
    private static PanelContainer playNotice;
    private static Label playNoticeHeading, playNoticeBody;
    private static PlannedPlay announcedPlay;
    private static PlayInProgress playInProgress;
    private static ulong playAt, reviewUntil;
    private static readonly Dictionary<Guid,string> playReviews = new();
    private static double PlayPollInterval => playSpeed == PlaySpeed.Fast ? .12 : .35;
    private static ulong PlayClock => Time.GetTicksMsec();
    private static bool WaitingForPlayReview => playSpeed == PlaySpeed.Thinking && PlayClock < reviewUntil;
    private static ulong ReadingTime(string text,int minimum) =>
        (ulong)Math.Min(8000,minimum+Math.Max(0,text.Length-42)*85);

    private static void BuildPlaySpeed(VBoxContainer box)
    {
        speedPreferenceFile = Path.Combine(Path.GetDirectoryName(preferenceFile),"companion-play-speed.txt");
        playSpeed = PlaySpeed.Original;
        try
        {
            if (File.Exists(speedPreferenceFile) &&
                Enum.TryParse<PlaySpeed>(File.ReadAllText(speedPreferenceFile).Trim(),true,out var saved) &&
                Enum.IsDefined(saved)) playSpeed = saved;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        var row = new HBoxContainer();
        box.AddChild(row);
        row.AddChild(new Label { Text="出牌速度" });
        speedSelector = new OptionButton {
            Name="CompanionSpeed",SizeFlagsHorizontal=Control.SizeFlags.ExpandFill,
            TooltipText="原速沿用托管节奏，快速缩短动作间隔，思考档会在出手前预告、在桌面更新后复盘。"
        };
        row.AddChild(speedSelector);
        speedSelector.AddItem("原速",(int)PlaySpeed.Original);
        speedSelector.AddItem("快速",(int)PlaySpeed.Fast);
        speedSelector.AddItem("思考档",(int)PlaySpeed.Thinking);
        speedSelector.Select((int)playSpeed);
        speedSelector.ItemSelected += i => ChoosePlaySpeed((PlaySpeed)speedSelector.GetItemId((int)i));
        GD.Print("COMPANION_SPEED mode="+playSpeed);
    }

    private static void ChoosePlaySpeed(PlaySpeed speed)
    {
        if (playSpeed == speed) return;
        CancelChoice();
        ClearPlayPacing();
        playSpeed = speed;
        speedSelector.Select((int)speed);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(speedPreferenceFile));
            File.WriteAllText(speedPreferenceFile,speed.ToString());
        }
        catch (IOException) { Say("出牌速度","本次已切换，保存设置时遇到错误。"); }
        catch (UnauthorizedAccessException) { Say("出牌速度","本次已切换，本机资料目录不可写。"); }
        GD.Print("COMPANION_SPEED mode="+playSpeed);
    }

    private static void BuildPlayNotice(Control board,Control bounds,StyleBox style)
    {
        playNotice = new PanelContainer { Name="CompanionPlayNotice",Visible=false,Theme=board.Theme,
            MouseFilter=Control.MouseFilterEnum.Ignore };
        playNotice.AddThemeStyleboxOverride("panel",style);
        bounds.AddChild(playNotice);
        var lines = new VBoxContainer { MouseFilter=Control.MouseFilterEnum.Ignore };
        playNotice.AddChild(lines);
        playNoticeHeading = new Label { AutowrapMode=TextServer.AutowrapMode.WordSmart,MouseFilter=Control.MouseFilterEnum.Ignore };
        playNoticeHeading.AddThemeFontSizeOverride("font_size",22);
        playNoticeHeading.AddThemeColorOverride("font_color",new Color(.98f,.84f,.56f));
        lines.AddChild(playNoticeHeading);
        playNoticeBody = new Label { AutowrapMode=TextServer.AutowrapMode.WordSmart,MouseFilter=Control.MouseFilterEnum.Ignore };
        playNoticeBody.AddThemeFontSizeOverride("font_size",19);
        lines.AddChild(playNoticeBody);
        void PositionNotice()
        {
            playNotice.OffsetLeft=16;
            playNotice.OffsetRight=Math.Min(505,Math.Max(300,bounds.Size.X*.39f));
            playNotice.OffsetTop=Math.Max(65,bounds.Size.Y*.09f);
            playNotice.OffsetBottom=playNotice.OffsetTop;
        }
        PositionNotice();
        bounds.Resized += PositionNotice;
    }

    private static void ShowPlayNotice(string heading,string body)
    {
        playNoticeHeading.Text = heading;
        playNoticeBody.Text = body;
        playNotice.Show();
        Say(heading,body);
    }

    private static void UpdatePlayNotice()
    {
        if (announcedPlay == null && playInProgress == null && !WaitingForPlayReview)
            HidePlayNotice();
    }

    private static void HidePlayNotice()
    {
        if (playNotice != null && GodotObject.IsInstanceValid(playNotice)) playNotice.Hide();
    }

    private static void CancelAnnouncedPlay()
    {
        if (announcedPlay == null) return;
        GD.Print($"COMPANION_PACE_CANCEL seat={activeSeatNumber} seq={announcedPlay.State.Sequence} choice={announcedPlay.Title}");
        announcedPlay = null;
        HidePlayNotice();
    }

    private static void ClearPlayPacing()
    {
        CancelAnnouncedPlay();
        playInProgress = null;
        testResolution = null;
        reviewUntil = 0;
        playReviews.Clear();
        HidePlayNotice();
    }

    private static string RecentPlayReview(object table,object model)
    {
        if (playSpeed != PlaySpeed.Thinking || Property(model,"State") is not TableState state ||
            !controlling || !OwnQuestion(table,state,model)) return "";
        return playReviews.GetValueOrDefault(state.Player,"");
    }

    private static void ForgetSeatReview(Guid player)
    {
        playReviews.Remove(player);
        if (playInProgress?.Plan.State.Player == player) playInProgress = playInProgress with { Remember=false };
        if (testResolution?.Played.Plan.State.Player == player)
            testResolution = testResolution with { Played=testResolution.Played with { Remember=false } };
    }

    private static void SchedulePlay(object table,TableState state,object model,object[] choices,PlannedPlay plan)
    {
        if (playSpeed != PlaySpeed.Thinking)
        {
            SubmitPlay(table,state,model,choices,plan);
            return;
        }
        var pick = plan.Index < 0 ? null : choices[plan.Index];
        string basis = pick == null ? "按公开的分配要求选择数量，支付与效果仍待结算。"
            : PublicChoiceBasis(table,model,choices,plan.Index);
        announcedPlay = plan with { Title=PublicPlayTitle(table,model,pick,plan.Title),Basis=basis };
        string message = Short(announcedPlay.Title,80)+"\n"+Short(basis,95);
        ShowPlayNotice(PlayActor(model)+" · 准备行动",message);
        ulong now = PlayClock, hold = ReadingTime(message,2300);
        playAt = now + hold;
        GD.Print($"COMPANION_PACE_PLAN seat={activeSeatNumber} seq={state.Sequence} at={now} hold={hold} choice={announcedPlay.Title}");
    }

    private static bool ResumeAnnouncedPlay(object table,TableState state,object model,object[] choices)
    {
        if (announcedPlay == null) return false;
        if (PlayClock < playAt) return true;
        var plan = announcedPlay;
        announcedPlay = null;
        SubmitPlay(table,state,model,choices,plan);
        return true;
    }

    private static void SubmitPlay(object table,TableState state,object model,object[] choices,PlannedPlay plan)
    {
        if (!controlling || !OwnQuestion(table,state,model) || !ReferenceEquals(plan.State,state) || submitted == plan.Key)
        { UpdatePlayNotice(); return; }

        var pick = plan.Index < 0 ? null : choices[plan.Index];
        submitted = plan.Key;
        lastAction = plan.Title;
        lastReason = plan.Basis;
        if (playSpeed == PlaySpeed.Thinking)
        {
            var actor = PlayActor(model);
            playInProgress = new PlayInProgress(plan,actor,CapturePublicBoard(model,state));
            playNoticeHeading.Text = actor+" · 等待牌桌更新";
            playNoticeBody.Text = Short(plan.Title,80)+"\n动作已提交，等游戏处理本步。";
            GD.Print($"COMPANION_PACE_SUBMIT seat={activeSeatNumber} seq={state.Sequence} at={PlayClock}");
        }
        if (pick == null)
        {
            var backend = (IGameBackend)Property(table,"B");
            Func<Task<TableState>> answer = () => controlling && OwnQuestion(table,state,model)
                ? backend.Amounts(state,plan.Amounts) : Task.FromResult((TableState)Field(table,"state"));
            GD.Print($"COMPANION_ACTION seat={activeSeatNumber} seq={state.Sequence} question={plan.Tag} source=amounts model=rules options=0 choice={lastAction}");
            async Task SubmitAndAdvance(){
                await (Task)Call(table,"Do","分配",answer,false,false);
                // The native amount dialog advances the table after it submits.
                await (Task)Call(table,"Advance");
            }
            pending = plan.Tag=="ChoosePaymentAmounts" && SoloPriestPayment(model)
                ? SubmitAndAdvance() : (Task)Call(table,"Do","分配",answer,false,false);
            return;
        }
        string actionSummary = plan.Source switch {
            "model" => selected.Name+" 已选择",
            "fallback" => selected.Name+" 未能选牌，规则 AI 接管（"+FriendlyError(plan.ModelError)+"）",
            "single" => "唯一合法选项",
            _ => "原版规则 AI"
        };
        modelStatus.Text = actionSummary+"："+lastAction;
        if (plan.Source=="model" || plan.Source=="fallback") Say("打牌",modelStatus.Text);
        GD.Print($"COMPANION_ACTION seat={activeSeatNumber} seq={state.Sequence} question={plan.Tag} tactic={tactic} matched={plan.MatchesTactic} source={plan.Source} model={selected.Name} options={choices.Length} id={ActionId(plan.Index)} reason={plan.ModelError ?? "ok"} choice={lastAction}");
        pending = (Task)Call(table,"Choose2Async",pick,false,false);
    }

    private static string PlayActor(object model)
    {
        string who = CallName(model,Property(model,"Me"));
        return SeatName(activeSeatNumber)+(string.IsNullOrEmpty(who) ? "" : " "+who);
    }
}
