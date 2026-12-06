using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Popcorn;

internal static class BmhSeriesSearch
{
    private static readonly Regex Year=new(@"\(((?:19|20)\d{2})\)",RegexOptions.CultureInvariant);
    private static readonly Regex ExternalId=new(@"\A[A-Za-z0-9][A-Za-z0-9_.:-]{0,199}\z",RegexOptions.CultureInvariant);
    private const int MaxOutput=512*1024;

    internal static async Task<SeriesIdentity> ResolveForPlayerAsync(VideoWindow window,int episode,CancellationToken stop)
    {
        var identity=SeriesIdentity.Parse(window.Title);
        if(identity.Episode!=episode)return null;
        var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if(local.Length==0)return null;
        string executable=Path.Combine(local,"BaoMiHua","netease-baomihua-player","bin","bmh-cli.exe");
        if(!File.Exists(executable))return null;

        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(stop);
        deadline.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            return await ResolveAsync(identity,(args,token)=>{
                var current=NativeWindows.Read(window.Handle);
                return current!=null && current.ProcessId==window.ProcessId && current.Title==window.Title && NativeWindows.IsPlayerProcess(current)
                    ? RunAsync(executable,args,token) : Task.FromResult<JsonObject>(null);
            },deadline.Token).ConfigureAwait(false);
        }
        catch(OperationCanceledException) when(!stop.IsCancellationRequested && deadline.IsCancellationRequested){return null;}
        catch(Exception error) when(error is IOException or JsonException or Win32Exception or UnauthorizedAccessException or InvalidOperationException)
        {stop.ThrowIfCancellationRequested();return null;}
    }

    internal static async Task<SeriesIdentity> ResolveAsync(SeriesIdentity playing,Func<string[],CancellationToken,Task<JsonObject>> command,CancellationToken stop)
    {
        string caption=SeriesIdentity.EpisodeKey(playing.EpisodeTitle);
        string keyword=Year.Replace(playing.Title,"").Trim();
        if(playing.Season>0 || playing.Episode<=0 || caption.Length<3 || keyword.Length is 0 or >450 || keyword[0]=='-')return null;
        if(Text(await command(new[]{"doctor"},stop).ConfigureAwait(false),"status")!="ready")return null;
        var search=await command(new[]{"search","--types","3","--keyword",keyword},stop).ConfigureAwait(false);
        if(search?["has_more"] is not JsonValue more || !more.TryGetValue<bool>(out var hasMore) || hasMore || search["items"] is not JsonArray items)return null;

        string year=Year.Match(playing.Title).Groups[1].Value;
        string titleKey=SeriesIdentity.TitleKey(playing.Title);
        var candidates=items.OfType<JsonObject>().Where(item=>Int(item,"media_type")==3 &&
            SeriesIdentity.TitleKey(Text(item,"title"))==titleKey && (year.Length==0 || Text(item,"year")==year)).Take(2).ToArray();
        if(candidates.Length!=1)return null;
        var candidate=candidates[0];
        int source=Int(candidate,"source");
        string id=Text(candidate,source==0 ? "tmdb_id" : "media_id");
        string[] args;
        if(source==0 && id.Length is >0 and <=20 && id.All(char.IsAsciiDigit))args=new[]{"episodes","--tmdb-id",id};
        else if(source is >=1 and <=4 && ExternalId.IsMatch(id))args=new[]{"episodes","--source",source.ToString(CultureInfo.InvariantCulture),"--media-id",id};
        else return null;

        var catalog=await command(args,stop).ConfigureAwait(false);
        stop.ThrowIfCancellationRequested();
        if(catalog?["seasons"] is not JsonArray seasons)return null;
        int match=0;
        var seen=new System.Collections.Generic.HashSet<int>();
        foreach(var node in seasons)
        {
            if(node is not JsonObject season || season["episodes"] is not JsonArray entries)return null;
            int number=Int(season,"index");
            if(number is <0 or >999 || !seen.Add(number))return null;
            foreach(var entry in entries)
            {
                if(entry is not JsonObject episode || Int(episode,"index")<0)return null;
                if(Int(episode,"index")!=playing.Episode || SeriesIdentity.EpisodeKey(Text(episode,"name"))!=caption)continue;
                if(match>0 || number==0)return null;
                match=number;
            }
        }
        return match>0 ? playing with {Season=match} : null;
    }

    internal static JsonObject SeasonSources(JsonObject search,SeriesIdentity identity)
    {
        if(search?["animes"] is not JsonArray groups)return null;
        string key=SeriesIdentity.TitleKey(identity.Title);
        string year=Year.Match(identity.Title).Groups[1].Value;
        var relevant=new JsonArray();
        foreach(var entry in groups.OfType<JsonObject>())
        {
            var candidate=SeriesIdentity.Parse(Text(entry,"animeTitle"));
            if(candidate.Season!=identity.Season || SeriesIdentity.TitleKey(candidate.Title)!=key)continue;
            if(identity.Season==1 && year.Length>0 && Year.Match(candidate.Title) is {Success:true} candidateYear && candidateYear.Groups[1].Value!=year)continue;
            relevant.Add(entry.DeepClone());
        }
        return relevant.Count>0 ? new JsonObject { ["animes"]=relevant,["seasonRefined"]=true } : null;
    }

    private static string Text(JsonObject data,string name)=>data?[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : "";
    private static int Int(JsonObject data,string name)=>data?[name] is JsonValue value && value.TryGetValue<int>(out int number) ? number : -1;

    private static async Task<JsonObject> RunAsync(string executable,string[] args,CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        var info=new ProcessStartInfo(executable) { UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=Path.GetDirectoryName(executable) };
        info.ArgumentList.Add("--json");
        foreach(string arg in args)info.ArgumentList.Add(arg);
        using var child=Process.Start(info);
        if(child==null)return null;
        try
        {
            var stderr=child.StandardError.BaseStream.CopyToAsync(Stream.Null,stop);
            try
            {
                using var output=new MemoryStream();
                var buffer=new byte[8192];
                var stdout=child.StandardOutput.BaseStream;
                int read;
                while((read=await stdout.ReadAsync(buffer,stop).ConfigureAwait(false))>0)
                {
                    if(output.Length+read>MaxOutput)return null;
                    output.Write(buffer,0,read);
                }
                await child.WaitForExitAsync(stop).ConfigureAwait(false);
                await stderr.ConfigureAwait(false);
                if(child.ExitCode!=0)return null;
                var json=JsonNode.Parse(Encoding.UTF8.GetString(output.ToArray()).TrimStart('\uFEFF')) as JsonObject;
                return json?["success"] is JsonValue success && success.TryGetValue<bool>(out var ok) && ok ? json["data"] as JsonObject : null;
            }
            finally
            {
                if(!stderr.IsCompleted)child.StandardError.Dispose();
                try {await stderr.ConfigureAwait(false);}
                catch(Exception error) when(error is IOException or ObjectDisposedException or OperationCanceledException){}
            }
        }
        finally
        {
            // The player is user-owned. Only stop the CLI we launched.
            try {if(!child.HasExited)child.Kill();}
            catch(Exception error) when(error is InvalidOperationException or Win32Exception){}
        }
    }
}
