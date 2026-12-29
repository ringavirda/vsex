using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Bills;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace ExpandedLib.Tests.Benches;

/// <summary>The <c>strokes</c> work schema and the lookup of a bench's job, read from the files of a foreign mod,
/// <c>fanblower</c>.</summary>
[Collection("WorldState")]
public sealed class StrokesWorkTests {
  private const string Cutter = "fanblower:cutter";

  private const string Machine = """
    { "schema": 1, "machine": "fanblower:cutter", "name": "fanblower:cutter-name", "action": "fanblower:cutter-action",
      "blocks": ["fanblower:cutter-*"], "work": "strokes" }
    """;

  private const string Staged = """
    { "schema": 1, "id": "fanblower:cutter/staged", "machine": "fanblower:cutter",
      "inputs": [{ "code": "fanblower:strip", "quantity": 2 }],
      "outputs": [{ "code": "fanblower:vane", "quantity": 4 }],
      "needs": { "tool": "fanblower:knife-*", "tier": 2, "torque": 0.5 },
      "show": { "help": "fanblower:vane-help" },
      "work": { "strokes": 3, "stage": 1.25, "family": "grooved", "stocksPerPile": 5,
        "cut": { "kind": "cut", "widthVx": 4, "depthVx": 0.25, "travelVx": 1.5, "ratio": 2 } } }
    """;

  private const string Whole = """
    { "schema": 1, "id": "fanblower:cutter/whole", "machine": "fanblower:cutter",
      "inputs": [{ "code": "fanblower:strip" }],
      "outputs": [{ "code": "fanblower:hub" }],
      "needs": { "tool": "fanblower:knife-*" } }
    """;

  private const string Bare = """
    { "schema": 1, "id": "fanblower:cutter/bare", "machine": "fanblower:cutter",
      "inputs": [{ "code": "fanblower:rod" }],
      "outputs": [{ "code": "fanblower:pin" }] }
    """;

  private static string FileOf(string name) =>
    $"fanblower:config/jobs/cutter/{name}.json";

  // The files go in by the order given, which is the load order.
  private static (JobRegistry Jobs, List<string> Errors) Load(
    params (string Name, string Json)[] files
  ) {
    var registry = new JobRegistry();
    registry.DefineSchema(new StrokesWork());
    List<string> errors = JobLoader.Load(
      [("fanblower:config/jobmachines/cutter.json", Machine)],
      files.Select(f => (FileOf(f.Name), f.Json)),
      out _,
      registry
    );
    return (registry, errors);
  }

  // Fails when a count an int does not hold is cast as it stands, so the load throws and the other file's job is lost
  // with it (mutant: WholeNumber without the range).
  [Theory]
  [InlineData("strokes")]
  [InlineData("stocksPerPile")]
  public void A_count_too_large_loses_only_its_own_job(string count) {
    string wrong = Staged.Replace(
      $"\"{count}\": {(count == "strokes" ? 3 : 5)}",
      $"\"{count}\": 3000000000"
    );

    var (jobs, errors) = Load(("staged", wrong), ("bare", Bare));

    Assert.Equal("fanblower:cutter/bare", Assert.Single(jobs.Jobs).Id);
    Assert.Equal(
      $"{FileOf("staged")}: work.{count}: is too large a number",
      Assert.Single(errors)
    );
  }

  private static ItemStack Stack(string code) =>
    new(new Item { Code = new AssetLocation(code), ItemId = 1 });

  private static string? Id(
    JobRegistry jobs,
    string? tool,
    string? input,
    float? stage = null,
    string? family = null,
    string machine = Cutter
  ) =>
    StrokeJobs
      .For(
        jobs,
        machine,
        tool == null ? null : Stack(tool),
        input,
        stage,
        family
      )
      ?.Job.Id;

  // Fails when a key of a job or of its work block is lost or defaulted on the way into the view.
  [Fact]
  public void A_job_and_its_defaults_read_back() {
    var (jobs, errors) = Load(("staged", Staged), ("bare", Bare));

    Assert.Empty(errors);
    StrokeJob staged = StrokeJob.Of(jobs.Jobs[0]);
    Assert.Equal(
      new StrokeJob(
        "fanblower:strip",
        2,
        "fanblower:vane",
        4,
        1.25f,
        "grooved",
        0.5f,
        2,
        3,
        5,
        new BenchCut("cut", 4f, 0.25f, 1.5f, 2f, 0f),
        jobs.Jobs[0]
      ),
      staged
    );
    Assert.Equal(
      new StrokeJob(
        "fanblower:rod",
        1,
        "fanblower:pin",
        1,
        null,
        null,
        0f,
        0,
        1,
        1,
        null,
        jobs.Jobs[1]
      ),
      StrokeJob.Of(jobs.Jobs[1])
    );
    Assert.Equal(0, new StrokesWork().Steps(jobs.Jobs[0]));
  }

