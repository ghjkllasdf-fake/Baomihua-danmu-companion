using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Popcorn;

internal static class BmhSeriesSearchTests
{
    internal static async Task Run()
    {
        var identity=SeriesIdentity.Parse("示例剧 第2集 重逢之夜");
        var calls=new System.Collections.Generic.List<string>();
        const string candidate="""{"title":"示例剧","year":"2022","media_type":3,"source":0,"tmdb_id":"12345"}""";
        const string other="""{"title":"示例剧","year":"2000","media_type":3,"source":1,"media_id":"local-series"}""";
        const string catalog="""{"seasons":[{"index":1,"episodes":[{"index":2,"name":"初次见面"}]},{"index":2,"episodes":[{"index":2,"name":"重逢之夜"}]}]}""";
        string items=candidate, episodes=catalog;
        bool paged=false, ready=true;
        Task<JsonObject> Command(string[] args,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            calls.Add(string.Join(' ',args));
            string json=args[0] switch
            {
                "doctor"=>ready ? """{"status":"ready"}""" : """{"status":"not_running"}""",
                "search"=>"{\"items\":["+items+"],\"has_more\":"+(paged ? "true" : "false")+"}",
                _=>episodes
            };
            return Task.FromResult((JsonObject)JsonNode.Parse(json));
        }

        var resolved=await BmhSeriesSearch.ResolveAsync(identity,Command,CancellationToken.None);
        DistributionTests.Check(resolved?.Season==2 && calls.SequenceEqual(new[]{"doctor","search --types 3 --keyword 示例剧","episodes --tmdb-id 12345"}),"A unique episode name must resolve the media-library season.");
        calls.Clear(); items=other;
        resolved=await BmhSeriesSearch.ResolveAsync(identity,Command,CancellationToken.None);
        DistributionTests.Check(resolved?.Season==2 && calls.Last()=="episodes --source 1 --media-id local-series","External libraries must use their series ID and source.");

        calls.Clear(); items=candidate+","+other;
        DistributionTests.Check(await BmhSeriesSearch.ResolveAsync(identity,Command,CancellationToken.None)==null && calls.Count==2,"Same-title series without a known year must remain ambiguous.");
        resolved=await BmhSeriesSearch.ResolveAsync(SeriesIdentity.Parse("示例剧 (2022) 第2集 重逢之夜"),Command,CancellationToken.None);
        DistributionTests.Check(resolved?.Season==2 && calls.Last()=="episodes --tmdb-id 12345","A year observed in playback may disambiguate the library results.");

        items=candidate; episodes=catalog.Replace("初次见面","重逢之夜");
        DistributionTests.Check(await BmhSeriesSearch.ResolveAsync(identity,Command,CancellationToken.None)==null,"An identical caption and episode number in two seasons must remain ambiguous.");
        episodes=catalog; paged=true;
        DistributionTests.Check(await BmhSeriesSearch.ResolveAsync(identity,Command,CancellationToken.None)==null,"A partial search page cannot prove uniqueness.");
        paged=false; ready=false; calls.Clear();
        DistributionTests.Check(await BmhSeriesSearch.ResolveAsync(identity,Command,CancellationToken.None)==null && calls.SequenceEqual(new[]{"doctor"}),"Offline CLI service must leave the standard search available.");
        calls.Clear();
        DistributionTests.Check(await BmhSeriesSearch.ResolveAsync(SeriesIdentity.Parse("示例剧 第2集"),Command,CancellationToken.None)==null && calls.Count==0,"Episode number alone cannot resolve a season.");

        var sources=(JsonObject)JsonNode.Parse("""{"animes":[{"animeId":1,"animeTitle":"示例剧 第一季"},{"animeId":2,"animeTitle":"示例剧 第二季"},{"animeId":3,"animeTitle":"示例剧"}]}""");
        var relevant=BmhSeriesSearch.SeasonSources(sources,identity with {Season=2});
        DistributionTests.Check(relevant?["animes"] is JsonArray {Count:1} list && list[0]?["animeId"]?.GetValue<int>()==2,"Only the confirmed season's dedicated sources should be used for the refined search.");
        DistributionTests.Check(BmhSeriesSearch.SeasonSources(sources,identity with {Season=3})==null,"No dedicated source must trigger the standard search.");
        Console.WriteLine("10 bmh series search checks passed.");
        await AutomaticPriority();
    }

