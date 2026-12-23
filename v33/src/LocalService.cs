using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Text.Json;
using Godot;

namespace LocalCompanion;

public static partial class Companion
{
    private static readonly object startupLock=new();
    private static Task<bool> starting;
    private static string serviceScript;

    private static string KitDirectory()
    {
        var manifest=Path.Combine(Path.GetDirectoryName(typeof(Companion).Assembly.Location),"LocalCompanion.paths.json");
        string kit=File.Exists(manifest)
            ? JsonSerializer.Deserialize<string>(File.ReadAllText(manifest))
            : Directory.GetParent(Path.GetDirectoryName(OS.GetExecutablePath())).FullName;
        serviceScript=Path.Combine(Directory.GetParent(kit).FullName,"队友聊天","Start-CompanionChat.ps1");
        return kit;
    }
    private static Task<bool> EnsureLocal()
    {
        lock(startupLock)
        {
            if(starting==null || starting.IsCompleted) starting=CheckOrStartLocal();
            return starting;
        }
    }
    private static async Task<bool> CheckOrStartLocal()
    {
        try
        {
            using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(2));
            using var health=await http.GetAsync("http://127.0.0.1:18743/health",deadline.Token).ConfigureAwait(false);
            if(health.IsSuccessStatusCode) return true;
        }
        catch(HttpRequestException) { }
        catch(OperationCanceledException) { }
        try
        {
            if(!File.Exists(serviceScript)) return false;
            var info=new ProcessStartInfo {
                FileName=Path.Combine(System.Environment.SystemDirectory,"WindowsPowerShell","v1.0","powershell.exe"),
                UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden
            };
            foreach(var argument in new[]{"-NoProfile","-ExecutionPolicy","Bypass","-File",serviceScript,"-WaitForReady","-OwnerGamePid",System.Environment.ProcessId.ToString()})
                info.ArgumentList.Add(argument);
            using var process=Process.Start(info);
            await process.WaitForExitAsync().ConfigureAwait(false);
            return process.ExitCode==0;
        }
        catch { return false; }
    }
}
