// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Fm24Editor
{
    static class WeightedAttributeOptimizerTests
    {
        const int Crossing=0,Finishing=2,Marking=5,Passing=7,Penalties=8,Handling=11,
            LeftFoot=24,RightFoot=25,Teamwork=28,Acceleration=34,Pace=38,Leadership=40,Bravery=43;

        static byte[] Attributes(byte value,byte leftFoot=60)
        {
            var values=Enumerable.Repeat(value,AttributeOptimizationPreset.AttributeCount).ToArray();
            values[LeftFoot]=leftFoot;values[RightFoot]=100;
            return values;
        }

        static AttributeOptimizationPreset Preset()
        {
            return AttributeOptimizationPreset.WeightedDefault
                .WithWeight(Finishing,9.5m).WithWeight(Crossing,0).WithWeight(Marking,-2.25m)
                .WithWeight(Penalties,-20).WithWeight(Handling,10).WithWeight(LeftFoot,10)
                .WithWeight(Pace,10).WithWeight(Leadership,-10).WithWeight(Bravery,-10);
        }

        static void Reject(Action action,Action<bool,string> check,string message)
        {
            bool rejected=false;
            try { action(); }
            catch(InvalidDataException) { rejected=true; }
            check(rejected,message);
        }

        static void CheckRedistributionAndUndo(Action<bool,string> check)
        {
            var fixture=new GrowthFocusTests.Fixture(pa:180);
            fixture.Put(fixture.Player.Block+15,Attributes(60));
            var frame=fixture.Capture();
            var roles=new GrowthOptions{Mode=GrowthMode.SelectedAttributes,LimitUnselected=true,
                Attributes=new[]{Crossing,Finishing,Marking,Passing,Penalties,Handling,LeftFoot,Leadership,Bravery}};
            var preset=Preset();
            var preserve=AttributeOptimizer.Create(frame,roles,AttributeOptimizationMode.Preserve,150,preset);
            var reset=AttributeOptimizer.Create(frame,roles,AttributeOptimizationMode.Redistribute,150,preset);
            check(preset.Floor==6 && preset.Strategy==AttributeWeightStrategy.Extreme,"weighted drafts start with floor 6 and extreme strategy");
            check(preserve.BeforeFill.SequenceEqual(frame.Attributes) && preserve.After[Finishing]>frame.Attributes[Finishing],
                "preserve starts from the exact snapshot and grows a positive-weight attribute");
            check(preserve.After[Crossing]==60 && preserve.After[Marking]==60 && preserve.After[Passing]==60,
                "preserve holds explicit zero, negative and blank values");
            check(reset.BeforeFill[Finishing]==30 && reset.After[Finishing]>30 && reset.After[Crossing]==30 &&
                reset.After[Marking]==30 && reset.After[Passing]==60,
                "redistribution starts all entered weights at the floor, holds nonpositive weights there and leaves blanks intact");
            var customFloor=AttributeOptimizer.Create(frame,roles,AttributeOptimizationMode.Redistribute,150,
                preset.WithWeightSettings(8,AttributeWeightStrategy.Extreme));
            check(customFloor.After[Crossing]==40 && customFloor.After[Marking]==40 && customFloor.BeforeFill[Finishing]==40,
                "the selected common floor also sets the starting value for positive weights");
            foreach(var plan in new[]{preserve,reset,customFloor})
            {
                var protectedIndices=new[]{Penalties,Handling,LeftFoot,RightFoot,Pace,Leadership,Bravery};
                check(plan.CanApply && plan.AfterRca<=150 && protectedIndices.All(i=>
                    plan.Tiers.ForcedProtectionOf(i)!=null && plan.BeforeFill[i]==plan.Before[i] && plan.After[i]==plan.Before[i]),
                    plan.Mode+" keeps protected, unselected and zero-billed values before and after allocation");
                check(plan.Tiers.ForcedProtectionOf(Handling)=="实际位置不计费" &&
                    plan.Tiers.ForcedProtectionOf(Pace)=="未勾选，范围外保护",plan.Mode+" preserves the exact lock reason");
                AttributeOptimizer.Validate(plan);
            }
            check(WeightedAttributeOptimizer.Score(reset,reset.Before)==87m &&
                WeightedAttributeOptimizer.Score(reset,reset.After)>87m,"weighted score accounts for signed effective inputs and skips ignored weights");
            var raised=AttributeOptimizer.Create(frame,roles,AttributeOptimizationMode.Redistribute,200,preset);
            check(raised.TargetCa==180 && raised.AfterRca<=180,"weighted optimization also clamps requested CA to validated PA");

            var model=new PositionAbility(frame.Positions);
            var changed=(byte[])reset.After.Clone();changed[Passing]--;
            var tampered=new AttributeOptimizationResult(frame,reset.TargetCa,changed,reset.Profile,reset.Tiers,reset.Mode,
                model,null,reset.BeforeFill,preset);
            Reject(()=>AttributeOptimizer.Validate(tampered),check,"numeric validation rejects a modified blank attribute even inside the hard budget");
            frame.PlanOptimization(reset);
            string original=fixture.Digest(),error;
            check(fixture.Apply(frame,out error) && fixture.Capture().Ca==150 &&
                fixture.Capture().Attributes.SequenceEqual(reset.After),"reviewed CA and numeric attributes use the same guarded transaction");
            check(GrowthUndo.Apply(fixture.Read,fixture.Write,fixture.Log(frame),out error) && fixture.Digest()==original,
                "grouped undo restores all exact snapshot bytes after numeric optimization");

            frame=fixture.Capture();frame.Attributes=Attributes(90);
            var blocked=AttributeOptimizer.Create(frame,roles,AttributeOptimizationMode.Redistribute,null,preset);
            var lockedPreserve=AttributeOptimizer.Create(frame,roles,AttributeOptimizationMode.Preserve,null,preset);
            foreach(var plan in new[]{blocked,lockedPreserve})
            {
                check(!plan.CanApply && plan.Conflict.Contains("超出预算") && plan.After.SequenceEqual(frame.Attributes),
                    plan.Mode+" reports an unaffordable start and leaves the original values in the preview");
                Reject(()=>AttributeOptimizer.Validate(plan),check,plan.Mode+" rejects application of a conflicted plan");
            }
        }

        static void CheckMarginalRanking(Action<bool,string> check)
        {
            var frame=new GrowthFocusTests.Fixture().Capture();
            frame.Attributes=Attributes(55);
            frame.Attributes[Finishing]=49;frame.Attributes[Teamwork]=52;
            var model=new PositionAbility(frame.Positions);
            var cheap=(byte[])frame.Attributes.Clone();cheap[Teamwork]+=5;
            var key=(byte[])frame.Attributes.Clone();key[Finishing]+=5;
            double startRaw,cheapRaw,keyRaw;
            int start=model.EstimateForAllocation(frame.Attributes,out startRaw);
            int low=model.EstimateForAllocation(cheap,out cheapRaw);
            int high=model.EstimateForAllocation(key,out keyRaw);
            check(start==99 && low==start && cheapRaw>startRaw && high==100 && keyRaw>cheapRaw,
                "an integer plateau still has a positive continuous cost while the key attribute consumes one RCA point");
            check(start==model.Estimate(frame.Attributes) && low==model.Estimate(cheap) && high==model.Estimate(key),
                "asking for a continuous value leaves the original integer RCA unchanged");
            key[Teamwork]+=5;
            check(model.Estimate(key)>high,"spending the whole cheap step first would prevent the key attribute's whole step");
            var preset=AttributeOptimizationPreset.WeightedDefault.WithWeight(Finishing,9.5m).WithWeight(Teamwork,0.05m);
            var plan=AttributeOptimizer.Create(frame,new GrowthOptions(),AttributeOptimizationMode.Preserve,null,preset);
            check(plan.After[Finishing]==54 && plan.After[Teamwork]==56 && plan.AfterRca==100,
                "continuous ratios award the key whole step and only then use a fractional 0.8 step within the integer limit");
            AttributeOptimizer.Validate(plan);
        }

        static void CheckStrategiesAndPositions(Action<bool,string> check)
        {
            var frame=new GrowthFocusTests.Fixture(pa:180).Capture();
            frame.Attributes=Attributes(60);
            var roles=new GrowthOptions();
            var before=roles.CreateState(frame.Positions,frame.Attributes,frame.Ca).Allocate(frame.Attributes,120,frame.Cap);
            var weights=AttributeOptimizationPreset.WeightedDefault.WithWeights(new Dictionary<int,decimal?>{
                {Acceleration,9},{Pace,9},{Finishing,8},{22,4},{Passing,4},{10,4},{53,4}});
            var extreme=AttributeOptimizer.Create(frame,roles,AttributeOptimizationMode.Redistribute,110,weights);
            var smooth=AttributeOptimizer.Create(frame,roles,AttributeOptimizationMode.Redistribute,110,
                weights.WithWeightSettings(6,AttributeWeightStrategy.Smooth));
            check(extreme.AfterRca==110 && smooth.AfterRca==110 && extreme.After.Count(value=>value==100)>
                smooth.After.Count(value=>value==100) && !extreme.After.SequenceEqual(smooth.After),
                "lambda 2 spreads this capped budget differently from lambda 0 without exceeding CA");
            check(extreme.After.All(value=>value<=100) && smooth.After.All(value=>value<=100),"both strategies stop at the exact 20 cap");
            AttributeOptimizer.Validate(extreme);AttributeOptimizer.Validate(smooth);
            var next=roles.CreateState(frame.Positions,frame.Attributes,frame.Ca);
            var after=next.Allocate(frame.Attributes,120,frame.Cap);
            check(next.RoleTiers.Preset==null && after.After.SequenceEqual(before.After),
                "numeric optimization does not feed its plan or weights back into directed growth");

            frame.Positions[9]=20;frame.Positions[10]=16;
            frame.Attributes=Attributes(50,80);
            var multirole=AttributeOptimizationPreset.WeightedDefault.WithWeights(new Dictionary<int,decimal?>{
                {Crossing,8},{1,5},{Finishing,9},{Marking,0},{6,8},{Passing,6},{9,-3},
                {10,5},{22,6},{Acceleration,6},{36,3},{Pace,6}});
            var plan=AttributeOptimizer.Create(frame,roles,AttributeOptimizationMode.Redistribute,125,multirole);
            var model=new PositionAbility(frame.Positions);
            int startingSlot;
            model.Estimate(plan.BeforeFill,out startingSlot);
            check(startingSlot==10 && plan.AfterSlot==12 && plan.AfterRca==125,
                "a high familiarity striker can replace attacking midfield as the limiting billing position while keeping the same CA ceiling");
            double raw;
            check(model.EstimateForAllocation(plan.After,out raw)==model.Estimate(plan.After) && raw>125,
                "even after the limiting position switches, the unrounded signal is used for ranking and the integer RCA for gating");
            check(plan.After[LeftFoot]==80 && plan.After[RightFoot]==100,"both foot values are preserved during a billing position change");
            AttributeOptimizer.Validate(plan);
        }

        static void CheckPaste(Action<bool,string> check)
        {
            var frame=new GrowthFocusTests.Fixture().Capture();
            var original=AttributeOptimizationPreset.WeightedDefault.WithWeight(Passing,4);
            var plan=AttributeOptimizer.Create(frame,new GrowthOptions(),AttributeOptimizationMode.Preserve,null,original);
            AttributeOptimizationPreset draft;string errors;
            check(AttributeWeightText.TryApply("射门=8.5\r\n pAcE: +7.25\n盯人：-1.5\nCrossing\t0",
                original,plan.Tiers,out draft,out errors) && draft.WeightAt(Finishing)==8.5m && draft.WeightAt(Pace)==7.25m &&
                draft.WeightAt(Marking)==-1.5m && draft.WeightAt(Crossing)==0 && draft.WeightAt(Passing)==4 &&
                draft.WeightAt(Acceleration)==null,"batch paste supports all separators, bilingual names, signs, decimals and explicit zero");
            check(!AttributeWeightText.TryApply("射门=9\nFinishing=4\nMissing=2\n左脚=1\nPace=NaN\nAcceleration=\nNo separator",
                draft,plan.Tiers,out original,out errors) && ReferenceEquals(original,draft) &&
                Enumerable.Range(2,6).All(line=>errors.Contains("第 "+line+" 行")) && errors.Contains("重复") &&
                errors.Contains("未知") && errors.Contains("锁定") && errors.Contains("有效数字"),
                "every paste error is reported by line and the entire draft stays untouched");
            var scoped=new GrowthOptions{Mode=GrowthMode.SelectedAttributes,LimitUnselected=true,Attributes=new[]{Finishing}};
            var scopedPlan=AttributeOptimizer.Create(frame,scoped,AttributeOptimizationMode.Preserve,null,draft);
            check(!AttributeWeightText.TryApply("Pace=2",draft,scopedPlan.Tiers,out original,out errors) &&
                errors.Contains("未勾选") && ReferenceEquals(original,draft),"paste cannot set a weight on an unselected locked attribute");
            decimal? number;
            foreach(string invalid in new[]{"Infinity","1e50","9999999999999999999999999999999999","1,5","0.000000000000000000000000000001"})
                check(!AttributeOptimizationPreset.TryParseWeight(invalid,out number),"rejects invalid or unrepresentable weight: "+invalid);
            check(AttributeOptimizationPreset.TryParseWeight("  ",out number) && number==null &&
                AttributeOptimizationPreset.TryParseWeight("-0.0",out number) && number==0,"blank and numeric zero parse to different states");
            Reject(()=>draft.WithWeightSettings(0,AttributeWeightStrategy.Extreme),check,"floor below 1 is rejected outside the UI");
            Reject(()=>draft.WithWeightSettings(11,AttributeWeightStrategy.Extreme),check,"floor above 10 is rejected outside the UI");
            Reject(()=>draft.WithWeightSettings(6,(AttributeWeightStrategy)9),check,"unknown strategy is rejected outside the UI");
        }

        static void CheckEditorAndPreview(Action<bool,string> check)
        {
            var fixture=new GrowthFocusTests.Fixture();
            var frame=fixture.Capture();
            var roles=new GrowthOptions();
            var tiers=AttributeOptimizer.Create(frame,roles,AttributeOptimizationMode.Preserve).Tiers;
            using(var dialog=new AttributePresetDialog(null,null,tiers))
            {
                var selector=(ComboBox)dialog.Controls.Find("OptimizationPresets",true).Single();
                var grid=(DataGridView)dialog.Controls.Find("OptimizationPresetGrid",true).Single();
                check(!dialog.Preset.IsWeighted && grid.Columns[2].HeaderText=="生效档" &&
                    grid.Rows[Finishing].Cells[2] is DataGridViewComboBoxCell,"the editor still opens with the four-tier defaults");
                selector.SelectedItem=AttributeOptimizationPreset.WeightedDefault;
                var floor=(NumericUpDown)dialog.Controls.Find("OptimizationWeightFloor",true).Single();
                var strategy=(ComboBox)dialog.Controls.Find("OptimizationWeightStrategy",true).Single();
                check(dialog.Preset.IsWeighted && grid.Columns[2].HeaderText=="数值权重" && floor.Value==6 && strategy.SelectedIndex==0 &&
                    grid.Rows[Penalties].ReadOnly && grid.Rows[Handling].ReadOnly,
                    "the parallel numeric mode exposes its own defaults and disables forced protection rows");
                grid.Rows[Finishing].Cells[2].Value="8.5";
                grid.Rows[Crossing].Cells[2].Value="0";
                grid.Rows[Passing].Cells[2].Value="-2.125";
                grid.Rows[Passing].Cells[2].Value="";
                floor.Value=7;
                strategy.SelectedIndex=1;
                var draft=dialog.Preset;
                check(draft.Floor==7 && draft.Strategy==AttributeWeightStrategy.Smooth && draft.WeightAt(Finishing)==8.5m &&
                    draft.WeightAt(Crossing)==0 && draft.WeightAt(Passing)==null,"individual numeric entry keeps zero distinct from a cleared cell");
                using(var preview=new AttributeOptimizationDialog(fixture.Player,frame,roles,AttributeOptimizationMode.Redistribute,
                    140,initialPreset:draft))
                {
                    var comparison=(DataGridView)preview.Controls.Find("OptimizationComparison",true).Single();
                    var scores=preview.Controls.Find("OptimizationUnmetHighlights",true).Single();
                    var details=preview.Controls.Find("OptimizationTierDetails",true).Single();
                    var crossing=comparison.Rows.Cast<DataGridViewRow>().Single(row=>Equals(row.Cells[0].Value,Zh.Attr(FmLayout.Attrs[Crossing])));
                    check(preview.Plan.WeightPreset.SameAs(draft) && scores.Text.Contains("平滑分配") && scores.Text.Contains("加权总分") &&
                        details.Text.Contains("估算 RCA") && details.Text.Contains("定位球保护") && details.Text.Contains("留空 · 保持原值") &&
                        comparison.Columns["Weight"].Visible && Equals(crossing.Cells["Weight"].Value,"0"),
                        "review shows the actual numeric weight and includes all lock reasons even with only changed rows enabled");
                }
            }
        }

        public static void Run(Action<bool,string> check)
        {
            CheckRedistributionAndUndo(check);
            CheckMarginalRanking(check);
            CheckStrategiesAndPositions(check);
            CheckPaste(check);
            CheckEditorAndPreview(check);
        }
    }
}
