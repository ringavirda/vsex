using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using IronIndustryExpanded.Items;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The sand casting bed's six controls on a placed bed: a row click carves or harvests its sow and 18
/// furrows as one slot, the basin does the main channel.</summary>
public class SandBedControlTests {
  private const int Built = 0;

  internal sealed record Rig(
    TestWorld World,
    BlockSandCastingBed Block,
    BlockEntitySandCastingBed Bed,
    TestPlayer Player
  );

  internal static Rig Stand(int completed = Built, int dx = 0, int dz = 3) {
    TestWorld world = SandBedBoxesTests.StandPlaced();
    world.RegisterItem(BlockEntitySandCastingBed.PigIronCode, 1500f);
    world.RegisterItem("game:ingot-iron", 1500f);
    world.RegisterItem("iiex:pig");
    world.RegisterItem("iiex:metalchunk-pigiron");
    world.RegisterItem("iiex:metalbit-pigiron");
    world.RegisterItem("game:metalbit-iron");
    world.RegisterItem("game:burnedbrick-black");
    world.RegisterItem("iiex:greensand");
    world.Register(
      TestBlocks.Configure(
        new Block(),
        "game:sand-andesite",
        9091,
        ("rock", "andesite")
      )
    );
    BlockSandCastingBed block = SandBedBoxesTests.PlaceBed(
      world,
      dx,
      dz,
      completed
    );
    var bed = (BlockEntitySandCastingBed)
      world.GetBlockEntity(SandBedBoxesTests.Origin)!;
    TestPlayer player = world.Player("carver");
    player.GameMode = EnumGameMode.Survival;
    player
      .Player.InventoryManager.TryGiveItemstack(
        Arg.Any<ItemStack>(),
        Arg.Any<bool>()
      )
      .Returns(false);
    return new Rig(world, block, bed, player);
  }

  // Fails when the slot's rule takes a click no slot verb answered.
  [Fact]
  public void A_finished_bed_leaves_a_stick_to_the_hand() {
    Rig rig = Stand();
    rig.Player.ActiveSlot.Itemstack = new ItemStack(
      rig.World.RegisterItem("game:stick")
    );
    var click = new BlockSelection {
      Position = SandBedBoxesTests.Origin.Copy(),
    };

    Assert.False(
      rig.Block.OnBlockInteractStart(rig.World.World, rig.Player.Player, click)
    );
    Assert.False(
      ((IFillerInteractionTarget)rig.Block).OnFillerInteractStart(
        rig.World.World,
        rig.Player.Player,
        click,
        SandBedBoxesTests.Origin.EastCopy()
      )
    );
  }

  private static bool Uses(Rig rig, string control) =>
    ((IFillerInteractionTarget)rig.Block).UsesPlainClick(
      rig.World.World,
      rig.Player.Player,
      new BlockSelection {
        Position = SandBedBoxesTests.Origin.Copy(),
        SelectionBoxId = control,
      },
      SandBedBoxesTests.Origin
    );

  // Fails when the bed answers no plain click, drops its harvest clause (the cold slot) or its carve clause
  // (the plain sand), or answers one for a slot still liquid.
  [Fact]
  public void A_plain_click_is_used_on_plain_sand_and_on_a_cold_casting() {
    Rig rig = Stand();
    Assert.True(Uses(rig, "row1"));

    Assert.True(rig.Bed.OnControlInteract("row1", rig.Player.Player));
    Assert.False(Uses(rig, "row1"));

    BEBehaviorMoltenCell cell = Home(rig, 1);
    cell.PushMetalRaw(
      100,
      BlockEntitySandCastingBed.PigIronCode,
      1700f,
      rig.World.World
    );
    Assert.False(Uses(rig, "row1"));

    cell.ClearContents();
    cell.PushMetalRaw(
      100,
      BlockEntitySandCastingBed.PigIronCode,
      20f,
      rig.World.World
    );
    Assert.True(Uses(rig, "row1"));
  }

  private static BEBehaviorMoltenCell Home(Rig rig, int row) =>
    rig
      .World.GetBlockEntity(rig.Bed.HomeOf(new BedSlot(row))!)!
      .GetBehavior<BEBehaviorMoltenCell>()!;

