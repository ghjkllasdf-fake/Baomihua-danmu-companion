using System;
using System.Linq;
using System.Text.Json.Nodes;

namespace Popcorn;

internal static class EpisodeNumberingTests
{
    private static void Check(bool value,string message){if(!value)throw new Exception(message);}
    private static JsonObject Json(string value)=>(JsonObject)JsonNode.Parse(value);
    private static JsonObject[] Episodes(JsonObject body)=>((JsonArray)((JsonObject)body["bangumi"]!)["episodes"]!).OfType<JsonObject>().ToArray();
    private static string Number(JsonObject episode)=>episode["episodeNumber"]?.ToString()??"";
    internal static void Run()
    {
        // The bundled API numbers provider lists by position, so tencent's pilot
        // becomes "1" and the real first episode becomes "2".
        var tencent=ApiClient.NormalizeResponse("episodes",Json("""
            {"bangumi":{"episodes":[
              {"episodeId":"pilot","episodeNumber":1,"episodeTitle":"【qq】 尚公主 先导片"},
              {"episodeId":"e1","episodeNumber":2,"episodeTitle":"【qq】 尚公主 第1集"},
              {"episodeId":"e2","episodeNumber":3,"episodeTitle":"【qq】 尚公主 第2集 大婚"}]}}
            """));
        var episodes=Episodes(tencent);
        Check(episodes.Length==3,"Every provider entry must survive episode-number normalization.");
        Check(episodes[0]["episodeNumber"]==null && Number(episodes[1])=="1" && Number(episodes[2])=="2",
            "A titled episode must keep its own number instead of the provider position: the pilot cannot claim episode 1.");
        Check(episodes[0]["episodeId"]?.ToString()=="pilot" && episodes[0]["episodeTitle"]?.ToString()=="【qq】 尚公主 先导片",
            "An unnumbered entry must remain selectable by its own id and title.");

        var declared=ApiClient.NormalizeResponse("episodes",Json("""
            {"bangumi":{"episodes":[{"episodeId":"a","episodeNumber":1},{"episodeId":"b","episodeNumber":2}]}}
            """));
        Check(Episodes(declared).Select(Number).SequenceEqual(new[]{"1","2"}),
            "A list without episode titles must keep the provider's declared numbering.");

        var creative=ApiClient.NormalizeResponse("episodes",Json("""
            {"bangumi":{"episodes":[{"episodeId":"a","episodeNumber":1,"episodeTitle":"启程"},{"episodeId":"b","episodeNumber":2,"episodeTitle":"重逢"}]}}
            """));
        Check(Episodes(creative).Select(Number).SequenceEqual(new[]{"1","2"}),
            "Creative titles that never name an episode must keep provider order.");

        var mixed=ApiClient.NormalizeResponse("episodes",Json("""
            {"bangumi":{"episodes":[
              {"episodeId":"e1","episodeNumber":1,"episodeTitle":"第1集 启程"},
              {"episodeId":"e2","episodeNumber":2,"episodeTitle":"大婚"},
              {"episodeId":"e3","episodeNumber":3,"episodeTitle":"第3集 重逢"}]}}
            """));
        Check(Episodes(mixed).Select(Number).SequenceEqual(new[]{"1","2","3"}),
            "Titled episodes which already match their provider positions must keep the declared number of a creative-titled episode.");

        var shiftedMixed=ApiClient.NormalizeResponse("episodes",Json("""
            {"bangumi":{"episodes":[
              {"episodeId":"pilot","episodeNumber":1,"episodeTitle":"先导片"},
              {"episodeId":"e1","episodeNumber":2,"episodeTitle":"第1集"},
              {"episodeId":"e2","episodeNumber":3,"episodeTitle":"大婚"}]}}
            """));
        Check(Episodes(shiftedMixed).Select(Number).SequenceEqual(new[]{"","1",""}),
            "Once extra material has shifted the list, an unnumbered entry cannot be proven to be an episode and must not be guessed.");

        var positions=ApiClient.NormalizeResponse("episodes",Json("""
            {"bangumi":{"episodes":[{"episodeId":"a"},{"episodeId":"b"}]}}
            """));
        Check(Episodes(positions).Select(Number).SequenceEqual(new[]{"1","2"}),
            "Entries without titles or provider numbers must fall back to their list position.");

        var inferred=ApiClient.NormalizeResponse("episodes",Json("""
            {"bangumi":{"episodes":[{"episodeId":"pilot","episodeTitle":"先导片"},{"episodeId":"e1","episodeTitle":"第1集"},{"episodeId":"e2","episodeTitle":"第2集"}]}}
            """));
        Check(Episodes(inferred).Select(Number).SequenceEqual(new[]{"","1","2"}),
            "Missing provider numbers must come from the episode titles, and unnumbered extras must stay unnumbered.");

        var combined=ApiClient.NormalizeResponse("episodes",Json("""
            {"bangumi":{"episodes":[{"episodeId":"s1","episodeNumber":2,"episodeTitle":"S01E02"},{"episodeId":"s2","episodeNumber":48,"episodeTitle":"S02E02"}]}}
            """));
        Check(Episodes(combined).Select(Number).SequenceEqual(new[]{"2","48"}),
            "A combined multi-season catalog must keep its aggregate positions for season-aware matching.");

        Console.WriteLine("PASS: provider positions defer to titled episodes only when extra material shifted them; aligned mixed titles, unnumbered lists, creative titles and combined multi-season catalogs keep their declared numbering.");
    }
}
