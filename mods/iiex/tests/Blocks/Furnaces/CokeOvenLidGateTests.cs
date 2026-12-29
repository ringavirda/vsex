using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The seal: coking is destructive distillation, so a chamber open to the air bakes nothing.
/// </summary>
public class CokeOvenLidGateTests {
  #region Harness

  private static readonly BlockPos Anchor = new(0, 16, 0);

  private const string Bituminous = "game:ore-bituminouscoal";
  private const string Coke = "game:coke";

  /// <summary>The lids in the drawing's own frame, from the shared rig.</summary>
  private static Vec3i[] Lids => CokeOvenLids;

  /// <summary>A charged oven with a real charge lid and drawing door.</summary>
  private static (
    BlockEntityCokeOven Oven,
    StructureRig Rig,
    List<BlockEntityChargeDoor> Closures
  ) Stood(
    int unitsPerCell = 12,
    string side = "north",
    System.Func<Vec3i, bool>? place = null
  ) {
    var oven = new BlockEntityCokeOven();
    StructureRig rig = Stand(
      oven,
      BlockCokeOvenCore.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-cokeovencore",
      side,
      complete: false
    );

    List<BlockEntityChargeDoor> closures = CloseCokeOven(rig, side, place);

    rig.Complete();
    rig.World.RegisterItem(Coke);
    LoadColumns(oven, unitsPerCell, Bituminous);
    return (oven, rig, closures);
  }

  private static void Bake(BlockEntityCokeOven oven, float hours) {
    const float Step = 0.5f;
    for (float t = 0; t < hours; t += Step)
      ReflectionHelpers.Invoke(
        oven,
        "SmeltCycle",
        [new object(), System.Math.Min(Step, hours - t)]
      );
  }

  private static IReadOnlyList<ChargeColumn> ColumnsOf(
    BlockEntityCokeOven oven,
    IReadOnlyList<BlockPos> chamber
  ) =>
    [
      .. chamber
        .Select(c => oven.LocalOf(c))
        .Select(local => oven.ChargeColumnAt(local.X, local.Z))
        .Where(column => column != null)
        .Select(column => column!),
    ];

  private static float Cycle => IiexValues.CokeOvenBakeHours;

  #endregion

  #region The gate

  /// <summary>A shut chamber cokes.</summary>
  [Fact]
  public void A_shut_chamber_bakes() {
    (BlockEntityCokeOven oven, _, _) = Stood();

    Assert.All(oven.Chambers, c => Assert.True(oven.Sealed(c)));

    Bake(oven, Cycle);

    Assert.All(
      oven.Chambers.SelectMany(c => ColumnsOf(oven, c)),
      column => Assert.Equal(Coke, column.TopMaterial)
    );
  }

  /// <summary>A chamber with its crown lid open bakes nothing, however long it stands.</summary>
  [Fact]
  public void An_open_lid_stops_the_bake() {
    (BlockEntityCokeOven oven, StructureRig rig, _) = Stood();
    var chamber = oven.Chambers[0];

    LidOf(oven, rig, chamber).ToggleMain();
    Assert.False(oven.Sealed(chamber));

    Bake(oven, Cycle * 2f);

    Assert.All(
      ColumnsOf(oven, chamber),
      column => Assert.Equal(Bituminous, column.TopMaterial)
    );
  }

  /// <summary>The drawing door counts too: a chamber open at the front is no more sealed than
  /// one open above.</summary>
  [Fact]
  public void An_open_drawing_door_stops_the_bake() {
    (BlockEntityCokeOven oven, StructureRig rig, _) = Stood();
    var chamber = oven.Chambers[0];

    DoorOf(oven, rig, chamber).ToggleMain();
    Assert.False(oven.Sealed(chamber));

    Bake(oven, Cycle * 2f);

    Assert.All(
      ColumnsOf(oven, chamber),
      column => Assert.Equal(Bituminous, column.TopMaterial)
    );
  }

  /// <summary>Shutting the lid again resumes the bake rather than restarting it.</summary>
  [Fact]
  public void Shutting_the_lid_resumes_the_bake_where_it_stopped() {
    (BlockEntityCokeOven oven, StructureRig rig, _) = Stood();
    var chamber = oven.Chambers[0];
    BlockEntityChargeDoor lid = LidOf(oven, rig, chamber);

    Bake(oven, Cycle * 0.8f);
    lid.ToggleMain();
    Bake(oven, Cycle * 2f);

    // Still raw after two further cycles.
    Assert.Equal(Bituminous, ColumnsOf(oven, chamber)[0].TopMaterial);
    float banked = oven.BakedHours(0);
    Assert.True(
      banked > 0f,
      "an open chamber holds its clock rather than losing it"
    );

    lid.ToggleMain();
    Bake(oven, Cycle * 0.3f);

    Assert.Equal(Coke, ColumnsOf(oven, chamber)[0].TopMaterial);
  }

