// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace Fm24Editor
{
    static class BatchAgeTests
    {
        sealed class Fixture
        {
            internal readonly BatchAgeLayout Layout = new BatchAgeLayout
            {
                PlayerType = 0x141001000, StaffType = 0x141002000, CoachType = 0x141003000, UidOffset = 12, BirthdayOffset = 0x88
            };
            internal readonly Dictionary<ulong, byte[]> Memory = new Dictionary<ulong, byte[]>();
            internal DateTime Today = new DateTime(2026, 7, 13);
            internal bool SameSave = true;
            internal int Writes;
            internal ulong Fail;
            internal Action<ulong> OnWrite;

            internal BatchAgePerson Person(int uid, DateTime born, BatchAgeRole role, ulong address = 0, uint flags = 0x1A00)
            {
                ulong person = address == 0 ? 0x40000UL + (ulong)uid * 0x200 : address;
                ulong type = role == BatchAgeRole.Player ? Layout.PlayerType : role == BatchAgeRole.Staff ? Layout.StaffType : Layout.CoachType;
                Memory[person] = BitConverter.GetBytes(type);
                Memory[person + Layout.UidOffset] = BitConverter.GetBytes(uid);
                Memory[person + Layout.BirthdayOffset] = BitConverter.GetBytes(((uint)born.Year << 16) | flags | (uint)born.DayOfYear);
                return new BatchAgePerson(person, uid, "Person " + uid, role);
            }

            internal byte[] Read(ulong address, int length)
            {
                byte[] value;
                return Memory.TryGetValue(address, out value) && value.Length == length ? (byte[])value.Clone() : null;
            }
            internal bool Write(ulong address, byte[] data)
            {
                Writes++;
                if (address == Fail) return false;
                Memory[address] = (byte[])data.Clone();
                if (OnWrite != null) OnWrite(address);
                return true;
            }
            internal BatchAgePlan Plan(BatchAgeMode mode, int age, params BatchAgePerson[] people)
            {
                return BatchAgePlan.Capture(Read, Layout, people, Today, mode, age);
            }
            internal bool Apply(BatchAgePlan plan, bool undo, out string error)
            {
                return plan.Apply(Read, Write, () => SameSave, () => Today, undo, out error);
            }
            internal ulong Dob(BatchAgePerson person)
            {
                return person.Person + Layout.BirthdayOffset;
            }
        }

        static void Reject<T>(Action action, Action<bool, string> check, string message) where T : Exception
        {
            try { action(); }
            catch (T) { check(true, message); return; }
            check(false, message);
        }

        internal static void Run(Action<bool, string> check)
        {
            DatesAndRanges(check);
            Transactions(check);
            FinderAndDialog(check);
        }

        static void DatesAndRanges(Action<bool, string> check)
        {
            var data = new Fixture();
            var passed = data.Person(1, new DateTime(2000, 7, 12), BatchAgeRole.Player);
            var birthday = data.Person(2, new DateTime(2000, 7, 13), BatchAgeRole.Player);
            var upcoming = data.Person(3, new DateTime(2000, 7, 14), BatchAgeRole.Player);
            var leap = data.Person(4, new DateTime(2000, 2, 29), BatchAgeRole.Player);
            var plan = data.Plan(BatchAgeMode.SetAge, 25, passed, birthday, upcoming, leap);
            check(plan.Today == data.Today && plan.SelectedCount == 4 && plan.Edits.Count == 3,
                "batch age uses the supplied game day and skips rows already at the target age");
            var revised = data.Plan(BatchAgeMode.SetAge, 24, passed, birthday, upcoming, leap);
            check(revised.Edits[0].NewBirthday == new DateTime(2002, 7, 12), "a birthday one day before the game date uses the current birthday year");
            check(revised.Edits[1].NewBirthday == new DateTime(2002, 7, 13), "a birthday on the game date uses the current birthday year");
            check(revised.Edits[2].NewBirthday == new DateTime(2001, 7, 14), "a birthday one day after the game date needs the preceding birth year");
            check(plan.Edits.Last().NewBirthday == new DateTime(2001, 2, 28), "a leap birthday is clamped to February 28 in a non-leap target year");
            data.Today = new DateTime(2028, 2, 28);
            check(data.Plan(BatchAgeMode.SetAge, 24, leap).Edits.Single().NewBirthday == new DateTime(2004, 2, 28),
                "February 28 of a leap game year resolves the ambiguous leap anniversary to the requested age");
            data.Today = plan.Today;
            check(revised.Edits.All(edit => edit.NewAge == 24), "each planned date produces exactly the requested age");
            check(revised.Edits.All(edit => (BitConverter.ToUInt32(edit.After, 0) & 0xFE00u) == 0x1A00u), "every packed birthday preserves the date flag bits");
            check(plan.Edits[0].Description.Contains("2000-07-12") && plan.Edits[0].Description.Contains("2001-07-12"),
                "confirmation can display the first changed date before and after");

            var employee = data.Person(5, new DateTime(1946, 7, 13), BatchAgeRole.Staff);
            var coach = data.Person(6, new DateTime(1980, 7, 13), BatchAgeRole.PlayerCoach);
            var coachInStaff = new BatchAgePerson(coach.Person, coach.Uid, coach.Name, BatchAgeRole.Staff);
            check(data.Plan(BatchAgeMode.SetAge, 15, passed).Edits.Single().NewAge == 15 &&
                data.Plan(BatchAgeMode.SetAge, 50, passed).Edits.Single().NewAge == 50, "player limits include 15 and 50");
            check(data.Plan(BatchAgeMode.SetAge, 18, employee).Edits.Single().NewAge == 18 &&
                data.Plan(BatchAgeMode.SetAge, 80, employee).Edits.Count == 0, "staff limits include 18 and 80");
            foreach (int age in new[]{14,51})
                Reject<InvalidOperationException>(() => data.Plan(BatchAgeMode.SetAge, age, passed), check, "player target outside 15–50 is rejected");
            foreach (int age in new[]{17,81})
                Reject<InvalidOperationException>(() => data.Plan(BatchAgeMode.SetAge, age, employee), check, "staff target outside 18–80 is rejected");
            Reject<InvalidOperationException>(() => data.Plan(BatchAgeMode.SetAge, 51, coachInStaff), check, "a player-coach in staff results retains the player upper limit");
            Reject<InvalidOperationException>(() => data.Plan(BatchAgeMode.SetAge, 17, coach), check, "a player-coach in player results retains the staff lower limit");
            var duplicate = data.Plan(BatchAgeMode.SetAge, 30, coach, coachInStaff, coach);
            check(duplicate.SelectedCount == 1 && duplicate.Edits.Count == 1, "identical person and UID from multiple roles are written once");
            var ambiguous = data.Person(passed.Uid, new DateTime(2000, 7, 12), BatchAgeRole.Player, 0x78000);
            Reject<InvalidDataException>(() => data.Plan(BatchAgeMode.SetAge, 30, passed, ambiguous), check, "one UID pointing at two person addresses blocks the plan");
            var plus = data.Plan(BatchAgeMode.ChangeAge, 1, passed, upcoming);
            var minus = data.Plan(BatchAgeMode.ChangeAge, -2, passed, upcoming);
            check(plus.Edits.Select(edit => edit.NewAge).SequenceEqual(new[]{27,26}) && plus.Setting.Contains("+1"),
                "positive adjustment is relative to each birthday");
            check(minus.Edits.Select(edit => edit.NewAge).SequenceEqual(new[]{24,23}) && minus.Setting.Contains("-2"),
                "negative adjustment is relative to each birthday");
            Reject<InvalidOperationException>(() => data.Plan(BatchAgeMode.ChangeAge, 1, passed, employee), check,
                "one out-of-range staff result rejects a mixed batch even after a valid player result");
            var young = data.Person(7, new DateTime(2011, 7, 13), BatchAgeRole.Player);
            Reject<InvalidOperationException>(() => data.Plan(BatchAgeMode.ChangeAge, -1, young), check, "negative adjustment cannot take a player below 15");
            Reject<InvalidOperationException>(() => data.Plan(BatchAgeMode.ChangeAge, int.MaxValue, young), check, "very large adjustments cannot wrap into a legal age");
            check(data.Writes == 0, "planning, deduplication and validation never touch game memory");

            var fiftyOne = Enumerable.Range(100, 51).Select(uid => data.Person(uid, new DateTime(2000, 5, 3), BatchAgeRole.Player)).ToArray();
            check(!data.Plan(BatchAgeMode.SetAge, 30, fiftyOne.Take(50).ToArray()).NeedsSecondConfirmation, "50 changes use one confirmation");
            check(data.Plan(BatchAgeMode.SetAge, 30, fiftyOne).NeedsSecondConfirmation, "51 changes require a second confirmation");
            string longPreview = data.Plan(BatchAgeMode.SetAge, 30, fiftyOne).ConfirmationText();
            check(longPreview.Contains("将修改 51 人") && longPreview.Contains("Person 100") &&
                longPreview.Contains("Person 104") && !longPreview.Contains("Person 105"),
                "a large confirmation shows only the first five before-and-after dates");
            string shortPreview = data.Plan(BatchAgeMode.SetAge, 30, passed, upcoming).ConfirmationText();
            check(shortPreview.Contains("Person 1　2000-07-12 → 1996-07-12") &&
                shortPreview.Contains("Person 3　2000-07-14 → 1995-07-14") && !shortPreview.Contains("前 5 人"),
                "a small confirmation shows all affected people's dates");
            string rangeMessage = "";
            try { data.Plan(BatchAgeMode.ChangeAge, 50, fiftyOne.Take(12).ToArray()); }
            catch (InvalidOperationException ex) { rangeMessage = ex.Message; }
            check(rangeMessage.Contains("共有 12 人") && rangeMessage.Contains("其余 2 人") &&
                rangeMessage.Split('\n').Count(line => line.StartsWith("Person ", StringComparison.Ordinal)) == 10,
                "out-of-range feedback reports the total and lists at most ten people");
            check(rangeMessage.Contains("Person 100　目标 76 岁") && rangeMessage.Contains("Person 109　目标 76 岁") &&
                !rangeMessage.Contains("Person 110") && data.Writes == 0,
                "the range failure names each shown person and target and rejects the whole batch");
        }

        static void Transactions(Action<bool, string> check)
        {
            var data = new Fixture();
            var player = data.Person(1, new DateTime(2000, 3, 2), BatchAgeRole.Player, flags: 0x7200);
            var employee = data.Person(2, new DateTime(1985, 11, 25), BatchAgeRole.Staff, flags: 0x200);
            var plan = data.Plan(BatchAgeMode.SetAge, 26, employee, player);
            var original = data.Read(data.Dob(employee), 4);
            var other = data.Read(data.Dob(player), 4);
            string error;
            check(plan.Edits.Count == 1 && data.Apply(plan, false, out error) && data.Writes == 1,
                "a no-op row is kept outside the write batch");
            check(data.Read(data.Dob(player), 4).SequenceEqual(other), "the selected person already at the target age remains unchanged");

            var next = data.Plan(BatchAgeMode.SetAge, 29, employee, player);
            data.SameSave = false;
            check(!data.Apply(next, false, out error) && data.Writes == 1, "a different save blocks the entire forward batch");
            data.SameSave = true;
            data.Today = data.Today.AddDays(1);
            check(!data.Apply(next, false, out error) && data.Writes == 1, "a new game date invalidates the preview before writing");
            data.Today = next.Today;

            var oldEmployee = data.Read(data.Dob(employee), 4);
            data.Fail = data.Dob(player);
            check(!data.Apply(next, false, out error) && data.Read(data.Dob(employee), 4).SequenceEqual(oldEmployee) &&
                data.Read(data.Dob(player), 4).SequenceEqual(other), "a failed second write rolls back the first");
            data.Fail = 0;
            data.OnWrite = address =>
            {
                if (address == data.Dob(employee)) data.Memory[player.Person + data.Layout.UidOffset] = BitConverter.GetBytes(123);
            };
            check(!data.Apply(next, false, out error) && data.Read(data.Dob(employee), 4).SequenceEqual(oldEmployee) &&
                data.Read(data.Dob(player), 4).SequenceEqual(other), "recycling the next owner's address stops and rolls back a partially applied batch");
            data.Memory[player.Person + data.Layout.UidOffset] = BitConverter.GetBytes(player.Uid);
            data.OnWrite = address => { if (address == data.Dob(employee)) data.Today = data.Today.AddDays(1); };
            check(!data.Apply(next, false, out error) && data.Read(data.Dob(employee), 4).SequenceEqual(oldEmployee),
                "same-save recovery restores a partial batch even if the game date advanced");
            data.OnWrite = null;
            data.Today = next.Today;
            check(data.Apply(next, false, out error), "a valid batch writes both selected birthdays");
            check(next.Edits.All(edit => data.Read(edit.Address, 4).SequenceEqual(edit.After)), "batch apply writes exactly the previewed DOB values");
            data.Today = data.Today.AddDays(1);
            int writes = data.Writes;
            data.Memory[player.Person + data.Layout.UidOffset] = BitConverter.GetBytes(123);
            check(!data.Apply(next, true, out error) && data.Writes == writes, "a changed UID blocks the entire undo before any write");
            data.Memory[player.Person + data.Layout.UidOffset] = BitConverter.GetBytes(player.Uid);
            var laterBirthday = BitConverter.GetBytes((2001u << 16) | 34u);
            data.Memory[data.Dob(player)] = laterBirthday;
            check(!data.Apply(next, true, out error) && data.Writes == writes, "one newer DOB blocks the entire older batch undo");
            data.Memory[data.Dob(player)] = next.Edits.Single(edit => edit.Person.Uid == player.Uid).After;
            check(data.Apply(next, true, out error) && data.Read(data.Dob(employee), 4).SequenceEqual(oldEmployee) &&
                data.Read(data.Dob(player), 4).SequenceEqual(other), "undo after a game-day change restores every original packed birthday");
            check(data.Apply(plan, true, out error) && data.Read(data.Dob(employee), 4).SequenceEqual(original), "undo returns the earlier batch to its own original DOB");
        }

        static void FinderAndDialog(Action<bool, string> check)
        {
            var data = new Fixture();
            var coach = data.Person(1, new DateTime(1985, 2, 13), BatchAgeRole.PlayerCoach);
            var birthday = Birthdays.Decode(BitConverter.ToUInt32(data.Read(data.Dob(coach), 4), 0));
            var player = new Player { Uid = coach.Uid, Person = coach.Person, Extra = 0xF8, Born = birthday, Name = "Player-coach" };
            var staff = new Staff { Uid = coach.Uid, Pers = coach.Person, Born = birthday, Name = player.Name };
            using (var form = new MainForm(false, false))
            {
                const BindingFlags fields = BindingFlags.NonPublic | BindingFlags.Instance;
                var grid = (WorkspaceGrid)typeof(MainForm).GetField("gridFind", fields).GetValue(form);
                var staffGrid = (WorkspaceGrid)typeof(MainForm).GetField("gridStaffFind", fields).GetValue(form);
                var selected = grid.Rows[grid.Rows.Add(player.Name, 41)];
                selected.Tag = player;
                var unrelated = grid.Rows[grid.Rows.Add("Unselected", 31)];
                unrelated.Tag = new Player { Person = coach.Person, Uid = 99, Name = "Reused address" };
                var staffRow = staffGrid.Rows[staffGrid.Rows.Add(staff.Name, 41)];
                staffRow.Tag = staff;
                grid.ClearSelection();
                check(!grid.MultiSelect && !staffGrid.MultiSelect &&
                    grid.Columns[MainForm.FinderAgeCheckColumn].DisplayIndex == 0 &&
                    staffGrid.Columns[MainForm.FinderAgeCheckColumn].DisplayIndex == 0 &&
                    MainForm.CheckedAgeFinderPeople(grid, false).Length == 0,
                    "both finder grids show the checkbox first and start with no checked targets");
                selected.Selected = true;
                check(MainForm.CheckedAgeFinderPeople(grid, false).Length == 0,
                    "focusing or selecting a row does not enroll it in an age edit");
                selected.Cells[MainForm.FinderAgeCheckColumn].Value = true;
                check(MainForm.CheckedAgeFinderPeople(grid, false).Single().Uid == player.Uid,
                    "a checked row is the only target even when another row has the same address");
                unrelated.Cells[MainForm.FinderAgeCheckColumn].Value = true;
                unrelated.Visible = false;
                check(MainForm.CheckedAgeFinderPeople(grid, false).Single().Uid == player.Uid,
                    "a hidden checked row stays outside the edit and count");
                int ageRefreshes = 0;
                grid.RowsUpdated += delegate { ageRefreshes++; };
                var plan = data.Plan(BatchAgeMode.SetAge, 30, coach);
                form.RefreshBatchAgeDisplay(plan, false, data.Today);
                check((int)selected.Cells[1].Value == 30 && (int)staffRow.Cells[1].Value == 30 &&
                    player.Born == staff.Born && MainForm.CheckedAgeFinderPeople(grid, false).Length == 1 &&
                    (int)unrelated.Cells[1].Value == 31 && ageRefreshes == 1,
                    "a batched refresh updates both views, preserves checks and leaves different UIDs untouched");
                form.RefreshBatchAgeDisplay(plan, true, data.Today);
                check((int)selected.Cells[1].Value == 41 && (int)staffRow.Cells[1].Value == 41 && player.Born == birthday && staff.Born == birthday,
                    "both finders render restored ages immediately after a batch undo");
                foreach (string name in new[]{"SetPlayerFinderAge","SetStaffFinderAge","UndoPlayerFinderAge","UndoStaffFinderAge"})
                {
                    var button = (Button)form.Controls.Find(name, true).Single();
                    check(!button.Enabled && button.TabStop, name + " is keyboard reachable and disabled without an attached game");
                }
            }
            CheckFinderActions(check);
            using (var dialog = new BatchAgeDialog(2, data.Today, false))
            {
                var mode = (ComboBox)dialog.Controls.Find("BatchAgeMode", true).Single();
                var value = (NumericUpDown)dialog.Controls.Find("BatchAgeValue", true).Single();
                check(dialog.Mode == BatchAgeMode.SetAge && dialog.AcceptButton == null && dialog.CancelButton != null,
                    "batch age begins in target-age mode with Esc available and no default write action");
                mode.SelectedIndex = 1;
                value.Value = -4;
                check(dialog.Mode == BatchAgeMode.ChangeAge && dialog.Number == -4, "the dialog retains a signed relative adjustment");
            }
        }

        static void CheckFinderActions(Action<bool, string> check)
        {
            const BindingFlags fields = BindingFlags.NonPublic | BindingFlags.Instance;
            var formType = typeof(MainForm);
            var safety = Safety.Off.ToArray();
            using (var simulatedGame = new FmProcess())
            using (var form = new MainForm(false, false))
            {
                Safety.Off.Clear();
                try
                {
                    formType.GetField("fm", fields).SetValue(form, simulatedGame);
                    var grid = (WorkspaceGrid)formType.GetField("gridFind", fields).GetValue(form);
                    var staffGrid = (WorkspaceGrid)formType.GetField("gridStaffFind", fields).GetValue(form);
                    var age = (Button)form.Controls.Find("SetPlayerFinderAge", true).Single();
                    var all = (Button)form.Controls.Find("CheckAllPlayerFinderResults", true).Single();
                    var clear = (Button)form.Controls.Find("ClearPlayerFinderChecks", true).Single();
                    var search = (Button)form.Controls.Find("SearchPlayers", true).Single();
                    var staffAge = (Button)form.Controls.Find("SetStaffFinderAge", true).Single();
                    var click = typeof(Button).GetMethod("OnClick", fields);
                    var key = typeof(WorkspaceGrid).GetMethod("ProcessDialogKey", fields);
                    var mouse = typeof(DataGridView).GetMethod("OnCellMouseClick", fields);
                    var checkColumn = grid.Columns[MainForm.FinderAgeCheckColumn];
                    grid.UpdateRows(() =>
                    {
                        for (int i = 0; i < 1000; i++)
                            grid.Rows[grid.Rows.Add("Player " + i)].Tag = new Player { Uid = i + 1, Person = 0x20000UL + (ulong)i * 0x200 };
                    });
                    staffGrid.UpdateRows(() => staffGrid.Rows[staffGrid.Rows.Add("Staff")].Tag = new Staff { Uid = 1001, Pers = 0x800000 });
                    grid.CurrentCell = grid.Rows[0].Cells[0];
                    grid.Rows[999].Visible = false;
                    check(!age.Enabled && age.Text.Contains("（0）") && all.Enabled && !clear.Enabled,
                        "zero checks disable the age action and leave select-all reachable");
                    var mouseArgs = new DataGridViewCellMouseEventArgs(checkColumn.Index, 0, 0, 0, new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0));
                    mouse.Invoke(grid, new object[] { mouseArgs });
                    check(age.Enabled && age.Text.Contains("（1）") && MainForm.CheckedAgeFinderPeople(grid, false).Single().Uid == 1,
                        "clicking the checkbox checks precisely that finder record");
                    check((bool)key.Invoke(grid, new object[] { Keys.Space }) && !age.Enabled && age.Text.Contains("（0）"),
                        "space toggles the current row off even when focus is on its name cell");
                    int countUpdates = 0;
                    age.TextChanged += delegate { countUpdates++; };
                    click.Invoke(all, new object[] { EventArgs.Empty });
                    check(MainForm.CheckedAgeFinderPeople(grid, false).Length == 999 && age.Text.Contains("（999）") &&
                        countUpdates == 1 && !all.Enabled && clear.Enabled,
                        "select-all checks the whole visible result once and coalesces updates for a large grid");
                    grid.Rows[999].Cells[checkColumn.Index].Value = true;
                    click.Invoke(clear, new object[] { EventArgs.Empty });
                    check(MainForm.CheckedAgeFinderPeople(grid, false).Length == 0 && !Equals(grid.Rows[999].Cells[checkColumn.Index].Value, true) &&
                        countUpdates == 2 && !age.Enabled && !clear.Enabled, "clear wipes even hidden checks and updates the count once");
                    staffGrid.CurrentCell = staffGrid.Rows[0].Cells[0];
                    check((bool)key.Invoke(staffGrid, new object[] { Keys.Space }) && staffAge.Enabled && staffAge.Text.Contains("（1）"),
                        "staff results use the same checkbox shortcut");
                    search.Enabled = false;
                    MainForm.SetFinderAgeChecks(grid, false, false);
                    check(!age.Enabled && MainForm.CheckedAgeFinderPeople(grid, false).Length == 0 &&
                        MainForm.CheckedAgeFinderPeople(staffGrid, true).Length == 1, "resetting a search clears only that result list");
                    search.Enabled = true;
                    click.Invoke(all, new object[] { EventArgs.Empty });
                    formType.GetField("scannedSaveLoads", fields).SetValue(form, (ulong?)5UL);
                    check(form.CheckFinderSave(5UL) && age.Enabled, "an unchanged save keeps an active checklist");
                    check(!form.CheckFinderSave(6UL) && grid.Rows.Count == 0 && staffGrid.Rows.Count == 0 &&
                        !age.Enabled && !staffAge.Enabled && age.Text.Contains("（0）") && staffAge.Text.Contains("（0）"),
                        "a different save generation clears both sets of results and disables editing");
                }
                finally
                {
                    formType.GetField("fm", fields).SetValue(form, null);
                    Safety.Off.Clear();
                    foreach (var item in safety) Safety.Off.Add(item.Key, item.Value);
                }
            }
        }
    }
}
