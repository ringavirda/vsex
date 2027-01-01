using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>
/// Seeded canal sequences on the published smex. Each seed runs twice and must give the same trace both
/// times; the trace is saved with the seed in its name.
/// </summary>
public class CanalSequenceTraceTests {
  [Theory]
  [InlineData(1)]
  [InlineData(2)]
  [InlineData(3)]
  public void A_seeded_canal_sequence_records_the_same_trace_twice(int seed) {
    string name = $"sequence-canal-seed{seed}";
    Trace first = new CanalSequence(seed).Run(name);
    Trace second = new CanalSequence(seed).Run(name);

    Assert.Equal(first.Text, second.Text);
    first.Save();
  }
}
