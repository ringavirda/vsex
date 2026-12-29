using IronIndustryExpanded.Tests;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the riveted and cast mains' throughput per medium: air at the 10 in blast main's figure, steam at
/// the tier's own.</summary>
public class PipeMediumThroughputTests {
  private const int Length = 40;
  private const float Request = 5000f;

  private static float Accepted(string material, string medium) {
    var (w, net) = PipeTestWorld.LiveRun(Length, material, capEnds: true);
    using (w)
      return net.ProduceGasMeasured(
        Request,
        120f,
        medium,
        w.Accessor,
        maxOutputPressure: 50f
      );
  }

  /// <summary>Fails with the air registration dropped or set to the steam figure: the riveted main carries 944 L/s of air.</summary>
  [Fact]
  public void The_riveted_main_carries_944_litres_a_second_of_air() {
    Assert.Equal(944f, Accepted("iron", "Air"), 3);
    Assert.Equal(944f, IiexValues.RivetedPipeAirThroughput, 3);
    Assert.True(
      IiexValues.RivetedPipeAirThroughput
        >= IiexValues.TwinTubBlowerOutputPerSecond
    );
  }

  /// <summary>Fails with steam registered at the air value: the same riveted main carrying steam passes its own 50 L/s.</summary>
  [Fact]
  public void The_riveted_main_carrying_steam_reads_its_own_throughput() {
    Assert.Equal(50f, Accepted("iron", "Steam"), 3);
  }

  /// <summary>Fails with the air registration dropped from the cast tier.</summary>
  [Fact]
  public void The_cast_main_carries_944_litres_a_second_of_air() {
    Assert.Equal(944f, Accepted("steel", "Air"), 3);
  }

  /// <summary>Fails with the cast tier's steam registered at the air value: it passes 120 L/s.</summary>
  [Fact]
  public void The_cast_main_carrying_steam_reads_its_own_throughput() {
    Assert.Equal(
      PipeTestWorld.CastTierThroughput,
      Accepted("steel", "Steam"),
      3
    );
  }
}
