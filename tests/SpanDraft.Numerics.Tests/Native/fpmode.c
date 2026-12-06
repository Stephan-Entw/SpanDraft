/*
 * Test-only helper for the managed floating-point mode tests (DEV-96 E8, docs/TESTING.md). It reads and writes the
 * floating-point control register of the calling thread: MXCSR on x86-64, FPCR on AArch64. It performs no floating-point
 * arithmetic itself. The test infrastructure restores the original register value after every scope.
 */
#include <stdint.h>

#if defined(_WIN32)
#define SPANDRAFT_EXPORT __declspec(dllexport)
#else
#define SPANDRAFT_EXPORT __attribute__((visibility("default")))
#endif

#if defined(__x86_64__) || defined(_M_X64)
#include <immintrin.h>

SPANDRAFT_EXPORT int spandraft_fp_architecture(void) { return 1; }
SPANDRAFT_EXPORT uint64_t spandraft_fp_get(void) { return (uint64_t)_mm_getcsr(); }
SPANDRAFT_EXPORT void spandraft_fp_set(uint64_t value) { _mm_setcsr((unsigned int)value); }

#elif defined(__aarch64__) || defined(_M_ARM64)

SPANDRAFT_EXPORT int spandraft_fp_architecture(void) { return 2; }
SPANDRAFT_EXPORT uint64_t spandraft_fp_get(void)
{
    uint64_t value;
    __asm__ volatile("mrs %0, fpcr" : "=r"(value));
    return value;
}
SPANDRAFT_EXPORT void spandraft_fp_set(uint64_t value) { __asm__ volatile("msr fpcr, %0" : : "r"(value)); }

#else
#error "Unsupported architecture for the floating-point mode helper."
#endif
