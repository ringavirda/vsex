using System.Linq;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Molten;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// Interaction routing for the 1x1 sand casting cell, the pattern-size guard that enforces
/// <c>MoldSpec.Station</c>, and what a pour shakes out as.
/// </summary>
public class CastingCellTests {
  #region Pattern size

  [Fact]
  public void A_longflask_pattern_is_refused_by_the_small_flask() {
    var rig = CastingCellScenes.RammedFull();

    bool handled = rig.Interact(
      rig.PatternStack("castslab", size: "longflask")
    );

    Assert.True(handled); // the click is consumed, not passed through
    Assert.False(rig.Cell.HasImpression); // but nothing is imprinted
    Assert.Equal("iiex-flask-wrongflask", rig.LastError);
  }

  [Fact]
  public void A_floor_flask_pattern_is_refused_with_the_small_flasks_own_error() {
    // Fails when the refusal sends a code shared between stations.
    var rig = CastingCellScenes.RammedFull();

    bool handled = rig.Interact(
      rig.PatternStack("castchequerplates", size: "floorflask")
    );

    Assert.True(handled);
    Assert.False(rig.Cell.HasImpression);
    Assert.Equal("iiex-flask-wrongflask", rig.LastError);
  }

  [Fact]
  // Fails when the refusal of a pattern listing other stations is skipped.
  public void A_pattern_cast_at_two_other_stations_is_refused_by_the_small_flask() {
    var rig = CastingCellScenes.RammedFull();

    bool handled = rig.Interact(
      rig.StationsPatternStack(
        "castchequerplates",
        300,
        [("floorflask", 3), ("longflask", 9)]
      )
    );

    Assert.True(handled);
    Assert.False(rig.Cell.HasImpression);
    Assert.Equal("iiex-flask-wrongflask", rig.LastError);
  }

  [Fact]
  public void The_small_flask_draws_its_own_sand() {
    var rig = CastingCellScenes.RammedFull();

    Assert.Equal(
      "iiex:casting/smallflask-filling-base",
      rig.Cell.FillingShapeRef
    );
  }

  [Fact]
  public void A_small_flask_sized_pattern_is_still_imprinted() {
    var rig = CastingCellScenes.RammedFull();

    bool handled = rig.Interact(rig.PatternStack("plate"));

    Assert.True(handled);
    Assert.True(rig.Cell.HasImpression);
    Assert.Null(rig.LastError);
  }

  [Fact]
  public void The_refused_pattern_leaves_the_cavity_capacity_untouched() {
    // Imprint sets the molten cell's capacity from the spec; nothing else clears it.
    var rig = CastingCellScenes.RammedFull();
    int before = rig
      .Cell.GetBehavior<ExpandedLib.Industry.Molten.BEBehaviorMoltenCell>()!
      .MaxUnitCapacity;

    rig.Interact(
      rig.PatternStack("castslab", size: "longflask", capacity: 3000)
    );

    Assert.Equal(
      before,
      rig.Cell.GetBehavior<ExpandedLib.Industry.Molten.BEBehaviorMoltenCell>()!.MaxUnitCapacity
    );
  }

  [Fact]
  public void A_pattern_carrying_no_mold_spec_is_refused_with_its_own_code() {
    // A separate error code from the size refusal.
    var rig = CastingCellScenes.RammedFull();

    rig.Interact(rig.SpeclessPatternStack());

    Assert.False(rig.Cell.HasImpression);
    Assert.Equal("exlib-sandstation-badpattern", rig.LastError);
  }

  #endregion

  #region Pressing pieces

  private static int Capacity(CastingCellScenes rig) =>
    rig
      .Cell.GetBehavior<ExpandedLib.Industry.Molten.BEBehaviorMoltenCell>()!
      .MaxUnitCapacity;

  [Fact]
  // Fails when the press count is not checked and a fourth press beds a fourth piece.
  public void Three_presses_hold_three_pieces_and_a_fourth_is_refused() {
    var rig = CastingCellScenes.RammedFull();
    for (int i = 1; i <= 3; i++) {
      Assert.True(
        rig.Interact(
          rig.PatternStack(
            "castgearblankpinion",
            capacity: 300,
            outputQuantity: 3
          )
        )
      );
      Assert.Equal(i, rig.Cell.Pressed);
      Assert.Equal(i * 100, Capacity(rig));
      Assert.Null(rig.LastError);
    }

    bool handled = rig.Interact(
      rig.PatternStack("castgearblankpinion", capacity: 300, outputQuantity: 3)
    );

    Assert.True(handled);
    Assert.Equal("exlib-sandstation-pressfull", rig.LastError);
    Assert.Equal(3, rig.Cell.Pressed);
    Assert.Equal(300, Capacity(rig));
  }

