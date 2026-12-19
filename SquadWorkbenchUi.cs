// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Fm24Editor
{
    sealed class ScoutList : ListView
    {
        internal ScoutList()
        {
            DoubleBuffered = true;
            Dock = DockStyle.Fill;
            View = View.Details;
            BorderStyle = BorderStyle.FixedSingle;
            FullRowSelect = CheckBoxes = true;
            HideSelection = MultiSelect = false;
            HeaderStyle = ColumnHeaderStyle.Nonclickable;
            ForeColor = MainForm.UiInk;
            ShowItemToolTips = true;
        }
    }

    partial class MainForm
    {
        const string ScoutUnknown = "未核实";
        sealed class SquadRow
        {
            internal Player Player;
            internal string Positions = ScoutUnknown, Age = "—", Ca = "—", Pa = "—", Loan, Health;
            internal byte[] Block;
            internal string Wage = ScoutUnknown, Expiry = ScoutUnknown;
            internal int RawCa,RawPa;
            internal DateTime? ContractEnd;
            internal GrowthProfile Profile
            {
                get { return GrowthProfile.Resolve(Block.Take(FmLayout.PosCount).ToArray(),-1); }
            }
        }

        readonly List<SquadRow> squadRows = new List<SquadRow>();
        readonly PlayerNameBox squadQuery = new PlayerNameBox { Name="SquadQuery", Width=145 };
        readonly Panel squadPreview = new Panel { Name="SquadOverview", Dock=DockStyle.Right, Padding=new Padding(8,0,0,0) };
        readonly Label squadCaption = new Label { Dock=DockStyle.Top, Padding=new Padding(4,6,4,6),
            UseMnemonic=false, ForeColor=UiInk, BackColor=UiGridSelection };
        readonly WorkspaceGrid squadHighlights = NewGrid();
        Button squadCompare, squadSave, squadGrow, squadClear, squadToggle;
        FlowLayoutPanel fullSquadActions;
        bool squadBinding, overviewHidden, narrowSquad, showNarrowOverview;
        ulong squadClub;
        static readonly string[] SquadHeaders={"球员","年龄","位置","CA","PA","租借","伤病"};
        int squadOrder=-1;
        bool squadDescending;

        static Button ScoutButton(string key,string text,Action click)
        {
            var b = new Button { Name=key, Text=text, AutoSize=true, AutoSizeMode=AutoSizeMode.GrowAndShrink };
            StyleButton(b);
            b.MinimumSize=new Size(0,32);
            b.Margin=new Padding(2,3,2,3);
            b.Click+=delegate { click(); };
            return b;
        }

        void BuildSquadWorkbench(Control host, FlowLayoutPanel actions)
        {
            fullSquadActions=actions;
            var content=new Panel { Dock=DockStyle.Fill, Name="SquadBody" };
            foreach(var label in SquadHeaders) lstSquad.Columns.Add(label);
            lstSquad.HeaderStyle=ColumnHeaderStyle.Clickable;
            lstSquad.ColumnClick+=(s,e)=>OrderSquad(e.Column);
            lstSquad.AccessibleName="本队球员，空格切换勾选，回车打开资料";
            lstSquad.ItemChecked+=delegate { if(!squadBinding) UpdateSquadChecks(); };
            lstSquad.SelectedIndexChanged+=delegate { if(!squadBinding) ShowSquadSummary(); };
            squadHighlights.Name="SquadHighlights";
            squadHighlights.ReadOnly=true;
            squadHighlights.Columns.Add("key","主要位置核心项");
            squadHighlights.Columns.Add("value","数值");
            squadHighlights.Columns[1].FillWeight=44;
            foreach(DataGridViewColumn col in squadHighlights.Columns) col.SortMode=DataGridViewColumnSortMode.NotSortable;
            WrapDockedLabel(squadCaption);
            squadPreview.Controls.Add(squadHighlights);
            squadPreview.Controls.Add(squadCaption);
            content.Controls.Add(lstSquad);
            content.Controls.Add(squadPreview);
            var tools=WrappingBar("SquadTools");
            squadQuery.TextChanged+=delegate { if(!squadBinding) DisplaySquadRows(); };
            squadQuery.BindResultList(lstSquad);
            tools.Controls.Add(FieldGroup(FieldLabel("队内搜索"),squadQuery));
            squadClear=ScoutButton("SquadClear","清空勾选",delegate {
                squadBinding=true;
                try { foreach(var item in lstSquad.CheckedItems.Cast<ListViewItem>().ToArray()) item.Checked=false; }
                finally { squadBinding=false; UpdateSquadChecks(); }
            });
            squadCompare=ScoutButton("SquadCompare","双人对比",()=>ComparePlayers(this,CheckedSquad()));
            squadSave=ScoutButton("SquadBookmark","收藏勾选",()=>BookmarkPlayers(CheckedSquad()));
            squadGrow=ScoutButton("SquadGrow","加入培养名单",()=>AddPlayersToGrowth(CheckedSquad()));
            squadToggle=ScoutButton("SquadOverviewToggle","收起概览",delegate {
                if(narrowSquad) showNarrowOverview=!showNarrowOverview;
                else overviewHidden=!overviewHidden;
                FitSquadContent(content);
            });
            tools.Controls.AddRange(new Control[]{squadCompare,squadSave,
                ScoutButton("SquadCandidates","候选名单…",ShowScoutCandidates),squadGrow,squadClear,squadToggle,
                CareerButton("SquadCareer",CheckedSquad),ScoutButton("SeasonPlan","阵容与赛季…",OpenSeasonPlan)});
            content.SizeChanged+=delegate { FitSquadContent(content); };
            lstSquad.SizeChanged+=delegate { SizeSquadColumns(); };
            host.Controls.Add(content);
            host.Controls.Add(tools);
            UpdateSquadChecks();
            ShowSquadSummary();
        }

        void SizeSquadColumns()
        {
            int unit=Math.Max(13,lstSquad.Font.Height);
            int[] sizes={0,4,6,3,3,4,4};
            for(int i=1;i<sizes.Length;i++) lstSquad.Columns[i].Width=sizes[i]*unit;
            lstSquad.Columns[0].Width=Math.Max(unit*10,lstSquad.ClientSize.Width-unit*sizes.Sum()-SystemInformation.VerticalScrollBarWidth-3);
        }

        void FitSquadContent(Control content)
        {
            int unit=Math.Max(13,Font.Height);
            narrowSquad=content.ClientSize.Width<unit*49;
            if(!narrowSquad) showNarrowOverview=false;
            squadToggle.Text=narrowSquad?(showNarrowOverview?"返回名单":"球员概览"):(overviewHidden?"展开概览":"收起概览");
            squadPreview.Dock=narrowSquad?DockStyle.Fill:DockStyle.Right;
            if(!narrowSquad) squadPreview.Width=Math.Max(unit*14,content.ClientSize.Width/3);
            lstSquad.Visible=!showNarrowOverview;
            squadPreview.Visible=narrowSquad?showNarrowOverview:!overviewHidden;
            SizeSquadColumns();
        }

        SquadRow SelectedSquadRow()
        {
            return lstSquad.SelectedItems.Count==0?null:lstSquad.SelectedItems[0].Tag as SquadRow;
        }

        Player[] CheckedSquad()
        {
            return lstSquad.CheckedItems.Cast<ListViewItem>().Select(i=>((SquadRow)i.Tag).Player).ToArray();
        }

        void UpdateSquadChecks()
        {
            int n=lstSquad.CheckedItems.Count;
            squadClear.Enabled=n>0;
            squadClear.Text="清空勾选 ("+n+")";
            fullSquadActions.Visible=n==0 && squadQuery.Text.Trim().Length==0;
            squadSave.Enabled=n>0;
            squadGrow.Enabled=n>0 && Safety.On("ability");
            squadCompare.Enabled=n==2;
        }

        // Only read the selected club on roster changes. Filtering and inspecting reuse this snapshot.
        SquadRow ScoutSnapshot(Player p,DateTime? today,ulong club,bool details)
        {
            var row=new SquadRow {Player=p,Loan=GrowthRosterView.LoanLabel(p,club),Health="—"};
            if(p.Born.HasValue && today.HasValue) row.Age=Birthdays.AgeOn(p.Born.Value,today.Value).ToString();
            if(!Safety.On("core") || !RosterPlayerIdentity.Matches(fm.Read,PlayerGuards(p))) return row;
            var block=fm.Read(p.Block,FmLayout.AttrStart+FmLayout.AttrCount);
            if(!FmLayout.ValidBlock(block)) return row;
            row.Block=block;
            row.Positions=string.Join(" ",Enumerable.Range(0,FmLayout.PosCount).Where(i=>block[i]>=15)
                .OrderByDescending(i=>block[i]).Select(i=>Zh.Z(FmLayout.Positions[i])).Take(4));
            if(Safety.On("ability"))
            {
                var ability=fm.Read(p.Tail-FmLayout.AbilityBeforePerson,4);
                if(ability!=null && ability.Length==4)
                {
                    int ca=BitConverter.ToInt16(ability,0),pa=BitConverter.ToInt16(ability,2);
                    row.RawCa=ca;row.RawPa=pa;
                    if(ca>=1 && ca<=200) row.Ca=ca.ToString();
                    if(pa>=1 && pa<=200) row.Pa=pa.ToString();
                    else if(pa>=-100 && pa<0) row.Pa="≤"+PaTop(pa);
                }
            }
            if(Safety.On("injury"))
            {
                try
                {
                    int? count=null;
                    ulong med, begin, end;
                    if(fm.VerifiedCurrentBuild) count=CurrentInjurySnapshot.Capture(fm.Read,fm.Base,p).Count;
                    else if(ReadInjuryList(p,out med,out begin,out end)) count=(int)((end-begin)/8);
                    if(count.HasValue) row.Health=count>0?"受伤":"无";
                }
                catch (InvalidDataException) { }
            }
            if(details)
            {
                var contract=ReadContract(p);
                if(contract!=0)
                {
                    var salary=fm.ReadI32(contract+FmLayout.ContractWage);
                    var expiry=fm.ReadU32(contract+FmLayout.ContractExpiry);
                    if(salary.HasValue && salary>=0 && salary<=10000000)
                        row.Wage=Cur()+" "+Math.Round(salary.Value*Rate()).ToString("N0");
                    if(expiry.HasValue)
                    {
                        DateTime end;
                        if(FmDate.TryDecode(expiry.Value,1900,2200,out end))
                        {
                            row.ContractEnd=end;
                            row.Expiry=end.ToString("yyyy-MM-dd");
                        }
                    }
                }
            }
            return row;
        }

        void ResetSquadWorkbench()
        {
            squadRows.Clear();
            squadBinding=true;
            try { squadClub=0; squadQuery.Clear(); lstSquad.Items.Clear(); }
            finally { squadBinding=false; }
            showNarrowOverview=false;
            FitSquadContent(lstSquad.Parent);
            fullSquadActions.Visible=true;
            lblSquad.Text="";
            UpdateSquadChecks();
            ShowSquadSummary();
        }

        void BindSquadWorkbench(Club club,List<Player> roster)
        {
            if(club==null || club.Addr!=squadClub) ResetSquadWorkbench();
            squadRows.Clear();
            if(club!=null)
            {
                squadClub=club.Addr;
                var day=ReadAgeDisplayDay();
                foreach(var p in roster.OrderBy(x=>x.Name))
                {
                    try { squadRows.Add(ScoutSnapshot(p,day,club.Addr,false)); }
                    catch (InvalidDataException) { squadRows.Add(new SquadRow {Player=p,Health="—",Loan="待确认"}); }
                }
            }
            DisplaySquadRows();
        }

        void OrderSquad(int column)
        {
            if(squadOrder>=0) lstSquad.Columns[squadOrder].Text=SquadHeaders[squadOrder];
            squadDescending=column==squadOrder ? !squadDescending : column==3 || column==4;
            squadOrder=column;
            lstSquad.Columns[column].Text=SquadHeaders[column]+(squadDescending?"↓":"↑");
            DisplaySquadRows(new HashSet<Player>(CheckedSquad()));
        }

        IEnumerable<SquadRow> OrderedSquadRows()
        {
            if(squadOrder<0) return squadRows;
            Func<SquadRow,string> key=r=> {
                switch(squadOrder)
                {
                    case 0:return r.Player.DisplayName;
                    case 1:return r.Age;
                    case 2:return r.Positions;
                    case 3:return r.Ca;
                    case 4:return r.Pa;
                    case 5:return r.Loan;
                    default:return r.Health;
                }
            };
            var known=squadRows.OrderBy(r=>key(r)=="—" || key(r)==ScoutUnknown || key(r)=="待确认");
            if(squadOrder==1 || squadOrder==3 || squadOrder==4)
            {
                Func<SquadRow,int> number=r=>{
                    int n;
                    return int.TryParse(key(r).TrimStart('≤'),out n)?n:0;
                };
                return squadDescending?known.ThenByDescending(number):known.ThenBy(number);
            }
            return squadDescending?known.ThenByDescending(key):known.ThenBy(key);
        }

        void DisplaySquadRows(HashSet<Player> retainChecks=null)
        {
            var previous=SelectedSquadRow();
            string query=squadQuery.Text.Trim();
            if(showNarrowOverview)
            {
                showNarrowOverview=false;
                FitSquadContent(lstSquad.Parent);
            }
            var club=lstSquadClubs.SelectedItem as Club;
            squadBinding=true;
            lstSquad.BeginUpdate();
            try
            {
                lstSquad.Items.Clear();
                foreach(var row in OrderedSquadRows())
                {
                    if(query.Length>0 && !row.Player.Matches(query)) continue;
                    var item=new ListViewItem(new[]{row.Player.DisplayName,row.Age,row.Positions,row.Ca,row.Pa,row.Loan,row.Health})
                        { Tag=row, Checked=retainChecks!=null && retainChecks.Contains(row.Player),
                          ToolTipText=row.Player.DisplayName+"   UID "+row.Player.Uid+"   "+row.Positions };
                    if(row.Health=="受伤") item.ForeColor=UiErrorInk;
                    else if(row.Block==null) item.ForeColor=UiMuted;
                    lstSquad.Items.Add(item);
                    if(previous!=null && row.Player.Uid==previous.Player.Uid) item.Selected=true;
                }
                if(lstSquad.SelectedItems.Count==0 && lstSquad.Items.Count>0) lstSquad.Items[0].Selected=true;
            }
            finally { lstSquad.EndUpdate(); squadBinding=false; }
            if(lstSquad.SelectedItems.Count>0) lstSquad.SelectedItems[0].EnsureVisible();
            lblSquad.Text=club==null?"选择俱乐部查看球队名单":club.Name+"　"+squadRows.Count+" 名球员　"+
                (query.Length>0?"匹配 "+lstSquad.Items.Count+" 人，清除搜索后可用全队操作":
                    squadRows.Count(x=>x.Health=="受伤")+" 人已确认受伤　双击打开资料，清空勾选后可用全队操作")+
                (squadRows.Any(x=>x.Block==null)?"　部分资料未核实":"");
            UpdateSquadChecks();
            ShowSquadSummary();
        }

        void ShowSquadSummary()
        {
            var row=SelectedSquadRow();
            squadHighlights.Rows.Clear();
            squadCaption.Text=row==null?"球员概览":row.Player.DisplayName+"\nUID "+row.Player.Uid+"   "+row.Positions+
                "\nCA "+row.Ca+"   PA "+row.Pa+"   "+row.Loan;
            squadHighlights.SetEmptyMessage(row==null?"选中球员查看关键属性。":"未核实属性，请刷新名单。");
            if(row==null || row.Block==null) return;
            var profile=row.Profile;
            squadHighlights.Columns[0].HeaderText=profile.Name+" · 核心";
            foreach(var k in profile.Core)
                squadHighlights.Rows.Add(Zh.Attr(FmLayout.Attrs[k]),ToDisplay(row.Block[FmLayout.AttrStart+k]));
            squadHighlights.ClearSelection();
        }
    }
}
