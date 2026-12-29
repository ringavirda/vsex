using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy.Shafts;
using IronIndustryExpanded.Networks.Energy.Shafts.Gears;
using IronIndustryExpanded.Networks.Energy.Wheels.Flywheels;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Which stretches of main shaft the drop system lets stand and which it drops, and what it drops.</summary>
[Collection(ItemViewsCollection.Name)]
public class ShaftDropTests : IClassFixture<AxleWallWorld> {
  public ShaftDropTests(AxleWallWorld shared) {
    this.shared = shared;
    ReflectionHelpers.SetStaticField(
      typeof(RoomRegistry),
      "blockAccessor",
      null
    );
    foreach (
      Block block in World.World.Blocks.Where(b =>
        b?.Code?.ToString().StartsWith("iiex:mpenergy-bevel") == true
      )
    )
      block.OnLoadedNative(World.Api);
    ShaftDropSystem? loaded =
      World.Api.ModLoader.GetModSystem<ShaftDropSystem>();
    Sys = loaded ?? new ShaftDropSystem();
    if (loaded == null)
      World.Mods.Register(Sys);
    Sys.Dispose();
  }

  private readonly AxleWallWorld shared;

  private ShaftDropSystem Sys { get; }

  private TestWorld World => shared.World;

  private static int _row;

  private static BlockPos Origin() {
    int row = System.Threading.Interlocked.Increment(ref _row);
    return new BlockPos(100 + row * 12, 100, 300);
  }

  private Block Get(string code) =>
    World.World.GetBlock(new AssetLocation(code));

  private BlockPos Set(string code, BlockPos pos) {
    World.Accessor.SetBlock(Get(code).BlockId, pos);
    return pos;
  }

  private void Stone(BlockPos pos) => Set("game:rock-granite", pos);

  private const string Shaft = "iiex:mpenergy-shaft-main-ns";

  private BlockPos[] Line(BlockPos start, int count) {
    var cells = new BlockPos[count];
    for (int i = 0; i < count; i++)
      cells[i] = Set(Shaft, start.AddCopy(0, 0, i));
    return cells;
  }

  private sealed class HubMember : BEBehaviorFlywheelHub {
    public HubMember(BlockEntity be)
      : base(be) {
      NetworkType = "mpshaft";
      Connectors = [BlockFacing.NORTH, BlockFacing.SOUTH];
    }
  }

  private static int _memberId = 9900;

  private void Hub(BlockPos pos) {
    int id = System.Threading.Interlocked.Increment(ref _memberId);
    var cell = new BlockEntityStructureFiller { Principal = pos.UpCopy() };
    cell.Behaviors.Add(new HubMember(cell));
    World.Place(
      pos,
      TestBlocks.Configure(new Block(), $"iiex:shaftdropmember{id}", id),
      cell
    );
  }

  private void Gear(BlockPos bevel) =>
    (
      (BlockEntityCastIronBevel)World.Accessor.GetBlockEntity(bevel)!
    ).SetThroughEnd(BlockFacing.NORTH);

  private void Pass() => Sys.Pass(World.World);

  private bool Stands(BlockPos pos) => World.Accessor.GetBlock(pos).Id != 0;

  private void Changed(BlockPos pos, BlockPos neighbour) =>
    World
      .Accessor.GetBlock(pos)
      .OnNeighbourBlockChange(World.World, pos, neighbour);

  private string[] Dropped() =>
    [.. World.Drops.Select(d => d.Collectible.Code.ToString())];

  #region Verdict

  // Fails when a stretch with two stands falls or one with none stays (mutant: a stretch always holds, then never).
  [Fact]
  public void Stretch_WithTwoStands_Stays() {
    BlockPos[] cells = Line(Origin(), 3);
    Stone(cells[0].DownCopy());
    Stone(cells[2].DownCopy());
    Sys.Enqueue(cells[0]);

    Pass();

    Assert.All(cells, c => Assert.True(Stands(c)));
    Assert.Empty(Sys.Pending);
  }

