using System;
using System.Collections.Generic;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Machines;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent.Mechanics;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The WorldEdit law against entities that save an offset, a coordinate, a value counted on each load, and
/// nothing, and ones that start a tick or join a network only when told to.</summary>
public class WorldEditLawTests {
  private static BlockLaws.Law Run(
    string? entity,
    Action<TestWorld, BlockPos>? then = null
  ) {
    ExBlockDef def = ExBlockDef.Create("test", "linked");
    if (entity != null)
      def.EntityClass(entity);
    TestWorld world = BlockLaws.Stand(
      [def],
      [typeof(BlockStructureFiller).Assembly],
      w => {
        w.RegisterClass("test-offset", typeof(SavesOffset));
        w.RegisterClass("test-absolute", typeof(SavesCoordinate));
        w.RegisterClass("test-counts", typeof(CountsLoads));
        w.RegisterClass("test-zero", typeof(LosesTheSignOfZero));
        w.RegisterClass("test-started", typeof(StartedByHand));
      }
    );
    world.RegisterNetwork("mpshaft", n => new MpShaftNetwork(n));
    Block block = world.World.GetBlock(new AssetLocation("test:linked"));
    return WorldEditLaw.Run(
      world,
      [
        new WorldEditLaw.Case(
          "linked",
          (w, at) => w.Accessor.SetBlock(block.BlockId, at),
          then ?? ((_, _) => { })
        ),
      ]
    );
  }

  // Fails when the copy's production ticks are not counted against the original's.
  [Fact]
  [PlantedDefect(typeof(WorldEditLaw), nameof(WorldEditLaw.Run))]
  public void A_tick_the_copy_does_not_run_is_named() =>
    Assert.Equal(
      ["test-started production stopped in a copy: linked"],
      Run(
        "test-started",
        (w, at) => ((StartedByHand)w.GetBlockEntity(at)!).TurnOn()
      ).Findings
    );

  // Fails when the copy's network is not looked up.
  [Fact]
  [PlantedDefect(typeof(WorldEditLaw), nameof(WorldEditLaw.Run))]
  public void A_network_the_copy_does_not_join_is_named() =>
    Assert.Equal(
      ["test-zero network smaller in a copy: linked"],
      Run(
        "test-zero",
        (w, at) =>
          w
            .Mods.GetModSystem<BlockNetworkModSystem>()
            .AddNode(w.Accessor, at, "mpshaft")
      ).Findings
    );

  private sealed class StartedByHand : BlockEntityProductionMachine {
    private bool _on;

    protected override bool AutoStartProduction => _on;

    protected override bool CanRunProduction => _on;

    protected override void OnProductionTick(float dt) { }

    public void TurnOn() {
      _on = true;
      StartProductionTick();
    }

    public override void ToTreeAttributes(ITreeAttribute tree) {
      base.ToTreeAttributes(tree);
      tree.SetBool("on", _on);
    }

    public override void FromTreeAttributes(
      ITreeAttribute tree,
      IWorldAccessor worldAccessForResolve
    ) {
      base.FromTreeAttributes(tree, worldAccessForResolve);
      _on = tree.GetBool("on");
    }
  }

  // Fails when the twin is not compared, or stands on one of the original's coordinates.
  [Fact]
  [PlantedDefect(typeof(WorldEditLaw), nameof(WorldEditLaw.Run))]
  public void A_saved_coordinate_is_named() {
    BlockLaws.Law law = Run("test-absolute");

    Assert.Equal(
      ["test-absolute link/y depends on its place: 65 became 97 (linked)"],
      law.Findings
    );
    Assert.Equal(
      "test-absolute link/y depends on its place",
      WorldEditLaw.Key(law.Findings[0])
    );
  }

  // Fails when the copy is placed on the original's own cell, or its tree is not read.
  [Fact]
  [PlantedDefect(typeof(WorldEditLaw), nameof(WorldEditLaw.Run))]
  public void A_value_worked_out_again_on_load_is_named() =>
    Assert.Equal(
      ["test-counts loads changed in a copy: 0 became 1 (linked)"],
      Run("test-counts").Findings
    );

