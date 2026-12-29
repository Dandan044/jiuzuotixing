using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.IO;
namespace Stand {
 class Check {
    static int tests;
    static void Assert(bool pass,string name){if(!pass) throw new Exception(name);tests++;}
    static void Shot(Window w,string name) {
        var element=(FrameworkElement)w.Content;
        var size=new Size(w.Width,w.Height);
        element.Measure(size); element.Arrange(new Rect(size)); element.UpdateLayout();
        var bitmap=new RenderTargetBitmap((int)size.Width,(int)size.Height,96,96,System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(element);
        var png=new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
        using(var f=File.Create(name+".png"))png.Save(f);
    }
    [STAThread] static int Main() {
      try {
        DateTime mon=new DateTime(2026,12,21), fri=mon.AddDays(4);
        Plan p=new Plan();
        Assert(p.Next(mon,false).Start==mon.AddHours(9.75),"start");
        Assert(p.Next(mon.AddHours(11.25),false).Start==mon.AddHours(14.25),"lunch exact");
        Assert(p.Next(mon.AddHours(13),false).Start==mon.AddHours(14.25),"lunch");
        Assert(p.Next(fri.AddHours(17.25),false).Start==mon.AddDays(7).AddHours(9.75),"weekend");
        Assert(p.Next(fri.AddHours(17.25),true).Start==fri.AddHours(17.25).AddMinutes(5),"snooze");
        Assert(p.Next(fri.AddHours(17.95),true).Start==mon.AddDays(7).AddHours(9.75),"snooze skipping weekend");
        Assert(!p.Active(mon.AddHours(12))&&!p.Active(mon.AddHours(18))&&p.Active(mon.AddHours(9))&&p.Active(mon.AddHours(13.5)),"boundaries");
        var night=new Plan{Start=22*60,End=6*60,RestStart=60,RestEnd=120};
        Assert(night.Problem()==null&&night.Active(fri.AddDays(1).AddHours(3))&&!night.Active(fri.AddDays(1).AddHours(1)),"overnight");
        Assert(night.Next(fri.AddDays(1).AddHours(0.5),false).Start==fri.AddDays(1).AddHours(2.75),"night rest");
        Assert(new Plan{Days=0}.Problem()!=null&&new Plan{Minutes=0}.Problem()!=null&&new Plan{RestEnd=10}.Problem()!=null&&new Plan{Minutes=270}.Problem()!=null,"invalid plans");
        int t;
        Assert(Plan.ParseTime("9:00",out t)&&t==540&&Plan.ParseTime("13：30",out t)&&t==810&&!Plan.ParseTime("24:00",out t),"time format");
        string path=Path.GetFullPath("testplan.xml");
        night.Save(path);p.Save(path);Assert(p.SameTime(Plan.Read(path)),"storage");
        var now=mon.AddHours(10);
        var s=new Schedule(p,now);
        for(int i=1;i<=45;i++)Assert(s.Tick(now.AddMinutes(i))==(i==45),"interval tick");
        Assert(!s.Tick(now.AddMinutes(45))&&s.Due.Start==now.AddMinutes(90),"duplicate");
        s.Pause(now,now.AddHours(1));Assert(s.Due.Start==now.AddHours(1.75),"pause");
        Assert(!s.Tick(now.AddHours(5))&&s.Due.Start==now.AddHours(5.75),"resume");
        var custom=new Plan{Start=600,End=1080,RestStart=720,RestEnd=840,Minutes=60};
        DateTime saved=fri.AddHours(14).AddMinutes(4).AddSeconds(30), goal=saved.AddHours(1);
        var live=new Schedule(custom,saved);
        for(int i=1;i<=5;i++) {
            live.Resume(saved.AddMinutes(i*4-2));
            Assert(!live.Tick(saved.AddMinutes(i*4)) && live.Due.Start==goal,"reconnect stall");
        }
        string file=Path.GetFullPath("test-timer.xml");
        live.WriteState(file);
        var restored=new Schedule(custom,saved.AddMinutes(26));
        restored.Restore(file,saved,saved.AddMinutes(26));
        Assert(restored.Due.Start==goal,"preserve deadline");
        Assert(!restored.Tick(goal.AddSeconds(-1)) && restored.Tick(goal) && !restored.Tick(goal.AddSeconds(1)),"fire after long gap once");
        var upgrade=new Schedule(custom,saved.AddMinutes(30));
        upgrade.Restore(Path.GetFullPath("not-present.xml"),saved,saved.AddMinutes(30));
        Assert(upgrade.Due.Start==goal,"recover first interval");
        live.Pause(saved,saved.AddHours(1)); live.WriteState(file);
        restored.Restore(file,saved,saved.AddMinutes(22));
        Assert(restored.PausedUntil==goal && restored.Due.Start==goal.AddHours(1),"restore pause");
        var other=new Schedule(p,saved);other.Restore(file,saved,saved);
        Assert(other.Due.Start==saved.AddMinutes(45),"discard changed plan");
        upgrade.Resume(goal.AddMinutes(2));
        Assert(upgrade.Due.Start==goal.AddMinutes(62),"expired while locked");
        var app=new Application();var editor=new Editor();
        editor.Fill(custom,false);
        var fixedTime=new Schedule(custom,saved);
        editor.Refresh(fixedTime,saved.AddSeconds(1));
        Assert(UI.Label(editor.W,"Sub").Text=="还有 59 分 59 秒","seconds visible");
        editor.Refresh(fixedTime,saved.AddMinutes(21).AddSeconds(10));
        Assert(UI.Label(editor.W,"Sub").Text=="还有 38 分 50 秒" && UI.Label(editor.W,"Due").Text=="15:04","view reopened");
        Shot(editor.W,"updated");
        ((TextBox)editor.W.FindName("Minutes")).Text="45";
        editor.Refresh(fixedTime,saved.AddMinutes(24));
        Assert(UI.Label(editor.W,"Sub").Text.Contains("尚未保存")&&fixedTime.Due.Start==goal,"draft isolation");
        editor.Fill(p,false);editor.Refresh(new Schedule(p,now),now.AddMinutes(7));
        Assert(editor.Form().SameTime(p),"UI values");
        Shot(editor.W,"main");
        editor.Refresh(new Schedule(p,fri.AddHours(18)),fri.AddHours(18));Shot(editor.W,"weekend");
        Shot(UI.Toast(false,0),"toast");Shot(UI.Toast(true,1),"preview");
        ((TextBox)editor.W.FindName("Minutes")).Text="0";
        Assert(editor.Dirty&&!editor.Save(),"invalid input");
        Console.WriteLine("PASS {0} checks",tests);return 0;
      }catch(Exception ex){Console.WriteLine(ex);return 1;}
    }
 }
}
