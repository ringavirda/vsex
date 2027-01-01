using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.BeddingFloor;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// Pins <c>iiex:furnace-chargepile</c> as a read-only window onto a shaft column's charge.
/// </summary>
public class ChargePileTests {
  #region Harness

  private const string Coke = "game:coke";

  /// <summary>The shaft's second fuel; carries half a coke band's carbon.</summary>
  private const string Charcoal = "game:charcoal";

  private const string BurdenCode = "iiex:burden";

  private static readonly BurdenMix Fluxed = new(70f, 10f, 20f);

  private static readonly BlockPos Anchor = new(0, 16, 0);

  /// <summary>The skew shaft: x in {-1, 0}, z in {-1, 0, 1}, y 2..4, with an extra brick at
  /// (2,2,0) outside the shaft box.</summary>
  private static ExBlockDef SkewShaftDef() =>
    ShaftBoxDef(
      new Vec3i(-1, 2, -1),
      new Vec3i(0, 4, 1),
      brick: new Vec3i(2, 2, 0)
    );

  /// <summary>Cold furnace that counts <c>OnStructureLost</c> calls.</summary>
  private sealed class WatchfulFurnace : BlockEntityBlastFurnaceCold {
    public int StructureLosses;

    protected override void OnStructureLost() {
      StructureLosses++;
      base.OnStructureLost();
    }
  }

  /// <summary>The skew shaft's floor.</summary>
  private const int SkewFloorY = 2;

  private static readonly (int X, int Z)[] SkewColumns =
  [
    (-1, -1),
    (-1, 0),
    (-1, 1),
    (0, -1),
    (0, 0),
    (0, 1),
  ];

  /// <summary>A built furnace with charge piles standing in its shaft.</summary>
  private sealed class PileRig {
    public required TestWorld World { get; init; }
    public required BlockEntityBlastFurnaceCold Core { get; init; }
    public required StructureRig Structure { get; init; }
    public required BlockChargePile PileBlock { get; init; }

    private int _nextBe = 900;

    /// <summary>Places a charge pile at a structure-local cell, in world coordinates for the
    /// current facing.</summary>
    public BlockEntityChargePile Pile(int localX, int localY, int localZ) {
      BlockPos pos = Structure.Cell(localX, localY, localZ);
      var be = new BlockEntityChargePile();
      World.Place(pos, PileBlock, be);
      World.Attach(be);
      be.Pos = pos.Copy();
      _nextBe++;
      return be;
    }

    public BlockPos Cell(int x, int y, int z) => Structure.Cell(x, y, z);
  }

  private static PileRig Skew(string side = "north") =>
    Build(new BlockEntityBlastFurnaceCold(), side, SkewShaftDef());

  private static PileRig Shipped(string side = "north") =>
    Build(new BlockEntityBlastFurnaceCold(), side);

  /// <summary>The shipped furnace with a loss counter: <see cref="WatchfulFurnace"/> in a rig.</summary>
  private static (PileRig rig, WatchfulFurnace core) Watchful() {
    var core = new WatchfulFurnace();
    return (Build(core, "north"), core);
  }

  /// <summary>Stands <paramref name="def"/>'s footprint around <paramref name="core"/> at
  /// <paramref name="side"/> and lets it complete.</summary>
  private static PileRig Build(
    BlockEntityBlastFurnaceCold core,
    string side,
    ExBlockDef? def = null
  ) {
    var world = new TestWorld();
    world.World.Side.Returns(EnumAppSide.Server);
    world.RegisterItem(BurdenCode);
    world.RegisterItem(Coke);
    world.RegisterItem(Charcoal);

    core.Pos = Anchor.Copy();
    // SideToken converts the theory's "west" spelling to the block code's "w".
    string token = SideToken(side);
    core.Block = TestBlocks.Configure(
      new Block(),
      $"iiex:furnace-coldblasthearth-{token}",
      1,
      ("side", token)
    );
    world.Place(Anchor, core.Block, core);
    world.Attach(core);
    FurnaceLayoutRig.BandHearth(core);

    int angle = AngleFromSide(side);
    StructureRig structure = StructureRig.Around(
      world,
      core,
      def ?? BlockColdBlastHearth.Definitions("iiex").Single(),
      angle
    );

    // The top part is oriented per facing; StructureRig.Raise rotates the wanted code to match.
    structure.Complete();

    var pileBlock = TestBlocks.Configure(
      new BlockChargePile(),
      "iiex:furnace-chargepile",
      7777,
      ("dummy", "x")
    );
    // OnBlockBroken dereferences `api` for break particles; assign the test world's here.
    ReflectionHelpers.SetField(pileBlock, "api", world.Api);
    pileBlock.Resistance = (float)
      BlockChargePile.Definitions("iiex").First().ToJson()["resistance"]!;

    return new PileRig {
      World = world,
      Core = core,
      Structure = structure,
      PileBlock = pileBlock,
    };
  }

  /// <summary>A pile standing on its own, with no furnace anywhere near it.</summary>
  private static BlockEntityChargePile Orphan(
    out TestWorld world,
    out BlockPos pos
  ) {
    world = new TestWorld();
    world.World.Side.Returns(EnumAppSide.Server);
    pos = new BlockPos(0, 16, 0);
    var block = TestBlocks.Configure(
      new BlockChargePile(),
      "iiex:furnace-chargepile",
      7777,
      ("dummy", "x")
    );
    ReflectionHelpers.SetField(block, "api", world.Api);
    var be = new BlockEntityChargePile { Pos = pos.Copy() };
    world.Place(pos, block, be);
    world.Attach(be);
    return be;
  }

  private static IPlayer EmptyHandedPlayer() => PlayerHolding(null);

  /// <summary>A player whose active slot holds <paramref name="tool"/> (a tool of the given kind), or
  /// nothing when null.</summary>
  private static IPlayer PlayerHolding(EnumTool? tool) {
    var player = Substitute.For<IPlayer>();
    var entity = Substitute.For<EntityPlayer>();
    ItemSlot slot =
      tool == null
        ? new DummySlot()
        : new DummySlot(
          new ItemStack(
            new Item {
              Code = new AssetLocation("game:tool"),
              Tool = tool,
              Durability = 100,
              DamagedBy = [EnumItemDamageSource.BlockBreaking],
            }
          )
        );
    entity.RightHandItemSlot.Returns(slot);
    entity.WatchedAttributes.SetString("playerUID", "test");
    player.Entity.Returns(entity);
    player.InventoryManager.ActiveHotbarSlot.Returns(slot);
    return player;
  }

  private static IPlayer ShovelPlayer() => PlayerHolding(EnumTool.Shovel);

  private static string[] Materials(IReadOnlyList<ChargeBandRun> runs) =>
    [.. runs.Select(r => r.Material)];

  private static int[] BandCounts(IReadOnlyList<ChargeBandRun> runs) =>
    [.. runs.Select(r => r.Bands)];

  #endregion

  #region Column resolution

  [Theory]
  [InlineData("north")]
  [InlineData("south")]
  [InlineData("east")]
  [InlineData("west")]
  public void A_pile_resolves_the_structure_local_column_it_stands_over_at_any_facing(
    string side
  ) {
    PileRig rig = Skew(side);

    // Reference equality against the core's column for a named key is the assertion.
    BlockEntityChargePile far = rig.Pile(-1, 3, 1);
    BlockEntityChargePile near = rig.Pile(0, 2, -1);

    Assert.Same(rig.Core.ChargeColumnAt(-1, 1), far.Window.column);
    Assert.Same(rig.Core.ChargeColumnAt(0, -1), near.Window.column);
    // Distinct columns.
    Assert.NotSame(far.Window.column, near.Window.column);

    // blockIndex is measured from the shaft floor, not the anchor or world coordinates.
    Assert.Equal(1, far.Window.blockIndex);
    Assert.Equal(0, near.Window.blockIndex);
  }

