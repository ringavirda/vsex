using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Motion;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using IronIndustryExpanded.Recipes.Grid;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The vanilla take-off: the load its vanilla face puts on the iron run through the principal, the face's axis
/// from the placed orientation, the iron cell's membership of the run, and the one-way line in its block info.</summary>
public class TakeoffTests {
  private static readonly BlockPos Principal = new(0, 0, 0);
  private static readonly BlockPos Face = new(0, 1, 0);

  private static BlockTakeoff TakeoffBlock() =>
    TestBlocks.Configure(
      new BlockTakeoff(),
      "iiex:mpenergy-takeoff-n",
      710,
      ("type", "takeoff"),
      ("side", "n")
    );

  // A take-off on its principal with its vanilla face above it, the link on a vanilla network that has asked for
  // `given` vanilla torque units from it; built unless `built` is false.
  private static (
    TestWorld World,
    BlockEntityTakeoff Takeoff,
    BEBehaviorTakeoffPort Link
  ) Scene(float given, bool built = true) {
    var world = new TestWorld();
    var takeoff = new BlockEntityTakeoff();
    BlockTakeoff block = TakeoffBlock();
    block.BlockEntityBehaviors =
    [
      new BlockEntityBehaviorType { Name = "ExRightClickConstructable" },
    ];
    world.Place(Principal, block, takeoff);
    var host = new BlockEntityStructureFiller { Principal = Principal };
    var link = MechPower.Attach(
      host,
      new BEBehaviorTakeoffPort(host),
      MechPower.Network(speed: 0.1f, resistance: 0.3f)
    );
    world.Place(
      Face,
      TestBlocks.Configure(new Block(), "iiex:takeoffface", 711),
      host
    );
    link.Api = world.Api;
    world.Initialize(takeoff);
    ReflectionHelpers.SetField(link, "_given", given);
    if (built)
      RccFake.Complete(takeoff);
    return (world, takeoff, link);
  }

  // Fails when the principal does not forward the iron node's load to the link on the vanilla cell: 0.6 units of
  // vanilla torque are 0.6 x 7000 / 3 = 1400 N*m at the main, and the run then turns free.
  [Fact]
  public void The_principal_carries_the_links_load_to_the_iron_run() {
    var (world, takeoff, link) = Scene(given: 0.6f);
    using (world) {
      Assert.Same(link, takeoff.Link);

      Assert.Equal(1400f, takeoff.LoadTorque(2.24f), 1f);
    }
  }

  // Fails when a take-off short of its last stage loads the run: its frame then drags the shafts before the wheel
  // is on, at stage 0 or at the stage before the last.
  [Theory]
  [InlineData(0)]
  [InlineData(6)]
  public void A_take_off_short_of_its_last_stage_loads_nothing(int stage) {
    var (world, takeoff, _) = Scene(given: 0.6f, built: false);
    using (world) {
      RccFake.Complete(takeoff);
      var construction = (ExRightClickConstruction)
        ReflectionHelpers.GetField(
          takeoff.GetBehavior<ExRightClickConstructable>()!,
          "rcc"
        )!;
      construction.Stages =
      [
        .. Enumerable.Repeat(new ExConstructionStage(), 8),
      ];
      construction.CurrentCompletedStage = stage;

      Assert.Equal(0f, takeoff.LoadTorque(2.24f));
    }
  }

  // Fails when the face keeps the link's default north-south axis: a placed take-off then meets its vanilla axles on
  // the wrong faces.
  [Theory]
  [InlineData("east", "west")]
  [InlineData("north", "south")]
  public void The_face_takes_its_axis_from_the_connector_face(
    string face,
    string opposite
  ) {
    var host = new BlockEntityStructureFiller();
    var link = new BEBehaviorTakeoffPort(host);
    BlockFacing connector = BlockFacing.FromCode(face)!;

    link.ConfigureFromFiller(Principal, connector, null);
    link.SetOrientations();

    Assert.Equal(connector, link.OutFacingForNetworkDiscovery);
    Assert.Equal(
      [connector, BlockFacing.FromCode(opposite)],
      (BlockFacing[])ReflectionHelpers.GetField(link, "_facings")!
    );
    Assert.Equal(BEBehaviorMpTakeoff.DefaultRatio, link.Ratio);
  }

