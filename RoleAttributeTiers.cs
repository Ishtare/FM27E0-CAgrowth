// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Fm24Editor
{
    enum AttributeTier { Core, Supporting, Foundation, Other, Protected }

    sealed class RoleAttributeTiers
    {
        static readonly int[] Preserved = {26,40,43,45,50,51};
        static readonly int[] Foundation = {34,36,37,38,42,46};
        static readonly int[] Basics = {7,17,18,22,23,28,29,52,53};
        static readonly int[] Targets = {75,70,55,50};
        static readonly int[] Floors = {60,60,40,30};
        const int CoreMilestone=85,SupportingMilestone=75,CoreMaximum=100,SupportingMaximum=85;
        static readonly string[] Labels = {"蓝档 · 核心","绿档 · 重要","白档 · 基础","末档 · 其余","保留项"};
        readonly GrowthProfile profile;
        readonly AttributeTier[] tiers;
        readonly AttributeTier[] roleDefaults;
        readonly string[] forcedProtection;
        readonly int[][] members;
        public readonly AttributeOptimizationPreset Preset;

        public RoleAttributeTiers(GrowthProfile profile,PositionAbility model,ICollection<int> editableScope=null,
            AttributeOptimizationPreset preset=null)
        {
            this.profile=profile;
            Preset=preset;
            if(preset==null)
            {
                tiers = Enumerable.Range(0,54).Select(i => editableScope!=null && !editableScope.Contains(i)
                    ? AttributeTier.Protected : Classify(profile,model,i)).ToArray();
            }
            else
            {
                roleDefaults=new AttributeTier[AttributeOptimizationPreset.AttributeCount];
                forcedProtection=new string[roleDefaults.Length];
                tiers=new AttributeTier[roleDefaults.Length];
                for(int i=0;i<tiers.Length;i++)
                {
                    var roleTier=Classify(profile,model,i);
                    roleDefaults[i]=roleTier;
                    forcedProtection[i]=roleTier==AttributeTier.Protected?ProtectionReason(model,i):
                        editableScope!=null && !editableScope.Contains(i)?"未勾选，范围外保护":null;
                    tiers[i]=forcedProtection[i]!=null?AttributeTier.Protected:ApplyPriority(preset.At(i),roleTier);
                }
            }
            members = Enumerable.Range(0,Targets.Length).Select(tier =>
                Enumerable.Range(0,tiers.Length).Where(i => (int)tiers[i]==tier)
                    .OrderByDescending(profile.WithinTierPriority).ThenByDescending(profile.Priority)
                    .ThenBy(i => i).ToArray()).ToArray();
        }

        public AttributeTier TierOf(int index) { return tiers[index]; }
        public AttributeTier RoleDefaultOf(int index) { return roleDefaults==null?tiers[index]:roleDefaults[index]; }
        public string ForcedProtectionOf(int index)
        { return forcedProtection==null?(tiers[index]==AttributeTier.Protected?"属性保护":null):forcedProtection[index]; }
        public string ProtectionOf(int index)
        { return ForcedProtectionOf(index)??(tiers[index]==AttributeTier.Protected?"方案锁定原值":null); }
        public int[] Members(AttributeTier tier) { return members[(int)tier]; }
        public static int Target(AttributeTier tier) { return Targets[(int)tier]; }
        public static int Floor(AttributeTier tier) { return Floors[(int)tier]; }
        public static int Milestone(AttributeTier tier)
        {
            if(tier==AttributeTier.Core)return CoreMilestone;
            if(tier==AttributeTier.Supporting)return SupportingMilestone;
            return Target(tier);
        }
        public static string Label(AttributeTier tier) { return Labels[(int)tier]; }

        public void RaiseDevelopment(byte[] values,AttributeBudget budget,Action<int[]> beforeBaseTier=null)
        {
            for(var tier=AttributeTier.Core;tier<=AttributeTier.Foundation;tier++)
            {
                var current=Members(tier);
                if(beforeBaseTier!=null)beforeBaseTier(current);
                if(!budget.Raise(values,current,Target(tier)))return;
            }
            RaiseMilestones(values,budget);
        }

        public void RaiseSurplus(byte[] values,AttributeBudget budget)
        {
            if(!RaiseMilestones(values,budget))return;

            var blue=Members(AttributeTier.Core);
            // These bands are already sorted by descending within-tier priority.
            foreach(var band in blue.GroupBy(profile.WithinTierPriority))
                budget.Raise(values,band.ToArray(),CoreMaximum);
            if(blue.All(i=>values[i]==CoreMaximum))
                budget.Raise(values,Members(AttributeTier.Supporting),SupportingMaximum);
        }

        bool RaiseMilestones(byte[] values,AttributeBudget budget)
        {
            return budget.Raise(values,Members(AttributeTier.Core),CoreMilestone) &&
                budget.Raise(values,Members(AttributeTier.Supporting),SupportingMilestone);
        }

        public static bool Editable(GrowthProfile profile,int index)
        {
            return GrowthProfile.Developable(index) && !GrowthProfile.IsSetPiece(index) &&
                profile.Cost(index)>0 && !Preserved.Contains(index);
        }

        static AttributeTier Classify(GrowthProfile profile,PositionAbility model,int index)
        {
            if(!Editable(profile,index) || !model.Counts(index))return AttributeTier.Protected;
            if(profile.Core.Contains(index))return AttributeTier.Core;
            if(profile.Supporting.Contains(index))return AttributeTier.Supporting;
            return Foundation.Contains(index) || Basics.Contains(index) ? AttributeTier.Foundation : AttributeTier.Other;
        }

        static AttributeTier ApplyPriority(AttributePriority priority,AttributeTier roleTier)
        {
            switch(priority)
            {
                case AttributePriority.Core: return AttributeTier.Core;
                case AttributePriority.Supporting: return AttributeTier.Supporting;
                case AttributePriority.Standard: return AttributeTier.Foundation;
                case AttributePriority.Low: return AttributeTier.Other;
                case AttributePriority.KeepOriginal: return AttributeTier.Protected;
                default: return roleTier;
            }
        }

        static string ProtectionReason(PositionAbility model,int index)
        {
            if(GrowthProfile.IsSetPiece(index))return "定位球保护";
            if(index==24 || index==25)return "双脚保护";
            if(!model.Counts(index))return "实际位置不计费";
            if(!GrowthProfile.Developable(index) || Preserved.Contains(index))return "固定保护";
            return "当前角色不适用";
        }
    }

    sealed class AttributeBudget
    {
        readonly AllocationAbility model;
        readonly int limit;

        // Only the one-click optimizer opts in. Directed growth keeps its own cumulative budget.
        public readonly bool LimitVanilla;
        public AttributeBudget(AllocationAbility model,int limit,bool limitVanilla=false)
        { this.model=model;this.limit=limit;LimitVanilla=limitVanilla; }

        public bool FitsVanilla(byte[] attributes)
        { return !LimitVanilla || model.Cap==0 || model.Standard.Estimate(attributes)<=200; }
        public bool Fits(byte[] attributes) { return model.Estimate(attributes)<=limit && FitsVanilla(attributes); }
        public string Excess(byte[] attributes)
        {
            int excess=model.Estimate(attributes)-limit;
            string message=excess>0?"超出预算 "+excess+" 点。":"";
            if(!FitsVanilla(attributes))message+="原版 RCA "+model.Standard.Estimate(attributes)+"，超过 200 上限 "+
                (model.Standard.Estimate(attributes)-200)+" 点。";
            return message;
        }

        public bool Raise(byte[] values,int[] members,int target)
        { return Raise(values,members,i=>target); }

        public bool Raise(byte[] values,int[] members,Func<int,int> target)
        {
            int high=0;
            foreach(int index in members)high=Math.Max(high,target(index)-values[index]);
            if(high==0)return true;

            // Batch equal increments in the same tier. Measure the complete player at each trial.
            var trial=(byte[])values.Clone();
            Advance(values,trial,members,target,high);
            if(Fits(trial))
            {
                Array.Copy(trial,values,values.Length);
                return true;
            }

            int low=0;
            while(high-low>1)
            {
                int step=low+(high-low)/2;
                Advance(values,trial,members,target,step);
                if(Fits(trial))low=step;else high=step;
            }
            Advance(values,trial,members,target,low);
            Array.Copy(trial,values,values.Length);

            // Resolve the remaining 0.2-point steps in phase-priority order within this tier.
            bool raised;
            do
            {
                raised=false;
                foreach(int index in members)
                {
                    if(values[index]>=target(index))continue;
                    values[index]++;
                    if(Fits(values))raised=true;
                    else values[index]--;
                }
            }
            while(raised);
            return false;
        }

        static void Advance(byte[] before,byte[] after,int[] members,Func<int,int> target,int steps)
        {
            foreach(int index in members)
                after[index]=(byte)Math.Max(before[index],Math.Min(target(index),before[index]+steps));
        }

        public bool Lower(byte[] values,int[] members,Func<int,int> floor)
        {
            var before=(byte[])values.Clone();
            foreach(int index in members)values[index]=(byte)Math.Min(values[index],floor(index));
            if(!Fits(values))return false;
            Raise(values,members,i=>before[i]);
            return true;
        }
    }
}
