using Xunit.Sdk;
using Xunit.v3;

// Keeps the real IPC and process tests serial within this module, as they ran in the Desktop module before.
// Other test modules may still run in parallel with this one.
[assembly: Parallelization(Mode = ParallelMode.None)]
