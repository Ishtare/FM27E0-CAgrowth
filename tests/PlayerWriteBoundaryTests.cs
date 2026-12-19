// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace Fm24Editor
{
    static class PlayerWriteBoundaryTests
    {
        public static void Run(Action<bool, string> check)
        {
            using (var form = new MainForm(false, false)) form.CheckPlayerWriteBoundaries(check);
        }
    }

    partial class MainForm
    {
        internal void CheckPlayerWriteBoundaries(Action<bool, string> check)
        {
            // All writes target records owned by the test process.
            const int length = 0x8000;
            var memory = Marshal.AllocHGlobal(length);
            var fields = Profile.Fields().ToDictionary(f => f, f => f.GetValue(null));
            var oldSafety = Safety.Off;
            var oldLayout = CurrentBuildProfile.Active;
            string oldName = Profile.Name, oldMatch = Profile.Match, oldSource = Profile.Source;
            var oldTested = Profile.Tested;
            freezeTimer.Stop();
            try
            {
                Marshal.Copy(new byte[length], 0, memory, length);
                ulong start = (ulong)memory.ToInt64();
                var layout = NativeEngineLayout.Steam2711;
                Profile.Load(layout.Version, AppDomain.CurrentDomain.BaseDirectory, layout.ImageSize);
                CurrentBuildProfile.Apply(layout);
                fm = WorkspaceWorkflowTests.AttachSavedFixture(start, start + 0x100, 27);
                scannedSaveLoads = 27;
                Safety.Off = new[] { "status", "injury", "jaded", "date", "squadnumber", "personality", "body", "playerrep", "caps" }
                    .ToDictionary(key => key, key => "outside the player write fixture");
                txtCur.Text = "£";
                txtRate.Text = "1";

                var player = new Player { Person = start + 0x2200, Name = "Boundary Player", Uid = 341073 };
                ulong ability = player.Tail - FmLayout.AbilityBeforePerson;
                ulong birthday = player.Person + FmLayout.BirthDate;
                ulong contract = start + 0x3500;
                ulong nation = start + 0x3800;
                PutPlayerWriteBytes(player.Person, BitConverter.GetBytes(fm.Base + layout.Person));
                PutPlayerWriteBytes(player.Person + FmLayout.Uid, BitConverter.GetBytes(player.Uid));
                PutPlayerWriteBytes(player.Person + FmLayout.FullName, BitConverter.GetBytes(start + 0x3A00));
                PutPlayerWriteString(start + 0x3A00, player.Name);
                PutPlayerWriteBytes(player.Person + FmLayout.Nation, BitConverter.GetBytes(nation));
                PutPlayerWriteBytes(nation, BitConverter.GetBytes(fm.Base + layout.Nation));
                PutPlayerWriteBytes(nation + FmLayout.Uid, BitConverter.GetBytes(101));
                PutPlayerWriteBytes(birthday, BitConverter.GetBytes(FmDate.WithDate(0x5600u, new DateTime(2003, 3, 17))));
                PutPlayerWriteBytes(player.Person + FmLayout.ContractAfterPerson, BitConverter.GetBytes(contract));
                PutPlayerWriteBytes(contract, BitConverter.GetBytes(fm.Base + layout.Contract));
                PutPlayerWriteBytes(contract + 8, BitConverter.GetBytes(player.Person));
                PutPlayerWriteBytes(contract + FmLayout.ContractWage, BitConverter.GetBytes(1400));
                PutPlayerWriteBytes(contract + FmLayout.ContractExpiry, BitConverter.GetBytes(FmDate.WithDate(0x4C00u, new DateTime(2027, 6, 30))));
                PutPlayerWriteBytes(ability, BitConverter.GetBytes((short)112).Concat(BitConverter.GetBytes((short)175)).ToArray());

                int primary = Array.IndexOf(FmLayout.Positions, "ST");
                var initial = Enumerable.Repeat((byte)10, FmLayout.PosCount)
                    .Concat(Enumerable.Repeat((byte)55, FmLayout.AttrCount)).ToArray();
                initial[primary] = 20;
                PutPlayerWriteBytes(player.Block, initial);
                players = new List<Player> { player };
                LoadPlayer(player);
                check(loadedPlayer != null && loadedAbilityAvailable && loadedContract == contract && loadedCa == 112,
                    "the player form binds a real FM27 position, ability and contract snapshot");

                gridAttrs.Rows[0].Cells[1].Value = 12;
                gridPos.Rows[primary].Cells[1].Value = 19;
                ApplyPlayer();
                check(fm.Read(player.Block, initial.Length).SequenceEqual(initial) && changes.Count == 0 &&
                    lblStatus.Text.Contains("熟练度为 20") && lblStatus.Text.Contains("重新扫描"),
                    "lowering the sole natural position rejects the whole submission before unrelated writes");

                gridPos.Rows[1].Cells[1].Value = 20;
                PutPlayerWriteBytes(player.Block + 1, new byte[] { 11 });
                ApplyPlayer();
                check(fm.Read(player.Block + (ulong)primary, 1)[0] == 20 && fm.Read(player.Block + 1, 1)[0] == 11 &&
                    changes.Count == 0 && lblStatus.Text.Contains("熟练度为 20"),
                    "a stale planned promotion cannot justify removing the only live rating of 20");

                LoadPlayer(player);
                gridPos.Rows[primary].Cells[1].Value = 19;
                gridPos.Rows[1].Cells[1].Value = 20;
                ApplyPlayer();
                var positions = fm.Read(player.Block, initial.Length);
                check(positions[primary] == 19 && positions[1] == 20 && FmLayout.ValidBlock(positions) && loadedPlayer != null,
                    "a valid combined position reassignment remains readable in the normal form and scan");
                var change = changes.Single();
                check(change.Addr == player.Block && change.New.Length == FmLayout.PosCount,
                    "the entire position change is logged as a single reversible edit");
                lstLog.ClearSelected();
                lstLog.SelectedItem = change;
                UndoSelected();
                check(fm.Read(player.Block + (ulong)primary, 1)[0] == 20 && fm.Read(player.Block + 1, 1)[0] == 11 && change.Undone,
                    "position undo restores both sides of the natural position change");

                int count = changes.Count;
                foreach (int invalid in new[] { -1, 0, 201 })
                {
                    gridPos.Rows[loadedAbilityRow].Cells[1].Value = invalid;
                    ApplyPlayer();
                    check(BitConverter.ToInt16(fm.Read(ability, 2), 0) == 112 && changes.Count == count && lblStatus.Text.Contains("CA"),
                        "CA outside 1–200 is rejected: " + invalid);
                }
                LoadPlayer(player);
                foreach (int invalid in new[] { -200, -101, 0, 201 })
                {
                    gridPos.Rows[loadedAbilityRow + 1].Cells[1].Value = invalid;
                    ApplyPlayer();
                    check(BitConverter.ToInt16(fm.Read(ability + 2, 2), 0) == 175 && changes.Count == count && lblStatus.Text.Contains("PA"),
                        "the player form rejects unsupported PA: " + invalid);
                }
                PutPlayerWriteBytes(ability, BitConverter.GetBytes((short)-42).Concat(BitConverter.GetBytes((short)-150)).ToArray());
                LoadPlayer(player);
                check(loadedAbilityAvailable && loadedCa == -42 && loadedPa == -150,
                    "a readable signed ability is not confused with a missing ability snapshot");
                gridPos.Rows[loadedAbilityRow].Cells[1].Value = 1;
                ApplyPlayer();
                check(loadedCa == 1 && loadedPa == -150, "the normal form repairs a negative legacy CA even with an unchanged legacy PA");
                foreach (int valid in new[] { -100, -1, 1, 200 })
                {
                    gridPos.Rows[loadedAbilityRow + 1].Cells[1].Value = valid;
                    ApplyPlayer();
                    check(loadedPa == valid && BitConverter.ToInt16(fm.Read(ability + 2, 2), 0) == valid,
                        "the player form accepts supported PA: " + valid);
                }

                CheckContractWriteBoundaries(player, contract, check);
                CheckBirthDateWriteBoundaries(player, birthday, check);
                CheckPlayerRebuildBoundaries(player, nation, primary, check);
            }
            finally
            {
                fm = null;
                Safety.Off = oldSafety;
                CurrentBuildProfile.Select(oldLayout.Version, oldLayout.ImageSize);
                foreach (var f in fields) f.Key.SetValue(null, f.Value);
                Profile.Name = oldName; Profile.Match = oldMatch; Profile.Source = oldSource; Profile.Tested = oldTested;
                Marshal.FreeHGlobal(memory);
            }
        }

        void CheckContractWriteBoundaries(Player player, ulong contract, Action<bool, string> check)
        {
            int row = FmLayout.PosCount + loadedStatus.Length;
            ulong wage = contract + FmLayout.ContractWage, expiry = contract + FmLayout.ContractExpiry;
            int count = changes.Count;
            foreach (string invalid in new[] { "520,000,001", "-52", "9999999999999999999" })
            {
                gridPos.Rows[row].Cells[1].Value = invalid;
                ApplyPlayer();
                check(fm.ReadI32(wage) == 1400 && changes.Count == count && lblStatus.Text.Contains("10,000,000"),
                    "out-of-range converted annual wage is blocked before any write: " + invalid);
            }
            LoadPlayer(player);
            uint originalExpiry = fm.ReadU32(expiry).Value;
            foreach (string invalid in new[] { "1899-12-31", "2201-01-01", "2100-02-29" })
            {
                gridPos.Rows[row].Cells[1].Value = "520000000";
                gridPos.Rows[row + 1].Cells[1].Value = invalid;
                ApplyPlayer();
                check(fm.ReadU32(expiry) == originalExpiry && fm.ReadI32(wage) == 1400 &&
                    changes.Count == count && lblStatus.Text.Contains("1900–2200"), "invalid expiry also blocks the pending wage: " + invalid);
            }
            txtCur.Text = "¥"; txtRate.Text = "2.5";
            LoadPlayer(player);
            gridPos.Rows[row].Cells[1].Value = "1,300,000,000";
            gridPos.Rows[row + 1].Cells[1].Value = "2200-12-31";
            ApplyPlayer();
            check(fm.ReadI32(wage) == 10000000 && fm.ReadU32(expiry) == FmDate.WithDate(originalExpiry, new DateTime(2200, 12, 31)),
                "exact wage maximum after currency conversion and the final supported expiry date both write");
            gridPos.Rows[row].Cells[1].Value = "0";
            gridPos.Rows[row + 1].Cells[1].Value = "1900-01-01";
            ApplyPlayer();
            check(fm.ReadI32(wage) == 0 && fm.ReadU32(expiry) == FmDate.WithDate(originalExpiry, new DateTime(1900, 1, 1)),
                "zero wages and the lower contract year remain accepted with date flags intact");
        }

        void CheckBirthDateWriteBoundaries(Player player, ulong address, Action<bool, string> check)
        {
            var head = new byte[0x100];
            DateTime parsed;
            foreach (string valid in new[] { "1901-01-01", "2000-02-29", "2099-12-31" })
            {
                bool accepted = Birthdays.TryParse(valid, out parsed);
                uint packed = FmDate.WithDate(0x5600u, parsed);
                BitConverter.GetBytes(packed).CopyTo(head, (int)FmLayout.BirthDate);
                check(accepted && Birthdays.Decode(packed) == parsed && BornFrom(head) == parsed &&
                    (packed & 0xFE00u) == 0x5600u, "details input, scan and birthday dialog agree: " + valid);
            }
            foreach (string invalid in new[] { "1900-12-31", "2099-02-29", "2100-01-01", "2200-12-31" })
                check(!Birthdays.TryParse(invalid, out parsed), "details and rebuild refuse invalid birthdays: " + invalid);
            foreach (uint invalid in new[] { (2099u << 16) | 366u, (2000u << 16), (2000u << 16) | 367u, (2100u << 16) | 1u })
            {
                BitConverter.GetBytes(invalid).CopyTo(head, (int)FmLayout.BirthDate);
                check(!BornFrom(head).HasValue && RejectPlayerWrite<InvalidDataException>(() => Birthdays.Decode(invalid)),
                    "the scanner and birthday decoder both reject the invalid stored birthday");
            }
            check(FmDate.Decode((2100u << 16) | 59u) == new DateTime(2100, 2, 28) &&
                FmDate.Decode((2200u << 16) | 365u) == new DateTime(2200, 12, 31) &&
                RejectPlayerWrite<ArgumentException>(() => Birthdays.Pack(0, new DateTime(2100, 1, 1), new DateTime(2120, 1, 1))),
                "later game dates still decode while the age writer observes the DOB ceiling");

            PutPlayerWriteBytes(address, BitConverter.GetBytes((2100u << 16) | 1u));
            LoadPlayer(player);
            check(loadedPlayer != null && !loadedPlayer.Born.HasValue, "a legacy 2100 DOB stays null in the live player preview");
            gridPos.Rows[loadedAbilityRow].Cells[1].Value = 200;
            ApplyPlayer();
            check(loadedPlayer != null && !loadedPlayer.Born.HasValue && loadedCa == 200,
                "a legacy out-of-range DOB no longer invalidates the preview on every apply");
        }

        void CheckPlayerRebuildBoundaries(Player player, ulong nation, int primary, Action<bool, string> check)
        {
            check(FmLayout.BirthDate == 0x88 &&
                ReadPlayerRebuildHead((address, size) => size == 0x100 ? fm.Read(address, size) : null, player.Person).Length == 0x100,
                "player rebuild reads all 256 bytes and includes the birthday at +0x88");
            check(RejectPlayerWrite<InvalidDataException>(() => ReadPlayerRebuildHead((address, size) => new byte[0x80], player.Person)),
                "a short pre-rebuild header cannot pass write preparation");
            FmLayout.BirthDate = 0xFD;
            try
            {
                check(RejectPlayerWrite<InvalidDataException>(() => ReadPlayerRebuildHead(fm.Read, player.Person)),
                    "the four-byte DOB must fit inside the complete person header");
            }
            finally { FmLayout.BirthDate = 0x88; }
            var block = fm.Read(player.Block, FmLayout.PosCount + FmLayout.AttrCount);
            check(RejectPlayerWrite<ArgumentException>(() => BuildPlayerRebuildBlock(block, -1, _ => true, 12, 0)),
                "a missing primary role is refused before generating or writing a block");

            ulong first = player.Person + 0x2000, last = first + 0x100;
            PutPlayerWriteBytes(first, BitConverter.GetBytes(first + 8));
            PutPlayerWriteBytes(last, BitConverter.GetBytes(last + 8));
            PutPlayerWriteString(first + 8, "Boundary");
            PutPlayerWriteString(last + 8, "Rebuilt");
            firstNames["Boundary"] = first;
            lastNames["Rebuilt"] = last;
            nations[nation] = "Fixture nation";

            int count = changes.Count;
            using (var dialog = BuildCreatePlayerDialog(loadedPlayer))
            {
                var choice = (ComboBox)dialog.Controls.Find("RebuildPrimaryPosition", true).Single();
                check(choice.SelectedIndex == primary, "the localized rebuild dialog opens with ST selected");
                var table = dialog.Controls.OfType<TableLayoutPanel>().Single();
                for(int i=0;i<3;i++)
                    TestPasteRoute(check,(PlayerNameBox)table.GetControlFromPosition(1,i),"new player name "+i,false);
                table.GetControlFromPosition(1, 0).Text = "Boundary";
                table.GetControlFromPosition(1, 1).Text = "Rebuilt";
                table.GetControlFromPosition(1, 3).Text = "2000-02-29";
                WorkspaceWorkflowTests.Click(dialog.Controls.OfType<Button>().Single());
            }
            byte[] rebuilt = fm.Read(player.Block, block.Length);
            uint dob = fm.ReadU32(player.Person + FmLayout.BirthDate).Value;
            check(FmLayout.ValidBlock(rebuilt) && rebuilt[primary] == 20 &&
                rebuilt.Take(FmLayout.PosCount).Count(v => v == 20) == 1 && Birthdays.Decode(dob) == new DateTime(2000, 2, 29),
                "rebuild commits a valid attribute block, exactly one natural position and the corrected DOB");
            check(loadedPlayer != null && loadedPlayer.Uid == player.Uid && loadedPlayer.Name == "Boundary Rebuilt" &&
                changes.Count > count && changes.Skip(count).Select(c => c.Group).Distinct().Single() > 0,
                "the rebuilt player opens by the same UID and all core edits belong to one undo group");
        }

        static void PutPlayerWriteBytes(ulong address, byte[] bytes)
        {
            Marshal.Copy(bytes, 0, new IntPtr((long)address), bytes.Length);
        }

        static void PutPlayerWriteString(ulong address, string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            PutPlayerWriteBytes(address, BitConverter.GetBytes(bytes.Length).Concat(bytes).ToArray());
        }

        static bool RejectPlayerWrite<T>(Action action) where T : Exception
        {
            try { action(); return false; }
            catch (T) { return true; }
        }
    }
}
