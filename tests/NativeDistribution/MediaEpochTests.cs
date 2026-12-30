using System;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Popcorn;

internal static class MediaEpochTests
{
    private static int checks;
    private static void Check(bool condition,string message)
    {
        checks++;if(!condition)throw new InvalidOperationException(message);
    }
    private static PlayerSample Sample(string title,int episode,double? duration,string caption,double stamp,bool? playing=true,int width=900)
        =>new(new VideoWindow(new IntPtr(1),caption,0,0,width,500){ProcessId=17},title,episode,1000,playing,stamp,DurationMs:duration);
    private static bool Observe(MediaEpoch epoch,PlayerSample sample)=>epoch.Observe(sample,sample.StampMs);
    internal static void Run()
    {
        var epoch=new MediaEpoch();
        var episode2=Sample("庆余年",2,2784760,"庆余年 第2集 范闲执意上京都",1000);
        Check(Observe(epoch,episode2),"The first identified video must start an epoch.");
        string key=epoch.Key;
        Check(!Observe(epoch,episode2 with{DurationMs=null,Playing=false,StampMs=1200}),"A missing duration during pause must not start another epoch.");
        Check(!Observe(epoch,episode2 with{DurationMs=2785350,StampMs=1400}),"Small duration corrections must not clear a manual source.");
        Check(!Observe(epoch,episode2 with{Title="庆余年 第1季",StampMs=1600}),"Acquiring a season for the same episode must not discard a manual selection.");
        Check(!Observe(epoch,episode2 with{Window=episode2.Window with{Title="庆余年 第2集 范闲执意上京都 - 网易爆米花",Width=1900},StampMs=1800}),"Fullscreen and a presentation-only window suffix must preserve the epoch.");
        Check(!Observe(epoch,episode2 with{EpisodeNumber=0,StampMs=2000}),"A temporarily unavailable episode number must not clear comments.");
        Check(!Observe(epoch,new PlayerSample(null,"",0,null,null,2200,"","unavailable")),"Temporary player loss must preserve the last media identity.");
        Check(epoch.Key==key,"Weak metadata changes must preserve the clock key.");
        var episode3=Sample("庆余年",3,2784760,"庆余年 第3集 范闲遇鸡腿少女",2400);
        Check(Observe(epoch,episode3),"A real episode change must immediately start another epoch.");
        string nextKey=epoch.Key;
        Check(!Observe(epoch,episode3 with{DurationMs=2748880,StampMs=3300}),"The previous episode's late duration must not cause a second change.");
        Check(epoch.Key==nextKey,"Late metadata must preserve the new episode clock key.");
        var seasonEpoch=new MediaEpoch();
        Check(Observe(seasonEpoch,Sample("庆余年 第1季",3,2700000,"庆余年 第3集 范闲遇鸡腿少女",1000)),"Season fixture must start.");
        Check(Observe(seasonEpoch,Sample("庆余年 第2季",3,2700000,"庆余年 第3集 范闲遇鸡腿少女",1200)),"A known different season must start another epoch.");
        var lateSeason=new MediaEpoch();
        Check(Observe(lateSeason,Sample("庆余年 第1季",1,2700000,"庆余年 第1集 开始",1000)),"Late-season fixture must start.");
        Check(Observe(lateSeason,Sample("庆余年",2,2700000,"庆余年 第2集 继续",1200)),"The next episode must start another epoch even before season evidence arrives.");
        Check(Observe(lateSeason,Sample("庆余年 第2季",2,2700000,"庆余年 第2集 继续",1800)),"A later confirmed different season must clear any source followed from the previous season.");
        Check(!Observe(lateSeason,Sample("庆余年 第2季",2,2700000,"庆余年 第2集 继续",2000)),"The newly confirmed season must not repeatedly restart the epoch.");
        var sameSeason=new MediaEpoch();
        Check(Observe(sameSeason,Sample("庆余年 第1季",1,2700000,"庆余年 第1集 开始",1000)),"Same-season fixture must start.");
        Check(Observe(sameSeason,Sample("庆余年",2,2700000,"庆余年 第2集 继续",1200)),"The next episode must start another epoch.");
        Check(!Observe(sameSeason,Sample("庆余年 第1季",2,2700000,"庆余年 第2集 继续",1800)),"Confirming the same season must not clear the followed source.");
        var differentWork=new MediaEpoch();
        Check(Observe(differentWork,Sample("庆余年 第1季",1,2700000,"庆余年 第1集 开始",1000)),"Different-work fixture must start.");
        Check(Observe(differentWork,Sample("另一作品",2,2700000,"另一作品 第2集 继续",1200)),"A different work must start another epoch.");
        Check(!Observe(differentWork,Sample("另一作品 第2季",2,2700000,"另一作品 第2集 继续",1800)),"Season evidence must not carry across different works.");
        var admission=new MediaEpoch();
        Check(Observe(admission,Sample("测试作品 第1季",1,600000,"测试作品 第1集 开始",1000)),"Automatic admission fixture must start.");
        Check(Observe(admission,Sample("测试作品",2,600000,"测试作品 第2集 继续",1200)),"Next-episode admission fixture must advance.");
        Check(!admission.AllowsAutomaticSource("测试作品 第二季") && admission.AllowsAutomaticSource("测试作品 第一季") &&
            admission.AllowsAutomaticSource("用户选定但无季标识"),"Previous confirmed season must fence automatic follow, without forbidding unmarked user-selected sources.");
        var lateAdmission=new MediaEpoch();
        Check(Observe(lateAdmission,Sample("另一作品",2,600000,"另一作品 第2集 继续",1000)),"Late admission fixture must start.");
        Check(lateAdmission.AllowsAutomaticSource("另一作品 第二季"),"Unknown season must not invent a conflict.");
        Check(!Observe(lateAdmission,Sample("另一作品 第1季",2,600000,"另一作品 第2集 继续",1200)) &&
            !lateAdmission.AllowsAutomaticSource("另一作品 第二季"),"Late season evidence must invalidate a conflicting automatic source.");
        string beforeSeparation=lateAdmission.Key;lateAdmission.Separate();
        Check(lateAdmission.Key!=beforeSeparation && !Observe(lateAdmission,Sample("另一作品 第1季",2,600000,"另一作品 第2集 继续",1400)),
            "Separating a conflicting automatic source must change the clock key only once.");

        var captionEpoch=new MediaEpoch();
        var a=Sample("庆余年",2,2784760,"庆余年 第2集 第一段",1000);
        var b=Sample("庆余年",2,2784760,"庆余年 第2集 另一段",1200);
        Check(Observe(captionEpoch,a),"Caption fixture must start.");
        Check(!Observe(captionEpoch,b),"A single different caption is not enough to clear comments.");
        Check(Observe(captionEpoch,b with{StampMs=1700}),"A stable different episode caption must eventually identify another video.");

        var durationEpoch=new MediaEpoch();
        var movie=Sample("测试电影",0,600000,"测试电影",1000);
        Check(Observe(durationEpoch,movie),"Movie fixture must start.");
        Check(!Observe(durationEpoch,movie with{DurationMs=620000,StampMs=1200}),"A single changed duration is not enough to clear comments.");
        Check(Observe(durationEpoch,movie with{DurationMs=620000,StampMs=1700}),"A stable substantially different duration must identify another video.");
        Check(Observe(durationEpoch,Sample("测试电影",1,620000,"测试电影 第1集 开始",1900)),"An identified episode after a movie must not inherit its comments.");
        var staleEpoch=new MediaEpoch();
        Check(Observe(staleEpoch,movie),"Stale-sample fixture must start.");
        Check(!Observe(staleEpoch,movie with{DurationMs=620000,StampMs=1200}),"A changed duration must first be confirmed.");
        Check(!staleEpoch.Observe(movie with{DurationMs=620000,StampMs=1200},2000),"Re-reading the same sample must not confirm an identity change.");
        Check(!staleEpoch.Observe(movie with{DurationMs=620000,StampMs=1300},4000),"An expired sample must not confirm an identity change.");
        Check(!Observe(staleEpoch,movie with{DurationMs=600000,StampMs=4100}),"A recovered original duration must cancel a transient change.");
        ManualSelection();
        Console.WriteLine($"PASS: {checks} media epoch and manual selection continuity checks.");
    }
    private static void ManualSelection()
    {
        const string api="https://example.test";int searches=0;long revision=0;
        using var matcher=new AutomaticMatcher(async (_,_,_,stop)=>{
            Interlocked.Increment(ref searches);await Task.Delay(Timeout.Infinite,stop);return new JsonObject();
        },_=>{},_=>{},_=>{});
        var epoch=new MediaEpoch();
        var current=Sample("庆余年",2,2784760,"庆余年 第2集 范闲执意上京都",1000);
        void Send(PlayerSample next)
        {
            if(Observe(epoch,next))revision++;
            matcher.Observe(api,next.Title,next.EpisodeNumber,revision,next.Window);
        }
        Send(current);matcher.Suspend();
        Send(current with{DurationMs=null,Playing=false,StampMs=1200});
        Send(current with{Title="庆余年 第1季",StampMs=1400});
        Send(current with{StampMs=1600});
        Check(searches==1 && matcher.Status.State=="manual","Transient same-episode changes must not restart automatic matching.");
        Send(Sample("庆余年",3,2748880,"庆余年 第3集 范闲遇鸡腿少女",1800));
        Check(searches==2 && matcher.Status.State=="matching","A real next episode must end the manual override and restart matching.");
    }
}
