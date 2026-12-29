using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.Items;
using Newtonsoft.Json;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The irons and the brick a cupola hearth saves, and what it draws of them.</summary>
[Collection("RccSettings")]
public class CupolaHearthIronTests {
  private const string Tier1 = "game:refractorybrick-fired-tier1";
  private const string Red = "game:burnedbrick-red";

  private static TreeAttribute Saved(BlockEntity be) {
    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);
    return tree;
  }

  // A finished hearth loaded with the masks and, when given, the brick it was paid with.
  private static (TestWorld World, BlockEntityCupolaFurnace Hearth) Finished(
    int hoops,
    int bands,
    string? common = null
  ) {
    var (world, pos) = CupolaSlagHoleSaveTests.Stand();
    TreeAttribute tree = Saved(world.GetBlockEntity(pos)!);
    tree.SetInt("currentStage", 9);
    tree.SetString("currentStageName", "sand");
    tree.SetInt("hoops", hoops);
    tree.SetInt("bands", bands);
    if (common is not null) {
      var wildcards = new TreeAttribute();
      wildcards.SetString(PartBrick.Key, common);
      tree["wildcards"] = wildcards;
    }
    return (world, CupolaSlagHoleSaveTests.Load(world, pos, tree));
  }

  // Fails when a course leaves out its cells or the principal's, or a course stands over the part (mutant: the
  // principal left out of course 0).
  [Theory]
  [InlineData(-1, 0)]
  [InlineData(0, 9)]
  [InlineData(1, 8)]
  [InlineData(2, 8)]
  [InlineData(3, 0)]
  public void A_course_is_the_parts_cells_at_its_height(int course, int cells) {
    BlockEntityCupolaFurnace hearth = Finished(0, 0).Hearth;

    IReadOnlyList<BlockPos> found = hearth.Course(hearth.Pos.UpCopy(course));

    Assert.Equal(cells, found.Distinct().Count());
    Assert.All(found, p => Assert.Equal(hearth.Pos.Y + course, p.Y));
  }

  // Fails when a course takes an iron a guard of Asks or of CupolaCourse.PartRefusal turns away
  // (mutants: each guard dropped in turn).
  [Theory]
  [InlineData(0, 0, 9, 1, CourseIron.Band, null)]
  [InlineData(0, 0, 9, 1, CourseIron.Hoop, null)]
  [InlineData(0, 0, 9, 1, CourseIron.ThinHoop, "iiex-cupola-bodythinhoop")]
  [InlineData(0, 0, 9, 1, CourseIron.SmallBand, "iiex-cupola-bodysmallband")]
  [InlineData(0, 0, 8, 1, CourseIron.Hoop, "iiex-cupola-unbuilt")]
  [InlineData(0, 0, 9, 3, CourseIron.Band, ItemBand.NothingToBandCode)]
  [InlineData(0, 0, 9, 3, CourseIron.Hoop, ItemHoop.NothingToHoopCode)]
  [InlineData(2, 0, 9, 1, CourseIron.Band, "iiex-cupola-hooped")]
  [InlineData(0, 2, 9, 1, CourseIron.Hoop, "iiex-cupola-banded")]
  [InlineData(2, 0, 9, 1, CourseIron.Hoop, ItemHoop.AlreadyHoopedCode)]
  [InlineData(0, 2, 9, 1, CourseIron.Band, "iiex-bandalready")]
  public void A_bare_course_of_a_finished_part_takes_a_wide_iron(
    int hoops,
    int bands,
    int stage,
    int course,
    CourseIron iron,
    string? refusal
  ) {
    BlockEntityCupolaFurnace hearth = Finished(hoops, bands).Hearth;
    CupolaScenes.Stage(
      hearth,
      DefinitionStages.Last(BlockCupolaHearth.Definitions) + 1,
      stage
    );

    Assert.Equal(
      new CourseAnswer(refusal),
      ((ICourseIron)hearth).Asks(hearth.Pos.UpCopy(course), iron)
    );
  }

  // Fails when a set iron lands elsewhere, stays under the other kind or past none, or a thin one or a cell over the
  // part changes a mask (mutants: the band kept under a hoop; the kind guard or the course guard of Set dropped).
  [Fact]
  public void An_iron_set_on_a_course_replaces_what_it_wore() {
    BlockEntityCupolaFurnace hearth = Finished(0, 0).Hearth;
    ICourseIron part = hearth;
    BlockPos cell = hearth.Pos.UpCopy(1);

    part.Set(cell, CourseIron.Band);
    Assert.Equal((0, 2), (hearth.Hoops, hearth.Bands));
    Assert.Equal(CourseIron.Band, part.IronAt(cell));

    part.Set(cell, CourseIron.Hoop);
    Assert.Equal((2, 0), (hearth.Hoops, hearth.Bands));
    Assert.Equal(CourseIron.Hoop, part.IronAt(cell));

    part.Set(cell, CourseIron.ThinHoop);
    part.Set(hearth.Pos.UpCopy(3), CourseIron.Hoop);
    Assert.Equal((2, 0), (hearth.Hoops, hearth.Bands));

    part.Set(cell, CourseIron.None);
    Assert.Equal((0, 0), (hearth.Hoops, hearth.Bands));
    Assert.Null(part.KeepsIron(cell));
  }

  private static (int Hoops, int Bands) Irons(TestWorld world) {
    int Count(string code) =>
      world
        .Drops.Where(s => s.Collectible.Code.ToString() == code)
        .Sum(s => s.StackSize);
    return (Count("iiex:hoop"), Count("iiex:band"));
  }

  // Fails when a survival break keeps a course's iron or a creative one gives it (mutants: the spawn dropped; the
  // creative guard dropped).
  [Theory]
  [InlineData(EnumGameMode.Survival, 5, 2, 2, 1)]
  [InlineData(EnumGameMode.Survival, 0, 0, 0, 0)]
  [InlineData(EnumGameMode.Creative, 5, 2, 0, 0)]
  public void A_break_returns_the_iron_of_each_course(
    EnumGameMode mode,
    int hoops,
    int bands,
    int hoopsBack,
    int bandsBack
  ) {
    var (world, hearth) = Finished(hoops, bands);
    BreakReturnsTests.RegisterPaid(
      world,
      BlockCupolaHearth.Definitions("iiex").Single(),
      DefinitionStages.Last(BlockCupolaHearth.Definitions)
    );
    world.RegisterItem("iiex:hoop");
    world.RegisterItem("iiex:band");
    TestPlayer player = world.Player();
    player.Player.WorldData.CurrentGameMode.Returns(mode);
    world.Drops.Clear();

    hearth.OnBlockBroken(player.Player);

    Assert.Equal((hoopsBack, bandsBack), Irons(world));
  }

  // Fails when an alpha hearth finished with its three hoops gives back another bill than it paid (mutants: the
  // AlphaCommon rewrite dropped; a course's common brick off; the hoops row's mark 0).
  [Fact]
  public void An_old_finished_hearth_broken_gives_back_what_it_paid() {
    var (world, pos) = CupolaSlagHoleSaveTests.Stand();
    BreakReturnsTests.RegisterPaid(
      world,
      BlockCupolaHearth.Definitions("iiex").Single(),
      DefinitionStages.Last(BlockCupolaHearth.Definitions)
    );
    foreach (string code in new[] { Tier1, "game:mortar", "iiex:hoop" })
      world.RegisterItem(code);
    // The charge the tree stood with and the sand it was paid.
    world.RegisterItem("iiex:pig");
    world.RegisterItem("game:coke");
    world.Register(
      TestBlocks.Configure(new Block(), "game:sand-basalt", 5_000_000)
    );
    var tree = (TreeAttribute)
      AlphaTrees.Build(
        AlphaTrees
          .All.Single(s => s.Name == "iiex.BlockEntityCupolaFurnace 1")
          .Tree,
        world.World
      );
    tree.SetInt("posx", pos.X);
    tree.SetInt("posy", pos.Y);
    tree.SetInt("posz", pos.Z);
    BlockEntityCupolaFurnace hearth = CupolaSlagHoleSaveTests.Load(
      world,
      pos,
      tree
    );

    ItemStack[] paid = hearth
      .GetBehavior<ExRightClickConstructable>()!
      .GetConstructionDrops(1f, new System.Random(0));
    int Paid(string code) =>
      paid.Where(s => s.Collectible.Code.ToString() == code)
        .Sum(s => s.StackSize);
    world.Drops.Clear();
    hearth.OnBlockBroken(world.Player().Player);

    Assert.Equal((50, 8), (Paid(Tier1), Paid("game:mortar")));
    Assert.Equal((3, 0), Irons(world));
  }

  // Fails when an alpha hearth with its tap set asks another count of brick for the third course, or takes red
  // brick for its common part (mutant: the AlphaCommon rewrite dropped).
  [Theory]
  [InlineData(11, 0, false)]
  [InlineData(12, 0, true)]
  [InlineData(3, 11, false)]
  public void An_old_hearth_asks_tier_1_for_the_third_course(
    int bricks,
    int red,
    bool pays
  ) {
    var (world, pos) = CupolaSlagHoleSaveTests.Stand();
    world.RegisterItem(Tier1);
    world.RegisterItem("game:mortar");
    world.RegisterItem(Red);
    TreeAttribute tree = Saved(world.GetBlockEntity(pos)!);
    tree.SetInt("currentStage", 4);
    tree.SetString("currentStageName", "iron-tap-plate");
    tree.RemoveAttribute("bands");
    var wildcards = new TreeAttribute();
    wildcards.SetString("brick1", "tier1");
    tree["wildcards"] = wildcards;
    BlockEntityCupolaFurnace hearth = CupolaSlagHoleSaveTests.Load(
      world,
      pos,
      tree
    );
    TestPlayer player = world.Player();
    player.Hotbar[1].Itemstack = new ItemStack(
      world.World.GetItem(new AssetLocation(Tier1)),
      bricks
    );
    player.Hotbar[2].Itemstack = new ItemStack(
      world.World.GetItem(new AssetLocation("game:mortar")),
      2
    );
    if (red > 0)
      player.Hotbar[3].Itemstack = new ItemStack(
        world.World.GetItem(new AssetLocation(Red)),
        red
      );

    Assert.Equal(
      pays,
      hearth
        .GetBehavior<ExRightClickConstructable>()!
        .HotbarPaysNextStage(player.Player)
    );
  }

  // Fails when a mask is not saved, a mask of 0 is left out, or a bit past the third course is kept (mutants: the
  // bands state undeclared; the course mask dropped).
  [Theory]
  [InlineData(5, 2, 5, 2)]
  [InlineData(0, 0, 0, 0)]
  [InlineData(15, 8, 7, 0)]
  public void The_masks_are_saved_and_read(
    int hoops,
    int bands,
    int hooped,
    int banded
  ) {
    var (_, hearth) = Finished(hoops, bands);

    Assert.Equal((hooped, banded), (hearth.Hoops, hearth.Bands));
    TreeAttribute saved = Saved(hearth);
    Assert.Equal(hooped, saved.GetInt("hoops", -1));
    Assert.Equal(banded, saved.GetInt("bands", -1));
  }

  // Fails when a hearth saved with no brick is not read as built of tier 1 (mutant: the AlphaCommon rewrite
  // dropped), or one saving a bands mask is given a brick.
  [Fact]
  public void An_old_hearth_reads_as_built_of_tier_1() {
    var (world, pos) = CupolaSlagHoleSaveTests.Stand();
    TreeAttribute tree = Saved(world.GetBlockEntity(pos)!);
    tree.RemoveAttribute("bands");
    var wildcards = new TreeAttribute();
    wildcards.SetString("brick1", "tier1");
    tree["wildcards"] = wildcards;
    TreeAttribute current = (TreeAttribute)tree.Clone();
    current.SetInt("bands", 0);

    string? Common(TreeAttribute from) =>
      Saved(CupolaSlagHoleSaveTests.Load(world, pos, from))
        .GetTreeAttribute("wildcards")
        .GetString(PartBrick.Key);

    Assert.Equal(Tier1, Common(tree));
    Assert.Null(Common(current));
  }

  // Fails when a mask is left out of the mesh key or of the elements the part draws (mutant: MeshKey drops the
  // bands).
  [Fact]
  public void An_iron_changes_the_mesh_and_the_drawn_elements() {
    BlockEntityCupolaFurnace bare = Finished(0, 0).Hearth;
    BlockEntityCupolaFurnace hooped = Finished(2, 0).Hearth;
    BlockEntityCupolaFurnace banded = Finished(0, 2).Hearth;

    Assert.Equal(
      3,
      new HashSet<string> { bare.MeshKey, hooped.MeshKey, banded.MeshKey }.Count
    );
    Assert.Contains("Stage8/HoopsY1/*", hooped.DrawnElements());
    Assert.Contains("BandY1/*", banded.DrawnElements());
  }

  // Fails when the part is drawn in the block's own brick, or the cached mesh of one brick serves another (mutants:
  // the block tesselated in place of the paid source; the paid key dropped from the cache key).
  [Fact]
  public void The_part_is_drawn_in_the_brick_paid_with_its_irons() {
    var (world, hearth) = Finished(1, 0, Red);
    Block block = hearth.Block;
    block.Textures = new Dictionary<string, CompositeTexture> {
      [$"{PartBrick.Key}-burnedbrick-red"] = new(
        new AssetLocation("game:block/red")
      ),
    };

    var asset = Substitute.For<IAsset>();
    asset
      .ToObject<Shape>()
      .ReturnsForAnyArgs(_ =>
        JsonConvert.DeserializeObject<Shape>(
          File.ReadAllText(
            Path.Combine(
              RepoPaths.Assets("iiex"),
              "shapes",
              "furnace",
              "cupolahearth.json"
            )
          )
        )
      );
    var capi = Substitute.For<ICoreClientAPI>();
    capi.Side.Returns(EnumAppSide.Client);
    ((ICoreAPI)capi).World.BlockAccessor.Returns(world.Accessor);
    capi.ObjectCache.Returns(new Dictionary<string, object>());
    capi.Assets.TryGet(default(AssetLocation)!).ReturnsForAnyArgs(asset);
    hearth.Api = capi;

    var red = new TextureAtlasPosition();
    var own = Substitute.For<ITexPositionSource>();
    own[$"{PartBrick.Key}-burnedbrick-red"].Returns(red);
    var drawn = new List<(string[] Elements, TextureAtlasPosition? Brick)>();
    var tesselator = Substitute.For<ITesselatorAPI>();
    tesselator.GetTextureSource((Block)null!).ReturnsForAnyArgs(own);
    tesselator
      .WhenForAnyArgs(t =>
        t.TesselateShape("", null!, out _, (ITexPositionSource)null!)
      )
      .Do(call => {
        drawn.Add(
          (
            [.. call.Arg<Shape>().Elements.Select(e => e.Name)],
            call.Arg<ITexPositionSource>()["common"]
          )
        );
        call[2] = new MeshData(4, 6);
      });
    var mesher = Substitute.For<ITerrainMeshPool>();

    hearth.OnTesselation(mesher, tesselator);

    var (elements, brick) = Assert.Single(drawn);
    Assert.Contains("PlateRound", elements);
    Assert.DoesNotContain("PlateSquare", elements);
    Assert.Same(red, brick);
    Assert.Contains(
      capi.ObjectCache.Keys,
      k => k.EndsWith("|common=common-burnedbrick-red")
    );
  }
}
