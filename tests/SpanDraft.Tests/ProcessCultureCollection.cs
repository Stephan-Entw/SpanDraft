using Xunit;

namespace SpanDraft.Tests;

// Startup culture changes process-wide defaults; exclude all other Product collections. Every test that establishes or applies
// the process culture belongs here: elsewhere any test that reads a localized text or number could see it change meanwhile.
[CollectionDefinition("Process culture", DisableParallelization = true)]
public sealed class ProcessCultureCollection;
