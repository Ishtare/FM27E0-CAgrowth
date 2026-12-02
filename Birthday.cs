// Modified build v1.1.22, 2026-11-19. GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
// See CHANGELOG.md; GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
namespace Fm24Editor
{
    static class FmDate
    {
        public static bool TryDecode(uint packed, int minYear, int maxYear, out DateTime date)
        {
            int year = (int)(packed >> 16), day = (int)(packed & 0x1FF);
            date = default(DateTime);
            if (year < minYear || year > maxYear || day < 1 || day > (DateTime.IsLeapYear(year) ? 366 : 365))
                return false;
            date = new DateTime(year, 1, 1).AddDays(day - 1);
            return true;
        }

        public static DateTime Decode(uint packed)
        {
            DateTime date;
            if (!TryDecode(packed, 1901, 2200, out date)) throw new InvalidDataException("FM 日期无效。");
            return date;
        }

        public static uint WithDate(uint old, DateTime date)
        {
            return ((uint)date.Year << 16) | (old & 0xFE00u) | (uint)date.DayOfYear;
        }
    }

    static class Birthdays
    {
        public const int MinYear = 1901, MaxYear = 2099;
        public const string InvalidInput = "出生日期须为 1901–2099 年的有效日期，格式为 YYYY-MM-DD，例如 2005-06-30。";

        public static bool TryParse(string text, out DateTime date)
        {
            return DateTime.TryParseExact((text ?? "").Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date) &&
                date.Year >= MinYear && date.Year <= MaxYear;
        }

        public static bool TryDecode(uint packed, out DateTime date)
        {
            return FmDate.TryDecode(packed, MinYear, MaxYear, out date);
        }

        public static DateTime Decode(uint packed)
        {
            DateTime date;
            if (!TryDecode(packed, out date)) throw new InvalidDataException("出生日期无效，当前保持只读。");
            return date;
        }
        public static int AgeOn(DateTime born,DateTime today)
        {
            int age=today.Year-born.Year;
            return born.AddYears(age).Date>today.Date?age-1:age;
        }
        public static DateTime WithAge(DateTime born,DateTime today,int age)
        {
            if(age<1 || age>120)throw new ArgumentOutOfRangeException("age","年龄范围为 1-120 岁。");
            int year=today.Year-age;
            var candidate=new DateTime(year,born.Month,Math.Min(born.Day,DateTime.DaysInMonth(year,born.Month)));
            if(AgeOn(candidate,today)==age)return candidate;
            var previous=new DateTime(year-1,born.Month,Math.Min(born.Day,DateTime.DaysInMonth(year-1,born.Month)));
            if(AgeOn(previous,today)==age)return previous;
            // Feb 29 can straddle two different leap-year birthday conventions.
            // Keep the requested age exact; the UI previews the resulting date.
            while(AgeOn(candidate,today)<age)candidate=candidate.AddDays(-1);
            while(AgeOn(candidate,today)>age)candidate=candidate.AddDays(1);
            return candidate;
        }
        public static uint Pack(uint old,DateTime born,DateTime today)
        {
            int age=AgeOn(born,today);
            if (born.Year < MinYear || born.Year > MaxYear) throw new ArgumentException(InvalidInput);
            if(born.Date>today.Date || age<1 || age>120)throw new ArgumentException("出生日期应对应 1-120 岁，且不能晚于当前游戏日期。");
            return FmDate.WithDate(old, born);
        }
    }
    sealed class BirthdayEditorDialog : Form
    {
        internal readonly NumericUpDown Age;
        internal readonly DateTimePicker Birthday;
        internal readonly Label Preview = new Label { Name = "BirthdayPreview", AutoSize = true, UseMnemonic = false };
        internal readonly Button ApplyButton = new Button { Name = "ApplyBirthday", Text = "应用年龄修改", Enabled = false };

