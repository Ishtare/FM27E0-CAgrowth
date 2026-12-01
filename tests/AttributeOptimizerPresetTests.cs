// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Xml.Linq;

namespace Fm24Editor
{
    static class AttributeOptimizerPresetTests
    {
        const int Crossing=0,Dribbling=1,Finishing=2,Passing=7,Penalties=8,Handling=11,
            LeftFoot=24,RightFoot=25,Flair=26,Acceleration=34,Pace=38,Leadership=40,Bravery=43;
        static readonly int[] TierOrder={Crossing,Passing,Acceleration,Finishing};
        static readonly int[] Protected={Dribbling,Penalties,Handling,LeftFoot,RightFoot,Flair,Pace,Leadership,Bravery};

        static AttributeOptimizationPreset Preset()
        {
            var preset=AttributeOptimizationPreset.Default.Named("分档测试");
            for(int i=0;i<TierOrder.Length;i++)preset=preset.WithPriority(TierOrder[i],(AttributePriority)(i+1));
            preset=preset.WithPriority(Dribbling,AttributePriority.KeepOriginal);
            foreach(int index in Protected.Where(i=>i!=Dribbling))preset=preset.WithPriority(index,AttributePriority.Core);
            return preset;
        }

        static GrowthOptions Options()
        {
            int defending=Array.FindIndex(GrowthProfile.All,role=>role.Group=="中锋" && role.Phase=="无球");
            return new GrowthOptions{Profile=8,DefendingProfile=defending,PossessionWeight=60,
                Mode=GrowthMode.SelectedAttributes,LimitUnselected=true,
                Attributes=TierOrder.Concat(Protected.Where(i=>i!=Pace)).ToArray()};
        }

        static void Reject<T>(Action action,Action<bool,string> check,string message) where T:Exception
        {
            bool rejected=false;
            try { action(); }
            catch(T) { rejected=true; }
            check(rejected,message);
        }