  // Fails when the declared ratio is not read: the face then holds the default 3 whatever the block says.
  [Fact]
  public void The_face_reads_the_declared_ratio_and_rating() {
    var host = new BlockEntityStructureFiller();
    var link = new BEBehaviorTakeoffPort(host);
    var props = new Vintagestory.API.Datastructures.JsonObject(
      Newtonsoft.Json.Linq.JToken.Parse("{\"ratio\":2.5,\"ratedNm\":1000}")
    );

    link.ConfigureFromFiller(Principal, BlockFacing.EAST, props);

    Assert.Equal(2.5f, link.Ratio);
    Assert.Equal(1000f, link.RatedNm);
  }

  // Fails when the iron cell joins the run before the main length is fitted: the two shafts then read as one through
  // a block with no shaft in it.
  [Theory]
  [InlineData(false, true)]
  [InlineData(true, false)]
  public void The_iron_cell_joins_the_run_once_the_main_is_fitted(
    bool built,
    bool broken
  ) {
    var (world, _, _) = Scene(given: 0f, built);
    using (world) {
      var cell = new BlockEntityStructureFiller { Principal = Principal };
      var run = new BEBehaviorTakeoffRun(cell);

      Assert.Equal(
        broken,
        run.IsConnectionBroken(world.Accessor, new BlockPos(-1, 1, 0))
      );
    }
  }

