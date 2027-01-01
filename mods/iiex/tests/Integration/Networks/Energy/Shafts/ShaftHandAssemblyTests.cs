using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib;
using ExpandedLib.Assembling;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy.Belts;
using IronIndustryExpanded.Networks.Energy.Shafts;
using IronIndustryExpanded.Networks.Energy.Shafts.Gears;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shaft, the wall box, the bevel and the pulley are fitted only through the hand assembly handler: what a placement or a fit spends, what refuses outside the handler, and what a take-off returns.</summary>
[Collection(IiexWorldCollection.Name)]
public class ShaftHandAssemblyTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private const string ShaftCode = "iiex:mpenergy-shaft-main-ns";
  private const string WallBoxCode = "iiex:castiron-wallboxmain-red-ns";

  private readonly TestWorld _world = shared.World;

  private Block Get(string code) {
    Block block = _world.World.GetBlock(new AssetLocation(code));
    block.OnLoaded(_world.Api);
    return block;
  }

  private BlockPos Ground() {
    BlockPos ground = shared.Cell(4);
    _world.Place(
      ground,
      _world.World.GetBlock(new AssetLocation("game:rock-granite"))
    );
    return ground;
  }

  private ItemStack Stack(string code, int count = 1) =>
    new(_world.World.GetItem(new AssetLocation(code)), count);

  private TestPlayer Survivor(BlockPos cell, int keys) {
    TestPlayer player = _world.Player();
    player.GameMode = EnumGameMode.Survival;
    player.Entity.Pos.SetPos(cell.X + 0.5, cell.Y + 0.5, cell.Z + 3.5);
    player.OffHandSlot.Itemstack = Stack("game:hammer-iron");
    player.Hotbar[1].Itemstack = keys > 0 ? Stack("iiex:shaftkey", keys) : null;
    return player;
  }

  private bool TryPlace(
    TestPlayer player,
    Block block,
    BlockPos ground,
    out string failure
  ) {
    failure = "";
    return block.TryPlaceBlock(
      _world.World,
      player.Player,
      new ItemStack(block),
      new BlockSelection {
        Position = ground.Copy(),
        Face = BlockFacing.UP,
        HitPosition = new Vec3d(0.5, 0.5, 0.5),
      },
      ref failure
    );
  }

  // The shaft stands in the cell above the ground, put there by a creative placement.
  private BlockPos Shaft() {
    BlockPos ground = Ground();
    BlockPos cell = ground.UpCopy();
    TestPlayer maker = _world.Player();
    maker.GameMode = EnumGameMode.Creative;
    maker.Entity.Pos.SetPos(cell.X + 0.5, cell.Y + 0.5, cell.Z + 3.5);
    Assert.True(TryPlace(maker, Get(ShaftCode), ground, out _));
    Assert.IsType<BlockCastIronShaft>(
      _world.World.BlockAccessor.GetBlock(cell)
    );
    return cell;
  }

  // Two shafts beside the cell, each on a floor of its own, so a pulley on the cell has two supports to span from.
  private BlockPos Anchored() {
    BlockPos cell = Shaft();
    for (int dz = -2; dz <= -1; dz++) {
      BlockPos beside = cell.AddCopy(0, 0, dz);
      _world.Place(
        beside.DownCopy(),
        _world.World.GetBlock(new AssetLocation("game:rock-granite"))
      );
      _world.World.BlockAccessor.SetBlock(
        _world.World.GetBlock(new AssetLocation(ShaftCode)).BlockId,
        beside
      );
    }
    return cell;
  }

  private object? Reflect(string type, string method, params object[] args) =>
    typeof(HandAssemblySpec)
      .Assembly.GetType("ExpandedLib.Assembling." + type)!
      .GetMethod(method)!
      .Invoke(null, args);

  private object NewPacket(
    string type,
    params (string Name, object Value)[] set
  ) {
    object packet = System.Activator.CreateInstance(
      typeof(HandAssemblySpec).Assembly.GetType(
        "ExpandedLib.Assembling." + type
      )!
    )!;
    foreach ((string name, object value) in set)
      packet.GetType().GetField(name)!.SetValue(packet, value);
    return packet;
  }

  private string? Fit(
    TestPlayer player,
    BlockPos cell,
    string itemCode,
    double hitZ = 0.5,
    double hitX = 0.5
  ) {
    object packet = NewPacket(
      "AssemblyFit",
      ("X", cell.X),
      ("Y", cell.Y),
      ("Z", cell.Z),
      ("HitX", hitX),
      ("HitY", 0.5),
      ("HitZ", hitZ),
      ("Slot", player.ActiveNumber),
      ("ItemCode", itemCode)
    );
    object? result = Reflect(
      "HandAssemblyServer",
      "Fit",
      _world.World,
      player.Player,
      packet
    );
    return result?.GetType().GetField("Code")!.GetValue(result) as string;
  }

  private BEBehaviorAssembled Record(BlockPos cell) =>
    Assert.IsType<BEBehaviorAssembled>(
      _world
        .World.BlockAccessor.GetBlockEntity(cell)
        ?.GetBehavior<BEBehaviorAssembled>()
    );

  private static int Keys(TestPlayer player) =>
    player
      .Hotbar.Where(s => s.Itemstack?.Collectible.Code.Path == "shaftkey")
      .Sum(s => s.StackSize);

  // Fails when a shaft joint is paid other than one key (mutant: perJoint 0 in BlockCastIronShaft.Assembled).
  [Fact]
  public void A_shaft_joint_spends_one_key() {
    BlockPos standing = Shaft();
    BlockPos north = standing.NorthCopy();
    _world.Place(
      north.DownCopy(),
      _world.World.GetBlock(new AssetLocation("game:rock-granite"))
    );
    _world.World.BlockAccessor.SetBlock(
      _world.World.GetBlock(new AssetLocation(ShaftCode)).BlockId,
      north
    );
    BlockPos cell = standing.SouthCopy();
    TestPlayer player = Survivor(cell, 4);
    Block shaft = Get(ShaftCode);
    player.Hold(new ItemStack(shaft));
    object packet = NewPacket(
      "AssemblyFix",
      ("X", standing.X),
      ("Y", standing.Y),
      ("Z", standing.Z),
      ("Face", BlockFacing.SOUTH.Index),
      ("HitX", 0.5),
      ("HitY", 0.5),
      ("HitZ", 0.5),
      ("Slot", player.ActiveNumber),
      ("PartCode", shaft.Code.ToString()),
      ("CandidateCode", shaft.Code.ToString())
    );

    object? result = Reflect(
      "HandAssemblyServer",
      "Fix",
      _world.World,
      player.Player,
      packet
    );

    Assert.Null(result);
    Assert.Equal(3, Keys(player));
    Assert.IsType<BlockCastIronShaft>(
      _world.World.BlockAccessor.GetBlock(cell)
    );
  }

  // Fails when the two joints of one shaft are paid as one stack, so that both hold the first kind (mutant: HandAssemblyServer.Fix takes the whole cost for the first joint and clones it for the second).
  [Fact]
  public void A_shaft_between_two_paid_with_a_key_and_a_half_records_one_of_each() {
    BlockPos north = Shaft();
    BlockPos cell = north.SouthCopy();
    BlockPos south = cell.SouthCopy();
    _world.Place(
      south.DownCopy(),
      _world.World.GetBlock(new AssetLocation("game:rock-granite"))
    );
    _world.World.BlockAccessor.SetBlock(Get(ShaftCode).BlockId, south);
    TestPlayer player = Survivor(cell, 1);
    player.Hotbar[2].Itemstack = Stack("iiex:smallsquarehalf", 1);
    Block shaft = Get(ShaftCode);
    player.Hold(new ItemStack(shaft));

    object? result = Reflect(
      "HandAssemblyServer",
      "Fix",
      _world.World,
      player.Player,
      NewPacket(
        "AssemblyFix",
        ("X", north.X),
        ("Y", north.Y),
        ("Z", north.Z),
        ("Face", BlockFacing.SOUTH.Index),
        ("HitX", 0.5),
        ("HitY", 0.5),
        ("HitZ", 0.5),
        ("Slot", player.ActiveNumber),
        ("PartCode", shaft.Code.ToString()),
        ("CandidateCode", shaft.Code.ToString())
      )
    );

    Assert.Null(result);
    Assert.Equal(0, Keys(player) + Held(player, "smallsquarehalf"));
    Assert.Equal(
      ["iiex:shaftkey 1", "iiex:smallsquarehalf 1"],
      new[] { BlockFacing.NORTH, BlockFacing.SOUTH }
        .Select(end => Record(cell).FastenerAt(end)!)
        .Select(s => $"{s.Collectible.Code} {s.StackSize}")
        .Order(StringComparer.Ordinal)
    );
  }

  // Fails when a span refusal reaches the player as one code with its counts glued on (mutant: HandAssemblyServer.Refusal skips SplitFailure).
  [Fact]
  public void A_shaft_fixed_past_the_overhang_is_refused_with_its_code_and_counts_apart() {
    BlockPos standing = Shaft();
    BlockPos end = standing.AddCopy(0, 0, 2);
    foreach (BlockPos free in new[] { standing.SouthCopy(), end })
      _world.World.BlockAccessor.SetBlock(Get(ShaftCode).BlockId, free);
    BlockPos cell = end.SouthCopy();
    TestPlayer player = Survivor(cell, 4);
    Block shaft = Get(ShaftCode);
    player.Hold(new ItemStack(shaft));
    object packet = NewPacket(
      "AssemblyFix",
      ("X", end.X),
      ("Y", end.Y),
      ("Z", end.Z),
      ("Face", BlockFacing.SOUTH.Index),
      ("HitX", 0.5),
      ("HitY", 0.5),
      ("HitZ", 0.5),
      ("Slot", player.ActiveNumber),
      ("PartCode", shaft.Code.ToString()),
      ("CandidateCode", shaft.Code.ToString())
    );

    object result = Reflect(
      "HandAssemblyServer",
      "Fix",
      _world.World,
      player.Player,
      packet
    )!;

    Assert.Equal(
      "iiex-shaft-overhang",
      result.GetType().GetField("Code")!.GetValue(result)
    );
    Assert.Equal(
      new[] { "3", "2" },
      (string[])result.GetType().GetField("Args")!.GetValue(result)!
    );
    Assert.Equal(4, Keys(player));
  }

  // Fails when a survival shaft placement outside the handler lands (mutant: .HandAssembly dropped from BlockCastIronShaft.Assembled).
  [Fact]
  public void A_shaft_placed_outside_the_handler_is_refused() {
    BlockPos ground = Ground();
    BlockPos cell = ground.UpCopy();
    TestPlayer player = Survivor(cell, 4);

    bool placed = TryPlace(player, Get(ShaftCode), ground, out string failure);

    Assert.False(placed);
    Assert.Equal("__ignore__", failure);
    Assert.Equal(0, _world.World.BlockAccessor.GetBlock(cell).Id);
    Assert.Equal(4, Keys(player));
  }

  // Fails when a survival wall box placement outside the handler lands (mutant: the Assembled wrap dropped from BlockShaftWallBox.SkinDef).
  [Fact]
  public void A_wall_box_placed_outside_the_handler_is_refused() {
    BlockPos ground = Ground();
    BlockPos cell = ground.UpCopy();
    TestPlayer player = Survivor(cell, 4);

    bool placed = TryPlace(
      player,
      Get(WallBoxCode),
      ground,
      out string failure
    );

    Assert.False(placed);
    Assert.Equal("__ignore__", failure);
    Assert.Equal(0, _world.World.BlockAccessor.GetBlock(cell).Id);
    Assert.Equal(4, Keys(player));
  }

  // Fails when a pulley fit is free (mutant: perFit 0 in BlockCastIronShaft.Assembled).
  [Fact]
  public void A_pulley_fit_spends_a_key() {
    BlockPos cell = Anchored();
    TestPlayer player = Survivor(cell, 4);
    player.Hold(Stack("iiex:pulley-1-main"));
    string? refusal = Fit(player, cell, "iiex:pulley-1-main");

    Assert.Null(refusal);
    Assert.True(
      _world
        .World.BlockAccessor.GetBlockEntity(cell)!
        .GetBehavior<BEBehaviorPulley>()!
        .Fitted
    );
    Assert.Equal(3, Keys(player));
    Assert.Equal(1, Record(cell).Joint?.StackSize);
  }

  private string? TakeOff(
    TestPlayer player,
    BlockPos cell,
    double hitX = 0.5,
    double hitZ = 0.5,
    double hitY = 0.5
  ) {
    object packet = NewPacket(
      "AssemblyTakeOff",
      ("X", cell.X),
      ("Y", cell.Y),
      ("Z", cell.Z),
      ("HitX", hitX),
      ("HitY", hitY),
      ("HitZ", hitZ)
    );
    object? result = Reflect(
      "HandAssemblyServer",
      "TakeOff",
      _world.World,
      player.Player,
      packet
    );
    return result?.GetType().GetField("Code")!.GetValue(result) as string;
  }

  private ItemStack Crowbar() => CrowbarTool.In(_world);

  private int Held(TestPlayer player, string path) =>
    player
      .Hotbar.Where(s => s.Itemstack?.Collectible.Code.Path == path)
      .Sum(s => s.StackSize);

  private bool Click(TestPlayer player, Block block, BlockPos cell) =>
    block.OnBlockInteractStart(
      _world.World,
      player.Player,
      new BlockSelection { Position = cell }
    );

  private static void Told(TestPlayer player, string code) =>
    player
      .ServerPlayer!.Received()
      .SendIngameError(code, Arg.Any<string>(), Arg.Any<object[]>());

  // The shaft stands fixed with two joint keys in its record.
  private BlockPos FixedShaft() {
    BlockPos cell = Shaft();
    Record(cell).Fixed = true;
    Record(cell).Joint = Stack("iiex:shaftkey", 2);
    return cell;
  }

  // Fails when a fixed shaft is not taken off by the crowbar or the crowbar is not worn (mutant: BlockCastIronShaft.Assembled without takeOff).
  [Fact]
  public void The_crowbar_takes_a_fixed_shaft_off_and_wears() {
    BlockPos cell = FixedShaft();
    TestPlayer player = Survivor(cell, 0);
    player.Sneaking = true;
    ItemStack crowbar = Crowbar();
    player.Hold(crowbar);

    string? refusal = TakeOff(player, cell);

    Assert.Null(refusal);
    Assert.Equal(0, _world.World.BlockAccessor.GetBlock(cell).Id);
    Assert.Equal(2, Held(player, "shaftkey"));
    Assert.Equal(
      CrowbarTool.Durability - 1,
      CrowbarTool.Remaining(player.ActiveSlot.Itemstack!)
    );
  }

  // Fails when a crowbar click on a fixed piece says nothing (mutant: .Rule("fixed", FixedClick) dropped
  // from BlockCastIronShaft for the shaft row, from BlockCastIronBevel for the bevel row).
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_click_with_the_crowbar_on_a_fixed_piece_says_it_is_fixed(
    bool bevel
  ) {
    BlockPos cell = Shaft();
    TestPlayer player = Survivor(cell, 4);
    if (bevel) {
      player.Hold(Stack(BlockCastIronBevel.GearItemCode));
      Assert.Null(Fit(player, cell, BlockCastIronBevel.GearItemCode));
    }
    Record(cell).Fixed = true;
    Block block = _world.World.BlockAccessor.GetBlock(cell);
    Assert.Equal(bevel, block is BlockCastIronBevel);
    player.Hold(Crowbar());

    Assert.True(Click(player, block, cell));

    Told(player, "exlib-handassembly-fixed");
  }

  // Fails when the hammer takes a fixed shaft off (mutant: BlockCastIronShaft.Assembled with takeOff "game:hammer-*").
  [Fact]
  public void The_hammer_takes_nothing_off_a_fixed_shaft() {
    BlockPos cell = FixedShaft();
    TestPlayer player = Survivor(cell, 0);
    player.Sneaking = true;
    player.Hold(Stack("game:hammer-iron"));

    string? refusal = TakeOff(player, cell);

    Assert.Equal("exlib-handassembly-needstoolmain", refusal);
    Assert.IsType<BlockCastIronShaft>(
      _world.World.BlockAccessor.GetBlock(cell)
    );
    Assert.Equal(2, Record(cell).Joint?.StackSize);
    Assert.Equal(0, Held(player, "shaftkey"));
  }

  // Fails when the pulley's removal is not served so the whole piece comes off (mutant: BlockCastIronPulleyShaft.FittedAt answers null), or the pulley's take-off leaves the block (mutant: BEBehaviorPulley.TakeOff returns before the exchange), or the shaft's own keys leave with it (mutant: the take-off clears record.Joint).
  [Fact]
  public void The_crowbar_takes_a_fitted_pulley_off_with_one_key() {
    BlockPos cell = Anchored();
    Record(cell).Joint = Stack("iiex:shaftkey", 2);
    TestPlayer player = Survivor(cell, 4);
    player.Hold(Stack("iiex:pulley-1-main"));
    Assert.Null(Fit(player, cell, "iiex:pulley-1-main"));
    Assert.Equal(3, Keys(player));
    Assert.Equal(3, Record(cell).Joint?.StackSize);
    player.Sneaking = true;
    player.Hold(Crowbar());

    string? refusal = TakeOff(player, cell);

    Assert.Null(refusal);
    Assert.Equal(4, Keys(player));
    Assert.Equal(1, Held(player, "pulley-1-main"));
    Assert.Equal(2, Record(cell).Joint?.StackSize);
    Assert.False(
      _world
        .World.BlockAccessor.GetBlockEntity(cell)!
        .GetBehavior<BEBehaviorPulley>()!
        .Fitted
    );
    Assert.Equal(
      "mpenergy-shaft-main-ns",
      _world.World.BlockAccessor.GetBlock(cell).Code.Path
    );
    Assert.Equal(
      CrowbarTool.Durability - 1,
      CrowbarTool.Remaining(player.ActiveSlot.Itemstack!)
    );
  }

  // Fails when a creative take-off gives no pulley, gives a key, or takes one of the shaft's own keys out of
  // its record for the key a creative fit never spent.
  [Fact]
  public void A_creative_take_off_gives_the_pulley_and_keeps_the_shafts_keys() {
    BlockPos cell = Anchored();
    Record(cell).Joint = Stack("iiex:shaftkey", 2);
    TestPlayer player = Survivor(cell, 0);
    player.GameMode = EnumGameMode.Creative;
    player.Hold(Stack("iiex:pulley-1-main"));
    Assert.Null(Fit(player, cell, "iiex:pulley-1-main"));
    Assert.Equal(2, Record(cell).Joint?.StackSize);
    player.Sneaking = true;
    player.Hold(Crowbar());

    string? refusal = TakeOff(player, cell);

    Assert.Null(refusal);
    Assert.Equal(1, Held(player, "pulley-1-main"));
    Assert.Equal(0, Keys(player));
    Assert.Equal(2, Record(cell).Joint?.StackSize);
    Assert.Equal(
      "mpenergy-shaft-main-ns",
      _world.World.BlockAccessor.GetBlock(cell).Code.Path
    );
  }

  // Fails when the gear fit row shows the off-hand hammer instead of the gear it spends (mutant: BlockCastIronShaft.WithGearFitHelp lists the hammer stacks).
  [Fact]
  public void The_gear_fit_row_shows_the_gear_it_spends() {
    BlockPos cell = Shaft();
    TestPlayer player = Survivor(cell, 4);
    player.Hold(Stack("iiex:bevelgear"));

    WorldInteraction[] help = _world
      .World.BlockAccessor.GetBlock(cell)
      .GetPlacedBlockInteractionHelp(
        _world.World,
        new BlockSelection { Position = cell },
        player.Player
      );

    WorldInteraction line = Assert.Single(
      help,
      i => i.ActionLangCode == "iiex:blockhelp-gear-fit"
    );
    Assert.Equal("shift", line.HotKeyCode);
    Assert.Equal(
      "iiex:bevelgear",
      Assert.Single(line.Itemstacks!).Collectible.Code.ToString()
    );
  }

  // Fails when a fitted pulley's take-off line names the hammer or no tool (mutant: BlockCastIronShaft.Assembled without takeOff).
  [Fact]
  public void A_fitted_pulley_lists_its_take_off_with_the_crowbar() {
    BlockPos cell = Anchored();
    Record(cell).Joint = Stack("iiex:shaftkey", 2);
    TestPlayer player = Survivor(cell, 4);
    player.Hold(Stack("iiex:pulley-1-main"));
    Assert.Null(Fit(player, cell, "iiex:pulley-1-main"));
    Record(cell).Fixed = true;

    WorldInteraction[] help = _world
      .World.BlockAccessor.GetBlock(cell)
      .GetPlacedBlockInteractionHelp(
        _world.World,
        new BlockSelection { Position = cell },
        player.Player
      );

    WorldInteraction line = Assert.Single(
      help,
      i => i.ActionLangCode == ExlibLang.BlockhelpHandassemblyTakeoff
    );
    Assert.NotEmpty(line.Itemstacks);
    Assert.All(
      line.Itemstacks,
      s => Assert.StartsWith("crowbar-", s.Collectible.Code.Path)
    );
  }

  // Fails when a sneaking empty hand takes an unbelted pulley off (mutant: BEBehaviorPulley.OnClick takes any fitted pulley and takes it off when unbelted).
  [Fact]
  public void An_empty_sneak_click_leaves_an_unbelted_pulley_fitted() {
    BlockPos cell = Anchored();
    TestPlayer player = Survivor(cell, 4);
    player.Hold(Stack("iiex:pulley-1-main"));
    Assert.Null(Fit(player, cell, "iiex:pulley-1-main"));
    player.Entity.Controls.ShiftKey = true;
    Block block = _world.World.BlockAccessor.GetBlock(cell);

    block.OnBlockInteractStart(
      _world.World,
      player.Player,
      new BlockSelection { Position = cell }
    );

    Assert.True(
      _world
        .World.BlockAccessor.GetBlockEntity(cell)!
        .GetBehavior<BEBehaviorPulley>()!
        .Fitted
    );
    Assert.Equal(3, Keys(player));
  }

  // Fails when a bevel swap loses the keys the shaft was joined with (mutant: the record copy dropped from BlockCastIronShaft's IHandFitCellTarget.Fit).
  [Fact]
  public void A_bevel_fit_keeps_the_joint_keys() {
    BlockPos cell = Shaft();
    Record(cell).Joint = Stack("iiex:shaftkey", 2);
    TestPlayer player = Survivor(cell, 4);
    player.Hold(Stack(BlockCastIronBevel.GearItemCode));

    string? refusal = Fit(player, cell, BlockCastIronBevel.GearItemCode);

    Assert.Null(refusal);
    Assert.IsType<BlockCastIronBevel>(
      _world.World.BlockAccessor.GetBlock(cell)
    );
    Assert.Equal(3, Record(cell).Joint?.StackSize);
    Assert.Equal(3, Keys(player));
  }

  // Fails when the through gear is keyed to the positive face whatever end was aimed (mutant: BlockCastIronShaft.ThroughEndAt answers BevelJunction.Positive).
  [Theory]
  [InlineData(0.1, "north")]
  [InlineData(0.9, "south")]
  public void A_gear_fitted_on_a_plain_shaft_is_keyed_to_the_aimed_end(
    double hitZ,
    string end
  ) {
    BlockPos cell = Shaft();
    TestPlayer player = Survivor(cell, 4);
    player.Hold(Stack(BlockCastIronBevel.GearItemCode, 2));

    string? refusal = Fit(player, cell, BlockCastIronBevel.GearItemCode, hitZ);

    Assert.Null(refusal);
    var bevel = Assert.IsType<BlockEntityCastIronBevel>(
      _world.World.BlockAccessor.GetBlockEntity(cell)
    );
    Assert.Equal(BlockFacing.FromCode(end), bevel.ThroughEnd);
    Assert.Empty(bevel.BranchGears);
    Assert.Equal(3, Keys(player));
    Assert.Equal(1, player.ActiveSlot.StackSize);
  }

  // Fails when the wall box takes the gear path of the plain shaft (mutant: BlockShaftWallBox.GearPlan override dropped).
  [Fact]
  public void A_bevel_gear_on_a_wall_box_is_refused_by_the_handler() {
    BlockPos cell = Ground().UpCopy();
    _world.Place(cell, Get(WallBoxCode));
    TestPlayer player = Survivor(cell, 4);
    player.Hold(Stack(BlockCastIronBevel.GearItemCode, 2));

    string? refusal = Fit(player, cell, BlockCastIronBevel.GearItemCode);

    Assert.Equal(BlockShaftWallBox.BevelRefusal, refusal);
    Assert.IsType<BlockShaftWallBox>(_world.World.BlockAccessor.GetBlock(cell));
    Assert.Equal(2, player.ActiveSlot.StackSize);
    Assert.Equal(4, Keys(player));
  }

  // Fails when a bevel fits a cell with no floor, wall, ceiling or carrier (mutant: BlockCastIronShaft.GearPlan skips the ShaftSupports.Supported check).
  [Fact]
  public void A_bevel_is_refused_on_an_unsupported_cell_and_nothing_is_spent() {
    BlockPos cell = Shaft();
    Record(cell).Joint = Stack("iiex:shaftkey", 2);
    _world.World.BlockAccessor.SetBlock(0, cell.DownCopy());
    Block shaft = _world.World.BlockAccessor.GetBlock(cell);
    TestPlayer player = Survivor(cell, 4);
    player.Hold(Stack(BlockCastIronBevel.GearItemCode, 2));

    string? refusal = Fit(player, cell, BlockCastIronBevel.GearItemCode);

    Assert.Equal("iiex-bevel-unsupported", refusal);
    Assert.Same(shaft, _world.World.BlockAccessor.GetBlock(cell));
    Assert.Equal(2, player.ActiveSlot.StackSize);
    Assert.Equal(4, Keys(player));
    Assert.Equal(2, Record(cell).Joint?.StackSize);
  }

  // The cell has no floor of its own; the ns shaft beside it at dz stands on one when floored, and hangs bare otherwise.
  private BlockPos FloorlessBeside(int dz, bool floored) {
    BlockPos cell = Shaft();
    _world.World.BlockAccessor.SetBlock(0, cell.DownCopy());
    BlockPos beside = cell.AddCopy(0, 0, dz);
    if (floored)
      _world.Place(
        beside.DownCopy(),
        _world.World.GetBlock(new AssetLocation("game:rock-granite"))
      );
    _world.World.BlockAccessor.SetBlock(Get(ShaftCode).BlockId, beside);
    return cell;
  }

  // Fails when a bevel is refused on a floorless cell whose through neighbour stands (mutant: BlockCastIronShaft.GearPlan reads only ShaftSupports.Supported of its own cell, or BevelFits drops the neighbour check).
  [Theory]
  [InlineData(-1)]
  [InlineData(1)]
  public void A_bevel_fits_a_floorless_cell_beside_a_supported_shaft_cell(
    int dz
  ) {
    BlockPos cell = FloorlessBeside(dz, true);
    TestPlayer player = Survivor(cell, 4);
    player.Hold(Stack(BlockCastIronBevel.GearItemCode, 2));

    string? refusal = Fit(player, cell, BlockCastIronBevel.GearItemCode);

    Assert.Null(refusal);
    Assert.IsType<BlockCastIronBevel>(
      _world.World.BlockAccessor.GetBlock(cell)
    );
    Assert.Equal(1, player.ActiveSlot.StackSize);
  }

  // Fails when a neighbour that is itself unsupported lets a bevel fit (mutant: BevelFits answers true for any joined neighbour).
  [Fact]
  public void A_bevel_is_refused_beside_a_shaft_cell_that_is_not_supported_either() {
    BlockPos cell = FloorlessBeside(-1, false);
    TestPlayer player = Survivor(cell, 4);
    player.Hold(Stack(BlockCastIronBevel.GearItemCode, 2));

    string? refusal = Fit(player, cell, BlockCastIronBevel.GearItemCode);

    Assert.Equal("iiex-bevel-unsupported", refusal);
    Assert.Equal(2, player.ActiveSlot.StackSize);
  }

  // A fitted bevel on a shaft with a we shaft on each side, its through gear on the end the hit at hitZ points at.
  private BlockPos Bevel(TestPlayer player, double hitZ, int gears) {
    BlockPos cell = Shaft();
    foreach (BlockFacing side in new[] { BlockFacing.EAST, BlockFacing.WEST }) {
      _world.World.BlockAccessor.SetBlock(
        Get("iiex:mpenergy-shaft-main-we").BlockId,
        cell.AddCopy(side)
      );
    }
    player.Entity.Pos.SetPos(cell.X + 0.5, cell.Y + 0.5, cell.Z + 3.5);
    player.Hold(Stack(BlockCastIronBevel.GearItemCode, gears));
    Assert.Null(Fit(player, cell, BlockCastIronBevel.GearItemCode, hitZ));
    return cell;
  }

  // Fails when a branch fit moves the through gear or spends other than one key and one gear (mutant: BlockCastIronBevel's Fit sets ThroughEnd to the positive face of the axis after storing a branch).
  [Fact]
  public void A_gear_on_the_plain_shaft_then_one_on_a_branch_spends_two_keys_and_stores_two_gears() {
    TestPlayer player = Survivor(new BlockPos(0, 0, 0), 4);
    BlockPos cell = Bevel(player, 0.1, 3);
    var bevel = Assert.IsType<BlockEntityCastIronBevel>(
      _world.World.BlockAccessor.GetBlockEntity(cell)
    );
    Assert.Equal(BlockFacing.NORTH, bevel.ThroughEnd);

    string? refusal = Fit(
      player,
      cell,
      BlockCastIronBevel.GearItemCode,
      0.5,
      0.95
    );

    Assert.Null(refusal);
    Assert.Equal(BlockFacing.NORTH, bevel.ThroughEnd);
    Assert.Equal([BlockFacing.EAST], bevel.BranchGears);
    Assert.Equal(2, Keys(player));
    Assert.Equal(1, player.ActiveSlot.StackSize);
  }

  // Fails when a third gear on the opposite branch is refused or a fourth is taken (mutant: the HasGearAt row dropped from BlockCastIronBevel.Refusal).
  [Fact]
  public void The_opposite_branch_takes_a_third_gear_and_a_fourth_is_refused_geared() {
    TestPlayer player = Survivor(new BlockPos(0, 0, 0), 4);
    BlockPos cell = Bevel(player, 0.1, 4);
    Assert.Null(Fit(player, cell, BlockCastIronBevel.GearItemCode, 0.5, 0.95));
    Assert.Null(Fit(player, cell, BlockCastIronBevel.GearItemCode, 0.5, 0.05));

    string? refusal = Fit(
      player,
      cell,
      BlockCastIronBevel.GearItemCode,
      0.5,
      0.05
    );

    Assert.Equal("iiex-bevel-geared", refusal);
    var bevel = Assert.IsType<BlockEntityCastIronBevel>(
      _world.World.BlockAccessor.GetBlockEntity(cell)
    );
    Assert.Equal(3, bevel.GearCount);
    Assert.Equal(1, Keys(player));
    Assert.Equal(1, player.ActiveSlot.StackSize);
  }

  // Fails when a plain click with a gear in survival still swaps the shaft (mutant: the pre-handler fit kept in BlockCastIronShaft.OnBlockInteractStart).
  [Fact]
  public void A_plain_click_with_a_gear_in_survival_fits_nothing() {
    BlockPos cell = Shaft();
    Block shaft = _world.World.BlockAccessor.GetBlock(cell);
    TestPlayer player = Survivor(cell, 4);
    player.Hold(Stack(BlockCastIronBevel.GearItemCode, 2));

    shaft.OnBlockInteractStart(
      _world.World,
      player.Player,
      new BlockSelection { Position = cell }
    );

    Assert.Same(shaft, _world.World.BlockAccessor.GetBlock(cell));
    Assert.Equal(2, player.ActiveSlot.StackSize);
    Assert.Equal(4, Keys(player));
  }

  // Fails when a strip leaves its key in the joint record, or a new gear cannot mend the face (mutant: Strip skips the KeepGearKeys(-1) call; or Strip drops the branch without clearing it from BranchGears).
  [Fact]
  public void A_stripped_branch_loses_its_key_and_a_new_gear_mends_it() {
    TestPlayer player = Survivor(new BlockPos(0, 0, 0), 4);
    BlockPos cell = GearedBevel(player, BlockFacing.EAST);
    BlockEntityCastIronBevel bevel = BevelAt(cell);
    int jointBefore = Record(cell).Joint!.StackSize;
    int keysBefore = Keys(player);

    bevel.Strip(BlockFacing.EAST);

    Assert.Same(bevel, BevelAt(cell));
    Assert.Equal(BlockFacing.NORTH, bevel.ThroughEnd);
    Assert.Empty(bevel.BranchGears);
    Assert.True(Record(cell).Fixed);
    Assert.Equal(jointBefore - 1, Record(cell).Joint?.StackSize);
    Assert.Equal(2, Spawned("metalbit-castiron"));
    Assert.Equal(keysBefore, Keys(player));

    player.Sneaking = false;
    player.Hold(Stack(BlockCastIronBevel.GearItemCode, 1));
    Assert.Null(Fit(player, cell, BlockCastIronBevel.GearItemCode, 0.5, 0.95));

    Assert.Equal([BlockFacing.EAST], bevel.BranchGears);
    Assert.Equal(keysBefore - 1, Keys(player));
    Assert.Equal(jointBefore, Record(cell).Joint?.StackSize);
    Assert.Equal(0, player.ActiveSlot.StackSize);
  }

  // A survival bevel with its through gear on the north end and the given branch gears, fixed, the player sneaking with the crowbar; each gear spent one key.
  private BlockPos GearedBevel(TestPlayer player, params BlockFacing[] branches) {
    BlockPos cell = Bevel(player, 0.1, 1 + branches.Length);
    foreach (BlockFacing branch in branches)
      Assert.Null(
        Fit(
          player,
          cell,
          BlockCastIronBevel.GearItemCode,
          0.5,
          branch == BlockFacing.EAST ? 0.95 : 0.05
        )
      );
    Record(cell).Fixed = true;
    player.Sneaking = true;
    player.Hold(Crowbar());
    return cell;
  }

  private BlockEntityCastIronBevel BevelAt(BlockPos cell) =>
    Assert.IsType<BlockEntityCastIronBevel>(
      _world.World.BlockAccessor.GetBlockEntity(cell)
    );

  private int Spawned(string path) =>
    _world
      .Spawns.Where(s => s.Stack.Collectible.Code.Path == path)
      .Sum(s => s.Stack.StackSize);

  // Fails when the through gear cannot be taken off or the key does not come back with it (mutant: BlockCastIronBevel.FittedAt answers null for the through end; or BlockCastIronBevel.TakeOff skips the KeepGearKeys(-1) call).
  [Fact]
  public void The_crowbar_takes_the_through_gear_off_and_returns_the_gear_and_its_key() {
    TestPlayer player = Survivor(new BlockPos(0, 0, 0), 4);
    BlockPos cell = GearedBevel(player, BlockFacing.EAST);
    int keysBefore = Keys(player);
    int jointBefore = Record(cell).Joint!.StackSize;

    string? refusal = TakeOff(player, cell, 0.5, 0.1);

    Assert.Null(refusal);
    BlockEntityCastIronBevel bevel = BevelAt(cell);
    Assert.Null(bevel.ThroughEnd);
    Assert.Equal([BlockFacing.EAST], bevel.BranchGears);
    Assert.Equal(
      1,
      Held(player, BlockCastIronBevel.GearItemCode.Split(':')[1])
    );
    Assert.Equal(keysBefore + 1, Held(player, "shaftkey"));
    Assert.Equal(jointBefore - 1, Record(cell).Joint?.StackSize);
    Assert.Equal(
      CrowbarTool.Durability - 1,
      CrowbarTool.Remaining(player.ActiveSlot.Itemstack!)
    );
  }

  // Fails when a gear or a pulley paid with a half gives a shaft key back (mutants: KeepKind skipped in HandAssemblyServer.FitCell, which reddens the gear; TakeOffFit gives spec.FirstFastener, which reddens both).
  [Theory]
  [InlineData(BlockCastIronBevel.GearItemCode)]
  [InlineData("iiex:pulley-1-main")]
  public void A_part_fitted_with_a_small_square_half_gives_the_half_back(
    string part
  ) {
    BlockPos cell = Anchored();
    TestPlayer player = Survivor(cell, 0);
    player.Hotbar[1].Itemstack = Stack("iiex:smallsquarehalf", 1);
    player.Hold(Stack(part));
    Assert.Null(Fit(player, cell, part));
    Assert.Equal(0, Held(player, "smallsquarehalf"));
    player.Sneaking = true;
    player.Hold(Crowbar());

    Assert.Null(TakeOff(player, cell));

    Assert.Equal(1, Held(player, "smallsquarehalf"));
    Assert.Equal(0, Held(player, "shaftkey"));
    Assert.Null(Record(cell).Joint);
  }

  // Fails when a hit on the bar's top or a bare face takes the piece with its gears, or no gear (mutant: BlockCastIronBevel.FittedAt answers null for an aimed face with no gear).
  [Fact]
  public void A_crowbar_hit_on_the_bar_top_takes_the_gear_nearest_and_leaves_the_piece() {
    TestPlayer player = Survivor(new BlockPos(0, 0, 0), 4);
    BlockPos cell = GearedBevel(player, BlockFacing.EAST);
    int keysBefore = Keys(player);

    string? refusal = TakeOff(player, cell, 0.6, 0.5, 0.95);

    Assert.Null(refusal);
    BlockEntityCastIronBevel bevel = BevelAt(cell);
    Assert.Equal(BlockFacing.NORTH, bevel.ThroughEnd);
    Assert.Empty(bevel.BranchGears);
    Assert.Equal(1, Held(player, "bevelgear"));
    Assert.Equal(keysBefore + 1, Held(player, "shaftkey"));
    Assert.IsType<BlockCastIronBevel>(
      _world.World.BlockAccessor.GetBlock(cell)
    );
  }

  // Fails when a branch gear comes off with the through gear or keeps its strain (mutant: BlockEntityCastIronBevel.TakeGear clears every gear whatever the face).
  [Fact]
  public void The_crowbar_takes_a_branch_gear_off_and_leaves_the_through_gear() {
    TestPlayer player = Survivor(new BlockPos(0, 0, 0), 4);
    BlockPos cell = GearedBevel(player, BlockFacing.EAST);
    int keysBefore = Keys(player);

    string? refusal = TakeOff(player, cell, 0.95, 0.5);

    Assert.Null(refusal);
    BlockEntityCastIronBevel bevel = BevelAt(cell);
    Assert.Equal(BlockFacing.NORTH, bevel.ThroughEnd);
    Assert.Empty(bevel.BranchGears);
    Assert.Equal(keysBefore + 1, Held(player, "shaftkey"));
    Assert.Equal(
      1,
      Held(player, BlockCastIronBevel.GearItemCode.Split(':')[1])
    );
  }

  // Fails when the last gear off leaves a gearless bevel (mutant: BlockEntityCastIronBevel.TakeGear skips the swap when GearCount reaches 0), or the swap loses the records (mutant: the SwapToShaft restore dropped).
  [Fact]
  public void The_last_gear_off_swaps_the_bevel_back_to_the_plain_shaft_with_its_records() {
    TestPlayer player = Survivor(new BlockPos(0, 0, 0), 4);
    BlockPos cell = GearedBevel(player);
    BevelAt(cell).SetSupport(2);

    string? refusal = TakeOff(player, cell, 0.5, 0.1);

    Assert.Null(refusal);
    Assert.IsType<BlockCastIronShaft>(
      _world.World.BlockAccessor.GetBlock(cell)
    );
    Assert.True(Record(cell).Fixed);
    Assert.Equal(
      2,
      Assert
        .IsType<BlockEntityCastIronShaft>(
          _world.World.BlockAccessor.GetBlockEntity(cell)
        )
        .Support
    );
    Assert.Equal(1, Held(player, "bevelgear"));
    Assert.Equal(4, Keys(player));
  }

  // Fails when the piece take-off after the last gear is off drops a gear or a key (mutant: BlockCastIronBevel.TakeOff skips KeepGearKeys(-1); or KeepGearKeys is not called on a fit).
  [Fact]
  public void The_piece_comes_off_only_plain_and_returns_the_shaft_every_gear_and_one_key_per_gear() {
    TestPlayer player = Survivor(new BlockPos(0, 0, 0), 4);
    BlockPos cell = GearedBevel(player, BlockFacing.EAST, BlockFacing.WEST);
    Assert.Equal(1, Keys(player));

    Assert.Null(TakeOff(player, cell, 0.5, 0.9));
    Assert.Null(TakeOff(player, cell, 0.5, 0.9));
    Assert.Null(TakeOff(player, cell, 0.5, 0.9));
    Assert.IsType<BlockCastIronShaft>(
      _world.World.BlockAccessor.GetBlock(cell)
    );
    string? refusal = TakeOff(player, cell, 0.5, 0.5);

    Assert.Null(refusal);
    Assert.Equal(0, _world.World.BlockAccessor.GetBlock(cell).Id);
    Assert.Equal(3, Held(player, "bevelgear"));
    Assert.Equal(4, Held(player, "shaftkey"));
    Assert.Equal(1, Held(player, "mpenergy-shaft-main-ns"));
  }

  // Fails when a gear dropped by a removed branch shaft stays fitted or its key comes back (mutant: BlockCastIronBevel.OnNeighbourBlockChange does not queue DropOrphanGears; or DropOrphanGears skips KeepGearKeys(-1)).
  [Fact]
  public void A_removed_branch_shaft_drops_its_gear_and_loses_the_key() {
    TestPlayer player = Survivor(new BlockPos(0, 0, 0), 4);
    BlockPos cell = GearedBevel(player, BlockFacing.EAST);
    BlockPos east = cell.EastCopy();
    int jointBefore = Record(cell).Joint!.StackSize;
    int spawnedBefore = Spawned("bevelgear");
    int keysBefore = Keys(player);

    _world.World.BlockAccessor.SetBlock(0, east);
    _world
      .World.BlockAccessor.GetBlock(cell)
      .OnNeighbourBlockChange(_world.World, cell, east);
    _world.FireBlockEntityTicks();

    Assert.Empty(BevelAt(cell).BranchGears);
    Assert.Equal(BlockFacing.NORTH, BevelAt(cell).ThroughEnd);
    Assert.Equal(spawnedBefore + 1, Spawned("bevelgear"));
    Assert.Equal(jointBefore - 1, Record(cell).Joint?.StackSize);
    Assert.Equal(keysBefore, Keys(player));
    Assert.Equal(0, Spawned("shaftkey"));
  }

  // Fails when a creative fit adds no key to the joint, so a removal eats the shaft's own (mutant: the creative guard restored around KeepGearKeys(+1) in BlockCastIronShaft's first-gear fit, or in BlockCastIronBevel's branch fit).
  [Fact]
  public void A_creative_fitted_gear_leaves_the_shafts_own_keys() {
    BlockPos cell = Shaft();
    _world.World.BlockAccessor.SetBlock(
      Get("iiex:mpenergy-shaft-main-we").BlockId,
      cell.EastCopy()
    );
    Record(cell).Joint = Stack("iiex:shaftkey", 2);
    Record(cell).Fixed = true;
    TestPlayer maker = _world.Player();
    maker.GameMode = EnumGameMode.Creative;
    maker.Entity.Pos.SetPos(cell.X + 0.5, cell.Y + 0.5, cell.Z + 3.5);
    maker.Hold(Stack(BlockCastIronBevel.GearItemCode, 2));
    Assert.Null(Fit(maker, cell, BlockCastIronBevel.GearItemCode, 0.1));
    Assert.Equal(3, Record(cell).Joint?.StackSize);
    Assert.Null(Fit(maker, cell, BlockCastIronBevel.GearItemCode, 0.5, 0.95));
    Assert.Equal(4, Record(cell).Joint?.StackSize);
    TestPlayer player = Survivor(cell, 0);
    player.Sneaking = true;
    player.Hold(Crowbar());

    Assert.Null(TakeOff(player, cell, 0.95, 0.5));
    Assert.Equal(3, Record(cell).Joint?.StackSize);
    Assert.Null(TakeOff(player, cell, 0.5, 0.1));

    Assert.IsType<BlockCastIronShaft>(
      _world.World.BlockAccessor.GetBlock(cell)
    );
    Assert.Equal(2, Record(cell).Joint?.StackSize);
    Assert.Equal(2, Held(player, "shaftkey"));
    Assert.Null(TakeOff(player, cell));
    Assert.Equal(4, Held(player, "shaftkey"));
  }

  // Fails when a gear is dropped for a bevel across it (mutant: the BlockCastIronBevel clause dropped from BlockCastIronBevel.HasShaftAcross).
  [Fact]
  public void A_branch_into_a_neighbouring_bevel_keeps_its_gear() {
    TestPlayer player = Survivor(new BlockPos(0, 0, 0), 4);
    BlockPos cell = GearedBevel(player, BlockFacing.EAST);
    BlockPos east = cell.EastCopy();
    int jointBefore = Record(cell).Joint!.StackSize;
    TestPlayer maker = _world.Player();
    maker.GameMode = EnumGameMode.Creative;
    maker.Entity.Pos.SetPos(east.X + 0.5, east.Y + 0.5, east.Z + 3.5);
    maker.Hold(Stack(BlockCastIronBevel.GearItemCode));
    Assert.Null(Fit(maker, east, BlockCastIronBevel.GearItemCode, 0.5, 0.9));
    Assert
      .IsType<BlockCastIronBevel>(_world.World.BlockAccessor.GetBlock(east))
      .ApplyOrientationForTest("we");

    _world
      .World.BlockAccessor.GetBlock(cell)
      .OnNeighbourBlockChange(_world.World, cell, east);
    _world.FireBlockEntityTicks();

    Assert.Equal([BlockFacing.EAST], BevelAt(cell).BranchGears);
    Assert.Equal(jointBefore, Record(cell).Joint?.StackSize);
    Assert.Equal(0, Spawned("bevelgear"));
  }

  // Fails when a breaking bevel drops a key (mutant: BlockCastIronBevel.GetDrops adds the record's Joint).
  [Fact]
  public void A_broken_bevel_drops_the_shaft_and_its_gears_and_no_keys() {
    TestPlayer player = Survivor(new BlockPos(0, 0, 0), 4);
    BlockPos cell = GearedBevel(player, BlockFacing.EAST, BlockFacing.WEST);
    Block bevel = _world.World.BlockAccessor.GetBlock(cell);

    ItemStack[] drops = bevel.GetDrops(_world.World, cell, player.Player);

    Assert.Equal(
      3,
      drops
        .Where(d => d.Collectible.Code.Path == "bevelgear")
        .Sum(d => d.StackSize)
    );
    Assert.Equal(
      1,
      drops
        .Where(d => d.Collectible.Code.Path == "mpenergy-shaft-main-ns")
        .Sum(d => d.StackSize)
    );
    Assert.DoesNotContain(drops, d => d.Collectible.Code.Path == "shaftkey");
  }

  // Fails when taking the through gear off first reconnects or rotates the branches (mutant: BlockEntityCastIronBevel.TakeGear clears BranchGears with the through gear; or HasConnectorAt ignores the through gear).
  [Fact]
  public void With_the_through_gear_off_the_branch_gears_stay_idle_with_no_cross_connector() {
    TestPlayer player = Survivor(new BlockPos(0, 0, 0), 4);
    BlockPos cell = GearedBevel(player, BlockFacing.EAST);
    BlockEntityCastIronBevel bevel = BevelAt(cell);
    Assert.True(bevel.HasConnectorAt(BlockFacing.EAST));

    Assert.Null(TakeOff(player, cell, 0.5, 0.1));

    Assert.Equal([BlockFacing.EAST], bevel.BranchGears);
    Assert.False(bevel.HasConnectorAt(BlockFacing.EAST));
    Assert.False(bevel.HasConnectorAt(BlockFacing.WEST));
  }

  #region Strain and parting

  private BlockEntityCastIronShaft EntityAt(BlockPos cell) =>
    Assert.IsAssignableFrom<BlockEntityCastIronShaft>(
      _world.World.BlockAccessor.GetBlockEntity(cell)
    );

  private ItemStack[] DropsAt(BlockPos cell) =>
    _world
      .World.BlockAccessor.GetBlock(cell)
      .GetDrops(_world.World, cell, null);

  private static float Marked(ItemStack stack) =>
    stack.Attributes.GetFloat("strain");

  private static ItemStack Strained(ItemStack stack, float strain) {
    stack.Attributes.SetFloat("strain", strain);
    return stack;
  }

  private static (string, int, float)[] Told(IEnumerable<ItemStack> stacks) =>
    [
      .. stacks
        .Select(s => (s.Collectible.Code.Path, s.StackSize, Marked(s)))
        .Order(),
    ];

  // Fails when the shaft drop loses its strain, or a sound one is marked (mutant: ShaftStrain.Write sets nothing; or it sets the attribute at 0 too).
  [Fact]
  public void A_shaft_drop_carries_its_strain_and_a_sound_one_no_attribute() {
    BlockPos cell = Shaft();

    Assert.False(
      Assert.Single(DropsAt(cell)).Attributes.HasAttribute("strain")
    );

    EntityAt(cell).Strain = 0.4f;

    Assert.Equal(0.4f, Marked(Assert.Single(DropsAt(cell))));
  }

  // Fails when a parted cell gives back a shaft (mutant: ShaftStrain.ShaftOf drops its sheared branch).
  [Fact]
  public void A_parted_shaft_gives_its_metal_as_bits() {
    BlockPos cell = Shaft();
    EntityAt(cell).Strain = 1f;
    EntityAt(cell).Part();

    Assert.Equal([("metalbit-castiron", 103, 0f)], Told(DropsAt(cell)));
  }

  // Fails when the crowbar or a break with no player gives a sound shaft for a strained or parted one (mutant: ShaftStrain.Write sets nothing; ShaftStrain.ShaftOf drops its sheared branch).
  [Theory]
  [InlineData(false, "mpenergy-shaft-main-ns", 1, 0.4f)]
  [InlineData(true, "metalbit-castiron", 103, 0f)]
  public void The_crowbar_and_a_break_give_what_the_cell_holds(
    bool parted,
    string code,
    int count,
    float strain
  ) {
    BlockPos taken = Shaft();
    BlockPos broken = Shaft();
    foreach (BlockPos cell in new[] { taken, broken }) {
      EntityAt(cell).Strain = 0.4f;
      if (parted)
        EntityAt(cell).Part();
    }
    Record(taken).Fixed = true;
    TestPlayer player = Survivor(taken, 0);
    player.Sneaking = true;
    player.Hold(Crowbar());

    Assert.Null(TakeOff(player, taken));
    int before = _world.Spawns.Count();
    _world.World.BlockAccessor.BreakBlock(broken, null);

    Assert.Equal(
      [(code, count, strain)],
      Told(
        player
          .Hotbar.Select(s => s.Itemstack)
          .OfType<ItemStack>()
          .Where(s => s.Collectible.Code.Path == code)
      )
    );
    // A break spawns a stack item by item.
    Assert.Equal(
      [(code, count, strain)],
      Told(_world.Spawns.Skip(before).Select(s => s.Stack))
        .GroupBy(t => (Path: t.Item1, Strain: t.Item3))
        .Select(g => (g.Key.Path, g.Sum(t => t.Item2), g.Key.Strain))
    );
  }

  // Fails when a creative pick of a strained cell hands out a strained part (mutant: BlockCastIronShaft.OnPickBlock answers its first drop).
  [Fact]
  public void A_pick_of_a_strained_shaft_is_a_sound_part() {
    BlockPos cell = Shaft();
    EntityAt(cell).Strain = 0.4f;

    ItemStack picked = _world
      .World.BlockAccessor.GetBlock(cell)
      .OnPickBlock(_world.World, cell);

    Assert.False(picked.Attributes.HasAttribute("strain"));
  }

  // Fails when a strained shaft fitted by hand stands sound (mutant: BlockEntityCastIronShaft.OnBlockPlaced reads no strain).
  [Fact]
  public void A_strained_shaft_fixed_by_hand_keeps_its_strain() {
    BlockPos standing = Shaft();
    BlockPos north = standing.NorthCopy();
    _world.Place(
      north.DownCopy(),
      _world.World.GetBlock(new AssetLocation("game:rock-granite"))
    );
    _world.World.BlockAccessor.SetBlock(Get(ShaftCode).BlockId, north);
    BlockPos cell = standing.SouthCopy();
    TestPlayer player = Survivor(cell, 4);
    Block shaft = Get(ShaftCode);
    player.Hold(Strained(new ItemStack(shaft), 0.4f));
    object packet = NewPacket(
      "AssemblyFix",
      ("X", standing.X),
      ("Y", standing.Y),
      ("Z", standing.Z),
      ("Face", BlockFacing.SOUTH.Index),
      ("HitX", 0.5),
      ("HitY", 0.5),
      ("HitZ", 0.5),
      ("Slot", player.ActiveNumber),
      ("PartCode", shaft.Code.ToString()),
      ("CandidateCode", shaft.Code.ToString())
    );

    object? result = Reflect(
      "HandAssemblyServer",
      "Fix",
      _world.World,
      player.Player,
      packet
    );

    Assert.Null(result);
    Assert.Equal(0.4f, EntityAt(cell).Strain);
  }

  // Fails when a strained gear fitted on a face stands sound (mutant: the SetMeshStrain call dropped from BlockCastIronShaft's Fit for the through gear, or from BlockCastIronBevel's Fit for a branch).
  [Fact]
  public void A_strained_gear_fitted_keeps_its_strain_on_its_face() {
    BlockPos cell = Shaft();
    foreach (BlockFacing side in new[] { BlockFacing.EAST, BlockFacing.WEST })
      _world.World.BlockAccessor.SetBlock(
        Get("iiex:mpenergy-shaft-main-we").BlockId,
        cell.AddCopy(side)
      );
    TestPlayer player = Survivor(cell, 4);
    player.Hold(Strained(Stack(BlockCastIronBevel.GearItemCode), 0.3f));
    Assert.Null(Fit(player, cell, BlockCastIronBevel.GearItemCode, 0.1));
    player.Hold(Strained(Stack(BlockCastIronBevel.GearItemCode), 0.6f));
    Assert.Null(Fit(player, cell, BlockCastIronBevel.GearItemCode, 0.5, 0.95));

    Assert.Equal(0.3f, BevelAt(cell).MeshStrain(BlockFacing.NORTH));
    Assert.Equal(0.6f, BevelAt(cell).MeshStrain(BlockFacing.EAST));
  }

  // Fails when a gear taken off comes back sound, or its face keeps the strain (mutant: BlockCastIronBevel.FittedAt hands out a bare stack; BlockEntityCastIronBevel.TakeGear clears a branch face only).
  [Fact]
  public void A_gear_taken_off_takes_its_strain_and_leaves_none_on_the_face() {
    TestPlayer player = Survivor(new BlockPos(0, 0, 0), 4);
    BlockPos cell = GearedBevel(player, BlockFacing.EAST);
    BevelAt(cell).SetMeshStrain(BlockFacing.NORTH, 0.7f);

    Assert.Null(TakeOff(player, cell, 0.5, 0.1));

    ItemStack gear = player
      .Hotbar.Select(s => s.Itemstack)
      .Single(s => s?.Collectible.Code.Path == "bevelgear")!;
    Assert.Equal(0.7f, Marked(gear));
    Assert.Equal(0f, BevelAt(cell).MeshStrain(BlockFacing.NORTH));
  }

  // Fails when a broken bevel's gears lose their strain or stack across it (mutant: BlockCastIronBevel.GearStacks groups all faces in one unmarked stack).
  [Fact]
  public void A_broken_bevel_drops_its_gears_stacked_by_strain() {
    TestPlayer player = Survivor(new BlockPos(0, 0, 0), 4);
    BlockPos cell = GearedBevel(player, BlockFacing.EAST, BlockFacing.WEST);
    BevelAt(cell).SetMeshStrain(BlockFacing.EAST, 0.3f);
    BevelAt(cell).SetMeshStrain(BlockFacing.WEST, 0.3f);
    BevelAt(cell).Strain = 0.2f;

    Assert.Equal(
      [
        ("bevelgear", 1, 0f),
        ("bevelgear", 2, 0.3f),
        ("mpenergy-shaft-main-ns", 1, 0.2f),
      ],
      Told(DropsAt(cell))
    );
  }

  // Fails when a parted bevel gives back its shaft (mutant: BlockCastIronBevel.GetDrops adds the bare shaft whatever the cell).
  [Fact]
  public void A_parted_bevel_drops_bits_and_its_gears() {
    TestPlayer player = Survivor(new BlockPos(0, 0, 0), 4);
    BlockPos cell = GearedBevel(player);
    BevelAt(cell).Part();

    Assert.Equal(
      [("bevelgear", 1, 0f), ("metalbit-castiron", 103, 0f)],
      Told(DropsAt(cell))
    );
  }

  // Fails when the gear a removed branch shaft drops is sound (mutant: DropOrphanGears reads the gears after TakeGear).
  [Fact]
  public void A_removed_branch_shaft_drops_its_gear_with_its_strain() {
    TestPlayer player = Survivor(new BlockPos(0, 0, 0), 4);
    BlockPos cell = GearedBevel(player, BlockFacing.EAST);
    BevelAt(cell).SetMeshStrain(BlockFacing.EAST, 0.3f);
    BlockPos east = cell.EastCopy();
    int before = _world.Spawns.Count();

    _world.World.BlockAccessor.SetBlock(0, east);
    _world
      .World.BlockAccessor.GetBlock(cell)
      .OnNeighbourBlockChange(_world.World, cell, east);
    _world.FireBlockEntityTicks();

    Assert.Equal(
      [("bevelgear", 1, 0.3f)],
      Told(
        _world
          .Spawns.Skip(before)
          .Select(s => s.Stack)
          .Where(s => s.Collectible.Code.Path == "bevelgear")
      )
    );
  }

  // Fails when a strained and parted shaft comes out of its bevel sound, or goes in sound (mutant: the Inherit call dropped from BlockCastIronShaft's Fit, or from BlockEntityCastIronBevel.SwapToShaft).
  [Fact]
  public void Strain_and_parting_go_into_the_bevel_and_back() {
    BlockPos cell = Shaft();
    EntityAt(cell).Strain = 0.5f;
    EntityAt(cell).Part();
    TestPlayer player = Survivor(cell, 4);
    player.Hold(Stack(BlockCastIronBevel.GearItemCode));

    Assert.Null(Fit(player, cell, BlockCastIronBevel.GearItemCode, 0.1));

    Assert.Equal(0.5f, BevelAt(cell).Strain);
    Assert.True(BevelAt(cell).Sheared);

    Record(cell).Fixed = true;
    player.Sneaking = true;
    player.Hold(Crowbar());
    Assert.Null(TakeOff(player, cell, 0.5, 0.1));

    Assert.IsType<BlockCastIronShaft>(
      _world.World.BlockAccessor.GetBlock(cell)
    );
    Assert.Equal(0.5f, EntityAt(cell).Strain);
    Assert.True(EntityAt(cell).Sheared);
  }

  // Fails when a pulley shaft gives back a sound shaft (mutant: BlockCastIronPulleyShaft.GetDrops answers the bare shaft).
  [Fact]
  public void A_pulley_shaft_gives_back_its_shaft_strained_or_parted() {
    BlockPos cell = Anchored();
    TestPlayer player = Survivor(cell, 0);
    player.GameMode = EnumGameMode.Creative;
    player.Hold(Stack("iiex:pulley-1-main"));
    Assert.Null(Fit(player, cell, "iiex:pulley-1-main"));
    EntityAt(cell).Strain = 0.4f;

    Assert.Equal([("mpenergy-shaft-main-ns", 1, 0.4f)], Told(DropsAt(cell)));

    EntityAt(cell).Part();

    Assert.Equal([("metalbit-castiron", 103, 0f)], Told(DropsAt(cell)));
  }

  // Fails when the wall box loses its shaft's strain on a break or in crafting (mutant: BlockShaftWallBox.GetDrops writes no strain; OnCreatedByCrafting writes none).
  [Fact]
  public void A_wall_box_keeps_the_strain_of_its_shaft() {
    BlockPos cell = Ground().UpCopy();
    Block box = Get(WallBoxCode);
    _world.World.BlockAccessor.SetBlock(box.BlockId, cell);
    EntityAt(cell).Strain = 0.4f;

    Assert.Equal(0.4f, Marked(Assert.Single(DropsAt(cell))));

    var shaft = new DummySlot(Strained(new ItemStack(Get(ShaftCode)), 0.6f));
    var made = new DummySlot(new ItemStack(box));
    box.OnCreatedByCrafting(
      [new DummySlot(), shaft],
      made,
      Substitute.For<IRecipeBase>()
    );

    Assert.Equal(0.6f, Marked(made.Itemstack!));
  }

  // Fails when a strained part held does not say its strain, or a sound one does (mutant: BlockCastIronShaft without GetHeldItemInfo; CollectibleBehaviorGearStrain appends nothing or one key for both gears; ShaftStrain.Append drops its test).
  [Theory]
  [InlineData(ShaftCode, "iiex:shaft-strain")]
  [InlineData(BlockCastIronBevel.GearItemCode, "iiex:bevel-strain")]
  [InlineData("iiex:linegear-16-main", "iiex:linegear-strain")]
  public void A_held_part_says_its_strain(string code, string key) {
    CollectibleObject part = _world.World.GetItem(new AssetLocation(code))
      is { } item
      ? item
      : Get(code);
    TestLang.Init();

    string Info(ItemStack stack) {
      var text = new StringBuilder();
      part.GetHeldItemInfo(new DummySlot(stack), text, _world.World, false);
      return text.ToString();
    }

    Assert.DoesNotContain("-strain", Info(new ItemStack(part)));
    Assert.Contains(key, Info(Strained(new ItemStack(part), 0.4f)));
  }

  #endregion
}
