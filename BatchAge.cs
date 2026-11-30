// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Fm24Editor
{
    enum BatchAgeMode { SetAge, ChangeAge }
    enum BatchAgeRole { Player, Staff, PlayerCoach }

    sealed class BatchAgePerson
    {
        public readonly ulong Person;
        public readonly int Uid;
        public readonly string Name;
        public readonly BatchAgeRole Role;

        public BatchAgePerson(ulong person, int uid, string name, BatchAgeRole role)
        {
            Person = person;
            Uid = uid;
            Name = string.IsNullOrWhiteSpace(name) ? "UID " + uid : name;
            Role = role;
        }
    }

    struct BatchAgeLayout
    {
        public ulong PlayerType, StaffType, CoachType, UidOffset, BirthdayOffset;

        public bool Accepts(BatchAgeRole role, ulong type)
        {
            if (type < 0x10000) return false;
            switch (role)
            {
                case BatchAgeRole.Player: return type == PlayerType;
                case BatchAgeRole.PlayerCoach: return type == CoachType;
                case BatchAgeRole.Staff: return type == StaffType || type == CoachType;
                default: return false;
            }
        }
    }

    sealed class BatchAgeEdit
    {
        public readonly BatchAgePerson Person;
        public readonly ulong Address;
        public readonly byte[] Before, After;
        public readonly DateTime OriginalBirthday, NewBirthday;
        public readonly int OriginalAge, NewAge;
        readonly KeyValuePair<ulong, byte[]>[] identity;

        public BatchAgeEdit(BatchAgePerson person, ulong address, byte[] before, byte[] after,
            DateTime originalBirthday, DateTime newBirthday, DateTime today, ulong type, ulong uidAddress)
        {
            Person = person;
            Address = address;
            Before = before;
            After = after;
            OriginalBirthday = originalBirthday;
            NewBirthday = newBirthday;
            OriginalAge = Birthdays.AgeOn(OriginalBirthday, today);
            NewAge = Birthdays.AgeOn(NewBirthday, today);
            identity = new[]
            {
                new KeyValuePair<ulong, byte[]>(person.Person, BitConverter.GetBytes(type)),
                new KeyValuePair<ulong, byte[]>(uidAddress, BitConverter.GetBytes(person.Uid))
            };
        }

        public string Description
        {
            get
            {
                return string.Format(CultureInfo.InvariantCulture, "{0}　{1:yyyy-MM-dd} → {2:yyyy-MM-dd}（{3} → {4} 岁）",
                    Person.Name, OriginalBirthday, NewBirthday, OriginalAge, NewAge);
            }
        }

        public EligibilityEdit ToWrite(Func<ulong, int, byte[]> read, bool undo)
        {
            return new EligibilityEdit
            {
                Address = Address, Before = undo ? After : Before, After = undo ? Before : After,
                Label = Description, Guard = () => RosterPlayerIdentity.Matches(read, identity)
            };
        }
    }

    sealed class BatchAgePlan
    {
        public readonly DateTime Today;
        public readonly IReadOnlyList<BatchAgeEdit> Edits;
        public readonly string Setting;
        public readonly int SelectedCount;
        public bool NeedsSecondConfirmation { get { return Edits.Count > 50; } }

        BatchAgePlan(DateTime today, List<BatchAgeEdit> edits, string setting, int selectedCount)
        {
            Today = today.Date;
            Edits = edits.AsReadOnly();
            Setting = setting;
            SelectedCount = selectedCount;
        }

        public string ConfirmationText()
        {
            string title = Edits.Count <= 5 ? "出生日期对照" : "前 5 人的出生日期对照";
            return Setting + "\n已勾选 " + SelectedCount + " 人，将修改 " + Edits.Count + " 人。\n\n" +
                title + "\n" + string.Join("\n", Edits.Take(5).Select(edit => edit.Description)) + "\n\n是否应用整批修改？";
        }

        public static BatchAgePlan Capture(Func<ulong, int, byte[]> read, BatchAgeLayout layout,
            IEnumerable<BatchAgePerson> selected, DateTime today, BatchAgeMode mode, int number)
        {
            var seen = new Dictionary<ulong, int>();
            var uids = new HashSet<int>();
            var edits = new List<BatchAgeEdit>();
            var rangeDetails = new List<string>(10);
            int outOfRange = 0;
            foreach (var person in selected)
            {
                if (person.Person < 0x10000 || person.Uid <= 0)
                    throw new InvalidDataException(person.Name + " 的人物地址或 UID 无效，请重新搜索。");

                var typeBytes = read(person.Person, 8);
                ulong uidAddress = person.Person + layout.UidOffset;
                var uidBytes = read(uidAddress, 4);
                if (typeBytes == null || typeBytes.Length != 8 || uidBytes == null || uidBytes.Length != 4 ||
                    BitConverter.ToInt32(uidBytes, 0) != person.Uid || !layout.Accepts(person.Role, BitConverter.ToUInt64(typeBytes, 0)))
                    throw new InvalidDataException(person.Name + " 的人物身份已变化，请重新搜索名单。");

                int seenUid;
                if (seen.TryGetValue(person.Person, out seenUid))
                {
                    if (seenUid != person.Uid) throw new InvalidDataException("同一人物地址出现了不同 UID，请重新扫描。");
                    continue;
                }
                if (!uids.Add(person.Uid))
                    throw new InvalidDataException(person.Name + " 的 UID 对应多个地址，请重新扫描。");
                seen.Add(person.Person, person.Uid);

                ulong type = BitConverter.ToUInt64(typeBytes, 0);
                bool coach = type == layout.CoachType;
                bool staff = person.Role == BatchAgeRole.Staff;
                int minimum = staff || coach ? 18 : 15;
                int maximum = staff && !coach ? 80 : 50;
                ulong address = person.Person + layout.BirthdayOffset;
                var before = read(address, 4);
                if (before == null || before.Length != 4)
                    throw new InvalidDataException("无法读取 " + person.Name + " 的原始出生日期。");

                uint packed = BitConverter.ToUInt32(before, 0);
                DateTime birthday;
                try { birthday = Birthdays.Decode(packed); }
                catch (InvalidDataException) { throw new InvalidDataException(person.Name + " 的原始出生日期无效。"); }
                int age = Birthdays.AgeOn(birthday, today);
                if (age < 1 || age > 120)
                    throw new InvalidDataException(person.Name + " 的原始年龄无效，请重新读取游戏日期和人物资料。");

                long nextAge = mode == BatchAgeMode.SetAge ? number : (long)age + number;
                if (nextAge < minimum || nextAge > maximum)
                {
                    outOfRange++;
                    if (rangeDetails.Count < 10)
                        rangeDetails.Add(string.Format(CultureInfo.InvariantCulture,
                            "{0}　目标 {1} 岁（允许 {2}–{3} 岁）", person.Name, nextAge, minimum, maximum));
                    continue;
                }
                if (nextAge == age) continue;

                DateTime next;
                uint nextPacked;
                try
                {
                    next = Birthdays.WithAge(birthday, today, (int)nextAge);
                    nextPacked = Birthdays.Pack(packed, next, today);
                }
                catch (ArgumentException)
                {
                    throw new InvalidOperationException(person.Name + " 的目标出生日期超出当前日期编码范围。");
                }
                edits.Add(new BatchAgeEdit(person, address, before, BitConverter.GetBytes(nextPacked), birthday, next, today, type, uidAddress));
            }

            if (outOfRange > 0)
                throw new InvalidOperationException("共有 " + outOfRange + " 人的目标年龄越界，本批未写入。\n\n" +
                    string.Join("\n", rangeDetails) + (outOfRange > rangeDetails.Count ? "\n其余 " + (outOfRange - rangeDetails.Count) + " 人未列出。" : ""));

            string setting = mode == BatchAgeMode.SetAge ? "统一设为 " + number + " 岁" :
                "统一增减 " + number.ToString("+0;-0;0", CultureInfo.InvariantCulture) + " 岁";
            return new BatchAgePlan(today, edits, setting, seen.Count);
        }

        public bool Apply(Func<ulong, int, byte[]> read, Func<ulong, byte[], bool> write,
            Func<bool> sameSave, Func<DateTime> gameDay, bool undo, out string error)
        {
            var writes = Edits.Select(edit => edit.ToWrite(read, undo)).ToArray();
            Func<bool> guard = () => sameSave() && (undo || gameDay().Date == Today);
            return EligibilityTransaction.Apply(read, write, writes, guard, out error, sameSave, "年龄");
        }
    }
}
