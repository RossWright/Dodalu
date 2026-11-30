using Xunit;

// HeadlessUnitTestSession installs Avalonia services that are not safe to share
// with concurrent AvaloniaObject construction in other fixtures.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