  private static BedSlotState[] States(Rig rig) =>
    [.. SandBedLayout.Slots.Select(rig.Bed.StateOf)];

  // Fails when a row control works another row's slot, or carves only its sow and not the whole slot.
  [Theory]
  [InlineData(1)]
  [InlineData(2)]
  [InlineData(3)]
  [InlineData(4)]
  [InlineData(5)]
  public void A_row_click_carves_its_sow_and_all_eighteen_furrows(int row) {
    Rig rig = Stand();

    Assert.True(rig.Bed.OnControlInteract($"row{row}", rig.Player.Player));

    BedSlotState[] want = new BedSlotState[SandBedLayout.Slots.Length];
    want[row] = BedSlotState.Mold;
    Assert.Equal(want, States(rig));
    string[] drawn = SandBedLayout.CarvedElements(States(rig));
    Assert.Equal(
      SandBedLayout.CarvedNames(new BedSlot(row)).Count(),
      drawn.Count(p =>
        p.StartsWith($"SandRunners/Sow{row}/") && !p.Contains("Full")
      )
    );
  }

  // Fails when the basin control is not the main channel's: it carves a row, or nothing.
  [Fact]
  public void The_basin_click_carves_the_main_channel() {
    Rig rig = Stand();

    Assert.True(rig.Bed.OnControlInteract("basin", rig.Player.Player));

    BedSlotState[] want = new BedSlotState[SandBedLayout.Slots.Length];
    want[BedSlot.MainRow] = BedSlotState.Runner;
    Assert.Equal(want, States(rig));
  }

  // Fails when the client passes a click on a carved slot, so the server never says it is carved, or takes a
  // sand slot differently from the server.
  [Theory]
  [InlineData(true, false)]
  [InlineData(true, true)]
  [InlineData(false, false)]
  [InlineData(false, true)]
  public void A_slot_click_is_the_beds_on_either_side(bool client, bool carved) {
    Rig rig = Stand();
    if (carved)
      rig.Bed.OnControlInteract("row3", rig.Player.Player);
    rig.World.Api.Side.Returns(
      client ? EnumAppSide.Client : EnumAppSide.Server
    );

    Assert.True(rig.Bed.OnControlInteract("row3", rig.Player.Player));
  }

  private static BEBehaviorMoltenCell Basin(Rig rig) =>
    rig.World.GetBlockEntity(rig.Bed.Pos)!.GetBehavior<BEBehaviorMoltenCell>()!;

  // Fails when CanCarve counts the basin's metal: a liquid basin with an empty runner cannot be cut.
  [Fact]
  public void A_liquid_basin_does_not_hold_back_cutting_the_runner() {
    Rig rig = Stand();
    Basin(rig)
      .PushMetalRaw(
        200,
        BlockEntitySandCastingBed.PigIronCode,
        1700f,
        rig.World.World
      );

    Assert.True(rig.Bed.CanCarve(new BedSlot(BedSlot.MainRow)));
  }

  // Fails when TryHarvest answers a liquid basin behind an empty runner with the toohot refusal: the click
  // cuts nothing and the runner stays sand.
  [Fact]
  public void A_basin_click_cuts_the_runner_while_the_basin_holds_liquid_metal() {
    Rig rig = Stand();
    BEBehaviorMoltenCell basin = Basin(rig);
    basin.PushMetalRaw(
      200,
      BlockEntitySandCastingBed.PigIronCode,
      1700f,
      rig.World.World
    );

    Assert.True(rig.Bed.OnControlInteract("basin", rig.Player.Player));

    Assert.Equal(
      BedSlotState.Runner,
      rig.Bed.StateOf(new BedSlot(BedSlot.MainRow))
    );
    Assert.Equal(200, basin.CellAmount);
  }

  // Fails when TryHarvest drops its hardened-basin clause: a set basin behind an empty runner is carved
  // over instead of collected.
  [Fact]
  public void A_basin_click_collects_a_hardened_basin_before_cutting_the_runner() {
    Rig rig = Stand();
    BEBehaviorMoltenCell basin = Basin(rig);
    basin.PushMetalRaw(
      200,
      BlockEntitySandCastingBed.PigIronCode,
      20f,
      rig.World.World
    );
    basin.UpdateThermal(rig.World.World);
    Assert.True(basin.IsHardened);

    Assert.True(rig.Bed.OnControlInteract("basin", rig.Player.Player));

    Assert.Equal(0, basin.CellAmount);
    Assert.Equal(
      BedSlotState.Sand,
      rig.Bed.StateOf(new BedSlot(BedSlot.MainRow))
    );
  }

