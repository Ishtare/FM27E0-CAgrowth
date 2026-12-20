// Modified build v1.1.26. GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Fm24Editor
{
    sealed class AttributeOptimizationDialog : Form
    {
        readonly GrowthStep frame;
        readonly GrowthOptions roles;
        readonly DualRoleSelector selector=new DualRoleSelector("Optimizer");
        readonly ComboBox mode=new ComboBox{Name="OptimizationMode",Dock=DockStyle.Fill,DropDownStyle=ComboBoxStyle.DropDownList};
        readonly ComboBox caMode=new ComboBox{Name="OptimizationCaMode",DropDownStyle=ComboBoxStyle.DropDownList};
        readonly NumericUpDown targetCa=new NumericUpDown{Name="OptimizationTargetCa",AccessibleName="目标 CA",Width=85};
        readonly Button switchMode=new Button{Name="OptimizationSwitchMode",Text="切换到重新分配",AutoSize=true,Anchor=AnchorStyles.Left};
        readonly CheckBox changesOnly=new CheckBox{Name="OptimizationChangesOnly",Text="只看改动",Checked=true,AutoSize=true};
        readonly DataGridView grid=new WorkspaceGrid{Name="OptimizationComparison",Dock=DockStyle.Fill,ReadOnly=true,
            AllowUserToAddRows=false,AllowUserToDeleteRows=false,RowHeadersVisible=false,BackgroundColor=Color.White};
        readonly Label summary=new Label{Name="OptimizationSummary",AutoSize=true,Padding=new Padding(4,2,4,4),ForeColor=MainForm.UiMuted};
        readonly TextBox unmet=ReadOnlyNote("OptimizationUnmetHighlights");
        readonly TextBox details=ReadOnlyNote("OptimizationTierDetails");
        readonly TextBox healthReport=ReadOnlyNote("OptimizationHealthReport");
        readonly TabPage healthPage=new TabPage("方案检查"){BackColor=Color.White,Padding=new Padding(4)};
        readonly CheckBox vanillaLimit=new CheckBox{Name="OptimizationVanillaLimit",Text="原版 RCA 不超过 200",AutoSize=true,TabIndex=5};
        readonly CheckBox balance=new CheckBox{Name="OptimizationBalance",Text="身体属性协调保护",AutoSize=true,TabIndex=6};
        internal bool LimitVanilla {get{return vanillaLimit.Checked;}}
        internal bool BalancePhysical {get{return balance.Checked;}}
        readonly TabPage breakdown=new TabPage("分层与保护"){BackColor=Color.White,Padding=new Padding(4)};
        readonly Label hint=new Label{Name="OptimizationSettingsHint",AutoSize=true,Padding=new Padding(0,6,0,4),ForeColor=MainForm.UiMuted};
        readonly Button apply=new Button{Name="ApplyAttributeOptimization",Text="应用当前方案",Width=145};
        readonly PositionFreePage patchPage=new PositionFreePage();
        readonly TabControl resultTabs=new TabControl{Name="OptimizationResultTabs",Dock=DockStyle.Fill,TabIndex=1};
        public AttributeOptimizationResult Plan {get;private set;}
        internal bool OnPatchPage {get{return resultTabs.SelectedTab==patchPage;}}
        internal void ShowPatchPage()
        {
            resultTabs.SelectedTab=patchPage;
            // On retry the window has no native handle yet, so SelectedIndexChanged may not fire.
            if(!resultTabs.IsHandleCreated)UpdatePreviewMode();
        }
        internal bool IgnorePatch {get;private set;}
        bool failed,canSwitchMode;
        Action layoutSettings;
        public GrowthOptions RoleOptions {get{return roles.Clone();}}
        public AttributeOptimizationMode SelectedMode {get{return (AttributeOptimizationMode)mode.SelectedIndex;}}
        public int? RequestedTargetCa {get{return caMode.SelectedIndex==1?(int?)targetCa.Value:null;}}
        public AttributeOptimizationPreset SelectedPreset {get;private set;}
        public string SelectedPresetName {get;private set;}
        public event Func<bool> RestoreRequested;
        public event Func<AttributeOptimizationResult,bool> ApplyRequested;
        public AttributeOptimizationDialog(Player player,GrowthStep frame,GrowthOptions options,
            AttributeOptimizationMode initial=AttributeOptimizationMode.Preserve,int? requestedCa=null,
            AttributePresetStore presetStore=null,AttributeOptimizationPreset initialPreset=null,string initialPresetName=null,
            bool ignorePatch=false,bool limitVanilla=true,bool balancePhysical=true)
        {
            this.frame=frame;roles=options.Clone();Name="AttributeOptimizationDialog";
            SelectedPreset=initialPreset??AttributeOptimizationPreset.Default;
            SelectedPresetName=initialPresetName??SelectedPreset.Name??
                (SelectedPreset.IsWeighted?"数值权重（未保存）":SelectedPreset.HasOverrides?"未保存方案":AttributeOptimizationPreset.DefaultName);
            MainForm.StyleWorkspaceDialog(this,"一键属性优化");
            Size=new Size(1080,760);MinimumSize=new Size(920,610);

            string potential=frame.RawPa>0?frame.RawPa.ToString():"待确认";
            var header=new Label{Name="OptimizationPlayer",AutoSize=true,Padding=new Padding(4,0,4,4),Text=player.DisplayName+"\n当前 CA "+frame.Ca+"   ·   PA "+potential,ForeColor=MainForm.UiMuted,UseMnemonic=false};
            var body=new TableLayoutPanel{Name="OptimizationBody",Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,Margin=Padding.Empty,TabIndex=0};
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            body.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            var split=new SplitContainer{Name="OptimizationSplit",Dock=DockStyle.Fill,Size=new Size(1040,600),FixedPanel=FixedPanel.Panel1,SplitterDistance=340,SplitterWidth=7,TabIndex=0};
            split.Panel1.Padding=new Padding(0,4,8,4);split.Panel1.TabIndex=0;
            split.Panel2.Padding=new Padding(4,4,0,4);split.Panel2.TabIndex=1;
            var settingsScroll=new Panel{Name="OptimizationSettingsScroll",Dock=DockStyle.Fill,AutoScroll=true,TabIndex=0};
            var settings=new Panel{Name="OptimizationSettings",Margin=Padding.Empty,Padding=new Padding(0,0,0,4)};
            selector.Dock=mode.Dock=DockStyle.None;
            selector.TabIndex=0;mode.TabIndex=1;caMode.TabIndex=2;switchMode.TabIndex=8;
            selector.Bind(roles,frame.Positions,true);
            mode.Items.AddRange(new object[]{"保留特点：不降低现有属性","重新分配：允许属性升降"});mode.SelectedIndex=(int)initial;
            int ceiling=AttributeOptimizer.MaximumTargetCa(frame);
            bool canRaise=ceiling>frame.Ca;
            caMode.Items.AddRange(new object[]{"保持当前 CA（仅重塑属性）","调整目标 CA"});
            caMode.SelectedIndex=canRaise && requestedCa.HasValue?1:0;
            caMode.Enabled=canRaise;
            targetCa.Maximum=ceiling;targetCa.Minimum=frame.Ca;
            targetCa.Value=Math.Max(frame.Ca,Math.Min(ceiling,requestedCa??frame.Ca));
            targetCa.Enabled=caMode.SelectedIndex==1;
            var usePa=new Button{Name="OptimizationSetPa",Text="设为 PA",AutoSize=true,Enabled=canRaise,TabIndex=1};
            MainForm.StyleButton(usePa);
            var caInputs=new FlowLayoutPanel{Name="OptimizationTargetControls",AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,
                WrapContents=true,TabIndex=3};
            targetCa.Anchor=AnchorStyles.Left;
            caInputs.Controls.Add(targetCa);caInputs.Controls.Add(usePa);
            MainForm.StyleButton(switchMode);
            UpdateSettingsHint();
            var presets=new Button{Name="EditOptimizationPresets",Text="分配方案与属性分档…",AutoSize=true,TabIndex=7};MainForm.StyleButton(presets);
            var restore=new Button{Name="RestoreFromEarlySave",Text="恢复默认／开档属性…",AutoSize=true,Anchor=AnchorStyles.Left,TabIndex=9};MainForm.StyleButton(restore);
            var detected=frame.Billing;
            IgnorePatch=ignorePatch;
            var disabled=new PatchBilling(detected.Config,"原版计费 · 已手动关闭补丁预算",null);
            if(ignorePatch && detected.Cap>0)frame.Billing=disabled;
            var usePatch=new CheckBox{Name="UseDetectedPatch",Text="按已核实的补丁计费",Checked=frame.Billing.Cap>0,
                Enabled=detected.Cap>0,AutoSize=true,TabIndex=4};
            vanillaLimit.Checked=limitVanilla;
            vanillaLimit.Enabled=usePatch.Checked;
            balance.Checked=balancePhysical;
            vanillaLimit.CheckedChanged+=delegate{RefreshPlan();};
            balance.CheckedChanged+=delegate{RefreshPlan();};
            usePatch.CheckedChanged+=delegate{
                IgnorePatch=!usePatch.Checked;
                vanillaLimit.Enabled=usePatch.Checked;
                frame.Billing=usePatch.Checked?detected:disabled;
                RefreshPlan();
            };
            patchPage.Detect.Click+=delegate{DialogResult=DialogResult.Retry;Close();};
            var reload=new Button{Name="OptimizationReload",Text="重新读取球员资料",AutoSize=true,Anchor=AnchorStyles.Left,TabIndex=10};MainForm.StyleButton(reload);
            var fields=new Control[]{new Label{Text="有球与无球角色",AutoSize=true},selector,mode,caMode,caInputs,usePatch,
                vanillaLimit,balance,presets,switchMode,hint,restore,reload};
            foreach(var field in fields)field.Anchor=AnchorStyles.Top|AnchorStyles.Left;
            settings.Controls.AddRange(fields);
            settingsScroll.Controls.Add(settings);
            split.Panel1.Controls.Add(settingsScroll);

            // A native combo can grow after its handle is created; use its final bounds for the next row.
            bool fittingSettings=false;
            layoutSettings=delegate
            {
                if(fittingSettings)return;
                int width=settingsScroll.ClientSize.Width-SystemInformation.VerticalScrollBarWidth;
                if(width<=0)return;
                fittingSettings=true;
                settings.SuspendLayout();
                try
                {
                    int top=settings.Padding.Top;
                    foreach(var field in fields)
                    {
                        if(field==switchMode && !canSwitchMode)continue;
                        var margin=field.Margin;
                        int available=Math.Max(1,width-settings.Padding.Horizontal-margin.Horizontal);
                        if(field==hint || field is CheckBox)field.MaximumSize=new Size(available,0);
                        var preferred=field.GetPreferredSize(new Size(available,0));
                        bool fullWidth=field==selector || field==mode || field==caMode || field==caInputs;
                        int height=field==selector?selector.Height:preferred.Height;
                        field.SetBounds(settings.Padding.Left+margin.Left,top+margin.Top,
                            fullWidth?available:Math.Min(available,preferred.Width),height);
                        top=field.Bottom+margin.Bottom;
                    }
                    settings.Size=new Size(width,top+settings.Padding.Bottom);
                }
                finally
                {
                    settings.ResumeLayout(false);
                    fittingSettings=false;
                }
            };
            EventHandler fitSettings=delegate{layoutSettings();};
            foreach(var field in fields)
            {
                field.FontChanged+=fitSettings;
                field.SizeChanged+=fitSettings;
                field.MarginChanged+=fitSettings;
                field.HandleCreated+=fitSettings;
            }
            settingsScroll.ClientSizeChanged+=fitSettings;
            layoutSettings();

            var results=new TableLayoutPanel{Name="OptimizationResults",Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Margin=Padding.Empty};
            results.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            results.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var unmetRow=new RowStyle(SizeType.Absolute);
            results.RowStyles.Add(unmetRow);
            results.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            EventHandler fitUnmet=delegate{unmetRow.Height=unmet.Font.Height*3+unmet.Margin.Vertical+8;};
            unmet.FontChanged+=fitUnmet;
            fitUnmet(unmet,EventArgs.Empty);
            var comparison=new TabPage("属性对比"){BackColor=Color.White,Padding=new Padding(4)};
            var toolbar=new FlowLayoutPanel{Name="OptimizationComparisonFilter",Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,TabIndex=0};
            toolbar.Controls.Add(changesOnly);
            foreach(string title in new[]{"属性","当前","方案","变化","依据"})grid.Columns.Add(title,title);grid.Columns[0].FillWeight=105;grid.Columns[1].FillWeight=50;grid.Columns[2].FillWeight=50;grid.Columns[3].FillWeight=50;grid.Columns[4].FillWeight=125;grid.TabIndex=1;
            grid.Columns.Add(new DataGridViewTextBoxColumn{Name="Weight",HeaderText="权重",FillWeight=57,Visible=false,DisplayIndex=1});
            MainForm.StyleWorkspaceGrid(grid);
            grid.DefaultCellStyle.WrapMode=DataGridViewTriState.True;
            grid.AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.AllCellsExceptHeaders;
            comparison.Controls.Add(grid);comparison.Controls.Add(toolbar);
            breakdown.Controls.Add(details);
            var rebalance=new Button{Name="OptimizationRebalance",Text="预览重新平衡（重新分配全部可调项）",AutoSize=true,Dock=DockStyle.Top,TabIndex=0};
            MainForm.StyleButton(rebalance);
            healthReport.TabIndex=1;
            healthPage.Controls.Add(healthReport);healthPage.Controls.Add(rebalance);
            resultTabs.TabPages.Add(comparison);resultTabs.TabPages.Add(breakdown);resultTabs.TabPages.Add(patchPage);
            resultTabs.TabPages.Add(healthPage);
            rebalance.Click+=delegate{
                vanillaLimit.Checked=true;
                balance.Checked=true;
                mode.SelectedIndex=(int)AttributeOptimizationMode.Redistribute;
                resultTabs.SelectedTab=comparison;
            };
            resultTabs.SelectedIndexChanged+=delegate{UpdatePreviewMode();};
            results.Controls.Add(summary,0,0);results.Controls.Add(unmet,0,1);results.Controls.Add(resultTabs,0,2);
            split.Panel2.Controls.Add(results);
            body.Controls.Add(header,0,0);body.Controls.Add(split,0,1);
            WrapLabel(body,header);
            WrapLabel(results,summary);
            var footer=MainForm.DialogActions(this,MainForm.DialogDismiss("CloseAttributeOptimization","关闭"),apply);
            footer.TabIndex=1;
            footer.MinimumSize=new Size(0,44);
            footer.AutoSize=true;
            footer.AutoSizeMode=AutoSizeMode.GrowAndShrink;
            Controls.Add(body);Controls.Add(footer);
            selector.Changed+=(inside,outside,weight)=>{roles.Profile=inside;roles.DefendingProfile=outside;roles.PossessionWeight=weight;RefreshPlan();};
            presets.Click+=delegate
            {
                if(Plan==null)return;
                using(var dialog=new AttributePresetDialog(presetStore,SelectedPreset,Plan.Tiers))
                {
                    if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                    SelectedPreset=dialog.Preset;
                    SelectedPresetName=dialog.SchemeName;
                    UpdateSettingsHint();
                    RefreshPlan();
                }
            };
            mode.SelectedIndexChanged+=delegate{RefreshPlan();};
            changesOnly.CheckedChanged+=delegate{DrawComparison(Plan);};
            caMode.SelectedIndexChanged+=delegate{targetCa.Enabled=caMode.SelectedIndex==1;RefreshPlan();};
            targetCa.ValueChanged+=delegate{if(caMode.SelectedIndex==1)RefreshPlan();};
            usePa.Click+=delegate{targetCa.Value=targetCa.Maximum;caMode.SelectedIndex=1;};
            switchMode.Click+=delegate{mode.SelectedIndex=(int)AttributeOptimizationMode.Redistribute;};
            restore.Click+=delegate{if(RestoreRequested!=null && RestoreRequested()){DialogResult=DialogResult.OK;Close();}};
            reload.Click+=delegate{DialogResult=DialogResult.Retry;Close();};apply.Click+=delegate
            {
                var preview=Plan;
                if(resultTabs.SelectedTab==patchPage || preview==null || !preview.CanApply || ApplyRequested==null)return;
                if(preview.TargetCa!=(RequestedTargetCa??frame.Ca)){RefreshPlan();return;}
                try{if(ApplyRequested(preview)){DialogResult=DialogResult.OK;Close();}}
                catch(Exception ex){failed=true;summary.Text=ex.Message+"\n请重新读取后再生成方案。";apply.Enabled=false;}
            };
            RefreshPlan();
        }

        static TextBox ReadOnlyNote(string name)
        {
            return new TextBox{Name=name,Dock=DockStyle.Fill,ReadOnly=true,Multiline=true,
                ScrollBars=ScrollBars.Vertical,BackColor=Color.White,ForeColor=MainForm.UiInk};
        }

        static void WrapLabel(Control parent,Label label)
        {
            EventHandler fit=delegate
            {
                int width=parent.ClientSize.Width-parent.Padding.Horizontal-label.Margin.Horizontal;
                if(width>0 && label.MaximumSize.Width!=width)label.MaximumSize=new Size(width,0);
            };
            parent.SizeChanged+=fit;
            fit(parent,EventArgs.Empty);
        }

        void UpdatePreviewMode()
        {
            bool readOnly=resultTabs.SelectedTab==patchPage;
            apply.Enabled=!readOnly && !failed && Plan!=null && Plan.CanApply;
            if(readOnly)patchPage.ShowPlan(Plan);
        }

        void RefreshPlan()
        {
            Plan=null;apply.Enabled=false;canSwitchMode=false;
            try
            {
                var plan=AttributeOptimizer.Create(frame,roles,(AttributeOptimizationMode)mode.SelectedIndex,RequestedTargetCa,SelectedPreset,
                    frame.Billing.Cap==0 || LimitVanilla,BalancePhysical);
                DrawComparison(plan);
                breakdown.Text=plan.WeightPreset==null?"分层与保护":"权重与保护";
                if(plan.WeightPreset==null)DrawTiers(plan);
                else DrawWeights(plan);
                healthReport.Text=plan.Health.Report(plan);
                healthReport.SelectionStart=0;healthReport.ScrollToCaret();
                bool warning=plan.Health.Risks(plan.After,plan.VanillaAfter).Any() || plan.Conflict!=null;
                healthPage.Text=warning?"方案检查 !":"方案检查";
                unmet.ForeColor=warning?MainForm.UiWarningInk:MainForm.UiInk;
                unmet.Text=plan.Health.Summary(plan)+Environment.NewLine+unmet.Text;
                unmet.SelectionStart=0;unmet.ScrollToCaret();
                Plan=plan;apply.Enabled=!failed && plan.CanApply;
                canSwitchMode=plan.Mode==AttributeOptimizationMode.Preserve && plan.Conflict!=null;
                summary.ForeColor=plan.Conflict==null?MainForm.UiMuted:MainForm.UiWarningInk;
                string headroom=plan.Conflict==null?"     未分配余量 "+plan.Remaining+" 点":
                    plan.Mode==AttributeOptimizationMode.Preserve && plan.Remaining<0?"     原属性超额 "+(-plan.Remaining)+" 点":"";
                string allocation=plan.WeightPreset==null?"，余量补足 "+plan.FilledAttributes.Count()+" 项。":"。";
                summary.Text="CA "+plan.SourceCa+" → "+plan.TargetCa+"     "+(plan.Billing.Cap>0?"补丁":"原版")+"估算 RCA "+plan.BeforeRca+" → "+plan.AfterRca+
                    headroom+"\n分配方案  "+(SelectedPresetName.Length<=24?SelectedPresetName:SelectedPresetName.Substring(0,24)+"…")+"\n"+
                    (plan.Conflict??("提高 "+plan.Increased+" 项，降低 "+plan.Decreased+" 项"+allocation+"计费位置 "+
                    Zh.Z(FmLayout.Positions[plan.AfterSlot])+"。"+(apply.Enabled?"":plan.Billing.Cap>0 && plan.Remaining==0?"减免后余额为 0。":"当前无需调整。")))+
                    "\n"+(plan.Billing.Cap>0?"原版 RCA "+plan.VanillaBefore+" → "+plan.VanillaAfter+"  ·  ":"")+
                    (plan.Billing.Status.Length>44?"原版计费 · 详情见补丁对照":plan.Billing.Status)+
                    (Math.Max(plan.BeforeRca,plan.AfterRca)>200?"（未封顶）":"");
            }
            catch(Exception ex){Plan=null;grid.Rows.Clear();unmet.Clear();details.Clear();healthReport.Clear();summary.Text=ex.Message;}
            UpdatePreviewMode();
            switchMode.Visible=canSwitchMode;
            layoutSettings();
        }

        void UpdateSettingsHint()
        {
            hint.Text=SelectedPreset.IsWeighted?"按数值权重分配。留空保留原值，填 0 在重新分配时使用全局下限。":
                "按培养预设分层。实际位置、熟练度和双脚计入估算，定位球保持原值。";
            if(roles.LimitsUnselected)hint.Text+=" 本次仅调整自选范围内的可计费属性。";
        }

        void DrawWeights(AttributeOptimizationResult plan)
        {
            var preset=plan.WeightPreset;
            string strategy=preset.Strategy==AttributeWeightStrategy.Smooth?"平滑分配":"极限顶满";
            string totals="加权总分 "+WeightedAttributeOptimizer.Score(plan,plan.Before).ToString("0.##")+" → "+
                WeightedAttributeOptimizer.Score(plan,plan.After).ToString("0.##");
            string starting=plan.Mode==AttributeOptimizationMode.Redistribute?"全局下限 "+preset.Floor:"按原值起步";
            unmet.Text=strategy+" · "+starting+Environment.NewLine+totals;
            unmet.SelectionStart=0;unmet.ScrollToCaret();
            var lines=new List<string>{"分配方案  "+SelectedPresetName,totals,
                "估算 RCA "+plan.BeforeRca+" → "+plan.AfterRca+"，目标 CA "+plan.TargetCa};
            if(plan.Conflict!=null)lines.Add(plan.Conflict);
            lines.Add("");
            for(int i=0;i<AttributeOptimizationPreset.AttributeCount;i++)
                lines.Add(AttributeName(i)+"  权重 "+DisplayWeight(preset,i)+"  "+Display(plan.Before[i])+" → "+
                    Display(plan.After[i])+" · "+WeightedBasis(plan,i));
            details.Text=string.Join(Environment.NewLine,lines);
            details.SelectionStart=0;details.ScrollToCaret();
        }

        static string DisplayWeight(AttributeOptimizationPreset preset,int i)
        { return preset.WeightAt(i).HasValue?AttributeOptimizationPreset.FormatWeight(preset.WeightAt(i)):"—"; }

        static string WeightedBasis(AttributeOptimizationResult plan,int i)
        {
            string protection=plan.Tiers.ForcedProtectionOf(i);
            if(protection!=null)return "保持原值 · "+protection;
            decimal? weight=plan.WeightPreset.WeightAt(i);
            if(!weight.HasValue)return "留空 · 保持原值";
            if(plan.Conflict!=null)return "预算不足 · 保持原值";
            if(weight>0)return "按数值权重分配";
            return plan.Mode==AttributeOptimizationMode.Redistribute?"全局下限":"保持原值 · 非正权重";
        }

        void DrawTiers(AttributeOptimizationResult plan)
        {
            var lines=new List<string>();
            var gaps=new List<string>();
            lines.Add("分配方案  "+SelectedPresetName);
            var overrides=Enumerable.Range(0,AttributeOptimizationPreset.AttributeCount)
                .Where(i=>plan.Tiers.Preset.At(i)!=AttributePriority.FollowRole).ToArray();
            lines.Add("自定义覆盖  "+overrides.Length+" 项");
            foreach(int i in overrides)
            {
                string reason=plan.Tiers.ForcedProtectionOf(i);
                lines.Add(AttributeName(i)+"  "+RoleAttributeTiers.Label(plan.Tiers.RoleDefaultOf(i))+" → "+
                    AttributePresetEditor.PriorityName(plan.Tiers.Preset.At(i))+(reason==null?"":"（"+reason+"，覆盖未生效）"));
            }
            lines.Add("");
            if(plan.Conflict!=null)lines.Add(plan.Conflict);
            for(var tier=AttributeTier.Core;tier<=AttributeTier.Other;tier++)
            {
                var members=plan.Tiers.Members(tier);
                int target=RoleAttributeTiers.Target(tier);
                int milestone=RoleAttributeTiers.Milestone(tier);
                if(members.Length==0)
                {
                    lines.Add(RoleAttributeTiers.Label(tier)+"  无可调计费项");
                }
                else
                {
                    var values=members.Select(i=>plan.After[i]).ToArray();
                    string regular=RoleAttributeTiers.Label(tier)+"  基准 "+Display(target)+" 达标 "+
                        values.Count(v=>v>=target)+"/"+values.Length;
                    if(milestone>target)
                        regular+="  冲高 "+Display(milestone)+" 达标 "+values.Count(v=>v>=milestone)+"/"+values.Length;
                    lines.Add(regular+"  预计 "+Display(values.Min())+"–"+Display(values.Max()));
                }
                if(tier>AttributeTier.Supporting)continue;
                var missed=members.Where(i=>plan.After[i]<milestone).Select(i=>AttributeName(i)+" "+
                    Display(plan.After[i])+(plan.After[i]<target?"（基准未达）":"")).ToArray();
                if(missed.Length>0)
                    gaps.Add(RoleAttributeTiers.Label(tier)+"未达标（冲高 "+Display(milestone)+"）  "+string.Join("、",missed));
            }
            unmet.Text=gaps.Count==0?"蓝档和绿档均达到冲高目标。":string.Join(Environment.NewLine,gaps);
            unmet.SelectionStart=0;unmet.ScrollToCaret();
            if(plan.Mode==AttributeOptimizationMode.Redistribute)
            {
                var preferred=plan.Tiers.Members(AttributeTier.Core).Where(i=>plan.Profile.WithinTierPriority(i)>0)
                    .Select(AttributeName).ToArray();
                if(preferred.Length>0)lines.Add("蓝档达标后 18–20 优先项  "+string.Join("、",preferred));
            }
            lines.Add("");
            var filled=plan.FilledAttributes.ToArray();
            lines.Add("按权重补足 "+filled.Length+" 项（身体协调前）");
            lines.AddRange(filled.Select(i=>AttributeName(i)+"  "+Display(plan.BeforeFill[i])+" → "+Display(plan.Allocated[i])+
                "（+"+Display(plan.Allocated[i]-plan.BeforeFill[i])+"）"));
            lines.Add("");
            lines.Add("被压低项 "+plan.Decreased+" 项");
            lines.AddRange(Enumerable.Range(0,54).Where(i=>plan.After[i]<plan.Before[i])
                .Select(i=>AttributeName(i)+"  "+Display(plan.Before[i])+" → "+Display(plan.After[i])));
            lines.Add("");
            lines.Add("保留项");
            lines.AddRange(Enumerable.Range(0,54).Where(i=>plan.Tiers.TierOf(i)==AttributeTier.Protected)
                .Select(i=>AttributeName(i)+"  "+plan.Tiers.ProtectionOf(i)));
            details.Text=string.Join(Environment.NewLine,lines);
            details.SelectionStart=0;details.ScrollToCaret();
        }

        static string AttributeName(int index) { return Zh.Attr(FmLayout.Attrs[index]); }
        static string Display(int raw) { return (raw/5.0).ToString("0.0"); }

        void DrawComparison(AttributeOptimizationResult plan)
        {
            grid.Rows.Clear();
            if(plan==null)return;
            bool weighted=plan.WeightPreset!=null;
            grid.Columns["Weight"].Visible=weighted;
            for(int i=0;i<AttributeOptimizationPreset.AttributeCount;i++)
            {
                int delta=plan.After[i]-plan.Before[i];
                if(changesOnly.Checked && delta==0)continue;
                var tier=plan.Tiers.TierOf(i);
                string basis;
                if(weighted)basis=WeightedBasis(plan,i);
                else
                {
                    basis=tier==AttributeTier.Protected?"保持原值 · "+plan.Tiers.ProtectionOf(i):RoleAttributeTiers.Label(tier);
                    if(tier!=AttributeTier.Protected && plan.Tiers.Preset.At(i)!=AttributePriority.FollowRole)basis+=" · 自定义";
                    if(tier!=AttributeTier.Protected && plan.Profile.WithinTierPriority(i)>0)basis+=" · 档内优先";
                    if(plan.Allocated[i]>plan.BeforeFill[i])basis+=" · 余量 +"+Display(plan.Allocated[i]-plan.BeforeFill[i]);
                }
                if(plan.After[i]!=plan.Allocated[i])basis+=" · 身体协调 "+Display(plan.Allocated[i])+" → "+Display(plan.After[i]);
                int row=grid.Rows.Add(AttributeName(i),Display(plan.Before[i]),Display(plan.After[i]),
                    (delta>0?"+":"")+Display(delta),basis,weighted?DisplayWeight(plan.WeightPreset,i):null);
                grid.Rows[row].Cells[3].Style.ForeColor=delta<0?MainForm.UiErrorInk:delta>0?MainForm.UiSuccessInk:MainForm.UiMuted;
                if(!weighted && (tier==AttributeTier.Core || tier==AttributeTier.Supporting))
                    grid.Rows[row].Cells[4].Style.ForeColor=tier==AttributeTier.Core?Color.FromArgb(25,73,145):MainForm.UiSuccessInk;
            }
        }
    }
    partial class MainForm
    {
        readonly Button btnOptimizeAttributes=new Button{Name="PlayerOptimizeAttributes",Text="一键属性优化…",AutoSize=true,Enabled=false};
        void OpenAttributeOptimizer(Player player,GrowthOptions selectedRoles=null)
        {
            if(player==null || fm==null){MessageBox.Show("请先连接并选择球员。","一键属性优化");return;}
            if(!Safety.On("core") || !Safety.On("ability") || !Safety.On("date")){MessageBox.Show("当前属性、CA/PA 或日期尚未通过检查。","一键属性优化");return;}
            StopGrow("打开一键属性优化，先停止自动成长");
            var options=(selectedRoles??OptionsFor(player)).Clone();
            var mode=AttributeOptimizationMode.Preserve;
            int? requestedCa=null;
            var store=new AttributePresetStore(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,AttributePresetStore.FileName));
            AttributeOptimizationPreset selectedPreset=null;
            string selectedPresetName=null;
            bool patchPage=false,ignorePatch=false,limitVanilla=true,balancePhysical=true;
            try
            {
                while(true)
                {
                    player=RefreshSelectedPlayer(player);
                    var frame=GrowthStep.Capture(fm.Read,fm.ReadGameDate,player,PlayerGuards(player),true);
                    frame.Billing=BillingFor(player,true);
                    var currentPlayer=player;
                    using(var dialog=new AttributeOptimizationDialog(player,frame,options,mode,requestedCa,store,selectedPreset,selectedPresetName,ignorePatch,
                        limitVanilla,balancePhysical))
                    {
                        if(patchPage)dialog.ShowPatchPage();
                        dialog.ApplyRequested+=plan=>SaveAttributeOptimization(currentPlayer,frame,plan);
                        dialog.RestoreRequested+=()=>OpenEarlySaveRestore(dialog,currentPlayer,frame);
                        var result=dialog.ShowDialog(this);
                        options=dialog.RoleOptions;mode=dialog.SelectedMode;requestedCa=dialog.RequestedTargetCa;
                        selectedPreset=dialog.SelectedPreset;
                        selectedPresetName=dialog.SelectedPresetName;
                        if(result==DialogResult.Retry)
                        {
                            patchPage=dialog.OnPatchPage;
                            ignorePatch=dialog.IgnorePatch;
                            limitVanilla=dialog.LimitVanilla;
                            balancePhysical=dialog.BalancePhysical;
                            continue;
                        }
                        if(result==DialogResult.OK){if(loadedPlayer!=null && loadedPlayer.Uid==player.Uid)LoadPlayer(player);RefreshGrow();}
                        break;
                    }
                }
            }
            catch(Exception ex){MessageBox.Show(ex.Message,"属性优化未完成");}
        }
    }
}
