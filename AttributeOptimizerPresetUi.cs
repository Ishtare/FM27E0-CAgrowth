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
            MainForm.StyleWorkspaceDialog(this,"属性分档方案");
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
        const string FileFilter="FM27 属性分档方案 (*"+AttributePresetStore.ExportExtension+")|*"+AttributePresetStore.ExportExtension;
        readonly AttributePresetStore store;
        readonly ComboBox selector=new ComboBox{Name="OptimizationPresets",DropDownStyle=ComboBoxStyle.DropDownList,
            AccessibleName="分配方案",Dock=DockStyle.Fill,TabIndex=0};
        readonly WorkspaceGrid grid=new WorkspaceGrid{Name="OptimizationPresetGrid",Dock=DockStyle.Fill,TabIndex=2,
            AllowUserToAddRows=false,AllowUserToDeleteRows=false,RowHeadersVisible=false};
        readonly Button delete;
        RoleAttributeTiers tiers;
        bool selecting;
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
                if(Active.Name==null)return Active.HasOverrides?"未保存方案":AttributeOptimizationPreset.DefaultName;
                return Active.SameAs(Saved)?Active.Name:Active.Name+"（未保存）";
            }
        }

        public AttributePresetEditor(AttributePresetStore store,AttributeOptimizationPreset initial)
        {
            this.store=store;
            Active=initial??AttributeOptimizationPreset.Default;
            Name="OptimizationPresetEditor";Dock=DockStyle.Fill;Margin=Padding.Empty;TabIndex=0;
            ColumnCount=1;RowCount=3;
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            var selectorRow=new RowStyle(SizeType.Absolute);
            RowStyles.Add(selectorRow);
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
            actions.Controls.Add(Command("RestoreRolePriority","恢复角色默认",RestoreDefaults));
            actions.Controls.Add(Command("SaveOptimizationPreset","保存",()=>Save(false),store!=null,WorkspaceButtonRole.Primary));
            actions.Controls.Add(Command("SaveAsOptimizationPreset","另存…",()=>Save(true),store!=null));
            delete=Command("DeleteOptimizationPreset","删除…",Delete,false);
            actions.Controls.Add(delete);
            actions.Controls.Add(Command("ImportOptimizationPreset","导入…",Import,store!=null));
            actions.Controls.Add(Command("ExportOptimizationPreset","导出…",Export));
            for(int i=0;i<actions.Controls.Count;i++)actions.Controls[i].TabIndex=i;
            Controls.Add(actions,0,1);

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
            Controls.Add(grid,0,2);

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
            grid.UpdateRows(()=>{
                grid.Rows.Clear();
                if(tiers==null)return;
                for(int i=0;i<AttributeOptimizationPreset.AttributeCount;i++)
                {
                    string role=RoleAttributeTiers.Label(tiers.RoleDefaultOf(i));
                    string reason=tiers.ForcedProtectionOf(i);
                    int index=grid.Rows.Add(Zh.Attr(FmLayout.Attrs[i]),role);
                    var row=grid.Rows[index];
                    row.Tag=i;
                    if(reason!=null)
                    {
                        row.Cells[2].Value="保持原值 · "+reason;
                        row.ReadOnly=true;
                        row.DefaultCellStyle.ForeColor=MainForm.UiMuted;
                        continue;
                    }

                    var cell=new DataGridViewComboBoxCell{DisplayStyle=DataGridViewComboBoxDisplayStyle.DropDownButton,
                        FlatStyle=FlatStyle.Flat};
                    cell.Items.AddRange(Priorities);
                    cell.Value=cell.Items[(int)Active.At(i)];
                    row.Cells[2]=cell;
                }
            });
        }

        void PriorityChanged(object sender,DataGridViewCellEventArgs e)
        {
            if(grid.UpdatingRows || tiers==null || e.RowIndex<0 || e.ColumnIndex!=2)return;
            var row=grid.Rows[e.RowIndex];
            var cell=row.Cells[2] as DataGridViewComboBoxCell;
            if(row.ReadOnly || cell==null || cell.Value==null)return;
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
                selector.Items.AddRange(presets);
                var saved=presets.FirstOrDefault(item=>string.Equals(item.Name,active.Name,StringComparison.Ordinal));
                selector.SelectedItem=saved??AttributeOptimizationPreset.Default;
                delete.Enabled=Saved!=null;
            }
            finally { selecting=false; }
        }

        void RestoreDefaults()
        {
            Active=Active.Name==null?AttributeOptimizationPreset.Default:AttributeOptimizationPreset.Default.Named(Active.Name);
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
}