  // Fails when TryCarve drops its constructed check: a click before the sand is laid carves the row.
  [Fact]
  public void A_click_before_the_sand_is_laid_carves_nothing() {
    Rig rig = Stand(Built - 1);

    Assert.False(rig.Bed.OnControlInteract("row2", rig.Player.Player));

    Assert.All(States(rig), s => Assert.Equal(BedSlotState.Sand, s));
  }

  [Fact]
  public void An_unknown_control_does_nothing() {
    Rig rig = Stand();

    Assert.False(rig.Bed.OnControlInteract("row6", rig.Player.Player));
    Assert.False(rig.Bed.OnControlInteract(null, rig.Player.Player));

    Assert.All(States(rig), s => Assert.Equal(BedSlotState.Sand, s));
  }

  // Fails when a row click on hardened metal carves instead of harvesting, or the harvest reads another row's
  // cell: no 21 pigs, a chunk and four bits come out and the row stays carved.
  [Fact]
  public void A_row_click_on_hardened_metal_harvests_it_and_breaks_the_row_open() {
    Rig rig = Stand();
    rig.Bed.OnControlInteract("row3", rig.Player.Player);
    BEBehaviorMoltenCell cell = Home(rig, 3);
    cell.PushMetalRaw(
      SandBedLayout.RowCapacity,
      BlockEntitySandCastingBed.PigIronCode,
      20f,
      rig.World.World
    );
    cell.UpdateThermal(rig.World.World);
    Assert.True(cell.Solidified);

    Assert.True(rig.Bed.OnControlInteract("row3", rig.Player.Player));

    Dictionary<string, int> got = rig
      .World.Drops.GroupBy(d => d.Collectible.Code.ToString())
      .ToDictionary(g => g.Key, g => g.Sum(d => d.StackSize));
    Assert.Equal(18, got["iiex:pig"]);
    Assert.Equal(10, got["iiex:metalchunk-pigiron"]);
    Assert.Equal(4, got["iiex:metalbit-pigiron"]);
    Assert.Equal(0, cell.CellAmount);
    Assert.Equal(BedSlotState.Sand, rig.Bed.StateOf(new BedSlot(3)));
  }

  // Fails when TryHarvest's side check is dropped and the client shakes the hardened cast out itself.
  [Fact]
  public void A_client_harvest_leaves_the_hardened_cast_in_the_cell() {
    Rig rig = Stand();
    rig.Bed.OnControlInteract("row3", rig.Player.Player);
    BEBehaviorMoltenCell cell = Home(rig, 3);
    cell.PushMetalRaw(
      SandBedLayout.RowCapacity,
      BlockEntitySandCastingBed.PigIronCode,
      20f,
      rig.World.World
    );
    cell.UpdateThermal(rig.World.World);
    BlockPos home = rig.Bed.HomeOf(new BedSlot(3))!;
    rig.World.ClientApi.ClassRegistry.CreateBlockEntityBehavior(
        Arg.Any<BlockEntity>(),
        "exlib.BEBehaviorMoltenCell"
      )
      .Returns(ci => new BEBehaviorMoltenCell(ci.Arg<BlockEntity>()));
    rig.World.ClientApi.World.GetItem(Arg.Any<AssetLocation>())
      .Returns(ci => rig.World.World.GetItem(ci.Arg<AssetLocation>()));
    ClientTwin twin = ClientTwin.Stand(
      rig.World,
      rig.World.GetBlockEntity(home)!
    )[0];
    BEBehaviorMoltenCell clientCell =
      twin.Twin.GetBehavior<BEBehaviorMoltenCell>()!;
    Assert.True(clientCell.IsHardened);
    var clientBed = new BlockEntitySandCastingBed {
      Pos = rig.Bed.Pos,
      Api = rig.World.ClientApi,
      Block = rig.Block,
    };

    Assert.True(
      clientBed.TryHarvestAt([home], BedSlotState.Mold, rig.Player.Player)
    );

    Assert.Equal(SandBedLayout.RowCapacity, cell.CellAmount);
    Assert.Equal(SandBedLayout.RowCapacity, clientCell.CellAmount);
    Assert.Empty(rig.World.Drops);
    Assert.All(rig.Player.Hotbar, slot => Assert.True(slot.Empty));
    rig.World.ClientApi.World.DidNotReceive()
      .SpawnItemEntity(
        Arg.Any<ItemStack>(),
        Arg.Any<Vec3d>(),
        Arg.Any<Vec3d>()
      );
  }

