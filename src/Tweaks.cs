using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SmoothRig
{
    class Tweak
    {
        public string Name, Description;
        public bool Default, IsAction;           // IsAction: a one-time job with nothing to undo
        public Func<bool> IsApplied = () => false;
        public Func<string> Apply, Revert;
        public bool Enabled
        {
            get { return Settings.GetBool("tweak:" + Name, Default); }
            set { Settings.SetBool("tweak:" + Name, value); }
        }
    }

    static class TweakCatalog
    {
        const RegistryHive CU = RegistryHive.CurrentUser;
        const string HighPerf = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", Balanced = "381b4222-f694-41f0-9685-ff5bb260df2e";
        const string Cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
        const string Desktop = @"Control Panel\Desktop", Adv = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
        const string Vfx = @"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects";
        const string Bg = @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications";
        static readonly string[] AdValues =
        {
            "SubscribedContent-338389Enabled", "SubscribedContent-310093Enabled", "SubscribedContent-338388Enabled",
            "SubscribedContent-353694Enabled", "SubscribedContent-353696Enabled", "SystemPaneSuggestionsEnabled",
            "SoftLandingEnabled", "SilentInstalledAppsEnabled"
        };

        public static List<Tweak> Build()
        {
            bool desktop = (SystemInformation.PowerStatus.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) != 0;
            var L = new List<Tweak>();

            L.Add(new Tweak
            {
                Name = "Free up RAM", Default = true, IsAction = true,
                Description = "Trims the memory held by running programs so more RAM is free right now.",
                Apply = TrimMemory
            });

            L.Add(new Tweak
            {
                Name = "High performance power plan", Default = false,
                Description = desktop ? "Keeps the processor at full speed even when idle. Makes the PC run hotter; Balanced is usually just as fast."
                                      : "Keeps the processor at full speed even when idle. Runs hotter and drains the battery faster.",
                IsApplied = () =>
                {
                    string o = Util.Capture("powercfg.exe", "/getactivescheme").ToLowerInvariant();
                    return o.Contains(HighPerf) || o.Contains("high performance") || o.Contains("ultimate performance");
                },
                Apply = SetHighPerformance,
                Revert = () => { Util.Run("powercfg.exe", "/setactive " + Balanced, null); return "Switched back to the Balanced power plan"; }
            });

            L.Add(new Tweak
            {
                Name = "Remove startup delay", Default = true,
                Description = "Starts your startup programs right after sign-in instead of waiting about 10 seconds.",
                IsApplied = () => Util.GetInt(CU, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize", "StartupDelayInMSec", -1) == 0,
                Apply = () => { Util.SetInt(CU, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize", "StartupDelayInMSec", 0); return "Startup delay removed"; },
                Revert = () => { Util.DeleteValue(CU, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize", "StartupDelayInMSec"); return "Startup delay restored"; }
            });

            L.Add(new Tweak
            {
                Name = "Faster menus", Default = true,
                Description = "Opens menus after 100 ms instead of 400 ms. Takes effect after you sign out.",
                IsApplied = () => Util.GetInt(CU, Desktop, "MenuShowDelay", 400) <= 100,
                Apply = () => { Util.SetStr(CU, Desktop, "MenuShowDelay", "100"); return "Menu delay set to 100 ms"; },
                Revert = () => { Util.SetStr(CU, Desktop, "MenuShowDelay", "400"); return "Menu delay restored to 400 ms"; }
            });

            L.Add(new Tweak
            {
                Name = "Turn off tips, suggestions and ads", Default = true,
                Description = "Stops suggested apps, tips and lock-screen ads, and stops Windows installing promoted apps.",
                IsApplied = () => Util.GetInt(CU, Cdm, "SystemPaneSuggestionsEnabled", 1) == 0 && Util.GetInt(CU, Cdm, "SilentInstalledAppsEnabled", 1) == 0,
                Apply = () => { foreach (string v in AdValues) Util.SetInt(CU, Cdm, v, 0); return "Tips, suggestions and ads turned off"; },
                Revert = () => { foreach (string v in AdValues) Util.SetInt(CU, Cdm, v, 1); return "Tips, suggestions and ads turned back on"; }
            });

            L.Add(new Tweak
            {
                Name = "Turn off Game DVR background recording", Default = true,
                Description = "Stops Xbox Game Bar from recording gameplay in the background, which costs frame rate.",
                IsApplied = () => Util.GetInt(CU, @"System\GameConfigStore", "GameDVR_Enabled", 1) == 0,
                Apply = () => { SetGameDvr(0); return "Game DVR background recording turned off"; },
                Revert = () => { SetGameDvr(1); return "Game DVR turned back on"; }
            });

            AddService(L, "Turn off telemetry service", "DiagTrack", "auto", true,
                "Stops the Connected User Experiences and Telemetry service from collecting and sending usage data.");

            L.Add(new Tweak
            {
                Name = "Stop background apps", Default = false,
                Description = "Stops Store apps running in the background. Their notifications (Mail, Phone Link…) may stop too.",
                IsApplied = () => Util.GetInt(CU, Bg, "GlobalUserDisabled", 0) == 1,
                Apply = () => { Util.SetInt(CU, Bg, "GlobalUserDisabled", 1); Util.SetInt(CU, @"Software\Microsoft\Windows\CurrentVersion\Search", "BackgroundAppGlobalToggle", 0); return "Background apps stopped"; },
                Revert = () => { Util.SetInt(CU, Bg, "GlobalUserDisabled", 0); Util.SetInt(CU, @"Software\Microsoft\Windows\CurrentVersion\Search", "BackgroundAppGlobalToggle", 1); return "Background apps allowed again"; }
            });

            L.Add(new Tweak
            {
                Name = "Visual effects for performance", Default = false,
                Description = "Turns off animations, fades and shadows but keeps smooth fonts and thumbnails. Takes effect after you sign out.",
                IsApplied = () => Util.GetInt(CU, Vfx, "VisualFXSetting", 0) == 3 && Util.GetInt(CU, Desktop + @"\WindowMetrics", "MinAnimate", 1) == 0,
                Apply = () => { SetVisualEffects(true); return "Visual effects set for performance"; },
                Revert = () => { SetVisualEffects(false); return "Visual effects restored"; }
            });

            AddService(L, "Turn off SysMain (Superfetch)", "SysMain", "auto", false,
                "Stops preloading apps into memory. Helps PCs with a hard disk; makes little difference on an SSD.");
            AddService(L, "Turn off Windows Search indexing", "WSearch", "delayed-auto", false,
                "Stops background file indexing. Searching in Start and Explorer becomes slower.");

            L.Add(new Tweak
            {
                Name = "Turn off hibernation", Default = false,
                Description = "Deletes hiberfil.sys (often several GB) and turns off hibernate and Fast Startup.",
                IsApplied = () => !File.Exists(Path.Combine(Util.SystemDrive, "hiberfil.sys")),
                Apply = () => { Util.Run("powercfg.exe", "/hibernate off", null); return "Hibernation turned off"; },
                Revert = () => { Util.Run("powercfg.exe", "/hibernate on", null); return "Hibernation turned on"; }
            });

            L.Add(new Tweak
            {
                Name = "Optimize drives", Default = false, IsAction = true,
                Description = "Runs TRIM on SSDs and defragments hard disks. Can take a long time on a hard disk.",
                Apply = () => Util.Run("defrag.exe", "/C /O", null) == 0 ? "Drives optimized" : "Drive optimization reported a problem"
            });

            return L;
        }

        static void AddService(List<Tweak> L, string name, string svc, string restore, bool def, string desc)
        {
            if (!Util.ServiceExists(svc)) return;
            L.Add(new Tweak
            {
                Name = name, Default = def, Description = desc,
                IsApplied = () => Util.ServiceStartType(svc) == 4,
                Apply = () => { Util.ConfigureService(svc, "disabled", false); return name.Replace("Turn off", "Turned off"); },
                Revert = () => { Util.ConfigureService(svc, restore, true); return name.Replace("Turn off", "Turned back on"); }
            });
        }

        static void SetGameDvr(int on)
        {
            Util.SetInt(CU, @"System\GameConfigStore", "GameDVR_Enabled", on);
            Util.SetInt(CU, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", on);
        }

        static void SetVisualEffects(bool performance)
        {
            int on = performance ? 0 : 1;
            Util.SetInt(CU, Vfx, "VisualFXSetting", performance ? 3 : 0);
            using (RegistryKey k = Util.Key(CU, Desktop, true))
                k.SetValue("UserPreferencesMask", performance
                    ? new byte[] { 0x90, 0x12, 0x03, 0x80, 0x10, 0x00, 0x00, 0x00 }
                    : new byte[] { 0x9E, 0x1E, 0x07, 0x80, 0x12, 0x00, 0x00, 0x00 }, RegistryValueKind.Binary);
            Util.SetStr(CU, Desktop + @"\WindowMetrics", "MinAnimate", on.ToString());
            Util.SetInt(CU, Adv, "TaskbarAnimations", on);
            Util.SetInt(CU, Adv, "ListviewAlphaSelect", on);
            Util.SetInt(CU, Adv, "ListviewShadow", on);
            Util.SetInt(CU, @"Software\Microsoft\Windows\DWM", "EnableAeroPeek", on);
        }

        static string SetHighPerformance()
        {
            if (Util.Run("powercfg.exe", "/setactive " + HighPerf, null) == 0) return "Switched to the High performance power plan";
            // Some PCs hide the plan; recreate it from the built-in template.
            Match m = Regex.Match(Util.Capture("powercfg.exe", "/duplicatescheme " + HighPerf),
                "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
            if (m.Success && Util.Run("powercfg.exe", "/setactive " + m.Value, null) == 0) return "Created and switched to a High performance power plan";
            return "This PC does not offer a High performance power plan";
        }

        static string TrimMemory()
        {
            long before = Util.AvailableRam();
            foreach (Process p in Process.GetProcesses())
            {
                try { if (p.Id > 4) Native.EmptyWorkingSet(p.Handle); }
                catch { }
                finally { p.Dispose(); }
            }
            Thread.Sleep(1000);
            return "Freed " + Util.Size(Math.Max(0, Util.AvailableRam() - before)) + " of RAM";
        }
    }
}