        static void CheckPlans(Action<bool,string> check)
        {
            var fixture=new GrowthFocusTests.Fixture(pa:200);
            var initial=fixture.Capture();
            initial.Attributes[Dribbling]=84;
            initial.Attributes[LeftFoot]=80;
            initial.Attributes[RightFoot]=100;
            fixture.Put(fixture.Player.Block+15,initial.Attributes);
            var roles=Options();
            var frame=fixture.Capture();
            var model=new PositionAbility(frame.Positions);
            var basePlan=AttributeOptimizer.Create(frame,roles,AttributeOptimizationMode.Preserve);
            var preset=Preset();
            var preserve=AttributeOptimizer.Create(frame,roles,AttributeOptimizationMode.Preserve,200,preset);
            var redistribute=AttributeOptimizer.Create(frame,roles,AttributeOptimizationMode.Redistribute,200,preset);
            check(model.Estimate(frame.Attributes)>model.Estimate(frame.Attributes.Select((v,i)=>i==Dribbling?(byte)50:v).ToArray()),
                "the explicitly locked attribute consumes real RCA budget");
            check(roles.DefendingProfile>=0 && preserve.Profile.Phase=="双阶段" &&
                preserve.Tiers.RoleDefaultOf(Finishing)==AttributeTier.Core &&
                preserve.Tiers.TierOf(Finishing)==AttributeTier.Other &&
                basePlan.Tiers.TierOf(Finishing)==AttributeTier.Core,
                "custom tiers overlay the merged dual-role defaults without modifying the role");
            check(TierOrder.Select(preserve.Tiers.TierOf).SequenceEqual(new[]{AttributeTier.Core,AttributeTier.Supporting,
                AttributeTier.Foundation,AttributeTier.Other}),"all four eligible custom tiers reach the shared allocator");
            check(TierOrder.Select(i=>preserve.BeforeFill[i]).SequenceEqual(new byte[]{85,75,55,50}),
                "preserve uses custom tiers for baseline and milestones");
            check(TierOrder.Select(i=>redistribute.BeforeFill[i]).SequenceEqual(new byte[]{100,85,55,50}),
                "redistribution uses custom tiers for baseline and surplus");
            foreach(var plan in new[]{preserve,redistribute})
            {
                check(plan.CanApply && plan.AfterRca<=plan.TargetCa &&
                    plan.After.Zip(plan.BeforeFill,(after,before)=>after>=before).All(ok=>ok),
                    plan.Mode+" checks weighted fill against the same RCA budget");
                check(Protected.All(i=>plan.Before[i]==plan.BeforeFill[i] && plan.Before[i]==plan.After[i]),
                    plan.Mode+" protects forced, unchecked, zero-cost and manually locked values in both passes");
                check(plan.Tiers.ProtectionOf(Dribbling)=="方案锁定原值" &&
                    plan.Tiers.ForcedProtectionOf(Dribbling)==null &&
                    plan.Tiers.ForcedProtectionOf(Handling)=="实际位置不计费" &&
                    plan.Tiers.ForcedProtectionOf(Flair)=="实际位置不计费" &&
                    plan.Tiers.ForcedProtectionOf(Pace)=="未勾选，范围外保护",
                    plan.Mode+" identifies why each fixed field was skipped");
                AttributeOptimizer.Validate(plan);
            }
            check(new[]{basePlan,preserve,redistribute}.All(plan=>plan.BeforeRca==model.Estimate(frame.Attributes)),
                "different prescriptions do not change the RCA of identical attributes and feet");
            frame.Positions[9]=17;
            frame.Attributes[RightFoot]=92;
            var twoPositions=new PositionAbility(frame.Positions);
            check(AttributeOptimizer.Create(frame,roles,AttributeOptimizationMode.Preserve,200,preset).BeforeRca==
                AttributeOptimizer.Create(frame,roles,AttributeOptimizationMode.Preserve,200).BeforeRca &&
                preserve.Positions[9]==1 && twoPositions.Counts(Finishing),
                "the identical-vector cost also stays fixed for multiple positions");

            frame=fixture.Capture();
            var floors=(byte[])frame.Attributes.Clone();
            floors[Crossing]=75;floors[Passing]=70;floors[Acceleration]=55;floors[Finishing]=30;
            int floorBudget=model.Estimate(floors);
            frame.Ca=Math.Min(frame.Ca,floorBudget);
            var reduced=AttributeOptimizer.Create(frame,roles,AttributeOptimizationMode.Redistribute,floorBudget,preset);
            check(reduced.CanApply && reduced.BeforeFill[Finishing]>=30 && reduced.BeforeFill[Finishing]<50 &&
                reduced.BeforeFill[Crossing]==75 && reduced.BeforeFill[Passing]==70 && reduced.BeforeFill[Acceleration]==55,
                "custom low priority makes room first and respects its floor");
            var lowPreserve=AttributeOptimizer.Create(frame,roles,AttributeOptimizationMode.Preserve,200,
                preset.WithPriority(Dribbling,AttributePriority.Low));
            check(lowPreserve.After[Dribbling]>=frame.Attributes[Dribbling],
                "low priority cannot reduce an existing value in preserve mode");

            frame=fixture.Capture();
            frame.PlanOptimization(redistribute);
            string originalBytes=fixture.Digest(),error;
            check(fixture.Apply(frame,out error) && fixture.Capture().Attributes.SequenceEqual(redistribute.After),
                "a custom optimization prepares and applies the exact reviewed changes");
            check(GrowthUndo.Apply(fixture.Read,fixture.Write,fixture.Log(frame),out error) && fixture.Digest()==originalBytes,
                "grouped undo restores CA and attributes after a custom optimization");
        }

        static GrowthFocusState Growth(GrowthStep frame,GrowthOptions roles)
        {
            return new GrowthFocusState(frame.Positions,frame.Attributes,frame.Ca,roles.Profile,
                defendingProfile:roles.DefendingProfile,possessionWeight:roles.PossessionWeight);
        }

