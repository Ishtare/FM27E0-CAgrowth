// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Fm24Editor
{
    partial class MainForm
    {
        readonly List<Button> careerButtons=new List<Button>();
        string careerTitle;
        string CareerLabel {get{return careerTitle??"共享";}}
        string scoutPath {get{return careerTitle==null?Path.Combine(AppDomain.CurrentDomain.BaseDirectory,ScoutNotebook.FileName):
            ScoutCareer.FileFor(AppDomain.CurrentDomain.BaseDirectory,careerTitle);}}

        void SelectCareer(string title)
        {
            if(title==careerTitle)return;
            careerTitle=title;
            foreach(var button in careerButtons)
            {
                button.Text=title==null?"工作区 · 共享 ▾":"工作区 · "+(title.Length>7?title.Substring(0,7)+"…":title)+" ▾";
                button.AccessibleDescription=CareerLabel;
            }
        }

        Button CareerButton(string key,Func<Player[]> selected)
        {
            Button button=null;
            button=ScoutButton(key,"工作区 · 共享 ▾",()=>ScoutAction(this,delegate {
                string root=AppDomain.CurrentDomain.BaseDirectory;
                var menu=new ContextMenuStrip();
                menu.Closed+=delegate {BeginInvoke((Action)menu.Dispose);};
                menu.Items.Add("当前工作区 · "+CareerLabel.Replace("&","&&")).Enabled=false;
                menu.Items.Add("新建存档工作区…",null,delegate {
                    ScoutAction(this,delegate {
                        string name=ScoutText(this,"新建工作区 · 建议填写存档简称","",32);
                        if(string.IsNullOrWhiteSpace(name))return;
                        ScoutCareer.Create(root,name);
                        SwitchCareer(name);
                    });
                });
                var switcher=new ToolStripMenuItem("切换工作区");
                switcher.DropDownItems.Add("共享收藏和预设",null,delegate {SwitchCareer(null);});
                foreach(string title in ScoutCareer.Names(root))
                {
                    string current=title;
                    switcher.DropDownItems.Add(title.Replace("&","&&"),null,delegate {
                        ScoutAction(this,delegate {
                            ScoutNotebook.Read(ScoutCareer.FileFor(root,current));
                            SwitchCareer(current);
                        });
                    });
                }
                menu.Items.Add(switcher);
                menu.Items.Add(new ToolStripSeparator());
                var people=selected();
                menu.Items.Add("记录勾选球员成长（"+people.Length+"）",null,delegate {
                    ScoutAction(this,()=>RecordCareer(this,people));
                }).Enabled=people.Length>0 && careerTitle!=null;
                menu.Items.Add("查看成长历史…",null,delegate {
                    ScoutAction(this,()=>ShowCareerHistory(people.Length==1?people[0]:null));
                }).Enabled=careerTitle!=null;
                menu.Items.Add(careerTitle==null?"新建或选回工作区后可记录成长":"重挂后需重新选择，记录只保存在本机").Enabled=false;
                menu.Show(button,new Point(0,button.Height));
            }));
            button.UseMnemonic=false;
            careerButtons.Add(button);
            return button;
        }

        void SwitchCareer(string name)
        {
            SelectCareer(name);
            ShowOperationFeedback(FeedbackKind.Information,"当前工作区「"+CareerLabel+"」。收藏、筛选预设和历史按工作区保存。重挂后请手动选回。");
        }

        void RecordCareer(Form owner,Player[] people)
        {
            if(careerTitle==null || !scannedSaveLoads.HasValue || people.Length==0)
                throw new InvalidOperationException("请先选择存档工作区，确认已连接支持存档核验的版本并勾选球员。");
            CheckScoutSession();
            var path=scoutPath;
            var date=CurrentGameDay();
            if(MessageBox.Show(owner,"将 "+people.Length+" 人的 CA、PA 和属性记录至「"+CareerLabel+"」？\n游戏日 "+
                date.ToString("yyyy-MM-dd")+"。同日已有记录将跳过。请确认工作区与存档相符。","保存本机成长记录",
                MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
            CheckScoutSession();
            var points=people.Select(p=>{
                var row=ScoutSnapshot(VerifiedScoutPlayer(p),date,p.Club,false);
                var who=ScoutBookmark.From(p);
                if(who==null || row.Block==null || row.RawCa<1 || row.RawCa>200 || row.RawPa==0 || row.RawPa< -100 || row.RawPa>200)
                    throw new InvalidDataException(p.DisplayName+" 的属性或 CA/PA 未核实，整批未记录。");
                return new ScoutPoint{Who=who,Day=date,Ca=row.RawCa,Pa=row.RawPa,
                    Attributes=row.Block.Skip(FmLayout.AttrStart).Take(FmLayout.AttrCount).ToArray()};
            }).ToArray();
            CheckScoutSession();
            if(path!=scoutPath || CurrentGameDay()!=date)throw new InvalidDataException("工作区或游戏日期已变化，整批未记录。");
            int added=ScoutPoint.Append(path,points);
            string feedback="本机成长历史新增 "+added+" 人，同日跳过 "+(people.Length-added)+" 人。";
            ShowOperationFeedback(FeedbackKind.Success,feedback);
            if(owner!=this)MessageBox.Show(owner,feedback,"成长历史");
        }

        static WorkspaceGrid ScoutTable(string name,params string[] columns)
        {
            var grid=NewGrid();
            grid.Name=name; grid.ReadOnly=true; grid.MultiSelect=false;
            grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;
            grid.DefaultCellStyle.WrapMode=DataGridViewTriState.True;
            grid.AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.AllCells;
            foreach(string label in columns)
            {
                var c=grid.Columns[grid.Columns.Add(label,label)];
                c.SortMode=DataGridViewColumnSortMode.NotSortable;
                Action size=()=>c.MinimumWidth=Math.Max(70,TextRenderer.MeasureText(label,grid.ColumnHeadersDefaultCellStyle.Font??grid.Font).Width+20);
                size();
                grid.FontChanged+=delegate {size();};
            }
            return grid;
        }

        void ShowCareerHistory(Player selected)
        {
            var points=ScoutNotebook.Read(scoutPath).History.Values.OrderBy(p=>p.Day).ToArray();
            if(points.Length==0)throw new InvalidOperationException("暂无历史。请先勾选球员，在工作区菜单中记录成长。");
            var who=ScoutBookmark.From(selected);
            using(var dialog=BuildCareerHistory(points,who==null?null:who.Key,CareerLabel))
            {
                FitWindowToWorkArea(dialog,this);
                dialog.ShowDialog(this);
            }
        }

        static Form BuildCareerHistory(ScoutPoint[] points,string selected,string title)
        {
            var dialog=new Form();
            StyleWorkspaceDialog(dialog,"成长历史 · "+title);
            dialog.MinimumSize=new Size(540,410);
            dialog.ClientSize=new Size(850,600);
            var groups=points.GroupBy(p=>p.Who.Key).OrderBy(g=>g.First().Who.Display).ToArray();
            var player=new ComboBox{Name="HistoryPlayer",DropDownStyle=ComboBoxStyle.DropDownList,Width=245,DropDownWidth=420};
            foreach(var g in groups)player.Items.Add(g.First().Who.Display+" #"+g.First().Who.Uid+" · "+g.First().Who.Birth.ToString("yyyy-MM-dd"));
            var from=new ComboBox{Name="HistoryFrom",Width=130,DropDownStyle=ComboBoxStyle.DropDownList};
            var to=new ComboBox{Name="HistoryTo",Width=130,DropDownStyle=ComboBoxStyle.DropDownList};
            var diff=new CheckBox{AutoSize=true,Text="只看变化",Checked=true};
            var bar=WrappingBar("HistoryActions");
            bar.Controls.AddRange(new Control[]{player,FieldGroup(FieldLabel("从"),from),FieldGroup(FieldLabel("至"),to),diff});
            var header=new Label{Dock=DockStyle.Top,BackColor=UiGridSelection,Padding=new Padding(8),UseMnemonic=false};
            WrapDockedLabel(header);
            var grid=ScoutTable("HistoryGrid","项目","起点","终点","变化");
            grid.Columns[0].FillWeight=150;
            grid.SetEmptyMessage("这段时间内未发现属性变化。");
            var rows=new ScoutPoint[0];
            var trend=new ScoutTrend();
            trend.PickEnd=i=>to.SelectedIndex=i;
            Action fit=delegate {
                int height=dialog.Font.Height*7;
                trend.Height=height;
                trend.Visible=rows.Length>1 && dialog.ClientSize.Height-bar.Height-header.Height>height+235 &&
                    dialog.ClientSize.Width>dialog.Font.Height*24;
            };
            dialog.ClientSizeChanged+=delegate {fit();};
            dialog.FontChanged+=delegate {fit();};
            header.SizeChanged+=delegate {fit();};
            Action refresh=delegate {
                if(from.SelectedIndex<0 || to.SelectedIndex<0)return;
                var a=rows[from.SelectedIndex];var b=rows[to.SelectedIndex];
                trend.SetRange(rows,from.SelectedIndex,to.SelectedIndex);
                fit();
                grid.Rows.Clear();
                if(a.Day>b.Day){header.Text="起点晚于终点，请重新选择日期。";return;}
                Func<int,string> pa=n=>n<0?"≤"+PaTop(n):n.ToString();
                header.Text=rows.Length+" 次记录　间隔 "+(b.Day-a.Day).Days+" 天　CA "+a.Ca+" → "+b.Ca+
                    "（"+(b.Ca-a.Ca).ToString("+0;-0;0")+"）　PA "+pa(a.Pa)+" → "+pa(b.Pa)+
                    (a.Day==b.Day?"　同日显示全部属性":"　按内部值折算，显示至 0.2");
                foreach(int k in Enumerable.Range(0,FmLayout.AttrCount).OrderByDescending(k=>Math.Abs(b.Attributes[k]-a.Attributes[k])))
                {
                    int change=b.Attributes[k]-a.Attributes[k];
                    if(a.Day!=b.Day && diff.Checked && change==0)continue;
                    var r=grid.Rows[grid.Rows.Add(Zh.Attr(FmLayout.Attrs[k]),a.Attributes[k]/5m,b.Attributes[k]/5m,
                        (change/5m).ToString("+0.0;-0.0;0"))];
                    if(change!=0)r.Cells[3].Style.ForeColor=(change>0)!=FmLayout.LowerIsBetter(FmLayout.Attrs[k])?UiSuccessInk:UiErrorInk;
                }
                grid.ClearSelection();
            };
            player.SelectedIndexChanged+=delegate {
                from.Items.Clear();to.Items.Clear();
                rows=groups[player.SelectedIndex].OrderBy(p=>p.Day).ToArray();
                foreach(var point in rows)
                {
                    var day=point.Day.ToString("yyyy-MM-dd");
                    from.Items.Add(day);to.Items.Add(day);
                }
                from.SelectedIndex=0;to.SelectedIndex=rows.Length-1;
            };
            diff.CheckedChanged+=delegate {refresh();};
            from.SelectedIndexChanged+=delegate {refresh();};
            to.SelectedIndexChanged+=delegate {refresh();};
            dialog.Controls.Add(grid);dialog.Controls.Add(trend);dialog.Controls.Add(header);dialog.Controls.Add(bar);
            dialog.Controls.Add(DialogActions(dialog,DialogDismiss("CloseHistory","关闭")));
            player.SelectedIndex=Math.Max(0,Array.FindIndex(groups,g=>g.Key==selected));
            return dialog;
        }
    }
}
