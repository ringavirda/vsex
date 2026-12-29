using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary><see cref="StructureRig.Raise"/> places the world's registered block in a layout cell.</summary>
public class RigRaiseTests {
  private static readonly BlockPos Anchor = new(10, 4, 10);

  private static Block Make(string code, int id) =>
    TestBlocks.Configure(new Block(), code, id);

  /// <summary>What a raise leaves in the one cell beside the anchor, with <paramref name="registered"/>
  /// the codes the world knows, in that order.</summary>
  private static Block Raised(string wanted, params string[] registered) {
    var def = ExBlockDef
      .Create("exlib", "testmega")
      .MultiblockLayout(s =>
        s.Origin(0, 0)
          .Legend('C', "exlib:testmega*")
          .Legend('#', wanted)
          .Layer(0, "C #")
      );
    var world = new TestWorld();
    for (int i = 0; i < registered.Length; i++)
      world.Register(Make(registered[i], 10 + i));
    var machine = new TestMegablock();
    Block core = Make("exlib:testmega-n", 1);
    world.Place(Anchor, core, machine);
    world.Attach(machine);
    machine.Block = core;

    StructureRig rig = StructureRig.Around(world, machine, def).Raise();
    return world.GetBlock(rig.Cell(1, 0, 0));
  }

  [Fact]
  public void A_registered_block_fills_its_cell() =>
    Assert.Equal(10, Raised("exlib:testbrick*", "exlib:testbrick-s").Id);

  [Fact]
  public void The_first_alternative_is_taken_before_a_later_one() =>
    Assert.Equal(
      "exlib:testbrick-n",
      Raised(
        "exlib:@(testbrick|testslab)-n",
        "exlib:testslab-n",
        "exlib:testbrick-n"
      )
        .Code.ToString()
    );

  [Fact]
  public void A_later_alternative_fills_the_cell_when_it_alone_is_registered() =>
    Assert.Equal(
      10,
      Raised("exlib:@(testbrick|testslab)-n", "exlib:testslab-n").Id
    );

  [Fact]
  public void The_lowest_matching_code_is_taken() =>
    Assert.Equal(
      "exlib:testbrick-a",
      Raised("exlib:testbrick*", "exlib:testbrick-b", "exlib:testbrick-a")
        .Code.ToString()
    );
}
