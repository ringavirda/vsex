using System;
using System.IO;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A roll set the stand's shape has no rolls for is drawn from its own shape or block mesh at the seat.</summary>
[Collection(SharedIiex.Name)]
public class ForeignRollSetDrawTests {
  private const string Vee = """
    { "rollset": { "schema": 1, "family": "vee", "accepts": [ "bloom" ], "barrelWidth": 24,
      "rollRadius": 3.7, "minTorque": 0.3 } }
    """;

  private static JobRegistry Jobs(string? machine = null) {
    var registry = new JobRegistry();
    registry.DefineSchema(new RollingWork());
    string file = Path.Combine(
      RepoPaths.Assets("iiex"),
      "config",
      "jobmachines",
      "rollingmill.json"
    );
    Assert.Empty(
      JobLoader.Load(
        [
          (
            "iiex:config/jobmachines/rollingmill.json",
            machine ?? File.ReadAllText(file)
          ),
        ],
        [],
        out _,
        registry
      )
    );
    return registry;
  }

  private static Item VeeItem(TestWorld world) {
    Item item = world.RegisterItem("test:rollset-vee");
    item.Attributes = new JsonObject(JToken.Parse(Vee));
    item.Shape = new CompositeShape {
      Base = new AssetLocation("iiex:item/rollers-grooved"),
    };
    return item;
  }

  private static (
    TestWorld World,
    BlockEntityRollingMill Mill,
    ClientTwin Twin,
    BlockEntityRollingMill Client
  ) Stand(System.Func<TestWorld, ItemStack> set, float turn = 0f) {
    (TestWorld world, BlockEntityRollingMill mill, _, _) =
      RollingMillSenseTests.Stand("we", 0, 1, true);
    world.ClientTesselates = true;
    mill.Block.Shape = new CompositeShape {
      Base = new AssetLocation("iiex:forming/rollingmill"),
      rotateY = turn,
    };
    Assert.True(mill.TryFitRollSet(set(world), out _));
    ClientTwin twin = ClientTwin.Stand(world, mill)[0];
    var client = (BlockEntityRollingMill)twin.Twin;
    ReflectionHelpers.SetProperty(client, "Jobs", Jobs());
    return (world, mill, twin, client);
  }

  private static Vec3d Middle(MeshData mesh) {
    var min = new Vec3d(double.MaxValue, double.MaxValue, double.MaxValue);
    var max = new Vec3d(double.MinValue, double.MinValue, double.MinValue);
    for (int i = 0; i < mesh.VerticesCount; i++) {
      double x = mesh.xyz[i * 3];
      double y = mesh.xyz[i * 3 + 1];
      double z = mesh.xyz[i * 3 + 2];
      min.Set(Math.Min(min.X, x), Math.Min(min.Y, y), Math.Min(min.Z, z));
      max.Set(Math.Max(max.X, x), Math.Max(max.Y, y), Math.Max(max.Z, z));
    }
    return new Vec3d(
      (min.X + max.X) / 2,
      (min.Y + max.Y) / 2,
      (min.Z + max.Z) / 2
    );
  }

  private static void At(double x, double y, double z, DrawnCell cell) {
    // The set is pooled before the stand's own mesh.
    Assert.Equal(2, cell.Meshes.Count);
    Vec3d middle = Middle(cell.Meshes[0].Mesh);
    Assert.Equal(x, middle.X, 3);
    Assert.Equal(y, middle.Y, 3);
    Assert.Equal(z, middle.Z, 3);
  }

  private static Vec3d Extent(MeshData mesh) {
    var min = new Vec3d(double.MaxValue, double.MaxValue, double.MaxValue);
    var max = new Vec3d(double.MinValue, double.MinValue, double.MinValue);
    for (int i = 0; i < mesh.VerticesCount; i++) {
      double x = mesh.xyz[i * 3];
      double y = mesh.xyz[i * 3 + 1];
      double z = mesh.xyz[i * 3 + 2];
      min.Set(Math.Min(min.X, x), Math.Min(min.Y, y), Math.Min(min.Z, z));
      max.Set(Math.Max(max.X, x), Math.Max(max.Y, y), Math.Max(max.Z, z));
    }
    return max.SubCopy(min.X, min.Y, min.Z);
  }

