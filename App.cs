using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using System.Reflection;
using System.Media;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

[assembly: AssemblyTitle("起身啦")]
[assembly: AssemblyDescription("按工作时段提醒起身活动")]
[assembly: AssemblyVersion("1.1.0.0")]

namespace Stand {
 internal sealed partial class ReminderApp : Application {
    const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ValueName="StandUpReminder";
    readonly string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"StandUpReminder","settings.xml");
    readonly string command="\""+Assembly.GetExecutingAssembly().Location+"\" /tray";
    string TimerPath { get { return Path.ChangeExtension(path,"timer.xml"); } }
    DateTime writtenDue, writtenPause, retryAfter;
    void StoreTimer() {
        if(writtenDue==schedule.Due.Start && writtenPause==schedule.PausedUntil) return;
        if(DateTime.Now<retryAfter)return;
        try {
            schedule.WriteState(TimerPath);
            writtenDue=schedule.Due.Start;writtenPause=schedule.PausedUntil;
        } catch { retryAfter=DateTime.Now.AddMinutes(1); }
    }
    Editor editor;
    Schedule schedule;
    Forms.NotifyIcon tray;
    Forms.ContextMenuStrip menu;
    Forms.ToolStripItem state, resume, hour, today;
    System.Drawing.Icon icon;
    DispatcherTimer timer;
    Window popup;
    DateTime expires, popupEnd;
    bool preview, closing, locked, startup;
    int tip;
    EventWaitHandle activate;

