// Modified build notice: FM27E0-CAgrowth v1.1.20; changes dated 2026-11-18.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;

namespace Fm24Editor
{
    static class NativeEngineTests
    {
        sealed class Fixture
        {
            public const ulong Module=0x140000000,Obj=0x20000,Person=Obj+0x288,Team=0x30000,ClubAt=0x40000,Finance=0x50000,Data=0x60000,Nation=0x70000,Contract=0x80000,Retire=0x90000,Medical=0xA0000,InjuryList=0xB0000,Record=0xC0000,InjuryType=0xD0000,DateManager=0xE0000;
            public readonly Dictionary<ulong,byte> Bytes=new Dictionary<ulong,byte>();
            public readonly NativeEngineLayout Layout;
            public readonly Player Player=new Player{Person=Person,Uid=123,Name="Offline update fixture"};
            public readonly Club Club=new Club{Addr=ClubAt,Data=Data,Finance=Finance,Team=Team,Name="Offline update club"};
            public int Writes;
            public Fixture(NativeEngineLayout layout)
            {
                Layout=layout;foreach(var sig in layout.Signatures)Put(Module+sig.Rva,sig.Bytes);
                if(layout.PeTimestamp!=0)
                {
                    Put(Module,new byte[0x40]);Put(Module,new byte[]{0x4D,0x5A});I(Module+0x3C,0x100);
                    Put(Module+0x100,new byte[84]);I(Module+0x100,0x4550);
                    Put(Module+0x104,BitConverter.GetBytes((ushort)0x8664));
                    Put(Module+0x108,BitConverter.GetBytes(layout.PeTimestamp));
                    Put(Module+0x118,BitConverter.GetBytes((ushort)0x20B));I(Module+0x150,(int)layout.ImageSize);
                }
                Put(Obj,new byte[0x400]);Q(Obj,Module+layout.Player);Q(Person,Module+layout.Person);I(Person+8,42);I(Person+12,123);
                Q(Obj+0x130,Team);Put(Team,new byte[0x100]);Q(Team,Module+layout.Team);Q(Team+0x30,ClubAt);I(Team+0x28,0);Put(Team+0x2C,new byte[]{100});
                Put(ClubAt,new byte[0x180]);Q(ClubAt,Module+layout.Club);I(ClubAt+12,456);Q(ClubAt+0x150,Finance);Q(ClubAt+0x100,Data);Q(ClubAt+0xD8,Nation);
                Put(Finance,new byte[0x900]);Q(Finance,Module+layout.Finance);Put(Finance+0x10,BitConverter.GetBytes(-1f));
                Put(Data,new byte[0x200]);I(Data+0xC0,100);foreach(ulong offset in new ulong[]{0x120,0x12B,0x12C,0x12D})Put(Data+offset,new byte[]{10});Put(Finance+layout.CorporateFacility,new byte[]{10});
                Put(Nation,new byte[0x180]);Q(Nation,Module+layout.Nation);I(Nation+12,776);
                Put(Contract,new byte[0x70]);Q(Obj+0x330,Contract);Q(Contract,Module+layout.Contract);Q(Contract+8,Person);Q(Contract+0x10,Team);Put(Contract+0x5D,new byte[]{7});
                Put(Obj+0x25C,BitConverter.GetBytes((ushort)9999));Put(Obj+0x258,BitConverter.GetBytes((ushort)8000));Put(Obj+0x25A,BitConverter.GetBytes((short)200));Put(Obj+0x26C,new byte[]{15});
                Q(Obj+0xF8,Medical);Q(Medical,InjuryList);Q(Medical+8,InjuryList+8);Q(Medical+16,InjuryList+8);Q(InjuryList,Record);Put(Record,new byte[0x38]);Q(Record+8,InjuryType);Q(InjuryType,Module+layout.Injury);Put(Record+0x20,BitConverter.GetBytes((2026u<<16)|194u));
                if(layout.DirectDate!=0)Put(Module+layout.DirectDate,BitConverter.GetBytes((2026u<<16)|234u));
                else{Q(Module+layout.DateRoot,DateManager);Q(DateManager,Module+layout.DateType);Put(DateManager+0x7DC,BitConverter.GetBytes((2026u<<16)|234u));}
                if(layout.RetirementRoot!=0)
                {
                    Put(Retire,new byte[0x118]);Q(Module+layout.RetirementRoot,Retire);Q(Retire,Module+layout.RetirementType);
                    ulong second=layout.RetirementSecondary==0?layout.RetirementType+24:layout.RetirementSecondary;
                    Q(Retire+8,Module+second);
                    if(layout.RetirementSecondary==0)
                    {
                        Rtti(layout.RetirementType,0x44000,0,0x50000);
                        Rtti(second,0x44020,8,0x50000);
                    }
                }
                if(layout.GameUiRoot!=0)
                {
                    ulong ui=0xAA000;
                    Q(Module+layout.GameUiRoot,ui);Q(ui,Module+layout.GameUiType);Q(ui+0x100,3);
                }
                Put(Person+0x18,new byte[]{0xA5}); // Residual announcement, other flags must remain intact.
                ulong registry=0xF0000;Q(Obj+0x300,registry);Put(registry,new byte[24]);Put(Obj+0x278,new byte[]{0xAD});
            }
            public void Rtti(ulong type,int rva,int offset,int descriptor)
            {
                Q(Module+type-8,Module+(ulong)rva);
                Put(Module+(ulong)rva,new byte[24]);
                I(Module+(ulong)rva,1);I(Module+(ulong)rva+4,offset);
                I(Module+(ulong)rva+12,descriptor);I(Module+(ulong)rva+20,rva);
            }
            public void Put(ulong at,byte[] bytes){for(int i=0;i<bytes.Length;i++)Bytes[at+(ulong)i]=bytes[i];}
            public void Q(ulong at,ulong value){Put(at,BitConverter.GetBytes(value));}
            public void I(ulong at,int value){Put(at,BitConverter.GetBytes(value));}
            public byte[] Read(ulong at,int count){var result=new byte[count];for(int i=0;i<count;i++)if(!Bytes.TryGetValue(at+(ulong)i,out result[i]))return null;return result;}
            public bool Write(ulong at,byte[] bytes){Writes++;Put(at,bytes);return true;}
            public FacilityLayout Facilities(){return new FacilityLayout(Read,Layout.Version,Module,Layout.ImageSize,true,true,Layout.Club,Layout.Finance,0x100,0x150,new ulong[]{0x120,0x12B,0x12C,0x12D,0},new ulong[]{0,0,0,0,Layout.CorporateFacility});}
        }
        static bool Reject(Action action){try{action();return false;}catch{return true;}}

