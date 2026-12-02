using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Text;
using System.Threading;

namespace FoxideDisk
{
    public enum IssueKind { Offline, ReadOnly, NotInitialized, BitLocker, NoFileSystem, NoLetter, Unallocated }

    public class IssueFix
    {
        public string Id;      // online | readonly | init | create | extend | letter | format | unlock
        public string Text;
        public bool Danger;
        public IssueFix(string id, string text, bool danger = false) { Id = id; Text = text; Danger = danger; }
    }

    /// <summary>Something that keeps a disk / volume from showing up normally in Explorer, plus what can be done about it.</summary>
    public class DiskIssue
    {
        public IssueKind Kind;
        public string Title, Text, Short;
        public PartInfo Part;                 // BitLocker / NoFileSystem / NoLetter
        public ulong GapOffset, GapSize;      // Unallocated
        public PartInfo ExtendPart;           // Unallocated: data volume right before the gap
        public List<IssueFix> Fixes = new List<IssueFix>();
    }

    /// <summary>Detects locked / offline / not initialized disks, unallocated space, volumes without a letter or file system,
    /// and fixes them through the Storage Management API (same engine as Disk Management), with diskpart as a fallback.</summary>
    public static class DiskIssues
    {
        const string NS = @"\\.\root\Microsoft\Windows\Storage";
        public const ulong MB = 1UL << 20;
        public const ulong MinGap = 64 * MB;       // smaller gaps are alignment leftovers, not worth a volume
        public const ulong MinRowGap = 16 * MB;    // shown as a row in the partition table (same slack as PartitionBar)

        // ---------------------------------------------------------------- detection

        static bool IsContainer(PartInfo p)
        {
            return p.MbrType == 5 || p.MbrType == 15 || p.MbrType == 0x85 || p.MbrType == 0x42 ||
                   p.GptType == "5808c8aa-7e8f-42e0-85d2-e1e90434cfb3" || p.GptType == "af9b60a0-1431-4f62-bc68-3311714a69ad";
        }

        public static string PartName(PartInfo p)
        {
            return (p.Letter != '\0' ? p.Letter + ": " : "") + (p.Label.Length > 0 ? "«" + p.Label + "» " : "") +
                   "(" + (p.FileSystem.Length > 0 ? p.FileSystem + ", " : "") + DiskService.FormatSize(p.Size) + ")";
        }

        /// <summary>Unallocated areas (offset, size) of an initialized disk, 1 MB-aligned, including the space a GPT / MBR layout can use.</summary>
        public static List<KeyValuePair<ulong, ulong>> Gaps(DiskInfo d, ulong minSize)
        {
            var res = new List<KeyValuePair<ulong, ulong>>();
            if (d.IsRaw || d.Size == 0 || (d.PartitionStyle != 1 && d.PartitionStyle != 2)) return res;
            ulong sector = d.LogicalSector > 0 ? d.LogicalSector : 512;
            ulong end = d.Size;
            if (d.PartitionStyle == 2) end = d.Size > 34 * sector ? d.Size - 34 * sector : 0;          // backup GPT at the end
            else end = Math.Min(d.Size, (ulong)uint.MaxValue * sector);                              // MBR addresses only 2^32 sectors
            ulong cursor = MB;                                                                       // partitions start 1 MB-aligned
            foreach (var p in d.Partitions.OrderBy(x => x.Offset))
            {
                ulong s = AlignUp(cursor), e = Math.Min(p.Offset, end);
                if (e > s && e - s >= minSize) res.Add(new KeyValuePair<ulong, ulong>(s, AlignDown(e - s)));
                cursor = Math.Max(cursor, p.Offset + p.Size);
            }
            ulong s2 = AlignUp(cursor);
            if (end > s2 && end - s2 >= minSize) res.Add(new KeyValuePair<ulong, ulong>(s2, AlignDown(end - s2)));
            return res;
        }

        static ulong AlignUp(ulong v) { return (v + MB - 1) / MB * MB; }
        static ulong AlignDown(ulong v) { return v / MB * MB; }

