using Xunit.Sdk;
using Xunit.v3;

// Tests, and the rows of a theory, run in parallel with each other, not only one class at a time.
// At most 4 at once here, since each scenario is its own Godot process (the stress script runs 4).
[assembly: Parallelization(Mode = ParallelMode.All, MaxThreads = 4)]
