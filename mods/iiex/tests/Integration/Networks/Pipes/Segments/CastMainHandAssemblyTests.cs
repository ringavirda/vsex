using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkPipe.BlockEntities;
using IronIndustryExpanded.BlockNetworkPipe.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The six forms of the cast main set are placed only by hand assembly: what each declares, the candidates each offers at a free spot, and the refusal of a survival placement outside the handler, on either network.</summary>
[Collection(IiexWorldCollection.Name)]
public class CastMainHandAssemblyTests(IiexWorld shared)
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

  private Block[] Variants(string form) {
    Block[] variants =
    [
      .. _world.World.Blocks.Where(b =>
        b.Code?.Domain == "iiex" && b.Code.Path.StartsWith($"pipe-cast-{form}-")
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

  // Fails when a joint spends other than two bundles of iiex:bolt (mutant: 1).
  [Theory]
  [MemberData(nameof(FormRows))]
  public void CastMain_JointSpendsTwoBundles(string form) {
    foreach (Block variant in Variants(form)) {
      HandAssemblySpec spec = SpecOf(variant);

      Assert.Equal(2, spec.PerJoint);
      Assert.Equal("iiex:bolt", spec.Fastener);
    }
  }

  // Fails when the tool is not a wrench: a hammer in the off hand fixes nothing, a wrench does (mutant: tool "game:hammer-*").
  [Theory]
  [MemberData(nameof(FormRows))]
  public void CastMain_NeedsWrenchInOffhand(string form) {
    foreach (Block variant in Variants(form)) {
      string tool = SpecOf(variant).Tool;

      Assert.True(WildcardUtil.Match(tool, "game:wrench-iron"));
      Assert.False(WildcardUtil.Match(tool, "game:hammer-iron"));
    }
  }

  // Fails when the opt-in follows the FlowPipes setting or the network the piece joins: a survival placement is refused either way (mutant: opt-in only on "pipeflow").
  [Theory]
  [InlineData(true, "pipeflow")]
  [InlineData(false, "pipe")]
  public void CastMain_FixedOnFlowAndLumped(bool flow, string network) {
    bool before = IiexValues.FlowPipes;
    IiexValues.Edit(c => c.FlowPipes = flow);
    try {
      foreach (string form in Forms) {
        Block variant = Variants(form)[0];
        Assert.Equal(network, ((BlockPipeSegment)variant).NetworkType);
        TestPlayer player = _world.Player();
        player.GameMode = EnumGameMode.Survival;
        string code = "";

        bool placed = variant.TryPlaceBlock(
          _world.World,
          player.Player,
          new ItemStack(variant),
          new BlockSelection {
            Position = new BlockPos(1, 0, 1, 0),
            Face = BlockFacing.UP,
            HitPosition = new Vec3d(0.5, 0.5, 0.5),
          },
          ref code
        );

        Assert.False(placed, form);
        Assert.Equal("__ignore__", code);
      }
    } finally {
      IiexValues.Edit(c => c.FlowPipes = before);
    }
  }

  // Fails when a member of the set is left out of the opt-in (mutant: the corner left out).
  [Theory]
  [MemberData(nameof(FormRows))]
  public void CastMain_EverySetMemberOptsIn(string form) {
    Block[] variants = Variants(form);

    Assert.NotEmpty(variants);
    Assert.All(variants, v => SpecOf(v));
  }

  public static IEnumerable<object[]> FormRows =>
    Forms.Select(f => new object[] { f });

  // Fails when a form offers other than its scheme's placements at a free spot (mutant: the corner given PipeTee).
  [Theory]
  [InlineData("straight", 3)]
  [InlineData("bend", 12)]
  [InlineData("tjunction", 12)]
  [InlineData("corner", 8)]
  [InlineData("xjunction", 3)]
  [InlineData("junction", 1)]
  public void CastMain_CandidatesPerForm(string form, int count) {
    BlockPos ground = shared.Cell(4);
    BlockPos cell = ground.UpCopy();
    _world.Place(
      ground,
      _world.World.GetBlock(new AssetLocation("game:rock-granite"))
    );
    TestPlayer player = _world.Player();
    player.Entity.Pos.SetPos(cell.X + 0.5, cell.Y + 0.5, cell.Z + 3.5);
    Block held = Variants(form)[0];

    IReadOnlyList<AssemblyCandidate> offered = HandAssemblyCandidates.Of(
      _world.World,
      player.Player,
      held,
      new BlockSelection {
        Position = ground.Copy(),
        Face = BlockFacing.UP,
        HitPosition = new Vec3d(0.5, 0.5, 0.5),
      }
    );

    Assert.Equal(count, offered.Count);
  }

  // Fails when a neighbour that passes nothing owes no bolts: a shut valve, and a pressure valve as an endpoint.
  [Theory]
  [InlineData("iiex:pipe-cast-valve-ns-u")]
  [InlineData("iiex:pipe-cast-pressurevalve-ns-e")]
  public void CastMain_JointsToAValve(string code) {
    BlockPos ground = shared.Cell(4).AddCopy(1, 0, 1);
    BlockPos cell = ground.UpCopy();
    BlockPos at = cell.AddCopy(BlockFacing.NORTH);
    Block valve = _world.World.GetBlock(new AssetLocation(code));
    ReflectionHelpers.SetField(valve, "api", _world.Api);
    valve.OnLoaded(_world.Api);
    _world.Place(
      ground,
      _world.World.GetBlock(new AssetLocation("game:rock-granite"))
    );
    _world.Place(
      at,
      valve,
      valve is BlockPressureValve
        ? new BlockEntityPressureValve()
        : new BlockEntityValve()
    );
    TestPlayer player = _world.Player();
    player.Entity.Pos.SetPos(cell.X + 0.5, cell.Y + 0.5, cell.Z + 3.5);
    Block held = Variants("straight")[0];

    AssemblyCandidate first = HandAssemblyCandidates.Of(
      _world.World,
      player.Player,
      held,
      new BlockSelection {
        Position = at.Copy(),
        Face = BlockFacing.SOUTH,
        HitPosition = new Vec3d(0.5, 0.5, 0.5),
      }
    )[0];

    Assert.Equal("ns", first.Token);
    Assert.Equal(2, first.Joints * SpecOf(held).PerJoint);
  }

  // Fails when the def's cap code names no item (mutant: "iiex:pipecap-cas").
  [Theory]
  [MemberData(nameof(FormRows))]
  public void Cap_CastSetAcceptsCastCap(string form) {
    foreach (Block variant in Variants(form)) {
      string? cap = SpecOf(variant).Cap;

      Assert.Equal("iiex:pipecap-cast", cap);
      Assert.NotNull(_world.World.GetItem(new AssetLocation(cap)));
    }
  }
}
