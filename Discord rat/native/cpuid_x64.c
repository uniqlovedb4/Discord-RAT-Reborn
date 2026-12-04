// CPUID shim for the x64 payload. .NET Framework 4.6.1 has no managed CPUID, so AntiVm.cs
// P/Invokes this export. The DLL is embedded as the "cpuid.dll" resource and extracted to
// %TEMP% on first use.
#include <windows.h>

__declspec(dllexport) void NativeCpuid(int leaf, int subleaf,
                                       int* eax, int* ebx, int* ecx, int* edx)
{
    int regs[4];
    __cpuidex(regs, leaf, subleaf);
    *eax = regs[0];
    *ebx = regs[1];
    *ecx = regs[2];
    *edx = regs[3];
}
