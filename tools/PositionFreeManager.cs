// GPL-3.0-or-later with ADDITIONAL-TERMS.txt. Standalone, no game or plugin DLL loading.
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Fm24Editor
{
    // Prefer the running installation. Never guess between copies or select a bundled sample.
    static class InstalledPositionFree
    {
        internal static string Locate(IEnumerable<string> roots)
        {
            string found=null;
            foreach(string dir in roots.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if(!File.Exists(Path.Combine(dir,"fm.exe")))continue;
                string file=Path.Combine(dir,"BepInEx","plugins","FM27FootCaFree",PositionFreeConfig.Name);
                if(!File.Exists(file))continue;
                if(found!=null)return null;
                found=file;
            }
            return found;
        }

        static bool Local(string path)
        {
            return !string.IsNullOrEmpty(path) && Regex.IsMatch(path,@"^[a-zA-Z]:[\\/]") &&
                new DriveInfo(path.Substring(0,1)).DriveType==DriveType.Fixed;
        }

        internal static string Detect()
        {
            try
            {
                var running=new List<string>();
                foreach(var p in Process.GetProcessesByName("fm"))
                using(p)
                {
                    var dir=Path.GetDirectoryName(p.MainModule.FileName);
                    if(Local(dir))running.Add(dir);
                }
                if(running.Count!=0)return Locate(running);
                var steam=Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath",null) as string;
                if(!Local(steam))return null;
                var libraries=new List<string>{steam};
                string index=Path.Combine(steam,"steamapps","libraryfolders.vdf");
                if(File.Exists(index) && new FileInfo(index).Length<1048576)
                    foreach(string line in File.ReadLines(index))
                    {
                        var match=Regex.Match(line,@"^\s*""path""\s+""([^""]+)""");
                        if(match.Success)libraries.Add(match.Groups[1].Value.Replace(@"\\",@"\"));
                    }
                return Locate(libraries.Where(Local).Select(x=>Path.GetFullPath(Path.Combine(x,"steamapps","common","Football Manager 27"))));
            }
            catch(Exception){return null;}
        }
    }

    sealed class PositionFreeFile
    {
        internal readonly string PathName;
        internal readonly PositionFreeConfig Config;
        readonly byte[] snapshot;
        internal string Backup {get{return PathName+".manager.bak";}}
        internal PositionFreeFile(string path)
        {
            PathName=Path.GetFullPath(path);
            PositionFreeConfig.CheckPair(PathName);
            snapshot=PositionFreeConfig.ReadSmall(PathName);
            Config=PositionFreeConfig.Decode(snapshot);
        }

        internal byte[] Encode(PositionFreeConfig value)
        {
            return Encoding.UTF8.GetBytes("# FM27 Position-Free v1.3.0-posfree.1\r\n# mode off / observe / mild / full / custom 1..20\r\n# scope global / human_club\r\nmode "+
                value.Directive+"\r\nscope "+value.Scope+"\r\n");
        }

        internal void Replace(byte[] bytes,bool restoring)
        {
            PositionFreeConfig.Decode(bytes);
            PositionFreeConfig.CheckPair(PathName);
            string temp=PathName+"."+Guid.NewGuid().ToString("N")+".tmp";
            using(var stream=new FileStream(PathName+".manager.lock",FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,1,FileOptions.DeleteOnClose))
            {
                if(File.Exists(Backup))
                {
                    var prior=PositionFreeConfig.ReadSmall(Backup);
                    PositionFreeConfig.Decode(prior);
                    if(restoring && !prior.SequenceEqual(bytes))throw new IOException("备份已变化，请重新读取。");
                }
                else if(restoring)throw new IOException("找不到上次配置。");
                try
                {
                    using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    { f.Write(bytes,0,bytes.Length); f.Flush(true); }
                    if(!snapshot.SequenceEqual(PositionFreeConfig.ReadSmall(PathName)))throw new IOException("当前配置已被其他程序修改，请重新读取。");
                    File.Replace(temp,PathName,Backup);
                }
                finally{if(File.Exists(temp))File.Delete(temp);}
            }
        }

        internal string LogHint()
        {
            string log=Path.Combine(Path.GetDirectoryName(PathName),"FM27FootCaFree.log");
            if(!File.Exists(log))return "未找到运行日志。文件校验通过不代表插件已在游戏中加载。";
            string tail;
            using(var f=new FileStream(log,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
            {
                f.Position=Math.Max(0,f.Length-65536);
                tail=Encoding.UTF8.GetString(new BinaryReader(f).ReadBytes((int)(f.Length-f.Position)));
            }
            string line=tail.Split('\n').LastOrDefault(l=>l.Contains("unsupported game_plugin.dll build") ||
                l.Contains("native hook starting") || (l.Contains("Installed ") && l.Contains("extra_positions=free")));
            string state=line==null?"末段未发现明确加载记录":line.Contains("unsupported")?"最近记录显示游戏版本不匹配":
                line.Contains("Installed ")?"曾记录位置减免加载成功":"最近启动尚未见安装成功记录";
            return "日志 "+File.GetLastWriteTime(log).ToString("yyyy-MM-dd HH:mm")+"   "+state+"。日志不能证明当前模式。";
        }
    }

    sealed class PositionFreeManager : Form
    {
        readonly ComboBox mode=Choice("停用","观察（仅日志）","温和 · 10/20","完全 · 1/20","自定义上限");
        readonly ComboBox scope=Choice("全球球员","仅执教俱乐部");
        readonly NumericUpDown cap=new NumericUpDown{Minimum=1,Maximum=20,Value=10,Width=84,AccessibleName="逆足计费上限"};
        readonly TextBox path=new TextBox{ReadOnly=true,Dock=DockStyle.Fill,AccessibleName="配置文件",BackColor=Color.White};
        readonly Label summary=Note("请选择 FM27FootCaFree 文件夹中的 foot_ca_free.cfg。");
        readonly Label explanation=Note("");
        readonly Label log=Note("");
        readonly Label capLabel=Note("上限");
        readonly Button save=ActionButton("保存并备份"),undo=ActionButton("恢复上次配置"),refresh=ActionButton("重新读取");
        static readonly string[] Modes={"off","observe","mild","full","custom"};
        PositionFreeFile current;
        static Label Note(string value){return new Label{AutoSize=true,Text=value,UseMnemonic=false,ForeColor=Color.FromArgb(40,62,86),Margin=new Padding(3,7,3,7)};}
        static Button ActionButton(string caption){return new Button{AutoSize=true,Text=caption,Padding=new Padding(7,4,7,4),UseVisualStyleBackColor=true};}
        static ComboBox Choice(params string[] values)
        {
            var c=new ComboBox{Width=185,DropDownStyle=ComboBoxStyle.DropDownList};c.Items.AddRange(values);c.SelectedIndex=0;return c;
        }
        static FlowLayoutPanel Row(params Control[] controls)
        {
            var p=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,WrapContents=true,Margin=Padding.Empty};
            foreach(var c in controls){c.Anchor=AnchorStyles.Left;c.TabIndex=p.Controls.Count;p.Controls.Add(c);}
            return p;
        }
        internal PositionFreeManager()
        {
            Text="FM27 位置与逆足减免  ·  配置助手";
            AutoScaleMode=AutoScaleMode.Dpi;
            Font=new Font("Microsoft YaHei UI",10);
            BackColor=Color.White;StartPosition=FormStartPosition.CenterScreen;
            ClientSize=new Size(720,505);MinimumSize=new Size(500,400);Padding=new Padding(18);
            var find=ActionButton("自动定位游戏配置");var open=ActionButton("手动选择…");var close=ActionButton("关闭");
            close.DialogResult=DialogResult.Cancel;CancelButton=close;
            var footer=Row(save,undo,close);footer.Dock=DockStyle.Bottom;footer.TabIndex=1;
            var area=new Panel{AutoScroll=true,Dock=DockStyle.Fill,TabIndex=0};
            var body=new TableLayoutPanel{AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Dock=DockStyle.Top,ColumnCount=1};
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            var title=Note("Position-Free   /   v1.3.0-posfree.1");title.Font=new Font(Font.FontFamily,14,FontStyle.Bold);
            foreach(var item in new Control[]{title,Row(find,refresh,open),path,summary,Row(Note("减免模式"),mode,capLabel,cap),
                Row(Note("生效范围"),scope),explanation,log,Note("只修改所选目录的配置。游戏可能热重载，首次测试请先备份存档。")})
            {
                item.TabIndex=body.Controls.Count;body.RowStyles.Add(new RowStyle(SizeType.AutoSize));body.Controls.Add(item,0,body.RowCount++);
            }
            area.Controls.Add(body);Controls.Add(area);Controls.Add(footer);
            open.Click+=delegate{
                using(var f=new OpenFileDialog{Filter="补丁配置|foot_ca_free.cfg",RestoreDirectory=true})
                    if(f.ShowDialog(this)==DialogResult.OK)ReadConfig(f.FileName);
            };
            refresh.Click+=delegate{ReadConfig(path.Text);};
            find.Click+=delegate{DetectConfig();};
            save.Click+=delegate{Commit(false);};undo.Click+=delegate{Commit(true);};
            mode.SelectedIndexChanged+=delegate{Describe();};scope.SelectedIndexChanged+=delegate{Describe();};cap.ValueChanged+=delegate{Describe();};
            Describe();
            DetectConfig();
        }
        void DetectConfig()
        {
            string file=InstalledPositionFree.Detect();
            if(file!=null){ReadConfig(file);return;}
            current=null;path.Clear();log.Text="";
            summary.Text="未找到唯一的游戏配置。请启动 FM 后重新定位，或手动选择安装目录中的 foot_ca_free.cfg。";
            Describe();
        }
        PositionFreeConfig Draft()
        {
            return PositionFreeConfig.Parse("mode "+Modes[mode.SelectedIndex]+(mode.SelectedIndex==4?" "+(int)cap.Value:"")+
                "\nscope "+(scope.SelectedIndex==0?"global":"human_club"));
        }
        void Describe()
        {
            bool loaded=current!=null;
            mode.Enabled=scope.Enabled=loaded;
            cap.Enabled=loaded && mode.SelectedIndex==4;
            cap.Visible=capLabel.Visible=mode.SelectedIndex==4;
            refresh.Enabled=path.Text.Length>0;
            undo.Enabled=loaded && File.Exists(current.Backup);
            var draft=Draft();
            save.Enabled=loaded && (draft.Directive!=current.Config.Directive || draft.Scope!=current.Config.Scope);
            if(save.Enabled){save.UseVisualStyleBackColor=false;save.BackColor=Color.FromArgb(30,84,178);save.ForeColor=Color.White;}
            else{save.BackColor=Color.Gainsboro;save.ForeColor=Color.DimGray;}
            explanation.Text=!loaded?"":draft.Description+"。\r\n"+(draft.Cap>0?
                "位置减免与逆足联动。上限 20 仍有惯用脚保护。":"停用和观察均不减免位置或逆足成本。")+
                (draft.Scope=="global"?"":" 仅执教俱乐部时，游戏预览可能仍显示原版。");
        }
        void ReadConfig(string file)
        {
            current=null;path.Text=file;log.Text="";
            try
            {
                current=new PositionFreeFile(file);
                mode.SelectedIndex=Array.IndexOf(Modes,current.Config.Mode);scope.SelectedIndex=current.Config.Scope=="global"?0:1;
                cap.Value=current.Config.Mode=="custom"?current.Config.Cap:10;
                var folder=new DirectoryInfo(Path.GetDirectoryName(file));
                bool inPlugins=folder.Parent!=null && folder.Parent.Name.Equals("plugins",StringComparison.OrdinalIgnoreCase);
                summary.Text=(inPlugins?"插件目录":"分发副本（不会修改已安装的插件）")+"   |   已核对双 DLL\r\n当前文件  "+current.Config.Description;
                try{log.Text=current.LogHint();}catch(IOException){log.Text="日志暂不可读。";}
            }
            catch(Exception ex){current=null;summary.Text="无法加载  ·  "+ex.Message;}
            Describe();
        }
        void Commit(bool restore)
        {
            if(current==null)return;
            try
            {
                byte[] target=restore?PositionFreeConfig.ReadSmall(current.Backup):current.Encode(Draft());
                string title=restore?"恢复上次配置":"保存配置";
                if(MessageBox.Show(this,path.Text+"\n\n当前  "+current.Config.Description+"\n改为  "+PositionFreeConfig.Decode(target).Description+
                    "\n\n"+(restore?"将恢复上次备份，当前文件会成为新备份。":"配置将按两条指令重新生成，原文件（含注释）会替换上一次助手备份。")+"继续吗？",title,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                current.Replace(target,restore);ReadConfig(path.Text);
            }
            catch(Exception ex){MessageBox.Show(this,ex.Message,"未完成操作",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
        }
        [STAThread] static void Main()
        {
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new PositionFreeManager());
        }
    }
}
