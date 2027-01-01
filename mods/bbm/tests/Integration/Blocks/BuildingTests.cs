using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Machines;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace BaggeBlower.Tests;

/// <summary>The placed blower built stage by stage, and what a break of it gives back.</summary>
public class BuildingTests : LoadedTest {
  private const string Blower = "bbm:blower-fire-n";

  // The cells of the layout file beside the placed one.
  private const int Fillers = 65;

  internal sealed record Stage(
    string Tool,
    string[] Shown,
    params (string Code, int Quantity)[] Bill
  );

  internal static readonly Stage[] Stages =
  [
    new(
      "iiex:trowel-iron",
      ["S2Walls"],
      ("game:burnedbrick-fire", 5),
      ("game:mortar", 1)
    ),
    new(
      "game:wrench-iron",
      ["S3Soles"],
      ("bbm:cast-blower-soleplate", 2),
      ("bbm:cast-blower-crosssole", 4),
      ("iiex:bolt", 7)
    ),
    new(
      "game:wrench-iron",
      ["S4Bearings"],
      ("iiex:bearing-plain", 6),
      ("iiex:bolt", 3)
    ),
    new(
      "game:wrench-iron",
      ["S5Caps", "S5Drive"],
      ("iiex:mpenergy-shaft-main-ns", 2),
      ("iiex:shaftkey", 2),
      ("iiex:bolt", 1)
    ),
    new(
      "game:hammer-iron",
      ["S6Caps", "S6Crank"],
      ("bbm:blower-throw", 3),
      ("iiex:mpenergy-shaft-main-ns", 1),
      ("iiex:shaftkey", 3),
      ("iiex:bolt", 2)
    ),
    new(
      "game:wrench-iron",
      ["S7Frames"],
      ("bbm:cast-blower-framehalf", 8),
      ("iiex:bolt", 8)
    ),
    new(
      "game:hammer-iron",
      ["S8Pinion", "S8Wheel"],
      ("iiex:pinion", 1),
      ("bbm:blower-crankwheel", 1),
      ("iiex:shaftkey", 2)
    ),
    new(
      "game:wrench-iron",
      ["S9Guides", "S9Rails"],
      ("bbm:blower-guide", 6),
      ("bbm:cast-blower-toprail", 6),
      ("iiex:bolt", 15)
    ),
    new(
      "game:wrench-iron",
      ["S10Rods", "S10Cross"],
      ("bbm:blower-rod", 3),
      ("bbm:blower-crosshead", 3),
      ("iiex:turnedrod-iron", 6),
      ("iiex:bush-brass", 12),
      ("iiex:bolt", 2)
    ),
    new(
      "game:wrench-iron",
      ["S11Deck"],
      ("bbm:cast-blower-deck", 3),
      ("iiex:bolt", 6)
    ),
    new(
      "game:hammer-iron",
      ["S12Pistons"],
      ("bbm:blower-piston", 3),
      ("game:leather-normal-plain", 6)
    ),
    new(
      "game:wrench-iron",
      ["S13Barrels"],
      ("bbm:blower-barrel", 3),
      ("iiex:bolt", 6)
    ),
    new(
      "game:wrench-iron",
      ["S14Covers"],
      ("bbm:cast-blower-cover", 3),
      ("game:leather-normal-plain", 3),
      ("game:metalplate-iron", 5),
      ("iiex:bolt", 6)
    ),
    new(
      "game:hammer-iron",
      ["S15Chest"],
      ("game:metalplate-iron", 20),
      ("iiex:bolt", 6)
    ),
  ];

  // The first stage of the build is the bench recipe that yields the placed block.
  [Fact]
  public void The_blower_is_made_only_from_its_diagram() {
    using var patches = new HarmonyFixture(
      "exlib",
      typeof(CraftSequenceGate).Assembly
    );
    TestWorld world = World;
    IPlayer player = world.Player().Player;
    GridRecipe recipe = Assert.Single(
      world.World.GridRecipes,
      r => r.Output.Code.ToString() == Blower
    );
    Assert.Equal("bbm:diagram-blower", RecipeDiagram.Of(recipe));
    Assert.False(RecipeDiagram.Consumes(recipe));
    ItemSlot[] grid =
    [
      new DummySlot(Stack(world, "game:burnedbrick-fire", 6)),
      new DummySlot(Stack(world, "game:mortar", 1)),
    ];
    using var bench = CraftSequenceGate.At(
      BlockEntityWorkbench.Machine,
      "bbm:diagram-blower"
    );
    Assert.False(recipe.Matches(player, world.World, grid, 2));

    grid[1].Itemstack.StackSize = 2;
    Assert.True(recipe.Matches(player, world.World, grid, 2));
    using (CraftSequenceGate.At(BlockEntityWorkbench.Machine))
      Assert.False(recipe.Matches(player, world.World, grid, 2));
    Assert.True(recipe.ConsumeInput(player, grid, 2));

    Assert.Null(grid[0].Itemstack);
    Assert.Null(grid[1].Itemstack);
  }