  [Fact]
  public void The_same_local_column_is_a_different_world_cell_at_every_facing() {
    var cells = new List<BlockPos>();
    foreach (string side in new[] { "north", "east", "south", "west" }) {
      PileRig rig = Skew(side);
      BlockPos pos = rig.Cell(-1, 3, 1);
      Vec3i rotated = ExOrientation.RotateOffset(
        new Vec3i(-1, 3, 1),
        AngleFromSide(side)
      );
      Assert.Equal(
        new BlockPos(
          Anchor.X + rotated.X,
          Anchor.Y + rotated.Y,
          Anchor.Z + rotated.Z,
          Anchor.dimension
        ),
        pos
      );
      cells.Add(pos);
    }

    Assert.Equal(4, cells.Distinct().Count());
  }

  [Theory]
  [InlineData("north")]
  [InlineData("south")]
  [InlineData("east")]
  [InlineData("west")]
  public void Every_column_of_the_skew_shaft_is_reachable_from_the_cell_it_stands_on(
    string side
  ) {
    PileRig rig = Skew(side);

    // Round trip: place at the world cell for the key, the pile must name that key back.
    foreach (var (x, z) in SkewColumns) {
      BlockEntityChargePile pile = rig.Pile(x, SkewFloorY, z);

      // Assert.Same is ReferenceEquals; NotNull guards against both sides being null.
      Assert.NotNull(pile.Window.column);
      Assert.Same(rig.Core.ChargeColumnAt(x, z), pile.Window.column);
    }

    Assert.Equal(6, SkewColumns.Length); // the loop cannot pass by running zero times
  }

  // Fails when a shaft pile stops printing the furnace's shaft readout, or an orphan stops saying it has no furnace.
  [Fact]
  public void A_pile_prints_the_shaft_readout_and_an_orphan_the_missing_furnace() {
    PileRig rig = Skew();
    BlockEntityChargePile pile = rig.Pile(0, SkewFloorY, 0);
    ReflectionHelpers.SetField(rig.Core, "_cachedRejectedCount", 50);
    var sb = new System.Text.StringBuilder();
    pile.GetBlockInfo(null!, sb);
    Assert.True(pile.BelongsToFurnace);
    Assert.Contains("iiex:bf-info-wrongburden", sb.ToString());
    Assert.DoesNotContain("furnacepart-nofurnace", sb.ToString());

    BlockEntityChargePile orphan = Orphan(out _, out _);
    var lone = new System.Text.StringBuilder();
    orphan.GetBlockInfo(null!, lone);
    Assert.Contains("iiex:furnacepart-nofurnace", lone.ToString());
  }

  [Fact]
  public void A_pile_with_no_furnace_draws_nothing_and_refuses_to_be_read_as_a_window() {
    BlockEntityChargePile pile = Orphan(out TestWorld world, out BlockPos pos);

    Assert.Null(pile.Window.column);
    Assert.Equal(-1, pile.Window.blockIndex);
    Assert.False(pile.BelongsToFurnace);
    Assert.Empty(pile.Bands);
    Assert.Equal(0f, pile.FillHeight);
    Assert.Null(pile.TryDig());
    Assert.Empty(pile.Block.GetCollisionBoxes(world.Accessor, pos));
  }

  [Fact]
  public void A_pile_inside_the_furnace_but_outside_the_shaft_box_draws_nothing() {
    PileRig rig = Skew();
    // A brick cell the core owns, outside the shaft box.
    BlockEntityChargePile pile = rig.Pile(2, 2, 0);

    Assert.NotNull(pile.ResolveOwningAnchor());
    Assert.Null(pile.Window.column);
    Assert.False(pile.BelongsToFurnace);
    Assert.Empty(pile.Bands);
    Assert.Equal(0f, pile.FillHeight);
  }

  /// <summary>blockIndex is measured from each column's own lowest chargeable cell, not the
  /// shaft box.</summary>
  [Fact]
  public void A_pile_indexes_its_column_from_that_columns_own_floor() {
    PileRig rig = Build(
      new BlockEntityBlastFurnaceCold(),
      "north",
      SteppedShaftDef()
    );

    // Deep column: floor y=1, y=3 is block 2.
    BlockEntityChargePile deep = rig.Pile(0, 1, 0);
    // Stepped column: floor y=2, y=3 is block 1.
    BlockEntityChargePile stepped = rig.Pile(0, 3, 1);

    Assert.Same(rig.Core.ChargeColumnAt(0, 0), deep.Window.column);
    Assert.Equal(0, deep.Window.blockIndex);
    Assert.Same(rig.Core.ChargeColumnAt(0, 1), stepped.Window.column);
    Assert.Equal(1, stepped.Window.blockIndex);

    // The stepped column's own floor is its block 0, where the box would make it 1.
    Assert.Equal(0, rig.Pile(0, 2, 1).Window.blockIndex);
    Assert.Equal(2, rig.Pile(0, 3, 0).Window.blockIndex);
  }

  #endregion

  #region The pile's own code

  [Fact]
  public void PileCode_is_the_code_the_definition_actually_renders() {
    // PileCode is the code SetBlock materialises with, code `furnace` variant `type=chargepile`.
    ExBlockDef def = BlockChargePile.Definitions("iiex").Single();

    string rendered =
      $"{def.Domain}:{def.Code}-"
      + string.Join(
        "-",
        ((JArray)def.ToJson()["variantgroups"]!).Select(g =>
          (string)((JArray)g["states"]!)[0]!
        )
      );

    Assert.Equal(rendered, BlockChargePile.PileCode.ToShortString());
    // Cross-checked against the generated table.
    Assert.Equal(
      IiexBlocks.FurnaceChargepile.Any,
      BlockChargePile.PileCode.ToShortString()
    );
  }

  #endregion

  #region The shaft legend

  /// <summary>Every chargeable cell of the shipped cold shaft, read off its drawing.</summary>
  private static IEnumerable<Vec3i> ShippedShaftCells() =>
    FurnaceLayoutRig.ChargeCells(
      FurnaceLayoutRig.LayoutOf(
        BlockColdBlastHearth.Definitions("iiex").Single()
      ),
      FurnaceLayoutRig.ShaftGlyph
    );

  [Fact]
  public void A_charged_shaft_does_not_take_the_furnace_out_of_completion() {
    var (rig, core) = Watchful();
    Assert.True(
      core.StructureComplete,
      "the furnace must be built before it is charged"
    );

    // The whole shaft materialised at once.
    var cells = ShippedShaftCells().ToList();
    Assert.Equal(41, cells.Count); // the loop cannot pass by running zero times
    foreach (Vec3i cell in cells)
      rig.Pile(cell.X, cell.Y, cell.Z);

    // The monitor tick is the production one; nothing here forces the completion flag either way.
    rig.World.AdvanceBlockEntityTime(3000);
    rig.World.AdvanceBlockEntityTime(3000);

    Assert.True(
      core.StructureComplete,
      "a charged furnace went incomplete: the shaft legend does not accept iiex:furnace-chargepile."
        + rig.Structure.MissingReport
    );
    // OnStructureLost on a lit furnace calls Extinguish().
    Assert.Equal(0, core.StructureLosses);
    Assert.Equal(0, rig.Structure.Missing);
  }

  [Fact]
  public void The_shaft_legend_still_accepts_an_open_shaft_and_a_vanilla_coal_pile() {
    // Air is an uncharged shaft; game:coalpile is what the tunnel door materialises.
    var wanted = new AssetLocation(FurnaceLayoutRig.ShaftGlyph);
    Assert.True(WildcardUtil.Match(wanted, new AssetLocation("game:air")));
    Assert.True(WildcardUtil.Match(wanted, new AssetLocation("game:coalpile")));
    Assert.True(
      WildcardUtil.Match(wanted, new AssetLocation("iiex:furnace-chargepile"))
    );
    // And it is still a shaft legend, not a wildcard that accepts the wall it is cut into.
    Assert.False(
      WildcardUtil.Match(
        wanted,
        new AssetLocation("game:refractorybricks-good-tier1")
      )
    );
  }

  #endregion

  #region Bands

  // Band counts below are literal at 8 units a band.