  // Fails when a stretch with no stand keeps standing, drops a key, or drops anything but its shafts
  // (mutant: the joint key added to the drops).
  [Fact]
  public void Stretch_WithNoStand_DropsItsShaftsAndNoKey() {
    BlockPos[] cells = Line(Origin(), 3);
    World.RegisterItem("iiex:shaftkey");
    World.GetBlockEntity(cells[1])!.GetBehavior<BEBehaviorAssembled>()!.Joint =
      new ItemStack(World.World.GetItem(new AssetLocation("iiex:shaftkey")));
    Sys.Enqueue(cells[2]);
    int before = World.Drops.Count;

    Pass();

    Assert.All(cells, c => Assert.False(Stands(c)));
    Assert.Equal(
      [Shaft, Shaft, Shaft],
      World.Drops.Skip(before).Select(d => d.Collectible.Code.ToString())
    );
    Assert.Empty(Sys.Pending);
  }

  // Fails when the floor under the only stand going leaves the stretch standing (mutant: the callback never
  // queues).
  [Fact]
  public void FloorUnderTheOnlyStand_Removed_DropsTheStretch() {
    BlockPos[] cells = Line(Origin(), 3);
    BlockPos floor = cells[1].DownCopy();
    Stone(floor);
    Sys.Enqueue(cells[1]);
    Pass();
    Assert.All(cells, c => Assert.True(Stands(c)));

    World.Accessor.SetBlock(0, floor);
    Changed(cells[1], floor);
    Assert.Equal([cells[1]], Sys.Pending);
    Pass();

    Assert.All(cells, c => Assert.False(Stands(c)));
  }

  // Fails when a stretch that keeps one stand falls (mutant: ShaftSupports.MinPoints 2).
  [Fact]
  public void FloorUnderOneOfTwoStands_Removed_LeavesTheStretchStanding() {
    BlockPos[] cells = Line(Origin(), 3);
    BlockPos floor = cells[1].DownCopy();
    Stone(floor);
    Stone(cells[0].DownCopy());
    Sys.Enqueue(cells[1]);
    Pass();
    Assert.All(cells, c => Assert.True(Stands(c)));

    World.Accessor.SetBlock(0, floor);
    Changed(cells[1], floor);
    Pass();

    Assert.All(cells, c => Assert.True(Stands(c)));
  }

  // Fails when placing a block beside a cell queues it (mutant: the gone test in Notify dropped).
  [Fact]
  public void NeighbourPlaced_DoesNotQueueTheCell() {
    BlockPos[] cells = Line(Origin(), 2);
    BlockPos placed = cells[0].DownCopy();
    Stone(placed);

    Changed(cells[0], placed);

    Assert.Empty(Sys.Pending);
  }

  // Fails when a bevel with an arm does not carry its stretch (mutant: the stretch's hold counts a stand only).
  [Fact]
  public void BevelAloneOnAFloor_HoldsItsStretch() {
    BlockPos start = Origin();
    Set("iiex:mpenergy-bevel-ns", start);
    Stone(start.UpCopy());
    Gear(start);
    BlockPos[] held = Line(start.AddCopy(0, 0, 1), 2);
    Sys.Enqueue(held[1]);

    Pass();

    Assert.All(held, c => Assert.True(Stands(c)));
    Assert.True(Stands(start));
    Assert.Empty(Sys.Pending);
  }

  // Fails when a bevel with an arm and no shaft beside it falls (mutant: the nest check in JudgeBevel removed).
  [Fact]
  public void LoneBevelOnAFloor_Stands() {
    BlockPos start = Origin();
    Set("iiex:mpenergy-bevel-ns", start);
    Stone(start.UpCopy());
    Sys.Enqueue(start);

    Pass();

    Assert.True(Stands(start));
    Assert.Empty(Sys.Pending);
  }

  // Fails when a bevel with no arm and no through gear holds its stretch (mutant: the nest check in JudgeBevel always true).
  [Fact]
  public void OpenBevel_DropsItsStretchAndItself() {
    World.RegisterItem("iiex:bevelgear");
    BlockPos start = Origin();
    Set("iiex:mpenergy-bevel-ns", start);
    (
      World.Accessor.GetBlockEntity(start) as BlockEntityCastIronBevel
    )?.SetBranchGear(BlockFacing.EAST, true);
    BlockPos[] cells = Line(start.AddCopy(0, 0, 1), 2);
    Sys.Enqueue(start);

    Pass();

    Assert.False(Stands(start));
    Assert.All(cells, c => Assert.False(Stands(c)));
    Assert.Contains("iiex:bevelgear", Dropped());
  }

