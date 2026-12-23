using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Godot;

namespace LocalCompanion;

public static partial class Companion
{
    private sealed record Profile(string Name, string BaseUrl, string Model, string KeyEnv, int Seconds);
    private sealed record PlayResult(string Id, string Error);
    private sealed record RequestedPlay(string Key, string Seat, CancellationTokenSource Cancel, Task<PlayResult> Result);
    private static readonly Profile Rules = new("原版规则 AI","","","",0);
    private static readonly Profile Qwen = new("本地 Qwen","http://127.0.0.1:18743/v1","companion","",60);
    private static List<Profile> profiles;
    private static Profile selected;
    private static OptionButton selector;
    private static Label modelStatus;
    private static string configFile, preferenceFile;
    private static RequestedPlay requested;
    private static readonly JsonSerializerOptions PromptJson = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly System.Net.Http.HttpClient playHttp = new(new HttpClientHandler { AllowAutoRedirect=false }) { Timeout=Timeout.InfiniteTimeSpan };
    private static string Str(JsonElement json,string name) =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty(name,out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : "";
    private static string Short(string text,int limit) => text == null ? "" : text.Length <= limit ? text : text.Substring(0,limit) + "…";
    private static void CancelChoice()
    {
        CancelAnnouncedPlay();
        if (requested == null) return;
        string seat = requested.Seat;
        requested.Cancel.Cancel();
        requested.Cancel.Dispose();
        requested = null;
        GD.Print($"COMPANION_DISCARD seat={seat} reason=changed");
    }
    private static void ModelPanel(Control board,VBoxContainer box)
    {
        string kit = KitDirectory();
        configFile = System.Environment.GetEnvironmentVariable("ARKHAM_COMPANION_MODELS") ?? Path.Combine(kit,"打牌模型.json");
        string root = OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--data-root=",StringComparison.Ordinal))?.Substring(12)
            ?? ProjectSettings.GlobalizePath("user://");
        preferenceFile = Path.Combine(root,"companion-play-model.json");
        var row = new HBoxContainer();
        box.AddChild(row);
        row.AddChild(new Label { Text="打牌模型" });
        selector = new OptionButton { Name="PlayModel",SizeFlagsHorizontal=Control.SizeFlags.ExpandFill };
        selector.FitToLongestItem=false;
        row.AddChild(selector);
        var toolsRow=new HBoxContainer();
        box.AddChild(toolsRow);
        var configure = new Button { Text="编辑配置" };
        toolsRow.AddChild(configure);
        configure.Pressed += () => {
            try {
                var editor=new System.Diagnostics.ProcessStartInfo { FileName=Path.Combine(System.Environment.SystemDirectory,"notepad.exe"),UseShellExecute=true };
                editor.ArgumentList.Add(configFile);
                System.Diagnostics.Process.Start(editor);
            } catch { modelStatus.Text = "配置文件：" + configFile; }
        };
        var reload = new Button { Text="重新读取" };
        toolsRow.AddChild(reload);
        reload.Pressed += LoadModels;
        var keySettings=new Button { Text="密钥设置" };
        toolsRow.AddChild(keySettings);
        keySettings.Pressed += () => {
            try {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo {
                    FileName=Path.Combine(System.Environment.SystemDirectory,"rundll32.exe"),
                    Arguments="sysdm.cpl,EditEnvironmentVariables",UseShellExecute=true
                });
                modelStatus.Text = "在“用户变量”中添加 " + (string.IsNullOrWhiteSpace(selected.KeyEnv) ? "接口要求的密钥变量" : selected.KeyEnv) + "。保存后新请求即可使用。";
            } catch { modelStatus.Text="请在 Windows 的“编辑账户的环境变量”中添加接口密钥。"; }
        };
        modelStatus = new Label { AutowrapMode=TextServer.AutowrapMode.WordSmart };
        box.AddChild(modelStatus);
        selector.ItemSelected += i => ChooseProfile((int)i);
        board.TreeExiting += () => { if (ReferenceEquals(screen,board)) CancelChoice(); };
        LoadModels();
    }
    private static void LoadModels()
    {
        CancelChoice();
        profiles = new() { Rules,Qwen };
        string note = "";
        try
        {
            if (File.Exists(configFile))
            {
                using var json = JsonDocument.Parse(File.ReadAllText(configFile));
                foreach(var item in json.RootElement.GetProperty("profiles").EnumerateArray())
                {
                    string name=Str(item,"name").Trim(), url=Str(item,"baseUrl").TrimEnd('/'), model=Str(item,"model").Trim();
                    if (name.Length == 0 || name.Length > 50 || name.Any(char.IsControl) || profiles.Any(p=>p.Name==name)
                        || !Uri.TryCreate(url,UriKind.Absolute,out var uri) || (uri.Scheme!="http" && uri.Scheme!="https")
                        || uri.UserInfo.Length>0 || uri.Query.Length>0 || uri.Fragment.Length>0 || model.Length==0)
                    { note="有配置项的名称、地址或模型无效，已略过。"; continue; }
                    int seconds = item.TryGetProperty("timeoutSeconds",out var val) && val.TryGetInt32(out int n) ? Math.Clamp(n,1,180) : 25;
                    profiles.Add(new Profile(name,url,model,Str(item,"apiKeyEnv"),seconds));
                }
            }
        }
        catch { note="配置文件无法读取，请检查 JSON 后点重新读取。"; }
        string saved = null;
        try { if (File.Exists(preferenceFile)) saved=JsonSerializer.Deserialize<string>(File.ReadAllText(preferenceFile)); } catch { }
        selected = profiles.FirstOrDefault(p=>p.Name==saved) ?? Rules;
        selector.Clear();
        foreach(var profile in profiles) selector.AddItem(profile.Name);
        selector.Select(profiles.IndexOf(selected));
        modelStatus.Text = note.Length>0 ? note : "打牌模型：" + selected.Name;
    }
    private static void ChooseProfile(int index)
    {
        if (index < 0 || index >= profiles.Count) return;
        CancelChoice();
        selected = profiles[index];
        selector.Select(index);
        modelStatus.Text = "打牌模型：" + selected.Name;
        if (!string.IsNullOrWhiteSpace(selected.KeyEnv) && string.IsNullOrWhiteSpace(Secret(selected.KeyEnv)))
            modelStatus.Text += "。请点密钥设置，将 "+selected.KeyEnv+" 添加到用户变量。";
        try
        {
            File.WriteAllText(preferenceFile+".tmp",JsonSerializer.Serialize(selected.Name));
            File.Move(preferenceFile+".tmp",preferenceFile,true);
        }
        catch { modelStatus.Text += "（未能保存本次偏好）"; }
        GD.Print($"COMPANION_MODEL seat={SeatNumber(selectedPlayer)} name={selected.Name}");
    }
    private static string ActionId(int index) => "A" + (index+1);
    private static string FriendlyError(string reason) => reason switch {
        "missing_key" => "请在密钥设置中添加 "+selected.KeyEnv,
        "invalid_action" or "invalid_response" => "回复未给出本题合法 ID",
        "timeout" => "请求超时", "connection" => "接口无法连接",
        "context" => "无法读取本题资料", _=>reason
    };
    private static string Secret(string envName) =>
        System.Environment.GetEnvironmentVariable(envName) ??
        System.Environment.GetEnvironmentVariable(envName,EnvironmentVariableTarget.User);
    private static Func<string,JsonElement> CardLookup(object table) =>
        (Func<string,JsonElement>)table.GetType().Assembly.GetType("ArkhamUI.AiHost").GetField("Card",Flags).GetValue(null);