        static void CheckFillAndGrowth(Action<bool,string> check)
        {
            var frame=new GrowthFocusTests.Fixture(pa:200).Capture();
            var roles=Options();
            var growth=Growth(frame,roles);
            var first=growth.Allocate(frame.Attributes,120,frame.Cap);
            var plan=AttributeOptimizer.Create(frame,roles,AttributeOptimizationMode.Redistribute,200,Preset());
            var after=Growth(frame,roles);
            var second=after.Allocate(frame.Attributes,120,frame.Cap);
            check(after.RoleTiers.Preset==null && after.RoleTiers.TierOf(Finishing)==AttributeTier.Core &&
                first.After.SequenceEqual(second.After) && first.RawAdded==second.RawAdded,
                "optimizing with a local preset leaves shared directed growth allocation intact");

            var model=new PositionAbility(plan.Positions);
            var values=Enumerable.Repeat((byte)55,54).ToArray();
            values[RightFoot]=100;
            foreach(int index in TierOrder)values[index]=95;
            foreach(int index in TierOrder)
            {
                // Find a one-step budget with an observable integer RCA change for this field.
                var expected=(byte[])values.Clone();
                do
                {
                    expected[index]=(byte)(values[index]+5);
                    if(model.Estimate(expected)>model.Estimate(values))break;
                    values[index]--;
                } while(values[index]>5);
                int limit=model.Estimate(expected);
                check(limit>model.Estimate(values),"fixture distinguishes the whole-point cost in tier "+plan.Tiers.TierOf(index));
                AttributeOptimizer.FillRemaining(values,plan.Tiers,plan.Profile,model,limit);
                check(values.SequenceEqual(expected),"the next lowest available tier receives its whole point in order: "+plan.Tiers.TierOf(index));
                values[index]=100;
            }
        }