  [Fact]
  public void Every_bill_of_the_blower_with_brick_has_mortar() {
    TestWorld world = World;
    Block block = world.World.GetBlock(new AssetLocation(Blower));
    ExConstructionStage[] stages = block
      .BlockEntityBehaviors.Single(b => b.properties?["stages"].Exists == true)
      .properties["stages"]
      .AsObject<ExConstructionStage[]>();
    string[][] bills =
    [
      .. world
        .World.GridRecipes.Where(r => r.Output.Code.Domain == "bbm")
        .Where(r => r.Output.Code.Path.StartsWith("blower-"))
        .Select(r =>
          r.ResolvedIngredients!.OfType<CraftingRecipeIngredient>()
            .Select(i => i.Code.ToString())
            .ToArray()
        ),
      .. stages.Select(s =>
        (s.RequireStacks ?? []).Select(i => i.Code.ToString()).ToArray()
      ),
    ];

    string[][] masonry =
    [
      .. bills.Where(b => b.Any(code => code.Contains("brick"))),
    ];
    Assert.NotEmpty(masonry);
    Assert.All(masonry, bill => Assert.Contains("game:mortar", bill));
  }

  [Fact]
  public void Every_stage_is_paid_shows_its_parts_and_a_break_returns_it() {
    TestWorld world = World;
    var (player, pos) = Place(world);
    var shown = new List<string> { "S1Bed/*" };
    var paid = new Dictionary<string, int>();

    for (int i = 0; i < Stages.Length; i++) {
      Stage stage = Stages[i];
      foreach (var (code, quantity) in stage.Bill)
        paid[code] = paid.GetValueOrDefault(code) + quantity;
      Pay(world, player, pos, stage);

      var built = Constructable(world, pos);
      Assert.Equal(i + 1, built.CurrentCompletedStage);
      Assert.All(
        Enumerable.Range(1, stage.Bill.Length),
        slot => Assert.Null(player.Hotbar[slot].Itemstack)
      );
      shown.AddRange(stage.Shown.Select(e => e + "/*"));
      Assert.Equal(shown.Order(), built.shape.SelectiveElements!.Order());
    }
    Assert.True(Constructable(world, pos).IsComplete);

    world.Accessor.BreakBlock(pos, player.Player);

    paid[Blower] = 1;
    Assert.Equal(paid.OrderBy(p => p.Key), Dropped(world));
  }

  [Fact]
  public void A_blower_broken_as_placed_returns_only_itself() {
    TestWorld world = World;
    var (player, pos) = Place(world);

    world.Accessor.BreakBlock(pos, player.Player);

    Assert.Equal([KeyValuePair.Create(Blower, 1)], Dropped(world));
  }

