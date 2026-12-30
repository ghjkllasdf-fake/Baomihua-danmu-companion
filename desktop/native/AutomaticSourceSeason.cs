using System.Text;
using System.Text.RegularExpressions;

namespace Popcorn;

internal static class AutomaticSourceSeason
{
    private const string Digits=@"[0-9零〇一二两三四五六七八九十百]+";
    private static readonly Regex SeasonMarker=new(@"第\s*(?<season>"+Digits+@")\s*季|(?<![A-Za-z0-9])Season[ ._-]*(?<season>\d{1,3})(?![A-Za-z0-9])|(?<![A-Za-z0-9])S(?<season>\d{1,3})(?![A-Za-z0-9])",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    private static readonly Regex EncodedEpisode=new(@"S(?<season>\d{1,3})[ ._-]*E(?<episode>\d{1,4})(?!\d)|(?<!\d)(?<season>\d{1,2})x(?<episode>\d{1,4})(?!\d)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    internal static bool Matches(string source,int expected)
    {
        if(expected<=0)return true;
        source=(source??"").Normalize(NormalizationForm.FormKC);
        foreach(Match marker in SeasonMarker.Matches(source))
            if(SeriesIdentity.Number(marker.Groups["season"].Value)!=expected)return false;
        foreach(Match marker in EncodedEpisode.Matches(source))
            if(marker.Groups["season"].Success && SeriesIdentity.Number(marker.Groups["season"].Value)!=expected)return false;
        return true;
    }
}
