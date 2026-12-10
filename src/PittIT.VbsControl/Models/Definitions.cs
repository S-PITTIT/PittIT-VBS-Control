namespace PittIT.VbsControl.Models;

/// <summary>Ein Registry-Wert unter HKLM, der zu einer Komponente gehört.</summary>
/// <param name="Component">Schlüssel der Komponente (vbs, hvci, …)</param>
/// <param name="Path">Pfad unterhalb von HKLM</param>
/// <param name="Name">Wertname</param>
/// <param name="OnValue">Wert für "an" – null = beim Einschalten nicht anfassen</param>
/// <param name="OffValue">Wert für "aus"</param>
/// <param name="OnlyIfExists">Nur schreiben, wenn der Wert bereits existiert (z. B. Locked, Richtlinien)</param>
/// <param name="IsPolicy">Gruppenrichtlinien-/MDM-Schlüssel</param>
public sealed record RegSpec(string Component, string Path, string Name, int? OnValue, int OffValue,
                             bool OnlyIfExists = false, bool IsPolicy = false)
{
    public string Id => $@"HKLM\{Path}\{Name}";
}

public sealed record ComponentDef(string Key, string Title, string Description, bool BlocksVtx);

public sealed record FeatureDef(string Name, string Title, string Description, bool BlocksVtx);

public static class Defs
{
    public const string DG = @"SYSTEM\CurrentControlSet\Control\DeviceGuard";
    public const string SC = DG + @"\Scenarios";
    public const string LSA = @"SYSTEM\CurrentControlSet\Control\Lsa";
    public const string POL = @"SOFTWARE\Policies\Microsoft\Windows\DeviceGuard";

    public const string Hypervisor = "hypervisor";
    public const string Vbs = "vbs";
    public const string Hvci = "hvci";
    public const string CredGuard = "credguard";
    public const string SystemGuard = "systemguard";
    public const string Biometrics = "biometrics";
    public const string Kss = "kss";
    public const string Hello = "hello";
    public const string PM = @"SOFTWARE\Microsoft\PolicyManager\current\device\DeviceGuard";

    public static readonly ComponentDef[] Components =
    [
        new(Hypervisor, "Windows-Hypervisor beim Start laden (BCD hypervisorlaunchtype)",
            "Hauptschalter. Steht er auf \"Auto\", lädt Windows den Hyper-V-Hypervisor und VMware erhält kein natives VT-x/EPT mehr.", true),
        new(Vbs, "Virtualisierungsbasierte Sicherheit (VBS)",
            "DeviceGuard\\EnableVirtualizationBasedSecurity – startet den Hypervisor auch ohne Hyper-V-Feature.", true),
        new(Hvci, "Speicherintegrität / Kernisolierung (HVCI)",
            "Wird von Windows-Updates und der Windows-Sicherheit gern wieder eingeschaltet. Benötigt VBS.", true),
        new(CredGuard, "Credential Guard",
            "Schützt LSA-Geheimnisse per VBS (LsaCfgFlags). Bei UEFI-Sperre reicht die Registry nicht.", true),
        new(SystemGuard, "System Guard Secure Launch",
            "DRTM-Schutz beim Start, setzt VBS voraus.", true),
        new(Biometrics, "Erweiterte Anmeldesicherheit (Windows Hello ESS)",
            "Sichert biometrische Daten per VBS ab. Nach dem Abschalten ggf. Windows Hello neu einrichten.", true),
        new(Kss, "Kernelmodus-Stapelschutz (Hardware-enforced Stack Protection)",
            "Windows-11-Funktion der Kernisolierung, setzt HVCI/VBS voraus.", true),
        new(Hello, "Windows-Hello-Schutz per VBS (Scenarios\\WindowsHello)",
            "Ab Windows 11 24H2 startet Windows hierüber den Hypervisor samt Secure Kernel – auch wenn VBS, HVCI und der Hypervisor-Start aus sind. Beim nächsten Start fragt die Firmware ggf. nach einer Bestätigung (F3 bzw. Taste laut Anzeige). PIN/Gesichtserkennung danach ggf. neu einrichten.", true),
    ];

    public static readonly RegSpec[] Registry =
    [
        new(Vbs, DG, "EnableVirtualizationBasedSecurity", 1, 0),
        new(Vbs, DG, "Locked", null, 0, OnlyIfExists: true),
        new(Hvci, SC + @"\HypervisorEnforcedCodeIntegrity", "Enabled", 1, 0),
        new(Hvci, SC + @"\HypervisorEnforcedCodeIntegrity", "Locked", null, 0, OnlyIfExists: true),
        new(CredGuard, LSA, "LsaCfgFlags", 2, 0),
        new(CredGuard, SC + @"\CredentialGuard", "Enabled", 1, 0, OnlyIfExists: true),
        new(SystemGuard, SC + @"\SystemGuard", "Enabled", 1, 0, OnlyIfExists: true),
        new(Biometrics, SC + @"\SecureBiometrics", "Enabled", 1, 0, OnlyIfExists: true),
        new(Kss, SC + @"\KernelShadowStacks", "Enabled", 1, 0, OnlyIfExists: true),
        new(Hello, SC + @"\WindowsHello", "Enabled", 1, 0, OnlyIfExists: true),

        // Gruppenrichtlinien / MDM – werden nur beim Abschalten überschrieben (wenn vorhanden und gewünscht)
        new(Vbs, POL, "EnableVirtualizationBasedSecurity", null, 0, OnlyIfExists: true, IsPolicy: true),
        new(Hvci, POL, "HypervisorEnforcedCodeIntegrity", null, 0, OnlyIfExists: true, IsPolicy: true),
        new(CredGuard, POL, "LsaCfgFlags", null, 0, OnlyIfExists: true, IsPolicy: true),
        new(SystemGuard, POL, "ConfigureSystemGuardLaunch", null, 2, OnlyIfExists: true, IsPolicy: true),
    ];

    public static readonly FeatureDef[] Features =
    [
        new("Microsoft-Hyper-V-All", "Hyper-V",
            "Hyper-V-Plattform und Verwaltungstools. Setzt beim Aktivieren den Hypervisor-Start wieder auf \"Auto\".", true),
        new("HypervisorPlatform", "Windows-Hypervisorplattform (WHP)",
            "API für Drittanbieter-Hypervisoren auf Hyper-V-Basis.", true),
        new("VirtualMachinePlatform", "VM-Plattform",
            "Wird von WSL 2, Docker Desktop und dem Android-Subsystem benötigt – Abschalten legt diese lahm.", true),
        new("Containers-DisposableClientVM", "Windows-Sandbox",
            "Startet bei Nutzung den Hypervisor.", true),
        new("Microsoft-Windows-Subsystem-Linux", "Windows-Subsystem für Linux (WSL)",
            "WSL 1 braucht keinen Hypervisor – nur zur Information, blockiert VT-x nicht.", false),
    ];

    public static readonly Dictionary<uint, string> SecurityServices = new()
    {
        [1] = "Credential Guard",
        [2] = "HVCI (Speicherintegrität)",
        [3] = "System Guard Secure Launch",
        [4] = "SMM-Firmwaremessung",
        [5] = "Kernelmodus-Stapelschutz",
        [6] = "Kernelmodus-Stapelschutz (Überwachung)",
        [7] = "Hypervisor-Enforced Paging Translation",
    };
}