        static void FinanceCalibrationCases(Action<bool,string> check)
        {
            var layout=NativeEngineLayout.Steam2711;
            var data=new Fixture(layout);
            ulong module=Fixture.Module,full=module+layout.Finance,compact=module+layout.CompactFinance;
            const ulong legacyRva=0x4CF1A08,staleRva=0x4CF0CC8;
            ulong legacy=module+legacyRva;
            var originalFinOffsets=new ulong[]{0,0,0x8A6,0x8A7,0x8A9};
            FmLayout.FacilityFin=originalFinOffsets;
            FmLayout.FinTicketPrice=0x864;
            FmProcess.FinanceVtRva=staleRva;
            FmProcess.CompactFinanceVtRva=0;

            data.Rtti(layout.Finance,0x72000,0,0x73000);
            data.Rtti(layout.CompactFinance,0x72020,0,0x73080);
            data.Rtti(legacyRva,0x72040,0,0x73100);
            var fullName=Encoding.ASCII.GetBytes(".?AVCLUB_FINANCE@db@@\0");
            data.Put(module+0x73010,fullName);
            data.Put(module+0x73090,Encoding.ASCII.GetBytes(".?AVCLUB_FINANCE_BASE@db@@\0"));
            data.Put(module+0x73110,fullName);
            data.Q(full+0x98,module+0x80000);
            data.Q(full+0x148,module+0x80100);
            data.Q(full+0x498,module+0x80120);
            data.Put(module+0x80000,new byte[96]);
            data.Put(module+0x80000,new byte[]{0x41,0x57,0x41,0x56});
            data.Put(module+0x80020,new byte[]{0x8B,0x81,0xC4,0x07,0,0});
            var wageGetter=new byte[]{0x8B,0x81,0x08,0x08,0,0,0xC3};
            data.Put(module+0x80100,wageGetter);
            data.Put(module+0x80120,new byte[]{0x0F,0xB6,0x81,0xAD,0x08,0,0,0xC3});

            Func<ulong,int,ulong,ulong[]> objects=(start,count,table)=>
                Enumerable.Range(0,count).Select(i=>
                {
                    ulong at=start+(ulong)i*0x1000;
                    data.Q(at,table);
                    // Compact objects can coincidentally satisfy the older numeric check.
                    foreach(ulong offset in originalFinOffsets.Where(o=>o!=0))
                        data.Put(at+offset,new byte[]{(byte)(table==full?0:10)});
                    return at;
                }).ToArray();
            var fullObjects=objects(0x200000,6,full);
            var compactObjects=objects(0x300000,12,compact);
            var legacyObjects=objects(0x400000,6,legacy);
            var corrupt=(byte[])layout.Signatures[0].Bytes.Clone();
            corrupt[0]^=1;
            data.Put(module+layout.Signatures[0].Rva,corrupt);
            var report=new List<string>();
            using(var fm=new FmProcess{Base=module,Version=layout.Version,ImageSize=layout.ImageSize})
            {
                check(!CurrentBuildProfile.Supported(layout.Version,layout.ImageSize,data.Read,module),
                    "wrong Steam 27.1.1 native proof selects the generic calibration path");
                Calibration.RecoverClubFinance(fm,data.Read,fullObjects.Take(4).Concat(compactObjects),report);
                check(FmProcess.FinanceVtRva==staleRva && FmProcess.CompactFinanceVtRva==layout.CompactFinance,
                    "four full votes are insufficient even with a majority of compact objects");
                check(FmLayout.FinTicketPrice==0x864 && FmLayout.FacilityFin.SequenceEqual(originalFinOffsets),
                    "failed calibration does not change facility or ticket fields");

                Calibration.RecoverClubFinance(fm,data.Read,fullObjects.Take(5).Concat(compactObjects),report);
                check(FmProcess.FinanceVtRva==layout.Finance && FmProcess.CompactFinanceVtRva==layout.CompactFinance,
                    "generic calibration recovers the full 27.1.1 type without using compact votes");
                check(FmLayout.FacilityFin.SequenceEqual(new ulong[]{0,0,0,0,0x8AD}) && FmLayout.FinTicketPrice==0x10,
                    "current layout getters select the established facility and ticket fields");

                data.Q(Fixture.ClubAt+0xC0,Fixture.Data);
                var catalog=new ClubCatalogReader(data.Read,a=>a==Fixture.Data?"Fixture club":null,module,FmProcess.CompactFinanceVtRva);
                check(catalog.Read(new[]{Fixture.ClubAt},CancellationToken.None).Single().HasFullFinance,
                    "the calibrated full type reaches the existing club catalog finance pool");
                var ticket=CurrentTicketSnapshot.Capture(data.Read,module,data.Club,FmProcess.ClubVtRva,FmProcess.FinanceVtRva);
                check(ticket.Price==-1 && ticket.Plan(null,20).Count==1,
                    "verified generic finance uses the existing guarded unset ticket price path");
                data.Put(Fixture.Finance+0x10,BitConverter.GetBytes(float.PositiveInfinity));
                check(Reject(()=>CurrentTicketSnapshot.Capture(data.Read,module,data.Club,FmProcess.ClubVtRva,FmProcess.FinanceVtRva)),
                    "the generic ticket snapshot retains its value checks");
                data.Put(Fixture.Finance+0x10,BitConverter.GetBytes(-1f));
                data.Q(Fixture.Finance,compact);
                var light=catalog.Read(new[]{Fixture.ClubAt},CancellationToken.None).Single();
                check(light.CompactFinance && !light.HasFullFinance &&
                    Reject(()=>CurrentTicketSnapshot.Capture(data.Read,module,data.Club,FmProcess.ClubVtRva,FmProcess.FinanceVtRva)),
                    "the generic catalog and guarded ticket paths keep compact finance read-only");
                FmProcess.FinanceVtRva=layout.CompactFinance;
                var overlapping=new ClubCatalogReader(data.Read,a=>a==Fixture.Data?"Fixture club":null,module,FmProcess.CompactFinanceVtRva);
                check(!overlapping.Read(new[]{Fixture.ClubAt},CancellationToken.None).Single().HasFullFinance,
                    "a stale full type that overlaps the compact type cannot make a compact club editable");
                Calibration.RecoverClubFinance(fm,data.Read,compactObjects.Take(4),report);
                check(FmProcess.FinanceVtRva==0,"a verified compact type is never retained as the full type on failed recovery");

                FmProcess.FinanceVtRva=staleRva;
                FmLayout.FacilityFin=originalFinOffsets;
                FmLayout.FinTicketPrice=0x864;
                Calibration.RecoverClubFinance(fm,data.Read,legacyObjects.Take(5).Concat(fullObjects.Take(4)),report);
                check(FmProcess.FinanceVtRva==staleRva,"five votes below sixty percent remain ambiguous");
                Calibration.RecoverClubFinance(fm,data.Read,legacyObjects.Concat(fullObjects.Take(4)),report);
                check(FmProcess.FinanceVtRva==legacyRva && FmLayout.FacilityFin.SequenceEqual(originalFinOffsets) &&
                    FmLayout.FinTicketPrice==0x864,"legacy finance can still win at sixty percent using the old verified fields");

                data.Put(module+0x80100,new byte[wageGetter.Length]);
                foreach(var at in fullObjects)
                    foreach(ulong offset in originalFinOffsets.Where(o=>o!=0))data.Put(at+offset,new byte[]{10});
                FmProcess.FinanceVtRva=staleRva;
                Calibration.RecoverClubFinance(fm,data.Read,fullObjects,report);
                check(FmProcess.FinanceVtRva==staleRva,"a partial current-layout proof cannot use incidental legacy facility values");
                data.Put(module+0x80100,wageGetter);
                data.I(module+0x72000+20,0x72100);
                Calibration.RecoverClubFinance(fm,data.Read,fullObjects,report);
                check(FmProcess.FinanceVtRva==staleRva,"a finance vtable with invalid RTTI self-reference cannot vote");
            }
        }

