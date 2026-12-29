using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shared base of the held-feed machines: mounting, taking out, fitting a tool and the cut under a hold,
/// on a test machine standing on the lathe's block and kind with a drive two cells from its principal.</summary>
[Collection(IiexWorldCollection.Name)]
public class HeldToolTests : IClassFixture<IiexWorld> {
  private const float PeriodJoules = 140_000_000f;
  private const string Blank = "test:heldblank";
  private const string Other = "test:heldother";
  private const string Done = "test:helddone";
  private const string Hand = "test:handplayer";

  private readonly IiexWorld _shared;
  private readonly TestWorld _world;
  private readonly Item _cutter;

  public HeldToolTests(IiexWorld shared) {
    _shared = shared;
    _world = shared.World;
    _world.Calendar.SpeedOfTime.Returns(60f);
    _world.Calendar.CalendarSpeedMul.Returns(0.5f);
    foreach (string code in new[] { Blank, Other, Done })
      _world.RegisterItem(code);
    _cutter = _world.RegisterItem("test:heldcutter");
    _cutter.Durability = 3;
    _cutter.Attributes = new JsonObject(
      JObject.FromObject(MachineTool.Tier(2, "cutter", null, 1))
    );
  }

  private sealed class TestHeld : BlockEntityHeldTool {
    public readonly TestCuts JobSet = new();
    private readonly ToolJobBridge _bridge = new();
    public int Dirtied;

    protected override JobRegistry Jobs =>
      _bridge.Of(
        ToolJobBridge.Shipped("iiex:lathe"),
        JobSet,
        Materials,
        Api?.World
      );

    protected override (int X, int Y, int Z) DriveOffset => (1, 0, 0);

    public BlockPos Drive => DriveCell;

    public double DriveAngle => DriveAngleRad;

    public void SeedRun(ICoreClientAPI capi, BlockPos anchor) {
      var turning = GetBehavior<BEBehaviorTurningParts>()!;
      turning.Api = capi;
      turning.SetRun(0, NodeKey.Centre(anchor), 1f);
    }

    public override void MarkDirty(
      bool redrawOnClient = false,
      IPlayer? skipPlayer = null
    ) {
      Dirtied++;
      base.MarkDirty(redrawOnClient, skipPlayer);
    }
  }

  private sealed record Stand(TestHeld Tool, BlockPos Pos);

  private Stand Stood(string facing = "n") {
    BlockPos cell = _shared.Cell(6);
    var pos = new BlockPos(cell.X + 4, 0, cell.Z + 1);
    Block block = _world.World.GetBlock(
      new AssetLocation("iiex:forming-lathe-" + facing)
    );
    var tool = new TestHeld();
    tool.JobSet.Contribute([
      new MachiningJob(
        "turn",
        Blank,
        Done,
        1,
        "castiron",
        null,
        PeriodJoules,
        0,
        1,
        null,
        [],
        [],
        null
      ),
    ]);
    block.OnBlockPlaced(_world.World, pos);
    _world.Place(pos, block, tool);
    _world.Initialize(tool);
    RccFake.Complete(tool);
    tool.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack = new ItemStack(
      _cutter
    );
    return new Stand(tool, pos);
  }

  private static void Plant(TestHeld tool, int completed) =>
    RccFake.Plant(tool, completed, 5);

  private ItemSlot Slot(string code) =>
    new DummySlot(
      new ItemStack(_world.World.GetItem(new AssetLocation(code))!, 2)
    );

  private static string? Piece(Stand s) =>
    s
      .Tool.Inventory[BlockEntityMachineTool.WorkSlot]
      .Itemstack?.Collectible.Code.ToString();

  private void Cut(Stand s, int seconds = 1) {
    for (int i = 0; i < seconds; i++) {
      s.Tool.Hold(Hand);
      _world.FireBlockEntityTicks(1f);
    }
  }

  // Fails when a second piece is mounted over the first (mutant: the occupied check dropped).
  [Fact]
  public void Mount_refuses_a_second_piece() {
    Stand s = Stood();
    Assert.Equal(HeldToolRefusal.None, s.Tool.Mount(Slot(Blank)));

    ItemSlot other = Slot(Blank);
    Assert.Equal(HeldToolRefusal.Occupied, s.Tool.Mount(other));

    Assert.Equal(2, other.Itemstack.StackSize);
    Assert.Equal(Blank, Piece(s));
  }

  // Fails when a piece no job takes is mounted (mutant: NoJob returns None).
  [Fact]
  public void A_piece_no_job_takes_is_refused() {
    Stand s = Stood();
    ItemSlot slot = Slot(Other);

    Assert.Equal(HeldToolRefusal.NoJob, s.Tool.Mount(slot));

    Assert.Null(Piece(s));
    Assert.Equal(2, slot.Itemstack.StackSize);
  }

  // Fails when a machine short of its last stage takes a piece (mutant: the unbuilt check dropped).
  [Fact]
  public void An_unbuilt_machine_takes_no_piece() {
    Stand s = Stood();
    Plant(s.Tool, 0);

    Assert.False(s.Tool.IsConstructed);
    Assert.Equal(HeldToolRefusal.Unbuilt, s.Tool.Mount(Slot(Blank)));
    Assert.Null(Piece(s));
  }

