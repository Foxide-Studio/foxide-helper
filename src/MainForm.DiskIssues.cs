using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FoxideDisk.Ui;
using Color = FoxideDisk.Ui.Color;
using Rectangle = System.Drawing.Rectangle;
using RectangleF = System.Drawing.RectangleF;
using Point = System.Drawing.Point;
using PointF = System.Drawing.PointF;
using Size = System.Drawing.Size;
using Control = System.Windows.FrameworkElement;

namespace FoxideDisk
{
    /// <summary>"Требует внимания" card on the overview: offline / read-only / not initialized disks, unallocated space,
    /// volumes without a letter or file system, locked BitLocker volumes — each with a one-click fix.</summary>
    public partial class MainForm
    {
        /// <summary>Adds the issues card to the page; false when the disk has nothing to fix.</summary>
        bool AddDiskIssues(DiskInfo d)
        {
            var issues = DiskIssues.Find(d);
            if (issues.Count == 0) return false;
            var card = Card(L.T("Требует внимания"), issues.Count > 1
                ? L.F("Найдено проблем: {0}. Их можно исправить здесь, без «Управления дисками».", issues.Count)
                : L.T("Это можно исправить здесь, без «Управления дисками»."));
            foreach (var issue in issues)
            {
                bool severe = issue.Kind == IssueKind.Offline || issue.Kind == IssueKind.NotInitialized || issue.Kind == IssueKind.BitLocker;
                card.Controls.Add(new Banner(severe ? BannerKind.Warning : BannerKind.Info, issue.Title, issue.Text));
                if (issue.Fixes.Count == 0) continue;
                var row = new Row { MinHeight = 36 };
                for (int k = 0; k < issue.Fixes.Count; k++)
                {
                    var fix = issue.Fixes[k];
                    var btn = new FlatButton(fix.Text, fix.Danger ? BtnKind.Danger : k == 0 ? BtnKind.Primary : BtnKind.Secondary);
                    var ii = issue; var ff = fix;
                    btn.Click += (s, e) => RunDiskFix(d, ii, ff.Id);
                    row.Add(btn, Math.Max(150, (int)(btn.PreferredWidth() / Theme.Scale) + 8));
                }
                row.Add(new Panel(), -1);
                card.Controls.Add(row);
            }
            page.Controls.Add(card);
            return true;
        }

