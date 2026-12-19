// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.IO;

namespace Fm24Editor
{
    // The model is fixed for an entire preview. The live authorization is checked separately.
    sealed class PatchBilling
    {
        internal static readonly PatchBilling Vanilla=new PatchBilling(null,"原版计费",null);
        internal readonly PositionFreeConfig Config;
        internal readonly string Status;
        readonly Func<bool> guard;
        internal int Cap {get{return guard==null?0:Config.Cap;}}
        internal PatchBilling(PositionFreeConfig config,string status,Func<bool> verify)
        {Config=config;Status=status;guard=verify;}
        internal bool Valid(){return guard==null || guard();}
        internal void RequireValid()
        {
            if(!Valid())throw new InvalidOperationException("补丁配置、执教球队或存档已变化，请重新读取。");
        }
    }

    // Keep the vanilla model unchanged, including position weights and protected attributes.
    sealed class AllocationAbility
    {
        internal readonly PositionAbility Standard;
        readonly PositionFreePreview relief;
        internal readonly int Cap;
        internal AllocationAbility(byte[] positions,int cap)
        {
            if(cap<0 || cap>20)throw new ArgumentOutOfRangeException("cap");
            Standard=new PositionAbility(positions);Cap=cap;
            if(Cap!=0)relief=new PositionFreePreview(positions);
        }
        AllocationAbility(PositionAbility standard){Standard=standard;}
        public static implicit operator AllocationAbility(PositionAbility standard){return new AllocationAbility(standard);}
        internal bool Counts(int index){return Standard.Counts(index);}
        internal int WeightAt(int index,int slot){return Standard.WeightAt(index,slot);}
        internal int Estimate(byte[] values){int slot;return Estimate(values,out slot);}
        internal int Estimate(byte[] values,out int slot)
        {
            return relief==null?Standard.Estimate(values,out slot):relief.Estimate(values,Cap,out slot);
        }
        internal int EstimateForAllocation(byte[] values,out double rank)
        {
            return relief==null?Standard.EstimateForAllocation(values,out rank):relief.EstimateForAllocation(values,Cap,out rank);
        }
    }
}
