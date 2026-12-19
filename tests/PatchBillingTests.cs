// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Fm24Editor
{
    static class PatchBillingTests
    {
        internal static void Run(Action<bool,string> check)
        {
            DateTime start=new DateTime(2026,12,19,10,0,0,DateTimeKind.Utc);
            const string prefix="[2026-12-19T10:01:00Z] [INFO] ";
            const string line=prefix+"Installed FM27 27.2.1 (Steam) Foot-Free + Position-Free CA v1.3.0-posfree.1 hooks on game_plugin.dll @ 0xabcd: 0x1 + 0x2 (mode=full, scope=human_club, extra_positions=free)\n";
            Func<string,string> mode=t=>PositionFreeRuntime.ConfirmedMode(t,start,0xabcd);
            check(mode(line)=="full human_club","scope loaded from confirmed runtime");
            check(mode(line.Replace("posfree.1","other"))==null && mode(line.Replace("extra_positions=free",""))==null,"reject wrong plugin");
            check(mode(line.Replace("abcd","aaaa"))==null && mode(line.Replace("10:01","09:59"))==null,"reject stale session");
            check(mode(line+prefix+"Hot-reloaded foot_ca_free.cfg: mode=custom 13 scope=global\n")=="custom 13 global","latest config wins");
            check(mode(line+prefix+"Hot-reloaded foot_ca_free.cfg: mode=off scope=global\n")=="off global","disabled config supersedes install");
            check(mode(line+prefix+"unsupported game_plugin.dll build")==null && mode(line+prefix+"native hook starting")==null,"restarts invalidate log");
            check(PositionFreePage.BudgetLine(187,187,201).Contains("减免 14 点") &&
                PositionFreePage.BudgetLine(187,187,201).Contains("剩余 0 点"),"relief already spent is not additional CA");
            check(PositionFreePage.BudgetLine(187,178,193).Contains("可用 9") &&
                PositionFreePage.BudgetLine(187,189,201).Contains("超出目标 2"),"positive and negative remaining CA");
            foreach(var layout in new[]{NativeEngineLayout.Steam2721,NativeEngineLayout.Steam272})
            foreach(ulong extra in new ulong[]{0,0xf8})
                Scope(check,layout,extra);
            Plans(check);
        }
        static void Scope(Action<bool,string> check,NativeEngineLayout l,ulong extra)
        {
            const ulong module=0x180000000,manager=0x90000,contract=0xa0000,team=0xb0000,club=0xc0000,other=0xd0000;
            ulong slot=module+(l==NativeEngineLayout.Steam2721?0x58CAE40UL:0x58C9E40UL);
            var f=new GrowthFocusTests.Fixture(extra);
            var p=f.Player;
            Action<ulong,ulong> put=(a,v)=>f.Put(a,BitConverter.GetBytes(v));
            put(slot,manager);put(manager,module+l.Manager);put(manager+0xa8,contract);put(manager+0xb0,0);
            put(contract,module+l.Contract);put(contract+8,manager);put(contract+16,team);
            put(team,module+l.Team);put(team+0x30,club);put(club,module+l.Club);put(other,module+l.Club);
            f.Put(team+0x2f,new byte[]{0});
            put(p.Person,module+(extra==0?l.Person:l.Coach));
            put(p.Tail-0x288,module+(extra==0?l.Player:l.CoachPlayer));
            put(p.Tail-0x158,0x60000);put(0x60000,module+l.Team);put(0x60030,club);p.Club=club;
            f.Put(0x6002f,new byte[]{0});
            Func<PositionFreeScope> scope=()=>new PositionFreeScope(l,module,f.Read);
            const ulong ui=0x150000;
            put(module+l.GameUiRoot,ui);put(ui,module+l.GameUiType);put(ui+0x100,3);
            f.Put(club+12,BitConverter.GetBytes(673));f.Put(other+12,BitConverter.GetBytes(680));
            var home=new Club{Uid=673,Name="同名",Addr=club};
            var next=new Club{Uid=680,Name="同名",Addr=other};
            var clubs=new[]{next,home};
            string note;
            check(ManagedClub.Resolve(l,module,f.Read,3,clubs,out note)==home && note.Contains("673"),"typed manager lookup without a plugin");
            check(ManagedClub.Resolve(l,module,f.Read,2,clubs,out note)==null &&
                ManagedClub.Resolve(l,module,f.Read,null,clubs,out note)==null,"reject switched and missing save");
            check(ManagedClub.Resolve(l,module,f.Read,3,new[]{next},out note)==null &&
                ManagedClub.Resolve(l,module,f.Read,3,new[]{home,home},out note)==null,"exclude hidden or ambiguous clubs");
            check(ManagedClub.Resolve(null,module,f.Read,3,clubs,out note)==null,"no fallback on unverified builds");
            home.Uid++;
            check(ManagedClub.Resolve(l,module,f.Read,3,clubs,out note)==null,"address reuse fails UID check");
            home.Uid--;
            int reads=0;
            check(ManagedClub.Resolve(l,module,(a,n)=>a==slot && ++reads>1?new byte[8]:f.Read(a,n),3,clubs,out note)==null,
                "a manager switch during the read discards the old club");
            var old=scope();
            check(old.Eligible(p,true) && old.Unchanged(f.Read),"fresh current team");
            put(team+0x30,other);
            check(ManagedClub.Resolve(l,module,f.Read,3,clubs,out note)==next,"manager switch within the same save");
            check(!old.Unchanged(f.Read) && !scope().Eligible(p,true) && scope().Eligible(p,false),"manager team switched, global still valid");
            put(0x60030,other);p.Club=other;
            check(scope().Eligible(p,true),"new team uses new scope");
            put(p.Person+0xa8,0);put(p.Person+0xb0,0xe0000);put(0xe0000,0xf0000);
            put(0xf0000,module+l.Loan);put(0xf0008,p.Person);put(0xf0010,team);
            put(p.Tail-0x158,0);
            check(scope().Eligible(p,true),"loan contract fallback");
            put(0x60030,club);p.Club=club;put(p.Tail-0x158,0x60000);
            check(!scope().Eligible(p,true),"playing club overrides contract while away");
            f.Put(team+0x2f,new byte[]{1});
            check(scope().Managed()==0,"national team excluded");
            check(ManagedClub.Resolve(l,module,f.Read,3,clubs,out note)==null,"national team is not a club");
            put(slot,0);check(!scope().Eligible(p,true),"unemployed");
            check(ManagedClub.Resolve(l,module,f.Read,3,clubs,out note)==null && f.Writes==0,"no manager, no guessed club or write");
            p.Uid++;check(!scope().Eligible(p,false),"global still checks identity");
        }
        static void Plans(Action<bool,string> check)
        {
            var f=new GrowthFocusTests.Fixture(pa:180);
            var attrs=Enumerable.Repeat((byte)70,54).ToArray();
            attrs[24]=attrs[25]=100;
            f.Put(f.Player.Block+15,attrs);
            f.Put(f.Player.Block+3,new byte[]{20});
            f.Put(f.Player.Block+9,new byte[]{18,16});
            f.Put(f.Player.Tail-FmLayout.AbilityBeforePerson,BitConverter.GetBytes((short)140));
            var frame=f.Capture();
            var options=new GrowthOptions{Mode=GrowthMode.Position};
            bool current=true;
            var billing=new PatchBilling(PositionFreeConfig.Parse("mode full\nscope human_club"),"补丁 · 完全",()=>current);
            var plain=AttributeOptimizer.Create(frame,options,AttributeOptimizationMode.Preserve,155);
            check(!plain.CanApply && plain.BeforeRca==183,"baseline preserves overbudget block");
            frame.Billing=billing;
            string line=MainForm.PatchPlayerLine(billing,frame.Positions.Concat(attrs).ToArray(),140);
            check(line.Contains("原版 RCA 183") && line.Contains("补丁 RCA 143") && line.Contains("超额 3"),"player header distinguishes cost from CA");
            check(MainForm.PatchPlayerLine(PatchBilling.Vanilla,frame.Positions.Concat(attrs).ToArray(),140)=="","unchanged header without plugin");
            var preset=AttributeOptimizationPreset.WeightedDefault.WithWeight(2,7).WithWeight(34,2).WithWeight(38,2);
            foreach(var selection in new[]{null,preset})
            foreach(var kind in new[]{AttributeOptimizationMode.Preserve,AttributeOptimizationMode.Redistribute})
            {
                var plan=AttributeOptimizer.Create(frame,options,kind,155,selection);
                var model=new AllocationAbility(frame.Positions,1);
                double ranking;
                check(plan.CanApply && plan.BeforeRca==143 && plan.VanillaBefore==183 && plan.AfterRca<=155 && plan.VanillaAfter>155,
                    "actual relief for "+kind+" weighted="+(selection!=null));
                check(model.EstimateForAllocation(plan.After,out ranking)==plan.AfterRca && ranking>0 &&
                    plan.After[24]==100 && plan.After[25]==100,"whole and fractional budget agree");
                AttributeOptimizer.Validate(plan);
            }
            using(var dialog=new AttributeOptimizationDialog(f.Player,frame,options,AttributeOptimizationMode.Preserve,155))
            {
                var toggle=(CheckBox)dialog.Controls.Find("UseDetectedPatch",true).Single();
                check(toggle.Enabled && toggle.Checked && dialog.Plan.BeforeRca==143,"automatic patch selection");
                dialog.ShowPatchPage();
                var report=dialog.Controls.Find("PositionFreeReport",true).Single().Text;
                check(report.Contains("已自动核对") && report.Contains("原版推荐能力") && report.Contains("可用 12") &&
                    dialog.Controls.Find("DetectPositionFree",true).Length==1,"local preview explains native UI and actual budget "+report);
                toggle.Checked=false;check(dialog.Plan.BeforeRca==183 && !dialog.Plan.CanApply,"manual vanilla fallback");
                toggle.Checked=true;check(dialog.Plan.BeforeRca==143,"restore live plan");
            }
            var focused=options.CreateState(frame.Positions,attrs,140).WithBudget(frame);
            var estimate=focused.AllocateForGrowth(attrs,155,180);
            check(estimate.RawAdded>0 && estimate.RecommendationBefore==143 && estimate.RecommendationAfter<=155,"role growth respects relief budget");
            var custom=new GrowthOptions{Mode=GrowthMode.SelectedAttributes,Attributes=new[]{2,34},LimitUnselected=true};
            var manual=custom.CreateState(frame.Positions,attrs,140).WithBudget(frame);
            var specific=manual.AllocateForGrowth(attrs,155,180);
            check(specific.RawAdded>0 && Enumerable.Range(0,54).All(i=>i==2 || i==34 || specific.After[i]==attrs[i]),"selected growth scope remains strict");
            var result=AttributeOptimizer.Create(frame,options,AttributeOptimizationMode.Preserve,155);
            current=false;
            bool rejected=false;
            try{frame.PlanOptimization(result);}catch(InvalidOperationException){rejected=true;}
            check(rejected && frame.Edits.Count==0,"stale patch blocks edits before application");
            current=true;frame.PlanOptimization(result);
            string error,original=f.Digest();
            check(f.Apply(frame,out error) && f.Capture().Ca==155,"relief budget grouped edits");
            var changed=f.Capture();
            var switched=focused.WithBudget(changed);
            check(switched.BillingCap==0 && switched.AllocateForGrowth(changed.Attributes,156,180).RawAdded==0,"scope loss cannot spend old relief");
            changed.Billing=billing;
            var back=switched.WithBudget(changed).AllocateForGrowth(changed.Attributes,156,180);
            check(back.RecommendationLimit<=result.AfterRca+1,"switching cannot reissue previous gains");
            check(GrowthUndo.Apply(f.Read,f.Write,f.Log(frame),out error) && f.Digest()==original,"patch undo restores all bytes");
        }
    }
}
