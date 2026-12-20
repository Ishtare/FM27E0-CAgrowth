// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace Fm24Editor
{
    static class OptimizationHealthTests
    {
        static readonly PatchBilling Full=new PatchBilling(PositionFreeConfig.Parse("mode full\nscope human_club"),"补丁 · 完全",()=>true);
        static GrowthStep Sample(int ca=195)
        {
            var pos=Enumerable.Repeat((byte)1,15).ToArray();
            pos[8]=pos[11]=20;
            var a=Enumerable.Repeat((byte)70,54).ToArray();
            a[24]=a[25]=100;
            a[29]=a[34]=100;a[37]=75;a[36]=55;a[50]=70;
            return new GrowthStep{Ca=ca,Cap=200,RawPa=200,Attributes=a,Positions=pos,Billing=Full};
        }
        static T Find<T>(Control parent,string name) where T:Control
        {return (T)parent.Controls.Find(name,true).Single();}
        public static void Run(Action<bool,string> check)
        {
            var options=new GrowthOptions{Profile=7,DefendingProfile=-2};
            var redistribute=AttributeOptimizationMode.Redistribute;
            var preserve=AttributeOptimizationMode.Preserve;
            var frame=Sample();
            var weights=AttributeOptimizationPreset.WeightedDefault;
            for(int i=0;i<54;i++)weights=weights.WithWeight(i,1+(i%4));
            var unsafePlan=AttributeOptimizer.Create(frame,options,redistribute,null,null,false,false);
            check(unsafePlan.VanillaAfter>200 && unsafePlan.AfterRca<=195 &&
                unsafePlan.Health.Summary(unsafePlan).Contains("已关闭"),"opt-out shows an explicit vanilla overage warning");
            frame.Attributes=unsafePlan.After.ToArray();
            foreach(var preset in new[]{null,weights,weights.WithWeightSettings(6,AttributeWeightStrategy.Smooth)})
            {
                var blocked=AttributeOptimizer.Create(frame,options,preserve,null,preset);
                check(blocked.BeforeRca<=195 && blocked.VanillaBefore>200 && !blocked.CanApply &&
                    blocked.Conflict.Contains("原版 RCA") && blocked.After.SequenceEqual(frame.Attributes),
                    "preserve refuses vanilla overage even with patch headroom");
                var repaired=AttributeOptimizer.Create(frame,options,redistribute,null,preset);
                var vanilla=new PositionAbility(frame.Positions);
                check(repaired.CanApply && repaired.AfterRca<=195 && repaired.VanillaAfter<=200 &&
                    vanilla.Estimate(repaired.BeforeFill)<=200 && vanilla.Estimate(repaired.Allocated)<=200 &&
                    repaired.Remaining>0,"tiered, extreme and smooth plans respect both budgets, including intermediate steps");
                AttributeOptimizer.Validate(repaired);
                var tampered=repaired.After;tampered[34]--;
                bool rejected=false;
                try{AttributeOptimizer.Validate(repaired);}catch(InvalidDataException){rejected=true;}
                check(rejected,"a changed physical result cannot be submitted");
            }
            var locked=AttributeOptimizationPreset.WeightedDefault.WithWeight(2,1);
            var lockedFrame=Sample();
            lockedFrame.Attributes=Enumerable.Repeat((byte)95,54).ToArray();
            var impossible=AttributeOptimizer.Create(lockedFrame,options,redistribute,null,locked);
            check(!impossible.CanApply && impossible.Conflict.Contains("原版 RCA") &&
                impossible.After.SequenceEqual(lockedFrame.Attributes),"locked weighted minimum cannot bypass the original limit");
            var scope=new GrowthOptions{Mode=GrowthMode.SelectedAttributes,Attributes=new[]{2},LimitUnselected=true};
            var restricted=AttributeOptimizer.Create(lockedFrame,scope,redistribute);
            check(!restricted.CanApply && restricted.After.SequenceEqual(lockedFrame.Attributes) &&
                restricted.Conflict.Contains("原版 RCA"),"hard tier floors and selection locks survive overflow");

            var fixture=new GrowthFocusTests.Fixture(position:11,pa:200);
            fixture.Put(fixture.Player.Block,frame.Positions.Concat(frame.Attributes).ToArray());
            fixture.Put(fixture.Player.Tail-FmLayout.AbilityBeforePerson,BitConverter.GetBytes((short)195));
            var capture=fixture.Capture();capture.Billing=Full;
            using(var dlg=new AttributeOptimizationDialog(fixture.Player,capture,options))
            {
                var cap=Find<CheckBox>(dlg,"OptimizationVanillaLimit");
                var physical=Find<CheckBox>(dlg,"OptimizationBalance");
                var summary=Find<Label>(dlg,"OptimizationSummary");
                check(cap.Checked && cap.Enabled && physical.Checked && !dlg.Plan.CanApply &&
                    !summary.Text.Contains("超额 -"),"dual guards default on without a negative shortfall");
                physical.Checked=false;cap.Checked=false;
                check(dlg.Plan.Conflict==null && !dlg.Plan.LimitVanilla && !dlg.Plan.BalancePhysical,"toggles recompute immediately");
                var tabs=Find<TabControl>(dlg,"OptimizationResultTabs");
                tabs.SelectedIndex=3;
                typeof(Button).GetMethod("OnClick",BindingFlags.NonPublic|BindingFlags.Instance)
                    .Invoke(Find<Button>(dlg,"OptimizationRebalance"),new object[]{EventArgs.Empty});
                check(dlg.Plan.CanApply && dlg.Plan.VanillaAfter<=200 && dlg.Plan.AfterRca<=195 &&
                    dlg.SelectedMode==redistribute && cap.Checked && physical.Checked && tabs.SelectedIndex==0 &&
                    fixture.Writes==0 && capture.Edits.Count==0,"rebalance only prepares and displays a guarded preview");
                var digest=fixture.Digest();string error;
                capture.PlanOptimization(dlg.Plan);
                check(fixture.Apply(capture,out error) && GrowthUndo.Apply(fixture.Read,fixture.Write,fixture.Log(capture),out error) &&
                    fixture.Digest()==digest,"rebalanced attributes round trip through grouped undo");
            }

            var fit=Sample(200);
            fit.Attributes[24]=100;fit.Attributes[25]=5;
            var peak=AttributeOptimizationPreset.WeightedDefault.WithWeight(29,10).WithWeight(34,10)
                .WithWeight(37,0.01m).WithWeight(36,0.01m);
            var controlled=AttributeOptimizer.Create(fit,options,redistribute,null,peak);
            var raw=AttributeOptimizer.Create(fit,options,redistribute,null,peak,true,false);
            check(raw.After.SequenceEqual(controlled.Allocated) && raw.After[29]==100 &&
                controlled.After[29]<=85 && controlled.After[50]==70,"natural fitness limits excessive effort without being modified");
            var warnings=string.Join(" ",controlled.Health.Risks(fit.Attributes,209));
            check(warnings.Contains("工作投入") && warnings.Contains("耐力") && warnings.Contains("强壮") &&
                warnings.Contains("恢复") && warnings.Contains("200"),"diagnosis covers both load and recovery");
            var fixedSupport=peak.WithWeight(37,null).WithWeight(36,0);
            var guarded=AttributeOptimizer.Create(fit,options,redistribute,null,fixedSupport);
            check(guarded.After[37]==fit.Attributes[37] && guarded.After[36]==30 && guarded.After[34]<=85 &&
                guarded.After[29]<=85,"blank and explicit zero support fields remain excluded even with peak demand");
            var keep=AttributeOptimizer.Create(fit,options,preserve,null,peak);
            check(keep.Decreased==0 && keep.After[29]==100 && keep.After[34]==100 && keep.After[37]>=75 &&
                keep.After[50]==fit.Attributes[50],"preserve cannot take back peaks already in the save");
            var tierOverrides=AttributeOptimizationPreset.Default.WithPriority(37,AttributePriority.KeepOriginal)
                .WithPriority(34,AttributePriority.Core).WithPriority(29,AttributePriority.Core);
            var tier=AttributeOptimizer.Create(fit,options,redistribute,null,tierOverrides);
            check(tier.After[37]==75 && tier.After[34]<=90 && tier.After[29]<=85 &&
                tier.Health.Report(tier).Contains("方案锁定原值"),"tier protection remains stronger than physical coordination");
            var support=Sample(200);
            support.Attributes[25]=5;support.Attributes[37]=55;support.Attributes[36]=45;
            var strengthened=AttributeOptimizer.Create(support,options,preserve);
            check(strengthened.After[37]>strengthened.Allocated[37] && strengthened.After[36]>strengthened.Allocated[36] &&
                strengthened.Decreased==0 && strengthened.AfterRca<=200,"available room funds stamina and strength before chasing peaks");
            AttributeOptimizer.Validate(strengthened);
            var keeperPos=Enumerable.Repeat((byte)1,15).ToArray();keeperPos[0]=20;
            check(!new OptimizationHealth(GrowthProfile.All[0],keeperPos).Risks(fit.Attributes,190).Any(),
                "outfield workload checks do not penalize a goalkeeper");
        }
    }
}
