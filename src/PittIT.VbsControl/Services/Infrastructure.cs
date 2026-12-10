using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace PittIT.VbsControl.Services;

public static class AppPaths
{
    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "PittIT", "VbsControl");
    public static string Backups => Ensure(Path.Combine(Root, "Backups"));
    public static string Logs => Ensure(Path.Combine(Root, "Logs"));
    public static string SettingsFile => Path.Combine(Ensure(Root), "settings.json");
    public static string ExePath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "VbsControl.exe");

    private static string Ensure(string p) { Directory.CreateDirectory(p); return p; }
}

public static class AppInfo
{
    public static Version Version { get; } =
        typeof(AppInfo).Assembly.GetName().Version ?? new Version(0, 0, 0);
    public static string VersionText => $"{Version.Major}.{Version.Minor}.{Version.Build}";
    public const string ProductName = "PittIT VBS Control";
    public const string Contact = "StephanPitt@pittit.de";
    public const string Copyright = "© 2026 Stephan Pitt · PittIT";
}

public static class Log
{
    private static readonly object Gate = new();
    public static event Action<string>? LineWritten;

    public static void Info(string msg) => Write("INFO ", msg);
    public static void Warn(string msg) => Write("WARN ", msg);
    public static void Error(string msg) => Write("FEHLER", msg);

    private static void Write(string level, string msg)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {level} {msg}";
        lock (Gate)
        {
            // UTF-8 mit BOM, damit auch Windows PowerShell 5 und der Editor Umlaute korrekt anzeigen
            try { File.AppendAllText(Path.Combine(AppPaths.Logs, $"{DateTime.Now:yyyy-MM}.log"), line + Environment.NewLine, new UTF8Encoding(true)); }
            catch { /* Protokoll darf nie die App stoppen */ }
        }
        LineWritten?.Invoke(line);
    }

    public static string ReadCurrent()
    {
        try
        {
            var f = Path.Combine(AppPaths.Logs, $"{DateTime.Now:yyyy-MM}.log");
            return File.Exists(f) ? File.ReadAllText(f) : "";
        }
        catch { return ""; }
    }
}

public sealed class AppSettings
{
    /// <summary>Der Anwender möchte dauerhaft den VMware-Modus (Wächter schlägt dann Alarm).</summary>
    public bool VmwareModeWanted { get; set; }
    /// <summary>Wächter stellt den VMware-Modus selbstständig wieder her.</summary>
    public bool WatchAutoApply { get; set; }
    /// <summary>Vorhandene Gruppenrichtlinienwerte beim Abschalten mit überschreiben.</summary>
    public bool OverwritePolicies { get; set; } = true;
    /// <summary>Beim VMware-Modus auch die Windows-Features abschalten.</summary>
    public bool VmwareModeDisablesFeatures { get; set; }
    public bool AutoUpdateCheck { get; set; } = true;
    public DateTime? LastUpdateCheck { get; set; }
    public string UpdateRepo { get; set; } = "S-PITTIT/PittIT-VBS-Control";
    public DateTime? ChangesAppliedAt { get; set; }

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(AppPaths.SettingsFile))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(AppPaths.SettingsFile)) ?? new();
        }
        catch (Exception ex) { Log.Warn($"Einstellungen nicht lesbar: {ex.Message}"); }
        return new();
    }

    public void Save()
    {
        try { File.WriteAllText(AppPaths.SettingsFile, JsonSerializer.Serialize(this, Json)); }
        catch (Exception ex) { Log.Error($"Einstellungen nicht speicherbar: {ex.Message}"); }
    }
}

public sealed record ProcResult(int ExitCode, string StdOut, string StdErr)
{
    public string Combined => (StdOut + Environment.NewLine + StdErr).Trim();
}

public static class Proc
{
    private static Encoding OemEncoding
    {
        get
        {
            try { return Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage); }
            catch { return Encoding.UTF8; }
        }
    }

    public static string System32(string exe) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), exe);

    public static ProcResult Run(string file, string args, int timeoutMs = 60_000, bool oem = true)
    {
        var psi = new ProcessStartInfo(file, args)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        if (oem)
        {
            psi.StandardOutputEncoding = OemEncoding;
            psi.StandardErrorEncoding = OemEncoding;
        }
        using var p = Process.Start(psi) ?? throw new InvalidOperationException($"{file} konnte nicht gestartet werden.");
        var so = p.StandardOutput.ReadToEndAsync();
        var se = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(timeoutMs))
        {
            try { p.Kill(true); } catch { }
            throw new TimeoutException($"{Path.GetFileName(file)} hat nicht innerhalb von {timeoutMs / 1000} s geantwortet.");
        }
        return new ProcResult(p.ExitCode, so.Result, se.Result);
    }
}
