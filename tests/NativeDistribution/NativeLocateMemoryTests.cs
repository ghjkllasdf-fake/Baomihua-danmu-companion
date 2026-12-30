using System;
using System.Diagnostics;
using System.Reflection;

namespace Popcorn;

internal static class NativeLocateMemoryTests
{
    // Optional real-player regression: run in a fresh process against a playing player.
    internal static void Run(int playerId)
    {
        const int iterations=30;
        const long maximumGrowth=128L*1024*1024;
        var locate=typeof(NativePlayerRateSource).GetMethod("Locate",BindingFlags.Static|BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Playback locator unavailable.");
        using var self=Process.GetCurrentProcess();
        GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();self.Refresh();
        long start=self.PrivateMemorySize64,workingSetStart=self.WorkingSet64;int handlesStart=self.HandleCount,readable=0;
        for(int i=0;i<iterations;i++)
        {
            object[] args={playerId,false};
            using var binding=(PlayerRateBinding)locate.Invoke(null,args);
            if(binding==null)throw new InvalidOperationException("The real player is not available for a stable native binding.");
            if(binding.TryReadPlayback(out var playback) && playback!=null)readable++;
        }
        GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();self.Refresh();
        long end=self.PrivateMemorySize64,workingSet=self.WorkingSet64;int handles=self.HandleCount;
        Console.WriteLine($"Native locator memory: iterations={iterations}, readable={readable}, privateBefore={start}, privateAfter={end}, workingSetBefore={workingSetStart}, workingSetAfter={workingSet}, handlesBefore={handlesStart}, handlesAfter={handles}, growth={end-start}.");
        if(readable==0)throw new InvalidOperationException("The located binding could not read playback after discovery.");
        if(end-start>maximumGrowth)throw new InvalidOperationException("Repeated native discovery retained excessive private memory.");
        Console.WriteLine("PASS: repeated native discovery releases diagnostic resources and leaves playback readable.");
    }
}
