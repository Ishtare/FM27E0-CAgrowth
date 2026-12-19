// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
// Scope fields follow aa66609/fm27-foot-ca-free v1.2.0, crates/core/src/profiles.rs
// and crates/native-hook/src/scope.rs. Only read on matching verified Steam builds.
using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Fm24Editor
{
    sealed class PositionFreeScope
    {
        readonly NativeEngineLayout layout;
        readonly ulong module,humanSlot,basic,trial,youth,reserve;
        readonly EligibilityReader r;
        internal PositionFreeScope(NativeEngineLayout profile,ulong address,Func<ulong,int,byte[]> read)
        {
            layout=profile;module=address;r=new EligibilityReader(read);
            if(profile==NativeEngineLayout.Steam2721)
            {humanSlot=0x58CAE40;basic=0x4CB73B8;trial=0x4E5CDB8;youth=0x4F70D88;reserve=0x5129D58;}
            else if(profile==NativeEngineLayout.Steam272)
            {humanSlot=0x58C9E40;basic=0x4CB63B8;trial=0x4E5BDB8;youth=0x4F6FD88;reserve=0x5128D58;}
            else throw new InvalidDataException("未核对该版本的执教范围。");
        }
        ulong Club(ulong team)
        {
            if(team==0 || r.Ptr(team)!=module+layout.Team || r.Byte(team+0x2F)!=0)return 0;
            ulong club=r.Ptr(team+0x30);
            return club!=0 && r.Ptr(club)==module+layout.Club?club:0;
        }
        ulong Contract(ulong person,ulong contract,params ulong[] types)
        {
            if(contract==0 || !types.Contains(r.Ptr(contract)-module) || r.Ptr(contract+8)!=person)return 0;
            return Club(r.Ptr(contract+0x10));
        }
        ulong Employer(ulong person,bool playing)
        {
            ulong extra=r.Ptr(person+0xB0),club=0;
            if(playing && extra!=0)club=Contract(person,r.Ptr(extra),layout.Loan,trial,youth);
            if(club==0)club=Contract(person,r.Ptr(person+0xA8),layout.Contract,basic);
            if(club==0 && extra!=0)club=Contract(person,r.Ptr(extra+8),reserve);
            if(club==0 && extra!=0)club=Contract(person,r.Ptr(extra+24),reserve);
            return club;
        }
        internal ulong Managed()
        {
            ulong person=r.Ptr(module+humanSlot);
            return person!=0 && r.Ptr(person)==module+layout.Manager?Employer(person,false):0;
        }
        internal int ClubUid(ulong club){return r.Int(club+12);}
        internal bool Eligible(Player player,bool local)
        {
            bool coach=player.Extra==0xF8;
            if((!coach && player.Extra!=0) || player.Tail<0x10288 ||
                r.Ptr(player.Tail-0x288)!=module+(coach?layout.CoachPlayer:layout.Player) ||
                r.Ptr(player.Person)!=module+(coach?layout.Coach:layout.Person) ||
                player.Uid<=0 || r.Int(player.Person+FmLayout.Uid)!=player.Uid)return false;
            if(!local)return true;
            ulong home=Managed();
            if(home==0)return false;
            ulong team=r.Ptr(player.Tail-0x158);
            ulong current=team==0?Employer(player.Person,true):Club(team);
            return current==home && (team==0 || player.Club==home);
        }
        internal bool Unchanged(Func<ulong,int,byte[]> read)
        {
            return r.Matches(read);
        }
    }

    sealed class PositionFreeRuntime
    {
        readonly FmProcess process;
        readonly string folder,file,log;
        readonly DateTime start;
        readonly ulong native;
        readonly Stopwatch age=Stopwatch.StartNew();
        readonly long nativeStamp,loaderStamp;
        long logLength=-1,logStamp;
        string logConfig;
        internal readonly PositionFreeConfig Config;
        internal readonly string State;
        internal bool Active {get{return native!=0 && Config!=null && Config.Cap>0 && State==null;}}
        static bool SamePath(string a,string b){return string.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        internal PositionFreeRuntime(FmProcess fm)
        {
            process=fm;
            try
            {
                if(!CurrentBuildProfile.Matches(fm) || (CurrentBuildProfile.Active!=NativeEngineLayout.Steam2721 &&
                    CurrentBuildProfile.Active!=NativeEngineLayout.Steam272))
                {State="此构建未核实补丁";return;}
                using(var p=Process.GetProcessById(fm.Pid))
                {
                    start=p.StartTime.ToUniversalTime();
                    folder=Path.Combine(Path.GetDirectoryName(p.MainModule.FileName),"BepInEx","plugins","FM27FootCaFree");
                    file=Path.Combine(folder,PositionFreeConfig.Name);
                    log=Path.Combine(folder,"FM27FootCaFree.log");
                    if(!File.Exists(file)){State="未发现位置减免配置";return;}
                    PositionFreeConfig.CheckPair(file);
                    Config=PositionFreeConfig.Decode(PositionFreeConfig.ReadSmall(file));
                    if(Config.Cap==0){State=Config.Description;return;}
                    string library=Path.Combine(folder,PositionFreeConfig.Native);
                    nativeStamp=File.GetLastWriteTimeUtc(library).Ticks;
                    loaderStamp=File.GetLastWriteTimeUtc(Path.Combine(folder,PositionFreeConfig.Loader)).Ticks;
                    bool engine=false;
                    foreach(ProcessModule m in p.Modules)
                    {
                        if(SamePath(m.FileName,fm.EngineFilePath) && (ulong)(long)m.BaseAddress==fm.Base)engine=true;
                        if(SamePath(m.FileName,library))native=(ulong)(long)m.BaseAddress;
                    }
                    if(!engine || native==0){State="未确认游戏已加载位置减免 DLL";return;}
                    if(!LogMatches()){State="未核实本次启动的补丁日志和配置";return;}
                }
            }
            catch(Exception e){State="未核实补丁："+e.Message;}
        }
        internal bool Recent(FmProcess fm){return process==fm && age.ElapsedMilliseconds<1000;}
        static readonly Regex timestamp=new Regex(@"^\[(\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z)\] ");
        static readonly Regex mode=new Regex(@"\bmode=(full|mild|custom \d+|off|observe),?\s+scope=(global|human_club)\b");
        internal static string ConfirmedMode(string tail,DateTime startUtc,ulong module)
        {
            bool installed=false;
            string confirmed=null;
            foreach(string line in tail.Split('\n'))
            {
                var t=timestamp.Match(line);DateTime when;
                if(!t.Success || !DateTime.TryParseExact(t.Groups[1].Value,"yyyy-MM-dd'T'HH:mm:ss'Z'",CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out when) || when.AddSeconds(1)<=startUtc)continue;
                if(line.Contains("native hook starting") || line.Contains("unsupported game_plugin.dll") || line.Contains("[ERROR]"))
                {installed=false;confirmed=null;continue;}
                bool install=line.Contains("Installed ") && line.Contains("Position-Free CA v1.3.0-posfree.1 hooks");
                if(install)
                {
                    installed=line.Contains("extra_positions=free") &&
                        line.IndexOf("game_plugin.dll @ 0x"+module.ToString("x")+":",StringComparison.OrdinalIgnoreCase)>=0;
                    confirmed=null;
                }
                if(!installed)continue;
                if(line.Contains("removed") || line.Contains("Ignored ") || line.Contains("starting in mode=off"))
                {confirmed=null;continue;}
                if(install || line.Contains("Hot-reloaded foot_ca_free.cfg:") || line.Contains("Active [") || line.Contains("Observe ["))
                {
                    var match=mode.Match(line);
                    confirmed=match.Success?match.Groups[1].Value+" "+match.Groups[2].Value:null;
                }
            }
            return confirmed;
        }
        bool LogMatches()
        {
            var info=new FileInfo(log);
            if(!info.Exists || info.Length<=0 || (info.Attributes&FileAttributes.ReparsePoint)!=0)return false;
            if(info.Length!=logLength || info.LastWriteTimeUtc.Ticks!=logStamp)
            {
                using(var stream=new FileStream(log,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                {
                    stream.Position=Math.Max(0,stream.Length-4194304);
                    var tail=new StreamReader(stream,Encoding.UTF8).ReadToEnd();
                    logConfig=ConfirmedMode(tail,start,process.Base);
                    logLength=info.Length;logStamp=info.LastWriteTimeUtc.Ticks;
                }
            }
            return logConfig==Config.Directive+" "+Config.Scope;
        }
        internal bool Verified()
        {
            if(!Active)return false;
            try
            {
                var head=process.Read(native,2);
                if(head==null || head.Length!=2 || head[0]!=77 || head[1]!=90 ||
                    File.GetLastWriteTimeUtc(Path.Combine(folder,PositionFreeConfig.Native)).Ticks!=nativeStamp ||
                    File.GetLastWriteTimeUtc(Path.Combine(folder,PositionFreeConfig.Loader)).Ticks!=loaderStamp)return false;
                var live=PositionFreeConfig.Decode(PositionFreeConfig.ReadSmall(file));
                return live.Directive==Config.Directive && live.Scope==Config.Scope && LogMatches();
            }
            catch(Exception){return false;}
        }
    }

    partial class MainForm
    {
        PositionFreeRuntime patchRuntime;
        string PatchSummary(PositionFreeRuntime patch)
        {
            if(!patch.Active)return (patch.State??"未加载")+"，使用原版计费。";
            string status=patch.Config.Description+"。";
            if(patch.Config.Scope=="human_club")
            {
                try
                {
                    ulong team=new PositionFreeScope(CurrentBuildProfile.Active,fm.Base,fm.Read).Managed();
                    if(team==0)return status+"尚未确认执教俱乐部，使用原版计费。";
                    status+="当前执教俱乐部 UID "+fm.ReadI32(team+12)+"。";
                }
                catch(Exception){return status+"执教归属待核对，分配前逐人复核。";}
            }
            return status+"分配前逐人复核。";
        }
        internal static string PatchPlayerLine(PatchBilling billing,byte[] block,int ca)
        {
            if(billing.Config==null || billing.Config.Cap==0 || block==null || block.Length<69 || ca<1 || ca>200)return "";
            try
            {
                var positions=block.Take(15).ToArray();
                var attributes=block.Skip(15).Take(54).ToArray();
                GrowthFocusState.ValidateAttributes(attributes);
                var model=new AllocationAbility(positions,billing.Cap);
                int normal=model.Standard.Estimate(attributes), effective=model.Estimate(attributes);
                return "\nCA "+ca+"    原版 RCA "+normal+(billing.Cap>0?"    补丁 RCA "+effective:"    未使用减免")+
                    (ca>=effective?"    可用 "+(ca-effective):"    超额 "+(effective-ca))+"（估算）";
            }
            catch(InvalidDataException){return "\n位置减免暂无法估算。";}
        }
        PositionFreeRuntime ReadPatch(bool refresh)
        {
            if(refresh || patchRuntime==null || !patchRuntime.Recent(fm))patchRuntime=new PositionFreeRuntime(fm);
            return patchRuntime;
        }
        PatchBilling BillingFor(Player player,bool refresh=false)
        {
            var attached=fm;var save=scannedSaveLoads;
            var runtime=ReadPatch(refresh);
            var cfg=runtime.Config;
            string reason=runtime.State;
            if(runtime.Active)
            {
                try
                {
                    if(!save.HasValue || SaveLoadCount(attached)!=save)reason="存档待核对";
                    else if(!runtime.Verified())reason="补丁状态已变化";
                    else
                    {
                        var scope=new PositionFreeScope(CurrentBuildProfile.Active,attached.Base,attached.Read);
                        if(scope.Eligible(player,cfg.Scope=="human_club"))
                            return new PatchBilling(cfg,"补丁 · "+cfg.Label+" · "+cfg.Range,
                                ()=>fm==attached && CurrentBuildProfile.Matches(attached) && SaveLoadCount(attached)==save &&
                                    runtime.Verified() && scope.Unchanged(attached.Read));
                        reason="球员不在适用范围或球队未核实";
                    }
                }
                catch(Exception){reason="球员或执教范围未核实";}
            }
            return new PatchBilling(cfg,"原版计费 · "+reason,null);
        }
    }
}
