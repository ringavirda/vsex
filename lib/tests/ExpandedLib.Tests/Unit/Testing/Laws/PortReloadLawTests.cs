using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The port reload law against a megablock hosting a network member, and against ones whose member goes
/// wrong on one kind of load only.</summary>
public class PortReloadLawTests {
  private static readonly System.Reflection.Assembly[] Exlib =
  [
    typeof(BlockStructureFiller).Assembly,
  ];

  private const string Member = "exlib.BEBehaviorNetworkMember";
  private const string Heedless = "test.BEBehaviorHeedlessMember";
  private const string Forgetful = "test.BEBehaviorForgetfulMember";
  private const string Hasty = "test.BEBehaviorHastyMember";

  private static BlockLaws.Law Run(string member) {
    var seen = new HashSet<BlockPos>();
    return PortReloadLaw.Run(
      BlockLaws.Stand(
        [
          ExBlockDef
            .Create("test", "press")
            .Class("test-press")
            .SideVariant()
            .FillerOffsets([
              new FillerCellSpec(
                1,
                0,
                0,
                Behaviors:
                [
                  new FillerBehaviorSpec(
                    member,
                    "east",
                    new { networkType = "ring" }
                  ),
                ]
              ),
            ]),
        ],
        Exlib,
        world => {
          world.RegisterClass("test-press", typeof(BlockFilledMegastructure));
          world.RegisterNetwork("ring", sys => new RingNetwork(sys));
          world.RegisterBlockEntityBehaviorFactory(
            Member,
            be => new BEBehaviorNetworkMember(be)
          );
          world.RegisterBlockEntityBehaviorFactory(
            Heedless,
            be => new HeedlessMember(be)
          );
          world.RegisterBlockEntityBehaviorFactory(
            Forgetful,
            be => new ForgetfulMember(be, seen)
          );
          world.RegisterBlockEntityBehaviorFactory(
            Hasty,
            be => new HastyMember(be)
          );
        }
      ),
      "test"
    );
  }

  // Fails when the law stops standing a member against a hosted port, or reports a port that rejoins.
  [Fact]
  [PlantedDefect(typeof(PortReloadLaw), nameof(PortReloadLaw.Run))]
  public void A_port_that_rejoins_its_run_is_clean() {
    BlockLaws.Law law = Run(Member);

    Assert.Equal(1, law.Blocks);
    Assert.Equal(4, law.Cases);
    Assert.Empty(law.Findings);
  }

  // Fails when the law stops rebuilding the run between the two initializations.
  [Fact]
  [PlantedDefect(typeof(PortReloadLaw), nameof(PortReloadLaw.Run))]
  public void A_port_left_off_its_run_by_a_load_is_named() {
    BlockLaws.Law law = Run(Heedless);

    Assert.Equal(4, law.Findings.Count);
    Assert.All(
      law.Findings,
      f =>
        Assert.EndsWith(
          "is off the ring network of the member against it after a load with the graph kept and the member first",
          f
        )
    );
  }

  // Fails when the law stops loading back with the graph emptied.
  [Fact]
  [PlantedDefect(typeof(PortReloadLaw), nameof(PortReloadLaw.Run))]
  public void A_port_that_joins_only_a_held_cell_is_named() {
    BlockLaws.Law law = Run(Forgetful);

    Assert.Equal(4, law.Findings.Count);
    Assert.All(
      law.Findings,
      f =>
        Assert.EndsWith(
          "after a load with the graph emptied and the member first",
          f
        )
    );
  }

  // Fails when the law stops initializing the port before the member against it.
  [Fact]
  [PlantedDefect(typeof(PortReloadLaw), nameof(PortReloadLaw.Run))]
  public void A_port_that_fails_initializing_first_is_named() {
    BlockLaws.Law law = Run(Hasty);

    Assert.Equal(4, law.Findings.Count);
    Assert.All(
      law.Findings,
      f =>
        Assert.EndsWith(
          "after a load with the graph kept and the port first",
          f
        )
    );
  }

  // Joins at its first initialization on a cell, and later only a cell the graph still holds.
  private sealed class ForgetfulMember(BlockEntity be, HashSet<BlockPos> seen)
    : BEBehaviorNetworkMember(be) {
    public override void Initialize(ICoreAPI api, JsonObject properties) {
      NetworkType = properties["networkType"].AsString();
      NetworkSystem = api.ModLoader.GetModSystem<BlockNetworkModSystem>();
      if (seen.Add(Pos.Copy()) || NetworkSystem.GetNetworkAt(Pos) != null)
        base.Initialize(api, properties);
    }
  }

  // Couples upward, so to nothing, when it initializes before the block entity it faces.
  private sealed class HastyMember(BlockEntity be) : BEBehaviorNetworkMember(be) {
    public override void Initialize(ICoreAPI api, JsonObject properties) {
      var faced = api.World.BlockAccessor.GetBlockEntity(
        Pos.AddCopy(Connectors[0])
      );
      if (faced is { Api: null })
        Connectors = [BlockFacing.UP];
      base.Initialize(api, properties);
    }
  }

  private sealed class HeedlessMember(BlockEntity be)
    : BEBehaviorNetworkMember(be) {
    public override void Initialize(ICoreAPI api, JsonObject properties) {
      NetworkType = properties["networkType"].AsString();
      NetworkSystem = api.ModLoader.GetModSystem<BlockNetworkModSystem>();
      if (NetworkSystem.GetNetworkAt(Pos) == null)
        base.Initialize(api, properties);
    }
  }

  private sealed class RingNetwork(BlockNetworkModSystem system)
    : BlockNetwork(system) {
    public override string NetworkType => "ring";

    public override void OnMerge(BlockNetwork other, IBlockAccessor world) { }

    public override void OnSplitFragment(
      BlockNetwork fragment,
      IBlockAccessor world
    ) { }

    public override void OnTick(
      IBlockAccessor world,
      float dt,
      BlockNetworkModSystem manager
    ) { }
  }
}
