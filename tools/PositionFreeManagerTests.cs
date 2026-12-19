using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Fm24Editor
{
    static class PositionFreeManagerTests
    {
        static int assertions;
        static void Check(bool ok,string message){if(!ok)throw new Exception(message);assertions++;}
        [STAThread] static void Main(string[] args)
        {
            // Always use a disposable fixture. Never load the plugin DLLs.
            var dir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"posfree-"+Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                foreach(string name in new[]{PositionFreeConfig.Name,PositionFreeConfig.Native,PositionFreeConfig.Loader})
                    File.Copy(Path.Combine(args[0],name),Path.Combine(dir,name));
                string cfg=Path.Combine(dir,PositionFreeConfig.Name);
                Check(InstalledPositionFree.Locate(new[]{dir})==null,"never auto-select the package copy");
                foreach(string folder in new[]{"game","second"})
                {
                    var root=Path.Combine(dir,folder);
                    string plugin=Directory.CreateDirectory(Path.Combine(root,"BepInEx","plugins","FM27FootCaFree")).FullName;
                    File.WriteAllText(Path.Combine(root,"fm.exe"),"fixture");
                    File.Copy(cfg,Path.Combine(plugin,PositionFreeConfig.Name));
                    Check(InstalledPositionFree.Locate(new[]{dir,root,root})==Path.Combine(plugin,PositionFreeConfig.Name),"pick installed file once");
                }
                Check(InstalledPositionFree.Locate(Directory.GetDirectories(dir))==null,"ambiguous installations require selection");
                var original=File.ReadAllBytes(cfg);
                var store=new PositionFreeFile(cfg);
                Check(store.Config.Mode=="mild" && store.Config.Scope=="global","distribution defaults");
                var custom=PositionFreeConfig.Parse("mode custom 7\nscope human_club");
                store.Replace(store.Encode(custom),false);
                Check(File.ReadAllBytes(store.Backup).SequenceEqual(original),"save backs up exact original");
                var fresh=new PositionFreeFile(cfg);
                Check(fresh.Config.Cap==7 && fresh.Config.Scope=="human_club","reload after save");
                bool refused=false;
                try{store.Replace(store.Encode(PositionFreeConfig.Parse("mode off")),false);}catch(IOException){refused=true;}
                Check(refused && File.ReadAllBytes(store.Backup).SequenceEqual(original),"stale editor cannot overwrite settings");
                fresh.Replace(File.ReadAllBytes(fresh.Backup),true);
                Check(original.SequenceEqual(File.ReadAllBytes(cfg)),"recover comments byte for byte");
                Check(PositionFreeConfig.Decode(File.ReadAllBytes(store.Backup)).Cap==7,"undo also leaves reverse backup");
                string log=Path.Combine(dir,"FM27FootCaFree.log");
                Check(fresh.LogHint().Contains("未找到"),"no log");
                File.WriteAllText(log,"Installed FM27 27.2.1 (Steam) ... extra_positions=free\n");
                Check(fresh.LogHint().Contains("曾记录"),"install record");
                File.AppendAllText(log,"unsupported game_plugin.dll build\n");
                Check(fresh.LogHint().Contains("不匹配"),"a new failure wins over old success");
                foreach(string name in new[]{PositionFreeConfig.Native,PositionFreeConfig.Loader})
                {
                    string file=Path.Combine(dir,name);
                    var contents=File.ReadAllBytes(file);
                    File.WriteAllBytes(file,new byte[100]);
                    refused=false;
                    try{new PositionFreeFile(cfg);}catch(InvalidDataException){refused=true;}
                    Check(refused && original.SequenceEqual(File.ReadAllBytes(cfg)),"mismatched library rejected");
                    File.WriteAllBytes(file,contents);
                }
                Check(!Directory.GetFiles(dir).Any(x=>x.EndsWith(".tmp") || x.EndsWith(".lock")),"no temp file");
                using(var ui=new PositionFreeManager())
                {
                    ui.CreateControl();ui.Width=530;ui.PerformLayout();
                    Check(ui.AcceptButton==null && ui.CancelButton!=null,"no implicit save on Enter");
                    Check(ui.Controls.OfType<FlowLayoutPanel>().Single().Height>0,"fixed footer");
                }
                Console.WriteLine("PositionFreeManager PASS: "+assertions);
            }
            finally{Directory.Delete(dir,true);}
        }
    }
}
