using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using PittIT.VbsControl.Models;
using PittIT.VbsControl.Services;

namespace PittIT.VbsControl.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly AppSettings _settings;
    private Snapshot? _snapshot;

    public ObservableCollection<CheckRow> Checks { get; } = [];
    public ObservableCollection<ToggleItem> ComponentToggles { get; } = [];
    public ObservableCollection<ToggleItem> FeatureToggles { get; } = [];
    public ObservableCollection<BackupFile> BackupList { get; } = [];

    public RelayCommand RefreshCommand { get; }
    public RelayCommand VmwareModeCommand { get; }
    public RelayCommand HyperVModeCommand { get; }
    public RelayCommand ApplyTogglesCommand { get; }
    public RelayCommand ResetTogglesCommand { get; }
    public RelayCommand RebootCommand { get; }
    public RelayCommand RestoreBackupCommand { get; }
    public RelayCommand OpenBackupFolderCommand { get; }
    public RelayCommand OpenLogFolderCommand { get; }
    public RelayCommand CheckUpdateCommand { get; }
    public RelayCommand MailCommand { get; }

    public MainViewModel(AppSettings settings, string? watchMessage = null)
    {
        _settings = settings;
        _watchMessage = watchMessage;
        _watchTaskEnabled = WatchTask.Exists();

        RefreshCommand = new RelayCommand(_ => RefreshAsync(), () => !IsBusy);
        VmwareModeCommand = new RelayCommand(_ => VmwareModeAsync(), () => !IsBusy && _snapshot is not null);
        HyperVModeCommand = new RelayCommand(_ => HyperVModeAsync(), () => !IsBusy && _snapshot is not null);
        ApplyTogglesCommand = new RelayCommand(_ => ApplyTogglesAsync(),
            () => !IsBusy && ComponentToggles.Concat(FeatureToggles).Any(t => t.Changed));
        ResetTogglesCommand = new RelayCommand(ResetToggles, () => !IsBusy);
        RebootCommand = new RelayCommand(Reboot, () => !IsBusy);
        RestoreBackupCommand = new RelayCommand(_ => RestoreAsync(), () => !IsBusy && SelectedBackup is not null);
        OpenBackupFolderCommand = new RelayCommand(() => OpenFolder(AppPaths.Backups));
        OpenLogFolderCommand = new RelayCommand(() => OpenFolder(AppPaths.Logs));
        CheckUpdateCommand = new RelayCommand(_ => CheckUpdateAsync(manual: true), () => !IsBusy);
        MailCommand = new RelayCommand(() => Shell($"mailto:{AppInfo.Contact}?subject=PittIT%20VBS%20Control"));

        LogText = Log.ReadCurrent();
        Log.LineWritten += line => Application.Current?.Dispatcher.BeginInvoke(() => LogText += line + Environment.NewLine);
    }

    #region Eigenschaften

    public string Title => $"{AppInfo.ProductName} {AppInfo.VersionText}";
    public string VersionText => $"Version {AppInfo.VersionText}";
    public string CopyrightText => AppInfo.Copyright;
    public string ContactText => AppInfo.Contact;

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; set => Set(ref _isBusy, value); }

    private string _statusText = "Bereit.";
    public string StatusText { get => _statusText; set => Set(ref _statusText, value); }

    private Health _bannerHealth = Health.Info;
    public Health BannerHealth { get => _bannerHealth; set => Set(ref _bannerHealth, value); }

    private string _bannerTitle = "Prüfe System …";
    public string BannerTitle { get => _bannerTitle; set => Set(ref _bannerTitle, value); }

    private string _bannerText = "";
    public string BannerText { get => _bannerText; set => Set(ref _bannerText, value); }

    private string? _watchMessage;
    public string? WatchMessage { get => _watchMessage; set => Set(ref _watchMessage, value); }

    private string _systemText = "";
    public string SystemText { get => _systemText; set => Set(ref _systemText, value); }

    private string _logText = "";
    public string LogText { get => _logText; set => Set(ref _logText, value); }

    private BackupFile? _selectedBackup;
    public BackupFile? SelectedBackup { get => _selectedBackup; set => Set(ref _selectedBackup, value); }

    private string _updateText = "";
    public string UpdateText { get => _updateText; set => Set(ref _updateText, value); }

    public bool OverwritePolicies
    {
        get => _settings.OverwritePolicies;
        set { _settings.OverwritePolicies = value; _settings.Save(); OnPropertyChanged(); }
    }

    public bool VmwareModeDisablesFeatures
    {
        get => _settings.VmwareModeDisablesFeatures;
        set { _settings.VmwareModeDisablesFeatures = value; _settings.Save(); OnPropertyChanged(); }
    }

    public bool WatchAutoApply
    {
        get => _settings.WatchAutoApply;
        set { _settings.WatchAutoApply = value; _settings.Save(); OnPropertyChanged(); }
    }

    public bool AutoUpdateCheck
    {
        get => _settings.AutoUpdateCheck;
        set { _settings.AutoUpdateCheck = value; _settings.Save(); OnPropertyChanged(); }
    }

    public string UpdateRepo
    {
        get => _settings.UpdateRepo;
        set { _settings.UpdateRepo = value.Trim(); _settings.Save(); OnPropertyChanged(); }
    }

    public bool VmwareModeWanted
    {
        get => _settings.VmwareModeWanted;
        set { _settings.VmwareModeWanted = value; _settings.Save(); OnPropertyChanged(); }
    }

    private bool _watchTaskEnabled;
    public bool WatchTaskEnabled
    {
        get => _watchTaskEnabled;
        set
        {
            if (_watchTaskEnabled == value) return;
            try
            {
                if (value) WatchTask.Install(); else WatchTask.Remove();
                _watchTaskEnabled = value;
                StatusText = value ? "Wächter eingerichtet – prüft nach jeder Anmeldung." : "Wächter entfernt.";
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Wächter", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            OnPropertyChanged();
        }
    }

    #endregion

    #region Prüfen

    public async Task RefreshAsync()
    {
        IsBusy = true;
        StatusText = "Prüfe System …";
        try
        {
            var snap = await Task.Run(() => Status.Gather(_settings));
            _snapshot = snap;
            Render(snap);
            LoadBackups();
            StatusText = $"Geprüft um {snap.Taken:HH:mm:ss}.";
        }
        catch (Exception ex)
        {
            Log.Error($"Prüfung: {ex}");
            StatusText = "Prüfung fehlgeschlagen: " + ex.Message;
        }
        finally { IsBusy = false; }
    }

    private void Render(Snapshot s)
    {
        // Banner
        if (s.VmwareReadyNow && s.VmwareReadyAfterReboot)
        {
            BannerHealth = Health.Ok;
            BannerTitle = "Kein Hypervisor aktiv – VT-x/EPT steht VMware zur Verfügung";
            BannerText = "VMware Workstation kann verschachtelte Virtualisierung (z. B. Proxmox, ESXi) nutzen.";
        }
        else if (s.VmwareReadyNow)
        {
            BannerHealth = Health.Warning;
            BannerTitle = "Aktuell frei – aber nach dem nächsten Neustart ist der Hypervisor wieder aktiv";
            BannerText = "VBS oder der Hypervisor-Start wurden (vermutlich durch ein Update) wieder eingeschaltet. „VMware-Modus anwenden“ behebt das.";
        }
        else if (s.HypervisorDespiteConfig)
        {
            BannerHealth = Health.Bad;
            BannerTitle = "Hypervisor läuft trotz ausgeschalteter Einstellungen";
            BannerText = s.FeatureEnabled("Microsoft-Hyper-V-All")
                ? "Alle bekannten Schalter stehen auf aus. Mögliche Ursachen: das installierte Hyper-V-Feature (im Reiter „Schalter“ deaktivieren) oder eine UEFI-Sperre – Details in der Übersicht."
                : "Alle bekannten Schalter stehen auf aus. Mögliche Ursachen: UEFI-Sperre oder eine neue Windows-Funktion – Details in der Übersicht und unter „Hilfe & Info“.";
        }
        else if (s.VmwareReadyAfterReboot || s.RebootPendingOwn)
        {
            BannerHealth = Health.Warning;
            BannerTitle = "Neustart erforderlich";
            BannerText = "Die Einstellungen sind für VMware korrekt, der Hypervisor läuft aber noch bis zum Neustart.";
        }
        else
        {
            BannerHealth = Health.Bad;
            BannerTitle = "Hypervisor aktiv – VMware erhält kein VT-x/EPT";
            BannerText = "Meldung in VMware: „Virtualized Intel VT-x/EPT is not supported on this platform.“ – Ursachen siehe unten.";
        }

        // Übersicht
        Checks.Clear();
        Checks.Add(new("Hypervisor läuft jetzt", YesNo(s.HypervisorPresent), "Nein",
            s.HypervisorPresent ? Health.Bad : Health.Ok,
            s.HypervisorPresent ? "Win32_ComputerSystem.HypervisorPresent = True" : "Natives VT-x verfügbar"));

        Checks.Add(new("Hypervisor-Start (BCD)", s.HypervisorLaunchType ?? "(nicht gesetzt)", "Off",
            !s.HypervisorLaunchOn ? Health.Ok : s.HypervisorLaunchType is null ? Health.Warning : Health.Bad,
            s.HypervisorLaunchType is null
                ? "Kein Eintrag – Windows startet den Hypervisor, sobald VBS oder Hyper-V ihn anfordern."
                : "bcdedit /set {current} hypervisorlaunchtype off"));

        var vbsText = s.VbsStatus switch
        {
            0 => "Aus", 1 => "Konfiguriert, läuft nicht", 2 => "Läuft", _ => "Unbekannt"
        };
        Checks.Add(new("VBS-Status (Device Guard)", vbsText, "Aus",
            s.VbsStatus switch { 0 => Health.Ok, 1 => Health.Warning, 2 => Health.Bad, _ => Health.Info },
            s.ServicesRunning.Length > 0
                ? "Aktive Dienste: " + string.Join(", ", s.ServicesRunning.Select(Svc))
                : "Keine VBS-Sicherheitsdienste aktiv"));

        foreach (var c in Defs.Components.Where(c => c.Key != Defs.Hypervisor))
        {
            var on = s.IsConfiguredOn(c.Key);
            var running = s.IsRunning(c.Key);
            Checks.Add(new(c.Title, StateOf(on, running), "Aus",
                on ? Health.Bad : running == true ? Health.Warning : Health.Ok, c.Description));
        }

        foreach (var f in Defs.Features)
        {
            if (!s.FeatureAvailable(f.Name)) continue;
            var en = s.FeatureEnabled(f.Name);
            Checks.Add(new($"Feature: {f.Title}", en ? "Aktiviert" : "Deaktiviert",
                f.BlocksVtx ? "Deaktiviert (optional)" : "egal",
                en && f.BlocksVtx ? (s.HypervisorLaunchOn ? Health.Warning : Health.Info) : Health.Ok,
                f.Description));
        }

        if (s.PolicyPresent)
            Checks.Add(new("Gruppenrichtlinie / MDM", "Werte vorhanden", "keine",
                Health.Warning,
                "Unter HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DeviceGuard sind Werte gesetzt. Domänen-GPOs/Intune überschreiben lokale Änderungen beim nächsten Abgleich."));

        if (s.MdmValues.Count > 0)
            Checks.Add(new("MDM-/Intune-Richtlinie", string.Join(", ", s.MdmValues), "keine", Health.Warning,
                "Werte unter PolicyManager\\current\\device\\DeviceGuard werden von MDM/Intune gesetzt und bei jedem Abgleich erneuert – lokal nicht dauerhaft änderbar."));

        if (s.SecureKernelRunning == true)
            Checks.Add(new("Secure Kernel (KeyGuard)", "läuft", "läuft nicht", Health.Bad,
                "Der isolierte Secure Kernel ist aktiv – ein sicheres Zeichen, dass VBS den Hypervisor startet."));

        if (s.HypervisorDespiteConfig)
            Checks.Add(new("Diagnose", "Hypervisor läuft trotz Konfiguration", "–", Health.Bad,
                "Startet der Hypervisor nach einem Neustart trotz „hypervisorlaunchtype Off“ und ausgeschalteter Schalter, " +
                "liegt die Einstellung meist in einer UEFI-Variablen (Sperre). Beim Neustart nach dem Abschalten erscheint dann eine Firmware-Abfrage " +
                "(z. B. „F3“) – diese muss bestätigt werden. Ist das Hyper-V-Feature installiert, dieses ebenfalls deaktivieren."));

        if (s.UefiLockSuspected)
            Checks.Add(new("UEFI-Sperre", "Hinweis auf Sperre", "keine", Health.Bad,
                "VBS/Credential Guard wurde mit UEFI-Sperre aktiviert. Registry-Änderungen allein reichen nicht – siehe Hilfe (SecConfig.efi / Device Guard Readiness Tool)."));

        Checks.Add(new("VT-x in der Firmware",
            s.HypervisorPresent ? "nicht ermittelbar (Hypervisor aktiv)" : s.VtxFirmwareEnabled switch { true => "Aktiviert", false => "Deaktiviert", _ => "Unbekannt" },
            "Aktiviert",
            !s.HypervisorPresent && s.VtxFirmwareEnabled == false ? Health.Bad : Health.Info,
            "Intel VT-x / AMD-V muss im BIOS/UEFI eingeschaltet sein."));

        Checks.Add(new("VMware Workstation", s.VmwareVersion ?? "nicht gefunden", "installiert", Health.Info,
            "Ab Version 17 läuft Workstation auch auf Hyper-V – dann aber ohne verschachteltes VT-x."));

        if (s.RebootPendingWindows)
            Checks.Add(new("Windows-Neustart ausstehend", "Ja", "Nein", Health.Warning,
                "Windows Update/CBS wartet auf einen Neustart – danach erneut prüfen, Updates schalten VBS gern wieder ein."));

        foreach (var e in s.Errors)
            Checks.Add(new("Prüffehler", "–", "–", Health.Warning, e));

        SystemText = $"{Environment.MachineName} · {s.OsCaption} {s.OsBuild}";

        BuildToggles(s);
    }

    private void BuildToggles(Snapshot s)
    {
        ComponentToggles.Clear();
        foreach (var c in Defs.Components)
        {
            var on = s.IsConfiguredOn(c.Key);
            ComponentToggles.Add(new ToggleItem
            {
                Key = c.Key, Title = c.Title, Description = c.Description, BlocksVtx = c.BlocksVtx,
                CurrentOn = on, DesiredOn = on,
                StateText = c.Key == Defs.Hypervisor
                    ? $"BCD: {s.HypervisorLaunchType ?? "(nicht gesetzt)"} · läuft: {YesNo(s.HypervisorPresent)}"
                    : StateOf(on, s.IsRunning(c.Key)),
                Health = on ? Health.Bad : Health.Ok,
            });
        }

        FeatureToggles.Clear();
        foreach (var f in Defs.Features)
        {
            var avail = s.FeatureAvailable(f.Name);
            var en = s.FeatureEnabled(f.Name);
            FeatureToggles.Add(new ToggleItem
            {
                Key = f.Name, Title = f.Title, Description = f.Description, IsFeature = true, BlocksVtx = f.BlocksVtx,
                CurrentOn = en, DesiredOn = en, Available = avail,
                StateText = avail ? (en ? "aktiviert" : "deaktiviert") + $" · {f.Name}" : "auf diesem System nicht verfügbar",
                Health = en && f.BlocksVtx ? Health.Warning : Health.Ok,
            });
        }
    }

    private static string StateOf(bool configured, bool? running) =>
        $"konfiguriert: {(configured ? "an" : "aus")}" +
        (running is null ? "" : $" · läuft: {YesNo(running.Value)}");

    private static string YesNo(bool b) => b ? "Ja" : "Nein";
    private static string Svc(uint id) => Defs.SecurityServices.TryGetValue(id, out var n) ? n : $"Dienst {id}";

    #endregion

    #region Ändern

    private const string HelloWarning =
        "\n⚠ Windows Hello (PIN, Fingerabdruck, Gesichtserkennung) muss nach dem Neustart neu eingerichtet werden.\n" +
        "   Halte das Kennwort deines Kontos (Microsoft- bzw. lokales Konto) für die erste Anmeldung bereit.\n";

    private async Task VmwareModeAsync()
    {
        if (_snapshot is null) return;
        var plan = ApplyPlan.VmwareMode(_settings, _snapshot);
        var msg = "VMware-Modus anwenden?\n\n" +
                  "• Hypervisor-Start (BCD) → Off\n" +
                  "• VBS, Speicherintegrität (HVCI), Credential Guard, System Guard, Hello ESS, Kernel-Stapelschutz, Windows-Hello-VBS-Schutz → aus\n" +
                  (!_settings.VmwareModeDisablesFeatures && _snapshot.FeatureEnabled("Microsoft-Hyper-V-All")
                      ? "• Hinweis: Das Hyper-V-Feature bleibt installiert. Läuft der Hypervisor danach weiter, im Reiter „Schalter“ die Features mit deaktivieren.\n" : "") +
                  (plan.Features.Count > 0 ? "• Windows-Features deaktivieren: " + string.Join(", ", plan.Features.Keys) + "\n" : "") +
                  (_settings.OverwritePolicies && _snapshot.PolicyPresent ? "• Vorhandene Richtlinienwerte werden überschrieben\n" : "") +
                  (_snapshot.IsConfiguredOn(Defs.Hello) ? HelloWarning : "") +
                  "\nVorher wird automatisch eine Sicherung angelegt. Danach ist ein Neustart nötig.\n" +
                  "Erscheint beim Neustart eine Firmware-Abfrage zum Abschalten von VBS/Credential Guard (z. B. „F3 drücken“), diese bestätigen.\n" +
                  "Hinweis: Hyper-V-VMs, WSL 2, Docker Desktop und die Windows-Sandbox laufen dann nicht mehr.";
        if (MessageBox.Show(msg, "VMware-Modus", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;

        VmwareModeWanted = true;
        await ApplyAsync(plan);
    }

    private async Task HyperVModeAsync()
    {
        if (_snapshot is null) return;
        var backup = Backups.List().FirstOrDefault(b => b.Reason == "vor VMware-Modus");
        if (backup is not null)
        {
            var r = MessageBox.Show(
                $"Hyper-V-Modus: Den Zustand vor dem letzten VMware-Modus wiederherstellen?\n\nSicherung vom {backup.Created:dd.MM.yyyy HH:mm}.\n" +
                (HelloChangedBy(backup) ? HelloWarning : "") + "\n" +
                "Ja = diese Sicherung wiederherstellen\nNein = Standard (Hypervisor Auto, VBS + Speicherintegrität an)",
                "Hyper-V-Modus", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (r == MessageBoxResult.Cancel) return;
            VmwareModeWanted = false;
            if (r == MessageBoxResult.Yes) { await RestoreAsync(backup, confirm: false); return; }
        }
        else if (MessageBox.Show("Hyper-V-Modus anwenden?\n\nHypervisor-Start → Auto, VBS und Speicherintegrität → an.\nDanach ist ein Neustart nötig.",
                     "Hyper-V-Modus", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;

        VmwareModeWanted = false;
        await ApplyAsync(ApplyPlan.HyperVMode());
    }

    private async Task ApplyTogglesAsync()
    {
        if (_snapshot is null) return;
        var plan = new ApplyPlan { OverwritePolicies = _settings.OverwritePolicies, Reason = "vor manueller Änderung" };
        foreach (var t in ComponentToggles.Where(t => t.Changed)) plan.Components[t.Key] = t.DesiredOn;
        foreach (var t in FeatureToggles.Where(t => t.Changed)) plan.Features[t.Key] = t.DesiredOn;

        var lines = ComponentToggles.Concat(FeatureToggles).Where(t => t.Changed)
            .Select(t => $"• {t.Title} → {(t.DesiredOn ? "an" : "aus")}");
        var helloChanged = ComponentToggles.Any(t => t.Key == Defs.Hello && t.Changed);
        if (MessageBox.Show("Folgende Änderungen anwenden?\n\n" + string.Join("\n", lines) + "\n" +
                            (helloChanged ? HelloWarning : "") +
                            "\n\nVorher wird eine Sicherung angelegt. Danach ist ein Neustart nötig.",
                "Änderungen anwenden", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        await ApplyAsync(plan);
    }

    private async Task ApplyAsync(ApplyPlan plan)
    {
        IsBusy = true;
        var progress = new Progress<string>(t => StatusText = t);
        string? error = null;
        try
        {
            var before = _snapshot!;
            await Task.Run(() => Changes.Apply(plan, before, _settings, progress));
        }
        catch (Exception ex) { error = ex is AggregateException ae ? ae.Message : ex.Message; }
        finally { IsBusy = false; }

        await RefreshAsync();
        WatchMessage = null;
        if (error is not null)
            MessageBox.Show(error, "Fehler", MessageBoxButton.OK, MessageBoxImage.Warning);
        AskReboot();
    }

    /// <summary>Würde die Sicherung den Windows-Hello-VBS-Schutz umschalten?</summary>
    private bool HelloChangedBy(BackupFile b)
    {
        if (_snapshot is null) return false;
        var v = b.Registry.FirstOrDefault(r => r.Name == "Enabled" && r.Path.EndsWith(@"\WindowsHello", StringComparison.OrdinalIgnoreCase));
        var wasOn = v is { Exists: true, Number: 1 };
        return wasOn != _snapshot.IsConfiguredOn(Defs.Hello);
    }

    private void AskReboot()
    {
        if (MessageBox.Show("Die Änderungen werden erst nach einem Neustart wirksam.\n\nJetzt neu starten?",
                "Neustart", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            Changes.Reboot();
    }

    private void ResetToggles()
    {
        foreach (var t in ComponentToggles.Concat(FeatureToggles)) t.DesiredOn = t.CurrentOn;
    }

    private void Reboot()
    {
        if (MessageBox.Show("Rechner jetzt neu starten?", "Neustart", MessageBoxButton.YesNo, MessageBoxImage.Question)
            == MessageBoxResult.Yes)
            Changes.Reboot();
    }

    #endregion

    #region Sicherungen

    private void LoadBackups()
    {
        var sel = SelectedBackup?.FilePath;
        BackupList.Clear();
        foreach (var b in Backups.List()) BackupList.Add(b);
        SelectedBackup = BackupList.FirstOrDefault(b => b.FilePath == sel);
    }

    private Task RestoreAsync() => SelectedBackup is null ? Task.CompletedTask : RestoreAsync(SelectedBackup, confirm: true);

    private async Task RestoreAsync(BackupFile b, bool confirm)
    {
        if (_snapshot is null) return;
        if (confirm && MessageBox.Show($"Sicherung vom {b.Created:dd.MM.yyyy HH:mm:ss} ({b.Reason}) wiederherstellen?\n" +
                                       (HelloChangedBy(b) ? HelloWarning : "") + "\n" +
                                       "Der aktuelle Zustand wird vorher ebenfalls gesichert.",
                "Wiederherstellen", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;

        IsBusy = true;
        var progress = new Progress<string>(t => StatusText = t);
        string? error = null;
        try
        {
            var current = _snapshot;
            await Task.Run(() =>
            {
                Backups.Create(current, "vor Wiederherstellung");
                Backups.Restore(b, progress, current);
                _settings.ChangesAppliedAt = DateTime.Now;
                _settings.Save();
            });
        }
        catch (Exception ex) { error = ex.Message; Log.Error($"Wiederherstellung: {ex}"); }
        finally { IsBusy = false; }

        await RefreshAsync();
        if (error is not null) MessageBox.Show(error, "Fehler", MessageBoxButton.OK, MessageBoxImage.Warning);
        AskReboot();
    }

    #endregion

    #region Update / Sonstiges

    public async Task AutoUpdateCheckAsync()
    {
        if (!_settings.AutoUpdateCheck) return;
        if (_settings.LastUpdateCheck is { } last && DateTime.Now - last < TimeSpan.FromDays(7)) return;
        await CheckUpdateAsync(manual: false);
    }

    private async Task CheckUpdateAsync(bool manual)
    {
        try
        {
            UpdateText = "Suche nach Updates …";
            var info = await Updater.CheckAsync(_settings.UpdateRepo);
            _settings.LastUpdateCheck = DateTime.Now;
            _settings.Save();
            if (info is null)
            {
                UpdateText = $"Aktuell ({AppInfo.VersionText}) – geprüft {DateTime.Now:dd.MM.yyyy HH:mm}.";
                return;
            }
            UpdateText = $"Neue Version {info.Version} verfügbar.";
            if (MessageBox.Show($"Version {info.Version} ist verfügbar (installiert: {AppInfo.VersionText}).\n\n" +
                                (string.IsNullOrWhiteSpace(info.Notes) ? "" : info.Notes.Trim() + "\n\n") +
                                "Jetzt herunterladen und installieren?",
                    "Update verfügbar", MessageBoxButton.YesNo, MessageBoxImage.Information) != MessageBoxResult.Yes) return;

            IsBusy = true;
            await Updater.DownloadAndInstallAsync(info, new Progress<string>(t => StatusText = t));
            Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            UpdateText = "Update-Prüfung: " + ex.Message;
            Log.Warn($"Update-Prüfung: {ex.Message}");
            if (manual) MessageBox.Show(ex.Message, "Update-Prüfung", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        finally { IsBusy = false; }
    }

    private static void OpenFolder(string path) => Shell(path);

    private static void Shell(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception ex) { Log.Warn($"Öffnen von {target}: {ex.Message}"); }
    }

    #endregion
}
