using System;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Vintagestory.GameContent.Mechanics;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The flywheels' block info: the speed in rpm and the energy the whole wheel holds.</summary>
public class FlywheelInfoTests {
  private static BlockEntityFlywheel Wheel(bool large, bool built = true) {
    TestLang.Init();
    BlockEntityFlywheel be = large
      ? new BlockEntityFlywheelLarge {
        Pos = new BlockPos(0, 0, 0),
        Block = TestBlocks.Configure(
          new BlockFlywheelLarge(),
          "iiex:mpenergy-flywheel-large-ns",
          2,
          ("type", "flywheel"),
          ("size", "large"),
          ("orientation", "ns")
        ),
      }
      : new BlockEntityFlywheel {
        Pos = new BlockPos(0, 0, 0),
        Block = TestBlocks.Configure(
          new BlockFlywheel(),
          "iiex:mpenergy-flywheel-normal-ns",
          1,
          ("type", "flywheel"),
          ("size", "normal"),
          ("orientation", "ns")
        ),
      };
    be.Block.BlockEntityBehaviors =
    [
      new BlockEntityBehaviorType { Name = "ExRightClickConstructable" },
    ];
    if (built)
      RccFake.Complete(be);
    return be;
  }

  private static string Info(BlockEntityFlywheel wheel) {
    TestLang.Service.ClearReceivedCalls();
    var text = new StringBuilder();
    wheel.GetBlockInfo(new TestWorld().Player().Player, text);
    return text.ToString();
  }

  private static void AssertStored(string expected) =>
    TestLang
      .Service.Received()
      .Get(
        "iiex:flywheel-stored",
        Arg.Is<object[]>(a => a.Length == 1 && (string)a[0] == expected)
      );

  private static void AssertFriction(bool large, float radS) {
    float whole = large
      ? IiexValues.FlywheelStandingLargeNm
      : IiexValues.FlywheelStandingNormalNm;
    TestLang
      .Service.Received()
      .Get(
        "iiex:flywheel-friction",
        Arg.Is<object[]>(a =>
          a.Length == 1 && (string)a[0] == ExMeasure.Power(whole * radS)
        )
      );
  }

  // Fails when the stored energy drops the square of the speed.
  [Fact]
  public void The_joules_are_half_the_inertia_times_the_speed_squared() {
    Assert.Equal(1_000f, BlockEntityFlywheel.StoredJoules(20f, 10f));
    Assert.Equal(0f, BlockEntityFlywheel.StoredJoules(20f, 0f));
  }

  // Fails when the stored energy drops the square, or the stored energy or the friction reads a hub node's half of the large wheel.
  [Theory]
  [InlineData(false, 2f)]
  [InlineData(false, 9f)]
  [InlineData(true, 2f)]
  [InlineData(true, 9f)]
  public void A_turning_wheel_says_its_speed_and_what_the_whole_wheel_holds(
    bool large,
    float radS
  ) {
    BlockEntityFlywheel wheel = Wheel(large);
    wheel.SpeedRadS = radS;
    float whole = large
      ? IiexValues.FlywheelInertiaLarge
      : IiexValues.FlywheelInertiaNormal;

    Info(wheel);

    TestLang
      .Service.Received()
      .Get(
        "iiex:flywheel-turning",
        Arg.Is<object[]>(a =>
          a.Length == 1 && (string)a[0] == ExMeasure.Speed(radS)
        )
      );
    AssertStored(ExMeasure.Energy(0.5f * whole * radS * radS));
    AssertFriction(large, radS);
  }

  // Fails when the stored line rounds to whole units ("1 MJ") or reads a hub node's half of the wheel.
  [Fact]
  public void A_large_wheel_at_36_rpm_reads_its_megajoules_to_one_decimal() {
    BlockEntityFlywheel wheel = Wheel(large: true);
    wheel.SpeedRadS = 36f * MathF.PI / 30f;

    Info(wheel);

    AssertStored("1.1 exlib:unit-megajoules");
  }

  // Fails when a wheel at rest does not say so, show 0 stored, or drops the friction torque.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_wheel_at_rest_says_so_and_holds_nothing(bool large) {
    BlockEntityFlywheel wheel = Wheel(large);

