using System.Linq;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.Items;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What breaking the puddling hearth part does to the bed it holds: every cell breaks at one
/// resistance, a break is never refused, solid charge, balls, fettling, cinder and set iron drop as items, and a live
/// bath's iron is lost.</summary>
[Collection("RccSettings")]
public class PuddlingHearthBreakTests {
  private const string Kit = "iiex:furnace-puddlinghearth-n";
  private static readonly int Stage = DefinitionStages.Index(
    BlockPuddlingHearth.Definitions,
    PuddlinghearthLayout.Stages.HeatBoard
  );

  private static readonly string[] Contents =
  [
    "iiex:pig",
    "iiex:metalchunk-pigiron",
    "iiex:puddled-ironball",
    "iiex:puddlingfettle",
    "iiex:tapcinder",
    "iiex:metallump-pigiron",
    "iiex:metalbit-pigiron",
    "iiex:metallump-decarburizediron",
    "iiex:metalchunk-decarburizediron",
    "iiex:metalbit-decarburizediron",
  ];

  private static (
    TestWorld World,
    TestPlayer Player,
    BlockPos Pos,
    PuddlingHearth Bed
  ) Stand() {
    BreakReturnsTests.Register();
    var (world, player, pos) = BreakReturnsTests.StandHearth(Stage);
    BreakReturnsTests.RegisterPaid(
      world,
      BlockPuddlingHearth.Definitions("iiex").Single(),
      Stage
    );
    BreakReturnsTests.StoreBrickTiers(
      world,
      pos,
      BlockPuddlingHearth.Definitions("iiex").Single()
    );
    foreach (string code in Contents)
      world.RegisterItem(code);
    var furnace = (BlockEntityPuddlingFurnace)world.GetBlockEntity(pos)!;
    return (world, player, pos, furnace.Hearth);
  }

  private static void ChargeAndMelt(PuddlingHearth bed) {
    Assert.True(bed.TryFettle());
    for (int i = 0; i < 4; i++)
      Assert.True(bed.TryChargePig(i / 2));
    Assert.True(bed.MeltDown(1f));
  }

  private static int Count(TestWorld world, string code) =>
    world
      .Drops.Where(s => s.Collectible.Code.ToString() == code)
      .Sum(s => s.StackSize);

  private static void AssertBillOnly(TestWorld world, params string[] contents) {
    world.Drops.RemoveAll(s =>
      contents.Contains(s.Collectible.Code.ToString())
    );
    BreakReturnsTests.AssertBroken(
      world,
      BlockPuddlingHearth.Definitions("iiex").Single(),
      Kit,
      Stage
    );
  }

  // Fails when the hearth's definition or the filler's own resistance gives a filler a value other than the principal's 20.
  [Fact]
  public void A_filler_cell_of_the_placed_hearth_breaks_at_twenty() {
    var (world, _, pos, _) = Stand();

    var fillers = Enumerable
      .Range(-8, 17)
      .SelectMany(x =>
        Enumerable
          .Range(-2, 11)
          .SelectMany(y =>
            Enumerable.Range(-8, 17).Select(z => pos.AddCopy(x, y, z))
          )
      )
      .Where(p => world.Accessor.GetBlock(p) is BlockStructureFiller)
      .ToList();

    Assert.NotEmpty(fillers);
    Assert.All(
      fillers,
      p =>
        Assert.Equal(
          20f,
          world.Accessor.GetBlock(p).GetResistance(world.Accessor, p)
        )
    );
  }

  // Fails when a break drops the pigs and chunks no longer: the bed's solid charge is then lost with the bill kept.
  [Fact]
  public void A_hearth_holding_pigs_drops_its_bill_and_the_pigs() {
    var (world, player, pos, bed) = Stand();
    Assert.True(bed.TryFettle());
    Assert.True(bed.TryChargePig(0));
    Assert.True(bed.TryChargePig(0));
    Assert.True(bed.TryChargeChunk(1));

    world.Accessor.BreakBlock(pos, player.Player);

    Assert.Equal(2, Count(world, "iiex:pig"));
    Assert.Equal(1, Count(world, "iiex:metalchunk-pigiron"));
    Assert.Equal(4, Count(world, "iiex:puddlingfettle"));
    Assert.Equal(0, Count(world, "iiex:tapcinder"));
    AssertBillOnly(
      world,
      "iiex:pig",
      "iiex:metalchunk-pigiron",
      "iiex:puddlingfettle"
    );
  }

  // Fails when a ball standing on the bed is lost with the break.
  [Fact]
  public void A_hearth_holding_a_ball_drops_the_ball() {
    var (world, player, pos, bed) = Stand();
    ChargeAndMelt(bed);
    ReflectionHelpers.SetField(bed, "_carbon", 0f);
    Assert.True(bed.TryRabble());
    Assert.Equal(1, bed.BallsOnBed);

    world.Accessor.BreakBlock(pos, player.Player);

    Assert.Equal(1, Count(world, "iiex:puddled-ironball"));
    Assert.Equal(0, Count(world, "iiex:pig"));
    AssertBillOnly(world, "iiex:puddled-ironball", "iiex:tapcinder");
  }

  // Fails when a live bath drops its iron (mutant: the frozen check gone), or its fettling with the cinder.
  [Fact]
  public void A_hearth_with_a_live_bath_drops_its_bill_and_one_tap_cinder() {
    var (world, player, pos, bed) = Stand();
    ChargeAndMelt(bed);
    Assert.False(bed.IsFrozen);

    world.Accessor.BreakBlock(pos, player.Player);

    Assert.Equal(1, Count(world, "iiex:tapcinder"));
    AssertBillOnly(world, "iiex:tapcinder");
  }

  // Fails when the set iron is not dropped, or not largest first (mutant: all of it in bits).
  [Fact]
  public void A_hearth_with_a_set_bath_drops_its_iron_largest_first() {
    var (world, player, pos, bed) = Stand();
    ChargeAndMelt(bed);
    ReflectionHelpers.SetField(bed, "_carbon", 0f);
    ReflectionHelpers.SetField(bed, "_lostUnits", 165f);
    bed.FreezeBath();
    Assert.Equal(135, bed.IronUnits);

    world.Accessor.BreakBlock(pos, player.Player);

    Assert.Equal(1, Count(world, "iiex:metallump-decarburizediron"));
    Assert.Equal(2, Count(world, "iiex:metalchunk-decarburizediron"));
    Assert.Equal(2, Count(world, "iiex:metalbit-decarburizediron"));
    Assert.Equal(1, Count(world, "iiex:tapcinder"));
    Assert.Equal(0, Count(world, "iiex:puddlingfettle"));
    AssertBillOnly(world, Contents);
  }

  // Fails when a lit, hot, loaded hearth is refused: the break leaves the block standing or the player an error.
  [Fact]
  public void A_lit_hot_loaded_hearth_breaks_with_no_error() {
    var (world, player, pos, bed) = Stand();
    ChargeAndMelt(bed);
    var furnace = bed.Furnace;
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1450f);
    FireboxTickTests.PutFlag(furnace, true);
    Assert.True(furnace.Lit);

    world.Accessor.BreakBlock(pos, player.Player);

    Assert.Equal(0, world.Accessor.GetBlock(pos).Id);
    player
      .ServerPlayer!.DidNotReceiveWithAnyArgs()
      .SendIngameError(default!, default, default!);
    AssertBillOnly(world, "iiex:tapcinder");
  }
}
