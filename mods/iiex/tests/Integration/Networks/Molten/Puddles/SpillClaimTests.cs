using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Molten.Ladles;
using IronIndustryExpanded.Networks.Molten.Puddles;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A floor spill at the border of a land claim, and whose the fire it sets on a wooden floor is.</summary>
public class SpillClaimTests {
  private const string Iron = "game:ingot-iron";
  private static readonly BlockPos Spot = new(16, 16, 16, 0);

  // Two cells over planks, Spot and the one east of it.
  private static TestWorld NewWorld() {
    var world = new TestWorld();
    world.RegisterItem(Iron, 1500f);
    SpillRig.Register(world);
    SpillRig.KeepFireStarter(world);
    for (int x = 0; x < 2; x++)
      world.Place(East(x).DownCopy(), SpillRig.Planks(970));
    return world;
  }

  private static BlockPos East(int cells) => Spot.AddCopy(cells, 0, 0);

  private static string? FireOf(TestWorld world) =>
    SpillRig.FireStarter(world, Spot);

  // Red when Land asks no claim for the cells it spreads to (mutant: AnyForeign out of Land).
  [Fact]
  public void A_spill_from_outside_leaves_a_claim_dry() {
    TestWorld world = NewWorld();
    ClaimedLand.Take(world, [East(1)]);

    int landed = MoltenSpill.Land(
      world.World,
      Spot,
      Iron,
      1450f,
      230,
      "opener"
    );

    Assert.Equal(BlockMoltenPuddle.CellCapacity, landed);
    Assert.Equal(0, world.GetBlock(East(1)).Id);
  }

  // Red when Ignite asks no claim for the cell it lights (mutant: AnyForeign out of Ignite).
  [Fact]
  public void A_known_players_spill_sets_no_fire_over_the_border() {
    TestWorld world = NewWorld();
    ClaimedLand.Take(world, [East(1)]);

    Assert.Equal(
      60,
      MoltenSpill.Land(world.World, Spot, Iron, 1450f, 60, "opener")
    );

    Assert.Null(FireOf(world));
  }

  // Red when two claims of one owner are taken for a border.
  [Fact]
  public void Two_claims_of_one_owner_have_no_border_between_them() {
    TestWorld world = NewWorld();
    ClaimedLand.Take(world, [Spot]);
    ClaimedLand.Take(world, [East(1)]);

    Assert.Equal(
      2 * BlockMoltenPuddle.CellCapacity,
      MoltenSpill.Land(world.World, Spot, Iron, 1450f, 230, "opener")
    );
  }

  // Red when a fire nobody is known to have lit is set inside a claim (mutant: the empty uid not asked), when it is
  // refused on open land, or when the player's uid does not reach the fire (mutant: OnFirePlaced given "").
  [Theory]
  [InlineData(false, "", "")]
  [InlineData(false, "opener", "opener")]
  [InlineData(true, "", null)]
  [InlineData(true, "opener", "opener")]
  public void A_fire_is_the_players_and_nobodys_is_not_set_in_a_claim(
    bool claimed,
    string by,
    string? fire
  ) {
    TestWorld world = NewWorld();
    if (claimed)
      ClaimedLand.Take(world, [Spot, East(1)]);

    Assert.Equal(60, MoltenSpill.Land(world.World, Spot, Iron, 1450f, 60, by));

    Assert.Equal(fire, FireOf(world));
  }

  // Red when Pour asks the claims from the cell the stream falls to (mutant: Pour passes cell for source).
  [Theory]
  [InlineData(false, 0)]
  [InlineData(true, 60)]
  public void A_stream_is_asked_for_where_it_left_its_holder(
    bool sourceClaimed,
    int units
  ) {
    TestWorld world = NewWorld();
    BlockPos source = Spot.UpCopy(2);
    ClaimedLand.Take(world, sourceClaimed ? [source, Spot] : [Spot]);
    long lastSoundMs = 0;

    Assert.Equal(
      units,
      MoltenSpill.Pour(
        world.Api,
        source,
        Spot,
        Iron,
        1450f,
        60,
        ref lastSoundMs,
        "opener"
      )
    );
  }

  // Red when the ladle does not keep who lifted its stopper over a save, keeps him once it is seated, or does not give
  // him to its pour (mutants: openedBy not declared; SetStopper drops byUid; Drain passes "").
  [Fact]
  public void A_ladle_reloaded_with_its_stopper_up_pours_the_openers_fire() {
    TestWorld world = NewWorld();
    BlockEntityLadle ladle = Ladle(world);
    ladle.Receive(
      MoltenMetal.CreateStack(world.World, Iron, 1700f)!,
      1000,
      1700f
    );
    ladle.SetStopper(true, "first");
    ladle.SetStopper(false, "second");
    Assert.Equal("", ladle.OpenedByUid);
    ladle.SetStopper(true, "opener");
    var tree = new TreeAttribute();
    ladle.ToTreeAttributes(tree);

    BlockEntityLadle back = Ladle(world);
    back.FromTreeAttributes(tree, world.World);

    Assert.Equal(44, back.Pour(1f));
    Assert.Equal("opener", FireOf(world));
  }

  private static BlockEntityLadle Ladle(TestWorld world) {
    var be = new BlockEntityLadle {
      Pos = Spot.UpCopy(2),
      Block = TestBlocks.Configure(new Block(), "iiex:molten-ladle-n", 60),
    };
    world.Attach(be);
    RccFake.Complete(be);
    return be;
  }
}