  [Fact]
  // Fails when a press of another pattern type beds a piece into the impression.
  public void A_press_of_another_pattern_is_refused_and_leaves_the_impression() {
    var rig = CastingCellScenes.RammedFull();
    rig.Interact(
      rig.PatternStack("castgearblankpinion", capacity: 300, outputQuantity: 3)
    );

    rig.Interact(rig.PatternStack("plate", capacity: 300, outputQuantity: 3));

    Assert.Equal("exlib-sandstation-pressotherpattern", rig.LastError);
    Assert.Equal(1, rig.Cell.Pressed);
    Assert.Equal(100, Capacity(rig));
  }

  #endregion

  #region Feed

  [Fact]
  // Fails when the gate pulls 50 a tick from its canal: only 50 of the 100 it holds reach the cavity.
  public void The_gate_pulls_a_hundred_units_a_tick_from_its_canal() {
    var rig = CastingCellScenes.RammedFull();
    for (int i = 0; i < 3; i++)
      rig.Interact(
        rig.PatternStack(
          "castgearblankpinion",
          capacity: 300,
          outputQuantity: 3
        )
      );

    rig.FeedOneTick(100, 1500f);

    Assert.Equal(100, rig.Cell.GetBehavior<BEBehaviorMoltenCell>()!.CellAmount);
  }

  #endregion

  #region Cold shut

  private static CastingCellScenes PouredWithStop(int idleTicks) {
    var rig = CastingCellScenes.RammedFull();
    rig.Interact(rig.PatternStack("plate"));
    rig.FeedOneTick(50, 1500f);
    for (int i = 0; i < idleTicks; i++)
      rig.Tick();
    rig.FeedOneTick(50, 1500f);
    return rig.CoolToHardened();
  }

  [Theory]
  [InlineData(7)]
  [InlineData(60)]
  // Fails when the window is not 6 s (60 s keeps the part) or the stop is read from the pool's latch.
  public void A_feed_stopped_over_six_seconds_scraps_the_piece_though_the_pour_resumes(
    int idleTicks
  ) {
    var rig = PouredWithStop(idleTicks);

    rig.InteractEmptyHanded();

    ItemStack scrap = Assert.Single(rig.Harvested);
    Assert.Equal(rig.ScrapCode, scrap.Collectible.Code.ToString());
    Assert.Equal(100 / 5, scrap.StackSize);
  }

  [Fact]
  // Fails when a stop of exactly the window scraps the piece.
  public void A_feed_stopped_for_six_seconds_keeps_the_part() {
    var rig = PouredWithStop(6);

    rig.InteractEmptyHanded();

    ItemStack part = Assert.Single(rig.Harvested);
    Assert.Equal(1, part.StackSize);
    Assert.NotEqual(rig.ScrapCode, part.Collectible.Code.ToString());
  }

  [Fact]
  // Fails when the stop is timed from the impression instead of from the first metal.
  public void A_wait_for_the_first_metal_does_not_count_as_a_stop() {
    var rig = CastingCellScenes.RammedFull();
    rig.Interact(rig.PatternStack("plate"));
    for (int i = 0; i < 20; i++)
      rig.Tick();

    rig.PourThroughLaunder(100, 1500f).CoolToHardened();
    rig.InteractEmptyHanded();

    ItemStack part = Assert.Single(rig.Harvested);
    Assert.NotEqual(rig.ScrapCode, part.Collectible.Code.ToString());
  }

  [Fact]
  // Fails when the cold shut is marked at harvest from the standing gap instead of when the feed resumes.
  public void A_full_cavity_stood_over_a_long_pause_keeps_its_part() {
    var rig = CastingCellScenes.RammedFull();
    rig.Interact(rig.PatternStack("plate"));
    rig.PourThroughLaunder(100, 1500f);
    for (int i = 0; i < 30; i++)
      rig.Tick();

    rig.CoolToHardened().InteractEmptyHanded();

    ItemStack part = Assert.Single(rig.Harvested);
    Assert.NotEqual(rig.ScrapCode, part.Collectible.Code.ToString());
  }