        static void CheckGamePass2711(Action<bool,string> check)
        {
            var xbox=NativeEngineLayout.GamePass2711;
            var steam=NativeEngineLayout.Steam2711;
            var data=new Fixture(xbox);
            var steamData=new Fixture(steam);
            check(xbox.Version=="27.1.1+2511875" && xbox.ImageSize==0x17624000 && xbox.PeTimestamp==0x6AFF583B &&
                xbox.Signatures.Length==0 && xbox.NonEuCheck==0,"Xbox 27.1.1 has its published PE fingerprint and no native instruction proof");
            var headerReads=new List<ulong>();
            check(CurrentBuildProfile.Supported(xbox.Version,xbox.ImageSize,(a,n)=>{headerReads.Add(a);return data.Read(a,n);},Fixture.Module) &&
                headerReads.SequenceEqual(new[]{Fixture.Module,Fixture.Module+0x100}),"the Xbox profile verifies only the PE headers");
            check(!CurrentBuildProfile.Supported(steam.Version,steam.ImageSize,data.Read,Fixture.Module) &&
                !CurrentBuildProfile.Supported(xbox.Version,xbox.ImageSize,steamData.Read,Fixture.Module),
                "the same version text cannot cause the Xbox and Steam fingerprints to cross");
            data.Put(Fixture.Module+0x104,BitConverter.GetBytes((ushort)0x14C));
            check(!CurrentBuildProfile.Supported(xbox.Version,xbox.ImageSize,data.Read,Fixture.Module),"Xbox PE verification rejects the wrong architecture");
            data.Put(Fixture.Module+0x104,BitConverter.GetBytes((ushort)0x8664));
            check(!CurrentBuildProfile.Supported(xbox.Version,xbox.ImageSize,(a,n)=>a==Fixture.Module+0x100?new byte[n-1]:data.Read(a,n),Fixture.Module),
                "Xbox PE verification rejects an incomplete PE header");

            CurrentBuildProfile.Apply(xbox);
            check(FmProcess.PersonVtRva==0x4A93638 && FmProcess.PlayerCoachVtRva==0x4C9D038 &&
                FmProcess.StaffVtRva==0x4AF2318 && FmProcess.ManagerVtRva==0x4A45238 &&
                FmProcess.ContractVtRva==0x4895AB8 && FmProcess.LoanContractVtRva==0x4B28708,
                "Xbox publishes independent scanner classes for all people and contracts");
            check(FmProcess.ClubVtRva==0x4A5C628 && FmProcess.TeamVtRva==0x4A61288 && FmProcess.StadiumVtRva==0x4B45F38 &&
                FmProcess.FinanceVtRva==0x4A6E7B8 && xbox.CompactFinance==0x4A6E2E8,"Xbox club and separate full/compact finance classes match the profile");
            check(FmProcess.CompetitionVtRva==0x4A60638 && FmProcess.StageVtRva==0x4A60638 &&
                FmProcess.CompRulesVtRva==0x4A61F58 && FmProcess.SeasonVtRva==0x4B2BF88 &&
                FmProcess.SeasonStageVtRva==0x4B2E1E8,"Xbox competition, rules holder and season objects reach the existing prize scan");
            check(FmLayout.StatusBeforePerson.SequenceEqual(new ulong[]{0x2C,0x30,0x1C}) &&
                FmLayout.StatusSize.SequenceEqual(new[]{2,2,1}) && new[]{"status","injury","jaded"}.All(FmLayout.Groups.Contains),
                "Xbox uses the verified-build status widths and maps the three player-status groups");
            check(Enumerable.Range(0,3).Select(i=>StatusValues.Decode(
                data.Read(data.Player.Tail-FmLayout.StatusBeforePerson[i],FmLayout.StatusSize[i]),i)).SequenceEqual(new[]{9999,8000,15}) &&
                BitConverter.ToInt16(data.Read(data.Player.Tail-0x2E,2),0)==200 && FmLayout.JadedRested==0,
                "Xbox status and fatigue samples decode the mapped fields and fatigue can be reset to zero");
            data.Q(Fixture.Obj,Fixture.Module+0x4C9CB08);
            const ulong coachPerson=Fixture.Person+0xF8;
            data.Q(coachPerson,Fixture.Module+0x4C9D038);data.I(coachPerson+12,data.Player.Uid);
            var coach=new Player{Person=coachPerson,Extra=0xF8,Uid=data.Player.Uid};
            check(CurrentFieldSnapshot.Player(new EligibilityReader(data.Read),Fixture.Module,coach)==Fixture.Obj,
                "Xbox player-coaches use both mapped subobject types");
            data.Q(Fixture.Obj,Fixture.Module+xbox.Player);data.Q(Fixture.Person,Fixture.Module+xbox.Person);

            const ulong parent=0xF1000,parentClub=0xF2000,holder=0xF3000,loan=0xF4000;
            data.Q(parent,Fixture.Module+xbox.Team);data.Q(parent+0x30,parentClub);data.Q(parentClub,Fixture.Module+xbox.Club);
            data.Q(Fixture.Contract+0x10,parent);data.Q(Fixture.Obj+0x338,holder);data.Q(holder,loan);
            data.Q(loan,Fixture.Module+0x4B28708);data.Q(loan+8,Fixture.Person);data.Q(loan+0x10,Fixture.Team);
            data.Put(loan+0x5D,new byte[]{23});
            var shirt=CurrentShirtSnapshot.Capture(data.Read,Fixture.Module,data.Player);
            check(shirt.Loan && shirt.Number==23 && shirt.Plan(25).Single().Address==loan+0x5D,
                "Xbox shirt changes target the verified loan contract's number");
            data.Q(loan,Fixture.Module+steam.Loan);
            check(Reject(()=>CurrentShirtSnapshot.Capture(data.Read,Fixture.Module,data.Player)),
                "the Xbox loan validator rejects the Steam loan type");

            var facilities=new ClubFacilitySnapshot(data.Read,data.Facilities(),data.Club);
            check(facilities.Layout.VerifiedBuild && !facilities.Layout.VerifyPerField &&
                facilities.Layout.FinanceOffsets.SequenceEqual(new ulong[]{0,0,0,0,0x8AD}),
                "Xbox proves its facility layout and retains the overall coverage requirement");
            var coverage=new FacilityCoverage();
            for(int i=0;i<19;i++)coverage.Add(facilities);
            data.Put(Fixture.Finance+0x8AD,new byte[]{0});
            data.Put(Fixture.Finance+0x8A9,new byte[]{15});
            var partial=new ClubFacilitySnapshot(data.Read,data.Facilities(),data.Club);
            check(partial.Fields[4].Status==FacilityStatus.Zero && partial.Fields.Take(4).All(f=>f.Editable),
                "only the full-finance corporate offset is accepted for the fifth facility");
            coverage.Add(partial);
            check(coverage.Complete==19 && coverage.Clubs==20 && coverage.CanEnable(facilities.Layout),
                "exactly 95 percent complete Xbox facility records unlock the group");
            coverage.Add(partial);
            check(!coverage.CanEnable(facilities.Layout) && coverage.BlockedReason(facilities.Layout).Contains("95%") &&
                coverage.Report(facilities.Layout).First().StartsWith("检查失败："),"partial fields cannot bypass the Xbox 95 percent threshold");
            check(coverage.CanEnable(steamData.Facilities()),"the same partial coverage still uses Steam's existing per-field rule");
        }