    [STAThread]
    static void Main(string[] args) {
        bool first;
        using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\StandUpReminder_24AE4F12",out first)) {
            bool quiet=Array.IndexOf(args,"/tray")>=0;
            if(!first){if(!quiet)signal.Set();return;}
            var app=new ReminderApp();
            try {
                app.activate=signal;
                app.Init(quiet);
                app.Run();
            } catch(Exception ex) {
                MessageBox.Show("程序遇到了问题，请重新打开。\n"+ex.Message,"起身啦",MessageBoxButton.OK,MessageBoxImage.Warning);
            } finally {app.DisposeTray();}
        }
    }
    void Init(bool quiet) {
        ShutdownMode=ShutdownMode.OnExplicitShutdown;
        Plan plan;
        bool bad=false;
        try{plan=Plan.Read(path);}catch{plan=new Plan();bad=true;}
        try{using(var key=Registry.CurrentUser.OpenSubKey(RunKey))startup=key!=null && string.Equals(key.GetValue(ValueName) as string,command,StringComparison.OrdinalIgnoreCase);}catch{startup=false;}
        DateTime now=DateTime.Now;
        schedule=new Schedule(plan,now);
        if(!bad) {
            try {schedule.Restore(TimerPath,File.GetLastWriteTime(path),now);} catch {}
            StoreTimer();
        }
        editor=new Editor();MainWindow=editor.W;
        editor.Fill(plan,startup);
        editor.Commit=Commit;
        editor.Hide=HideEditor;
        editor.Preview=sound=>{if(popup==null||preview)ShowToast(true,sound,DateTime.MaxValue);else popup.Activate();};
        editor.W.Closing+=(o,e)=>{
            if(closing)return;
            e.Cancel=true;
            if(editor.Dirty) {
                var choice=MessageBox.Show(editor.W,"是否保存这次修改？","起身啦",MessageBoxButton.YesNoCancel,MessageBoxImage.Question);
                if(choice==MessageBoxResult.Cancel || (choice==MessageBoxResult.Yes && !editor.Save()))return;
                if(choice==MessageBoxResult.No) editor.Fill(schedule.Plan,startup);
            }
            HideEditor();
        };
        CreateTray();
        timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
        timer.Tick+=delegate{Pulse();};
        timer.Start();
        SystemEvents.SessionSwitch+=SessionChanged;
        SystemEvents.PowerModeChanged+=PowerChanged;
        if(bad)editor.Message("无法读取上次设置，已暂用默认值，请检查后保存。");
        if(!quiet||bad)OpenEditor();
    }
    void SetStartup(bool on) {
        using(var key=Registry.CurrentUser.CreateSubKey(RunKey)) {
            if(on)key.SetValue(ValueName,command,RegistryValueKind.String);
            else key.DeleteValue(ValueName,false);
        }
    }
    bool Commit(Plan plan,bool autostart) {
        bool changed=autostart!=startup;
        if(changed) {
            try{SetStartup(autostart);}catch{editor.Message("无法更改登录启动设置，请检查 Windows 权限。");return false;}
        }
        try{plan.Save(path);}
        catch{
            if(changed)try{SetStartup(startup);}catch{editor.Message("保存失败，请在 Windows 启动应用中核对登录启动项。");return false;}
            editor.Message("设置未保存，请检查本地应用数据目录的写入权限。");return false;
        }
        startup=autostart;
        bool reset=!schedule.Plan.SameTime(plan);
        schedule.Plan=plan;
        if(reset){schedule.Reset(DateTime.Now,false);writtenDue=DateTime.MinValue;CloseToast();}
        UpdateTray(DateTime.Now);
        return true;
    }
    void HideEditor() {
        if(preview)CloseToast();
        editor.W.Hide();
    }
    void OpenEditor() {
        editor.Refresh(schedule,DateTime.Now);
        editor.W.WindowState=WindowState.Normal;
        editor.W.Show();editor.W.Activate();
    }
    void CreateTray() {
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Stand.ico"))
            icon=new System.Drawing.Icon(stream,32,32);
        menu=new Forms.ContextMenuStrip();
        menu.Font=new System.Drawing.Font("Microsoft YaHei UI",9f);
        state=menu.Items.Add("下次提醒");state.Enabled=false;
        menu.Items.Add("打开设置",null,delegate{OpenEditor();});
        menu.Items.Add(new Forms.ToolStripSeparator());
        resume=menu.Items.Add("恢复提醒",null,delegate{Pause(DateTime.MinValue);});
        hour=menu.Items.Add("暂停 1 小时",null,delegate{Pause(DateTime.Now.AddHours(1));});
        today=menu.Items.Add("今天不再提醒",null,delegate{Pause(DateTime.Today.AddDays(1));});
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出起身啦",null,delegate{Quit();});
        menu.Opening+=delegate{UpdateTray(DateTime.Now);};
        tray=new Forms.NotifyIcon{Icon=icon,ContextMenuStrip=menu,Text="起身啦",Visible=true};
        tray.MouseClick+=(o,e)=>{if(e.Button==Forms.MouseButtons.Left)OpenEditor();};
        UpdateTray(DateTime.Now);
    }
    void UpdateTray(DateTime now) {
        StoreTimer();
        bool paused=now<schedule.PausedUntil;
        string label=paused?"暂停至 "+UI.When(now,schedule.PausedUntil):"下次提醒 "+UI.When(now,schedule.Due.Start);
        if(state.Text!=label) {state.Text=label;tray.Text="起身啦 · "+label;}
        resume.Visible=paused; hour.Visible=!paused; today.Visible=!paused;
    }
    void Pause(DateTime until) {
        DateTime now=DateTime.Now;
        CloseToast();
        schedule.Pause(now,until);UpdateTray(now);
        if(editor.W.IsVisible)editor.Refresh(schedule,now);
    }
    void CloseToast() {
        if(popup!=null)popup.Close();
    }
    void ShowToast(bool test,bool sound,DateTime end) {
        CloseToast();
        preview=test;
        var w=UI.Toast(test,test?0:tip++);
        popup=w;popupEnd=end;
        expires=DateTime.Now.AddSeconds(test?30:45);
        w.Closed+=delegate{if(popup==w)popup=null;};
        UI.Btn(w,"Dismiss").Click+=delegate{w.Close();};
        UI.Btn(w,"Later").Click+=delegate{
            if(!test && DateTime.Now<end) {
                schedule.Reset(DateTime.Now,true);UpdateTray(DateTime.Now);
            }
            w.Close();
        };
        UI.Btn(w,"Done").Click+=delegate{w.Close();};
        w.Show();
        if(sound)try{SystemSounds.Asterisk.Play();}catch{}
    }
    void SessionChanged(object sender,SessionSwitchEventArgs args) {
        bool stop=args.Reason==SessionSwitchReason.SessionLock||args.Reason==SessionSwitchReason.RemoteDisconnect||args.Reason==SessionSwitchReason.ConsoleDisconnect;
        bool start=args.Reason==SessionSwitchReason.SessionUnlock||args.Reason==SessionSwitchReason.RemoteConnect||args.Reason==SessionSwitchReason.ConsoleConnect;
        if(stop||start) Dispatcher.BeginInvoke(new Action(delegate{locked=stop;CloseToast();if(start)schedule.Resume(DateTime.Now);}));
    }
    void PowerChanged(object sender,PowerModeChangedEventArgs args) {
        if(args.Mode==PowerModes.Resume)Dispatcher.BeginInvoke(new Action(delegate{CloseToast();schedule.Resume(DateTime.Now);}));
    }
    void Pulse() {
        if(activate.WaitOne(0))OpenEditor();
        if(locked)return;
        var now=DateTime.Now;
        if(popup!=null && (now>=expires || now>=popupEnd || (!preview && !schedule.Plan.Active(now)))) CloseToast();
        DateTime end=schedule.Due.End;
        if(schedule.Tick(now))ShowToast(false,schedule.Plan.Sound,end);
        UpdateTray(now);
        if(editor.W.IsVisible && editor.W.WindowState!=WindowState.Minimized)editor.Refresh(schedule,now);
    }
    void Quit() {
        if(editor.Dirty) {
            OpenEditor();
            var choice=MessageBox.Show(editor.W,"退出前保存这次修改吗？","起身啦",MessageBoxButton.YesNoCancel,MessageBoxImage.Question);
            if(choice==MessageBoxResult.Cancel || (choice==MessageBoxResult.Yes && !editor.Save()))return;
        }
        closing=true;CloseToast();Shutdown();
    }
    protected override void OnSessionEnding(SessionEndingCancelEventArgs e) {
        closing=true;base.OnSessionEnding(e);
    }
    void DisposeTray() {
        if(timer!=null)timer.Stop();
        SystemEvents.SessionSwitch-=SessionChanged;
        SystemEvents.PowerModeChanged-=PowerChanged;
        if(tray!=null){tray.Visible=false;tray.Dispose();}
        if(menu!=null)menu.Dispose();
        if(icon!=null)icon.Dispose();
    }
 }
}
