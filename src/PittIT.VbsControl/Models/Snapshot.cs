using Microsoft.Win32;

namespace PittIT.VbsControl.Models;

public sealed record RegRead(bool Exists, RegistryValueKind Kind, object? Value)
{
    public static readonly RegRead Missing = new(false, RegistryValueKind.Unknown, null);

    public long? AsNumber => Value switch
    {
        int i => (uint)i,
        long l => l,
        string s when long.TryParse(s, out var n) => n,
        _ => null
    };

    public override string ToString() => Exists ? $"{Value}" : "(nicht vorhanden)";
}

public enum Health { Ok, Info, Warning, Bad }

/// <summary>Kompletter Ist-Zustand des Systems.</summary>
public sealed class Snapshot
{
    public DateTime Taken { get; init; } = DateTime.Now;
    public string OsCaption { get; set; } = "";
    public string OsBuild { get; set; } = "";
    public bool HypervisorPresent { get; set; }
    /// <summary>0 = aus, 1 = konfiguriert aber nicht aktiv, 2 = läuft, -1 = unbekannt</summary>
    public int VbsStatus { get; set; } = -1;
    public uint[] ServicesRunning { get; set; } = [];
    public uint[] ServicesConfigured { get; set; } = [];
    public bool? VtxFirmwareEnabled { get; set; }
    /// <summary>"Auto", "Off" oder null (nicht gesetzt = Standard Auto, sofern Hyper-V installiert)</summary>
    public string? HypervisorLaunchType { get; set; }
    public Dictionary<string, RegRead> Registry { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Win32_OptionalFeature.InstallState: 1 = aktiviert, 2 = deaktiviert, 3 = nicht vorhanden</summary>
    public Dictionary<string, int> Features { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string? VmwareVersion { get; set; }
    public bool RebootPendingOwn { get; set; }
    public bool RebootPendingWindows { get; set; }
    public List<string> Errors { get; } = [];
    /// <summary>DeviceGuard\Scenarios\KeyGuard\Status\IsSecureKernelRunning</summary>
    public bool? SecureKernelRunning { get; set; }
    /// <summary>Gesetzte MDM/Intune-Werte unter PolicyManager\current\device\DeviceGuard</summary>
    public List<string> MdmValues { get; } = [];

    public RegRead Reg(RegSpec s) => Registry.TryGetValue(s.Id, out var r) ? r : RegRead.Missing;
    public RegRead Reg(string path, string name) =>
        Registry.TryGetValue($@"HKLM\{path}\{name}", out var r) ? r : RegRead.Missing;

    public bool PolicyPresent => Defs.Registry.Where(s => s.IsPolicy).Any(s => Reg(s).Exists);

    public bool UefiLockSuspected =>
        Reg(Defs.DG, "Locked").AsNumber == 1 ||
        Reg(Defs.SC + @"\HypervisorEnforcedCodeIntegrity", "Locked").AsNumber == 1 ||
        Reg(Defs.LSA, "LsaCfgFlags").AsNumber == 1 ||
        Reg(Defs.POL, "LsaCfgFlags").AsNumber == 1 ||
        Reg(Defs.POL, "HypervisorEnforcedCodeIntegrity").AsNumber == 1;

    public bool HypervisorLaunchOn =>
        !string.Equals(HypervisorLaunchType, "Off", StringComparison.OrdinalIgnoreCase);

    /// <summary>Ist die Komponente laut Konfiguration eingeschaltet?</summary>
    public bool IsConfiguredOn(string component)
    {
        long? Pol(string n) => Reg(Defs.POL, n).AsNumber;
        long? Val(string p, string n) => Reg(p, n).AsNumber;

        switch (component)
        {
            case Defs.Hypervisor:
                return HypervisorLaunchOn;
            case Defs.Vbs:
                if (Pol("EnableVirtualizationBasedSecurity") is { } pv) return pv != 0;
                return Val(Defs.DG, "EnableVirtualizationBasedSecurity") == 1;
            case Defs.Hvci:
                if (Pol("HypervisorEnforcedCodeIntegrity") is { } ph) return ph != 0;
                return Val(Defs.SC + @"\HypervisorEnforcedCodeIntegrity", "Enabled") == 1;
            case Defs.CredGuard:
                if (Pol("LsaCfgFlags") is { } pl) return pl != 0;
                return Val(Defs.LSA, "LsaCfgFlags") is 1 or 2 ||
                       Val(Defs.SC + @"\CredentialGuard", "Enabled") == 1;
            case Defs.SystemGuard:
                if (Pol("ConfigureSystemGuardLaunch") is { } ps) return ps == 1;
                return Val(Defs.SC + @"\SystemGuard", "Enabled") == 1;
            case Defs.Biometrics:
                return Val(Defs.SC + @"\SecureBiometrics", "Enabled") == 1;
            case Defs.Kss:
                return Val(Defs.SC + @"\KernelShadowStacks", "Enabled") == 1;
            case Defs.Hello:
                return Val(Defs.SC + @"\WindowsHello", "Enabled") == 1;
            default:
                return false;
        }
    }

    /// <summary>Läuft die Komponente gerade (laut Win32_DeviceGuard)? null = nicht ermittelbar.</summary>
    public bool? IsRunning(string component) => component switch
    {
        Defs.Hypervisor => HypervisorPresent,
        Defs.Vbs => VbsStatus < 0 ? null : VbsStatus == 2,
        Defs.Hvci => VbsStatus < 0 ? null : ServicesRunning.Contains(2u),
        Defs.CredGuard => VbsStatus < 0 ? null : ServicesRunning.Contains(1u),
        Defs.SystemGuard => VbsStatus < 0 ? null : ServicesRunning.Contains(3u),
        Defs.Kss => VbsStatus < 0 ? null : ServicesRunning.Contains(5u) || ServicesRunning.Contains(6u),
        Defs.Hello => SecureKernelRunning,
        _ => null
    };

    public bool FeatureEnabled(string name) => Features.TryGetValue(name, out var s) && s == 1;
    public bool FeatureAvailable(string name) => Features.TryGetValue(name, out var s) && s is 1 or 2;

    /// <summary>VMware bekommt natives VT-x/EPT, wenn kein Hypervisor läuft.</summary>
    public bool VmwareReadyNow => !HypervisorPresent;

    /// <summary>Ist alles so konfiguriert, dass nach dem nächsten Neustart kein Hypervisor mehr läuft?</summary>
    public bool VmwareReadyAfterReboot =>
        !HypervisorLaunchOn &&
        Defs.Components.Where(c => c.Key != Defs.Hypervisor).All(c => !IsConfiguredOn(c.Key));

    /// <summary>Für den Wächter: ist VBS/Hypervisor (wieder) an?</summary>
    public bool HasProblem => HypervisorPresent || !VmwareReadyAfterReboot;

    /// <summary>Alle bekannten Schalter sind aus, der Hypervisor läuft aber trotzdem (nach einem Neustart).</summary>
    public bool HypervisorDespiteConfig => HypervisorPresent && VmwareReadyAfterReboot && !RebootPendingOwn;
}