  // Fails when a fault in a bench job is let through, or its line stops naming the file and the field.
  [Theory]
  [InlineData(
    "\"strokes\": 3",
    "\"strokes\": 0",
    "work.strokes: is not a whole number of at least 1"
  )]
  [InlineData(
    "\"strokes\": 3",
    "\"strokes\": 1.5",
    "work.strokes: is not a whole number of at least 1"
  )]
  [InlineData(
    "\"stocksPerPile\": 5",
    "\"stocksPerPile\": 0",
    "work.stocksPerPile: is not a whole number of at least 1"
  )]
  [InlineData(
    "\"stage\": 1.25",
    "\"stage\": 0",
    "work.stage: is not a number above 0"
  )]
  [InlineData(
    "\"stage\": 1.25",
    "\"stage\": \"1\"",
    "work.stage: is not a number above 0"
  )]
  [InlineData(
    "\"stage\": 1.25, ",
    "",
    "work.family: is read only beside 'stage'"
  )]
  [InlineData("\"grooved\"", "5", "work.family: is not a text")]
  [InlineData(
    "\"strokes\": 3",
    "\"seconds\": 3",
    "work.seconds: is not a key of 'work' (strokes, stage, family, stocksPerPile, cut)"
  )]
  [InlineData(
    "\"cut\": {",
    "\"cut\": 1, \"was\": {",
    "work.was: is not a key of 'work' (strokes, stage, family, stocksPerPile, cut)"
  )]
  [InlineData(
    "{ \"kind\": \"cut\", \"widthVx\": 4, \"depthVx\": 0.25, \"travelVx\": 1.5, \"ratio\": 2 }",
    "\"cut\"",
    "work.cut: is not an object"
  )]
  [InlineData(
    "\"widthVx\"",
    "\"width\"",
    "work.cut.width: is not a key of a cut (kind, widthVx, depthVx, travelVx, ratio, volumeVx3); did you mean 'widthVx'?"
  )]
  [InlineData("\"kind\": \"cut\", ", "", "work.cut.kind: is missing")]
  [InlineData(
    "\"kind\": \"cut\"",
    "\"kind\": \"saw\"",
    "work.cut.kind: 'saw' is not one of cut, upset, thread"
  )]
  [InlineData(
    "\"ratio\": 2",
    "\"ratio\": -2",
    "work.cut.ratio: is not a number of 0 or more"
  )]
  [InlineData(
    "\"ratio\": 2",
    "\"ratio\": 1e39",
    "work.cut.ratio: is not a number of 0 or more"
  )]
  [InlineData(
    "\"cut\": {",
    "\"stage\": 1e39, \"cut\": {",
    "work.stage: is not a number above 0"
  )]
  [InlineData(
    "\"quantity\": 2 }]",
    "\"quantity\": 2 }, { \"code\": \"fanblower:rod\" }]",
    "inputs: strokes work one item or block"
  )]
  [InlineData(
    "\"code\": \"fanblower:strip\"",
    "\"type\": \"metal\", \"code\": \"castiron\"",
    "inputs: strokes work one item or block"
  )]
  [InlineData(
    "fanblower:strip",
    "fanblower:str*",
    "inputs[0].code: 'fanblower:str*' is a wildcard, which strokes do not work"
  )]
  [InlineData(
    "\"quantity\": 4 }]",
    "\"quantity\": 4 }, { \"code\": \"fanblower:rod\" }]",
    "outputs: strokes make one item or block"
  )]
  [InlineData(
    "\"needs\"",
    "\"byproducts\": [{ \"code\": \"fanblower:chips\" }], \"needs\"",
    "byproducts: strokes shed nothing"
  )]
  [InlineData(
    "\"tier\": 2",
    "\"temperature\": 900",
    "needs.temperature: fanblower:cutter does not read it; it reads needs.tool, needs.tier, needs.torque, show.help"
  )]
  [InlineData(
    "\"strokes\": 3",
    "\"strokez\": 3",
    "work.strokez: is not a key of 'work' (strokes, stage, family, stocksPerPile, cut); did you mean 'strokes'?"
  )]
  [InlineData(
    "\"kind\": \"cut\"",
    "\"kind\": \"upsett\"",
    "work.cut.kind: 'upsett' is not one of cut, upset, thread; did you mean 'upset'?"
  )]
  public void A_fault_in_a_bench_job_names_its_field(
    string right,
    string wrong,
    string says
  ) {
    Assert.Contains(right, Staged);
    var (jobs, errors) = Load(("staged", Staged.Replace(right, wrong)));

    Assert.Equal($"{FileOf("staged")}: {says}", Assert.Single(errors));
    Assert.Empty(jobs.Jobs);
  }