  /// <summary>A chamber whose lid has been broken out is open, not sealed.</summary>
  // Fails when a missing lid block entity reads as shut.
  [Fact]
  public void A_chamber_with_no_lid_is_not_sealed() {
    // The door is placed; the lid's cell carries the block but no block entity.
    (BlockEntityCokeOven oven, _, _) = Stood(place: local => local.Y == 1);

    Assert.False(oven.Sealed(oven.Chambers[0]));

    Bake(oven, Cycle);

    Assert.All(
      ColumnsOf(oven, oven.Chambers[0]),
      column => Assert.Equal(Bituminous, column.TopMaterial)
    );
  }

  #endregion

  #region Which closure belongs to which chamber

  /// <summary>The core finds its lids, never the reverse.</summary>
  [Fact]
  public void A_lid_stands_further_above_the_core_than_a_part_can_scan() {
    Assert.True(
      Lids[0].Y > BlockEntityFurnaceCore.ComponentScanAbove,
      "if this ever stops being true the direction of resolution is a free choice again"
    );
  }

  /// <summary>The chamber gets its lid over the roof and its door on the +Z face, at every facing.</summary>
  // Fails when ClosuresOf pairs the chamber with a closure other than the lid and door cells.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void The_chamber_gets_its_lid_and_door(string side) {
    (BlockEntityCokeOven oven, StructureRig rig, _) = Stood(side: side);

    (BlockEntityChargeDoor? lid, BlockEntityChargeDoor? door) = oven.ClosuresOf(
      oven.Chambers.Single()
    );

