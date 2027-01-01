using System;
using System.Collections.Generic;
using System.Text;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Creative;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy.Shafts;
using IronIndustryExpanded.Networks.Energy.Wheels.BreastWheel;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Vintagestory.GameContent.Mechanics;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Two breast wheels at the two ends of one line of main shafts with a constant load between them: what the
/// line gets, and what each wheel says of its own part and of the whole line.</summary>
public class BreastWheelSharedLineTests {
  private const int Cells = 5;
  private static readonly BlockPos First = new(64, 64, 64);

  private static readonly Block Spring = RapidSpring();

  private static Block RapidSpring() {
    Block block = TestBlocks.Configure(
      new BlockForFluidsLayer(),
      "game:rapidwater-still-7",
      9301
    );
    block.LiquidCode = "water";
    block.LiquidLevel = 7;
    block.MatterState = EnumMatterState.Liquid;
    return block;
  }

  private sealed class Load(float nm)
    : BlockEntityCastIronShaft,
      IMpEnergyConsumer {
    float IMpEnergyConsumer.StandingNm => 0f;

    public float LoadTorque(float speed) => nm;
  }

  // A locked pair of gears or a belt between the shafts north and south of it.
  private sealed class Pair(float ratio) : BlockEntity, IMpEnergyLink {
    public NodeKey From => NodeKey.Port(Pos, 0);

    public NodeKey To => NodeKey.Port(Pos, 1);

    public float Ratio => ratio;

    public int Sign => 1;

    public float CapNm => 100000f;

    public float Efficiency => 1f;

    public bool Engaged => true;
  }

  private sealed class PairMember : BEBehaviorNetworkMember, INetworkMember {
    public PairMember(BlockEntity be)
      : base(be) {
      NetworkType = "mpshaft";
      DeclareConnectors("ns");
    }

    IReadOnlyList<byte> INetworkMember.Slots(
      IBlockAccessor world,
      BlockPos pos
    ) => [NodeKey.PortBase, NodeKey.PortBase + 1];

    IEnumerable<NodeCrossing> INetworkMember.Crossings(
      IBlockAccessor world,
      NodeKey key
    ) {
      yield return new NodeCrossing(
        key.Slot == NodeKey.PortBase ? BlockFacing.NORTH : BlockFacing.SOUTH
      );
    }
  }

  private sealed class Line : IDisposable {
    public readonly TestWorld World = new();
    public readonly List<BlockEntityBreastWheel> Wheels = [];
    private readonly TestPlayer _player;
    private readonly bool _water;

    // The first wheel's port faces north into the line; the second, when it stands, faces it from the far end: of the
    // mirrored hand it turns the line with the first, of the drawn hand against it.
    public Line(
      float loadNm,
      int firstNotch,
      int? secondNotch,
      bool against = false,
      float ratio = 0f,
      float sourceNm = 0f,
      bool water = true
    ) {
      _water = water;
      World.RegisterClasses(
        typeof(BlockStructureFiller).Assembly,
        typeof(IndustryModule).Assembly,
        typeof(IronIndustryExpandedModSystem).Assembly
      );
      World.RegisterClass("Animatable", typeof(BEBehaviorAnimatable));
      World.RegisterClass(
        "BlockEntityInteract",
        typeof(BlockBehaviorBlockEntityInteract)
      );
      var power = new MechanicalPowerMod();
      World.Mods.Register(power);
      power.Start(World.Api);
      IndustryModule.RegisterNetworkTypes(World.Networks);
      foreach (
        ExBlockDef def in ExDefinitions.DefinitionsOf(
          typeof(BlockStructureFiller),
          "exlib"
        )
      )
        Define(def);
      foreach (ExBlockDef def in BlockBreastWheel.Definitions("iiex"))
        Define(def);
      foreach (ExBlockDef def in BlockCreativeMpEnergy.Definitions("exlib"))
        Define(def);
      World.Place(
        new BlockPos(0, 1, 0),
        TestBlocks.Configure(new Block(), "game:water-still-7", 9304)
      );
      _player = World.Player();
      _player.Entity.LocalEyePos.Returns(new Vec3d());

      BlockPos port = Stand("breastwheel", "normal", "n", First, firstNotch);
      var shaft = TestBlocks.Configure(
        new BlockCastIronShaft(),
        "iiex:mpenergy-shaft-main-ns",
        9703,
        ("type", "shaft"),
        ("size", "main"),
        ("orientation", "ns")
      );
      shaft.SetNetworkTypeForTest("shaft");
      shaft.ApplyOrientationForTest("ns");
      for (int i = 1; i <= Cells; i++) {
        BlockPos cell = port.AddCopy(0, 0, -i);
        if (i == 3 && ratio != 0f) {
          var pair = new Pair(ratio);
          pair.Behaviors.Add(new PairMember(pair));
          World.Place(
            cell,
            TestBlocks.Configure(new Block(), "iiex:testpair", 9704),
            pair
          );
        } else if (i == 4 && sourceNm > 0f)
          World.Place(
            cell,
            World.World.GetBlock(new AssetLocation(BlockCreativeMpEnergy.Code)),
            new BlockEntityCreativeMpEnergy { Torque = sourceNm, Speed = 5f }
          );
        else
          World.Place(
            cell,
            shaft,
            i == 2 ? new Load(loadNm) : new BlockEntityCastIronShaft()
          );
        World.AddNode(cell, "mpshaft");
      }
      if (secondNotch is { } notch) {
        string type = against ? "breastwheel" : "breastwheelmirror";
        string side = against ? "s" : "n";
        BlockPos at = port.AddCopy(0, 0, -Cells - 1);
        Stand(
          type,
          "normal",
          side,
          at.SubCopy(
            Wheel(type, "normal", side).PortCell(new BlockPos(0, 0, 0))
          ),
          notch
        );
      }
    }

