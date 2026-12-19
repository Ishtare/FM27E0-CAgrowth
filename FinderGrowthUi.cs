// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Fm24Editor
{
    partial class MainForm
    {
        void AddFinderPlayersToGrowth()
        {
            var selected = CheckedFinderRows(gridFind, false).Select(row => (Player)row.Tag).ToArray();
            AddPlayersToGrowth(selected);
        }

        void AddPlayersToGrowth(Player[] selected)
        {
            if (selected.Length == 0) return;
            var attached = fm;
            var save = scannedSaveLoads;
            string unavailable = FinderGrowthImportProblem(attached, save);
            if (unavailable != null)
            {
                ReportFinderGrowthImport(0, 0, selected.Length, unavailable);
                return;
            }

            var queued = new HashSet<int>(growWatch.Values.Select(target => target.P.Uid));
            var occupied = new HashSet<ulong>(growWatch.Keys);
            var pending = new List<GrowTarget>();
            var reasons = new List<string>();
            int existing = 0, skipped = 0;
            foreach (var rowPlayer in selected)
            {
                string reason = null;
                var player = RosterIndex.Unique(rowPlayer.Uid);
                if (player == null || player.Person != rowPlayer.Person || player.Extra != rowPlayer.Extra)
                    reason = "无法在当前名单唯一确认 UID，或资料位置已变化。请重新搜索。";
                else
                {
                    try
                    {
                        if (!RosterPlayerIdentity.Matches(attached.Read, PlayerGuards(player)))
                            reason = "游戏中的球员类型或 UID 已变化，请刷新名单。";
                        else if (queued.Contains(player.Uid))
                            existing++;
                        else if (occupied.Contains(player.Person))
                            reason = "资料位置已被另一条培养记录占用，请刷新名单。";
                        else
                        {
                            ulong club = player.Roster != null && player.Roster.PlayingClub != 0
                                ? player.Roster.PlayingClub : player.Club;
                            var target = new GrowTarget { P = player, ScopeClub = club, Options = OptionsFor(player) };
                            if (ResetGrowthTarget(target))
                            {
                                pending.Add(target);
                                queued.Add(player.Uid);
                                occupied.Add(player.Person);
                            }
                            else reason = target.Note;
                        }
                    }
                    catch (Exception ex) { reason = ex.Message; }
                }

                if (reason == null) continue;
                skipped++;
                if (reasons.Count < 10) reasons.Add(rowPlayer.DisplayName + "：" + reason);
            }

            unavailable = FinderGrowthImportProblem(attached, save);
            if (unavailable != null)
            {
                ReportFinderGrowthImport(0, 0, selected.Length, unavailable);
                return;
            }
            foreach (var target in pending) growWatch.Add(target.P.Person, target);
            if (pending.Count > 0)
            {
                LoadGrow();
                if (growthRosterDirty) RefreshGrowCount();
            }
            string detail = string.Join(Environment.NewLine, reasons);
            if (skipped > reasons.Count) detail += Environment.NewLine + "其余 " + (skipped - reasons.Count) + " 项未列出。";
            ReportFinderGrowthImport(pending.Count, existing, skipped, detail);
        }

        string FinderGrowthImportProblem(FmProcess attached, ulong? save)
        {
            if (growOn) return "培养正在运行。暂停后可追加球员。";
            if (fm != attached || fm == null || !btnScan.Enabled || reconnectAfterRead || !Safety.On("ability"))
                return "请先挂接已载入的存档并通过球员 CA/PA 检查。";
            if (!save.HasValue) return "当前构建无法确认存档身份，已跳过导入。";
            if (save != scannedSaveLoads || !CheckFinderSave())
                return "存档已切换或正在载入。请重新挂接并搜索。";
            return null;
        }

        void ReportFinderGrowthImport(int added, int existing, int skipped, string detail)
        {
            string message = "培养名单新增 " + added + " 人，已在名单 " + existing + " 人，跳过 " + skipped + " 人。";
            if (!string.IsNullOrEmpty(detail)) message += Environment.NewLine + detail;
            var kind = FeedbackKind.Information;
            if (added > 0) kind = skipped > 0 ? FeedbackKind.Partial : FeedbackKind.Success;
            else if (skipped > 0) kind = FeedbackKind.ReadOnly;
            ShowOperationFeedback(kind, message);
        }
    }
}
