using Xunit;

// Log and the registries are process-wide, so tests run one at a time.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
