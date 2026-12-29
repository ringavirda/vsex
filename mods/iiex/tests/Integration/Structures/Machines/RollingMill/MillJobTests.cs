using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Bills;
using ExpandedLib.Catalogues;
using ExpandedLib.Checks;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Testing;
using IronIndustryExpanded.Text;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The rolling mill's jobs: derived at load from the stock forms, their routes and the roll sets.</summary>
[Collection(SharedIiex.Name)]
public class MillJobTests(SharedIiex shared) {
  private const string Mill = "iiex:rollingmill";

  private static string Row(Job job) =>
    string.Join(
      " | ",
      job.Id,
      job.Piece.Code,
      job.Product.Code,
      (string?)job.Work!.Token![RollingWork.SetFamilyKey],
      (float)job.Work.Token[RollingWork.FromKey]!,
      (float)job.Work.Token[RollingWork.ToKey]!,
      (int)job.Work.Token[RollingWork.FeedsKey]!
    );

  // Fails when a world loads without the mill's jobs (mutant: RollingJobs.Contribute not registered).
  [Fact]
  public void The_loaded_game_holds_one_mill_job_a_form_and_set() {
    _ = shared.World;

    Assert.Equal(
      [
        "iiex:rollingmill/bloom-flat | iiex:stock-bloom | iiex:merchantbar | flat | 2 | 0.5 | 8",
        "iiex:rollingmill/bloom-flatwide | iiex:stock-bloom | iiex:platebar | flatwide | 2 | 0.25 | 10",
        "iiex:rollingmill/bloom-grooved | iiex:stock-bloom | iiex:squarebar | grooved | 2 | 1 | 4",
        "iiex:rollingmill/pile4-flatwide | iiex:stock-pile4 | game:metalplate-iron | flatwide | 2 | 1 | 4",
        "iiex:rollingmill/rodpile-grooved | iiex:stock-rodpile | game:rod-iron | grooved | 2 | 2 | 1",
      ],
      JobRegistry
        .Shared.JobsOf(Mill)
        .Select(Row)
        .Order(System.StringComparer.Ordinal)
    );
  }

  // Fails when the mill's jobs are missing as the game's process lines are read (mutant: RollingJobs.Contribute not
  // registered).
  [Fact]
  public void The_loaded_games_process_lines_name_the_mills_products() {
    _ = shared.World;

    Assert.Contains(
      ProcessText.Shared.EdgesFor("iiex:merchantbar"),
      e =>
        e.Process == IiexLang.ProcesstextRolled && e.Input == "iiex:stock-bloom"
    );
  }

  // Fails when a bill takes square bar from the mill before the shear (mutant: the mill's jobs billed in id order
  // among the others).
  [Fact]
  public void A_bill_takes_square_bar_from_the_shear_first() {
    Assert.Equal(
      "iiex:shear",
      Bill.Routes(shared.World.World, "iiex:squarebar")[0].Station
    );
  }

  // Fails when a saved ledger choice naming the mill by its block no longer names the job's edge (mutant: the mill
  // left out of SavedWays).
  [Fact]
  public void A_way_saved_by_the_mills_block_names_the_jobs_edge() {
    BillEdge edge = Assert.Single(
      new JobBillSource().Edges(shared.World.World),
      e => e.Job == "iiex:rollingmill/bloom-flat"
    );

    Assert.True(edge.IsNamedBy("iiex:forming-rollingmill-*|iiex:stock-bloom"));
    Assert.Equal(
      "iiex:forming-rollingmill-*",
      BillSources.BlockOf(edge.Station)
    );
  }

  // Fails when the stock a bar is taken in as has no maker to the obtainability check (mutant: the admissions not
  // handed to ExlibChecks by IndustryModule).
  [Fact]
  public void The_loaded_game_admits_a_bar_as_its_stock_piece() {
    _ = shared.World;

    Assert.Contains(
      KeyValuePair.Create("iiex:squarebar", "iiex:stock-squarebar"),
      ExlibChecks.Admissions()
    );
    Assert.Contains(
      KeyValuePair.Create("iiex:smallsquare", "iiex:stock-smallsquare"),
      ExlibChecks.Admissions()
    );
  }

  // Fails when a branch with two stopping points gives the thicker one (mutant: the first stop of the branch taken).
  [Fact]
  public void A_branch_with_two_stops_gives_the_thinnest() {
    var routes = new ProcessRouteRegistry();
    routes.Contribute(
      new ProcessRoute(
        ProcessRoute.CurrentSchema,
        "bloom",
        null,
        [
          new ProcessStage(1f, null, ["flat"], "iiex:squarebar"),
          new ProcessStage(0.5f, null, ["flat"], "iiex:merchantbar"),
        ]
      )
    );

    Job job = Assert.Single(
      RollingJobs.Of(
        shared.World.World,
        JobRegistry.Shared.Machine(Mill)!,
        routes
      )
    );

    Assert.Equal(
      "iiex:rollingmill/bloom-flat | iiex:stock-bloom | iiex:merchantbar | flat | 2 | 0.5 | 4",
      Row(job)
    );
  }

  // Fails when a second rolling machine is refused the first one's job ids (mutants: the mill's path fixed in the id,
  // the shared path not told apart by the machine's domain).
  [Fact]
  public void Each_rolling_machine_gets_its_own_jobs() {
    var jobs = new JobRegistry();
    jobs.DefineSchema(new RollingWork());
    foreach (string key in new[] { Mill, "other:rollingmill", "other:sheet" })
      Assert.Null(
        jobs.DefineMachine(JobRegistry.Shared.Machine(Mill)! with { Key = key })
      );
    var routes = new ProcessRouteRegistry();
    routes.Contribute(
      new ProcessRoute(
        ProcessRoute.CurrentSchema,
        "bloom",
        null,
        [new ProcessStage(1f, null, ["flat"], "iiex:merchantbar")]
      )
    );

    Assert.Empty(RollingJobs.File(shared.World.World, jobs, routes));

    Assert.Equal(
      [
        "iiex:rollingmill-other/bloom-flat",
        "iiex:rollingmill/bloom-flat",
        "iiex:sheet/bloom-flat",
      ],
      jobs.Jobs.Select(j => j.Id).Order(System.StringComparer.Ordinal)
    );
  }
}

/// <summary>The mill's jobs over more than one world in a process.</summary>
[Collection(ItemViewsCollection.Name)]
public class MillJobReloadTests {
  // Fails when a later world of the process loads without the mill's jobs (mutant: the contributor registered for
  // the first world only).
  [Fact]
  public void Each_world_loaded_in_one_process_holds_the_mills_jobs() {
    var held = new List<int>();
    for (int load = 0; load < 2; load++) {
      using TestWorld world = ItemViewsCollection.LoadIiex();
      held.Add(JobRegistry.Shared.JobsOf("iiex:rollingmill").Count);
    }

    Assert.Equal([5, 5], held);
  }

  // Fails when a machine of config/jobmachines ends the walk's load with no job (mutants: RollingJobs.Contribute not
  // registered, the casting jobs' metals not loaded).
  [Fact]
  public void The_walks_load_holds_a_job_for_every_machine() {
    using TestWorld world = CraftWalkGuards.LoadWithRecipes();

    CraftWalkGuards.EveryMachineHasAJob();
  }

  // Fails when the walk's load leaves the metals it loaded registered (mutant: no Reseed after its job load).
  [Fact]
  public void The_walks_load_leaves_no_metal_registered() {
    using TestWorld world = CraftWalkGuards.LoadWithRecipes();

    Assert.Empty(MetalRegistry.All);
  }
}