  // Fails when a machine whose block declares no construction reads as unbuilt (mutant: a missing behaviour
  // reads unbuilt).
  [Fact]
  public void No_stages_counts_as_built() {
    Stand s = Stood();
    s.Tool.Behaviors.RemoveAll(b => b is ExRightClickConstructable);
    BlockEntityBehaviorType[] declared = s.Tool.Block.BlockEntityBehaviors;
    s.Tool.Block.BlockEntityBehaviors = [];
    try {
      Assert.True(s.Tool.IsConstructed);
      Assert.Equal(HeldToolRefusal.None, s.Tool.Mount(Slot(Blank)));
    } finally {
      s.Tool.Block.BlockEntityBehaviors = declared;
    }
  }

  // Fails when fitting writes the slot without sending it (mutant: FitTool sets Itemstack without MarkDirty).
  [Fact]
  public void Fitting_a_tool_sends_the_slot() {
    Stand s = Stood();
    s.Tool.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack = null;
    s.Tool.Dirtied = 0;

    s.Tool.FitTool(new ItemStack(_cutter), out ItemStack? previous);

    Assert.Null(previous);
    Assert.True(s.Tool.Dirtied > 0);
    Assert.Equal(
      _cutter.Code.ToString(),
      s.Tool.Inventory[BlockEntityMachineTool.ToolSlot]
        .Itemstack?.Collectible.Code.ToString()
    );
  }

  // Fails when a taken-out part loses its cut (mutant: TakeWork stamps no progress) or a piece mounted again
  // starts over (mutant: SyncPiece does not resume).
  [Fact]
  public void Taken_out_part_cut_resumes_when_mounted_again() {
    Stand s = Stood();
    s.Tool.Mount(Slot(Blank));
    MpRunSeed.Turn(_world, s.Tool.Drive, 5f);
    Cut(s);
    double cut = s.Tool.Progress;
    Assert.True(cut > 0d);

    ItemStack? taken = s.Tool.TakePiece();

    Assert.Equal(Blank, taken?.Collectible.Code.ToString());
    Assert.True(WorkProgress.Within(taken?.Attributes) > 0f);
    Assert.Equal(0d, s.Tool.Progress);
    s.Tool.Mount(new DummySlot(taken));
    Assert.Equal(cut, s.Tool.Progress, 3);
    Assert.False(Piece(s) is null);
    Assert.Equal(
      0f,
      WorkProgress.Within(
        s.Tool.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack?.Attributes
      )
    );
  }

  // Fails when a piece cut on another kind of machine resumes here (mutant: Resume ignores the route's kind).
  [Fact]
  public void A_part_cut_piece_of_another_kind_starts_over() {
    Stand s = Stood();
    var stack = new ItemStack(_world.World.GetItem(new AssetLocation(Blank))!);
    stack.Attributes.SetString(
      WorkProgress.RouteKey,
      WorkProgress.MachineRoute("iiex:shaper", "turn")
    );
    stack.Attributes.SetFloat(WorkProgress.WithinKey, 1_000_000f);

    s.Tool.Mount(new DummySlot(stack));

    Assert.Equal(0d, s.Tool.Progress);
  }

  // Fails when the cut advances with no hold, or goes on after the hold lapses (mutant: Release ignored).
  [Fact]
  public void Cuts_only_while_held() {
    Stand s = Stood();
    s.Tool.Mount(Slot(Blank));
    MpRunSeed.Turn(_world, s.Tool.Drive, 5f);

    _world.FireBlockEntityTicks(1f);
    Assert.Equal(0d, s.Tool.Progress);

    Cut(s);
    double cut = s.Tool.Progress;
    Assert.True(cut > 0d);

    s.Tool.Release(Hand);
    _world.FireBlockEntityTicks(1f);
    Assert.Equal(cut, s.Tool.Progress, 6);
  }

  // Fails when the drive is read at a cell other than the principal's offset (mutant: drive read from the filler BE).
  [Theory]
  [InlineData("n", 1, 0)]
  [InlineData("e", 0, 1)]
  [InlineData("s", -1, 0)]
  [InlineData("w", 0, -1)]
  public void Drive_is_read_at_the_principal(string facing, int dx, int dz) {
    Stand s = Stood(facing);

    Assert.Equal(
      new BlockPos(s.Pos.X + dx, s.Pos.Y, s.Pos.Z + dz),
      s.Tool.Drive
    );

    s.Tool.Mount(Slot(Blank));
    MpRunSeed.Turn(_world, s.Tool.Drive, 5f);
    Cut(s);
    Assert.True(s.Tool.Progress > 0d);
  }

  // Fails when the cycle's angle is read from a node other than the principal's first (mutant: DriveAngleRad reads
  // node 1).
  [Theory]
  [InlineData("n", 1.25f)]
  [InlineData("s", 4.5f)]
  public void Drive_angle_is_the_principals_run_angle(
    string facing,
    float angle
  ) {
    Stand s = Stood(facing);
    ICoreClientAPI capi = _world.ClientApi;
    s.Tool.SeedRun(capi, s.Tool.Drive);

    MpRunAngles
      .For(capi)
      .Receive(
        new MpRunAnglePacket {
          X = [s.Tool.Drive.X],
          Y = [s.Tool.Drive.Y],
          Z = [s.Tool.Drive.Z],
          Slot = [NodeKey.Centre(s.Tool.Drive).Slot],
          Angle = [angle],
          Speed = [0f],
        },
        0
      );

    Assert.Equal(angle, s.Tool.DriveAngle, 4);
  }
}
