// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace Fm24Editor
{
    partial class MainForm
    {
        // Exercise the real keyboard and WM_PASTE paths with in-memory text.
        // No test opens or overwrites the user's clipboard.
        static void TestPasteRoute(Action<bool,string> check,PlayerNameBox box,string scope,bool search=true)
        {
            var source=box.ReadClipboard;
            string old=box.Text;
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            int reads=0;
            try
            {
                string sample="\r\n\u200b维克托·约克雷斯\uFEFF\r\n其他行";
                box.ReadClipboard=delegate {
                    reads++;
                    return new DataObject(DataFormats.UnicodeText,sample);
                };
                Func<Keys,bool> key=k=>{
                    var msg=Message.Create(box.Handle,0x100,(IntPtr)(int)(k & Keys.KeyCode),IntPtr.Zero);
                    return (bool)typeof(PlayerNameBox).GetMethod("ProcessCmdKey",flags).Invoke(box,new object[]{msg,k});
                };
                box.Text="旧内容";
                box.SelectAll();
                check(key(Keys.Control|Keys.V) && box.Text=="维克托·约克雷斯" && reads==1,scope+" Ctrl+V inserts Chinese once");
                sample="Viktor Gyökeres";
                box.SelectAll();
                check(key(Keys.Shift|Keys.Insert) && box.Text==sample && reads==2,scope+" Shift+Insert retains accented name");
                sample="维克托·约克雷斯〔音译〕 / Viktor Gyökeres  (1998-06-04)";
                box.SelectAll();
                var paste=Message.Create(box.Handle,0x302,IntPtr.Zero,IntPtr.Zero);
                typeof(PlayerNameBox).GetMethod("WndProc",flags).Invoke(box,new object[]{paste});
                check(box.Text==(search?"Viktor Gyökeres":sample) && reads==3,scope+" right click paste uses the correct search or edit semantics");
                box.Text="Adam Smith";
                box.Select(5,5);
                sample="Wharton";
                check(key(Keys.Control|Keys.V) && box.Text=="Adam Wharton",scope+" replaces only selected surname");
                box.ReadOnly=true;
                key(Keys.Control|Keys.V);
                check(box.Text=="Adam Wharton" && reads==4,scope+" read only paste never accesses the clipboard");
                box.ReadOnly=false;
                box.ReadClipboard=()=>new DataObject();
                box.PasteName(true);
                check(box.Text=="Adam Wharton",scope+" empty clipboard does not erase text");
                box.ReadClipboard=delegate {throw new System.Runtime.InteropServices.ExternalException();};
                box.PasteName(true);
                check(box.Text=="Adam Wharton",scope+" busy clipboard preserves existing input");
                box.ReadClipboard=()=>new DataObject(DataFormats.UnicodeText,sample);
                if(search)
                {
                    box.Text="#123";
                    box.Select(4,0);
                    sample="True\t罗纳尔多 / Cristiano Ronaldo\t40\t200";
                    check(key(Keys.Control|Keys.V) && box.Text=="Cristiano Ronaldo",scope+" pasted grid row replaces a profile UID");
                }
            }
            finally
            {
                box.ReadOnly=false;
                box.ReadClipboard=source;
                box.Text=old;
            }
        }

        void CheckNamePaste(Action<bool,string> check)
        {
            TestPasteRoute(check,txtPlayerSearch,"profile");
            TestPasteRoute(check,fName,"finder");
            TestPasteRoute(check,squadQuery,"squad");
            TestPasteRoute(check,txtGrowPlayerSearch,"growth");
            using(var list=new ScoutList())
            using(var input=PlayerNameBox.ResultSearch(list,"CandidateSearch"))
                TestPasteRoute(check,input,"candidate");
            using(var list=new ListBox())
            using(var input=PlayerNameBox.ResultSearch(list,"SwapPlayerSearch"))
                TestPasteRoute(check,input,"swap");
            using(var dialog=BuildRegistrationDialog(true))
            {
                var input=(PlayerNameBox)dialog.Controls.Find("RegistrationPlayerSearch",true).Single();
                check(!input.Enabled,"unsupported registration remains disabled");
                input.ReadClipboard=delegate {throw new Exception("disabled field accessed clipboard");};
                input.PasteName(true);
                input.Enabled=true;
                TestPasteRoute(check,input,"registration");
            }
            using(var input=new PlayerNameBox(false))
                TestPasteRoute(check,input,"name edit",false);
            check(PlayerNameBox.SearchText("罗纳尔多 / Cristiano Ronaldo (1985-02-05) 年龄 41 [UID 735216]")=="#735216",
                "profile caption prefers unambiguous UID");
            check(PlayerNameBox.SearchText(" \r\n\t亚当·沃顿〔组合〕／Adam Wharton\t22\r\n")== "Adam Wharton",
                "leading blank line and full width slash in pasted player row");
            check(PlayerNameBox.ReadText(new DataObject(DataFormats.Text,"Benzema"))=="Benzema","plain text fallback");
            check(PlayerNameBox.ReadText(new DataObject())=="","non-text data yields no query");
            var test=new Player{Uid=735216,ChineseName="罗纳尔多",Name="Cristiano Ronaldo"};
            players.Add(test);
            playerNameOrder=null;
            rosterIndex=null;
            try
            {
                foreach(string sample in new[]{"克里斯蒂亚诺〔组合〕 / Cristiano Ronaldo", "罗纳尔多", "UID 735216","Cristiano Ronaldo  (1985-02-05)"})
                {
                    txtPlayerSearch.ReadClipboard=()=>new DataObject(DataFormats.UnicodeText,sample);
                    InvokeWorkspaceButton("PlayerPaste");
                    check(lstPlayers.Items.Count==1 && lstPlayers.Items[0]==test &&
                        test.Matches(txtPlayerSearch.Text) && GrowthRowMatches(test,txtPlayerSearch.Text),
                        "explicit paste button reaches the same player in directory, finder and growth: "+sample);
                }
            }
            finally
            {
                txtPlayerSearch.ReadClipboard=Clipboard.GetDataObject;
                txtPlayerSearch.Clear();
                players.Remove(test);playerNameOrder=null;rosterIndex=null;
            }
        }
    }
}