        internal BirthdayEditorDialog(string displayName, DateTime today, DateTime original, int originalAge)
        {
            Name = "BirthdayEditorDialog";
            MainForm.StyleWorkspaceDialog(this, "修改年龄／出生日期");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            ClientSize = new Size(550, 265);

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 6, TabIndex = 0 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for(int row=0;row<layout.RowCount;row++) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var name = new Label { Text = displayName, AutoSize = true, MaximumSize = new Size(514, 0), UseMnemonic = false };
            layout.Controls.Add(name, 0, 0);
            layout.SetColumnSpan(name, 2);
            layout.Controls.Add(new Label { Text = "当前游戏日期", AutoSize = true }, 0, 1);
            layout.Controls.Add(new Label { Text = today.ToString("yyyy-MM-dd"), AutoSize = true }, 1, 1);

            var earliest = new DateTime(Math.Max(Birthdays.MinYear, today.Year - 121), 1, 1);
            var latest = today.AddYears(-1);
            if (latest.Year > Birthdays.MaxYear) latest = new DateTime(Birthdays.MaxYear, 12, 31);
            Age = new NumericUpDown { Name = "BirthdayAge", Minimum = Math.Max(1, Birthdays.AgeOn(latest, today)),
                Maximum = Math.Min(120, Birthdays.AgeOn(earliest, today)), Value = originalAge, Width = 95, TabIndex = 0 };
            Birthday = new DateTimePicker { Name = "BirthdayDate", Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy-MM-dd",
                Width = 155, MinDate = earliest, MaxDate = latest, Value = original, TabIndex = 1 };
            layout.Controls.Add(new Label { Text = "年龄（岁）", AutoSize = true }, 0, 2);
            layout.Controls.Add(Age, 1, 2);
            layout.Controls.Add(new Label { Text = "出生日期", AutoSize = true }, 0, 3);
            layout.Controls.Add(Birthday, 1, 3);
            Preview.MaximumSize = new Size(514, 0);
            layout.Controls.Add(Preview, 0, 4);
            layout.SetColumnSpan(Preview, 2);

            var note = new Label { Text = "调整年龄时尽量保留原生日月、日；目标年份没有 2 月 29 日时使用 2 月 28 日。修改可从「变更记录」撤销。",
                AutoSize = true, MaximumSize = new Size(514, 0), UseMnemonic = false, ForeColor = MainForm.UiMuted };
            layout.Controls.Add(note, 0, 5);
            layout.SetColumnSpan(note, 2);

            var actions = MainForm.DialogActions(this, MainForm.DialogDismiss("CancelBirthday", "取消"), ApplyButton);
            actions.TabIndex = 1;
            Controls.Add(layout);
            Controls.Add(actions);
        }
    }
    partial class MainForm
    {
        Button btnPlayerAge=new Button {Text="年龄／出生日期…",AutoSize=true};
        Button btnStaffAge=new Button {Text="年龄／出生日期…",AutoSize=true};
        DateTime CurrentGameDay()
        {
            if(fm==null || !Safety.On("date"))throw new InvalidOperationException("当前游戏日期未通过检查，年龄修改保持只读。请先挂接并扫描。");
            var raw=fm.ReadGameDate();if(!raw.HasValue)throw new InvalidOperationException("无法读取当前游戏日期。");
            return RetirementSnapshot.Decode(raw.Value);
        }
        string DisplayAge(DateTime? birthday)
        {
            if(!birthday.HasValue)return "年龄未知";
            try{return Birthdays.AgeOn(birthday.Value,CurrentGameDay())+" 岁";}catch{return "年龄未知";}
        }
        void OpenBirthdayDialog(ulong person,string displayName)
        {
            if(fm==null || person==0) {MessageBox.Show("请先选择球员或职员。","年龄／出生日期");return;}
            try
            {
                if(!Safety.On("core"))throw new InvalidOperationException("球员资料未通过检查，出生日期保持只读。");
                var attached=fm;DateTime today=CurrentGameDay();ulong address=person+FmLayout.BirthDate;
                var old=attached.Read(address,4);var identity=attached.Read(person,0x18);
                if(old==null || identity==null)throw new InvalidOperationException("无法读取这名球员或职员，请重新扫描。");
                uint oldPacked=BitConverter.ToUInt32(old,0);DateTime original=Birthdays.Decode(oldPacked);int originalAge=Birthdays.AgeOn(original,today);
                if(originalAge<1 || originalAge>120)throw new InvalidOperationException("这名球员或职员的年龄不在已支持范围内，当前保持只读。");
                using(var dialog=new BirthdayEditorDialog(displayName,today,original,originalAge))
                {
                    var age=dialog.Age;var date=dialog.Birthday;var preview=dialog.Preview;var apply=dialog.ApplyButton;
                    bool syncing=false;
                    Action update=()=>{int value=Birthdays.AgeOn(date.Value,today);preview.Text="出生日期："+original.ToString("yyyy-MM-dd")+" → "+date.Value.ToString("yyyy-MM-dd")+"；年龄："+originalAge+" → "+value+" 岁";apply.Enabled=value>=1 && value<=120 && date.Value.Date!=original.Date;};
                    age.ValueChanged+=delegate
                    {
                        if (syncing) return;
                        syncing = true;
                        var target = Birthdays.WithAge(original, today, (int)age.Value);
                        date.Value = target < date.MinDate ? date.MinDate : target > date.MaxDate ? date.MaxDate : target;
                        syncing = false;
                        update();
                    };
                    date.ValueChanged+=delegate {if(syncing)return;syncing=true;int value=Birthdays.AgeOn(date.Value,today);if(value>=age.Minimum && value<=age.Maximum)age.Value=value;syncing=false;update();};
                    apply.Click+=delegate
                    {
                        try
                        {
                            if(CurrentGameDay()!=today)throw new InvalidOperationException("游戏日期已经变化，请重新打开窗口，按当前日期换算年龄。");
                            uint packed=Birthdays.Pack(oldPacked,date.Value,today);var data=BitConverter.GetBytes(packed);
                            string what="出生日期 "+original.ToString("yyyy-MM-dd")+" → "+date.Value.ToString("yyyy-MM-dd")+"（"+originalAge+" → "+Birthdays.AgeOn(date.Value,today)+" 岁）";
                            if(MessageBox.Show(dialog,displayName+"：\n"+what+"？","修改年龄",MessageBoxButtons.YesNo,
                                MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                            Func<bool> guard=()=>{try{return fm==attached && Safety.On("core") && attached.Read(person,0x18).SequenceEqual(identity);}catch{return false;}};
                            var write=new RetirementWrite {Address=address,Old=old,New=data,What=what};string error;
                            Func<bool> writeGuard=()=>{try{return guard() && CurrentGameDay()==today;}catch{return false;}};
                            if(!RetirementBatch.Apply(attached.Read,attached.Write,new System.Collections.Generic.List<RetirementWrite>{write},writeGuard,out error))throw new InvalidOperationException(error);
                            var change=new Change {Addr=address,Old=(byte[])old.Clone(),New=(byte[])data.Clone(),What=displayName+"："+what,When=DateTime.Now,Guard=guard};
                            AddOrdinaryChange(change);
                            try { File.AppendAllText(logPath,change.When.ToString("yyyy-MM-dd HH:mm:ss")+"  "+change.What+"  @"+address.ToString("X")+" "+BitConverter.ToString(old)+" -> "+BitConverter.ToString(data)+Environment.NewLine); } catch { }
                            personDetailsRevision++;
                            foreach(var player in players.Where(p=>p.Person==person)) {player.Born=date.Value.Date;PlayerNames.RememberBirthday(player,AppDomain.CurrentDomain.BaseDirectory);}
                            foreach(var staffMember in staff.Where(p=>p.Pers==person))staffMember.Born=date.Value.Date;
                            lblStatus.Text=displayName+"：年龄已修改，按游戏日期计算为 "+Birthdays.AgeOn(date.Value,today)+" 岁。请重新打开游戏内资料查看。";
                            dialog.Close();lstPlayers.Refresh();lstStaff.Refresh();
                            if(loadedPlayer!=null && loadedPlayer.Person==person)LoadPlayer(loadedPlayer);
                            if(loadedStaff!=null && loadedStaff.Pers==person)LoadStaff(loadedStaff);
                        }
                        catch(Exception ex){MessageBox.Show(ex.Message,"年龄修改");}
                    };
                    update();
                    dialog.ShowDialog(this);
                }
            }
            catch(Exception ex){MessageBox.Show(ex.Message,"年龄／出生日期（只读）");}
        }
    }
}
