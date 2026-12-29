using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Ladle.BlockEntities;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A furnace tap over a ladle support: the pour into its launder and the tap's lines.</summary>
[Collection("RccSettings")]
public class TapIntoSupportTests {
  private const string Iron = LadleSupportTests.Iron;
  private const string Copper = "game:ingot-copper";
  private static readonly string Slag = MoltenMetal.SlagCode;
  private const string NoSink =
    "No canal, ladle or ladle support under the tap";

  private const string LaunderSet = "The metal in the launder has set";

  private sealed class HoleHost : BlockEntity;

  private sealed record Rig(
    TestWorld World,
    FurnaceTapHole Tap,
    BlockEntityLadleSupport Support
  ) {
    public BlockEntityLadle Ladle => LadleSupportTests.Ladle(World);

    public BEBehaviorMoltenCell Launder => Support.Launder!;

    public int Pour(string metal, int units, float temperature = 1600f) =>
      Tap.TryPourMetal(
        new ItemStack(World.World.GetItem(new AssetLocation(metal))!, units),
        temperature
      );
  }

  // An open hole one cell outward of the west support and one up, its launder running out to the west.
  private static Rig Stood(string tapSide = "west") {
    TestWorld world = LadleSupportTests.Stand();
    world.RegisterItem(Slag, 1500f);
    LadleSupportTests.Attach(world, BlockFacing.WEST);
    BlockEntityLadleSupport support = LadleSupportTests.Support(
      world,
      BlockFacing.WEST
    );
    BlockFacing facing = BlockFacing.FromCode(tapSide);
    var host = new HoleHost {
      Pos = support.Pos.AddCopy(facing).Up(),
      Block = TestBlocks.Configure(new Block(), "iiex:furnace-testhole", 700),
    };
    world.Place(host.Pos, host.Block, host);
    world.Attach(host);
    var tap = new FurnaceTapHole(host, () => facing, () => null);
    tap.SetPlugged(false);
    return new Rig(world, tap, support);
  }

  // Fails when the tap's sink leaves the support out (mutant: Support?.TapSink dropped from SinkAt).
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void The_pour_runs_down_the_launder_into_the_ladle(bool stopperOpen) {
    Rig rig = Stood();
    rig.Ladle.SetStopper(stopperOpen);

    Assert.Equal(50, rig.Pour(Iron, 50));
    Assert.Equal(50, rig.Launder.CellAmount);
    rig.Support.Tick();

    Assert.Equal(50, rig.Ladle.Units);
    Assert.Equal(0, rig.Launder.CellAmount);
  }

  // Fails when a support short of its last stage takes the pour (mutant: IsBuilt dropped from Support).
  [Fact]
  public void An_unfinished_support_is_no_sink() {
    Rig rig = Stood();
    LadleBuild.To(rig.Support, rig.Support.Stage - 1);

    Assert.False(rig.Tap.HasSinkBelow());
    Assert.Equal(0, rig.Pour(Iron, 50));
    Assert.Equal(0, rig.Launder.CellAmount);
  }

  // Fails when a support looking another way takes the pour (mutant: the OuterFace test dropped from Support).
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  public void A_support_looking_another_way_is_no_sink(string tapSide) {
    Rig rig = Stood(tapSide);

    Assert.False(rig.Tap.HasSinkBelow());
    Assert.Equal(0, rig.Pour(Iron, 50));
    Assert.Equal(0, rig.Launder.CellAmount);
  }

  // Fails when a bar breaks a running launder or bath (mutant: the liquid refusal dropped from the support's crowbar),
  // or the chisel takes running metal (mutant: the chisel's set tests dropped on the support or the ladle).
  [Fact]
  public void A_running_pour_refuses_the_bar_at_the_launder_and_at_the_ladle() {
    Rig rig = Stood();
    rig.Pour(Iron, 50);
    rig.Support.Tick();
    rig.Pour(Iron, 50);
    TestPlayer player = rig.World.Player("breaker");
    player.GameMode = EnumGameMode.Survival;
    TestPlayer chiseller = LadleSupportTests.Chiseller(rig.World);

    chiseller.Interact(rig.Support.Pos);
    chiseller.Interact(LadleSupportTests.LadlePos.AddCopy(-1, 1, -1));
    player.Interact(rig.Support.Pos, CrowbarTool.In(rig.World), seconds: 1f);
    player.Interact(
      LadleSupportTests.LadlePos.AddCopy(-1, 1, -1),
      CrowbarTool.In(rig.World),
      seconds: 1f
    );

    Assert.Equal(2, CrowbarTool.Refusals(player));
    Assert.Equal(50, rig.Launder.CellAmount);
    Assert.Equal(50, rig.Ladle.Units);
    Assert.Equal(0, LadleSupportTests.Bits(chiseller));
    Assert.Empty(rig.World.Spawns);
  }