        static void CheckSteam272(Action<bool,string> check)
        {
            var layout=NativeEngineLayout.Steam272;
            var data=new Fixture(layout);
            var previous=new Fixture(NativeEngineLayout.Steam2711);
            check(layout.Version=="27.2.0+2531741" && layout.ImageSize==0x17FCC000 && layout.PeTimestamp==0x6B132166 &&
                layout.Signatures.Length==5,"Steam 27.2.0 uses its measured PE identity and five native checks");
            check(!CurrentBuildProfile.Supported(layout.Version,layout.ImageSize,previous.Read,Fixture.Module) &&
                !CurrentBuildProfile.Supported(previous.Layout.Version,previous.Layout.ImageSize,data.Read,Fixture.Module),
                "Steam 27.2.0 and 27.1.1 cannot borrow each other's layout");

            CurrentBuildProfile.Apply(layout);
            check(FmLayout.Groups.Contains("status") && FmLayout.Groups.Contains("injury") && FmLayout.Groups.Contains("jaded"),
                "Steam 27.2.0 maps condition, injury and fatigue for the existing safety checks");
            CheckSteam272Retirement(check,layout);
            var status=FmLayout.StatusBeforePerson.Select((offset,i)=>
                StatusValues.Decode(data.Read(Fixture.Person-offset,FmLayout.StatusSize[i]),i)).ToArray();
            check(status.SequenceEqual(new[]{9999,8000,15}) && FmLayout.JadedBeforePerson==0x2E &&
                BitConverter.ToInt16(data.Read(Fixture.Person-FmLayout.JadedBeforePerson,2),0)==200 && FmLayout.JadedRested==0,
                "Steam 27.2.0 targets the checked widths and offsets for status and signed fatigue");

            const ulong coachPerson=Fixture.Obj+0x380;
            var coach=new Player{Person=coachPerson,Extra=0xF8,Uid=234};
            data.Q(Fixture.Obj,Fixture.Module+layout.CoachPlayer);
            data.Q(coachPerson,Fixture.Module+layout.Coach);
            data.I(coachPerson+12,coach.Uid);
            var morale=CurrentFieldSnapshot.Capture(data.Read,Fixture.Module,coach,coach.Tail-FmLayout.StatusBeforePerson[2],1);
            check(morale.Address==Fixture.Obj+0x26C && morale.Before[0]==15 &&
                CurrentInjurySnapshot.Capture(data.Read,Fixture.Module,coach).Count==1,
                "dual-role players use the same player status and injury fields with their own person identity");
            check(layout.PlayerDirectory==0x58D86C8 && layout.GameUiRoot==0x58C8870 &&
                layout.ReadSaveLoads(data.Read,Fixture.Module)==3,"Steam 27.2.0 selects the loaded roster directory and save marker");
            data.Q(0xAA000,Fixture.Module+previous.Layout.GameUiType);
            check(!layout.ReadSaveLoads(data.Read,Fixture.Module).HasValue,"a foreign game UI type cannot establish the save identity");

            var facilities=data.Facilities();
            var valid=new ClubFacilitySnapshot(data.Read,facilities,data.Club);
            var coverage=new FacilityCoverage();
            for(int i=0;i<19;i++)coverage.Add(valid);
            data.Put(Fixture.Finance+layout.CorporateFacility,new byte[]{0});
            var incomplete=new ClubFacilitySnapshot(data.Read,facilities,data.Club);
            coverage.Add(incomplete);
            check(facilities.VerifiedBuild && !facilities.VerifyPerField && coverage.CanEnable(facilities) && !incomplete.Fields[4].Editable,
                "Steam 27.2.0 requires 95 percent complete facility records and rejects an unset individual field");
            coverage.Add(incomplete);
            check(!coverage.CanEnable(facilities),"Steam 27.2.0 keeps the full facility group read-only below 95 percent");
        }