        /// <summary>Partition table "create" action on an unallocated row.</summary>
        void CreateInGap(DiskInfo d, PartInfo gap)
        {
            var i = DiskIssues.Find(d).FirstOrDefault(x => x.Kind == IssueKind.Unallocated);
            if (i == null || gap.Size < DiskIssues.MinGap)
            {
                FxMessage.Show(this, L.T("Эта область слишком мала для тома."), L.T("Создание тома"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            i.GapOffset = gap.Offset; i.GapSize = gap.Size;
            RunDiskFix(d, i, "create");
        }

        static string DiskTitle(DiskInfo d)
        {
            return L.F("Диск {0}", d.Number) + (d.Model.Length > 0 ? " «" + d.Model + "»" : "") + ", " + DiskService.FormatSize(d.Size);
        }

        static readonly string[] FsChoices = { "NTFS", "exFAT", "FAT32", "ReFS" };

        /// <summary>Asks for the file system of a new / reformatted volume; null on cancel.</summary>
        string AskFs(string caption, string text, string ok, bool danger, ulong size)
        {
            var list = FsChoices.Where(f => f != "FAT32" || size <= (ulong)Fat32Format.MaxBytes(512)).ToArray();
            int def = Math.Max(0, Array.FindIndex(list, f => f.Equals(Settings.DefaultFs, StringComparison.OrdinalIgnoreCase)));
            int k = FxMessage.AskChoice(this, caption, text, L.T("Файловая система"), list, def, ok, danger);
            return k < 0 ? null : list[k];
        }

        async void RunDiskFix(DiskInfo d, DiskIssue issue, string id)
        {
            if (busy || loading) return;
            var p = issue.Part;
            int n = d.Number;
            string title, done = null;
            Func<string> op;
            switch (id)
            {
                case "online":
                    if (!FxMessage.Confirm(this, L.T("Включить диск?"), L.F("{0} будет переведён в состояние «В сети». Его тома получат буквы и появятся в Проводнике.", DiskTitle(d)), L.T("Включить"), false)) return;
                    title = L.T("Включение диска");
                    op = () => DiskIssues.Online(n);
                    done = L.T("Диск включён.");
                    break;
                case "readonly":
                    if (!FxMessage.Confirm(this, L.T("Снять «только чтение»?"), L.F("Для диска {0} будет снята защита от записи, которую установила Windows.", DiskTitle(d)), L.T("Снять"), false)) return;
                    title = L.T("Снятие «только чтение»");
                    op = () => DiskIssues.ClearReadOnly(n);
                    done = L.T("Атрибут «только чтение» снят.");
                    break;
                case "init":
                    InitDisk(d);
                    return;
                case "create":
                {
                    ulong off = issue.GapOffset, size = issue.GapSize;
                    string fs = AskFs(L.T("Создать том?"), L.F("На диске {0} в свободном месте будет создан том на {1}, отформатирован (быстро) и получит букву. Существующие тома не изменятся.", DiskTitle(d), DiskService.FormatSize(size)), L.T("Создать том"), false, size);
                    if (fs == null) return;
                    title = L.T("Создание тома");
                    char letter = '\0';
                    op = () => { string e = DiskIssues.CreateVolume(n, off, fs, "", out letter); return e; };
                    Telemetry.Count("action.issue_create");
                    if (!await RunFixOp(title, op)) return;
                    ShowCreated(letter, fs);
                    return;
                }
                case "extend":
                {
                    var ext = issue.ExtendPart;
                    if (ext == null) return;
                    if (!FxMessage.Confirm(this, L.T("Расширить том?"), L.F("Том {0} будет увеличен на {1} за счёт нераспределённого места сразу после него. Файлы на томе сохранятся.", DiskIssues.PartName(ext), DiskService.FormatSize(issue.GapSize)), L.T("Расширить"), false)) return;
                    title = L.T("Расширение тома");
                    ulong ns = 0;
                    op = () => DiskIssues.Extend(n, ext.Number, out ns);
                    Telemetry.Count("action.issue_extend");
                    if (!await RunFixOp(title, op)) return;
                    FxMessage.Show(this, L.F("Новый размер тома: {0}.", DiskService.FormatSize(ns)), title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                case "letter":
                {
                    var free = VolumeOps.FreeLetters('\0');
                    if (free.Count == 0) { FxMessage.Show(this, L.T("Свободных букв нет."), L.T("Назначение буквы"), MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                    int k = FxMessage.AskChoice(this, L.T("Назначить букву?"), L.F("Тому {0} будет назначена буква, и он появится в Проводнике.", DiskIssues.PartName(p)),
                        L.T("Буква"), free.Select(c => c + ":").ToArray(), 0, L.T("Назначить"), false);
                    if (k < 0) return;
                    char nl = free[k];
                    title = L.T("Назначение буквы");
                    op = () => VolumeOps.AssignLetter(n, p.Number, nl);
                    done = L.F("Тому назначена буква {0}:", nl);
                    break;
                }
                case "format":
                {
                    if (d.IsProtected) return;
                    string fs = AskFs(L.T("Отформатировать раздел?"), L.F("Раздел {0} на диске {1} будет отформатирован. Всё, что на нём есть, будет удалено без возможности восстановления.", DiskIssues.PartName(p), DiskTitle(d)), L.T("Отформатировать"), true, p.Size);
                    if (fs == null) return;
                    title = L.T("Форматирование");
                    char letter = '\0';
                    op = () => DiskIssues.FormatAndLetter(n, p.Number, fs, "", true, out letter);
                    Telemetry.Count("action.issue_format");
                    if (!await RunFixOp(title, op)) return;
                    ShowCreated(letter, fs);
                    return;
                }
                case "unlock":
                {
                    if (p.Letter != '\0') { DiskIssues.OpenUnlock(p.Letter); return; }
                    if (!FxMessage.Confirm(this, L.T("Разблокировать том?"), L.T("У тома нет буквы. Foxide Helper назначит ему свободную букву, после чего Windows попросит пароль или ключ восстановления BitLocker."), L.T("Продолжить"), false)) return;
                    title = L.T("Разблокировка BitLocker");
                    char letter = '\0';
                    op = () =>
                    {
                        string e = VolumeOps.AssignLetter(n, p.Number, '\0');
                        letter = DiskIssues.CurrentLetter(n, p.Number);
                        return letter != '\0' ? null : (e ?? L.T("Windows не назначила букву."));
                    };
                    if (!await RunFixOp(title, op)) return;
                    try { DiskIssues.OpenUnlock(letter); } catch (Exception ex) { FxMessage.Show(this, ex.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Error); }
                    return;
                }
                default: return;
            }
            Telemetry.Count("action.issue_" + id);
            if (await RunFixOp(title, op) && done != null)
                FxMessage.Show(this, done, title, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        void ShowCreated(char letter, string fs)
        {
            if (letter != '\0')
            {
                if (FxMessage.Show(this, L.F("Том {0}: ({1}) готов. Открыть его в Проводнике?", letter, fs), L.T("Готово"), MessageBoxButtons.YesNo, MessageBoxIcon.Information) == Ui.DialogResult.Yes)
                    OpenVolume(letter);
            }
            else FxMessage.Show(this, L.F("Том ({0}) готов.", fs), L.T("Готово"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        /// <summary>Runs a fix off the UI thread, shows the error if any and reloads the disks. True on success.</summary>
        async Task<bool> RunFixOp(string title, Func<string> op)
        {
            SetBusy(true);
            string err;
            try { err = await Task.Run(op); }
            catch (Exception ex) { err = ex.Message; }
            SetBusy(false);
            if (err != null)
                FxMessage.Show(this, err, L.F("{0}: ошибка", title), MessageBoxButtons.OK, MessageBoxIcon.Error);
            RefreshDisks();
            return err == null;
        }

        async void InitDisk(DiskInfo d)
        {
            if (d.IsProtected) return;
            int n = d.Number;
            bool mbrOk = d.Size < (2UL << 40);
            var styles = mbrOk
                ? new[] { L.T("GPT — для современных компьютеров (рекомендуется)"), L.T("MBR — для старых компьютеров и устройств") }
                : new[] { L.T("GPT — для современных компьютеров (рекомендуется)") };
            int k = FxMessage.AskChoice(this, L.T("Инициализировать диск?"),
                L.F("На диске {0} будет создана таблица разделов. Если на нём были данные, которые Windows не видит, они станут недоступны.", DiskTitle(d)) +
                (mbrOk ? "" : "\n" + L.T("MBR недоступна: диск больше 2 ТБ.")),
                L.T("Стиль разделов"), styles, 0, L.T("Инициализировать"), true);
            if (k < 0) return;
            string style = k == 1 ? "MBR" : "GPT";
            Telemetry.Count("action.issue_init");
            if (!await RunFixOp(L.T("Инициализация диска"), () => DiskIssues.Initialize(d, style))) return;

            ulong usable = (ulong)Math.Max(0, Wiper.UsableMB(d, style)) << 20;
            string fs = AskFs(L.T("Создать том?"), L.F("Диск инициализирован ({0}). Создать на нём том на всё место ({1}), чтобы он появился в Проводнике?", style, DiskService.FormatSize(usable)), L.T("Создать том"), false, usable);
            if (fs == null) return;
            while (loading) await Task.Delay(100);   // RunFixOp started a reload; let it finish so the page is not rebuilt mid-way
            char letter = '\0';
            if (await RunFixOp(L.T("Создание тома"), () => DiskIssues.CreateVolume(n, 0, fs, "", out letter)))
                ShowCreated(letter, fs);
        }
    }
}
