// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Fm24Editor
{
    // Editor heuristics only, in fifths of an attribute point. Never used to price RCA or simulate matches.
    sealed class OptimizationHealth
    {
        internal const int Work=29, Burst=34, Strength=36, Stamina=37, Recovery=50;
        static readonly int[] Drivers={Work,Burst};
        static readonly int[] Support={Stamina,Strength};
        static readonly int[] RunningSlots={2,4,6,7,8,9,11,13,14};
        readonly bool keeper,runner;
        readonly int gap;

        internal OptimizationHealth(GrowthProfile role,byte[] positions)
        {
            keeper=role.Group=="门将" || positions[0]==20;
            runner=!keeper && (RunningSlots.Any(i=>positions[i]>=18) ||
                role.Core.Contains(Work) || role.Core.Contains(Stamina) ||
                new[]{"边锋","边前卫","边后卫","翼卫","中场"}.Contains(role.Group));
            gap=runner?10:15;
        }

        static bool MayAdjust(AttributeOptimizationResult plan,int i)
        {
            return plan.Tiers.TierOf(i)!=AttributeTier.Protected &&
                (plan.WeightPreset==null || plan.WeightPreset.WeightAt(i)>0);
        }
        static int Minimum(AttributeOptimizationResult plan,int i)
        {
            if(plan.Mode==AttributeOptimizationMode.Preserve)return plan.Before[i];
            return plan.WeightPreset!=null?plan.WeightPreset.Floor*5:RoleAttributeTiers.Floor(plan.Tiers.TierOf(i));
        }

        // Only moderate high-intensity values. Low natural fitness is never edited.
        int WorkLimit(byte[] a){return Math.Max(75,Math.Min(a[Recovery]+gap+5,a[Stamina]+gap));}
        int BurstLimit(byte[] a){return Math.Max(85,Math.Min(a[Stamina]+gap+5,a[Strength]+40));}
        bool HighLoad(byte[] a){return !keeper && (a[Work]>75 || a[Burst]>85);}

        internal byte[] Coordinate(AttributeOptimizationResult plan,AttributeBudget budget)
        {
            var a=(byte[])plan.Allocated.Clone();
            if(!plan.BalancePhysical || plan.Conflict!=null || !HighLoad(a) ||
                (a[Work]<=WorkLimit(a) && a[Burst]<=BurstLimit(a)))return a;
            // Reserve a portion of the proposed peaks, fund support, then restore affordable peaks.
            // Never borrow from locked fields or from existing attributes in preserve mode.
            foreach(int i in Drivers)
            {
                if(!MayAdjust(plan,i))continue;
                int limit=i==Work?WorkLimit(a):BurstLimit(a);
                if(a[i]>limit)a[i]=(byte)Math.Max(Minimum(plan,i),i==Work?75:85);
            }
            int workTarget=Math.Max(a[Work],Math.Min(plan.Allocated[Work],Math.Max(75,a[Recovery]+gap+5)));
            int burstTarget=plan.Allocated[Burst];
            int staminaTarget=Math.Max(workTarget>75?workTarget-gap:0,burstTarget>85?burstTarget-gap-5:0);
            int strengthTarget=burstTarget>85?burstTarget-40:0;
            var desired=(byte[])a.Clone();
            foreach(int i in Support)
                if(MayAdjust(plan,i))desired[i]=(byte)Math.Max(a[i],i==Stamina?staminaTarget:strengthTarget);
            if(plan.Mode==AttributeOptimizationMode.Preserve && !budget.Fits(desired))
            {
                // An already high driver cannot be rolled back. Reassign only preview gains,
                // starting with the lowest priority. Restore any unused part of the last gain.
                var gains=Enumerable.Range(0,a.Length).Where(i=>desired[i]>plan.Before[i] &&
                    !Drivers.Contains(i) && !Support.Contains(i) && MayAdjust(plan,i));
                var order=plan.WeightPreset==null
                    ?gains.OrderByDescending(plan.Tiers.TierOf).ThenBy(plan.Profile.Priority)
                    :gains.OrderBy(i=>plan.WeightPreset.WeightAt(i));
                foreach(int i in order)
                {
                    desired[i]=plan.Before[i];
                    if(!budget.Fits(desired))continue;
                    budget.Raise(desired,new[]{i},a[i]);
                    break;
                }
                for(int i=0;i<a.Length;i++)if(desired[i]<a[i])a[i]=desired[i];
            }
            foreach(int i in Support)budget.Raise(a,new[]{i},desired[i]);
            foreach(int i in Drivers)
                if(MayAdjust(plan,i))budget.Raise(a,new[]{i},Math.Min(plan.Allocated[i],i==Work?WorkLimit(a):BurstLimit(a)));
            return a;
        }

        internal IEnumerable<string> Risks(byte[] a,int vanilla)
        {
            if(vanilla>200)yield return "原版 RCA 超出 200 共 "+(vanilla-200)+" 点";
            if(keeper)yield break;
            if(a[Work]>75 && a[Work]>a[Stamina]+gap)yield return "工作投入与耐力失衡";
            if(a[Burst]>85 && a[Burst]>a[Stamina]+gap+5)yield return "爆发力偏高，耐力不足";
            if(a[Burst]>85 && a[Burst]>a[Strength]+40)yield return "爆发力与强壮差距较大";
            if(a[Recovery]<60 || HighLoad(a) && (a[Recovery]<(runner?75:65) || a[Work]>a[Recovery]+gap+5))
                yield return "自然体能偏低，注意赛间恢复";
        }
        internal string Summary(AttributeOptimizationResult plan)
        {
            var risks=Risks(plan.After,plan.VanillaAfter).ToArray();
            string status=plan.Conflict!=null?"保留原值":risks.Length==0?"未发现预设风险":string.Join("、",risks);
            return "方案检查 · "+status+(plan.Billing.Cap>0 && !plan.LimitVanilla?"（已关闭原版上限）":"");
        }
        internal static string Value(int raw){return (raw/5.0).ToString("0.0");}
        internal string Report(AttributeOptimizationResult plan)
        {
            var lines=new List<string>{
                "原版 RCA  "+plan.VanillaBefore+" → "+plan.VanillaAfter+
                    (plan.LimitVanilla?"    上限 200":"    额外上限已关闭"),
                (plan.Billing.Cap>0?"补丁":"实际采用的")+"估算 RCA  "+plan.BeforeRca+" → "+plan.AfterRca+"    目标 CA "+plan.TargetCa,
                "当前属性检查"
            };
            var before=Risks(plan.Before,plan.VanillaBefore).ToArray();
            lines.Add(before.Length==0?"未发现预设风险":string.Join("、",before));
            lines.Add(Summary(plan));
            if(plan.Conflict!=null)lines.Add(plan.Conflict);
            if(plan.Conflict==null && plan.Remaining>0)
                lines.Add("剩余 "+plan.Remaining+" 点计费额度。受上限、保护或步长限制时允许留余。");
            lines.Add("");
            lines.Add("身体协调"+(plan.BalancePhysical?"已开启":"已关闭")+" · "+
                (keeper?"门将不套用跑动规则":runner?"高跑动位置或角色":"一般跑动位置或角色"));
            lines.Add("属性    当前 → 初步分配 → 最终方案");
            foreach(int i in new[]{Work,Burst,Stamina,Strength,Recovery})
            {
                string reason=plan.Tiers.ProtectionOf(i);
                if(reason==null && plan.WeightPreset!=null && !MayAdjust(plan,i))
                    reason=plan.WeightPreset.WeightAt(i).HasValue?"非正权重":"留空保护";
                lines.Add(Zh.Attr(FmLayout.Attrs[i])+"    "+Value(plan.Before[i])+" → "+Value(plan.Allocated[i])+
                    " → "+Value(plan.After[i])+(reason==null?"":"  ·  "+reason));
            }
            int reassigned=Enumerable.Range(0,plan.After.Length).Count(i=>i!=Work && i!=Burst && plan.After[i]<plan.Allocated[i]);
            if(reassigned>0)lines.Add("已从 "+reassigned+" 项拟新增的属性中调出额度补强身体，保留各项原值下限。");
            if(!keeper)lines.Add("工作投入高于 15、爆发力高于 17 时，参考耐力、自然体能和强壮协调峰值。自然体能始终保留原值。");
            lines.Add("这是属性搭配提示，无法预测比赛消耗或恢复速度。重新平衡会按当前角色和方案重新分配全部可调项，请核对升降后再应用。");
            return string.Join(Environment.NewLine,lines);
        }
    }
}