  // Fails when the one-way sentence returns to the block info, built or not.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_take_off_prints_no_one_way_sentence(bool built) {
    var (world, takeoff, _) = Scene(given: 0f, built);
    using (world) {
      var dsc = new StringBuilder();

      takeoff.GetBlockInfo(null!, dsc);

      Assert.DoesNotContain("takeoff-info-oneway", dsc.ToString());
    }
  }

  private sealed class TakesEveryClick(Block block) : BlockBehavior(block) {
    public override bool OnBlockInteractStart(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel,
      ref EnumHandling handling
    ) {
      handling = EnumHandling.PreventDefault;
      return true;
    }
  }

  // Fails when a built take-off lets its construction take an empty-hand click, or an unbuilt one stops passing
  // clicks to its construction.
  [Theory]
  [InlineData(true, false)]
  [InlineData(false, true)]
  public void A_built_take_off_takes_no_click_and_a_frame_passes_it_to_its_construction(
    bool built,
    bool taken
  ) {
    var (world, takeoff, _) = Scene(given: 0f, built);
    using (world) {
      var block = (BlockTakeoff)takeoff.Block;
      var click = new TakesEveryClick(block);
      block.BlockBehaviors = [click];
      block.CollectibleBehaviors = [click];

      bool result = block.OnBlockInteractStart(
        world.World,
        world.Player().Player,
        new BlockSelection {
          Position = Principal.Copy(),
          Face = BlockFacing.UP,
        }
      );

      Assert.Equal(taken, result);
    }
  }

  // Fails when the principal's block info leaves out the link's lines: the torque taken never reaches the player,
  // as the filler hands the info request to the principal alone.
  [Fact]
  public void A_built_take_off_shows_the_links_torque_taken() {
    var (world, takeoff, link) = Scene(given: 0.6f);
    using (world) {
      var dsc = new StringBuilder();

      takeoff.GetBlockInfo(null!, dsc);

      Assert.Contains("mp-takeoff-info-taken", dsc.ToString());
    }
  }

  // Fails when the wheel stage pays another casting for its sockets or another count: the bench no longer works the
  // coupling box, so two cast boxes stand in the two ends of the wheel's shaft.
  [Fact]
  public void Takeoff_pays_cast_coupling_boxes_for_its_sockets() {
    var stage = (JArray)
      DefinitionStages.Of(BlockTakeoff.Definitions("iiex").Single())[4][
        "requireStacks"
      ]!;

    JToken socket = stage.Single(r =>
      ((string)r["code"]!).Contains("coupling")
    );

    Assert.Equal("iiex:castcouplingbox", (string)socket["code"]!);
    Assert.Equal(2, (int)socket["quantity"]!);
  }

  // Fails when the bench recipe that places the take-off's first stage takes other than two sole plates, the
  // frame's two standards standing on two.
  [Fact]
  public void The_bench_recipe_takes_two_sole_plates() {
    JToken recipe = EnergyRecipeDefinitions
      .Definitions("iiex")
      .SelectMany(d => (JArray)d.ToJson())
      .Single(r => (string?)r["output"]?["code"] == "iiex:mpenergy-takeoff-n");

    Assert.Equal(
      "iiex:castsoleplate-full",
      (string?)recipe["ingredients"]!["S"]!["code"]
    );
    Assert.Equal(2, (int?)recipe["ingredients"]!["S"]!["quantity"]);
  }

  private static (TestWorld World, ClientTwin Twin, Block Other) StoodTwin() {
    var world = new TestWorld { ClientTesselates = true };
    world
      .ClientApi.Render.UploadMultiTextureMesh(Arg.Any<MeshData>())
      .Returns(_ => new MultiTextureMeshRef([], []));
    world.RegisterClasses(
      typeof(IronIndustryExpandedModSystem).Assembly,
      typeof(BEBehaviorClipActions).Assembly
    );
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    world.Log.Expect(EnumLogType.Warning, "Block or Collectible behavior");
    ExBlockDef def = BlockTakeoff.Definitions("iiex").Single();
    var codes = DefinitionCodes.Expand(def).ToArray();
    Block block = world.DefineBlock(def, codes[0]);
    Block other = world.DefineBlock(def, codes[2]);
    var pos = new BlockPos(64, 64, 64);
    world.Accessor.SetBlock(block.Id, pos);
    var takeoff = (BlockEntityTakeoff)world.GetBlockEntity(pos)!;
    RccFake.Complete(takeoff);
    ClientTwin twin = ClientTwin.Stand(world, takeoff)[0];
    RccFake.Complete(twin.Twin);
    twin.Twin.GetBehavior<BEBehaviorMotion>()!.Refresh();
    return (world, twin, other);
  }

  // The parts drawn once the chunk has been given the still body.
  private static MotionPart[] Drawn(TestWorld world, ClientTwin twin) {
    BEBehaviorMotion motion = twin.Twin.GetBehavior<BEBehaviorMotion>()!;
    motion.OnTesselation(
      Substitute.For<ITerrainMeshPool>(),
      world.DrawTesselator
    );
    MotionRenderer
      .For(world.ClientApi)
      .OnRenderFrame(0f, EnumRenderStage.Before);
    return [.. motion.Parts];
  }

  // Vertices of the two shafts and all they carry as the built take-off's stage selects them, the named elements
  // left out.
  private static int ShaftVertices(
    TestWorld world,
    BlockEntity takeoff,
    string[] hidden
  ) {
    Shape shape = JsonConvert.DeserializeObject<Shape>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "mpenergy",
          "takeoff.json"
        )
      )
    )!;
    foreach (string name in hidden)
      Assert.True(shape.RemoveElementByName(name), name);
    shape.Elements =
    [
      .. shape.Elements.Where(e => e.Name is "MainShaft" or "WheelShaft"),
    ];
    world.DrawTesselator.TesselateShape(
      new TesselationMetaData {
        SelectiveElements = takeoff
          .GetBehavior<ExRightClickConstructable>()!
          .shape?.SelectiveElements,
        TexSource = world.DrawTesselator.GetTextureSource(takeoff.Block),
      },
      shape,
      out MeshData mesh
    );
    return mesh.VerticesCount;
  }

  // Fails when a lip the shaft cell's coupling draws is drawn by the block too.
  [Fact]
  public void The_drawn_shafts_leave_out_the_hidden_lips() {
    var (world, twin, _) = StoodTwin();
    using (world) {
      string[] hidden = BlockTakeoff.HiddenLips(twin.Twin.Block);

      int drawn = Drawn(world, twin).Sum(p => p.Mesh.VerticesCount);

      int without = ShaftVertices(world, twin.Twin, hidden);
      Assert.True(without < ShaftVertices(world, twin.Twin, []), "lips drawn");
      Assert.Equal(without, drawn);
    }
  }

  // Fails when a same-block exchange makes the parts anew.
  [Fact]
  public void A_same_block_exchange_keeps_the_drawn_parts() {
    var (world, twin, _) = StoodTwin();
    using (world) {
      MotionPart[] before = Drawn(world, twin);
      Assert.NotEmpty(before);

      twin.Twin.OnExchanged(twin.Twin.Block);

      Assert.Equal(before, Drawn(world, twin));
    }
  }

  // Fails when an exchange to another facing leaves the drawn parts as they were.
  [Fact]
  public void An_exchange_to_another_facing_redraws_the_parts() {
    var (world, twin, other) = StoodTwin();
    using (world) {
      MotionPart[] before = Drawn(world, twin);
      Assert.NotEqual(
        BlockTakeoff.HiddenLips(twin.Twin.Block),
        BlockTakeoff.HiddenLips(other)
      );

      twin.Twin.OnExchanged(other);
      MotionPart[] after = Drawn(world, twin);

      Assert.NotEmpty(after);
      Assert.Empty(before.Intersect(after));
    }
  }
}
