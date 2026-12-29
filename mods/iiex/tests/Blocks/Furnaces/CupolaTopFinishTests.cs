using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What the cupola's top part draws and claims for the irons on its courses.</summary>
public class CupolaTopFinishTests {
  private static readonly BlockPos At = new(8, 8, 8, 0);

  private sealed record Part(
    TestWorld World,
    BlockCupolaTop Block,
    BlockEntityTunnelDoor Door,
    ExRightClickConstructable Construction
  );

  private static Part Stand(string side = "n") {
    var def = BlockCupolaTop.Definitions("iiex").Single();
    var resolved = DefinitionLayouts.Resolved(def);
    var world = new TestWorld();
    var block = new BlockCupolaTop();
    TestBlocks.Configure(
      block,
      $"iiex:furnace-cupolatop-{side}",
      80,
      ("side", side)
    );
    block.Attributes = new JsonObject(resolved["attributes"]!);
    block.Shape = new CompositeShape {
      Base = new AssetLocation("iiex:furnace/cupolatop"),
      rotateY = 90,
    };
    var door = new BlockEntityTunnelDoor { Pos = At.Copy(), Block = block };
    world.Place(At, block, door);
    var properties = new JsonObject(
      resolved["entityBehaviors"]!.Single(b =>
        (string?)b["name"] == nameof(ExRightClickConstructable)
      )["properties"]!
    );
    var construction = new ExRightClickConstructable(door) {
      properties = properties,
    };
    construction.Initialize(world.Api, properties);
    door.Behaviors.Add(construction);
    Part part = new(world, block, door, construction);
    Save(part, tree => tree.SetBool("grown", true));
    return part;
  }

  private static void Save(Part part, Action<TreeAttribute> change) {
    var tree = new TreeAttribute();
    part.Door.ToTreeAttributes(tree);
    change(tree);
    part.Door.FromTreeAttributes(tree, part.World.World);
  }

  private static void Iron(Part part, int hoops, int bands) {
    var tree = new TreeAttribute();
    part.Door.ToTreeAttributes(tree);
    tree.SetInt("hoops", hoops);
    tree.SetInt("bands", bands);
    part.Door.FromTreeAttributes(tree, part.World.World);
  }

  // Fails when an old top reserves the chimney it lacks, or grows by less than its two layers without the head's cell
  // (mutants: ReservedCells without the filter; FurtherCells of the middle cell alone).
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void An_old_top_owes_all_but_the_heads_middle_cell(string side) {
    Part part = Stand(side);
    BlockPos shaft = Shaft(part);
    int Reserved() => part.Block.ReservedCellsAt(part.World.World, At).Count;
    Assert.Equal(41, Reserved());

    Save(part, tree => tree.SetBool("grown", false));

    HashSet<BlockPos> owed =
    [
      .. part.Block.FurtherCells(part.Door).Select(c => c.Pos),
    ];
    Assert.Equal(17, owed.Count);
    Assert.Equal(24, Reserved());
    Assert.DoesNotContain(shaft.UpCopy(4), owed);
    Assert.All(
      owed,
      c => {
        Assert.InRange(c.Y - At.Y, 3, 4);
        Assert.InRange(c.X - shaft.X, -1, 1);
        Assert.InRange(c.Z - shaft.Z, -1, 1);
      }
    );
  }

  // Fails when a course gives back another iron than its page's (mutant: course 2 hooped answers Hoop).
  [Theory]
  [InlineData(0, CourseIron.Hoop, CourseIron.Band)]
  [InlineData(1, CourseIron.Hoop, CourseIron.Band)]
  [InlineData(2, CourseIron.ThinHoop, CourseIron.SmallBand)]
  [InlineData(3, CourseIron.ThinHoop, CourseIron.SmallBand)]
  [InlineData(4, CourseIron.None, CourseIron.None)]
  public void A_course_gives_back_its_iron(
    int course,
    CourseIron hoop,
    CourseIron band
  ) {
    BlockCupolaTop block = Stand().Block;

    Assert.Equal(hoop, block.IronReturns(course, true));
    Assert.Equal(band, block.IronReturns(course, false));
  }

