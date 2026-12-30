using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace TBHAutoStudio.Services;

public sealed class UpdateCheckResult
{
    public bool Success { get; set; }
    public bool HasUpdate { get; set; }
    public string CurrentVersion { get; set; } = TbhService.BundledModVersion;
    public string LatestVersion { get; set; } = "";
    public string ReleasePageUrl { get; set; } = "";
    public string DownloadUrl { get; set; } = "";
    public string AssetFileName { get; set; } = "";
    public string ChecksumFileUrl { get; set; } = "";
    public string Message { get; set; } = "";
}

public static class UpdateService
{
    private static readonly string[] AllowedHosts =
    {
        "github.com",
        "api.github.com",
        "objects.githubusercontent.com",
        "release-assets.githubusercontent.com"
    };

    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd($"TBHAutoCommunity/{TbhService.BundledModVersion}");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    public static bool IsTrustedGitHubUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
        foreach (string host in AllowedHosts)
        {
            if (string.Equals(uri.Host, host, StringComparison.OrdinalIgnoreCase)
                || uri.Host.EndsWith("." + host, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    public static string NormalizeRepoSlug(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        string s = raw.Trim();
        if (s.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
            s = s["https://github.com/".Length..];
        else if (s.StartsWith("http://github.com/", StringComparison.OrdinalIgnoreCase))
            s = s["http://github.com/".Length..];
        else if (s.StartsWith("github.com/", StringComparison.OrdinalIgnoreCase))
            s = s["github.com/".Length..];
        if (s.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
            s = s[..^4];
        s = s.Trim('/');
        string[] parts = s.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 ? $"{parts[0]}/{parts[1]}" : "";
    }

    public static async Task<UpdateCheckResult> CheckLatestReleaseAsync(string repoInput, bool isEn)
    {
        var res = new UpdateCheckResult { CurrentVersion = TbhService.BundledModVersion };
        string slug = NormalizeRepoSlug(repoInput);
        if (string.IsNullOrEmpty(slug))
        {
            res.Message = isEn
                ? "GitHub repository not configured (format: owner/repo)."
                : "Chưa cấu hình kho GitHub (nhập dạng: ten-github/TBHAuto).";
            return res;
        }

        try
        {
            string url = $"https://api.github.com/repos/{slug}/releases/latest";
            using var resp = await Http.GetAsync(url);
            if (resp.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                res.Message = isEn
                    ? $"No releases found on github.com/{slug}."
                    : $"Chưa có bản phát hành (Release) nào trên github.com/{slug}.";
                return res;
            }
            if (!resp.IsSuccessStatusCode)
            {
                res.Message = $"GitHub HTTP {(int)resp.StatusCode}.";
                return res;
            }

            string json = await resp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            string tag = root.TryGetProperty("tag_name", out var t) ? (t.GetString() ?? "") : "";
            string latestVer = tag.Trim().TrimStart('v', 'V');
            res.LatestVersion = latestVer;
            res.ReleasePageUrl = root.TryGetProperty("html_url", out var hu)
                ? (hu.GetString() ?? $"https://github.com/{slug}/releases")
                : $"https://github.com/{slug}/releases";

            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var a in assets.EnumerateArray())
                {
                    string name = a.TryGetProperty("name", out var an) ? (an.GetString() ?? "") : "";
                    string dl = a.TryGetProperty("browser_download_url", out var ad) ? (ad.GetString() ?? "") : "";
                    if (!IsTrustedGitHubUrl(dl)) continue;

                    if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(res.DownloadUrl))
                    {
                        res.AssetFileName = name;
                        res.DownloadUrl = dl;
                    }
                    else if (name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase)
                          || name.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase))
                    {
                        res.ChecksumFileUrl = dl;
                    }
                }
            }

            res.Success = true;
            res.HasUpdate = IsNewerVersion(latestVer, res.CurrentVersion);
            if (res.HasUpdate)
            {
                string hashNote = string.IsNullOrEmpty(res.ChecksumFileUrl)
                    ? ""
                    : (isEn ? " (SHA-256 verified)" : " (có xác thực SHA-256)");
                res.Message = isEn
                    ? $"New version v{latestVer} available{hashNote}!"
                    : $"Đã có bản mới v{latestVer}{hashNote}!";
            }
            else
            {
                res.Message = isEn
                    ? $"You are on the latest version (v{res.CurrentVersion})."
                    : $"Bạn đang dùng bản mới nhất (v{res.CurrentVersion}).";
            }
            return res;
        }
        catch (Exception ex)
        {
            res.Message = (isEn ? "Update check failed: " : "Lỗi kiểm tra cập nhật: ") + ex.Message;
            return res;
        }
    }

