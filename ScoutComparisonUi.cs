// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Fm24Editor
{
    partial class MainForm
    {
        void ComparePlayers(Form owner,Player[] playersToCompare)
        {
            ScoutAction(owner,delegate {
                CheckScoutSession();
                if(playersToCompare.Length!=2 || playersToCompare[0].Uid==playersToCompare[1].Uid ||
                    playersToCompare[0].Person==playersToCompare[1].Person)
                    throw new InvalidDataException("请勾选两名不同的球员。");
                var today=ReadAgeDisplayDay();
                var rows=playersToCompare.Select(p=>VerifiedScoutPlayer(p))
                    .Select(p=>ScoutSnapshot(p,today,p.Club,true)).ToArray();
                if(rows.Any(row=>row.Block==null)) throw new InvalidDataException("球员资料未通过核对，请刷新球队名单。");
                foreach(var row in rows) VerifiedScoutPlayer(row.Player);
                CheckScoutSession();
                using(var dialog=BuildScoutComparison(rows[0],rows[1]))
                {
                    FitWindowToWorkArea(dialog,owner);
                    dialog.ShowDialog(owner);
                }
            });
        }

        static Form BuildScoutComparison(SquadRow left,SquadRow right)
        {
            var dialog=new Form {Name="ScoutComparison"};
            StyleWorkspaceDialog(dialog,"双人对比 · 只读快照");
            dialog.MinimumSize=new Size(530,370);
            dialog.ClientSize=new Size(840,640);
            var title=new Label {Dock=DockStyle.Top, UseMnemonic=false, Font=UiBoldFont, Padding=new Padding(8),
                BackColor=UiGridSelection, Text="甲　"+left.Player.DisplayName+"   #"+left.Player.Uid+
                    "\n乙　"+right.Player.DisplayName+"   #"+right.Player.Uid};
            WrapDockedLabel(title);
            var bar=WrappingBar("CompareFilters");
            var roles=new ComboBox {Name="CompareRole",DropDownStyle=ComboBoxStyle.DropDownList,Width=214,DropDownWidth=350};
            roles.Items.AddRange(GrowthProfile.All.Select(r=>r.Group+" / "+r.DisplayName).Cast<object>().ToArray());
            roles.SelectedIndex=Array.IndexOf(GrowthProfile.All,left.Profile);
            var differences=new CheckBox {Name="CompareDifferences",AutoSize=true,Text="只看差异"};
            var coreOnly=new CheckBox {Name="CompareKeyOnly",AutoSize=true,Text="仅核心和重要"};
            bar.Controls.Add(FieldGroup(FieldLabel("对比角色"),roles));
            bar.Controls.Add(FieldGroup(coreOnly,differences));
            var grid=NewGrid();
            grid.Name="ComparisonValues";
            grid.ReadOnly=true;
            grid.MultiSelect=false;
            grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;
            foreach(var label in new[]{"项目","甲","乙","甲 − 乙","分类"})
            {
                int index=grid.Columns.Add(label,label);
                var col=grid.Columns[index];
                col.SortMode=DataGridViewColumnSortMode.NotSortable;
                col.MinimumWidth=index==3?80:92;
                col.FillWeight=index==0?130:index==3?70:100;
            }
            grid.AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.AllCells;
            grid.DefaultCellStyle.WrapMode=DataGridViewTriState.True;
            Action refresh=delegate {
                var profile=GrowthProfile.All[roles.SelectedIndex];
                grid.UpdateRows(delegate {
                    grid.Rows.Clear();
                    Action<string,string,string> info=(name,a,b)=>{
                        if(!differences.Checked || a!=b) grid.Rows.Add(name,a,b,"","资料");
                    };
                    if(!coreOnly.Checked)
                    {
                        info("年龄",left.Age,right.Age);
                        info("熟练位置",left.Positions,right.Positions);
                        info("CA",left.Ca,right.Ca);
                        info("PA",left.Pa,right.Pa);
                        info("周薪",left.Wage,right.Wage);
                        info("合同到期",left.Expiry,right.Expiry);
                        info("租借",left.Loan,right.Loan);
                        info("伤病",left.Health,right.Health);
                    }
                    Func<int,int> tier=k=>profile.Core.Contains(k)?0:profile.Supporting.Contains(k)?1:2;
                    Func<SquadRow,int,int> value=(row,k)=>ToDisplay(row.Block[FmLayout.AttrStart+k]);
                    foreach(int k in Enumerable.Range(0,FmLayout.AttrCount).OrderBy(tier)
                        .ThenByDescending(i=>Math.Abs(value(left,i)-value(right,i))))
                    {
                        int a=value(left,k),b=value(right,k),rank=tier(k);
                        if((coreOnly.Checked && rank==2) || (differences.Checked && a==b))continue;
                        var label=Zh.Attr(FmLayout.Attrs[k]);
                        var row=grid.Rows[grid.Rows.Add(label,a,b,(a-b).ToString("+0;-0;0"),rank==0?"核心":rank==1?"重要":"其他")];
                        if(rank!=2)row.Cells[4].Style.ForeColor=rank==0?UiAccent:UiSuccessInk;
                        if(a!=b)
                        {
                            int best=(a>b)!=FmLayout.LowerIsBetter(FmLayout.Attrs[k])?1:2;
                            row.Cells[best].Style.Font=UiBoldFont;
                            row.Cells[best].Style.ForeColor=UiSuccessInk;
                        }
                    }
                    grid.ClearSelection();
                    grid.SetEmptyMessage("当前范围内，两名球员的显示值相同。");
                });
            };
            roles.SelectedIndexChanged+=delegate { refresh(); };
            coreOnly.CheckedChanged+=delegate {refresh();};
            differences.CheckedChanged+=delegate {refresh();};
            var note=new Label {Dock=DockStyle.Bottom,Text="按角色分组，同组按差值大小排列。绿色粗体表示更有利的数值，≤ 表示动态 PA 上限。",
                ForeColor=UiMuted,Padding=new Padding(0,6,0,0)};
            WrapDockedLabel(note);
            dialog.Controls.Add(grid);
            dialog.Controls.Add(note);
            dialog.Controls.Add(bar);
            dialog.Controls.Add(title);
            dialog.Controls.Add(DialogActions(dialog,DialogDismiss("CloseComparison","关闭")));
            refresh();
            return dialog;
        }
    }
}