  // Fails when TryHarvest carves the slot to sand after a hot click that harvested nothing.
  [Fact]
  public void A_click_on_hot_metal_keeps_the_mold_and_the_metal() {
    Rig rig = Stand();
    rig.Bed.OnControlInteract("row3", rig.Player.Player);
    BEBehaviorMoltenCell cell = Home(rig, 3);
    cell.PushMetalRaw(
      ItemPig.PigUnits,
      BlockEntitySandCastingBed.PigIronCode,
      1500f,
      rig.World.World
    );
    Assert.False(cell.IsHardened);

    Assert.True(rig.Bed.OnControlInteract("row3", rig.Player.Player));

    Assert.Equal(ItemPig.PigUnits, cell.CellAmount);
    Assert.Equal(BedSlotState.Mold, rig.Bed.StateOf(new BedSlot(3)));
  }

  // Fails when a row click harvests the neighbour's metal: row 4's cast comes out of a click on row 3.
  [Fact]
  public void A_row_click_leaves_the_other_rows_metal_alone() {
    Rig rig = Stand();
    rig.Bed.OnControlInteract("row3", rig.Player.Player);
    rig.Bed.OnControlInteract("row4", rig.Player.Player);
    BEBehaviorMoltenCell other = Home(rig, 4);
    other.PushMetalRaw(
      ItemPig.PigUnits,
      BlockEntitySandCastingBed.PigIronCode,
      20f,
      rig.World.World
    );
    other.UpdateThermal(rig.World.World);

    rig.Bed.OnControlInteract("row3", rig.Player.Player);

    Assert.Equal(ItemPig.PigUnits, other.CellAmount);
    Assert.Equal(BedSlotState.Mold, rig.Bed.StateOf(new BedSlot(4)));
  }

  // Fails when the basin click harvests only the main channel's cell: the basin's own charge stays behind.
  [Fact]
  public void The_basin_click_on_hardened_metal_gives_up_the_main_channel_and_the_basin() {
    Rig rig = Stand();
    rig.Bed.OnControlInteract("basin", rig.Player.Player);
    BEBehaviorMoltenCell main = Home(rig, BedSlot.MainRow);
    BEBehaviorMoltenCell basin = rig
      .World.GetBlockEntity(SandBedBoxesTests.Origin)!
      .GetBehavior<BEBehaviorMoltenCell>()!;
    main.PushMetalRaw(100, "game:ingot-iron", 20f, rig.World.World);
    basin.PushMetalRaw(50, "game:ingot-iron", 20f, rig.World.World);
    main.UpdateThermal(rig.World.World);
    basin.UpdateThermal(rig.World.World);

    Assert.True(rig.Bed.OnControlInteract("basin", rig.Player.Player));

    Assert.Equal(0, main.CellAmount);
    Assert.Equal(0, basin.CellAmount);
    Assert.Equal(
      30,
      rig.World.Drops.Where(d =>
          d.Collectible.Code.ToString() == "game:metalbit-iron"
        )
        .Sum(d => d.StackSize)
    );
    Assert.Equal(
      BedSlotState.Sand,
      rig.Bed.StateOf(new BedSlot(BedSlot.MainRow))
    );
  }

  private static string[] HelpAt(Rig rig, string control) {
    var sel = new BlockSelection {
      Position = SandBedBoxesTests.Origin.Copy(),
      SelectionBoxId = control,
    };
    var looker = Substitute.For<IPlayer>();
    looker.CurrentBlockSelection.Returns(sel);
    return
    [
      .. rig
        .Block.GetPlacedBlockInteractionHelp(rig.World.World, sel, looker)
        .Select(w => w.ActionLangCode),
    ];
  }

