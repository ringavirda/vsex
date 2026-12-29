using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.Recipes.Grid;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The puddling firebox's bill: a recipe for each kind of brick places it, its courses take that kind
/// and mortar, its grate stage is paid in castings, and it draws and gives back its kind.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class PuddlingFireboxBuildTests {
  private static JArray Stages() =>
    DefinitionStages.Of(BlockPuddlingFirebox.Definitions("iiex").Single());

  private static Dictionary<string, int> Paid(JToken stage) =>
    ((JArray?)stage["requireStacks"] ?? []).ToDictionary(
      t => (string)t["code"]!,
      t => (int)t["quantity"]!
    );

  // Fails when the grate goes back to rods, the bars are paid at another count, the plate count moves off the drawn volume, or the hammer drops.
  [Fact]
  public void Stage2_lays_four_grate_bars_and_the_dead_plate_with_the_hammer() {
    JToken stage = Stages()[2];

    Assert.Equal(
      new Dictionary<string, int> {
        ["iiex:castgratebar"] = 4,
        ["iiex:castplate-casing"] = 3,
      },
      Paid(stage)
    );
    Assert.Equal(StageTools.Hammer, (string)stage["tool"]!);
  }

  private const string Tier1 = "game:refractorybrick-fired-tier1";
  private const string Red = "game:burnedbrick-red";
  private const string Brown = "game:burnedbrick-brown";
  private const string Code = "iiex:furnace-puddlingfirebox-n";

  private static string AnyCommon =>
    ConstructionStage.AnyOfCode(PartBrick.Codes);

  // Fails when a course pays another count than its drawing, takes them in another order, asks lining brick, or keeps
  // its common brick under a key of its own.
  [Theory]
  [InlineData(1, 12, 2)]
  [InlineData(3, 15, 2)]
  [InlineData(4, 2, 1)]
  [InlineData(5, 13, 2)]
  public void A_course_pays_its_common_brick_and_mortar_with_the_trowel(
    int stage,
    int common,
    int mortar
  ) {
    JToken course = Stages()[stage];

    Assert.Equal(
      [(AnyCommon, common), ("game:mortar", mortar)],
      ((JArray)course["requireStacks"]!).Select(r =>
        ((string)r["code"]!, (int)r["quantity"]!)
      )
    );
    Assert.Equal(
      PartBrick.Key,
      (string)course["requireStacks"]![0]!["storeAs"]!
    );
    Assert.Equal(StageTools.Trowel, (string)course["tool"]!);
  }

  // Fails when a kind loses its recipe, a recipe takes another count, or its output names another kind.
  [Fact]
  public void A_recipe_for_each_kind_places_the_firebox_in_it() {
    List<JToken> recipes =
    [
      .. FurnaceRecipeDefinitions
        .Definitions("iiex")
        .SelectMany(d => d.ToJson() is JArray a ? a : [d.ToJson()])
        .Where(r => (string?)r["name"] == "Puddling Firebox"),
    ];

    Assert.Equal(
      PartBrick.Codes.Select(c => (c, 6, 1, c, Code)),
      recipes.Select(r =>
        (
          (string)r["ingredients"]!["B"]!["code"]!,
          (int)r["ingredients"]!["B"]!["quantity"]!,
          (int)r["ingredients"]!["M"]!["quantity"]!,
          (string)r["output"]!["attributes"]![PartBrick.Key]!,
          (string)r["output"]!["code"]!
        )
      )
    );
  }

  // Fails when a kind loses its stack in the creative tabs.
  [Fact]
  public void The_creative_tabs_hold_a_stack_of_each_kind() {
    JToken def = BlockPuddlingFirebox.Definitions("iiex").Single().ToJson();

    Assert.Equal(
      PartBrick.Codes,
      def["creativeinventoryStacksByType"]!["*-n"]![0]!["stacks"]!.Select(s =>
        (string)s["attributes"]![PartBrick.Key]!
      )
    );
  }

  private static (TestWorld World, TestPlayer Player, BlockPos Pos) Standing(
    int completed,
    string? kind = null
  ) =>
    BreakReturnsTests.StandBlock(
      BlockPuddlingFirebox.Definitions("iiex").Single(),
      Code,
      completed,
      carry: stack => {
        if (kind != null)
          stack.Attributes.SetString(PartBrick.Key, kind);
      },
      register: world => {
        world.RegisterItem("iiex:trowel-iron");
        world.RegisterItem(Tier1).VariantStrict["type"] = "tier1";
        world.RegisterItem(Red);
        world.RegisterItem(Brown);
      }
    );

  private static BlockEntityPuddlingFirebox Part(
    TestWorld world,
    BlockPos pos
  ) => (BlockEntityPuddlingFirebox)world.GetBlockEntity(pos)!;

  private static ExRightClickConstruction Rcc(BlockEntity be) =>
    (ExRightClickConstruction)
      ReflectionHelpers.GetField(
        be.GetBehavior<ExRightClickConstructable>()!,
        "rcc"
      )!;

  // Offers a course's whole bill in the hotbar, the trowel in hand, and returns the last stage built after it.
  private static int Lay(
    (TestWorld World, TestPlayer Player, BlockPos Pos) site,
    string common
  ) {
    string[] held = ["iiex:trowel-iron", common, "game:mortar"];
    for (int i = 0; i < held.Length; i++)
      site.Player.Hotbar[i].Itemstack = new ItemStack(
        site.World.World.GetItem(new AssetLocation(held[i])),
        i == 0 ? 1 : 64
      );
    site.Player.Select(0);
    BlockEntity be = site.World.GetBlockEntity(site.Pos)!;
    EnumHandling handling = EnumHandling.PassThrough;
    be.GetBehavior<ExRightClickConstructable>()!
      .OnBlockInteractStart(
        site.World.World,
        site.Player.Player,
        new BlockSelection { Position = site.Pos.Copy() },
        ref handling
      );
    return Rcc(be).CurrentCompletedStage;
  }

  // Fails when the placed part drops its stack's kind (mutant: OnBlockPlaced stores nothing), so the first course
  // takes another one.
  [Fact]
  public void The_first_course_refuses_a_kind_the_part_was_not_made_of() {
    var site = Standing(0, Red);

    Assert.Equal(0, Lay(site, Brown));
    Assert.Equal(1, Lay(site, Red));
  }

  // Fails when the picked or the dropped stack loses the kind the part was made of, or a stack naming none or an
  // unknown code places anything but tier 1.
  [Theory]
  [InlineData(Red, Red)]
  [InlineData(null, Tier1)]
  [InlineData("game:stone-granite", Tier1)]
  public void The_part_gives_back_its_kind_picked_and_broken(
    string? carried,
    string kept
  ) {
    var site = Standing(0, carried);
    Block block = site.World.Accessor.GetBlock(site.Pos);

    ItemStack picked = block.OnPickBlock(site.World.World, site.Pos);
    ItemStack dropped = Assert.Single(
      block.GetDrops(site.World.World, site.Pos, site.Player.Player)
    );

    Assert.Equal(kept, picked.Attributes.GetString(PartBrick.Key));
    Assert.Equal(kept, dropped.Attributes.GetString(PartBrick.Key));
  }

  // Fails when a part saved with no brick is not read as tier 1 (mutant: the fallback dropped from Initialize), or
  // the courses come to other totals: 42 brick and 7 mortar, with 6 and a mortar more in the part's own stack.
  [Theory]
  [InlineData(0, 0, 0)]
  [InlineData(6, 42, 7)]
  public void An_old_part_reads_as_tier_1_and_breaks_into_it(
    int completed,
    int bricks,
    int mortar
  ) {
    var site = Standing(completed);
    BlockEntityPuddlingFirebox be = Part(site.World, site.Pos);
    foreach (int stage in new[] { 1, 3, 4, 5 }.Where(n => n <= completed))
      Rcc(be).StoredWildCards[$"brick{stage}"] = "tier1";
    Rcc(be).StoredWildCards.Remove(PartBrick.Key);
    BreakReturnsTests.RegisterPaid(
      site.World,
      BlockPuddlingFirebox.Definitions("iiex").Single(),
      completed
    );
    Assert.Null(be.Brick);

    be.Initialize(site.World.Api);

    Assert.Equal(Tier1, be.Brick);
    ItemStack[] got = be.GetBehavior<ExRightClickConstructable>()!
      .GetConstructionDrops(1f, new Random(1));
    int Count(string code) =>
      got.Where(s => s.Collectible.Code.ToString() == code)
        .Sum(s => s.StackSize);
    Assert.Equal(bricks, Count(Tier1));
    Assert.Equal(mortar, Count("game:mortar"));
  }

  // Draws the part twice on a client, red then brown, and returns what its source gave for `code` each time.
  private static List<TextureAtlasPosition?> Drawn(
    string code,
    TextureAtlasPosition red,
    TextureAtlasPosition brown,
    string? fuel = null
  ) {
    var site = Standing(1, Red);
    BlockEntityPuddlingFirebox server = Part(site.World, site.Pos);
    server.Block.Textures = BlockPuddlingFirebox
      .Definitions("iiex")
      .Single()
      .ToJson()["textures"]!
      .Children<JProperty>()
      .ToDictionary(
        p => p.Name,
        p => new CompositeTexture(new AssetLocation("game:block/stone"))
      );

    var own = Substitute.For<ITexPositionSource>();
    own["common-burnedbrick-red"].Returns(red);
    own["common-burnedbrick-brown"].Returns(brown);
    var drawn = new List<TextureAtlasPosition?>();
    var tesselator = Substitute.For<ITesselatorAPI>();
    tesselator.GetTextureSource((Block)null!).ReturnsForAnyArgs(own);
    tesselator
      .When(x =>
        x.TesselateShape(
          "puddlingfirebox",
          Arg.Any<Shape>(),
          out Arg.Any<MeshData>(),
          Arg.Any<ITexPositionSource>()
        )
      )
      .Do(ci => {
        drawn.Add(ci.Arg<ITexPositionSource>()[code]);
        ci[2] = new MeshData(4, 6);
      });

    ClientTwin twin = ClientTwin.Stand(site.World, server)[0];
    var client = (BlockEntityPuddlingFirebox)twin.Twin;
    if (fuel != null)
      ReflectionHelpers.SetField(client, "_renderTexture", fuel);
    client.OnTesselation(Substitute.For<ITerrainMeshPool>(), tesselator);
    Rcc(server).StoredWildCards[PartBrick.Key] = Brown;
    server.MarkDirty(true);
    Assert.True(twin.Sync());
    if (fuel != null)
      ReflectionHelpers.SetField(client, "_renderTexture", fuel);
    client.OnTesselation(Substitute.For<ITerrainMeshPool>(), tesselator);
    return drawn;
  }

  // Fails when the placed part is drawn from the block's own textures, or its mesh is cached under a key without the
  // kind, with a fuel of the block's own textures and with one named by a full path.
  [Theory]
  [InlineData(null)]
  [InlineData("game:block/coal/lignite")]
  public void The_part_is_drawn_in_its_kind(string? fuel) {
    var red = new TextureAtlasPosition();
    var brown = new TextureAtlasPosition();

    Assert.Equal([red, brown], Drawn("common", red, brown, fuel));
  }

  private static void Built(BlockEntity be, string brick) {
    var construction = new ExRightClickConstruction {
      Stages = [new ExConstructionStage(), new ExConstructionStage()],
      CurrentCompletedStage = 1,
    };
    construction.StoredWildCards[PartBrick.Key] = brick;
    var rcc = new ExRightClickConstructable(be) { Api = be.Api };
    ReflectionHelpers.SetField(rcc, "rcc", construction);
    be.Behaviors.Add(rcc);
  }

  // The chamber of a lit furnace half an hour on, its hearth and fire end built with these behind the lining.
  private static float Chamber(string hearth, string firebox) {
    var (furnace, _) = FireboxTickTests.LoadedPuddler();
    BlockEntityPuddlingFirebox part = furnace
      .FireboxCells.Select(c =>
        BlockEntityStructureFiller.PrincipalEntityAt<BlockEntityPuddlingFirebox>(
          furnace.Api.World,
          c
        )
      )
      .First()!;
    Built(furnace, hearth);
    Built(part, firebox);

    FurnaceClock.RunHours(furnace, 0.5);

    Assert.True(furnace.StructureComplete);
    Assert.True(furnace.IsConstructed && part.IsConstructed);
    Assert.Equal(
      hearth,
      furnace
        .GetBehavior<ExRightClickConstructable>()!
        .StoredVariant(PartBrick.Key)
    );
    Assert.Equal(firebox, part.Brick);
    Assert.True(furnace.Lit);
    return furnace.InternalTemperature;
  }

  // Fails when the common brick behind either lining changes the chamber's heat.
  [Fact]
  public void A_red_hearth_and_a_brown_firebox_heat_as_tier_1_ones_do() {
    float tier1 = Chamber(Tier1, Tier1);

    Assert.True(tier1 > 500f, $"the chamber stood at {tier1}");
    Assert.Equal(tier1, Chamber(Red, Brown));
  }
}
