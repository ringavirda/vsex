using System.Linq;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using Xunit.Abstractions;

namespace BaggeBlower.Tests;

/// <summary>The blower under the drive law, a main shaft stood against its port.</summary>
[GuardOf(typeof(DriveLaw), nameof(DriveLaw.Run))]
public class DriveLawGuards(ITestOutputHelper output) : LoadedTest {
  // Fails when a hand draws its port's lip on the same half as the shaft against it, or a key beside the shaft's
  // (mutant: Undrawn without PortKey).
  [Fact]
  public void The_blowers_port_lip_laps_the_shaft_against_it() {
    BlockLaws.Law law = DriveLaw.Run(
      World,
      "bbm",
      shafts: axis => new AssetLocation(
        "iiex:mpenergy-shaft-main-" + (axis == EnumAxis.X ? "we" : "ns")
      ),
      // The brick changes a texture alone, and every variant holds its own copy of the shape in memory.
      walks: block => block.Variant["brick"] == "fire"
    );
    output.WriteLine(law.ToString());
    output.WriteLine(string.Join("\n", law.Compared.Concat(law.Findings)));
    Assert.Equal(
      [
        .. new[] { "n east", "e south", "s west", "w north" }.Select(at =>
          $"bbm:blower-fire-{at}"
        ),
        .. new[] { "n west", "e north", "s east", "w south" }.Select(at =>
          $"bbm:blowermirror-fire-{at}"
        ),
      ],
      law.Compared
    );
    Assert.Empty(law.Findings);
  }
}