  // Fails when a hooped course keeps its square group, or a banded one loses it (mutant: HiddenGroups asks for
  // any iron).
  [Fact]
  public void A_hooped_course_hides_its_square_group() {
    Part part = Stand();
    Assert.Empty(part.Block.HiddenGroups(part.Door));

    Iron(part, 0b0101, 0b0010);

    Assert.Equal(
      ["SquareY5", "SquareY7", "StepsY7"],
      part.Block.HiddenGroups(part.Door)
    );
  }

  // Fails when a part without its chimney cells draws their brick, or loses it from a banded course (mutant: IsGrown
  // not asked).
  [Fact]
  public void A_part_without_its_chimney_cells_keeps_its_old_form() {
    Part part = Stand();
    Save(part, tree => tree.SetBool("grown", false));

    Assert.Equal(
      ["StepsY7", "HeadY9", "SquareHead"],
      part.Block.HiddenGroups(part.Door)
    );

    Iron(part, 0, 15);

    Assert.Empty(part.Block.HiddenGroups(part.Door));
  }

  // Fails when a raised square head is drawn in its first place too (mutant: ChimneyCourses not asked).
  [Fact]
  public void A_raised_head_leaves_its_first_place() {
    Part part = Stand();
    Iron(part, 0, 15);
    Save(part, tree => tree.SetInt("courses", 2));

    Assert.Equal(["SquareHead"], part.Block.HiddenGroups(part.Door));
    Assert.Contains(("SquareHead", 2), part.Block.DrawnGroups(part.Door));
  }

