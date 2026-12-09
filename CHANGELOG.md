# Changelog

Alle nennenswerten Änderungen an PittIT VBS Control.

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
