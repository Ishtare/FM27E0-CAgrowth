// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Fm24Editor
{
    partial class MainForm
    {
        internal static void CheckScoutWorkbench(Action<bool,string> check)
        {
            using(var form=new MainForm(false,false))
            {
                form.freezeTimer.Stop();
                form.CheckScoutStore(check);
                form.CheckScoutCareer(check);
                form.CheckSeasonPlan(check);
                form.CheckScoutViews(check);
            }
        }

        void CheckScoutStore(Action<bool,string> check)
        {
            string path=Path.Combine(Path.GetTempPath(),"scout-"+Guid.NewGuid().ToString("N")+".xml");
            var p=new Player { Name="A & B", Uid=78, Born=new DateTime(2004,2,29), ChineseName="球员" };
            var saved=ScoutBookmark.From(p);
            try
            {
                check(saved.Matches(p) && !saved.Matches(null),"complete bookmark identity required");
                p.Name="Second"; check(!saved.Matches(p),"same UID with new name is unmatched");
                p.Name=saved.Name;p.Born=p.Born.Value.AddDays(1);
                check(!saved.Matches(p),"same UID and name with a different birthday are unmatched");
                p.Born=null; check(ScoutBookmark.From(p)==null,"unverified birthday cannot be saved");
                fName.Text="林 & Li"; fNation.Text="中国"; fClub.Text="球队";
                fAgeMin.Value=16;fAgeMax.Value=25;fPa.Value=164;fCa.Value=88;
                fListed.Checked=true;fExpires.Value=2029;fPos.SelectedIndex=5;
                var filter=CaptureScoutFilter("年轻人");
                var first=ScoutNotebook.Update(path,b=>b.Players.Add(saved.Key,saved));
                ScoutNotebook.Update(path,b=>b.Filters.Add(filter.Title,filter));
                ScoutNotebook.Update(path,b=>b.Players[saved.Key].Note="优先 <左路>");
                var book=ScoutNotebook.Read(path);
                check(first.Players[saved.Key].Note=="" && book.Players[saved.Key].Note=="优先 <左路>" &&
                    book.Filters.Count==1,"atomic merge keeps notes, names and saved queries");
                var xml=File.ReadAllText(path);
                check(!xml.Contains("Person=") && !xml.Contains("Address="),"bookmarks contain no process pointers");
                InvokeWorkspaceButton("ResetPlayerFinder");
                for(int i=0;i<3;i++)
                {
                    var row=gridFind.Rows[gridFind.Rows.Add("Test")];
                    row.Tag=new Player {Uid=i+1};
                    row.Cells[FinderAgeCheckColumn].Value=true;
                    check(finderCompare.Enabled==(i==1) && finderBookmark.Enabled,"finder commands reflect visible checks "+i);
                }
                gridFind.Rows[2].Visible=false;
                check(finderCompare.Enabled,"hidden check excluded from comparison");
                RestoreScoutFilter(book.Filters["年轻人"]);
                check(gridFind.Rows.Count==0 && !finderCompare.Enabled && !finderBookmark.Enabled &&
                    CaptureScoutFilter("年轻人").Encode().ToString()==filter.Encode().ToString(),
                    "applying a preset restores every field and discards stale selections");
                bool rejected=false;
                try {ScoutNotebook.Update(path,b=>b.Filters[filter.Title].MinAge=80);}
                catch(InvalidDataException){rejected=true;}
                check(rejected && File.ReadAllText(path)==xml,"invalid preset leaves old data intact");
                using(AtomicXmlFile.Lock(path))
                {
                    bool locked=false;
                    try {ScoutNotebook.Update(path,b=>b.Players.Clear());} catch(IOException){locked=true;}
                    check(locked && File.ReadAllText(path)==xml,"a busy notebook cannot lose data");
                }
                check(ScoutNotebook.Update(path,b=>b.Players.Remove(saved.Key)).Filters.Count==1 &&
                    ScoutNotebook.Read(path).Players.Count==0,"removing a bookmark preserves presets");
                fAgeMin.Value=fAgeMax.Value=14;
                var youth=CaptureScoutFilter("最小年龄");
                check(ScoutNotebook.Update(path,b=>b.Filters.Add(youth.Title,youth)).Filters[youth.Title].MaxAge==14,
                    "youth search matches the lower bound of both age inputs");
                var left=new Player{Uid=8,Person=111,Club=100,Name="One",Born=new DateTime(1998,2,1)};
                var right=new Player{Uid=9,Person=222,Club=101,Name="Two",Born=new DateTime(2003,4,2)};
                var picks=new[]{ScoutBookmark.From(left),ScoutBookmark.From(right)};
                check(ScoutNotebook.AddPlayers(path,picks)==2,"two clubs can contribute to one shortlist");
                ScoutNotebook.Update(path,b=>b.Players[picks[0].Key].Note="夏窗");
                check(ScoutNotebook.AddPlayers(path,picks)==0 && ScoutNotebook.Read(path).Players[picks[0].Key].Note=="夏窗",
                    "duplicate bookmarks preserve existing notes");
                var moved=new Player{Uid=8,Person=333,Club=102,Name="One",Born=left.Born};
                var current=new PlayerRosterIndex(new[]{moved});
                check(picks[0].Resolve(current)==moved && picks[1].Resolve(current)==null,"a new save resolves only exact identities at fresh addresses");
                check(picks[0].Resolve(new PlayerRosterIndex(new[]{left,moved}))==null,"ambiguous UID cannot resolve");
                bool partial=false;
                try { ScoutNotebook.AddPlayers(path,new[]{saved,null}); } catch(InvalidDataException){partial=true;}
                check(partial && ScoutNotebook.Read(path).Players.Count==2,"missing birthday blocks the entire bookmark batch");
                foreach(var broken in new[]{"<ScoutNotebook version='2'/>","<invalid","<!DOCTYPE r><ScoutNotebook version='1'/>"})
                {
                    File.WriteAllText(path,broken);
                    bool blocked=false;
                    try {ScoutNotebook.Update(path,b=>b.Filters.Clear());}
                    catch(System.Xml.XmlException){blocked=true;}
                    catch(InvalidDataException){blocked=true;}
                    check(blocked && File.ReadAllText(path)==broken,"invalid XML or unknown version stays untouched");
                }
            }
            finally {File.Delete(path);File.Delete(path+".lock");}
        }

        void CheckScoutViews(Action<bool,string> check)
        {
            var oldLayout=CurrentBuildProfile.Active;
            var oldSafety=Safety.Off;
            var buffer=Marshal.AllocHGlobal(0x7000);
            try
            {
                Marshal.Copy(new byte[0x7000],0,buffer,0x7000);
                ulong start=(ulong)buffer.ToInt64();
                fm=WorkspaceWorkflowTests.AttachSavedFixture(start,start+0x100,21);
                scannedSaveLoads=21;
                Safety.Off=new[]{"injury","date","contract"}.ToDictionary(x=>x,x=>"test");
                var club=new Club {Addr=start+0x500,Name="Test FC",Uid=99};
                for(int i=0;i<3;i++)
                {
                    var p=new Player {Uid=8123+i,Name="Scout "+i,ChineseName="球员"+i,Club=club.Addr,
                        Born=new DateTime(2000,2,29),Person=start+0x2000+(ulong)i*0x1000,Extra=i==1?FmLayout.PlayerCoachExtra:0};
                    foreach(var guard in PlayerGuards(p))PutPlayerWriteBytes(guard.Key,guard.Value);
                    PutPlayerWriteBytes(p.Person+FmLayout.BirthDate,BitConverter.GetBytes(FmDate.WithDate(0,p.Born.Value)));
                    PutPlayerWriteBytes(p.Tail-FmLayout.AbilityBeforePerson,BitConverter.GetBytes((short)(140+i))
                        .Concat(BitConverter.GetBytes((short)-95)).ToArray());
                    var block=Enumerable.Repeat((byte)1,FmLayout.PosCount).Concat(Enumerable.Repeat((byte)60,FmLayout.AttrCount)).ToArray();
                    block[12]=20;block[FmLayout.AttrStart+34]=(byte)(60+5*i);
                    PutPlayerWriteBytes(p.Block,block);
                    players.Add(p);
                }
                rosterIndex=null;
                var tabs=(TabControl)squadPage.Parent;
                var handle=tabs.Handle;
                tabs.SelectedTab=squadPage;
                handle=lstSquad.Handle;
                lstSquadClubs.Items.Add(club);
                lstSquadClubs.SelectedItem=club;
                check(squadRows.Count==3 && lstSquad.Items.Count==3 && squadRows[1].Ca=="141" && squadRows[0].Pa=="≤190",
                    "verified roster includes player-coach and dynamic PA");
                check(squadRows[0].Age=="—" && squadRows[0].Health=="—","no system age or healthy status when unavailable");
                lstSquad.Items[0].Checked=true;
                check(!squadCompare.Enabled && squadSave.Enabled,"one check enables bookmarks only");
                lstSquad.Items[1].Checked=true;
                check(squadCompare.Enabled && CheckedSquad().Length==2,"a second check enables comparison");
                OrderSquad(3);
                check(lstSquad.Items[0].SubItems[3].Text=="142" && !lstSquad.Items[0].Checked &&
                    CheckedSquad().Select(p=>p.Uid).OrderBy(uid=>uid).SequenceEqual(new[]{8123,8124}),
                    "CA descending retains checks by player, not by row");
                OrderSquad(3);
                check(lstSquad.Items[0].SubItems[3].Text=="140" && squadCompare.Enabled,"second click reverses sort");
                squadRows[0].Pa="99";squadRows[2].Pa="—";
                OrderSquad(4);
                check(lstSquad.Items[0].SubItems[4].Text=="≤190" && lstSquad.Items[2].SubItems[4].Text=="—",
                    "dynamic PA uses the numeric ceiling and unknown PA sorts last");
                OrderSquad(4);
                check(lstSquad.Items[0].SubItems[4].Text=="99" && lstSquad.Items[2].SubItems[4].Text=="—",
                    "unknown PA remains last in ascending order");
                lstSquad.Items[2].Checked=true;
                check(!squadCompare.Enabled,"three checks disable comparison");
                squadQuery.Text="球员1";
                check(lstSquad.Items.Count==1 && CheckedSquad().Length==0 && !squadCompare.Enabled,"search clears hidden checks");
                squadQuery.Text="#8123";
                check(lstSquad.Items.Count==1 && lstSquad.Items[0].Text.Contains("Scout 0"),"team UID lookup");
                squadQuery.Text="scout";
                check(lstSquad.Items.Count==3,"English query matches all samples");
                loadedPlayer=players.Last();
                var oldDraft=loadedBlock=new byte[]{1,2,3};
                var first=ScoutSnapshot(VerifiedScoutPlayer(players[0]),null,club.Addr,true);
                var second=ScoutSnapshot(VerifiedScoutPlayer(players[1]),null,club.Addr,true);
                using(var dialog=BuildScoutComparison(first,second))
                {
                    var grid=(WorkspaceGrid)dialog.Controls.Find("ComparisonValues",true).Single();
                    var role=(ComboBox)dialog.Controls.Find("CompareRole",true).Single();
                    check(dialog.AcceptButton==null && dialog.CancelButton!=null && grid.ReadOnly && grid.Rows.Count==8+54,
                        "read-only comparison has no default submit action");
                    check(role.Items.Count==GrowthProfile.All.Length && role.Items.Count>=88,"all existing roles available");
                    handle=dialog.Handle;
                    using(var bigger=new Font(dialog.Font.FontFamily,dialog.Font.Size*1.4f))
                    {
                        dialog.Font=bigger;
                        dialog.ClientSize=new Size(566,455);
                        dialog.PerformLayout();
                        var tools=dialog.Controls.Find("CompareFilters",true).Single();
                        check(grid.Height>90 && grid.Top>=tools.Bottom && tools.Controls.Cast<Control>().All(c=>tools.ClientRectangle.Contains(c.Bounds)),
                            "comparison at 140% and narrow width retains both filters and grid");
                        var diff=(CheckBox)dialog.Controls.Find("CompareDifferences",true).Single();
                        diff.Checked=true;
                        check(grid.Rows.Count==2 && grid.Rows[1].Cells[3].Value.ToString()=="-1","only CA and one attribute differ");
                        diff.Checked=false;
                        ((CheckBox)dialog.Controls.Find("CompareKeyOnly",true).Single()).Checked=true;
                        for(int i=0;i<role.Items.Count;i++)
                        {
                            role.SelectedIndex=i;
                            var profile=GrowthProfile.All[i];
                            check(grid.Rows.Count==profile.Core.Union(profile.Supporting).Count(),"key filter matches preset "+i);
                        }
                        dialog.Font=Font;
                    }
                }
                check(loadedPlayer==players.Last() && oldDraft==loadedBlock && changes.Count==0 && !growOn,"comparison preserves editor and never writes");
                PutPlayerWriteBytes(players[0].Person+FmLayout.Uid,BitConverter.GetBytes(9898));
                bool refused=false;
                try{VerifiedScoutPlayer(players[0]);}catch(InvalidDataException){refused=true;}
                check(refused,"stale player rejected");
                SelectCareer("示例生涯");
                check(!CheckFinderSave(22) && lstSquad.Items.Count==0 && squadRows.Count==0 && squadQuery.Text=="",
                    "new save clears squad, preview and checks");
                check(careerTitle==null && careerButtons.All(b=>b.Text.Contains("共享")),"reloading detaches named workspace from both tabs");
            }
            finally
            {
                fm=null;
                CurrentBuildProfile.Select(oldLayout.Version,oldLayout.ImageSize);
                Safety.Off=oldSafety;
                Marshal.FreeHGlobal(buffer);
            }
        }
    }
}
