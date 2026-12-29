using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures;
using IronIndustryExpanded.BlockStructures.Construction;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Recipes.Grid;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>The puddling hearth's bill and the drawing it is built from: the cast kit and the hammer place it, eleven
/// stages are paid in plates, bricks, irons, chain and the heat board's planks, each drawn by its own stage group,
/// the bed's surface 16.75 voxels over the floor.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class PuddlingHearthBuildTests {
  private const float BedSurfaceVoxels = 16.75f;

  private static Shape Hearth() =>
    JsonConvert.DeserializeObject<Shape>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "furnace",
          "puddlinghearth.json"
        )
      )
    )!;

  // A child element is placed relative to its parent's From.
  private static IEnumerable<(string Path, double Bottom, double Top)> Spans(
    ShapeElement[] elements,
    string prefix,
    double originY
  ) {
    foreach (ShapeElement el in elements) {
      double bottom = originY + el.From[1];
      string path = prefix + el.Name;
      yield return (path, bottom, bottom + (el.To[1] - el.From[1]));
      if (el.Children is { } kids)
        foreach (var span in Spans(kids, path + "/", bottom))
          yield return span;
    }
  }

  // Fails when heavy plates return to the grid bill in place of the one kit, or the kit or the hammer drops from it.
  [Fact]
  public void Hearth_bill_takes_one_sides_kit() {
    JToken recipe = FurnaceRecipeDefinitions
      .Definitions("iiex")
      .SelectMany(d => d.ToJson() is JArray a ? a : [d.ToJson()])
      .Single(r => (string?)r["name"] == "Puddling Hearth");
    var ingredients = (JObject)recipe["ingredients"]!;
    var bill = new SortedDictionary<string, int>();
    foreach (
      char key in ((string)recipe["ingredientPattern"]!).Where(char.IsLetter)
    ) {
      JToken ingredient = ingredients[key.ToString()]!;
      if ((bool?)ingredient["isTool"] == true)
        continue;
      string code = (string)ingredient["code"]!;
      bill[code] =
        bill.GetValueOrDefault(code) + ((int?)ingredient["quantity"] ?? 1);
    }

    Assert.Equal(
      new SortedDictionary<string, int> {
        ["iiex:cast-puddlinghearth-sides"] = 1,
      },
      bill
    );
  }

  private static JArray Stages() =>
    DefinitionStages.Of(BlockPuddlingHearth.Definitions("iiex").Single());

  private static Dictionary<string, int> Paid(JToken stage) =>
    ((JArray?)stage["requireStacks"] ?? []).ToDictionary(
      t => (string)t["code"]!,
      t => (int)t["quantity"]!
    );

  private static int Bricks(JToken stage) =>
    Paid(stage)
      .Where(p =>
        p.Key.StartsWith("game:refractorybrick")
        || p.Key == "game:burnedbrick-fire"
      )
      .Sum(p => p.Value);

  private static string ToolOf(JToken stage) => (string)stage["tool"]!;

  // Fails when the second stage drops a sole plate or the stop plate, or lays them without the hammer.
  [Fact]
  public void Stage1_lays_two_sole_plates_and_the_stop_plate_with_the_hammer() {
    JToken stage = Stages()[1];

    Assert.Equal(
      new Dictionary<string, int> {
        ["iiex:castsoleplate-full"] = 2,
        ["iiex:castplate-casing"] = 1,
      },
      Paid(stage)
    );
    Assert.Equal(StageTools.Hammer, ToolOf(stage));
  }

  // Fails when a trowel stage pays another count than its course draws, takes them in another order, or asks lining brick.
  [Theory]
  [InlineData(2, 3, 1)]
  [InlineData(3, 4, 1)]
  [InlineData(4, 4, 1)]
  [InlineData(5, 6, 1)]
  [InlineData(7, 5, 1)]
  public void A_course_pays_its_bricks_and_mortar_with_the_trowel(
    int stage,
    int common,
    int mortar
  ) {
    JToken course = Stages()[stage];

    Assert.Equal(
      [
        (
          ExpandedLib.Definitions.ConstructionStage.AnyOfCode(PartBrick.Codes),
          common
        ),
        ("game:mortar", mortar),
      ],
      ((JArray)course["requireStacks"]!).Select(r =>
        ((string)r["code"]!, (int)r["quantity"]!)
      )
    );
    Assert.Equal(
      PartBrick.Key,
      (string)course["requireStacks"]![0]!["storeAs"]!
    );
    Assert.Equal(StageTools.Trowel, ToolOf(course));
  }

  // Fails when the courses' totals leave 22 common bricks and 5 mortar.
  [Fact]
  public void The_courses_total_twenty_two_bricks_and_five_mortar() {
    var total = Stages()
      .SelectMany(Paid)
      .GroupBy(p => p.Key, p => p.Value)
      .ToDictionary(g => g.Key, g => g.Sum());

    Assert.DoesNotContain("game:refractorybrick-fired-*", total.Keys);
    Assert.Equal(
      22,
      total[
        ExpandedLib.Definitions.ConstructionStage.AnyOfCode(PartBrick.Codes)
      ]
    );
    Assert.Equal(5, total["game:mortar"]);
  }

  private const string Tier1 = "game:refractorybrick-fired-tier1";
  private const string Red = "game:burnedbrick-red";
  private const string Brown = "game:burnedbrick-brown";

  private static (TestWorld World, TestPlayer Player, BlockPos Pos) Standing(
    int completed
  ) =>
    BreakReturnsTests.StandBlock(
      BlockPuddlingHearth.Definitions("iiex").Single(),
      "iiex:furnace-puddlinghearth-n",
      completed,
      register: world => {
        world.RegisterItem("iiex:trowel-iron");
        world.RegisterItem(Tier1).VariantStrict["type"] = "tier1";
        world.RegisterItem(Red);
        world.RegisterItem(Brown);
      }
    );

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
        i == 0 ? 1 : 8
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

  // Fails when a later course takes another kind than the first one paid (mutant: the course's RequireCommon stored
  // under a key of its own stage).
  [Fact]
  public void The_next_course_refuses_a_second_kind_of_common_brick() {
    var site = Standing(1);
    Assert.Equal(2, Lay(site, Red));

    Assert.Equal(2, Lay(site, Brown));
    Assert.Equal(3, Lay(site, Red));
  }

  // Fails when the hearth's load stops reading an old hearth's courses as tier 1.
  [Fact]
  public void An_old_finished_hearth_breaks_into_twenty_two_tier_1_bricks() {
    var site = Standing(11);
    BlockEntity be = site.World.GetBlockEntity(site.Pos)!;
    foreach (int stage in PuddlingHearthLayout.Courses.Keys)
      Rcc(be).StoredWildCards[$"brick{stage}"] = "tier1";
    Rcc(be).StoredWildCards["wood"] = "oak";
    BreakReturnsTests.RegisterPaid(
      site.World,
      BlockPuddlingHearth.Definitions("iiex").Single(),
      11
    );
    var saved = new TreeAttribute();
    be.ToTreeAttributes(saved);
    Assert.Null(saved.GetTreeAttribute("wildcards").GetString(PartBrick.Key));

    be.FromTreeAttributes(saved, site.World.World);

    var got = be.GetBehavior<ExRightClickConstructable>()!
      .GetConstructionDrops(1f, new Random(1));
    Assert.Equal(
      22,
      got.Where(s => s.Collectible.Code.ToString() == Tier1)
        .Sum(s => s.StackSize)
    );
    Assert.Equal(
      5,
      got.Where(s => s.Collectible.Code.ToString() == "game:mortar")
        .Sum(s => s.StackSize)
    );
  }

  // Fails when the chunk's hearth is drawn from the block's own textures (mutant: ForCollectible given
  // tesselator.GetTextureSource), or its mesh is cached under a key without the paid kind.
  [Fact]
  public void The_hearth_is_drawn_in_the_kind_paid() {
    var site = Standing(2);
    var server = (BlockEntityPuddlingFurnace)
      site.World.GetBlockEntity(site.Pos)!;
    server.Block.Textures = BlockPuddlingHearth
      .Definitions("iiex")
      .Single()
      .ToJson()["textures"]!
      .Children<JProperty>()
      .ToDictionary(
        p => p.Name,
        p => new CompositeTexture(new AssetLocation("game:block/stone"))
      );
    Rcc(server).StoredWildCards[PartBrick.Key] = Red;

    var own = Substitute.For<ITexPositionSource>();
    var red = new TextureAtlasPosition();
    var brown = new TextureAtlasPosition();
    own["common-burnedbrick-red"].Returns(red);
    own["common-burnedbrick-brown"].Returns(brown);
    var drawn = new List<TextureAtlasPosition?>();
    var tesselator = Substitute.For<ITesselatorAPI>();
    tesselator.GetTextureSource((Block)null!).ReturnsForAnyArgs(own);
    tesselator
      .When(x =>
        x.TesselateShape(
          "puddling hearth",
          Arg.Any<Shape>(),
          out Arg.Any<MeshData>(),
          Arg.Any<ITexPositionSource>()
        )
      )
      .Do(ci => {
        drawn.Add(ci.Arg<ITexPositionSource>()["common"]);
        ci[2] = new MeshData(4, 6);
      });

    ClientTwin twin = ClientTwin.Stand(site.World, server)[0];
    var client = (BlockEntityPuddlingFurnace)twin.Twin;
    client.SourceShape = Hearth();
    client.OnTesselation(Substitute.For<ITerrainMeshPool>(), tesselator);
    Rcc(server).StoredWildCards[PartBrick.Key] = Brown;
    server.MarkDirty(true);
    Assert.True(twin.Sync());
    client.OnTesselation(Substitute.For<ITerrainMeshPool>(), tesselator);

    Assert.Equal([red, brown], drawn);
  }

  // Fails when the front casing or the rails take another count of plates, or the front casing loses its buckstay.
  [Fact]
  public void The_front_casing_and_the_rails_take_their_plates() {
    JArray stages = Stages();

    Assert.Equal(
      new Dictionary<string, int> {
        ["iiex:castplate-casing"] = 5,
        ["iiex:castbuckstay"] = 1,
        ["iiex:bolt"] = BoltBundles.Of(5),
      },
      Paid(stages[6])
    );
    Assert.Equal(StageTools.Wrench, ToolOf(stages[6]));
    Assert.Equal(
      new Dictionary<string, int> {
        ["iiex:castplate-casing"] = 8,
        ["iiex:bolt"] = BoltBundles.Of(12),
      },
      Paid(stages[8])
    );
    Assert.Equal(StageTools.Wrench, ToolOf(stages[8]));
  }

  // Fails when the door stages stop paying their drawn bolts in bundles, or take the hammer for them.
  [Fact]
  public void The_door_stages_pay_their_drawn_bolts_with_the_wrench() {
    JArray stages = Stages();

    Assert.Equal(BoltBundles.Of(5), Paid(stages[6])["iiex:bolt"]);
    Assert.Equal(StageTools.Wrench, ToolOf(stages[6]));
    Assert.Equal(BoltBundles.Of(12), Paid(stages[8])["iiex:bolt"]);
    Assert.Equal(BoltBundles.Of(4), Paid(stages[9])["iiex:bolt"]);
    Assert.Equal(BoltBundles.Of(2), Paid(stages[10])["iiex:bolt"]);
    Assert.Equal(StageTools.Wrench, ToolOf(stages[9]));
    Assert.Equal(StageTools.Wrench, ToolOf(stages[10]));
  }

  // Fails when stage 9 drops the forged lever, or pays the lever's rod again beside it.
  [Fact]
  public void The_door_stay_and_lever_post_stage_pays_the_forged_lever() {
    Dictionary<string, int> paid = Paid(Stages()[9]);

    Assert.Equal(1, paid["iiex:lever"]);
    Assert.Equal(2, paid["game:rod-iron"]);
    Assert.Equal(2, paid["iiex:castbuckstay"]);
    Assert.Equal(StageTools.Wrench, ToolOf(Stages()[9]));
  }

  // Fails when stage 10 drops the forged pull hook the hand hook is drawn as.
  [Fact]
  public void The_door_leaf_stage_pays_the_forged_pull_hook() {
    Dictionary<string, int> paid = Paid(Stages()[10]);

    Assert.Equal(1, paid["iiex:pullhook"]);
    Assert.Equal(2, paid["iiex:chain-iron"]);
    Assert.Equal(StageTools.Wrench, ToolOf(Stages()[10]));
  }

  // Fails when the heat board's stage pays another count of planks or bolts, another tool, or draws another group.
  [Fact]
  public void The_heat_board_stage_pays_two_planks_and_four_bolts_with_the_wrench() {
    JToken stage = Stages()[
      DefinitionStages.Index(
        BlockPuddlingHearth.Definitions,
        PuddlinghearthLayout.Stages.HeatBoard
      )
    ];

    Assert.Equal(
      new Dictionary<string, int> {
        ["game:plank-*"] = 2,
        ["iiex:bolt"] = BoltBundles.Of(4),
      },
      Paid(stage)
    );
    Assert.Equal(StageTools.Wrench, ToolOf(stage));
    Assert.Equal(
      ["Stage11"],
      ((JArray)stage["addElements"]!).Select(e => (string)e!)
    );
  }

  // Fails when a stage is added or dropped without the drawing's groups following.
  [Fact]
  public void The_hearth_builds_in_twelve_stages_ending_at_the_heat_board() {
    Assert.Equal(12, Stages().Count);
    Assert.Equal(
      Stages().Count - 1,
      DefinitionStages.Index(
        BlockPuddlingHearth.Definitions,
        PuddlinghearthLayout.Stages.HeatBoard
      )
    );
  }

  internal static void Unbuild(BlockEntity furnace) {
    var construction = new ExRightClickConstruction {
      Stages = [new ExConstructionStage(), new ExConstructionStage()],
      CurrentCompletedStage = 0,
    };
    var rcc = new ExRightClickConstructable(furnace) { Api = furnace.Api };
    ReflectionHelpers.SetField(rcc, "rcc", construction);
    ReflectionHelpers.SetField(
      furnace,
      "Behaviors",
      new List<BlockEntityBehavior> { rcc }
    );
  }

  // Fails when a fettle or pig click on a hearth with stages left to build is accepted or answered with another error.
  [Fact]
  public void Unbuilt_hearth_refuses_fettle_and_pig() {
    var rig = PuddlingTapTests.Stood();
    Unbuild(rig.Furnace);
    Assert.False(rig.Furnace.IsConstructed);

    foreach (string held in new[] { FettleItemDefinitions.Code, ItemPig.Code }) {
      IServerPlayer player = PuddlingTapTests.Player(
        new ItemStack(
          rig.World.RegisterItem("iiex:" + held),
          FettleItemDefinitions.PerBed
        )
      );

      Assert.True(PuddlingTapTests.ClickBed(rig, player));

      player.Received(1).SendIngameError("iiex-hearth-unbuilt");
    }
    Assert.True(rig.Bed.NeedsFettle);
    Assert.Equal(0, rig.Bed.PigCount);
  }

  // Fails when the client passes a charge offered to an unbuilt hearth, so the server never says why.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void Unbuilt_hearth_takes_a_charge_click(bool client) {
    var rig = PuddlingTapTests.Stood();
    Unbuild(rig.Furnace);
    rig.World.World.Side.Returns(
      client ? EnumAppSide.Client : EnumAppSide.Server
    );
    IServerPlayer player = PuddlingTapTests.Player(
      new ItemStack(rig.World.RegisterItem("iiex:" + ItemPig.Code))
    );

    Assert.True(PuddlingTapTests.ClickBed(rig, player));
  }

  // Fails when a lit torch catches the fuel over a hearth with stages left to build.
  [Fact]
  public void Furnace_does_not_light_on_an_unbuilt_hearth() {
    var furnace = new BlockEntityPuddlingFurnace();
    StructureRig rig = Stand(
      furnace,
      BlockPuddlingHearth.Definitions("iiex").Single(),
      new BlockPos(0, 16, 0),
      "iiex:furnace-puddlinghearth",
      "north"
    );
    LoadFireboxes(rig, furnace, 9, lit: false);
    Assert.True(furnace.CanIgnite);
    Unbuild(furnace);

    Assert.False(furnace.CanIgnite);
    Assert.False(furnace.TryIgnite());
    Assert.False(furnace.Lit);
  }

  // Fails when the hearth prints its own unbuilt line again beside the construction's stage line.
  [Fact]
  public void An_unbuilt_hearth_prints_no_machine_unbuilt_line() {
    var rig = PuddlingTapTests.Stood();
    Unbuild(rig.Furnace);

    var info = new StringBuilder();
    rig.Furnace.GetBlockInfo(null!, info);

    Assert.DoesNotContain("puddlinghearth-unbuilt", info.ToString());
  }

  // Fails when the kit's units return to the two-plate 972.
  [Fact]
  public void Hearth_kit_is_1969_units() =>
    Assert.Equal(1969, CastPartItemDefinitions.PuddlingHearthSidesUnits);

  // Fails when the finished hearth stops drawing a stage's group or the bare brick a stage lays.
  [Fact]
  public void Hearth_bare_elements_name_every_stage() =>
    Assert.Equal(
      [
        "Stage0/*",
        "Stage1/*",
        "Stage2/*",
        "BareFlueBridge/*",
        "Stage3/*",
        "BareBackMid/*",
        "Stage4/*",
        "BareBackHigh/*",
        "Stage5/*",
        "BareTapFront/*",
        "Stage6/*",
        "Stage7/*",
        "BareJambs/*",
        "BareDoorHead/*",
        "Stage8/*",
        "Stage9/*",
        "Stage10/*",
        "Stage11/*",
      ],
      PuddlingHearthLayout.BareElements
    );

  // Fails when the shipped drawing loses a stage group or draws them out of order.
  [Fact]
  public void The_shipped_hearth_draws_a_group_for_each_stage() {
    Shape shape = Hearth();

    Assert.Equal(
      Enumerable.Range(0, 12).Select(i => $"Stage{i}"),
      shape.Elements.Select(e => e.Name).Where(n => n.StartsWith("Stage"))
    );
  }

  // Fails when the fettled bed's top moves off 16.75 voxels, or a pig no longer lies on it.
  [Fact]
  public void The_bed_surface_is_sixteen_and_three_quarter_voxels_over_the_floor() {
    var spans = Spans(Hearth().Elements, "", 0).ToDictionary(s => s.Path);

    foreach (string cube in new[] { "Cube11", "Cube12" })
      Assert.Equal(BedSurfaceVoxels, spans[$"Fettle/{cube}"].Top, 3);
    foreach (int pig in new[] { 1, 2, 3, 4 })
      Assert.Equal(BedSurfaceVoxels, spans[$"Pigs/Pig{pig}"].Bottom, 3);
  }

  // Fails when a bed or flame-course cell loses its box of the bed control, or a cell two up, a back wall cell or the
  // door's cell carries one.
  [Theory]
  [InlineData(0, 0, -1, true)]
  [InlineData(1, 0, -1, true)]
  [InlineData(0, 1, -1, true)]
  [InlineData(1, 1, -1, true)]
  [InlineData(0, 2, -1, false)]
  [InlineData(2, 1, -1, false)]
  [InlineData(0, 1, 0, false)]
  [InlineData(0, 0, -2, false)]
  [InlineData(1, 1, -2, false)]
  [InlineData(1, 0, -2, false)]
  public void The_bed_control_stands_over_the_bed_and_the_flame_course(
    int x,
    int y,
    int z,
    bool expected
  ) =>
    Assert.Equal(
      expected,
      LayoutCells
        .Of(BlockPuddlingHearth.Definitions("iiex").Single())
        .TryGetValue((x, y, z), out var cell)
        && cell.Controls?.Any(c => c.Id == BlockPuddlingHearth.BedControl)
          == true
    );

  // Fails when the sides kit, whose drawing is not three times as long as wide, is declared a bar again.
  [Fact]
  public void Hearth_sides_are_a_bulk_kit() {
    JToken sides = CastPartItemDefinitions
      .Definitions("iiex")
      .Select(d => d.ToJson())
      .Single(j => (string?)j["code"] == "cast-puddlinghearth-sides");
    Assert.Equal("bulk", (string?)sides["attributes"]!["itemViews"]!["kind"]);
  }
}