    private void Define(ExBlockDef def) {
      foreach (
        DefinitionCodes.Registered variant in DefinitionCodes.Expand(def)
      )
        World.DefineBlock(def, variant);
    }

    private BlockBreastWheel Wheel(string type, string size, string side) =>
      (BlockBreastWheel)
        World.World.GetBlock(
          new AssetLocation($"iiex:mpenergy-{type}-{size}-cream-{side}")
        );

    private BlockPos Stand(
      string type,
      string size,
      string side,
      BlockPos pos,
      int notch
    ) {
      BlockBreastWheel block = Wheel(type, size, side);
      World.Accessor.SetBlock(block.Id, pos);
      block.OnBlockPlaced(World.World, pos, new ItemStack(block));
      var wheel = (BlockEntityBreastWheel)World.GetBlockEntity(pos)!;
      Vec3i intake = ExOrientation.RotateOffset(
        new Vec3i(4, 3, 0),
        ExOrientation.AngleFromSide(side)
      );
      if (_water)
        World.Place(pos.AddCopy(intake.X, intake.Y, intake.Z), Spring);
      RccFake.Complete(wheel);
      wheel.MarkDirty(true);
      wheel.TurnSluice(notch);
      wheel.CheckWater();
      Wheels.Add(wheel);
      BlockPos port = block.PortCell(pos);
      World.AddNode(port, "mpshaft");
      return port;
    }

    public void Run(int seconds = 900) {
      for (int i = 0; i < seconds; i++)
        World.Tick();
      foreach (BlockEntityBreastWheel wheel in Wheels)
        wheel.CheckWater();
    }

    public float Speed(int wheel) => Wheels[wheel].WheelRevs * MathF.Tau * 4f;

    public string Says(int wheel) {
      BlockEntityBreastWheel at = Wheels[wheel];
      Vec3i cell = ExOrientation.RotateOffset(
        new Vec3i(-2, 1, 0),
        ExOrientation.AngleFromSide(at.Block.Variant["side"])
      );
      _player.LookAt(
        at.Pos.AddCopy(cell.X, cell.Y, cell.Z),
        BlockBreastWheel.WheelControl
      );
      var text = new StringBuilder();
      at.GetBlockInfo(_player.Player, text);
      return text.ToString();
    }

    public void Dispose() => World.Dispose();
  }

  // Fails when a lone wheel reads less than the whole load, or a line of its own.
  [Fact]
  public void A_lone_wheel_bears_the_whole_load() {
    using IDisposable lang = RealLang.Use("en");
    using var line = new Line(3800f, 4, null);
    line.Run();

    Assert.Equal(line.Wheels[0].LineShare.LoadNm, line.Wheels[0].PortLoadNm);
    Assert.Contains("load 4395 of at most 4921 N*m", line.Says(0));
    Assert.DoesNotContain("Whole line", line.Says(0));
  }

