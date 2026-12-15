// UMO_Kor_Launcher.exe: the program players start for the Windows edition.
// 1. Checks that the game data and the PC texture cache are in place (existence only).
// 2. If something is missing, explains it and places the data from the two archives
//    in the Archive folder, then converts textures, with a progress bar.
// 3. Checks GitHub for a newer release and offers to update.
// 4. Starts the game.
// When nothing needs doing, no window is shown.
// Compile with Build-GameLauncher.ps1 (C# 5, .NET Framework 4.7.2).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class LauncherProgram
{
    [STAThread]
    private static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string root = Path.GetDirectoryName(Path.GetFullPath(Application.ExecutablePath));
        bool created;
        using (var mutex = new Mutex(true, "UMO_Kor_Launcher_" + Launcher.Sha256Text(root.ToLowerInvariant()).Substring(0, 16), out created))
        {
            if (!created)
                return 0;
            try
            {
                return new Launcher(root, args).Run();
            }
            catch (Exception e)
            {
                MessageBox.Show("런처에서 오류가 났습니다.\r\n\r\n" + e.Message, Launcher.Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }
    }
}

internal sealed class Launcher
{
    public const string Title = "우타마크로스";
    // Must match CACHE_FORMAT in Tools/Windows/prepare_texture_cache.py (Build-GameLauncher.ps1 checks this).
    public const string ConverterFormat = "unitypy-bc1-bc7-lz4-v2";
    public const string ArchiveName = "UtaMacrossDataArchive.zip";
    public const string PatchName = "UtaMacrossDataArchivePCPatch.zip";
    public const string DataGuideUrl = "https://umo.xele.org/getting-started/installation/install-pc/";
    public const string WindowsGamePrefix = "UMO_Kor_Windows_Game-";
    private const string OfficialLoginBonusUrl = "http://umo.xele.org:8000/offcial-login-bonuses_1_Android.zip";
    private const string OfficialLoginBonusFile = "offcial-login-bonuses_1_Android.zip";
    private const string OfficialLoginBonusPackage = "offcial-login-bonuses";
    private const string OfficialLoginBonusSha256 = "2888712f6b1774542fa4a1c2d6af425ae3616c6ba2a947f81ed5a48428fba4cc";
    private static readonly string[] ManifestNames = { "RequestGetDB.json", "RequestGetFiles.json", "RequestMaster.json", "RequestPlayerAccount.json" };
    private static readonly string[] YamiMembers = { "freyja", "mikumo", "kaname", "makina", "reina" };
    // A game folder path longer than this risks file paths over 260 characters inside the game.
    private const int SafeRootLength = 150;

    private readonly string root;
    private readonly string[] args;

    public Launcher(string root, string[] args)
    {
        this.root = root;
        this.args = args;
    }

    private string GameExe { get { return Path.Combine(root, "UMO_Kor.exe"); } }
    private string DataRoot { get { return Path.Combine(root, "Data"); } }
    public string ArchiveFolder { get { return Path.Combine(root, "Archive"); } }
    private string SetupFolder { get { return Path.Combine(root, "Setup"); } }
    private string ConverterExe { get { return Path.Combine(SetupFolder, "TextureConverter", "UMO_TextureConverter.exe"); } }
    private string UpdateFolder { get { return Path.Combine(root, ".umo-update"); } }
    private string InstallStateFile { get { return Path.Combine(DataRoot, ".umo-install.txt"); } }
    private string CacheStateFile { get { return Path.Combine(DataRoot, "WindowsCache", ".umo-cache.txt"); } }
    public string LogFile { get { return Path.Combine(root, "UMO_Kor_Launcher.log"); } }

    public int Run()
    {
        if (!File.Exists(GameExe))
        {
            MessageBox.Show("UMO_Kor.exe를 찾지 못했습니다. 런처는 게임 폴더 안에 있어야 합니다.", Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
        try { Directory.CreateDirectory(LongPath(ArchiveFolder)); } catch { }
        bool skipUpdate = HasArgument("--no-update");

        SetupNeeds needs = Inspect();
        if (HasArgument("--setup-only"))
            return RunSetupWithoutWindow(needs);
        if (needs.Any)
        {
            Log("Setup needed: " + needs);
            using (var form = new SetupForm(this, needs))
            {
                Application.Run(form);
                if (!form.StartGame)
                    return 0;
            }
        }
        if (!skipUpdate && Updater.OfferUpdate(this))
            return 0; // the update step restarts the launcher when it is done
        return StartGame();
    }

    private bool HasArgument(string name)
    {
        return args.Any(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
    }

    // For testing and troubleshooting: do the setup steps without any window and exit.
    // Exit code 0 = ready, 2 = archives missing, 1 = failed. Progress goes to the log.
    private int RunSetupWithoutWindow(SetupNeeds needs)
    {
        Log("Setup-only run: " + (needs.Any ? needs.Reason : "nothing to do"));
        if (!needs.Any)
            return 0;
        if (needs.ArchivesMissing)
            return 2;
        try
        {
            RunSetup(needs, new LogProgress(this), CancellationToken.None);
            return 0;
        }
        catch (Exception e)
        {
            Log("Setup failed: " + e);
            return 1;
        }
    }

    private sealed class LogProgress : IProgressSink
    {
        private readonly Launcher launcher;
        private string last = "";
        private int lastPermille = -100;
        public LogProgress(Launcher launcher) { this.launcher = launcher; }
        public void Report(string step, string detail, int permille)
        {
            if (step == last && permille >= 0 && permille - lastPermille < 50)
                return;
            last = step;
            lastPermille = permille;
            launcher.Log(step + ": " + detail);
        }
    }

    private int StartGame()
    {
        Process.Start(new ProcessStartInfo(GameExe, "-umo-launcher") { WorkingDirectory = root, UseShellExecute = false });
        return 0;
    }

    // ---------- 1. Existence check (no hashing, so it stays fast) ----------

    public sealed class SetupNeeds
    {
        public bool Extract, Dlc, Convert, ArchivesMissing;
        public string ArchivePath, PatchPath, Reason;
        public bool Any { get { return Extract || Dlc || Convert; } }
        public override string ToString() { return Reason; }
    }

    public SetupNeeds Inspect()
    {
        var needs = new SetupNeeds();
        var reasons = new List<string>();
        needs.ArchivePath = FindArchive(ArchiveName);
        needs.PatchPath = FindArchive(PatchName);
        Dictionary<string, string> install = ReadState(InstallStateFile);
        string android = Path.Combine(DataRoot, "android");
        string db = Path.Combine(DataRoot, "db");
        bool dataPresent = Directory.Exists(LongPath(android)) &&
            Directory.EnumerateFiles(LongPath(android), "*.xab", SearchOption.AllDirectories).Any() &&
            Directory.Exists(LongPath(db)) && Directory.GetFiles(LongPath(db), "*.dat").Length >= 4;
        if (!dataPresent)
        {
            needs.Extract = true;
            reasons.Add("game data missing");
        }
        else if (install == null)
        {
            // Data placed by the PC build assistant or an older version: keep it.
            install = new Dictionary<string, string>
            {
                { "archive", needs.ArchivePath == null ? "" : FileStamp(needs.ArchivePath) },
                { "patch", needs.PatchPath == null ? "" : FileStamp(needs.PatchPath) },
                { "stamp", DateTime.UtcNow.Ticks.ToString() },
            };
            WriteState(InstallStateFile, install);
            reasons.Add("adopted existing data");
        }
        else if (needs.ArchivePath != null && needs.PatchPath != null &&
                 (Changed(Get(install, "archive"), needs.ArchivePath) || Changed(Get(install, "patch"), needs.PatchPath)))
        {
            needs.Extract = true;
            reasons.Add("archives changed");
        }
        needs.ArchivesMissing = needs.Extract && (needs.ArchivePath == null || needs.PatchPath == null);
        foreach (string name in ManifestNames)
            if (!File.Exists(LongPath(Path.Combine(DataRoot, name))))
                throw new FileNotFoundException("게임 파일이 빠져 있습니다: Data\\" + name + "\r\n게임 ZIP을 다시 받아 압축을 풀어 주세요.");
        foreach (string member in YamiMembers)
        {
            string package = "yamiQray_" + member;
            if (!File.Exists(LongPath(Path.Combine(DataRoot, "dlc", package, "dlc.json"))) &&
                !File.Exists(LongPath(Path.Combine(DataRoot, "dlc", "_" + package, "dlc.json"))))
            {
                needs.Dlc = true;
                reasons.Add("bundled DLC missing");
                break;
            }
        }
        Dictionary<string, string> cache = ReadState(CacheStateFile);
        if (needs.Extract || needs.Dlc || cache == null || Get(cache, "format") != ConverterFormat ||
            Get(cache, "complete") != "1" || install == null || Get(cache, "install") != Get(install, "stamp") ||
            Get(cache, "dlc") != DlcList())
        {
            needs.Convert = true;
            reasons.Add("texture cache not current");
        }
        needs.Reason = string.Join(", ", reasons);
        return needs;
    }

    private static bool Changed(string recorded, string path)
    {
        return !string.IsNullOrEmpty(recorded) && recorded != FileStamp(path);
    }

    private string FindArchive(string name)
    {
        foreach (string folder in new[] { ArchiveFolder, root })
        {
            string path = Path.Combine(folder, name);
            if (File.Exists(LongPath(path)))
                return path;
        }
        return null;
    }

    // DLC folder names without the "_" (switched off) prefix: switching a DLC on or off
    // reuses its cache, but a newly added DLC needs converting.
    private string DlcList()
    {
        string dlc = Path.Combine(DataRoot, "dlc");
        if (!Directory.Exists(LongPath(dlc)))
            return "";
        return string.Join(";", Directory.GetDirectories(LongPath(dlc))
            .Select(d => Path.GetFileName(d))
            .Where(n => !n.StartsWith(".", StringComparison.Ordinal))
            .Select(n => n.TrimStart('_').ToLowerInvariant())
            .Distinct().OrderBy(n => n, StringComparer.Ordinal));
    }

    // ---------- 2. Setup: place data, install bundled DLC, convert textures ----------

    public void RunSetup(SetupNeeds needs, IProgressSink ui, CancellationToken cancel)
    {
        if (root.Length > SafeRootLength)
            Log("Warning: long game folder path (" + root.Length + " characters)");
        if (needs.Extract)
        {
            CheckFreeSpace(needs, ui);
            ExtractMapped(needs.ArchivePath, "data/", DataRoot, "1/4 게임 데이터 배치", ui, cancel);
            ExtractMapped(needs.PatchPath, "db/", Path.Combine(DataRoot, "db"), "2/4 PC 패치 배치", ui, cancel);
            WriteState(InstallStateFile, new Dictionary<string, string>
            {
                { "archive", FileStamp(needs.ArchivePath) },
                { "patch", FileStamp(needs.PatchPath) },
                { "stamp", DateTime.UtcNow.Ticks.ToString() },
            });
        }
        ui.Report("3/4 DLC 준비", "기본 DLC를 설치하고 있습니다.", -1);
        InstallBundledDlc();
        InstallOfficialLoginBonus(ui);
        Convert(ui, cancel);
    }

    private void CheckFreeSpace(SetupNeeds needs, IProgressSink ui)
    {
        try
        {
            long required = 0;
            foreach (string zip in new[] { needs.ArchivePath, needs.PatchPath })
                using (ZipArchive archive = ZipFile.OpenRead(LongPath(zip)))
                    required += archive.Entries.Sum(e => e.Length);
            // Placed data plus the converted texture cache (about the same size again), with some room.
            required = required * 2 + (2L << 30);
            var drive = new DriveInfo(Path.GetPathRoot(root));
            if (drive.AvailableFreeSpace < required)
                throw new IOException(string.Format("디스크 공간이 부족합니다. 필요: 약 {0:N0}GB, 남은 공간: {1:N0}GB", required >> 30, drive.AvailableFreeSpace >> 30));
        }
        catch (IOException) { throw; }
        catch (Exception e) { Log("Free space check skipped: " + e.Message); }
    }

    private void ExtractMapped(string zipPath, string prefix, string destination, string step, IProgressSink ui, CancellationToken cancel)
    {
        Log("Extract " + zipPath + " -> " + destination);
        string target = Path.GetFullPath(destination).TrimEnd('\\') + "\\";
        using (ZipArchive zip = ZipFile.OpenRead(LongPath(zipPath)))
        {
            List<ZipArchiveEntry> entries = zip.Entries.Where(e => e.FullName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(e.Name)).ToList();
            if (entries.Count == 0)
                throw new InvalidDataException(Path.GetFileName(zipPath) + " 안에 " + prefix + " 폴더가 없습니다. 올바른 파일인지 확인해 주세요.");
            long total = Math.Max(1, entries.Sum(e => e.Length)), done = 0;
            int count = 0;
            foreach (ZipArchiveEntry entry in entries)
            {
                cancel.ThrowIfCancellationRequested();
                string relative = entry.FullName.Substring(prefix.Length).Replace('/', '\\');
                count++;
                // The game ships newer request manifests than the archive.
                if (relative.IndexOf('\\') < 0 && ManifestNames.Contains(relative, StringComparer.OrdinalIgnoreCase))
                    continue;
                string file = Path.GetFullPath(Path.Combine(target, relative));
                if (!file.StartsWith(target, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("ZIP 경로가 게임 폴더를 벗어납니다: " + entry.FullName);
                string longFile = LongPath(file);
                Directory.CreateDirectory(Path.GetDirectoryName(longFile));
                if (!(File.Exists(longFile) && new FileInfo(longFile).Length == entry.Length))
                {
                    string temporary = longFile + ".umo-part";
                    using (Stream input = entry.Open())
                    using (var output = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                        input.CopyTo(output);
                    if (new FileInfo(temporary).Length != entry.Length)
                        throw new InvalidDataException("압축 해제 크기가 다릅니다: " + entry.FullName);
                    if (File.Exists(longFile))
                        File.Delete(longFile);
                    File.Move(temporary, longFile);
                }
                done += entry.Length;
                if (count % 50 == 0 || count == entries.Count)
                    ui.Report(step, string.Format("{0:N0} / {1:N0}개 파일", count, entries.Count), (int)(done * 1000 / total));
            }
        }
    }

    private void InstallBundledDlc()
    {
        string dlcRoot = Path.Combine(DataRoot, "dlc");
        Directory.CreateDirectory(LongPath(dlcRoot));
        foreach (string member in YamiMembers)
        {
            string package = "yamiQray_" + member;
            string enabled = Path.Combine(dlcRoot, package), disabled = Path.Combine(dlcRoot, "_" + package);
            if (File.Exists(LongPath(Path.Combine(enabled, "dlc.json"))) || File.Exists(LongPath(Path.Combine(disabled, "dlc.json"))))
                continue;
            string zip = Path.Combine(SetupFolder, "BundledDlc", package + "_1_Android.zip");
            if (!File.Exists(LongPath(zip)))
            {
                Log("Bundled DLC not found: " + zip);
                continue;
            }
            string staging = Path.Combine(dlcRoot, "." + package + "-install");
            DeleteTree(staging);
            ExtractWholeZip(zip, staging);
            string info = File.ReadAllText(LongPath(Path.Combine(staging, "dlc.json")));
            if (info.IndexOf("\"" + package + "\"", StringComparison.Ordinal) < 0)
                throw new InvalidDataException("기본 DLC 파일이 올바르지 않습니다: " + package);
            // Optional DLC is installed switched off; players turn it on in the DLC menu.
            Directory.Move(LongPath(staging), LongPath(disabled));
            Log("Installed bundled DLC (off): " + package);
        }
    }

    private void InstallOfficialLoginBonus(IProgressSink ui)
    {
        string dlcRoot = Path.Combine(DataRoot, "dlc");
        string install = Path.Combine(dlcRoot, OfficialLoginBonusPackage);
        if (File.Exists(LongPath(Path.Combine(install, "dlc.json"))) || File.Exists(LongPath(Path.Combine(dlcRoot, "_" + OfficialLoginBonusPackage, "dlc.json"))))
            return;
        try
        {
            string zip = Path.Combine(ArchiveFolder, OfficialLoginBonusFile);
            if (!File.Exists(LongPath(zip)) || Sha256File(zip) != OfficialLoginBonusSha256)
            {
                ui.Report("3/4 DLC 준비", "공식 로그인 보너스 DLC를 내려받고 있습니다.", -1);
                using (var client = new WebClient())
                    client.DownloadFile(OfficialLoginBonusUrl, LongPath(zip));
            }
            if (Sha256File(zip) != OfficialLoginBonusSha256)
                throw new InvalidDataException("파일 검증 실패");
            string staging = Path.Combine(dlcRoot, "." + OfficialLoginBonusPackage + "-install");
            DeleteTree(staging);
            ExtractWholeZip(zip, staging);
            if (File.ReadAllText(LongPath(Path.Combine(staging, "dlc.json"))).IndexOf("\"package_name\":\"" + OfficialLoginBonusPackage + "\"", StringComparison.Ordinal) < 0)
                throw new InvalidDataException("DLC 구조가 올바르지 않습니다.");
            Directory.Move(LongPath(staging), LongPath(install));
            Log("Installed official login bonus DLC");
        }
        catch (Exception e)
        {
            // Not required to play; it is tried again on the next setup.
            Log("Official login bonus DLC skipped: " + e.Message);
        }
    }

    private void Convert(IProgressSink ui, CancellationToken cancel)
    {
        if (!File.Exists(ConverterExe))
            throw new FileNotFoundException("텍스처 변환기가 없습니다: Setup\\TextureConverter\r\n게임 ZIP을 다시 받아 압축을 풀어 주세요.");
        ui.Report("4/4 PC용 텍스처 변환", "변환할 파일을 찾고 있습니다.", -1);
        int workers = Math.Max(1, Math.Min(8, Environment.ProcessorCount - 1));
        var start = new ProcessStartInfo(ConverterExe,
            "--all --workers " + workers + " --data-root " + Quote(DataRoot) + " --master " + Quote(Path.Combine(DataRoot, "RequestMaster.json")))
        {
            WorkingDirectory = Path.GetDirectoryName(ConverterExe),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        start.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
        start.EnvironmentVariables["PYTHONUTF8"] = "1";
        var errors = new List<string>();
        var progress = new Regex("^(\\d+)/(\\d+) ");
        using (Process process = Process.Start(start))
        using (cancel.Register(() => { try { if (!process.HasExited) KillTree(process.Id); } catch { } }))
        {
            process.ErrorDataReceived += (s, e) => { if (e.Data != null) Log("converter: " + e.Data); };
            process.BeginErrorReadLine();
            string line;
            while ((line = process.StandardOutput.ReadLine()) != null)
            {
                Match m = progress.Match(line);
                if (m.Success)
                {
                    int index = int.Parse(m.Groups[1].Value), total = Math.Max(1, int.Parse(m.Groups[2].Value));
                    ui.Report("4/4 PC용 텍스처 변환", string.Format("{0:N0} / {1:N0}개 파일 (처음에는 오래 걸립니다)", index, total), (int)(index * 1000L / total));
                    if (line.IndexOf("\"status\": \"error\"", StringComparison.Ordinal) >= 0)
                    {
                        errors.Add(line);
                        Log(line);
                    }
                }
                else
                    Log("converter: " + line);
            }
            process.WaitForExit();
            cancel.ThrowIfCancellationRequested();
            if (process.ExitCode != 0)
                throw new ConversionException(errors.Count, errors.Take(3).ToArray());
        }
        Dictionary<string, string> install = ReadState(InstallStateFile);
        WriteState(CacheStateFile, new Dictionary<string, string>
        {
            { "format", ConverterFormat },
            { "install", install == null ? "" : Get(install, "stamp") },
            { "dlc", DlcList() },
            { "complete", "1" },
        });
        Log("Texture conversion complete");
    }

    public sealed class ConversionException : Exception
    {
        public ConversionException(int count, string[] samples)
            : base(string.Format("텍스처 {0}개를 변환하지 못했습니다.", count) + (samples.Length > 0 ? "\r\n\r\n" + string.Join("\r\n", samples.Select(s => s.Length > 300 ? s.Substring(0, 300) + "..." : s)) : "")) { }
    }

    // ---------- helpers ----------

    // Windows paths over 260 characters need the extended-length prefix (.NET 4.6.2+).
    public static string LongPath(string path)
    {
        string full = Path.GetFullPath(path);
        if (full.StartsWith(@"\\?\", StringComparison.Ordinal))
            return full;
        if (full.StartsWith(@"\\", StringComparison.Ordinal))
            return @"\\?\UNC\" + full.Substring(2);
        return @"\\?\" + full;
    }

    public static string Quote(string value)
    {
        return "\"" + value.TrimEnd('\\') + "\"";
    }

    private static string FileStamp(string path)
    {
        var info = new FileInfo(LongPath(path));
        return info.Length + ":" + info.LastWriteTimeUtc.Ticks;
    }

    private static string Get(Dictionary<string, string> map, string key)
    {
        string value;
        return map != null && map.TryGetValue(key, out value) ? value : null;
    }

    private static Dictionary<string, string> ReadState(string path)
    {
        try
        {
            if (!File.Exists(LongPath(path)))
                return null;
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string line in File.ReadAllLines(LongPath(path), Encoding.UTF8))
            {
                int split = line.IndexOf('=');
                if (split > 0)
                    map[line.Substring(0, split)] = line.Substring(split + 1);
            }
            return map;
        }
        catch { return null; }
    }

    private static void WriteState(string path, Dictionary<string, string> values)
    {
        string full = LongPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full));
        File.WriteAllLines(full + ".tmp", values.Select(p => p.Key + "=" + p.Value), new UTF8Encoding(false));
        if (File.Exists(full))
            File.Delete(full);
        File.Move(full + ".tmp", full);
    }

    private static void ExtractWholeZip(string zipPath, string destination)
    {
        string target = Path.GetFullPath(destination).TrimEnd('\\') + "\\";
        using (ZipArchive zip = ZipFile.OpenRead(LongPath(zipPath)))
            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                string file = Path.GetFullPath(Path.Combine(target, entry.FullName.Replace('/', '\\')));
                if (!file.StartsWith(target, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("ZIP 경로가 대상 폴더를 벗어납니다: " + entry.FullName);
                if (string.IsNullOrEmpty(entry.Name))
                {
                    Directory.CreateDirectory(LongPath(file));
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(LongPath(file)));
                using (Stream input = entry.Open())
                using (var output = new FileStream(LongPath(file), FileMode.Create, FileAccess.Write, FileShare.None))
                    input.CopyTo(output);
            }
    }

    public static void DeleteTree(string path)
    {
        string full = LongPath(path);
        if (Directory.Exists(full))
            Directory.Delete(full, true);
    }

    public static string Sha256File(string path)
    {
        using (var sha = SHA256.Create())
        using (var input = new FileStream(LongPath(path), FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))
            return BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
    }

    public static string Sha256Text(string text)
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", "").ToLowerInvariant();
    }

    private static void KillTree(int pid)
    {
        using (Process kill = Process.Start(new ProcessStartInfo("taskkill.exe", "/PID " + pid + " /T /F") { UseShellExecute = false, CreateNoWindow = true }))
            kill.WaitForExit(10000);
    }

    public void Log(string text)
    {
        try { File.AppendAllText(LongPath(LogFile), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + text + "\r\n", new UTF8Encoding(false)); }
        catch { }
    }

    public string Root { get { return root; } }
}

internal interface IProgressSink
{
    // permille: 0-1000, or -1 for "working, no known progress".
    void Report(string step, string detail, int permille);
}

internal sealed class SetupForm : Form, IProgressSink
{
    private readonly Launcher launcher;
    private Launcher.SetupNeeds needs;
    private readonly Label heading = new Label(), body = new Label(), detail = new Label();
    private readonly ProgressBar bar = new ProgressBar();
    private readonly Button primary = new Button(), secondary = new Button(), tertiary = new Button();
    private CancellationTokenSource cancel;
    private bool working;

    public bool StartGame { get; private set; }

    public SetupForm(Launcher launcher, Launcher.SetupNeeds needs)
    {
        this.launcher = launcher;
        this.needs = needs;
        Text = Launcher.Title;
        Font = new Font("Malgun Gothic", 10f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(620, 300);
        try { Icon = Icon.ExtractAssociatedIcon(Path.Combine(launcher.Root, "UMO_Kor.exe")); } catch { }

        heading.SetBounds(24, 18, 572, 32);
        heading.Font = new Font(Font.FontFamily, 14f, FontStyle.Bold);
        body.SetBounds(24, 56, 572, 120);
        detail.SetBounds(24, 182, 572, 24);
        bar.SetBounds(24, 208, 572, 22);
        bar.Maximum = 1000;
        primary.SetBounds(436, 248, 160, 36);
        secondary.SetBounds(266, 248, 160, 36);
        tertiary.SetBounds(24, 248, 200, 36);
        Controls.AddRange(new Control[] { heading, body, detail, bar, primary, secondary, tertiary });
        primary.Click += delegate { OnPrimary(); };
        secondary.Click += delegate { OnSecondary(); };
        tertiary.Click += delegate { OnTertiary(); };
        FormClosing += OnClosing;
        Shown += delegate { ShowState(); };
    }

    private enum Mode { NeedArchives, Working, Failed, PartialFailure, Done }
    private Mode mode;

    private void ShowState()
    {
        if (needs.ArchivesMissing)
        {
            SetMode(Mode.NeedArchives);
            return;
        }
        Begin();
    }

    private void SetMode(Mode next, string message = null)
    {
        mode = next;
        primary.Visible = secondary.Visible = tertiary.Visible = true;
        bar.Visible = detail.Visible = next == Mode.Working;
        switch (next)
        {
            case Mode.NeedArchives:
                heading.Text = "게임 데이터 파일이 필요합니다";
                body.Text = "처음 실행하려면 아래 두 파일을 게임 폴더 안 Archive 폴더에 넣어 주세요.\r\n\r\n" +
                    "  • " + Launcher.ArchiveName + "\r\n  • " + Launcher.PatchName + "\r\n\r\n" +
                    "넣은 뒤 [다시 확인]을 누르면 자동으로 준비를 시작합니다.";
                primary.Text = "다시 확인";
                secondary.Text = "Archive 폴더 열기";
                tertiary.Text = "받는 곳 안내 페이지";
                break;
            case Mode.Working:
                heading.Text = "처음 실행 준비 중";
                body.Text = "게임 데이터를 배치하고 PC용 텍스처로 변환하고 있습니다.\r\n처음 한 번만 하며, PC에 따라 30분 이상 걸릴 수 있습니다.\r\n\r\n창을 닫으면 중단되고, 다음에 실행할 때 이어서 진행합니다.";
                primary.Text = "중단";
                secondary.Visible = tertiary.Visible = false;
                break;
            case Mode.Failed:
                heading.Text = "준비하지 못했습니다";
                body.Text = message + "\r\n\r\n기록: " + launcher.LogFile;
                primary.Text = "다시 시도";
                secondary.Text = "닫기";
                tertiary.Text = "Archive 폴더 열기";
                break;
            case Mode.PartialFailure:
                heading.Text = "일부 텍스처를 변환하지 못했습니다";
                body.Text = message + "\r\n\r\n그대로 실행하면 일부 그림이 깨져 보일 수 있습니다. 기록: " + launcher.LogFile;
                primary.Text = "다시 시도";
                secondary.Text = "그래도 게임 실행";
                tertiary.Visible = false;
                break;
            case Mode.Done:
                heading.Text = "준비가 끝났습니다";
                body.Text = message ?? "";
                primary.Text = "게임 실행";
                secondary.Visible = tertiary.Visible = false;
                break;
        }
    }

    private void OnPrimary()
    {
        switch (mode)
        {
            case Mode.NeedArchives:
            case Mode.Failed:
            case Mode.PartialFailure:
                try { needs = launcher.Inspect(); }
                catch (Exception e) { SetMode(Mode.Failed, e.Message); return; }
                if (!needs.Any) { Finish(); return; }
                ShowState();
                break;
            case Mode.Working:
                if (cancel != null) cancel.Cancel();
                break;
            case Mode.Done:
                Finish();
                break;
        }
    }

    private void OnSecondary()
    {
        switch (mode)
        {
            case Mode.NeedArchives:
                Process.Start("explorer.exe", Launcher.Quote(launcher.ArchiveFolder));
                break;
            case Mode.Failed:
                Close();
                break;
            case Mode.PartialFailure:
                Finish();
                break;
        }
    }

    private void OnTertiary()
    {
        if (mode == Mode.NeedArchives)
            Process.Start(Launcher.DataGuideUrl);
        else if (mode == Mode.Failed)
            Process.Start("explorer.exe", Launcher.Quote(launcher.ArchiveFolder));
    }

    private void Finish()
    {
        StartGame = true;
        Close();
    }

    private void Begin()
    {
        SetMode(Mode.Working);
        bar.Style = ProgressBarStyle.Marquee;
        cancel = new CancellationTokenSource();
        working = true;
        bool extracted = needs.Extract;
        Task.Factory.StartNew(() => launcher.RunSetup(needs, this, cancel.Token), TaskCreationOptions.LongRunning)
            .ContinueWith(t => { if (IsDisposed) return; try { BeginInvoke(new Action(() =>
            {
                working = false;
                if (t.IsFaulted)
                {
                    Exception e = t.Exception.GetBaseException();
                    launcher.Log("Setup failed: " + e);
                    if (e is OperationCanceledException) { Close(); return; }
                    SetMode(e is Launcher.ConversionException ? Mode.PartialFailure : Mode.Failed, e.Message);
                    return;
                }
                if (t.IsCanceled) { Close(); return; }
                SetMode(Mode.Done, extracted
                    ? "이제 Archive 폴더의 ZIP 두 개는 지워도 됩니다. 다음부터는 바로 게임이 실행됩니다."
                    : "다음부터는 바로 게임이 실행됩니다.");
            })); } catch (InvalidOperationException) { } });
    }

    public void Report(string step, string detailText, int permille)
    {
        if (IsDisposed || !IsHandleCreated)
            return;
        try { BeginInvoke(new Action(() =>
        {
            heading.Text = step;
            detail.Text = detailText;
            if (permille < 0)
                bar.Style = ProgressBarStyle.Marquee;
            else
            {
                bar.Style = ProgressBarStyle.Continuous;
                bar.Value = Math.Max(0, Math.Min(1000, permille));
            }
        })); }
        catch (InvalidOperationException) { }
    }

    private void OnClosing(object sender, FormClosingEventArgs e)
    {
        if (!working)
            return;
        if (MessageBox.Show(this, "준비를 중단할까요? 다음에 실행할 때 이어서 진행합니다.", Launcher.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
        {
            e.Cancel = true;
            return;
        }
        if (cancel != null)
            cancel.Cancel();
    }
}

// ---------- 3. Update check ----------

internal static class Updater
{
    // Returns true when an update was started (the launcher should exit).
    public static bool OfferUpdate(Launcher launcher)
    {
        string json;
        try
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create(UMOKoreanVersion.LatestReleaseApi);
            request.UserAgent = "UMO-Kor-Launcher";
            request.Accept = "application/vnd.github+json";
            request.Timeout = 5000;
            request.ReadWriteTimeout = 5000;
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                json = reader.ReadToEnd();
        }
        catch (Exception e)
        {
            launcher.Log("Update check skipped: " + e.Message);
            return false;
        }
        Match tag = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
        if (!tag.Success)
            return false;
        string latestTag = tag.Groups[1].Value;
        if (!IsNewer(latestTag.TrimStart('v', 'V'), UMOKoreanVersion.Current))
            return false;
        string skipFile = Path.Combine(launcher.Root, ".umo-update", "skip.txt");
        try { if (File.Exists(skipFile) && File.ReadAllText(skipFile).Trim() == latestTag) return false; } catch { }
        string url = null, sha = null, name = null;
        long size = 0;
        var wanted = new Regex("^" + Launcher.WindowsGamePrefix + ".+\\.zip$", RegexOptions.IgnoreCase);
        foreach (Match asset in Regex.Matches(json, "\"size\"\\s*:\\s*(\\d+)([^{}]*?)\"browser_download_url\"\\s*:\\s*\"([^\"]+)\""))
        {
            string candidate = asset.Groups[3].Value;
            string file = Uri.UnescapeDataString(candidate.Substring(candidate.LastIndexOf('/') + 1));
            if (!wanted.IsMatch(file))
                continue;
            url = candidate;
            name = file;
            long.TryParse(asset.Groups[1].Value, out size);
            Match digest = Regex.Match(asset.Groups[2].Value, "\"digest\"\\s*:\\s*\"sha256:([0-9a-fA-F]{64})\"");
            sha = digest.Success ? digest.Groups[1].Value.ToLowerInvariant() : null;
            break;
        }
        if (url == null)
        {
            launcher.Log("Release " + latestTag + " has no Windows game ZIP");
            return false;
        }
        using (var form = new UpdateForm(launcher, latestTag, url, name, size, sha))
        {
            Application.Run(form);
            if (form.Choice == UpdateForm.Result.Skip)
            {
                try { Directory.CreateDirectory(Path.GetDirectoryName(skipFile)); File.WriteAllText(skipFile, latestTag); } catch { }
                return false;
            }
            return form.Choice == UpdateForm.Result.Started;
        }
    }

    // Same rules as UMOAutoUpdater.IsNewer.
    public static bool IsNewer(string candidate, string current)
    {
        if ((candidate ?? "").IndexOf("-ko-", StringComparison.OrdinalIgnoreCase) >= 0)
            return false;
        Match a = Regex.Match(candidate ?? "", "^(\\d+)\\.(\\d+)\\.(\\d+)(.*)$");
        Match b = Regex.Match(current ?? "", "^(\\d+)\\.(\\d+)\\.(\\d+)(.*)$");
        if (!a.Success || !b.Success)
            return false;
        for (int i = 1; i <= 3; i++)
        {
            int x = int.Parse(a.Groups[i].Value), y = int.Parse(b.Groups[i].Value);
            if (x != y)
                return x > y;
        }
        string sa = a.Groups[4].Value, sb = b.Groups[4].Value;
        if (sa == sb)
            return false;
        if (sa.Length == 0)
            return true;
        if (sb.Length == 0)
            return false;
        return string.CompareOrdinal(sa, sb) > 0;
    }
}

internal sealed class UpdateForm : Form
{
    public enum Result { Later, Skip, Started }
    public Result Choice { get; private set; }

    private readonly Launcher launcher;
    private readonly string tag, url, name, sha;
    private readonly long size;
    private readonly Label heading = new Label(), body = new Label(), detail = new Label();
    private readonly ProgressBar bar = new ProgressBar();
    private readonly Button update = new Button(), later = new Button(), skip = new Button();
    private WebClient client;

    public UpdateForm(Launcher launcher, string tag, string url, string name, long size, string sha)
    {
        this.launcher = launcher; this.tag = tag; this.url = url; this.name = name; this.size = size; this.sha = sha;
        Choice = Result.Later;
        Text = Launcher.Title + " 업데이트";
        Font = new Font("Malgun Gothic", 10f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(560, 250);
        try { Icon = Icon.ExtractAssociatedIcon(Path.Combine(launcher.Root, "UMO_Kor.exe")); } catch { }
        heading.SetBounds(24, 18, 512, 32);
        heading.Font = new Font(Font.FontFamily, 14f, FontStyle.Bold);
        heading.Text = "새 버전 " + tag + "이(가) 나왔습니다";
        body.SetBounds(24, 56, 512, 80);
        body.Text = string.Format("지금 버전: {0}\r\n\r\n{1:N0}MB를 내려받아 게임 파일만 바꾼 뒤 다시 실행합니다.\r\n세이브와 게임 데이터는 그대로 유지됩니다.", UMOKoreanVersion.Current, size / 1048576.0);
        detail.SetBounds(24, 140, 512, 24);
        bar.SetBounds(24, 166, 512, 20);
        bar.Maximum = 1000;
        bar.Visible = detail.Visible = false;
        update.SetBounds(376, 200, 160, 34); update.Text = "지금 업데이트";
        later.SetBounds(206, 200, 160, 34); later.Text = "나중에";
        skip.SetBounds(24, 200, 170, 34); skip.Text = "이 버전 건너뛰기";
        Controls.AddRange(new Control[] { heading, body, detail, bar, update, later, skip });
        update.Click += delegate { Download(); };
        later.Click += delegate { Choice = Result.Later; Close(); };
        skip.Click += delegate { Choice = Result.Skip; Close(); };
        FormClosing += delegate { if (client != null && Choice != Result.Started) client.CancelAsync(); };
    }

    private string Folder { get { return Path.Combine(launcher.Root, ".umo-update"); } }

    private void Download()
    {
        update.Enabled = skip.Enabled = false;
        later.Text = "취소";
        bar.Visible = detail.Visible = true;
        try
        {
            Directory.CreateDirectory(Launcher.LongPath(Folder));
            string probe = Path.Combine(Folder, ".write-test");
            File.WriteAllText(Launcher.LongPath(probe), "ok");
            File.Delete(Launcher.LongPath(probe));
        }
        catch (Exception e)
        {
            Fail("게임 폴더에 파일을 쓸 수 없어 업데이트할 수 없습니다.\r\n" + e.Message + "\r\n\r\n게임 폴더를 Program Files 밖으로 옮겨 주세요.");
            return;
        }
        string zip = Path.Combine(Folder, name);
        string partial = zip + ".part";
        client = new WebClient();
        client.Headers[HttpRequestHeader.UserAgent] = "UMO-Kor-Launcher";
        client.DownloadProgressChanged += (s, e) =>
        {
            long total = e.TotalBytesToReceive > 0 ? e.TotalBytesToReceive : Math.Max(1, size);
            bar.Value = (int)Math.Min(1000, e.BytesReceived * 1000 / total);
            detail.Text = string.Format("{0:N0} / {1:N0}MB 받는 중", e.BytesReceived / 1048576.0, total / 1048576.0);
        };
        client.DownloadFileCompleted += (s, e) =>
        {
            if (e.Cancelled) return;
            if (e.Error != null) { Fail("내려받지 못했습니다: " + e.Error.Message); return; }
            Verify(partial, zip);
        };
        launcher.Log("Downloading update " + tag + ": " + url);
        client.DownloadFileAsync(new Uri(url), Launcher.LongPath(partial));
    }

    private void Verify(string partial, string zip)
    {
        detail.Text = "내려받은 파일을 확인하고 있습니다.";
        bar.Style = ProgressBarStyle.Marquee;
        Task.Factory.StartNew(() =>
        {
            var info = new FileInfo(Launcher.LongPath(partial));
            if (size > 0 && info.Length != size)
                throw new InvalidDataException("내려받은 파일 크기가 맞지 않습니다. 다시 시도해 주세요.");
            if (sha != null && Launcher.Sha256File(partial) != sha)
                throw new InvalidDataException("내려받은 파일이 손상되었습니다. 다시 시도해 주세요.");
            if (File.Exists(Launcher.LongPath(zip)))
                File.Delete(Launcher.LongPath(zip));
            File.Move(Launcher.LongPath(partial), Launcher.LongPath(zip));
        }).ContinueWith(t => BeginInvoke(new Action(() =>
        {
            if (t.IsFaulted) { Fail(t.Exception.GetBaseException().Message); return; }
            Apply(zip);
        })));
    }

    private void Apply(string zip)
    {
        try
        {
            string script = Path.Combine(Folder, "apply-update.ps1");
            string source = Path.Combine(launcher.Root, "Setup", "apply-update.ps1");
            File.Copy(Launcher.LongPath(source), Launcher.LongPath(script), true);
            string arguments = "-NoProfile -ExecutionPolicy Bypass -File " + Launcher.Quote(script) +
                " -Zip " + Launcher.Quote(zip) +
                " -Game " + Launcher.Quote(launcher.Root) +
                " -GamePid " + Process.GetCurrentProcess().Id +
                " -Exe " + Launcher.Quote(Application.ExecutablePath) +
                " -Log " + Launcher.Quote(Path.Combine(Folder, "apply-update.log"));
            Process.Start(new ProcessStartInfo("powershell.exe", arguments) { WorkingDirectory = Folder, UseShellExecute = true });
            launcher.Log("Applying update " + tag);
            Choice = Result.Started;
            Close();
        }
        catch (Exception e)
        {
            Fail("업데이트를 시작하지 못했습니다: " + e.Message);
        }
    }

    private void Fail(string message)
    {
        launcher.Log("Update failed: " + message);
        bar.Style = ProgressBarStyle.Continuous;
        bar.Visible = false;
        detail.Visible = true;
        detail.Text = "";
        body.Text = message + "\r\n\r\n[나중에]를 누르면 지금 버전으로 게임을 실행합니다.";
        later.Text = "나중에";
        update.Enabled = true;
        update.Text = "다시 시도";
        skip.Enabled = true;
    }
}