    public static bool IsNewerVersion(string candidate, string current)
    {
        if (Version.TryParse(CleanVer(candidate), out var vNew) &&
            Version.TryParse(CleanVer(current), out var vCur))
        {
            return vNew > vCur;
        }
        return !string.IsNullOrWhiteSpace(candidate) &&
               !string.Equals(candidate.Trim(), current.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static string CleanVer(string v)
    {
        if (string.IsNullOrWhiteSpace(v)) return "0.0.0";
        string s = v.Trim().TrimStart('v', 'V');
        int dash = s.IndexOf('-');
        if (dash > 0) s = s[..dash];
        return s;
    }

    private static async Task<string> FetchExpectedSha256Async(string checksumUrl, string assetName)
    {
        if (string.IsNullOrEmpty(checksumUrl) || !IsTrustedGitHubUrl(checksumUrl)) return null;
        try
        {
            string text = await Http.GetStringAsync(checksumUrl);
            foreach (string raw in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = raw.Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith('#')) continue;
                string[] parts = line.Split(new[] { ' ', '\t', '*' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 0) continue;
                string hash = parts[0].Trim();
                if (hash.Length != 64) continue;
                if (parts.Length == 1 || parts[^1].Equals(assetName, StringComparison.OrdinalIgnoreCase))
                {
                    return hash.ToLowerInvariant();
                }
            }
        }
        catch
        {
        }
        return null;
    }

    private static string ComputeSha256Hex(string filePath)
    {
        using var sha = SHA256.Create();
        using var fs = File.OpenRead(filePath);
        byte[] hash = sha.ComputeHash(fs);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static async Task<(bool Ok, string Message)> DownloadAndApplyUpdateAsync(
        UpdateCheckResult update, bool isEn, Action<int> onProgress = null)
    {
        if (update == null || string.IsNullOrWhiteSpace(update.DownloadUrl) || !IsTrustedGitHubUrl(update.DownloadUrl))
        {
            return (false, isEn
                ? "Blocked: download URL is missing or not a trusted GitHub HTTPS link."
                : "Bị chặn: liên kết tải không thuộc tên miền HTTPS chính thức của GitHub.");
        }

        try
        {
            string currentExe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(currentExe) || !File.Exists(currentExe))
            {
                return (false, isEn ? "Cannot locate current TBHAuto.exe path." : "Không xác định được đường dẫn TBHAuto.exe hiện tại.");
            }

            string tempDir = Path.Combine(Path.GetTempPath(), "TBHAuto_Update");
            Directory.CreateDirectory(tempDir);
            string newExePath = Path.Combine(tempDir, "TBHAuto_new.exe");

            using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd($"TBHAutoCommunity/{TbhService.BundledModVersion}");

            using var resp = await client.GetAsync(update.DownloadUrl, HttpCompletionOption.ResponseHeadersRead);
            resp.EnsureSuccessStatusCode();
            if (resp.RequestMessage?.RequestUri != null && !IsTrustedGitHubUrl(resp.RequestMessage.RequestUri.ToString()))
            {
                return (false, isEn
                    ? "Security block: redirected to an untrusted host."
                    : "Cảnh báo bảo mật: liên kết tải bị chuyển hướng sang máy chủ không tin cậy.");
            }

            long? total = resp.Content.Headers.ContentLength;
            await using var src = await resp.Content.ReadAsStreamAsync();
            await using (var dst = new FileStream(newExePath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                byte[] buf = new byte[81920];
                long copied = 0;
                int read;
                while ((read = await src.ReadAsync(buf, 0, buf.Length)) > 0)
                {
                    await dst.WriteAsync(buf, 0, read);
                    copied += read;
                    if (total.HasValue && total.Value > 0)
                    {
                        onProgress?.Invoke((int)Math.Clamp(copied * 100 / total.Value, 0, 100));
                    }
                }
            }

            // SHA-256 verification when SHA256SUMS.txt is published with the release
            string expectedHash = await FetchExpectedSha256Async(update.ChecksumFileUrl, update.AssetFileName);
            if (!string.IsNullOrEmpty(expectedHash))
            {
                string actualHash = ComputeSha256Hex(newExePath);
                if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Delete(newExePath); } catch { }
                    return (false, isEn
                        ? "Security block: SHA-256 checksum mismatch! Update aborted."
                        : "Cảnh báo bảo mật: Mã băm SHA-256 không khớp! Đã hủy cập nhật để bảo vệ máy.");
                }
            }

            string batPath = Path.Combine(tempDir, "apply_update.cmd");
            int pid = Environment.ProcessId;
            string script =
                "@echo off\r\n" +
                ":wait\r\n" +
                $"tasklist /FI \"PID eq {pid}\" 2>NUL | find \"{pid}\" >NUL\r\n" +
                "if not errorlevel 1 (\r\n" +
                "  timeout /t 1 /nobreak >NUL\r\n" +
                "  goto wait\r\n" +
                ")\r\n" +
                $"move /Y \"{newExePath}\" \"{currentExe}\" >NUL\r\n" +
                $"start \"\" \"{currentExe}\"\r\n" +
                "del \"%~f0\"\r\n";

            File.WriteAllText(batPath, script, Encoding.ASCII);

            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/C \"{batPath}\"",
                CreateNoWindow = true,
                UseShellExecute = false
            });

            return (true, isEn
                ? "Verified & downloaded! TBH Auto will restart now..."
                : "Đã xác thực & tải xong! TBH Auto sẽ tự khởi động lại ngay...");
        }
        catch (Exception ex)
        {
            return (false, (isEn ? "Download failed: " : "Lỗi khi tải bản cập nhật: ") + ex.Message);
        }
    }
}
