using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A sand casting cell is a member of the group of the molten run that feeds it.</summary>
public class CastingGroupTests {
  // Fails when the cell reads its launder with a plain lookup, so the cell is a group of its own beside the run.
  [Fact]
  public void A_cell_on_a_launder_shares_the_start_s_group() {
    var rig = CastingCellScenes.RammedFull();
    var start = rig.JoinMoltenRun();
    rig.Interact(rig.PatternStack("plate"));
    rig.World.Initialize(rig.Cell);

    rig.World.FireBlockEntityTicks();
    rig.World.Tick();

    var group = rig.World.FastForwardGroupOf(rig.Cell.Pos);
    Assert.Contains(start.Pos, group);
  }
}
