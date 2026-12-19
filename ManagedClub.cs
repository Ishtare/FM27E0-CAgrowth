// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Fm24Editor
{
    // This is a game lookup only. It needs no installed plugin or saved club preference.
    static class ManagedClub
    {
        internal static Club Resolve(NativeEngineLayout layout,ulong module,Func<ulong,int,byte[]> read,
            ulong? scannedSave,IList<Club> clubs,out string note)
        {
            if(layout!=NativeEngineLayout.Steam2721 && layout!=NativeEngineLayout.Steam272)
            {note="当前构建暂不支持自动定位执教球队，请手动搜索。";return null;}
            note="存档已变化或正在载入，请重新挂接后定位本队。";
            if(!scannedSave.HasValue || layout.ReadSaveLoads(read,module)!=scannedSave)return null;
            try
            {
                var scope=new PositionFreeScope(layout,module,read);
                ulong address=scope.Managed();
                if(address==0)
                {note="未确认当前主帅执教的俱乐部，可手动搜索。";return null;}
                int uid=scope.ClubUid(address);
                var found=clubs.Where(c=>c.Addr==address && c.Uid==uid).Take(2).ToArray();
                if(uid<=0 || found.Length!=1)
                {note="当前名单中未能核对执教俱乐部，请检查名单筛选或重新挂接。";return null;}
                if(!scope.Unchanged(read) || layout.ReadSaveLoads(read,module)!=scannedSave)return null;
                note="执教球队　"+found[0].Name+" [UID "+uid+"]";
                return found[0];
            }
            catch(Exception)
            {note="暂时无法读取执教关系，可手动搜索或稍后点击「本队」。";return null;}
        }
    }

    partial class MainForm
    {
        Club ReadManagedClub(out string note)
        {
            if(!Safety.On("core") || fm==null)
            {note="请先载入存档并完成球员名单检查。";return null;}
            return ManagedClub.Resolve(CurrentBuildProfile.Matches(fm)?CurrentBuildProfile.Active:null,
                fm.Base,fm.Read,scannedSaveLoads,clubs,out note);
        }

        internal void BindScannedClubDirectories(Club home)
        {
            if(home==null){FilterClubs();FilterSquadClubs();FilterGrowClubs();return;}
            clubDirectory.Locate(home);
            squadDirectory.Locate(home);
            growDirectory.Locate(home);
            UpdateGrowthColumns();
        }

        void LocateManagedClub(DirectoryBar directory)
        {
            if(!btnScan.Enabled || rosterRefreshing || autoScanning)
            {ShowOperationFeedback(FeedbackKind.Information,"正在读取名单，请完成后再定位本队。");return;}
            string note;
            var home=ReadManagedClub(out note);
            if(home!=null)
            {
                directory.Locate(home);
                if(directory==growDirectory && growthMultiClub.Checked)note+="　已定位，原有勾选不变。";
            }
            ShowOperationFeedback(FeedbackKind.Information,note);
        }
    }
}