  // Fails when the layout names other elements for a form of the chimney than the block draws (mutant: StepsY7 off
  // y7banded).
  [Theory]
  [InlineData(0, 0, 0)]
  [InlineData(12, 0, 0)]
  [InlineData(0, 12, 0)]
  [InlineData(4, 8, 0)]
  [InlineData(12, 0, 1)]
  [InlineData(0, 12, 1)]
  public void The_layout_names_what_each_form_draws(
    int hoops,
    int bands,
    int courses
  ) {
    Part part = Stand();
    Iron(part, hoops, bands);
    Save(part, tree => tree.SetInt("courses", courses));
    var layout = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "layouts",
          "furnace",
          "cupolatop.json"
        )
      )
    );

    string[] named =
    [
      .. layout["controls"]!
        .Where(c =>
          part.Block.CourseState(part.Door, (string)c["id"]!)
          == ControlState.Shown
        )
        .SelectMany(c => c["elements"]!.Values<string>())!,
    ];

    Assert.Equal(
      CupolaTopLayout
        .StageGroups[3..5]
        .SelectMany(g => g)
        .Except(part.Block.HiddenGroups(part.Door))
        .Concat(
          part.Block.DrawnGroups(part.Door)
            .Where(g => g.Lift == 0)
            .Select(g => g.Group)
        )
        .Order(),
      named.Order()
    );
  }

  private static ICoreClientAPI Client(Part part, ITesselatorAPI tesselator) {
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
              "cupolatop.json"
            )
          )
        )
      );
    var capi = Substitute.For<ICoreClientAPI>();
    capi.Side.Returns(EnumAppSide.Client);
    ((ICoreAPI)capi).World.BlockAccessor.Returns(part.World.Accessor);
    capi.ObjectCache.Returns(new Dictionary<string, object>());
    capi.Assets.TryGet(default(AssetLocation)!).ReturnsForAnyArgs(asset);
    capi.Tesselator.Returns(tesselator);
    part.Door.Api = capi;
    return capi;
  }

  // The element names of each shape the part tesselates for its irons, with the brick drawn.
  private static List<(string[] Elements, TextureAtlasPosition? Brick)> Drawn(
    Part part
  ) {
    var red = new TextureAtlasPosition();
    var own = Substitute.For<ITexPositionSource>();
    own[$"{PartBrick.Key}-burnedbrick-red"].Returns(red);
    part.Block.Textures = new Dictionary<string, CompositeTexture> {
      [$"{PartBrick.Key}-burnedbrick-red"] = new(
        new AssetLocation("game:block/red")
      ),
    };
    part.Construction.StoreVariant(PartBrick.Key, "burnedbrick-red");
    var drawn = new List<(string[] Elements, TextureAtlasPosition? Brick)>();
    var tesselator = Substitute.For<ITesselatorAPI>();
    tesselator.GetTextureSource((Block)null!).ReturnsForAnyArgs(own);
    tesselator
      .WhenForAnyArgs(t =>
        t.TesselateShape("", null!, out _, (ITexPositionSource)null!)
      )
      .Do(call => {
        string[] elements = [.. call.Arg<Shape>().Elements.Select(e => e.Name)];
        if (!elements.Any(e => e.StartsWith("Stage")))
          drawn.Add((elements, call.Arg<ITexPositionSource>()["common"]));
        call[2] = new MeshData(4, 6);
      });
    Client(part, tesselator);

    part.Door.OnTesselation(Substitute.For<ITerrainMeshPool>(), tesselator);

    Assert.All(drawn, d => Assert.Same(red, d.Brick));
    return drawn;
  }

  // Fails when a course draws other groups for its iron than the table's (mutants: TaperFoot left out; ExtraMesh
  // answers null).
  [Theory]
  [InlineData(
    15,
    0,
    "RoundY5,RoundY6,TaperFoot,TaperHoopsY7,TaperHoopsY8,TaperY7,TaperY8,RoundHead,Y5Hoops,Y6Hoops"
  )]
  [InlineData(0, 15, "BandY5,BandY6,BandY7,BandY8")]
  public void The_irons_are_drawn_in_the_brick_paid(
    int hoops,
    int bands,
    string groups
  ) {
    Part part = Stand();
    Iron(part, hoops, bands);

    var (elements, _) = Assert.Single(Drawn(part));

    Assert.Equal(groups.Split(',').Order(), elements.Order());
  }

  // Fails when a bare part draws a mesh of its own.
  [Fact]
  public void A_bare_part_draws_nothing_extra() => Assert.Empty(Drawn(Stand()));

  // Fails when the moving shape wears the block's own brick (mutant: FrameSetup without Textures).
  [Fact]
  public void The_moving_shape_wears_the_brick_paid() {
    Part part = Stand();
    part.Block.Textures = new Dictionary<string, CompositeTexture> {
      [$"{PartBrick.Key}-burnedbrick-red"] = new(
        new AssetLocation("game:block/red")
      ),
    };
    part.Construction.StoreVariant(PartBrick.Key, "burnedbrick-red");
    Client(part, Substitute.For<ITesselatorAPI>());

    var worn = part.Door.FrameSetup().Textures?.Invoke();

    Assert.Equal("common=common-burnedbrick-red", worn?.Key);
  }

  private static void Capped(Part part, int courses) {
    var tree = new TreeAttribute();
    part.Door.ToTreeAttributes(tree);
    tree.SetBool("cap", true);
    tree.SetInt("courses", courses);
    part.Door.FromTreeAttributes(tree, part.World.World);
    CupolaScenes.HoldCap(part.World, part.Door);
  }

  // Fails when the cap is not drawn, or not over the stack at the part's turn and chimney courses (mutants: the
  // translate left out; the courses left out of it).
  [Theory]
  [InlineData(0, 5f)]
  [InlineData(2, 7f)]
  public void The_cap_is_drawn_over_the_stack(int courses, float height) {
    Part part = Stand();
    Capped(part, courses);
    var tesselator = Substitute.For<ITesselatorAPI>();
    tesselator
      .WhenForAnyArgs(t =>
        t.TesselateShape("", null!, out _, (ITexPositionSource)null!)
      )
      .Do(call => {
        var mesh = new MeshData(4, 6);
        mesh.AddVertex(0.5f, 0f, 0.5f, 0f, 0f);
        call[2] = mesh;
      });
    Client(part, tesselator);

    MeshData cap = part.Block.ExtraMesh(part.Door, tesselator)!;

    // The cap is the last mesh added.
    int at = 3 * (cap.VerticesCount - 1);
    Assert.Equal(-0.5f, cap.xyz[at], 3);
    Assert.Equal(height, cap.xyz[at + 1], 3);
    Assert.Equal(0.5f, cap.xyz[at + 2], 3);
  }

  // Fails when a cap under a block is drawn, takes the block's cell, is not told of, is not seated once the cell
  // frees, or its cell is not reserved.
  [Fact]
  public void A_cap_under_a_block_is_not_drawn_until_the_cell_frees() {
    Part part = Stand();
    TestWorld world = part.World;
    world.World.Side.Returns(EnumAppSide.Server);
    world.Register(world.Filler);
    world.RegisterBlockEntityFactory(
      "test.Filler",
      () => new BlockEntityStructureFiller()
    );
    world.Filler.EntityClass = "test.Filler";
    var tree = new TreeAttribute();
    part.Door.ToTreeAttributes(tree);
    tree.SetBool("cap", true);
    part.Door.FromTreeAttributes(tree, world.World);
    BlockPos cell = At.AddCopy(-1, 5, 0);
    Block rock = TestBlocks.Configure(new Block(), "test:rock", 92);
    world.Place(cell, rock);
    part.Door.Initialize(world.Api);
    world.AdvanceBlockEntityTime(200);
    var info = new System.Text.StringBuilder();
    part.Door.GetBlockInfo(world.Player().Player, info);
    var tesselator = Substitute.For<ITesselatorAPI>();
    Client(part, tesselator);

    Assert.False(part.Door.CapStands);
    Assert.Same(rock, world.Accessor.GetBlock(cell));
    Assert.Contains("iiex:tunneldoor-cap-noroom", info.ToString());
    Assert.Null(part.Block.ExtraMesh(part.Door, tesselator));

    part.Door.Api = world.Api;
    world.Place(cell, world.Air);
    world.AdvanceBlockEntityTime(3200);

    Assert.True(part.Door.CapStands);
    Assert.Contains(
      cell,
      part.Block.ReservedCellsAt(world.World, At).Select(c => c.Pos)
    );
  }

  // Fails when a broken top keeps its cap (mutant: CapCode answers null).
  [Theory]
  [InlineData(true, 1)]
  [InlineData(false, 0)]
  public void A_broken_top_gives_back_its_cap(bool capped, int drops) {
    Part part = Stand();
    part.World.World.Side.Returns(EnumAppSide.Server);
    part.World.Attach(part.Door);
    part.World.RegisterItem("iiex:cupolahat");
    if (capped)
      Capped(part, 0);
    var player = Substitute.For<IPlayer>();
    player.WorldData.CurrentGameMode.Returns(EnumGameMode.Survival);

    part.Door.OnBlockBroken(player);

    Assert.Equal(
      drops,
      part.World.Drops.Count(d => d.Collectible.Code.Path == "cupolahat")
    );
  }

  private static BlockPos Shaft(Part part) =>
    ExOrientation.GlobalPos(At, -1, 0, 0, part.Block.StructureAngle);

  // Stands the part's fillers on the server and lets it claim what it still wants.
  private static Part Filled(Part part) {
    part.World.World.Side.Returns(EnumAppSide.Server);
    part.World.Register(part.World.Filler);
    part.World.RegisterBlockEntityFactory(
      "test.Filler",
      () => new BlockEntityStructureFiller()
    );
    part.World.Filler.EntityClass = "test.Filler";
    part.Door.Api = part.World.Api;
    StructureFillers.PlaceFillers(
      part.World.World,
      At,
      part.Block.ReservedCellsAt(part.World.World, At)
    );
    return part;
  }

  private static BlockPos[] Held(Part part) =>
    [
      .. from x in Enumerable.Range(-3, 7)
      from y in Enumerable.Range(0, 12)
      from z in Enumerable.Range(-3, 7)
      let pos = At.AddCopy(x, y, z)
      where
        part.World.GetBlockEntity(pos) is BlockEntityStructureFiller filler
        && At.Equals(filler.Principal)
      select pos,
    ];

  // Whether a box holds the point `out_` voxels out of the shaft cell's face and `y` voxels over the principal, on
  // the middle line of each of the four sides; the sides are to agree.
  private static bool Stands(Part part, float out_, float y, bool selection) {
    BlockPos shaft = Shaft(part);
    bool[] sides =
    [
      .. BlockFacing.HORIZONTALS.Select(face =>
      {
        double x = shaft.X + 0.5 + face.Normali.X * (0.5 + out_ / 16);
        double z = shaft.Z + 0.5 + face.Normali.Z * (0.5 + out_ / 16);
        double h = At.Y + y / 16;
        BlockPos cell = new(
          (int)Math.Floor(x),
          (int)Math.Floor(h),
          (int)Math.Floor(z),
          0
        );
        Block block = part.World.Accessor.GetBlock(cell);
        Cuboidf[] boxes = selection
          ? block.GetSelectionBoxes(part.World.Accessor, cell)
          : block.GetCollisionBoxes(part.World.Accessor, cell);
        return (boxes ?? []).Any(b =>
          b.Contains(x - cell.X, h - cell.Y, z - cell.Z)
        );
      }),
    ];
    return Assert.Single(sides.Distinct());
  }

  private const string Square7 = "32,36,14;36,40,12;40,44,10;44,48,8";
  private const string Round7 = "32,36,16;36,40,15;40,44,14;44,48,13";
  private const string Round8 =
    "48,52,12;52,56,11;56,60,10;60,64,9;64,68,8;68,72,7";
  private const string Square8 = "48,72,6";

  // Fails when a form takes another's boxes, a wall leaves its brick, the bore is boxed or a turn is lost.
  // wall: low, high and how far out of the shaft cell's faces, in voxels over the principal.
  [Theory]
  [InlineData("n", 0, 0, 0, 2, $"{Square7};{Square8};72,76,7;76,80,8")]
  [InlineData("e", 0, 12, 0, 2, $"{Square7};{Square8};72,76,7;76,80,8")]
  [InlineData("s", 12, 0, 0, 0, $"{Round7};{Round8};72,76,7;76,80,8")]
  [InlineData("w", 4, 8, 0, 2, $"{Square8};72,76,7;76,80,8")]
  [InlineData(
    "e",
    0,
    12,
    2,
    2,
    $"{Square7};{Square8};72,104,6;104,108,7;108,112,8"
  )]
  [InlineData("w", 12, 0, 1, 0, $"{Round7};{Round8};72,88,6;88,92,7;92,96,8")]
  public void The_boxes_follow_the_form_and_leave_the_bore(
    string side,
    int hoops,
    int bands,
    int courses,
    float bore,
    string walls
  ) {
    Part part = Stand(side);
    Iron(part, hoops, bands);
    Save(part, tree => tree.SetInt("courses", courses));
    Filled(part);

    foreach (string wall in walls.Split(';')) {
      float[] w = [.. wall.Split(',').Select(float.Parse)];
      foreach (float y in new[] { w[0] + 0.5f, w[1] - 0.5f }) {
        Assert.True(Stands(part, w[2] - 0.5f, y, false), $"{wall} at {y}");
        Assert.True(Stands(part, w[2] - 0.5f, y, true), $"{wall} at {y}");
        Assert.True(Stands(part, bore + 0.5f, y, false), $"{wall} bore at {y}");
        if (w[2] < 16)
          Assert.False(Stands(part, w[2] + 0.5f, y, false), $"{wall} at {y}");
        Assert.False(Stands(part, -0.5f, y, false), $"{wall} bore at {y}");
        Assert.False(Stands(part, -8, y, true), $"{wall} bore at {y}");
        if (bore > 0)
          Assert.False(Stands(part, bore - 0.5f, y, false), $"{wall} at {y}");
      }
    }
  }

  // Fails when a course holds other than its nine cells or keeps them once it is off, or when any but the topmost
  // course has the head's boxes (mutants: LowerCourse frees one cell; HeadWalls for each course).
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void A_course_holds_its_nine_cells_until_it_comes_off(string side) {
    Part part = Stand(side);
    Iron(part, 0, 15);
    Filled(part);
    BlockPos shaft = Shaft(part);
    Assert.Equal(41, Held(part).Length);

    part.Door.RaiseCourse(null);
    Assert.Equal(50, Held(part).Length);
    Assert.True(Stands(part, 7.5f, 95, false));
    part.Door.RaiseCourse(null);
    Assert.Equal(59, Held(part).Length);
    Assert.False(Stands(part, 7.5f, 95, false));
    Assert.All(
      Held(part).Where(c => c.Y >= At.Y + 5),
      c =>
        Assert.True(
          Math.Abs(c.X - shaft.X) <= 1 && Math.Abs(c.Z - shaft.Z) <= 1
        )
    );

    part.Door.LowerCourse();
    Assert.Equal(50, Held(part).Length);
    Assert.True(Stands(part, 7.5f, 95, false));

    part.World.Accessor.BreakBlock(At, null);
    Assert.Empty(Held(part));
  }

  // Fails when a block in the ring of the next course does not hold it off (mutant: HasCourseRoom asks the middle
  // cell alone).
  [Fact]
  public void A_block_in_a_courses_ring_holds_it_off() {
    Part part = Stand("e");
    Iron(part, 0, 15);
    Filled(part);
    BlockPos corner = Shaft(part).AddCopy(1, 5, -1);
    part.World.Place(
      corner,
      TestBlocks.Configure(new Block(), "test:rock", 92)
    );

    Assert.False(part.Door.HasCourseRoom);

    part.World.Place(corner, part.World.Air);
    Assert.True(part.Door.HasCourseRoom);
  }

  // Fails when a chimney brick reaches another course than its own, or none (mutant: CourseCells of the middle cell).
  [Fact]
  public void Any_brick_of_a_chimney_course_reaches_it() {
    Part part = Stand("w");
    BlockPos shaft = Shaft(part);

    foreach (int course in new[] { 2, 3 })
      foreach (BlockFacing face in BlockFacing.HORIZONTALS)
        Assert.Contains(
          shaft.AddCopy(face).UpCopy(course),
          part.Block.CourseCells(At, shaft.AddCopy(face).UpCopy(course))
        );
    Assert.Equal(9, part.Block.CourseCells(At, shaft.UpCopy(3)).Count);
    Assert.True(part.Block.IsHead(part.Door, shaft.AddCopy(1, 4, 1)));
  }

  // Fails when an old top held off growing cannot be clicked at its head (mutant: y9old off the layout's cell).
  [Theory]
  [InlineData(0, false)]
  [InlineData(15, true)]
  public void An_old_ironed_head_is_still_clicked(int hoops, bool clicked) {
    Part part = Stand();
    Iron(part, hoops, 0);
    Save(part, tree => tree.SetBool("grown", false));
    Filled(part);
    BlockPos head = Shaft(part).UpCopy(4);

    Assert.Equal(
      clicked,
      part.World.Accessor.GetBlock(head)
        .GetSelectionBoxes(part.World.Accessor, head)
        .Length > 0
    );
  }

  // Fails when the stack's top ignores the bare head, the old form's iron or the further courses (mutants: IsGrown
  // not asked; the iron not asked; the courses left out).
  [Theory]
  [InlineData(true, 0, 0, 10)]
  [InlineData(true, 8, 0, 10)]
  [InlineData(true, 8, 2, 12)]
  [InlineData(false, 0, 0, 9)]
  [InlineData(false, 4, 0, 9)]
  [InlineData(false, 8, 0, 10)]
  public void The_stack_tops_out_over_its_head_and_courses(
    bool grown,
    int hoops,
    int courses,
    int top
  ) {
    var rig = new CupolaRig(charge: -1).WithTunnelDoor();
    var tree = new TreeAttribute();
    rig.Door!.ToTreeAttributes(tree);
    tree.SetBool("grown", grown);
    tree.SetInt("hoops", hoops);
    tree.SetInt("courses", courses);
    rig.Door.FromTreeAttributes(tree, rig.Structure.World.World);

    Assert.Equal(top, rig.Furnace.ChimneyTopY);
  }
}
