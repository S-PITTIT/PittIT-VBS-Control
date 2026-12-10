# Changelog

Alle nennenswerten Änderungen an PittIT VBS Control.

## [0.3.0] – 2026-12-10

### Behoben
- VBS und Hypervisor liefen auf Windows 11 24H2+ trotz VMware-Modus weiter: Der VBS-Schutz für Windows Hello
  (`DeviceGuard\Scenarios\WindowsHello`) wird jetzt erkannt und im VMware-Modus abgeschaltet
- Protokoll wird als UTF-8 mit BOM geschrieben (Umlaute in PowerShell/Editor korrekt)

### Neu
- Diagnose „Hypervisor läuft trotz ausgeschalteter Einstellungen“ statt dauerhaft „Neustart erforderlich“
- Anzeige des Secure Kernels (KeyGuard) und von MDM-/Intune-Richtlinien unter `PolicyManager\current\device\DeviceGuard`
- Hinweis auf Firmware-Bestätigung (z. B. F3) und auf das installierte Hyper-V-Feature
- Warnung in allen Bestätigungsdialogen, wenn sich der Windows-Hello-Schutz ändert: PIN, Fingerabdruck und Gesicht
  müssen danach neu eingerichtet werden, Kontokennwort bereithalten

## [0.2.0] – 2026-12-09

### Geändert
- README: Badge mit der aktuellen Release-Version
- Test der Release-Pipeline nach Veröffentlichung des Repos (Ruleset, Pflicht-Check „build“, automatisches Release)

## [0.1.0] – 2026-12-09

### Neu
- Prüfung: laufender Hypervisor, `hypervisorlaunchtype`, VBS-Status (Win32_DeviceGuard), Speicherintegrität (HVCI),
  Credential Guard, System Guard, Windows Hello ESS, Kernelmodus-Stapelschutz, Windows-Features
  (Hyper-V, Hypervisorplattform, VM-Plattform, Sandbox, WSL), Gruppenrichtlinien, UEFI-Sperre, VT-x in der Firmware,
  VMware-Workstation-Version, ausstehende Neustarts
- Ein-Klick „VMware-Modus“ (alles aus) und „Hyper-V-Modus“ (Zustand vor dem VMware-Modus oder Standard)
- Einzelschalter für alle Komponenten und Features
- Automatische Sicherung vor jeder Änderung, Wiederherstellung per Klick
- Wächter als geplante Aufgabe bei der Anmeldung (optional mit automatischer Wiederherstellung)
- Kommandozeile `--check`, `--vmware`, `--hyperv`, `--reboot`, `--watch`
- Update-Prüfung über GitHub-Releases
- MSI (WiX 5.0.2), self-contained .NET 10
