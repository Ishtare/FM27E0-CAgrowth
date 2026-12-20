// Modified build v1.1.26. GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Fm24Editor
{
    enum AttributeOptimizationMode { Preserve, Redistribute }
    sealed class AttributeOptimizationResult
    {
        public readonly byte[] Before, BeforeFill, Allocated, After, Positions;
        internal readonly bool LimitVanilla, BalancePhysical;
        internal readonly OptimizationHealth Health;
        public readonly GrowthProfile Profile;
        public readonly RoleAttributeTiers Tiers;
        public readonly AttributeOptimizationPreset WeightPreset;
        public readonly int SourceCa, RawPa, Cap, TargetCa, BeforeRca, BeforeFillRca, AfterRca, BeforeSlot, AfterSlot;
        public readonly AttributeOptimizationMode Mode;
        public readonly string Conflict;
        internal readonly PatchBilling Billing;
        internal readonly int VanillaBefore,VanillaAfter;
        public int Increased { get { return Enumerable.Range(0,54).Count(i => After[i]>Before[i]); } }
        public int Decreased { get { return Enumerable.Range(0,54).Count(i => After[i]<Before[i]); } }
        public int Remaining { get { return TargetCa - AfterRca; } }
        public IEnumerable<int> FilledAttributes { get { return Enumerable.Range(0,54).Where(i=>Allocated[i]>BeforeFill[i]); } }
        public bool CanApply { get { return Conflict==null && Remaining>=0 && (!LimitVanilla || VanillaAfter<=200) &&
            (TargetCa>SourceCa || Increased+Decreased>0); } }
        internal AttributeOptimizationResult(GrowthStep frame, int targetCa, byte[] after, GrowthProfile profile,RoleAttributeTiers tiers,
            AttributeOptimizationMode mode, AllocationAbility model, string conflict,byte[] beforeFill=null,
            AttributeOptimizationPreset weightPreset=null,bool limitVanilla=true,bool balancePhysical=true)
        {
            Before=(byte[])frame.Attributes.Clone(); Allocated=after; Positions=(byte[])frame.Positions.Clone();
            SourceCa=frame.Ca; RawPa=frame.RawPa; Cap=frame.Cap; TargetCa=targetCa;
            Profile=profile; Tiers=tiers; Mode=mode; Conflict=conflict;
            WeightPreset=weightPreset;
            LimitVanilla=limitVanilla; BalancePhysical=balancePhysical;
            Health=new OptimizationHealth(profile,Positions);
            After=Health.Coordinate(this,new AttributeBudget(model,targetCa,limitVanilla));
            BeforeFill=beforeFill??(byte[])after.Clone();
            BeforeRca=model.Estimate(Before, out BeforeSlot); AfterRca=model.Estimate(After, out AfterSlot);
            BeforeFillRca=model.Estimate(BeforeFill);
            Billing=frame.Billing;
            VanillaBefore=model.Standard.Estimate(Before);VanillaAfter=model.Standard.Estimate(After);
        }
    }
    static class AttributeOptimizer
    {
        public static bool Editable(GrowthProfile profile,int index)
        { return RoleAttributeTiers.Editable(profile,index); }
        public static int MaximumTargetCa(GrowthStep frame) { return MaximumTargetCa(frame.Ca,frame.RawPa,frame.Cap); }

        static int MaximumTargetCa(int current,int rawPa,int cap)
        { return rawPa>current && rawPa==cap && rawPa<=200 ? rawPa : current; }

        public static AttributeOptimizationResult Create(GrowthStep frame,GrowthOptions roles,
            AttributeOptimizationMode mode,int? requestedCa=null,AttributeOptimizationPreset preset=null,
            bool limitVanilla=true,bool balancePhysical=true)
        {
            if(mode!=AttributeOptimizationMode.Preserve && mode!=AttributeOptimizationMode.Redistribute)
                throw new ArgumentOutOfRangeException("mode");
            GrowthFocusState.ValidateAttributes(frame.Attributes);
            if(frame.Ca<1 || frame.Ca>200 || frame.Cap<1 || frame.Cap>200)
                throw new InvalidDataException("当前 CA 或 PA 超出有效范围。");
            int maximum=MaximumTargetCa(frame);
            int targetCa=Math.Max(frame.Ca,Math.Min(maximum,requestedCa??frame.Ca));
            var model=new AllocationAbility(frame.Positions,frame.Billing.Cap);
            var profile=roles.ResolveProfile(frame.Positions);
            bool weighted=preset!=null && preset.IsWeighted;
            var tierPreset=weighted?AttributeOptimizationPreset.Default:preset??AttributeOptimizationPreset.Default;
            var tiers=new RoleAttributeTiers(profile,model.Standard,roles.SupportScope,tierPreset);
            var original=frame.Attributes;
            int beforeRca=model.Estimate(original);
            var budget=new AttributeBudget(model,targetCa,limitVanilla);
            if(mode==AttributeOptimizationMode.Preserve && !budget.Fits(original))
            {
                string reason="原有属性需要 "+beforeRca+" 点。"+budget.Excess(original);
                reason+=beforeRca<=maximum && budget.FitsVanilla(original)?
                    "将目标 CA 调至 "+beforeRca+" 或更高可继续保留特点。":"可尝试恢复原属性，或选“重新分配”。";
                return new AttributeOptimizationResult(frame,targetCa,(byte[])original.Clone(),profile,tiers,mode,model,reason,
                    weightPreset:weighted?preset:null,limitVanilla:limitVanilla,balancePhysical:balancePhysical);
            }

            if(weighted)return WeightedAttributeOptimizer.Create(frame,targetCa,profile,tiers,mode,model,preset,budget,balancePhysical);
            var after=(byte[])original.Clone();
            if(mode==AttributeOptimizationMode.Redistribute)
            {
                if(!Redistribute(after,tiers,budget))
                {
                    int required=model.Estimate(after);
                    string reason="按各档下限降级后仍需 "+required+" 点 RCA。"+budget.Excess(after)+"保留原属性。";
                    return new AttributeOptimizationResult(frame,targetCa,(byte[])original.Clone(),profile,tiers,mode,model,reason,
                        limitVanilla:limitVanilla,balancePhysical:balancePhysical);
                }
            }
            else if(beforeRca<targetCa)tiers.RaiseDevelopment(after,budget);
            var beforeFill=(byte[])after.Clone();
            FillRemaining(after,tiers,profile,model,targetCa,budget);
            return new AttributeOptimizationResult(frame,targetCa,after,profile,tiers,mode,model,null,beforeFill,
                limitVanilla:limitVanilla,balancePhysical:balancePhysical);
        }

        internal static void FillRemaining(byte[] values,RoleAttributeTiers tiers,GrowthProfile profile,AllocationAbility model,int targetCa,
            AttributeBudget budget=null)
        {
            if(budget==null)budget=new AttributeBudget(model,targetCa,true);
            const int step=5; // One displayed attribute point.
            int billingSlot;
            int rca=model.Estimate(values,out billingSlot);
            if(rca>=targetCa)return;
            var equalWeights=Enumerable.Range(0,54).Where(i=>tiers.TierOf(i)!=AttributeTier.Protected)
                .GroupBy(i=>new {Tier=tiers.TierOf(i),Role=profile.Priority(i),Priority=profile.WithinTierPriority(i),
                    Position=model.WeightAt(i,billingSlot)})
                .OrderBy(g=>g.Key.Tier).ThenByDescending(g=>g.Key.Role).ThenByDescending(g=>g.Key.Priority)
                .ThenByDescending(g=>g.Key.Position).Select(g=>g.ToArray()).ToArray();

            // Even a step with no rounded RCA cost increases one byte, so this terminates at 20 or earlier.
            while(rca<targetCa)
            {
                int best=-1, nextRca=rca;
                foreach(var group in equalWeights)
                {
                    foreach(int i in group)
                    {
                        byte before=values[i];
                        if(before>100-step || best>=0 && before>=values[best])continue;
                        values[i]=(byte)(before+step);
                        int estimate=model.Estimate(values);
                        bool fits=estimate<=targetCa && budget.FitsVanilla(values);
                        values[i]=before;
                        if(!fits)continue;
                        best=i;nextRca=estimate;
                    }
                    if(best>=0)break;
                }
                if(best<0)break;
                values[best]+=step;
                rca=nextRca;
            }
        }

        static bool Redistribute(byte[] values,RoleAttributeTiers tiers,AttributeBudget budget)
        {
            for(var tier=AttributeTier.Core;tier<=AttributeTier.Other;tier++)
                foreach(int index in tiers.Members(tier))values[index]=(byte)RoleAttributeTiers.Target(tier);

            if(budget.Fits(values))
            {
                tiers.RaiseSurplus(values,budget);
                return true;
            }

            for(var tier=AttributeTier.Other;tier>=AttributeTier.Core;tier--)
            {
                int floor=RoleAttributeTiers.Floor(tier);
                if(budget.Lower(values,tiers.Members(tier),i=>floor))return true;
            }
            return false;
        }
        public static void Validate(AttributeOptimizationResult result)
        {
            GrowthFocusState.ValidateAttributes(result.Before); GrowthFocusState.ValidateAttributes(result.BeforeFill);
            GrowthFocusState.ValidateAttributes(result.After);
            result.Billing.RequireValid();
            var model=new AllocationAbility(result.Positions,result.Billing.Cap);
            var budget=new AttributeBudget(model,result.TargetCa,result.LimitVanilla);
            GrowthFocusState.ValidateAttributes(result.Allocated);
            if(result.Conflict!=null || result.SourceCa<1 || result.SourceCa>200 || result.Cap<1 || result.Cap>200 ||
               (result.Mode!=AttributeOptimizationMode.Preserve && result.Mode!=AttributeOptimizationMode.Redistribute) ||
               model.Estimate(result.Before)!=result.BeforeRca || model.Estimate(result.After)!=result.AfterRca ||
               model.Estimate(result.BeforeFill)!=result.BeforeFillRca || result.BeforeFillRca>result.TargetCa ||
               result.TargetCa<result.SourceCa || result.TargetCa>MaximumTargetCa(result.SourceCa,result.RawPa,result.Cap) ||
               !budget.FitsVanilla(result.BeforeFill) || !budget.Fits(result.Allocated) || !budget.Fits(result.After) ||
               model.Standard.Estimate(result.After)!=result.VanillaAfter ||
               !result.Health.Coordinate(result,budget).SequenceEqual(result.After))
                throw new InvalidDataException("属性方案的估算值超出所选预算或预览已变化。");
            if(result.WeightPreset!=null)
            {
                WeightedAttributeOptimizer.Validate(result,model);
                return;
            }
            for(int i=0;i<54;i++)
            {
                var tier=result.Tiers.TierOf(i);
                int fill=result.Allocated[i]-result.BeforeFill[i];
                bool locked=tier==AttributeTier.Protected || !Editable(result.Profile,i) || !model.Counts(i);
                if(fill<0 || fill%5!=0 ||
                    locked && (result.Before[i]!=result.BeforeFill[i] || result.Before[i]!=result.After[i] || fill!=0) ||
                    result.Mode==AttributeOptimizationMode.Preserve && result.After[i]<result.Before[i] ||
                    result.Mode==AttributeOptimizationMode.Redistribute && tier!=AttributeTier.Protected &&
                        result.After[i]<RoleAttributeTiers.Floor(tier))
                    throw new InvalidDataException("属性方案与保护项或所选模式冲突。");
            }
        }
    }
    partial class MainForm
    {
        bool SaveAttributeOptimization(Player player,GrowthStep frame,AttributeOptimizationResult result)
        {
            AttributeOptimizer.Validate(result);
            if(!result.CanApply) return false;
            string allocation=result.WeightPreset==null
                ?"余量补足 "+result.FilledAttributes.Count()+" 项。"
                :"加权总分 "+WeightedAttributeOptimizer.Score(result,result.Before).ToString("0.##")+" → "+
                    WeightedAttributeOptimizer.Score(result,result.After).ToString("0.##")+"。";
            return ApplyReviewedAttributes(player,frame,"一键属性优化",
                "CA "+frame.Ca+" → "+result.TargetCa+"，整套属性估算 RCA "+result.BeforeRca+" → "+result.AfterRca+
                "，未分配余量 "+result.Remaining+" 点。\n提高 "+result.Increased+" 项，降低 "+result.Decreased+
                " 项。"+allocation+"\n"+result.Billing.Status+(result.Billing.Cap==0?"":"\n原版 RCA "+result.VanillaAfter+"。停用补丁或离队后游戏可能重新平衡属性。")+
                "\n"+result.Health.Summary(result),()=>frame.PlanOptimization(result),result.Billing);
        }

        bool ApplyReviewedAttributes(Player player,GrowthStep frame,string title,string details,Action prepare,PatchBilling billing=null)
        {
            var attached=fm;
            Func<bool> guard=()=>attached!=null && fm==attached && Safety.On("core") && Safety.On("ability") &&
                Safety.On("date") && (billing==null || billing.Valid()) && frame.Matches(attached.Read,attached.ReadGameDate);
            if(!guard()) throw new InvalidOperationException("预览已失效，请重新读取球员资料。");
            if(MessageBox.Show(this,player.DisplayName+"\n"+details+"\n\n确认应用预览中的修改？",title,
                MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return false;
            if(!guard()) throw new InvalidOperationException("确认期间球员资料已变化，请重新读取。");
            prepare();
            if(frame.Edits.Count==0) return false;
            string error;
            if(!EligibilityTransaction.Apply(attached.Read,attached.Write,frame.Edits,guard,out error,
                ()=>fm==attached && Safety.On("core") && frame.IdentityMatches(attached.Read)))
                throw new InvalidOperationException((error??"写入失败").Replace("注册资格",title).Replace("注册",title));
            RecordGrowthChanges(frame.Edits,()=>fm==attached && Safety.On("core") && Safety.On("ability") && frame.IdentityMatches(attached.Read));
            lblStatus.Text=title+"已应用并读回，可在变更记录中整组撤销。";
            return true;
        }
    }
}