  [Fact]
  // Fails when the stop marks every piece instead of the one being filled, or the marked piece's units are lost.
  public void A_stop_scraps_only_the_piece_being_filled_of_three() {
    var rig = CastingCellScenes.RammedFull();
    for (int i = 0; i < 3; i++)
      rig.Interact(
        rig.PatternStack(
          "castgearblankpinion",
          capacity: 300,
          outputQuantity: 3
        )
      );
    rig.FeedOneTick(50, 1500f).FeedOneTick(50, 1500f);
    for (int i = 0; i < 8; i++)
      rig.Tick();
    rig.PourThroughLaunder(200, 1500f).CoolToHardened();

    rig.InteractEmptyHanded();

    Assert.Equal(
      2,
      Assert
        .Single(
          rig.Harvested,
          s => s.Collectible.Code.ToString() == "iiex:cast-castgearblankpinion"
        )
        .StackSize
    );
    Assert.Equal(
      100 / 5,
      Assert
        .Single(
          rig.Harvested,
          s => s.Collectible.Code.ToString() == rig.ScrapCode
        )
        .StackSize
    );
  }

  [Fact]
  // Fails when a stop part way through a piece marks the next piece instead of the one part filled.
  public void A_stop_part_way_through_a_piece_scraps_that_piece_of_three() {
    var rig = CastingCellScenes.RammedFull();
    for (int i = 0; i < 3; i++)
      rig.Interact(
        rig.PatternStack(
          "castgearblankpinion",
          capacity: 300,
          outputQuantity: 3
        )
      );
    rig.FeedOneTick(50, 1500f).FeedOneTick(50, 1500f).FeedOneTick(50, 1500f);
    for (int i = 0; i < 8; i++)
      rig.Tick();
    rig.PourThroughLaunder(100, 1500f).CoolToHardened();

    rig.InteractEmptyHanded();

    Assert.Equal(
      1,
      Assert
        .Single(
          rig.Harvested,
          s => s.Collectible.Code.ToString() == "iiex:cast-castgearblankpinion"
        )
        .StackSize
    );
    Assert.Equal(
      150 / 5,
      Assert
        .Single(
          rig.Harvested,
          s => s.Collectible.Code.ToString() == rig.ScrapCode
        )
        .StackSize
    );
  }

  [Fact]
  // Fails when a carried pour is not timed as a feed: ReceiveLiquidMetal does not note the metal it accepts.
  public void A_carried_pour_stopped_over_six_seconds_scraps_the_piece() {
    var rig = CastingCellScenes.RammedFull();
    rig.Interact(rig.PatternStack("plate"));
    rig.Cell.BeginFill(new Vec3d(0.65, 0.9, 0.7));
    PourCarried(rig, 50);
    for (int i = 0; i < 8; i++)
      rig.Tick();
    PourCarried(rig, 50);
    rig.CoolToHardened();

    rig.InteractEmptyHanded();

    ItemStack scrap = Assert.Single(rig.Harvested);
    Assert.Equal(rig.ScrapCode, scrap.Collectible.Code.ToString());
    Assert.Equal(100 / 5, scrap.StackSize);
  }

  private static void PourCarried(CastingCellScenes rig, int units) {
    int amount = units;
    rig.Cell.ReceiveLiquidMetal(
      MoltenMetal.CreateStack(rig.World.World, CastingCellScenes.Metal, 1500f)!,
      ref amount,
      1500f
    );
  }

  [Fact]
  // Fails when the cold-shut mark is not cleared by the shake-out and scraps the next cast.
  public void A_shake_out_clears_the_cold_shut_for_the_next_cast() {
    var rig = PouredWithStop(7);
    rig.InteractEmptyHanded();
    int spilled = rig.Harvested.Count;
    rig.Interact(rig.PatternStack("plate"));

    rig.PourThroughLaunder(100, 1500f).CoolToHardened();
    rig.InteractEmptyHanded();

    ItemStack part = Assert.Single(rig.Harvested.Skip(spilled));
    Assert.NotEqual(rig.ScrapCode, part.Collectible.Code.ToString());
  }

  [Fact]
  // Fails when the block info does not name the cold shut, or names it on a sound cast.
  public void The_block_info_names_a_cold_shut_only_on_a_cold_shut_cast() {
    var sound = PouredWithStop(0);
    var cold = PouredWithStop(7);

    var soundInfo = new System.Text.StringBuilder();
    sound.Cell.GetBlockInfo(sound.Player, soundInfo);
    var coldInfo = new System.Text.StringBuilder();
    cold.Cell.GetBlockInfo(cold.Player, coldInfo);

    Assert.DoesNotContain("sandstation-coldshut", soundInfo.ToString());
    Assert.Contains("sandstation-coldshut", coldInfo.ToString());
  }

  #endregion

  #region Short pour and misrun