  // Fails when a junction with its through gear and no solid neighbour stops carrying the stretch beside it once its branch
  // shaft is broken (mutant: the Arm != null condition back in ShaftSupports.BevelCarries).
  [Fact]
  public void GearedJunction_BranchBroken_LeavesTheFarStretchStanding() {
    BlockPos bevel = Set("iiex:mpenergy-bevel-ns", Origin());
    Gear(bevel);
    BlockPos far = Set(Shaft, bevel.AddCopy(0, 0, 1));
    BlockPos branch = Set(
      "iiex:mpenergy-shaft-main-we",
      bevel.AddCopy(1, 0, 0)
    );
    Stone(branch.DownCopy());
    Sys.Enqueue(far);
    Pass();
    Assert.True(Stands(far));

    World.Accessor.SetBlock(0, branch);
    Changed(bevel, branch);
    Changed(far, bevel);
    while (Sys.Pending.Count > 0)
      Pass();

    Assert.True(Stands(far));
    Assert.True(Stands(bevel));
  }

  // Fails when taking the through gear off a junction that was a stretch's second carrying point leaves the stretch
  // standing until something else queues it (mutant: no ShaftDropSystem.Enqueue in BlockCastIronBevel.TakeOff).
  [Fact]
  public void ThroughGearTakenOff_DropsTheStretchItCarriedInTheSameTick() {
    World.RegisterItem("iiex:bevelgear");
    BlockPos bevel = Set("iiex:mpenergy-bevel-ns", Origin());
    Gear(bevel);
    BlockPos[] cells = Line(bevel.AddCopy(0, 0, 1), 2);
    Sys.Enqueue(cells[0]);
    Pass();
    Assert.All(cells, c => Assert.True(Stands(c)));

    TestPlayer player = World.Player();
    var block = (BlockCastIronBevel)World.Accessor.GetBlock(bevel);
    Assert.True(
      block.TakeOff(
        World.World,
        bevel,
        new HandFitPoint(bevel, new Vec3d(0.5, 0.5, 0.9)),
        player.Player
      )
    );
    Pass();

    Assert.All(cells, c => Assert.False(Stands(c)));
  }

  // Fails when taking the through gear off a nested junction that keeps a branch gear leaves its stretch for a later pass or sends no line (mutant: JudgeBevel enqueues its neighbours with no cause, or Pass judges only the cells it started with).
  [Fact]
  public void ThroughGearTakenOffANestedJunction_DropsTheStretchInTheSameTickAndTellsThePlayer() {
    World.RegisterItem("iiex:bevelgear");
    BlockPos bevel = Set("iiex:mpenergy-bevel-ns", Origin());
    Stone(bevel.UpCopy());
    Gear(bevel);
    (
      (BlockEntityCastIronBevel)World.Accessor.GetBlockEntity(bevel)!
    ).SetBranchGear(BlockFacing.EAST, true);
    BlockPos[] cells = Line(bevel.AddCopy(0, 0, 1), 2);
    Sys.Enqueue(cells[0]);
    Pass();
    Assert.All(cells, c => Assert.True(Stands(c)));

    TestPlayer player = World.Player();
    var told = Told(player);
    var block = (BlockCastIronBevel)World.Accessor.GetBlock(bevel);
    Assert.True(
      block.TakeOff(
        World.World,
        bevel,
        new HandFitPoint(bevel, new Vec3d(0.5, 0.5, 0.05)),
        player.Player
      )
    );
    Pass();

    Assert.All(cells, c => Assert.False(Stands(c)));
    Assert.Single(told);
  }

  #endregion

  #region Told

  private static List<(string Key, object[] Args)> Told(TestPlayer player) {
    var sent = new List<(string, object[])>();
    player
      .ServerPlayer!.When(p =>
        p.SendLocalisedMessage(
          Arg.Any<int>(),
          Arg.Any<string>(),
          Arg.Any<object[]>()
        )
      )
      .Do(ci => sent.Add((ci.ArgAt<string>(1), ci.ArgAt<object[]>(2))));
    return sent;
  }