  // Fails when the full launder is not warmed (mutant: LaunderSink dropped from HearsRefusals).
  [Fact]
  public void A_full_launder_takes_nothing_and_is_kept_warm() {
    Rig rig = Stood();
    int capacity = rig.Launder.MaxUnitCapacity;
    Assert.Equal(capacity, rig.Pour(Iron, capacity + 20, 1550f));

    Assert.Equal(0, rig.Pour(Iron, 20, 1650f));

    Assert.Equal(capacity, rig.Launder.CellAmount);
    Assert.Equal(1650f, rig.Launder.CellTemperature, 1f);
  }

  // Fails when a full ladle's launder fills (mutant: LadleFull dropped from CanReceiveAny).
  [Fact]
  public void A_launder_behind_a_full_ladle_takes_nothing() {
    Rig rig = Stood();
    rig.Ladle.Receive(
      new ItemStack(rig.World.World.GetItem(new AssetLocation(Iron))!),
      BlockEntityLadle.Capacity,
      1600f
    );

    Assert.Equal(0, rig.Pour(Iron, 50));
    Assert.Equal(0, rig.Launder.CellAmount);
    Assert.True(rig.Tap.HasSinkBelow());
  }

  // Fails when another metal's heat warms the launder (mutant: the Matches test dropped from ReceiveLiquidMetal).
  [Fact]
  public void Another_metal_than_the_launders_is_refused_and_warms_nothing() {
    Rig rig = Stood();
    rig.Pour(Iron, 40, 1550f);

    Assert.Equal(0, rig.Pour(Copper, 20, 1900f));

    Assert.Equal(Iron, rig.Launder.CellMetalType);
    Assert.Equal(40, rig.Launder.CellAmount);
    Assert.Equal(1550f, rig.Launder.CellTemperature, 1f);
  }

  // Fails when a set launder is warmed by the pour it refuses (mutant: the Solidified test dropped from
  // ReceiveLiquidMetal).
  [Fact]
  public void Metal_set_in_the_launder_stops_the_pour() {
    Rig rig = Stood();
    rig.Launder.PushMetalRaw(40, Iron, 300f, rig.World.World);
    rig.Launder.UpdateThermal(rig.World.World);
    Assert.True(rig.Launder.Solidified);

    Assert.Equal(0, rig.Pour(Iron, 20, 1600f));

    Assert.Equal(40, rig.Launder.CellAmount);
    Assert.Equal(300f, rig.Launder.CellTemperature, 1f);
  }

  // Fails when a support with no ladle refuses the pour (mutant: LadleFull true where no ladle stands).
  [Fact]
  public void A_launder_with_no_ladle_fills_and_holds() {
    Rig rig = Stood();
    rig.World.Accessor.RemoveBlockEntity(LadleSupportTests.LadlePos);
    int capacity = rig.Launder.MaxUnitCapacity;

    Assert.Equal(capacity, rig.Pour(Iron, capacity + 20));
    rig.Support.Tick();

    Assert.Equal(capacity, rig.Launder.CellAmount);
  }

  // Fails when the launder refuses slag (mutant: CanReceive false for the slag code).
  [Fact]
  public void Slag_floats_in_the_ladle_and_iron_follows_once_the_launder_is_drawn() {
    Rig rig = Stood();
    rig.Ladle.Receive(
      new ItemStack(rig.World.World.GetItem(new AssetLocation(Iron))!),
      100,
      1600f
    );

    Assert.Equal(30, rig.Pour(Slag, 30));
    Assert.Equal(0, rig.Pour(Iron, 20));
    rig.Support.Tick();

    Assert.Equal(100, rig.Ladle.Units);
    Assert.Equal(30, rig.Ladle.SlagUnits);
    Assert.Equal(20, rig.Pour(Iron, 20));
  }

