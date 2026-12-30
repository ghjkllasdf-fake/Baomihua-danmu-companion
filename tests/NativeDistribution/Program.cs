using System;
using System.IO;
using System.Linq;

namespace Popcorn;

internal static class DistributionTests
{
    private static int assertions;
    internal static void Check(bool value,string message)
    {
        assertions++;
        if(!value)throw new Exception(message);
    }
    private static void Reject(Action action,string message)
    {
        try {action();}
        catch(ArgumentException) {assertions++;return;}
        throw new Exception(message);
    }
    [STAThread]
    private static int Main(string[] args)
    {
        Console.OutputEncoding=System.Text.Encoding.UTF8;
        try
        {
            if(args.Length==2 && args[0]=="--player-layout")
            {
                var profile=NativePlayerRateSource.ResolveProfile(args[1],out Guid mvid);
                if(profile==null){Console.WriteLine("unsupported");return 1;}
                Console.WriteLine($"mvid={mvid} appHost={profile.AppHost} service={profile.ServicePlayer} native={profile.NativePlayer} type={profile.NativeType} handle={profile.NativeHandle} position={profile.Position} duration={profile.Duration} state={profile.State} disposed={profile.Disposed}");
                return 0;
            }
            if(args.Length==1 && args[0]=="--player-privilege-tests"){PlayerPrivilegeTests.Run();return 0;}
            if(args.Length==1 && args[0]=="--native-startup-tests"){NativeStartupTests.Run();return 0;}
            if(args.Length==1 && args[0]=="--episode-numbering-tests"){EpisodeNumberingTests.Run();return 0;}
            if(args.Length==1 && args[0]=="--automatic-match-tests"){AutomaticMatchTests.Run().GetAwaiter().GetResult();return 0;}
            if(args.Length==1 && args[0]=="--playback-rate-tests"){PlaybackRateTests.Run();ProbeTransportTests.Run("All").GetAwaiter().GetResult();return 0;}
            if(args.Length==1 && args[0]=="--media-session-isolation-tests"){MediaSessionIsolationTests.Run();return 0;}
            if(args.Length==1 && args[0]=="--media-timeline-tests"){MediaTimelineTests.Run();return 0;}
            if(args.Length==1 && args[0]=="--media-epoch-tests"){MediaEpochTests.Run();return 0;}
            if(args.Length==1 && args[0]=="--probe-process-tests"){NativeChildTests.Run().GetAwaiter().GetResult();return 0;}
            if(args.Length==1 && args[0]=="--fixed-comment-tests"){FixedCommentTests.Run();return 0;}
            if(args.Length==1 && args[0]=="--tray-view-tests"){TrayViewRuntimeTests.Run();return 0;}
            if(args.Length==1 && args[0]=="--shadow-tests"){ShadowTests.Run();return 0;}
            if(args.Length>0 && args[0]=="--video-companion-target")return VideoCompanionTests.RunTarget();
            if(args.Length==1 && args[0]=="--release-notice-tests"){ReleaseNoticeTests.Run().GetAwaiter().GetResult();return 0;}
            if(args.Length==1 && args[0]=="--release-notice-contract-fixture"){Console.WriteLine(ReleaseNoticeTests.ContractFixture());return 0;}
            if(args.Length==2 && args[0]=="--resource-fallback-tests"){ResourceFallbackTests.Run(args[1]);return 0;}
            if(args.Length>0 && args[0]=="--video-companion-tests"){VideoCompanionTests.Run();return 0;}
            if(args.Length>0 && args[0]=="--retry-match-tests"){RetryMatchTests.Run().GetAwaiter().GetResult();return 0;}
            if(args.Length>0 && args[0]=="--season-match-tests"){SeasonMatchTests.Run().GetAwaiter().GetResult();return 0;}
            if(args.Length==1 && args[0]=="--bmh-series-search-tests"){BmhSeriesSearchTests.Run().GetAwaiter().GetResult();return 0;}
            if(args.Length==1 && args[0]=="--matching-deadline-tests"){MatchingDeadlineTests.Run().GetAwaiter().GetResult();return 0;}
            if(args.Length>0 && args[0]=="--season-identity-tests"){SeriesIdentityTests.Run();return 0;}
            if(args.Length==2 && args[0]=="--season-live-sampler"){SeasonLiveEvidence.RunSampler(int.Parse(args[1]));return 0;}
            if(args.Length==2 && args[0]=="--live-native-sampler"){SeasonLiveEvidence.TraceNative(int.Parse(args[1]));return 0;}
            if(args.Length==2 && args[0]=="--live-native-locate-memory"){NativeLocateMemoryTests.Run(int.Parse(args[1]));return 0;}
            if(args.Length==2 && args[0]=="--seek-live-sampler"){SeasonLiveEvidence.Trace(int.Parse(args[1]));return 0;}
            if(args.Length==2 && args[0]=="--smtc-live-sampler"){SeasonLiveEvidence.Trace(int.Parse(args[1]),true);return 0;}
            if(args.Length==1 && args[0]=="--seek-recovery-tests"){SeekRecoveryTests.Run();return 0;}
            if(args.Length==3 && args[0]=="--packaged-playback"){PackagedPlaybackEvidence.Run(args[1],int.Parse(args[2]));return 0;}
            if(args.Length==4 && args[0]=="--packaged-playback-passive"){PackagedPlaybackEvidence.Run(args[1],int.Parse(args[2]),true,double.Parse(args[3],System.Globalization.CultureInfo.InvariantCulture));return 0;}
            if(args.Length==3 && args[0]=="--packaged-shutdown"){PackagedPlaybackEvidence.Run(args[1],int.Parse(args[2]),false);return 0;}
            if(args.Length==3 && args[0]=="--season-live-api"){SeasonLiveEvidence.RunApi(args[1],int.Parse(args[2])).GetAwaiter().GetResult();return 0;}
            if(args.Length==3 && args[0]=="--season-live-catalog"){SeasonLiveEvidence.RunCatalog(args[1],args[2]).GetAwaiter().GetResult();return 0;}
            if(args.Length==4 && args[0]=="--season-api-only"){SeasonLiveEvidence.RunApiForTitle(args[1],args[2],int.Parse(args[3])).GetAwaiter().GetResult();return 0;}
            if(args.Length>0 && args[0]=="--video-notice-tests"){VideoNoticeTests.Run();return 0;}
            if(args.Length>0 && args[0]=="--video-notice-runtime"){VideoNoticeTests.RunRuntime();return 0;}
            if(args.Length>0 && args[0]=="--tray-placement-tests"){TrayPlacementTests.Run();TrayIconLocatorTests.Run();return 0;}
            if(args.Length==2 && args[0]=="--tray-visual-runtime"){TrayVisualRuntimeTests.Run(args[1]);return 0;}
            if(args.Length==2 && args[0]=="--tray-host-runtime"){TrayHostRuntimeTests.Run(args[1]);return 0;}
            if(args.Length==2 && args[0]=="--tray-cold-runtime"){TrayColdRuntimeTests.Run(args[1]);return 0;}
            if(args.Length==2 && args[0]=="--player-toolbar-runtime"){PlayerToolbarRuntimeTests.Run(args[1]);return 0;}
            if(args.Length==1 && args[0]=="--player-toolbar-geometry-tests"){PlayerToolbarGeometryTests.Run();return 0;}
            if(args.Length==1 && args[0]=="--player-toolbar-fixture"){PlayerToolbarRuntimeTests.VerifyFixture();return 0;}
            if(args.Length>0 && args[0]=="--image-fixture"){Console.WriteLine("ready");Console.Out.Flush();Console.ReadLine();return 0;}
            if(args.Length>0 && args[0]=="--process-image-tests"){NativeProcessImageTests.Run();return 0;}
            if(args.Length>0 && args[0]=="--fixture")return NativeChildTests.Emit(args[^1]);
            if(args.Length>0 && args[0]=="--api-fixture")return EmbeddedApiTests.Emit(args[^1]).GetAwaiter().GetResult();
            if(args.Length>0 && args[0]=="--api-tests"){EmbeddedApiTests.Run().GetAwaiter().GetResult();return 0;}
            string root=Path.Combine(Path.GetTempPath(),"danmu-native-tests","\u793a\u4f8b portable");
            string data=Path.Combine(Path.GetTempPath(),"danmu-native-tests","isolated-data");
            var paths=new ApplicationPaths(root,"app",data);
            Check(paths.Root==Path.GetFullPath(root),"Application root must not depend on the working directory.");
            Check(paths.ProfileRoot==Path.Combine(data,"app"),"Mutable profile must be outside application files.");
            Check(paths.ApiPreferences==Path.Combine(data,"api.dat"),"App API storage must retain its fixed current-user location.");
            Check(paths.Preferences==Path.Combine(data,"app","preferences.json"),"Display preferences must use the profile directory.");
            Check(paths.ProbeExecutable==Path.Combine(root,"DanmuCompanion.Probe.exe"),"Sampling must target the compiled worker, not a script.");
            Check(paths.FixedBrowser==Path.Combine(root,"WebView2Runtime"),"Legacy private-runtime layout detection must remain deterministic.");
            Check(paths.BrowserData==Path.Combine(data,"app","webview-evergreen"),"Shared Runtime must not reuse beta.1's fixed-browser profile.");
            var isolated=new ApplicationPaths(root,"smoke-123",data);
            Check(isolated.ApiPreferences==Path.Combine(data,"smoke-123","api.dat"),"Test profiles must not read or overwrite real API data.");
            var normal=new ApplicationPaths(root);
            string expected=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"BaomihuaDanmuCompanion","api.dat");
            Check(normal.ApiPreferences==expected,"Existing preview.15 encrypted API location must remain compatible.");
            foreach(string profile in new[]{"../app","a/b","a\\b","",new string('a',49)})
                Reject(()=>new ApplicationPaths(root,profile,data),"Unsafe profile path was accepted.");
            Reject(()=>new ApplicationPaths("relative-path","app",data),"Relative executable roots must be rejected.");
            Reject(()=>new ApplicationPaths(root,"app","relative-data"),"Relative data roots must be rejected.");
            NativeRuntimeTests.Run();
            ReleaseNoticeTests.Run().GetAwaiter().GetResult();
            NativeProcessImageTests.Run();
            SharedBrowserTests.Run();
            NativeInstanceTests.Run();
            NativeStartupTests.Run();
            NativePreferenceTests.Run();
            ShadowTests.Run();
            FixedCommentTests.Run();
            VideoNoticeTests.Run();
            TrayPlacementTests.Run();
            TrayIconLocatorTests.Run();
            PlayerToolbarGeometryTests.Run();
            PlaybackEventSignalTests.Run();
            ProbeOperationTests.Run();
            PlaybackRateTests.Run();
            MediaSessionIsolationTests.Run();
            PlayerPrivilegeTests.Run();
            ProbeTransportTests.Run("All").GetAwaiter().GetResult();
            NativeChildTests.Run().GetAwaiter().GetResult();
            ProbeSupervisorTests.Run(Environment.ProcessPath,"--fixture","unused").GetAwaiter().GetResult();
            EpisodeNumberingTests.Run();
            AutomaticMatchTests.Run().GetAwaiter().GetResult();
            SeasonMatchTests.Run().GetAwaiter().GetResult();
            BmhSeriesSearchTests.Run().GetAwaiter().GetResult();
            SeriesIdentityTests.Run();
            SeekRecoveryTests.Run();
            SampledMatchTests.Run().GetAwaiter().GetResult();
            MatchingDeadlineTests.Run().GetAwaiter().GetResult();
            RetryMatchTests.Run().GetAwaiter().GetResult();
            EmbeddedApiTests.Run().GetAwaiter().GetResult();
            ApiTimeoutTests.Run().GetAwaiter().GetResult();
            Console.WriteLine($"PASS: {assertions} native distribution path assertions.");
            return 0;
        }
        catch(Exception error){Console.Error.WriteLine(error);return 1;}
    }
}