  // Fails when the player who broke the carrying floor is not told which block went (mutant: no chat line in Fall).
  [Fact]
  public void BreakingTheCarryingFloor_TellsThePlayerOnceWhichBlockWent() {
    BlockPos[] cells = Line(Origin(), 3);
    BlockPos floor = cells[1].DownCopy();
    Stone(floor);
    Sys.Enqueue(cells[1]);
    Pass();
    TestPlayer player = World.Player();
    var told = Told(player);

    Block stone = World.Accessor.GetBlock(floor);
    Sys.NoteBreak(floor, player.ServerPlayer!, stone);
    World.Accessor.SetBlock(0, floor);
    Changed(cells[1], floor);
    Pass();

    Assert.All(cells, c => Assert.False(Stands(c)));
    (string key, object[] args) = Assert.Single(told);
    Assert.Equal("iiex:shaftdrop-fell", key);
    Assert.Equal(
      Lang.GetMatchingL(
        player.ServerPlayer!.LanguageCode,
        stone.Code.Domain + ":block-" + stone.Code.Path
      ),
      args[0]
    );
  }

  // Fails when a drop caused by a shaft cell taken out reads as a lost support (mutant: Fall always sends iiex:shaftdrop-fell).
  [Fact]
  public void CuttingTheLineAtAShaftCell_TellsThePlayerTheLineWasCutThere() {
    BlockPos[] cells = Line(Origin(), 4);
    Stone(cells[0].DownCopy());
    Stone(cells[1].DownCopy());
    Sys.Enqueue(cells[1]);
    Pass();
    TestPlayer player = World.Player();
    var told = Told(player);

    Block shaft = World.Accessor.GetBlock(cells[1]);
    Sys.NoteBreak(cells[1], player.ServerPlayer!, shaft);
    World.Accessor.SetBlock(0, cells[1]);
    Changed(cells[2], cells[1]);
    Pass();

    Assert.True(Stands(cells[0]));
    Assert.False(Stands(cells[2]));
    Assert.False(Stands(cells[3]));
    (string key, object[] args) = Assert.Single(told);
    Assert.Equal("iiex:shaftdrop-cut", key);
    Assert.Equal(
      Lang.GetMatchingL(
        player.ServerPlayer!.LanguageCode,
        shaft.Code.Domain + ":block-" + shaft.Code.Path
      ),
      args[0]
    );
  }

  // Fails when a drop nobody caused sends a line (mutant: the line sent to a cause left over from an earlier cell).
  [Fact]
  public void AFloorGoingWithNoPlayer_SendsNoLine() {
    BlockPos[] cells = Line(Origin(), 3);
    BlockPos floor = cells[1].DownCopy();
    Stone(floor);
    Sys.Enqueue(cells[1]);
    Pass();
    var told = Told(World.Player());

    World.Accessor.SetBlock(0, floor);
    Changed(cells[1], floor);
    Pass();

    Assert.All(cells, c => Assert.False(Stands(c)));
    Assert.Empty(told);
  }

  // Fails when the player who took the carrying gear off is not told (mutant: TakeOff enqueues with no cause).
  [Fact]
  public void ThroughGearTakenOff_TellsThePlayerTheJunctionWent() {
    World.RegisterItem("iiex:bevelgear");
    BlockPos bevel = Set("iiex:mpenergy-bevel-ns", Origin());
    Gear(bevel);
    BlockPos[] cells = Line(bevel.AddCopy(0, 0, 1), 2);
    Sys.Enqueue(cells[0]);
    Pass();
    TestPlayer player = World.Player();
    var told = Told(player);

    var block = (BlockCastIronBevel)World.Accessor.GetBlock(bevel);
    Assert.True(
      block.TakeOff(
        World.World,
        bevel,
        new HandFitPoint(bevel, new Vec3d(0.5, 0.5, 0.9)),
        player.Player
      )
    );
    string name = Lang.GetMatchingL(
      player.ServerPlayer!.LanguageCode,
      block.Code.Domain + ":block-" + block.Code.Path
    );
    Pass();

    (string key, object[] args) = Assert.Single(told);
    Assert.Equal("iiex:shaftdrop-fell", key);
    Assert.Equal(name, args[0]);
  }

  #endregion

  #region Unloaded