    string text = Info(wheel);

    Assert.Contains("iiex:flywheel-still", text);
    Assert.DoesNotContain("iiex:flywheel-turning", text);
    AssertStored(ExMeasure.Energy(0f));
    AssertFriction(large, 0f);
  }

  // Fails when a wheel short of its last stage reads out.
  [Fact]
  public void An_unbuilt_wheel_says_nothing() {
    BlockEntityFlywheel wheel = Wheel(false, built: false);
    wheel.SpeedRadS = 5f;

    Assert.Equal("", Info(wheel));
  }

  private static readonly BlockPos Origin = new(64, 64, 64);

  // A world with the filler and the wheel's blocktype, the wheel placed at Origin facing ns.
  private static (
    TestWorld World,
    BlockEntityFlywheel Wheel,
    ExBlockDef Def
  ) Placed(bool large) {
    TestLang.Init();
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(IndustryModule).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    world.RegisterClass("Animatable", typeof(BEBehaviorAnimatable));
    world.RegisterClass(
      "BlockEntityInteract",
      typeof(BlockBehaviorBlockEntityInteract)
    );
    var power = new MechanicalPowerMod();
    world.Mods.Register(power);
    power.Start(world.Api);
    IndustryModule.RegisterNetworkTypes(world.Networks);
    ExBlockDef def = (
      large
        ? BlockFlywheelLarge.Definitions("iiex")
        : BlockFlywheel.Definitions("iiex")
    ).Single();
    foreach (
      ExBlockDef d in new[]
      {
        ExDefinitions
          .DefinitionsOf(typeof(BlockStructureFiller), "exlib")
          .Single(),
        def,
      }
    )
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(d))
        world.DefineBlock(d, variant);

    Block held = world.World.GetBlock(
      new AssetLocation(
        $"iiex:mpenergy-flywheel-{(large ? "large" : "normal")}-ns"
      )
    );
    TestPlayer player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Pos.SetPos(Origin.X + 0.5, Origin.Y, Origin.Z + 8.5);
    string failure = "";
    Assert.True(
      held.TryPlaceBlock(
        world.World,
        player.Player,
        new ItemStack(held),
        new BlockSelection {
          Position = Origin.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        },
        ref failure
      ),
      failure
    );
    var wheel = (BlockEntityFlywheel)world.GetBlockEntity(Origin)!;
    RccFake.Complete(wheel);
    return (world, wheel, def);
  }

  // Fails when a footprint cell's filler does not read the turning wheel's speed (mutant: the key misspelt in
  // BlockEntityFlywheel.GetBlockInfo).
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Every_footprint_cell_reads_the_turning_wheel(bool large) {
    var (world, wheel, def) = Placed(large);
    using (world) {
      wheel.SpeedRadS = 4f;
      JToken[] cells =
      [
        .. DefinitionLayouts.Resolved(def)["attributes"]!["fillerOffsets"]!,
      ];
      Assert.NotEmpty(cells);

      foreach (JToken cell in cells) {
        BlockPos at = Origin.AddCopy(
          (int)cell["x"]!,
          (int)cell["y"]!,
          (int)cell["z"]!
        );
        Block filler = world.World.BlockAccessor.GetBlock(at);
        Assert.IsType<BlockStructureFiller>(filler);

        string text = filler.GetPlacedBlockInfo(
          world.World,
          at,
          world.Player().Player
        );

        Assert.Contains("iiex:flywheel-turning", text);
      }
    }
  }

  // Fails when the speed is not carried to the client in the tree.
  [Fact]
  public void The_speed_survives_a_tree_round_trip() {
    var world = new TestWorld();
    BlockEntityFlywheel src = Wheel(false);
    world.Attach(src);
    src.SpeedRadS = 7.5f;
    var tree = new TreeAttribute();
    src.ToTreeAttributes(tree);

    BlockEntityFlywheel restored = Wheel(false);
    world.Attach(restored);
    restored.FromTreeAttributes(tree, world.World);

    Assert.Equal(7.5f, restored.SpeedRadS);
  }
}
