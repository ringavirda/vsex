using System.Text;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The riveted and cast tiers register the config's gauge burst figures as absolute atm, and the
/// pipe readout marks over-pressure at the absolute figure.</summary>
public class PipeTierBurstTests {
  private static string Info(string material, float pressure) {
    var w = new TestWorld();
    TestLang.Init();
    BlockPipe pipe = PipeTestWorld.MakePipe(material);
    var be = new BlockEntityPipe();
    w.Place(new BlockPos(5, 0, 5), pipe, be);
    w.Attach(be);
    var tree = new TreeAttribute();
    tree.SetFloat("vol", 90f);
    tree.SetFloat("max", 90f);
    tree.SetString("medium", "Steam");
    tree.SetFloat("pressure", pressure);
    be.FromTreeAttributes(tree, w.World);
    var sb = new StringBuilder();
    be.GetBlockInfo(w.Player().Player, sb);
    return sb.ToString();
  }

  // Fails when the registration drops the ambient atmosphere: riveted 2.5 and cast 4.5.
  [Fact]
  public void The_tiers_register_the_gauge_figures_over_ambient() {
    Assert.Equal(3.5f, PipeTestWorld.MakePipe("iron").BurstPressure, 3);
    Assert.Equal(5.5f, PipeTestWorld.MakePipe("steel").BurstPressure, 3);
  }

  // Fails when the registration drops the ambient atmosphere: the line then shows at 2.5.
  [Fact]
  public void A_riveted_run_shows_overpressure_from_its_absolute_burst() {
    Assert.DoesNotContain("pipe-info-overpressure", Info("iron", 3.49f));
    Assert.Contains("pipe-info-overpressure", Info("iron", 3.5f));
  }
}