        static void CheckFacilityCategories(Action<bool,string> check,NativeEngineLayout native)
        {
            var data=new Fixture(native);
            data.Club.Uid=456;
            var layout=data.Facilities();
            Func<byte,byte,ClubFacilitySnapshot> capture=(training,youth)=>{
                data.Put(Fixture.Data+0x120,new[]{training});
                data.Put(Fixture.Data+0x12B,new[]{youth});
                return new ClubFacilitySnapshot(data.Read,layout,data.Club);
            };
            var valid=capture(10,10);
            var both=capture(0,255);
            var trainingOnly=capture(0,10);
            var youthOnly=capture(10,255);
            // The report has no category counts. Both distributions reproduce its exact totals.
            var spread=new FacilityCoverage();
            var concentrated=new FacilityCoverage();
            for(int i=0;i<1689;i++)
            {
                spread.Add(i<1600?valid:i<1633?both:i<1684?trainingOnly:youthOnly);
                concentrated.Add(i<1600?valid:i<1633?both:trainingOnly);
            }
            check(spread.Complete==1600 && spread.Clubs==1689 && spread.Valid==8323 &&
                concentrated.Complete==1600 && concentrated.Valid==8323,"two reproductions of 8323/8445, 1600/1689");
            if(native==NativeEngineLayout.GamePass2711)
            {
                check(!spread.CanEnable(layout) && !concentrated.CanEnable(layout),"Game Pass retains complete-club gate for large samples");
                return;
            }
            check(spread.Accepted(layout)==8323 && spread.BlockFor(layout,0)==null &&
                spread.Report(layout)[1].Contains("1,605"),"1605/1689 passes the per-category gate");
            check(concentrated.Accepted(layout)==6723 && concentrated.BlockFor(layout,0).Contains("95%") &&
                concentrated.BlockFor(layout,1)==null,"one failing category does not disable the other four");
            var prior=Safety.Off;string previousNote=Safety.FacilityNote;
            try
            {
                Safety.Off=new Dictionary<string,string>();
                var report=new List<string>();
                Safety.AssessFacilities(report,concentrated,layout);
                check(Safety.On("facilities") && Safety.FacilityNote.Contains("1,722 项只读") &&
                    report[1].Contains("训练设施 1,600 家，整类只读"),"attachment distinguishes raw validity from usable fields");
                Safety.Off["core"]="fixture";
                Safety.AssessFacilities(report,spread,layout);
                check(!Safety.On("facilities") && Safety.FacilityNote=="","category checks respect core refusals");
                Safety.Off=new Dictionary<string,string>{{"facilities","fixture"}};
                Safety.AssessFacilities(report,spread,layout);
                check(!Safety.On("facilities") && Safety.Off["facilities"]=="fixture","explicit refusals are final");
            }
            finally{Safety.Off=prior;Safety.FacilityNote=previousNote;}
            var partial=new ClubFacilitySnapshot(data.Read,layout,data.Club,concentrated);
            check(partial.Fields[0].Value==10 && !partial.Fields[0].Editable &&
                partial.Fields[1].Status==FacilityStatus.OutOfRange && partial.Fields.Skip(2).All(f=>f.Editable),
                "category failures and individual invalid bytes have independent read-only reasons");
            check(Reject(()=>partial.Plan(new Dictionary<int,int>{{0,15}})) &&
                Reject(()=>partial.Plan(new Dictionary<int,int>{{1,15}})) && data.Writes==0,"blocked categories and invalid fields cannot be submitted");
            using(var form=new MainForm(false,false))
            {
                form.BindFacilityEditors(partial,true,"");
                var status=form.Controls.Find("FacilityStatus0",true).Single();
                var input=status.Parent.Controls.OfType<System.Windows.Forms.NumericUpDown>().Single();
                check(!input.Enabled && input.Value==10 && status.Text.Contains("95%") &&
                    form.Controls.Find("FacilityStatus1",true).Single().Text.Contains("255") &&
                    form.Controls.Find("FacilityStatus2",true).Single().Text=="已核对","UI distinguishes category and club-level blocks");
            }
            string error;
            var batch=partial.Plan(new Dictionary<int,int>{{2,15}});
            check(batch.Apply(data.Read,data.Write,()=>true,out error) && data.Writes==1 &&
                data.Bytes[Fixture.Data+0x12C]==15 && data.Bytes[Fixture.Data+0x12B]==255,
                "an independently valid field applies without touching invalid items");
            var changes=batch.Edits.Select(e=>new Change{Facility=true,Group=1,Addr=e.Address,Old=e.Before,New=e.After,
                Guard=()=>batch.IdentityMatches(data.Read)}).ToList();
            check(FacilityTransactions.Undo(data.Read,data.Write,changes,out error) &&
                data.Bytes[Fixture.Data+0x12C]==10,"the allowed field can be undone");
            data.Club.Uid++;
            check(new ClubFacilitySnapshot(data.Read,layout,data.Club,spread).Fields.All(f=>!f.Editable),"stale directory UID fails before preview");
            data.Club.Uid--;
            var boundary=new FacilityCoverage();
            for(int i=0;i<99;i++)boundary.Add(i<93?valid:trainingOnly);
            check(!boundary.CanEnable(layout),"fewer than 100 clubs cannot use the fallback");
            boundary.Add(valid);
            check(boundary.CanEnable(layout) && boundary.BlockFor(layout,0)!=null,"100 clubs allow only individually verified categories");
            var none=new FacilityCoverage();
            data.Q(Fixture.ClubAt,0);
            var broken=capture(10,10);
            for(int i=0;i<100;i++)none.Add(i<94?valid:broken);
            check(!none.CanEnable(layout),"no category at 95 percent stays fully read only");
            data.Put(Fixture.Module+native.Signatures.First().Rva,new byte[]{(byte)(native.Signatures.First().Bytes[0]^1)});
            var stale=data.Facilities();
            check(stale.ProofFailed && !spread.CanEnable(stale) && spread.BlockFor(stale,0)!=null,"invalidated layout cannot use a previously accepted sample");
        }

        static void CheckSteam2721(Action<bool,string> check)
        {
            var layout=NativeEngineLayout.Steam2721;
            var data=new Fixture(layout);
            var old=new Fixture(NativeEngineLayout.Steam272);
            check(layout.Version=="27.2.1+2536568" && layout.Channel=="Steam" &&
                layout.ImageSize==0x188FF000 && layout.PeTimestamp==0x6B1BD38E &&
                layout.Signatures.Select(s=>s.Rva).SequenceEqual(new ulong[]{0x16B992B,0x241055,0xC41B85,0x16885C9,0x14BA410}),
                "Steam 27.2.1 has a separate measured build and five anchors");
            check(!CurrentBuildProfile.Supported(layout.Version,layout.ImageSize,old.Read,Fixture.Module) &&
                !CurrentBuildProfile.Supported(old.Layout.Version,old.Layout.ImageSize,data.Read,Fixture.Module) &&
                NativeEngineLayout.For(old.Layout.Version,layout.ImageSize)==null &&
                NativeEngineLayout.For(layout.Version,old.Layout.ImageSize)==null,
                "Steam 27.2.0 and 27.2.1 cannot use each other's profiles");
            check(layout.DirectDate==0x5884560 && layout.RetirementRoot==0x58CD820 &&
                layout.Signatures[1].Rva+7+BitConverter.ToUInt32(layout.Signatures[1].Bytes,3)==layout.DirectDate &&
                layout.Signatures[2].Rva+7+BitConverter.ToUInt32(layout.Signatures[2].Bytes,3)==layout.RetirementRoot,
                "date and retirement instruction operands resolve to the selected roots");
            CurrentBuildProfile.Apply(layout);
            check(layout.PlayerDirectory==0x58D96C8 && layout.GameUiRoot==0x58C9870 && layout.GameUiType==0x4C96F48 &&
                layout.Player==0x4EE6638 && layout.Person==0x4EE6B68 && layout.CoachPlayer==0x5142848 && layout.Coach==0x5142D78,
                "the roster and save identity use the two observed player types");
            check(FmLayout.Groups.Contains("status") && FmLayout.Groups.Contains("injury") && FmLayout.Groups.Contains("jaded") &&
                layout.Injury==0x4E4F208 && FmLayout.JadedBeforePerson==0x2E && FmLayout.JadedRested==0 &&
                FmLayout.StatusBeforePerson.Select((offset,i)=>StatusValues.Decode(data.Read(Fixture.Person-offset,FmLayout.StatusSize[i]),i))
                    .SequenceEqual(new[]{9999,8000,15}),"27.2.1 maps all status fields before safety sampling");
            var facilities=data.Facilities();
            var valid=new ClubFacilitySnapshot(data.Read,facilities,data.Club);
            var coverage=new FacilityCoverage();
            for(int i=0;i<19;i++)coverage.Add(valid);
            data.Put(Fixture.Finance+layout.CorporateFacility,new byte[]{0});
            var incomplete=new ClubFacilitySnapshot(data.Read,facilities,data.Club);
            coverage.Add(incomplete);
            check(!facilities.VerifyPerField && coverage.CanEnable(facilities) && !incomplete.Fields[4].Editable,
                "27.2.1 keeps invalid facilities read-only at 95 percent");
            coverage.Add(incomplete);
            check(!coverage.CanEnable(facilities),"27.2.1 blocks facilities below 95 percent");
            CheckSteam272Retirement(check,layout);
        }

