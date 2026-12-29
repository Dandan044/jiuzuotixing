using System;
using System.IO;
using System.Globalization;
using System.Xml.Serialization;

namespace Stand {
    public class Plan {
        public int Days = 31, Start = 540, End = 1080, RestStart = 720, RestEnd = 810, Minutes = 45;
        public bool Rest = true, Sound = false;
        public static int DayIndex(DateTime date) { return ((int)date.DayOfWeek + 6) % 7; }
        public static string Clock(int t) { return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}",t/60,t%60); }
        public static bool ParseTime(string value, out int minutes) {
            minutes=0;
            string s=value.Trim().Replace('：',':');
            if(s.Length==3 || s.Length==4) if(!s.Contains(":")) s=s.Insert(s.Length-2,":");
            DateTime t;
            if(!DateTime.TryParseExact(s,new string[]{"H:mm","HH:mm"},CultureInfo.InvariantCulture,DateTimeStyles.None,out t)) return false;
            minutes=t.Hour*60+t.Minute;
            return true;
        }
        int Offset(int t) { return (1440+t-Start)%1440; }
        public string Problem() {
            if(Days<1 || Days>127) return "请至少选择一个工作日。";
            if(Start<0 || End<0 || Start>=1440 || End>=1440 || Start==End) return "请设置有效且不同的上下班时间。";
            int longest=Offset(End);
            if(Rest) {
                if(RestStart<0 || RestStart>=1440 || RestEnd<0 || RestEnd>=1440 ||
                   Offset(RestStart)<=0 || Offset(RestStart)>=Offset(RestEnd) || Offset(RestEnd)>=Offset(End))
                    return "请把休息时段设在上班和下班之间，或关闭休息开关。";
                longest=Math.Max(Offset(RestStart),Offset(End)-Offset(RestEnd));
            }
            if(Minutes<1 || Minutes>720) return "提醒间隔可设为 1 到 720 分钟。";
            if(Minutes>=longest) return "间隔过长，工作时段内无法提醒。请缩短间隔。";
            return null;
        }
        // A shift belongs to the date on which it starts, including overnight shifts.
        public System.Collections.Generic.IEnumerable<Span> Periods(DateTime time) {
            for(int i=-1;i<=8;i++) {
                DateTime d=time.Date.AddDays(i);
                if((Days & (1<<DayIndex(d)))==0) continue;
                DateTime a=d.AddMinutes(Start), b=a.AddMinutes(Offset(End));
                if(Rest) {
                    yield return new Span(a,a.AddMinutes(Offset(RestStart)));
                    a=a.AddMinutes(Offset(RestEnd));
                }
                yield return new Span(a,b);
            }
        }
        public bool Active(DateTime time) {
            foreach(Span s in Periods(time)) {
                if(s.Start>time) return false;
                if(time<s.End) return true;
            }
            return false;
        }
        public Span Next(DateTime now, bool snooze) {
            foreach(Span s in Periods(now)) {
                if(s.End<=now) continue;
                DateTime start=now<s.Start?s.Start:now;
                DateTime due=start.AddMinutes(snooze && s.Start<=now ? 5 : Minutes);
                if(due<s.End) return new Span(due,s.End);
            }
            throw new InvalidOperationException("请检查工作时段和提醒间隔。");
        }
        public bool SameTime(Plan p) {
            return Days==p.Days && Start==p.Start && End==p.End && Minutes==p.Minutes &&
                   Rest==p.Rest && (!Rest || (RestStart==p.RestStart && RestEnd==p.RestEnd));
        }
        public static Plan Read(string path) {
            if(!File.Exists(path)) return new Plan();
            using(var f=File.OpenRead(path)) {
                Plan p=(Plan)new XmlSerializer(typeof(Plan)).Deserialize(f);
                if(p.Problem()!=null) throw new InvalidDataException(p.Problem());
                return p;
            }
        }
        public void Save(string path) {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp=path+".new";
            using(var f=File.Create(tmp)) new XmlSerializer(typeof(Plan)).Serialize(f,this);
            if(File.Exists(path)) File.Replace(tmp,path,null);
            else File.Move(tmp,path);
        }
    }
    public struct Span {
        public DateTime Start,End;
        public Span(DateTime start,DateTime end) { Start=start; End=end; }
    }
    public class Schedule {
        public Plan Plan;
        public Span Due;
        public DateTime PausedUntil;
        DateTime last;
        public Schedule(Plan p, DateTime now) { Plan=p; Reset(now,false); }
        public void Reset(DateTime now,bool snooze) {
            last=now;
            Due=Plan.Next(now<PausedUntil?PausedUntil:now,snooze && now>=PausedUntil);
        }
        public void Pause(DateTime now,DateTime until) { PausedUntil=until; Reset(now,false); }
        // Reconnecting, waking and a delayed timer must not push a future reminder away.
        public void Resume(DateTime now) {
            if(now>=Due.Start || now<last.AddMinutes(-1)) Reset(now,false);
            else last=now;
        }
        public bool Tick(DateTime now) {
            if(now<last.AddMinutes(-1)) { Reset(now,false); return false; }
            last=now;
            if(now<Due.Start) return false;
            bool fire=(now-Due.Start).TotalSeconds<60 && now<Due.End && now>=PausedUntil && Plan.Active(now);
            Reset(now,false);
            return fire;
        }
        public void WriteState(string path) {
            var snapshot=new TimerState{Plan=Plan,Due=Due.Start,PausedUntil=PausedUntil};
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp=path+".new";
            using(var f=File.Create(tmp)) new XmlSerializer(typeof(TimerState)).Serialize(f,snapshot);
            if(File.Exists(path)) File.Replace(tmp,path,null);
            else File.Move(tmp,path);
        }
        public void Restore(string path, DateTime saved, DateTime now) {
            if(!File.Exists(path)) {
                // Version 1 stored the plan but no deadline. Recover an unfinished first interval.
                if(saved>now.AddMinutes(-Plan.Minutes) && saved<=now && Plan.Active(saved)) {
                    Span candidate=Plan.Next(saved,false);
                    if(candidate.Start>now && candidate.Start<=saved.AddMinutes(Plan.Minutes)) Due=candidate;
                }
                return;
            }
            TimerState state;
            using(var f=File.OpenRead(path)) state=(TimerState)new XmlSerializer(typeof(TimerState)).Deserialize(f);
            if(state==null || state.Plan==null || !Plan.SameTime(state.Plan)) return;
            if(state.PausedUntil>now && state.PausedUntil<=now.AddDays(1)) Pause(now,state.PausedUntil);
            if(state.Due<=now || state.Due<PausedUntil || state.Due>now.AddDays(9)) return;
            foreach(Span part in Plan.Periods(now)) {
                if(state.Due>=part.Start && state.Due<part.End) {
                    Due=new Span(state.Due,part.End);
                    break;
                }
            }
        }
    }
    public class TimerState {
        public Plan Plan;
        public DateTime Due,PausedUntil;
    }
}
