using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace TBHAutoStudio.Services;

public sealed class ModStatusSnapshot
{
    public bool HasFile { get; set; }
    public string Version { get; set; } = "1.0.0";
    public bool Auto { get; set; }
    public bool Paused { get; set; }
    public string Phase { get; set; } = "Idle";
    public int Cycles { get; set; }
    public int LastCount { get; set; } = -1;
    public int LastGrade { get; set; } = -1;
    public int LastChestOpens { get; set; }
    public int LastCorroded { get; set; }
    public int LastStashed { get; set; }
    public DateTime UpdatedUtc { get; set; }
}

public sealed class TbhConfigModel
{
    public bool AutoStart { get; set; } = true;
    public bool PauseOnActivity { get; set; } = true;
    public bool AutoOpenChest { get; set; } = true;
    public bool AutoCorrosion { get; set; } = true;
    public bool EnableSynthesis { get; set; } = true;
    public bool AutoOpenCube { get; set; } = true;
    public bool AutoOrganizeStash { get; set; } = true;
    public bool RepeatFullSynth { get; set; } = true;

    public int MaxGradeEquipment { get; set; } = 4;
    public int CorrosionMaxGradeDecoration { get; set; } = 3;
    public int CorrosionMaxGradeEngraving { get; set; } = 3;
    public int CorrosionMaxGradeCrafting { get; set; } = 3;
    public int CorrosionMaxGradeGear { get; set; } = -1;

    public int TabHighGear { get; set; } = 1;
    public int TabHighReliquary { get; set; } = 2;
    public int TabHighRelic { get; set; } = 3;
    public int TabLowRelicReliquary { get; set; } = 4;

    public bool StashOfferingMaterials { get; set; } = true;
    public bool StashDecorationMaterials { get; set; } = true;
    public bool StashEngravingMaterials { get; set; } = true;
    public bool StashCraftingMaterials { get; set; } = true;
    public bool StashInscriptionScrolls { get; set; } = true;
    public bool StashSoulstones { get; set; } = true;

    public int CycleIntervalSeconds { get; set; } = 120;
    public float AfterFillSeconds { get; set; } = 1.0f;
    public float AfterSynthesisSeconds { get; set; } = 4.0f;
    public float AfterCorrosionClickSeconds { get; set; } = 0.35f;
    public float ActivityIdleSeconds { get; set; } = 30.0f;

    public int MaxSynthRepeatsPerCycle { get; set; } = 10;
    public int MaxCorrosionBatchesPerCycle { get; set; } = 15;
    public int MaxChestOpensPerCycle { get; set; } = 40;
}

public sealed class AppPreferences
{
    public const string DefaultGitHubRepo = "HairNhor/TBHAuto";
    public string GameDir { get; set; } = "";
    public string GitHubRepo { get; set; } = DefaultGitHubRepo;
    public bool AutoCheckUpdates { get; set; } = true;
    public string Language { get; set; } = "vi";
}

public static class TbhService
{
    public const string BundledModVersion = "1.0.0";
    public const string SteamAppId = "3678970";

