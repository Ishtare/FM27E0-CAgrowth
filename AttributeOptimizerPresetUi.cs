// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Fm24Editor
{
    sealed class AttributePresetDialog : Form
    {
        readonly AttributePresetEditor editor;
        public AttributeOptimizationPreset Preset { get { return editor.Active; } }
        public string SchemeName { get { return editor.SchemeName; } }

        internal AttributePresetDialog(AttributePresetStore store,AttributeOptimizationPreset initial,RoleAttributeTiers tiers)
        {
            Name="OptimizationPresetDialog";
            MainForm.StyleWorkspaceDialog(this,"属性分配方案");
            ClientSize=new Size(620,540);
            MinimumSize=new Size(470,400);
            editor=new AttributePresetEditor(store,initial);
            editor.BindTiers(tiers);
            var preview=new Button{Name="PreviewOptimizationPreset",Text="用于预览"};
            var footer=MainForm.DialogActions(this,MainForm.DialogDismiss("CloseOptimizationPresets","取消"),preview);
            footer.AutoSize=true;
            footer.TabIndex=1;
            preview.Click+=delegate
            {
                if(editor.CommitEditing())DialogResult=DialogResult.OK;
            };
            Controls.Add(editor);
            Controls.Add(footer);
            if(editor.LoadError!=null)
            {
                var note=new Label{Name="OptimizationPresetLoadError",Text=editor.LoadError,
                    ForeColor=MainForm.UiWarningInk,AutoSize=true,Dock=DockStyle.Top};
                EventHandler wrap=delegate{note.MaximumSize=new Size(Math.Max(1,ClientSize.Width-Padding.Horizontal),0);};
                ClientSizeChanged+=wrap;
                wrap(this,EventArgs.Empty);
                Controls.Add(note);
            }
        }
    }

    sealed class AttributePresetEditor : TableLayoutPanel
    {
        static readonly string[] Priorities={"跟随角色默认","核心","重要","普通","低优先（可让出预算）","保持原值"};
        const string FileFilter="FM27 属性分配方案 (*"+AttributePresetStore.ExportExtension+")|*"+AttributePresetStore.ExportExtension;
        readonly AttributePresetStore store;
        readonly ComboBox selector=new ComboBox{Name="OptimizationPresets",DropDownStyle=ComboBoxStyle.DropDownList,
            AccessibleName="分配方案",Dock=DockStyle.Fill,TabIndex=0};
        readonly WorkspaceGrid grid=new WorkspaceGrid{Name="OptimizationPresetGrid",Dock=DockStyle.Fill,TabIndex=3,
            AllowUserToAddRows=false,AllowUserToDeleteRows=false,RowHeadersVisible=false};
        readonly FlowLayoutPanel weightSettings=new FlowLayoutPanel{Name="OptimizationWeightSettings",Dock=DockStyle.Fill,
            AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,WrapContents=true,TabIndex=2};
        readonly Label weightHint=new Label{Name="OptimizationWeightHint",AutoSize=true,Dock=DockStyle.Fill,
            Text="留空=保持原值，填 0=重分配压至下限",ForeColor=MainForm.UiWarningInk};
        readonly NumericUpDown floor=new NumericUpDown{Name="OptimizationWeightFloor",AccessibleName="全局下限",
            Minimum=AttributeOptimizationPreset.MinFloor,Maximum=AttributeOptimizationPreset.MaxFloor,Width=61,TabIndex=0};
        readonly ComboBox strategy=new ComboBox{Name="OptimizationWeightStrategy",AccessibleName="分配策略",
            DropDownStyle=ComboBoxStyle.DropDownList,Width=122,TabIndex=1};
        readonly Button delete,reset;
        RoleAttributeTiers tiers;
        bool selecting,refreshingWeights;
        public AttributeOptimizationPreset Active {get;private set;}
        AttributeOptimizationPreset Saved
        {
            get
            {
                var selected=selector.SelectedItem as AttributeOptimizationPreset;
                return selected!=null && selected.Name!=null?selected:null;
            }
        }
        public string SchemeName
        {
            get
            {
                if(Active.Name==null)return Active.IsWeighted?"数值权重（未保存）":
                    Active.HasOverrides?"未保存方案":AttributeOptimizationPreset.DefaultName;
                return Active.SameAs(Saved)?Active.Name:Active.Name+"（未保存）";
            }
        }

        public AttributePresetEditor(AttributePresetStore store,AttributeOptimizationPreset initial)
        {
            this.store=store;
            Active=initial??AttributeOptimizationPreset.Default;
            Name="OptimizationPresetEditor";Dock=DockStyle.Fill;Margin=Padding.Empty;TabIndex=0;
            ColumnCount=1;RowCount=5;
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            var selectorRow=new RowStyle(SizeType.Absolute);
            RowStyles.Add(selectorRow);
            RowStyles.Add(new RowStyle(SizeType.AutoSize));
            RowStyles.Add(new RowStyle(SizeType.AutoSize));
            RowStyles.Add(new RowStyle(SizeType.AutoSize));
            RowStyles.Add(new RowStyle(SizeType.Percent,100));
            Controls.Add(selector,0,0);
            // The native combo can grow after its handle is created or its font changes.
            EventHandler fitSelector=delegate
            {
                int height=Math.Max(selector.Height,selector.PreferredHeight)+selector.Margin.Vertical;
                if(selectorRow.Height!=height)selectorRow.Height=height;
            };
            selector.HandleCreated+=fitSelector;
            selector.FontChanged+=fitSelector;
            selector.SizeChanged+=fitSelector;
            fitSelector(selector,EventArgs.Empty);

            var actions=new FlowLayoutPanel{Name="OptimizationPresetActions",Dock=DockStyle.Fill,
                AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,WrapContents=true,TabIndex=1};
            reset=Command("RestoreRolePriority","恢复角色默认",RestoreDefaults);
            actions.Controls.Add(reset);
            actions.Controls.Add(Command("SaveOptimizationPreset","保存",()=>Save(false),store!=null,WorkspaceButtonRole.Primary));
            actions.Controls.Add(Command("SaveAsOptimizationPreset","另存…",()=>Save(true),store!=null));
            delete=Command("DeleteOptimizationPreset","删除…",Delete,false);
            actions.Controls.Add(delete);
            actions.Controls.Add(Command("ImportOptimizationPreset","导入…",Import,store!=null));
            actions.Controls.Add(Command("ExportOptimizationPreset","导出…",Export));
            for(int i=0;i<actions.Controls.Count;i++)actions.Controls[i].TabIndex=i;
            Controls.Add(actions,0,1);

            var floorLabel=new Label{Text="全局下限",AutoSize=true,Anchor=AnchorStyles.Left};
            strategy.Items.AddRange(new object[]{"极限顶满","平滑分配"});
            weightSettings.Controls.Add(floorLabel);
            weightSettings.Controls.Add(floor);
            weightSettings.Controls.Add(strategy);
            var paste=Command("PasteOptimizationWeights","批量粘贴…",PasteWeights);
            paste.TabIndex=2;
            weightSettings.Controls.Add(paste);
            Controls.Add(weightSettings,0,2);
            Controls.Add(weightHint,0,3);
            SizeChanged+=delegate
            {
                weightHint.MaximumSize=new Size(Math.Max(1,ClientSize.Width-weightHint.Margin.Horizontal),0);
            };
            floor.ValueChanged+=WeightSettingsChanged;
            strategy.SelectedIndexChanged+=WeightSettingsChanged;

            grid.Columns.Add("Attribute","属性");
            grid.Columns.Add("RoleDefault","角色默认档");
            grid.Columns.Add("Effective","生效档");
            grid.Columns[0].ReadOnly=grid.Columns[1].ReadOnly=true;
            grid.Columns[0].FillWeight=29;
            grid.Columns[1].FillWeight=27;
            grid.Columns[2].FillWeight=44;
            foreach(DataGridViewColumn column in grid.Columns)column.SortMode=DataGridViewColumnSortMode.NotSortable;
            MainForm.StyleWorkspaceGrid(grid);
            grid.DefaultCellStyle.WrapMode=DataGridViewTriState.True;
            grid.AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.AllCellsExceptHeaders;
            Controls.Add(grid,0,4);

            var presets=new AttributeOptimizationPreset[0];
            try { if(store!=null)presets=store.Load(); }
            catch(Exception ex)
            {
                LoadError="本地方案读取失败。"+ex.Message;
            }
            SetChoices(presets,Active);
            selector.SelectedIndexChanged+=delegate
            {
                if(selecting || selector.SelectedItem==null)return;
                Active=(AttributeOptimizationPreset)selector.SelectedItem;
                delete.Enabled=Saved!=null;
                RefreshRows();
            };
            grid.CurrentCellDirtyStateChanged+=delegate
            {
                if(grid.IsCurrentCellDirty && grid.CurrentCell is DataGridViewComboBoxCell)
                    grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            grid.CellValueChanged+=PriorityChanged;
            grid.CellValidating+=ValidateWeightCell;
        }

        public readonly string LoadError;

        public void BindTiers(RoleAttributeTiers context)
        {
            tiers=context;
            RefreshRows();
        }

        public static string PriorityName(AttributePriority priority) { return Priorities[(int)priority]; }

        void RefreshRows()
        {
            bool weighted=Active.IsWeighted;
            refreshingWeights=true;
            try
            {
                weightSettings.Visible=weightHint.Visible=weighted;
                reset.Text=weighted?"清空权重":"恢复角色默认";
                if(weighted)
                {
                    floor.Value=Active.Floor;
                    strategy.SelectedIndex=(int)Active.Strategy;
                }
            }
            finally { refreshingWeights=false; }
            grid.Columns[1].HeaderText=weighted?"范围":"角色默认档";
            grid.Columns[2].HeaderText=weighted?"数值权重":"生效档";
            grid.UpdateRows(()=>{
                grid.Rows.Clear();
                if(tiers==null)return;
                for(int i=0;i<AttributeOptimizationPreset.AttributeCount;i++)
                {
                    string reason=tiers.ForcedProtectionOf(i);
                    string role=weighted?(reason??"可分配"):RoleAttributeTiers.Label(tiers.RoleDefaultOf(i));
                    int index=grid.Rows.Add(Zh.Attr(FmLayout.Attrs[i]),role);
                    var row=grid.Rows[index];
                    row.Tag=i;
                    if(weighted)
                        row.Cells[2].Value=AttributeOptimizationPreset.FormatWeight(Active.WeightAt(i));
                    if(reason!=null)
                    {
                        if(!weighted)row.Cells[2].Value="保持原值 · "+reason;
                        row.ReadOnly=true;
                        row.DefaultCellStyle.ForeColor=MainForm.UiMuted;
                        continue;
                    }
                    if(weighted)continue;

                    var cell=new DataGridViewComboBoxCell{DisplayStyle=DataGridViewComboBoxDisplayStyle.DropDownButton,
                        FlatStyle=FlatStyle.Flat};
                    cell.Items.AddRange(Priorities);
                    cell.Value=cell.Items[(int)Active.At(i)];
                    row.Cells[2]=cell;
                }
            });
        }

        void WeightSettingsChanged(object sender,EventArgs e)
        {
            if(!refreshingWeights && Active.IsWeighted && strategy.SelectedIndex>=0)
                Active=Active.WithWeightSettings((int)floor.Value,(AttributeWeightStrategy)strategy.SelectedIndex);
        }

        void ValidateWeightCell(object sender,DataGridViewCellValidatingEventArgs e)
        {
            if(!Active.IsWeighted || grid.UpdatingRows || e.RowIndex<0 || e.ColumnIndex!=2 || grid.Rows[e.RowIndex].ReadOnly)return;
            decimal? weight;
            e.Cancel=!AttributeOptimizationPreset.TryParseWeight(Convert.ToString(e.FormattedValue),out weight);
            grid.Rows[e.RowIndex].Cells[2].ErrorText=e.Cancel?"请输入数字，例如 -1.5、0 或 8.5。留空保留原值。":"";
        }

        void PriorityChanged(object sender,DataGridViewCellEventArgs e)
        {
            if(grid.UpdatingRows || tiers==null || e.RowIndex<0 || e.ColumnIndex!=2)return;
            var row=grid.Rows[e.RowIndex];
            if(row.ReadOnly)return;
            if(Active.IsWeighted)
            {
                decimal? weight;
                if(AttributeOptimizationPreset.TryParseWeight(Convert.ToString(row.Cells[2].Value),out weight))
                    Active=Active.WithWeight((int)row.Tag,weight);
                return;
            }
            var cell=row.Cells[2] as DataGridViewComboBoxCell;
            if(cell==null || cell.Value==null)return;
            int priority=cell.Items.IndexOf(cell.Value);
            if(priority<0)return;
            Active=Active.WithPriority((int)row.Tag,(AttributePriority)priority);
        }

        public bool CommitEditing() { return !grid.IsCurrentCellInEditMode || grid.EndEdit(); }

        void SetChoices(AttributeOptimizationPreset[] presets,AttributeOptimizationPreset active)
        {
            Active=active;
            selecting=true;
            try
            {
                selector.Items.Clear();
                selector.Items.Add(AttributeOptimizationPreset.Default);
                selector.Items.Add(AttributeOptimizationPreset.WeightedDefault);
                selector.Items.AddRange(presets);
                var saved=presets.FirstOrDefault(item=>string.Equals(item.Name,active.Name,StringComparison.Ordinal));
                selector.SelectedItem=saved??(active.IsWeighted?AttributeOptimizationPreset.WeightedDefault:
                    AttributeOptimizationPreset.Default);
                delete.Enabled=Saved!=null;
            }
            finally { selecting=false; }
        }

        void RestoreDefaults()
        {
            var cleared=Active.IsWeighted?
                AttributeOptimizationPreset.WeightedDefault.WithWeightSettings(Active.Floor,Active.Strategy):
                AttributeOptimizationPreset.Default;
            Active=Active.Name==null?cleared:cleared.Named(Active.Name);
            RefreshRows();
        }

        void PasteWeights()
        {
            using(var dialog=new AttributeWeightPasteDialog(Active,tiers))
            {
                if(dialog.ShowDialog(FindForm())!=DialogResult.OK)return;
                Active=dialog.Updated;
            }
            RefreshRows();
        }

        void Save(bool asNew)
        {
            var saved=asNew?null:Saved;
            var preset=Active;
            if(saved==null)
            {
                string name=AskName(asNew?"另存属性分档方案":"保存属性分档方案",preset.Name);
                if(name==null)return;
                preset=preset.Named(name);
            }
            SetChoices(store.Save(preset,saved),preset);
        }

        void Delete()
        {
            var saved=Saved;
            if(saved==null || MessageBox.Show(FindForm(),"删除本地方案“"+saved.Name+"”？","删除属性分档方案",
                MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            SetChoices(store.Delete(saved),AttributeOptimizationPreset.Default);
            RefreshRows();
        }

        void Import()
        {
            using(var dialog=new OpenFileDialog{Title="导入属性分档方案",Filter=FileFilter})
            {
                if(dialog.ShowDialog(FindForm())!=DialogResult.OK)return;
                var preset=AttributePresetStore.Import(dialog.FileName);
                if(selector.Items.Cast<AttributeOptimizationPreset>().Any(item=>
                    string.Equals(item.Name,preset.Name,StringComparison.OrdinalIgnoreCase)))
                {
                    string name=AskName("已有同名方案，请为导入副本命名",preset.Name);
                    if(name==null)return;
                    preset=preset.Named(name);
                }
                SetChoices(store.Save(preset),preset);
                RefreshRows();
            }
        }

        void Export()
        {
            var preset=Active;
            if(preset.Name==null)
            {
                string name=AskName("为导出的属性分档方案命名",null);
                if(name==null)return;
                preset=preset.Named(name);
            }
            using(var dialog=new SaveFileDialog{Title="导出当前属性分档",Filter=FileFilter,
                DefaultExt=AttributePresetStore.ExportExtension.Substring(1),AddExtension=true,
                FileName="属性分档"+AttributePresetStore.ExportExtension})
            {
                if(dialog.ShowDialog(FindForm())==DialogResult.OK)AttributePresetStore.Export(dialog.FileName,preset);
            }
        }

        string AskName(string title,string current)
        {
            using(var dialog=new Form())
            {
                MainForm.StyleWorkspaceDialog(dialog,title);
                dialog.FormBorderStyle=FormBorderStyle.FixedDialog;
                dialog.MaximizeBox=false;
                dialog.ClientSize=new Size(400,120);
                var input=new TextBox{Name="OptimizationPresetName",AccessibleName="方案名称",Dock=DockStyle.Top,
                    MaxLength=AttributeOptimizationPreset.MaxNameLength,Text=current??""};
                var save=new Button{Text="确定",DialogResult=DialogResult.OK};
                dialog.Controls.Add(input);
                dialog.Controls.Add(MainForm.DialogActions(dialog,MainForm.DialogDismiss("CancelPresetName","取消"),save));
                dialog.AcceptButton=save;
                input.SelectAll();
                return dialog.ShowDialog(FindForm())==DialogResult.OK?input.Text:null;
            }
        }

        Button Command(string name,string text,Action action,bool enabled=true,WorkspaceButtonRole role=WorkspaceButtonRole.Secondary)
        {
            var button=new Button{Name=name,Text=text,AutoSize=true,Enabled=enabled};
            MainForm.StyleButton(button,role);
            button.Click+=delegate
            {
                if(!CommitEditing())return;
                try { action(); }
                catch(Exception ex) { MessageBox.Show(FindForm(),ex.Message,"属性分档方案",MessageBoxButtons.OK,MessageBoxIcon.Warning); }
            };
            return button;
        }
    }

    sealed class AttributeWeightPasteDialog : Form
    {
        public AttributeOptimizationPreset Updated { get; private set; }

        internal AttributeWeightPasteDialog(AttributeOptimizationPreset draft,RoleAttributeTiers tiers)
        {
            Name="AttributeWeightPasteDialog";
            MainForm.StyleWorkspaceDialog(this,"批量粘贴数值权重");
            ClientSize=new Size(592,418);MinimumSize=new Size(460,335);
            var body=new TableLayoutPanel{Name="OptimizationWeightPasteBody",Dock=DockStyle.Fill,ColumnCount=1,RowCount=3};
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            body.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            var findingsRow=new RowStyle(SizeType.Absolute,0);
            body.RowStyles.Add(findingsRow);
            var hint=new Label{Name="OptimizationWeightPasteHint",Text="每行填一个属性及权重，如 射门=8.5。分隔符支持等号、冒号或 Tab。",
                AutoSize=true,Dock=DockStyle.Fill,ForeColor=MainForm.UiMuted};
            var input=new TextBox{Name="OptimizationWeightPasteInput",AccessibleName="属性权重文本",
                Multiline=true,AcceptsReturn=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill,TabIndex=0};
            var errors=new TextBox{Name="OptimizationWeightPasteErrors",AccessibleName="粘贴校验错误",
                Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill,Visible=false,
                ForeColor=MainForm.UiErrorInk,BackColor=Color.White};
            body.Controls.Add(hint,0,0);body.Controls.Add(input,0,1);body.Controls.Add(errors,0,2);
            EventHandler fit=delegate
            {
                hint.MaximumSize=new Size(Math.Max(1,body.ClientSize.Width-hint.Margin.Horizontal),0);
                findingsRow.Height=errors.Visible?errors.Font.Height*4+errors.Margin.Vertical+8:0;
            };
            body.SizeChanged+=fit;
            errors.FontChanged+=fit;
            errors.VisibleChanged+=fit;
            var apply=new Button{Name="ApplyOptimizationWeightPaste",Text="应用到草稿"};
            apply.Click+=delegate
            {
                AttributeOptimizationPreset updated;
                string error;
                if(AttributeWeightText.TryApply(input.Text,draft,tiers,out updated,out error))
                {
                    Updated=updated;
                    DialogResult=DialogResult.OK;
                    return;
                }
                errors.Text=error;errors.Visible=true;fit(this,EventArgs.Empty);
            };
            var footer=MainForm.DialogActions(this,MainForm.DialogDismiss("CloseOptimizationWeightPaste","取消"),apply);
            footer.AutoSize=true;footer.TabIndex=1;
            Controls.Add(body);Controls.Add(footer);
            fit(this,EventArgs.Empty);
        }
    }
}
