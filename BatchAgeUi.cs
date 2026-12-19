// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Fm24Editor
{
    sealed class BatchAgeDialog : Form
    {
        readonly ComboBox mode = new ComboBox { Name = "BatchAgeMode", DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
        readonly NumericUpDown value = new NumericUpDown { Name = "BatchAgeValue", Width = 100,
            Minimum = int.MinValue, Maximum = int.MaxValue };
        internal readonly Button Review = new Button { Name = "ReviewBatchAge", Text = "确认范围并预览" };
        internal BatchAgeMode Mode { get { return mode.SelectedIndex == 0 ? BatchAgeMode.SetAge : BatchAgeMode.ChangeAge; } }
        internal int Number { get { return (int)value.Value; } }

        public BatchAgeDialog(int selectedRows, DateTime today, bool staffFinder)
        {
            Name = "BatchAgeDialog";
            MainForm.StyleWorkspaceDialog(this, "统一设置年龄");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            ClientSize = new Size(550, 280);

            var content = new TableLayoutPanel
            {
                Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2, RowCount = 4
            };
            content.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int row = 0; row < content.RowCount; row++) content.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var scope = new Label
            {
                AutoSize = true, UseMnemonic = false,
                Text = string.Format("已勾选 {0} 行，同一人物只修改一次。\n当前游戏日期 {1:yyyy-MM-dd}", selectedRows, today)
            };
            content.Controls.Add(scope, 0, 0);
            content.SetColumnSpan(scope, 2);

            mode.Items.AddRange(new object[] { "设为目标年龄", "统一增减岁数" });
            mode.TabIndex = 0;
            value.TabIndex = 1;
            var valueLabel = new Label { AutoSize = true, Anchor = AnchorStyles.Left };
            content.Controls.Add(new Label { Text = "设置方式", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
            content.Controls.Add(mode, 1, 1);
            content.Controls.Add(valueLabel, 0, 2);
            content.Controls.Add(value, 1, 2);
            mode.SelectedIndexChanged += delegate
            {
                value.Value = Mode == BatchAgeMode.SetAge ? (staffFinder ? 40 : 25) : 0;
                valueLabel.Text = Mode == BatchAgeMode.SetAge ? "目标年龄（岁）" : "增减岁数（可填负数）";
            };
            mode.SelectedIndex = 0;

            var limits = new Label
            {
                AutoSize = true, UseMnemonic = false, ForeColor = MainForm.UiMuted,
                Text = "球员 15–50 岁，职员 18–80 岁，球员兼教练 18–50 岁。\n保留原生日的月、日。2 月 29 日遇到平年时按 2 月 28 日处理。"
            };
            content.Controls.Add(limits, 0, 3);
            content.SetColumnSpan(limits, 2);

            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, TabIndex = 0 };
            scroll.Controls.Add(content);
            scroll.SizeChanged += delegate
            {
                int width = Math.Max(100, scroll.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - content.Margin.Horizontal);
                scope.MaximumSize = limits.MaximumSize = new Size(width, 0);
            };
            var actions = MainForm.DialogActions(this, MainForm.DialogDismiss("CancelBatchAge", "取消"), Review);
            actions.TabIndex = 1;
            Controls.Add(scroll);
            Controls.Add(actions);
        }
    }

    partial class MainForm
    {
        const string FinderAgeSelectionHint = "勾选结果后可统一设置年龄。空格切换当前行。";
        internal const string FinderAgeCheckColumn = "FinderAgeChecked";
        readonly List<Action> finderAgeActionUpdates = new List<Action>();

        bool CanEditFinderAge()
        {
            return fm != null && btnScan.Enabled && Safety.On("date");
        }

        static bool IsAgeFinderRow(DataGridViewRow row, bool staffFinder)
        {
            var staffRow = row.Tag as Staff;
            return row.Visible && (staffFinder ? staffRow != null && !staffRow.Manager : row.Tag is Player);
        }

        static bool IsAgeFinderChecked(DataGridViewRow row)
        {
            return Equals(row.Cells[FinderAgeCheckColumn].Value, true);
        }

        static IEnumerable<DataGridViewRow> CheckedFinderRows(DataGridView grid, bool staffFinder)
        {
            return grid.Rows.Cast<DataGridViewRow>().Where(row => IsAgeFinderRow(row, staffFinder) && IsAgeFinderChecked(row));
        }

        internal static BatchAgePerson[] CheckedAgeFinderPeople(DataGridView grid, bool staffFinder)
        {
            return CheckedFinderRows(grid, staffFinder)
                .Select(row =>
                {
                    var player = row.Tag as Player;
                    if (player != null)
                        return new BatchAgePerson(player.Person, player.Uid, player.DisplayName,
                            player.Extra == 0 ? BatchAgeRole.Player : BatchAgeRole.PlayerCoach);
                    var member = (Staff)row.Tag;
                    return new BatchAgePerson(member.Pers, member.Uid, member.DisplayName, BatchAgeRole.Staff);
                }).ToArray();
        }

        internal static void SetFinderAgeChecks(WorkspaceGrid grid, bool staffFinder, bool mark)
        {
            grid.UpdateRows(() =>
            {
                foreach (DataGridViewRow row in grid.Rows)
                {
                    bool next = mark && IsAgeFinderRow(row, staffFinder);
                    if (IsAgeFinderChecked(row) != next) row.Cells[FinderAgeCheckColumn].Value = next;
                }
            });
        }

        bool CheckFinderSave()
        {
            return fm == null || !btnScan.Enabled || !scannedSaveLoads.HasValue || CheckFinderSave(SaveLoadCount(fm));
        }

        internal bool CheckFinderSave(ulong? observedSaveLoads)
        {
            if (!scannedSaveLoads.HasValue || scannedSaveLoads == observedSaveLoads) return true;
            SetConnectionState(observedSaveLoads.HasValue ? "存档变化，请重连" : "存档待核对", FeedbackKind.ReadOnly);
            SelectCareer(null);
            ResetSquadWorkbench();
            gridFind.UpdateRows(() => gridFind.Rows.Clear());
            InvalidateStaffFinderResults();
            lblFind.Text = lblStaffFind.Text = "存档已切换或正在载入。请重新挂接并搜索名单。";
            RefreshFinderAgeActions();
            return false;
        }

        void AddFinderAgeActions(FlowLayoutPanel toolbar, Button search, WorkspaceGrid grid, bool staffFinder)
        {
            grid.MultiSelect = false;
            var checkbox = new DataGridViewCheckBoxColumn
            {
                Name = FinderAgeCheckColumn, HeaderText = "勾选", ReadOnly = true,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.ColumnHeader, MinimumWidth = 46,
                SortMode = DataGridViewColumnSortMode.NotSortable
            };
            grid.Columns.Add(checkbox);
            checkbox.DisplayIndex = 0;
            string prefix = staffFinder ? "Staff" : "Player";
            var all = new Button { Name = "CheckAll" + prefix + "FinderResults", Text = "全选当前结果", AutoSize = true, Enabled = false };
            var clear = new Button { Name = "Clear" + prefix + "FinderChecks", Text = "清空勾选", AutoSize = true, Enabled = false };
            var set = new Button { Name = "Set" + prefix + "FinderAge", AutoSize = true, Enabled = false };
            var undo = new Button { Name = "Undo" + prefix + "FinderAge", Text = "撤销上次年龄修改", AutoSize = true, Enabled = false };
            StyleButton(all, WorkspaceButtonRole.Secondary);
            StyleButton(clear, WorkspaceButtonRole.Secondary);
            StyleButton(set, WorkspaceButtonRole.Secondary);
            StyleButton(undo, WorkspaceButtonRole.Undo);
            toolbar.Controls.Add(all);
            toolbar.Controls.Add(clear);
            toolbar.Controls.Add(set);
            toolbar.Controls.Add(undo);
            Button addGrowth = null;
            if (!staffFinder)
            {
                addGrowth = new Button { Name = "AddCheckedFinderPlayersToGrowth", Text = "加入培养名单", AutoSize = true, Enabled = false };
                StyleButton(addGrowth, WorkspaceButtonRole.Secondary);
                toolbar.Controls.Add(addGrowth);
                addGrowth.Click += delegate { AddFinderPlayersToGrowth(); };
            }

            foreach (Button action in toolbar.Controls.OfType<Button>())
            {
                action.AutoSizeMode = AutoSizeMode.GrowAndShrink;
                action.MinimumSize = new Size(0, 32);
                action.Margin = new Padding(2, 4, 2, 4);
                action.Padding = new Padding(2, 0, 2, 0);
            }

            Action updateChecks = () =>
            {
                if (grid.UpdatingRows) return;
                int visible = 0, checkedVisible = 0;
                bool anyChecked = false;
                foreach (DataGridViewRow row in grid.Rows)
                {
                    bool marked = IsAgeFinderChecked(row);
                    anyChecked |= marked;
                    if (!IsAgeFinderRow(row, staffFinder)) continue;
                    visible++;
                    if (marked) checkedVisible++;
                }
                bool ready = search.Enabled && btnScan.Enabled;
                if (!staffFinder) UpdateScoutTools(ready,checkedVisible);
                string label = "统一设置年龄…（" + checkedVisible + "）";
                if (set.Text != label) set.Text = label;
                set.Enabled = ready && CanEditFinderAge() && checkedVisible > 0;
                all.Enabled = ready && visible > checkedVisible;
                clear.Enabled = ready && anyChecked;
                if (addGrowth != null)
                    addGrowth.Enabled = ready && fm != null && Safety.On("ability") && checkedVisible > 0;
            };
            Action update = () =>
            {
                updateChecks();
                var last = changes.LastOrDefault(change => change.AgeBatch != null && !change.Undone);
                undo.Enabled = CanEditFinderAge() && last != null && last.Guard();
            };
            Func<DataGridViewRow, bool> toggle = row =>
            {
                if (row == null || !search.Enabled || !btnScan.Enabled || !IsAgeFinderRow(row, staffFinder) || !CheckFinderSave()) return false;
                row.Cells[checkbox.Index].Value = !IsAgeFinderChecked(row);
                return true;
            };
            grid.ToggleCurrentResultCheck = () => toggle(grid.CurrentRow);
            grid.CellMouseClick += (sender, args) =>
            {
                if (args.Button == MouseButtons.Left && args.RowIndex >= 0 && args.ColumnIndex == checkbox.Index)
                    toggle(grid.Rows[args.RowIndex]);
            };
            grid.CellValueChanged += (sender, args) =>
            {
                if (args.RowIndex >= 0 && args.ColumnIndex == checkbox.Index) updateChecks();
            };
            grid.RowStateChanged += (sender, args) =>
            {
                if ((args.StateChanged & DataGridViewElementStates.Visible) != 0) updateChecks();
            };
            grid.RowsUpdated += delegate { updateChecks(); };
            grid.RowsRemoved += delegate { updateChecks(); };
            search.EnabledChanged += delegate { updateChecks(); };
            btnScan.EnabledChanged += delegate { update(); };
            finderAgeActionUpdates.Add(update);
            all.Click += delegate { if (CheckFinderSave()) SetFinderAgeChecks(grid, staffFinder, true); };
            clear.Click += delegate { SetFinderAgeChecks(grid, staffFinder, false); };
            set.Click += delegate { OpenFinderAgeDialog(grid, staffFinder); };
            undo.Click += delegate { UndoLastFinderAge(); };
            update();
        }

        void RefreshFinderAgeActions()
        {
            foreach (var update in finderAgeActionUpdates) update();
        }

        void OpenFinderAgeDialog(WorkspaceGrid grid, bool staffFinder)
        {
            if (!CheckFinderSave()) return;
            var selected = CheckedAgeFinderPeople(grid, staffFinder);
            if (selected.Length == 0) return;
            const string title = "统一设置年龄";
            try
            {
                VerifyRosterConnection();
                var attached = fm;
                var today = CurrentGameDay();
                ulong? save = scannedSaveLoads;
                Func<bool> sameSave = () => fm == attached && CanEditFinderAge() && (!save.HasValue || SaveLoadCount(attached) == save);
                var layout = new BatchAgeLayout
                {
                    PlayerType = attached.Base + FmProcess.PersonVtRva, StaffType = attached.Base + FmProcess.StaffVtRva,
                    CoachType = attached.Base + FmProcess.PlayerCoachVtRva, UidOffset = FmLayout.Uid, BirthdayOffset = FmLayout.BirthDate
                };
                using (var dialog = new BatchAgeDialog(selected.Length, today, staffFinder))
                {
                    dialog.Review.Click += delegate
                    {
                        try
                        {
                            if (!sameSave()) throw new InvalidOperationException("连接或存档已变化，请重新挂接并搜索。");
                            if (CurrentGameDay() != today) throw new InvalidOperationException("游戏日期已变化，请重新打开窗口换算年龄。");
                            var plan = BatchAgePlan.Capture(attached.Read, layout, selected, today, dialog.Mode, dialog.Number);
                            if (plan.Edits.Count == 0)
                            {
                                MessageBox.Show(dialog, "所选记录的年龄已符合设定。", title);
                                return;
                            }

                            if (MessageBox.Show(dialog, plan.ConfirmationText(), title, MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                            if (plan.NeedsSecondConfirmation &&
                                MessageBox.Show(dialog, "本次将修改 " + plan.Edits.Count + " 人，超过 50 人。请再次确认所选范围。", "确认大批量年龄修改",
                                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;

                            var current = CheckedAgeFinderPeople(grid, staffFinder);
                            if (!selected.Select(person => Tuple.Create(person.Person, person.Uid))
                                .SequenceEqual(current.Select(person => Tuple.Create(person.Person, person.Uid))))
                                throw new InvalidOperationException("当前可见的勾选名单已变化，请重新打开预览。");

                            string error;
                            if (!plan.Apply(attached.Read, attached.Write, sameSave, CurrentGameDay, false, out error))
                                throw new InvalidOperationException(error);

                            LogFinderAgeBatch(plan, sameSave);
                            RefreshBatchAgeDisplay(plan, false, today);
                            ShowOperationFeedback(FeedbackKind.Success, "已修改 " + plan.Edits.Count + " 人的年龄。已刷新筛选结果，可撤销整批修改。");
                            dialog.DialogResult = DialogResult.OK;
                        }
                        catch (Exception ex)
                        {
                            ShowOperationFeedback(FeedbackKind.Failed, title + "未完成。" + ex.Message);
                            MessageBox.Show(dialog, ex.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                    };
                    dialog.ShowDialog(this);
                }
            }
            catch (Exception ex) { ShowOperationMessage(FeedbackKind.Failed, ex.Message, title); }
        }

        void LogFinderAgeBatch(BatchAgePlan plan, Func<bool> sameSave)
        {
            int group = ++lastGroup;
            var when = DateTime.Now;
            var batch = plan.Edits.Select(edit => new Change
            {
                Addr = edit.Address, Old = edit.Before, New = edit.After, What = "统一设置年龄 " + edit.Description,
                Group = group, When = when, AgeBatch = plan, Guard = sameSave
            }).ToArray();
            changes.AddRange(batch);
            lstLog.Items.AddRange(batch);
            try
            {
                File.AppendAllLines(logPath, batch.Select(change => when.ToString("yyyy-MM-dd HH:mm:ss") + "  " +
                    change.What + "  @" + change.Addr.ToString("X") + "  " + BitConverter.ToString(change.Old) + " -> " +
                    BitConverter.ToString(change.New)));
            }
            catch { }
            RefreshFinderAgeActions();
        }

        void UndoLastFinderAge()
        {
            var last = changes.LastOrDefault(change => change.AgeBatch != null && !change.Undone);
            if (last == null || !CanEditFinderAge()) return;
            if (!last.Guard())
            {
                RefreshFinderAgeActions();
                ShowOperationMessage(FeedbackKind.Failed, "连接或存档已变化，本批年龄记录已失效。", "撤销上次年龄修改");
                return;
            }
            var group = changes.Where(change => change.Group == last.Group && !change.Undone).ToList();
            if (MessageBox.Show(this, "将恢复上次批量设置年龄前 " + group.Count + " 人的出生日期。是否继续？",
                "撤销上次年龄修改", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            string error;
            if (TryUndoBatchAge(group, out error))
                ShowOperationFeedback(FeedbackKind.Success, "已恢复 " + group.Count + " 人的原始出生日期，并刷新筛选结果。");
            else
                ShowOperationMessage(FeedbackKind.Failed, error, "撤销上次年龄修改");
        }

        bool TryUndoBatchAge(IList<Change> group, out string error)
        {
            error = "整批年龄记录已变化。请选中同一批次的完整记录。";
            if (fm == null || group.Count == 0) return false;
            var first = group[0];
            var plan = first.AgeBatch;
            if (plan == null || group.Count != plan.Edits.Count || group.Any(change => change.AgeBatch != plan || change.Undone))
                return false;
            if (!plan.Apply(fm.Read, fm.Write, first.Guard, CurrentGameDay, true, out error)) return false;

            foreach (var change in group)
            {
                change.Undone = true;
                int index = lstLog.Items.IndexOf(change);
                if (index >= 0) lstLog.Items[index] = change;
            }
            LogLine("撤销统一设置年龄，恢复 " + group.Count + " 人的原始出生日期。");
            RefreshBatchAgeDisplay(plan, true, ReadAgeDisplayDay());
            RefreshFinderAgeActions();
            return true;
        }

        static DateTime? UpdatedBirthday(Dictionary<ulong, BatchAgeEdit> byPerson, ulong person, int uid, bool undo)
        {
            BatchAgeEdit edit;
            if (!byPerson.TryGetValue(person, out edit) || edit.Person.Uid != uid) return null;
            return undo ? edit.OriginalBirthday : edit.NewBirthday;
        }

        internal void RefreshBatchAgeDisplay(BatchAgePlan plan, bool undo, DateTime? today)
        {
            var byPerson = plan.Edits.ToDictionary(edit => edit.Person.Person);
            var names = new List<Player>();
            personDetailsRevision++;
            foreach (var player in players)
            {
                var date = UpdatedBirthday(byPerson, player.Person, player.Uid, undo);
                if (!date.HasValue) continue;
                player.Born = date;
                names.Add(player);
            }
            foreach (var member in staff)
            {
                var date = UpdatedBirthday(byPerson, member.Pers, member.Uid, undo);
                if (!date.HasValue) continue;
                member.Born = date;
                if (member.NameView != null)
                {
                    member.NameView.Born = date;
                    names.Add(member.NameView);
                }
            }
            PlayerNames.RememberBirthdays(names, AppDomain.CurrentDomain.BaseDirectory);
            RefreshFinderAgeRows(gridFind, byPerson, undo, today);
            RefreshFinderAgeRows(gridStaffFind, byPerson, undo, today);
            lstPlayers.Refresh();
            lstStaff.Refresh();
            if (loadedPlayer != null && UpdatedBirthday(byPerson, loadedPlayer.Person, loadedPlayer.Uid, undo).HasValue) LoadPlayer(loadedPlayer);
            if (loadedStaff != null && UpdatedBirthday(byPerson, loadedStaff.Pers, loadedStaff.Uid, undo).HasValue) LoadStaff(loadedStaff);
        }

        static void RefreshFinderAgeRows(WorkspaceGrid grid, Dictionary<ulong, BatchAgeEdit> byPerson, bool undo, DateTime? today)
        {
            grid.UpdateRows(() =>
            {
                foreach (DataGridViewRow row in grid.Rows)
                {
                    var player = row.Tag as Player;
                    var member = row.Tag as Staff;
                    if (player == null && member == null) continue;
                    var date = player != null ? UpdatedBirthday(byPerson, player.Person, player.Uid, undo) :
                        UpdatedBirthday(byPerson, member.Pers, member.Uid, undo);
                    if (!date.HasValue) continue;
                    if (player != null) player.Born = date;
                    else member.Born = date;
                    var age = today.HasValue ? (object)Birthdays.AgeOn(date.Value, today.Value) : null;
                    if (!Equals(row.Cells[1].Value, age)) row.Cells[1].Value = age;
                }
            });
        }

        DateTime? ReadAgeDisplayDay()
        {
            try { return CurrentGameDay(); }
            catch (InvalidOperationException) { return null; }
            catch (InvalidDataException) { return null; }
        }
    }
}