  [Fact]
  // Fails when a short pour scraps the whole cast instead of yielding its full pieces.
  public void A_pour_of_two_and_a_half_pieces_yields_two_parts_and_half_a_piece_of_scrap() {
    var rig = CastingCellScenes.RammedFull();
    for (int i = 0; i < 3; i++)
      rig.Interact(
        rig.PatternStack(
          "castgearblankpinion",
          capacity: 300,
          outputQuantity: 3
        )
      );
    rig.Pour(250, 1500f).CoolToHardened();

    rig.InteractEmptyHanded();

    Assert.Equal(
      2,
      Assert
        .Single(
          rig.Harvested,
          s => s.Collectible.Code.ToString() == "iiex:cast-castgearblankpinion"
        )
        .StackSize
    );
    ItemStack scrap = Assert.Single(
      rig.Harvested,
      s => s.Collectible.Code.ToString() == rig.ScrapCode
    );
    Assert.Equal(50 / 5, scrap.StackSize);
  }

  [Fact]
  // Fails when the pour temperature is judged only on a full cavity (IsMisrun kept behind cavityFull).
  public void A_short_pour_below_the_pour_temperature_scraps_the_whole_cast() {
    var rig = CastingCellScenes.RammedFull();
    for (int i = 0; i < 3; i++)
      rig.Interact(
        rig.PatternStack(
          "castgearblankpinion",
          capacity: 300,
          outputQuantity: 3
        )
      );
    rig.PourThroughLaunder(250, 1000f).CoolToHardened();

    rig.InteractEmptyHanded();

    ItemStack scrap = Assert.Single(rig.Harvested);
    Assert.Equal(rig.ScrapCode, scrap.Collectible.Code.ToString());
    Assert.Equal(250 / 5, scrap.StackSize);
  }

  [Fact]
  // Fails when a misrun still yields the full pieces.
  public void A_misrun_scraps_the_whole_cast_of_a_multi_piece_pour() {
    var rig = CastingCellScenes.RammedFull();
    for (int i = 0; i < 3; i++)
      rig.Interact(
        rig.PatternStack(
          "castgearblankpinion",
          capacity: 300,
          outputQuantity: 3
        )
      );
    rig.PourUntilFull(1000f).CoolToHardened();

    rig.InteractEmptyHanded();

    ItemStack scrap = Assert.Single(rig.Harvested);
    Assert.Equal(rig.ScrapCode, scrap.Collectible.Code.ToString());
    Assert.Equal(300 / 5, scrap.StackSize);
  }

  [Fact]
  // Fails when the stock fills one piece at a time and a pair's short share yields a part.
  public void Four_pressed_billets_pour_as_two_pairs_and_the_last_pair_splits_a_short_pour() {
    var rig = CastingCellScenes.RammedFullLongFlask();
    for (int i = 0; i < 4; i++)
      rig.Interact(
        rig.PatternStack(
          "castbillets",
          size: "longflask",
          capacity: 1200,
          outputQuantity: 12,
          fill: "rows"
        )
      );
    rig.Pour(300, 1500f).CoolToHardened();

    rig.InteractEmptyHanded();

    Assert.Equal(
      2,
      Assert
        .Single(
          rig.Harvested,
          s => s.Collectible.Code.ToString() == "iiex:cast-castbillets"
        )
        .StackSize
    );
    Assert.Equal(
      100 / 5,
      Assert
        .Single(
          rig.Harvested,
          s => s.Collectible.Code.ToString() == rig.ScrapCode
        )
        .StackSize
    );
  }

  [Fact]
  // Fails when WearPattern is skipped on imprint: the pattern with one impression left stays in the hand.
  public void The_last_impression_consumes_the_pattern() {
    var rig = CastingCellScenes.RammedFull();
    ItemStack pattern = rig.PatternStack("plate");
    pattern.Attributes.SetInt("durability", 1);

    rig.Interact(pattern);

    Assert.True(rig.Cell.HasImpression);
    Assert.Null(rig.Held);
  }

  [Fact]
  // Fails when a creative player's press wears the pattern, or a worn-out pattern breaks without a sound.
  public void PatternCast_wear_spares_creative_and_a_break_is_heard() {
    var rig = CastingCellScenes.RammedFull();
    ItemStack pattern = rig.PatternStack("plate");
    pattern.Attributes.SetInt("durability", 1);
    rig.Player.WorldData.CurrentGameMode.Returns(EnumGameMode.Creative);
    rig.Interact(pattern);
    Assert.Same(pattern, rig.Held);
    Assert.Equal(1, pattern.Attributes.GetInt("durability"));

    var survival = CastingCellScenes.RammedFull();
    ItemStack worn = survival.PatternStack("plate");
    worn.Attributes.SetInt("durability", 1);
    survival.World.World.ClearReceivedCalls();
    survival.Interact(worn);

    Assert.Null(survival.Held);
    Assert.Contains(
      survival.World.World.ReceivedCalls(),
      c =>
        c.GetMethodInfo().Name == nameof(IWorldAccessor.PlaySoundAt)
        && c.GetArguments().Contains(HeldSounds.ToolBreak)
    );
    Assert.Contains(
      survival.World.World.ReceivedCalls(),
      c => c.GetMethodInfo().Name == nameof(IWorldAccessor.SpawnCubeParticles)
    );
  }