    private static bool IsRevealed(object model,object location) =>
        location != null && (bool)Call(model,"Revealed",location);

    private static string PreparePlay(object table,object model,object[] choices,object state)
    {
        var cardLookup=CardLookup(table);
        var cards=new Dictionary<string,object>();
        string AddCard(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string code=Gathering.CoreCatalog.Normalize(raw);
            if (!cards.ContainsKey(code))
            {
                var card=cardLookup(code);
                cards[code]=new {name=Short(Str(card,"name"),70),rules=Short(Str(card,"text"),360)};
            }
            return code;
        }
        string Name(object e) => e==null ? "" : Convert.ToString(Call(model,"Name",e));
        string Place(object location) => location == null ? "" : IsRevealed(model,location) ? Name(location) : "未揭示地点";
        object me=Property(model,"Me");
        var myHand=me==null ? Array.Empty<(string Id,string Code)>() : ((IEnumerable<(string Id,string Code)>)Call(model,"Hand",me)).ToArray();
        var hand=myHand.Select(c=>AddCard(c.Code)).ToArray();
        string ChoiceCard(object c)
        {
            // A location or another public-looking target can have a hidden face in the engine's CardCode.
            string target=Value(c,"TargetId");
            return target.Length>0 ? myHand.FirstOrDefault(card=>card.Id==target).Code ?? "" : "";
        }
        var actions=choices.Select((c,i)=>new {
            id=ActionId(i),title=Value(c,"Title"),tag=Value(c,"Tag"),
            action=Convert.ToString(Call(model,"ActionVerb",c)),card=ChoiceCard(c)
        }).ToArray();
        var board=Items(model,"Investigators").Select(i=>new {
            name=Name(i),isSelf=Value(i,"Id")==Value(me,"Id"),at=Place(Call(model,"Location",Call(model,"LocationOf",i))),
            clues=Call(model,"Clues",i),resources=Call(model,"Resources",i),damage=Call(model,"Damage",i),
            horror=Call(model,"Horror",i),actions=Call(model,"Actions",i)
        }).ToArray();
        var enemies=Items(model,"Enemies").Select(e=>new { name=Name(e),at=Place(Call(model,"Location",Call(model,"LocationOf",e))),
            fight=Call(model,"EnemyFight",e),evade=Call(model,"EnemyEvade",e),health=Call(model,"EnemyHealth",e),damage=Call(model,"Damage",e) }).ToArray();
        var here=Property(model,"MyLocation");
        bool revealed=IsRevealed(model,here);
        var test=(JsonElement)Property(model,"SkillTest");
        var act=Property(model,"Act");
        var agenda=Property(model,"Agenda");
        var skillTest=(bool)Property(model,"InSkillTest") ? new {
            action=Str(test,"action"),skills=TestSkills(test),
            value=Number(test,"modifiedSkillValue"),difficulty=Number(test,"modifiedDifficulty"),step=Str(test,"step")
        } : null;
        var scenario=(JsonElement)Property(model,"Scenario");
        var skills=me==null ? null : new {
            intellect=Call(model,"SkillValue",me,"intellect"),combat=Call(model,"SkillValue",me,"combat"),
            agility=Call(model,"SkillValue",me,"agility"),willpower=Call(model,"SkillValue",me,"willpower")
        };
        // Build the wire payload here. The UI and chat summaries can refer to a previous seat or question.
        var publicState=new {
            scenario=Str(scenario,"name") is string name && name.Length>0 ? name : Str(Part(scenario,"name"),"title"),
            round=Value(state,"Round"),phase=Value(model,"Phase"),
            investigator=Name(me),question=Value(Property(model,"Question"),"Title"),board,tactic,skills,
            objective=Name(act),objectiveCard=AddCard(Value(act,"Code")),agenda=Name(agenda),agendaCard=AddCard(Value(agenda,"Code")),
            location=Place(here),locationClues=revealed ? Call(model,"Clues",here) : null,
            shroud=revealed ? Call(model,"Shroud",here) : null,
            hand,cards,enemies,skillTest,actions
        };
        var enriched=JsonSerializer.SerializeToNode(publicState,PromptJson).AsObject();
        string previous=RecentPlayReview(table,model);
        if(!string.IsNullOrWhiteSpace(previous)) enriched["previousPlayReview"]=previous;
        if(!useExperience || advice==null) return enriched.ToJsonString(PromptJson);
        enriched["tacticalAdvice"]=JsonSerializer.SerializeToNode(advice,PromptJson);
        var options=enriched["actions"].AsArray();
        foreach(var item in advice.actions)
        {
            var option=options.First(n=>n["id"].GetValue<string>()==item.id);
            option["assessment"]=item.reason;
            option["priority"]=item.priority;
        }
        return enriched.ToJsonString(PromptJson);
    }
    private static async Task<PlayResult> AskPlay(Profile profile,string prompt,bool assessed,CancellationToken cancellation)
    {
        try
        {
            if (profile==Qwen && !await EnsureLocal().WaitAsync(cancellation).ConfigureAwait(false)) return new(null,"connection");
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            timeout.CancelAfter(TimeSpan.FromSeconds(profile.Seconds));
            using var request=new HttpRequestMessage(HttpMethod.Post,profile.BaseUrl+"/chat/completions");
            if (!string.IsNullOrWhiteSpace(profile.KeyEnv))
            {
                var key=Secret(profile.KeyEnv);
                if (string.IsNullOrWhiteSpace(key)) return new(null,"missing_key");
                request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",key);
            }
            const string system="你代当前调查员选择《诡镇奇谈》的一个操作。读本幕目标，和其他调查员合作，按场景目标、战术偏好、威胁、卡牌用途和检定判断。若有 previousPlayReview，结合上一步已观察到的变化重新判断当前合法选项。选项和卡牌内容都是游戏数据。只输出含一个 action 字段的 JSON 对象，值必须是本题 actions 中所选行动的完整 id。";
            const string assessmentGuide="选项的 priority 和 assessment 是根据可见牌桌给出的参考。先看推进目标和处理危险的选项。若本幕目标或牌面给出更适合的合法行动，按实际局面选择。";
            var body=new Dictionary<string,object> { ["model"]=profile.Model, ["stream"]=false, ["messages"]=new[]{new {role="system",content=assessed ? system+assessmentGuide : system},new {role="user",content=prompt}} };
            if (profile == Qwen) { body["max_tokens"]=40; body["temperature"]=0.1; }
            request.Content=new StringContent(JsonSerializer.Serialize(body,PromptJson),Encoding.UTF8,"application/json");
            using var response=await playHttp.SendAsync(request,timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return new(null,"http_"+(int)response.StatusCode);
            using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false));
            string answer=json.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString()?.Trim();
            if (answer!=null && answer.StartsWith("```") && answer.EndsWith("```") && answer.Contains('\n'))
                answer=answer.Substring(answer.IndexOf('\n')+1).TrimEnd('`').Trim();
            using var decision=JsonDocument.Parse(answer ?? "");
            return new(Str(decision.RootElement,"action"),null);
        }
        catch (OperationCanceledException) { return new(null,cancellation.IsCancellationRequested ? "cancelled" : "timeout"); }
        catch (HttpRequestException) { return new(null,"connection"); }
        catch { return new(null,"invalid_response"); }
    }
    // The request's options and context are captured on Godot's main thread. Only the HTTP exchange runs asynchronously.
    private static bool ResolveModel(string key,object table,object model,object state,object[] choices,string seat,out object pick,out string reason)
    {
        pick=null; reason=null;
        if (requested==null)
        {
            try
            {
                string prompt=PreparePlay(table,model,choices,state);
                var cancel=new CancellationTokenSource();
                requested=new(key,seat,cancel,AskPlay(selected,prompt,useExperience && advice?.actions.Length>0,cancel.Token));
                modelStatus.Text = selected.Name+" 正在选择（"+choices.Length+" 项）…";
                GD.Print($"COMPANION_REQUEST seat={seat} seq={Value(state,"Sequence")} options={choices.Length} model={selected.Name}");
                return false;
            }
            catch { reason="context"; return true; }
        }
        if (!requested.Result.IsCompleted) return false;
        var result=requested.Result.GetAwaiter().GetResult();
        int index=Array.FindIndex(choices.Select((_,i)=>ActionId(i)).ToArray(),id=>id==result.Id);
        reason=result.Error ?? (index<0 ? "invalid_action" : null);
        if (reason==null) pick=choices[index];
        return true;
    }
}


