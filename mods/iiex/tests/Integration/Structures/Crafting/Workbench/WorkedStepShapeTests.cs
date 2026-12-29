using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Crafting;
using IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A half-worked vice blank is drawn as the shape the steps its route has completed name: the routes name
/// their stages in order, the behaviour reads the stage off the stack, and the bench draws the stage in the blank's
/// own place.</summary>
[Collection(ItemViewsCollection.Name)]
public class WorkedStepShapeTests(WorkbenchSequenceTests.BenchWorld shared)
  : IClassFixture<WorkbenchSequenceTests.BenchWorld> {
  private const string LatheSaddleCast = "iiex:cast-lathe-saddle";
  private const string LatheSaddleRoute = "iiex:lathe saddle (on the top)";
  private const string Slide = "iiex:castslide";
  private const string CrossSlideRoute = "iiex:lathe cross slide (at the vice)";
  private const string ShaperSaddleRoute = "iiex:shaper saddle (at the vice)";
  private const string Stage1 = "iiex:item/worked/lathe-saddle-1";
  private const string Stage2 = "iiex:item/worked/lathe-saddle-2";
  private const string SaddleItem = "iiex:item/lathe-saddle";

  private IWorldAccessor World => shared.World.World;

  private ItemStack Stack(string code, int reached = 0, string? route = null) {
    var stack = new ItemStack(World.GetItem(new AssetLocation(code)));
    if (reached > 0)
      stack.Attributes.SetInt(WorkProgress.StepKey, reached);
    if (route != null)
      stack.Attributes.SetString(WorkProgress.RouteKey, route);
    return stack;
  }

  // Fails when two stages of a route are swapped in the json (the stage numbers then fall), when a route's last
  // shaping step stops on a stage and not on the item's own shape, or when a named stage belongs to another item.
  [Fact]
  public void Each_spec_route_names_its_stages_in_order() {
    List<string> routes = [];
    foreach (ResolvedJob route in ViceRoutes.All(World)) {
      CraftSequence sequence = ViceRoutes.Sequence(route)!;
      string[] named =
      [
        .. sequence.Steps.Select(s => s.Shape).OfType<string>(),
      ];
      if (named.Length == 0)
        continue;
      string item = route.Output.Code.Path;
      string[] stages = named[..^1];

      Assert.Equal("iiex:item/" + item, named[^1]);
      Assert.All(
        stages,
        s => Assert.StartsWith($"iiex:item/worked/{item}-", s)
      );
      int[] numbers =
      [
        .. stages.Select(s => int.Parse(s[(s.LastIndexOf('-') + 1)..])),
      ];
      Assert.Equal(numbers.Order(), numbers);
      routes.Add(item);
    }

    Assert.Equal(10, routes.Count);
    Assert.DoesNotContain("lathe-crossslide", routes);
  }

  // Fails when a measuring step names a shape: the calipers would then change what the piece looks like.
  [Fact]
  public void No_measuring_step_names_a_shape() {
    foreach (GridRecipe recipe in World.GridRecipes)
      if (ViceRoutes.Sequence(recipe.Name?.ToString()) is { } sequence)
        Assert.All(
          sequence.Steps.Where(s => !s.Cuts),
          s => Assert.Null(s.Shape)
        );
  }

  // Fails when a blank no step has worked draws the first stage: a fresh blank is its own shape.
  [Fact]
  public void Fresh_blank_draws_its_own_shape() {
    ItemStack unmarked = Stack(LatheSaddleCast);
    ItemStack zero = Stack(LatheSaddleCast);
    zero.Attributes.SetInt(WorkProgress.StepKey, 0);

    Assert.Null(CollectibleBehaviorWorkedStepShape.ShapeOf(World, unmarked));
    Assert.Null(CollectibleBehaviorWorkedStepShape.ShapeOf(World, zero));
  }

  // Fails when the stage is read as the step being worked and not the steps completed: the first scrape would
  // already draw the second stage.
  [Theory]
  [InlineData(1, Stage1)]
  [InlineData(2, Stage2)]
  [InlineData(3, SaddleItem)]
  [InlineData(4, SaddleItem)]
  public void Taken_out_blank_draws_its_stage(int reached, string shape) =>
    Assert.Equal(
      shape,
      CollectibleBehaviorWorkedStepShape.ShapeOf(
        World,
        Stack(LatheSaddleCast, reached)
      )
    );

  // Fails when the poppet's second plane step stops on the stage before it, or the measuring step between its bore
  // and its plane draws a stage of its own.
  [Theory]
  [InlineData(1, "iiex:item/worked/lathe-poppet-1")]
  [InlineData(2, "iiex:item/worked/lathe-poppet-2")]
  [InlineData(3, "iiex:item/worked/lathe-poppet-2")]
  [InlineData(4, "iiex:item/worked/lathe-poppet-3")]
  [InlineData(5, "iiex:item/lathe-poppet")]
  public void Taken_out_poppet_draws_its_stage(int reached, string shape) =>
    Assert.Equal(
      shape,
      CollectibleBehaviorWorkedStepShape.ShapeOf(
        World,
        Stack("iiex:cast-lathe-poppet", reached)
      )
    );

  // Fails when the route the player picked is ignored: the slide blank then draws the first route that takes it
  // whichever route it was taken out of.
  [Fact]
  public void Picked_route_decides_the_stage() {
    Assert.Equal(
      "iiex:item/worked/shaper-saddle-1",
      CollectibleBehaviorWorkedStepShape.ShapeOf(
        World,
        Stack(Slide, 1, ShaperSaddleRoute)
      )
    );
    Assert.Null(
      CollectibleBehaviorWorkedStepShape.ShapeOf(
        World,
        Stack(Slide, 1, CrossSlideRoute)
      )
    );
  }

  // Fails when a blank taken out half worked does not carry the route it was worked on: a blank two routes take
  // would draw the first of them.
  [Fact]
  public void Taken_out_half_worked_names_its_route() {
    var bench = new WorkbenchViceTests(shared);
    WorkbenchViceTests.Placed p = bench.Bench();
    bench.Seat(p, bench.Stack(LatheSaddleCast));
    bench.Work(p, "iiex:scraper-iron", null, 2.2f);
    Assert.Equal(1, p.Bench.SequenceStep);

    Assert.True(bench.ClickVice(p));

    ItemStack taken = p
      .Player.Hotbar.Append(p.Player.ActiveSlot)
      .First(s =>
        !s.Empty && s.Itemstack.Collectible.Code.Path == "cast-lathe-saddle"
      )
      .Itemstack;
    Assert.Equal(
      JobRegistry.Shared.Find(LatheSaddleRoute)!.Id,
      taken.Attributes.GetString(WorkProgress.RouteKey)
    );
    Assert.Equal(
      Stage1,
      CollectibleBehaviorWorkedStepShape.ShapeOf(World, taken)
    );
  }

  // Fails when the behaviour is attached to a blank whose route names no shape, or left off one whose route does.
  [Fact]
  public void Attached_only_where_a_route_names_a_shape() {
    WorkedStepShapes.Attach(shared.World.Api);
    HashSet<string> expected =
    [
      .. ViceRoutes
        .All(World)
        .Where(r =>
          ViceRoutes.Sequence(r)!.Steps.Any(step => step.Shape != null)
        )
        .Select(r => r.Piece.Code.ToString()),
    ];

    HashSet<string> carrying =
    [
      .. World
        .Items.Where(i =>
          i?.Code != null
          && i.GetCollectibleBehavior<CollectibleBehaviorWorkedStepShape>(false)
            != null
        )
        .Select(i => i.Code.ToString()),
    ];

    Assert.Contains(LatheSaddleCast, expected);
    Assert.Contains(Slide, expected);
    Assert.Equal(expected.Order(), carrying.Order());
    Assert.Equal(0, WorkedStepShapes.Attach(shared.World.Api));
  }

  // Fails when the mesh key ignores the stage: a display would draw the first mesh it cached for the blank at every
  // stage.
  [Fact]
  public void Mesh_source_key_follows_the_stage() {
    WorkedStepShapes.Attach(shared.World.Api);
    IContainedMeshSource source = World
      .GetItem(new AssetLocation(LatheSaddleCast))
      .GetCollectibleBehavior<CollectibleBehaviorWorkedStepShape>(false)!;

    string[] keys =
    [
      .. new[] { 0, 1, 2 }.Select(reached =>
        source.GetMeshCacheKey(new DummySlot(Stack(LatheSaddleCast, reached)))
      ),
    ];

    Assert.Equal(3, keys.Distinct().Count());
    Assert.Contains(Stage2, keys[2]);
  }

  // Fails when the bench reads the stage off the step being worked: the first scrape would already show the second
  // stage, and the seated blank would show a stage before any cut.
  [Fact]
  public void Seated_piece_draws_the_stage_reached() {
    var bench = new WorkbenchViceTests(shared);
    WorkbenchViceTests.Placed p = bench.Bench();
    bench.Seat(p, bench.Stack(LatheSaddleCast));
    Assert.Null(p.Bench.StageShape());

    bench.Work(p, "iiex:scraper-iron", null, 2.2f);
    Assert.Equal(Stage1, p.Bench.StageShape());

    bench.Work(p, "iiex:file-iron", null, 2.2f);
    Assert.Equal(Stage2, p.Bench.StageShape());
  }

  // Fails when the piece is placed by the stage mesh and not the blank's: it would sit differently on the top at
  // every stage as metal comes off.
  [Fact]
  public void Piece_keeps_its_place_as_it_is_cut() {
    TestWorld world = shared.World;
    var staged = new List<string>();
    StubMeshes(world.ClientApi, staged, 1f);
    var bench = new WorkbenchViceTests(shared);
    WorkbenchViceTests.Placed p = bench.Bench(new BlockPos(6, 1, 6));
    bench.Seat(p, bench.Stack(LatheSaddleCast));
    ClientTwin twin = ClientTwin.Stand(world, p.Bench)[0];
    RccFake.Complete(twin.Twin);
    p.Bench.MarkDirty();
    Assert.True(twin.Sync());
    float[] fresh = Matrix(twin);

    bench.Work(p, "iiex:scraper-iron", null, 2.2f);
    Assert.True(twin.Sync());
    float[] scraped = Matrix(twin);

    Assert.Equal(["workedstep " + Stage1], staged);
    Assert.Equal(fresh, scraped);
  }

  // Fails when the finished piece still on the bench is placed by its own frame and not the blank's: the item's
  // mesh is smaller than the casting's here, so it would jump at the last step.
  [Fact]
  public void Finished_piece_keeps_the_place_of_the_last_stage() {
    TestWorld world = shared.World;
    StubMeshes(world.ClientApi, [], 0.6f);
    var bench = new WorkbenchViceTests(shared);
    WorkbenchViceTests.Placed p = bench.Bench(new BlockPos(12, 1, 12));
    bench.Seat(p, bench.Stack(LatheSaddleCast));
    ClientTwin twin = ClientTwin.Stand(world, p.Bench)[0];
    RccFake.Complete(twin.Twin);
    p.Bench.MarkDirty();
    Assert.True(twin.Sync());
    float[] fresh = Matrix(twin);

    bench.Work(p, "iiex:scraper-iron", null, 2.2f);
    bench.Work(p, "iiex:file-iron", null, 2.2f);
    bench.Work(p, "iiex:file-iron", null, 2.2f);
    Assert.True(twin.Sync());
    float[] laststage = Matrix(twin);

    bench.Work(p, "iiex:calipers-iron", null, 1.2f);
    Assert.True(p.Bench.PieceInVice);
    Assert.True(twin.Sync());
    float[] finished = Matrix(twin);

    Assert.Equal(fresh, laststage);
    Assert.Equal(laststage, finished);
  }

  // The tessellator is faked: every item meshes as a cube of its own edge, the lathe saddle casting as one of edge
  // 1 and the finished item as one of edge itemEdge; each stage shape meshes as a cube of edge 0.5 and is listed.
  private static void StubMeshes(
    ICoreClientAPI capi,
    List<string> staged,
    float itemEdge
  ) {
    BenchItemMesher.Forget(capi);
    capi.Tesselator.When(x =>
        x.TesselateItem(
          Arg.Any<Item>(),
          out Arg.Any<MeshData>(),
          Arg.Any<ITexPositionSource>()
        )
      )
      .Do(ci =>
        ci[1] = Cube(ci.Arg<Item>().Code.Path == "lathe-saddle" ? itemEdge : 1f)
      );
    var asset = Substitute.For<IAsset>();
    asset
      .ToObject<Shape>(Arg.Any<Newtonsoft.Json.JsonSerializerSettings>())
      .Returns(new Shape { Elements = [] });
    capi.Assets.TryGet(
        Arg.Is<AssetLocation>(l => l.Path.StartsWith("shapes/item/")),
        Arg.Any<bool>()
      )
      .Returns(asset);
    capi.Tesselator.When(x =>
        x.TesselateShape(
          Arg.Any<string>(),
          Arg.Any<Shape>(),
          out Arg.Any<MeshData>(),
          Arg.Any<ITexPositionSource>()
        )
      )
      .Do(ci => {
        staged.Add(ci.Arg<string>());
        ci[2] = Cube(0.5f);
      });
  }

  private static MeshData Cube(float edge) {
    var mesh = new MeshData(2, 2) { VerticesCount = 2 };
    mesh.xyz = [0f, 0f, 0f, edge, edge, edge];
    return mesh;
  }

  // The piece is drawn first; the chips it sheds come after.
  private static float[] Matrix(ClientTwin twin) {
    var pool = Substitute.For<ITerrainMeshPool>();
    twin.Twin.OnTesselation(pool, Substitute.For<ITesselatorAPI>());
    return pool.ReceivedCalls()
      .Where(c => c.GetMethodInfo().Name == nameof(pool.AddMeshData))
      .Select(c => c.GetArguments().OfType<float[]>().Single())
      .First();
  }
}
