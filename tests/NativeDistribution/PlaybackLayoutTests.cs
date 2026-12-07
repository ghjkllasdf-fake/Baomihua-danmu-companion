using System;
using System.Collections.Generic;
using System.Linq;

namespace Popcorn;

internal static class PlaybackLayoutTests
{
    private sealed class Source : IPlaybackLayoutSource
    {
        private readonly Dictionary<string,LayoutType> types;
        internal Source(params LayoutType[] items)=>types=items.ToDictionary(item=>item.Name);
        public LayoutType Type(string name)=>types.TryGetValue(name,out var value) ? value : null;
    }
    private static LayoutType Type(string name,(string Name,string Type)[] fields,(string Name,string Return,string Field)[] properties)=>
        new(name,fields.Select(item=>new LayoutField(item.Name,item.Type,false)).ToArray(),
            properties.Select(item=>new LayoutProperty(item.Name,item.Return,item.Field)).ToArray());
    private static readonly (string,string,string)[] PlayerProperties124=
    {
        ("Position","System.TimeSpan","BRQ"),
        ("NaturalDuration","System.TimeSpan","BRq"),
        ("PlaybackState","Windows.Media.Playback.MediaPlaybackState","BRp")
    };
    private static readonly (string,string,string)[] PlayerProperties126=
    {
        ("Position","System.TimeSpan","Bxr"),
        ("NaturalDuration","System.TimeSpan","BxS"),
        ("PlaybackState","Windows.Media.Playback.MediaPlaybackState","BxR")
    };
    private static LayoutType Player((string,string,string)[] properties,string nativeField,string nativeType,params (string,string)[] extra)=>
        Type("Filmly.Playback.MediaPlayerKitPlayer",
            new[] { (nativeField,nativeType) }.Concat(extra).ToArray(),properties);
    private static LayoutType Native(string handle,params (string,string)[] extra)=>
        Type("a.ai",new[] { (handle,"System.IntPtr") }.Concat(extra).ToArray(),Array.Empty<(string,string,string)>());
    private static LayoutType Service(string player)=>
        Type("Filmly.Services.MediaPlayerKitService",new[] { (player,"Filmly.Playback.MediaPlayerKitPlayer") }.ToArray(),
            new[] { ("MediaPlayer","Filmly.Playback.MediaPlayerKitPlayer",player) });
    private static LayoutType ServiceWith(params string[] players)=>
        Type("Filmly.Services.MediaPlayerKitService",players.Select(player=>(player,"Filmly.Playback.MediaPlayerKitPlayer")).ToArray(),
            new[] { ("MediaPlayer","Filmly.Playback.MediaPlayerKitPlayer",players[0]) });
    private static LayoutType App(string host)=>
        Type("Filmly.App",new[] { (host,"Microsoft.Extensions.Hosting.IHost") }.ToArray(),
            new[] { ("Host","Microsoft.Extensions.Hosting.IHost",host) });

    internal static void Run()
    {
        int checks=0;
        void Check(bool value,string message){checks++;if(!value)throw new Exception(message);}
        var profile124=NativePlayerRateSource.ResolveProfile(new Source(
            Player(PlayerProperties124,"BRH","a.ai"),Native("tI"),Service("si"),App("cR")));
        Check(profile124 is {AppHost:"cR",ServicePlayer:"si",NativePlayer:"BRH",NativeType:"a.ai",NativeHandle:"tI",Position:"BRQ",Duration:"BRq",State:"BRp",Disposed:""},
            "The 1.2.4 shape must resolve without its file hash.");
        var profile126=NativePlayerRateSource.ResolveProfile(new Source(
            Player(PlayerProperties126,"Bxi","a.ai"),Native("Vq"),Service("UR"),App("cT")));
        Check(profile126 is {AppHost:"cT",ServicePlayer:"UR",NativePlayer:"Bxi",NativeType:"a.ai",NativeHandle:"Vq",Position:"Bxr",Duration:"BxS",State:"BxR",Disposed:""},
            "The 1.2.6 shape must resolve with the same rules.");
        var profile122=NativePlayerRateSource.ResolveProfile(new Source(
            Player(new[]{("Position","System.TimeSpan","BoU"),("NaturalDuration","System.TimeSpan","Bou"),
                ("PlaybackState","Windows.Media.Playback.MediaPlaybackState","Bot"),("IsDisposed","System.Boolean","BoW")},"Bol","a.aI"),
            Type("a.aI",new[]{("TN","System.IntPtr")}.ToArray(),Array.Empty<(string,string,string)>()),
            Service("SU"),App("cR")));
        Check(profile122 is {NativePlayer:"Bol",NativeType:"a.aI",NativeHandle:"TN",Position:"BoU",Duration:"Bou",State:"Bot",Disposed:"BoW"},
            "The older 1.2.2 shape must keep the same structural path and use its disposed field if present.");

        Check(NativePlayerRateSource.ResolveProfile(new Source(
            Player(PlayerProperties126,"Bxi","a.ai",("Bxj","a.aJ")),
            Type("a.aJ",new[]{("x","System.IntPtr")}.ToArray(),Array.Empty<(string,string,string)>()),
            Native("Vq"),Service("UR"),App("cT")))==null,
            "Two native-player-shaped fields must report unsupported instead of guessing.");
        Check(NativePlayerRateSource.ResolveProfile(new Source(
            Player(PlayerProperties126,"Bxi","a.ai"),
            Type("a.ai",new[]{("Vq","System.IntPtr"),("Vr","System.IntPtr")}.ToArray(),Array.Empty<(string,string,string)>()),
            Service("UR"),App("cT")))==null,
            "An ambiguous native handle must report unsupported.");
        Check(NativePlayerRateSource.ResolveProfile(new Source(
            Player(new[]{("Position","System.TimeSpan",""),("NaturalDuration","System.TimeSpan","BxS"),
                ("PlaybackState","Windows.Media.Playback.MediaPlaybackState","BxR")},"Bxi","a.ai"),
            Native("Vq"),Service("UR"),App("cT")))==null,
            "A non-direct Position getter must report unsupported.");
        Check(NativePlayerRateSource.ResolveProfile(new Source(
            Player(PlayerProperties126,"Bxi","a.ai"),Native("Vq"),
            ServiceWith("UR","UR2"),App("cT")))==null,
            "Multiple service player fields must report unsupported.");
        Check(NativePlayerRateSource.ResolveProfile(new Source(
            Player(PlayerProperties126,"Bxi","a.ai"),Native("Vq"),Service("UR"),
            Type("Filmly.App",new[]{("x","Microsoft.Extensions.DependencyInjection.IServiceProvider")}.ToArray(),
                Array.Empty<(string,string,string)>())))==null,
            "An app without a Host shape must report unsupported.");

        Console.WriteLine($"PASS: {checks} metadata layout checks for 1.2.2/1.2.4/1.2.6 shapes and ambiguity rejection.");
    }
}
