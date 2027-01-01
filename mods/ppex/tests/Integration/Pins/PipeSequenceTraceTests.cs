using Xunit;

namespace PipesAndPowerExpanded.Tests;

/// <summary>
/// Seeded pipe sequences on the published ppex. Each seed runs twice and must give the same trace both
/// times; the trace is saved with the seed in its name.
/// </summary>
public class PipeSequenceTraceTests {
  [Theory]
  [InlineData(1)]
  [InlineData(2)]
  [InlineData(3)]
  public void A_seeded_pipe_sequence_records_the_same_trace_twice(int seed) {
    string name = $"sequence-pipe-seed{seed}";
    Trace first = new PipeSequence(seed).Run(name);
    Trace second = new PipeSequence(seed).Run(name);

    Assert.Equal(first.Text, second.Text);
    first.Save();
  }
}