  // Fails when a set authored standing is left standing in the stand.
  [Fact]
  public void A_foreign_sets_barrels_lie_across_the_stand() {
    var (_, _, twin, _) = Stand(w => new ItemStack(VeeItem(w)));

    Vec3d extent = Extent(DrawnCell.Of(twin).Meshes[0].Mesh);

    Assert.True(extent.X > 2 * extent.Y, $"{extent.X} by {extent.Y}");
  }

  // Fails when the fallback answers nothing, the mesh is not turned with the block, or unfitting leaves it drawn.
  [Theory]
  [InlineData(0f, 0.25, 0.75, 0.5)]
  [InlineData(90f, 0.5, 0.75, 0.75)]
  public void A_foreign_set_is_drawn_at_the_seat_until_it_is_taken_out(
    float turn,
    double x,
    double y,
    double z
  ) {
    var (world, mill, twin, client) = Stand(
      w => new ItemStack(VeeItem(w)),
      turn
    );

    At(x, y, z, DrawnCell.Of(twin));
    Assert.Equal(RollingMillLayout.StandElements, client.DrawnElements());

    Assert.True(mill.TryFitRollSet(null, out _));
    // Takes the mark the server entity's own change leaves, so the one read below is the twin's.
    DrawnCell.Of(twin);
    Assert.True(twin.Sync());
    DrawnCell bare = DrawnCell.Of(twin);
    Assert.True(bare.RedrawMarked);
    Assert.Single(bare.Meshes);
  }

  // Fails when a block set takes the item's way, or the block's cached default mesh is moved in place.
  [Fact]
  public void A_block_set_is_drawn_from_a_copy_of_its_default_mesh() {
    Block? block = null;
    var (world, _, twin, _) = Stand(w => {
      block = TestBlocks.Configure(new Block(), "test:rollblock", 7);
      block.Attributes = new JsonObject(JToken.Parse(Vee));
      w.Register(block);
      return new ItemStack(block);
    });
    var cached = new MeshData(4, 6);
    cached.AddVertexSkipTex(0f, 0f, 0f);
    cached.AddVertexSkipTex(0.5f, 0.5f, 0.5f);
    ((ICoreClientAPI)twin.Twin.Api)
      .TesselatorManager.GetDefaultBlockMesh(block!)
      .Returns(cached);

    At(0.25, 0.75, 0.5, DrawnCell.Of(twin));
    Assert.Equal(0.5f, cached.xyz[3]);
  }

  // Fails when a set with no mesh is pooled or breaks the stand's draw.
  [Fact]
  public void A_block_set_without_a_default_mesh_draws_the_stand_alone() {
    var (_, _, twin, _) = Stand(w => {
      Block block = TestBlocks.Configure(new Block(), "test:rollblock", 7);
      block.Attributes = new JsonObject(JToken.Parse(Vee));
      w.Register(block);
      return new ItemStack(block);
    });

    DrawnCell cell = DrawnCell.Of(twin);
    Assert.Null(cell.Threw);
    Assert.Single(cell.Meshes);
  }