  // Fails when the whole-item job is preferred to the staged one, or gauge, branch or code case decide wrongly.
  [Fact]
  public void A_staged_job_stands_before_a_whole_item_one() {
    var (jobs, errors) = Load(("whole", Whole), ("staged", Staged));
    const string Knife = "fanblower:knife-iron";

    Assert.Empty(errors);
    Assert.Equal(
      "fanblower:cutter/staged",
      Id(jobs, Knife, "FANBLOWER:Strip", 1.25f, "Grooved")
    );
    Assert.Equal(
      "fanblower:cutter/whole",
      Id(jobs, Knife, "fanblower:strip", 1f, "grooved")
    );
    Assert.Equal(
      "fanblower:cutter/whole",
      Id(jobs, Knife, "fanblower:strip", 1.25f, "flat")
    );
    Assert.Equal("fanblower:cutter/whole", Id(jobs, Knife, "fanblower:strip"));
    Assert.Null(Id(jobs, Knife, "fanblower:stri"));
    Assert.Null(Id(jobs, Knife, null));
    Assert.Null(Id(jobs, Knife, "fanblower:strip", machine: "fanblower:press"));
  }

  // Fails when a job that names a tool works without it, or one that names none asks for one.
  [Fact]
  public void A_job_that_names_a_tool_works_only_with_it() {
    var (jobs, _) = Load(("whole", Whole), ("bare", Bare));

    Assert.Null(Id(jobs, null, "fanblower:strip"));
    Assert.Null(Id(jobs, "fanblower:file-iron", "fanblower:strip"));
    Assert.Null(Id(jobs, "game:knife-iron", "fanblower:strip"));
    Assert.Equal("fanblower:cutter/bare", Id(jobs, null, "fanblower:rod"));
    Assert.Equal(
      "fanblower:cutter/bare",
      Id(jobs, "fanblower:knife-iron", "fanblower:rod")
    );
    Assert.Equal(
      ["fanblower:cutter/whole"],
      jobs.ToolOf(Stack("fanblower:knife-steel")).Select(j => j.Id)
    );
    Assert.Empty(jobs.ToolOf(null));
  }

  // Fails when two jobs for one piece load without a word, the line drops a file, or the later one works.
  [Fact]
  public void A_clash_names_both_files_and_the_first_works() {
    var (jobs, errors) = Load(
      ("whole", Whole),
      (
        "again",
        Whole
          .Replace("cutter/whole", "cutter/again")
          .Replace("fanblower:strip", "fanblower:STRIP")
          .Replace("fanblower:hub", "fanblower:rod")
      ),
      ("staged", Staged),
      (
        "regauged",
        Staged
          .Replace("cutter/staged", "cutter/regauged")
          .Replace("1.25", "1.25001")
      )
    );

    Assert.Equal(
      [
        $"{FileOf("again")}: inputs: clashes with {FileOf("whole")}, which works the same piece; the first in load order works",
        $"{FileOf("regauged")}: inputs: clashes with {FileOf("staged")}, which works the same piece; the first in load order works",
      ],
      errors
    );
    Assert.Equal(
      "fanblower:cutter/whole",
      Id(jobs, "fanblower:knife-iron", "fanblower:strip")
    );
  }