  // Fails when the carve line is offered whatever the slot holds, or dropped from a plain sand row.
  [Fact]
  public void A_plain_sand_row_of_a_finished_bed_offers_the_carve() {
    Rig rig = Stand();

    Assert.Contains("iiex:sandbed-help-carve", HelpAt(rig, "row3"));
    Assert.DoesNotContain("iiex:sandbed-help-harvest", HelpAt(rig, "row3"));
  }

  // Fails when the carve line ignores the carved state: a click on a carved row only refuses.
  [Fact]
  public void A_carved_row_with_no_metal_offers_neither_line() {
    Rig rig = Stand();
    rig.Bed.OnControlInteract("row3", rig.Player.Player);

    string[] help = HelpAt(rig, "row3");

    Assert.DoesNotContain("iiex:sandbed-help-carve", help);
    Assert.DoesNotContain("iiex:sandbed-help-harvest", help);
  }

  // Fails when the carve line ignores construction: an unfinished bed carves nothing.
  [Fact]
  public void An_unfinished_bed_offers_no_carve() {
    Rig rig = Stand(Built - 1);

    Assert.DoesNotContain("iiex:sandbed-help-carve", HelpAt(rig, "row3"));
  }

  // Fails when the harvest line is offered for metal still liquid, where the click only refuses, or
  // dropped for a hardened casting.
  [Theory]
  [InlineData(1500f, false)]
  [InlineData(20f, true)]
  public void The_harvest_line_waits_for_the_metal_to_harden(
    float temperature,
    bool offered
  ) {
    Rig rig = Stand();
    rig.Bed.OnControlInteract("row3", rig.Player.Player);
    BEBehaviorMoltenCell cell = Home(rig, 3);
    cell.PushMetalRaw(
      SandBedLayout.RowCapacity,
      BlockEntitySandCastingBed.PigIronCode,
      temperature,
      rig.World.World
    );
    cell.UpdateThermal(rig.World.World);
    Assert.Equal(offered, cell.IsHardened);

    string[] help = HelpAt(rig, "row3");

    Assert.Equal(offered, help.Contains("iiex:sandbed-help-harvest"));
    Assert.DoesNotContain("iiex:sandbed-help-carve", help);
  }

  // Fails when the help takes the slot from anywhere but the control looked at: row 4's metal shows on row 3.
  [Fact]
  public void The_help_is_of_the_row_looked_at() {
    Rig rig = Stand();
    rig.Bed.OnControlInteract("row4", rig.Player.Player);
    BEBehaviorMoltenCell cell = Home(rig, 4);
    cell.PushMetalRaw(
      SandBedLayout.RowCapacity,
      BlockEntitySandCastingBed.PigIronCode,
      20f,
      rig.World.World
    );
    cell.UpdateThermal(rig.World.World);

    Assert.Contains("iiex:sandbed-help-harvest", HelpAt(rig, "row4"));
    Assert.DoesNotContain("iiex:sandbed-help-harvest", HelpAt(rig, "row3"));
    Assert.Contains("iiex:sandbed-help-carve", HelpAt(rig, "row3"));
  }

  private static readonly string[] InfoKeys =
  [
    "iiex:castingbed-capacity",
    "iiex:castingbed-filling",
    "iiex:castingbed-row",
    "iiex:castingbed-channel",
    "iiex:castingbed-next",
    "iiex:castingbed-pigs-ready",
    "iiex:castingbed-castings-ready",
    "iiex:castingbed-pigs-castings-ready",
    "iiex:castingbed-cooling",
    "iiex:castingbed-basin",
  ];

  private static string Info(Rig rig) {
    TestLang.Init();
    foreach (string key in InfoKeys)
      TestLang
        .Service.Get(key, Arg.Any<object[]>())
        .Returns(ci => key + ":" + string.Join(",", ci.Arg<object[]>()));
    var dsc = new StringBuilder();
    rig.Bed.GetBlockInfo(rig.Player.Player, dsc);
    return dsc.ToString();
  }