  [Fact]
  public void A_column_of_known_segments_draws_the_expected_runs_in_each_of_its_blocks() {
    PileRig rig = Skew();
    ChargeColumn column = rig.Core.ChargeColumnAt(-1, 1)!;
    column.Push(Coke, 25, 1180f, default);
    column.Push(BurdenCode, 25, 1140f, Fluxed);

    BlockEntityChargePile lower = rig.Pile(-1, 2, 1);
    BlockEntityChargePile upper = rig.Pile(-1, 3, 1);

    // 8 units per band; band 12 is the coke/burden tie.
    Assert.Equal([Coke, BurdenCode], Materials(lower.Bands));
    Assert.Equal([13, 3], BandCounts(lower.Bands));
    Assert.Equal([BurdenCode], Materials(upper.Bands));
    Assert.Equal([9], BandCounts(upper.Bands));

    // The mix rides the run, not just the material.
    Assert.Equal(Fluxed, upper.Bands[0].Mix);
    Assert.Equal(default, lower.Bands[0].Mix);
  }

  [Fact]
  public void A_course_straddling_a_block_boundary_draws_as_one_continuous_stripe() {
    PileRig rig = Skew();
    ChargeColumn column = rig.Core.ChargeColumnAt(-1, 1)!;
    column.Push(Coke, 25, 1180f, default);
    column.Push(BurdenCode, 25, 1140f, Fluxed);

    IReadOnlyList<ChargeBandRun> lower = rig.Pile(-1, 2, 1).Bands;
    IReadOnlyList<ChargeBandRun> upper = rig.Pile(-1, 3, 1).Bands;

    // The burden course does not restart at the block boundary.
    Assert.Equal(lower[^1].Material, upper[0].Material);
    Assert.Equal(lower[^1].Mix, upper[0].Mix);

    // Guard: the lower block changes material inside itself, ruling out a single-material column.
    Assert.NotEqual(lower[0].Material, lower[^1].Material);
    Assert.Equal(2, lower.Count);

    // Continuous in geometry: lower slab ends at ceiling, upper slab starts at floor.
    List<BlockChargePile.ChargeBandSlab> lowerSlabs = BlockChargePile.SlabsOf(
      lower
    );
    List<BlockChargePile.ChargeBandSlab> upperSlabs = BlockChargePile.SlabsOf(
      upper
    );
    Assert.Equal(1f, lowerSlabs[^1].ToY);
    Assert.Equal(0f, upperSlabs[0].FromY);
  }

  [Fact]
  public void A_course_that_snapped_to_the_block_boundary_would_look_different() {
    PileRig rig = Skew();
    ChargeColumn column = rig.Core.ChargeColumnAt(-1, 1)!;
    column.Push(Coke, 32, 1180f, default); // exactly 16 bands = one ore block
    column.Push(BurdenCode, 16, 1140f, Fluxed);

    IReadOnlyList<ChargeBandRun> lower = rig.Pile(-1, 2, 1).Bands;
    IReadOnlyList<ChargeBandRun> upper = rig.Pile(-1, 3, 1).Bands;

    Assert.Equal([Coke], Materials(lower));
    Assert.Equal([16], BandCounts(lower));
    Assert.Equal([BurdenCode], Materials(upper));
    Assert.Equal([8], BandCounts(upper));
    Assert.NotEqual(lower[^1].Material, upper[0].Material);
  }

  [Fact]
  public void An_empty_column_draws_nothing_and_a_full_block_draws_sixteen_bands() {
    PileRig rig = Skew();
    BlockEntityChargePile pile = rig.Pile(-1, 2, 1);

    Assert.Empty(pile.Bands);
    Assert.Equal(0f, pile.FillHeight);
    Assert.Empty(BlockChargePile.SlabsOf(pile.Bands));

    // 32 items at 2 items a band is exactly one block's 16 bands.
    rig.Core.ChargeColumnAt(-1, 1)!.Push(Coke, 32, 1180f, default);

    Assert.Equal(16, pile.Bands.Sum(r => r.Bands));
    Assert.Equal(1f, pile.FillHeight);
  }

  [Fact]
  public void A_part_filled_block_stands_only_as_high_as_its_bands() {
    PileRig rig = Skew();
    BlockEntityChargePile pile = rig.Pile(-1, 2, 1);
    // 8 items is 4 bands - a quarter of the block.
    rig.Core.ChargeColumnAt(-1, 1)!.Push(Coke, 8, 1180f, default);

    Assert.Equal(4, pile.Bands.Sum(r => r.Bands));
    Assert.Equal(0.25f, pile.FillHeight);

    Cuboidf[] collision = pile.Block.GetCollisionBoxes(
      rig.World.Accessor,
      pile.Pos
    );
    Assert.Single(collision);
    Assert.Equal(0.25f, collision[0].Y2);
  }

  // Fails when a column read that throws reaches the physics caller (mutant: BoxesAt reads FillHeight without
  // ControlBoxes.Guarded). The broken column stands in for one the main thread shrinks mid-read.
  [Fact]
  public void A_column_read_that_throws_answers_the_last_snapshot_height() {
    PileRig rig = Skew();
    BlockEntityChargePile pile = rig.Pile(-1, 2, 1);
    ChargeColumn column = rig.Core.ChargeColumnAt(-1, 1)!;
    column.Push(Coke, 8, 1180f, default);
    pile.OnColumnChanged();

    typeof(ChargeColumn)
      .GetField(
        "_segments",
        System.Reflection.BindingFlags.Instance
          | System.Reflection.BindingFlags.NonPublic
      )!
      .SetValue(column, null);

    // The box guard writes to ExDefinitions.Logger, which other tests leave set; the read takes a logger of
    // its own.
    ILogger? before = ExDefinitions.Logger;
    var logger = new RecordingLogger();
    logger.Expect(EnumLogType.Error, "stand-in boxes answer");
    ExDefinitions.Logger = logger;
    Cuboidf[] collision;
    try {
      collision = pile.Block.GetCollisionBoxes(rig.World.Accessor, pile.Pos);
    } finally {
      ExDefinitions.Logger = before;
    }
    Assert.Equal(0.25f, Assert.Single(collision).Y2);
  }

  [Fact]
  public void Slabs_stack_without_gaps_and_end_at_the_fill_height() {
    // The mesh contract: three runs tile, in order, from the block floor to the fill height.
    var runs = new List<ChargeBandRun>
    {
      new(Coke, default, 3),
      new(BurdenCode, Fluxed, 9),
      new(Coke, default, 4),
    };

    List<BlockChargePile.ChargeBandSlab> slabs = BlockChargePile.SlabsOf(runs);

    Assert.Equal(3, slabs.Count);
    Assert.Equal(0f, slabs[0].FromY);
    for (int i = 1; i < slabs.Count; i++)
      Assert.Equal(slabs[i - 1].ToY, slabs[i].FromY);
    Assert.Equal(BlockChargePile.HeightOf(runs), slabs[^1].ToY);
    Assert.Equal(1f, slabs[^1].ToY); // 3 + 9 + 4 = 16 bands

    // Each run keeps its own material and mix.
    Assert.Equal(
      BlockChargePile.CokeElement,
      BlockChargePile.ElementOf(slabs[0].Material)
    );
    Assert.Equal(
      BlockChargePile.BurdenElement,
      BlockChargePile.ElementOf(slabs[1].Material)
    );
    Assert.Equal(Fluxed, slabs[1].Mix);
  }

  [Fact]
  public void A_run_list_taller_than_the_block_is_clipped_at_its_ceiling() {
    // The mesh must not draw outside its own cell.
    var runs = new List<ChargeBandRun>
    {
      new(Coke, default, 12),
      new(BurdenCode, Fluxed, 12),
    };

    Assert.Equal(1f, BlockChargePile.HeightOf(runs));
    Assert.Equal(1f, BlockChargePile.SlabsOf(runs)[^1].ToY);
    Assert.Equal(2, BlockChargePile.SlabsOf(runs).Count);
  }

  [Theory]
  [InlineData("iiex:burden", "Burden")]
  [InlineData("iiex:remeltburden", "Burden")]
  [InlineData("game:coke", "Coke")]
  // A charcoal band is half a coke band's carbon.
  [InlineData("game:charcoal", "Charcoal")]
  [InlineData("burden", "Burden")]
  // Coal and the cupola's scrap and pig draw as their own materials.
  [InlineData("game:ore-bituminouscoal", "Coal")]
  [InlineData("game:metalbit-iron", "Scrap")]
  [InlineData("iiex:metalchunk-pigiron", "Scrap")]
  [InlineData("iiex:metallump-decarburizediron", "Scrap")]
  [InlineData("iiex:anvilkey", "Scrap")]
  // An unknown material still draws - as coke, the metallurgical default.
  [InlineData("game:peat", "Coke")]
  [InlineData("", "Coke")]
  [InlineData(null, "Coke")]
  public void Every_material_draws_some_stripe(string? material, string element) {
    // Total: every material draws some stripe, none draw nothing.
    Assert.Equal(element, BlockChargePile.ElementOf(material));
  }