        /// <summary>Partitions in disk order with unallocated gaps as pseudo-partitions (IsGap) between them — for the partition table.</summary>
        public static List<PartInfo> Layout(DiskInfo d)
        {
            var rows = d.Partitions.OrderBy(p => p.Offset).ToList();
            foreach (var g in Gaps(d, MinRowGap))
                rows.Add(new PartInfo { IsGap = true, Offset = g.Key, Size = g.Value, Type = L.T("Не распределено") });
            return rows.OrderBy(p => p.Offset).ToList();
        }

        /// <summary>Data volume (NTFS / ReFS) that ends right where the gap starts — Windows can extend it into the gap.</summary>
        static PartInfo Extendable(DiskInfo d, ulong gapOffset)
        {
            var prev = d.Partitions.Where(p => p.Offset + p.Size <= gapOffset).OrderByDescending(p => p.Offset + p.Size).FirstOrDefault();
            if (prev == null || prev.IsService || prev.Locked || IsContainer(prev)) return null;
            if (gapOffset - (prev.Offset + prev.Size) >= MB) return null;
            string fs = prev.FileSystem.ToUpperInvariant();
            return fs == "NTFS" || fs == "REFS" ? prev : null;
        }

        public static List<DiskIssue> Find(DiskInfo d)
        {
            var res = new List<DiskIssue>();
            if (d == null || d.Size == 0) return res;     // card reader without media
            bool prot = d.IsProtected;
            if (d.IsOffline)
            {
                var i = new DiskIssue
                {
                    Kind = IssueKind.Offline, Short = L.T("Не в сети"), Title = L.T("Диск не в сети"),
                    Text = L.T("Windows отключила диск (состояние «Не в сети»), поэтому его тома не видны в Проводнике. Так бывает с дисками из другого компьютера, после переноса виртуального диска или при совпадении подписи с другим диском."),
                };
                i.Fixes.Add(new IssueFix("online", L.T("Включить диск")));
                res.Add(i);
            }
            if (d.IsReadOnly)
            {
                var i = new DiskIssue
                {
                    Kind = IssueKind.ReadOnly, Short = L.T("Только чтение"), Title = L.T("Диск только для чтения"),
                    Text = L.T("Записать на диск, создать или отформатировать том нельзя. Атрибут, который поставила Windows, можно снять. Если на флешке, карте памяти или переходнике есть переключатель защиты от записи — сдвиньте его. Флешки и карты, которые начинают отказывать, сами переходят в режим только чтения — тогда снять его не получится."),
                };
                i.Fixes.Add(new IssueFix("readonly", L.T("Снять «только чтение»")));
                res.Add(i);
            }
            if (d.IsRaw)
            {
                var i = new DiskIssue
                {
                    Kind = IssueKind.NotInitialized, Short = L.T("Не инициализирован"), Title = L.T("Диск не инициализирован"),
                    Text = L.F("На диске нет таблицы разделов, поэтому Windows не показывает его в Проводнике, а весь объём ({0}) не используется. Инициализация создаст таблицу разделов (GPT или MBR), после неё можно сразу создать том. Если на диске были нужные данные, сначала попробуйте их восстановить специальной программой.", DiskService.FormatSize(d.Size)),
                };
                if (!prot) i.Fixes.Add(new IssueFix("init", L.T("Инициализировать…")));
                res.Add(i);
                return res;
            }
            if (d.IsOffline || d.IsReadOnly) return res;   // the volumes can't be checked / changed until that is fixed

            foreach (var p in d.Partitions.OrderBy(x => x.Offset))
            {
                if (p.IsService || IsContainer(p) || p.Size == 0) continue;
                string why;
                bool modify = VolumeOps.CanModify(d, p, out why);
                if (p.Locked)
                {
                    var i = new DiskIssue
                    {
                        Kind = IssueKind.BitLocker, Part = p, Short = L.T("Заблокирован BitLocker"),
                        Title = L.F("Том {0} заблокирован BitLocker", PartName(p)),
                        Text = L.T("Том зашифрован, его файлы и свободное место будут видны после разблокировки паролем, смарт-картой или ключом восстановления."),
                    };
                    i.Fixes.Add(new IssueFix("unlock", p.Letter != '\0' ? L.T("Разблокировать") : L.T("Назначить букву и разблокировать")));
                    res.Add(i);
                }
                else if (p.FileSystem.Length == 0 || p.FileSystem.Equals("RAW", StringComparison.OrdinalIgnoreCase))
                {
                    if (p.VolumePath == null || !modify || prot) continue;   // not a Windows volume (e.g. Linux) or on the system disk
                    if (!DiskService.BitLockerKnown && !Demo.On) continue;  // could be a locked BitLocker volume — never offer to format it then
                    var i = new DiskIssue
                    {
                        Kind = IssueKind.NoFileSystem, Part = p, Short = L.T("Раздел без файловой системы"),
                        Title = L.F("Раздел {0} без файловой системы", PartName(p)),
                        Text = L.T("Windows не распознаёт файловую систему раздела (RAW): он не отформатирован, повреждён или размечен другой системой (например, Linux или фотоаппаратом). Форматирование сотрёт всё, что на нём есть."),
                    };
                    i.Fixes.Add(new IssueFix("format", L.T("Отформатировать…"), true));
                    res.Add(i);
                }
                else if (p.Letter == '\0' && p.VolumePath != null && modify)
                {
                    var i = new DiskIssue
                    {
                        Kind = IssueKind.NoLetter, Part = p, Short = L.T("Том без буквы"),
                        Title = L.F("Том {0} без буквы", PartName(p)),
                        Text = L.T("Том исправен, но у него нет буквы диска, поэтому он не виден в Проводнике."),
                    };
                    i.Fixes.Add(new IssueFix("letter", L.T("Назначить букву…")));
                    res.Add(i);
                }
            }

            var gaps = Gaps(d, MinGap);
            bool windowsSaysFull = d.LargestFree > 0 && d.LargestFree < MinGap;
            if (gaps.Count > 0 && !windowsSaysFull)
            {
                var g = gaps.OrderByDescending(x => x.Value).First();
                ulong total = (ulong)gaps.Sum(x => (double)x.Value);
                bool noVolumes = !d.Partitions.Any(p => !p.IsService);
                var i = new DiskIssue
                {
                    Kind = IssueKind.Unallocated, GapOffset = g.Key, GapSize = g.Value,
                    Short = L.F("Не распределено {0}", DiskService.FormatSize(total)),
                    Title = L.F("Не распределено {0}", DiskService.FormatSize(total)),
                    Text = noVolumes
                        ? L.T("На диске нет томов, поэтому он не виден в Проводнике. Создайте том — он получит букву и появится в Проводнике.")
                        : L.T("Это место не входит ни в один том и не используется. В нём можно создать новый том или присоединить его к соседнему тому."),
                };
                if (gaps.Count > 1) i.Text += " " + L.F("Свободных областей: {0}, самая большая — {1}.", gaps.Count, DiskService.FormatSize(g.Value));
                if (d.PartitionStyle == 1 && d.Size > (ulong)uint.MaxValue * (d.LogicalSector > 0 ? d.LogicalSector : 512))
                    i.Text += " " + L.T("На диске с разметкой MBR Windows использует только первые 2 ТБ; чтобы занять остальное, диск нужно преобразовать в GPT (вкладка «Очистка», данные будут удалены).");
                i.Fixes.Add(new IssueFix("create", L.F("Создать том {0}…", DiskService.FormatSize(g.Value))));
                var ext = Extendable(d, g.Key);
                if (ext != null)
                {
                    i.ExtendPart = ext;
                    i.Fixes.Add(new IssueFix("extend", ext.Letter != '\0' ? L.F("Расширить том {0}:", ext.Letter) : L.T("Расширить соседний том")));
                }
                res.Add(i);
            }
            return res;
        }

