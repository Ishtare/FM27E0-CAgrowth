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
        void CheckScoutCareer(Action<bool,string> check)
        {
            string root=Path.Combine(Path.GetTempPath(),"fm-career-"+Guid.NewGuid().ToString("N"));
            try
            {
                string a=ScoutCareer.FileFor(root,"科莫"),b=ScoutCareer.FileFor(root,"另一份存档");
                foreach(string invalid in new[]{"..","bad/path","bad\\path","x:1","共享","  ","name."})
                {
                    bool rejected=false;
                    try { ScoutCareer.Create(root,invalid); } catch(InvalidDataException){rejected=true;}
                    check(rejected,"unsafe or reserved workspace name rejected "+invalid);
                }
                ScoutCareer.Create(root,"科莫");ScoutCareer.Create(root,"另一份存档");
                check(ScoutCareer.Names(root).Count()==2,"both careers are listed");
                var who=ScoutBookmark.From(new Player{Uid=62,Name="Test",Born=new DateTime(2002,3,2)});
                var today=new DateTime(2027,4,1);
                Func<int,ScoutPoint> point=delta=>new ScoutPoint{Day=today.AddDays(delta),Who=who,Ca=140+delta,Pa=-95,
                    Attributes=Enumerable.Range(0,54).Select(i=>(byte)(60+(i==2?delta:0))).ToArray()};
                ScoutNotebook.AddPlayers(a,new[]{who});
                check(ScoutPoint.Append(a,new[]{point(0),point(0)})==1,"same-day record deduplicated");
                var edited=point(0);edited.Ca=199;
                check(ScoutPoint.Append(a,new[]{edited})==0 && ScoutNotebook.Read(a).History.Values.Single().Ca==140,"first record preserved");
                check(ScoutPoint.Append(a,new[]{point(1),point(5)})==2,"history advances");
                check(ScoutPoint.Append(b,new[]{point(0)})==1 && ScoutNotebook.Read(b).Players.Count==0,"history and candidates isolated");
                var original=File.ReadAllText(a);
                bool refused=false;
                try{ScoutPoint.Append(a,new[]{point(2),point(6)});}catch(InvalidDataException){refused=true;}
                check(refused && File.ReadAllText(a)==original,"backdated batch rejected intact");
                var malformed=point(7);
                malformed.Attributes[1]=0;
                refused=false;
                try{ScoutPoint.Append(a,new[]{malformed});}catch(InvalidDataException){refused=true;}
                check(refused && File.ReadAllText(a)==original,"invalid snapshot cannot corrupt history");
                refused=false;
                try{ScoutCareer.Create(root,"科莫");}catch(InvalidDataException){refused=true;}
                check(refused && File.ReadAllText(a)==original,"duplicate creation cannot replace an existing career");
                var book=ScoutNotebook.Update(a,n=>n.Players.Clear());
                check(book.History.Count==3 && book.History.Values.Last().Attributes.Length==54,"removing candidate keeps history");
                using(var dialog=BuildCareerHistory(book.History.Values.ToArray(),who.Key,"科莫"))
                {
                    var h=dialog.Handle;
                    var trend=(ScoutTrend)dialog.Controls.Find("CareerTrend",true).Single();
                    var dots=trend.Coordinates();
                    check(dots.Length==3 && dots[0].Y>dots[1].Y && dots[1].Y>dots[2].Y &&
                        Math.Abs((dots[1].X-dots[0].X)*5-(dots[2].X-dots[0].X))<0.1f,
                        "trend spaces snapshots by elapsed game days, not row number");
                    dialog.ClientSize=new Size(540,410);
                    dialog.PerformLayout();
                    var grid=(WorkspaceGrid)dialog.Controls.Find("HistoryGrid",true).Single();
                    check(grid.ReadOnly && grid.Rows.Count==1 && grid.Rows[0].Cells[3].Value.ToString()=="+1.0","history shows signed attribute changes");
                    var to=(ComboBox)dialog.Controls.Find("HistoryTo",true).Single();
                    trend.PickEnd(1);
                    check(to.SelectedIndex==1 && grid.Rows[0].Cells[3].Value.ToString()=="+0.2","trend selects history endpoint and preserves internal 0.2 steps");
                    to.SelectedIndex=0;
                    check(grid.Rows.Count==54 && dialog.AcceptButton==null && dialog.CancelButton!=null,"one date shows all and Esc dismisses");
                    check(grid.Height>80 && grid.Top>=dialog.Controls.Find("HistoryActions",true).Single().Bottom,"narrow history grid fits");
                }
            }
            finally
            {
                foreach(string name in new[]{"科莫","另一份存档"})
                {
                    string path=ScoutCareer.FileFor(root,name);
                    File.Delete(path);File.Delete(path+".lock");
                }
                var folder=Path.Combine(root,ScoutCareer.Folder);
                if(Directory.Exists(folder))Directory.Delete(folder);
                if(Directory.Exists(root))Directory.Delete(root);
            }
        }

        void CheckSeasonPlan(Action<bool,string> check)
        {
            var assignment=ScoutLineup.Assign(new int[,]{{95,90},{81,0}});
            check(assignment.SequenceEqual(new[]{1,0}),"place versatile player in scarce position rather than duplicate");
            check(ScoutLineup.Assign(new int[,]{{95,90}}).Count(p=>p>=0)==1,"one person cannot take two places");
            check(ScoutLineup.Assign(new int[0,11]).All(p=>p<0),"missing positions stay vacant");
            var block=Enumerable.Repeat((byte)20,15).Concat(Enumerable.Repeat((byte)100,54)).ToArray();
            check(Enumerable.Range(0,15).All(p=>ScoutLineup.Score(block,p)==100),"perfect attributes and positions cap at 100");
            block[4]=11;
            check(ScoutLineup.Score(block,4)==0 && ScoutLineup.Score(null,3)==0,"unverified or unfamiliar positions excluded");
            var today=new DateTime(2028,2,28);
            check(ScoutLineup.Days(today,new DateTime(2028,3,1))==2 && ScoutLineup.Days(null,today)==null &&
                ScoutLineup.Days(today,null)==null && ScoutLineup.Remaining(0)=="今天到期","leap dates, missing dates and exact expiry");
            var club=new Club{Addr=900,Name="Test"};
            var members=Enumerable.Range(0,15).Select(i=>{
                var player=new Player{Uid=100+i,Name="Test "+i};
                var row=new SquadRow{Player=player,Block=block,Loan=i==13?"租入":i==14?"租出":i==12?"待确认":"未租借",
                    Health=i==0?"受伤":"无",ContractEnd=today.AddDays(i*30)};
                return new SeasonMember{Row=row,Team=1,AtClub=i!=14,Squad="一线队",OtherClub="Club",
                    Scores=Enumerable.Repeat(100-i,15).ToArray(),LoanEnd=i>=13?today.AddDays(30):(DateTime?)null};
            }).ToArray();
            check(!members[14].Eligible(true) && !members[0].Eligible(false) && members[0].Eligible(true),"injury toggle never includes outgoing players");
            using(var dialog=BuildSeasonPlan(club,members,today))
            {
                var handle=dialog.Handle;
                var tabs=(TabControl)dialog.Controls.Find("SeasonTabs",true).Single();
                handle=tabs.Handle;
                var lineup=(WorkspaceGrid)dialog.Controls.Find("LineupGrid",true).Single();
                var shape=(ComboBox)dialog.Controls.Find("Formation",true).Single();
                var pitch=(ScoutPitch)dialog.Controls.Find("ScoutPitch",true).Single();
                var horizon=(ComboBox)dialog.Controls.Find("ContractHorizon",true).Single();
                var contracts=(WorkspaceGrid)dialog.Controls.Find("ContractWatch",true).Single();
                var loans=(WorkspaceGrid)dialog.Controls.Find("LoanWatch",true).Single();
                var direction=(ComboBox)dialog.Controls.Find("LoanDirection",true).Single();
                check(dialog.AcceptButton==null && dialog.CancelButton!=null && lineup.ReadOnly && contracts.ReadOnly && loans.ReadOnly,"season workbook is read only");
                using(var large=new Font(dialog.Font.FontFamily,dialog.Font.Size*1.4f))
                {
                    dialog.Font=large;
                    dialog.ClientSize=new Size(650,510);
                    dialog.PerformLayout();
                    for(int i=0;i<shape.Items.Count;i++)
                    {
                        shape.SelectedIndex=i;
                        var starters=lineup.Rows.Cast<DataGridViewRow>().Select(r=>(Player)r.Tag).ToArray();
                        check(starters.Length==11 && starters.Distinct().Count()==11 && !starters.Contains(members[0].Player) && !starters.Contains(members[14].Player),
                            "eleven distinct available starters "+i);
                        check(ScoutPitch.Lines(ScoutLineup.Slots[i]).SelectMany(l=>l).OrderBy(j=>j).SequenceEqual(Enumerable.Range(0,11)),"pitch slots complete "+i);
                        var cards=pitch.Controls.Cast<Control>().ToArray();
                        check(cards.All(c=>c.Height>0 && c.Width>0 && cards.All(o=>o==c || !c.Bounds.IntersectsWith(o.Bounds))),"no overlapping players "+i);
                    }
                    var tools=dialog.Controls.Find("LineupActions",true).Single();
                    check(lineup.Height>75 && lineup.Parent.Parent==tools.Parent &&
                        lineup.Parent.Top+lineup.Top>=tools.Bottom && lineup.Parent.ClientRectangle.Contains(lineup.Bounds),
                        "narrow lineup remains usable");
                    tabs.SelectedIndex=1;
                    horizon.SelectedIndex=1;
                    check(contracts.Rows.Count==2,"30-day filter inclusive");
                    horizon.SelectedIndex=0;
                    check(contracts.Rows.Count==14 && !contracts.Rows.Cast<DataGridViewRow>().Any(r=>r.Tag==members[13].Player),"main contracts exclude borrowed players");
                    tabs.SelectedIndex=2;
                    check(loans.Rows.Count==2,"confirmed loans only");
                    for(int i=1;i<4;i++)
                    {
                        direction.SelectedIndex=i;
                        check(loans.Rows.Count==1 && loans.Rows[0].Tag==members[i==1?13:i==2?14:12].Player,"loan status isolation "+i);
                    }
                    dialog.Font=Font;
                }
            }
        }
    }
}