    private static readonly string CompanionDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "tbh-companion");

    public static readonly string StatusFilePath = Path.Combine(CompanionDir, "autosynth-status.json");
    public static readonly string CommandFilePath = Path.Combine(CompanionDir, "autosynth-cmd.txt");
    private static readonly string PrefsPath = Path.Combine(CompanionDir, "community-settings.json");

    public static readonly string[] GradeOptionsVi =
    {
        "0 - Thường", "1 - Không thường", "2 - Hiếm", "3 - Huyền thoại", "4 - Bất tử",
        "5 - Arcana", "6 - Siêu việt", "7 - Thiên giới", "8 - Thần thánh", "9 - Vũ trụ"
    };

    public static readonly string[] GradeOptionsEn =
    {
        "0 - Common", "1 - Uncommon", "2 - Rare", "3 - Legendary", "4 - Immortal",
        "5 - Arcana", "6 - Beyond", "7 - Celestial", "8 - Divine", "9 - Cosmic"
    };

    public static string[] GetGradeOptions(bool isEn) => isEn ? GradeOptionsEn : GradeOptionsVi;

    public static string[] GetOptionalGradeOptions(bool isEn)
    {
        string off = isEn ? "Off (Disabled)" : "Tắt (Không dùng)";
        return new[] { off }.Concat(GetGradeOptions(isEn)).ToArray();
    }

    public static string TranslatePhase(string phase, bool isEn)
    {
        if (string.IsNullOrEmpty(phase)) return isEn ? "Idle" : "Đang chờ";
        if (isEn)
        {
            return phase switch
            {
                "Idle" => "Waiting for next cycle",
                "Fill" => "Filling Gear",
                "Synth" => "Synthesizing Gear",
                "Clear" => "Clearing Cube",
                "Chest" => "Opening Stage Chests",
                "Corrosion" => "Corroding Items",
                "Stash" => "Sorting Stash",
                _ => phase
            };
        }
        return phase switch
        {
            "Idle" => "Đang chờ chu kỳ",
            "Fill" => "Điền Trang bị",
            "Synth" => "Tổng hợp Trang bị",
            "Clear" => "Dọn ô Cube",
            "Chest" => "Mở rương màn chơi",
            "Corrosion" => "Ăn Mòn vật phẩm",
            "Stash" => "Phân loại & Cất Kho",
            _ => phase
        };
    }

    public static AppPreferences LoadPrefs()
    {
        var p = new AppPreferences();
        try
        {
            if (File.Exists(PrefsPath))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(PrefsPath));
                var r = doc.RootElement;
                if (r.TryGetProperty("gameDir", out var gd)) p.GameDir = gd.GetString() ?? "";
                if (r.TryGetProperty("githubRepo", out var gr))
                {
                    string repoVal = gr.GetString() ?? "";
                    p.GitHubRepo = string.IsNullOrWhiteSpace(repoVal) ? AppPreferences.DefaultGitHubRepo : repoVal;
                }
                if (r.TryGetProperty("autoCheckUpdates", out var ac) && (ac.ValueKind == JsonValueKind.True || ac.ValueKind == JsonValueKind.False))
                    p.AutoCheckUpdates = ac.GetBoolean();
                if (r.TryGetProperty("language", out var lg))
                {
                    string v = (lg.GetString() ?? "vi").ToLowerInvariant();
                    p.Language = v == "en" ? "en" : "vi";
                }
            }
        }
        catch
        {
        }
        if (!IsValidGameDir(p.GameDir))
        {
            string detected = AutoDetectSteamGameDir();
            if (!string.IsNullOrEmpty(detected))
            {
                p.GameDir = detected;
                SavePrefs(p);
            }
        }
        return p;
    }

    public static void SavePrefs(AppPreferences p)
    {
        try
        {
            Directory.CreateDirectory(CompanionDir);
            string json = JsonSerializer.Serialize(new
            {
                gameDir = p.GameDir ?? "",
                githubRepo = p.GitHubRepo ?? "",
                autoCheckUpdates = p.AutoCheckUpdates,
                language = p.Language == "en" ? "en" : "vi"
            });
            File.WriteAllText(PrefsPath, json, Encoding.UTF8);
        }
        catch
        {
        }
    }

    public static bool IsValidGameDir(string dir)
    {
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return false;
        return File.Exists(Path.Combine(dir, "TaskBarHero.exe"))
            || File.Exists(Path.Combine(dir, "TaskbarHero.exe"));
    }

    public static string AutoDetectSteamGameDir()
    {
        var candidates = new List<string>();
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            string steamPath = key?.GetValue("SteamPath") as string;
            if (!string.IsNullOrWhiteSpace(steamPath))
            {
                steamPath = steamPath.Replace('/', '\\');
                candidates.Add(Path.Combine(steamPath, "steamapps", "common", "TaskbarHero"));
                string vdf = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
                if (File.Exists(vdf))
                {
                    foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                    {
                        string lib = m.Groups[1].Value.Replace(@"\\", @"\");
                        candidates.Add(Path.Combine(lib, "steamapps", "common", "TaskbarHero"));
                    }
                }
            }
        }
        catch
        {
        }

        foreach (var drive in DriveInfo.GetDrives().Where(d => d.IsReady))
        {
            string root = drive.RootDirectory.FullName;
            candidates.Add(Path.Combine(root, "Steam", "steamapps", "common", "TaskbarHero"));
            candidates.Add(Path.Combine(root, "SteamLibrary", "steamapps", "common", "TaskbarHero"));
            candidates.Add(Path.Combine(root, "Program Files (x86)", "Steam", "steamapps", "common", "TaskbarHero"));
        }

        return candidates.FirstOrDefault(IsValidGameDir) ?? "";
    }

    public static string GetGameVersion(string gameDir)
    {
        try
        {
            if (string.IsNullOrEmpty(gameDir)) return "?";
            string verFile = Path.Combine(gameDir, "Version.txt");
            if (File.Exists(verFile))
            {
                string v = File.ReadAllText(verFile).Trim();
                if (!string.IsNullOrEmpty(v)) return v;
            }
        }
        catch
        {
        }
        return "1.4.4";
    }

    public static bool IsModInstalled(string gameDir, out bool hasInterop, out string detail, bool isEn = false)
    {
        hasInterop = false;
        if (!IsValidGameDir(gameDir))
        {
            detail = isEn ? "Taskbar Hero folder not found" : "Chưa chọn thư mục game hợp lệ";
            return false;
        }
        bool doorstop = File.Exists(Path.Combine(gameDir, "winhttp.dll"))
                     && File.Exists(Path.Combine(gameDir, "doorstop_config.ini"));
        bool core = File.Exists(Path.Combine(gameDir, "BepInEx", "core", "BepInEx.Unity.IL2CPP.dll"));
        bool plugin = File.Exists(Path.Combine(gameDir, "BepInEx", "plugins", "TbhAutoSynth.dll"));
        hasInterop = File.Exists(Path.Combine(gameDir, "BepInEx", "interop", "Assembly-CSharp.dll"));

        if (doorstop && core && plugin)
        {
            detail = isEn
                ? $"Installed BepInEx + TBH Auto v{BundledModVersion}"
                : $"Đã cài BepInEx + Mod v{BundledModVersion}";
            return true;
        }
        detail = isEn ? "Mod not installed yet" : "Chưa cài đặt Mod";
        return false;
    }

    public static bool IsGameRunning()
    {
        try
        {
            return Process.GetProcessesByName("TaskBarHero").Length > 0
                || Process.GetProcessesByName("TaskbarHero").Length > 0;
        }
        catch
        {
            return false;
        }
    }

    public static void LaunchGame(string gameDir)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = $"steam://rungameid/{SteamAppId}",
                UseShellExecute = true
            });
        }
        catch
        {
            if (IsValidGameDir(gameDir))
            {
                string exe = File.Exists(Path.Combine(gameDir, "TaskBarHero.exe"))
                    ? Path.Combine(gameDir, "TaskBarHero.exe")
                    : Path.Combine(gameDir, "TaskbarHero.exe");
                Process.Start(new ProcessStartInfo { FileName = exe, WorkingDirectory = gameDir, UseShellExecute = true });
            }
        }
    }

    public static async Task StopGameAsync()
    {
        await Task.Run(() =>
        {
            try
            {
                var procs = Process.GetProcessesByName("TaskBarHero")
                    .Concat(Process.GetProcessesByName("TaskbarHero"))
                    .ToArray();
                foreach (var p in procs)
                {
                    try
                    {
                        if (!p.CloseMainWindow()) p.Kill();
                        if (!p.WaitForExit(3000)) { p.Kill(); p.WaitForExit(2000); }
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }
        });
    }

    public static async Task RestartGameAsync(string gameDir)
    {
        await StopGameAsync();
        await Task.Delay(1200);
        LaunchGame(gameDir);
    }

    public static void SendCommand(string command)
    {
        try
        {
            Directory.CreateDirectory(CompanionDir);
            string tmp = CommandFilePath + ".tmp";
            File.WriteAllText(tmp, command.Trim() + Environment.NewLine, Encoding.UTF8);
            File.Move(tmp, CommandFilePath, overwrite: true);
        }
        catch
        {
        }
    }

    public static string GetConfigPath(string gameDir)
    {
        if (string.IsNullOrEmpty(gameDir)) return "";
        return Path.Combine(gameDir, "BepInEx", "config", "com.nhh.tbh.auto.cfg");
    }

    public static string GetLogPath(string gameDir)
    {
        if (string.IsNullOrEmpty(gameDir)) return "";
        return Path.Combine(gameDir, "BepInEx", "LogOutput.log");
    }

    public static TbhConfigModel LoadConfig(string gameDir)
    {
        var m = new TbhConfigModel();
        string path = GetConfigPath(gameDir);
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return m;

        try
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                string s = raw.Trim();
                if (string.IsNullOrEmpty(s) || s.StartsWith('#') || s.StartsWith('[')) continue;
                int eq = s.IndexOf('=');
                if (eq > 0) dict[s[..eq].Trim()] = s[(eq + 1)..].Trim();
            }

            bool B(string k, bool def) => dict.TryGetValue(k, out var v) && bool.TryParse(v, out var b) ? b : def;
            int I(string k, int def) => dict.TryGetValue(k, out var v) && int.TryParse(v, out var n) ? n : def;
            float F(string k, float def) => dict.TryGetValue(k, out var v) && float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : def;

            m.AutoStart = B("AutoStart", m.AutoStart);
            m.PauseOnActivity = B("PauseOnActivity", m.PauseOnActivity);
            m.AutoOpenChest = B("AutoOpenChest", m.AutoOpenChest);
            m.AutoCorrosion = B("AutoCorrosion", m.AutoCorrosion);
            m.EnableSynthesis = B("EnableSynthesis", m.EnableSynthesis);
            m.AutoOpenCube = B("AutoOpenCube", m.AutoOpenCube);
            m.AutoOrganizeStash = B("AutoOrganizeStash", m.AutoOrganizeStash);
            m.RepeatFullSynth = B("RepeatFullSynth", m.RepeatFullSynth);

            int defGrade = I("MaxGrade", m.MaxGradeEquipment);
            m.MaxGradeEquipment = Math.Clamp(I("MaxGradeEquipment", defGrade), 0, 9);
            m.CorrosionMaxGradeDecoration = Math.Clamp(I("CorrosionMaxGradeDecoration", m.CorrosionMaxGradeDecoration), -1, 9);
            m.CorrosionMaxGradeEngraving = Math.Clamp(I("CorrosionMaxGradeEngraving", m.CorrosionMaxGradeEngraving), -1, 9);
            m.CorrosionMaxGradeCrafting = Math.Clamp(I("CorrosionMaxGradeCrafting", m.CorrosionMaxGradeCrafting), -1, 9);
            m.CorrosionMaxGradeGear = Math.Clamp(I("CorrosionMaxGradeGear", m.CorrosionMaxGradeGear), -1, 9);

            m.TabHighGear = Math.Clamp(I("TabHighGear", m.TabHighGear), 0, 7);
            m.TabHighReliquary = Math.Clamp(I("TabHighReliquary", m.TabHighReliquary), 0, 7);
            m.TabHighRelic = Math.Clamp(I("TabHighRelic", m.TabHighRelic), 0, 7);
            m.TabLowRelicReliquary = Math.Clamp(I("TabLowRelicReliquary", m.TabLowRelicReliquary), 0, 7);

            m.StashOfferingMaterials = B("StashOfferingMaterials", m.StashOfferingMaterials);
            m.StashDecorationMaterials = B("StashDecorationMaterials", m.StashDecorationMaterials);
            m.StashEngravingMaterials = B("StashEngravingMaterials", m.StashEngravingMaterials);
            m.StashCraftingMaterials = B("StashCraftingMaterials", m.StashCraftingMaterials);
            m.StashInscriptionScrolls = B("StashInscriptionScrolls", m.StashInscriptionScrolls);
            m.StashSoulstones = B("StashSoulstones", m.StashSoulstones);

            m.CycleIntervalSeconds = Math.Max(15, (int)F("CycleIntervalSeconds", m.CycleIntervalSeconds));
            m.AfterFillSeconds = Math.Max(0.2f, F("AfterFillSeconds", m.AfterFillSeconds));
            m.AfterSynthesisSeconds = Math.Max(0.5f, F("AfterSynthesisSeconds", m.AfterSynthesisSeconds));
            m.AfterCorrosionClickSeconds = Math.Max(0.2f, F("AfterCorrosionClickSeconds", m.AfterCorrosionClickSeconds));
            m.ActivityIdleSeconds = Math.Max(5f, F("ActivityIdleSeconds", m.ActivityIdleSeconds));

            m.MaxSynthRepeatsPerCycle = Math.Max(1, I("MaxSynthRepeatsPerCycle", m.MaxSynthRepeatsPerCycle));
            m.MaxCorrosionBatchesPerCycle = Math.Max(1, I("MaxCorrosionBatchesPerCycle", m.MaxCorrosionBatchesPerCycle));
            m.MaxChestOpensPerCycle = Math.Max(1, I("MaxChestOpensPerCycle", m.MaxChestOpensPerCycle));
        }
        catch
        {
        }
        return m;
    }

    public static bool SaveConfig(string gameDir, TbhConfigModel m)
    {
        string path = GetConfigPath(gameDir);
        if (string.IsNullOrEmpty(path)) return false;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            static string B(bool v) => v ? "true" : "false";
            static string F(float v) => v.ToString("0.##", CultureInfo.InvariantCulture);

            var sb = new StringBuilder();
            sb.AppendLine("[General]");
            sb.AppendLine($"AutoStart = {B(m.AutoStart)}");
            sb.AppendLine($"PauseOnActivity = {B(m.PauseOnActivity)}");
            sb.AppendLine($"AutoOpenChest = {B(m.AutoOpenChest)}");
            sb.AppendLine($"AutoCorrosion = {B(m.AutoCorrosion)}");
            sb.AppendLine($"EnableSynthesis = {B(m.EnableSynthesis)}");
            sb.AppendLine($"AutoOpenCube = {B(m.AutoOpenCube)}");
            sb.AppendLine($"AutoOrganizeStash = {B(m.AutoOrganizeStash)}");
            sb.AppendLine($"TabHighGear = {m.TabHighGear}");
            sb.AppendLine($"TabHighReliquary = {m.TabHighReliquary}");
            sb.AppendLine($"TabHighRelic = {m.TabHighRelic}");
            sb.AppendLine($"TabLowRelicReliquary = {m.TabLowRelicReliquary}");
            sb.AppendLine($"StashOfferingMaterials = {B(m.StashOfferingMaterials)}");
            sb.AppendLine($"StashDecorationMaterials = {B(m.StashDecorationMaterials)}");
            sb.AppendLine($"StashEngravingMaterials = {B(m.StashEngravingMaterials)}");
            sb.AppendLine($"StashCraftingMaterials = {B(m.StashCraftingMaterials)}");
            sb.AppendLine($"StashInscriptionScrolls = {B(m.StashInscriptionScrolls)}");
            sb.AppendLine($"StashSoulstones = {B(m.StashSoulstones)}");
            sb.AppendLine($"RepeatFullSynth = {B(m.RepeatFullSynth)}");
            sb.AppendLine("DesiredLevel = 0");
            sb.AppendLine();
            sb.AppendLine("[Timing]");
            sb.AppendLine($"CycleIntervalSeconds = {m.CycleIntervalSeconds}");
            sb.AppendLine($"AfterFillSeconds = {F(m.AfterFillSeconds)}");
            sb.AppendLine($"AfterSynthesisSeconds = {F(m.AfterSynthesisSeconds)}");
            sb.AppendLine($"AfterCorrosionClickSeconds = {F(m.AfterCorrosionClickSeconds)}");
            sb.AppendLine($"ActivityIdleSeconds = {F(m.ActivityIdleSeconds)}");
            sb.AppendLine("AfterChestOpenSeconds = 1.5");
            sb.AppendLine();
            sb.AppendLine("[Safety]");
            sb.AppendLine($"MaxGrade = {m.MaxGradeEquipment}");
            sb.AppendLine($"MaxGradeEquipment = {m.MaxGradeEquipment}");
            sb.AppendLine($"CorrosionMaxGradeDecoration = {m.CorrosionMaxGradeDecoration}");
            sb.AppendLine($"CorrosionMaxGradeEngraving = {m.CorrosionMaxGradeEngraving}");
            sb.AppendLine($"CorrosionMaxGradeCrafting = {m.CorrosionMaxGradeCrafting}");
            sb.AppendLine($"CorrosionMaxGradeGear = {m.CorrosionMaxGradeGear}");
            sb.AppendLine($"MaxSynthRepeatsPerCycle = {m.MaxSynthRepeatsPerCycle}");
            sb.AppendLine($"MaxCorrosionBatchesPerCycle = {m.MaxCorrosionBatchesPerCycle}");
            sb.AppendLine($"MaxChestOpensPerCycle = {m.MaxChestOpensPerCycle}");

            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            SendCommand("RELOAD_CONFIG");
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static ModStatusSnapshot ReadLiveStatus()
    {
        var snap = new ModStatusSnapshot();
        try
        {
            if (!File.Exists(StatusFilePath)) return snap;
            using var doc = JsonDocument.Parse(File.ReadAllText(StatusFilePath));
            var r = doc.RootElement;
            snap.HasFile = true;
            if (r.TryGetProperty("version", out var v)) snap.Version = v.GetString() ?? BundledModVersion;
            if (r.TryGetProperty("auto", out var a)) snap.Auto = a.GetBoolean();
            if (r.TryGetProperty("paused", out var p)) snap.Paused = p.GetBoolean();
            if (r.TryGetProperty("phase", out var ph)) snap.Phase = ph.GetString() ?? "Idle";
            if (r.TryGetProperty("cycles", out var c)) snap.Cycles = c.GetInt32();
            if (r.TryGetProperty("lastCount", out var lc)) snap.LastCount = lc.GetInt32();
            if (r.TryGetProperty("lastGrade", out var lg)) snap.LastGrade = lg.GetInt32();
            if (r.TryGetProperty("lastChestOpens", out var ch)) snap.LastChestOpens = ch.GetInt32();
            if (r.TryGetProperty("lastCorroded", out var co)) snap.LastCorroded = co.GetInt32();
            if (r.TryGetProperty("lastStashed", out var st)) snap.LastStashed = st.GetInt32();
            if (r.TryGetProperty("updatedUtc", out var u) && DateTime.TryParse(u.GetString(), null, DateTimeStyles.RoundtripKind, out var dt))
                snap.UpdatedUtc = dt;
        }
        catch
        {
        }
        return snap;
    }

    public static List<string> ReadRecentLogLines(string gameDir, int maxLines = 250)
    {
        var list = new List<string>();
        try
        {
            string logPath = GetLogPath(gameDir);
            if (string.IsNullOrEmpty(logPath) || !File.Exists(logPath)) return list;
            using var fs = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var sr = new StreamReader(fs, Encoding.UTF8);
            var all = new List<string>();
            while (!sr.EndOfStream)
            {
                string line = sr.ReadLine();
                if (line != null) all.Add(line);
            }
            return all.TakeLast(maxLines).ToList();
        }
        catch
        {
            return list;
        }
    }

    public static long GetEmbeddedPayloadSize()
    {
        try
        {
            using Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("bepinex_payload.zip");
            return s?.Length ?? 0;
        }
        catch
        {
            return 0;
        }
    }

    public static async Task<(bool Ok, string Message)> InstallOrUpdateModAsync(string gameDir, bool isEn)
    {
        if (!IsValidGameDir(gameDir))
        {
            return (false, isEn ? "Invalid Taskbar Hero folder." : "Thư mục game Taskbar Hero không hợp lệ.");
        }

        return await Task.Run(async () =>
        {
            try
            {
                if (IsGameRunning())
                {
                    await StopGameAsync();
                    await Task.Delay(900);
                }

                using Stream resStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("bepinex_payload.zip");
                if (resStream == null)
                {
                    return (false, isEn ? "Embedded mod payload missing." : "Không tìm thấy gói Mod nhúng sẵn.");
                }

                string existingCfg = GetConfigPath(gameDir);
                bool hadCfg = File.Exists(existingCfg);

                using var archive = new ZipArchive(resStream, ZipArchiveMode.Read);
                foreach (var entry in archive.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name)) continue;
                    string rel = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
                    string dest = Path.Combine(gameDir, rel);
                    if (rel.EndsWith("BepInEx.cfg", StringComparison.OrdinalIgnoreCase) && File.Exists(dest))
                    {
                        continue;
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                    entry.ExtractToFile(dest, overwrite: true);
                }

                if (!hadCfg)
                {
                    SaveConfig(gameDir, new TbhConfigModel());
                }

                return (true, isEn
                    ? $"Installed TBH Auto Community v{BundledModVersion} successfully!"
                    : $"Đã cài đặt thành công TBH Auto Community v{BundledModVersion}!");
            }
            catch (Exception ex)
            {
                return (false, (isEn ? "Install failed: " : "Lỗi cài đặt Mod: ") + ex.Message);
            }
        });
    }

    public static async Task<(bool Ok, string Message)> UninstallModAsync(string gameDir, bool isEn)
    {
        if (!IsValidGameDir(gameDir))
        {
            return (false, isEn ? "Invalid Taskbar Hero folder." : "Thư mục game không hợp lệ.");
        }

        return await Task.Run(async () =>
        {
            try
            {
                if (IsGameRunning())
                {
                    await StopGameAsync();
                    await Task.Delay(900);
                }

                foreach (string f in new[] { "winhttp.dll", "doorstop_config.ini", ".doorstop_version" })
                {
                    string p = Path.Combine(gameDir, f);
                    if (File.Exists(p)) File.Delete(p);
                }
                foreach (string d in new[] { "BepInEx", "dotnet" })
                {
                    string p = Path.Combine(gameDir, d);
                    if (Directory.Exists(p)) Directory.Delete(p, recursive: true);
                }

                return (true, isEn
                    ? "Uninstalled BepInEx & TBH Auto cleanly."
                    : "Đã gỡ bỏ hoàn toàn BepInEx & TBH Auto về nguyên bản.");
            }
            catch (Exception ex)
            {
                return (false, (isEn ? "Uninstall failed: " : "Lỗi gỡ Mod: ") + ex.Message);
            }
        });
    }
}