        /// <summary>Short text for the disk list card (first issue, "+N" if there are more); null when the disk is fine.</summary>
        public static string Badge(DiskInfo d)
        {
            var l = Find(d);
            if (l.Count == 0) return null;
            return l[0].Short + (l.Count > 1 ? "  +" + (l.Count - 1) : "");
        }

        // ---------------------------------------------------------------- WMI helpers

        static ManagementScope Scope()
        {
            var s = new ManagementScope(NS);
            s.Connect();
            return s;
        }

        static ManagementObject One(string q)
        {
            using (var s = new ManagementObjectSearcher(Scope(), new ObjectQuery(q)))
                foreach (ManagementObject o in s.Get()) return o;
            return null;
        }

        static ManagementObject DiskObj(int disk) { return One("SELECT * FROM MSFT_Disk WHERE Number = " + disk); }

        static ManagementObject PartObj(int disk, int part)
        {
            return One("SELECT * FROM MSFT_Partition WHERE DiskNumber = " + disk + " AND PartitionNumber = " + part);
        }

        /// <summary>Calls a method; null on success, otherwise the error text. outP receives the output parameters.</summary>
        static string Call(ManagementObject o, string method, Dictionary<string, object> args, out ManagementBaseObject outP)
        {
            outP = null;
            ManagementBaseObject inP = null;
            if (args != null)
            {
                inP = o.GetMethodParameters(method);
                foreach (var kv in args) inP[kv.Key] = kv.Value;
            }
            outP = o.InvokeMethod(method, inP, null);
            uint rv = outP == null ? 0 : Convert.ToUInt32(outP["ReturnValue"], CultureInfo.InvariantCulture);
            if (rv == 0) return null;
            string msg = null;
            try
            {
                var ext = outP["ExtendedStatus"];
                var mo = ext as ManagementBaseObject;
                if (mo != null) msg = Convert.ToString(mo["Message"]);
                else if (ext != null)
                {
                    var t = ext.ToString();
                    int i = t.IndexOf("Message = \"", StringComparison.Ordinal);
                    if (i >= 0) { i += 11; int j = t.IndexOf('"', i); if (j > i) msg = t.Substring(i, j - i); }
                }
            }
            catch { }
            return L.F("{0} (код {1})", string.IsNullOrEmpty(msg) ? Describe(rv) : msg.Trim(), rv);
        }

