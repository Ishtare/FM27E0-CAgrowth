// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Fm24Editor
{
    partial class MainForm
    {
        Button finderCompare,finderBookmark,finderPresets;

        Player[] ScoutFinderSelection()
        {
            return CheckedFinderRows(gridFind,false).Select(x=>(Player)x.Tag).ToArray();
        }

        void AddScoutTools(FlowLayoutPanel bar,Button search)
        {
            finderCompare=ScoutButton("FinderCompare","双人对比",()=>ComparePlayers(this,ScoutFinderSelection()));
            finderBookmark=ScoutButton("FinderBookmark","收藏勾选",()=>BookmarkPlayers(ScoutFinderSelection()));
            finderPresets=ScoutButton("FinderPresets","筛选预设 ▾",ShowScoutFilters);
            search.EnabledChanged+=delegate { finderPresets.Enabled=search.Enabled; };
            bar.Controls.AddRange(new Control[]{finderPresets,finderCompare,finderBookmark,
                ScoutButton("FinderCandidates","候选名单…",ShowScoutCandidates),CareerButton("FinderCareer",ScoutFinderSelection)});
        }

        void UpdateScoutTools(bool ready,int count)
        {
            finderCompare.Enabled=ready && count==2;
            finderBookmark.Enabled=ready && count>0;
        }

        static void ScoutAction(Form owner,Action run)
        {
            try { run(); }
            catch(Exception ex)
            {
                MessageBox.Show(owner,ex.Message,"球探工作台",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
        }

        static string ScoutText(Form owner,string title,string initial,int limit)
        {
            using(var dialog=new Form())
            {
                StyleWorkspaceDialog(dialog,title);
                dialog.FormBorderStyle=FormBorderStyle.FixedDialog;
                dialog.MaximizeBox=false;
                dialog.ClientSize=new Size(440,118);
                var input=new TextBox {Dock=DockStyle.Top,MaxLength=limit,Text=initial,AccessibleName=title};
                var ok=new Button {Text="保存",DialogResult=DialogResult.OK};
                dialog.Controls.Add(input);
                dialog.Controls.Add(DialogActions(dialog,DialogDismiss("CancelScoutText","取消"),ok));
                dialog.Shown+=delegate {input.Focus();input.SelectAll();};
                return dialog.ShowDialog(owner)==DialogResult.OK?input.Text.Trim():null;
            }
        }

        ScoutFilter CaptureScoutFilter(string title)
        {
            return new ScoutFilter {Title=title, Query=fName.Text, Nation=fNation.Text, Club=fClub.Text,
                MinAge=(int)fAgeMin.Value, MaxAge=(int)fAgeMax.Value, Position=fPos.SelectedIndex,
                Ca=(int)fCa.Value, Pa=(int)fPa.Value, Year=(int)fExpires.Value, Listed=fListed.Checked, Free=fFree.Checked};
        }

        void RestoreScoutFilter(ScoutFilter filter)
        {
            var f=ScoutFilter.Decode(filter.Encode());
            fName.Text=f.Query; fNation.Text=f.Nation; fClub.Text=f.Club;
            fAgeMin.Value=f.MinAge; fAgeMax.Value=f.MaxAge; fPos.SelectedIndex=f.Position;
            fCa.Value=f.Ca; fPa.Value=f.Pa; fExpires.Value=f.Year; fListed.Checked=f.Listed; fFree.Checked=f.Free;
            gridFind.ReplaceResults(new DataGridViewRow[0]);
            gridFind.SetEmptyMessage("已加载预设，按 Enter 搜索。");
            lblFind.Text="当前预设「"+f.Title+"」。请核对后搜索。";
            fName.Focus();
        }

        void ShowScoutFilters()
        {
            ScoutAction(this,delegate {
                string path=scoutPath;
                var book=ScoutNotebook.Read(path);
                var menu=new ContextMenuStrip();
                menu.Closed+=delegate { BeginInvoke((Action)menu.Dispose); };
                menu.Items.Add("保存当前条件…",null,delegate {
                    ScoutAction(this,delegate {
                        var name=ScoutText(this,"保存筛选预设 · 输入名称","",60);
                        if(string.IsNullOrEmpty(name))return;
                        bool replace=book.Filters.ContainsKey(name);
                        if(replace && MessageBox.Show(this,"覆盖已有预设「"+name+"」？","保存筛选预设",
                            MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                        var filter=CaptureScoutFilter(name);
                        ScoutNotebook.Update(path,b=>{
                            if(!replace && b.Filters.ContainsKey(name))throw new InvalidDataException("同名预设刚被添加，请重新打开。");
                            b.Filters[name]=filter;
                        });
                        ShowOperationFeedback(FeedbackKind.Success,"已保存筛选预设「"+name+"」。");
                    });
                });
                if(book.Filters.Count>0)
                {
                    menu.Items.Add(new ToolStripSeparator());
                    var remove=new ToolStripMenuItem("删除预设");
                    foreach(var filter in book.Filters.Values.OrderBy(f=>f.Title))
                    {
                        var entry=filter;
                        string label=entry.Title.Replace("&","&&");
                        menu.Items.Add(label,null,delegate { RestoreScoutFilter(entry); });
                        remove.DropDownItems.Add(label,null,delegate {
                            if(MessageBox.Show(this,"确定删除预设「"+entry.Title+"」？","删除预设",
                                MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes)
                                ScoutAction(this,()=>ScoutNotebook.Update(path,b=>b.Filters.Remove(entry.Title)));
                        });
                    }
                    menu.Items.Add(new ToolStripSeparator());
                    menu.Items.Add(remove);
                }
                menu.Show(finderPresets,new Point(0,finderPresets.Height));
            });
        }

        Player VerifiedScoutPlayer(Player requested)
        {
            var current=requested==null?null:RosterIndex.Unique(requested.Uid);
            if(current==null || current.Person!=requested.Person || current.Extra!=requested.Extra ||
                current.Born!=requested.Born || current.Name!=requested.Name ||
                !RosterPlayerIdentity.Matches(fm.Read,PlayerGuards(current)))
                throw new InvalidDataException("球员身份已变化或无法唯一确认，请刷新名单。");
            DateTime born;
            var packed=fm.ReadU32(current.Person+FmLayout.BirthDate);
            if(!packed.HasValue || !Birthdays.TryDecode(packed.Value,out born) || current.Born!=born)
                throw new InvalidDataException("生日与当前资料不一致，请刷新名单。");
            return current;
        }

        void CheckScoutSession()
        {
            VerifyRosterConnection();
            if(autoScanning || rosterRefreshing || reconnectAfterRead || !CheckFinderSave())
                throw new InvalidOperationException("正在刷新名单或存档已变化，请重新核对。");
        }

        void BookmarkPlayers(Player[] selected)
        {
            if(selected.Length==0)return;
            ScoutAction(this,delegate {
                CheckScoutSession();
                var items=selected.Select(p=>ScoutBookmark.From(VerifiedScoutPlayer(p))).ToArray();
                CheckScoutSession();
                int added=ScoutNotebook.AddPlayers(scoutPath,items);
                ShowOperationFeedback(FeedbackKind.Success,"候选名单新增 "+added+" 人，已收藏 "+(items.Length-added)+" 人。未启动培养。");
            });
        }

        void ShowScoutCandidates()
        {
            ScoutAction(this,delegate {
                using(var dialog=new Form())
                {
                    StyleWorkspaceDialog(dialog,"候选名单 · 本机收藏");
                    dialog.MinimumSize=new Size(550,350);
                    dialog.ClientSize=new Size(850,520);
                    var list=new ScoutList {Name="Candidates",AccessibleName="候选球员"};
                    foreach(string label in new[]{"球员","UID","生日","当前名单","备注"})list.Columns.Add(label);
                    list.SizeChanged+=delegate {
                        int u=Math.Max(14,list.Font.Height);
                        list.Columns[0].Width=Math.Max(12*u,list.ClientSize.Width-30*u-24);
                        list.Columns[1].Width=6*u; list.Columns[2].Width=7*u;
                        list.Columns[3].Width=6*u; list.Columns[4].Width=11*u;
                    };
                    var path=scoutPath;
                    var hint=new Label {Dock=DockStyle.Top, ForeColor=UiMuted, Padding=new Padding(0,4,0,8),UseMnemonic=false,
                        Text="工作区「"+CareerLabel+"」。按 UID、姓名、生日匹配，未匹配的记录仅供整理。空格切换勾选。"};
                    WrapDockedLabel(hint);
                    var bar=WrappingBar("CandidateActions");
                    var query=PlayerNameBox.ResultSearch(list,"CandidateSearch");
                    query.Width=175;
                    bar.Controls.Add(FieldGroup(FieldLabel("搜索"),query));
                    var book=ScoutNotebook.Read(path);
                    Func<ScoutBookmark,Player> resolve=item=>item.Resolve(RosterIndex);
                    Func<ScoutBookmark[]> selected=()=>list.CheckedItems.Cast<ListViewItem>().Select(r=>(ScoutBookmark)r.Tag).ToArray();
                    Func<Player[]> live=()=>{
                        CheckScoutSession();
                        if(path!=scoutPath)throw new InvalidDataException("工作区已切换，请重新打开。");
                        var people=selected().Select(resolve).ToArray();
                        if(people.Any(x=>x==null))throw new InvalidDataException("请取消勾选未匹配的球员。");
                        return people.Select(VerifiedScoutPlayer).ToArray();
                    };
                    var actions=DialogActions(dialog,DialogDismiss("CloseCandidates","关闭"));
                    var compare=ScoutButton("CompareCandidates","双人对比",()=>ScoutAction(dialog,()=>ComparePlayers(dialog,live())));
                    Player[] toGrow=null;
                    Player toOpen=null;
                    var grow=ScoutButton("GrowCandidates","加入培养名单",()=>ScoutAction(dialog,delegate {
                        toGrow=live();
                        dialog.DialogResult=DialogResult.OK;
                    }));
                    var open=ScoutButton("OpenCandidate","打开资料",()=>ScoutAction(dialog,delegate {
                        toOpen=live().Single();
                        dialog.DialogResult=DialogResult.OK;
                    }));
                    bool loading=false;
                    Action redraw=null;
                    var note=ScoutButton("CandidateNote","编辑备注",()=>ScoutAction(dialog,delegate {
                        var item=selected().Single();
                        var text=ScoutText(dialog,"候选备注 · "+item.Display,item.Note,200);
                        if(text==null)return;
                        book=ScoutNotebook.Update(path,b=>b.Players[item.Key].Note=text);
                        redraw();
                    }));
                    var remove=ScoutButton("RemoveCandidates","移出收藏",()=>ScoutAction(dialog,delegate {
                        var items=selected();
                        if(MessageBox.Show(dialog,"从本机收藏移出 "+items.Length+" 人？培养名单不变。","移出收藏",
                            MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                        book=ScoutNotebook.Update(path,b=>{foreach(var item in items)b.Players.Remove(item.Key);});
                        redraw();
                    }));
                    var record=ScoutButton("CandidateRecord","记录成长",()=>ScoutAction(dialog,()=>RecordCareer(dialog,live())));
                    bar.Controls.AddRange(new Control[]{open,compare,grow,note,remove,record});
                    Action update=delegate {
                        if(loading)return;
                        var items=selected();
                        bool valid=items.Length>0 && items.All(i=>resolve(i)!=null);
                        compare.Enabled=valid && items.Length==2;
                        open.Enabled=valid && items.Length==1;
                        grow.Enabled=valid;
                        record.Enabled=valid && careerTitle!=null;
                        note.Enabled=items.Length==1;
                        remove.Enabled=items.Length>0;
                        dialog.Text="候选名单 · 本机收藏 "+book.Players.Count+" 人　已勾选 "+items.Length+" 人";
                    };
                    redraw=delegate {
                        loading=true;
                        list.BeginUpdate();
                        try
                        {
                            list.Items.Clear();
                            string q=query.Text.Trim();
                            foreach(var item in book.Players.Values.OrderBy(x=>x.Name))
                            {
                                var player=resolve(item);
                                if(q!="" && (item.Display+" "+item.Name+" "+item.Note+" "+item.Uid).IndexOf(q,StringComparison.OrdinalIgnoreCase)<0 &&
                                    (player==null || !player.Matches(q)))continue;
                                list.Items.Add(new ListViewItem(new[]{item.Display,item.Uid.ToString(),item.Birth.ToString("yyyy-MM-dd"),
                                    player!=null?"已匹配":"未匹配",item.Note}){Tag=item,ToolTipText=item.Display+"  "+item.Note});
                            }
                        }
                        finally {list.EndUpdate();loading=false;}
                        update();
                    };
                    query.TextChanged+=delegate {redraw();};
                    list.ItemChecked+=delegate {update();};
                    dialog.Controls.Add(list);
                    dialog.Controls.Add(bar);
                    dialog.Controls.Add(hint);
                    dialog.Controls.Add(actions);
                    dialog.Shown+=delegate {redraw();};
                    FitWindowToWorkArea(dialog,this);
                    if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                    CheckScoutSession();
                    if(toOpen!=null) OpenPlayerProfile(VerifiedScoutPlayer(toOpen));
                    if(toGrow!=null) AddPlayersToGrowth(toGrow.Select(VerifiedScoutPlayer).ToArray());
                }
            });
        }
    }
}
