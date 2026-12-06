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
    }
}