  // Fails when the charcoal stripe is chosen by the code's letters instead of its fuel bed data.
  [Fact]
  public void A_foreign_fuel_that_burns_as_charcoal_draws_as_charcoal() {
    FuelBedRegistry.Register(
      "othermod:biochar",
      new FuelBedData(FuelKind.Charcoal, null, null)
    );

    Assert.Equal("Charcoal", BlockChargePile.ElementOf("othermod:biochar"));
  }

  [Fact]
  public void Coke_and_charcoal_are_told_apart_all_the_way_to_the_mesh_cache_key() {
    // The table above pins the element each code maps to; this pins that the two fuels differ.
    Assert.NotEqual(
      BlockChargePile.ElementOf(Coke),
      BlockChargePile.ElementOf(Charcoal)
    );
    Assert.NotEqual(
      BlockChargePile.ElementOf(Charcoal),
      BlockChargePile.ElementOf(BurdenCode)
    );

    // The tesselation cache keys on the element alone ("chargepile-" + ElementOf).
    // Read off the shipped asset staged next to the test binary.
    string file = Path.Combine(
      AppContext.BaseDirectory,
      "assets",
      "iiex",
      "shapes",
      "furnace",
      "chargepile.json"
    );
    Assert.True(File.Exists(file), $"shape asset not found: {file}");
    var shape = JObject.Parse(File.ReadAllText(file));
    string[] elements = [.. shape["elements"]!.Select(e => (string)e["name"]!)];
    Assert.Contains(BlockChargePile.CokeElement, elements);
    Assert.Contains(BlockChargePile.CharcoalElement, elements);
    Assert.Contains(BlockChargePile.BurdenElement, elements);
    Assert.Contains(BlockChargePile.KilnChargeElement, elements);
    Assert.Contains(BlockChargePile.RoastedOreElement, elements);
    Assert.Contains(BlockChargePile.ClinkerElement, elements);
    Assert.Contains(BlockChargePile.FlintElement, elements);
    Assert.Contains(BlockChargePile.CalcinedFlintElement, elements);
    // Every element the classifier can name draws from its own texture key; coal and scrap are drawn but not yet named.
    Assert.Equal(
      10,
      shape["elements"]!
        .Select(e => (string)e["faces"]!["north"]!["texture"]!)
        .Distinct()
        .Count()
    );
  }

  #endregion

  #region Selection and collision

  // A pile that draws nothing still keeps a one-band selection box.

  [Fact]
  public void An_orphan_keeps_a_selection_box_to_be_clicked_out_with() {
    BlockEntityChargePile pile = Orphan(out TestWorld world, out BlockPos pos);

    Cuboidf[] selection = pile.Block.GetSelectionBoxes(world.Accessor, pos);

    // One band tall: not the full cube.
    Assert.Single(selection);
    Assert.Equal(BlockChargePile.BandHeight, selection[0].Y2);
    // An orphan has no collision box.
    Assert.Empty(pile.Block.GetCollisionBoxes(world.Accessor, pos));
  }

  [Fact]
  public void An_empty_furnace_owned_pile_is_still_clickable() {
    // A real but empty column stays clickable.
    PileRig rig = Skew();
    BlockEntityChargePile pile = rig.Pile(-1, 2, 1);

    Assert.Empty(pile.Bands);
    Assert.Single(pile.Block.GetSelectionBoxes(rig.World.Accessor, pile.Pos));
    Assert.Empty(pile.Block.GetCollisionBoxes(rig.World.Accessor, pile.Pos));
  }

  [Fact]
  public void A_furnace_owned_piles_selection_box_follows_its_fill_height() {
    PileRig rig = Skew();
    BlockEntityChargePile pile = rig.Pile(-1, 2, 1);
    // 96 u at 8 u a band is 12 bands.
    rig.Core.ChargeColumnAt(-1, 1)!.Push(Coke, 24, 1180f, default);

    Cuboidf[] selection = pile.Block.GetSelectionBoxes(
      rig.World.Accessor,
      pile.Pos
    );

    Assert.Single(selection);
    Assert.Equal(0.75f, selection[0].Y2);
    // Selection, collision and fill height are the same number.
    Assert.Equal(pile.FillHeight, selection[0].Y2);
    Assert.Equal(
      selection[0].Y2,
      pile.Block.GetCollisionBoxes(rig.World.Accessor, pile.Pos)[0].Y2
    );
  }

  #endregion

  #region The render snapshot

  // OnTesselation runs on the tesselation thread and may read the snapshot only.

  [Fact]
  public void The_mesh_reads_a_snapshot_that_a_column_change_alone_does_not_move() {
    PileRig rig = Skew();
    BlockEntityChargePile pile = rig.Pile(-1, 2, 1);
    rig.World.Initialize(pile);
    Assert.Empty(pile.RenderSlabs);

    // The column changes behind the pile's back.
    rig.Core.ChargeColumnAt(-1, 1)!.Push(Coke, 24, 1180f, default);

    // The live read moved.
    Assert.Equal(12, pile.Bands.Sum(r => r.Bands));
    // The snapshot did not move.
    Assert.Empty(pile.RenderSlabs);
  }

  [Fact]
  public void OnColumnChanged_republishes_the_snapshot_and_syncs_the_block_entity() {
    PileRig rig = Skew();
    BlockEntityChargePile pile = rig.Pile(-1, 2, 1);
    rig.World.Initialize(pile);
    rig.Core.ChargeColumnAt(-1, 1)!.Push(Coke, 24, 1180f, default);
    rig.Core.ChargeColumnAt(-1, 1)!.Push(BurdenCode, 8, 1140f, Fluxed);

    pile.OnColumnChanged();

    // Republished and equal to the current geometry, both stripes in order.
    Assert.Equal(
      BlockChargePile.SlabsOf(pile.Bands),
      pile.RenderSlabs.Select(s => s with { Band = 0 })
    );
    Assert.Equal(
      [BlockChargePile.CokeElement, BlockChargePile.BurdenElement],
      pile.RenderSlabs.Select(s => BlockChargePile.ElementOf(s.Material))
    );
    // The sync tells the client to re-tesselate.
    rig.World.Accessor.Received().MarkBlockEntityDirty(pile.Pos);
  }

  // Fails when the pile's relight drops the removal of the last lit light: an emptied pile stays lit.
  [Fact]
  public void A_pile_that_empties_removes_the_light_it_last_showed() {
    PileRig rig = Skew();
    BlockEntityChargePile pile = rig.Pile(-1, 2, 1);
    rig.World.Initialize(pile);
    ChargeColumn column = rig.Core.ChargeColumnAt(-1, 1)!;
    column.Push(Coke, 24, 1180f, default);
    pile.OnColumnChanged();
    byte lit = pile.GlowLightLevel;
    Assert.True(lit > 0);
    rig.World.Accessor.ClearReceivedCalls();

    column.Take(column.TotalUnits);
    pile.OnColumnChanged();
    rig.World.AdvanceHours(GlowHold.Hours + 0.01);
    pile.OnColumnChanged();

    Assert.Equal(0, pile.GlowLightLevel);
    Assert.Equal(0, pile.LitGlow);
    GlowRelightTests.ReceivedRemoval(rig.World.Accessor, lit, pile.Pos);
  }