    Assert.Equal(rig.Cell(0, 4, 0), lid!.Pos);
    Assert.Equal(rig.Cell(0, 1, 2), door!.Pos);
  }

  #endregion

  #region Drops

  /// <summary>Breaking the core does not take the lids and doors down with it.</summary>
  [Fact]
  public void Breaking_the_core_leaves_the_chambers_where_they_stand() {
    (
      BlockEntityCokeOven oven,
      StructureRig rig,
      List<BlockEntityChargeDoor> closures
    ) = Stood();

    oven.OnBlockBroken();

    foreach (BlockEntityChargeDoor door in closures)
      Assert.NotNull(rig.World.World.BlockAccessor.GetBlockEntity(door.Pos));
  }

  /// <summary>A player's break drops each column's charge by material at the column's cells, and
  /// empties the columns.</summary>
  // Fails when the break drops nothing, and when coke segments are passed over.
  [Fact]
  public void Breaking_the_core_drops_every_chamber_charge() {
    (BlockEntityCokeOven oven, StructureRig rig, _) = Stood(unitsPerCell: 0);
    rig.World.RegisterItem(Bituminous);
    var columns = oven
      .Chambers.Single()
      .Select(c => oven.LocalOf(c))
      .Select(local => oven.ChargeColumnAt(local.X, local.Z)!)
      .Distinct()
      .ToList();
    columns[0].Push(Coke, 12, 20f, default);
    columns[0].Push(Bituminous, 6, 20f, default);
    foreach (ChargeColumn column in columns.Skip(1))
      column.Push(Bituminous, 12, 20f, default);

    oven.OnBlockBroken();

    Dictionary<string, int> dropped = rig
      .World.Drops.GroupBy(stack => stack.Collectible.Code.ToString())
      .ToDictionary(g => g.Key, g => g.Sum(stack => stack.StackSize));
    Assert.Equal(12, dropped[Coke]);
    Assert.Equal(6 + 12 * (columns.Count - 1), dropped[Bituminous]);
    Assert.All(columns, column => Assert.Equal(0, column.TotalUnits));
    HashSet<BlockPos> cells = [.. oven.Chambers.Single()];
    Assert.All(
      rig.World.Spawns,
      spawn =>
        Assert.Contains(
          new BlockPos((int)spawn.At.X, (int)spawn.At.Y, (int)spawn.At.Z),
          cells
        )
    );
  }

  #endregion

  #region Refused flame

  // Fails when a charge emptied under the held torch is not told (mutant: Say behind secondsIgniting <= 0 in
  // BlockChargeDoor.OnTryIgniteBlock), told at every step (mutant: FlameRefusal.Mark answers true) or the torch is spent.
  [Fact]
  public void A_charge_taken_out_under_the_held_torch_is_told_once_and_the_torch_kept() {
    (BlockEntityCokeOven oven, StructureRig rig, _) = Stood(unitsPerCell: 0);
    foreach (ChargeColumn column in ColumnsOf(oven))
      column.Push(Bituminous, 64, 20f, default);
    Assert.Null(oven.IgniteRefusal);
    BlockEntityChargeDoor doorEntity = DoorOf(
      oven,
      rig,
      oven.Chambers.Single()
    );
    var door = TestBlocks.Configure(
      new BlockChargeDoor(),
      "iiex:furnace-cokechargedoor-n",
      799,
      ("type", "cokechargedoor")
    );
    TestPlayer player = rig.World.Player();
    ItemStack torch = BlowInRig.LitTorch(rig.World);
    player.ActiveSlot.Itemstack = torch;
    Assert.Equal(
      EnumIgniteState.Ignitable,
      door.OnTryIgniteBlock(player.Entity, doorEntity.Pos, 0f)
    );

    foreach (ChargeColumn column in ColumnsOf(oven))
      column.Take(column.TotalUnits);
    foreach (float seconds in new[] { 1f, 1.5f, 2f })
      Assert.Equal(
        EnumIgniteState.NotIgnitablePreventDefault,
        door.OnTryIgniteBlock(player.Entity, doorEntity.Pos, seconds)
      );

    string[] told =
    [
      .. player
        .ServerPlayer!.ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == "SendIngameError")
        .Select(c => (string)c.GetArguments()[0]!),
    ];
    Assert.Equal([IgniteRefusals.NoCharge], told);
    Assert.Same(torch, player.ActiveSlot.Itemstack);
  }

  #endregion

  #region Held torch

  // Fails when a held torch leaves the oven out (mutants: Over's TryIgnite dropped, the filler answering no
  // IIgnitable), or lights it before the hold ends (mutant: OnTryIgniteBlock calling TryIgnite).
  [Theory]
  [InlineData(0, 1, 2, 3.2f, true)]
  [InlineData(1, 2, 2, 3.2f, true)]
  [InlineData(0, 1, 2, 2f, false)]
  public void A_torch_held_on_the_door_lights_the_oven(
    int x,
    int y,
    int z,
    float seconds,
    bool lights
  ) {
    // Every column full, which the oven asks before it takes a flame.
    (BlockEntityCokeOven oven, StructureRig rig, _) = Stood(
      IiexValues.ChargeItemsPerBand * ChargeColumn.BandsPerBlock
    );
    BlockEntityChargeDoor doorEntity = DoorOf(
      oven,
      rig,
      oven.Chambers.Single()
    );
    var door = TestBlocks.Configure(
      new BlockChargeDoor(),
      "iiex:furnace-cokechargedoor-n",
      799,
      ("type", "cokechargedoor")
    );
    rig.World.Register(door);
    rig.Occupy(doorEntity.Pos, door, doorEntity);
    BlockPos cell = rig.Cell(x, y, z);
    if (!cell.Equals(doorEntity.Pos)) {
      var filler = TestBlocks.Configure(
        new BlockStructureFiller(),
        "exlib:structurefiller",
        998
      );
      rig.World.Register(filler);
      rig.Occupy(
        cell,
        filler,
        new BlockEntityStructureFiller {
          Pos = cell.Copy(),
          Block = filler,
          Principal = doorEntity.Pos.Copy(),
        }
      );
    }
    TestPlayer player = rig.World.Player();
    player.UseHeld(
      cell,
      BlowInRig.LitTorch(rig.World),
      null,
      null,
      sneak: true,
      ctrl: false,
      seconds
    );

    Assert.Equal(lights, oven.State != FurnaceState.Idle);
  }

  #endregion

  #region Build outline

  // Fails when the brick above the door is shut off from the outline gesture (mutant: OnFillerInteractStart
  // answering false for that cell before it runs the clicks).
  [Fact]
  public void The_brick_above_the_door_toggles_an_unfinished_ovens_outline() {
    (BlockEntityCokeOven oven, StructureRig rig, _) = Stood();
    BlockEntityChargeDoor door = DoorOf(oven, rig, oven.Chambers.Single());
    ReflectionHelpers.SetProperty(oven, "StructureComplete", false);
    TestPlayer player = rig.World.Player();
    player.Entity.Controls.ShiftKey = true;
    player.Entity.Controls.CtrlKey = true;
    var block = TestBlocks.Configure(
      new BlockChargeDoor(),
      "iiex:furnace-cokechargedoor-n",
      799,
      ("type", "cokechargedoor")
    );

    bool taken = ((IFillerInteractionTarget)block).OnFillerInteractStart(
      rig.World.World,
      player.Player,
      new BlockSelection { Position = door.Pos.Copy() },
      door.Pos.UpCopy()
    );

    Assert.True(taken);
    Assert.False(door.MainOpen);
  }

  #endregion

  #region Helpers

  private static List<ChargeColumn> ColumnsOf(BlockEntityCokeOven oven) =>
    [
      .. oven
        .Chambers.Single()
        .Select(c => oven.LocalOf(c))
        .Select(local => oven.ChargeColumnAt(local.X, local.Z)!)
        .Distinct(),
    ];

  private static BlockEntityChargeDoor LidOf(
    BlockEntityCokeOven oven,
    StructureRig rig,
    IReadOnlyList<BlockPos> chamber
  ) => oven.ClosuresOf(chamber).Lid!;

  private static BlockEntityChargeDoor DoorOf(
    BlockEntityCokeOven oven,
    StructureRig rig,
    IReadOnlyList<BlockPos> chamber
  ) => oven.ClosuresOf(chamber).Door!;

  #endregion
}
