using System;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.BlockStructures.Furnaces.HollowFireLayout;

namespace IronIndustryExpanded.Tests;

/// <summary>The hollow fire on a blast main: the air it takes off a main that reaches the port on the back of the
/// principal, and the bellows that blow it where none does.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class HollowFireMainTests {
  private static readonly BlockPos Blower = new(0, -64, 0);
  private static readonly BlockPos Furnace = new(9, 1, 1);
  private const float FurnaceK = 26.9f;
  private const float WorkingKPa = 5.2f;

  // Game hours of one fire tick at the test calendar: 0.5 s at 30 game seconds a second.
  private const double TickHours = 0.5 * 30.0 / 3600.0;

  // A pipe passes this much in one call; the blowers call as often as a second needs.
  private const float BlowerCallLitres = 50f;

  internal sealed class Main(
    HollowFireBlockTests.Rig rig,
    PipeNetwork net,
    BlockEntityPipe pipe
  ) {
    public PipeNetwork Net => net;
    public BlockEntityPipe Pipe => pipe;
    public long Ms { get; private set; }

    // One second: the blowers offer lps at the gauge ceiling, the fire reads the main, a furnace on the run
    // (with furnace set) settles it as the offer allows. Returns that furnace's air in L/s.
    public float Second(
      float lps,
      float ceilingKPa,
      bool furnace = false,
      bool tick = false
    ) {
      Ms += 1000;
      rig.World.World.ElapsedMilliseconds.Returns(Ms);
      double before = net.OfferedTotalLitres;
      for (float left = lps; left > 0f; left -= BlowerCallLitres)
        net.TryProduceGas(
          Math.Min(left, BlowerCallLitres),
          20f,
          "Air",
          rig.World.Accessor,
          maxOutputPressure: 1f + ceilingKPa / BlastOperatingPoint.AtmosphereKPa
        );
      BlastMain.RecordOffer(
        net,
        Blower,
        pipe.Pos,
        (float)(net.OfferedTotalLitres - before),
        1f,
        Ms
      );
      net.BroadcastUpdate(rig.World.Accessor);
      if (tick) {
        rig.World.AdvanceDays(TickHours / 24.0);
        ReflectionHelpers.Invoke(rig.Fire, "OnServerTick", 1f);
      } else
        rig.Fire.DrawMain(1f);
      if (!furnace)
        return 0f;
      double reach = net.OfferedTotalLitres - BlastMain.UnblownLitres(net, Ms);
      double read = reach - _furnaceRead;
      _furnaceRead = reach;
      return BlastMainDraw
        .Settle(
          net,
          Furnace,
          FurnaceK,
          Ms,
          2f,
          (float)read,
          BlastOperatingPoint.GaugeKPa(net.OfferCeiling),
          BlastMainDraw.MainResistance(net, rig.World.Accessor, Ms)
        )
        .Lps;
    }

    private double _furnaceRead;
  }

  internal static Main Join(
    HollowFireBlockTests.Rig rig,
    string orientation = "ns",
    string material = "iron"
  ) {
    rig.World.RegisterNetwork("pipe", s => new PipeNetwork(s));
    BlockPos at = HollowFireBlockTests.Origin.NorthCopy();
    var block = PipeTestWorld.MakePipe(material, 140, orientation);
    var be = new BlockEntityPipe { Pos = at.Copy(), Block = block };
    rig.World.Place(at, block, be);
    rig.World.Attach(be);
    rig.World.AddNode(at, "pipe");
    ReflectionHelpers.SetProperty(
      be,
      nameof(be.NetworkSystem),
      rig.World.Networks
    );
    return new Main(rig, (PipeNetwork)rig.World.NetworkAt(at)!, be);
  }

  // The gauge at the blowers that passes the fire's need through the main's own loss.
  private static float NeedKPa(Main main, HollowFireBlockTests.Rig rig) =>
    BlastOperatingPoint.PressureKPa(
      BlockEntityHollowFire.MainK
        + BlastMainDraw.MainResistance(main.Net, rig.World.Accessor, main.Ms),
      BlockEntityHollowFire.MainNeedM3s
    );

  [Fact]
  // Fails with the fire's resistance anything but one tuyere's 107.6 or its need anything but 0.2198 m3/s.
  public void The_fire_is_one_cold_blast_tuyere_on_the_main() {
    Assert.Equal(107.6f, BlockEntityHollowFire.MainK, 0.05f);
    Assert.Equal(0.2198f, BlockEntityHollowFire.MainNeedM3s, 0.0005f);
  }

  [Theory]
  [InlineData(1f)]
  [InlineData(4f)]
  // Fails when the flow over the need is not capped at 1: a main of cast pipe at four times the working gauge blows 2.
  public void Main_at_working_gauge_is_full_blast(float overGauge) {
    var rig = HollowFireBlockTests.Stand();
    Main main = Join(rig, material: "steel");
    rig.Fire.ToggleCock();
    float gauge = overGauge * NeedKPa(main, rig);

    for (int i = 0; i < 3; i++)
      main.Second(1000f, gauge);

    Assert.Equal(MaxBlast, rig.Fire.MainBlast, 3);
    Assert.Equal(MaxBlast, rig.Fire.Blast, 3);
  }

  [Fact]
  // Fails when the blast is not in proportion to the flow: an offer of half the need blows full, or none.
  public void Main_short_of_the_need_blows_less() {
    var rig = HollowFireBlockTests.Stand();
    Main main = Join(rig);
    rig.Fire.ToggleCock();
    float half = BlockEntityHollowFire.MainNeedM3s * 500f;

    for (int i = 0; i < 4; i++)
      main.Second(half, WorkingKPa * 4f);

    Assert.Equal(MaxBlast / 2f, rig.Fire.MainBlast, 2);
  }

  [Fact]
  // Fails when the fire does not register its resistance on the main: the furnace keeps its whole 300 L/s.
  public void Fire_on_the_main_draws_air() {
    var rig = HollowFireBlockTests.Stand();
    Main main = Join(rig);
    float alone = 0f,
      shared = 0f;
    for (int i = 0; i < 4; i++)
      alone = main.Second(300f, 4f * WorkingKPa, furnace: true);
    Assert.Equal(0f, rig.Fire.MainBlast);

    rig.Fire.ToggleCock();
    for (int i = 0; i < 4; i++)
      shared = main.Second(300f, 4f * WorkingKPa, furnace: true);

    Assert.Equal(300f, alone, 3f);
    float share = 1f / MathF.Sqrt(FurnaceK);
    float fire = 1f / MathF.Sqrt(BlockEntityHollowFire.MainK);
    Assert.Equal(300f * share / (share + fire), shared, 3f);
    Assert.Equal(
      MaxBlast * (300f - shared) / (BlockEntityHollowFire.MainNeedM3s * 1000f),
      rig.Fire.MainBlast,
      2
    );
  }

  [Fact]
  // Fails when the blast holds its last value with no air on the main: it reads full blast, not 0.
  public void Main_off_gives_no_blast() {
    var rig = HollowFireBlockTests.Stand();
    Main main = Join(rig);
    rig.Fire.ToggleCock();
    rig.Fire.MainBlast = MaxBlast;

    main.Second(0f, WorkingKPa);
    Assert.Equal(0f, rig.Fire.MainBlast);

    for (int i = 0; i < 3; i++)
      main.Second(100f, WorkingKPa);
    Assert.True(rig.Fire.MainBlast > 0f);
    for (int i = 0; i < 30; i++)
      main.Second(0f, WorkingKPa);

    Assert.Equal(0f, rig.Fire.MainBlast);
    Assert.Equal(0f, rig.Fire.Blast);
  }

  [Fact]
  // Fails when the valve is ignored on the main: the shut fire blows and the furnace loses its share, or the fire's
  // entry stays on the main after the valve shuts.
  public void Cock_shut_draws_nothing_from_the_main() {
    var rig = HollowFireBlockTests.Stand();
    Main main = Join(rig);
    Assert.False(rig.Fire.CockOpen);
    float furnace = 0f;
    rig.Fire.ToggleCock();
    for (int i = 0; i < 4; i++)
      main.Second(300f, 4f * WorkingKPa, furnace: true);
    Assert.Equal(2, BlastMain.ConsumerCount(main.Net));
    rig.Fire.ToggleCock();
    main.Second(300f, 4f * WorkingKPa, furnace: true);
    Assert.Equal(1, BlastMain.ConsumerCount(main.Net));

    for (int i = 0; i < 4; i++)
      furnace = main.Second(300f, 4f * WorkingKPa, furnace: true);

    Assert.Equal(0f, rig.Fire.MainBlast);
    Assert.Equal(300f, furnace, 3f);
    Assert.Equal(1, BlastMain.ConsumerCount(main.Net));
  }

  [Fact]
  // Fails when the shut valve keeps what the fire had accounted of the main: reopened, it blows at once on the
  // strokes of the shut span.
  public void Cock_reopened_reads_the_main_anew() {
    var rig = HollowFireBlockTests.Stand();
    Main main = Join(rig);
    rig.Fire.ToggleCock();
    for (int i = 0; i < 3; i++)
      main.Second(100f, 4f * WorkingKPa);
    rig.Fire.ToggleCock();
    main.Second(100f, 4f * WorkingKPa);
    rig.Fire.ToggleCock();

    // The pool drained, only strokes read off the offer can blow the fire.
    main.Net.State!.Volume = 0f;
    main.Second(0f, 4f * WorkingKPa);
    Assert.Equal(0f, rig.Fire.MainBlast);
    main.Second(100f, 4f * WorkingKPa);
    Assert.True(rig.Fire.MainBlast > 0f);
  }

  [Fact]
  // Fails when a pipe that stops carrying air leaves the fire's entry on the main.
  public void Main_carrying_no_air_is_withdrawn_from() {
    var rig = HollowFireBlockTests.Stand();
    Main main = Join(rig);
    rig.Fire.ToggleCock();
    for (int i = 0; i < 3; i++)
      main.Second(1000f, 4f * WorkingKPa);
    Assert.Equal(1, BlastMain.ConsumerCount(main.Net));

    ReflectionHelpers.SetProperty(main.Pipe, nameof(main.Pipe.Medium), "Water");
    rig.Fire.DrawMain(1f);

    Assert.Equal(0, BlastMain.ConsumerCount(main.Net));
    Assert.Equal(0f, rig.Fire.MainBlast);
  }

  [Fact]
  // Fails when the fire withdraws from a main whose joint is gone, keeps what it had accounted of it, or, the
  // joint back and the valve shut, leaves its entry there.
  public void Pipe_gone_forgets_the_main_without_withdrawing() {
    var rig = HollowFireBlockTests.Stand();
    Main main = Join(rig);
    rig.Fire.ToggleCock();
    for (int i = 0; i < 3; i++)
      main.Second(100f, 4f * WorkingKPa);
    BlockPos at = HollowFireBlockTests.Origin.NorthCopy();
    Block joined = rig.World.Accessor.GetBlock(at);
    // Turned from the fire, the pipe stays on its main and the port has no joint.
    Block turned = PipeTestWorld.MakePipe("iron", 141, "ew");
    void Turn(Block to) => rig.World.Place(at, to, main.Pipe);

    Turn(turned);
    main.Second(100f, 4f * WorkingKPa);
    Assert.Equal(1, BlastMain.ConsumerCount(main.Net));
    Turn(joined);
    main.Net.State!.Volume = 0f;
    main.Second(0f, 4f * WorkingKPa);
    Assert.Equal(0f, rig.Fire.MainBlast);
    main.Second(100f, 4f * WorkingKPa);
    Assert.True(rig.Fire.MainBlast > 0f);

    Turn(turned);
    main.Second(100f, 4f * WorkingKPa);
    rig.Fire.ToggleCock();
    Turn(joined);
    main.Second(100f, 4f * WorkingKPa);
    Assert.Equal(0, BlastMain.ConsumerCount(main.Net));
  }

  [Fact]
  // Fails when a pipe with no joint toward the fire is read as the main: the bellows' 0.2 is lost to its blast.
  public void Bellows_used_when_no_main_reaches_the_port() {
    var rig = HollowFireBlockTests.Stand();
    Main main = Join(rig, orientation: "ew");
    rig.Fire.ToggleCock();
    ReflectionHelpers.SetProperty(rig.Fire, nameof(rig.Fire.Stroke), 0.2f);

    for (int i = 0; i < 4; i++)
      main.Second(1000f, 4f * WorkingKPa);

    Assert.Equal(0f, rig.Fire.MainBlast);
    Assert.Equal(0.2f, rig.Fire.Blast, 4);
    Assert.Equal(0, BlastMain.ConsumerCount(main.Net));
  }

  [Fact]
  // Fails when the pipe-removed reset leaves MainBlast: the fire keeps the blast of a main that is gone.
  public void Main_removed_resets_the_blast() {
    var rig = HollowFireBlockTests.Stand();
    Main main = Join(rig);
    rig.Fire.ToggleCock();
    for (int i = 0; i < 3; i++)
      main.Second(1000f, 4f * WorkingKPa);
    Assert.True(rig.Fire.MainBlast > 0f);

    BlockPos at = HollowFireBlockTests.Origin.NorthCopy();
    rig.World.Accessor.RemoveBlockEntity(at);
    rig.World.Accessor.SetBlock(0, at);
    rig.Fire.DrawMain(1f);

    Assert.Equal(0f, rig.Fire.MainBlast);
  }

  [Fact]
  // Fails when OnServerTick does not draw the main: the coke burns at no blast, not at the main's.
  public void The_tick_draws_the_main_and_burns_at_its_blast() {
    var rig = HollowFireBlockTests.Stand();
    Main main = Join(rig, material: "steel");
    rig.Fire.ToggleWest();
    rig.Fire.ToggleCock();
    ReflectionHelpers.Invoke(rig.Fire, "OnServerTick", 1f);
    var heap = new DummySlot(
      new ItemStack(
        rig.World.GetItem(new AssetLocation("game:coke"))
          ?? rig.World.RegisterItem("game:coke"),
        CokeCapacity
      )
    );
    for (int i = 0; i < CokeCapacity; i++)
      rig.Fire.TryAddFuel(heap);
    Assert.Equal(Refusal.None, rig.Fire.TryLight());
    float gauge = NeedKPa(main, rig);
    for (int i = 0; i < 3; i++)
      main.Second(1000f, gauge, tick: true);
    Assert.Equal(MaxBlast, rig.Fire.MainBlast, 3);

    float before = rig.Fire.Coke;
    for (int i = 0; i < 10; i++)
      main.Second(1000f, gauge, tick: true);

    Assert.Equal(
      CokeBurnPerHour(MaxBlast) * 10 * TickHours,
      before - rig.Fire.Coke,
      0.003f
    );
  }

  // Fails when the valve line shows with no main joined, shows with the valve open, or never shows with a main joined
  // and the valve shut.
  [Fact]
  public void The_info_says_so_when_a_main_waits_on_the_shut_cock() {
    var rig = HollowFireBlockTests.Stand();
    Assert.DoesNotContain("hollowfire-cock-main", Info(rig));

    Join(rig);
    Assert.Contains("hollowfire-cock-main", Info(rig));

    rig.Fire.ToggleCock();
    Assert.DoesNotContain("hollowfire-cock-main", Info(rig));
  }

  private static string Info(HollowFireBlockTests.Rig rig) {
    var info = new System.Text.StringBuilder();
    rig.Fire.GetBlockInfo(rig.Player.Player, info);
    return info.ToString();
  }
}
