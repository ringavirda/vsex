using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Bills;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using IronIndustryExpanded.Text;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Roll sets and stock forms of another mod's domain, read by the mill, its text and its bills.</summary>
[Collection(SharedIiex.Name)]
public class RollSetsTests {
  private const string Cross = "foreign:rollset-cross";

  private static Item Register(TestWorld world, string code, string json = "{}") {
    Item item = world.RegisterItem(code);
    item.Attributes = new JsonObject(JToken.Parse(json));
    return item;
  }

  private static Item Set(TestWorld world, string code, string family) =>
    Register(
      world,
      code,
      $$"""
      { "rollset": {
          "family": "{{family}}",
          "accepts": [ "bloom", "pile4" ],
          "barrelWidth": 24.0,
          "rollRadius": 3.7 } }
      """
    );

  private static ProcessRouteRegistry Routes(string family, string set) {
    var registry = new ProcessRouteRegistry();
    Assert.True(
      ProcessRoute.TryParse(
        new JsonObject(
          JToken.Parse(
            $$"""
            { "family": "{{family}}",
              "stages": [
                { "thickness": 1.5, "acceptedBy": [ "{{set}}" ] },
                { "thickness": 1.0, "acceptedBy": [ "{{set}}" ],
                  "code": "foreign:crossbar", "generate": false }
              ] }
            """
          )
        ),
        out ProcessRoute? route,
        out string? error
      ),
      error
    );
    Assert.Empty(registry.Contribute(route!));
    return registry;
  }

  // The mill's jobs as a load derives them from these routes, in a registry of their own.
  private static JobRegistry MillJobs(
    TestWorld world,
    ProcessRouteRegistry routes
  ) {
    var jobs = new JobRegistry();
    jobs.DefineSchema(new RollingWork());
    var mill = new JobMachine(
      "iiex:rollingmill",
      "mill",
      "roll",
      ["iiex:forming-rollingmill-*"],
      RollingWork.SchemaId,
      "mill",
      new Dictionary<string, JobSeat>(),
      []
    );
    Assert.Null(jobs.DefineMachine(mill));
    Assert.Empty(jobs.Contribute(RollingJobs.Of(world.World, mill, routes)));
    return jobs;
  }

  // A world with iiex's flat set and a fourth set of a new family.
  private static TestWorld Forming() {
    var world = new TestWorld();
    Set(world, "iiex:rollset-flat", "flat");
    Set(world, Cross, "cross");
    Register(world, "foreign:crossbar");
    Register(world, "iiex:stock-bloom", """{ "stockForm": "bloom" }""");
    return world;
  }

  // Fails when two domains' sets of one family give two jobs, or the job takes the id of a foreign domain.
  [Fact]
  public void Two_domains_with_one_family_give_one_job_and_one_bill_edge() {
    var world = new TestWorld();
    Set(world, "foreign:rollset-flat", "flat");
    Set(world, "iiex:rollset-flat", "flat");
    Register(world, "foreign:crossbar");
    Register(world, "iiex:stock-bloom", """{ "stockForm": "bloom" }""");

    JobRegistry jobs = MillJobs(world, Routes("bloom", "flat"));

    Assert.Equal(["iiex:rollingmill/bloom-flat"], jobs.Jobs.Select(j => j.Id));
    Assert.Single(new JobBillSource(jobs).Edges(world.World));
  }

  private static ProcessWords Words() =>
    new(
      (key, args) => key + "(" + string.Join(";", args) + ")",
      code => code,
      _ => "",
      (_, _) => null
    );

  private static string[] Read(
    TestWorld world,
    ProcessRouteRegistry routes,
    WorkPiece piece
  ) {
    var stack = new ItemStack(world.RegisterItem("iiex:stock-read"));
    piece.ToStack(stack);
    var reader = new MillProgressReader(
      world.World,
      routes,
      new JobRegistry(),
      Words,
      _ => 1100f
    );
    Assert.True(reader.TryRead(stack, out ProgressState? state));
    return [.. state!.Lines];
  }

  // Fails when the sets are filtered to iiex's domain, a malformed one is listed, or the world's order is lost.
  [Fact]
  public void Every_collectible_with_a_roll_set_is_one_in_the_worlds_order() {
    TestWorld world = Forming();
    Register(world, "foreign:rollset-broken", """{ "rollset": {} }""");

    Assert.Equal(
      ["iiex:rollset-flat", Cross],
      RollSets.Of(world.World).Select(s => s.Code)
    );
    Assert.Equal("cross", RollSets.Of(world.World)[1].Spec.Family);
  }

