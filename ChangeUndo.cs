// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Fm24Editor
{
    static class OrdinaryUndo
    {
        internal const string DataChanged = "此数据已被游戏更新";

        internal static string BlockReason(Change change, long session, ulong? saveLoads)
        {
            if (change.AttachSession != session)
                return "原挂接会话已结束，记录仅供查阅。";
            if (!change.SaveLoads.HasValue || !saveLoads.HasValue)
                return "无法确认原存档身份，记录仅供查阅。";
            if (change.SaveLoads != saveLoads)
                return "存档已切换或重载，记录仅供查阅。";
            return null;
        }

        internal static string Restore(Change change, long session, Func<ulong?> currentSave,
            Func<ulong, int, byte[]> read, Func<ulong, byte[], bool> write)
        {
            if (change.AttachSession != session || !change.SaveLoads.HasValue)
                return BlockReason(change, session, null);
            string reason = BlockReason(change, session, currentSave());
            if (reason != null) return reason;
            if (change.Guard != null && !change.Guard()) return DataChanged;
            var current = read(change.Addr, change.New.Length);
            if (current == null || !current.SequenceEqual(change.New)) return DataChanged;
            reason = BlockReason(change, session, currentSave());
            if (reason != null) return reason;
            return write(change.Addr, change.Old) ? null : "写入失败";
        }
    }

    partial class MainForm
    {
        long attachmentSession;

        void AddOrdinaryChange(Change change)
        {
            change.AttachSession = attachmentSession;
            change.SaveLoads = scannedSaveLoads;
            changes.Add(change);
            lstLog.Items.Add(change);
        }

        ulong? ReadUndoSave()
        {
            return fm != null && btnScan.Enabled && !reconnectAfterRead && Safety.On("core")
                ? SaveLoadCount(fm) : null;
        }

        bool HasUndoTarget(List<Change> requested)
        {
            if (requested.Any(change => !change.IsOrdinary)) return true;
            var save = ReadUndoSave();
            var reasons = requested.Select(change => OrdinaryUndo.BlockReason(change, attachmentSession, save)).ToArray();
            if (reasons.Any(reason => reason == null)) return true;
            string message = "所选 " + requested.Count + " 项记录无法撤销。\n" +
                string.Join(Environment.NewLine, reasons.Distinct());
            ShowOperationFeedback(FeedbackKind.ReadOnly, message);
            return false;
        }
    }
}