  // Fails when a machine file without the seat, or a seat without an origin, still answers a set to draw.
  [Theory]
  [InlineData("""{ "rolls": {} }""")]
  [InlineData("{}")]
  public void A_machine_file_without_the_seats_origin_draws_no_foreign_set(
    string seats
  ) {
    var (_, _, _, client) = Stand(w => new ItemStack(VeeItem(w)));
    JObject machine = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "config",
          "jobmachines",
          "rollingmill.json"
        )
      )
    );
    Assert.NotNull(client.SeatedRolls);
    machine["seats"] = JToken.Parse(seats);

    ReflectionHelpers.SetProperty(client, "Jobs", Jobs(machine.ToString()));

    Assert.Null(client.SeatedRolls);
  }

  private static readonly string[] Standing =
  [
    "Supports/*",
    "ShaftHousings/*",
    "MainShafts/LiftUp/*",
    "MainShafts/ShaftDown/Shaft03/*",
    "MainShafts/ShaftDown/Shaft03Seat/*",
    "MainShafts/ShaftDown/Shaft14/*",
    "MainShafts/ShaftDown/Shaft14Seat/*",
    "MainShafts/ShaftDown/Shaft25/*",
    "MainShafts/ShaftDown/Shaft25Seat/*",
    "MainShafts/ShaftDown/Shaft36/*",
    "MainShafts/ShaftDown/Shaft36Seat/*",
    "MainShafts/ShaftDown/Shaft47/*",
    "MainShafts/ShaftDown/Shaft47Seat/*",
    "MainShafts/ShaftDown/Hub1/*",
    "MainShafts/ShaftDown/Shaft13/*",
    "MainShafts/ShaftDown/CoreDownW/*",
    "MainShafts/ShaftDown/Shaft9/*",
    "MainShafts/ShaftDown/Shaft9Bare/*",
    "MainShafts/ShaftDown/Shaft9Out/*",
    "MainShafts/ShaftDown/NeckDown/*",
    "MainShafts/ShaftDown/NeckDownBare/*",
    "MainShafts/ShaftDown/NeckDownW/*",
    "MainShafts/ShaftDown/BoxADown/*",
    "MainShafts/ShaftDown/SpindleDown/*",
    "MainShafts/ShaftDown/BoxBDown/*",
    "MainShafts/ShaftDown/CouplingEStub/Shaft2/*",
    "MainShafts/ShaftDown/CouplingEStub/Chamfer1/*",
    "MainShafts/ShaftDown/CouplingEStub/Chamfer2/*",
    "MainShafts/ShaftDown/CouplingEStub/Chamfer3/*",
    "MainShafts/ShaftDown/CouplingEStub/Chamfer4/*",
    "MainShafts/ShaftDown/CouplingEStub/CouplingELipN/*",
    "MainShafts/ShaftDown/CouplingEStub/CouplingELipS/*",
    "MainShafts/ShaftDown/CouplingEStub/CouplingEJoint/*",
    "MainShafts/ShaftDown/CouplingWStub/Shaft2/*",
    "MainShafts/ShaftDown/CouplingWStub/Chamfer1/*",
    "MainShafts/ShaftDown/CouplingWStub/Chamfer2/*",
    "MainShafts/ShaftDown/CouplingWStub/Chamfer3/*",
    "MainShafts/ShaftDown/CouplingWStub/Chamfer4/*",
    "MainShafts/ShaftDown/CouplingWStub/CouplingWLipN/*",
    "MainShafts/ShaftDown/CouplingWStub/CouplingWLipS/*",
    "MainShafts/ShaftDown/CouplingWStub/CouplingWJoint/*",
    "MainShafts/PinionUp/*",
    "MainShafts/SpindleUp/*",
    "InputTables/*",
  ];

  public static TheoryData<string, bool, string[]> Shipped() =>
    new()
    {
      {
        "flat",
        false,
        [
          "RollersFlat/FlatDown/*",
          "RollersFlat/LiftFlat/*",
          "RollersFlat/Scraper15/*",
          "RollersFlat/Scraper10/*",
          "RollersFlat/Scraper05/*",
          "RollersFlat/Scraper025/*",
        ]
      },
      {
        "flat",
        true,
        [
          "RollersFlat/FlatDown/*",
          "RollersFlat/LiftFlat/*",
          "RollersFlat/Scraper15FeedSouth/*",
          "RollersFlat/Scraper10FeedSouth/*",
          "RollersFlat/Scraper05FeedSouth/*",
          "RollersFlat/Scraper025FeedSouth/*",
        ]
      },
      {
        "grooved",
        false,
        [
          "RollersGrooved/GroovedDown/*",
          "RollersGrooved/LiftGrooved/*",
          "RollersGrooved/Guard20/*",
          "RollersGrooved/Guard15/*",
          "RollersGrooved/Guard10/*",
          "RollersGrooved/Guard05/*",
          "RollersGrooved/Guard025/*",
          "RollersGrooved/GuardOval/*",
          "RollersGrooved/GuardRound/*",
          "RollersGrooved/GuardBar1/*",
          "RollersGrooved/GuardBar2/*",
          "RollersGrooved/GuardBar3/*",
          "RollersGrooved/GuardBar4/*",
          "RollersGrooved/GuardBar5/*",
          "RollersGrooved/GuardBar6/*",
          "RollersGrooved/GuardBar7/*",
          "RollersGrooved/GuardBar8/*",
          "RollersGrooved/GuideFrame/*",
        ]
      },
      {
        "grooved",
        true,
        [
          "RollersGrooved/GroovedDown/*",
          "RollersGrooved/LiftGrooved/*",
          "RollersGrooved/Guard20FeedSouth/*",
          "RollersGrooved/Guard15FeedSouth/*",
          "RollersGrooved/Guard10FeedSouth/*",
          "RollersGrooved/Guard05FeedSouth/*",
          "RollersGrooved/Guard025FeedSouth/*",
          "RollersGrooved/GuardOvalFeedSouth/*",
          "RollersGrooved/GuardRoundFeedSouth/*",
          "RollersGrooved/GuardBar1FeedSouth/*",
          "RollersGrooved/GuardBar2FeedSouth/*",
          "RollersGrooved/GuardBar3FeedSouth/*",
          "RollersGrooved/GuardBar4FeedSouth/*",
          "RollersGrooved/GuardBar5FeedSouth/*",
          "RollersGrooved/GuardBar6FeedSouth/*",
          "RollersGrooved/GuardBar7FeedSouth/*",
          "RollersGrooved/GuardBar8FeedSouth/*",
          "RollersGrooved/GuideFrameFeedSouth/*",
        ]
      },
      {
        "flatwide",
        false,
        [
          "RollersFlatWide20/FlatDown2/*",
          "RollersFlatWide20/LiftWide/*",
          "RollersFlatWide20/Scraper20/*",
          "RollersFlatWide20/Scraper20E/*",
          "RollersFlatWide20/ApronWide/*",
          "RollersFlatWide20/FrictionRoller1/*",
          "RollersFlatWide20/FrictionRoller2/*",
        ]
      },
      {
        "flatwide",
        true,
        [
          "RollersFlatWide20/FlatDown2/*",
          "RollersFlatWide20/LiftWide/*",
          "RollersFlatWide20/Scraper20FeedSouth/*",
          "RollersFlatWide20/Scraper20EFeedSouth/*",
          "RollersFlatWide20/ApronWideFeedSouth/*",
          "RollersFlatWide20/FrictionRoller1FeedSouth/*",
          "RollersFlatWide20/FrictionRoller2FeedSouth/*",
        ]
      },
    };

  // Fails when a shipped set's selection changes, or one is drawn from its item as well.
  [Theory]
  [MemberData(nameof(Shipped))]
  public void A_shipped_set_draws_its_recorded_elements_and_no_item(
    string type,
    bool far,
    string[] set
  ) {
    var (_, _, _, client) = Stand(w => RollingMillGapTests.RollSet(w, type));
    ReflectionHelpers.SetField(client, "_fitFar", far);

    Assert.Equal([.. Standing, .. set], client.DrawnElements());
    Assert.Null(client.SeatedRolls);
  }
}