  // Fails when a wheel reads the whole line's load as its own, so that two half-loaded wheels both look nearly full or
  // overloaded, or when the line loses the second wheel's work.
  [Theory]
  [InlineData(3800f, 0f)]
  [InlineData(3800f, 1.2f)]
  [InlineData(7000f, 0f)]
  public void Two_wheels_each_read_what_they_give(float loadNm, float ratio) {
    using IDisposable lang = RealLang.Use("en");
    using var line = new Line(loadNm, 4, 4, ratio: ratio);
    line.Run();

    for (int i = 0; i < 2; i++) {
      BlockEntityBreastWheel wheel = line.Wheels[i];
      Assert.True(line.Speed(i) > 2.24f, $"{line.Speed(i)} rad/s");
      Assert.Equal(wheel.DriveTorque(line.Speed(i)), wheel.PortLoadNm, 5f);
      Assert.True(wheel.PortLoadNm < wheel.LineShare.LoadNm);
      Assert.Contains(
        $"load {MathF.Round(wheel.PortLoadNm)} of at most 4921 N*m",
        line.Says(i)
      );
      Assert.Contains(
        $"Whole line: load {MathF.Round(wheel.LineShare.LoadNm)} of at most {MathF.Round(wheel.LineShare.MostNm)} N*m",
        line.Says(i)
      );
      Assert.DoesNotContain("verloaded", line.Says(i));
    }
  }

  // Fails when the load is split evenly and not by what each wheel gives, or a shut wheel counts as a drive.
  [Theory]
  [InlineData(1, 965f, 2461f)]
  [InlineData(0, 0f, 0f)]
  public void A_wheel_on_less_water_bears_less(
    int notch,
    float part,
    float most
  ) {
    using IDisposable lang = RealLang.Use("en");
    using var line = new Line(3800f, 4, notch);
    line.Run();

    Assert.Equal(part, line.Wheels[1].PortLoadNm, 2f);
    Assert.Equal(4827f - part, line.Wheels[0].PortLoadNm, 2f);
    Assert.Equal(4921f + most, line.Wheels[1].LineShare.MostNm, 3f);
    Assert.Equal(notch > 0 ? 1 : 0, line.Wheels[0].LineShare.Others);
    Assert.DoesNotContain("verloaded", line.Says(1));
  }

  // Fails when two wheels short of the load together do not read as overloaded.
  [Fact]
  public void Two_wheels_short_together_read_overloaded() {
    using IDisposable lang = RealLang.Use("en");
    using var line = new Line(11000f, 4, 4);
    line.Run();

    Assert.Equal(0f, line.Speed(0));
    for (int i = 0; i < 2; i++)
      Assert.Contains(
        "Overloaded: the whole line takes 12027 N*m, its drives give 9842",
        line.Says(i)
      );
  }

  // Fails when a wheel starting under a load it can carry reads as overloaded or as spilling for good, or still reads
  // as gathering once up to speed.
  [Fact]
  public void A_starting_wheel_says_it_is_gathering_speed() {
    using IDisposable lang = RealLang.Use("en");
    using var line = new Line(3800f, 4, null);
    line.Run(1);

    Assert.Contains("Gathering speed.", line.Says(0));
    Assert.DoesNotContain("the rest spills", line.Says(0));
    Assert.DoesNotContain("verloaded", line.Says(0));
    Assert.DoesNotContain("the sluice further", line.Says(0));

    line.Run();

    Assert.DoesNotContain("Gathering", line.Says(0));
    Assert.DoesNotContain("verloaded", line.Says(0));
    Assert.DoesNotContain("the sluice further", line.Says(0));
  }

  private const string Open = "Open the sluice further, or stop";
  private const string Full = "A wider sluice won't help.";

  // Fails when an overloaded wheel is told to open a sluice that cannot carry the load full open, or not told to open
  // one that can (mutant: any gain at the full sluice counts). At half open the one stream already gives the most.
  [Theory]
  [InlineData(1, 3800f, Open, Full)]
  [InlineData(1, 6000f, Full, Open)]
  [InlineData(2, 6000f, Full, Open)]
  [InlineData(4, 6000f, Full, Open)]
  public void An_overloaded_wheel_is_told_what_helps(
    int notch,
    float loadNm,
    string said,
    string unsaid
  ) {
    using IDisposable lang = RealLang.Use("en");
    using var line = new Line(loadNm, notch, null);
    line.Run();

    string text = line.Says(0);
    Assert.Contains("Overloaded: load ", text);
    Assert.Contains(said, text);
    Assert.DoesNotContain(unsaid, text);
    Assert.Contains("the rest spills", text);
    Assert.DoesNotContain("Gathering", text);
  }

