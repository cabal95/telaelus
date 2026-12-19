using Xunit.Sdk;
using Xunit.v3;

// Tests, and the rows of a theory, run in parallel with each other, not only one class at a time.
[assembly: Parallelization(Mode = ParallelMode.All)]
