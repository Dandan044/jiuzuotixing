using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;

namespace Stand {
 internal static class UI {
    static string Load(string name) {
        using(StreamReader s=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(name))) return s.ReadToEnd();
    }
    public static Window Make(string name) {
        string xml=Load(name+".xaml");
        int k=xml.IndexOf('>')+1;
        Window w=(Window)XamlReader.Parse(xml.Insert(k,"<Window.Resources>"+Load("Styles.xaml")+"</Window.Resources>"));
        using(var f=Assembly.GetExecutingAssembly().GetManifestResourceStream("Stand.ico")) {
            var frames=new IconBitmapDecoder(f,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames;
            w.Icon=frames[3]; ((Image)w.FindName("Logo")).Source=frames[6];
        }
        return w;
    }
    public static Button Btn(Window w,string n){ return (Button)w.FindName(n); }
    public static TextBlock Label(Window w,string n){return (TextBlock)w.FindName(n);}
    public static string When(DateTime now,DateTime due) {
        int d=(due.Date-now.Date).Days;
        return (d==0?"":d==1?"明天 ":"周"+"一二三四五六日"[Plan.DayIndex(due)]+" ")+due.ToString("HH:mm");
    }
    public static Window Toast(bool preview,int index) {
        Window w=Make("Toast");
        string[] tips={"离开座位走一走，放松一下肩膀。","起身去接杯水，顺便看看远处。","站起来伸个懒腰，在屋里走一圈。"};
        Label(w,"Tip").Text=tips[index%tips.Length];
        if(preview) Label(w,"Brand").Text="起身啦  ·  预览，操作不影响计时";
        Rect area=SystemParameters.WorkArea;
        w.Left=area.Right-w.Width-12;w.Top=area.Bottom-w.Height-12;
        return w;
    }
 }
 internal class Editor {
    public Window W=UI.Make("Main");
    public bool Dirty;
    public Action<bool> Preview;
    public Func<Plan,bool,bool> Commit;
    public Action Hide;
    ToggleButton[] days=new ToggleButton[7];
    string normal;
    bool filling;
    TextBox Box(string n){return (TextBox)W.FindName(n);}
    CheckBox Check(string n){return (CheckBox)W.FindName(n);}
    TextBlock Label(string n){return UI.Label(W,n);}
    Button Btn(string n){return UI.Btn(W,n);}
    public Editor() {
        W.Height=Math.Min(W.Height,SystemParameters.WorkArea.Height-18);
        W.PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Escape) W.Close();};
        normal=Label("Note").Text;
        ((ContentControl)W.FindName("Art")).Content=XamlReader.Parse(ReadArt());
        ((Grid)W.FindName("Hero")).Clip=new RectangleGeometry(new Rect(0,0,444,132),16,16);
        ((Grid)W.FindName("Header")).MouseLeftButtonDown+=(o,e)=>{if(e.LeftButton==MouseButtonState.Pressed) W.DragMove();};
        Btn("Minimize").Click+=delegate{ W.WindowState=WindowState.Minimized; };
        Btn("HideWindow").Click+=delegate{ W.Close(); };
        Btn("Try").Click+=delegate{ Preview(Check("Sound").IsChecked==true); };
        Btn("Save").Click+=delegate{ if(Save()) Hide(); };
        for(int i=0;i<7;i++) {
            ToggleButton b=new ToggleButton{Style=(Style)W.FindResource("Day"),Content="一二三四五六日"[i].ToString(),Margin=new Thickness(4,0,4,0)};
            b.Click+=delegate{Changed();};
            ((UniformGrid)W.FindName("Days")).Children.Add(b);days[i]=b;
        }
        foreach(string n in new[]{"Rest","Sound","Startup"}) Check(n).Click+=delegate{Changed();};
        foreach(string n in new[]{"M30","M45","M60"}) {
            Button b=Btn(n); b.Click+=delegate{Box("Minutes").Text=(string)b.Content;};
        }
        foreach(string n in new[]{"Start","End","RestStart","RestEnd","Minutes"}) {
            TextBox b=Box(n);
            b.TextChanged+=delegate{Changed();};
            b.GotKeyboardFocus+=delegate{b.SelectAll();};
            b.PreviewMouseLeftButtonDown+=(o,e)=>{if(!b.IsKeyboardFocusWithin){e.Handled=true;b.Focus();}};
            if(n!="Minutes") b.LostKeyboardFocus+=delegate{
                int t;
                if(Plan.ParseTime(b.Text,out t)) b.Text=Plan.Clock(t);
            };
        }
    }
    static string ReadArt() {
        using(var f=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Art.xaml"))) return f.ReadToEnd();
    }
    public void Fill(Plan p,bool startup) {
        filling=true;
        for(int i=0;i<7;i++) days[i].IsChecked=(p.Days&(1<<i))!=0;
        Box("Start").Text=Plan.Clock(p.Start);Box("End").Text=Plan.Clock(p.End);
        Box("RestStart").Text=Plan.Clock(p.RestStart);Box("RestEnd").Text=Plan.Clock(p.RestEnd);
        Box("Minutes").Text=p.Minutes.ToString();
        Check("Rest").IsChecked=p.Rest; Check("Sound").IsChecked=p.Sound; Check("Startup").IsChecked=startup;
        Changed();filling=false;Dirty=false;Message(null);
    }
    public void Message(string error) {
        Label("Note").Text=error??normal;
        Label("Note").Foreground=error==null?Brushes.DarkSlateGray:Brushes.Firebrick;
    }
    void Changed() {
        ((StackPanel)W.FindName("BreakTime")).IsEnabled=Check("Rest").IsChecked==true;
        int a,b;
        bool night=Plan.ParseTime(Box("Start").Text,out a)&&Plan.ParseTime(Box("End").Text,out b)&&a>b;
        Label("Night").Visibility=night?Visibility.Visible:Visibility.Hidden;
        Label("WorkLabel").Text=night?"上班时间  ·  跨天":"上班时间";
        if(!filling) { Dirty=true; Message(null); }
    }
    internal Plan Form() {
        Plan p=new Plan();p.Days=0;
        for(int i=0;i<7;i++) if(days[i].IsChecked==true)p.Days|=1<<i;
        p.Rest=Check("Rest").IsChecked==true;p.Sound=Check("Sound").IsChecked==true;
        if(!Plan.ParseTime(Box("Start").Text,out p.Start)||!Plan.ParseTime(Box("End").Text,out p.End))
            throw new FormatException("请用 24 小时制填写上下班时间，例如 09:00。");
        int a,b;
        if(Plan.ParseTime(Box("RestStart").Text,out a)&&Plan.ParseTime(Box("RestEnd").Text,out b)){
            p.RestStart=a;p.RestEnd=b;
        } else if(p.Rest) throw new FormatException("请用 24 小时制填写休息时间，例如 12:30。");
        int.TryParse(Box("Minutes").Text,out p.Minutes);
        if(p.Problem()!=null) throw new FormatException(p.Problem());
        return p;
    }
    public bool Save() {
        try {
            bool startup=Check("Startup").IsChecked==true;
            Plan p=Form(); if(!Commit(p,startup)) return false;
            Fill(p,startup);return true;
        } catch(FormatException e) { Message(e.Message);return false; }
    }
    public void Refresh(Schedule live,DateTime now) {
        bool draft=false;
        Schedule show=live;
        if(Dirty) {
            try {
                Plan p=Form();
                if(!p.SameTime(live.Plan)) {
                    draft=true; show=new Schedule(p,now);
                    if(live.PausedUntil>now) show.Pause(now,live.PausedUntil);
                }
            } catch(FormatException) {}
        }
        DateTime due=show.Due.Start;
        Label("Status").Text=(draft?"保存后预计提醒":"下次提醒");
        Label("Due").Text=UI.When(now,due);
        Label("Due").FontSize=due.Date==now.Date?43:31;
        int left=Math.Max(0,(int)Math.Ceiling((due-now).TotalSeconds));
        string desc;
        if(draft) desc="尚未保存，原计划仍在运行";
        else if(now<show.PausedUntil) desc="已暂停至 "+UI.When(now,show.PausedUntil);
        else if(!show.Plan.Active(now)) desc="休息中  ·  工作时段自动计时";
        else if(left==0) desc="即将提醒";
        else if(due.Date!=now.Date || left>show.Plan.Minutes*60 && left>300) desc="本时段暂无提醒";
        else desc=string.Format("还有 {0} 分 {1:00} 秒",left/60,left%60);
        Label("Sub").Text=desc;
    }
 }
}
