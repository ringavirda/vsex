using System;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Rendering;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.Items;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The puddling hearth's bed: fettling, charging, and melting the charge down into a
/// bath.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class PuddlingHearthTests {
  #region Harness

  private static PuddlingHearth Bed() => PuddlingBed.Bare();

  /// <summary>A bed fettled and charged to capacity: one complete heat.</summary>
  private static PuddlingHearth FullBed() {
    PuddlingHearth bed = Bed();
    Assert.True(bed.TryFettle(), "could not fettle");
    for (int row = 0; row < PuddlingHearthLayout.Rows; row++)
      for (int i = 0; i < PuddlingHearthLayout.PigsPerRow; i++)
        Assert.True(bed.TryChargePig(row), $"could not charge row {row}");
    return bed;
  }

  /// <summary>A built furnace on the server with its doors shut, its bed fettled unless <paramref name="fettled"/>
  /// is false, and a player holding <paramref name="path"/>.</summary>
  private static (
    BlockEntityPuddlingFurnace Furnace,
    IServerPlayer Player
  ) AtDoors(string? path, bool fettled = true) {
    var world = new TestWorld();
    world.World.Side.Returns(EnumAppSide.Server);
    world.World.ElapsedMilliseconds.Returns(60_000L);
    BlockEntityPuddlingFurnace furnace = PuddlingBed.Furnace(world);
    if (fettled)
      Assert.True(furnace.Hearth.TryFettle());
    return (
      furnace,
      Player(
        path is null
          ? null
          : new ItemStack(world.RegisterItem("iiex:" + path), 1)
      )
    );
  }

  private static IServerPlayer Player(ItemStack? held = null) {
    var slot = new DummySlot(held);
    var player = Substitute.For<IServerPlayer>();
    var entity = Substitute.For<EntityPlayer>();
    entity.RightHandItemSlot.Returns(slot);
    player.Entity.Returns(entity);
    player.InventoryManager.ActiveHotbarSlot.Returns(slot);
    player.WorldData.CurrentGameMode.Returns(EnumGameMode.Survival);
    return player;
  }

  private const string BedBox = "<bed>";

  /// <summary>Clicks the hearth's bed cell, or the cell <paramref name="up"/> over its anchor when given: 1 is the
  /// door's opening, 2 the cell its leaf lifts into. <paramref name="box"/> is the selection box hit; the default
  /// is the bed control on the bed cell and none over a door.</summary>
  private static bool Click(
    BlockEntityPuddlingFurnace furnace,
    IPlayer player,
    int? up = null,
    string? box = BedBox
  ) =>
    ((IFillerInteractionTarget)furnace.Block).OnFillerInteractStart(
      furnace.Api.World,
      player,
      new BlockSelection {
        Position = furnace.Pos.Copy(),
        SelectionBoxId =
          box != BedBox ? box
          : up is null ? BlockPuddlingHearth.BedControl
          : null,
      },
      up is { } y ? furnace.Pos.UpCopy(y) : furnace.BedCell
    );

  private static BlockSelection BedSelection(
    BlockEntityPuddlingFurnace furnace
  ) =>
    new() {
      Position = furnace.Pos.Copy(),
      SelectionBoxId = BlockPuddlingHearth.BedControl,
    };

  private static bool Step(
    BlockEntityPuddlingFurnace furnace,
    IPlayer player
  ) =>
    ((IFillerInteractionTarget)furnace.Block).OnFillerInteractStep(
      0.1f,
      furnace.Api.World,
      player,
      BedSelection(furnace),
      furnace.BedCell
    );

  private static void Stop(
    BlockEntityPuddlingFurnace furnace,
    IPlayer player
  ) =>
    ((IFillerInteractionTarget)furnace.Block).OnFillerInteractStop(
      0.1f,
      furnace.Api.World,
      player,
      BedSelection(furnace),
      furnace.BedCell
    );

  /// <summary>Clicks the bed's cell on the server with <paramref name="size"/> fettle in hand, the main door open.</summary>
  private static (PuddlingHearth Bed, int Left) ClickFettle(int size) {
    var (furnace, player) = AtDoors(FettleItemDefinitions.Code, fettled: false);
    furnace.ToggleMain();
    player.InventoryManager.ActiveHotbarSlot.Itemstack!.StackSize = size;
    Assert.True(Click(furnace, player));
    return (furnace.Hearth, player.InventoryManager.ActiveHotbarSlot.StackSize);
  }

  private static void Melted(PuddlingHearth bed) {
    for (int row = 0; row < PuddlingHearthLayout.Rows; row++)
      for (int i = 0; i < PuddlingHearthLayout.PigsPerRow; i++)
        Assert.True(bed.TryChargePig(row));
    Assert.True(bed.MeltDown(1f));
    PuddlingBoil.ToNature(bed);
    ReflectionHelpers.SetProperty(bed.Furnace, "_internalTemp", 1450f);
  }

  /// <summary>Charges, melts down and works the bath until only the cinder is left: every ball gathered and drawn.</summary>
  private static void WorkedOut(PuddlingHearth bed) {
    Assert.True(bed.TryFettle());
    Melted(bed);
    while (bed.BallsRemaining > 0) {
      Assert.True(bed.TryRabble());
      Assert.True(bed.TryDrawBall());
    }
  }

  #endregion

  #region The charge rules

  // Fails when the small door's leaf is not within the main door: it stays selectable with the main door open.
  [Fact]
  public void The_small_door_stands_only_while_the_main_door_is_shut() {
    var (furnace, _) = AtDoors(null);
    CellBoxes cell = LayoutCells.Of(
      BlockPuddlingHearth.Definitions("iiex").Single()
    )[(0, 1, 0)];
    bool SmallDoorSelectable() =>
      ControlBoxes
        .Compose(cell, id => ControlBoxes.StateOf(furnace, id))
        .Selection.Any(b => b.Z2 > 1.3f);

    Assert.True(SmallDoorSelectable());

    furnace.ToggleMain();

    Assert.False(SmallDoorSelectable());
  }

  [Fact]
  public void Pig_is_refused_until_the_bed_is_fettled() {
    PuddlingHearth bed = Bed();

    Assert.False(bed.TryChargePig(0));
    Assert.False(bed.TryChargeChunk(1));
    Assert.True(bed.NeedsFettle);
    Assert.Equal(0, bed.ChargeUnits);

    Assert.True(bed.TryFettle());
    Assert.True(bed.TryChargePig(0));
    Assert.Equal(1, bed.PigCount);
  }

  [Fact]
  public void One_click_fettles_the_whole_bed() {
    (PuddlingHearth bed, int left) = ClickFettle(
      FettleItemDefinitions.PerBed + 1
    );

    Assert.Equal(1, left);
    Assert.False(bed.NeedsFettle);
    for (int row = 0; row < PuddlingHearthLayout.Rows; row++)
      Assert.True(bed.TryChargePig(row), $"row {row} is not fettled");
  }

  [Fact]
  public void A_stack_short_of_the_beds_fettle_is_refused() {
    (PuddlingHearth bed, int left) = ClickFettle(
      FettleItemDefinitions.PerBed - 1
    );

    Assert.Equal(FettleItemDefinitions.PerBed - 1, left);
    Assert.True(bed.NeedsFettle);
  }

  [Fact]
  public void A_fettled_bed_refuses_a_second_fettling() {
    PuddlingHearth bed = Bed();
    Assert.True(bed.TryFettle());

    Assert.False(bed.TryFettle());

    Assert.True(bed.TryChargePig(0));
    Assert.False(bed.TryFettle());
  }

  [Fact]
  public void Each_row_takes_two_pigs() {
    PuddlingHearth bed = Bed();
    Assert.True(bed.TryFettle());

    for (int row = 0; row < PuddlingHearthLayout.Rows; row++) {
      Assert.True(bed.TryChargePig(row));
      Assert.True(bed.TryChargePig(row));
      Assert.False(bed.TryChargePig(row), $"row {row} took a third pig");
    }

    Assert.Equal(4, bed.PigCount);
  }

  [Fact]
  public void Fifth_pig_is_refused() {
    PuddlingHearth bed = FullBed();

    for (int row = 0; row < PuddlingHearthLayout.Rows; row++)
      Assert.False(bed.TryChargePig(row));
    Assert.Equal(4, bed.PigCount);
    Assert.True(bed.IsFullyCharged);
  }

  [Fact]
  public void Either_row_is_charged_first() {
    PuddlingHearth fireFirst = Bed();
    Assert.True(fireFirst.TryFettle());
    Assert.True(fireFirst.TryChargePig(0));
    Assert.True(fireFirst.TryChargePig(1));

    PuddlingHearth flueFirst = Bed();
    Assert.True(flueFirst.TryFettle());
    Assert.True(flueFirst.TryChargePig(1));
    Assert.True(flueFirst.TryChargePig(0));
  }

  [Fact]
  public void A_place_takes_three_chunks_or_one_pig() {
    PuddlingHearth bed = Bed();
    Assert.True(bed.TryFettle());

    for (int i = 0; i < PuddlingHearthLayout.ChunksPerPlace; i++)
      Assert.True(bed.TryChargeChunk(0));
    Assert.True(bed.TryChargePig(0));
    Assert.Equal(3 * ItemPig.ChunkUnits + ItemPig.PigUnits, bed.ChargeUnits);

    Assert.False(bed.TryChargeChunk(0));
    Assert.False(bed.TryChargePig(0));
    Assert.Equal(3 * ItemPig.ChunkUnits + ItemPig.PigUnits, bed.ChargeUnits);

    Assert.True(bed.TryChargeChunk(1));
    Assert.True(bed.TryChargePig(1));
    Assert.False(bed.TryChargePig(1), "a pig lay over a place of chunks");
    Assert.Equal(2, bed.PigCount);
  }

  [Fact]
  public void The_bed_holds_twelve_chunks() {
    PuddlingHearth bed = Bed();
    Assert.True(bed.TryFettle());

    int taken = 0;
    for (int row = 0; row < PuddlingHearthLayout.Rows; row++)
      while (bed.TryChargeChunk(row))
        taken++;

    Assert.Equal(12, taken);
    Assert.Equal(
      PuddlingHearthLayout.PigCapacity * ItemPig.PigUnits,
      bed.ChargeUnits
    );
    Assert.True(bed.IsFullyCharged);
    Assert.Equal(0, bed.PigCount);
  }

  [Fact]
  public void A_row_outside_the_bed_takes_nothing() {
    PuddlingHearth bed = Bed();
    Assert.True(bed.TryFettle());

    Assert.False(bed.TryChargePig(PuddlingHearthLayout.Rows));
    Assert.False(bed.TryChargeChunk(-1));
    Assert.Equal(0, bed.ChargeUnits);
  }

  [Fact]
  public void Clearing_the_bed_takes_the_pigs_and_the_fettling_together() {
    PuddlingHearth bed = FullBed();

    bed.ClearBed();

    Assert.Equal(0, bed.PigCount);
    Assert.Equal(0, bed.ChargeUnits);
    Assert.True(bed.NeedsFettle);
  }

  #endregion

  #region Serialization

  [Fact]
  public void A_charged_bed_survives_a_tree_round_trip() {
    PuddlingHearth bed = FullBed();
    var tree = new TreeAttribute();
    bed.Furnace.ToTreeAttributes(tree);

    PuddlingHearth loaded = Bed();
    loaded.Furnace.FromTreeAttributes(tree, loaded.Furnace.Api.World);

    Assert.Equal(bed.PigCount, loaded.PigCount);
    Assert.False(loaded.NeedsFettle);
  }

  // Fails when a saved cinder run is clamped to the bath's metal: a one-pig heat runs 100 u of cinder, so 90 u run reloads as 75.
  [Fact]
  public void A_short_heats_cinder_run_survives_a_tree_round_trip() {
    PuddlingHearth bed = Bed();
    Assert.True(bed.TryFettle());
    Assert.True(bed.TryChargePig(0));
    Assert.True(bed.MeltDown(1f));
    PuddlingBoil.ToNature(bed);
    var tree = new TreeAttribute();
    bed.Furnace.ToTreeAttributes(tree);
    tree.SetInt("cinderRun", 90);

    PuddlingHearth loaded = Bed();
    loaded.Furnace.FromTreeAttributes(tree, loaded.Furnace.Api.World);

    Assert.Equal(10, loaded.CinderUnits);
  }

  [Fact]
  public void Chunks_survive_a_tree_round_trip() {
    PuddlingHearth bed = Bed();
    Assert.True(bed.TryFettle());
    Assert.True(bed.TryChargeChunk(1));
    Assert.True(bed.TryChargeChunk(1));
    var tree = new TreeAttribute();
    bed.Furnace.ToTreeAttributes(tree);

    PuddlingHearth loaded = Bed();
    loaded.Furnace.FromTreeAttributes(tree, loaded.Furnace.Api.World);

    Assert.Equal(2 * ItemPig.ChunkUnits, loaded.ChargeUnits);
  }

  /// <summary>
  /// An edited or older save must not put the bed in a state the element set has no drawing for: the
  /// shape carries three chunks to a place and nothing beyond.
  /// </summary>
  [Fact]
  public void A_chunk_count_beyond_the_art_is_clamped_on_read() {
    var tree = new TreeAttribute();
    tree.SetInt("chunks0", 99);
    tree.SetBool("fettled", true);

    PuddlingHearth loaded = Bed();
    loaded.Furnace.FromTreeAttributes(tree, loaded.Furnace.Api.World);

    Assert.Equal(
      PuddlingHearthLayout.ChunksPerPlace * ItemPig.ChunkUnits,
      loaded.ChargeUnits
    );
  }

  #endregion

  #region Melting down

  [Fact]
  public void A_charge_melts_down_over_the_melt_cadence_and_leaves_a_bath() {
    PuddlingHearth bed = FullBed();

    Assert.False(bed.HasBath);
    Assert.Equal(0f, bed.MeltProgress);

    // Part-way down: the pigs are still standing.
    Assert.False(bed.MeltDown(0.5f));
    Assert.Equal(PuddlingHearthLayout.PigCapacity, bed.PigCount);
    Assert.False(bed.HasBath);

    Assert.True(bed.MeltDown(0.5f));

    Assert.True(bed.HasBath);
    Assert.Equal(0, bed.PigCount);
    Assert.Equal(
      PuddlingHearthLayout.PigCapacity * ItemPig.PigUnits,
      bed.BathUnits
    );
  }

  /// <summary>A lit, melting furnace takes about a quarter game hour to bring a full bed down, the melt hours at 1400 C.</summary>
  // Fails when the melt cadence accumulates the tick's real dt in place of TickGameHours.
  [Fact]
  public void A_full_bed_melts_down_in_about_a_quarter_hour() {
    using var pinned = FurnaceClock.PinMeltSpeed();

    bool Melts(double hours) {
      var (furnace, rig) = FireboxTickTests.LoadedPuddler();
      PuddlingHearth bed = FireboxTickTests.ChargedBed(rig, furnace);
      FurnaceClock.RunHours(furnace, FurnaceClock.Second);
      ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1400f);
      FurnaceClock.Jump(furnace, hours);
      return bed.HasBath;
    }

    Assert.True(Melts(0.275));
    Assert.False(Melts(0.225));
  }

  /// <summary>Three is the bed's capacity, not a gate on the process: a part-charged hearth melts
  /// what it has.</summary>
  [Fact]
  public void A_part_charged_bed_melts_what_it_has() {
    PuddlingHearth bed = Bed();
    Assert.True(bed.TryFettle());
    Assert.True(bed.TryChargePig(0));
    Assert.True(bed.TryChargePig(1));
    Assert.True(bed.TryChargeChunk(1));

    Assert.True(bed.MeltDown(1f));

    Assert.True(bed.HasBath);
    Assert.Equal(2 * ItemPig.PigUnits + ItemPig.ChunkUnits, bed.BathUnits);
  }

  [Fact]
  public void An_empty_bed_melts_nothing() {
    PuddlingHearth bed = Bed();

    Assert.False(bed.MeltDown(1f));

    Assert.False(bed.HasBath);
    Assert.Equal(0, bed.BathUnits);
  }

  /// <summary>A heat under way takes no more charge.</summary>
  [Fact]
  public void A_bed_that_has_started_melting_takes_no_more_fettle_or_pig() {
    PuddlingHearth bed = Bed();
    Assert.True(bed.TryFettle());
    Assert.True(bed.TryChargePig(0));

    bed.MeltDown(0.2f);

    Assert.False(bed.TryChargePig(1));
    Assert.False(bed.TryChargeChunk(1));
  }

  [Fact]
  public void A_bath_does_not_melt_again() {
    PuddlingHearth bed = FullBed();
    Assert.True(bed.MeltDown(1f));
    int units = bed.BathUnits;

    Assert.False(bed.MeltDown(1f));

    Assert.Equal(units, bed.BathUnits);
  }

  [Fact]
  public void Clearing_the_bed_takes_the_bath_with_it() {
    PuddlingHearth bed = FullBed();
    bed.MeltDown(1f);

    bed.ClearBed();

    Assert.False(bed.HasBath);
    Assert.Equal(0, bed.BathUnits);
    Assert.Equal(0f, bed.MeltProgress);
  }

  [Fact]
  public void A_bath_survives_a_tree_round_trip() {
    PuddlingHearth bed = FullBed();
    bed.MeltDown(1f);
    var tree = new TreeAttribute();
    bed.Furnace.ToTreeAttributes(tree);

    PuddlingHearth loaded = Bed();
    loaded.Furnace.FromTreeAttributes(tree, loaded.Furnace.Api.World);

    Assert.True(loaded.HasBath);
    Assert.Equal(bed.BathUnits, loaded.BathUnits);
  }

  [Fact]
  public void A_bath_beyond_the_beds_capacity_is_clamped_on_read() {
    var tree = new TreeAttribute();
    tree.SetFloat("meltProgress", 9f);
    tree.SetInt("meltedUnits", int.MaxValue);

    PuddlingHearth loaded = Bed();
    loaded.Furnace.FromTreeAttributes(tree, loaded.Furnace.Api.World);

    Assert.Equal(1f, loaded.MeltProgress);
    Assert.Equal(
      PuddlingHearthLayout.PigCapacity * ItemPig.PigUnits,
      loaded.BathUnits
    );
  }

  /// <summary>The fire going out sets the bath solid: nothing more can be gathered.</summary>
  [Fact]
  public void A_bath_that_freezes_can_no_longer_be_gathered_but_keeps_its_balls() {
    PuddlingHearth bed = FullBed();
    bed.MeltDown(1f);
    PuddlingBoil.ToNature(bed);
    Assert.True(bed.TryRabble());

    bed.FreezeBath();

    Assert.True(bed.IsFrozen);
    Assert.False(bed.TryRabble());
    Assert.Equal(1, bed.BallsOnBed);
    Assert.True(bed.TryDrawBall());
    // Only the break-out is left, even though metal is still in the bed.
    Assert.True(bed.IsWorkedOut);
  }

  [Fact]
  public void Freezing_survives_a_tree_round_trip_and_clears_with_the_bed() {
    PuddlingHearth bed = FullBed();
    bed.MeltDown(1f);
    bed.FreezeBath();

    var tree = new TreeAttribute();
    bed.Furnace.ToTreeAttributes(tree);
    PuddlingHearth loaded = Bed();
    loaded.Furnace.FromTreeAttributes(tree, loaded.Furnace.Api.World);
    Assert.True(loaded.IsFrozen);

    loaded.ClearBed();
    Assert.False(loaded.IsFrozen);
    Assert.False(loaded.HasBath);
  }

  /// <summary>An empty bed cannot freeze.</summary>
  [Fact]
  public void A_bed_with_no_bath_does_not_freeze() {
    PuddlingHearth bed = FullBed();

    bed.FreezeBath();

    Assert.False(bed.IsFrozen);
    Assert.False(bed.IsWorkedOut);
  }

  #endregion

  #region What the bed draws

  [Fact]
  public void A_melted_bed_draws_the_bath_instead_of_the_pigs() {
    bool[] pigs = [true, true, true, true];
    int[] chunks = [0, 0, 0, 0];

    string[] cold = PuddlingHearthLayout.ElementsFor(pigs, chunks, true);
    string[] melted = PuddlingHearthLayout.ElementsFor(
      pigs,
      chunks,
      true,
      melted: true
    );

    Assert.Contains(PuddlingHearthLayout.PigElement(0, 0), cold);
    Assert.DoesNotContain(PuddlingHearthLayout.BathElement, cold);

    Assert.Contains(PuddlingHearthLayout.BathElement, melted);
    for (int row = 0; row < PuddlingHearthLayout.Rows; row++)
      for (int i = 0; i < PuddlingHearthLayout.PigsPerRow; i++)
        Assert.DoesNotContain(PuddlingHearthLayout.PigElement(row, i), melted);
  }

  /// <summary>A bed whose bath stands at <paramref name="carbon"/> and has gone <paramref name="stirAge"/> game hours unworked.</summary>
  private static PuddlingHearth Bath(float carbon, float stirAge) {
    PuddlingHearth bed = FullBed();
    Assert.True(bed.MeltDown(1f));
    var tree = new TreeAttribute();
    bed.Furnace.ToTreeAttributes(tree);
    tree.SetFloat("carbon", carbon);
    tree.SetFloat("stirAge", stirAge);
    bed.Furnace.FromTreeAttributes(tree, bed.Furnace.Api.World);
    return bed;
  }

  private static string[] Drawn(PuddlingHearth bed) =>
    bed.Furnace.DrawnElements();

  [Fact]
  public void Boiling_bath_draws_the_boil() {
    string[] high = Drawn(Bath(0.5f, 0f));
    string[] rising = Drawn(Bath(0.9f, 0f));
    string[] dropping = Drawn(Bath(0.1f, 0f));

    Assert.Contains(PuddlingHearthLayout.BoilElement, high);
    Assert.DoesNotContain(PuddlingHearthLayout.BathElement, high);
    Assert.Contains(PuddlingHearthLayout.BathElement, rising);
    Assert.DoesNotContain(PuddlingHearthLayout.BoilElement, rising);
    Assert.Contains(PuddlingHearthLayout.BathElement, dropping);
    Assert.DoesNotContain(PuddlingHearthLayout.BoilElement, dropping);
  }

  [Fact]
  public void Settling_bath_draws_the_skin() {
    float half = IiexValues.PuddlingStirHoldHours / 2f;

    string[] worked = Drawn(Bath(0.5f, half * 0.9f));
    string[] settling = Drawn(Bath(0.5f, half * 1.1f));
    string[] settlingBath = Drawn(Bath(0.9f, half * 1.1f));

    Assert.Empty(worked.Intersect(PuddlingHearthLayout.SkinElements));
    Assert.Empty(worked.Intersect(PuddlingHearthLayout.SkinLowElements));
    Assert.Subset(
      settling.ToHashSet(),
      PuddlingHearthLayout.SkinElements.ToHashSet()
    );
    Assert.Empty(settling.Intersect(PuddlingHearthLayout.SkinLowElements));
    Assert.Subset(
      settlingBath.ToHashSet(),
      PuddlingHearthLayout.SkinLowElements.ToHashSet()
    );
    Assert.Empty(settlingBath.Intersect(PuddlingHearthLayout.SkinElements));
    Assert.Contains(PuddlingHearthLayout.BoilElement, settling);
  }

  [Fact]
  public void Nature_draws_a_grain_cluster_a_ball_in_the_bath() {
    PuddlingHearth bed = Bath(0f, 0f);
    Assert.Equal(6, bed.BallsRemaining);
    Assert.True(bed.TryRabble());
    Assert.True(bed.TryRabble());
    string[] els = Drawn(bed);

    Assert.Equal(2, bed.BallsOnBed);
    Assert.Equal(4, bed.BallsRemaining);
    Assert.Contains(PuddlingHearthLayout.CinderElement, els);
    for (int g = 0; g < 4; g++)
      Assert.Contains(PuddlingHearthLayout.GrainElement(g), els);
    for (int g = 4; g < 6; g++)
      Assert.DoesNotContain(PuddlingHearthLayout.GrainElement(g), els);
    Assert.DoesNotContain(PuddlingHearthLayout.BathElement, els);
    string[] natureEls = Drawn(Bath(0f, 1f));
    Assert.Empty(natureEls.Intersect(PuddlingHearthLayout.SkinElements));
    Assert.Empty(natureEls.Intersect(PuddlingHearthLayout.SkinLowElements));
  }

  [Fact]
  public void A_bath_with_nothing_to_gather_draws_only_the_cinder() {
    PuddlingHearth bed = Bath(0f, 0f);
    for (int n = 0; n < 6; n++)
      Assert.True(bed.TryRabble());
    string[] els = Drawn(bed);

    Assert.Equal(BathPhase.Drawn, bed.Phase);
    Assert.Contains(PuddlingHearthLayout.CinderElement, els);
    Assert.DoesNotContain(PuddlingHearthLayout.GrainElement(0), els);
  }

  [Fact]
  public void Mesh_key_carries_the_bath_state() {
    float half = IiexValues.PuddlingStirHoldHours / 2f;
    string fresh = Bath(0.5f, 0f).Furnace.MeshKey;

    Assert.NotEqual(fresh, Bath(0.5f, half * 1.1f).Furnace.MeshKey);
    Assert.NotEqual(fresh, Bath(0.9f, 0f).Furnace.MeshKey);
    PuddlingHearth nature = Bath(0f, 0f);
    string before = nature.Furnace.MeshKey;
    Assert.True(nature.TryRabble());
    Assert.NotEqual(before, nature.Furnace.MeshKey);
  }

  [Fact]
  public void An_open_door_glows_with_a_bath_only() {
    Assert.True(BlockEntityPuddlingFurnace.GlowFor(true, true, 1400f) > 0);
    Assert.Equal(0, BlockEntityPuddlingFurnace.GlowFor(false, true, 1400f));
    Assert.Equal(0, BlockEntityPuddlingFurnace.GlowFor(true, false, 1400f));
  }

  // Fails when a lit chamber gives no light through an open door, or its light ignores the heat (mutant: the lit and chamber arguments dropped from GlowFor's max).
  [Fact]
  public void An_open_door_glows_with_the_heat_of_a_lit_chamber() {
    byte warm = BlockEntityPuddlingFurnace.GlowFor(true, false, 0f, true, 900f);
    byte hot = BlockEntityPuddlingFurnace.GlowFor(true, false, 0f, true, 1150f);

    Assert.True(warm > 0);
    Assert.True(hot > warm);
    Assert.Equal(
      0,
      BlockEntityPuddlingFurnace.GlowFor(false, false, 0f, true, 1150f)
    );
    Assert.Equal(
      0,
      BlockEntityPuddlingFurnace.GlowFor(true, false, 0f, false, 1150f)
    );
    Assert.Equal(
      MoltenMetal.GlowLevel(1400f),
      BlockEntityPuddlingFurnace.GlowFor(true, true, 1400f, true, 1150f)
    );
  }

  // Fails when the furnace reads its own fire and heat out of GlowLightLevel (mutant: IsLit passed as false).
  [Fact]
  public void A_lit_furnace_lights_its_open_door_by_its_chamber_heat() {
    var (furnace, _) = FireboxTickTests.LoadedPuddler();
    ReflectionHelpers.SetField(furnace, "_state", FurnaceState.Firing);
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1100f);
    Assert.Equal(0, furnace.GlowLightLevel);

    furnace.ToggleMain();

    Assert.Equal(
      (byte)(
        HeatGlow.Light(1100f) * BlockEntityPuddlingFurnace.ChamberGlowShare
      ),
      furnace.GlowLightLevel
    );
    Assert.True(furnace.GlowLightLevel > 0);
  }

  /// <summary>The fettling stays drawn under the bath until the bed is cleared.</summary>
  [Fact]
  public void The_fettling_stays_drawn_under_the_bath() {
    string[] melted = PuddlingHearthLayout.ElementsFor(
      [false, false, false, false],
      [0, 0, 0, 0],
      true,
      melted: true
    );

    for (int row = 0; row < PuddlingHearthLayout.Rows; row++)
      Assert.Contains(PuddlingHearthLayout.FettleElement(row), melted);
  }

  [Fact]
  public void Chunks_are_drawn_in_their_place_and_balls_on_the_bed() {
    string[] els = PuddlingHearthLayout.ElementsFor(
      [false, false, false, true],
      [2, 0, 3, 0],
      true,
      ballsOnBed: 2
    );

    Assert.Contains(PuddlingHearthLayout.ChunkElement(0, 0, 0), els);
    Assert.Contains(PuddlingHearthLayout.ChunkElement(0, 0, 1), els);
    Assert.DoesNotContain(PuddlingHearthLayout.ChunkElement(0, 0, 2), els);
    Assert.Contains(PuddlingHearthLayout.ChunkElement(1, 0, 2), els);
    Assert.Contains(PuddlingHearthLayout.PigElement(1, 1), els);
    Assert.Contains(PuddlingHearthLayout.BallElement(1), els);
    Assert.DoesNotContain(PuddlingHearthLayout.BallElement(2), els);
  }

  #endregion

  #region Interaction help

  private static WorldInteraction[] HelpAt(
    int up,
    Action<BlockEntityPuddlingFurnace>? stage = null,
    string? box = null
  ) {
    BlockEntityPuddlingFurnace bed = PuddlingBed.Completed(out _);
    stage?.Invoke(bed);
    ReflectionHelpers.SetField(bed.Block, "api", bed.Api);
    return ((IFillerInteractionTarget)bed.Block).GetFillerInteractionHelp(
      bed.Api.World,
      new BlockSelection { Position = bed.Pos.Copy(), SelectionBoxId = box },
      null!,
      bed.Pos.UpCopy(up)
    );
  }

  private static string[] Codes(WorldInteraction[] help) =>
    [.. help.Select(h => h.ActionLangCode)];

  // Fails when a cell three over the bed, which is neither a row nor the door, offers the bed's verbs.
  [Fact]
  public void A_cell_three_over_the_bed_offers_nothing() {
    Assert.Empty(HelpAt(3));
  }

  // Fails when either door cell loses the door's verbs, or the opening offers the rabble over a bed with no bath.
  [Fact]
  public void The_door_cells_offer_the_door_and_the_opening_only_the_verbs_that_act() {
    foreach (int up in new[] { 1, 2 }) {
      string[] codes = Codes(HelpAt(up, f => f.ToggleMain()));
      Assert.Contains(IiexLang.ChargedoorHelpShut, codes);
      Assert.DoesNotContain(IiexLang.ChargedoorHelpOpen, codes);
      Assert.DoesNotContain(IiexLang.HearthHelpRabble, codes);
    }
  }

  // Fails when a door offers the verb of the other state (mutant: either door's open flag read inverted).
  [Fact]
  public void Each_door_offers_to_open_a_shut_door_and_to_shut_an_open_one() {
    string[] shutMain = Codes(
      HelpAt(1, null, BlockPuddlingHearth.MainDoorControl)
    );
    string[] openSmall = Codes(
      HelpAt(1, f => f.ToggleSmall(), BlockPuddlingHearth.SmallDoorControl)
    );

    Assert.Contains(IiexLang.ChargedoorHelpOpen, shutMain);
    Assert.DoesNotContain(IiexLang.ChargedoorHelpShut, shutMain);
    Assert.Contains(IiexLang.ChargedoorHelpSmallshut, openSmall);
    Assert.DoesNotContain(IiexLang.ChargedoorHelpSmallopen, openSmall);
  }

  // Fails when one verb stands for both boxes (mutant: HitsSmallDoor always false or always true).
  [Fact]
  public void The_small_door_box_offers_the_small_door_and_the_leaf_box_the_main_door() {
    string[] small = Codes(
      HelpAt(1, f => f.ToggleMain(), BlockPuddlingHearth.SmallDoorControl)
    );
    string[] main = Codes(
      HelpAt(1, f => f.ToggleMain(), BlockPuddlingHearth.MainDoorControl)
    );

    Assert.Contains(IiexLang.ChargedoorHelpSmallopen, small);
    Assert.DoesNotContain(IiexLang.ChargedoorHelpShut, small);
    Assert.Contains(IiexLang.ChargedoorHelpShut, main);
    Assert.DoesNotContain(IiexLang.ChargedoorHelpSmallopen, main);
    Assert.All(
      HelpAt(2, null, BlockPuddlingHearth.MainDoorControl),
      h => Assert.Null(h.HotKeyCode)
    );
  }

  // Fails when the rabble is offered with both doors shut, or on the cell the leaf lifts into, or is dropped over a
  // bath through the small door alone.
  [Fact]
  public void The_rabble_is_offered_at_the_opening_over_a_bath_through_either_door() {
    static void Bath(BlockEntityPuddlingFurnace f) {
      Assert.True(f.Hearth.TryFettle());
      Melted(f.Hearth);
    }

    Assert.DoesNotContain(IiexLang.HearthHelpRabble, Codes(HelpAt(1, Bath)));
    Assert.Contains(
      IiexLang.HearthHelpRabble,
      Codes(
        HelpAt(
          1,
          f => {
            Bath(f);
            f.ToggleSmall();
          }
        )
      )
    );
    Assert.Contains(
      IiexLang.HearthHelpRabble,
      Codes(
        HelpAt(
          1,
          f => {
            Bath(f);
            f.ToggleMain();
          }
        )
      )
    );
    Assert.DoesNotContain(
      IiexLang.HearthHelpRabble,
      Codes(
        HelpAt(
          2,
          f => {
            Bath(f);
            f.ToggleMain();
          }
        )
      )
    );
  }

  // Fails when the fettle and the charge are offered with the main door shut, or the fettle once the bed is laid.
  [Fact]
  public void The_fettle_and_charge_are_offered_through_the_open_main_door_while_they_act() {
    Assert.DoesNotContain(IiexLang.HearthHelpFettle, Codes(HelpAt(1)));

    string[] open = Codes(HelpAt(1, f => f.ToggleMain()));
    Assert.Contains(IiexLang.HearthHelpFettle, open);
    Assert.DoesNotContain(IiexLang.HearthHelpCharge, open);

    string[] laid = Codes(
      HelpAt(
        1,
        f => {
          f.ToggleMain();
          Assert.True(f.Hearth.TryFettle());
        }
      )
    );
    Assert.DoesNotContain(IiexLang.HearthHelpFettle, laid);
    Assert.Contains(IiexLang.HearthHelpCharge, laid);
  }

  #endregion

  #region Client side

  // Fails when the side check in Bed is dropped and the client fettles the row itself.
  [Fact]
  public void A_client_click_with_fettling_leaves_the_bed_to_the_server() {
    var world = new TestWorld();
    BlockEntityPuddlingFurnace bed = PuddlingBed.Furnace(world);
    var player = world.Player();
    player.Hold(
      new ItemStack(
        world.RegisterItem("iiex:" + FettleItemDefinitions.Code),
        FettleItemDefinitions.PerBed
      )
    );

    bed.ToggleMain();
    ClientTwin.Stand(world, bed);
    Assert.True(
      bed.Block.OnBlockInteractStart(
        world.ClientApi.World,
        player.Player,
        BedSelection(bed)
      )
    );
    Assert.Equal(FettleItemDefinitions.PerBed, player.ActiveSlot.StackSize);
    Assert.True(bed.Hearth.NeedsFettle);
  }

  #endregion

  #region The doors

  // Fails when the pig's gate is removed: a pig charges through the small door alone.
  [Fact]
  public void Pig_needs_the_main_door() {
    var (furnace, player) = AtDoors(ItemPig.Code);
    furnace.ToggleSmall();

    Assert.True(Click(furnace, player));

    Assert.Equal(0, furnace.Hearth.PigCount);
    player.Received(1).SendIngameError("iiex-hearth-mainshut");
  }

  // Fails when the fettle's gate is removed: the bed is fettled through the small door alone.
  [Fact]
  public void Fettle_needs_the_main_door() {
    var (furnace, player) = AtDoors(FettleItemDefinitions.Code, fettled: false);
    player.InventoryManager.ActiveHotbarSlot.Itemstack!.StackSize =
      FettleItemDefinitions.PerBed;
    furnace.ToggleSmall();

    Assert.True(Click(furnace, player));

    Assert.True(furnace.Hearth.NeedsFettle);
    player.Received(1).SendIngameError("iiex-hearth-mainshut");
  }

  // Fails when the small door is accepted for the paddle: a ball is drawn through it.
  [Fact]
  public void Paddle_needs_the_main_door() {
    var (furnace, player) = AtDoors(PuddlingToolItemDefinitions.PaddleCode);
    Melted(furnace.Hearth);
    Assert.True(furnace.Hearth.TryRabble());
    furnace.ToggleSmall();

    Assert.True(Click(furnace, player));

    Assert.Equal(1, furnace.Hearth.BallsOnBed);
    player.Received(1).SendIngameError("iiex-hearth-mainshut");
  }

  // Fails when the rabble is gated on the main door: the small door alone no longer works the bath.
  [Fact]
  public void Rabble_works_through_the_small_door_alone() {
    var (furnace, player) = AtDoors(PuddlingToolItemDefinitions.RabbleCode);
    Melted(furnace.Hearth);
    furnace.ToggleSmall();

    Assert.True(Click(furnace, player, up: 1));

    Assert.Equal(1, furnace.Hearth.BallsOnBed);
    player.DidNotReceive().SendIngameError(Arg.Any<string>());
  }

  // Fails when the rabble is gated on the small door alone: the open main door no longer works the bath.
  [Fact]
  public void Rabble_works_through_the_open_main_door() {
    var (furnace, player) = AtDoors(PuddlingToolItemDefinitions.RabbleCode);
    Melted(furnace.Hearth);
    furnace.ToggleMain();
    Assert.False(furnace.SmallDoorOpen);

    Assert.True(Click(furnace, player));

    Assert.Equal(1, furnace.Hearth.BallsOnBed);
    player.DidNotReceive().SendIngameError(Arg.Any<string>());
  }

  // Fails when the gathering stroke ignores the chamber's heat (mutant: the GatherRefusal check dropped from Rabble).
  [Fact]
  public void A_gathering_stroke_in_a_cold_chamber_is_refused_and_takes_nothing() {
    var (furnace, player) = AtDoors(PuddlingToolItemDefinitions.RabbleCode);
    Melted(furnace.Hearth);
    furnace.ToggleSmall();
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1379f);

    Assert.True(Click(furnace, player, up: 1));

    Assert.Equal(0, furnace.Hearth.BallsOnBed);
    Assert.False(furnace.Working);
    player.Received(1).SendIngameError("iiex-hearth-coldfire");

    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1380f);
    Assert.True(Click(furnace, player, up: 1));
    Assert.Equal(1, furnace.Hearth.BallsOnBed);
  }

  // Fails when a stroke in the boil is refused for heat (mutant: GatherRefusal without its BallsRemaining test).
  [Fact]
  public void A_boiling_bath_is_worked_in_a_cold_chamber() {
    var (furnace, player) = AtDoors(PuddlingToolItemDefinitions.RabbleCode);
    for (int n = 0; n < PuddlingHearthLayout.PigCapacity; n++)
      Assert.True(furnace.Hearth.TryChargePig(n % PuddlingHearthLayout.Rows));
    Assert.True(furnace.Hearth.MeltDown(1f));
    furnace.Hearth.Work(0.02f, 1f);
    Assert.True(furnace.Hearth.StirAge > 0f);
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1000f);
    furnace.ToggleSmall();

    Assert.True(Click(furnace, player, up: 1));

    Assert.Equal(0f, furnace.Hearth.StirAge);
    player.DidNotReceive().SendIngameError(Arg.Any<string>());
  }

  // Fails when a draw is refused for heat (mutant: the GatherRefusal check added to DrawOut).
  [Fact]
  public void A_ball_is_drawn_from_a_cold_chamber() {
    var (furnace, player) = AtDoors(PuddlingToolItemDefinitions.PaddleCode);
    Melted(furnace.Hearth);
    Assert.True(furnace.Hearth.TryRabble());
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1000f);
    furnace.ToggleMain();

    Assert.True(Click(furnace, player));
    HoldPast(furnace, player, BlockEntityPuddlingFurnace.PaddleClipMs);

    Assert.Equal(0, furnace.Hearth.BallsOnBed);
    player.DidNotReceive().SendIngameError(Arg.Any<string>());
  }

  // Fails when the rabble is offered where its stroke is refused (mutant: GatherRefusal dropped from BedVerbs).
  [Fact]
  public void The_rabble_is_not_offered_over_iron_too_stiff_to_gather() {
    static void Stage(BlockEntityPuddlingFurnace f, float heat) {
      Assert.True(f.Hearth.TryFettle());
      Melted(f.Hearth);
      f.ToggleSmall();
      ReflectionHelpers.SetProperty(f, "_internalTemp", heat);
    }

    Assert.Contains(
      IiexLang.HearthHelpRabble,
      Codes(HelpAt(1, f => Stage(f, 1380f)))
    );
    Assert.DoesNotContain(
      IiexLang.HearthHelpRabble,
      Codes(HelpAt(1, f => Stage(f, 1379f)))
    );
  }

  // Fails when the rabble works the bed control with the main door shut (mutant: the main-open check dropped from the
  // rabble's branch): the small door is open and only its shut-state message shows.
  [Fact]
  public void Rabble_on_the_bed_is_refused_while_the_main_door_is_shut() {
    var (furnace, player) = AtDoors(PuddlingToolItemDefinitions.RabbleCode);
    Melted(furnace.Hearth);
    furnace.ToggleSmall();
    Assert.False(furnace.MainDoorOpen);

    Assert.True(Click(furnace, player));

    Assert.Equal(0, furnace.Hearth.BallsOnBed);
    player.Received(1).SendIngameError("iiex-hearth-doorshut");
    player.DidNotReceive().SendIngameError("iiex-hearth-mainshut");
  }

  // Fails when the paddle on the bed control is refused or drawn through the small door (mutant: the paddle's
  // main-open branch inverted).
  [Fact]
  public void Paddle_on_the_bed_draws_the_ball_with_the_main_door_open() {
    var (furnace, player) = AtDoors(PuddlingToolItemDefinitions.PaddleCode);
    Melted(furnace.Hearth);
    Assert.True(furnace.Hearth.TryRabble());
    furnace.ToggleMain();

    Assert.True(Click(furnace, player));
    HoldPast(furnace, player, BlockEntityPuddlingFurnace.PaddleClipMs);

    Assert.Equal(0, furnace.Hearth.BallsOnBed);
    player.DidNotReceive().SendIngameError(Arg.Any<string>());
  }

  // Fails when the bed is picked by the clicked cell and not by its control (mutant: the pig routed by the cell again).
  [Fact]
  public void A_click_on_the_bed_cell_off_the_bed_control_charges_nothing() {
    var (furnace, player) = AtDoors(ItemPig.Code);
    furnace.ToggleMain();

    Assert.False(Click(furnace, player, box: null));

    Assert.Equal(0, furnace.Hearth.PigCount);
    player.DidNotReceive().SendIngameError(Arg.Any<string>());
  }

  // Fails when the open small door answers a rabble click with the door's own swing (mutant: no forward).
  [Fact]
  public void Small_door_click_works_the_bed_behind() {
    var (furnace, player) = AtDoors(PuddlingToolItemDefinitions.RabbleCode);
    Melted(furnace.Hearth);
    furnace.ToggleSmall();

    Assert.True(Click(furnace, player, up: 1));

    Assert.Equal(1, furnace.Hearth.BallsOnBed);
    Assert.False(furnace.MainDoorOpen);
  }

  // Fails when the paddle held to the open main door draws nothing off the bed (mutant: no forward).
  [Fact]
  public void Main_door_click_with_the_paddle_draws_the_gathered_ball() {
    var (furnace, player) = AtDoors(PuddlingToolItemDefinitions.PaddleCode);
    Melted(furnace.Hearth);
    Assert.True(furnace.Hearth.TryRabble());
    furnace.ToggleMain();

    Assert.True(Click(furnace, player, up: 1));
    HoldPast(furnace, player, BlockEntityPuddlingFurnace.PaddleClipMs);

    Assert.Equal(0, furnace.Hearth.BallsOnBed);
  }

  // Fails when a pig held to the open main door is not handed to the bed (mutant: the forward kept to the small door).
  [Fact]
  public void Door_forwards_a_pig_through_the_main_door() {
    var (furnace, player) = AtDoors(ItemPig.Code);
    furnace.ToggleMain();

    Assert.True(Click(furnace, player, up: 1));

    Assert.Equal(1, furnace.Hearth.PigCount);
    Assert.True(furnace.MainDoorOpen);
  }

  private static (
    BlockEntityPuddlingFurnace Furnace,
    IServerPlayer Player
  ) TakeBackRig() {
    var world = new TestWorld();
    world.World.Side.Returns(EnumAppSide.Server);
    world.World.ElapsedMilliseconds.Returns(60_000L);
    world.RegisterItem("iiex:" + ItemPig.Code);
    world.RegisterItem("iiex:" + ItemPig.ChunkCode);
    BlockEntityPuddlingFurnace furnace = PuddlingBed.Furnace(world);
    Assert.True(furnace.Hearth.TryFettle());
    return (furnace, Player());
  }

  private static ItemStack Given(string path) =>
    Arg.Is<ItemStack>(st => st.Collectible.Code.Path == path);

  // Fails when the take-back picks the highest place and not the last laid (mutant: the laid order dropped).
  [Fact]
  public void An_empty_hand_takes_the_last_laid_piece_back_through_the_open_main_door() {
    var (furnace, player) = TakeBackRig();
    furnace.ToggleMain();
    Assert.True(furnace.Hearth.TryChargePig(1));
    Assert.True(furnace.Hearth.TryChargeChunk(0));

    Assert.True(Click(furnace, player));

    Assert.Equal(1, furnace.Hearth.PigCount);
    Assert.Equal(0, furnace.Hearth.ChunkCount);
    player
      .InventoryManager.Received(1)
      .TryGiveItemstack(Given(ItemPig.ChunkCode));

    Assert.True(Click(furnace, player));

    Assert.Equal(0, furnace.Hearth.PigCount);
    Assert.False(furnace.Hearth.NeedsFettle);
    player.InventoryManager.Received(1).TryGiveItemstack(Given(ItemPig.Code));
  }

  // Fails when a built hearth takes a click with an item it does not use, on the bed or off it (mutant: the
  // bed's last answer for any held item), or passes an empty hand.
  [Theory]
  [InlineData(true, "stick")]
  [InlineData(false, "stick")]
  [InlineData(true, null)]
  [InlineData(false, null)]
  public void An_unused_item_passes_the_built_hearth(bool client, string? path) {
    var (furnace, player) = AtDoors(path);
    furnace.Api.World.Side.Returns(
      client ? EnumAppSide.Client : EnumAppSide.Server
    );

    Assert.Equal(path is null, Click(furnace, player));
    Assert.Equal(path is null, Click(furnace, player, box: null));
  }

  // Fails when the open door's opening takes the click for a swing (mutant: the empty hand left out of WorksThroughDoor).
  [Fact]
  public void The_open_main_door_hands_the_empty_click_to_the_bed() {
    var (furnace, player) = TakeBackRig();
    furnace.ToggleMain();
    Assert.True(furnace.Hearth.TryChargePig(0));

    Assert.True(Click(furnace, player, up: 1));

    Assert.Equal(0, furnace.Hearth.PigCount);
    Assert.True(furnace.MainDoorOpen);
  }

  // Fails when the take-back ignores the melt (mutant: the melt-progress guard of CanTakeBack removed).
  [Fact]
  public void Nothing_comes_back_once_the_charge_has_begun_to_melt() {
    var (furnace, player) = TakeBackRig();
    furnace.ToggleMain();
    Assert.True(furnace.Hearth.TryChargePig(0));
    Assert.False(furnace.Hearth.MeltDown(0.1f));

    Assert.True(Click(furnace, player));

    Assert.Equal(1, furnace.Hearth.PigCount);
    player
      .InventoryManager.DidNotReceive()
      .TryGiveItemstack(Arg.Any<ItemStack>());
  }

  // Fails when the take-back works with the main door shut (mutant: the main-open check dropped).
  [Fact]
  public void The_take_back_needs_the_main_door() {
    var (furnace, player) = TakeBackRig();
    furnace.ToggleSmall();
    Assert.True(furnace.Hearth.TryChargePig(0));

    Assert.True(Click(furnace, player));

    Assert.Equal(1, furnace.Hearth.PigCount);
    player.Received(1).SendIngameError("iiex-hearth-mainshut");
  }

  // Fails when the laying order is not saved (mutant: the laid key left undeclared): the reload takes the highest place.
  [Fact]
  public void The_laying_order_survives_a_tree_round_trip() {
    PuddlingHearth bed = Bed();
    Assert.True(bed.TryFettle());
    Assert.True(bed.TryChargePig(1));
    Assert.True(bed.TryChargeChunk(0));
    var tree = new TreeAttribute();
    bed.Furnace.ToTreeAttributes(tree);

    PuddlingHearth loaded = Bed();
    loaded.Furnace.FromTreeAttributes(tree, loaded.Furnace.Api.World);

    Assert.Equal(ItemPig.ChunkCode, loaded.TryTakeBack());
    Assert.Equal(ItemPig.Code, loaded.TryTakeBack());
    Assert.Null(loaded.TryTakeBack());
  }

  // Fails when the verb shows while the main door is shut or nothing is laid (mutant: the take verb's flag always true).
  [Fact]
  public void The_take_verb_shows_while_a_piece_can_come_back() {
    Assert.DoesNotContain(
      IiexLang.HearthHelpTake,
      Codes(HelpAt(1, f => f.ToggleMain()))
    );
    Assert.DoesNotContain(
      IiexLang.HearthHelpTake,
      Codes(HelpAt(1, f => Assert.True(f.Hearth.TryFettle())))
    );
    Assert.Contains(
      IiexLang.HearthHelpTake,
      Codes(
        HelpAt(
          1,
          f => {
            f.ToggleMain();
            Assert.True(f.Hearth.TryFettle());
            Assert.True(f.Hearth.TryChargePig(0));
          }
        )
      )
    );
  }

  // Fails when a pig held to the small door alone is handed to the bed (mutant: the pig forwarded on SmallOpen).
  [Fact]
  public void Small_door_forwards_no_pig() {
    var (furnace, player) = AtDoors(ItemPig.Code);
    furnace.ToggleSmall();

    Assert.True(Click(furnace, player, up: 1));

    Assert.Equal(0, furnace.Hearth.PigCount);
    Assert.True(furnace.MainDoorOpen);
  }

  // Fails when a shut door hands the click to the bed, which answers mainshut (mutant: forward while shut).
  [Fact]
  public void Shut_small_door_forwards_nothing() {
    var (furnace, player) = AtDoors(PuddlingToolItemDefinitions.RabbleCode);
    Melted(furnace.Hearth);

    Assert.True(Click(furnace, player, up: 1));

    Assert.Equal(0, furnace.Hearth.BallsOnBed);
    Assert.True(furnace.MainDoorOpen);
    player.DidNotReceive().SendIngameError(Arg.Any<string>());
  }

  // Fails when a click through the door or on the bed charges row 0 only (mutant: `be.NearestChargeRow(0)` back to `0`).
  [Theory]
  [InlineData(1)]
  [InlineData(0)]
  public void A_pig_through_the_door_or_on_the_bed_goes_to_row_1_once_row_0_is_full(
    int up
  ) {
    var (furnace, player) = AtDoors(ItemPig.Code);
    furnace.ToggleMain();
    Assert.True(furnace.Hearth.TryChargePig(0));
    Assert.True(furnace.Hearth.TryChargePig(0));

    Assert.True(
      up == 0 ? Click(furnace, player) : Click(furnace, player, up: up)
    );

    Assert.Equal(3, furnace.Hearth.PigCount);
    Assert.True(furnace.Hearth.TryChargePig(1));
    Assert.False(furnace.Hearth.TryChargePig(1));
    player.DidNotReceive().SendIngameError(Arg.Any<string>());
  }

  // Pins the refusal: both rows full still answers cannotcharge through the door.
  [Fact]
  public void A_pig_with_both_rows_full_is_refused() {
    var (furnace, player) = AtDoors(ItemPig.Code);
    furnace.ToggleMain();
    for (int i = 0; i < 4; i++)
      Assert.True(furnace.Hearth.TryChargePig(i / 2));

    Assert.True(Click(furnace, player, up: 1));

    Assert.Equal(4, furnace.Hearth.PigCount);
    player.Received().SendIngameError("iiex-hearth-cannotcharge");
  }

  // Fails when the cell the leaf lifts into forwards too (mutant: the IsDoorOpening check dropped from MovesTheLeaf).
  [Fact]
  public void Only_the_opening_cell_forwards() {
    var (furnace, player) = AtDoors(PuddlingToolItemDefinitions.RabbleCode);
    Melted(furnace.Hearth);
    furnace.ToggleSmall();

    Assert.True(Click(furnace, player, up: 2));

    Assert.Equal(0, furnace.Hearth.BallsOnBed);
    Assert.True(furnace.MainDoorOpen);
  }

  // Fails when a sneak click at the open small door is handed to the bed (mutant: the ShiftKey line dropped).
  [Fact]
  public void Sneak_at_the_open_small_door_shuts_it() {
    var (furnace, player) = AtDoors(PuddlingToolItemDefinitions.RabbleCode);
    Melted(furnace.Hearth);
    furnace.ToggleSmall();
    player.Entity.Controls.ShiftKey = true;

    Assert.True(
      Click(furnace, player, up: 1, box: BlockPuddlingHearth.SmallDoorControl)
    );

    Assert.False(furnace.SmallDoorOpen);
    Assert.Equal(0, furnace.Hearth.BallsOnBed);
  }

  // Fails when the control is not picked by the box hit (mutant: HitsSmallDoor always false, or always true).
  [Fact]
  public void The_small_door_box_swings_the_small_door_without_sneak_and_a_leaf_box_swings_the_leaf_with_it() {
    var (furnace, player) = AtDoors(null);

    Assert.True(
      Click(furnace, player, up: 1, box: BlockPuddlingHearth.SmallDoorControl)
    );
    Assert.True(furnace.SmallDoorOpen);
    Assert.False(furnace.MainDoorOpen);

    player.Entity.Controls.ShiftKey = true;
    Assert.True(
      Click(furnace, player, up: 2, box: BlockPuddlingHearth.MainDoorControl)
    );
    Assert.True(furnace.MainDoorOpen);
    Assert.True(furnace.SmallDoorOpen);
  }

  // Fails when a click on the heat board is taken: it swings no door and plays no stroke (mutant: the
  // BoardControl check dropped from both Doors and Bed).
  [Fact]
  public void A_click_on_the_heat_board_is_not_taken() {
    var (furnace, player) = AtDoors(null);

    Assert.False(
      Click(furnace, player, up: 1, box: BlockPuddlingHearth.BoardControl)
    );
    Assert.False(furnace.MainDoorOpen);
    Assert.False(furnace.SmallDoorOpen);
  }

  // Fails when any held item is forwarded (mutant: the tool check removed).
  [Fact]
  public void An_empty_hand_at_the_open_small_door_swings_the_door() {
    var (furnace, player) = AtDoors(null);
    Melted(furnace.Hearth);
    furnace.ToggleSmall();

    Assert.True(Click(furnace, player, up: 1));

    Assert.True(furnace.MainDoorOpen);
  }

  #endregion

  // Fails when the stroke does not put the bar in the hole (mutant: HoldWork dropped from the rabble's stroke).
  [Fact]
  public void A_rabble_stroke_puts_the_bar_in_the_hole() {
    var (furnace, player) = AtDoors(PuddlingToolItemDefinitions.RabbleCode);
    Melted(furnace.Hearth);
    furnace.ToggleMain();

    Assert.True(Click(furnace, player));

    Assert.True(furnace.Working);
  }

  // Fails when a step inside the cooldown ends the hold or works again (mutant: the step answers false, or skips the
  // StrokeReady gate): the bar stays in the hole and the bed is not worked twice.
  [Fact]
  public void A_step_inside_the_cooldown_keeps_the_bar_in_the_hole() {
    var (furnace, player) = AtDoors(PuddlingToolItemDefinitions.RabbleCode);
    Melted(furnace.Hearth);
    furnace.ToggleMain();
    Assert.True(Click(furnace, player));
    int balls = furnace.Hearth.BallsOnBed;

    Assert.True(Step(furnace, player));

    Assert.True(furnace.Working);
    Assert.Equal(balls, furnace.Hearth.BallsOnBed);
    player.DidNotReceive().SendIngameError(Arg.Any<string>());
  }

  // Fails when a step after the cooldown does not work the bed again (mutant: the step never calls the stroke).
  [Fact]
  public void A_step_after_the_cooldown_strokes_again() {
    var (furnace, player) = AtDoors(PuddlingToolItemDefinitions.RabbleCode);
    Melted(furnace.Hearth);
    furnace.ToggleMain();
    Assert.True(Click(furnace, player));
    Assert.False(furnace.Hearth.StrokeReady);
    int before = furnace.Hearth.BallsOnBed;
    furnace.Api.World.ElapsedMilliseconds.Returns(
      60_000L + (long)(IiexValues.PuddlingStrokeCooldownSec * 1000f) + 1
    );

    Assert.True(Step(furnace, player));

    Assert.Equal(before + 1, furnace.Hearth.BallsOnBed);
  }

  // Fails when releasing the button leaves the bar in the hole (mutant: the stop does nothing).
  [Fact]
  public void Releasing_the_button_takes_the_bar_out_of_the_hole() {
    var (furnace, player) = AtDoors(PuddlingToolItemDefinitions.RabbleCode);
    Melted(furnace.Hearth);
    furnace.ToggleMain();
    Assert.True(Click(furnace, player));
    Assert.True(furnace.Working);

    Stop(furnace, player);

    Assert.False(furnace.Working);
  }

  // Fails when a step with the bar put away holds on (mutant: the tool check dropped from the step).
  [Fact]
  public void A_step_with_the_bar_put_away_does_not_hold() {
    var (furnace, player) = AtDoors(PuddlingToolItemDefinitions.RabbleCode);
    Melted(furnace.Hearth);
    furnace.ToggleMain();
    Assert.True(Click(furnace, player));
    Assert.True(furnace.Working);
    player.InventoryManager.ActiveHotbarSlot.Itemstack = null;

    Assert.False(Step(furnace, player));
  }

  #region The paddle's draw

  /// <summary>One held step <paramref name="ms"/> after the rig's clock at the click.</summary>
  private static bool HoldPast(
    BlockEntityPuddlingFurnace furnace,
    IPlayer player,
    long ms
  ) {
    furnace.Api.World.ElapsedMilliseconds.Returns(60_000L + ms);
    return Step(furnace, player);
  }

  private static (
    BlockEntityPuddlingFurnace Furnace,
    IServerPlayer Player
  ) AtBalls(int balls) {
    var (furnace, player) = AtDoors(PuddlingToolItemDefinitions.PaddleCode);
    Melted(furnace.Hearth);
    for (int i = 0; i < balls; i++)
      Assert.True(furnace.Hearth.TryRabble());
    furnace.ToggleMain();
    return (furnace, player);
  }

  // Fails when the ball comes before the clip has run (mutant: StepDraw without the PaddleClipMs check), or when an
  // unfinished clip gives it on the release.
  [Fact]
  public void A_draw_let_go_before_the_clip_ends_gives_nothing() {
    var (furnace, player) = AtBalls(1);

    Assert.True(Click(furnace, player));
    Assert.Equal(1, furnace.Hearth.BallsOnBed);
    Assert.True(
      HoldPast(furnace, player, BlockEntityPuddlingFurnace.PaddleClipMs - 1)
    );
    Assert.True(furnace.Working);
    Stop(furnace, player);
    HoldPast(furnace, player, BlockEntityPuddlingFurnace.PaddleClipMs + 1);

    Assert.Equal(1, furnace.Hearth.BallsOnBed);
    Assert.False(furnace.Working);
  }

  // Fails when one hold draws ball after ball (mutant: StepDraw restarts its clock in place of ReleaseWork), or when the
  // next press waits for the rabble's cooldown.
  [Fact]
  public void One_hold_draws_one_ball_and_the_next_press_the_next() {
    var (furnace, player) = AtBalls(3);
    long clip = BlockEntityPuddlingFurnace.PaddleClipMs;

    Assert.True(Click(furnace, player));
    HoldPast(furnace, player, clip);
    Assert.Equal(2, furnace.Hearth.BallsOnBed);
    Assert.False(furnace.Working);
    Assert.True(HoldPast(furnace, player, 4 * clip));
    Assert.Equal(2, furnace.Hearth.BallsOnBed);

    Stop(furnace, player);
    Assert.True(Click(furnace, player));
    HoldPast(furnace, player, 5 * clip);
    Assert.Equal(1, furnace.Hearth.BallsOnBed);
    player.DidNotReceive().SendIngameError(Arg.Any<string>());
  }

  // Fails when the main door shut under the paddle still gives the ball (mutant: StepPaddle without MainDoorOpen).
  [Fact]
  public void A_door_shut_under_the_paddle_gives_nothing() {
    var (furnace, player) = AtBalls(1);
    Assert.True(Click(furnace, player));
    furnace.ToggleMain();

    HoldPast(furnace, player, BlockEntityPuddlingFurnace.PaddleClipMs);

    Assert.Equal(1, furnace.Hearth.BallsOnBed);
  }

  // Fails when a second player takes the first one's draw over or ends it (mutant: DrawnByOther always false).
  [Fact]
  public void Another_players_paddle_is_refused_while_one_draws() {
    var (furnace, player) = AtBalls(2);
    player.PlayerUID.Returns("one");
    IServerPlayer other = Player(
      player.InventoryManager.ActiveHotbarSlot.Itemstack
    );
    other.PlayerUID.Returns("two");
    Assert.True(Click(furnace, player));

    Assert.True(Click(furnace, other));
    other.Received(1).SendIngameError("iiex-hearth-toosoon");
    Stop(furnace, other);
    Assert.True(furnace.Working);
    HoldPast(furnace, player, BlockEntityPuddlingFurnace.PaddleClipMs);

    Assert.Equal(1, furnace.Hearth.BallsOnBed);
  }

  #endregion

  #region The charge's heat

  // Fails when a piece goes in at the chamber's heat or cold whatever it carried (mutant: Bed without HeatOf).
  [Fact]
  public void A_pig_goes_in_at_its_own_heat() {
    var (furnace, player) = AtDoors(ItemPig.Code);
    ItemStack pig = player.InventoryManager.ActiveHotbarSlot.Itemstack!;
    pig.Collectible.SetTemperature(furnace.Api.World, pig, 700f);
    furnace.ToggleMain();

    Assert.True(Click(furnace, player));

    Assert.Equal(700f, furnace.Hearth.ChargeHeat!.Value, 1f);
  }

  // Fails when the charge does not close on the chamber, closes on it at once, or never cools (mutants: Soak without
  // its exponent; Toward only upward).
  [Fact]
  public void The_charge_warms_and_cools_toward_the_chamber() {
    PuddlingHearth bed = PuddlingBed.Bare();
    Assert.True(bed.TryFettle());
    Assert.True(bed.TryChargePig(0));
    ReflectionHelpers.SetProperty(bed.Furnace, "_internalTemp", 1400f);

    bed.Soak(IiexValues.PuddlingMeltHours / 3f);
    Assert.Equal(1400f - 1380f / MathF.E, bed.ChargeHeat!.Value, 1f);
    bed.Soak(10f);
    Assert.Equal(1400f, bed.ChargeHeat!.Value, 0.5f);

    ReflectionHelpers.SetProperty(bed.Furnace, "_internalTemp", 300f);
    bed.Soak(10f);
    Assert.Equal(300f, bed.ChargeHeat!.Value, 0.5f);
  }

  // Fails when a pig and a chunk weigh the same in the charge's heat, or the chunks of a place do not share theirs.
  [Fact]
  public void The_charge_heat_is_the_mean_by_weight() {
    PuddlingHearth bed = PuddlingBed.Bare();
    Assert.True(bed.TryFettle(500f));
    Assert.Equal(500f, bed.ChargeHeat!.Value);
    Assert.True(bed.TryChargePig(0, 100f));
    Assert.True(bed.TryChargeChunk(1, 500f));
    Assert.Equal(200f, bed.ChargeHeat!.Value, 0.01f);

    Assert.True(bed.TryChargeChunk(1, 300f));
    Assert.Equal(220f, bed.ChargeHeat!.Value, 0.01f);
    Assert.Equal(ItemPig.ChunkCode, bed.TryTakeBack(out float heat));
    Assert.Equal(400f, heat, 0.01f);
  }

  // Fails when a place keeps the heat of what was taken off it, or loses it with a chunk still lying.
  [Fact]
  public void An_emptied_place_gives_up_its_heat() {
    PuddlingHearth bed = PuddlingBed.Bare();
    Assert.True(bed.TryFettle());
    Assert.True(bed.TryChargeChunk(0, 500f));
    Assert.True(bed.TryChargeChunk(0, 500f));
    float Saved() {
      var tree = new TreeAttribute();
      bed.Furnace.ToTreeAttributes(tree);
      return tree.GetFloat("placeHeat" + PuddlingHearthLayout.PlaceOf(0, 0));
    }

    Assert.NotNull(bed.TryTakeBack());
    Assert.Equal(500f, Saved());
    Assert.NotNull(bed.TryTakeBack());
    Assert.Equal(PuddlingHearth.ColdC, Saved());
  }

  // Fails when the heat is left out of the saved state (mutant: the chargeHeat entry dropped from Declare).
  [Fact]
  public void The_charge_heat_is_saved_with_the_hearth() {
    PuddlingHearth bed = PuddlingBed.Bare();
    Assert.True(bed.TryFettle(650f));
    Assert.True(bed.TryChargePig(1, 720f));
    var tree = new TreeAttribute();
    bed.Furnace.ToTreeAttributes(tree);

    BlockEntityPuddlingFurnace loaded = PuddlingBed.Furnace();
    loaded.FromTreeAttributes(tree, loaded.Api.World);

    Assert.Equal(720f, loaded.Hearth.ChargeHeat!.Value);
    Assert.Equal(650f, loaded.Hearth.HeatOf("Fettle/Cube11"));
  }

  #endregion
}
