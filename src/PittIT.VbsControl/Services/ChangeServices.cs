using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using PittIT.VbsControl.Models;

namespace PittIT.VbsControl.Services;

public sealed class BackupValue
{
    public string Path { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Exists { get; set; }
    public string? Kind { get; set; }
    public long? Number { get; set; }
    public string? Text { get; set; }
}

public sealed class BackupFile
{
    public DateTime Created { get; set; } = DateTime.Now;
    public string Reason { get; set; } = "";
    public string Machine { get; set; } = Environment.MachineName;
    public string AppVersion { get; set; } = AppInfo.VersionText;
    public string? HypervisorLaunchType { get; set; }
    public List<BackupValue> Registry { get; set; } = [];
    public Dictionary<string, int> Features { get; set; } = new();

    [System.Text.Json.Serialization.JsonIgnore] public string FilePath { get; set; } = "";
    [System.Text.Json.Serialization.JsonIgnore] public string Display => $"{Created:dd.MM.yyyy HH:mm:ss}  –  {Reason}";
}

public static class Backups
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static BackupFile Create(Snapshot s, string reason)
    {
        var b = new BackupFile { Reason = reason, HypervisorLaunchType = s.HypervisorLaunchType };
        foreach (var spec in Defs.Registry)
        {
            var r = s.Reg(spec);
            b.Registry.Add(new BackupValue
            {
                Path = spec.Path, Name = spec.Name, Exists = r.Exists,
                Kind = r.Exists ? r.Kind.ToString() : null,
                Number = r.Kind is RegistryValueKind.DWord or RegistryValueKind.QWord ? r.AsNumber : null,
                Text = r.Kind is RegistryValueKind.String or RegistryValueKind.ExpandString ? r.Value as string : null,
            });
        }
        foreach (var kv in s.Features) b.Features[kv.Key] = kv.Value;

        b.FilePath = System.IO.Path.Combine(AppPaths.Backups, $"{b.Created:yyyyMMdd-HHmmss}.json");
        File.WriteAllText(b.FilePath, JsonSerializer.Serialize(b, Json));
        Log.Info($"Sicherung angelegt: {b.FilePath} ({reason})");
        return b;
    }

    public static List<BackupFile> List()
    {
        var list = new List<BackupFile>();
        foreach (var f in Directory.EnumerateFiles(AppPaths.Backups, "*.json"))
        {
            try
            {
                var b = JsonSerializer.Deserialize<BackupFile>(File.ReadAllText(f));
                if (b is null) continue;
                b.FilePath = f;
                list.Add(b);
            }
            catch (Exception ex) { Log.Warn($"Sicherung {f} nicht lesbar: {ex.Message}"); }
        }
        return list.OrderByDescending(b => b.Created).ToList();
    }

    public static void Restore(BackupFile b, IProgress<string>? progress, Snapshot current)
    {
        progress?.Report("Stelle Registry-Werte wieder her …");
        foreach (var v in b.Registry)
        {
            try
            {
                if (!v.Exists) { Reg.Delete(v.Path, v.Name); continue; }
                var kind = Enum.TryParse<RegistryValueKind>(v.Kind, out var k) ? k : RegistryValueKind.DWord;
                object value = kind switch
                {
                    RegistryValueKind.DWord => unchecked((int)(v.Number ?? 0)),
                    RegistryValueKind.QWord => v.Number ?? 0,
                    _ => v.Text ?? ""
                };
                Reg.Write(v.Path, v.Name, kind, value);
            }
            catch (Exception ex) { Log.Error($@"Wiederherstellen HKLM\{v.Path}\{v.Name}: {ex.Message}"); }
        }

        progress?.Report("Stelle Boot-Konfiguration wieder her …");
        Bcd.SetLaunchType(b.HypervisorLaunchType?.ToLowerInvariant());

        foreach (var kv in b.Features)
        {
            if (kv.Value is not (1 or 2)) continue;
            var want = kv.Value == 1;
            if (current.FeatureAvailable(kv.Key) && current.FeatureEnabled(kv.Key) != want)
            {
                progress?.Report($"{(want ? "Aktiviere" : "Deaktiviere")} {kv.Key} (kann dauern) …");
                Features.Set(kv.Key, want);
            }
        }
        Log.Info($"Sicherung vom {b.Created:dd.MM.yyyy HH:mm:ss} wiederhergestellt.");
    }
}

/// <summary>Gewünschter Zielzustand, der angewendet werden soll.</summary>
public sealed class ApplyPlan
{
    public Dictionary<string, bool> Components { get; } = new();
    public Dictionary<string, bool> Features { get; } = new(StringComparer.OrdinalIgnoreCase);
    public bool OverwritePolicies { get; set; } = true;
    public string Reason { get; set; } = "Manuelle Änderung";

    public static ApplyPlan VmwareMode(AppSettings settings, Snapshot s)
    {
        var p = new ApplyPlan { OverwritePolicies = settings.OverwritePolicies, Reason = "vor VMware-Modus" };
        foreach (var c in Defs.Components) p.Components[c.Key] = false;
        if (settings.VmwareModeDisablesFeatures)
            foreach (var f in Defs.Features.Where(f => f.BlocksVtx && s.FeatureEnabled(f.Name)))
                p.Features[f.Name] = false;
        return p;
    }

    public static ApplyPlan HyperVMode()
    {
        var p = new ApplyPlan { Reason = "vor Hyper-V-Modus" };
        p.Components[Defs.Hypervisor] = true;
        p.Components[Defs.Vbs] = true;
        p.Components[Defs.Hvci] = true;
        return p;
    }
}

