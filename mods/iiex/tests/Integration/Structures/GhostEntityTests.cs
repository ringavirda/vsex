using System;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Molten.Ladles;
using IronIndustryExpanded.Networks.Molten.Puddles;
using IronIndustryExpanded.Structures.Casting.CastMold;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using IronIndustryExpanded.Structures.Machines.DrillingPress;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Shear;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A client entity standing over air, made by a late update after the client broke its block, draws and
/// registers nothing.</summary>
[Collection(IiexWorldCollection.Name)]
public class GhostEntityTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private const string Drill = "drill";
  private const string Lathe = "lathe";
  private const string Shear = "shear";
  private const string Helve = "helve";
  private const string Mold = "mold";
  private const string Puddle = "puddle";
  private const string Ladle = "ladle";
  private const string Mill = "mill";
  private const string Support = "support";

  private readonly TestWorld _world = shared.World;

  private (BlockEntity Entity, BlockPos Pos) Make(string kind) {
    switch (kind) {
      case Drill: {
        var s = new DrillPressStationTests(shared).Stood();
        return (s.Press, s.Pos);
      }
      case Lathe: {
        var s = new LatheStationTests(shared).Stood();
        return (s.Lathe, s.Pos);
      }
    }
    BlockPos pos = shared.Cell();
    var (entity, block) = kind switch {
      Shear => (
        (BlockEntity)new BlockEntityShear(),
        Of("iiex:forming-shear-n")
      ),
      Mill => (new BlockEntityRollingMill(), Of("iiex:forming-rollingmill-n")),
      Support => (
        new BlockEntityLadleSupport(),
        Of("iiex:molten-ladlesupport-n")
      ),
      Helve => (new BlockEntityBellyHelve(), Of("iiex:forming-bellyhelve-n")),
      Mold => (
        new BlockEntityCastMold(),
        TestBlocks.Configure(new Block(), "iiex:casting-mold-ingot", 7001)
      ),
      Puddle => (
        new BlockEntityMoltenPuddle(),
        TestBlocks.Configure(new Block(), "iiex:molten-puddle", 7002)
      ),
      Ladle => (
        new BlockEntityShankLadle(),
        Of("iiex:molten-shankladle-riveted-dried-n")
      ),
      _ => throw new ArgumentException(kind),
    };
    if (
      entity
      is BlockEntityShear
        or BlockEntityBellyHelve
        or BlockEntityRollingMill
    )
      entity.CreateBehaviors(block, _world.World);
    _world.Place(pos, block, entity);
    _world.Initialize(entity);
    return (entity, pos);
  }

  private Block Of(string code) =>
    _world.World.GetBlock(new AssetLocation(code));

  private (int Registered, AnimatorBase? Animator) Stand(
    string kind,
    bool overAir
  ) {
    var (entity, _) = Make(kind);
    if (overAir)
      _world.Place(entity.Pos, _world.Air);
    int before = _world.ClientRendererCount;
    ClientTwin twin = ClientTwin.Stand(_world, entity)[0];
    twin.Frames(0.05f, 3);
    // The animation utility the animatable behaviour makes registers itself whatever the cell holds; it draws
    // nothing until an animator is built.
    int util = twin.Twin.GetBehavior<BEBehaviorAnimatable>() is null ? 0 : 1;
    return (_world.ClientRendererCount - before - util, twin.Animator);
  }

  // Fails when an entity over air registers its renderer all the same (mutant: the IsOverAir test removed from the
  // entity's registration).
  [Theory]
  [InlineData(Drill)]
  [InlineData(Lathe)]
  [InlineData(Shear)]
  [InlineData(Helve)]
  [InlineData(Mold)]
  [InlineData(Puddle)]
  [InlineData(Ladle)]
  [InlineData(Mill)]
  [InlineData(Support)]
  public void An_entity_over_air_registers_no_renderer(string kind) =>
    Assert.Equal(0, Stand(kind, overAir: true).Registered);

  // Fails when the check above passes only because the entity registers nothing anywhere (mutant: the registration
  // removed).
  [Theory]
  [InlineData(Drill)]
  [InlineData(Lathe)]
  [InlineData(Shear)]
  [InlineData(Helve)]
  [InlineData(Mold)]
  [InlineData(Puddle)]
  [InlineData(Ladle)]
  [InlineData(Mill)]
  [InlineData(Support)]
  public void An_entity_over_its_own_block_registers_a_renderer(string kind) =>
    Assert.True(Stand(kind, overAir: false).Registered > 0);

  // Fails when an animated entity over air builds its animator (mutant: the IsOverAir test removed from
  // ConstructedAnimator).
  [Theory]
  [InlineData(Drill)]
  [InlineData(Lathe)]
  [InlineData(Shear)]
  [InlineData(Helve)]
  public void An_entity_over_air_builds_no_animator(string kind) =>
    Assert.Null(Stand(kind, overAir: true).Animator);

  private static void Complete(BlockEntity entity, TestWorld world) {
    var rcc = entity.GetBehavior<ExRightClickConstructable>()!;
    int last =
      ((ExRightClickConstruction)ReflectionHelpers.GetField(rcc, "rcc")!)
        .Stages
        .Length - 1;
    var tree = new TreeAttribute();
    entity.ToTreeAttributes(tree);
    tree.SetInt("currentStage", last);
    tree.RemoveAttribute("currentStageName");
    entity.FromTreeAttributes(tree, world.World);
  }

  // Fails when a drill whose block is not the drill makes a belt (mutant: the BlockDrillingPress test removed from
  // SyncStrap).
  [Fact]
  public void A_drill_over_another_block_makes_no_belt() {
    var (entity, _) = Make(Drill);
    ClientTwin twin = ClientTwin.Stand(_world, entity)[0];
    Complete(twin.Twin, _world);
    int before = _world.ClientRendererCount;
    twin.Twin.Block = _world.Air;

    ReflectionHelpers.Invoke(twin.Twin, "SyncStrap");

    Assert.Equal(before, _world.ClientRendererCount);
  }

  // Fails when the check above passes because SyncStrap never makes a belt (mutant: the belt not registered).
  [Fact]
  public void A_drill_over_its_own_block_makes_its_belt() {
    var (entity, _) = Make(Drill);
    ClientTwin twin = ClientTwin.Stand(_world, entity)[0];
    Complete(twin.Twin, _world);
    int before = _world.ClientRendererCount;

    ReflectionHelpers.Invoke(twin.Twin, "SyncStrap");

    Assert.Equal(before + 1, _world.ClientRendererCount);
  }
}
