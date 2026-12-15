// Modified 2026-12-16. GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Fm24Editor
{
    static class ReleaseUpdates
    {
        const string Releases="https://github.com/Ishtare/FM27E0-CAgrowth/releases/";
        public const string Latest=Releases+"latest";
        public static string Page(Version version) {return Releases+"tag/v"+version;}

        public static bool Automatic(IEnumerable<string> lines)
        {
            return !lines.Any(line=>string.Equals(line.Trim(),"checkUpdates=0",StringComparison.OrdinalIgnoreCase));
        }

        // Read only the redirect. Never follow an arbitrary Location or execute a downloaded file.
        public static Version Parse(int status,string location)
        {
            if(status!=302 && status!=301 && status!=307 && status!=308)return null;
            const string prefix=Releases+"tag/v";
            if(location==null || !location.StartsWith(prefix,StringComparison.Ordinal))return null;
            var value=location.Substring(prefix.Length);
            Version parsed;
            return Regex.IsMatch(value,@"\A[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z") &&
                Version.TryParse(value,out parsed) && parsed.ToString()==value ? parsed : null;
        }

        public static Version ReadLatest()
        {
            try
            {
                // Older Framework defaults may omit TLS 1.2. Leave system defaults alone.
                if((int)ServicePointManager.SecurityProtocol!=0)
                    ServicePointManager.SecurityProtocol|=(SecurityProtocolType)3072;
                var request=(HttpWebRequest)WebRequest.Create(Latest);
                request.UserAgent="FM27E0-UpdateCheck";
                request.AllowAutoRedirect=false;
                request.Timeout=request.ReadWriteTimeout=8000;
                request.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
                using(var response=(HttpWebResponse)request.GetResponse())
                    return Parse((int)response.StatusCode,response.Headers["Location"]);
            }
            catch(WebException){return null;}
            catch(NotSupportedException){return null;}
            catch(System.Security.SecurityException){return null;}
        }
    }

    partial class MainForm
    {
        readonly Button updateMenu=new Button {Name="ReleaseUpdates",Text="版本更新 ▾",AutoSize=true};
        readonly ToolStripMenuItem autoUpdates=new ToolStripMenuItem("启动时检查更新（访问 GitHub）")
            {Name="AutomaticUpdateCheck",Checked=true,CheckOnClick=true};
        readonly ToolStripMenuItem checkUpdates=new ToolStripMenuItem("立即检查更新");
        readonly ToolStripMenuItem releasePage=new ToolStripMenuItem("打开 GitHub 发布页");
        System.Version newerRelease;

        Button BuildUpdateMenu()
        {
            StyleButton(updateMenu);
            var menu=new ContextMenuStrip();
            menu.Items.AddRange(new ToolStripItem[]{checkUpdates,releasePage,new ToolStripSeparator(),autoUpdates});
            checkUpdates.Click+=delegate {CheckForUpdates(true);};
            releasePage.Click+=delegate {OpenReleasePage();};
            autoUpdates.Click+=delegate {SaveSettings();};
            updateMenu.ContextMenuStrip=menu;
            updateMenu.Click+=delegate {menu.Show(updateMenu,0,updateMenu.Height);};
            updateMenu.Disposed+=delegate {menu.Dispose();};
            return updateMenu;
        }

        internal void CheckUpdatesOnStartup()
        {
            if(autoUpdates.Checked)CheckForUpdates(false);
        }

        void OpenReleasePage()
        {
            string url=newerRelease==null?ReleaseUpdates.Latest:ReleaseUpdates.Page(newerRelease);
            try {Process.Start(url);}
            catch(Exception){MessageBox.Show(this,"请在浏览器中打开 "+url,"无法打开发布页");}
        }

        async void CheckForUpdates(bool manual)
        {
            if(!checkUpdates.Enabled)return;
            checkUpdates.Enabled=false;
            checkUpdates.Text="正在检查…";
            System.Version latest=null;
            try {latest=await Task.Run(()=>ReleaseUpdates.ReadLatest());}
            catch(Exception){ /* Offline operation must remain available. */ }
            if(IsDisposed || Disposing || !IsHandleCreated)return;
            checkUpdates.Enabled=true;
            checkUpdates.Text="立即检查更新";
            if(!manual && !autoUpdates.Checked)return;
            if(latest!=null)
            {
                newerRelease=latest>new System.Version(Version)?latest:null;
                updateMenu.Text=newerRelease==null?"版本更新 ▾":"有新版本 ▾";
                releasePage.Text=newerRelease==null?"打开 GitHub 发布页":"下载 v"+newerRelease+"（GitHub）";
                StyleButton(updateMenu,newerRelease==null?WorkspaceButtonRole.Secondary:WorkspaceButtonRole.Primary);
            }
            if(!manual)return;
            if(latest==null)
                MessageBox.Show(this,"暂时无法确认 GitHub 最新版本。请稍后重试，或从「版本更新」手动打开发布页。","检查更新");
            else if(newerRelease==null)
                MessageBox.Show(this,"当前版本 v"+Version+"，暂无更新的正式版。","检查更新");
            else if(MessageBox.Show(this,"当前版本 v"+Version+"，发现新版 v"+latest+"。\n打开 GitHub 发布页下载完整 ZIP？",
                "检查更新",MessageBoxButtons.YesNo,MessageBoxIcon.Information,MessageBoxDefaultButton.Button2)==DialogResult.Yes)
                OpenReleasePage();
        }
    }
}