  private static string InfoLooking(Rig rig, BlockPos pos, string? id) {
    TestLang.Init();
    foreach (string key in InfoKeys)
      TestLang
        .Service.Get(key, Arg.Any<object[]>())
        .Returns(ci => key + ":" + string.Join(",", ci.Arg<object[]>()));
    var looker = Substitute.For<IPlayer>();
    looker.CurrentBlockSelection.Returns(
      new BlockSelection { Position = pos.Copy(), SelectionBoxId = id }
    );
    var dsc = new StringBuilder();
    rig.Bed.GetBlockInfo(looker, dsc);
    return dsc.ToString();
  }

  private static string[] Lines(string info) =>
    info.Split('\n', StringSplitOptions.RemoveEmptyEntries);

  private static void PourAllSlots(Rig rig) {
    for (int row = 0; row <= 5; row++)
      Pour(rig, row, 100 + row, 20f);
  }

  private static string SlotKey(BedSlot slot) =>
    slot.IsMain
      ? "iiex:castingbed-channel:"
      : $"iiex:castingbed-row:{slot.Row},";

  private static void Pour(Rig rig, int row, int units, float temperature) {
    rig.Bed.OnControlInteract(
      row == 0 ? "basin" : $"row{row}",
      rig.Player.Player
    );
    Home(rig, row)
      .PushMetalRaw(
        units,
        BlockEntitySandCastingBed.PigIronCode,
        temperature,
        rig.World.World
      );
    Home(rig, row).UpdateThermal(rig.World.World);
  }

  // Fails when the ready count goes back to one division of the row's units by a pig: 950 u reads 12, not 9.
  [Fact]
  public void The_hud_counts_the_pigs_a_row_denominates_into() {
    Rig rig = Stand();
    Pour(rig, 3, 950, 20f);

    Assert.Contains("iiex:castingbed-pigs-ready:9\n", Info(rig));
  }

  // Fails when a poured row gets no mould line, or the line reads another row's metal, state or capacity.
  [Fact]
  public void A_poured_row_reads_in_vanillas_mould_line_and_an_empty_one_has_none() {
    Rig rig = Stand();
    Pour(rig, 3, 950, 20f);
    rig.Bed.OnControlInteract("row4", rig.Player.Player);

    string info = InfoLooking(rig, SandBedBoxesTests.Origin, "row3");

    Assert.Contains("iiex:castingbed-row:3,950,1620,hardened,", info);
    Assert.Contains("iiex:castingbed-casts-pigs", info);
    Assert.DoesNotContain("iiex:castingbed-row:4", info);
  }

  // Fails when the hover prints every slot's line, or the line of a slot other than the cell and control
  // looked at: any cell of a row, at any facing, reads that row's line alone, the basin none.
  [Theory]
  [InlineData(0, 3)]
  [InlineData(-3, 0)]
  [InlineData(0, -3)]
  [InlineData(3, 0)]
  public void The_hud_prints_the_slot_line_of_the_control_looked_at(
    int dx,
    int dz
  ) {
    Rig rig = Stand(Built, dx, dz);
    PourAllSlots(rig);
    var seen = new HashSet<BedSlot>();

    foreach (
      (BlockPos cell, BedSlot slot) in rig.Block.SlotCells(
        SandBedBoxesTests.Origin
      )
    ) {
      string? id = rig
        .World.Accessor.GetBlock(cell)
        .GetSelectionBoxes(rig.World.Accessor, cell)
        .OfType<CuboidfWithId>()
        .Select(b => b.Id)
        .FirstOrDefault(i => i == slot.ControlId);
      if (id == null)
        continue;
      string[] slotLines = Lines(InfoLooking(rig, cell, id))
        .Where(l =>
          l.StartsWith("iiex:castingbed-row:")
          || l.StartsWith("iiex:castingbed-channel:")
        )
        .ToArray();
      string only = Assert.Single(slotLines);
      Assert.StartsWith(SlotKey(slot), only);
      seen.Add(slot);
    }

    Assert.Equal(SandBedLayout.Slots.Length, seen.Count);
    Assert.Empty(
      Lines(InfoLooking(rig, SandBedBoxesTests.Origin, "basin"))
        .Where(l => l.StartsWith("iiex:castingbed-row:"))
    );
  }