  // Fails when Initialize leaves the last glow at 0: a pile loaded hot never takes its light out when it empties.
  [Fact]
  public void A_pile_loaded_hot_removes_its_loaded_light_when_it_empties() {
    PileRig rig = Skew();
    BlockEntityChargePile pile = rig.Pile(-1, 2, 1);
    ChargeColumn column = rig.Core.ChargeColumnAt(-1, 1)!;
    column.Push(Coke, 24, 1180f, default);
    pile.OnColumnChanged();
    byte lit = pile.GlowLightLevel;
    Assert.True(lit > 0);
    ReflectionHelpers.SetField(pile, "_lastGlow", (byte)0);
    rig.World.Initialize(pile);
    rig.World.Accessor.ClearReceivedCalls();

    column.Take(column.TotalUnits);
    pile.OnColumnChanged();
    rig.World.AdvanceHours(GlowHold.Hours + 0.01);
    pile.OnColumnChanged();

    Assert.Equal(0, pile.GlowLightLevel);
    Assert.Equal(0, pile.LitGlow);
    GlowRelightTests.ReceivedRemoval(rig.World.Accessor, lit, pile.Pos);
  }

  // Fails when a stripe-only change goes out as MarkDirty(true): the server's redraw packet is a same-id exchange
  // that removes and places the cell's light.
  [Fact]
  public void A_stripe_only_change_syncs_the_entity_and_sends_no_redraw_packet() {
    PileRig rig = Skew();
    BlockEntityChargePile pile = rig.Pile(-1, 2, 1);
    rig.World.Initialize(pile);
    rig.Core.ChargeColumnAt(-1, 1)!.Push(Coke, 24, 300f, default);
    rig.World.Accessor.ClearReceivedCalls();

    pile.OnColumnChanged();

    Assert.Equal(0, pile.LitGlow);
    Assert.NotEmpty(pile.RenderSlabs);
    rig.World.Accessor.Received().MarkBlockEntityDirty(pile.Pos);
    rig.World.Accessor.DidNotReceive()
      .MarkBlockDirty(Arg.Any<BlockPos>(), Arg.Any<IPlayer>());
    rig.World.Accessor.DidNotReceive()
      .ExchangeBlock(Arg.Any<int>(), Arg.Any<BlockPos>());
  }

  // Fails when the furnace's sync leaves a standing pile as it was drawn (mutant: SyncChargeBlocks skips a column
  // whose height did not change): one sync after a band changes in place, the pile draws it and tells the client.
  [Fact]
  public void A_band_changed_in_place_is_shown_by_the_next_sync() {
    PileRig rig = Skew();
    BlockEntityChargePile pile = rig.Pile(-1, 2, 1);
    rig.World.Initialize(pile);
    ChargeColumn column = rig.Core.ChargeColumnAt(-1, 1)!;
    column.Push(Coke, rig.Core.ChargeUnitsPerBlock, 300f, default);
    rig.Core.SyncChargeBlocks();
    byte before = pile.RenderSlabs.Single().Band;
    rig.World.Accessor.ClearReceivedCalls();

    column.Rewrite(
      rig.Core.ChargeUnitsPerBlock,
      (segment, _) => segment with { Temperature = 1180f }
    );
    rig.Core.SyncChargeBlocks();

    Assert.Equal(0, before);
    Assert.True(pile.RenderSlabs.Single().Band > 0);
    Assert.True(pile.LitGlow > 0);
    rig.World.Accessor.Received().MarkBlockEntityDirty(pile.Pos);
  }

  // Fails when the hold is gone: a band consumed from the top of a hot window steps the pile down at once and the
  // reheat steps it up again.
  [Fact]
  public void A_band_consumed_from_a_lit_pile_holds_its_glow_for_the_hold_hours() {
    PileRig rig = Skew();
    BlockEntityChargePile pile = rig.Pile(-1, 2, 1);
    rig.World.Initialize(pile);
    ChargeColumn column = rig.Core.ChargeColumnAt(-1, 1)!;
    column.Push(Coke, 24, 1180f, default);
    pile.OnColumnChanged();
    byte lit = pile.LitGlow;
    Assert.True(lit > 0);
    column.Take(column.TotalUnits);
    rig.World.Accessor.ClearReceivedCalls();

    pile.OnColumnChanged();
    rig.World.AdvanceHours(GlowHold.Hours / 2);
    pile.OnColumnChanged();

    Assert.Equal(lit, pile.LitGlow);
    rig.World.Accessor.DidNotReceive()
      .RemoveBlockLight(Arg.Any<byte[]>(), Arg.Any<BlockPos>());

    column.Push(Coke, 24, 1180f, default);
    pile.OnColumnChanged();
    rig.World.AdvanceHours(GlowHold.Hours);
    pile.OnColumnChanged();

    Assert.Equal(lit, pile.LitGlow);
    rig.World.Accessor.DidNotReceive()
      .RemoveBlockLight(Arg.Any<byte[]>(), Arg.Any<BlockPos>());
  }

  // Fails when a rise waits for the hold: a pile heating up lights at once.
  [Fact]
  public void A_rising_glow_is_taken_at_once() {
    PileRig rig = Skew();
    BlockEntityChargePile pile = rig.Pile(-1, 2, 1);
    rig.World.Initialize(pile);
    rig.Core.ChargeColumnAt(-1, 1)!.Push(Coke, 24, 1180f, default);

    pile.OnColumnChanged();

    Assert.True(pile.LitGlow > 0);
  }

  // Fails when the hold is not saved: a pile reloaded mid-hold lights at its recomputed level and loses the step it
  // was held at.
  [Fact]
  public void The_held_glow_and_its_clock_are_saved_and_synced() {
    PileRig rig = Skew();
    BlockEntityChargePile pile = rig.Pile(-1, 2, 1);
    rig.World.Initialize(pile);
    ChargeColumn column = rig.Core.ChargeColumnAt(-1, 1)!;
    column.Push(Coke, 24, 1180f, default);
    pile.OnColumnChanged();
    byte lit = pile.LitGlow;
    column.Take(column.TotalUnits);
    pile.OnColumnChanged();
    var tree = new TreeAttribute();
    pile.ToTreeAttributes(tree);

    var loaded = new BlockEntityChargePile {
      Api = rig.World.Api,
      Block = pile.Block,
    };
    loaded.FromTreeAttributes(tree, rig.World.World);

    Assert.Equal(lit, loaded.LitGlow);
    Assert.Equal(lit, tree.GetInt("glow"));
    Assert.True(tree.GetDouble("glowLowerSince") >= 0);
  }

  [Fact]
  public void A_dig_republishes_the_snapshot_of_the_window_it_was_struck_through() {
    PileRig rig = Skew();
    BlockEntityChargePile pile = rig.Pile(-1, 2, 1);
    rig.World.Initialize(pile);
    rig.Core.ChargeColumnAt(-1, 1)!.Push(Coke, 24, 1180f, default);
    pile.OnColumnChanged();
    Assert.Equal(12, pile.RenderSlabs[^1].ToY * ChargeColumn.BandsPerBlock);

    pile.TryDig();

    // The dig route goes through the same republish.
    Assert.Equal(11, pile.RenderSlabs[^1].ToY * ChargeColumn.BandsPerBlock);
  }

  #endregion

  #region Dig

  [Fact]
  public void Digging_lifts_one_band_off_the_top_of_the_window_and_the_shaft_total_drops_by_exactly_that() {
    PileRig rig = Skew();
    ChargeColumn column = rig.Core.ChargeColumnAt(-1, 1)!;
    column.Push(Coke, 25, 1180f, default);
    column.Push(BurdenCode, 25, 1140f, Fluxed);
    int before = rig.Core.ShaftChargeUnits;

    ItemStack? taken = rig.Pile(-1, 2, 1).TryDig();

    Assert.NotNull(taken);
    Assert.Equal(BurdenCode, taken!.Collectible.Code.ToShortString());
    Assert.Equal(1, taken.StackSize); // a burden item takes two charge units
    Assert.Equal(before - 2, rig.Core.ShaftChargeUnits); // one band = ChargeItemsPerBand

    // From the top: coke untouched, burden 2 lighter.
    Assert.Equal(Coke, column.Segments[0].Material);
    Assert.Equal(25, column.Segments[0].Units);
    Assert.Equal(BurdenCode, column.Segments[^1].Material);
    Assert.Equal(23, column.Segments[^1].Units);
  }