  // Fails when a stretch with an unloaded neighbour at its far cell is judged (mutant: the SurroundingsLoaded wait in Evaluate removed).
  [Fact]
  public void StretchReachingAnUnloadedChunk_WaitsThenFalls() {
    BlockPos start = new BlockPos(Origin().X, 100, 317);
    BlockPos[] cells = Line(start, 3);
    BlockPos beyond = new BlockPos(start.X, 100, 330);
    Sys.Enqueue(cells[0]);
    World.UnloadChunkAt(beyond);
    try {
      Pass();

      Assert.Equal([cells[0]], Sys.Pending);
      Assert.All(cells, c => Assert.True(Stands(c)));
    } finally {
      World.LoadChunkAt(beyond);
    }

    Pass();

    Assert.Empty(Sys.Pending);
    Assert.All(cells, c => Assert.False(Stands(c)));
  }

  // Fails when a bevel with a neighbour in an unloaded chunk off its through axis is judged (mutant: the SurroundingsLoaded wait in JudgeBevel removed).
  [Fact]
  public void BevelBesideAnUnloadedChunkOffItsAxis_WaitsThenFalls() {
    BlockPos bevel = Set("iiex:mpenergy-bevel-ns", new BlockPos(127, 100, 345));
    BlockPos beyond = new BlockPos(128, 100, 345);
    Sys.Enqueue(bevel);
    World.UnloadChunkAt(beyond);
    try {
      Pass();

      Assert.Equal([bevel], Sys.Pending);
      Assert.True(Stands(bevel));
    } finally {
      World.LoadChunkAt(beyond);
    }

    Pass();

    Assert.Empty(Sys.Pending);
    Assert.False(Stands(bevel));
  }

  #endregion

  #region Neighbours

  // Fails when the walk or the verdict crosses a hub (mutant: the stretch's hold counts a stand only, not a carried cell).
  [Fact]
  public void StretchesBesideAHub_StandWhileTheHubCarriesThem() {
    BlockPos hub = Origin();
    Hub(hub);
    BlockPos[] low = Line(hub.AddCopy(0, 0, -2), 2);
    BlockPos[] high = Line(hub.AddCopy(0, 0, 1), 2);
    Sys.Enqueue(low[0]);
    Sys.Enqueue(high[1]);

    Pass();

    Assert.All(low.Concat(high), c => Assert.True(Stands(c)));
  }

  // Fails when a stretch is walked again for each of its pending cells (mutant: the walked-cell record ignored).
  [Fact]
  public void Pass_WalksEachStretchOnce() {
    BlockPos[] cells = Line(Origin(), 3);
    Stone(cells[0].DownCopy());
    foreach (BlockPos cell in cells)
      Sys.Enqueue(cell);
    int walked = Sys.Walks;

    Pass();

    Assert.Equal(1, Sys.Walks - walked);
    Assert.Empty(Sys.Pending);
  }

  // Fails when a stretch over the bound is walked again from each pending cell it holds (mutant: only the start recorded as walked).
  [Fact]
  public void StretchOverTheBound_IsWalkedOnce() {
    BlockPos[] cells = Line(Origin(), ShaftDropSystem.MaxStretch + 10);
    Sys.Enqueue(cells[0]);
    Sys.Enqueue(cells[1]);
    int walked = Sys.Walks;

    Pass();

    Assert.Equal(1, Sys.Walks - walked);
    Assert.Empty(Sys.Pending);
    Assert.All(cells, c => Assert.True(Stands(c)));
  }

  #endregion

  #region Bevel

  // Fails when a bevel that stops nesting leaves a through stretch with no other support standing (mutant: the queueing of joined cells removed).
  [Fact]
  public void NestRemoved_JudgesEachThroughStretchOnItsOwn() {
    BlockPos bevel = Set("iiex:mpenergy-bevel-ns", Origin());
    BlockPos floor = bevel.DownCopy();
    Stone(floor);
    BlockPos north = Set(Shaft, bevel.AddCopy(0, 0, -1));
    BlockPos[] south = Line(bevel.AddCopy(0, 0, 1), 2);
    Stone(south[0].DownCopy());
    Stone(south[1].DownCopy());

    World.Accessor.SetBlock(0, floor);
    Changed(bevel, floor);
    while (Sys.Pending.Count > 0)
      Pass();

    Assert.False(Stands(north));
    Assert.All(south, c => Assert.True(Stands(c)));
    Assert.Empty(Sys.Pending);
  }