  // Fails when the advice on a shared line follows the other wheel's sluice or forgets what that wheel gives (mutant: the
  // wheel's own most for a shared line), or a shut wheel with empty buckets gets any.
  [Theory]
  [InlineData(1, 8000f, Open)]
  [InlineData(1, 11000f, Full)]
  [InlineData(4, 11000f, Full)]
  [InlineData(0, 11000f, null)]
  public void Each_wheel_of_an_overloaded_line_is_told_of_its_own_sluice(
    int notch,
    float loadNm,
    string? said
  ) {
    using IDisposable lang = RealLang.Use("en");
    using var line = new Line(loadNm, 4, notch);
    line.Run();

    string first = line.Says(0);
    string second = line.Says(1);
    // A shut wheel is no drive of the first wheel's line.
    Assert.Contains(
      notch > 0 ? "Overloaded: the whole line" : "Overloaded: load ",
      first
    );
    Assert.Contains(Full, first);
    Assert.DoesNotContain(Open, first);
    Assert.Contains("Overloaded: the whole line", second);
    if (said == null)
      Assert.DoesNotContain("the sluice further", second);
    else
      Assert.Contains(said, second);
  }

  // Fails when a creative shaft source is left out of the line's drives, or helps the wheel it pushes against.
  [Fact]
  public void A_creative_source_is_one_of_the_line_s_drives() {
    using IDisposable lang = RealLang.Use("en");
    using var line = new Line(500f, 4, 4, against: true, sourceNm: 3000f);
    line.Run();

    Assert.Equal(2, line.Wheels[0].LineShare.Others);
    Assert.Equal(2, line.Wheels[0].LineShare.Against);
    Assert.Equal(1, line.Wheels[1].LineShare.Against);
    Assert.Equal(4921f, line.Wheels[0].LineShare.MostNm, 1f);
    Assert.Equal(7921f, line.Wheels[1].LineShare.MostNm, 1f);
    Assert.True(line.Speed(1) > 0f);
    Assert.Contains("Whole line: load ", line.Says(1));
  }

  // Fails when a wheel that gets no water reads as overloaded, or does not say what stops it.
  [Theory]
  [InlineData(0, true, "The sluice is shut", "No running water")]
  [InlineData(4, false, "No running water", "The sluice is shut")]
  public void A_lone_wheel_without_water_says_why(
    int notch,
    bool water,
    string said,
    string unsaid
  ) {
    using IDisposable lang = RealLang.Use("en");
    using var line = new Line(3800f, notch, null, water: water);
    line.Run(5);

    string text = line.Says(0);
    Assert.True(line.Wheels[0].LineShare.LoadNm > 0f);
    Assert.Contains(said, text);
    Assert.DoesNotContain(unsaid, text);
    Assert.DoesNotContain("verloaded", text);
    Assert.DoesNotContain("of at most", text);
  }

  // Fails when a shut wheel on a turning line reads its own empty drive line, or hides the line's.
  [Fact]
  public void A_shut_wheel_on_a_turning_line_reads_the_line() {
    using IDisposable lang = RealLang.Use("en");
    using var line = new Line(3800f, 4, 0);
    line.Run();

    Assert.Contains("The sluice is shut", line.Says(1));
    Assert.DoesNotContain("Power", line.Says(1));
    Assert.Contains("Whole line: load 4827 of at most 4921 N*m", line.Says(1));
  }

  // Fails when wheels that push against each other are added up as help, or neither says why the line stands.
  [Fact]
  public void Two_wheels_against_each_other_say_so() {
    using IDisposable lang = RealLang.Use("en");
    using var line = new Line(500f, 4, 4, against: true);
    line.Run();

    Assert.Equal(0f, line.Speed(0));
    for (int i = 0; i < 2; i++) {
      Assert.Equal(1, line.Wheels[i].LineShare.Against);
      Assert.Equal(4921f, line.Wheels[i].LineShare.MostNm, 1f);
      Assert.Contains(
        "Another drive turns the line the other way",
        line.Says(i)
      );
    }
  }
}
