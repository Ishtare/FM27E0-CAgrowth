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
        sealed class SeasonMember
        {
            internal SquadRow Row;
            internal string Squad,OtherClub;
            internal DateTime? LoanEnd;
            internal ulong Team;
            internal bool AtClub;
            internal int[] Scores;
            internal Player Player {get{return Row.Player;}}
            internal bool Eligible(bool allowInjuries)
            {
                return AtClub && Row.Loan!="租出" && (allowInjuries || Row.Health!="受伤");
            }
        }

        SeasonMember[] ReadSeason(Club club,DateTime? today)
        {
            var scopes=GrowthRosterView.Choices(growthDirectory,club);
            var members=scopes.Where(s=>s.Kind==GrowthSquadKind.All || s.Kind==GrowthSquadKind.OutOnLoan)
                .SelectMany(s=>RosterIndex.ForScope(growthDirectory,s)).Distinct().OrderBy(p=>p.Name);
            var result=new List<SeasonMember>();
            var seen=new HashSet<int>();
            foreach(var p in members)
            {
                if(RosterIndex.Unique(p.Uid)!=p || !seen.Add(p.Uid))continue;
                var row=ScoutSnapshot(p,today,club.Addr,true);
                var m=p.Roster;
                bool active=m!=null && m.Loan==GrowthLoanState.Active;
                ulong playing=m!=null && m.PlayingClub!=0?m.PlayingClub:p.Club;
                var other=row.Loan=="租出"?playing:row.Loan=="租入"?m.ContractClub:0;
                result.Add(new SeasonMember{Row=row,AtClub=playing==club.Addr,Team=m==null?0:m.Team,
                    Squad=growthDirectory.TeamName(p),OtherClub=other==0?"—":growthDirectory.ClubName(other),
                    LoanEnd=active?m.LoanEnd:null,Scores=Enumerable.Range(0,15).Select(i=>ScoutLineup.Score(row.Block,i)).ToArray()});
            }
            return result.ToArray();
        }

        void OpenSeasonPlan()
        {
            ScoutAction(this,delegate {
                var club=lstSquadClubs.SelectedItem as Club;
                if(club==null)throw new InvalidOperationException("请先选择球队。");
                CheckScoutSession();
                var today=ReadAgeDisplayDay();
                var rows=ReadSeason(club,today);
                CheckScoutSession();
                if(today!=ReadAgeDisplayDay())throw new InvalidDataException("游戏日期已变化，请重新打开。");
                if(rows.Length==0)throw new InvalidDataException("未读取到可核对的球员，请刷新本队名单。");
                using(var dialog=BuildSeasonPlan(club,rows,today))
                {
                    FitWindowToWorkArea(dialog,this);
                    if(dialog.ShowDialog(this)==DialogResult.OK)
                    {
                        CheckScoutSession();
                        OpenPlayerProfile(VerifiedScoutPlayer((Player)dialog.Tag));
                    }
                }
            });
        }

        static TabPage ScoutPage(TabControl tabs,string name,Control grid,Control tools,Label summary)
        {
            var page=new TabPage(name){BackColor=Color.White,Padding=new Padding(6)};
            page.Controls.Add(grid);
            summary.Dock=DockStyle.Top;
            summary.Padding=new Padding(8);
            summary.BackColor=UiGridSelection;
            summary.ForeColor=UiInk;
            summary.UseMnemonic=false;
            WrapDockedLabel(summary);
            page.Controls.Add(summary);
            page.Controls.Add(tools);
            tabs.TabPages.Add(page);
            return page;
        }

        static ComboBox PlanChoices(string name,int width,params string[] choices)
        {
            var box=new ComboBox{Name=name,DropDownStyle=ComboBoxStyle.DropDownList,Width=width,DropDownWidth=310};
            box.Items.AddRange(choices);
            box.SelectedIndex=0;
            return box;
        }

        Form BuildSeasonPlan(Club club,SeasonMember[] members,DateTime? today)
        {
            var dialog=new Form{Name="SeasonPlan"};
            StyleWorkspaceDialog(dialog,"阵容与赛季 · "+club.Name+" · "+(today.HasValue?today.Value.ToString("yyyy-MM-dd"):"日期未核实"));
            dialog.MinimumSize=new Size(590,450);
            dialog.ClientSize=new Size(1050,670);
            var tabs=new TabControl{Name="SeasonTabs",Dock=DockStyle.Fill};
            var title=new Label{Dock=DockStyle.Bottom,Padding=new Padding(0,6,0,0),ForeColor=UiMuted,
                Text="只读快照，覆盖所选俱乐部，不受队内搜索或勾选影响。双击球员打开资料。转会或推进日期后，请刷新本队名单再查看。"};
            WrapDockedLabel(title);
            dialog.Controls.Add(tabs);
            dialog.Controls.Add(title);
            dialog.Controls.Add(DialogActions(dialog,DialogDismiss("CloseSeason","关闭")));

            var lineup=ScoutTable("LineupGrid","位置","建议首发","评分","熟练","深度","其他人选（非首发）");
            lineup.Columns[1].FillWeight=225;
            lineup.Columns[5].FillWeight=235;
            var planBar=WrappingBar("LineupActions");
            var shape=PlanChoices("Formation",185,ScoutLineup.Names);
            var teams=growthDirectory.ForClub(club.Addr).Where(t=>t.Club==club.Addr).OrderByDescending(t=>t.First).ToArray();
            var squad=PlanChoices("PlanSquad",178,new[]{"全部在队球员"}.Concat(teams.Select(t=>t.Name)).ToArray());
            var injured=new CheckBox{Name="IncludeInjured",Text="包括已知伤员",AutoSize=true};
            planBar.Controls.AddRange(new Control[]{FieldGroup(FieldLabel("阵型"),shape),FieldGroup(FieldLabel("分队"),squad),injured});
            var outlook=new Label();
            var body=new Panel{Dock=DockStyle.Fill};
            var pitch=new ScoutPitch{Visible=false};
            body.Controls.Add(lineup);
            body.Controls.Add(pitch);
            ScoutPage(tabs,"阵容与深度",body,planBar,outlook);
            Button view=null;
            bool onPitch=false;
            Action toggle=delegate {
                onPitch=!onPitch;
                lineup.Visible=!onPitch;
                pitch.Visible=onPitch;
                view.Text=onPitch?"查看深度表":"查看阵型图";
            };
            view=ScoutButton("TogglePitch","查看阵型图",toggle);
            planBar.Controls.Add(view);
            pitch.Inspect=i=>{
                toggle();
                lineup.CurrentCell=lineup.Rows[i].Cells[1];
                lineup.Rows[i].Selected=true;
                lineup.Focus();
            };
            Action arrange=delegate {
                var slots=ScoutLineup.Slots[shape.SelectedIndex];
                var pool=members.Where(m=>m.Eligible(injured.Checked) &&
                    (squad.SelectedIndex==0 || m.Team==teams[squad.SelectedIndex-1].Address)).ToArray();
                var scores=new int[pool.Length,slots.Length];
                for(int i=0;i<pool.Length;i++)
                    for(int j=0;j<slots.Length;j++) scores[i,j]=pool[i].Scores[slots[j]];
                var picks=ScoutLineup.Assign(scores);
                int filled=picks.Count(p=>p>=0);
                var bench=pool.Where((p,i)=>!picks.Contains(i)).ToArray();
                outlook.Text="首发 "+filled+" / 11　缺口 "+(11-filled)+"　伤病未核实 "+pool.Count(m=>m.Row.Health=="—")+
                    " 人　深度 = 可选 / 需要（熟练度 ≥ 12）。参考分按核心 60%、重要 20%、熟练度 20% 计算，未核对报名资格。";
                lineup.Rows.Clear();
                for(int i=0;i<slots.Length;i++)
                {
                    int pos=slots[i],index=picks[i];
                    var pick=index<0?null:pool[index];
                    var alternatives=bench.Where(m=>m.Scores[pos]>0).OrderByDescending(m=>m.Scores[pos]).Take(2);
                    int count=pool.Count(m=>m.Scores[pos]>0);
                    int need=slots.Count(s=>s==pos);
                    string other=string.Join("\n",alternatives.Select(m=>m.Player.DisplayName+" · "+m.Scores[pos]));
                    var row=lineup.Rows[lineup.Rows.Add(Zh.Z(FmLayout.Positions[pos]),
                        pick==null?"空缺":pick.Player.DisplayName+(pick.Row.Health=="受伤"?"（受伤）":""),
                        pick==null?"—":pick.Scores[pos].ToString(),pick==null?"—":pick.Row.Block[pos].ToString(),
                        count+" / "+need,other.Length==0?"无":other)];
                    if(pick!=null)row.Tag=pick.Player;
                    else row.Cells[1].Style.ForeColor=UiErrorInk;
                    if(count<=need)row.Cells[4].Style.ForeColor=UiErrorInk;
                }
                lineup.ClearSelection();
                pitch.Populate(slots,lineup);
            };
            shape.SelectedIndexChanged+=delegate {arrange();};
            squad.SelectedIndexChanged+=delegate {arrange();};
            injured.CheckedChanged+=delegate {arrange();};
            arrange();

            var contracts=ScoutTable("ContractWatch","球员","分队","租借","CA","PA","主合同周薪","主合同到期","剩余");
            var loans=ScoutTable("LoanWatch","球员","方向","对方俱乐部","租借到期","剩余","主合同到期");
            foreach(var grid in new[]{contracts,loans})
            {
                grid.Columns[0].FillWeight=225;
                grid.SetEmptyMessage("此范围暂无记录。");
            }
            var horizon=PlanChoices("ContractHorizon",172,"全部","30 天内","90 天内","180 天内","365 天内","到期待核实");
            var range=PlanChoices("LoanDirection",150,"全部已确认租借","租入","租出","租借待确认");
            var contractBar=WrappingBar("ContractControls");
            var loanBar=WrappingBar("LoanControls");
            contractBar.Controls.Add(FieldGroup(FieldLabel("主合同到期"),horizon));
            loanBar.Controls.Add(FieldGroup(FieldLabel("租借状态"),range));
            horizon.Enabled=today.HasValue;
            var cSummary=new Label();
            var lSummary=new Label();
            ScoutPage(tabs,"合同到期",contracts,contractBar,cSummary);
            ScoutPage(tabs,"租入与租出",loans,loanBar,lSummary);
            Action showContracts=delegate {
                contracts.Rows.Clear();
                int limit=new[]{0,30,90,180,365,0}[horizon.SelectedIndex];
                int unknown=0,near=0;
                foreach(var m in members.Where(p=>p.Row.Loan!="租入").OrderBy(m=>m.Row.ContractEnd??DateTime.MaxValue))
                {
                    var row=m.Row;
                    var d=ScoutLineup.Days(today,row.ContractEnd);
                    if(!row.ContractEnd.HasValue)unknown++;
                    if(d>=0 && d<=90)near++;
                    if(limit>0 && (!d.HasValue || d<0 || d>limit) || horizon.SelectedIndex==5 && row.ContractEnd.HasValue)continue;
                    var line=contracts.Rows[contracts.Rows.Add(m.Player.DisplayName,m.Squad,row.Loan,row.Ca,row.Pa,
                        row.Wage,row.Expiry,ScoutLineup.Remaining(d))];
                    line.Tag=m.Player;
                    if(d<=90)line.Cells[7].Style.ForeColor=UiErrorInk;
                }
                cSummary.Text="显示 "+contracts.Rows.Count+" 人　"+(today.HasValue?"90 天内到期 "+near+" 人":"日期未核实，暂停倒计时")+
                    "　到期待核实 "+unknown+" 人。含已租出，排除已确认租入。租借待确认者请核对合同归属。";
                contracts.ClearSelection();
            };
            Action showLoans=delegate {
                loans.Rows.Clear();
                foreach(var m in members.OrderBy(m=>m.LoanEnd??DateTime.MaxValue))
                {
                    string label=m.Row.Loan;
                    if(range.SelectedIndex==0?label!="租入" && label!="租出":label!=new[]{"","租入","租出","待确认"}[range.SelectedIndex])continue;
                    var d=ScoutLineup.Days(today,m.LoanEnd);
                    var line=loans.Rows[loans.Rows.Add(m.Player.DisplayName,label,m.OtherClub,
                        m.LoanEnd.HasValue?m.LoanEnd.Value.ToString("yyyy-MM-dd"):"待确认",ScoutLineup.Remaining(d),m.Row.Expiry)];
                    line.Tag=m.Player;
                    if(d<=30)line.Cells[4].Style.ForeColor=UiErrorInk;
                }
                lSummary.Text="租入 "+members.Count(m=>m.Row.Loan=="租入")+" 人　租出 "+members.Count(m=>m.Row.Loan=="租出")+
                    " 人　待确认 "+members.Count(m=>m.Row.Loan=="待确认")+" 人。租借到期和主合同到期分列，未知状态不计入已确认租借。";
                loans.ClearSelection();
            };
            range.SelectedIndexChanged+=delegate {showLoans();};
            horizon.SelectedIndexChanged+=delegate {showContracts();};
            showContracts();showLoans();
            foreach(var grid in new[]{lineup,contracts,loans})
            {
                grid.CellDoubleClick+=(s,e)=>{
                    if(e.RowIndex<0 || !(grid.Rows[e.RowIndex].Tag is Player) || (grid==lineup && e.ColumnIndex==5))return;
                    dialog.Tag=grid.Rows[e.RowIndex].Tag;
                    dialog.DialogResult=DialogResult.OK;
                };
            }
            return dialog;
        }
    }
}