  [Fact]
  public void Digging_a_fuel_band_hands_back_one_item_for_its_two_units() {
    PileRig rig = Skew();
    ChargeColumn column = rig.Core.ChargeColumnAt(-1, 1)!;
    column.Push(Coke, 24, 1180f, default);

    ItemStack? taken = rig.Pile(-1, 2, 1).TryDig();

    Assert.NotNull(taken);
    Assert.Equal(new AssetLocation(Coke), taken!.Collectible.Code);
    Assert.Equal(1, taken.StackSize); // a fuel band = 2 units = 1 item
    Assert.Equal(22, column.TotalUnits);
  }

  [Fact]
  public void The_stack_a_dig_hands_back_carries_the_grade_the_column_was_holding() {
    PileRig rig = Skew();
    rig.Core.ChargeColumnAt(0, -1)!.Push(BurdenCode, 10, 1140f, Fluxed);

    ItemStack? taken = rig.Pile(0, 2, -1).TryDig();

    // Burden's one surviving quality is its flux ratio.
    Assert.NotNull(taken);
    Assert.Equal(Fluxed, Burden.Read(taken));
  }

  [Fact]
  public void A_dig_never_spans_two_courses_and_never_over_digs_a_short_one() {
    PileRig rig = Skew();
    ChargeColumn column = rig.Core.ChargeColumnAt(-1, 0)!;
    column.Push(Coke, 10, 1180f, default);
    rig.World.RegisterItem("game:ore-limonite");
    column.Push("game:ore-limonite", 1, 1140f, default); // a course shorter than one band (2 items)
    BlockEntityChargePile pile = rig.Pile(-1, 2, 0);

    ItemStack? taken = pile.TryDig();

    // Clamped to the top segment as well as to one band.
    Assert.Equal(1, taken!.StackSize);
    Assert.Equal("game:ore-limonite", taken.Collectible.Code.ToString());
    Assert.Equal(10, rig.Core.ShaftChargeUnits);
    Assert.Equal(Coke, column.TopMaterial);
  }

  [Fact]
  public void Digging_an_empty_column_hands_back_nothing_and_changes_nothing() {
    PileRig rig = Skew();
    BlockEntityChargePile pile = rig.Pile(-1, 2, 1);

    Assert.Null(pile.TryDig());
    Assert.Equal(0, rig.Core.ShaftChargeUnits);
  }

  [Fact]
  public void Digging_a_material_no_item_answers_to_leaves_the_column_alone() {
    PileRig rig = Skew();
    rig.Core.ChargeColumnAt(-1, 1)!
      .Push("someothermod:cinders", 40, 900f, default);

    // The material is resolved before anything is removed.
    Assert.Null(rig.Pile(-1, 2, 1).TryDig());
    Assert.Equal(40, rig.Core.ShaftChargeUnits);
  }

  // Fails when the right-click lifts a band again.
  [Fact]
  public void Right_clicking_a_pile_takes_nothing_from_it() {
    PileRig rig = Skew();
    rig.Core.ChargeColumnAt(-1, 1)!.Push(BurdenCode, 10, 1140f, Fluxed);
    BlockEntityChargePile pile = rig.Pile(-1, 2, 1);

    bool handled = pile.Block.OnBlockInteractStart(
      rig.World.World,
      EmptyHandedPlayer(),
      new BlockSelection { Position = pile.Pos.Copy() }
    );

    Assert.True(handled);
    Assert.Equal(10, rig.Core.ShaftChargeUnits);
  }

  #endregion

  #region Shovel

  // A shovel digs one band out of the struck block's window and the pile stays; ChargeColumn.TakeSpan is
  // the splice.

  private static void Dig(
    PileRig rig,
    BlockEntityChargePile pile,
    IPlayer? by = null
  ) =>
    pile.Block.OnBlockBroken(rig.World.World, pile.Pos, by ?? ShovelPlayer());

  // Fails when the pile asks its behaviours nothing before the dig, or a reinforced pile still gives a band.
  [Fact]
  public void A_refused_break_digs_nothing_out() {
    PileRig rig = Skew();
    ChargeColumn column = rig.Core.ChargeColumnAt(-1, 1)!;
    column.Push(Coke, 2 * rig.Core.ChargeUnitsPerBlock, 1180f, default);
    rig.Core.SyncChargeBlocks();
    BlockEntityChargePile pile = rig.Pile(-1, SkewFloorY, 1);
    rig.World.Drops.Clear();
    int before = column.TotalUnits;
    var refusal = new BreakRefusal(pile.Block);
    pile.Block.BlockBehaviors = [refusal];
    pile.Block.CollectibleBehaviors = [.. pile.Block.BlockBehaviors];

    Dig(rig, pile);

    Assert.Equal(1, refusal.Asked);
    Assert.Empty(rig.World.Drops);
    Assert.Equal(before, column.TotalUnits);

    pile.Block.BlockBehaviors = [];
    pile.Block.CollectibleBehaviors = [.. pile.Block.BlockBehaviors];
    Dig(rig, pile);

    Assert.Single(rig.World.Drops);
    Assert.True(column.TotalUnits < before);
  }

  // Fails when the dig takes the whole window instead of one band.
  [Fact]
  public void A_shovel_digs_one_band_out_of_the_struck_window_and_drops_it_with_the_pile_standing() {
    PileRig rig = Skew();
    int perBlock = rig.Core.ChargeUnitsPerBlock;
    int perBand = perBlock / ChargeColumn.BandsPerBlock;
    ChargeColumn column = rig.Core.ChargeColumnAt(-1, 1)!;
    column.Push(Coke, 20, 1180f, default);
    column.Push(BurdenCode, (2 * perBlock) - 20, 1140f, Fluxed);
    rig.Core.SyncChargeBlocks();
    BlockEntityChargePile pile = rig.Pile(-1, SkewFloorY, 1);
    rig.World.Drops.Clear();

    Assert.Empty(
      pile.Block.GetDrops(rig.World.World, pile.Pos, ShovelPlayer())
    );
    Dig(rig, pile);

    Assert.Single(rig.World.Drops);
    Assert.Equal(
      new AssetLocation(BurdenCode),
      rig.World.Drops[0].Collectible.Code
    );
    Assert.Equal(
      perBand / ChargeColumn.FuelUnitsPerItem(perBlock),
      rig.World.Drops[0].StackSize
    );
    Assert.Equal(Fluxed, Burden.Read(rig.World.Drops[0]));
    Assert.Equal((2 * perBlock) - perBand, column.TotalUnits);
    Assert.Equal(rig.PileBlock.BlockId, rig.World.GetBlock(pile.Pos).BlockId);
  }

  // Fails when the dig reads the column's bottom instead of the struck block's window.
  [Fact]
  public void A_dig_in_a_pile_above_the_bottom_takes_from_its_own_window_and_not_the_raceways() {
    PileRig rig = Skew();
    int perBlock = rig.Core.ChargeUnitsPerBlock;
    int perBand = perBlock / ChargeColumn.BandsPerBlock;
    ChargeColumn column = rig.Core.ChargeColumnAt(-1, 1)!;
    column.Push(Coke, perBlock, 1180f, default);
    column.Push(BurdenCode, perBlock, 1140f, Fluxed);
    column.Push(Charcoal, perBlock, 980f, default);
    rig.Core.SyncChargeBlocks();
    BlockEntityChargePile middle = rig.Pile(-1, SkewFloorY + 1, 1);
    Assert.Equal(1, middle.Window.blockIndex); // the premise, stated
    rig.World.Drops.Clear();

    Dig(rig, middle);

    Assert.Single(rig.World.Drops);
    Assert.Equal(
      new AssetLocation(BurdenCode),
      rig.World.Drops[0].Collectible.Code
    );
    Assert.Equal(
      perBand / ChargeColumn.FuelUnitsPerItem(perBlock),
      rig.World.Drops[0].StackSize
    );
    Assert.Equal(
      [Coke, BurdenCode, Charcoal],
      column.Segments.Select(s => s.Material).ToArray()
    );
    Assert.Equal(perBlock - perBand, column.Segments[1].Units);
  }

