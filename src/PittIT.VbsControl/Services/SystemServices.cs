using System.Management;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using PittIT.VbsControl.Models;

namespace PittIT.VbsControl.Services;

/// <summary>Zugriff auf HKLM (immer 64-Bit-Ansicht).</summary>
public static class Reg
{
    private static RegistryKey Hklm => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);

    public static RegRead Read(string path, string name)
    {
        using var root = Hklm;
        using var key = root.OpenSubKey(path, false);
        if (key is null) return RegRead.Missing;
        var v = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        return v is null ? RegRead.Missing : new RegRead(true, key.GetValueKind(name), v);
    }

    public static void WriteDword(string path, string name, int value)
    {
        using var root = Hklm;
        using var key = root.CreateSubKey(path, true);
        key.SetValue(name, value, RegistryValueKind.DWord);
        Log.Info($@"Registry: HKLM\{path}\{name} = {value} (DWORD)");
    }

    public static void Write(string path, string name, RegistryValueKind kind, object value)
    {
        using var root = Hklm;
        using var key = root.CreateSubKey(path, true);
        key.SetValue(name, value, kind);
        Log.Info($@"Registry: HKLM\{path}\{name} = {value} ({kind})");
    }

    public static void Delete(string path, string name)
    {
        using var root = Hklm;
        using var key = root.OpenSubKey(path, true);
        if (key?.GetValue(name) is null) return;
        key.DeleteValue(name, false);
        Log.Info($@"Registry: HKLM\{path}\{name} gelöscht");
    }
}

/// <summary>Boot-Konfiguration über bcdedit.</summary>
public static class Bcd
{
    private static readonly Regex LaunchType = new(@"^\s*hypervisorlaunchtype\s+(\S+)",
        RegexOptions.IgnoreCase | RegexOptions.Multiline);

    public static string? GetLaunchType()
    {
        var r = Proc.Run(Proc.System32("bcdedit.exe"), "/enum {current}");
        if (r.ExitCode != 0) throw new InvalidOperationException($"bcdedit /enum fehlgeschlagen: {r.Combined}");
        var m = LaunchType.Match(r.StdOut);
        return m.Success ? Normalize(m.Groups[1].Value) : null;
    }

    private static string Normalize(string v) => v.ToLowerInvariant() switch
    {
        "off" => "Off",
        "auto" => "Auto",
        _ => v
    };

    /// <summary>value: "off", "auto" oder null (= Wert entfernen).</summary>
    public static void SetLaunchType(string? value)
    {
        var args = value is null
            ? "/deletevalue {current} hypervisorlaunchtype"
            : $"/set {{current}} hypervisorlaunchtype {value.ToLowerInvariant()}";
        var r = Proc.Run(Proc.System32("bcdedit.exe"), args);
        if (r.ExitCode != 0)
        {
            // deletevalue auf einen nicht vorhandenen Wert ist kein Fehler
            if (value is null) { Log.Info("bcdedit: hypervisorlaunchtype war nicht gesetzt."); return; }
            throw new InvalidOperationException($"bcdedit {args} fehlgeschlagen: {r.Combined}");
        }
        Log.Info($"bcdedit {args} -> OK");
    }
}

/// <summary>Optionale Windows-Features (Abfrage per WMI, Änderung per DISM).</summary>
public static class Features
{
    public static Dictionary<string, int> Query(IEnumerable<string> names)
    {
        var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var filter = string.Join(" OR ", names.Select(n => $"Name='{n}'"));
        using var s = new ManagementObjectSearcher(@"root\cimv2",
            $"SELECT Name, InstallState FROM Win32_OptionalFeature WHERE {filter}");
        foreach (ManagementObject o in s.Get())
            using (o)
                result[(string)o["Name"]] = Convert.ToInt32(o["InstallState"]);
        foreach (var n in names) result.TryAdd(n, 3); // nicht gefunden = nicht vorhanden
        return result;
    }

    public static bool Set(string name, bool enable)
    {
        var args = enable
            ? $"/Online /Enable-Feature /FeatureName:{name} /All /NoRestart /Quiet"
            : $"/Online /Disable-Feature /FeatureName:{name} /NoRestart /Quiet";
        Log.Info($"DISM {(enable ? "aktiviere" : "deaktiviere")} {name} …");
        var r = Proc.Run(Proc.System32("dism.exe"), args, timeoutMs: 20 * 60_000);
        if (r.ExitCode is 0 or 3010)
        {
            Log.Info($"DISM {name}: OK{(r.ExitCode == 3010 ? " (Neustart erforderlich)" : "")}");
            return true;
        }
        Log.Error($"DISM {name}: Exitcode {r.ExitCode} – {r.Combined}");
        return false;
    }
}

