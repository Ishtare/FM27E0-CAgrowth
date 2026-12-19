// GPL-3.0-or-later with ADDITIONAL-TERMS.txt. Read-only support for the posfree.1 distribution.
using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Fm24Editor
{
    sealed class PositionFreeConfig
    {
        internal const string Name="foot_ca_free.cfg";
        internal const string Native="fm27_foot_ca_hook.dll", Loader="FM27FootCaFree.dll";
        internal const string NativeHash="8B1839AEF75A6D6D797A6B5CC473624A7BBF0EBB55BDEBD328F0F2A5130156D9";
        internal const string LoaderHash="522921BB357C41D0EF2EBB51E4C35E40DC428E0335AF4CAFD011765B99368901";
        internal readonly string Mode, Scope;
        internal readonly int Cap;
        internal string Directive {get{return Mode=="custom"?"custom "+Cap:Mode;}}
        internal string Label {get{return Mode=="off"?"停用":Mode=="observe"?"观察":Mode=="full"?"完全":Mode=="mild"?"温和":"自定义 "+Cap;}}
        internal string Range {get{return Scope=="global"?"全球":"仅执教俱乐部";}}
        internal string Description {get{return Label+" · "+Range+" · "+(Cap==0?"原版计费":"免位置组合成本，逆足计费上限 "+Cap+"/20");}}
        PositionFreeConfig(string mode,string scope,int cap){ Mode=mode; Scope=scope; Cap=cap; }

        internal static PositionFreeConfig Parse(string text)
        {
            string mode=null,scope=null; int cap=0,line=0;
            foreach(string raw in text.TrimStart('\uFEFF').Split('\n'))
            {
                line++;
                string code=raw.Split('#')[0].Trim().ToLowerInvariant();
                if(code.Length==0)continue;
                string[] tokens=code.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
                if(tokens[0]=="scope" && scope==null && tokens.Length==2 && (tokens[1]=="global" || tokens[1]=="human_club"))
                { scope=tokens[1]; continue; }
                if(tokens[0]=="mode" && mode==null && tokens.Length>=2)
                {
                    mode=tokens[1];
                    if(mode=="custom" && tokens.Length==3 && int.TryParse(tokens[2],NumberStyles.None,CultureInfo.InvariantCulture,out cap) && cap>=1 && cap<=20)continue;
                    if(tokens.Length==2 && (mode=="off" || mode=="observe" || mode=="mild" || mode=="full"))
                    { cap=mode=="full"?1:mode=="mild"?10:0; continue; }
                }
                throw new InvalidDataException("配置第 "+line+" 行重复或无法识别，请检查 mode 和 scope。");
            }
            if(mode==null)throw new InvalidDataException("配置没有明确的 mode，请先核对原文件。");
            return new PositionFreeConfig(mode,scope??"global",cap);
        }

        internal static byte[] ReadSmall(string path)
        {
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("不读取链接文件。");
            using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                if(stream.Length>65536)throw new InvalidDataException("配置超过 64 KB，请核对文件。");
                return new BinaryReader(stream).ReadBytes((int)stream.Length);
            }
        }
        internal static PositionFreeConfig Decode(byte[] bytes)
        { return Parse(new UTF8Encoding(false,true).GetString(bytes)); }

        internal static void CheckPair(string path)
        {
            if(!Name.Equals(Path.GetFileName(path),StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("请选择插件目录内的 "+Name+"。");
            string folder=Path.GetDirectoryName(Path.GetFullPath(path));
            foreach(string file in new[]{Native,Loader})
            {
                string dll=Path.Combine(folder,file);
                if(!File.Exists(dll) || (File.GetAttributes(dll)&FileAttributes.ReparsePoint)!=0 || new FileInfo(dll).Length>1048576)
                    throw new InvalidDataException("请检查同目录的 "+file+"。");
                using(var sha=SHA256.Create())
                using(var stream=File.OpenRead(dll))
                    if(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","")!=(file==Native?NativeHash:LoaderHash))
                        throw new InvalidDataException(file+" 与已核对的 v1.3.0-posfree.1 不一致。请勿混用纯逆足版。");
            }
        }
    }
}
