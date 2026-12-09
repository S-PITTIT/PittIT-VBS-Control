<p align="center"><img src="src/PittIT.VbsControl/Assets/pittit-logo.png" width="160" alt="PittIT"></p>

# PittIT VBS Control

[![Release](https://img.shields.io/github/v/release/S-PITTIT/PittIT-VBS-Control?label=Download&color=b8955a)](https://github.com/S-PITTIT/PittIT-VBS-Control/releases/latest)

Prüft und schaltet die virtualisierungsbasierte Sicherheit (VBS), die Speicherintegrität (HVCI), Credential Guard
und den Hyper-V-Hypervisor unter Windows 11 ab – damit VMware Workstation wieder natives **Intel VT-x/EPT**
bzw. AMD-V nutzen kann (z. B. für Proxmox, ESXi oder Hyper-V in einer VM).

Behebt die VMware-Meldung:

> Virtualized Intel VT-x/EPT is not supported on this platform.

## Funktionen

- Ampel-Übersicht aller Ursachen (Hypervisor, BCD, VBS, HVCI, Credential Guard, System Guard, Hello ESS,
  Kernel-Stapelschutz, Windows-Features, Gruppenrichtlinien, UEFI-Sperre)
- **VMware-Modus** und **Hyper-V-Modus** mit einem Klick, Einzelschalter für jede Komponente
- Automatische Sicherung vor jeder Änderung und Wiederherstellung per Klick
- **Wächter**: prüft nach jeder Anmeldung, ob ein Windows-Update VBS wieder eingeschaltet hat
- Kommandozeile: `VbsControl.exe --check | --vmware [--reboot] | --hyperv [--reboot] | --watch`

## Download

Aktuelles MSI: [Releases](https://github.com/S-PITTIT/PittIT-VBS-Control/releases/latest)

## Hinweis

Ohne Hypervisor laufen keine Hyper-V-VMs, kein WSL 2, kein Docker Desktop (WSL-Backend) und keine Windows-Sandbox.
Das Abschalten der Speicherintegrität verringert den Schutz des Kernels – Nutzung auf eigene Verantwortung.

---

© 2026 Stephan Pitt · PittIT · StephanPitt@pittit.de · Lizenz: [MIT](LICENSE)
