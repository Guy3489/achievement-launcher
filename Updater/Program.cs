using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Forms;

namespace LauncherUpdate;

internal static class Program
{
    private const string App = "AchievementLauncher.exe";
    private static readonly string Work = AppDomain.CurrentDomain.BaseDirectory;

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 3 && args[1] == "remove" && int.TryParse(args[0], out int owner) &&
            Guid.TryParseExact(args[2], "N", out _))
            return Removal.Run(owner, args[2]);
        if (args.Length != 3 || !int.TryParse(args[0], out int pid) ||
            (args[1] != "portable" && args[1] != "setup") || args[2].Length != 64) return 2;
        string ticket = new DirectoryInfo(Work).Name;
        if (!Guid.TryParseExact(ticket, "N", out _)) return 2;
        bool portable = args[1] == "portable";
        string package = Path.Combine(Work, portable ? "update.zip" : "AchievementLauncher-Setup-win-x64.exe");
        string exe = null, root = null;
        bool closed = false;
        int code = 0;
        try
        {
            using var ready = EventWaitHandle.OpenExisting(@"Local\AL-Update-" + ticket);
            using var proceed = EventWaitHandle.OpenExisting(@"Local\AL-Apply-" + ticket);
            using var parent = Process.GetProcessById(pid);
            exe = parent.MainModule.FileName;
            root = Path.GetDirectoryName(exe);
            if (!string.Equals(Path.GetFileName(exe), App, StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(Path.Combine(root, "AchievementLauncher.dll")))
                throw new InvalidDataException("Не найдена папка лаунчера.");

            using var input = File.Open(package, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var sha = SHA256.Create();
            string digest = BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "");
            if (!string.Equals(digest, args[2], StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Контрольная сумма пакета изменилась.");
            input.Position = 0;
            using var files = portable ? new PortableFiles(root, input) : null;
            ready.Set();
            if (!parent.WaitForExit(45000)) throw new TimeoutException("Закройте лаунчер и повторите обновление.");
            // The user may close the window during preparation. Do not relaunch in that case.
            if (!proceed.WaitOne(0))
            {
                input.Dispose();
                try { File.Delete(package); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                return 3;
            }
            closed = true;
            if (portable) files.Apply();
            else
            {
                var info = new ProcessStartInfo(package)
                {
                    WorkingDirectory = Work, UseShellExecute = true,
                    Arguments = "/VERYSILENT /SUPPRESSMSGBOXES /SP- /NORESTART /NOCLOSEAPPLICATIONS /NORESTARTAPPLICATIONS /DIR=\"" + root + "\""
                };
                using var setup = Process.Start(info);
                if (setup == null) throw new IOException("Windows не запустила установщик.");
                setup.WaitForExit();
                if (setup.ExitCode != 0) throw new IOException("Установщик завершился с кодом " + setup.ExitCode + ".");
            }
        }
        catch (Exception ex)
        {
            code = 1;
            if (!closed)
            {
                try { File.WriteAllText(Path.Combine(Work, "error.txt"), ex.Message); } catch { }
                return code;
            }
            MessageBox.Show("Не удалось обновить лаунчер.\n" + ex.Message, "Achievement Launcher",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        try
        {
            using var self = Process.GetCurrentProcess();
            using var next = Process.Start(new ProcessStartInfo(exe) {
                WorkingDirectory = root, UseShellExecute = false,
                Arguments = "--after-update " + ticket + " " + self.Id
            });
            return code;
        }
        catch (Exception ex)
        {
            MessageBox.Show("Не удалось перезапустить лаунчер.\n" + ex.Message, "Achievement Launcher");
            return 1;
        }
    }

    private sealed class PortableFiles : IDisposable
    {
        private readonly string root, stage, incoming, backup;
        private readonly List<string> files = new();
        private bool keepBackup;

        internal PortableFiles(string root, Stream input)
        {
            this.root = root;
            stage = Path.Combine(root, ".al-update-" + Guid.NewGuid().ToString("N"));
            incoming = Path.Combine(stage, "new");
            backup = Path.Combine(stage, "old");
            try
            {
                Directory.CreateDirectory(incoming);
                using var zip = new ZipArchive(input, ZipArchiveMode.Read, true);
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                long remaining = 1024L * 1024 * 1024;
                foreach (var entry in zip.Entries)
                {
                    string name = entry.FullName.Replace('/', '\\');
                    if (name.EndsWith("\\")) continue;
                    if (Path.IsPathRooted(name) || name.Contains(":") ||
                        name.Split('\\').Any(s => s.Length == 0 || s.EndsWith(".") || s.EndsWith(" ")) ||
                        !seen.Add(name) || (remaining -= entry.Length) < 0)
                        throw new InvalidDataException("Недопустимый путь или размер файла в обновлении.");
                    string dest = Path.Combine(incoming, name);
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    using (var src = entry.Open())
                    using (var dst = File.Open(dest, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        src.CopyTo(dst);
                    files.Add(name);
                }
                if (!seen.Contains(App) || !seen.Contains("AchievementLauncher.dll") ||
                    !seen.Contains("AchievementLauncher.runtimeconfig.json"))
                    throw new InvalidDataException("В архиве отсутствуют файлы приложения.");
                files.RemoveAll(s => string.Equals(s, App, StringComparison.OrdinalIgnoreCase));
                files.Add(App);
            }
            catch { Dispose(); throw; }
        }

        internal void Apply()
        {
            var changed = new Stack<string>();
            try
            {
                foreach (string name in files)
                {
                    string dest = Path.Combine(root, name);
                    string source = Path.Combine(incoming, name);
                    string old = Path.Combine(backup, name);
                    string part = root;
                    foreach (string segment in name.Split('\\'))
                    {
                        part = Path.Combine(part, segment);
                        if ((File.Exists(part) || Directory.Exists(part)) &&
                            (File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0)
                            throw new IOException("Обнаружена ссылка в папке приложения.");
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    if (File.Exists(dest))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(old));
                        File.Replace(source, dest, old);
                    }
                    else File.Move(source, dest);
                    changed.Push(name);
                }
            }
            catch
            {
                foreach (var name in changed)
                {
                    string dest = Path.Combine(root, name);
                    string old = Path.Combine(backup, name);
                    try
                    {
                        if (File.Exists(old)) File.Replace(old, dest, null);
                        else File.Delete(dest);
                    }
                    catch { keepBackup = true; }
                }
                if (keepBackup) throw new IOException("Резервная копия сохранена в " + backup);
                throw;
            }
        }

        public void Dispose()
        {
            if (keepBackup) return;
            try { if (Directory.Exists(stage)) Directory.Delete(stage, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
