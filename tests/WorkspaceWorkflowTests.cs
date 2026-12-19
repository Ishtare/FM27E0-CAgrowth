// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Fm24Editor
{
    static class WorkspaceWorkflowTests
    {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;

        internal static void Run(Action<bool, string> check)
        {
            CheckOrdinaryUndo(check);
            CheckSearchKeys(check);
            CheckRegistrationScheduling(check);
            using (var form = new MainForm(false, false)) form.CheckFinderQueueImport(check);
        }

        static void CheckOrdinaryUndo(Action<bool, string> check)
        {
            var edit = new Change { Addr = 0x12300, Old = new byte[] { 2 }, New = new byte[] { 4 }, AttachSession = 3, SaveLoads = 19 };
            byte[] memory = edit.New;
            int reads = 0, writes = 0;
            Func<ulong, int, byte[]> read = (address, length) => { reads++; return memory; };
            Func<ulong, byte[], bool> write = (address, value) => { writes++; memory = value; return true; };
            string reason = OrdinaryUndo.Restore(edit, 4, () => 19UL, read, write);
            check(reason.Contains("会话已结束") && reads == 0 && writes == 0, "matching bytes and load count cannot authorize undo from an earlier attachment");
            reason = OrdinaryUndo.Restore(edit, 3, () => 20UL, read, write);
            check(reason.Contains("存档已切换") && reads == 0 && writes == 0, "same-process reload invalidates ordinary undo before touching the changed address");
            reason = OrdinaryUndo.Restore(edit, 3, () => null, read, write);
            check(reason.Contains("无法确认") && writes == 0, "unreadable save identity blocks ordinary undo");
            edit.SaveLoads = null;
            reason = OrdinaryUndo.Restore(edit, 3, () => 19UL, read, write);
            check(reason.Contains("无法确认") && writes == 0, "an untracked save at log time cannot acquire an undo identity later");
            edit.SaveLoads = 19;
            edit.Guard = () => false;
            check(OrdinaryUndo.Restore(edit, 3, () => 19UL, read, write) == OrdinaryUndo.DataChanged && writes == 0,
                "ordinary undo continues to honor feature-specific ownership guards");
            edit.Guard = null;
            memory = new byte[] { 5 };
            check(OrdinaryUndo.Restore(edit, 3, () => 19UL, read, write) == OrdinaryUndo.DataChanged && writes == 0,
                "ordinary undo still rejects a newer value");
            memory = edit.New;
            int checks = 0;
            reason = OrdinaryUndo.Restore(edit, 3, () => ++checks == 1 ? 19UL : 20UL, read, write);
            check(reason.Contains("存档已切换") && writes == 0, "ordinary undo rechecks save identity around the read");
            check(OrdinaryUndo.Restore(edit, 3, () => 19UL, read, write) == null && writes == 1 && memory == edit.Old,
                "ordinary undo restores the original bytes in the recorded session and save");
        }

        static void Key(Control source, Keys key)
        {
            var message = Message.Create(source.Handle, 0x0100, new IntPtr((int)key), IntPtr.Zero);
            source.PreProcessMessage(ref message);
        }

        static void Ime(FinderSearchTextBox text, int message, int value = 0)
        {
            var input = Message.Create(text.Handle, message, new IntPtr(value), IntPtr.Zero);
            typeof(FinderSearchTextBox).GetMethod("WndProc", Instance).Invoke(text, new object[] { input });
        }

        static void CheckSearchKeys(Action<bool, string> check)
        {
            using (var filters = new FinderFilterBar())
            using (var outside = new FinderSearchTextBox())
            {
                var group = new FlowLayoutPanel();
                var name = new FinderSearchTextBox();
                var age = new NumericUpDown();
                var selected = new CheckBox();
                var search = new Button();
                group.Controls.AddRange(new Control[] { name, age, selected });
                filters.Controls.AddRange(new Control[] { group, search });
                filters.SearchButton = search;
                int submits = 0;
                search.Click += delegate { submits++; };
                Key(name, Keys.Enter);
                check(submits == 1, "enter from a text filter forwards to the existing search button");
                var edit = age.Controls.OfType<TextBox>().Single();
                Key(edit, Keys.Enter);
                check(submits == 2, "enter from a numeric filter's inner edit control searches");
                Ime(name, 0x010D);
                name.Text = "候选";
                var escape = new KeyEventArgs(Keys.Escape);
                typeof(FinderSearchTextBox).GetMethod("OnKeyDown", Instance).Invoke(name,new object[]{escape});
                check(!escape.Handled && name.Text=="候选","Escape does not clear the query while the Chinese IME is composing");
                Key(name, Keys.Enter);
                Key(name, Keys.ProcessKey);
                check(name.ImeActive && submits == 2, "IME composition and the IME process key do not submit a search");
                Ime(name, 0x010E);
                Ime(name, 0x0282, 5);
                Key(name, Keys.Enter);
                check(name.ImeActive && submits == 2, "an open candidate list retains its Enter");
                Ime(name, 0x0282, 4);
                Key(name, Keys.Enter);
                check(!name.ImeActive && submits == 3, "the next Enter after composition and candidate selection searches");
                Key(name, Keys.Space);
                Key(outside, Keys.Enter);
                Key(selected, Keys.Enter);
                check(submits == 3, "other keys, non-input filter controls and outside controls do not invoke search");
                search.Enabled = false;
                Key(name, Keys.Enter);
                check(submits == 3, "an in-progress search ignores repeated Enter");
                search.Enabled=true;
                using(var playerName=new PlayerNameBox())
                {
                    group.Controls.Add(playerName);
                    Ime(playerName,0x010D);
                    Key(playerName,Keys.Enter);
                    check(submits==3,"player name IME candidate confirmation does not submit");
                    Ime(playerName,0x010E);
                    Key(playerName,Keys.Enter);
                    check(submits==4,"player name Enter searches after composition");
                }
            }
        }

        static void CheckRegistrationScheduling(Action<bool, string> check)
        {
            using (var tabs = new TabControl())
            {
                var personal = new TabPage("Personal");
                var league = new TabPage("Competition");
                tabs.TabPages.AddRange(new[] { personal, league });
                var handle = tabs.Handle;
                tabs.SelectedTab = personal;
                int loads = 0;
                MainForm.LoadLeagueOnFirstSelection(tabs, league, () => loads++);
                check(loads == 0, "opening player registration does not read the competition directory");
                tabs.SelectedTab = league;
                check(loads == 1, "entering the competition tab loads its directory on demand");
                tabs.SelectedTab = personal;
                tabs.SelectedTab = league;
                check(loads == 1, "returning to the loaded competition tab does not repeat discovery");
                MainForm.LoadLeagueOnFirstSelection(tabs, league, () => loads++);
                check(loads == 2, "a rebuilt view already on the competition tab loads on entry");
            }
            using (var search = new TextBox())
            using (var reload = new Button())
            using (var sentinel = new Timer { Interval = 300 })
            {
                int pending = 0, reads = 0;
                var queries = new List<string>();
                MainForm.BindRegistrationSearch(search, reload, () => pending++, () => queries.Add(search.Text), () => reads++);
                search.Text = "罗";
                search.Text = "罗纳";
                search.Text = "罗纳尔多";
                check(pending == 3 && queries.Count == 0, "typing queues a refresh without immediately reading snapshots for partial queries");
                PerformanceMaintenanceTests.PumpUntil(() => queries.Count != 0);
                check(queries.SequenceEqual(new[] { "罗纳尔多" }), "the debounce runs the latest player query once");
                search.Text = "#735216";
                Click(reload);
                check(queries.SequenceEqual(new[] { "罗纳尔多", "#735216" }) && reads == 0, "manual reload immediately flushes a pending search");
                Click(reload);
                check(reads == 1, "manual reload with no pending query rereads the selected player");
                search.Text = "discarded";
                search.Dispose();
                bool tick = false;
                sentinel.Tick += delegate { tick = true; sentinel.Stop(); };
                sentinel.Start();
                PerformanceMaintenanceTests.PumpUntil(() => tick);
                check(queries.Count == 2, "disposing the registration page cancels queued reads");
            }
        }

        internal static void Click(Button button)
        {
            typeof(Button).GetMethod("OnClick", Instance).Invoke(button, new object[] { EventArgs.Empty });
        }

        internal static FmProcess AttachSavedFixture(ulong saveRoot, ulong ui, ulong saveLoads)
        {
            var layout = NativeEngineLayout.Steam2711;
            ulong module = saveRoot - layout.GameUiRoot;
            Marshal.WriteInt64(new IntPtr((long)saveRoot), (long)ui);
            Marshal.WriteInt64(new IntPtr((long)ui), (long)(module + layout.GameUiType));
            Marshal.WriteInt64(new IntPtr((long)(ui + 0x100)), (long)saveLoads);
            CurrentBuildProfile.Select(layout.Version, layout.ImageSize);
            return new FmProcess { H = new IntPtr(-1), Base = module, Version = layout.Version, ImageSize = layout.ImageSize, VerifiedCurrentBuild = true };
        }
    }

    partial class MainForm
    {
        internal void CheckFinderQueueImport(Action<bool, string> check)
        {
            var playerFilters = (FinderFilterBar)Controls.Find("PlayerFinderFilters", true).Single();
            var staffFilters = (FinderFilterBar)Controls.Find("StaffFinderFilters", true).Single();
            check(playerFilters.SearchButton.Name == "SearchPlayers" && staffFilters.SearchButton.Name == "SearchStaff",
                "both finder filter toolbars use their own native search button for Enter");
            freezeTimer.Stop();
            var savedSafety = Safety.Off;
            var savedLayout = CurrentBuildProfile.Active;
            IntPtr memory = Marshal.AllocHGlobal(0x9000);
            try
            {
                Marshal.Copy(new byte[0x9000], 0, memory, 0x9000);
                ulong start = (ulong)memory.ToInt64(), ui = start + 0x100;
                Action<ulong, int> putInt = (address, value) => Marshal.WriteInt32(new IntPtr((long)address), value);
                Safety.Off = new Dictionary<string, string>();
                fm = WorkspaceWorkflowTests.AttachSavedFixture(start, ui, 17UL);
                scannedSaveLoads = 17;
                attachmentSession = 3;
                var prior = new Change { Addr = start + 0x8000, Old = new byte[] { 1 }, New = new byte[] { 2 }, What = "Fixture change" };
                AddOrdinaryChange(prior);
                check(prior.AttachSession == 3 && prior.SaveLoads == 17 && HasUndoTarget(new List<Change> { prior }),
                    "ordinary records bind to the verified session and save at insertion");
                attachmentSession++;
                UndoAll();
                check(!prior.Undone && lstLog.Items.Contains(prior) && lblStatus.Text.Contains("原挂接会话已结束"),
                    "the old-session undo action leaves the record available and reports its expiry");

                Func<int, ulong, ulong, Player> makePlayer = (uid, person, club) =>
                {
                    var player = new Player { Uid = uid, Person = person, Club = club, Name = "Player " + uid };
                    Marshal.WriteInt64(new IntPtr((long)person), (long)(fm.Base + FmProcess.PersonVtRva));
                    putInt(person + FmLayout.Uid, uid);
                    putInt(player.Tail - FmLayout.AbilityBeforePerson, (170 << 16) | 130);
                    return player;
                };
                var current = makePlayer(1, start + 0x2000, start + 0x700);
                var newcomer = makePlayer(2, start + 0x3000, start + 0x900);
                var hidden = makePlayer(3, start + 0x4000, start + 0x900);
                var stale = makePlayer(4, start + 0x5000, start + 0x900);
                var ambiguous = makePlayer(5, start + 0x6000, start + 0x900);
                var other = makePlayer(5, start + 0x7000, start + 0x900);
                putInt(stale.Person + FmLayout.Uid, 999);
                players.AddRange(new[] { current, newcomer, hidden, stale, ambiguous, other });
                var target = new GrowTarget { P = current, ScopeClub = current.Club, Elapsed = 9,
                    Options = new GrowthOptions { Mode = GrowthMode.SelectedAttributes, CaGrowthMultiplierOverride = 9, Attributes = new[] { 34 } } };
                growWatch.Add(current.Person, target);
                var saved = new GrowthOptions { Mode = GrowthMode.CaOnly, CaGrowthMultiplierOverride = 7, Attributes = new[] { 34, 38 } };
                growthPreferences.Add(newcomer.Uid, saved);
                var add = (Button)Controls.Find("AddCheckedFinderPlayersToGrowth", true).Single();
                gridFind.UpdateRows(() =>
                {
                    foreach (var player in new[] { current, newcomer, newcomer, hidden, stale, ambiguous })
                        gridFind.Rows[gridFind.Rows.Add(player.Name)].Tag = player;
                    gridFind.Rows[3].Visible = false;
                });
                check(!add.Enabled && staffFilters.Controls.Find(add.Name, true).Length == 0,
                    "zero checks disable the import and staff rows never offer a growth import");
                SetFinderAgeChecks(gridFind, false, true);
                gridFind.Rows[3].Cells[FinderAgeCheckColumn].Value = true;
                check(add.Enabled, "visible checks enable the explicit import action");
                WorkspaceWorkflowTests.Click(add);
                check(growWatch.Count == 2 && !growOn && growWatch[newcomer.Person].ScopeClub == newcomer.Club,
                    "a checked player from another club is appended once without starting growth");
                check(!growWatch.ContainsKey(hidden.Person) && !growWatch.ContainsKey(stale.Person) && !growWatch.ContainsKey(ambiguous.Person),
                    "checked hidden, relocated and ambiguous identities do not enter the queue");
                check(lblStatus.Text.Contains("新增 1 人，已在名单 2 人，跳过 2 人") &&
                    lblStatus.Text.Contains("游戏中的球员类型或 UID 已变化") && lblStatus.Text.Contains("唯一确认 UID"),
                    "the feedback accounts for added, already queued and rejected rows with reasons");
                check(growWatch[current.Person] == target && target.Elapsed == 9 && target.Options.CaGrowthMultiplierOverride == 9 &&
                    target.Options.Mode == GrowthMode.SelectedAttributes && growthPreferences[newcomer.Uid] == saved &&
                    growWatch[newcomer.Person].Options.CaGrowthMultiplierOverride == 7 &&
                    growWatch[newcomer.Person].Options.Attributes.SequenceEqual(new[] { 34, 38 }),
                    "both existing target state and a newly imported player's saved preferences are retained");
                WorkspaceWorkflowTests.Click(add);
                check(growWatch.Count == 2 && lblStatus.Text.Contains("新增 0 人，已在名单 3 人，跳过 2 人"),
                    "repeat import reports duplicates without replacing queued targets");
                growOn = true;
                WorkspaceWorkflowTests.Click(add);
                check(growWatch.Count == 2 && growOn && lblStatus.Text.Contains("暂停后"), "the existing running queue lock still applies to finder imports");
                growOn = false;
                Marshal.WriteInt64(new IntPtr((long)(ui + 0x100)), 18L);
                WorkspaceWorkflowTests.Click(add);
                check(growWatch.Count == 2 && gridFind.Rows.Count == 0 && !add.Enabled && lblStatus.Text.Contains("存档已切换"),
                    "a save reload clears old checks and stops importing before any targets are appended");
            }
            finally
            {
                fm = null;
                Safety.Off = savedSafety;
                CurrentBuildProfile.Select(savedLayout.Version, savedLayout.ImageSize);
                Marshal.FreeHGlobal(memory);
            }
        }
    }
}
