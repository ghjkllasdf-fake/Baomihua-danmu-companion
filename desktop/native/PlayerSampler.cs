using System;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Automation;

namespace Popcorn;

internal sealed class PlayerSampler : IDisposable
{
    private readonly PlaybackEventSignal changes=new();
    private readonly MediaSessionReader media;
    private readonly PlayerControlCache<AutomationElement> controls;
    private readonly LibrarySeasonReader seasons;
    private readonly Func<VideoWindow,double?> readRate;
    private readonly Func<VideoWindow,PlayerPlaybackReading> readPlayback;
    internal string SeasonEvidence=>seasons.LastReason;
    public PlayerSampler(CancellationToken stop,PlayerControlCache<AutomationElement> controlCache=null,Func<VideoWindow,double?> readRate=null,Func<VideoWindow,PlayerPlaybackReading> readPlayback=null,MediaSessionReader mediaReader=null)
    {
        media=mediaReader??new(stop,changes);
        seasons=new(stop);
        controls=controlCache??new(window=>UiaPlayerControls.Discover(window,stop),UiaPlayerControls.Read,()=>Monotonic.Now,stop);
        this.readRate=readRate;
        this.readPlayback=readPlayback;
    }
    public void WaitForNext(int delay)=>changes.Wait(delay);
    public void Dispose(){media.Dispose();changes.Dispose();}
    private PlayerSample latest=new(null,"",0,null,null,0,"未检测到播放器","unavailable");
    public PlayerSample Poll()
    {
        try
        {
            var window=NativeWindows.FindPlayer(media.PreferredTitle);
            if(PlayerPrivilege.IsBlocked(window))
            {
                readRate?.Invoke(null);readPlayback?.Invoke(null);controls.Invalidate();changes.Attach(null);
                return latest=new(null,"",0,null,null,Monotonic.Now,PlayerPrivilege.BlockedDetail,"unavailable");
            }
            if(window==null) { readRate?.Invoke(null); readPlayback?.Invoke(null); controls.Invalidate(); changes.Attach(null); return latest=new(null,"",0,null,null,Monotonic.Now,"未检测到播放器","unavailable"); }
            return latest=Read(window);
        }
        catch (Exception ex) when (ex is not (OutOfMemoryException or ProbeRestartException or TimeoutException))
        {
            readRate?.Invoke(null);
            readPlayback?.Invoke(null);
            controls.Invalidate(); changes.Attach(null);
            return latest=new(null,"",0,null,null,Monotonic.Now,readPlayback!=null ? "无法读取播放器状态" : "无法读取播放器可访问性信息","unavailable");
        }
    }
    private PlayerSample Read(VideoWindow window)
    {
        if(readPlayback!=null)return ReadWithoutAccessibility(window);
        var identity=SeriesIdentity.Parse(window.Title);
        string title=identity.Title; int episode=identity.Episode; double? position=null, sliderValue=null, sliderMaximum=null, duration=null; bool? playing=null;
        double sampleStamp=Monotonic.Now; double? rate=null;
        if (title is "网易爆米花" or "爆米花") title="";
        foreach(var current in controls.Read(window))
        {
            string name=current.Name;
            if (current.Id=="SeekBarSlider" && current.Range is {} range)
            {
                if (double.IsFinite(range.Value) && double.IsFinite(range.Maximum) && range.Minimum==0 && range.Value>=0 && range.Value<=range.Maximum)
                { sliderValue=range.Value; sliderMaximum=range.Maximum; sampleStamp=current.StampMs; }
            }
            if (name.Length==0 || name.Length>1000) continue;
            if (current.Kind==PlayerControlKind.Text && Regex.IsMatch(name,@"^\d{1,3}:\d{2}(?::\d{2})?$"))
            {
                if (current.Id=="TimeText") position=ParseTime(name);
                else duration=ParseTime(name);
            }
            if (current.Kind==PlayerControlKind.Button)
            {
                if (Regex.IsMatch(name,@"^(暂停|Pause)(?:[\s（(]|$)",RegexOptions.IgnoreCase)) playing=true;
                else if (Regex.IsMatch(name,@"^(播放|继续|Play|Resume)(?:[\s（(]|$)",RegexOptions.IgnoreCase)) playing=false;
            }
            var pair=Regex.Match(name,@"^(?<time>\d{1,3}:\d{2}(?::\d{2})?)\s*[/／]\s*\d");
            if (pair.Success) position=ParseTime(pair.Groups["time"].Value);
            var combined=Regex.Match(name,@"^(?<verb>播放|暂停).+?第\s*(?<ep>\d+)\s*集.*?(?<time>\d{1,3}:\d{2}(?::\d{2})?)");
            if (combined.Success)
            {
                position=ParseTime(combined.Groups["time"].Value); playing=combined.Groups["verb"].Value=="暂停";
                int.TryParse(combined.Groups["ep"].Value,out episode);
            }
        }
        bool precise=sliderValue.HasValue && sliderMaximum.HasValue && duration.HasValue && Math.Abs(sliderMaximum.Value-duration.Value)<2000;
        if (precise) position=sliderValue;
        string source=precise ? "uia-seekbar-ms" : "uia-text";
        var session=media.Read(window.Title);
        if (session!=null && (position.HasValue || session.TimelineFresh) && MediaIdentity.Matches(window.Title,session.Title,duration,session.DurationMs))
        {
            playing=session.Playing;
            rate=session.PlaybackRate;
            if (!position.HasValue) { position=session.PositionMs; sampleStamp=session.StampMs; precise=true; }
            duration=session.DurationMs;
            source=source=="uia-seekbar-ms" ? "uia-seekbar-ms+smtc" : "smtc";
        }
        int season=title.Length>0 ? seasons.Read(window,identity with{Episode=episode},duration) : 0;
        rate=readRate?.Invoke(window)??rate;
        if(season>0)title=(identity with{Title=title,Season=season}).QualifiedTitle;
        return new(window,title,episode,position,playing,precise ? sampleStamp : Monotonic.Now,
            position.HasValue && playing.HasValue ? "Windows 媒体会话 + 可访问性 · 窗口客户区" : position.HasValue ? "已读到真实进度，播放/暂停状态尚未确认" : "已识别窗口客户区，但尚未读到完整播放状态/进度",
            source,precise ? 200 : 1000,duration,rate);
    }
    private PlayerSample ReadWithoutAccessibility(VideoWindow window)
    {
        var identity=SeriesIdentity.Parse(window.Title);
        string title=identity.Title is "网易爆米花" or "爆米花" ? "" : identity.Title;
        double stamp=Monotonic.Now;
        double? position=null,duration=null,rate=null;
        bool? playing=null;bool blocked=false,nativePresent=false;
        string source="unavailable";
        // Native playback proof is independent of SMTC initialization. Read it
        // first so a stuck Windows media session cannot withhold known state.
        var native=readPlayback?.Invoke(window);
        if(native!=null)
        {
            position=native.PositionMs;duration=native.DurationMs;rate=native.Rate;playing=native.Playing;
            stamp=Monotonic.Now;source="player-memory";blocked=!playing.HasValue;nativePresent=true;
        }
        // Keep the subtitle UIA provider out of production sampling, including
        // fallback on unknown builds. Only fresh matching SMTC is eligible.
        var session=media.Read(window.Title,window.ProcessId);
        if(session!=null && !string.IsNullOrWhiteSpace(window.Title) && string.Equals(window.Title.Trim(),session.Title?.Trim(),StringComparison.Ordinal))
        {
            if(!nativePresent)
            {
                blocked=session.PlaybackBlocked;
                if(session.TimelineFresh && double.IsFinite(session.DurationMs) && session.DurationMs>0 &&
                    double.IsFinite(session.PositionMs))
                {
                    position=session.PositionMs;duration=session.DurationMs;rate=session.PlaybackRate;
                    playing=session.Playing;stamp=session.StampMs;source="smtc";
                }
            }
            else if(session.TimelineFresh)
            {
                // A reported SMTC rate is independent evidence for an optional
                // native speed read; it may fill rate but never overrides
                // verified native position or playback state. Stale SMTC data
                // must not be written back after a paused or rebuilt session.
                if(!rate.HasValue)rate=session.PlaybackRate;
                if(!playing.HasValue)playing=session.Playing;
            }
        }
        int season=title.Length>0 ? seasons.Read(window,identity,duration,allowAccessibility:false) : 0;
        if(season>0)title=(identity with{Title=title,Season=season}).QualifiedTitle;
        return new(window,title,identity.Episode,position,playing,stamp,
            nativePresent ? "只读播放器状态 · 窗口客户区" : "Windows 媒体会话 · 窗口客户区",
            source,200,duration,rate,blocked);
    }
    public static double? ParseTime(string text)
    {
        var parts=text.Split(':'); if (parts.Length<2 || parts.Length>3) return null;
        double total=0;
        for (int i=0;i<parts.Length;i++)
        {
            if (!int.TryParse(parts[i],NumberStyles.None,CultureInfo.InvariantCulture,out int value) || value<0 || (i>0 && value>59)) return null;
            total=total*60+value;
        }
        return total*1000;
    }
}
