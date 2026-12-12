// Modified build, 2026-12-12. GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Fm24Editor
{
    // Native buttons keep keyboard navigation, focus rings and accessible captions.
    sealed class WorkspaceNavigationButton : Button
    {
        internal static readonly Color Rail = Color.FromArgb(24, 39, 63);
        internal static readonly Color Caption = Color.FromArgb(166, 188, 219);
        readonly int page;

        internal WorkspaceNavigationButton(int index, string text)
        {
            page = index;
            Tag = index;
            Name = "Navigate" + index;
            Text = AccessibleName = text;
            MainForm.StyleButton(this);
            TextAlign = ContentAlignment.MiddleLeft;
            FlatAppearance.BorderSize = 0;
            Margin = new Padding(0, 1, 0, 1);
            SetCurrent(false);
        }

        internal void SetCurrent(bool current)
        {
            BackColor = current ? MainForm.UiAccent : Rail;
            ForeColor = current ? Color.White : Color.FromArgb(227, 235, 248);
            FlatAppearance.MouseOverBackColor = current ? MainForm.UiAccent : Color.FromArgb(46, 65, 95);
            FlatAppearance.MouseDownBackColor = Color.FromArgb(30, 79, 165);
            AccessibleDescription = current ? "当前页面" : "切换到" + Text;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            var state = g.Save();
            float size = Math.Min(Padding.Left * 0.48f, Height * 0.58f);
            g.TranslateTransform((Padding.Left - size) / 2, (Height - size) / 2);
            g.ScaleTransform(size / 20, size / 20);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(ForeColor, 1.55f) { LineJoin = LineJoin.Round,
                StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                switch (page)
                {
                    case 0:
                        g.DrawEllipse(pen, 7, 2, 6, 6);
                        g.DrawArc(pen, 3, 11, 14, 12, 180, 180); break;
                    case 1:
                        g.DrawRectangle(pen, 2, 5, 16, 12);
                        g.DrawRectangle(pen, 7, 2, 6, 3);
                        g.DrawLine(pen, 2, 10, 18, 10);
                        g.DrawLine(pen, 10, 10, 10, 12); break;
                    case 2:
                        g.DrawPolygon(pen, new[] { new Point(10, 2), new Point(18, 6), new Point(2, 6) });
                        for (int x = 4; x <= 16; x += 6) g.DrawLine(pen, x, 9, x, 14);
                        g.DrawLine(pen, 2, 17, 18, 17); break;
                    case 3:
                        for (int y = 4; y <= 16; y += 6)
                        {
                            g.DrawLine(pen, 2, y, 3, y);
                            g.DrawLine(pen, 7, y, 18, y);
                        }
                        break;
                    case 4:
                        g.DrawLines(pen, new[] { new Point(2, 15), new Point(8, 9), new Point(11, 12), new Point(18, 5) });
                        g.DrawLine(pen, 12, 5, 18, 5);
                        g.DrawLine(pen, 18, 5, 18, 11); break;
                    case 5:
                    case 6:
                        g.DrawEllipse(pen, 2, 2, 12, 12);
                        g.DrawLine(pen, 13, 13, 18, 18);
                        if (page == 6) g.DrawLine(pen, 6, 8, 10, 8);
                        break;
                    case 7:
                        g.DrawLine(pen, 4, 2, 4, 18);
                        g.DrawRectangle(pen, 4, 3, 12, 8); break;
                    case 8:
                        g.DrawArc(pen, 6, 2, 8, 10, 180, 180);
                        g.DrawRectangle(pen, 3, 8, 14, 10);
                        g.DrawLine(pen, 10, 12, 10, 14); break;
                    case 9:
                        g.DrawEllipse(pen, 2, 2, 16, 16);
                        g.DrawLine(pen, 10, 5, 10, 10);
                        g.DrawLine(pen, 10, 10, 14, 12); break;
                }
            }
            g.Restore(state);
        }
    }

    partial class MainForm
    {
        readonly Label connectionState = new Label { Name = "ConnectionState", AutoSize = true,
            TextAlign = ContentAlignment.MiddleCenter, UseMnemonic = false, Padding = new Padding(10, 5, 10, 5),
            Margin = Padding.Empty, AccessibleName = "FM 连接状态", AccessibleRole = AccessibleRole.StatusBar };

        Control BuildConnectionIndicator()
        {
            var indicator = new Panel { Name = "ScanProgress", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = new Padding(4, 0, 12, 0) };
            progress.Size = new Size(110, 16);
            progress.Margin = Padding.Empty;
            indicator.Controls.Add(connectionState);
            indicator.Controls.Add(progress);
            SetConnectionState("未连接", FeedbackKind.Information);
            return indicator;
        }

        void SetConnectionState(string text, FeedbackKind kind, bool scanning = false)
        {
            if (scanning) progress.Value = 0;
            progress.Visible = scanning;
            connectionState.Visible = !scanning;
            connectionState.Text = text;
            connectionState.ForeColor = kind == FeedbackKind.Success ? UiSuccessInk :
                kind == FeedbackKind.Failed ? UiErrorInk : kind == FeedbackKind.ReadOnly ? UiWarningInk : UiMuted;
            connectionState.BackColor = kind == FeedbackKind.Success ? Color.FromArgb(226, 246, 234) :
                kind == FeedbackKind.Failed ? Color.FromArgb(255, 236, 235) : kind == FeedbackKind.ReadOnly ? UiUndo : UiStatus;
        }

        void UpdateScanSummary()
        {
            string version = fm.Version.Split('+')[0];
            if (!Safety.On("core")) SetConnectionState("只读 · " + version, FeedbackKind.ReadOnly);
            else if (Safety.Off.Count > 0) SetConnectionState("部分只读 · " + version, FeedbackKind.ReadOnly);
            else SetConnectionState("已连接 · " + version, FeedbackKind.Success);
        }

        // Drop references to the previous session before attempting a new attachment.
        // A failed attach must leave empty views too. Do not touch stored plans or history.
        void ClearAttachmentViews()
        {
            players = new List<Player>();
            playerNameOrder = null;
            rosterIndex = null;
            clubs = new List<Club>();
            staff = new List<Staff>();
            prizes = new List<PrizeTable>();
            retirementManager = 0;
            btnHealAll.Enabled = btnFresh.Enabled = btnFreezeAll.Enabled = btnFreeze.Enabled = false;
            ClearPlayerPreview("");
            LoadStaff(null);
            ShowClubCatalogEntry(null, null);
            FilterPlayers();
            FilterStaff();
            FilterClubs();
            FilterPrizes();
            lstSquad.Items.Clear();
            lblSquad.Text = "";
            FilterSquadClubs();

            growthDirectory = new GrowthDirectory();
            growthSquadViews.Clear();
            growthLoanViews.Clear();
            checkedGrowthClubs.Clear();
            combinedGrowthScopeKey = "";
            combinedGrowthLoan = browsePlayerUid = queuePlayerUid = 0;
            growWatch.Clear();
            growthPreferences.Clear();
            if (growthMultiClub.Checked) lstGrowClubs.Items.Clear();
            else growthClubChecks.Items.Clear();
            FilterGrowClubs();
            if (growthRosterDirty)
            {
                // Inactive tabs defer their refresh. Discard their stale row tags now.
                gridGrow.Rows.Clear();
                RefreshGrowCount();
                BindGrowthEditor();
            }
            RefreshRegistrationWorkspace();
        }

        void ViewFeedback()
        {
            string message = lblStatus.Text;
            using (var window = new Form { Width = 720, Height = 430 })
            {
                StyleWorkspaceDialog(window, feedbackTitle.Text);
                var text = new TextBox { ReadOnly = true, Multiline = true, Dock = DockStyle.Fill,
                    ScrollBars = ScrollBars.Vertical, WordWrap = true, BackColor = Color.White, Text = message };
                var copy = new Button { Text = "复制反馈" };
                copy.Click += delegate
                {
                    try { Clipboard.SetText(message); copy.Text = "已复制"; }
                    catch (Exception error) { MessageBox.Show(window, error.Message, "无法复制"); }
                };
                window.Controls.Add(text);
                window.Controls.Add(DialogActions(window, DialogDismiss("CloseFeedback", "关闭"), copy));
                window.Load += delegate { FitWindowToWorkArea(window, this); text.Select(0, 0); };
                window.ShowDialog(this);
            }
        }
    }
}
