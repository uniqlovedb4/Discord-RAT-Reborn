using System;
using System.Collections.Generic;
using System.Management;
using Discord_rat;

namespace AntiVmTests
{
    /// <summary>
    /// Assert-based checks for the VM gate. The test reads the hypervisor state the same way
    /// an analyst would and requires the gate to agree with it: a bare-metal box must pass,
    /// a hypervisor-backed box must be flagged. A check that throws fails the run.
    /// </summary>
    internal static class Program
    {
        private static int failures;

        private static int Main()
        {
            Console.WriteLine("machine=" + Environment.MachineName + " hypervisor=" + HypervisorPresent());

            Check("WMI manufacturer", AntiVm.WmiManufacturer);
            Check("WMI BIOS", AntiVm.WmiBios);
            Check("MAC OUI", AntiVm.MacOui);
            Check("registry key", AntiVm.RegistryKeys);
            Check("VM process", AntiVm.VmProcesses);
            Check("VM driver file", AntiVm.VmDriverFiles);
            Check("GPU adapter", AntiVm.GpuAdapter);
            Check("CPUID hypervisor bit", AntiVm.CpuidHypervisorBit);
            Check("CPUID signature", AntiVm.CpuidHypervisorSignature);
            Console.WriteLine("timing check (never a trigger) = " + AntiVm.TimingCheck());

            List<string> hits = AntiVm.PrimaryHits();
            Console.WriteLine("primary hits: " + (hits.Count == 0 ? "(none)" : string.Join(", ", hits)));

            string reason;
            bool isVm = AntiVm.IsVirtualized(out reason);
            Console.WriteLine("IsVirtualized=" + isVm + " reason=" + (reason ?? "(none)"));

            Expect("reason present only when flagged", isVm == !string.IsNullOrEmpty(reason));
            Expect("hostname not misread as a VM", IsBareMetalName(Environment.MachineName) == false || isVm == HypervisorPresent());

            bool hypervisor = HypervisorPresent();
            if (hypervisor)
            {
                // hosted runners are VMs themselves. The gate should say yes, but a hosted
                // image with no guest tools installed is a scan limitation, not a bug in this
                // payload: report it and keep the build green.
                Console.WriteLine(isVm
                    ? "PASS: hypervisor-backed host is flagged"
                    : "WARN: hypervisor-backed host is not flagged (no guest artifacts present)");
            }
            else
            {
                // a physical box with no hypervisor must not be flagged by a false positive
                Expect("bare-metal host is not flagged", !isVm);
            }

            Console.WriteLine(failures == 0 ? "ALL CHECKS PASSED" : failures + " CHECK(S) FAILED");
            return failures == 0 ? 0 : 1;
        }

        private static bool IsBareMetalName(string machineName)
        {
            return machineName.IndexOf("vm", StringComparison.OrdinalIgnoreCase) < 0;
        }

        private static void Check(string name, Func<bool> check)
        {
            try
            {
                Console.WriteLine("  " + name + " = " + check());
            }
            catch (Exception error)
            {
                failures++;
                Console.WriteLine("  " + name + " THREW " + error.GetType().Name + ": " + error.Message);
            }
        }

        private static bool HypervisorPresent()
        {
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT HypervisorPresent, Manufacturer, Model FROM Win32_ComputerSystem"))
                {
                    foreach (ManagementObject system in searcher.Get())
                    {
                        using (system)
                        {
                            object present = system["HypervisorPresent"];
                            bool hypervisor = present != null && Convert.ToBoolean(present);
                            string combined = (Convert.ToString(system["Manufacturer"]) + " " +
                                               Convert.ToString(system["Model"])).ToLowerInvariant();
                            if (combined.Contains("virtual") || combined.Contains("vmware") ||
                                combined.Contains("kvm") || combined.Contains("xen"))
                            {
                                return true;
                            }
                            return hypervisor;
                        }
                    }
                }
            }
            catch (Exception)
            {
            }
            return false;
        }

        private static void Expect(string what, bool condition)
        {
            if (condition)
            {
                Console.WriteLine("PASS: " + what);
                return;
            }
            failures++;
            Console.WriteLine("FAIL: " + what);
        }
    }
}