  // Fails when jobs that differ by tool, input, stage or branch alone are called a clash.
  [Theory]
  [InlineData("fanblower:knife-*", "fanblower:knife-steel")]
  [InlineData("fanblower:strip", "fanblower:rod")]
  [InlineData("\"stage\": 1.25", "\"stage\": 1")]
  [InlineData("\"grooved\"", "\"flat\"")]
  [InlineData("\"stage\": 1.25, \"family\": \"grooved\", ", "")]
  public void Jobs_that_differ_in_one_thing_do_not_clash(
    string one,
    string other
  ) {
    Assert.Contains(one, Staged);
    var (jobs, errors) = Load(
      ("staged", Staged),
      (
        "other",
        Staged.Replace("cutter/staged", "cutter/other").Replace(one, other)
      )
    );

    Assert.Empty(errors);
    Assert.Equal(2, jobs.Jobs.Count);
  }

  // Fails when a staged job is told on a tooltip, a whole one is held to the handbook, or another kind of work is.
  [Fact]
  public void Only_a_staged_job_is_for_the_handbook_alone() {
    var (jobs, _) = Load(("staged", Staged), ("whole", Whole));

    Assert.Equal(
      [true, false],
      jobs.Jobs.Select(new StrokesWork().HandbookOnly)
    );
    IJobWorkSchema hand = new CraftStepsWork();
    Assert.False(hand.HandbookOnly(jobs.Jobs[0]));
    Assert.Empty(hand.Clashes(jobs.Machine(Cutter)!, jobs.Jobs));
  }

  // Fails when the bill drops the bench or the tool, a wildcard is not one way a match, or the ways are not in code
  // order.
  [Theory]
  [InlineData("fanblower:knife-*", "iron,steel")]
  [InlineData("fanblower:knife-steel", "steel")]
  public void A_bill_keeps_the_bench_and_each_tool_the_job_names(
    string tool,
    string metals
  ) {
    using var world = new TestWorld();
    foreach (
      string code in new[] { "strip", "hub", "knife-steel", "knife-iron" }
    )
      world.RegisterItem($"fanblower:{code}");
    var (jobs, errors) = Load(
      ("whole", Whole.Replace("fanblower:knife-*", tool))
    );
    Assert.Empty(errors);

    BillEdge[] edges = [.. new JobBillSource(jobs).Edges(world.World)];

    Assert.Equal(
      metals
        .Split(',')
        .Select(m =>
          new[]
          {
            ("fanblower:strip", BillUse.Consumed),
            ("fanblower:cutter-*", BillUse.Kept),
            ($"fanblower:knife-{m}", BillUse.Kept),
          }
        ),
      edges.Select(e => e.Inputs.Select(i => (i.Code, i.Use)))
    );
  }

  // Fails when a bench's part of the game leaves the bill, as a hand-step one does.
  [Fact]
  public void A_bill_keeps_a_part_of_the_game_that_strokes_make() {
    using var world = new TestWorld();
    world.RegisterItem("fanblower:rod");
    world.RegisterItem("game:nails");
    var (jobs, _) = Load(("bare", Bare.Replace("fanblower:pin", "game:nails")));

    Assert.Equal(
      "game:nails",
      Assert.Single(new JobBillSource(jobs).Edges(world.World)).Output
    );
  }

  // Fails when a machine's sentence is not read, a staged job is told on a tooltip, or a line's count is read from
  // the input.
  [Fact]
  public void A_bench_jobs_line_takes_the_machines_sentence() {
    var registry = new JobRegistry();
    registry.DefineSchema(new StrokesWork());
    List<string> errors = JobLoader.Load(
      [
        (
          "fanblower:config/jobmachines/cutter.json",
          Machine.Replace(
            "\"work\"",
            "\"line\": \"fanblower:cutter-line\", \"work\""
          )
        ),
      ],
      [(FileOf("staged"), Staged), (FileOf("whole"), Whole)],
      out _,
      registry
    );
    Assert.Empty(errors);

    Assert.Equal(
      [("fanblower:cutter-line", true), ("fanblower:cutter-line", false)],
      new JobTextSource(registry)
        .Edges(null!)
        .Select(e => (e.Process, e.HandbookOnly))
    );
    Assert.Equal(
      [(2, 4), (1, 1)],
      new JobTextSource(registry)
        .Edges(null!)
        .Select(e => (e.InputCount, e.OutputCount))
    );
  }

  // Fails when the module stops defining the schema on the registry the game loads into.
  [Fact]
  public void The_module_defines_the_schema_on_the_shared_registry() {
    using var world = new TestWorld();

    new IndustryModule().Start(world.Api);
    JobRegistry.Contributors.Clear();

    Assert.IsType<StrokesWork>(JobRegistry.Shared.Schema("strokes"));
  }
}
