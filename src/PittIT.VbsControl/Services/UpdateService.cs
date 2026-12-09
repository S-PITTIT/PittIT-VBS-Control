using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;

namespace PittIT.VbsControl.Services;

public sealed record UpdateInfo(Version Version, string Tag, string MsiUrl, string MsiName, string Notes);

/// <summary>Selbst-Update über GitHub-Releases (neuestes Release mit MSI-Anhang).</summary>
public static class Updater
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        c.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("PittIT-VbsControl", AppInfo.VersionText));
        c.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return c;
    }

    /// <summary>Liefert ein neueres Release oder null. Wirft bei Netz-/API-Fehlern.</summary>
    public static async Task<UpdateInfo?> CheckAsync(string repo, CancellationToken ct = default)
    {
        using var resp = await Http.GetAsync($"https://api.github.com/repos/{repo}/releases/latest", ct);
        if (resp.StatusCode == System.Net.HttpStatusCode.NotFound)
            throw new InvalidOperationException(
                "Kein öffentliches Release gefunden (Repository privat oder noch kein Release veröffentlicht).");
        resp.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        var root = doc.RootElement;
        var tag = root.GetProperty("tag_name").GetString() ?? "";
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out var v)) return null;

        var current = new Version(AppInfo.Version.Major, AppInfo.Version.Minor, Math.Max(0, AppInfo.Version.Build));
        if (v <= current) return null;

        foreach (var a in root.GetProperty("assets").EnumerateArray())
        {
            var name = a.GetProperty("name").GetString() ?? "";
            if (name.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
                return new UpdateInfo(v, tag, a.GetProperty("browser_download_url").GetString()!, name,
                    root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "");
        }
        return null;
    }

    /// <summary>Lädt das MSI herunter und startet die Installation. Die App beendet sich danach.</summary>
    public static async Task DownloadAndInstallAsync(UpdateInfo info, IProgress<string>? progress, CancellationToken ct = default)
    {
        var target = Path.Combine(Path.GetTempPath(), info.MsiName);
        progress?.Report($"Lade {info.MsiName} …");
        await using (var s = await Http.GetStreamAsync(info.MsiUrl, ct))
        await using (var f = File.Create(target))
            await s.CopyToAsync(f, ct);

        Log.Info($"Update {info.Tag} heruntergeladen: {target}");
        Process.Start(new ProcessStartInfo(Proc.System32("msiexec.exe"), $"/i \"{target}\" /passive")
        {
            UseShellExecute = true
        });
    }
}