        static RetirementRecord RetirementEntry(ulong address,int personIndex,DateTime date,byte marker)
        {
            var raw=new byte[24];
            BitConverter.GetBytes(personIndex).CopyTo(raw,0);
            foreach(int offset in new[]{8,12,16})
                BitConverter.GetBytes(((uint)date.Year<<16)|0x3600u|(uint)date.DayOfYear).CopyTo(raw,offset);
            raw[20]=0x10;raw[22]=marker;
            return new RetirementRecord{Address=address,PersonIndex=personIndex,Raw=raw};
        }

        static void PutRetirements(Fixture data,ulong dateHeader,ulong personHeader,ulong dates,ulong people,params RetirementRecord[] records)
        {
            ulong count=(ulong)records.Length;
            data.Q(dateHeader,dates);data.Q(dateHeader+8,dates+8*count);data.Q(dateHeader+16,dates+8*(count+1));
            data.Q(personHeader,people);data.Q(personHeader+8,people+16*count);data.Q(personHeader+16,people+16*(count+1));
            for(int i=0;i<records.Length;i++)
            {
                data.Put(records[i].Address,records[i].Raw);
                data.Q(dates+(ulong)i*8,records[i].Address);
            }
            var sorted=records.OrderBy(r=>r.PersonIndex).ToArray();
            for(int i=0;i<sorted.Length;i++)
            {
                ulong row=people+(ulong)i*16;
                data.I(row,sorted[i].PersonIndex);data.I(row+4,0);data.Q(row+8,sorted[i].Address);
            }
        }

        static void CheckSteam272Retirement(Action<bool,string> check,NativeEngineLayout layout)
        {
            var data=new Fixture(layout);
            int gap;
            ulong manager=CurrentBuildProfile.RetirementManager(data.Read,Fixture.Module,out gap);
            check(manager==Fixture.Retire && gap==24 && layout.RetirementHasSecondPair,
                layout.Version+" activates the verified manager and both retirement index pairs");
            var first=RetirementEntry(0x110000,42,new DateTime(2027,6,30),1);
            var later=RetirementEntry(0x111000,52,new DateTime(2028,6,30),2);
            var coachPlan=RetirementEntry(0x112000,88,new DateTime(2030,1,14),0);
            var earlier=RetirementEntry(0x113000,72,new DateTime(2029,1,17),0);
            const ulong dates=0x120000,people=0x121000,extraDates=0x122000,extraPeople=0x123000,coachPerson=0x140380;
            var coach=new Player{Person=coachPerson,Extra=0xF8,Uid=234};
            data.I(coachPerson+8,88);data.I(coachPerson+12,coach.Uid);data.Put(coachPerson+0x18,new byte[]{0xB5,0x80});
            PutRetirements(data,manager+0x30,manager+0x90,dates,people,first,later);
            PutRetirements(data,manager+0x18,manager+0x78,extraDates,extraPeople,coachPlan,earlier);

            Func<Player,RetirementSnapshot> capture=p=>RetirementSnapshot.Capture(data.Read,manager,Fixture.Module+layout.RetirementType,p,gap,layout.RetirementHasSecondPair);
            var standard=capture(data.Player);
            var extra=capture(coach);
            check(standard.Record.Address==first.Address && extra.Record.Address==coachPlan.Address && extra.Records[1].Date<extra.Record.Date,
                "identity resolves the correct pair even when the second retirement list is unordered");
            check(Reject(()=>RetirementSnapshot.Capture(data.Read,manager,Fixture.Module+layout.RetirementType,data.Player,gap)),
                "older layouts still require their verified record marker");
            check(Reject(()=>standard.Plan(first.Date,null)),"a retirement due today cannot be changed");
            var today=new DateTime(2026,12,22);
            var postponed=new DateTime(2031,2,28);
            var original=data.Bytes.ToDictionary(kv=>kv.Key,kv=>kv.Value);

            var edits=standard.Plan(today,postponed);
            string error;
            check(edits.Count==2 && edits.Any(e=>e.Address==dates) && RetirementBatch.Apply(data.Read,data.Write,edits,()=>true,out error) &&
                capture(data.Player).Records[1].Address==first.Address,"postponing in the ordered pair repositions only the selected record");
            var reverse=edits.AsEnumerable().Reverse().Select(e=>new RetirementWrite{Address=e.Address,Old=e.New,New=e.Old}).ToList();
            check(RetirementBatch.Apply(data.Read,data.Write,reverse,()=>true,out error) && original.All(kv=>data.Bytes[kv.Key]==kv.Value),
                "postponement in the ordered pair can be undone byte for byte");

            edits=extra.Plan(today,postponed);
            check(edits.Count==1 && edits[0].Address==coachPlan.Address+12 &&
                RetirementBatch.Apply(data.Read,data.Write,edits,()=>true,out error) && capture(coach).Record.Date==postponed &&
                data.Read(coachPlan.Address+16,8).SequenceEqual(coachPlan.Raw.Skip(16)) && data.Read(coachPerson+0x18,2).SequenceEqual(new byte[]{0xB5,0x80}),
                "postponing in the unordered pair preserves its pointer order, record metadata and person flags");
            reverse=edits.AsEnumerable().Reverse().Select(e=>new RetirementWrite{Address=e.Address,Old=e.New,New=e.Old}).ToList();
            check(RetirementBatch.Apply(data.Read,data.Write,reverse,()=>true,out error) && original.All(kv=>data.Bytes[kv.Key]==kv.Value),
                "postponement in the unordered pair restores the original data on undo");

            foreach(var subject in new[]{data.Player,coach})
            {
                var snapshot=capture(subject);
                bool second=subject==coach;
                ulong dateEnd=manager+(second?0x20UL:0x38UL),personEnd=manager+(second?0x80UL:0x98UL);
                var untouched=capture(second?data.Player:coach);
                edits=snapshot.Plan(today,null);
                check(edits.Any(e=>e.Address==dateEnd) && edits.Any(e=>e.Address==personEnd) &&
                    RetirementBatch.Apply(data.Read,data.Write,edits,()=>true,out error),
                    "cancelling trims both indexes of the selected retirement pair");
                var cancelled=capture(subject);
                check(cancelled.Record==null && !cancelled.HasAnnouncement && capture(second?data.Player:coach).Record.Address==untouched.Record.Address &&
                    data.Read(coachPerson+0x19,1)[0]==0x80,
                    "cancelling leaves the other retirement pair and unrelated person flags intact");
                reverse=edits.AsEnumerable().Reverse().Select(e=>new RetirementWrite{Address=e.Address,Old=e.New,New=e.Old}).ToList();
                check(RetirementBatch.Apply(data.Read,data.Write,reverse,()=>true,out error) && original.All(kv=>data.Bytes[kv.Key]==kv.Value),
                    "cancelling in either retirement pair can be undone byte for byte");
            }

            data.Q(extraPeople+8,coachPlan.Address);
            check(!standard.StillCurrent(data.Read) && Reject(()=>capture(data.Player)),
                "a contradictory second index blocks editing and orphan repair even for a player in the first pair");
            data.Q(extraPeople+8,earlier.Address);
            data.I(later.Address,88);data.I(people+16,88);
            check(Reject(()=>capture(coach)),"two records for one person are ambiguous and stay read-only");
            data.I(later.Address,52);data.I(people+16,52);
            data.Q(dates,later.Address);data.Q(dates+8,first.Address);
            check(Reject(()=>capture(data.Player)),"bad date ordering is still rejected in the chronological retirement pair");
        }

