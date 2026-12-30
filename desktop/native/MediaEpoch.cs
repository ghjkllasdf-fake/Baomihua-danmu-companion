using System;
using System.Globalization;
using System.Text;

namespace Popcorn;

internal sealed class MediaEpoch
{
    private const double ConfirmMs=400,DurationToleranceMs=2000,OldDurationGraceMs=10000;
    private string title="",caption="",pendingCaption="";
    private int episode,season,previousSeason;
    private double? duration,oldDuration,pendingDuration;
    private double oldDurationUntil,pendingCaptionAt,pendingDurationAt,lastStamp=-1;
    private long generation;
    internal string Key { get; private set; }="";
    internal bool AllowsAutomaticSource(string source) => !string.IsNullOrWhiteSpace(source) &&
        SeriesIdentity.SourceMatchesSeason(source,season) && SeriesIdentity.SourceMatchesSeason(source,previousSeason);
    internal void Separate()=>Key=(++generation).ToString(CultureInfo.InvariantCulture);

    internal bool Observe(PlayerSample sample,double now)
    {
        if(string.IsNullOrWhiteSpace(sample.Title) || !double.IsFinite(sample.StampMs) ||
            !double.IsFinite(now) || sample.StampMs<0 || sample.StampMs>now || now-sample.StampMs>1500 || sample.StampMs<=lastStamp)return false;
        double stamp=sample.StampMs;lastStamp=stamp;
        var parsed=SeriesIdentity.Parse(sample.Title);
        string nextTitle=Title(parsed.Title);
        if(nextTitle.Length==0)return false;
        int nextEpisode=Math.Max(0,sample.EpisodeNumber),nextSeason=parsed.Season;
        string nextCaption=Caption(sample,nextTitle);
        double? nextDuration=sample.DurationMs is double d && double.IsFinite(d) && d>0 ? d : null;
        bool different=Key.Length==0 || !string.Equals(title,nextTitle,StringComparison.OrdinalIgnoreCase) ||
            nextEpisode>0 && episode!=nextEpisode || season>0 && nextSeason>0 && season!=nextSeason;
        if(different)return Begin(nextTitle,nextEpisode,nextSeason,nextCaption,nextDuration,stamp);
        // A season learned after an episode change can disprove the source followed from the previous episode.
        if(season==0 && nextSeason>0 && previousSeason>0 && nextSeason!=previousSeason)
            return Begin(nextTitle,nextEpisode,nextSeason,nextCaption,nextDuration,stamp);

        if(season==0 && nextSeason>0){season=nextSeason;previousSeason=0;}
        if(nextCaption.Length==0 || nextCaption==caption)pendingCaption="";
        else if(caption.Length==0){caption=nextCaption;pendingCaption="";}
        else if(pendingCaption!=nextCaption){pendingCaption=nextCaption;pendingCaptionAt=stamp;}
        else if(stamp-pendingCaptionAt>=ConfirmMs)return Begin(nextTitle,nextEpisode,nextSeason,nextCaption,nextDuration,stamp);

        if(!nextDuration.HasValue){pendingDuration=null;return false;}
        if(!duration.HasValue)
        {
            // Auto-next can expose the previous episode's duration briefly.
            if(oldDuration.HasValue && stamp<oldDurationUntil && Math.Abs(oldDuration.Value-nextDuration.Value)<=DurationToleranceMs)return false;
            duration=nextDuration;oldDuration=null;pendingDuration=null;return false;
        }
        if(Math.Abs(duration.Value-nextDuration.Value)<=DurationToleranceMs)
        {duration=nextDuration;pendingDuration=null;return false;}
        if(!pendingDuration.HasValue || Math.Abs(pendingDuration.Value-nextDuration.Value)>DurationToleranceMs)
        {pendingDuration=nextDuration;pendingDurationAt=stamp;return false;}
        return stamp-pendingDurationAt>=ConfirmMs && Begin(nextTitle,nextEpisode,nextSeason,nextCaption,nextDuration,stamp);
    }
    private bool Begin(string nextTitle,int nextEpisode,int nextSeason,string nextCaption,double? nextDuration,double stamp)
    {
        int prior=Key.Length>0 && string.Equals(title,nextTitle,StringComparison.OrdinalIgnoreCase) &&
            episode>0 && nextEpisode>0 && episode!=nextEpisode ? season : 0;
        oldDuration=duration;oldDurationUntil=stamp+OldDurationGraceMs;duration=null;pendingDuration=null;
        title=nextTitle;episode=nextEpisode;season=nextSeason;previousSeason=nextSeason==0 ? prior : 0;caption=nextCaption;pendingCaption="";
        if(nextDuration.HasValue && (!oldDuration.HasValue || Math.Abs(oldDuration.Value-nextDuration.Value)>DurationToleranceMs))
        {duration=nextDuration;oldDuration=null;}
        Key=(++generation).ToString(CultureInfo.InvariantCulture);
        return true;
    }
    private static string Title(string value)=>(value??"").Normalize(NormalizationForm.FormKC).Trim();
    private static string Caption(PlayerSample sample,string title)
    {
        if(sample.EpisodeNumber<1 || sample.Window==null)return "";
        var parsed=SeriesIdentity.Parse(sample.Window.Title);
        if(parsed.Episode!=sample.EpisodeNumber || !string.Equals(Title(parsed.Title),title,StringComparison.OrdinalIgnoreCase))return "";
        return SeriesIdentity.EpisodeKey(parsed.EpisodeTitle);
    }
}
