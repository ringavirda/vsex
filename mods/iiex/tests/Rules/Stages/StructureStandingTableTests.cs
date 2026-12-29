using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Casting.Beds;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Blower;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Whether each machine built in stages says it is built, and that its milestone part is fitted, at every
/// stage and before its entity is initialised.</summary>
[Collection(ItemViewsCollection.Name)]
public class StructureStandingTableTests(
  WorkbenchTextGoldenTests.BenchWorld shared
) : IClassFixture<WorkbenchTextGoldenTests.BenchWorld> {
  private const int Last = -1;

  private readonly TestWorld _world = shared.World;

  private sealed record Row(
    string Name,
    System.Func<Block, bool> Block,
    int BuiltFrom = Last,
    string? Milestone = null,
    int MilestoneFrom = Last
  );

  private static System.Func<Block, bool> Of(string entityClass) =>
    b => b.EntityClass == "iiex." + entityClass;

  private static System.Func<Block, bool> Bench(string code) =>
    b =>
      b.EntityClass == "iiex.BlockEntityFastenerBench"
      && b.Code.Path.Contains(code, StringComparison.Ordinal);

  private static readonly Row[] Rows =
  [
    new(
      "flywheel",
      b => b.GetType().Name == "BlockFlywheel",
      Milestone: "AxleFitted",
      MilestoneFrom: 1
    ),
    new(
      "large flywheel",
      b => b.GetType().Name == "BlockFlywheelLarge",
      Milestone: "AxleFitted",
      MilestoneFrom: 1
    ),
    new(
      "breast wheel",
      Of("BlockEntityBreastWheel"),
      Milestone: "PinionFitted",
      MilestoneFrom: 11
    ),
    new("takeoff", Of("BlockEntityTakeoff"), Milestone: "MainFitted"),
    new(
      "belly helve",
      Of("BlockEntityBellyHelve"),
      Milestone: "RingFitted",
      MilestoneFrom: 2
    ),
    new("lathe", Of("BlockEntityLathe")),
    new("shaper", Of("BlockEntityShaper")),
    new("drill press", Of("BlockEntityDrillingPress")),
    new("workbench", Of("BlockEntityWorkbench"), BuiltFrom: 1),
    new(
      "design table",
      Of("BlockEntityDesignTable"),
      BuiltFrom: 1,
      Milestone: "IsConstructed",
      MilestoneFrom: 1
    ),
    new(
      "ledger",
      Of("BlockEntityLedger"),
      BuiltFrom: 1,
      Milestone: "IsConstructed",
      MilestoneFrom: 1
    ),
    new("ladle", Of("BlockEntityLadle")),
    new(
      "ladle support",
      Of("BlockEntityLadleSupport"),
      Milestone: "LaunderBuilt",
      MilestoneFrom: 1
    ),
    new("long flask", Of("BlockEntitySandCastingLongFlask")),
    new("floor flask", Of("BlockEntitySandCastingFloorFlask")),
    new("casting bed", Of("BlockEntitySandCastingBed")),
    new("bedding floor", Of("BlockEntityBeddingFloor")),
    new("cold blast hearth", b => b is BlockColdBlastHearth),
    new("cold blast top", b => b is BlockColdBlastTop),
    new("cupola hearth", b => b is BlockCupolaHearth),
    new("cupola top", b => b is BlockCupolaTop),
    new("puddling hearth", b => b is BlockPuddlingHearth),
    new("puddling firebox", b => b is BlockPuddlingFirebox),
    new("puddling roof", b => b is BlockPuddlingRoof),
    new("puddling chimney top", b => b is BlockPuddlingTop),
    new("puddling damper pull", b => b is BlockPuddlingPull),
    new("hollow fire", b => b is BlockHollowFire),
    new(
      "shear",
      Of("BlockEntityShear"),
      Milestone: "ShaftFitted",
      MilestoneFrom: 1
    ),
    new("rolling mill", Of("BlockEntityRollingMill")),
    new(
      "nail cutter",
      Bench("nail"),
      Milestone: "DriveFitted",
      MilestoneFrom: 1
    ),
    new(
      "bolt cutter",
      Bench("bolt"),
      Milestone: "DriveFitted",
      MilestoneFrom: 1
    ),
    new("riveter", Bench("rivet"), Milestone: "DriveFitted", MilestoneFrom: 1),
    new("two-tub blower", b => b is BlockTwinTubMPBlower),
  ];

  private const BindingFlags Any =
    BindingFlags.Instance
    | BindingFlags.Static
    | BindingFlags.Public
    | BindingFlags.NonPublic;

  // What the machine itself says; the roof says nothing, so its behaviour is read.
  private bool Says(Block block, BlockEntity entity, BlockPos at) {
    Type type = entity.GetType();
    if (block is BlockSandCastingFloorFlask)
      return typeof(BlockSandStation)
          .GetMethod("Built", Any)!
          .Invoke(null, [_world.World, at]) != null;
    PropertyInfo? property =
      type.GetProperty("IsConstructed", Any)
      ?? type.GetProperty("CopeStagePaid", Any)
      ?? (
        type.Name == "BlockEntityLadleSupport"
          ? type.GetProperty("IsBuilt", Any)
          : null
      );
    if (property != null)
      return (bool)property.GetValue(entity)!;
    if (type.Name == "BlockEntitySandCastingBed")
      return ReflectionHelpers.GetField(entity, "_animator")
        is ConstructedAnimator { IsConstructed: true };
    Assert.Equal("BlockEntityPuddlingRoof", type.Name);
    return entity.GetBehavior<ExRightClickConstructable>()!.IsComplete;
  }

  [Fact]
  public void Every_machine_built_in_stages_says_when_it_is_built() {
    var wrong = new List<string>();
    var sites = new BlockLaws.Sites();
    foreach (Row row in Rows) {
      Block block = _world
        .World.Blocks.Where(b =>
          b?.Code?.Domain == "iiex" && b.EntityClass != null && row.Block(b)
        )
        .OrderBy(b => b.BlockId)
        .First();
      BlockPos at = sites.Next();
      BlockEntity entity = _world.Api.ClassRegistry.CreateBlockEntity(
        block.EntityClass
      );
      entity.CreateBehaviors(block, _world.World);
      entity.Pos = at;
      _world.Place(at, block, entity);
      if (Says(block, entity, at))
        wrong.Add($"{row.Name}: built before Initialize");
      PropertyInfo? milestone =
        row.Milestone == null
          ? null
          : entity.GetType().GetProperty(row.Milestone, Any)!;
      if (milestone != null && (bool)milestone.GetValue(entity)!)
        wrong.Add($"{row.Name}: {row.Milestone} before Initialize");

      // A loaded chunk: neighbours ask the entity with its saved stage read, before Initialize.
      if (milestone != null && row.MilestoneFrom != Last) {
        var loaded = entity
          .GetBehavior<ExRightClickConstructable>()!
          .Construction;
        loaded.CurrentCompletedStage = row.MilestoneFrom;
        if (!(bool)milestone.GetValue(entity)!)
          wrong.Add($"{row.Name}: {row.Milestone} loaded, before Initialize");
        loaded.CurrentCompletedStage = 0;
      }

      _world.Initialize(entity);
      var construction = entity
        .GetBehavior<ExRightClickConstructable>()!
        .Construction;
      int last = construction.Stages.Length - 1;
      int from = row.BuiltFrom == Last ? last : row.BuiltFrom;
      Assert.True(last >= 0, $"{row.Name} has stages");
      int fitted = row.MilestoneFrom == Last ? last : row.MilestoneFrom;
      for (int stage = 0; stage <= last; stage++) {
        construction.CurrentCompletedStage = stage;
        if (Says(block, entity, at) != stage >= from)
          wrong.Add($"{row.Name}: at stage {stage} of {last} {stage < from}");
        if (
          milestone != null
          && (bool)milestone.GetValue(entity)! != stage >= fitted
        )
          wrong.Add($"{row.Name}: {row.Milestone} at stage {stage} of {last}");
        var standing = StructureStanding.Of(entity);
        Assert.Equal(stage == last, standing.IsBuilt);
        Assert.Equal(stage, standing.StageIndex);
      }
    }
    Assert.Empty(wrong);
  }

  // Fails when a furnace top counts itself built without the behaviour its block declares (mutant:
  // BlockEntityTunnelDoor.IsConstructed => Construction?.IsComplete ?? true).
  [Theory]
  [InlineData("iiex:furnace-coldblasttop-n")]
  [InlineData("iiex:furnace-cupolatop-n")]
  public void A_furnace_top_without_its_declared_construction_is_not_built(
    string code
  ) {
    Block block = _world.World.GetBlock(new AssetLocation(code));
    var door = new BlockEntityTunnelDoor { Block = block };
    BlockPos at = new BlockLaws.Sites().Next();
    door.Pos = at;
    _world.Place(at, block, door);
    Assert.False(door.IsConstructed);
  }
}
