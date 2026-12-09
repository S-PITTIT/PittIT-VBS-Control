using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using PittIT.VbsControl.Models;
using PittIT.VbsControl.Services;

namespace PittIT.VbsControl;

/// <summary>
/// Kommandozeile:
///   VbsControl.exe                  GUI
///   VbsControl.exe --check          Status auf der Konsole, Exitcode 0 = VMware-tauglich, 1 = Hypervisor/VBS aktiv
///   VbsControl.exe --vmware [--reboot]   VMware-Modus anwenden
///   VbsControl.exe --hyperv [--reboot]   Hyper-V-Modus anwenden
///   VbsControl.exe --watch          Wächter (geplante Aufgabe): meldet sich nur, wenn VBS/Hypervisor wieder an sind
/// </summary>
public partial class App : Application
{
    [DllImport("kernel32.dll")] private static extern bool AttachConsole(int pid);

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        DispatcherUnhandledException += OnUnhandled;

        var args = e.Args.Select(a => a.Trim().ToLowerInvariant().TrimStart('-', '/')).ToHashSet();
        var settings = AppSettings.Load();

        try
        {
            if (args.Contains("check")) { Shutdown(RunCheck(settings)); return; }
            if (args.Contains("vmware") || args.Contains("hyperv"))
            {
                Shutdown(RunMode(settings, args.Contains("vmware"), args.Contains("reboot")));
                return;
            }
            if (args.Contains("watch"))
            {
                var snap = await Task.Run(() => Status.Gather(settings));
                if (!settings.VmwareModeWanted || !snap.HasProblem)
                {
                    Log.Info("Wächter: alles in Ordnung.");
                    Shutdown(0);
                    return;
                }

                string msg;
                if (settings.WatchAutoApply)
                {
                    Log.Warn("Wächter: VBS/Hypervisor wieder aktiv – VMware-Modus wird automatisch wiederhergestellt.");
                    await Task.Run(() => Changes.Apply(ApplyPlan.VmwareMode(settings, snap), snap, settings, null));
                    msg = "VBS bzw. der Hyper-V-Hypervisor waren wieder eingeschaltet (vermutlich durch ein Windows-Update). " +
                          "Der VMware-Modus wurde automatisch wiederhergestellt – bitte neu starten.";
                }
                else
                {
                    Log.Warn("Wächter: VBS/Hypervisor wieder aktiv.");
                    msg = "VBS bzw. der Hyper-V-Hypervisor sind wieder eingeschaltet (vermutlich durch ein Windows-Update). " +
                          "Mit „VMware-Modus anwenden“ und einem Neustart steht VT-x/EPT wieder zur Verfügung.";
                }
                ShowMain(settings, msg);
                return;
            }

            ShowMain(settings, null);
        }
        catch (Exception ex)
        {
            Log.Error($"Start: {ex}");
            MessageBox.Show(ex.Message, AppInfo.ProductName, MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(2);
        }
    }

    private void ShowMain(AppSettings settings, string? watchMessage)
    {
        var w = new MainWindow(settings, watchMessage);
        MainWindow = w;
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        w.Show();
    }

    private static int RunCheck(AppSettings settings)
    {
        AttachConsole(-1);
        var s = Status.Gather(settings);
        Console.WriteLine();
        Console.WriteLine($"{AppInfo.ProductName} {AppInfo.VersionText}");
        Console.WriteLine($"Hypervisor läuft:        {(s.HypervisorPresent ? "JA" : "nein")}");
        Console.WriteLine($"hypervisorlaunchtype:    {s.HypervisorLaunchType ?? "(nicht gesetzt)"}");
        Console.WriteLine($"VBS-Status:              {s.VbsStatus}");
        foreach (var c in Defs.Components.Where(c => c.Key != Defs.Hypervisor))
            Console.WriteLine($"{c.Key,-24} konfiguriert: {(s.IsConfiguredOn(c.Key) ? "an" : "aus")}");
        foreach (var f in Defs.Features.Where(f => s.FeatureAvailable(f.Name)))
            Console.WriteLine($"Feature {f.Name,-34} {(s.FeatureEnabled(f.Name) ? "aktiviert" : "deaktiviert")}");
        Console.WriteLine(s.VmwareReadyNow && s.VmwareReadyAfterReboot
            ? "Ergebnis: VMware-tauglich (VT-x/EPT frei)."
            : "Ergebnis: Hypervisor/VBS aktiv oder nach Neustart wieder aktiv.");
        return s.VmwareReadyNow && s.VmwareReadyAfterReboot ? 0 : 1;
    }

    private static int RunMode(AppSettings settings, bool vmware, bool reboot)
    {
        AttachConsole(-1);
        var s = Status.Gather(settings);
        var plan = vmware ? ApplyPlan.VmwareMode(settings, s) : ApplyPlan.HyperVMode();
        settings.VmwareModeWanted = vmware;
        try
        {
            Changes.Apply(plan, s, settings, new ConsoleProgress());
            Console.WriteLine(vmware ? "VMware-Modus angewendet." : "Hyper-V-Modus angewendet.");
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
            return 1;
        }
        if (reboot) Changes.Reboot();
        else Console.WriteLine("Neustart erforderlich.");
        return 0;
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error($"Unbehandelter Fehler: {e.Exception}");
        MessageBox.Show(e.Exception.Message, AppInfo.ProductName, MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}

/// <summary>Synchrone Fortschrittsausgabe für die Kommandozeile.</summary>
internal sealed class ConsoleProgress : IProgress<string>
{
    public void Report(string value) => Console.WriteLine(value);
}
