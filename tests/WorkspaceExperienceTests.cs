// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace Fm24Editor
{
    partial class MainForm
    {
        internal static void CheckWorkspaceExperience(Action<bool,string> check)
        {
            using (var form = new MainForm(false, false))
            {
                form.freezeTimer.Stop();
                form.CheckNamePaste(check);
                form.CheckDirectoryNavigation(check);
                form.CheckWorkspaceFilters(check);
                form.CheckDetachedViews(check);
            }
        }

        // Use the real WinForms event handlers without showing a window or attaching to FM.
        void InvokeWorkspaceButton(string name)
        {
            var button = (Button)Controls.Find(name, true).Single();
            if (!button.Enabled) throw new InvalidOperationException("Unavailable action " + name);
            typeof(Button).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(button, new object[] { EventArgs.Empty });
        }

        static bool SendDirectoryKey(Control control, Keys key)
        {
            var args = new KeyEventArgs(key);
            typeof(Control).GetMethod("OnKeyDown", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(control, new object[] { args });
            return args.SuppressKeyPress;
        }

        void CheckDirectoryNavigation(Action<bool,string> check)
        {
            const int last = 607;
            players = Enumerable.Range(1,last).Select(i => new Player { Name = "Player " + i.ToString("D4"), Uid = 1000+i,
                Person = (ulong)(0x10000 + 100*i), Search = "Player " + i + "|Team Player", ChineseName = "球员" + i }).ToList();
            players.Last().NameAliases = "Marker|Alpha";
            players[1].NameAliases = "Alpha Junior";
            players[0].NameAliases = "Other Alpha";
            txtPlayerSearch.Text = "alpha";
            check(lstPlayers.Items.Cast<Player>().SequenceEqual(new[]{players.Last(),players[1],players[0]}),
                "alias search orders exact matches before prefix and substring matches");
            txtPlayerSearch.Text = "球员";
            check(lstPlayers.Items.Count == DirectoryBar.PageSize && lstPlayers.SelectedIndex == -1 &&
                Controls.Find("PlayerCount",true).Single().Text.Contains("607"), "the label counts every match while materializing one page");
            InvokeWorkspaceButton("PlayerNext");
            check(lstPlayers.Items[0] == players[200] && SendDirectoryKey(txtPlayerSearch,Keys.Enter) &&
                lstPlayers.SelectedItem == players[200],"Enter selects from the current page");
            InvokeWorkspaceButton("PlayerPrevious");
            check(lstPlayers.Items[0] == players[0] && lstPlayers.SelectedIndex == -1,
                "paging away clears an out-of-page player selection");
            txtPlayerSearch.Text = "Marker";
            check(lstPlayers.Items.Count == 1 && lstPlayers.Items[0] == players.Last(),
                "a search can reach a player outside both the first page and the old result limit");
            OpenPlayerProfile(players.Last());
            check(lstPlayers.SelectedItem == players.Last() && txtPlayerSearch.Text == "#1607",
                "cross-page profile navigation resolves the exact UID");
            var replaced = players.Last();
            var next = new Player { Name=replaced.Name, Person=replaced.Person, Uid=replaced.Uid };
            var scan = new ScanResult { Players=players.Take(last-1).Concat(new[]{next}).ToList() };
            scan.PrepareDisplayLists();
            PublishPlayerDirectory(scan);
            FilterPlayers();
            check(lstPlayers.SelectedItem==next, "a new snapshot keeps the selected player at the same address and UID");
            var another = new Player { Name=next.Name, Person=next.Person+1, Uid=next.Uid };
            var moved = new ScanResult { Players=players.Take(last-1).Concat(new[]{another}).ToList() };
            moved.PrepareDisplayLists();
            PublishPlayerDirectory(moved);
            FilterPlayers();
            check(lstPlayers.SelectedIndex==-1, "a changed identity never inherits selection from a different address");
            check(SendDirectoryKey(txtPlayerSearch,Keys.Escape) && txtPlayerSearch.TextLength == 0 && lstPlayers.Items.Count == 0,
                "Escape clears the query and its old results");

            clubs = Enumerable.Range(1,last).Select(i=>new Club { Uid = i, Addr = (ulong)i*1000, Name = "Club " + i }).ToList();
            clubs.Last().Name = "Málaga 1907";
            FilterClubs();
            InvokeWorkspaceButton("ClubNext");
            InvokeWorkspaceButton("ClubNext");
            InvokeWorkspaceButton("ClubNext");
            check(lstClubs.Items.Count == 7 && lstClubs.Items[6] == clubs.Last() && !Controls.Find("ClubNext",true).Single().Enabled,
                "last club page is complete, with no extra empty page");
            txtClubSearch.Text = "ｍａｌａｇａ";
            txtSquadClubSearch.Text = "UID 607";
            txtGrowClubSearch.Text = "1907";
            check(lstClubs.Items.Count == 1 && lstClubs.Items[0] == clubs.Last() && lstSquadClubs.Items[0] == clubs.Last() &&
                lstGrowClubs.SelectedItem == clubs.Last(), "management, squad and growth share width, accents, UID and numeric fragments");
            InvokeWorkspaceButton("ClubClear");
            check(lstClubs.Items[0] == clubs[0] && !Controls.Find("ClubClear",true).Single().Enabled, "clearing club search returns to page one");
            growthMultiClub.Checked = true;
            txtGrowClubSearch.Clear();
            growthClubChecks.SetItemChecked(0,true);
            InvokeWorkspaceButton("GrowthClubNext");
            growthClubChecks.SetItemChecked(1,true);
            InvokeWorkspaceButton("GrowthClubPrevious");
            check(checkedGrowthClubs.Count == 3 && growthClubChecks.GetItemChecked(0) &&
                checkedGrowthClubs.ContainsKey(202) && checkedGrowthClubs.ContainsKey(last), "checked clubs survive search and page changes");
            txtGrowClubSearch.Text = "#202";
            check(growthClubChecks.CheckedItems.Count == 1 && checkedGrowthClubs.Count == 3 && growWatch.Count == 0,
                "painting checked state does not change global choices or add players");
            txtGrowClubSearch.Text = "No such club";
            check(growthClubChecks.Items.Count == 0 && checkedGrowthClubs.Count == 3, "zero matches preserve multi-club selection");

            var person = new Staff { Name="Test Coach", Search="Test Coach", Uid=760 };
            person.NameView = new Player { Name = person.Name, ChineseName = "教练甲", NameAliases = "测试别名" };
            person.SetClub("Málaga");
            check(person.Matches("Malaga") && !person.MatchesName("Malaga") && person.MatchesName("coach") &&
                person.MatchesName("教练甲") && person.MatchesName("测试别名") && person.MatchesName("UID 760") && !person.MatchesName("#761"),
                "the staff finder's name filter can use aliases and UID without matching club names");
            staff.Add(person);
            txtStaffSearch.Text = "测试别名";
            check(lstStaff.SelectedItem == person, "a unique staff match is still selected");
            check(WorkspaceSearch(0)==txtPlayerSearch && WorkspaceSearch(1)==txtStaffSearch && WorkspaceSearch(2)==txtClubSearch &&
                WorkspaceSearch(3)==txtSquadClubSearch && WorkspaceSearch(4)==txtGrowClubSearch &&
                WorkspaceSearch(5)==fName && WorkspaceSearch(6)==sfName,"Ctrl+F targets the active directory or finder");
        }

        void CheckWorkspaceFilters(Action<bool,string> check)
        {
            for (int i=0;i<54;i++) gridAttrs.Rows.Add(i==38 || i==4 ? "速度" : "属性",i,50,"已验证");
            var draft = gridAttrs.Rows[38];
            draft.Cells[1].Value=19;
            playerAttributeCategory.SelectedIndex=3;
            playerAttributeSearch.Text="速度";
            check(gridAttrs.Rows.GetRowCount(DataGridViewElementStates.Visible)==1 && draft.Visible,
                "attribute text and category filters intersect");
            playerAttributeSearch.Text="Missing";
            check(!draft.Visible && gridAttrs.AccessibleDescription.Contains("没有匹配"),"an empty attribute filter exposes a clear message");
            check(SendDirectoryKey(playerAttributeSearch,Keys.Escape) && draft.Visible && playerAttributeCategory.SelectedIndex==3 &&
                string.IsNullOrEmpty(gridAttrs.AccessibleDescription), "Escape clears text only and removes a stale accessibility hint");
            InvokeWorkspaceButton("ResetPlayerAttributesFilter");
            check(gridAttrs.Rows[38]==draft && (int)draft.Cells[1].Value==19 && gridAttrs.Rows.Cast<DataGridViewRow>().All(r=>r.Visible),
                "clearing the filter preserves every row and uncommitted value");

            fName.Text="Test"; fNation.Text="France"; fPos.SelectedIndex=1; fListed.Checked=true; fPa.Value=190;
            int updates=0;
            gridFind.RowsUpdated+=delegate { updates++; };
            gridFind.ReplaceResults(players.Select(p=>gridFind.ResultRow(p,p.Name,23,"FC","FR","ST",100,180,2028,200000,"")).ToArray());
            check(updates==1 && gridFind.Rows.Count==players.Count && gridFind.Rows[0].Tag==players[0] &&
                (int)gridFind.Rows[0].Cells[5].Value==100,"a finder batch preserves typed values and identity and publishes once");
            check(new[]{5,6}.All(i=>gridFind.Columns[i].Width>=TextRenderer.MeasureText("200",gridFind.Font).Width+16),
                "three-digit CA and PA fit even with a vertical scrollbar");
            SetFinderAgeChecks(gridFind,false,true);
            check(CheckedAgeFinderPeople(gridFind,false).Length==players.Count,"batched finder rows retain their checkbox associations");
            InvokeWorkspaceButton("ResetPlayerFinder");
            check(fPa.Value==150 && fName.TextLength==0 && fNation.TextLength==0 && !fListed.Checked && fPos.SelectedIndex==0 &&
                gridFind.Rows.Count==0 && !Controls.Find("AddCheckedFinderPlayersToGrowth",true).Single().Enabled,
                "reset restores player defaults and discards old checks without importing them");
            sfName.Text="Test"; sfFree.Checked=true; sfJob.SelectedIndex=1; sfAttr1.SelectedIndex=1;
            gridStaffFind.Columns[4].HeaderText="Old";
            gridStaffFind.ReplaceResults(new[]{gridStaffFind.ResultRow(staff[0],"Test",40)});
            InvokeWorkspaceButton("ResetStaffFinder");
            check(sfName.TextLength==0 && !sfFree.Checked && sfJob.SelectedIndex==0 && sfAttr1.SelectedIndex==0 &&
                gridStaffFind.Columns[4].HeaderText=="属性一" && gridStaffFind.Rows.Count==0, "staff defaults reset criteria, rows and old result headers");
        }

        void CheckDetachedViews(Action<bool,string> check)
        {
            prizes.Add(new PrizeTable{Name="Cup"});
            FilterPrizes();
            lstPrizes.SelectedIndex=0;
            loadedPrize = prizes[0]; loadedPrizeVals=new[]{123};
            gridPrize.Rows.Add("1",123);
            txtPrizeSearch.Text="league";
            check(loadedPrize==null && loadedPrizeVals==null && gridPrize.Rows.Count==0 && !btnApplyPrize.Enabled,
                "a filtered-out competition leaves no prize-money draft");
            var prior = new Change { What="prior session" };
            changes.Add(prior);
            loadedPlayer=players[0];loadedBlock=new byte[69];loadedStaff=staff[0];loadedClub=clubs[0];
            lstSquad.Items.Add("old roster");
            growWatch.Add(loadedPlayer.Person,new GrowTarget{P=loadedPlayer});
            SetConnectionState("扫描中",FeedbackKind.Information,true);
            ClearAttachmentViews();
            check(loadedPlayer==null && loadedStaff==null && loadedClub==null && loadedBlock==null &&
                !btnApplyPlayer.Enabled && !btnApplyStaff.Enabled && !btnApplyClub.Enabled && gridAttrs.RowCount==0,
                "old editor drafts and actions are cleared before a new attachment can fail");
            check(RosterIndex.Unique(1001)==null && lstClubs.Items.Count==0 && lstStaff.Items.Count==0 && lstSquad.Items.Count==0 &&
                growthClubChecks.Items.Count==0 && checkedGrowthClubs.Count==0 && growWatch.Count==0 && !btnGrowFill.Enabled,
                "connection reset invalidates old search indexes, squads and growth view selections");
            check(changes.Contains(prior) && !prior.Undone, "reset leaves prior history intact");
            SetConnectionState("连接失败",FeedbackKind.Failed);
            check(connectionState.Text=="连接失败" && connectionState.ForeColor==UiErrorInk, "connection indicator exposes errors in text and color");
        }
    }
}