public static class Changes
{
    /// <summary>Wendet den Plan an. Vorher wird immer eine Sicherung erstellt.</summary>
    public static BackupFile Apply(ApplyPlan plan, Snapshot before, AppSettings settings, IProgress<string>? progress)
    {
        progress?.Report("Erstelle Sicherung …");
        var backup = Backups.Create(before, plan.Reason);
        var errors = new List<string>();

        foreach (var (component, on) in plan.Components)
        {
            try
            {
                if (component == Defs.Hypervisor)
                {
                    if (before.IsConfiguredOn(Defs.Hypervisor) == on && before.HypervisorLaunchType is not null) continue;
                    progress?.Report($"Hypervisor-Start auf „{(on ? "Auto" : "Off")}“ …");
                    Bcd.SetLaunchType(on ? "auto" : "off");
                    continue;
                }

                progress?.Report($"{(on ? "Aktiviere" : "Deaktiviere")} {Title(component)} …");
                foreach (var spec in Defs.Registry.Where(r => r.Component == component))
                {
                    var exists = before.Reg(spec).Exists;
                    if (spec.IsPolicy && (!plan.OverwritePolicies || on)) continue;
                    if (spec.OnlyIfExists && !exists) continue;
                    var value = on ? spec.OnValue : spec.OffValue;
                    if (value is null) continue;
                    Reg.WriteDword(spec.Path, spec.Name, value.Value);
                }
            }
            catch (Exception ex)
            {
                errors.Add($"{Title(component)}: {ex.Message}");
                Log.Error($"{Title(component)}: {ex.Message}");
            }
        }

        foreach (var (feature, on) in plan.Features)
        {
            progress?.Report($"{(on ? "Aktiviere" : "Deaktiviere")} Feature {feature} (kann einige Minuten dauern) …");
            if (!Features.Set(feature, on)) errors.Add($"Feature {feature}: DISM-Fehler (siehe Protokoll)");
        }

        settings.ChangesAppliedAt = DateTime.Now;
        settings.Save();

        if (errors.Count > 0)
            throw new AggregateException("Nicht alle Änderungen konnten angewendet werden:\n• " + string.Join("\n• ", errors));
        Log.Info($"Änderungen angewendet ({plan.Reason}). Neustart erforderlich.");
        return backup;
    }

    public static string Title(string component) =>
        Defs.Components.FirstOrDefault(c => c.Key == component)?.Title ?? component;

    public static void Reboot()
    {
        Log.Info("Neustart wird ausgelöst.");
        Proc.Run(Proc.System32("shutdown.exe"),
            "/r /t 5 /c \"PittIT VBS Control: Neustart zum Übernehmen der Änderungen\" /d p:4:1");
    }
}

/// <summary>Geplante Aufgabe, die nach jeder Anmeldung prüft, ob VBS/Hypervisor wieder aktiv sind.</summary>
public static class WatchTask
{
    public const string TaskName = @"PittIT\VbsControl-Waechter";

    public static bool Exists()
    {
        try { return Proc.Run(Proc.System32("schtasks.exe"), $"/Query /TN \"{TaskName}\"").ExitCode == 0; }
        catch { return false; }
    }

    public static void Install()
    {
        var user = System.Security.Principal.WindowsIdentity.GetCurrent().Name;
        var exe = AppPaths.ExePath;
        string X(string s) => System.Security.SecurityElement.Escape(s) ?? s;
        var xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.4" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo>
                <Author>PittIT</Author>
                <Description>PittIT VBS Control – prüft nach der Anmeldung, ob VBS oder der Hyper-V-Hypervisor (z. B. durch ein Windows-Update) wieder aktiviert wurden.</Description>
              </RegistrationInfo>
              <Triggers>
                <LogonTrigger>
                  <Enabled>true</Enabled>
                  <UserId>{X(user)}</UserId>
                  <Delay>PT45S</Delay>
                </LogonTrigger>
              </Triggers>
              <Principals>
                <Principal id="Author">
                  <UserId>{X(user)}</UserId>
                  <LogonType>InteractiveToken</LogonType>
                  <RunLevel>HighestAvailable</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <AllowHardTerminate>true</AllowHardTerminate>
                <StartWhenAvailable>true</StartWhenAvailable>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Enabled>true</Enabled>
              </Settings>
              <Actions Context="Author">
                <Exec>
                  <Command>"{X(exe)}"</Command>
                  <Arguments>--watch</Arguments>
                </Exec>
              </Actions>
            </Task>
            """;
        var tmp = Path.Combine(Path.GetTempPath(), "PittIT-VbsControl-Task.xml");
        File.WriteAllText(tmp, xml, System.Text.Encoding.Unicode);
        try
        {
            var r = Proc.Run(Proc.System32("schtasks.exe"), $"/Create /TN \"{TaskName}\" /XML \"{tmp}\" /F");
            if (r.ExitCode != 0) throw new InvalidOperationException($"schtasks: {r.Combined}");
            Log.Info($"Wächter-Aufgabe „{TaskName}“ für {user} angelegt.");
        }
        finally { try { File.Delete(tmp); } catch { } }
    }

    public static void Remove()
    {
        var r = Proc.Run(Proc.System32("schtasks.exe"), $"/Delete /TN \"{TaskName}\" /F");
        if (r.ExitCode != 0 && Exists()) throw new InvalidOperationException($"schtasks: {r.Combined}");
        Log.Info($"Wächter-Aufgabe „{TaskName}“ entfernt.");
    }
}
