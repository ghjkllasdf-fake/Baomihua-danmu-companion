using System;
using System.Diagnostics;
using System.Threading;

namespace Popcorn;

internal static class MediaSessionIsolationTests
{
    internal static void Run()
    {
        int checks=0;
        void Check(bool value,string message){checks++;if(!value)throw new Exception(message);}
        using var release=new ManualResetEventSlim();
        int calls=0;
        using var reader=new MediaSessionReader(CancellationToken.None,null,()=>{
            Interlocked.Increment(ref calls);
            release.Wait(2000);
            throw new InvalidOperationException("fixture");
        },50,300);
        var watch=Stopwatch.StartNew();
        Check(reader.Read("fixture")==null && watch.ElapsedMilliseconds<250,
            "A blocked SMTC manager initialization must not block the sampler.");
        Check(reader.Read("fixture")==null,"A pending SMTC initialization must remain an optional missing signal.");
        Check(SpinWait.SpinUntil(()=>Volatile.Read(ref calls)==1,1500),"The background manager initialization must actually start.");
        Check(calls==1,"A pending initialization must not spawn a second manager request.");
        release.Set();
        Check(SpinWait.SpinUntil(()=>{
            reader.Read("fixture");
            return Volatile.Read(ref calls)>=2;
        },2500),"A failed SMTC initialization must retry in the background after its cooldown.");
        Check(reader.Read("fixture")==null,"A repeated SMTC failure must stay a fallback, never an exception.");
        Console.WriteLine($"PASS: {checks} SMTC isolation checks for non-blocking initialization and background retry.");
    }
}