  // Fails when the basin, a row without metal, no selection or no player prints a slot line.
  [Fact]
  public void Nothing_looked_at_with_metal_prints_no_slot_line() {
    Rig rig = Stand();
    Pour(rig, 3, 100, 20f);
    BlockPos origin = SandBedBoxesTests.Origin;

    foreach (string? id in new[] { "basin", "row4", null })
      Assert.DoesNotContain("castingbed-row", InfoLooking(rig, origin, id));
    Assert.DoesNotContain(
      "castingbed-channel",
      InfoLooking(rig, origin, "basin")
    );
    Assert.DoesNotContain("castingbed-row", Info(rig));
    var dsc = new StringBuilder();
    rig.Bed.GetBlockInfo(null!, dsc);
    Assert.DoesNotContain("castingbed-row", dsc.ToString());
  }

  // Fails when the fullest hover passes six lines, or the pigs and castings stand on two lines.
  [Fact]
  public void The_fullest_hover_is_six_lines() {
    Rig rig = Stand();
    rig.World.RegisterItem(SlagItemDefinitions.MoltenCode, 1500f);
    Pour(rig, 0, SandBedLayout.MainCapacity, 1500f);
    Pour(rig, 1, SandBedLayout.RowCapacity, 20f);
    rig.Bed.OnControlInteract("row2", rig.Player.Player);
    Home(rig, 2)
      .PushMetalRaw(100, SlagItemDefinitions.MoltenCode, 20f, rig.World.World);
    Home(rig, 2).UpdateThermal(rig.World.World);
    Pour(rig, 3, 100, 1500f);
    rig.Bed.OnControlInteract("row4", rig.Player.Player);
    rig.Bed.GetBehavior<BEBehaviorMoltenCell>()!
      .PushMetalRaw(
        100,
        BlockEntitySandCastingBed.PigIronCode,
        1500f,
        rig.World.World
      );

    string[] lines = Lines(InfoLooking(rig, SandBedBoxesTests.Origin, "row1"));

    Assert.Equal(6, lines.Length);
    Assert.StartsWith("iiex:castingbed-basin:", lines[0]);
    Assert.StartsWith("iiex:castingbed-filling:", lines[1]);
    Assert.StartsWith("iiex:castingbed-row:1,", lines[2]);
    Assert.StartsWith("iiex:castingbed-next:", lines[3]);
    Assert.StartsWith("iiex:castingbed-pigs-castings-ready:", lines[4]);
    Assert.StartsWith("iiex:castingbed-cooling:", lines[5]);
  }

  // Fails when the capacity line is dropped, or sums anything but the carved slots: channel and two rows are
  // 555 + 2 x 1620 = 3795 u.
  [Fact]
  public void The_hud_names_what_the_carved_bed_takes_and_how_much_of_it_is_held() {
    Rig rig = Stand();
    rig.Bed.OnControlInteract("basin", rig.Player.Player);
    rig.Bed.OnControlInteract("row1", rig.Player.Player);
    rig.Bed.OnControlInteract("row2", rig.Player.Player);

    Assert.Contains("iiex:castingbed-capacity:3795", Info(rig));

    Pour(rig, 1, 100, 1500f);

    string info = Info(rig);
    Assert.Contains("iiex:castingbed-filling:100,3795", info);
    Assert.DoesNotContain("iiex:castingbed-capacity", info);
  }

  // Fails when the hover names the nearest carved row, not the farthest one that takes the metal next.
  [Fact]
  public void The_hud_names_the_row_filling_next() {
    Rig rig = Stand();
    Pour(rig, 0, SandBedLayout.MainCapacity, 1500f);
    rig.Bed.OnControlInteract("row2", rig.Player.Player);
    rig.Bed.OnControlInteract("row4", rig.Player.Player);
    rig.Bed.GetBehavior<BEBehaviorMoltenCell>()!
      .PushMetalRaw(
        100,
        BlockEntitySandCastingBed.PigIronCode,
        1500f,
        rig.World.World
      );

    Assert.Contains("iiex:castingbed-next:4", Info(rig));
  }