    private static async Task AutomaticPriority()
    {
        const string api="https://fixture.invalid";
        const string title="示例剧";
        var window=new VideoWindow(new IntPtr(1),"示例剧 第2集 重逢之夜",0,0,800,600);
        var calls=new System.Collections.Generic.List<string>();
        var loaded=new System.Collections.Generic.List<AutomaticMatchResult>();
        bool seasonHasComments=true;
        bool duplicate=false;
        var clock=new MatchingDeadlineTests.Clock();
        CancellationToken priorityToken=default;
        bool stallPriority=false;
        var slow=new TaskCompletionSource<SeriesIdentity>(TaskCreationOptions.RunContinuationsAsynchronously);
        var identity=new SeriesIdentity(title,2,2,"重逢之夜");
        Task<JsonObject> Fetch(string _,string action,string value,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            calls.Add(action+":"+value);
            if(stallPriority && action=="search" && value=="示例剧 第2季")
            {
                priorityToken=token;
                var stalled=new TaskCompletionSource<JsonObject>(TaskCreationOptions.RunContinuationsAsynchronously);
                token.Register(()=>stalled.TrySetCanceled(token));
                return stalled.Task;
            }
            string json=(action,value) switch
            {
                ("search","示例剧 第2季")=>"""{"animes":[{"animeId":"s1","animeTitle":"示例剧 第1季"},{"animeId":"s2","animeTitle":"示例剧 第2季"}]}""",
                ("search",_)=>"""{"animes":[{"animeId":"base","animeTitle":"示例剧"}]}""",
                ("episodes","s2") when duplicate=>"""{"bangumi":{"episodes":[{"episodeNumber":2,"episodeId":"season-2"},{"episodeNumber":2,"episodeId":"other-2"}]}}""",
                ("episodes","s2")=>"""{"bangumi":{"episodes":[{"episodeNumber":2,"episodeTitle":"第2集","episodeId":"season-2"}]}}""",
                ("episodes",_)=>"""{"bangumi":{"episodes":[{"episodeNumber":2,"episodeId":"fallback-2"}]}}""",
                ("comments","season-2") when !seasonHasComments=>"""{"comments":[]}""",
                _=>"""{"comments":[{"p":"1,1,25,16777215","m":"样例"}]}"""
            };
            return Task.FromResult((JsonObject)JsonNode.Parse(json));
        }
        Task<SeriesIdentity> Resolve(VideoWindow current,int _,CancellationToken token)
        {
            calls.Add("cli:"+current.Title);
            return current.Title.Contains("延迟") ? slow.Task : Task.FromResult(current.Title.Contains("未知") ? null : identity);
        }
        using var matcher=new AutomaticMatcher(Fetch,loaded.Add,_=>{},_=>{},timeProvider:clock,retryDelay:(_,_)=>Task.CompletedTask) { ResolveSeries=Resolve };
        matcher.Observe(api,title,2,1,window);
        await matcher.Completion;
        DistributionTests.Check(loaded.LastOrDefault()?.EpisodeId=="season-2" && loaded[^1].Title==title &&
            calls.SequenceEqual(new[]{"cli:"+window.Title,"search:示例剧 第2季","episodes:s2","comments:season-2"}),"Automatic search must try the CLI-confirmed season first and preserve the host playback title.");

        calls.Clear(); seasonHasComments=false;
        matcher.Observe(api,title,2,2,window);
        await matcher.Completion;
        DistributionTests.Check(loaded[^1].EpisodeId=="fallback-2" && calls[0].StartsWith("cli:") && calls.IndexOf("comments:season-2")<calls.IndexOf("search:示例剧"),"Empty season comments must fall back, resolving the CLI once per operation.");

        calls.Clear(); seasonHasComments=true; duplicate=true;
        matcher.Observe(api,title,2,3,window with {Title="示例剧 第2集 延迟标题"});
        var old=matcher.Completion;
        matcher.Observe(api,title,2,3,window with {Title="示例剧 第2集 未知标题"});
        await matcher.Completion;
        int results=loaded.Count;
        slow.SetResult(identity);
        await old;
        DistributionTests.Check(loaded.Count==results && loaded[^1].EpisodeId=="fallback-2" && !calls.Contains("search:示例剧 第2季"),"A late catalog result must be ignored even when the visible series title and episode number have not changed.");
        calls.Clear();
        matcher.Observe(api,title,2,4,window);
        await matcher.Completion;
        DistributionTests.Check(loaded[^1].EpisodeId=="fallback-2" && calls.Contains("episodes:s2") && !calls.Contains("comments:season-2") && !calls.Contains("comments:other-2"),"Duplicate episode numbers in a priority source must not choose an arbitrary episode.");
        calls.Clear(); stallPriority=true;
        matcher.Observe(api,title,2,5,window);
        clock.Advance(TimeSpan.FromSeconds(14));
        DistributionTests.Check(priorityToken.CanBeCanceled && !priorityToken.IsCancellationRequested && !matcher.Completion.IsCompleted,"Priority lookup must still be active before its deadline.");
        clock.Advance(TimeSpan.FromSeconds(1));
        await matcher.Completion.WaitAsync(TimeSpan.FromSeconds(2));
        DistributionTests.Check(priorityToken.IsCancellationRequested && loaded[^1].MediaRevision==5 && loaded[^1].EpisodeId=="fallback-2","A slow priority search must leave time for the legacy path.");
        Console.WriteLine("6 automatic bmh series search checks passed.");
    }
}
