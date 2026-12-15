// Modified build notice: FM27E0-CAgrowth v1.1.18; changes dated 2026-11-17.
// See CHANGELOG.md; GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Fm24Editor
{
    sealed class ContentTabs : TabControl
    {
        public override Rectangle DisplayRectangle {get{return ClientRectangle;}}
        protected override void WndProc(ref Message message)
        {
            if(message.Msg==0x1328 && !DesignMode){message.Result=(IntPtr)1;return;}
            base.WndProc(ref message);
        }
    }
    internal enum WorkspaceButtonRole { Secondary, Primary, Undo }

    partial class MainForm
    {
        static readonly Font UiFont=new Font("Microsoft YaHei UI",9.25F);
        static readonly Font UiBoldFont=new Font(UiFont,FontStyle.Bold);
        internal static readonly Color UiInk=Color.FromArgb(31,42,61),UiMuted=Color.FromArgb(77,89,109);
        internal static readonly Color UiInset=Color.FromArgb(247,249,252);
        internal static readonly Color UiSuccessInk=Color.FromArgb(25,100,65),UiWarningInk=Color.FromArgb(122,79,12),UiErrorInk=Color.FromArgb(156,35,34);
        static readonly Color UiSurface=Color.FromArgb(244,247,251),UiStatus=Color.FromArgb(234,240,248);
        internal static readonly Color UiLine=Color.FromArgb(218,225,235),UiAccent=Color.FromArgb(37,99,210);
        static readonly Color UiUndo=Color.FromArgb(255,249,235),UiUndoLine=Color.FromArgb(226,205,165);
        static readonly Color UiDisabledButton=Color.FromArgb(235,239,244),UiDisabledText=Color.FromArgb(111,121,135);
        string lastScanReport="尚未连接游戏。先在 FM 中载入存档，再点击「挂接并扫描」。";
        enum FeedbackKind { Information, Success, Partial, ReadOnly, Failed }
        readonly Label feedbackTitle = new Label
        {
            Name = "OperationFeedbackTitle", Text = "操作反馈", Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false
        };

        static void SetButtonColors(Button button,Color background,Color foreground,Color border)
        {
            button.FlatAppearance.BorderColor=button.Enabled?border:UiLine;
            button.BackColor=button.Enabled?background:UiDisabledButton;
            button.ForeColor=button.Enabled?foreground:UiDisabledText;
        }

        static void RefreshPrimaryButton(object sender,EventArgs e)
        {
            SetButtonColors((Button)sender,UiAccent,Color.White,UiAccent);
        }

        static void RefreshUndoButton(object sender,EventArgs e)
        {
            SetButtonColors((Button)sender,UiUndo,UiWarningInk,UiUndoLine);
        }

        static void SetButtonRole(Button button,WorkspaceButtonRole role)
        {
            button.EnabledChanged-=RefreshPrimaryButton;
            button.EnabledChanged-=RefreshUndoButton;
            switch(role)
            {
                case WorkspaceButtonRole.Primary:
                    button.EnabledChanged+=RefreshPrimaryButton;
                    RefreshPrimaryButton(button,EventArgs.Empty);
                    break;
                case WorkspaceButtonRole.Undo:
                    button.EnabledChanged+=RefreshUndoButton;
                    RefreshUndoButton(button,EventArgs.Empty);
                    break;
                default:
                    button.FlatAppearance.BorderColor=UiLine;
                    button.BackColor=Color.White;
                    button.ForeColor=UiInk;
                    break;
            }
        }

        internal static void StyleButton(Button button,WorkspaceButtonRole role=WorkspaceButtonRole.Secondary)
        {
            button.FlatStyle=FlatStyle.Flat;
            button.Height=32;button.Margin=new Padding(4);button.Padding=new Padding(4,0,4,0);button.UseVisualStyleBackColor=false;
            SetButtonRole(button,role);
        }

        static FlowLayoutPanel WrappingBar(string name, FlowLayoutPanel bar = null)
        {
            bar = bar ?? new FlowLayoutPanel();
            bar.Name = name;
            bar.Dock = DockStyle.Top;
            bar.AutoSize = true;
            bar.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            bar.WrapContents = true;
            bar.Margin = Padding.Empty;
            return bar;
        }

        static FlowLayoutPanel FieldGroup(params Control[] fields)
        {
            var group=new FlowLayoutPanel
            {
                AutoSize=true, AutoSizeMode=AutoSizeMode.GrowAndShrink,
                WrapContents=false, Margin=new Padding(0,0,8,0)
            };
            EventHandler fitHeight=delegate
            {
                // Native inputs can grow after the flow layout has measured its preferred row height.
                int height=0;
                foreach(var field in fields)
                    height=Math.Max(height,Math.Max(field.Height,field.PreferredSize.Height)+field.Margin.Vertical);
                height+=group.Padding.Vertical;
                if(group.MinimumSize.Height!=height)group.MinimumSize=new Size(group.MinimumSize.Width,height);
            };
            foreach(var field in fields)
            {
                field.Anchor=AnchorStyles.Left;
                group.Controls.Add(field);
                field.SizeChanged+=fitHeight;
                field.FontChanged+=fitHeight;
                field.MarginChanged+=fitHeight;
            }
            group.PaddingChanged+=fitHeight;
            fitHeight(group,EventArgs.Empty);
            return group;
        }

        static Label FieldLabel(string text)
        {
            return new Label { Text=text, AutoSize=true, ForeColor=UiMuted };
        }

        internal static void WrapDockedLabel(Label label)
        {
            label.AutoSize=false;
            label.AutoEllipsis=false;
            EventHandler fit=delegate
            {
                if(label.Width<=label.Padding.Horizontal)return;
                int height=label.GetPreferredSize(new Size(label.Width,0)).Height;
                if(label.Height!=height)label.Height=height;
            };
            label.SizeChanged+=fit;
            label.TextChanged+=fit;
            label.FontChanged+=fit;
        }

        static void FitWindowToWorkArea(Form window,Control owner)
        {
            var area=Screen.FromControl(owner).WorkingArea;
            var available=new Size(Math.Max(1,area.Width-16),Math.Max(1,area.Height-16));
            window.MinimumSize=new Size(Math.Min(window.MinimumSize.Width,available.Width),
                Math.Min(window.MinimumSize.Height,available.Height));
            window.Size=new Size(Math.Min(window.Width,available.Width),Math.Min(window.Height,available.Height));
        }

        int LayoutPixels(int logical)
        {
            return (int)Math.Round(logical*CurrentAutoScaleDimensions.Width/96f);
        }

        static Panel ScrollableForm(Control fields,Control actions)
        {
            var form=new Panel{Dock=DockStyle.Fill};
            var scroll=new Panel{Dock=DockStyle.Fill,AutoScroll=true};
            fields.Dock=DockStyle.Top;
            scroll.Controls.Add(fields);
            actions.Dock=DockStyle.Bottom;
            form.Controls.Add(scroll);
            form.Controls.Add(actions);
            return form;
        }

        static Panel SearchWithListSpacing(TextBox search)
        {
            var row=new Panel {Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,
                Padding=new Padding(0,0,0,8)};
            search.Dock=DockStyle.Top;
            row.Controls.Add(search);
            return row;
        }

        Control BuildHeader()
        {
            var header=WrappingBar("AppHeader");
            header.BackColor=Color.White;
            header.Padding=new Padding(14,4,12,4);
            var logo=new PictureBox {Size=new Size(32,32),MaximumSize=new Size(32,32),
                SizeMode=PictureBoxSizeMode.Zoom,Margin=new Padding(0,0,8,0)};
            using(var stream=typeof(MainForm).Assembly.GetManifestResourceStream("FM27E0.logo.png"))
                if(stream!=null)using(var original=Image.FromStream(stream))logo.Image=new Bitmap(original);
            var brand=new Label {AutoSize=true,Text="FM27E0 修改器  v"+Version,Font=new Font(Font,FontStyle.Bold),
                ForeColor=UiInk,Margin=Padding.Empty};
            var identity=FieldGroup(logo,brand);
            identity.Name="AppIdentity";
            StyleButton(btnScan,WorkspaceButtonRole.Primary);
            btnScan.Name="AttachAndScan";btnScan.AutoSize=true;btnScan.Width=132;
            lblMoney.Name="CurrencyDisplayHint";lblMoney.AutoSize=true;lblMoney.AutoEllipsis=false;
            lblMoney.MaximumSize=new Size(280,0);lblMoney.TextAlign=ContentAlignment.MiddleLeft;
            lblMoney.ForeColor=UiMuted;lblMoney.Padding=Padding.Empty;lblMoney.Margin=Padding.Empty;
            var connection=FieldGroup(btnScan,BuildConnectionIndicator(),lblMoney);
            connection.Name="ConnectionBar";
            btnCalibrate.Text="显示货币…";StyleButton(btnCalibrate);btnCalibrate.AutoSize=true;btnCalibrate.Width=100;
            var names=new Button {Name="NameCatalogButton",Text="姓名库…",Width=90,AutoSize=true};StyleButton(names);
            names.Click+=delegate {ShowNameCatalog();};
            var settings=FieldGroup(btnCalibrate,names,BuildUpdateMenu());
            settings.Name="HeaderSettings";
            header.Controls.Add(identity);
            header.Controls.Add(connection);
            header.Controls.Add(settings);
            return header;
        }

        Control BuildWorkspace(TabControl tabs)
        {
            tabs.Name="WorkspaceTabs";tabs.Appearance=TabAppearance.FlatButtons;tabs.SizeMode=TabSizeMode.Fixed;
            tabs.ItemSize=new Size(1,1);tabs.Multiline=true;
            var area=new Panel {Name="Workspace",Dock=DockStyle.Fill,Padding=new Padding(0,10,12,8),BackColor=UiSurface};
            var navHost=new Panel {Dock=DockStyle.Left,Width=176,Padding=new Padding(0,0,10,0)};
            var navigation=new FlowLayoutPanel {Name="WorkspaceNavigation",Dock=DockStyle.Fill,BackColor=WorkspaceNavigationButton.Rail,
                FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(9,4,9,8)};
            navHost.Controls.Add(navigation);
            var buttons=new Dictionary<int,WorkspaceNavigationButton>();
            Action<string,int[],string[]> group=(heading,indices,labels)=>
            {
                navigation.Controls.Add(new Label {Text=heading,ForeColor=WorkspaceNavigationButton.Caption,AutoSize=false,Width=148,
                    Height=28,TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(9,0,0,0),Margin=new Padding(0,6,0,2)});
                for(int i=0;i<indices.Length;i++)
                {
                    int index=indices[i];var button=new WorkspaceNavigationButton(index,labels[i]);
                    button.Click+=delegate {tabs.SelectedIndex=index;};buttons.Add(index,button);navigation.Controls.Add(button);
                }
            };
            group("人员管理",new[]{0,1,5,6},new[]{"球员资料","职员资料","球员筛选","职员筛选"});
            group("俱乐部与成长",new[]{2,3,4},new[]{"俱乐部管理","球队名单","CA 成长"});
            group("工具与记录",new[]{7,8,9},new[]{"赛事与报名","冻结管理","变更记录"});
            Action highlight=()=>
            {
                foreach(var item in buttons) item.Value.SetCurrent(item.Key==tabs.SelectedIndex);
            };
            tabs.SelectedIndexChanged+=delegate {highlight();};highlight();
            EventHandler fitNavigation=delegate
            {
                int width=Math.Max(1,navigation.ClientSize.Width-navigation.Padding.Horizontal);
                navigation.SuspendLayout();
                try
                {
                    foreach(Control item in navigation.Controls)
                    {
                        bool link=item is Button;
                        item.Size=new Size(width,Math.Max(LayoutPixels(link?36:26),item.Font.Height+8));
                        if(link)item.Padding=new Padding(LayoutPixels(36),0,2,0);
                    }
                }
                finally { navigation.ResumeLayout(true); }
            };
            navigation.ClientSizeChanged+=fitNavigation;
            navigation.FontChanged+=fitNavigation;
            fitNavigation(navigation,EventArgs.Empty);
            foreach(TabPage page in tabs.TabPages){page.BackColor=Color.White;page.Padding=new Padding(10);}
            area.Controls.Add(tabs);area.Controls.Add(navHost);return area;
        }

        Control BuildStatusBar()
        {
            var bar=new TableLayoutPanel{Name="ScanStatusBar",Dock=DockStyle.Bottom,AutoSize=true,
                AutoSizeMode=AutoSizeMode.GrowAndShrink,ColumnCount=3,RowCount=2,
                BackColor=UiStatus,Padding=new Padding(14,2,12,4)};
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            bar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var details=new Button {Name="ScanDetailsButton",Text="连接详情…",Width=112,AutoSize=true};
            StyleButton(details);
            details.Height=26;details.Anchor=AnchorStyles.Right;details.Margin=new Padding(8,3,0,3);
            details.Click+=delegate {ShowScanDetails();};
            var full=new Button {Name="ExpandFeedback",Text="查看全文…",Width=104,AutoSize=true};
            StyleButton(full);
            full.Height=26;full.Anchor=AnchorStyles.Right;full.Margin=details.Margin;
            full.Click+=delegate {ViewFeedback();};
            feedbackTitle.Dock=DockStyle.None;feedbackTitle.Anchor=AnchorStyles.Left;
            feedbackTitle.AutoSize=true;feedbackTitle.Margin=Padding.Empty;
            feedbackTitle.Font=new Font(Font,FontStyle.Bold);
            lblStatus.Dock=DockStyle.Fill;lblStatus.AutoSize=false;lblStatus.BackColor=Color.White;
            lblStatus.ForeColor=UiInk;lblStatus.Margin=Padding.Empty;
            EventHandler fitMessage=delegate
            {
                int lines=lblStatus.Text.IndexOf('\n')>=0?2:1;
                lblStatus.Height=lines*lblStatus.Font.Height+6;
            };
            lblStatus.FontChanged+=fitMessage;
            fitMessage(lblStatus,EventArgs.Empty);
            lblStatus.TextChanged+=delegate
            {
                fitMessage(lblStatus,EventArgs.Empty);
                SetFeedbackTitle(FeedbackKind.Information);
                lblStatus.Select(0,0);
                if(lblStatus.IsHandleCreated)lblStatus.ScrollToCaret();
            };
            bar.Controls.Add(feedbackTitle,0,0);
            bar.Controls.Add(full,1,0);
            bar.Controls.Add(details,2,0);
            bar.Controls.Add(lblStatus,0,1);
            bar.SetColumnSpan(lblStatus,3);
            return bar;
        }

        void SetFeedbackTitle(FeedbackKind kind)
        {
            string title;
            Color color;
            switch(kind)
            {
                case FeedbackKind.Success: title="成功"; color=UiSuccessInk; break;
                case FeedbackKind.Partial: title="部分成功"; color=UiWarningInk; break;
                case FeedbackKind.ReadOnly: title="只读拦截"; color=UiWarningInk; break;
                case FeedbackKind.Failed: title="未完成"; color=UiErrorInk; break;
                default: title=""; color=UiInk; break;
            }
            feedbackTitle.Text=title.Length==0?"操作反馈":"操作反馈 · "+title;
            feedbackTitle.ForeColor=color;
        }

        static FeedbackKind WriteFeedbackKind(int written,int unsuccessful)
        {
            if(unsuccessful>0)return written>0?FeedbackKind.Partial:FeedbackKind.Failed;
            return written>0?FeedbackKind.Success:FeedbackKind.Information;
        }

        void ShowOperationFeedback(FeedbackKind kind,string text)
        {
            lblStatus.Text=text;
            SetFeedbackTitle(kind);
        }

        void ShowOperationMessage(FeedbackKind kind,string text,string title)
        {
            ShowOperationFeedback(kind,text);
            MessageBox.Show(text,title);
        }

        void ShowScanDetails()
        {
            using(var dialog=new Form {Width=780,Height=560})
            {
                StyleWorkspaceDialog(dialog,"本次连接与诊断信息");
                var text=new TextBox {Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both,WordWrap=false,Dock=DockStyle.Fill,
                    Text=lastScanReport,BackColor=Color.White,TabIndex=0};
                var copy=new Button {Text="复制本次诊断"};
                copy.Click+=delegate {try{Clipboard.SetText(lastScanReport);}catch(Exception ex){MessageBox.Show(ex.Message,"无法复制");}};
                var actions=DialogActions(dialog,DialogDismiss("CloseScanDetails","关闭"),copy);
                actions.TabIndex=1;
                dialog.Controls.Add(text);dialog.Controls.Add(actions);dialog.ShowDialog(this);
            }
        }

        internal static ToolStripMenuItem MenuGroup(string title,params Button[] commands)
        {
            var group=new ToolStripMenuItem(title);
            foreach(var command in commands)
            {
                var item=new ToolStripMenuItem(Zh.Z(command.Text)) {Tag=command,Enabled=command.Enabled};
                item.Click+=delegate {if(command.Enabled)command.PerformClick();};group.DropDownItems.Add(item);
            }
            return group;
        }
        internal static void RefreshCommandMenu(ToolStripItemCollection items)
        {foreach(ToolStripItem item in items){var source=item.Tag as Button;if(source!=null)item.Enabled=source.Enabled;var parent=item as ToolStripMenuItem;if(parent!=null)RefreshCommandMenu(parent.DropDownItems);}}

        void BuildPlayerActions(FlowLayoutPanel bar,Button apply,Button reload,Button maximize)
        {
            bar.Name="PlayerActions";bar.Controls.Clear();bar.Padding=new Padding(0,10,0,0);bar.Margin=Padding.Empty;
            btnPlayerAge.Text="年龄 / 生日…";
            StyleButton(apply,WorkspaceButtonRole.Primary);
            foreach(var button in new[]{apply,reload,btnPlayerAge,btnRetirement,btnOptimizeAttributes}){button.AutoSize=true;bar.Controls.Add(button);}
            btnOptimizeAttributes.Click+=delegate{OpenAttributeOptimizer(loadedPlayer);};
            var more=new Button {Name="MorePlayerActions",Text="更多操作 ▾",AutoSize=true};StyleButton(more);bar.Controls.Add(more);
            var menu=new ContextMenuStrip {Name="PlayerCommandMenu"};
            menu.Items.Add(MenuGroup("资料与合同",btnDetails,btnClauses,btnEligibility));
            btnEligibility.Click+=delegate {OpenEligibilityDialog();};
            menu.Items.Add(MenuGroup("属性与状态",maximize,btnHeal,btnFreeze));
            menu.Items.Add(MenuGroup("球队与人员",btnSwap,btnMove,btnRelease,btnCreate));
            menu.Items.Add(new ToolStripSeparator());
            var raw=new ToolStripMenuItem("显示原始属性数值") {CheckOnClick=true};raw.CheckedChanged+=delegate {gridAttrs.Columns[2].Visible=raw.Checked;};menu.Items.Add(raw);
            menu.Opening+=delegate {RefreshCommandMenu(menu.Items);};more.Click+=delegate {menu.Show(more,new Point(0,more.Height));};
            more.ContextMenuStrip=menu;gridAttrs.Columns[2].Visible=false;gridAttrs.Columns[3].HeaderText="检查状态";
            lblPlayer.Padding=new Padding(6,10,6,8);lblPlayer.Font=new Font(Font,FontStyle.Bold);lblPlayer.ForeColor=UiInk;
            if(string.IsNullOrEmpty(lblPlayer.Text))lblPlayer.Text="在左侧搜索并选择球员，查看资料后再应用修改。";
        }
    }
}
