// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Fm24Editor
{
    // Keep clipboard parsing specific to people. Ordinary text fields, club queries,
    // numeric editors and the attribute-weight importer retain their own semantics.
    sealed class PlayerNameBox : FinderSearchTextBox
    {
        const int WmPaste=0x0302;
        readonly bool search;
        internal Func<IDataObject> ReadClipboard=Clipboard.GetDataObject;
        ToolTip warning;

        internal PlayerNameBox(bool search=true)
        {
            this.search=search;
            ShortcutsEnabled=true;
        }

        static string FirstLine(string text)
        {
            if(string.IsNullOrEmpty(text))return "";
            string clean=text.Replace("\u200b","").Replace("\ufeff","").Replace("\u200e","").Replace("\u200f","")
                .Replace('\u00a0',' ').Replace('\u202f',' ').Trim();
            int end=clean.IndexOfAny(new[]{'\r','\n','\u2028','\u2029','\0'});
            return (end<0?clean:clean.Substring(0,end)).Trim();
        }

        internal static string SearchText(string raw)
        {
            string line=FirstLine(raw);
            // Tab-separated finder and growth rows can start with a checkbox value.
            string[] cells=line.Split('\t').Select(s=>s.Trim()).Where(s=>s.Length>0).ToArray();
            if(cells.Length==0)return "";
            bool flag;
            string name=cells.Length>1 && (bool.TryParse(cells[0],out flag) || cells[0]=="☑" || cells[0]=="☐")?cells[1]:cells[0];
            var uid=Regex.Match(name,@"[\[【]\s*UID\s*[:：#]?\s*([0-9]{1,10})\s*[\]】]\s*$",RegexOptions.IgnoreCase);
            int id;
            if(uid.Success && int.TryParse(uid.Groups[1].Value,out id) && id>0)return "#"+id;
            name=Regex.Replace(name,@"\s*[(（]\d{4}[-/]\d{1,2}[-/]\d{1,2}[)）]\s*$","").Trim();
            name=name.Replace("〔组合〕","").Replace("〔音译〕","").Trim();
            // The Chinese label and the original name are indexed separately.
            var parts=name.Split('/','／');
            if(parts.Length==2 && parts.All(s=>s.Trim().Length>0) && parts[0].Any(c=>c>='\u3400' && c<='\u9fff'))
                name=parts[1].Trim();
            return name;
        }

        internal static string ReadText(IDataObject data)
        {
            if(data==null)return "";
            foreach(string format in new[]{DataFormats.UnicodeText,DataFormats.Text})
            {
                var value=data.GetData(format,true) as string;
                if(!string.IsNullOrWhiteSpace(value))return value;
            }
            return "";
        }

        void PasteWarning(string text)
        {
            if(!Visible || !IsHandleCreated || !Focused)return;
            if(warning==null)warning=new ToolTip();
            warning.Show(text,this,0,Height+3,3500);
        }

        protected override void Dispose(bool disposing)
        {
            if(disposing && warning!=null){warning.Dispose();warning=null;}
            base.Dispose(disposing);
        }

        internal void PasteName(bool replace)
        {
            if(!Enabled || ReadOnly || IsDisposed)return;
            string raw;
            try {raw=ReadText(ReadClipboard());}
            catch(ExternalException)
            {
                PasteWarning("剪贴板正在被占用，请稍后重新粘贴。");
                return;
            }
            string value=search?SearchText(raw):FirstLine(raw);
            if(value.Length==0)
            {
                PasteWarning("剪贴板中没有可粘贴的文字，请先复制姓名。");
                return;
            }
            if(warning!=null)warning.Hide(this);
            int uid;
            if(replace || (search && SelectionLength==0 && Text.StartsWith("#") && PlayerNames.TryUid(Text,out uid)))
                SelectAll();
            Paste(value);
        }

        protected override bool ProcessCmdKey(ref Message message,Keys keyData)
        {
            if(ShortcutsEnabled && (keyData==(Keys.Control|Keys.V) || keyData==(Keys.Shift|Keys.Insert)))
            {
                PasteName(false);
                return true;
            }
            return base.ProcessCmdKey(ref message,keyData);
        }

        protected override void WndProc(ref Message message)
        {
            if(message.Msg==WmPaste)
            {
                PasteName(false);
                return;
            }
            base.WndProc(ref message);
        }

        internal static PlayerNameBox ResultSearch(Control results,string name)
        {
            var input=new PlayerNameBox{Name=name};
            input.BindResultList(results);
            return input;
        }

        internal void BindResultList(Control results)
        {
            results.KeyDown+=(sender,e)=>{
                if(e.KeyData!=(Keys.Control|Keys.V) && e.KeyData!=(Keys.Shift|Keys.Insert))return;
                var grid=results as DataGridView;
                if(grid!=null && grid.IsCurrentCellInEditMode)return;
                if(!CanFocus || !Focus())return;
                e.SuppressKeyPress=true;
                PasteName(true);
            };
        }
    }
}