  // Every burnedbrick variant of the game.
  [Theory]
  [InlineData("fire", "black")]
  [InlineData("black", "brown")]
  [InlineData("brown", "cream")]
  [InlineData("cream", "gray")]
  [InlineData("gray", "orange")]
  [InlineData("orange", "red")]
  [InlineData("red", "tan")]
  [InlineData("tan", "clinker")]
  [InlineData("clinker", "fire")]
  public void The_brick_laid_is_the_brick_drawn_walled_and_returned(
    string brick,
    string other
  ) {
    TestWorld world = World;
    string code = $"bbm:blower-{brick}-n";
    var (player, pos) = Place(world, code);

    ItemSlot[] grid =
    [
      new DummySlot(Stack(world, $"game:burnedbrick-{brick}", 6)),
      new DummySlot(Stack(world, "game:mortar", 2)),
    ];
    using var patches = new HarmonyFixture(
      "exlib",
      typeof(CraftSequenceGate).Assembly
    );
    using var bench = CraftSequenceGate.At(
      BlockEntityWorkbench.Machine,
      "bbm:diagram-blower"
    );
    GridRecipe recipe = Assert.Single(
      world.World.GridRecipes,
      r =>
        r.Output.Code.Domain == "bbm"
        && r.Output.Code.Path.StartsWith("blower-")
        && r.Matches(player.Player, world.World, grid, 2)
    );
    Assert.Equal(code, recipe.Output.Code.ToString());
    var drawn = world.GetBlock(pos).Textures["brick"];
    Assert.Equal("block/clay/brick/four/running/cream1", drawn.Base.Path);
    Assert.Equal(
      $"block/clay/brick/four/running/{brick}1",
      Assert.Single(drawn.BlendedOverlays).Base.Path
    );

    ItemStack trowel = Stack(world, "iiex:trowel-iron", 1);
    player.Hotbar[1].Itemstack = Stack(world, $"game:burnedbrick-{other}", 5);
    player.Hotbar[2].Itemstack = Stack(world, "game:mortar", 1);
    player.Interact(pos, trowel);
    Assert.Equal(0, Constructable(world, pos).CurrentCompletedStage);
    Assert.Equal(5, player.Hotbar[1].Itemstack!.StackSize);

    player.Hotbar[1].Itemstack = Stack(world, $"game:burnedbrick-{brick}", 5);
    player.Interact(pos, trowel);
    Assert.Equal(1, Constructable(world, pos).CurrentCompletedStage);

    world.Accessor.BreakBlock(pos, player.Player);
    Assert.Equal(
      [
        KeyValuePair.Create(code, 1),
        KeyValuePair.Create($"game:burnedbrick-{brick}", 5),
        KeyValuePair.Create("game:mortar", 1),
      ],
      Dropped(world)
    );
  }

  internal static void Pay(
    TestWorld world,
    TestPlayer player,
    BlockPos pos,
    Stage stage
  ) {
    ItemStack tool = Stack(world, stage.Tool, 1);
    for (int slot = 0; slot < stage.Bill.Length; slot++) {
      var (code, quantity) = stage.Bill[slot];
      player.Hotbar[slot + 1].Itemstack = Stack(world, code, quantity);
    }
    player.Interact(pos, tool);
  }

  internal static (TestPlayer Player, BlockPos Pos) Place(
    TestWorld world,
    string code = Blower
  ) {
    var pos = new BlockPos(100, 10, 100);
    TestPlayer player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    // Standing south, so the block placed is the `n` one.
    player.Entity.Pos.SetPos(pos.ToVec3d().Add(0.5, 0, 10.5));
    ItemStack placed = Stack(world, code, 1);
    string failure = "";
    Assert.True(
      placed.Block.TryPlaceBlock(
        world.World,
        player.Player,
        placed,
        new BlockSelection {
          Position = pos.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        },
        ref failure
      ),
      failure
    );
    Assert.Equal(Fillers, FillersAbout(world, pos));
    Assert.Equal(code, world.GetBlock(pos).Code.ToString());
    return (player, pos);
  }

  private static int FillersAbout(TestWorld world, BlockPos pos) {
    int found = 0;
    for (int x = -6; x <= 6; x++)
      for (int y = 0; y <= 6; y++)
        for (int z = -6; z <= 6; z++)
          if (world.GetBlock(pos.AddCopy(x, y, z)) is BlockStructureFiller)
            found++;
    return found;
  }

  internal static ItemStack Stack(TestWorld world, string code, int quantity) {
    var location = new AssetLocation(code);
    CollectibleObject? found =
      (CollectibleObject?)world.World.GetItem(location)
      ?? world.World.GetBlock(location);
    Assert.True(found != null, code);
    return new ItemStack(found, quantity);
  }

  private static ExRightClickConstructable Constructable(
    TestWorld world,
    BlockPos pos
  ) => world.GetBlockEntity(pos)!.GetBehavior<ExRightClickConstructable>()!;

  internal static IEnumerable<KeyValuePair<string, int>> Dropped(
    TestWorld world
  ) =>
    world
      .Drops.GroupBy(s => s.Collectible.Code.ToString())
      .Select(g => KeyValuePair.Create(g.Key, g.Sum(s => s.StackSize)))
      .OrderBy(p => p.Key);
}
