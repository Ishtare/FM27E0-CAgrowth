// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.IO;
using System.Linq;

namespace Fm24Editor
{
    static class WeightedAttributeOptimizer
    {
        const int WholePoint=5, AttributeMax=100;

        struct Step
        {
            public readonly int Index, Increment;
            public readonly double RankingRca, Ratio, Gain;

            public Step(int index,int increment,double rankingRca,double ratio,double gain)
            {
                Index=index;Increment=increment;RankingRca=rankingRca;Ratio=ratio;Gain=gain;
            }
        }

        internal static AttributeOptimizationResult Create(GrowthStep frame,int targetCa,GrowthProfile profile,
            RoleAttributeTiers tiers,AttributeOptimizationMode mode,AllocationAbility model,AttributeOptimizationPreset preset,
            AttributeBudget budget,bool balancePhysical)
        {
            var eligible=Enumerable.Range(0,AttributeOptimizationPreset.AttributeCount)
                .Where(i=>tiers.ForcedProtectionOf(i)==null && preset.WeightAt(i).HasValue).ToArray();
            var baseline=(byte[])frame.Attributes.Clone();
            if(mode==AttributeOptimizationMode.Redistribute)
                foreach(int i in eligible)baseline[i]=(byte)(preset.Floor*WholePoint);

            double rankingRca;
            int required=model.EstimateForAllocation(baseline,out rankingRca);
            if(required>targetCa || !budget.FitsVanilla(baseline))
            {
                string reason="按全局下限与保留项起步需要 "+required+" 点 RCA。"+budget.Excess(baseline)+"保留原属性。";
                return new AttributeOptimizationResult(frame,targetCa,(byte[])frame.Attributes.Clone(),
                    profile,tiers,mode,model,reason,weightPreset:preset,limitVanilla:budget.LimitVanilla,balancePhysical:balancePhysical);
            }

            var values=(byte[])baseline.Clone();
            var positive=eligible.Where(i=>preset.WeightAt(i)>0).ToArray();
            // Each accepted step increases an attribute byte and can run only until all legal increments are spent.
            while(true)
            {
                var next=BestStep(values,positive,model,preset,targetCa,rankingRca,false,budget) ??
                    BestStep(values,positive,model,preset,targetCa,rankingRca,true,budget);
                if(!next.HasValue)break;
                var step=next.Value;
                values[step.Index]+=(byte)step.Increment;
                rankingRca=step.RankingRca;
            }
            return new AttributeOptimizationResult(frame,targetCa,values,profile,tiers,mode,model,null,baseline,preset,
                budget.LimitVanilla,balancePhysical);
        }

        static Step? BestStep(byte[] values,int[] positive,AllocationAbility model,AttributeOptimizationPreset preset,
            int targetCa,double currentRca,bool fractional,AttributeBudget budget)
        {
            Step? best=null;
            foreach(int i in positive)
            {
                byte before=values[i];
                int largest=fractional?Math.Min(WholePoint-1,AttributeMax-before):WholePoint;
                int smallest=fractional?1:WholePoint;
                if(largest<smallest || before+largest>AttributeMax)continue;
                double progress=Math.Max(0,(before/(double)WholePoint-preset.Floor)/(20-preset.Floor));
                double weight=(double)preset.WeightAt(i).Value;
                if(preset.Strategy==AttributeWeightStrategy.Smooth)weight/=1+2*progress;
                for(int increment=largest;increment>=smallest;increment--)
                {
                    values[i]=(byte)(before+increment);
                    double rankingRca;
                    int budgetRca=model.EstimateForAllocation(values,out rankingRca);
                    bool fits=budgetRca<=targetCa && budget.FitsVanilla(values);
                    values[i]=before;
                    if(!fits)continue;
                    double gain=weight*increment/WholePoint;
                    double cost=rankingRca-currentRca;
                    double ratio=cost>0?gain/cost:double.PositiveInfinity;
                    if(!best.HasValue || ratio>best.Value.Ratio || ratio==best.Value.Ratio && gain>best.Value.Gain)
                        best=new Step(i,increment,rankingRca,ratio,gain);
                }
            }
            return best;
        }

        internal static decimal Score(AttributeOptimizationResult result,byte[] values)
        {
            decimal total=0;
            for(int i=0;i<AttributeOptimizationPreset.AttributeCount;i++)
                if(result.Tiers.ForcedProtectionOf(i)==null)
                    total+=(result.WeightPreset.WeightAt(i)??0)*values[i]/WholePoint;
            return total;
        }

        internal static void Validate(AttributeOptimizationResult result,AllocationAbility model)
        {
            var preset=result.WeightPreset;
            if(!preset.IsWeighted)throw new InvalidDataException("需要有效的数值分配方案。");
            for(int i=0;i<AttributeOptimizationPreset.AttributeCount;i++)
            {
                decimal? weight=preset.WeightAt(i);
                bool eligible=result.Tiers.ForcedProtectionOf(i)==null && weight.HasValue &&
                    AttributeOptimizer.Editable(result.Profile,i) && model.Counts(i);
                int start=eligible && result.Mode==AttributeOptimizationMode.Redistribute?
                    preset.Floor*WholePoint:result.Before[i];
                // Attribute bytes are in 0.2-point steps. Numeric plans can use any such increment.
                if(result.BeforeFill[i]!=start || result.After[i]<start || result.Allocated[i]<start ||
                    (!eligible || weight<=0) && (result.After[i]!=start || result.Allocated[i]!=start))
                    throw new InvalidDataException("数值方案与步长、下限、原值或保护项冲突。");
            }
        }
    }
}
