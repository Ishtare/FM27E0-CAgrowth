// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Fm24Editor
{
    static class ScoutLineup
    {
        // Indices follow FmLayout.Positions. No tactical state is written back.
        internal static readonly string[] Names={"4-3-3 · 单后腰","4-2-3-1 · 双后腰","4-4-2 · 平行","3-5-2 · 翼卫","3-4-3 · 翼卫","4-1-2-1-2 · 菱形"};
        internal static readonly int[][] Slots={
            new[]{0,2,3,3,4,5,7,7,9,11,12},new[]{0,2,3,3,4,5,5,9,10,11,12},
            new[]{0,2,3,3,4,6,7,7,8,12,12},new[]{0,3,3,3,13,14,5,7,7,12,12},
            new[]{0,3,3,3,13,14,7,7,9,11,12},new[]{0,2,3,3,4,5,7,7,10,12,12}
        };

        static GrowthProfile Profile(int pos)
        {
            var block=Enumerable.Repeat((byte)1,15).ToArray();
            block[pos]=20;
            return GrowthProfile.Resolve(block,-1);
        }
        static readonly GrowthProfile[] Profiles=Enumerable.Range(0,15).Select(Profile).ToArray();

        // A local 100-point comparison scale, independent of CA / RCA.
        internal static int Score(byte[] block,int pos)
        {
            if(!FmLayout.ValidBlock(block) || block[pos]<12)return 0;
            var profile=Profiles[pos];
            Func<int,double> value=k=>{
                int raw=block[FmLayout.AttrStart+k];
                return FmLayout.LowerIsBetter(FmLayout.Attrs[k])?Math.Min(100,105-raw):raw;
            };
            return (int)Math.Round(profile.Core.Average(value)*0.6+profile.Supporting.Average(value)*0.2+block[pos]);
        }

        sealed class Pick
        {
            internal int Player,Slot;
            internal Pick Previous;
        }

        // Each iteration adds one distinct person. Descending masks prevent the same
        // player from filling two slots. Maximise occupied slots first, then score.
        internal static int[] Assign(int[,] scores)
        {
            int n=scores.GetLength(1);
            if(n<1 || n>11)throw new ArgumentOutOfRangeException("scores");
            var values=new int[1<<n];
            var picks=new Pick[values.Length];
            int best=0;
            for(int p=0;p<scores.GetLength(0);p++)
            {
                for(int mask=values.Length-2;mask>=0;mask--)
                {
                    if(mask!=0 && picks[mask]==null)continue;
                    for(int slot=0;slot<n;slot++)
                    {
                        int next=mask|(1<<slot);
                        if(next==mask || scores[p,slot]<=0)continue;
                        int points=values[mask]+2000+scores[p,slot];
                        if(points<=values[next])continue;
                        values[next]=points;
                        picks[next]=new Pick{Player=p,Slot=slot,Previous=picks[mask]};
                        if(points>values[best])best=next;
                    }
                }
            }
            var lineup=Enumerable.Repeat(-1,n).ToArray();
            for(var pick=picks[best];pick!=null;pick=pick.Previous)lineup[pick.Slot]=pick.Player;
            return lineup;
        }

        internal static int? Days(DateTime? today,DateTime? expiry)
        {
            return today.HasValue && expiry.HasValue?(int?)(expiry.Value.Date-today.Value.Date).Days:null;
        }
        internal static string Remaining(int? days)
        {
            if(!days.HasValue)return "待确认";
            if(days.Value<0)return "已过期，需刷新";
            return days.Value==0?"今天到期":days+" 天";
        }
    }
}