/// <summary>Sammelt den kompletten Ist-Zustand.</summary>
public static class Status
{
    public static Snapshot Gather(AppSettings settings)
    {
        var s = new Snapshot();

        Try(s, "Betriebssystem", () =>
        {
            using var q = new ManagementObjectSearcher("SELECT Caption, BuildNumber FROM Win32_OperatingSystem");
            foreach (ManagementObject o in q.Get())
                using (o) { s.OsCaption = $"{o["Caption"]}".Trim(); s.OsBuild = $"{o["BuildNumber"]}"; }
            var ubr = Reg.Read(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "UBR").AsNumber;
            var disp = Reg.Read(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion").Value;
            if (ubr is not null) s.OsBuild += $".{ubr}";
            if (disp is not null) s.OsBuild = $"{disp} (Build {s.OsBuild})";
        });

        Try(s, "Hypervisor-Erkennung", () =>
        {
            using var q = new ManagementObjectSearcher("SELECT HypervisorPresent FROM Win32_ComputerSystem");
            foreach (ManagementObject o in q.Get())
                using (o) s.HypervisorPresent = o["HypervisorPresent"] is true;
        });

        Try(s, "VT-x in der Firmware", () =>
        {
            using var q = new ManagementObjectSearcher("SELECT VirtualizationFirmwareEnabled FROM Win32_Processor");
            foreach (ManagementObject o in q.Get())
                using (o) s.VtxFirmwareEnabled = o["VirtualizationFirmwareEnabled"] as bool?;
        });

        Try(s, "Device Guard (WMI)", () =>
        {
            using var q = new ManagementObjectSearcher(@"root\Microsoft\Windows\DeviceGuard",
                "SELECT * FROM Win32_DeviceGuard");
            foreach (ManagementObject o in q.Get())
                using (o)
                {
                    s.VbsStatus = Convert.ToInt32(o["VirtualizationBasedSecurityStatus"] ?? -1);
                    s.ServicesRunning = ToUInts(o["SecurityServicesRunning"]);
                    s.ServicesConfigured = ToUInts(o["SecurityServicesConfigured"]);
                }
        });

        Try(s, "Boot-Konfiguration (bcdedit)", () => s.HypervisorLaunchType = Bcd.GetLaunchType());

        Try(s, "Registry", () =>
        {
            var extra = new (string Path, string Name)[]
            {
                (Defs.POL, "RequirePlatformSecurityFeatures"),
                (Defs.DG, "RequirePlatformSecurityFeatures"),
            };
            foreach (var spec in Defs.Registry)
                s.Registry[spec.Id] = Reg.Read(spec.Path, spec.Name);
            foreach (var (p, n) in extra)
                s.Registry[$@"HKLM\{p}\{n}"] = Reg.Read(p, n);
        });

        Try(s, "Secure Kernel / MDM", () =>
        {
            var sk = Reg.Read(Defs.SC + @"\KeyGuard\Status", "IsSecureKernelRunning");
            s.SecureKernelRunning = sk.Exists ? sk.AsNumber == 1 : null;
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var pm = root.OpenSubKey(Defs.PM);
            if (pm is not null)
                foreach (var n in pm.GetValueNames().Where(n => !n.EndsWith("_ProviderSet") && !n.EndsWith("_WinningProvider")))
                    s.MdmValues.Add($"{n} = {pm.GetValue(n)}");
        });

        Try(s, "Windows-Features", () =>
        {
            foreach (var kv in Features.Query(Defs.Features.Select(f => f.Name)))
                s.Features[kv.Key] = kv.Value;
        });

        Try(s, "VMware Workstation", () =>
        {
            var r = Reg.Read(@"SOFTWARE\WOW6432Node\VMware, Inc.\VMware Workstation", "ProductVersion");
            if (!r.Exists) r = Reg.Read(@"SOFTWARE\VMware, Inc.\VMware Workstation", "ProductVersion");
            s.VmwareVersion = r.Exists ? $"{r.Value}" : null;
        });

        Try(s, "Neustart-Status", () =>
        {
            var boot = DateTime.Now - TimeSpan.FromMilliseconds(Environment.TickCount64);
            s.RebootPendingOwn = settings.ChangesAppliedAt is { } t && t > boot;
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var cbs = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending");
            using var wu = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
            s.RebootPendingWindows = cbs is not null || wu is not null;
        });

        return s;
    }

    private static uint[] ToUInts(object? o) => o switch
    {
        uint[] a => a,
        int[] b => b.Select(x => (uint)x).ToArray(),
        Array arr => arr.Cast<object>().Select(Convert.ToUInt32).ToArray(),
        _ => []
    };

    private static void Try(Snapshot s, string what, Action a)
    {
        try { a(); }
        catch (Exception ex)
        {
            s.Errors.Add($"{what}: {ex.Message}");
            Log.Warn($"Prüfung „{what}“ fehlgeschlagen: {ex.Message}");
        }
    }
}
