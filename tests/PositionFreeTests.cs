using System;
using System.Linq;
using System.IO;

namespace Fm24Editor
{
    static class PositionFreeTests
    {
        internal static void Run(Action<bool,string> check)
        {
            var sample=PositionFreeConfig.Parse("\uFEFF# test\r\nMODE Mild # inline\r\nscope HUMAN_CLUB");
            check(sample.Cap==10 && sample.Scope=="human_club","position-free mild scope");
            foreach(string mode in new[]{"off","observe","full","custom 1","custom 20"})
                check(PositionFreeConfig.Parse("mode "+mode).Directive==mode,"position-free round trip "+mode);
            foreach(string bad in new[]{"","scope global","mode off\nmode full","mode custom 21","mode custom -1","mode custom 0","mode full 10",
                "mode mild\nscope global\nscope global","mode full\nscope myclub","mode mild\npositions on"})
            {
                bool failed=false;
                try{PositionFreeConfig.Parse(bad);}catch(InvalidDataException){failed=true;}
                check(failed,"reject invalid config "+bad);
            }
            var values=Enumerable.Repeat((byte)70,54).ToArray();
            var positions=new byte[15];positions[12]=20;
            values[24]=100;values[25]=5;
            int slot;
            int st=new PositionAbility(positions).Estimate(values);
            check(new PositionFreePreview(positions).Estimate(values,1,out slot)==st && slot==12,"single natural position and weak foot at floor");
            values[25]=100;
            var forward=new PositionFreePreview(positions);
            int mild=forward.Estimate(values,10,out slot),full=forward.Estimate(values,1,out slot);
            check(full==st && mild>full && forward.Estimate(values,20,out slot)>mild,"full, mild and custom differ on two-footed striker");
            check(forward.PositionsOnly(values,out slot)==forward.Estimate(values,0,out slot),"position isolation has no cost impact on single position");
            positions[3]=20;positions[9]=18;positions[10]=16;
            var multi=new PositionFreePreview(positions);
            var vanilla=new PositionAbility(positions);
            check(vanilla.CombinationCost>0 && multi.Estimate(values,0,out slot)==vanilla.Estimate(values),"observe and off retain vanilla combination");
            check(multi.PositionsOnly(values,out slot)==169 && multi.Estimate(values,0,out slot)==183 &&
                multi.Estimate(values,10,out slot)==155 && multi.Estimate(values,1,out slot)==143,"multi-position estimated vanilla and relief reference values");
            var saved=(byte[])positions.Clone();
            foreach(int strong in new[]{100,90,55})
            foreach(int limit in new[]{1,9,10,20})
            {
                values[24]=(byte)strong;values[25]=55;
                var original=(byte[])values.Clone();
                int expected=0;
                foreach(int i in new[]{3,9,10,12})
                {
                    var one=new byte[15];one[i]=positions[i];
                    var col=new PositionAbility(one);
                    var trial=(byte[])values.Clone();trial[25]=(byte)Math.Min(55,limit*5);
                    int normal=col.Estimate(trial);
                    trial[24]=100;
                    expected=Math.Max(expected,Math.Min(normal,col.Estimate(trial)));
                }
                check(expected==multi.Estimate(values,limit,out slot),"per-position foot protection before max");
                check(values.SequenceEqual(original) && saved.SequenceEqual(positions),"preview never changes sources");
                values[24]=55;values[25]=(byte)strong;
                check(expected==multi.Estimate(values,limit,out slot),"mirror feet");
            }
        }
    }
}