        static string Call(ManagementObject o, string method, Dictionary<string, object> args)
        {
            ManagementBaseObject outP;
            return Call(o, method, args, out outP);
        }

        static string Describe(uint rv)
        {
            switch (rv)
            {
                case 1: return L.T("Операция не поддерживается");
                case 4: return L.T("Ошибка выполнения");
                case 5: return L.T("Неверный параметр");
                case 40001: return L.T("Доступ запрещён");
                case 40002: return L.T("Недостаточно ресурсов");
                case 41000: return L.T("Диск не инициализирован");
                case 41001: return L.T("Диск уже инициализирован");
                case 41006: return L.T("Диск только для чтения");
                case 41008: return L.T("Диск не в сети");
                case 42002: return L.T("Буква или путь доступа уже используется");
                case 42004: return L.T("Недостаточно свободного места");
                default: return L.T("Windows не выполнила операцию");
            }
        }

        /// <summary>Runs a diskpart script; null on success, otherwise the last line of its output.</summary>
        static string Diskpart(string script)
        {
            string path = Path.Combine(Path.GetTempPath(), "foxidehelper_" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                File.WriteAllText(path, script + "\r\nexit\r\n", Encoding.ASCII);
                var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "diskpart.exe"), "/s \"" + path + "\"")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
                try { psi.StandardOutputEncoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage); } catch { }
                using (var proc = Process.Start(psi))
                {
                    string output = proc.StandardOutput.ReadToEnd();
                    proc.WaitForExit();
                    if (proc.ExitCode == 0) return null;
                    var lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    return "diskpart: " + (lines.Length > 0 ? lines[lines.Length - 1].Trim() : L.F("код {0}", proc.ExitCode));
                }
            }
            finally { try { File.Delete(path); } catch { } }
        }

        static bool DiskFlag(int disk, string prop)
        {
            var o = DiskObj(disk);
            if (o == null) return false;
            var v = o[prop];
            return v is bool && (bool)v;
        }

        // ---------------------------------------------------------------- fixes (all return null on success, otherwise the error text)

        public static string Online(int disk)
        {
            var o = DiskObj(disk);
            if (o == null) return L.T("Диск не найден — обновите список дисков.");
            string err = Call(o, "Online", null);
            if (err == null || !DiskFlag(disk, "IsOffline")) return null;
            string dp = Diskpart("select disk " + disk + "\r\nonline disk");
            if (dp == null || !DiskFlag(disk, "IsOffline")) return null;
            return err + "\n" + dp;
        }

        public static string ClearReadOnly(int disk)
        {
            var o = DiskObj(disk);
            if (o == null) return L.T("Диск не найден — обновите список дисков.");
            string err = Call(o, "SetAttributes", new Dictionary<string, object> { { "IsReadOnly", false } });
            if (!DiskFlag(disk, "IsReadOnly")) return null;
            string dp = Diskpart("select disk " + disk + "\r\nattributes disk clear readonly");
            if (!DiskFlag(disk, "IsReadOnly")) return null;
            return L.T("Windows не смогла снять атрибут «только чтение». Обычно это значит, что запись запрещена самим устройством: переключатель защиты на флешке, карте памяти или переходнике, либо контроллер перевёл отказывающий носитель в режим только чтения (тогда сохраните с него данные — запись уже не восстановить).") +
                   (err != null || dp != null ? "\n\n" + string.Join("\n", new[] { err, dp }.Where(x => x != null)) : "");
        }

        /// <summary>Creates a partition table (style "GPT" or "MBR") on a RAW disk; brings it online / writable first if needed.</summary>
        public static string Initialize(DiskInfo d, string style)
        {
            if (d.IsProtected) return L.T("Это системный диск Windows.");
            if (DiskFlag(d.Number, "IsOffline")) { var e1 = Online(d.Number); if (e1 != null) return e1; }
            if (DiskFlag(d.Number, "IsReadOnly")) { var e2 = ClearReadOnly(d.Number); if (e2 != null) return e2; }
            var o = DiskObj(d.Number);
            if (o == null) return L.T("Диск не найден — обновите список дисков.");
            var ps = Convert.ToInt32(o["PartitionStyle"], CultureInfo.InvariantCulture);
            if (ps == 1 || ps == 2) return L.T("Диск уже инициализирован — обновите список дисков.");
            string err = Call(o, "Initialize", new Dictionary<string, object> { { "PartitionStyle", (ushort)(style == "MBR" ? 1 : 2) } });
            if (err == null) return null;
            string dp = Diskpart("select disk " + d.Number + "\r\nconvert " + (style == "MBR" ? "mbr" : "gpt"));
            return dp == null ? null : err + "\n" + dp;
        }

        /// <summary>Creates a partition in the free space starting at offset (0 = the largest free area) taking the whole area,
        /// formats it (quick) and gives it a drive letter. letter receives the new letter ('\0' if Windows did not assign one).</summary>
        public static string CreateVolume(int disk, ulong offset, string fs, string label, out char letter)
        {
            letter = '\0';
            var o = DiskObj(disk);
            if (o == null) return L.T("Диск не найден — обновите список дисков.");
            var args = new Dictionary<string, object> { { "UseMaximumSize", true }, { "AssignDriveLetter", false } };
            if (offset > 0) args["Offset"] = offset;
            ManagementBaseObject outP;
            string err = Call(o, "CreatePartition", args, out outP);
            if (err != null && offset > 0)
            {
                args.Remove("Offset");   // some providers refuse Offset together with UseMaximumSize — take the largest area instead
                err = Call(o, "CreatePartition", args, out outP);
            }
            if (err != null) return L.F("Не удалось создать раздел: {0}", err);
            int partNo = -1;
            try
            {
                var cp = outP["CreatedPartition"] as ManagementBaseObject;
                if (cp != null) partNo = Convert.ToInt32(cp["PartitionNumber"], CultureInfo.InvariantCulture);
            }
            catch { }
            if (partNo < 0) return L.T("Раздел создан, но Windows не вернула его номер — обновите список и отформатируйте его.");
            return FormatAndLetter(disk, partNo, fs, label, true, out letter);
        }

        /// <summary>Quick-formats a partition's volume and (if asked and it has none) gives it a drive letter.</summary>
        public static string FormatAndLetter(int disk, int partNo, string fs, string label, bool assignLetter, out char letter)
        {
            letter = '\0';
            string volPath = null;
            ulong size = 0;
            // the volume of a new partition shows up a moment later
            for (int i = 0; i < 40 && volPath == null; i++)
            {
                var p = PartObj(disk, partNo);
                if (p == null) return L.T("Раздел не найден — обновите список дисков.");
                size = Convert.ToUInt64(p["Size"], CultureInfo.InvariantCulture);
                var paths = p["AccessPaths"] as string[];
                if (paths != null) volPath = paths.FirstOrDefault(a => a.StartsWith(@"\\?\Volume", StringComparison.OrdinalIgnoreCase));
                if (volPath == null) Thread.Sleep(250);
            }
            if (volPath == null) return L.T("У раздела нет тома, который Windows может отформатировать.");

            fs = string.IsNullOrEmpty(fs) ? "NTFS" : fs.ToUpperInvariant();
            string fsLabel = Wiper.SanitizeLabel(label ?? "", fs);
            if (fs == "FAT32" && (long)size > Fat32Format.WindowsLimit)
            {
                try { Fat32Format.FormatVolume(volPath, fsLabel, s => { }); }
                catch (Exception ex) { return L.F("Не удалось отформатировать том: {0}", ex.Message); }
            }
            else
            {
                ManagementObject vol = null;
                using (var s = new ManagementObjectSearcher(Scope(), new ObjectQuery("SELECT * FROM MSFT_Volume")))
                    foreach (ManagementObject v in s.Get())
                        if (string.Equals(Convert.ToString(v["Path"]), volPath, StringComparison.OrdinalIgnoreCase)) { vol = v; break; }
                if (vol == null) return L.T("Том не найден — обновите список дисков.");
                var fa = new Dictionary<string, object> { { "FileSystem", fs }, { "Full", false }, { "Force", true } };
                if (fsLabel.Length > 0) fa["FileSystemLabel"] = fsLabel;
                string err = Call(vol, "Format", fa);
                if (err != null) return L.F("Не удалось отформатировать том: {0}", err);
            }
            if (!assignLetter) return null;
            var cur = PartObj(disk, partNo);
            char have = cur == null ? '\0' : ToLetter(cur["DriveLetter"]);
            if (have != '\0') { letter = have; return null; }
            string le = VolumeOps.AssignLetter(disk, partNo, '\0');
            cur = PartObj(disk, partNo);
            letter = cur == null ? '\0' : ToLetter(cur["DriveLetter"]);
            return le == null || letter != '\0' ? null : L.F("Том отформатирован, но букву назначить не удалось: {0}", le);
        }

        public static char ToLetter(object v)
        {
            if (v == null) return '\0';
            if (v is char) return (char)v > ' ' ? char.ToUpperInvariant((char)v) : '\0';
            try { int i = Convert.ToInt32(v, CultureInfo.InvariantCulture); return i > 32 ? char.ToUpperInvariant((char)i) : '\0'; } catch { return '\0'; }
        }

        public static char CurrentLetter(int disk, int partNo)
        {
            var p = PartObj(disk, partNo);
            return p == null ? '\0' : ToLetter(p["DriveLetter"]);
        }

        /// <summary>Grows a partition (and its NTFS / ReFS file system) over the free space right after it.</summary>
        public static string Extend(int disk, int partNo, out ulong newSize)
        {
            newSize = 0;
            var p = PartObj(disk, partNo);
            if (p == null) return L.T("Раздел не найден — обновите список дисков.");
            ManagementBaseObject outP;
            string err = Call(p, "GetSupportedSize", null, out outP);
            if (err != null) return err;
            ulong max = Convert.ToUInt64(outP["SizeMax"], CultureInfo.InvariantCulture);
            ulong cur = Convert.ToUInt64(p["Size"], CultureInfo.InvariantCulture);
            if (max <= cur + MB) return L.T("Windows не может расширить этот том: сразу за ним нет свободного места.");
            err = Call(p, "Resize", new Dictionary<string, object> { { "Size", max } });
            if (err != null) return err;
            newSize = max;
            return null;
        }

        /// <summary>Shows Windows' BitLocker unlock prompt for a lettered volume.</summary>
        public static void OpenUnlock(char letter)
        {
            string bde = Path.Combine(Environment.SystemDirectory, "bdeunlock.exe");
            if (File.Exists(bde)) Process.Start(bde, letter + ":");
            else Process.Start("explorer.exe", letter + ":\\");
        }
    }
}
