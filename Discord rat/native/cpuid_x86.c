// CPUID shim for a 32-bit payload build. Same export and signature as cpuid_x64.c.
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