  // Fails when a pinion beside a bevel that stops nesting is never judged (mutant: the queueing of cross-axis cells removed).
  [Fact]
  public void NestRemoved_JudgesTheFloatingPinion() {
    BlockPos bevel = Set("iiex:mpenergy-bevel-ns", Origin());
    BlockPos floor = bevel.DownCopy();
    Stone(floor);
    Hub(bevel.AddCopy(0, 0, 1));
    BlockPos pinion = Set(
      "iiex:mpenergy-shaft-main-we",
      bevel.AddCopy(1, 0, 0)
    );
    Sys.Enqueue(bevel);
    Pass();
    Assert.True(Stands(pinion));

    World.Accessor.SetBlock(0, floor);
    Changed(bevel, floor);
    Pass();
    Pass();

    Assert.False(Stands(pinion));
    Assert.True(Stands(bevel));
    Assert.Empty(Sys.Pending);
  }

  // Fails when a falling stretch takes the bevel at its end though the bevel's other side stands (mutant: every cell of the stretch broken, the bevel filter removed).
  [Fact]
  public void FloatingStretch_LeavesItsBevelWhenTheOtherSideStands() {
    BlockPos bevel = Set("iiex:mpenergy-bevel-ns", Origin());
    BlockPos[] north = Line(bevel.AddCopy(0, 0, -2), 2);
    BlockPos[] south = Line(bevel.AddCopy(0, 0, 1), 2);
    Stone(south[0].DownCopy());
    Stone(south[1].DownCopy());
    Sys.Enqueue(north[0]);

    for (int i = 0; i < 4; i++)
      Pass();

    Assert.All(north, c => Assert.False(Stands(c)));
    Assert.True(Stands(bevel));
    Assert.All(south, c => Assert.True(Stands(c)));
    Assert.Empty(Sys.Pending);
  }

  // Fails when a bevel between two floating stretches stays (mutant: the left-out bevel never queued).
  [Fact]
  public void BevelBetweenTwoFloatingStretches_FallsWithThem() {
    BlockPos bevel = Set("iiex:mpenergy-bevel-ns", Origin());
    BlockPos[] north = Line(bevel.AddCopy(0, 0, -2), 2);
    BlockPos[] south = Line(bevel.AddCopy(0, 0, 1), 2);
    Sys.Enqueue(north[0]);

    for (int i = 0; i < 4; i++)
      Pass();

    Assert.All(north.Concat(south), c => Assert.False(Stands(c)));
    Assert.False(Stands(bevel));
    Assert.Empty(Sys.Pending);
  }

  // Fails when a gap past the span drops more or less than the cells beyond the overhang of each support
  // (mutant: the whole gap falls).
  [Fact]
  public void RunWithAGapPastTheSpan_DropsOnlyTheCellsBeyondTheOverhangs() {
    BlockPos[] cells = Line(Origin(), 7);
    foreach (int i in new[] { 0, 3, 6 })
      Stone(cells[i].DownCopy());
    World.Accessor.SetBlock(0, cells[3].DownCopy());
    Sys.Enqueue(cells[3]);

    for (int i = 0; i < 4; i++)
      Pass();

    Assert.Equal(
      [true, true, true, false, true, true, true],
      cells.Select(Stands)
    );
    Assert.Empty(Sys.Pending);
  }

  // Fails when a run past the overhang of its last support keeps its cells or drops more than the two beyond it
  // (mutant: an end gap keeps one cell of overhang).
  [Fact]
  public void RunPastTheOverhangOfItsLastSupport_DropsTheCellsBeyondIt() {
    BlockPos[] cells = Line(Origin(), 6);
    Stone(cells[0].DownCopy());
    Stone(cells[1].DownCopy());
    Stone(cells[5].DownCopy());
    World.Accessor.SetBlock(0, cells[5].DownCopy());
    Sys.Enqueue(cells[5]);

    for (int i = 0; i < 4; i++)
      Pass();

    Assert.Equal([true, true, true, true, false, false], cells.Select(Stands));
    Assert.Empty(Sys.Pending);
  }

  #endregion
}