  // Fails when posx, posy or posz is compared.
  [Fact]
  public void An_offset_passes() {
    BlockLaws.Law law = Run("test-offset");

    Assert.Equal(1, law.Cases);
    Assert.Empty(law.Findings);
  }

  // Fails when floats or doubles are compared by their bytes.
  [Fact]
  public void Minus_zero_equals_zero() {
    BlockLaws.Law law = Run("test-zero");

    Assert.Equal(1, law.Cases);
    Assert.Empty(law.Findings);
  }

  // Fails when the cases are built before the world has vanilla's mechanical power.
  [Fact]
  public void Every_case_stands_in_a_world_with_mechanical_power() {
    using var world = new TestWorld();
    var held = new List<bool>();

    WorldEditLaw.Run(
      world,
      [
        new WorldEditLaw.Case(
          "linked",
          (w, _) =>
            held.Add(w.Mods.GetModSystem<MechanicalPowerMod>()?.Api != null)
        ),
      ]
    );

    Assert.Equal([true, true], held);
  }

  // Fails when a case with no block entity passes unjudged.
  [Fact]
  [PlantedDefect(typeof(WorldEditLaw), nameof(WorldEditLaw.Run))]
  public void A_case_that_stands_no_entity_is_named() =>
    Assert.Equal(
      ["linked stands no block entity: nothing is judged"],
      Run(null).Findings
    );

  // Fails when a structure whose placement logs is judged as if it stood.
  [Fact]
  [PlantedDefect(typeof(WorldEditLaw), nameof(WorldEditLaw.Run))]
  public void A_block_that_does_not_stand_is_named() {
    ExBlockDef def = ExBlockDef
      .Create("test", "linked")
      .EntityClass("test-logs");
    TestWorld world = BlockLaws.Stand(
      [def],
      [typeof(BlockStructureFiller).Assembly],
      w => w.RegisterClass("test-logs", typeof(LogsOnPlacing))
    );

    BlockLaws.Law law = WorldEditLaw.Run(
      world,
      WorldEditLaw.Alone(world, "test")
    );

    Assert.Equal(
      ["test:linked does not stand: its placement or reload threw or logged"],
      law.Findings
    );
  }

  private sealed class LogsOnPlacing : BlockEntity {
    public override void Initialize(ICoreAPI api) {
      base.Initialize(api);
      api.Logger.Error("placed badly");
    }
  }

  private sealed class SavesOffset : BlockEntity {
    public override void ToTreeAttributes(ITreeAttribute tree) {
      base.ToTreeAttributes(tree);
      SavedOffset.Write(tree, "link", Pos, Pos.UpCopy());
    }
  }

  private sealed class SavesCoordinate : BlockEntity {
    private int? _y;

    public override void ToTreeAttributes(ITreeAttribute tree) {
      base.ToTreeAttributes(tree);
      tree.GetOrAddTreeAttribute("link").SetInt("y", _y ?? Pos.Y + 1);
    }

    public override void FromTreeAttributes(
      ITreeAttribute tree,
      IWorldAccessor worldAccessForResolve
    ) {
      base.FromTreeAttributes(tree, worldAccessForResolve);
      _y = tree.GetTreeAttribute("link").GetInt("y");
    }
  }

  private sealed class CountsLoads : BlockEntity {
    private int _loads;

    public override void ToTreeAttributes(ITreeAttribute tree) {
      base.ToTreeAttributes(tree);
      tree.SetInt("loads", _loads);
    }

    public override void FromTreeAttributes(
      ITreeAttribute tree,
      IWorldAccessor worldAccessForResolve
    ) {
      base.FromTreeAttributes(tree, worldAccessForResolve);
      _loads = tree.GetInt("loads") + 1;
    }
  }

  private sealed class LosesTheSignOfZero : BlockEntity {
    private bool _loaded;

    public override void ToTreeAttributes(ITreeAttribute tree) {
      base.ToTreeAttributes(tree);
      tree.SetFloat("speed", _loaded ? 0f : -0f);
      tree.SetDouble("angle", _loaded ? 0d : -0d);
    }

    public override void FromTreeAttributes(
      ITreeAttribute tree,
      IWorldAccessor worldAccessForResolve
    ) {
      base.FromTreeAttributes(tree, worldAccessForResolve);
      _loaded = true;
    }
  }
}
