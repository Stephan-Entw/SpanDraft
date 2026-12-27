using Xunit;

namespace SpanDraft.Tests;

// Tests with a time limit: beside other tests they would also measure the processor time and the garbage collections of those.
[CollectionDefinition("Timing", DisableParallelization = true)]
public sealed class TimingCollection;
