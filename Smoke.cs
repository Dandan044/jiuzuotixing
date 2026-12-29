using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
namespace Stand {
 internal sealed partial class ReminderApp {
    ReminderApp() { path=Path.GetFullPath("smoke-plan.xml"); }
    static void Require(bool valid,string name) {
        if(!valid)throw new Exception("Failed: "+name);
        Console.WriteLine("PASS "+name);
    }
    static void Click(Window w,string name) {
        UI.Btn(w,name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    [STAThread] internal static int SmokeMain() {
        var app=new ReminderApp();
        using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset)){
            app.activate=signal;
            try {
                var now=DateTime.Now;
                int start=(now.Hour*60+now.Minute+1380)%1440;
                new Plan{Days=127,Rest=false,Start=start,End=(start+480)%1440}.Save(app.path);
                app.Init(true);
                app.editor.W.Opacity=0;
                app.editor.W.ShowActivated=false;
                app.editor.W.Show();
                Require(app.editor.W.IsVisible && app.tray.Visible,"settings and tray");
                Click(app.editor.W,"M30");
                Click(app.editor.W,"Save");
                Require(!app.editor.W.IsVisible && Plan.Read(app.path).Minutes==30,"save and hide");
                var first=app.schedule.Due.Start;
                app.editor.W.Show(); app.editor.W.Close();
                app.editor.W.Show(); Click(app.editor.W,"Save");
                Require(app.schedule.Due.Start==first,"reopen and save unchanged settings");
                var restart=new Schedule(Plan.Read(app.path),DateTime.Now);
                restart.Restore(app.TimerPath,File.GetLastWriteTime(app.path),DateTime.Now);
                Require(restart.Due.Start==first,"read persisted deadline");
                app.ShowToast(true,false,DateTime.MaxValue);
                Click(app.popup,"Later");
                Require(app.schedule.Due.Start==first && app.popup==null,"preview isolation");
                app.schedule.Due=new Span(DateTime.Now.AddMilliseconds(250),now.AddHours(1));
                var check=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(2100)};
                int status=1;
                check.Tick+=delegate{
                    check.Stop();
                    try{
                        Require(app.popup!=null && app.popup.IsVisible && !app.preview,"automatic popup");
                        Click(app.popup,"Later");
                        Require(app.popup==null && Math.Abs((app.schedule.Due.Start-DateTime.Now).TotalSeconds-300)<2,"snooze");
                        app.hour.PerformClick();
                        Require(app.schedule.PausedUntil>DateTime.Now.AddMinutes(59),"tray pause");
                        app.Pause(DateTime.MinValue);
                        Require(Math.Abs((app.schedule.Due.Start-DateTime.Now).TotalMinutes-30)<0.1,"resume");
                        app.editor.W.Show();
                        app.editor.W.Close();
                        Require(!app.editor.W.IsVisible && app.tray.Visible,"close to tray");
                        status=0;
                    } catch(Exception ex) { Console.WriteLine(ex); }
                    finally {app.closing=true;app.Shutdown();}
                };
                check.Start();app.Run();return status;
            } catch(Exception ex){ Console.WriteLine(ex);return 1; }
            finally {app.DisposeTray();}
        }
    }
 }
 class Smoke {
    [STAThread] static int Main(){return ReminderApp.SmokeMain();}
 }
}
