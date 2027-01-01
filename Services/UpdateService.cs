using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace FromCam.Services;

public sealed record UpdateInfo(string TagName, Version Version, string DownloadUrl, string ReleaseNotes, string HtmlUrl);

public static class UpdateService
{
    public const string GitHubRepo = "meotify/MeoTool";

    public static bool IsConfigured => !string.IsNullOrWhiteSpace(GitHubRepo) && GitHubRepo.Contains("/");

    public static Version CurrentVersion
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v != null ? new Version(v.Major, v.Minor, Math.Max(0, v.Build)) : new Version(1, 0, 0);
        }
    }

    public static string CurrentVersionDisplay => $"v{CurrentVersion.Major}.{CurrentVersion.Minor}.{CurrentVersion.Build}";

    [DataContract]
    private sealed class GitHubReleaseDto
    {
        [DataMember(Name = "tag_name")] public string? TagName { get; set; }
        [DataMember(Name = "html_url")] public string? HtmlUrl { get; set; }
        [DataMember(Name = "body")] public string? Body { get; set; }
        [DataMember(Name = "assets")] public GitHubAssetDto[]? Assets { get; set; }
    }

    [DataContract]
    private sealed class GitHubAssetDto
    {
        [DataMember(Name = "name")] public string? Name { get; set; }
        [DataMember(Name = "browser_download_url")] public string? DownloadUrl { get; set; }
    }

    private static HttpClient CreateClient()
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"MeoTool/{CurrentVersion.Major}.{CurrentVersion.Minor}.{CurrentVersion.Build}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static async Task<UpdateInfo?> CheckForUpdateAsync(CancellationToken ct = default)
    {
        if (!IsConfigured) return null;
        try
        {
            using var client = CreateClient();
            using var resp = await client.GetAsync($"https://api.github.com/repos/{GitHubRepo}/releases/latest", ct);
            if (!resp.IsSuccessStatusCode) return null;

            using var stream = await resp.Content.ReadAsStreamAsync();
            var serializer = new DataContractJsonSerializer(typeof(GitHubReleaseDto));
            var dto = serializer.ReadObject(stream) as GitHubReleaseDto;
            if (dto == null || string.IsNullOrWhiteSpace(dto.TagName)) return null;

            if (!TryParseTagVersion(dto.TagName!, out var latest)) return null;
            if (latest <= CurrentVersion) return null;

            string downloadUrl = "";
            if (dto.Assets != null)
            {
                foreach (var asset in dto.Assets)
                {
                    if (asset?.Name != null &&
                        asset.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                        !string.IsNullOrWhiteSpace(asset.DownloadUrl))
                    {
                        downloadUrl = asset.DownloadUrl!;
                        if (asset.Name.Equals("MeoTool.exe", StringComparison.OrdinalIgnoreCase))
                            break;
                    }
                }
            }

            return new UpdateInfo(
                dto.TagName!.Trim(),
                latest,
                downloadUrl,
                dto.Body ?? "",
                dto.HtmlUrl ?? $"https://github.com/{GitHubRepo}/releases/latest");
        }
        catch
        {
            return null;
        }
    }

    public static async Task<(bool Ok, string Message)> DownloadAndApplyUpdateAsync(UpdateInfo info, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(info.DownloadUrl))
            return (false, "Release asset (MeoTool.exe) not found.");

        string currentExe = Process.GetCurrentProcess().MainModule?.FileName ?? "";
        if (string.IsNullOrEmpty(currentExe) || !File.Exists(currentExe))
            return (false, "Cannot determine current MeoTool.exe path.");

        string tempExe = Path.Combine(Path.GetTempPath(), $"MeoTool_{info.Version}.exe");
        string scriptPath = Path.Combine(Path.GetTempPath(), "meotool_self_update.cmd");

        try
        {
            using var client = CreateClient();
            client.Timeout = TimeSpan.FromMinutes(2);
            var bytes = await client.GetByteArrayAsync(info.DownloadUrl);
            if (bytes.Length < 65536)
                return (false, "Downloaded file is unexpectedly small.");

            File.WriteAllBytes(tempExe, bytes);

            int pid = Process.GetCurrentProcess().Id;
            var sb = new StringBuilder();
            sb.AppendLine("@echo off");
            sb.AppendLine("chcp 65001 >NUL");
            sb.AppendLine(":wait");
            sb.AppendLine($"tasklist /FI \"PID eq {pid}\" 2>NUL | find /I \"{pid}\" >NUL");
            sb.AppendLine("if %ERRORLEVEL%==0 (timeout /t 1 /nobreak >NUL & goto wait)");
            sb.AppendLine($"move /Y \"{tempExe}\" \"{currentExe}\" >NUL");
            sb.AppendLine($"if %ERRORLEVEL%==0 start \"\" \"{currentExe}\"");
            sb.AppendLine("del \"%~f0\"");
            File.WriteAllText(scriptPath, sb.ToString(), new UTF8Encoding(false));

            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/C \"{scriptPath}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            });
            return (true, "Updating...");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static bool TryParseTagVersion(string tag, out Version version)
    {
        version = new Version(0, 0, 0);
        string cleaned = tag.Trim().TrimStart('v', 'V');
        int dash = cleaned.IndexOf('-');
        if (dash >= 0) cleaned = cleaned.Substring(0, dash);
        if (!Version.TryParse(cleaned, out var parsed) || parsed == null) return false;
        version = new Version(parsed.Major, Math.Max(0, parsed.Minor), Math.Max(0, parsed.Build));
        return true;
    }
}