        public static void Run(Action<bool,string> check)
        {
            var saved=Profile.Fields().ToDictionary(f=>f,f=>f.GetValue(null) is Array?((Array)f.GetValue(null)).Clone():f.GetValue(null));
            var previous=CurrentBuildProfile.Active;
            try
            {
                foreach(var layout in new[]{NativeEngineLayout.Legacy,NativeEngineLayout.Update271,NativeEngineLayout.GamePass271,NativeEngineLayout.Steam2711,NativeEngineLayout.GamePass2711,NativeEngineLayout.Steam272,NativeEngineLayout.Steam2721})
                {
                    var data=new Fixture(layout);CurrentBuildProfile.Apply(layout);
                    check(CurrentBuildProfile.Supported(layout.Version,layout.ImageSize,data.Read,Fixture.Module),"exact engine proof selects "+layout.Version);
                    check(!CurrentBuildProfile.Supported(layout.Version,layout.ImageSize+4096,data.Read,Fixture.Module),"same-version images cannot borrow a measured native layout");
                    check(!CurrentBuildProfile.Supported("27.1.1+future",layout.ImageSize,data.Read,Fixture.Module),"future engines remain unverified");
                    if(layout.PeTimestamp!=0)
                    {
                        data.I(Fixture.Module+0x108,0);
                        check(!CurrentBuildProfile.Supported(layout.Version,layout.ImageSize,data.Read,Fixture.Module),"timestamp-verified builds require their original PE timestamp");
                        data.I(Fixture.Module+0x108,(int)layout.PeTimestamp);
                        data.I(Fixture.Module+0x150,(int)layout.ImageSize+1);
                        check(!CurrentBuildProfile.Supported(layout.Version,layout.ImageSize,data.Read,Fixture.Module),"mismatched PE image size is rejected");
                        data.I(Fixture.Module+0x150,(int)layout.ImageSize);
                        check(!CurrentBuildProfile.Supported(layout.Version,NativeEngineLayout.Update271.ImageSize,data.Read,Fixture.Module),"other builds cannot borrow the Steam 27.1.0 image layout");
                    }
                    if(layout.GameUiRoot!=0)
                    {
                        check(layout.ReadSaveLoads(data.Read,Fixture.Module)==3,"the loaded-save marker is taken from the selected typed game UI");
                        data.Q(0xAA000+0x100,4);
                        check(layout.ReadSaveLoads(data.Read,Fixture.Module)==4,"reloading the game changes the save marker even at the same date");
                    }
                    foreach(var sig in layout.Signatures)
                    {
                        var changed=(byte[])sig.Bytes.Clone();changed[0]^=1;data.Put(Fixture.Module+sig.Rva,changed);
                        check(!CurrentBuildProfile.Supported(layout.Version,layout.ImageSize,data.Read,Fixture.Module),"each independent native anchor is required: "+sig.Rva.ToString("X"));
                        data.Put(Fixture.Module+sig.Rva,sig.Bytes);
                    }
                    check(FmProcess.PersonVtRva==layout.Person && FmProcess.ClubVtRva==layout.Club && FmProcess.FinanceVtRva==layout.Finance && FmProcess.LoanContractVtRva==layout.Loan,"scanner and native editing use one selected build");
                    check(EligibilityLayout.TeamVt==layout.Team && EligibilityLayout.RulesContainerVt==layout.RulesContainer && EligibilityLayout.NonEuCheck==layout.NonEuCheck,"eligibility does not retain the preceding build's classes");
                    ulong today=CurrentBuildProfile.DateAddress(data.Read,Fixture.Module);
                    check(today==(layout.DirectDate!=0?Fixture.Module+layout.DirectDate:Fixture.DateManager+0x7DC) && Birthdays.Decode(BitConverter.ToUInt32(data.Read(today,4),0))==new DateTime(2026,8,22),"date is independent of transfer-listed samples");
                    data.Put(today,new byte[4]);check(CurrentBuildProfile.DateAddress(data.Read,Fixture.Module)==0,"invalid current date never enables retirement or age");data.Put(today,BitConverter.GetBytes((2026u<<16)|234u));
                    int reads=0;check(CurrentBuildProfile.DateAddress((a,n)=>a==today && ++reads>1?BitConverter.GetBytes((2026u<<16)|235u):data.Read(a,n),Fixture.Module)==0,"changing current date fails its complete read-set check");
                    if(layout.RetirementType!=0)
                    {
                        int gap;
                        check(CurrentBuildProfile.RetirementManager(data.Read,Fixture.Module,out gap)==Fixture.Retire,"retirement singleton uses its measured typed root");
                        var retirement=RetirementSnapshot.Capture(data.Read,Fixture.Retire,Fixture.Module+layout.RetirementType,data.Player,gap,layout.RetirementHasSecondPair);
                        check(retirement.HasAnnouncement && retirement.StillCurrent(data.Read),"pending-announcement snapshot accepts the measured secondary type");
                        var repair=retirement.Plan(new DateTime(2026,8,22),null);check(repair.Count==1 && repair[0].New[0]==0xA4,"retirement residual repair clears only the announcement bit");
                        data.Q(Fixture.Retire+8,Fixture.Module+layout.RetirementType+(gap==16?24UL:16UL));
                        check(!retirement.StillCurrent(data.Read) && CurrentBuildProfile.RetirementManager(data.Read,Fixture.Module)==0,"a different build's secondary spacing is rejected");data.Q(Fixture.Retire+8,Fixture.Module+layout.RetirementType+(ulong)gap);
                        if(layout.RetirementSecondary==0)
                        {
                            data.Rtti(layout.RetirementType+(ulong)gap,0x44020,8,0x50010);
                            check(CurrentBuildProfile.RetirementManager(data.Read,Fixture.Module)==0,"Game Pass retirement rejects a different RTTI descriptor with the same spacing");
                            data.Rtti(layout.RetirementType+(ulong)gap,0x44020,8,0x50000);
                        }
                    }
                    check(CurrentFieldSnapshot.Player(new EligibilityReader(data.Read),Fixture.Module,data.Player)==Fixture.Obj,"status ownership resolves the selected player's two types");
                    check(CurrentInjurySnapshot.Capture(data.Read,Fixture.Module,data.Player).Count==1,"medical records require the selected build's injury type");
                    var wrong=layout==NativeEngineLayout.Legacy?NativeEngineLayout.Update271:NativeEngineLayout.Legacy;
                    data.Q(Fixture.InjuryType,Fixture.Module+wrong.Injury);check(Reject(()=>CurrentInjurySnapshot.Capture(data.Read,Fixture.Module,data.Player)),"foreign-build injury types are rejected");data.Q(Fixture.InjuryType,Fixture.Module+layout.Injury);
                    var shirt=CurrentShirtSnapshot.Capture(data.Read,Fixture.Module,data.Player);check(shirt.Number==7 && !shirt.Loan,"own-club shirt numbers use the selected contract type");
                    var ticket=CurrentTicketSnapshot.Capture(data.Read,Fixture.Module,data.Club);check(ticket.SeasonTickets==100 && ticket.Price==-1,"full finance ticket sentinels retain their meaning");
                    data.Q(Fixture.Finance,Fixture.Module+layout.CompactFinance);check(Reject(()=>CurrentTicketSnapshot.Capture(data.Read,Fixture.Module,data.Club)),"compact finance cannot expose full-finance ticket fields");data.Q(Fixture.Finance,Fixture.Module+layout.Finance);
                    var facility=new ClubFacilitySnapshot(data.Read,data.Facilities(),data.Club);check(facility.Layout.VerifiedBuild && facility.Fields.All(f=>f.Editable),"all five owned facilities use the selected native proof");
                    var plan=facility.Plan(new Dictionary<int,int>{{0,15},{4,12}});string error;
                    check(plan.Apply(data.Read,data.Write,()=>true,out error) && data.Read(Fixture.Data+0x120,1)[0]==15 && data.Read(Fixture.Finance+layout.CorporateFacility,1)[0]==12,"two independently guarded facility paths apply on "+layout.Channel+" "+layout.Version);
                    data.Put(Fixture.Finance+layout.CorporateFacility,new byte[]{0});facility=new ClubFacilitySnapshot(data.Read,data.Facilities(),data.Club);
                    check(facility.Fields[0].Editable && facility.Fields[4].Status==FacilityStatus.Zero,"new layout preserves per-field read-only facility handling");
                    var eligibility=PlayerEligibilitySnapshot.Capture(data.Read,Fixture.Module,data.Player);var nonEu=eligibility.Plan(data.Read,true,null,false);
                    check(eligibility.Italian && eligibility.ItalyNonEu && nonEu.Count==1 && nonEu[0].After[0]==0xA5,"same-season non-EU repair preserves other player flags");
                    if(layout==NativeEngineLayout.Steam2711 || layout==NativeEngineLayout.GamePass2711 || layout==NativeEngineLayout.Steam272 || layout==NativeEngineLayout.Steam2721)
                        check(!layout.PlayerRegistrationEditing && Reject(()=>eligibility.Plan(data.Read,false,8,true)) &&
                            Reject(()=>eligibility.Plan(data.Read,false,0,true)),
                            layout.Channel+" "+layout.Version+" exposes Italian flag edits while unverified individual registration edits are blocked");
                    using(var fm=new FmProcess{Version=layout.Version,ImageSize=layout.ImageSize,VerifiedCurrentBuild=true})
                    {
                        check(CurrentBuildProfile.Matches(fm) && RetirementSnapshot.VtableFor(fm)==layout.RetirementType,"retirement availability follows the selected verified build");
                        check(GrowthReadLayout.From(fm).Labels,"actual squad and youth labels are enabled on the verified new build");
                        var head=new byte[0x100];head[0x19]=0x10;check(GenderFilter.Female(head,layout.Version,true)==true && GenderFilter.Female(head,layout.Version)==null,"gender still requires native verification");
                        fm.ImageSize++;check(!CurrentBuildProfile.Matches(fm) && RetirementSnapshot.VtableFor(fm)==0,"stale verified flags cannot cross engine images");
                    }
                }
                CurrentBuildProfile.Apply(NativeEngineLayout.Update271);
                EligibilityTests.RunCountryCases(check);
                EligibilityTests.RunSelectedBuildRules(check);
                CurrentBuildProfile.Apply(NativeEngineLayout.GamePass271);
                using(var steam=new FmProcess{Version=NativeEngineLayout.Update271.Version,ImageSize=NativeEngineLayout.Update271.ImageSize,VerifiedCurrentBuild=true})
                    check(!CurrentBuildProfile.Matches(steam),"active Xbox and Steam layouts are distinct even when the version text agrees");
                EligibilityTests.RunCountryCases(check);
                EligibilityTests.RunSelectedBuildRules(check);
                CheckGamePass2711(check);
                EligibilityTests.RunSelectedBuildRules(check);
                CurrentBuildProfile.Apply(NativeEngineLayout.Steam2711);
                EligibilityTests.RunSelectedBuildRules(check);
                FinanceCalibrationCases(check);
                CheckSteam272(check);
                EligibilityTests.RunSelectedBuildRules(check);
                CheckSteam2721(check);
                foreach(var native in new[]{NativeEngineLayout.Steam272,NativeEngineLayout.Steam2721,NativeEngineLayout.GamePass2711})
                    CheckFacilityCategories(check,native);
                EligibilityTests.RunSelectedBuildRules(check);
                CurrentBuildProfile.Reset();check(EligibilityLayout.ClubVt==NativeEngineLayout.Legacy.Club,"resetting a connection clears the new build's global layout");
            }
            finally{CurrentBuildProfile.Apply(previous);foreach(var field in saved)field.Key.SetValue(null,field.Value);}
        }
    }
}