  // Fails when the stream stops at the spout's declared landing (mutant: the support's case out of MoltenFeet.Over).
  [Fact]
  public void The_stream_lands_on_the_launders_surface() {
    Rig rig = Stood();
    float empty = rig.Tap.StreamFoot!.Value;

    rig.Pour(Iron, rig.Launder.MaxUnitCapacity);

    Assert.Equal(BlockEntityLadleSupport.SurfaceY(0f) - 16f, empty, 0.001f);
    Assert.Equal(
      BlockEntityLadleSupport.SurfaceY(1f) - 16f,
      rig.Tap.StreamFoot!.Value,
      0.001f
    );
  }

  #region A furnace's own taps

  // The furnace's tap with a ladle beyond its spout and the support between them.
  private static (
    BlockEntityLadleSupport Support,
    BlockEntityLadle Ladle
  ) Under(TestWorld world, FurnaceTapHole tap) {
    BlockPos spout = tap.SpoutPos()!;
    BlockFacing toFurnace = BlockFacing.FromNormal(
      new Vec3i(tap.Pos.X - spout.X, 0, tap.Pos.Z - spout.Z)
    );
    world.Accessor.RemoveBlockEntity(spout);
    world.Accessor.SetBlock(0, spout);
    BlockPos at = spout.AddCopy(toFurnace.Opposite, 2).Down();
    LadleSupportTests.StandInto(world, at, toFurnace.Opposite);
    LadleSupportTests.AttachTo(world, at, toFurnace);
    return (
      (BlockEntityLadleSupport)world.GetBlockEntity(spout)!,
      (BlockEntityLadle)world.GetBlockEntity(at)!
    );
  }

  private static (ShaftOutTests.Stood Stood, FurnaceTapHole Tap) Furnace(
    bool cupola,
    bool slag
  ) {
    ShaftOutTests.Stood stood = ShaftOutTests.Stand(cupola);
    BlockPos cell = slag
      ? stood.Furnace.SlagTapPos!
      : stood.Furnace.MetalTapPos!;
    stood.World.RegisterItem(Slag, 1500f);
    stood.World.RegisterItem(
      MetalRegistry.MoltenItemOf("pigiron").ToString(),
      1500f
    );
    return (stood, (FurnaceTapHole)stood.Furnace.TapAt(cell)!);
  }

  // Fails when the furnace's iron tap does not reach the support (mutant: Support?.TapSink dropped from SinkAt).
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void The_iron_tap_drains_its_pool_into_the_launder(bool cupola) {
    (ShaftOutTests.Stood stood, FurnaceTapHole tap) = Furnace(cupola, false);
    (BlockEntityLadleSupport support, _) = Under(stood.World, tap);
    stood.Furnace.Pool.AddLiquid(PoolMaterial.Iron, 500, 1600f);
    tap.SetPlugged(false);

    ShaftOutTests.Drain(stood);

    Assert.True(support.Launder!.CellAmount > 0);
    Assert.True(stood.Furnace.PooledMetalUnits < 500);
  }