  // Fails when a slag mould reads pigs or the main channel reads anything but lumps.
  [Fact]
  public void A_slot_casts_what_its_metal_and_shape_make() {
    Assert.Equal(
      "iiex:castingbed-casts-pigs",
      BlockEntitySandCastingBed.CastsKey(
        new BedSlot(2),
        BlockEntitySandCastingBed.PigIronCode
      )
    );
    Assert.Equal(
      "iiex:castingbed-casts-bricks",
      BlockEntitySandCastingBed.CastsKey(
        new BedSlot(2),
        SlagItemDefinitions.MoltenCode
      )
    );
    Assert.Equal(
      "iiex:castingbed-casts-lumps",
      BlockEntitySandCastingBed.CastsKey(
        new BedSlot(BedSlot.MainRow),
        BlockEntitySandCastingBed.PigIronCode
      )
    );
  }

  // Fails when a tick pulls before it flows: the canal's first 100 u then run on to the channel in the same
  // tick, and two ticks read basin 0, channel 200.
  [Fact]
  public void A_tick_flows_the_basin_on_before_it_pulls_from_a_canal() {
    Rig rig = Stand();
    rig.Bed.OnControlInteract("basin", rig.Player.Player);
    BlockPos pos = SandBedBoxesTests.Origin.WestCopy();
    var block = TestBlocks.Configure(
      CanalShapes.Shaped(new BlockMoltenCanal()),
      "iiex:molten-canal-straight-ew",
      143,
      ("type", "straight"),
      ("orientation", "ew")
    );
    block.SetNetworkTypeForTest("straight");
    block.ApplyOrientationForTest("ew");
    var canal = new BlockEntityMoltenCanal { Pos = pos.Copy(), Block = block };
    rig.World.Place(pos, block, canal);
    rig.World.Attach(canal);
    int capacity = IiexValues.CanalDefaultUnitCapacity;
    IiexValues.Edit(c => c.CanalDefaultUnitCapacity = 300);
    try {
      canal.PushMetalRaw(
        300,
        BlockEntitySandCastingBed.PigIronCode,
        1500f,
        rig.World.World
      );

      ReflectionHelpers.Invoke(rig.Bed, "OnServerTick", 1f);
      ReflectionHelpers.Invoke(rig.Bed, "OnServerTick", 1f);
    } finally {
      IiexValues.Edit(c => c.CanalDefaultUnitCapacity = capacity);
    }

    Assert.Equal(100, rig.Bed.GetBehavior<BEBehaviorMoltenCell>()!.CellAmount);
    Assert.Equal(100, Home(rig, BedSlot.MainRow).CellAmount);
  }

  // Fails when a row's surface is one level over its units: 950 u then reads the sow at 270/950-of-capacity
  // and the furrows all alike, not the sow full, nine furrows full and the tenth at 5 of 75.
  [Fact]
  public void A_rows_surface_fills_the_sow_then_each_furrow_as_the_harvest_counts() {
    Assert.Equal(1f, BlockEntitySandCastingBed.RowPartFill(950, 0));
    for (int furrow = 1; furrow <= 9; furrow++)
      Assert.Equal(1f, BlockEntitySandCastingBed.RowPartFill(950, furrow));
    Assert.Equal(5f / 75f, BlockEntitySandCastingBed.RowPartFill(950, 10));
    for (int furrow = 11; furrow <= SandBedLayout.FurrowsPerSow; furrow++)
      Assert.Equal(0f, BlockEntitySandCastingBed.RowPartFill(950, furrow));
    Assert.Equal(0.5f, BlockEntitySandCastingBed.RowPartFill(135, 0));
    Assert.Equal(0f, BlockEntitySandCastingBed.RowPartFill(135, 1));
  }

  // Fails when the basin line or a slot line prints a figure for cold metal (mutant: either back to ExMeasure).
  [Fact]
  public void Cold_metal_in_the_bed_reads_cold_and_no_figure() {
    Rig rig = Stand();
    Pour(rig, 3, 950, 15f);
    Basin(rig)
      .PushMetalRaw(
        100,
        BlockEntitySandCastingBed.PigIronCode,
        15f,
        rig.World.World
      );

    Assert.Contains(
      "iiex:castingbed-basin:100,exlib:metalstate-cold\n",
      Info(rig)
    );
    string row = Lines(InfoLooking(rig, SandBedBoxesTests.Origin, "row3"))
      .Single(line => line.StartsWith("iiex:castingbed-row:"));
    Assert.Contains("exlib:metalstate-cold", row);
  }
}
