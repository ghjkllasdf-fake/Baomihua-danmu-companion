using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace Popcorn;

internal static class PlayerLaunchWatcher
{
    private const string MutexName=@"Local\BaomihuaDanmuCompanion.PlayerLaunch";
    private static readonly TimeSpan PollInterval=TimeSpan.FromSeconds(1);

    internal static string WatchArguments(ApplicationPaths paths)=>UsesExplicitSelection(paths)
        ? $"--watch-player --profile {paths.Profile}"+(paths.CustomDataRoot ? $" --data-root \"{paths.DataRoot}\"" : "")
        : "--watch-player";

    private static string ApplicationArguments(ApplicationPaths paths)=>UsesExplicitSelection(paths)
        ? $"--profile {paths.Profile}"+(paths.CustomDataRoot ? $" --data-root \"{paths.DataRoot}\"" : "")
        : "";

    private static bool UsesExplicitSelection(ApplicationPaths paths)=>paths.Profile!="app" || paths.CustomDataRoot;

    internal static bool StartDetached(ApplicationPaths paths)
    {
        try
        {
            if(!File.Exists(paths.MainExecutable))return false;
            using var process=Process.Start(new ProcessStartInfo(paths.MainExecutable,WatchArguments(paths))
            {
                WorkingDirectory=paths.Root,UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden
            });
            return process!=null;
        }
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    internal static int Run(ApplicationPaths paths)
    {
        using var mutex=new Mutex(false,MutexName);
        bool acquired=false;
        try
        {
            try{acquired=mutex.WaitOne(0);}
            catch(AbandonedMutexException){acquired=true;}
            if(!acquired)return 0;

            var registration=new StartupRegistration(paths.Root,playerLaunch:true,playerLaunchArguments:WatchArguments(paths));
            if(!registration.Enabled || !registration.ShortcutExists)return 0;
            var gate=new PlayerLaunchGate();
            while(registration.ShortcutExists)
            {
                bool playerOpen=NativeWindows.FindPlayer()!=null;
                if(gate.Observe(playerOpen,ApplicationInstance.IsRunning(paths)))
                {
                    using var process=Process.Start(new ProcessStartInfo(paths.MainExecutable,ApplicationArguments(paths))
                    {
                        WorkingDirectory=paths.Root,UseShellExecute=false
                    });
                    if(process==null)return 1;
                }
                Thread.Sleep(PollInterval);
            }
            return 0;
        }
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return 1;
        }
        finally
        {
            if(acquired)mutex.ReleaseMutex();
        }
    }
}

internal sealed class PlayerLaunchGate
{
    private bool initialized, armed;
    public bool Observe(bool playerOpen,bool companionRunning)
    {
        if(!initialized)
        {
            initialized=true;
            armed=!playerOpen;
            return playerOpen && !companionRunning;
        }
        if(!playerOpen){armed=true;return false;}
        if(!armed)return false;
        armed=false;
        return !companionRunning;
    }
}