  // Fails when SinkAt leaves the support out, or an unfinished support is taken for a sink.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void The_slag_tap_pours_into_a_finished_support_only_and_heaps_nothing(
    bool built
  ) {
    (ShaftOutTests.Stood stood, FurnaceTapHole tap) = Furnace(false, true);
    (BlockEntityLadleSupport support, _) = Under(stood.World, tap);
    if (!built)
      LadleBuild.To(support, support.Stage - 1);
    tap.SetPlugged(false);
    Assert.True(tap.IsSlagTap);

    int left = tap.TryPourMetal(
      new ItemStack(stood.World.World.GetItem(new AssetLocation(Slag))!, 30),
      1500f
    );

    Assert.Equal(built ? 30 : 0, left);
    Assert.Equal(built ? 30 : 0, support.Launder!.CellAmount);
    Assert.Same(support, stood.World.GetBlockEntity(tap.SpoutPos()!));
  }

  private static string Look(
    bool otherInLaunder,
    int ladleUnits,
    string ladleMetal,
    int launderUnits
  ) {
    (ShaftOutTests.Stood stood, FurnaceTapHole tap) = Furnace(false, false);
    stood.World.RegisterItem(Copper, 1084f);
    (BlockEntityLadleSupport support, BlockEntityLadle ladle) = Under(
      stood.World,
      tap
    );
    stood.Furnace.Pool.AddLiquid(PoolMaterial.Iron, 500, 1600f);
    if (ladleUnits > 0)
      ladle.Receive(
        new ItemStack(
          stood.World.World.GetItem(new AssetLocation(ladleMetal))!
        ),
        ladleUnits,
        1600f
      );
    if (launderUnits < 0)
      launderUnits = support.Launder!.MaxUnitCapacity;
    if (launderUnits > 0)
      support.Launder!.PushMetalRaw(
        launderUnits,
        otherInLaunder
          ? Copper
          : MetalRegistry.MoltenItemOf("pigiron").ToString(),
        1600f,
        stood.World.World
      );
    tap.SetPlugged(false);
    return FurnaceInfo.Read(stood.Furnace, tap);
  }

  // Fails when the support's branch leaves WaitingLine, or one of TapWaitingLine's cases is dropped or
  // names the ladle for the launder.
  [Theory]
  [InlineData(true, 0, Iron, 10, "ladlewaits-furnace-launder")]
  [InlineData(false, -1, Iron, 0, "ladlewaits-furnace-full")]
  [InlineData(false, 100, Copper, -1, "ladlewaits-furnace-metal")]
  [InlineData(false, 100, Copper, 10, null)]
  [InlineData(false, 0, Iron, -1, null)]
  public void The_tap_names_why_nothing_goes_in(
    bool otherInLaunder,
    int ladleUnits,
    string ladleMetal,
    int launderUnits,
    string? key
  ) {
    using WindowRig lang = CupolaInfoTests.EnglishRig();

    string text = Look(
      otherInLaunder,
      ladleUnits < 0 ? BlockEntityLadle.Capacity : ladleUnits,
      ladleMetal,
      launderUnits
    );

    Assert.Equal(key == "ladlewaits-furnace-full", text.Contains("is full"));
    Assert.Equal(
      key == "ladlewaits-furnace-metal",
      text.Contains("the ladle holds Copper")
    );
    Assert.Equal(
      key == "ladlewaits-furnace-launder",
      text.Contains("the launder holds Copper")
    );
    Assert.DoesNotContain(NoSink, text);
  }

  // Fails when TapWaitingLine or the support's own info leaves the set launder out.
  [Fact]
  public void A_set_launder_is_named_on_the_tap_and_on_the_support() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    (ShaftOutTests.Stood stood, FurnaceTapHole tap) = Furnace(false, false);
    (BlockEntityLadleSupport support, _) = Under(stood.World, tap);
    stood.Furnace.Pool.AddLiquid(PoolMaterial.Iron, 500, 1600f);
    support.Launder!.PushMetalRaw(40, Iron, 300f, stood.World.World);
    support.Launder.UpdateThermal(stood.World.World);
    Assert.True(support.Launder.Solidified);
    tap.SetPlugged(false);
    var info = new System.Text.StringBuilder();

    support.GetBlockInfo(LadleSupportTests.Looker(stood.World), info);

    Assert.Contains(LaunderSet, FurnaceInfo.Read(stood.Furnace, tap));
    Assert.Contains(LaunderSet, info.ToString());
  }

  // Fails when the tap counts an unfinished support as a sink, or its line leaves the support out.
  [Fact]
  public void The_tap_over_an_unfinished_support_says_nothing_stands_under_it() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    (ShaftOutTests.Stood stood, FurnaceTapHole tap) = Furnace(false, false);
    (BlockEntityLadleSupport support, _) = Under(stood.World, tap);
    LadleBuild.To(support, support.Stage - 1);
    tap.SetPlugged(false);

    Assert.Contains(NoSink, FurnaceInfo.Read(stood.Furnace, tap));
  }

  #endregion
}