  // Fails when the dig leaves the wall unsynced and an emptied top pile stands over nothing.
  [Fact]
  public void Digging_out_the_last_band_of_the_top_pile_lets_the_wall_repair_itself() {
    PileRig rig = Skew();
    int perBlock = rig.Core.ChargeUnitsPerBlock;
    int perBand = perBlock / ChargeColumn.BandsPerBlock;
    ChargeColumn column = rig.Core.ChargeColumnAt(-1, 1)!;
    column.Push(Coke, perBlock, 1180f, default);
    column.Push(BurdenCode, perBlock, 1140f, Fluxed);
    column.Push(Charcoal, perBand, 980f, default);
    rig.Core.SyncChargeBlocks();
    BlockPos top = rig.Pile(-1, SkewFloorY + 2, 1).Pos;
    Assert.Equal(rig.PileBlock.BlockId, rig.World.GetBlock(top).BlockId);
    BlockEntityChargePile bottom = rig.Pile(-1, SkewFloorY, 1);

    Dig(rig, rig.Pile(-1, SkewFloorY + 2, 1));

    Assert.Equal(0, rig.World.GetBlock(top).BlockId);
    Assert.Equal(rig.PileBlock.BlockId, rig.World.GetBlock(bottom.Pos).BlockId);
    Assert.Equal(2 * perBlock, column.TotalUnits);
  }

  // Fails when a dig merges the grades it passes or takes more than the one top course.
  [Fact]
  public void A_dig_lifts_only_the_top_grade_of_a_window_holding_two() {
    PileRig rig = Skew();
    int perBlock = rig.Core.ChargeUnitsPerBlock;
    int perBand = perBlock / ChargeColumn.BandsPerBlock;
    ChargeColumn column = rig.Core.ChargeColumnAt(-1, 1)!;
    var lean = new BurdenMix(60f, 20f, 20f);
    column.Push(BurdenCode, perBlock / 2, 1140f, Fluxed);
    column.Push(BurdenCode, perBlock / 2, 1140f, lean);
    rig.Core.SyncChargeBlocks();
    BlockEntityChargePile pile = rig.Pile(-1, SkewFloorY, 1);
    rig.World.Drops.Clear();

    Dig(rig, pile);

    Assert.Single(rig.World.Drops);
    Assert.Equal(lean, Burden.Read(rig.World.Drops[0]));
    Assert.Equal(
      perBand / ChargeColumn.FuelUnitsPerItem(perBlock),
      rig.World.Drops[0].StackSize
    );
    Assert.Equal(perBlock - perBand, column.TotalUnits);
  }

  // Fails when the dug stack is stamped with the band's temperature.
  [Fact]
  public void The_dug_stack_carries_no_heat_whatever_its_band() {
    PileRig rig = Skew();
    int perBlock = rig.Core.ChargeUnitsPerBlock;
    ChargeColumn column = rig.Core.ChargeColumnAt(-1, 1)!;
    column.Push(Coke, perBlock / 2, 1180f, default);
    column.Push(Coke, perBlock / 2, 400f, default);
    Assert.Equal(2, column.Segments.Count); // the premise: two bands, 780 C apart
    rig.Core.SyncChargeBlocks();
    BlockEntityChargePile pile = rig.Pile(-1, SkewFloorY, 1);
    rig.World.Drops.Clear();

    Dig(rig, pile);

    Assert.Single(rig.World.Drops);
    Assert.Null(rig.World.Drops[0].Attributes.GetTreeAttribute("temperature"));
    Assert.Equal(1180f, column.Segments[0].Temperature);
  }

  // Fails when the shovel check is dropped and an empty hand digs.
  [Fact]
  public void An_empty_hand_does_not_dig_a_pile_the_furnace_owns() {
    PileRig rig = Skew();
    rig.Core.ChargeColumnAt(-1, 1)!.Push(BurdenCode, 10, 1140f, Fluxed);
    BlockEntityChargePile pile = rig.Pile(-1, SkewFloorY, 1);
    rig.World.Drops.Clear();

    Dig(rig, pile, EmptyHandedPlayer());

    Assert.Empty(rig.World.Drops);
    Assert.Equal(10, rig.Core.ShaftChargeUnits);
    Assert.Equal(rig.PileBlock.BlockId, rig.World.GetBlock(pile.Pos).BlockId);
  }

  // Fails when the tool check accepts any held tool.
  [Fact]
  public void An_axe_does_not_dig_a_pile_the_furnace_owns() {
    PileRig rig = Skew();
    rig.Core.ChargeColumnAt(-1, 1)!.Push(BurdenCode, 10, 1140f, Fluxed);
    BlockEntityChargePile pile = rig.Pile(-1, SkewFloorY, 1);
    rig.World.Drops.Clear();

    Dig(rig, pile, PlayerHolding(EnumTool.Axe));

    Assert.Empty(rig.World.Drops);
    Assert.Equal(10, rig.Core.ShaftChargeUnits);
  }

  // Fails when the dig does not wear the shovel once, as the game's break path charges it, or charges it twice.
  // Fails when a right-click with a shovel on a pile gives no hint to hold left-click, or lifts a band.
  [Fact]
  public void Right_clicking_a_pile_with_a_shovel_says_to_hold_left_click() {
    PileRig rig = DeepPile(out BlockEntityChargePile pile);
    rig.World.World.Side.Returns(EnumAppSide.Server);
    IPlayer shoveller = ShovelPlayer();
    EntityPlayer entity = shoveller.Entity;
    IPlayerInventoryManager inventory = shoveller.InventoryManager;
    var player = Substitute.For<IServerPlayer>();
    player.Entity.Returns(entity);
    player.InventoryManager.Returns(inventory);

    pile.Block.OnBlockInteractStart(
      rig.World.World,
      player,
      new BlockSelection { Position = pile.Pos.Copy() }
    );

    player
      .Received(1)
      .SendIngameError("iiex-chargepile-shovel", null, Arg.Any<object[]>());
    Assert.Empty(rig.World.Drops);
  }

  // Fails when a right-click with anything but a shovel reaches the held item or says a line.
  [Theory]
  [InlineData(null)]
  [InlineData(EnumTool.Axe)]
  public void Right_clicking_a_pile_without_a_shovel_is_swallowed_in_silence(
    EnumTool? tool
  ) {
    PileRig rig = DeepPile(out BlockEntityChargePile pile);
    rig.World.World.Side.Returns(EnumAppSide.Server);
    IPlayer holder = PlayerHolding(tool);
    EntityPlayer entity = holder.Entity;
    IPlayerInventoryManager inventory = holder.InventoryManager;
    var player = Substitute.For<IServerPlayer>();
    player.Entity.Returns(entity);
    player.InventoryManager.Returns(inventory);

    Assert.True(
      pile.Block.OnBlockInteractStart(
        rig.World.World,
        player,
        new BlockSelection { Position = pile.Pos.Copy() }
      )
    );

    player
      .DidNotReceiveWithAnyArgs()
      .SendIngameError(default, default, default);
  }

  // Fails when a cell with no pile entity takes the click.
  [Fact]
  public void A_click_on_a_cell_with_no_pile_is_left_to_the_held_item() {
    PileRig rig = DeepPile(out BlockEntityChargePile pile);

    Assert.False(
      pile.Block.OnBlockInteractStart(
        rig.World.World,
        ShovelPlayer(),
        new BlockSelection { Position = pile.Pos.AddCopy(0, 40, 0) }
      )
    );
  }

  // Fails when a left-click break with a shovel on a pile the furnace owns takes the pile away.
  [Fact]
  public void A_shovel_break_leaves_the_pile_standing() {
    PileRig rig = DeepPile(out BlockEntityChargePile pile);

    Dig(rig, pile);

    Assert.Single(rig.World.Drops);
    Assert.Equal(rig.PileBlock.BlockId, rig.World.GetBlock(pile.Pos).BlockId);
  }

  // Fails when the pile's resistance leaves vanilla's mining pace: an iron shovel (soil speed 6) takes 0.2 s a band.
  [Fact]
  public void An_iron_shovel_mines_a_band_in_a_fifth_of_a_second() {
    PileRig rig = DeepPile(out _);
    const float IronOnSoil = 6f;

    Assert.Equal(0.2f, rig.PileBlock.Resistance / IronOnSoil, 3);
  }

  private static PileRig DeepPile(out BlockEntityChargePile pile) {
    PileRig rig = Skew();
    rig.Core.ChargeColumnAt(-1, 1)!
      .Push(BurdenCode, rig.Core.ChargeUnitsPerBlock, 1140f, Fluxed);
    rig.Core.SyncChargeBlocks();
    pile = rig.Pile(-1, SkewFloorY, 1);
    rig.World.Drops.Clear();
    return rig;
  }

