using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.Compat;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A cupola hearth saved while it was built with a slag hole.</summary>
[Collection("RccSettings")]
public class CupolaSlagHoleSaveTests {
  internal static (TestWorld World, BlockPos Pos) Stand() {
    BreakReturnsTests.Register();
    ExBlockDef def = BlockCupolaHearth.Definitions("iiex").Single();
    var (world, _, pos) = BreakReturnsTests.StandBlock(
      def,
      "iiex:furnace-cupolahearth-n",
      0
    );
    world.World.Side.Returns(EnumAppSide.Server);
    return (world, pos);
  }

  // A chunk load: the behaviours and the tree are there before Initialize.
  internal static BlockEntityCupolaFurnace Load(
    TestWorld world,
    BlockPos pos,
    ITreeAttribute tree
  ) {
    Block block = world.GetBlockEntity(pos)!.Block;
    BlockEntity fresh = world.Api.ClassRegistry.CreateBlockEntity(
      block.EntityClass
    );
    fresh.Pos = pos.Copy();
    fresh.Block = block;
    fresh.CreateBehaviors(block, world.World);
    fresh.FromTreeAttributes(tree, world.World);
    world.Place(pos, block, fresh);
    fresh.Initialize(world.Api);
    return (BlockEntityCupolaFurnace)fresh;
  }

  private static TreeAttribute OldSave(
    TestWorld world,
    BlockPos pos,
    int stage,
    string? name,
    bool slagPlugged
  ) {
    var tree = new TreeAttribute();
    world.GetBlockEntity(pos)!.ToTreeAttributes(tree);
    tree.SetInt("currentStage", stage);
    tree.RemoveAttribute("currentStageName");
    if (name is not null)
      tree.SetString("currentStageName", name);
    var wildcards = new TreeAttribute();
    wildcards.SetString("brick1", "tier1");
    if (stage >= 5)
      wildcards.SetString("brick5", "tier1");
    tree["wildcards"] = wildcards;
    tree.SetBool("slagPlugged", slagPlugged);
    tree.SetBool("slagStreamPouring", !slagPlugged);
    tree.SetString("slagStreamMetal", "iiex:hearthmetal-slag");
    tree.SetFloat("slagStreamTemperature", 1500f);
    return tree;
  }

  private static int Stage(BlockEntity be) =>
    be.GetBehavior<ExRightClickConstructable>()!.CurrentCompletedStage;

  // Older table: plates 0 .. iron-tap-plate 4, slag-hole 5 and its plate 6, third-course 7 .. hoops 12, the hoops now a mask on a hearth at sand. Fails with the
  // name branch of Rewrite dropped (the slag rows) or its brick5 branch dropped (the nameless rows from 5 up).
  [Theory]
  [InlineData(4, "iron-tap-plate", 4)]
  [InlineData(5, "slag-hole", 4)]
  [InlineData(6, "slag-hole-plate", 4)]
  [InlineData(7, "third-course", 5)]
  [InlineData(12, "hoops", 9)]
  [InlineData(4, null, 4)]
  [InlineData(5, null, 4)]
  [InlineData(6, null, 4)]
  [InlineData(7, null, 5)]
  [InlineData(12, null, 9)]
  public void An_old_stage_loads_as_the_stage_it_had_built(
    int stage,
    string? name,
    int expected
  ) {
    var (world, pos) = Stand();

    BlockEntityCupolaFurnace hearth = Load(
      world,
      pos,
      OldSave(world, pos, stage, name, slagPlugged: true)
    );

    Assert.Equal(expected, Stage(hearth));
    var saved = new TreeAttribute();
    hearth.ToTreeAttributes(saved);
    Assert.Equal(
      "tier1",
      saved.GetTreeAttribute("wildcards").GetString("brick1")
    );
    Assert.Equal(stage == 12 ? 7 : 0, saved.GetInt("hoops", -1));
    Assert.False(saved.HasAttribute("slagPlugged"));
    Assert.Equal(expected, Stage(Load(world, pos, saved)));
  }

  // Fails when loading an old tree costs the pool its slag or the tap its plug.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void Slag_standing_in_an_old_cupola_stays_in_the_hearth(
    bool slagPlugged
  ) {
    var (world, pos) = Stand();
    var standing = (BlockEntityCupolaFurnace)world.GetBlockEntity(pos)!;
    standing.Pool.AddLiquid(PoolMaterial.Iron, 500, 1400f);
    standing.Pool.AddLiquid(PoolMaterial.Slag, 200, 1400f);

    BlockEntityCupolaFurnace hearth = Load(
      world,
      pos,
      OldSave(world, pos, 12, "hoops", slagPlugged)
    );

    Assert.Equal(500, hearth.PooledMetalUnits);
    Assert.Equal(200, hearth.PooledSlagUnits);
    Assert.True(hearth.IronHole.IsPlugged);
    Assert.Equal(9, Stage(hearth));
    Assert.Equal(7, hearth.Hoops);
  }

  // Fails when a slag key of the hole is left undeclared (mutant: one dropped from Keys).
  [Fact]
  public void The_slag_holes_keys_are_declared_gone() =>
    Assert.Equal(
      [
        "slagPlugged",
        "slagStreamMetal",
        "slagStreamPouring",
        "slagStreamTemperature",
      ],
      new CupolaSlagHole()
        .Moves.Where(m => m.NewKey is null)
        .Select(m => m.OldKey)
        .Order()
    );
}
