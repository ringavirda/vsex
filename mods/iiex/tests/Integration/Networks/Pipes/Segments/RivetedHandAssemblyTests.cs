using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The six forms of the riveted set and the fluid intake are placed only by hand assembly: what each declares and, for the intake, where the handler lets it stand.</summary>
[Collection(IiexWorldCollection.Name)]
public class RivetedHandAssemblyTests(IiexWorld shared)
  : IClassFixture<IiexWorld> {
  private static readonly string[] Forms =
  [
    "straight",
    "bend",
    "tjunction",
    "corner",
    "xjunction",
    "junction",
  ];

  private readonly TestWorld _world = shared.World;

  private Block[] Variants(string prefix) {
    Block[] variants =
    [
      .. _world.World.Blocks.Where(b =>
        b.Code?.Domain == "iiex" && b.Code.Path.StartsWith(prefix)
      ),
    ];
    foreach (Block variant in variants) {
      ReflectionHelpers.SetField(variant, "api", _world.Api);
      variant.OnLoaded(_world.Api);
    }
    return variants;
  }

  private static HandAssemblySpec SpecOf(Block block) =>
    HandAssemblySpec.Of(block)
    ?? throw new Xunit.Sdk.XunitException(
      $"{block.Code} opts out of hand assembly"
    );

  public static IEnumerable<object[]> FormRows =>
    Forms.Select(f => new object[] { f });

  // Fails when a riveted joint spends other than one bundle of iiex:bolt, or a wrench is not the tool (mutant: 2 bundles).
  [Theory]
  [MemberData(nameof(FormRows))]
  public void RivetedJoint_SpendsOneBoltBundle(string form) {
    foreach (Block variant in Variants($"pipe-riveted-{form}-")) {
      HandAssemblySpec spec = SpecOf(variant);

      Assert.Equal(1, spec.PerJoint);
      Assert.Equal("iiex:bolt", spec.Fastener);
      Assert.True(WildcardUtil.Match(spec.Tool, "game:wrench-iron"));
    }
  }

  // Fails when a member of the riveted set is left out of the opt-in (mutant: the riveted corner left out).
  [Theory]
  [MemberData(nameof(FormRows))]
  public void RivetedSet_EveryMemberOptsIn(string form) {
    Block[] variants = Variants($"pipe-riveted-{form}-");

    Assert.NotEmpty(variants);
    Assert.All(variants, v => SpecOf(v));
  }

  // Fails when the def's cap code names no item (mutant: "iiex:pipecap-plate").
  [Theory]
  [MemberData(nameof(FormRows))]
  public void Cap_RivetedSetAcceptsRivetedCap(string form) {
    foreach (Block variant in Variants($"pipe-riveted-{form}-")) {
      string? cap = SpecOf(variant).Cap;

      Assert.Equal("iiex:pipecap-riveted", cap);
      Assert.NotNull(_world.World.GetItem(new AssetLocation(cap)));
    }
  }

  private Block Water() {
    var water = TestBlocks.Configure(
      new Vintagestory.GameContent.BlockForFluidsLayer(),
      "game:water-still-7",
      200
    );
    water.LiquidCode = "water";
    _world.Register(water);
    return water;
  }

  private int IntakeOffers(bool water) {
    BlockPos ground = shared.Cell(4);
    BlockPos cell = ground.UpCopy();
    _world.Place(
      ground,
      water
        ? Water()
        : _world.World.GetBlock(new AssetLocation("game:rock-granite"))
    );
    TestPlayer player = _world.Player();
    player.Entity.Pos.SetPos(cell.X + 0.5, cell.Y + 0.5, cell.Z + 3.5);
    Block held = Variants("pipe-fluidintake-")[0];

    return HandAssemblyCandidates
      .Of(
        _world.World,
        player.Player,
        held,
        new BlockSelection {
          Position = ground.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 0.5, 0.5),
        }
      )
      .Count;
  }

  // Fails when the intake's off-water refusal is dropped from its Allows, so the handler offers it on rock (mutant: Allows answers true).
  [Fact]
  public void Intake_OffWaterRefusedThroughTheHandler() {
    Assert.Equal(0, IntakeOffers(water: false));
    Assert.NotEqual(0, IntakeOffers(water: true));
  }
}
