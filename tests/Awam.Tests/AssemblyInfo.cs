using Xunit;

// AwAUI's SingleViewApplicationLifetime uses a process-wide Application.Current singleton, so headless UI tests
// must not run concurrently. Disabling parallelization across the suite also keeps allocation-budget probes quiet.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