  [Fact]
  public void An_orphan_pile_breaks_out_and_leaves_nothing_behind() {
    BlockEntityChargePile pile = Orphan(out TestWorld world, out BlockPos pos);

    // A half-broken furnace leaves piles standing with no column behind them.
    Assert.Empty(pile.Block.GetDrops(world.World, pos, EmptyHandedPlayer()));
    pile.Block.OnBlockBroken(world.World, pos, EmptyHandedPlayer());

    Assert.Equal(0, world.GetBlock(pos).BlockId);
  }

  [Fact]
  public void A_pile_outside_the_shaft_box_breaks_out_like_any_other_orphan() {
    PileRig rig = Skew();
    BlockEntityChargePile pile = rig.Pile(2, 2, 0);

    pile.Block.OnBlockBroken(rig.World.World, pile.Pos, EmptyHandedPlayer());

    // It has a furnace but no column.
    Assert.Equal(0, rig.World.GetBlock(pile.Pos).BlockId);
  }

  [Fact]
  public void A_pile_may_not_be_hand_placed_outside_a_shaft() {
    BlockEntityChargePile pile = Orphan(out TestWorld world, out BlockPos pos);
    string failureCode = "";

    bool allowed = pile.Block.CanPlaceBlock(
      world.World,
      EmptyHandedPlayer(),
      new BlockSelection { Position = pos.Copy() },
      ref failureCode
    );

    // It is furnace-materialised, not hand-placed.
    Assert.False(allowed);
    Assert.Equal("iiex-chargepile-notinshaft", failureCode);
  }

  [Fact]
  public void The_shaft_gate_is_not_what_refuses_a_cell_inside_a_real_shaft() {
    PileRig rig = Skew();
    string failureCode = "";

    rig.PileBlock.CanPlaceBlock(
      rig.World.World,
      EmptyHandedPlayer(),
      new BlockSelection { Position = rig.Cell(-1, 3, 1) },
      ref failureCode
    );

    // Placement success is not asserted; only the shaft gate is under test.
    Assert.NotEqual("iiex-chargepile-notinshaft", failureCode);
    Assert.NotNull(rig.Core.ChargeColumnAt(rig.Cell(-1, 3, 1), out _));
  }

  #endregion

  #region Lang

  [Fact]
  public void The_new_block_has_a_name_in_every_shipped_locale() {
    string langDir = Path.Combine(RepoPaths.Assets("iiex"), "lang");
    string[] locales =
    [
      .. Directory
        .EnumerateFiles(langDir, "*.json")
        .Select(Path.GetFileName)
        .Order()!,
    ];

    // Counted; the loop cannot pass running zero times.
    Assert.Equal(["en.json", "ru.json", "uk.json"], locales);

    var missing = new List<string>();
    foreach (string locale in locales) {
      var lang = JObject.Parse(File.ReadAllText(Path.Combine(langDir, locale)));
      foreach (
        string key in new[]
        {
          "block-furnace-chargepile",
          "chargepile-help-dig",
          // The retired `chargepile-furnaceowns` key is not listed here; its absence is asserted below.
          "game:ingameerror-iiex-chargepile-notinshaft",
        }
      )
        if (
          lang[key] is not JValue { Type: JTokenType.String } value
          || string.IsNullOrWhiteSpace((string?)value)
        )
          missing.Add($"{locale}: {key}");
    }

    Assert.True(missing.Count == 0, string.Join("\n", missing));

    // The retired refusal is gone from every locale, not merely unreferenced in one.
    foreach (string locale in locales) {
      var lang = JObject.Parse(File.ReadAllText(Path.Combine(langDir, locale)));
      Assert.Null(lang["game:ingameerror-iiex-chargepile-furnaceowns"]);
    }
  }

  [Fact]
  public void The_name_key_is_exact_because_the_piles_only_variant_group_has_one_state() {
    // One variant group with one state renders exactly one code, `furnace-chargepile`.
    var groups = (JArray)
      ((JObject)BlockChargePile.Definitions("iiex").Single().ToJson())[
        "variantgroups"
      ]!;

    Assert.Single(groups);
    Assert.Equal("type", (string?)groups[0]["code"]);
    Assert.Equal(
      ["chargepile"],
      ((JArray)groups[0]["states"]!).Select(s => (string?)s)
    );
  }

  #endregion

  #region Client side

  // Fails when the side check is dropped and the client digs the column itself.
  [Fact]
  public void A_client_dig_leaves_the_charge_to_the_server() {
    PileRig rig = Skew();
    rig.Core.ChargeColumnAt(-1, 1)!.Push(BurdenCode, 10, 1140f, Fluxed);
    BlockEntityChargePile pile = rig.Pile(-1, 2, 1);

    ClientTwin[] twins = ClientTwin.Stand(rig.World, rig.Core, pile);
    pile.Block.OnBlockBroken(
      rig.World.ClientApi.World,
      pile.Pos.Copy(),
      ShovelPlayer()
    );

    Assert.Equal(10, rig.Core.ShaftChargeUnits);
    Assert.Equal(
      10,
      ((BlockEntityBlastFurnaceCold)twins[0].Twin).ShaftChargeUnits
    );
  }

  // Fails when the furnace tells no pile (mutant: the pile's ReadFurnace override out, or the TellParts callback out).
  [Fact]
  public void A_client_pile_loaded_before_its_furnace_draws_once_the_furnace_stands() {
    PileRig rig = Skew();
    BlockEntityChargePile pile = rig.Pile(-1, 2, 1);
    rig.Core.ChargeColumnAt(-1, 1)!.Push(Coke, 24, 1180f, default);
    var clientPile = (BlockEntityChargePile)
      ClientTwin.Stand(rig.World, pile)[0].Twin;
    Assert.Empty(clientPile.RenderSlabs);

    ClientTwin.Stand(rig.World, rig.Core);
    rig.World.AdvanceBlockEntityTime(500);

    Assert.NotEmpty(clientPile.RenderSlabs);
  }

  // Fails when the client relights on its sync (mutant: FromTreeAttributes calls GlowRelight.Apply), keeps a stale
  // glow (_lastGlow not set) or redraws an unchanged sync (the SequenceEqual test out of FromTreeAttributes).
  [Fact]
  public void A_synced_pile_that_empties_takes_the_glow_and_sends_no_relight_on_the_client() {
    PileRig rig = Skew();
    BlockEntityChargePile pile = rig.Pile(-1, 2, 1);
    ChargeColumn column = rig.Core.ChargeColumnAt(-1, 1)!;
    column.Push(Coke, 24, 1180f, default);
    pile.OnColumnChanged();
    ClientTwin[] twins = ClientTwin.Stand(rig.World, rig.Core, pile);
    twins[0].Sync();
    twins[1].Sync();
    var clientPile = (BlockEntityChargePile)twins[1].Twin;
    byte lit = clientPile.GlowLightLevel;
    Assert.True(lit > 0);
    rig.World.ClientApi.World.BlockAccessor.ClearReceivedCalls();

    column.Take(column.TotalUnits);
    pile.OnColumnChanged();
    rig.World.AdvanceHours(GlowHold.Hours + 0.01);
    pile.OnColumnChanged();
    rig.Core.MarkDirty();
    twins[0].Sync();
    twins[1].Sync();

    Assert.Equal(0, clientPile.GlowLightLevel);
    Assert.Equal(0, clientPile.LitGlow);
    IBlockAccessor client = rig.World.ClientApi.World.BlockAccessor;
    client
      .DidNotReceive()
      .RemoveBlockLight(Arg.Any<byte[]>(), Arg.Any<BlockPos>());
    client.DidNotReceive().ExchangeBlock(Arg.Any<int>(), Arg.Any<BlockPos>());
    client.Received().MarkBlockDirty(clientPile.Pos);

    client.ClearReceivedCalls();
    var again = new TreeAttribute();
    pile.ToTreeAttributes(again);
    clientPile.FromTreeAttributes(again, rig.World.ClientApi.World);

    client.DidNotReceive().MarkBlockDirty(Arg.Any<BlockPos>());
  }

  #endregion
}
