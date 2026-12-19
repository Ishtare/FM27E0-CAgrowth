// Modified build v1.1.24, 2026-11-20. GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Fm24Editor
{
    sealed class WorkspaceGrid : DataGridView
    {
        static readonly Color FrameColor=Color.FromArgb(194,204,217);
        internal Func<bool> OpenSelectedResult { get; set; }
        internal Func<bool> ToggleCurrentResultCheck { get; set; }
        internal bool UpdatingRows { get; private set; }
        internal event EventHandler RowsUpdated;
        string emptyMessage;
        bool filteredOut;

        internal void SetEmptyMessage(string message, bool noVisibleRows = false)
        {
            AccessibleDescription = RowCount == 0 || noVisibleRows ? message : null;
            if (emptyMessage == message && filteredOut == noVisibleRows) return;
            emptyMessage = message;
            filteredOut = noVisibleRows;
            Invalidate();
        }

        protected override void OnRowsAdded(DataGridViewRowsAddedEventArgs e)
        {
            if (emptyMessage != null && !filteredOut) AccessibleDescription = null;
            base.OnRowsAdded(e);
        }

        protected override void OnRowsRemoved(DataGridViewRowsRemovedEventArgs e)
        {
            if (RowCount == 0) AccessibleDescription = emptyMessage;
            base.OnRowsRemoved(e);
        }

        public WorkspaceGrid()
        {
            DoubleBuffered = true;
            BorderStyle=BorderStyle.FixedSingle;
            AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if ((RowCount == 0 || filteredOut) && !string.IsNullOrEmpty(emptyMessage))
            {
                int top = ColumnHeadersVisible ? ColumnHeadersHeight : 0;
                var area = new Rectangle(12, top + 8, ClientSize.Width - 24, ClientSize.Height - top - 16);
                if (area.Width > 0 && area.Height >= Font.Height)
                    TextRenderer.DrawText(e.Graphics, emptyMessage, Font, area, MainForm.UiMuted,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                        TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            }
            if(BorderStyle==BorderStyle.FixedSingle)
                ControlPaint.DrawBorder(e.Graphics,ClientRectangle,SystemInformation.HighContrast?SystemColors.WindowFrame:FrameColor,
                    ButtonBorderStyle.Solid);
        }

        protected override bool ProcessDialogKey(Keys keyData)
        {return HandleResultKey(keyData) || base.ProcessDialogKey(keyData);}

        protected override bool ProcessDataGridViewKey(KeyEventArgs e)
        {return HandleResultKey(e.KeyData) || base.ProcessDataGridViewKey(e);}

        bool HandleResultKey(Keys key)
        {
            if (key == Keys.Space && ToggleCurrentResultCheck != null) return ToggleCurrentResultCheck();
            return key == Keys.Enter && OpenSelectedResult != null && OpenSelectedResult();
        }

        internal void UpdateRows(Action update)
        {
            if (UpdatingRows) { update(); return; }
            UpdatingRows = true;
            SuspendLayout();
            try { update(); }
            finally
            {
                ResumeLayout(false);
                UpdatingRows = false;
                Invalidate();
                var handler = RowsUpdated;
                if (handler != null) handler(this, EventArgs.Empty);
            }
        }

        internal DataGridViewRow ResultRow(object identity, params object[] values)
        {
            var row = (DataGridViewRow)RowTemplate.Clone();
            row.CreateCells(this, values);
            row.Tag = identity;
            return row;
        }

        internal void ReplaceResults(DataGridViewRow[] rows)
        {
            UpdateRows(() =>
            {
                Rows.Clear();
                if (rows.Length > 0) Rows.AddRange(rows);
                ClearSelection();
                SetEmptyMessage("没有符合条件的记录，请调整筛选条件。");
            });
        }
    }

    partial class MainForm
    {
        readonly ComboBox playerAttributeCategory=new ComboBox{Name="PlayerAttributeCategory",DropDownStyle=ComboBoxStyle.DropDownList,Width=144};
        readonly TextBox playerAttributeSearch = new FinderSearchTextBox { Name = "PlayerAttributeSearch", Width = 140 };
        readonly TextBox staffAttributeSearch=new FinderSearchTextBox{Name="StaffAttributeSearch",Width=190};
        static readonly Color UiGridHeader=Color.FromArgb(239,243,249),UiGridSelection=Color.FromArgb(224,235,254);
        internal static void StyleWorkspaceGrid(DataGridView grid)
        {
            grid.EnableHeadersVisualStyles=false;grid.ColumnHeadersHeight=Math.Max(36,grid.Font.Height+12);grid.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
            grid.BackgroundColor=Color.White;grid.BorderStyle=BorderStyle.FixedSingle;grid.GridColor=UiLine;
            grid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;
            var header=grid.ColumnHeadersDefaultCellStyle;
            header.BackColor=header.SelectionBackColor=UiGridHeader;
            header.ForeColor=header.SelectionForeColor=UiMuted;
            header.Font=UiBoldFont;header.WrapMode=DataGridViewTriState.False;
            grid.RowTemplate.Height=Math.Max(30,grid.Font.Height+10);
            var body=grid.DefaultCellStyle;
            body.BackColor=Color.White;body.ForeColor=UiInk;body.Padding=new Padding(4,2,4,2);
            body.SelectionBackColor=UiGridSelection;body.SelectionForeColor=UiInk;
            grid.AlternatingRowsDefaultCellStyle.BackColor=UiInset;
        }
        void PolishWorkspace(Control root)
        {
            foreach(Control control in root.Controls)
            {
                var grid=control as DataGridView;
                if(grid!=null)
                {
                    StyleWorkspaceGrid(grid);
                }
                var button=control as Button;
                if(button!=null && button.FlatStyle!=FlatStyle.Flat)StyleButton(button);
                var list=control as ListBox;
                if(list!=null){list.BackColor=Color.White;list.ForeColor=UiInk;list.BorderStyle=BorderStyle.FixedSingle;list.IntegralHeight=false;list.HorizontalScrollbar=true;}
                var tabs=control as TabControl;
                if(tabs!=null && !(tabs is ContentTabs)){tabs.Padding=new Point(12,6);foreach(TabPage page in tabs.TabPages){page.BackColor=Color.White;}}
                PolishWorkspace(control);
            }
        }
        Control BuildPlayerAttributeToolbar()
        {
            var bar=WrappingBar("PlayerAttributeToolbar");
            playerAttributeCategory.Items.AddRange(new object[]{"全部属性","技术","精神","身体与惯用脚","门将","隐藏与性格"});playerAttributeCategory.SelectedIndex=0;
            bar.Controls.Add(FieldGroup(FieldLabel("类别"),playerAttributeCategory));
            bar.Controls.Add(FieldGroup(FieldLabel("查找属性"),playerAttributeSearch));
            var reset = new Button { Name = "ResetPlayerAttributesFilter", Text = "清除筛选", AutoSize = true };
            StyleButton(reset);
            reset.Click += delegate { playerAttributeSearch.Clear(); playerAttributeCategory.SelectedIndex = 0; };
            bar.Controls.Add(reset);
            playerAttributeCategory.SelectedIndexChanged+=delegate{ApplyPlayerAttributeFilter();};
            playerAttributeSearch.TextChanged+=delegate{ApplyPlayerAttributeFilter();};
            return bar;
        }
        static readonly int[] AttributeGroups = BuildAttributeGroups();
        static int[] BuildAttributeGroups()
        {
            var groups = Enumerable.Repeat(1, 54).ToArray();
            foreach(int i in new[]{41,44,47,48,49})groups[i]=5;
            foreach(int i in new[]{11,12,13,14,15,16,19,21,31,32,33})groups[i]=4;
            foreach(int i in new[]{24,25,34,36,37,38,39,42,46,50})groups[i]=3;
            foreach(int i in new[]{17,18,20,26,28,29,40,43,45,51,52,53})groups[i]=2;
            return groups;
        }
        void ApplyPlayerAttributeFilter()
        {
            int selected = playerAttributeCategory.SelectedIndex;
            ApplyAttributeFilter(gridAttrs, playerAttributeSearch.Text, selected);
        }
        Control BuildStaffAttributeToolbar()
        {
            var bar=WrappingBar("StaffAttributeToolbar");
            bar.Controls.Add(FieldGroup(FieldLabel("筛选属性名称"),staffAttributeSearch));
            var reset = new Button {Name="ResetStaffAttributesFilter", Text="清除筛选", AutoSize=true};
            StyleButton(reset);
            reset.Click += delegate {staffAttributeSearch.Clear();};
            bar.Controls.Add(reset);
            staffAttributeSearch.TextChanged+=delegate{ApplyStaffAttributeFilter();};return bar;
        }
        void ApplyStaffAttributeFilter()
        {
            ApplyAttributeFilter(gridStaff, staffAttributeSearch.Text, 0);
        }

        static void ApplyAttributeFilter(WorkspaceGrid grid, string text, int category)
        {
            if (grid.Rows.Count == 0 || !grid.EndEdit()) return;
            string query = text.Trim();
            grid.UpdateRows(() =>
            {
                grid.CurrentCell = null;
                int shown = 0;
                foreach (DataGridViewRow row in grid.Rows)
                {
                    int group = row.Index < AttributeGroups.Length ? AttributeGroups[row.Index] : 5;
                    bool match = (category <= 0 || category == group) && (query.Length == 0 ||
                        Convert.ToString(row.Cells[0].Value).IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0);
                    if (match) shown++;
                    if (row.Visible != match) row.Visible = match;
                }
                grid.SetEmptyMessage("没有匹配的属性，请清除筛选。", shown == 0);
            });
        }
        static TableLayoutPanel ManagementForm(string name)
        {
            var table=new TableLayoutPanel{Name=name,Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,
                ColumnCount=2,Padding=new Padding(12),Margin=Padding.Empty};
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,38));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,62));
            return table;
        }
        static void AddManagementNote(TableLayoutPanel table,int row,Label note)
        {
            note.Dock=DockStyle.Fill;
            table.Controls.Add(note,0,row);
            table.SetColumnSpan(note,2);
        }
        static void MountManagementForm(TabPage page,TableLayoutPanel table)
        {
            foreach(Control input in table.Controls)
            {
                if(input is TextBox || input is NumericUpDown)input.Anchor=AnchorStyles.Left|AnchorStyles.Right;
                else if(input is Label)input.Dock=DockStyle.Fill;
            }
            page.Controls.Add(table);
        }
        readonly Button btnApplyClub=new Button{Name="ApplyClubChanges",Text="应用俱乐部修改",Width=145,Enabled=false};
        readonly Button btnReloadClub=new Button{Name="ReloadClub",Text="重新加载",Width=96,Enabled=false};
        readonly Button btnFreezeClub=new Button{Name="FreezeClubFunds",Text="冻结资金",Width=100,Enabled=false};
        readonly Button btnClubSponsors=new Button{Name="EditClubSponsors",Text="赞助合同…",Width=110,Enabled=false};

        TabPage BuildClubManagementTab()
        {
            var page=new TabPage("俱乐部管理");var split=splitClubs=new SplitContainer{Dock=DockStyle.Fill};
            split.Panel1.Controls.Add(lstClubs);
            clubDirectory = new DirectoryBar("Club", "俱乐部", txtClubSearch, () => lstClubs, FilterClubs, LocateManagedClub);
            split.Panel1.Controls.Add(clubDirectory);
            var sections=new TabControl{Name="ClubManagementSections",Dock=DockStyle.Fill};
            var money=new TabPage("资金与预算"){AutoScroll=true};var facilities=new TabPage("设施与球场"){AutoScroll=true};var identity=new TabPage("资料与票务"){AutoScroll=true};sections.TabPages.AddRange(new[]{money,facilities,identity});
            var finance=ManagementForm("ClubFinanceForm");AddCurRow(finance,0,"俱乐部结余（{C}）",txtBalance);AddCurRow(finance,1,"剩余转会预算（{C}）",txtTransfer);AddCurRow(finance,2,"下赛季转会预算（{C}）",txtTransferNext);AddCurRow(finance,3,"周薪预算（{C}）",txtWage);
            AddRow(finance,4,"年薪预算参考",lblWageYear);AddRow(finance,5,"当前周薪总额",lblWageSpend);
            AddManagementNote(finance,6,lblStoredPounds);
            AddManagementNote(finance,7,new Label{Text="金额按顶部显示货币换算。换算率可在“显示货币”中调整。",AutoSize=true,ForeColor=UiMuted,Margin=new Padding(0,14,0,0)});
            MountManagementForm(money,finance);
            foreach(var box in new[]{txtBalance,txtTransfer,txtTransferNext,txtWage,txtTicketPrice})box.TextAlign=HorizontalAlignment.Right;
            var infrastructure=ManagementForm("ClubFacilitiesForm");for(int i=0;i<numFacility.Length;i++)AddRow(infrastructure,i,FacilityLayout.Titles[i]+"（1–20）",BuildFacilityEditor(i));
            AddRow(infrastructure,5,"俱乐部声望",numReputation);AddRow(infrastructure,6,"球场容量",numCapacity);AddRow(infrastructure,7,"已用座位",numUsedCap);
            AddManagementNote(infrastructure,8,new Label{Name="FacilityScopeNote",Text="设施按当前俱乐部逐项核对。未通过抽样的类别、原值异常或归属不明的项目保持只读。",AutoSize=true,ForeColor=UiMuted,Margin=new Padding(0,12,0,0)});
            MountManagementForm(facilities,infrastructure);
            var details=ManagementForm("ClubTicketForm");AddRow(details,0,"俱乐部全名",txtClubName);AddRow(details,1,"俱乐部简称",txtClubShort);AddRow(details,2,"季票持有者",numSeasonTickets);AddCurRow(details,3,"平均单场票价（{C}）",txtTicketPrice);
            AddManagementNote(details,4,new Label{Text="票价可从“未设置”状态录入。名称长度、票价及人数按当前资料检查。",AutoSize=true,ForeColor=UiMuted,Margin=new Padding(0,14,0,0)});
            MountManagementForm(identity,details);
            lblClub.Dock=DockStyle.Top;lblClub.Padding=new Padding(4,10,4,4);lblClub.ForeColor=UiInk;
            WrapDockedLabel(lblClub);
            if(string.IsNullOrEmpty(lblClub.Text))lblClub.Text="选择俱乐部后查看和编辑资料";
            var actions=new FlowLayoutPanel{Name="ClubActions",Dock=DockStyle.Bottom,AutoSize=true,WrapContents=true,Padding=new Padding(0,8,0,0)};
            StyleButton(btnApplyClub,WorkspaceButtonRole.Primary);
            foreach(var button in new[]{btnApplyClub,btnReloadClub,btnFreezeClub,btnClubSponsors})actions.Controls.Add(button);
            btnApplyClub.Click+=delegate{ApplyClub();};btnReloadClub.Click+=delegate{LoadClub(loadedClub);};
            btnFreezeClub.Click+=delegate{if(loadedClub!=null)lblStatus.Text=FreezeMoney(loadedClub)+" 项资金已冻结，详情见冻结管理。";};
            btnClubSponsors.Click+=delegate{SponsorsDialog();};
            split.Panel2.Controls.Add(sections);split.Panel2.Controls.Add(actions);split.Panel2.Controls.Add(lblClub);page.Controls.Add(split);
            lstClubs.SelectedIndexChanged+=delegate{LoadClub(lstClubs.SelectedItem as Club);};return page;
        }
        TabPage BuildReadableLogTab()
        {
            var page=new TabPage("变更记录");
            var heading=new Label{Text="变更记录\n选中记录查看详情。普通记录仅可在原挂接会话和原存档中撤销，过期后可继续查阅。成长与属性方案按整组撤销。",Dock=DockStyle.Top,Height=60,Padding=new Padding(4,8,4,4),ForeColor=UiMuted};
            WrapDockedLabel(heading);
            var detail=new TextBox{Name="ChangeDetails",Dock=DockStyle.Bottom,Height=110,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both,WordWrap=false,BackColor=UiInset,Font=new Font(FontFamily.GenericMonospace,9)};
            lstLog.Font=Font;lstLog.FormattingEnabled=true;lstLog.Format+=(sender,e)=>{var change=e.ListItem as Change;if(change!=null)e.Value=(change.Undone?"[已撤销] ":"")+change.When.ToString("HH:mm:ss")+"  "+change.What;};
            lstLog.SelectedIndexChanged+=delegate{detail.Text=string.Join(Environment.NewLine,lstLog.SelectedItems.Cast<object>().Select(item=>item.ToString()).ToArray());};
            var actions=new FlowLayoutPanel{Name="ChangeActions",Dock=DockStyle.Bottom,AutoSize=true,WrapContents=true,Padding=new Padding(0,8,0,0)};
            var selected=new Button{Name="UndoSelectedChanges",Text="撤销所选",Width=105};var all=new Button{Name="UndoAllChanges",Text="撤销本次全部",Width=125};var copy=new Button{Text="复制选中详情",Width=125};
            StyleButton(selected,WorkspaceButtonRole.Undo);StyleButton(all,WorkspaceButtonRole.Undo);
            foreach(var button in new[]{selected,all,copy})actions.Controls.Add(button);
            selected.Click+=delegate{UndoSelected();};all.Click+=delegate{UndoAll();};copy.Click+=delegate{if(detail.Text.Length>0)try{Clipboard.SetText(detail.Text);}catch(Exception ex){MessageBox.Show(ex.Message,"复制未完成");}};
            page.Controls.Add(lstLog);page.Controls.Add(detail);page.Controls.Add(actions);page.Controls.Add(heading);return page;
        }
        TabPage BuildReadableFreezeTab()
        {
            var page=new TabPage("冻结管理");lblFreeze.Height=66;lblFreeze.Padding=new Padding(4,8,4,4);lblFreeze.ForeColor=UiMuted;
            var actions=new FlowLayoutPanel{Name="FreezeActions",Dock=DockStyle.Bottom,AutoSize=true,WrapContents=true,Padding=new Padding(0,8,0,0)};
            var selected=new Button{Text="停止所选冻结",Width=130};var all=new Button{Text="停止全部冻结",Width=130};StyleButton(selected,WorkspaceButtonRole.Primary);StyleButton(all);actions.Controls.Add(selected);actions.Controls.Add(all);
            selected.Click+=delegate{foreach(var item in lstFreeze.SelectedItems.Cast<Freeze>().ToList())StopFreeze(item,"已停止");RefreshFreezeList();};all.Click+=delegate{StopAllFreezes("已停止");};
            page.Controls.Add(lstFreeze);page.Controls.Add(actions);page.Controls.Add(lblFreeze);RefreshFreezeList();return page;
        }
        void BuildSquadActions(FlowLayoutPanel bar,Button heal,Button maximize,Button restore,Button freeze)
        {
            bar.Controls.Clear();bar.Padding=new Padding(0,8,0,0);heal.Text="治疗全队伤病";restore.Text="恢复全队状态";
            StyleButton(restore,WorkspaceButtonRole.Primary);StyleButton(heal);bar.Controls.Add(restore);bar.Controls.Add(heal);
            StyleButton(btnRefreshSquad);bar.Controls.Add(btnRefreshSquad);
            var more=new Button{Name="SquadMoreActions",Text="更多批量操作…",Width=145};StyleButton(more);bar.Controls.Add(more);
            var menu=new ContextMenuStrip();menu.Items.Add(MenuGroup("属性与冻结",maximize,freeze));menu.Opening+=delegate{RefreshCommandMenu(menu.Items);};more.Click+=delegate{menu.Show(more,new Point(0,more.Height));};more.ContextMenuStrip=menu;
        }
        void OrganizeFinderToolbar(FlowLayoutPanel bar,Button search,WorkspaceGrid grid, Label summary)
        {
            bar.BackColor=UiInset;bar.Padding=new Padding(10,4,10,4);
            StyleButton(search,WorkspaceButtonRole.Primary);search.Text="搜索名单";search.AutoSize=true;search.Width=110;
            bar.SetFlowBreak(bar.Controls[bar.Controls.IndexOf(search)-1], true);
            var reset = new Button { Name = grid == gridFind ? "ResetPlayerFinder" : "ResetStaffFinder",
                Text = "重置条件", AutoSize = true };
            StyleButton(reset);
            bar.Controls.Add(reset);
            search.EnabledChanged += delegate { reset.Enabled = search.Enabled; };
            // Capture the actual initial values so defaults cannot drift between the two forms.
            var fields = bar.Controls.Cast<Control>().SelectMany(c => c.Controls.Cast<Control>().Concat(new[] { c })).ToList();
            var defaults = fields.OfType<NumericUpDown>().ToDictionary(x => x, x => x.Value);
            var initial = summary.Text;
            grid.SetEmptyMessage("设置筛选条件，按 Enter 搜索名单。");
            reset.Click += delegate
            {
                if (!search.Enabled) return;
                foreach (var input in fields.OfType<TextBox>()) input.Clear();
                foreach (var input in fields.OfType<ComboBox>()) input.SelectedIndex = 0;
                foreach (var input in fields.OfType<CheckBox>()) input.Checked = false;
                foreach (var pair in defaults) pair.Key.Value = pair.Value;
                if (grid == gridStaffFind)
                {
                    grid.Columns[4].HeaderText = "属性一";
                    grid.Columns[5].HeaderText = "属性二";
                }
                grid.UpdateRows(() => grid.Rows.Clear());
                grid.SetEmptyMessage("已恢复默认条件，按 Enter 重新搜索。");
                summary.Text = initial;
                fields.OfType<TextBox>().First().Focus();
            };
        }

        FinderFilterBar FinderFilters(string name)
        {
            var bar = new FinderFilterBar();
            WrappingBar(name, bar);
            return bar;
        }

        void AddFinderOpenButton<T>(FlowLayoutPanel bar,Button search,WorkspaceGrid results,string name,Action<T> open) where T:class
        {
            var button=new Button{Name=name,Text="打开资料",AutoSize=true,Width=100,Enabled=false};
            StyleButton(button);bar.Controls.Add(button);
            Func<T> selected=()=>results.CurrentRow!=null && results.CurrentRow.Selected?results.CurrentRow.Tag as T:null;
            Action update=()=>{if(!results.UpdatingRows)button.Enabled=search.Enabled && selected()!=null;};
            results.RowsUpdated+=delegate{update();};
            results.CurrentCellChanged+=delegate{update();};
            results.SelectionChanged+=delegate{update();};
            results.RowsRemoved+=delegate{update();};
            search.EnabledChanged+=delegate{update();};
            results.OpenSelectedResult=()=>
            {
                var item=selected();
                if(!button.Enabled || item==null)return false;
                open(item);
                return true;
            };
            button.Click+=delegate{results.OpenSelectedResult();};
            results.CellDoubleClick+=(sender,args)=>
            {
                if(!search.Enabled || args.RowIndex<0 || (args.ColumnIndex>=0 && results.Columns[args.ColumnIndex] is DataGridViewCheckBoxColumn))return;
                var item=results.Rows[args.RowIndex].Tag as T;
                if(item!=null)open(item);
            };
        }
    }
}
