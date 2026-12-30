using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace Popcorn;

public sealed class DesktopWindow : Form
{
    public static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy=JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive=true, UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow };
    private readonly Panel surface = new() { Dock=DockStyle.Fill };
    private readonly Label loadingPanel = new() { Dock=DockStyle.Fill, Text="正在打开弹幕面板…", TextAlign=ContentAlignment.MiddleCenter };
    private CoreWebView2Controller controller;
    private CoreWebView2 core;
    private readonly ApiClient api;
    private readonly ReleaseNoticeService updater;
    private readonly AutomaticMatcher automaticMatcher;
    private readonly EmbeddedApiService localApi;
    private readonly string localSourcesFile;
    private bool localSourcesChanging;
    private readonly DesktopTray tray;
    private readonly TrayFlyout flyout;
    private readonly StartupRegistration startup;
    private readonly StartupRegistration playerLaunch;
    private readonly Icon applicationIcon;
    private readonly System.Windows.Forms.Timer timer = new() { Interval=200 };
    private readonly string root, preferences, apiPreferences, appearancePreferences;
    private AppearanceSettings appearanceSettings=new();
    private string appearanceNotice="",backdrop="solid";
    private long appearanceRevision;
    public AppearanceSnapshot Appearance=>new(appearanceSettings.Skin,appearanceSettings.ReduceTransparency,appearanceRevision,backdrop,appearanceNotice);
    private string savedApiBase="",apiNotice="";
    private CancellationTokenSource pending = new();
    private int revision,manualCommentRevision=-1;
    private long documentEpoch,stateSequence,mediaRevision,settingsRevision;
    private long presentationTicket,manualNoticeTicket,matchOperation=-1;
    private string apiBase;
    private volatile bool closing;
    private int playerUpdateQueued;
    private readonly PlayerProbe probe;
    private PlayerProbe toolbarProbe;
    private PlayerToolbar toolbar;
    private readonly System.Windows.Forms.Timer toolbarTimer=new(){Interval=30};
    private bool toolbarPreview;
    private readonly OverlayHost overlay;
    private readonly SyncClock sync=new();
    private PlayerSample sample;
    private readonly MediaEpoch mediaEpoch=new();
    private string commentSourceTitle="";
    private bool commentSourceAutomaticFollow;
    private readonly string browserData;
    private bool initialized,openRequested,exitRequested;
    public bool Ready { get; private set; }
    public string Failure { get; private set; } = "";
    internal object LocalApiDiagnostics=>localApi==null ? null : new {localApi.View.Enabled,localApi.View.State,localApi.View.Message,localApi.View.Sources,ProcessId=localApi.ProcessId};
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool SuppressErrorDialogs { get; set; }
    public DanmakuSettings Settings { get; private set; } = new();
    public int CommentCount { get; private set; }
    public event Action<Comment[]> CommentsLoaded;
    public event Action<DanmakuSettings> SettingsUpdated;
    public event Action<double,bool> ManualClockUpdated;

    public DesktopWindow(string projectRoot,string initialApi,string dataProfile="app",string userDataRoot=null)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(dataProfile,@"^[a-z0-9][a-z0-9-]{0,47}$")) throw new ArgumentException("Invalid data profile.");
        root=projectRoot; apiBase=initialApi;
        applicationIcon=AppIcons.Load(root);Icon=applicationIcon;
        Text="爆米花 · 弹幕面板"; ClientSize=new Size(380,540);FormBorderStyle=FormBorderStyle.None;
        ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;BackColor=Color.FromArgb(245,243,235);
        var paths=new ApplicationPaths(root,dataProfile,userDataRoot);
        updater=new ReleaseNoticeService(paths);updater.Changed+=QueueUpdateState;
        string data=paths.ProfileRoot; Directory.CreateDirectory(data);browserData=paths.BrowserData;
        preferences=paths.Preferences;
        appearancePreferences=paths.AppearancePreferences;
        var savedAppearance=AppearancePreferences.Load(appearancePreferences);
        appearanceSettings=savedAppearance.Settings;appearanceNotice=savedAppearance.Notice;
        BackColor=surface.BackColor=WindowMaterial.Fallback(appearanceSettings.Skin);
        localSourcesFile=Path.Combine(data,"embedded-api","sources.json");
        if(EmbeddedApiService.IsPackaged(paths)){localApi=new EmbeddedApiService(paths);apiBase="";localApi.Changed+=QueueLocalApiUpdate;}
        api=new ApiClient(useProxy:localApi==null);
        var savedPreferences=SettingsPreferences.Load(preferences);
        Settings=savedPreferences.Settings; Failure=savedPreferences.Notice;
        apiPreferences=paths.ApiPreferences;
        if(localApi==null)
        {
            var savedApi=ApiPreferences.Load(apiPreferences);
            savedApiBase=savedApi.ApiBase;apiNotice=savedApi.Notice;
            if(string.IsNullOrEmpty(apiBase))apiBase=savedApiBase;
        }
        Controls.Add(surface);
        Controls.Add(loadingPanel);
        loadingPanel.BringToFront();
        SetLoadingPalette();
        surface.Resize+=(_,_)=>UpdateBrowserPresentation();
        VisibleChanged+=(_,_)=>WindowVisibilityChanged();
        Resize+=(_,_)=>UpdateBrowserPresentation();
        LocationChanged+=(_,_)=>UpdateBrowserPresentation();
        overlay=new OverlayHost(); overlay.SetSettings(Settings);
        probe=new PlayerProbe(root); probe.SampleUpdated+=QueuePlayerUpdate; sample=probe.Latest;
        startup=new StartupRegistration(root);
        playerLaunch=new StartupRegistration(root,playerLaunch:true,launchWatcher:_=>PlayerLaunchWatcher.StartDetached(paths),
            playerLaunchArguments:PlayerLaunchWatcher.WatchArguments(paths));
        tray=new DesktopTray(root,OpenWorkbench,RequestExit,(anchor,wasVisible)=>{if(wasVisible || Visible)HideWorkbench();else OpenWorkbenchAt(anchor);},()=>Visible);
        flyout=new TrayFlyout(this,()=>tray.MenuVisible);
        automaticMatcher=new AutomaticMatcher(api.FetchAsync,ApplyAutomaticMatch,OnAutomaticState,message=>tray.ShowFailure(message),localApi==null ? 0 : 3)
        { ResolveSeries=dataProfile=="app" ? BmhSeriesSearch.ResolveForPlayerAsync : null };
        CommentsLoaded+=comments=>overlay.SetComments(comments,presentationTicket);
        SettingsUpdated+=overlay.SetSettings;
        ManualClockUpdated+=(position,playing)=>sync.Manual(position,playing,Monotonic.Now);
        timer.Tick+=(_,_)=>{ UpdatePlayer(); PushState(); };
        FormClosed+=(_,_)=>Cleanup();
    }
    private void Cleanup()
    {
        if(closing)return;
        closing=true;timer.Stop();timer.Dispose();automaticMatcher?.Dispose();flyout?.Dispose();tray?.Dispose();
        toolbarTimer.Stop();toolbarTimer.Dispose();toolbar?.Dispose();toolbarProbe?.Dispose();
        if(updater!=null){updater.Changed-=QueueUpdateState;updater.Dispose();}
        if(localApi!=null){localApi.Changed-=QueueLocalApiUpdate;localApi.Dispose();}
        pending.Cancel();pending.Dispose();api.Dispose();
        if(probe!=null){probe.SampleUpdated-=QueuePlayerUpdate;probe.Dispose();}
        overlay?.Dispose();controller?.Close();
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing)Cleanup();
        base.Dispose(disposing);
        if(disposing)applicationIcon?.Dispose();
    }
    protected override void SetVisibleCore(bool value)
    {
        if(value && !initialized)
        {
            initialized=true;
            if(!IsHandleCreated)CreateHandle();
            BeginInvoke(new Action(async ()=>await InitializeAsync(browserData)));
        }
        base.SetVisibleCore(value && openRequested);
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if(!exitRequested && e.CloseReason==CloseReason.UserClosing){e.Cancel=true;HideWorkbench();}
        base.OnFormClosing(e);
    }
    protected override bool ProcessCmdKey(ref Message message,Keys keys)
    {
        if(keys==Keys.Escape){HideWorkbench();return true;}
        return base.ProcessCmdKey(ref message,keys);
    }
    public void OpenWorkbench()
    {
        if(closing || IsDisposed)return;
        var screen=Screen.PrimaryScreen;
        OpenWorkbenchAt(tray.Anchor??new Point(screen.Bounds.Right-24,screen.Bounds.Bottom-1));
    }
    private void OpenWorkbenchAt(Point anchor)
    {
        if(closing || IsDisposed)return;
        openRequested=true;
        flyout.Open(anchor);
        UpdateBrowserPresentation();
    }
    public void HideWorkbench(){if(!closing && !IsDisposed)flyout.Hide();}
    private void UpdateBrowserPresentation()
    {
        if(closing)return;
        if(!Ready)loadingPanel.Visible=true;
        if(controller==null)return;
        controller.Bounds=surface.ClientRectangle;
        // A controller created under a hidden parent remains hidden until the
        // host explicitly changes IsVisible. The loaded DOM alone is not proof of paint.
        // https://learn.microsoft.com/dotnet/api/microsoft.web.webview2.core.corewebview2controller.isvisible
        controller.IsVisible=Ready && Visible && WindowState!=FormWindowState.Minimized;
        if(controller.IsVisible)controller.NotifyParentWindowPositionChanged();
        loadingPanel.Visible=!Ready;
    }
    private void WindowVisibilityChanged()
    {
        UpdateBrowserPresentation();
        if(!Ready || closing)return;
        Send(new {type=Visible ? "panel-opened" : "panel-hidden"});
    }
    private void SetLoadingPalette()
    {
        loadingPanel.BackColor=WindowMaterial.Fallback(appearanceSettings.Skin);
        loadingPanel.ForeColor=appearanceSettings.Skin=="studio" ? Color.Gainsboro : Color.FromArgb(36,47,58);
    }
    protected override void WndProc(ref Message message)
    {
        base.WndProc(ref message);
        if((message.Msg==0x001A || message.Msg==0x031A) && !closing && controller!=null)
        {
            backdrop=WindowMaterial.Apply(this,surface,controller,appearanceSettings);
            PushState();
        }
    }
    public void RequestExit()
    {
        if(closing || IsDisposed)return;
        exitRequested=true;Close();
    }
    private static void ConfigureBrowserSettings(CoreWebView2Settings settings)
    {
        settings.AreDefaultContextMenusEnabled=false;
        settings.IsStatusBarEnabled=false;
        settings.AreDevToolsEnabled=false;
        settings.AreHostObjectsAllowed=false;
        settings.IsGeneralAutofillEnabled=false;
        settings.IsPasswordAutosaveEnabled=false;
    }
    private static string DescribeInitializationFailure(Exception error) => error is WebView2RuntimeNotFoundException
        ? "Microsoft WebView2 Runtime 不可用。\r\n请运行包内 MicrosoftEdgeWebview2Setup.exe 安装或修复系统共享运行库，完成后重新打开。"
        : "桌面界面初始化失败："+error.Message+"\r\n请检查发行包是否完整解压，或重新安装本版本。";
    private void ApplyAutomaticMatch(AutomaticMatchResult result)
    {
        if(closing)return;
        UpdatePlayer();
        if(closing || result.MediaRevision!=mediaRevision || result.Title!=sample.Title || result.EpisodeNumber!=sample.EpisodeNumber)return;
        CommentCount=result.Comments.Length;commentSourceTitle=result.SourceTitle;commentSourceAutomaticFollow=false;CommentsLoaded?.Invoke(result.Comments);
    }
    private void OnAutomaticState(AutomaticMatchStatus status)
    {
        if(closing)return;
        if(matchOperation!=automaticMatcher.OperationId){matchOperation=automaticMatcher.OperationId;presentationTicket++;}
        string message=status.State=="matching" && !status.Message.StartsWith("搜索弹幕源",StringComparison.Ordinal) ? "搜索弹幕源" : status.Message;
        overlay.SetStatus(presentationTicket,status.State,message);PushState();
    }
    private void QueuePlayerUpdate()
    {
        if(closing || IsDisposed || !IsHandleCreated || Interlocked.Exchange(ref playerUpdateQueued,1)!=0) return;
        try { BeginInvoke(new Action(DrainPlayerUpdate)); }
        catch(InvalidOperationException) { Interlocked.Exchange(ref playerUpdateQueued,0); }
    }
    private void DrainPlayerUpdate()
    {
        Interlocked.Exchange(ref playerUpdateQueued,0);
        if(closing || IsDisposed) return;
        UpdatePlayer(); PushState();
    }
    private void UpdatePlayer()
    {
        sample=probe.Latest; double now=Monotonic.Now;
        bool changed=mediaEpoch.Observe(sample,now);
        if(!changed && commentSourceAutomaticFollow && !mediaEpoch.AllowsAutomaticSource(commentSourceTitle))
        {
            if(manualCommentRevision==revision)
            {CommentCount=0;commentSourceTitle="";commentSourceAutomaticFollow=false;CommentsLoaded?.Invoke(Array.Empty<Comment>());}
            else {mediaEpoch.Separate();changed=true;}
        }
        string media=mediaEpoch.Key;
        if (changed)
        {
            mediaRevision++;
            overlay.SetStatus(++presentationTicket,"waiting","");
            sync.BeginMediaEpoch(now);
            pending.Cancel(); revision++; CommentCount=0; commentSourceTitle=""; commentSourceAutomaticFollow=false; overlay.SetComments(Array.Empty<Comment>());
        }
        bool identified=sample.Window!=null && !string.IsNullOrWhiteSpace(sample.Title);
        sync.Observe(identified ? sample.PositionMs : null,identified ? sample.Playing : null,sample.StampMs,now,media,sample.PositionResolutionMs,identified ? sample.PlaybackRate : null,sample.PlaybackBlocked); sync.Tick(now);
        var video=identified ? sample.Window : null;
        overlay.Update(video,sync.At(now),sync.Running,sync.SeekRevision,sync.Mode=="automatic",sync.LastProofMs,sync.Mode is "automatic" or "manual",sync.Rate);
        if(video!=null && toolbarProbe==null && OperatingSystem.IsWindowsVersionAtLeast(10,0,19041))
        {
            toolbarProbe=new PlayerProbe(root,toolbar:true);
            toolbarTimer.Tick+=(_,_)=>UpdateToolbar();
            toolbarTimer.Start();
        }
        automaticMatcher?.Observe(apiBase,identified && (localApi==null || apiBase.Length>0) ? sample.Title : "",sample.EpisodeNumber,mediaRevision,video);
    }
    private void UpdateToolbar()
    {
        if(closing)return;
        var current=toolbarProbe.Latest;
        var window=current.Window;
        var playback=sample.Window;
        if(current.ControlsVisible==null || window==null || playback==null || window.Handle!=playback.Handle ||
            window.ProcessId!=playback.ProcessId || Monotonic.Now-current.StampMs>250)
        {toolbar?.Hide();return;}
        if(toolbar==null)
        {
            if(current.ControlsVisible!=true)return;
            toolbar=new PlayerToolbar(EditToolbarSettings,NativeWindows.ClientAreaAnimations ? PlayerToolbar.ExitFadeMs : 0);
            toolbar.Observe(Settings);
        }
        toolbar.Update(window,current.ControlsVisible,(long)Monotonic.Now);
    }
    private void PersistSettings(DanmakuSettings settings)
    {
        settings.Validate();
        try
        {
            string temp=preferences+".tmp";File.WriteAllText(temp,SettingsPreferences.Serialize(settings));File.Move(temp,preferences,true);
        }
        catch(Exception storageError) when(storageError is IOException or UnauthorizedAccessException)
        {throw new InvalidOperationException("显示偏好保存失败，本次设置未应用。");}
    }
    private void AcceptSettings(DanmakuSettings settings)
    {
        toolbarPreview=false;Settings=settings;settingsRevision++;Failure="";
        SettingsUpdated?.Invoke(settings);toolbar?.Observe(settings);
    }
    private void EditToolbarSettings(Action<DanmakuSettings> edit,bool commit)
    {
        if(closing)return;
        if(edit==null)
        {
            if(toolbarPreview){toolbarPreview=false;overlay.SetSettings(Settings);toolbar?.Observe(Settings);}
            return;
        }
        var next=Settings.Copy();edit(next);next.Validate();
        if(!commit){toolbarPreview=true;overlay.SetSettings(next);return;}
        try{PersistSettings(next);}
        catch(InvalidOperationException failure)
        {
            toolbarPreview=false;overlay.SetSettings(Settings);toolbar?.Observe(Settings);
            Failure=failure.Message;tray.ShowFailure(Failure);PushState();return;
        }
        AcceptSettings(next);PushState();
    }
    private void OnNavigationStarting(object sender,CoreWebView2NavigationStartingEventArgs e)
    {
        if (!IsAppSource(e.Uri)) { e.Cancel=true; return; }
        // NavigationStarting excludes fragment changes, but includes same-origin document reloads.
        // https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/navigation-events
        if(manualNoticeTicket>0 && manualNoticeTicket==presentationTicket)
            overlay.SetStatus(++presentationTicket,"manual","");
        manualNoticeTicket=0;
        documentEpoch++; Ready=false; UpdateBrowserPresentation(); pending.Cancel(); revision++;
    }
    private async Task InitializeAsync(string data)
    {
        try
        {
            SharedBrowserRuntime.ConfigureLoader(root);
            var browser=CoreWebView2Environment.CreateAsync(null,data,SharedBrowserRuntime.Options);
            // Browser startup does not need the optional local API to finish its handshake.
            if(localApi!=null)_=StartInitialLocalApiAsync();
            var env=await browser;
            if (closing) return;
            controller=await CreateBrowserControllerAsync(env);
            if (closing) { controller.Close(); return; }
            backdrop=WindowMaterial.Apply(this,surface,controller,appearanceSettings);
            UpdateBrowserPresentation();
            core=controller.CoreWebView2;
            ConfigureBrowserSettings(core.Settings);
            core.SetVirtualHostNameToFolderMapping("danmu.local",Path.Combine(root,"ui","dist"),CoreWebView2HostResourceAccessKind.DenyCors);
            core.NavigationStarting+=OnNavigationStarting;
            core.FrameNavigationStarting+=(_,e)=>e.Cancel=true;
            core.NewWindowRequested+=(_,e)=>e.Handled=true;
            core.PermissionRequested+=(_,e)=>e.State=CoreWebView2PermissionState.Deny;
            core.DownloadStarting+=(_,e)=>e.Cancel=true;
            core.WebMessageReceived+=OnMessage;
            core.Navigate("https://danmu.local/index.html");
            timer.Start();
        }
        catch (Exception ex) { Failure=DescribeInitializationFailure(ex); if(!SuppressErrorDialogs)MessageBox.Show(Failure,"爆米花弹幕助手",MessageBoxButtons.OK,MessageBoxIcon.Error); RequestExit(); }
    }
    private async Task<CoreWebView2Controller> CreateBrowserControllerAsync(CoreWebView2Environment env)
    {
        try
        {
            var options=env.CreateCoreWebView2ControllerOptions();
            options.DefaultBackgroundColor=WindowMaterial.Fallback(appearanceSettings.Skin);
            return await env.CreateCoreWebView2ControllerAsync(surface.Handle,options);
        }
        catch(NotImplementedException) when(!closing)
        {
            // Older supported Evergreen runtimes may not expose controller options.
            return await env.CreateCoreWebView2ControllerAsync(surface.Handle);
        }
    }
    private async Task StartInitialLocalApiAsync()
    {
        try
        {
            var selection=EmbeddedApiSources.Load(localSourcesFile);
            if(selection.Notice.Length>0)Failure=selection.Notice;
            await localApi.StartAsync(selection.Sources);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            if(!closing){Failure="本机弹幕服务无法启动，请在更多设置中重试。";PushState();}
        }
    }
    public static bool IsAppSource(string source) => Uri.TryCreate(source,UriKind.Absolute,out var uri) && uri.Scheme=="https" && uri.Host=="danmu.local" && uri.IsDefaultPort && string.IsNullOrEmpty(uri.UserInfo);
    private void Send(object message)
    {
        if (!closing && core!=null && IsAppSource(core.Source)) core.PostWebMessageAsJson(JsonSerializer.Serialize(message,Json));
    }
    private void PushState()
    {
        tray?.Update(sample.Title,sample.EpisodeNumber,commentSourceTitle,CommentCount);
        if (!Ready || closing) return;
        long sequence=++stateSequence;
        double now=Monotonic.Now; sync.Tick(now);
        Send(new { type="state", sequence, data=new { settings=Settings,settingsRevision,
            player=PlaybackSnapshot.Capture(sample,sync,now,sequence,mediaRevision),
            commentCount=CommentCount, notice=Failure,automaticMatch=automaticMatcher?.Status,localApi=localApi?.View,appearance=Appearance,update=updater.View } });
    }
    private void QueueUpdateState()
    {
        if(closing || IsDisposed || !IsHandleCreated)return;
        try{BeginInvoke(new Action(()=>{if(!closing)PushState();}));}catch(InvalidOperationException){}
    }
    private void QueueLocalApiUpdate()
    {
        if(closing || IsDisposed || !IsHandleCreated)return;
        try{BeginInvoke(new Action(()=>
        {
            if(closing)return;
            string next=localApi.ApiBase;
            if(apiBase!=next)
            {
                pending.Cancel();revision++;automaticMatcher.Suspend();apiBase=next;
                CommentCount=0;commentSourceTitle="";commentSourceAutomaticFollow=false;CommentsLoaded?.Invoke(Array.Empty<Comment>());
            }
            UpdatePlayer();PushState();
        }));}catch(InvalidOperationException){}
    }
    private async void OnMessage(object sender,CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!IsAppSource(e.Source) || closing) return;
        long epoch=documentEpoch;
        string id="", type="", commandCode="command-failed";
        long requestNoticeTicket=0;
        int manualRequestRevision=-1;
        bool settingsCommitted=false,appearanceCommitted=false;
        try
        {
            string raw=e.WebMessageAsJson;
            if (raw.Length>65536) throw new ArgumentException("消息过大。");
            using var doc=JsonDocument.Parse(raw);
            var msg=doc.RootElement;
            id=msg.GetProperty("id").GetString()??"";
            if (id.Length is <1 or >64 || msg.GetProperty("v").GetInt32()!=1) throw new ArgumentException("不支持的消息协议。");
            type=msg.GetProperty("type").GetString()??"";
            var payload=msg.GetProperty("payload");
            object result;
            if (type=="hello") { Ready=true; UpdateBrowserPresentation(); updater.StartAutomatic(); result=new { apiBase, apiSaved=localApi==null && apiBase.Length>0 && apiBase==savedApiBase,apiNotice, settings=Settings, settingsRevision, stateSequence, protocolVersion=1, capabilities=localApi==null ? new[] { "media-context-v1","automatic-match-v1","desktop-lifecycle-v1","tray-flyout-v1","tray-view-size-v1","api-persistence-v1","appearance-v1","github-release-notice-v1","player-launch-v1" } : new[] { "media-context-v1","automatic-match-v1","desktop-lifecycle-v1","tray-flyout-v1","tray-view-size-v1","api-persistence-v1","embedded-api-v1","appearance-v1","github-release-notice-v1","player-launch-v1" },localApi=localApi?.View,appearance=Appearance,update=updater.View }; }
            else if (type=="get-settings") result=new { settings=Settings,settingsRevision };
            else if(type is "get-update" or "set-update-preferences" or "check-update" or "cancel-update" or "open-update-page")
            {
                commandCode="update-command-failed";
                bool write=type=="set-update-preferences";
                if(payload.ValueKind!=JsonValueKind.Object || (!write && payload.EnumerateObject().Any()))throw new ArgumentException("更新命令参数无效。");
                if(write)result=updater.SetPreferences(payload);
                else if(type=="check-update")result=await updater.CheckAsync();
                else if(type=="cancel-update"){updater.Cancel();result=updater.View;}
                else if(type=="open-update-page")
                {System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(updater.ReleasePage.AbsoluteUri){UseShellExecute=true});result=new{opened=true};}
                else result=updater.View;
            }
            else if(type is "get-appearance" or "set-appearance")
            {
                if(type=="set-appearance")
                {
                    var next=AppearancePreferences.Parse(payload);
                    try{AppearancePreferences.Save(appearancePreferences,next);}
                    catch(Exception storageError) when(storageError is IOException or UnauthorizedAccessException)
                    {throw new InvalidOperationException("外观保存失败，本次设置未应用。");}
                    appearanceCommitted=true;appearanceSettings=next;appearanceRevision++;appearanceNotice="";
                    SetLoadingPalette();
                    backdrop=WindowMaterial.Apply(this,surface,controller,appearanceSettings);
                }
                else if(payload.ValueKind!=JsonValueKind.Object || payload.EnumerateObject().Any())throw new ArgumentException("读取外观参数无效。");
                result=Appearance;
            }
            else if(type is "get-local-api" or "set-local-sources")
            {
                if(localApi==null)throw new InvalidOperationException("此版本不包含本机弹幕服务。");
                bool write=type=="set-local-sources";
                if(payload.ValueKind!=JsonValueKind.Object || payload.EnumerateObject().Count()!=(write ? 1 : 0))throw new ArgumentException("弹幕源设置格式无效。");
                if(write)
                {
                    if(localSourcesChanging)throw new InvalidOperationException("正在应用弹幕源，请稍候。");
                    string[] sources=EmbeddedApiSources.Validate(payload.GetProperty("sources").Deserialize<string[]>());
                    try{EmbeddedApiSources.Save(localSourcesFile,sources);}
                    catch(Exception storageError) when(storageError is IOException or UnauthorizedAccessException){throw new InvalidOperationException("弹幕源保存失败，原设置未更改。");}
                    localSourcesChanging=true;
                    try
                    {
                        pending.Cancel();revision++;automaticMatcher.Suspend();apiBase="";CommentCount=0;commentSourceTitle="";commentSourceAutomaticFollow=false;CommentsLoaded?.Invoke(Array.Empty<Comment>());
                        await localApi.StartAsync(sources);if(closing)return;apiBase=localApi.ApiBase;UpdatePlayer();
                    }
                    finally{localSourcesChanging=false;}
                }
                result=localApi.View;
            }
            else if (type is "get-startup" or "set-startup")
            {
                bool write=type=="set-startup";
                if(payload.ValueKind!=JsonValueKind.Object || payload.EnumerateObject().Count()!=(write ? 1 : 0) ||
                    (write && (!payload.TryGetProperty("enabled",out var flag) || flag.ValueKind is not (JsonValueKind.True or JsonValueKind.False))))
                    throw new ArgumentException("开机启动设置格式无效。");
                result=new {enabled=write ? startup.SetEnabled(payload.GetProperty("enabled").GetBoolean()) : startup.Enabled};
            }
            else if (type is "get-player-launch" or "set-player-launch")
            {
                bool write=type=="set-player-launch";
                if(payload.ValueKind!=JsonValueKind.Object || payload.EnumerateObject().Count()!=(write ? 1 : 0) ||
                    (write && (!payload.TryGetProperty("enabled",out var flag) || flag.ValueKind is not (JsonValueKind.True or JsonValueKind.False))))
                    throw new ArgumentException("随爆米花启动设置格式无效。");
                result=new {enabled=write ? playerLaunch.SetEnabled(payload.GetProperty("enabled").GetBoolean()) : playerLaunch.Enabled};
            }
            else if (type is "configure-api" or "save-api")
            {
                if(localApi!=null)throw new InvalidOperationException("includeAPI 版本自动连接本机服务，无需设置 API 地址。");
                if(payload.ValueKind!=JsonValueKind.Object || payload.EnumerateObject().Count()!=1 ||
                    !payload.TryGetProperty("apiBase",out var address) || address.ValueKind!=JsonValueKind.String)
                    throw new ArgumentException("弹幕服务设置格式无效。");
                bool save=type=="save-api";
                string text=address.GetString()??"";
                string requestedBase=save && string.IsNullOrWhiteSpace(text) ? "" : ApiClient.NormalizeBase(text);
                if(save)
                {
                    try{ApiPreferences.Save(apiPreferences,requestedBase);}
                    catch(Exception storageError) when(storageError is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
                    {throw new InvalidOperationException("API 地址保存失败，原设置未更改，请重试。");}
                    savedApiBase=requestedBase;apiNotice="";
                }
                if(requestedBase!=apiBase)
                {
                    pending.Cancel();revision++;apiBase=requestedBase;CommentCount=0;commentSourceTitle="";commentSourceAutomaticFollow=false;CommentsLoaded?.Invoke(Array.Empty<Comment>());
                }
                UpdatePlayer();result=save ? (object)new {apiBase,saved=apiBase.Length>0} : new {configured=true};
            }
            else if(type=="set-tray-view")
            {
                string view=TrayViewSize.Parse(payload);var size=TrayViewSize.Desired(view,localApi!=null);
                flyout.SetView(view,localApi!=null);result=new{view,width=size.Width,height=size.Height};
            }
            else if (type=="update-settings")
            {
                var settings=payload.GetProperty("settings").Deserialize<DanmakuSettings>(Json)??throw new ArgumentException("缺少设置。");
                PersistSettings(settings);
                settingsCommitted=true;AcceptSettings(settings);
                result=Settings;
            }
            else if (type=="manual-clock")
            {
                double position=payload.GetProperty("positionMs").GetDouble(); bool playing=payload.GetProperty("playing").GetBoolean();
                if (!double.IsFinite(position) || position<0 || position>86400000) throw new ArgumentException("无效时间。");
                ManualClockUpdated?.Invoke(position,playing); result=new { positionMs=position, playing };
            }
            else if (type=="cancel") { automaticMatcher?.Suspend();pending.Cancel(); revision++; result=new { cancelled=true }; }
            else if (type=="hide")
            {
                if(payload.ValueKind!=JsonValueKind.Object || payload.EnumerateObject().Any())throw new ArgumentException("收起面板参数无效。");
                BeginInvoke(new Action(HideWorkbench));result=new {hidden=true};
            }
            else if (type=="close") { BeginInvoke(new Action(RequestExit)); result=new { closing=true }; }
            else if (type is "search" or "episodes" or "comments")
            {
                string requestedBase=ApiClient.NormalizeBase(payload.GetProperty("apiBase").GetString()??"");
                if(localApi!=null && (localApi.View.State!="ready" || requestedBase!=localApi.ApiBase || requestedBase!=apiBase))throw new InvalidOperationException("本机弹幕服务尚未就绪或连接已更新，请稍后重试。");
                string value=payload.GetProperty("value").GetString()??"";
                string requestedSource="";
                if(type=="comments" && payload.TryGetProperty("sourceTitle",out var label))
                {
                    if(label.ValueKind!=JsonValueKind.String || (label.GetString()??"").Length>500)throw new ArgumentException("来源名称无效。");
                    requestedSource=label.GetString()??"";
                }
                bool automaticFollow=false;
                if(type!="comments" && payload.TryGetProperty("automaticFollow",out _))throw new ArgumentException("自动跟随标记无效。");
                if(type=="comments" && payload.TryGetProperty("automaticFollow",out var follow))
                {
                    if(follow.ValueKind!=JsonValueKind.True || string.IsNullOrWhiteSpace(requestedSource))throw new ArgumentException("自动跟随来源无效。");
                    automaticFollow=true;
                }
                void CheckAutomaticSource()
                {
                    if(automaticFollow && !mediaEpoch.AllowsAutomaticSource(requestedSource))
                    {commandCode="season-conflict";throw new InvalidOperationException("播放器季数与弹幕来源不一致，请手动核对来源。");}
                }
                if (string.IsNullOrWhiteSpace(value) || value.Length>500) throw new ArgumentException("请求内容为空或过长。");
                bool playerSearch=type=="search" && payload.TryGetProperty("expectedMediaRevision",out _);
                long expectedMediaRevision=0;
                if ((type=="comments" || playerSearch) && (!payload.TryGetProperty("expectedMediaRevision",out var expected) || expected.ValueKind!=JsonValueKind.Number || !expected.TryGetInt64(out expectedMediaRevision) || expectedMediaRevision<0 || expectedMediaRevision>9007199254740991L))
                {
                    commandCode="media-context-required";
                    throw new ArgumentException("弹幕请求缺少有效的媒体版本，请重新打开新版工作台。");
                }
                UpdatePlayer();
                if ((type=="comments" || playerSearch) && expectedMediaRevision!=mediaRevision)
                {
                    commandCode="media-changed"; PushState();
                    throw new InvalidOperationException("播放器已切换，请核对分集并重新加载弹幕。");
                }
                CheckAutomaticSource();
                automaticMatcher?.Suspend();
                requestNoticeTicket=++presentationTicket;
                manualNoticeTicket=requestNoticeTicket;
                overlay.SetStatus(requestNoticeTicket,type=="search" ? "matching" : "loading",type=="search" ? "搜索弹幕源" : "已发现弹幕，进行装载");
                apiBase=requestedBase;
                pending.Cancel(); pending.Dispose(); pending=new(); int current=++revision;
                if(type=="comments" && !automaticFollow)manualRequestRevision=manualCommentRevision=current;
                var stop=pending.Token;
                var window=playerSearch && value==sample.Title && SeriesIdentity.Parse(sample.Title).Season==0 ? sample.Window : null;
                System.Text.Json.Nodes.JsonObject body=null;
                if(window!=null)
                {
                    var identity=await BmhSeriesSearch.ResolveForPlayerAsync(window,sample.EpisodeNumber,stop);
                    CheckPlayerSearch(current,window);
                    if(identity!=null)
                    {
                        string query=identity.SearchQueries()[0];
                        try {body=BmhSeriesSearch.SeasonSources(await api.FetchAsync(requestedBase,"search",query,stop),identity);}
                        catch(InvalidOperationException error) when(error is not (ApiRateLimitException or ApiAuthenticationException)){}
                        CheckPlayerSearch(current,window);
                    }
                }
                body??=await api.FetchAsync(requestedBase,type,value,stop);
                if (closing || current!=revision) throw new OperationCanceledException();
                UpdatePlayer();
                if (closing || current!=revision) throw new OperationCanceledException();
                CheckAutomaticSource();
                if(window!=null)CheckPlayerSearch(current,window);
                if (type=="comments")
                {
                    var comments=await Task.Run(()=>ApiClient.ParseComments(body));
                    if (closing || current!=revision) throw new OperationCanceledException();
                    UpdatePlayer();
                    if (closing || current!=revision) throw new OperationCanceledException();
                    CheckAutomaticSource();
                    CommentCount=comments.Length;commentSourceTitle=string.IsNullOrWhiteSpace(requestedSource) ? "手动选择的来源" : requestedSource;commentSourceAutomaticFollow=automaticFollow; CommentsLoaded?.Invoke(comments);
                    overlay.SetStatus(requestNoticeTicket,comments.Length>0 ? "loaded" : "failed",comments.Length>0 ? "已发现弹幕，进行装载" : "未找到弹幕，可手动搜索或换源");
                    result=new { count=CommentCount, duration=body["videoDuration"]?.DeepClone() };
                }
                else {result=body;overlay.SetStatus(requestNoticeTicket,"manual","");}
            }
            else throw new ArgumentException("不支持的命令。");
            if(requestNoticeTicket>0 && manualNoticeTicket==requestNoticeTicket)manualNoticeTicket=0;
            if (epoch!=documentEpoch || closing)return;
            Send(new { type="response", id, ok=true, data=result, settingsRevision }); PushState();
        }
        catch (Exception ex)
        {
            if(requestNoticeTicket>0 && manualNoticeTicket==requestNoticeTicket)manualNoticeTicket=0;
            if (epoch!=documentEpoch) return;
            string error=ex is OperationCanceledException ? "请求已取消。" : ex is JsonException or KeyNotFoundException or InvalidOperationException or ArgumentException ? ex.Message : "操作失败，请重试。";
            if (!string.IsNullOrEmpty(apiBase)) error=error.Replace(apiBase,"[API 地址]",StringComparison.OrdinalIgnoreCase);
            if(requestNoticeTicket>0 && requestNoticeTicket==presentationTicket)overlay.SetStatus(requestNoticeTicket,"failed",error);
            string code=type=="update-settings" ? settingsCommitted ? "settings-outcome-unknown" : "settings-not-applied" : type=="set-appearance" ? appearanceCommitted ? "appearance-outcome-unknown" : "appearance-not-applied" : commandCode;
            Send(new { type="response", id, ok=false, error, code });
        }
        finally {if(manualRequestRevision>=0 && manualCommentRevision==manualRequestRevision)manualCommentRevision=-1;}
    }

    private void CheckPlayerSearch(int current,VideoWindow window)
    {
        if(closing || current!=revision)throw new OperationCanceledException();
        UpdatePlayer();
        var observed=sample.Window;
        if(current!=revision || observed==null || observed.Handle!=window.Handle || observed.ProcessId!=window.ProcessId || observed.Title!=window.Title)
            throw new OperationCanceledException();
    }
}
