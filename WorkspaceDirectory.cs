// Modified build, 2026-12-12. GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Fm24Editor
{
    // Only the visible page is materialized as native list items. Filtering and exact
    // identity lookup always use the whole published directory, never the current page.
    sealed class DirectoryBar : TableLayoutPanel
    {
        internal const int PageSize = 200;
        readonly string title;
        readonly TextBox input;
        readonly Func<ListBox> currentList;
        readonly Label caption, range;
        readonly Button previous, next, clear;
        readonly TableLayoutPanel pages;
        readonly Action filter;
        int start;
        bool paging;
        Club requestedClub;
        internal bool Filling { get; private set; }

        internal DirectoryBar(string name, string title, TextBox input, Func<ListBox> currentList, Action filter,
            Action<DirectoryBar> locateManaged = null)
        {
            Name = name + "Directory";
            this.title = title;
            this.input = input;
            this.currentList = currentList;
            this.filter = filter;
            Dock = DockStyle.Top;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(0, 0, 0, 8);
            Margin = Padding.Empty;
            var person=input as PlayerNameBox;
            ColumnCount = person==null && locateManaged==null?2:3;
            RowCount = 3;
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            if(person!=null)ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            for (int i = 0; i < 3; i++) RowStyles.Add(new RowStyle(SizeType.AutoSize));
            caption = new Label { Name = name + "Count", Text = title + "   Ctrl+F", AutoSize = true,
                ForeColor = MainForm.UiMuted, Margin = new Padding(0, 3, 0, 5), UseMnemonic = false };
            Controls.Add(caption, 0, 0);
            SetColumnSpan(caption, ColumnCount);
            input.Name = name + "Query";
            input.AccessibleName = title + "（Ctrl+F）";
            input.Margin = Padding.Empty;
            input.Dock = DockStyle.None;
            input.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            input.TabIndex = 0;
            clear = SmallButton(name + "Clear", "×", "清空搜索（Esc）");
            clear.Margin = new Padding(3, 0, 0, 0);
            clear.Enabled = false;
            clear.Click += delegate { input.Clear(); input.Focus(); };
            Controls.Add(input, 0, 1);
            if(locateManaged!=null)
            {
                var home=SmallButton(name+"Managed","本队","重新定位当前执教俱乐部");
                home.Margin=new Padding(3,0,0,0);
                home.Click+=delegate { locateManaged(this); };
                Controls.Add(home,1,1);
            }
            if(person!=null)
            {
                var paste=SmallButton(name+"Paste","粘贴","粘贴姓名或 UID，替换当前搜索");
                paste.Margin=new Padding(3,0,0,0);
                paste.Click+=delegate {person.Focus();person.PasteName(true);};
                Controls.Add(paste,1,1);
            }
            Controls.Add(clear, ColumnCount-1, 1);
            pages = new TableLayoutPanel { Name = name + "Paging", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Top, ColumnCount = 3, RowCount = 1, Margin = new Padding(0, 4, 0, 0), Visible = false };
            pages.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            pages.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            pages.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            previous = SmallButton(name + "Previous", "‹", "上一页");
            next = SmallButton(name + "Next", "›", "下一页");
            range = new Label { Name = name + "Range", Anchor = AnchorStyles.None, AutoSize = true, Margin = Padding.Empty,
                ForeColor = MainForm.UiMuted };
            pages.Controls.Add(previous, 0, 0);
            pages.Controls.Add(range, 1, 0);
            pages.Controls.Add(next, 2, 0);
            Controls.Add(pages, 0, 2);
            SetColumnSpan(pages, ColumnCount);
            previous.Click += delegate { MovePage(-1); };
            next.Click += delegate { MovePage(1); };
            input.TextChanged += delegate
            {
                start = 0;
                clear.Enabled = input.TextLength > 0;
                if(requestedClub==null)filter();
            };
            input.KeyDown += HandleSearchKey;
        }

        static Button SmallButton(string name, string text, string description)
        {
            var button = new Button { Name = name, Text = text, AccessibleName = description, CausesValidation = false };
            MainForm.StyleButton(button);
            button.Padding = button.Margin = Padding.Empty;
            button.Size = new Size(30, 25);
            button.AutoSize = true;
            button.Anchor = AnchorStyles.None;
            return button;
        }

        void HandleSearchKey(object sender, KeyEventArgs e)
        {
            var text = input as FinderSearchTextBox;
            if (text != null && text.ImeActive) return;
            if (e.KeyData == Keys.Down || e.KeyData == Keys.Enter)
            {
                var list = currentList();
                if (list.Items.Count > 0 && list.Enabled)
                {
                    if (list.SelectedIndex < 0) list.SelectedIndex = 0;
                    list.Focus();
                }
            }
            else return;
            e.SuppressKeyPress = true;
        }

        void MovePage(int step)
        {
            if (paging || Filling || !(step < 0 ? previous : next).Enabled) return;
            start += step * PageSize;
            paging = true;
            try { filter(); }
            finally { paging = false; }
        }

        // One bind only. Keep the full directory browsable and never turn navigation into a check.
        internal void Locate(Club club)
        {
            if(club==null || Filling || paging)return;
            requestedClub=club;
            try { input.Clear(); filter(); }
            finally { requestedClub=null; }
        }

        internal void Bind<T>(IList<T> matches, T selected, bool selectOnly, string emptyMessage,
            Func<T, bool> isChecked = null) where T : class
        {
            int count = matches.Count;
            if(requestedClub!=null)selected=requestedClub as T;
            int index = selected == null || paging ? -1 : matches.IndexOf(selected);
            if (index >= 0) start = index / PageSize * PageSize;
            else if (start >= count) start = 0;
            int length = Math.Min(PageSize, count - start);
            var items = new object[length];
            for (int i = 0; i < length; i++) items[i] = matches[start + i];
            var list = currentList();
            Filling = true;
            list.BeginUpdate();
            try
            {
                list.Items.Clear();
                list.Items.AddRange(items);
                if (isChecked != null)
                {
                    var checks = (CheckedListBox)list;
                    for (int i = 0; i < length; i++)
                        if (isChecked((T)items[i])) checks.SetItemChecked(i, true);
                }
                if(requestedClub!=null && index>=0)
                {
                    list.SelectedIndex=index-start;
                    list.TopIndex=Math.Max(0,list.SelectedIndex-1);
                }
                else if (isChecked==null && index >= 0) list.SelectedIndex = index - start;
                else if (isChecked==null && selectOnly && count == 1) list.SelectedIndex = 0;
            }
            finally { list.EndUpdate(); Filling = false; }

            caption.Text = count == 0 ? emptyMessage : title + "  ·  " + count.ToString("N0");
            previous.Enabled = start > 0;
            next.Enabled = start + length < count;
            range.Text = count == 0 ? "" : (start / PageSize + 1) + " / " + ((count + PageSize - 1) / PageSize);
            pages.Visible = count > PageSize;
        }
    }

    partial class MainForm
    {
        DirectoryBar playerDirectory, staffDirectory, clubDirectory, squadDirectory, growDirectory;
        const string PlayerSearchHint = "球员搜索   Ctrl+F";
        const string StaffSearchHint = "职员搜索   Ctrl+F";

        string ClubSearchHint()
        {
            return clubs.Count != 0 ? "未找到俱乐部" : fm == null ? "请先挂接并扫描" : "未收录俱乐部，查看连接详情";
        }

        static Club RebindSelectedClub(IList<Club> matches, Club previous)
        {
            if (previous == null) return null;
            return matches.FirstOrDefault(c => c == previous ||
                previous.Addr != 0 && c.Addr == previous.Addr && c.Uid == previous.Uid);
        }

        // Full scans already sort names. Local roster refreshes append new
        // snapshots; rebuild the display order only on the next name search.
        List<Player> playerNameOrder;
        void PublishPlayerDirectory(ScanResult scan)
        {
            players = playerNameOrder = scan.Players;
            rosterIndex = scan.RosterIndex;
        }

        List<Player> RankedPlayers(string query)
        {
            int uid;
            if (PlayerNames.TryUid(query, out uid)) return RosterIndex.ForUid(uid).ToList();
            string key = PlayerNames.QueryKey(query);
            var exact = new List<Player>();
            var prefix = new List<Player>();
            var other = new List<Player>();
            if (playerNameOrder == null) playerNameOrder = players.OrderBy(p => p.Name).ToList();
            foreach (var player in playerNameOrder)
            {
                switch (player.NameRank(key))
                {
                    case 0: exact.Add(player); break;
                    case 1: prefix.Add(player); break;
                    case 2: other.Add(player); break;
                }
            }
            exact.AddRange(prefix);
            exact.AddRange(other);
            return exact;
        }

        // Finder, squad and development views use the same exact-UID route.
        // Let the selection event do the one and only profile load.
        void OpenPlayerProfile(Player requested)
        {
            if (requested == null || requested.Uid <= 0 || !btnScan.Enabled) return;
            var current = RosterIndex.Unique(requested.Uid);
            if (current == null)
            {
                ShowOperationFeedback(FeedbackKind.Failed, "无法在当前名单中唯一确认这名球员，请刷新名单后重试。");
                return;
            }
            ((TabControl)squadPage.Parent).SelectedIndex = 0;
            string query = "#" + current.Uid;
            if (txtPlayerSearch.Text != query) txtPlayerSearch.Text = query;
            else FilterPlayerResults(current);
            if (lstPlayers.SelectedItem == current) LoadPlayer(current);
            else lstPlayers.SelectedItem = current;
        }

        void OpenSquadSelection()
        {
            var row = SelectedSquadRow();
            if (row != null && CheckFinderSave()) OpenPlayerProfile(row.Player);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.F) && squadPage != null)
            {
                var tabs = squadPage.Parent as TabControl;
                var target = tabs == null ? null : WorkspaceSearch(tabs.SelectedIndex);
                if (target != null && target.CanFocus && target.Focus())
                {
                    target.SelectAll();
                    return true;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        TextBox WorkspaceSearch(int page)
        {
            switch (page)
            {
                case 0: return txtPlayerSearch;
                case 1: return txtStaffSearch;
                case 2: return txtClubSearch;
                case 3: return lstSquad.ContainsFocus || squadQuery.ContainsFocus ? squadQuery : txtSquadClubSearch;
                case 4: return showGrowthQueue || gridGrow.ContainsFocus || txtGrowPlayerSearch.ContainsFocus ? txtGrowPlayerSearch : txtGrowClubSearch;
                case 5: return fName;
                case 6: return sfName;
                case 7:
                    if (txtPrizeSearch.Visible) return txtPrizeSearch;
                    return registrationHost.Controls.Find("RegistrationPlayerSearch", true).OfType<TextBox>().FirstOrDefault(t => t.Visible)
                        ?? registrationHost.Controls.Find("LeagueCompetitionSearch", true).OfType<TextBox>().FirstOrDefault(t => t.Visible);
                default: return null;
            }
        }
    }
}