        static void CheckStoreAndEditor(Action<bool,string> check)
        {
            string folder=Path.Combine(Path.GetTempPath(),"FM27-attribute-presets-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string path=Path.Combine(folder,AttributePresetStore.FileName);
                string export=Path.Combine(folder,"export"+AttributePresetStore.ExportExtension);
                var store=new AttributePresetStore(path);
                var another=new AttributePresetStore(path);
                var original=Preset();
                check(store.Load().Length==0 && !File.Exists(path),"missing preset library loads role defaults without creating a file");
                store.Save(original);
                var second=original.Named("Second").WithPriority(Finishing,AttributePriority.FollowRole);
                another.Save(second);
                check(store.Load().Any(item=>item.SameAs(original)) && store.Load().Any(item=>item.SameAs(second)),
                    "locking and merging preserve presets saved by different editor instances");
                var changed=original.WithPriority(Crossing,AttributePriority.Low);
                store.Save(changed,original);
                Reject<InvalidDataException>(()=>another.Save(original,original),check,"a stale update cannot replace a changed preset");
                Reject<InvalidDataException>(()=>another.Save(second.Named("SECOND")),check,"saving a duplicate name never overwrites the library");
                using(AtomicXmlFile.Lock(path))
                    Reject<IOException>(()=>store.Delete(second),check,"the exclusive XML lock prevents a competing save or delete");
                byte[] persisted=File.ReadAllBytes(path);
                using(var readLock=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
                    Reject<IOException>(()=>store.Save(original,changed),check,"a failed atomic replacement propagates its I/O error");
                check(!Directory.GetFiles(folder,"*.tmp").Any() && File.ReadAllBytes(path).SequenceEqual(persisted),
                    "failed atomic replacement leaves existing bytes and removes its scratch file");

                AttributePresetStore.Export(export,changed);
                check(AttributePresetStore.Import(export).SameAs(changed) && File.ReadAllBytes(path).SequenceEqual(persisted),
                    "single-preset export and import round trip without changing the local library");
                Reject<InvalidDataException>(()=>AttributePresetStore.Import(path),check,"an import cannot silently choose among several presets");
                Reject<InvalidDataException>(()=>AttributePresetStore.Export(path,changed),check,"export cannot overwrite the local library by filename");

                const string root="<AttributeOptimizerPresets version='1'>";
                const string suffix="</AttributeOptimizerPresets>";
                const string good="<Preset name='Example'><Attribute index='2' priority='Core'/></Preset>";
                foreach(string invalid in new[]{"<broken",root.Replace("'1'","'3'")+good+suffix,
                    root+good.Replace("priority='Core'","priority='4'")+suffix,
                    root+good.Replace("priority='Core'","priority='Invalid'")+suffix,
                    root+good.Replace("index='2'","index='54'")+suffix,
                    root+good.Replace("</Preset>","<Attribute index='2' priority='Low'/></Preset>")+suffix,
                    root+good.Replace("index='2'","index='2' weight='5'")+suffix,
                    root+good.Replace("Attribute ","Unknown ")+suffix,
                    root+good.Replace("/>"," >unexpected</Attribute>")+suffix,
                    "<!DOCTYPE AttributeOptimizerPresets>"+root+good+suffix})
                {
                    File.WriteAllText(export,invalid);
                    Reject<InvalidDataException>(()=>store.Save(AttributePresetStore.Import(export)),check,
                        "invalid import is rejected before the library can change: "+invalid);
                }
                check(File.ReadAllBytes(path).SequenceEqual(persisted),"rejected imports preserve the byte-for-byte local library");

                var fixture=new GrowthFocusTests.Fixture(pa:200);
                var frame=fixture.Capture();
                var options=Options();
                var initial=AttributeOptimizer.Create(frame,options,AttributeOptimizationMode.Preserve,160);
                using(var editor=new AttributePresetDialog(store,null,initial.Tiers))
                {
                    var selector=(ComboBox)editor.Controls.Find("OptimizationPresets",true).Single();
                    selector.SelectedItem=selector.Items.Cast<AttributeOptimizationPreset>().Single(item=>item.SameAs(changed));
                    var grid=(DataGridView)editor.Controls.Find("OptimizationPresetGrid",true).Single();
                    check(editor.Preset.SameAs(changed) && grid.ColumnCount==3 &&
                        grid.Rows[Handling].ReadOnly && grid.Rows[Handling].Cells[2].Value.ToString().Contains("不计费") &&
                        grid.Rows[Penalties].ReadOnly && grid.Rows[Penalties].Cells[2].Value.ToString().Contains("定位球"),
                        "the saved scheme selector restores choices and forced protections appear as non-editable rows");
                    var cell=(DataGridViewComboBoxCell)grid.Rows[Crossing].Cells[2];
                    cell.Value=cell.Items[(int)AttributePriority.Core];
                    check(cell.Items.Count==6,"the editor offers all six choices");
                    using(var form=new AttributeOptimizationDialog(fixture.Player,frame,options,
                        AttributeOptimizationMode.Preserve,160,store,editor.Preset,editor.SchemeName))
                    {
                        var output=form.Controls.Find("OptimizationTierDetails",true).Single().Text;
                        check(form.Plan.Tiers.TierOf(Crossing)==AttributeTier.Core &&
                            output.Contains("分档测试（未保存）") && output.Contains("覆盖未生效"),
                            "the draft feeds preview with its effective tier and ignored overrides");
                    }
                    check(store.Load().Any(item=>item.SameAs(changed)),"preview edits remain separate from saved presets");
                }
                store.Delete(second);
                check(store.Load().Single().SameAs(changed),"deleting one scheme leaves other saved schemes intact");
                File.WriteAllText(path,"<broken");
                Reject<InvalidDataException>(()=>store.Save(original),check,"invalid local XML is never overwritten by a save");
                check(File.ReadAllText(path)=="<broken","malformed local library stays available for recovery");
            }
            finally
            {
                foreach(string file in Directory.GetFiles(folder))File.Delete(file);
                Directory.Delete(folder);
            }
        }

        static void CheckMixedStore(Action<bool,string> check)
        {
            string folder=Path.Combine(Path.GetTempPath(),"FM27-mixed-presets-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string path=Path.Combine(folder,AttributePresetStore.FileName);
                string export=Path.Combine(folder,"mixed"+AttributePresetStore.ExportExtension);
                var store=new AttributePresetStore(path);
                var tiers=Preset();
                var weighted=AttributeOptimizationPreset.WeightedDefault.Named("Weight test")
                    .WithWeightSettings(7,AttributeWeightStrategy.Smooth).WithWeight(Finishing,8.5m)
                    .WithWeight(Crossing,0m).WithWeight(Passing,-2.125m).WithWeight(Acceleration,0.0000000000000000000000000001m);
                store.Save(tiers);
                check((string)XElement.Load(path).Attribute("version")=="1" && store.Load().Single().SameAs(tiers),
                    "the pure tier library keeps the exact v1 form and mapping");
                store.Save(weighted);
                var mixed=XElement.Load(path);
                var item=mixed.Elements("Preset").Single(e=>(string)e.Attribute("mode")=="weighted");
                check((string)mixed.Attribute("version")=="2" && (string)item.Attribute("floor")=="7" &&
                    (string)item.Attribute("strategy")=="smooth","mixed XML publishes weighted mode, floor and smooth strategy in v2");
                var seen=store.Load();
                var roundtrip=seen.Single(preset=>preset.IsWeighted);
                check(seen.Length==2 && seen.Any(preset=>preset.SameAs(tiers)) && roundtrip.SameAs(weighted),
                    "mixed storage preserves both legacy tiers and all weighted data");
                check(roundtrip.WeightAt(Crossing)==0 && roundtrip.WeightAt(Dribbling)==null &&
                    !item.Elements("Attribute").Any(e=>(int)e.Attribute("index")==Dribbling),
                    "mixed storage round trips explicit zero and omits empty attributes");
                AttributePresetStore.Export(export,tiers);
                check((string)XElement.Load(export).Attribute("version")=="1" && AttributePresetStore.Import(export).SameAs(tiers),
                    "a tier-only export stays v1 when taken from a mixed library");
                AttributePresetStore.Export(export,weighted);
                check((string)XElement.Load(export).Attribute("version")=="2" && AttributePresetStore.Import(export).SameAs(weighted),
                    "weighted standalone export round trips in v2");
                var extreme=weighted.WithWeightSettings(1,AttributeWeightStrategy.Extreme);
                AttributePresetStore.Export(export,extreme);
                check(XElement.Load(export).Element("Preset").Attribute("strategy")==null &&
                    AttributePresetStore.Import(export).SameAs(extreme),"omitted strategy reads as extreme and permits floor 1");

                byte[] persisted=File.ReadAllBytes(path);
                using(var readLock=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
                    Reject<IOException>(()=>store.Save(extreme,weighted),check,"failed v2 atomic replacement propagates I/O error");
                check(File.ReadAllBytes(path).SequenceEqual(persisted) && !Directory.GetFiles(folder,"*.tmp").Any(),
                    "failed v2 atomic replacement keeps both schemes and removes staging files");
                const string v2="<AttributeOptimizerPresets version='2'>";
                const string suffix="</AttributeOptimizerPresets>";
                const string valid="<Preset name='Numeric' mode='weighted' floor='6'><Attribute index='2' weight='4.5'/></Preset>";
                foreach(string invalid in new[]{v2.Replace("'2'","'1'")+valid+suffix,
                    v2+valid.Replace("weighted","unknown")+suffix,
                    v2+valid.Replace("floor='6'","floor='11'")+suffix,
                    v2+valid.Replace("floor='6'","floor='6' strategy='invalid'")+suffix,
                    v2+valid.Replace("weight='4.5'","weight='Infinity'")+suffix,
                    v2+valid.Replace("weight='4.5'","weight=''")+suffix,
                    v2+valid.Replace("weight='4.5'","priority='Core'")+suffix,
                    v2+valid.Replace("</Preset>","<Attribute index='2' weight='0'/></Preset>")+suffix})
                {
                    File.WriteAllText(export,invalid);
                    Reject<InvalidDataException>(()=>store.Save(AttributePresetStore.Import(export)),check,
                        "invalid mixed XML is rejected before it reaches the local library: "+invalid);
                }
                check(File.ReadAllBytes(path).SequenceEqual(persisted),"invalid weighted imports keep the existing v2 library untouched");
                store.Delete(weighted);
                check((string)XElement.Load(path).Attribute("version")=="1" && store.Load().Single().SameAs(tiers),
                    "removing the last weighted scheme writes the remaining tier library in v1");
            }
            finally
            {
                foreach(string file in Directory.GetFiles(folder))File.Delete(file);
                Directory.Delete(folder);
            }
        }

        public static void Run(Action<bool,string> check)
        {
            CheckPlans(check);
            CheckFillAndGrowth(check);
            CheckStoreAndEditor(check);
            CheckMixedStore(check);
        }
    }
}