  [Fact]
  // Fails when WoodenPatternDurability is left at 24: the pattern breaks at press 24, before the 239th.
  public void A_wooden_pattern_has_one_press_left_after_239() {
    var rig = CastingCellScenes.RammedFullLongFlask();
    ItemStack pattern = rig.PatternStack(
      "castbillets",
      size: "longflask",
      capacity: 1200,
      outputQuantity: 12,
      fill: "rows"
    );
    pattern.Collectible.Durability =
      PatternItemDefinitions.WoodenPatternDurability;
    for (int pour = 0; pour < 19; pour++) {
      for (int press = 0; press < 12; press++)
        rig.Interact(pattern);
      rig.Pour(1200, 1500f).CoolToHardened();
      rig.InteractEmptyHanded();
    }
    for (int press = 0; press < 11; press++)
      rig.Interact(pattern);

    Assert.Equal(1, pattern.Collectible.GetRemainingDurability(pattern));
  }

  #endregion

  #region Pour and shake-out

  [Fact]
  public void A_cast_poured_hot_and_shaken_out_cold_yields_the_part() {
    // The misrun rule reads the pour temperature, not the live cast temperature.
    var rig = CastingCellScenes.RammedFull();
    rig.Interact(rig.PatternStack("plate"));
    rig.PourUntilFull(1500f).CoolToHardened();

    rig.InteractEmptyHanded();

    ItemStack part = Assert.Single(rig.Harvested);
    Assert.Equal("iiex:cast-plate", part.Collectible.Code.ToString());
    Assert.False(rig.Cell.HasImpression); // shake-out wrecks the impression
  }

  // Fails when Harvest's side check is dropped and the client shakes the cast out itself.
  [Fact]
  public void A_client_shake_out_is_answered_and_left_to_the_server() {
    var rig = CastingCellScenes.RammedFull();
    rig.Interact(rig.PatternStack("plate"));
    rig.PourUntilFull(1500f).CoolToHardened();
    rig.Cell.Api = rig.World.ClientApi;

    Assert.True(rig.InteractEmptyHanded());

    Assert.Empty(rig.Harvested);
    Assert.True(rig.Cell.HasImpression);
  }

  [Fact]
  public void A_cast_poured_below_the_pour_minimum_is_a_misrun() {
    // The fixture's metal is liquid at 1000 C; the cavity still fills.
    var rig = CastingCellScenes.RammedFull();
    rig.Interact(rig.PatternStack("plate", capacity: 100));
    rig.PourUntilFull(1000f).CoolToHardened();

    rig.InteractEmptyHanded();

    ItemStack scrap = Assert.Single(rig.Harvested);
    Assert.Equal(rig.ScrapCode, scrap.Collectible.Code.ToString());
    Assert.Equal(100 / 5, scrap.StackSize); // every unit poured comes back, five to a bit
  }

  [Fact]
  public void A_cell_saved_without_a_pour_temperature_still_yields_its_part() {
    // An unknown pour is not a misrun.
    var rig = CastingCellScenes.RammedFull();
    rig.Interact(rig.PatternStack("plate"));
    rig.PourUntilFull(1500f);

    var tree = new TreeAttribute();
    rig.Cell.ToTreeAttributes(tree);
    Assert.True(tree.HasAttribute("cc_filltemp")); // a filled cell keeps its pour
    tree.RemoveAttribute("cc_filltemp");
    rig.Cell.FromTreeAttributes(tree, rig.World.World);

    rig.CoolToHardened().InteractEmptyHanded();

    ItemStack part = Assert.Single(rig.Harvested);
    Assert.Equal("iiex:cast-plate", part.Collectible.Code.ToString());
  }

  #endregion

  // Fails when a station entity derives from another station's entity instead of the base.
  [Theory]
  [InlineData(typeof(BlockEntitySandCastingLongFlask))]
  [InlineData(typeof(BlockEntitySandCastingFloorFlask))]
  public void Each_station_entity_derives_from_the_cell_base(
    System.Type station
  ) => Assert.Equal(typeof(BlockEntitySandCastingCell), station.BaseType);
}