  // Fails when the needed set is sought among the shipped ones alone.
  [Fact]
  public void The_mill_names_a_foreign_set_as_needed() {
    TestWorld world = Forming();
    var block = TestBlocks.Configure(
      new BlockRollingMill(),
      $"iiex:forming-rollingmill-{FormerOrientations.Mill("we")}",
      1,
      ("type", "rollingmill"),
      ("orientation", FormerOrientations.Mill("we"))
    );
    var mill = new BlockEntityRollingMill();
    world.Place(new BlockPos(0, 0, 0), block, mill);
    world.Attach(mill);
    ReflectionHelpers.SetProperty(mill, "Routes", Routes("bloom", "cross"));
    Assert.True(
      mill.TryFitRollSet(
        new ItemStack(
          world.World.GetItem(new AssetLocation("iiex:rollset-flat"))
        ),
        out _
      )
    );

    FeedPlan plan = mill.PlanFeed(WorkPiece.Fresh(Stock.Bloom));

    Assert.Equal(FeedPlanKind.WrongSet, plan.Kind);
    Assert.Equal("cross", plan.Needed);
  }

  // Fails when the routes are walked over the shipped sets, or a set is named by a built code.
  [Fact]
  public void A_foreign_set_with_a_route_is_listed_under_its_own_code() {
    TestWorld world = Forming();

    ProcessEdge[] edges =
    [
      .. new RouteTextSource(
        Routes("bloom", "cross"),
        MillJobs(world, Routes("bloom", "cross"))
      ).Edges(world.World),
    ];

    Assert.Equal(
      ["item:" + Cross],
      Assert.Single(edges, e => e.Action == null).Details[0].Args.Select(a => a)
    );
    Assert.Equal(
      "iiex:processtext-action-roll-cross",
      Assert.Single(edges, e => e.Action != null).Action
    );
  }

  // Fails when a laid pile or a worked piece looks its set up among the shipped ones.
  [Fact]
  public void A_piece_reads_the_foreign_set_that_works_it() {
    TestWorld world = Forming();

    string laid = string.Join(
      "\n",
      Read(world, Routes("pile4", "cross"), WorkPiece.Fresh(Stock.Pile4))
    );
    string worked = string.Join(
      "\n",
      Read(
        world,
        Routes("bloom", "cross"),
        WorkPiece.Fresh(Stock.Bloom) with {
          Family = "cross",
          Thickness = 1.5f,
        }
      )
    );

    Assert.Contains("iiex:processtext-set-cross()", laid);
    Assert.Contains("iiex:processtext-set-cross()", worked);
  }

  // Fails when two sets of one family each write the same line.
  [Fact]
  public void Two_sets_of_a_family_say_a_laid_pile_once() {
    TestWorld world = Forming();
    Set(world, "foreign:rollset-crosstwo", "cross");

    string[] lines = Read(
      world,
      Routes("pile4", "cross"),
      WorkPiece.Fresh(Stock.Pile4)
    );

    Assert.Single(lines, l => l.Contains("processtext-set-cross"));
  }

  // Fails when a route's stock item is built from the family name.
  [Fact]
  public void A_foreign_forms_route_starts_from_the_forms_item() {
    TestWorld world = Forming();
    Register(world, "foreign:bar");
    Stock.Register(
      new StockForm("foreignbar", 2f, 2f, 4f, 5f, 0f) { Item = "foreign:bar" }
    );
    ProcessRouteRegistry routes = Routes("foreignbar", "cross");
    Set(world, "foreign:rollset-bar", "cross").Attributes = new JsonObject(
      JToken.Parse(
        """
        { "rollset": { "family": "cross", "accepts": [ "foreignbar" ],
            "barrelWidth": 24.0, "rollRadius": 3.7 } }
        """
      )
    );
    try {
      ProcessRouteRegistry.Shared.Contribute(routes.Route("foreignbar")!);

      ProcessEdge[] text =
      [
        .. new RouteTextSource(routes, MillJobs(world, routes)).Edges(
          world.World
        ),
      ];
      BillEdge bill = Assert.Single(
        new JobBillSource(MillJobs(world, routes)).Edges(world.World),
        e => e.Output == "foreign:crossbar"
      );

      Assert.NotEmpty(text);
      Assert.All(text, e => Assert.Equal("foreign:bar", e.Input));
      Assert.Equal("foreign:bar", Assert.Single(bill.Inputs).Code);
    } finally {
      ProcessRouteSeeds.SeedIiexRoutes();
      Stock.Unregister("foreignbar");
    }
  }

  // Fails when a form that is no item still feeds a bill under a built code.
  [Fact]
  public void A_route_of_a_form_with_no_item_feeds_nothing() {
    TestWorld world = Forming();
    Stock.Register(new StockForm("noitem", 2f, 2f, 4f, 5f, 0f));
    ProcessRouteRegistry routes = Routes("noitem", "cross");
    try {
      ProcessRouteRegistry.Shared.Contribute(routes.Route("noitem")!);

      Assert.Empty(
        new RouteTextSource(routes, MillJobs(world, routes)).Edges(world.World)
      );
      Assert.DoesNotContain(
        new JobBillSource(MillJobs(world, routes)).Edges(world.World),
        e => e.Output == "foreign:crossbar"
      );
    } finally {
      ProcessRouteSeeds.SeedIiexRoutes();
      Stock.Unregister("noitem");
    }
  }
}
