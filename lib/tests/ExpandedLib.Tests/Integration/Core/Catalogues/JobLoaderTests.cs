using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Bills;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The shared job envelope read from the files of a foreign mod, <c>fanblower</c>: a job for another mod's
/// vice, a machine of its own with a job, and each fault an author can make in them.</summary>
[Collection("WorldState")]
public sealed class JobLoaderTests {
  // A module another test started leaves contributors behind, which judge a whole loaded world.
  public JobLoaderTests() => JobRegistry.ResetForWorld();

  private const string Vice = """
    { "schema": 1, "machine": "iiex:workbench-vice", "name": "iiex:vice", "action": "iiex:vice-action",
      "blocks": ["iiex:crafting-workbench-*"], "work": "craftsteps", "seats": { "vice": {}, "top": {} } }
    """;

  private const string Press = """
    { "schema": 1, "machine": "fanblower:press", "name": "fanblower:press-name", "action": "fanblower:press-action",
      "blocks": ["fanblower:press-*"], "department": "machineshop", "work": "craftsteps", "parts": ["Ram"],
      "seats": { "bed": { "origin": [8, 16, 8], "rotation": [0, 90, 0], "clamp": "Ram", "boxes": [[0, 16, 0, 16, 18, 16]] } },
      "data": { "power": 40 } }
    """;

  private const string Boss = """
    { "schema": 1, "id": "fanblower:workbench-vice/fanboss", "machine": "iiex:workbench-vice",
      "aliases": ["fanblower:fan boss (at the vice)"],
      "inputs": [{ "type": "item", "code": "fanblower:castfanboss" }],
      "outputs": [{ "type": "item", "code": "fanblower:fanboss" }],
      "byproducts": [{ "type": "item", "code": "fanblower:chips", "quantity": 1 }],
      "show": { "seat": "vice", "pose": { "origin": [2.75, 20.5, 23.5], "rotation": [90, 0, 0], "output": [90, 0, 0] } },
      "work": { "steps": [
        { "tool": "game:chisel-*", "offhand": "game:hammer-*", "hits": 3, "cuts": true, "help": "fanblower:craftstep-fanboss-1" },
        { "tool": "fanblower:file-*", "hits": 2, "cuts": true }] } }
    """;

  private const string Disc = """
    { "schema": 1, "id": "fanblower:press/disc", "machine": "fanblower:press",
      "inputs": [{ "type": "item", "code": "game:metalplate-*", "name": "metal", "allowedVariants": ["iron", "steel"] }],
      "outputs": [{ "type": "block", "code": "fanblower:disc", "quantity": 2 }],
      "show": { "seat": "bed" },
      "work": { "steps": [{ "seconds": 2 }] } }
    """;

  private const string BossFile =
    "fanblower:config/jobs/workbench-vice/fanboss.json";
  private const string PressFile = "fanblower:config/jobmachines/press.json";

  private static (
    JobRegistry Jobs,
    CraftSequenceRegistry Sequences,
    List<string> Errors
  ) Load(
    string boss = Boss,
    string press = Press,
    System.Func<string, bool>? hasMod = null
  ) {
    var sequences = new CraftSequenceRegistry();
    var registry = new JobRegistry();
    registry.ReplaceSchema(new CraftStepsWork(sequences));
    List<string> errors = JobLoader.Load(
      [
        ("iiex:config/jobmachines/workbench-vice.json", Vice),
        (PressFile, press),
      ],
      [("fanblower:config/jobs/press/disc.json", Disc), (BossFile, boss)],
      out int accepted,
      registry,
      hasMod
    );
    Assert.Equal(registry.Jobs.Count, accepted);
    return (registry, sequences, errors);
  }

  // Fails when a valid file of another mod is refused, or a field is lost on the way into the registry.
  [Fact]
  public void A_foreign_mods_machine_and_jobs_load() {
    var (jobs, sequences, errors) = Load();

    Assert.Empty(errors);
    Assert.Equal(
      ["fanblower:press/disc", "fanblower:workbench-vice/fanboss"],
      jobs.Jobs.Select(j => j.Id)
    );
    JobMachine press = jobs.Machine("fanblower:press")!;
    Assert.Equal(
      (
        "fanblower:press-name",
        "fanblower:press-action",
        "machineshop",
        "Ram",
        40
      ),
      (
        press.Name,
        press.Action,
        press.Department,
        Assert.Single(press.Parts),
        press.Data!["power"].AsInt()
      )
    );
    JobSeat bed = press.Seats["bed"];
    Assert.Equal([8f, 16f, 8f], bed.Origin!);
    Assert.Equal([0f, 90f, 0f], bed.Rotation!);
    Assert.Equal("Ram", bed.Clamp);
    Assert.Equal([0f, 16f, 0f, 16f, 18f, 16f], Assert.Single(bed.Boxes!));

    Job boss = jobs.Find("fanblower:fan boss (at the vice)")!;
    Assert.Same(jobs.Jobs[1], boss);
    Assert.Equal([2.75f, 20.5f, 23.5f], boss.Show.Pose!.Origin);
    Assert.Equal([90f, 0f, 0f], boss.Show.Pose.Output!);
    foreach (string key in new[] { boss.Id, boss.Aliases[0] })
      Assert.Equal(
        [3, 2],
        sequences
          .Sequence("iiex:workbench-vice", key)!
          .Steps.Select(s => s.Hits)
      );
  }

  private static JobShow ShowOf(string json) {
    Assert.True(
      JobLoader.TryParseJob(
        new(JToken.Parse(json)),
        "fanblower",
        out Job? job,
        out string? error
      ),
      error
    );
    return job!.Show;
  }

  // Fails when a show field no vice reads is lost by the parser, or a metal's units are.
  [Fact]
  public void The_envelope_holds_the_fields_and_the_metal_of_other_machines() {
    JobShow show = ShowOf(
      Boss.Replace(
        "\"seat\": \"vice\"",
        "\"carrier\": \"a:c\", \"clip\": \"feed\", \"stroke\": \"ram\", \"filling\": \"a:f\", "
          + "\"tooling\": [{ \"from\": 0, \"tool\": \"BoringBar\" }, { \"from\": 12, \"tool\": \"KeyBar\" }], "
          + "\"outputSeat\": \"top\", \"outputTurn\": [270, 0, 0], \"hide\": [\"Lid\"]"
      )
    );
    Assert.Equal(["Lid"], show.Hide!);
    Assert.Equal(
      ("a:c", "feed", "ram", "a:f", "top"),
      (show.Carrier, show.Clip, show.Stroke, show.Filling, show.OutputSeat)
    );
    Assert.Equal(
      [new JobTooling(0, "BoringBar"), new JobTooling(12, "KeyBar")],
      show.Tooling!
    );
    Assert.Equal([270f, 0f, 0f], show.OutputTurn!);

    JobLoader.TryParseJob(
      new(
        JToken.Parse(
          Boss.Replace(
            "\"type\": \"item\", \"code\": \"fanblower:castfanboss\"",
            "\"type\": \"metal\", \"code\": \"castiron\", \"quantity\": 310"
          )
        )
      ),
      "fanblower",
      out Job? cast,
      out _
    );
    Assert.Equal(
      (true, "castiron", 310),
      (cast!.Piece.IsMetal, cast.Piece.Code, cast.Piece.Quantity)
    );
  }

  // Fails when a fault in a job file is let through, or its line stops naming the file, the field and the remedy.
  [Theory]
  [InlineData(
    "\"machine\": \"iiex:workbench-vice\"",
    "\"machine\": \"workbench-vice\"",
    "machine: 'workbench-vice' names no domain; did you mean 'iiex:workbench-vice'?"
  )]
  [InlineData(
    "\"machine\": \"iiex:workbench-vice\"",
    "\"machine\": \"iiex:lathe\"",
    "machine: no config/jobmachines file declares 'iiex:lathe'"
  )]
  [InlineData(
    "\"machine\": \"iiex:workbench-vice\"",
    "\"machine\": \"iiex:workbench-vise\"",
    "machine: no config/jobmachines file declares 'iiex:workbench-vise'; did you mean 'iiex:workbench-vice'?"
  )]
  [InlineData(
    "\"machine\": \"iiex:workbench-vice\"",
    "\"machine\": \"fanblower:workbench-vice\"",
    "machine: no config/jobmachines file declares 'fanblower:workbench-vice'; did you mean 'iiex:workbench-vice'?"
  )]
  [InlineData(
    "\"seat\": \"vice\"",
    "\"seat\": \"vise\"",
    "show.seat: 'vise' is not one iiex:workbench-vice offers (vice, top); did you mean 'vice'?"
  )]
  [InlineData(
    "\"id\": \"fanblower:",
    "\"id\": \"",
    "id: 'workbench-vice/fanboss' names no domain; write 'fanblower:workbench-vice/fanboss'"
  )]
  [InlineData(
    "\"id\": \"fanblower:",
    "\"id\": \"iiex:",
    "id: 'iiex:workbench-vice/fanboss' is not of the file's domain, 'fanblower'"
  )]
  [InlineData(
    "workbench-vice/fanboss",
    "press/disc",
    "id: 'fanblower:press/disc' already names job fanblower:press/disc; the first declaration stands"
  )]
  [InlineData(
    "fan boss (at the vice)",
    "press/disc",
    "aliases: 'fanblower:press/disc' already names job fanblower:press/disc; the first declaration stands"
  )]
  [InlineData(
    "\"seat\": \"vice\"",
    "\"seat\": \"jaws\"",
    "show.seat: 'jaws' is not one iiex:workbench-vice offers (vice, top)"
  )]
  [InlineData(
    "\"seat\": \"vice\"",
    "\"clip\": \"feed-l1\"",
    "show.clip: iiex:workbench-vice does not read it; it reads show.seat, show.pose, show.turned, show.boxes, show.help"
  )]
  [InlineData(
    "\"seat\": \"vice\"",
    "\"stroke\": 2",
    "show.stroke: is not a text"
  )]
  [InlineData(
    "\"seat\": \"vice\"",
    "\"stroke\": \"ram\"",
    "show.stroke: iiex:workbench-vice does not read it; it reads show.seat, show.pose, show.turned, show.boxes, show.help"
  )]
  [InlineData(
    "\"seat\": \"vice\"",
    "\"outputSeat\": \"top\"",
    "show.outputSeat: iiex:workbench-vice does not read it; it reads show.seat, show.pose, show.turned, show.boxes, show.help"
  )]
  [InlineData(
    "\"seat\": \"vice\"",
    "\"outputTurn\": [270, 0, 0]",
    "show.outputTurn: iiex:workbench-vice does not read it; it reads show.seat, show.pose, show.turned, show.boxes, show.help"
  )]
  [InlineData(
    "\"show\"",
    "\"needs\": { \"tier\": 1 }, \"show\"",
    "needs.tier: iiex:workbench-vice does not read it; it reads show.seat, show.pose, show.turned, show.boxes, show.help"
  )]
  [InlineData(
    "\"show\"",
    "\"needs\": { \"torque\": -1 }, \"show\"",
    "needs.torque: -1 is below 0"
  )]
  [InlineData(
    "\"show\"",
    "\"needs\": { \"tier\": \"iron\" }, \"show\"",
    "needs.tier: is not a whole number"
  )]
  [InlineData(
    "\"seat\"",
    "\"seet\"",
    "show.seet: is not a key here (seat, pose, turned, boxes, help, carrier, clip, stroke, tooling, filling, outputSeat, outputTurn, hide); did you mean 'seat'?"
  )]
  [InlineData(
    "[90, 0, 0], \"output\"",
    "[90, 0], \"output\"",
    "show.pose.rotation: is not three numbers"
  )]
  [InlineData(
    "\"seat\": \"vice\"",
    "\"boxes\": { \"blank\": [[1, 2, 3]] }",
    "show.boxes.blank[0]: is not six numbers: min x, y, z, then max x, y, z"
  )]
  [InlineData(
    "\"code\": \"fanblower:fanboss\"",
    "\"code\": \"fanblower:*\"",
    "outputs[0].code: 'fanblower:*' is a wildcard, which only an input may be"
  )]
  [InlineData(
    "\"inputs\": [{ \"type\": \"item\"",
    "\"inputs\": [{ \"type\": \"blok\"",
    "inputs[0].type: 'blok' is not one of item, block, metal; did you mean 'block'?"
  )]
  [InlineData(
    "\"code\": \"fanblower:castfanboss\"",
    "\"code\": \"castfanboss\"",
    "inputs[0].code: 'castfanboss' names no domain"
  )]
  [InlineData(
    "\"code\": \"fanblower:castfanboss\"",
    "\"code\": \"fanblower:castfanboss\", \"quantity\": 2",
    "inputs: hand steps work one item or block, a quantity of 1"
  )]
  [InlineData(
    "\"quantity\": 1",
    "\"quantity\": 0",
    "byproducts[0].quantity: 0 is below 1"
  )]
  [InlineData(
    "\"type\": \"item\", \"code\": \"fanblower:chips\"",
    "\"type\": \"tool\", \"code\": \"fanblower:chips\"",
    "byproducts[0].type: 'tool' is not one of item, block, metal"
  )]
  [InlineData(
    "\"type\": \"item\", \"code\": \"fanblower:chips\", \"quantity\": 1",
    "\"type\": \"metal\", \"code\": \"castiron\"",
    "byproducts[0].quantity: a metal needs its units, at least 1"
  )]
  [InlineData(
    "\"type\": \"item\", \"code\": \"fanblower:chips\"",
    "\"type\": \"metal\", \"code\": \"game:iron\"",
    "byproducts[0].code: 'game:iron' is no metal key, such as castiron"
  )]
  [InlineData(
    "\"type\": \"item\", \"code\": \"fanblower:chips\"",
    "\"type\": \"metal\", \"code\": \"castiron\"",
    "byproducts[0].type: hand steps shed no molten metal"
  )]
  [InlineData(
    "\"steps\": [",
    "\"stops\": [",
    "work.stops: is not a key of 'work' (steps, chips, teeth); did you mean 'steps'?"
  )]
  [InlineData(
    "\"hits\": 2, \"cuts\"",
    "\"hits\": 2, \"seconds\": 1, \"cuts\"",
    "work.steps[1]: a step of 'fanblower:workbench-vice/fanboss' names both 'seconds' and 'hits'"
  )]
  [InlineData(
    "\"hits\": 2",
    "\"hit\": 2",
    "work.steps[1].hit: is not a key of a step (tool, offhand, hits, seconds, at, help, animation, sound, uses, draws, cuts, shape); did you mean 'hits'?"
  )]
  [InlineData(
    "\"schema\": 1",
    "\"schema\": 1, \"dependsOn\": \"iiex\"",
    "dependsOn: is not a list of { \"modid\": ... }"
  )]
  [InlineData(
    "\"schema\": 1",
    "\"schema\": 1, \"dependsOn\": [{ \"mod\": \"iiex\" }]",
    "dependsOn[0]: needs a 'modid' and may hold an 'invert' of true or false"
  )]
  public void A_fault_in_a_job_names_its_file_and_field(
    string right,
    string wrong,
    string says
  ) {
    Assert.Contains(right, Boss);
    var (jobs, _, errors) = Load(boss: Boss.Replace(right, wrong));

    Assert.Equal($"{BossFile}: {says}", Assert.Single(errors));
    Assert.Equal("fanblower:press/disc", Assert.Single(jobs.Jobs).Id);
  }

  // Fails when a fault in a machine file is let through, or its line stops naming the file and the field.
  [Theory]
  [InlineData(
    "\"machine\": \"fanblower:press\"",
    "\"machine\": \"press\"",
    "machine: 'press' names no domain; write 'fanblower:press'"
  )]
  [InlineData(
    "\"machine\": \"fanblower:press\"",
    "\"machine\": \"iiex:press\"",
    "machine: 'iiex:press' is not of the file's domain, 'fanblower'"
  )]
  [InlineData(
    "\"name\": \"fanblower:press-name\"",
    "\"name\": \"press-name\"",
    "name: 'press-name' names no domain"
  )]
  [InlineData(
    "\"action\": \"fanblower:press-action\",",
    "",
    "action: names no lang key"
  )]
  [InlineData(
    "[\"fanblower:press-*\"]",
    "[]",
    "blocks: names no block that works the machine's jobs"
  )]
  [InlineData(
    "[\"fanblower:press-*\"]",
    "[\"press-*\"]",
    "blocks[0]: 'press-*' names no domain"
  )]
  [InlineData(
    "\"machineshop\"",
    "\"shop\"",
    "department: 'shop' is not one of erecting, bench, machineshop, mill, smithy, bloomery, puddling, foundry, cupola, blastfurnace"
  )]
  [InlineData(
    "\"machineshop\"",
    "\"machinshop\"",
    "department: 'machinshop' is not one of erecting, bench, machineshop, mill, smithy, bloomery, puddling, foundry, cupola, blastfurnace; did you mean 'machineshop'?"
  )]
  [InlineData(
    "\"origin\": [8, 16, 8], ",
    "",
    "seats.bed.origin: is missing beside a 'rotation'"
  )]
  [InlineData("{ \"power\": 40 }", "40", "data: is not an object")]
  public void A_fault_in_a_machine_names_its_file_and_field(
    string right,
    string wrong,
    string says
  ) {
    Assert.Contains(right, Press);
    Assert.Equal(
      $"{PressFile}: {says}",
      Load(press: Press.Replace(right, wrong)).Errors[0]
    );
  }

  // Fails when a machine's 'pieces' is not read, or no longer bounds what a job takes.
  [Theory]
  [InlineData(2, null)]
  [InlineData(
    3,
    "inputs: hand steps work one item or block, a quantity of 1 to 2"
  )]
  public void A_machine_says_how_many_pieces_a_job_may_take(
    int quantity,
    string? says
  ) {
    var registry = new JobRegistry();
    List<string> errors = JobLoader.Load(
      [(PressFile, Press.Replace("\"power\": 40", "\"pieces\": 2"))],
      [
        (
          "fanblower:config/jobs/press/disc.json",
          Disc.Replace(
            "\"code\": \"game:metalplate-*\"",
            $"\"code\": \"game:metalplate-*\", \"quantity\": {quantity}"
          )
        ),
      ],
      out _,
      registry
    );

    Assert.Equal(
      says == null ? [] : [$"fanblower:config/jobs/press/disc.json: {says}"],
      errors
    );
  }

  // Fails when a pose, a turn or boxes on a machine that seats nothing are taken without a word.
  [Theory]
  [InlineData("\"turned\": true", "turned")]
  [InlineData("\"boxes\": { \"blank\": [[0, 0, 0, 1, 1, 1]] }", "boxes")]
  [InlineData(
    "\"pose\": { \"origin\": [0, 0, 0], \"rotation\": [0, 0, 0] }",
    "pose"
  )]
  public void A_machine_without_seats_refuses_what_draws_the_piece(
    string show,
    string field
  ) {
    string bare = Press.Replace(
      "\"bed\": { \"origin\": [8, 16, 8], \"rotation\": [0, 90, 0], \"clamp\": \"Ram\", \"boxes\": [[0, 16, 0, 16, 18, 16]] }",
      ""
    );
    List<string> errors = JobLoader.Load(
      [(PressFile, bare)],
      [
        (
          "fanblower:config/jobs/press/disc.json",
          Disc.Replace("\"seat\": \"bed\"", show)
        ),
      ],
      out _,
      new JobRegistry()
    );

    Assert.Equal(
      [
        $"fanblower:config/jobs/press/disc.json: show.{field}: fanblower:press has no seats, so it does not read it",
      ],
      errors
    );
  }

  // Fails when a machine worked by blows takes a timed step or a byproduct, or 'blows' is not read from its data.
  [Theory]
  [InlineData(
    "\"seconds\": 2",
    "",
    "work.steps[0].seconds: fanblower:press is worked by blows, which count 'hits' only"
  )]
  [InlineData(
    "\"hits\": 2",
    ", \"byproducts\": [{ \"type\": \"item\", \"code\": \"fanblower:chips\", \"quantity\": 1 }]",
    "byproducts: fanblower:press is worked by blows, which shed nothing"
  )]
  [InlineData("\"hits\": 2", "", null)]
  public void A_machine_worked_by_blows_takes_hits_and_no_byproducts(
    string step,
    string extra,
    string? says
  ) {
    List<string> errors = JobLoader.Load(
      [(PressFile, Press.Replace("\"power\": 40", "\"blows\": true"))],
      [
        (
          "fanblower:config/jobs/press/disc.json",
          Disc.Replace("\"seconds\": 2", step)
            .Replace(
              "\"show\": { \"seat\": \"bed\" }",
              "\"show\": { \"seat\": \"bed\" }" + extra
            )
        ),
      ],
      out _,
      new JobRegistry()
    );

    Assert.Equal(
      says == null ? [] : [$"fanblower:config/jobs/press/disc.json: {says}"],
      errors
    );
  }

  // Fails when a machine's piece count beyond a float's range is read as a count.
  [Fact]
  public void A_machines_piece_count_beyond_a_floats_range_is_refused() {
    var (_, _, errors) = Load(
      press: Press.Replace("\"power\": 40", "\"pieces\": 1e39")
    );

    Assert.Equal(
      [
        "fanblower:config/jobs/press/disc.json: machine: fanblower:press has a 'data.pieces' that is not a count",
      ],
      errors
    );
  }

  // Fails when a saved ledger pick by the bare station of the old grid recipe no longer matches the job's way.
  [Fact]
  public void A_saved_pick_by_the_old_station_key_still_names_the_way() {
    BillEdge edge = new(
      "fanblower:fanboss",
      1,
      BillDepartment.Bench,
      [new BillInput("fanblower:castfanboss", 1)],
      [],
      "iiex:workbench-vice",
      JobBillSource.Source,
      Job: "fanblower:workbench-vice/fanboss"
    );

    Assert.Equal("workbench-vice|fanblower:castfanboss", edge.Way);
  }

  // Fails when a bill's ways to one part follow the job files' names, or a domain loses the place it was loaded in.
  [Fact]
  public void A_bill_takes_the_ways_of_a_domain_in_id_order() {
    using var world = new TestWorld();
    foreach (
      string code in new[]
      {
        "fanblower:fanboss",
        "fanblower:castfanboss",
        "fanblower:chips",
      }
    )
      world.RegisterItem(code);
    var registry = new JobRegistry();
    registry.ReplaceSchema(new CraftStepsWork(new CraftSequenceRegistry()));
    string Named(string id) =>
      Boss.Replace("\"fanblower:workbench-vice/fanboss\"", $"\"{id}\"")
        .Replace("\"aliases\": [\"fanblower:fan boss (at the vice)\"],", "");
    List<string> errors = JobLoader.Load(
      [("iiex:config/jobmachines/workbench-vice.json", Vice)],
      [
        ("zmod:config/jobs/a.json", Named("zmod:a")),
        ("fanblower:config/jobs/a.json", Named("fanblower:boss-from-bored")),
        ("fanblower:config/jobs/b.json", Named("fanblower:boss")),
        ("amod:config/jobs/a.json", Named("amod:a")),
      ],
      out _,
      registry
    );

    Assert.Empty(errors);
    Assert.Equal(
      ["zmod:a", "fanblower:boss", "fanblower:boss-from-bored", "amod:a"],
      new JobBillSource(registry, new CraftSequenceRegistry())
        .Edges(world.World)
        .Select(e => e.Job)
    );
  }

  private sealed class Unbilled(bool bills) : IJobWorkSchema {
    public string Id => CraftStepsWork.SchemaId;
    public IReadOnlyList<string> Reads { get; } = ["work"];
    public bool BillsJobs => bills;

    public bool Check(
      Job job,
      JobMachine machine,
      out string? field,
      out string? error
    ) {
      field = error = null;
      return true;
    }

    public int Steps(Job job) => 0;

    public void Accept(JobMachine machine, IReadOnlyList<Job> jobs) { }
  }

  // Fails when a schema that keeps its jobs out of the bills still gets an edge (mutant: BillsJobs not read).
  [Theory]
  [InlineData(true, 2)]
  [InlineData(false, 0)]
  public void A_bill_takes_a_job_only_of_a_schema_that_bills_it(
    bool bills,
    int edges
  ) {
    using var world = new TestWorld();
    foreach (
      string code in new[]
      {
        "fanblower:fanboss",
        "fanblower:castfanboss",
        "fanblower:chips",
      }
    )
      world.RegisterItem(code);
    world.Register(
      new Vintagestory.API.Common.Block {
        Code = new("fanblower:disc"),
        BlockId = 900,
      }
    );
    var (jobs, sequences, errors) = Load();
    Assert.Empty(errors);
    jobs.ReplaceSchema(new Unbilled(bills));

    Assert.Equal(
      edges,
      new JobBillSource(jobs, sequences).Edges(world.World).Count()
    );
  }

  // Fails when each step's tool is counted: the file of two steps reads 2.
  [Fact]
  public void A_tool_two_steps_of_a_job_use_is_kept_once() {
    using var world = new TestWorld();
    foreach (
      string code in new[]
      {
        "fanblower:fanboss",
        "fanblower:castfanboss",
        "fanblower:chips",
      }
    )
      world.RegisterItem(code);
    var (jobs, sequences, errors) = Load(
      boss: Boss.Replace("game:chisel-*", "fanblower:file-*")
    );
    Assert.Empty(errors);

    BillEdge edge = new JobBillSource(jobs, sequences).Edge(
      jobs.Resolved(jobs.Find("fanblower:workbench-vice/fanboss")!, world.World)
    )!;

    Assert.Equal(
      1,
      Assert.Single(edge.Inputs, i => i.Code == "fanblower:file-*").Quantity
    );
  }

  // Fails when a hand-step job that makes a part of the game enters the bill.
  [Fact]
  public void A_bill_leaves_out_a_part_of_the_game_made_by_hand() {
    using var world = new TestWorld();
    foreach (
      string code in new[]
      {
        "game:fanboss",
        "fanblower:castfanboss",
        "fanblower:chips",
      }
    )
      world.RegisterItem(code);
    var (jobs, sequences, errors) = Load(
      boss: Boss.Replace("\"fanblower:fanboss\"", "\"game:fanboss\"")
    );
    Assert.Empty(errors);

    Assert.Null(
      new JobBillSource(jobs, sequences).Edge(
        jobs.Resolved(
          jobs.Find("fanblower:workbench-vice/fanboss")!,
          world.World
        )
      )
    );
  }

  // Fails when a machine that names an undefined work schema takes jobs without a word.
  [Fact]
  public void An_undefined_work_schema_is_named_on_the_job() {
    Assert.Equal(
      "fanblower:config/jobs/press/disc.json: machine: fanblower:press names work schema 'strokes', which is not defined (craftsteps)",
      Assert.Single(Load(press: Press.Replace("craftsteps", "strokes")).Errors)
    );
    Assert.EndsWith(
      "which is not defined (craftsteps); did you mean 'craftsteps'?",
      Assert.Single(
        Load(press: Press.Replace("craftsteps", "craftstep")).Errors
      )
    );
  }

  // Fails when a file for an absent mod is read or complained of, or invert stops asking for absence.
  [Theory]
  [InlineData("""[{ "modid": "iiex" }]""", true)]
  [InlineData("""[{ "modid": "iiex" }, { "modid": "gone" }]""", false)]
  [InlineData("""[{ "modid": "gone", "invert": true }]""", true)]
  [InlineData("""[{ "modid": "iiex", "invert": true }]""", false)]
  public void DependsOn_skips_a_file_without_a_word(string depends, bool read) {
    var (jobs, _, errors) = Load(
      boss: Boss.Replace(
        "\"schema\": 1",
        $"\"schema\": 1, \"dependsOn\": {depends}"
      ),
      hasMod: id => id == "iiex"
    );

    Assert.Empty(errors);
    Assert.Equal(read, jobs.Find("fanblower:workbench-vice/fanboss") != null);
  }

  // Fails when an outside mod's process job file is passed over without a line.
  [Fact]
  public void A_process_job_file_is_named_with_the_wiki_page() {
    ICoreAPI api = FakeAssetApi.Create(
      "config/processjobs/",
      ("othermod:config/processjobs/shear.json", "{}")
    );

    CatalogueLoadReport report = JobLoader.Load(api);
    JobRegistry.Shared.Clear();

    Assert.Equal(
      "othermod:config/processjobs/shear.json: not read; write each job as a config/jobs file, "
        + "see the exlib wiki page Extending-Processes",
      Assert.Single(report.Errors)
    );
  }

  // Fails when a file of an old folder loads without a line, in a mod that ships new files beside it too (mutant:
  // the domains with a config/jobmachines file left out).
  [Fact]
  public void A_file_in_an_old_machining_folder_is_named_in_every_domain() {
    ICoreAPI api = FakeAssetApi.CreateTree(
      ("othermod:config/machinekinds/saw.json", "{}"),
      ("othermod:config/machiningjobs/saw.json", "{}"),
      ("movedmod:config/machinekinds/saw.json", "{}"),
      ("movedmod:config/machiningjobs/saw.json", "{}"),
      ("movedmod:config/jobmachines/saw.json", "{}"),
      ("movedmod:config/jobs/saw.json", "{}")
    );

    CatalogueLoadReport report = JobLoader.Load(api);
    JobRegistry.Shared.Clear();

    const string Told =
      ": no machine tool reads it; write each machine as a config/jobmachines file and each job as a "
      + "config/jobs file, see the exlib wiki page Extending-Processes";
    Assert.Equal(
      [
        "othermod:config/machinekinds/saw.json" + Told,
        "movedmod:config/machinekinds/saw.json" + Told,
        "othermod:config/machiningjobs/saw.json" + Told,
        "movedmod:config/machiningjobs/saw.json" + Told,
      ],
      report.Errors.Where(e => e.Contains("config/machin"))
    );
  }

  private const string Cutter = """
    { "schema": 1, "machine": "fanblower:cutter", "name": "fanblower:cutter-name",
      "action": "fanblower:cutter-action", "blocks": ["fanblower:cutter-*"], "work": "strokes" }
    """;

  private static string Crop(string name, string input) =>
    $$"""
      { "schema": 1, "id": "fanblower:cutter/{{name}}", "machine": "fanblower:cutter",
        "inputs": [{ "type": "item", "code": "fanblower:{{input}}" }],
        "outputs": [{ "type": "item", "code": "fanblower:pin" }] }
      """;

  private static Job Parsed(string json) {
    Assert.True(
      JobLoader.TryParseJob(
        new JsonObject(JObject.Parse(json)),
        "fanblower",
        out Job? job,
        out string? error
      ),
      error
    );
    return job!;
  }

  // Fails when a contributed clash is not reported, or a clash of two files is reported twice.
  [Fact]
  public void A_contributed_job_that_clashes_is_reported() {
    const string Dir = "fanblower:config/jobs/cutter/";
    ICoreAPI api = FakeAssetApi.CreateTree(
      ("fanblower:config/jobmachines/cutter.json", Cutter),
      ($"{Dir}chop.json", Crop("chop", "bar")),
      ($"{Dir}chop2.json", Crop("chop2", "bar"))
    );
    api.World.Returns((IWorldAccessor)null!);
    JobRegistry.Shared.ReplaceSchema(new StrokesWork());
    JobRegistry.Contributors.Register(_ =>
      Assert.Empty(
        JobRegistry.Shared.Contribute([
          Parsed(Crop("again", "bar")),
          Parsed(Crop("rod", "rod")),
          Parsed(Crop("rod2", "rod")),
        ])
      )
    );

    CatalogueLoadReport report = JobLoader.Load(api);
    JobRegistry.Contributors.Clear();
    JobRegistry.Shared.Clear();

    const string Same =
      "which works the same piece; the first in load order works";
    Assert.Equal(
      [
        $"{Dir}chop2.json: inputs: clashes with {Dir}chop.json, {Same}",
        $"fanblower:cutter/again: inputs: clashes with {Dir}chop.json, {Same}",
        $"fanblower:cutter/rod2: inputs: clashes with fanblower:cutter/rod, {Same}",
      ],
      report.Errors
    );
  }

  // Fails when an outside mod's die is passed over without a line, or each variant gets its own.
  [Fact]
  public void An_item_with_a_machinejob_is_named_once_with_the_wiki_page() {
    var world = new TestWorld();
    Item Die(string code, string attributes, string? metal = null) {
      var item = new Item {
        Code = new AssetLocation(code),
        Attributes = new JsonObject(JToken.Parse(attributes)),
      };
      if (metal != null)
        item.VariantStrict["metal"] = metal;
      item.Variant = new RelaxedReadOnlyDictionary<string, string>(
        item.VariantStrict
      );
      world.Register(item);
      return item;
    }
    const string Job = """{ "machinejob": { "machine": "nail" } }""";
    Die("othermod:die-iron", Job, "iron");
    Die("othermod:die-steel", Job, "steel");
    Die("othermod:punch", Job);
    Die("othermod:file", "{}");
    ICoreAPI api = FakeAssetApi.Create("config/jobs/");
    api.World.Returns(world.World);

    CatalogueLoadReport report = JobLoader.Load(api);
    JobRegistry.Shared.Clear();

    const string Says =
      "machinejob is not read; write each job as a config/jobs file, "
      + "see the exlib wiki page Extending-Processes";
    Assert.Equal(
      [$"othermod:die: {Says}", $"othermod:punch: {Says}"],
      report.Errors
    );
  }

  // Fails when a load stops running the code contributors, or the refill drops what they added.
  [Fact]
  public void A_contributor_runs_on_every_load() {
    ICoreAPI api = FakeAssetApi.Create("config/jobs/");
    int ran = 0;
    JobRegistry.Shared.ReplaceSchema(new StrokesWork());
    JobRegistry.Contributors.Register(_ => {
      ran++;
      Assert.True(
        JobLoader.TryParseMachine(
          new JsonObject(JObject.Parse(Cutter)),
          "fanblower",
          out JobMachine? machine,
          out string? error
        ),
        error
      );
      Assert.Null(JobRegistry.Shared.DefineMachine(machine!));
      Assert.Empty(
        JobRegistry.Shared.Contribute([Parsed(Crop("chop", "bar"))])
      );
    });

    JobLoader.Load(api);
    JobLoader.Load(api);
    bool kept = JobRegistry.Shared.Find("fanblower:cutter/chop") != null;
    JobRegistry.Contributors.Clear();
    JobRegistry.Shared.Clear();

    Assert.Equal(2, ran);
    Assert.True(kept);
  }

  // Fails when a job's line stops taking its machine's own words.
  [Fact]
  public void A_jobs_process_line_takes_the_machines_words() {
    var (jobs, _, _) = Load();

    ProcessEdge[] edges = [.. new JobTextSource(jobs).Edges(null!)];

    Assert.Equal(
      [
        "game:metalplate-iron",
        "game:metalplate-steel",
        "fanblower:castfanboss",
      ],
      edges.Select(e => e.Input)
    );
    Assert.Equal(
      ("fanblower:press-name", "fanblower:press-action"),
      (edges[0].Station, edges[0].Action)
    );
    Assert.Equal(
      ("iiex:vice", "iiex:vice-action"),
      (edges[2].Station, edges[2].Action)
    );
    Assert.Equal([2], edges[2].ActionArgs!);
    Assert.Equal(ExlibLang.ProcesstextCraft, edges[2].Process);
  }

  // Fails when a job names something the world lacks and nothing says so.
  [Theory]
  [InlineData(
    "fanblower:castfanboss",
    "fanblower:castfanbos",
    "inputs[0].code: no item matches 'fanblower:castfanbos'"
  )]
  [InlineData(
    "fanblower:castfanboss",
    "fanblower:cast*",
    "inputs[0].allowedVariants: 'fanblower:cast*' names no variants, so no page lists the job"
  )]
  [InlineData(
    "fanblower:file-*",
    "fanblower:rasp-*",
    "work.steps[1].tool: no item matches 'fanblower:rasp-*'"
  )]
  [InlineData(
    "game:hammer-*",
    "game:mallet-*",
    "work.steps[0].offhand: no item matches 'game:mallet-*'"
  )]
  [InlineData(
    "\"pose\": { \"origin\": [2.75, 20.5, 23.5], \"rotation\": [90, 0, 0], \"output\": [90, 0, 0] }",
    "\"turned\": true",
    "show.pose: is missing, seat 'vice' has none and 'fanblower:castfanboss' has no shape, so the piece is not drawn"
  )]
  public void What_the_world_lacks_is_named(
    string right,
    string wrong,
    string says
  ) {
    var world = new TestWorld();
    foreach (
      string code in new[]
      {
        "fanblower:castfanboss",
        "fanblower:fanboss",
        "fanblower:chips",
        "game:chisel-iron",
        "game:hammer-iron",
        "fanblower:file-iron",
      }
    )
      world.Register(new Item { Code = new AssetLocation(code) });
    string Audit(string boss) {
      JobRegistry jobs = Load(boss: boss).Jobs;
      return string.Join(
        "\n",
        JobAudit.Of(
          jobs.Find("fanblower:workbench-vice/fanboss")!,
          jobs,
          world.World
        )
      );
    }

    Assert.Equal("", Audit(Boss));
    Assert.Contains(right, Boss);
    Assert.Equal(says, Audit(Boss.Replace(right, wrong)));
  }

  // Fails when a cut that cannot be worked out is loaded without a line, or one that can gets a line.
  [Fact]
  public void A_cut_that_resolves_to_nothing_is_named_with_its_file() {
    const string Dir = "test:config/jobs/";
    var world = new TestWorld();
    foreach (string code in new[] { "test:blank", "test:plate", "test:part" })
      world.Register(new Item { Code = new AssetLocation(code) });
    CuttingMaterialRegistry.Shared.Contribute(
      new CuttingMaterialSet(1, [new CuttingMaterial("testium", 1f, 2f, 3f)])
    );
    static string Cut(string id, string piece, string work) =>
      $$"""
        {
          "schema": 1,
          "id": "test:{{id}}",
          "machine": "test:tool",
          "inputs": [{ "code": "test:{{piece}}" }],
          "outputs": [{ "code": "test:part" }],
          "work": { "step": "turn"{{work}} }
        }
        """;
    ICoreAPI api = FakeAssetApi.CreateTree(
      (
        "test:config/jobmachines/tool.json",
        """
        {
          "schema": 1,
          "machine": "test:tool",
          "name": "test:name",
          "action": "test:action",
          "blocks": ["test:tool"],
          "work": "machining",
          "data": {
            "ratedSpeed": 5,
            "steps": { "turn": { "motion": "rotary", "power": 800, "tooling": "cutter" } }
          }
        }
        """
      ),
      (
        $"{Dir}good.json",
        Cut("good", "blank", """, "material": "testium", "removed": 1""")
      ),
      (
        $"{Dir}lost.json",
        Cut("lost", "plate", """, "material": "tinfoil", "removed": 1""")
      )
    );
    api.World.Returns(world.World);
    JobRegistry.Shared.ReplaceSchema(new MachiningWork());

    CatalogueLoadReport report = JobLoader.Load(api);
    JobRegistry.Shared.Clear();

    Assert.Equal(
      [
        $"{Dir}lost.json: work: 'test:plate': unknown cutting material 'tinfoil'",
      ],
      report.Errors
    );
  }

  private sealed class Throwing : IJobWorkSchema {
    public string Id => "throwing";
    public IReadOnlyList<string> Reads { get; } = [];

    public bool Check(
      Job job,
      JobMachine machine,
      out string? field,
      out string? error
    ) {
      if (job.Id.EndsWith("/bad", StringComparison.Ordinal))
        throw new OverflowException("too big a number");
      (field, error) = (null, null);
      return true;
    }

    public bool CheckMachine(
      JobMachine machine,
      out string? field,
      out string? error
    ) {
      if (machine.Key == "fanblower:odd")
        throw new InvalidCastException("no such cast");
      (field, error) = (null, null);
      return true;
    }

    public int Steps(Job job) => 0;

    public void Accept(JobMachine machine, IReadOnlyList<Job> jobs) { }
  }

  // Fails when a schema's throw leaves the load (mutant: either catch of JobRegistry gone).
  [Fact]
  public void A_schema_that_throws_refuses_its_file_and_the_rest_load() {
    var registry = new JobRegistry();
    registry.DefineSchema(new Throwing());
    string press = Cutter.Replace("\"strokes\"", "\"throwing\"");

    List<string> errors = JobLoader.Load(
      [
        ("fanblower:odd.json", press.Replace(":cutter\",", ":odd\",")),
        ("fanblower:cutter.json", press),
      ],
      [
        ("fanblower:bad.json", Crop("bad", "bar")),
        ("fanblower:good.json", Crop("good", "rod")),
      ],
      out int accepted,
      registry
    );

    Assert.Equal(
      [
        "fanblower:odd.json: data: work schema 'throwing' could not check it: no such cast",
        "fanblower:bad.json: work: work schema 'throwing' could not check it: too big a number",
      ],
      errors
    );
    Assert.Equal(1, accepted);
    Assert.NotNull(registry.Find("fanblower:cutter/good"));
  }

  // Fails when a job file whose output is nothing in the game is accepted (mutant: Unmade not handed to the load).
  [Fact]
  public void A_job_whose_output_does_not_exist_is_refused() {
    const string Dir = "fanblower:config/jobs/cutter/";
    var world = new TestWorld();
    foreach (string code in new[] { "bar", "rod", "pin" })
      world.Register(
        new Item { Code = new AssetLocation("fanblower:" + code) }
      );
    ICoreAPI api = FakeAssetApi.CreateTree(
      ("fanblower:config/jobmachines/cutter.json", Cutter),
      (
        $"{Dir}bad.json",
        Crop("bad", "bar").Replace("fanblower:pin", "fanblower:pim")
      ),
      ($"{Dir}good.json", Crop("good", "rod"))
    );
    api.World.Returns(world.World);
    JobRegistry.Shared.ReplaceSchema(new StrokesWork());

    CatalogueLoadReport report = JobLoader.Load(api);
    bool bad = JobRegistry.Shared.Find("fanblower:cutter/bad") != null;
    bool good = JobRegistry.Shared.Find("fanblower:cutter/good") != null;
    JobRegistry.Shared.Clear();

    Assert.Equal(
      $"{Dir}bad.json: outputs[0].code: no item matches 'fanblower:pim'",
      Assert.Single(report.Errors)
    );
    Assert.Equal((false, true), (bad, good));
  }

  private static JObject SchemaFile(string name) {
    return JObject.Parse(
      File.ReadAllText(Path.Combine(LibTree.Root, "build", "schemas", name))
    );
  }

  private static void SameKeys(
    IEnumerable<string> loader,
    JToken node,
    params string[] more
  ) =>
    Assert.Equal(
      loader.Concat(more).Order(),
      ((JObject)node["properties"]!).Properties().Select(p => p.Name).Order()
    );

  private const string Turning = """
    { "schema": 1, "machine": "fanblower:lathe", "name": "fanblower:lathe-name", "action": "fanblower:lathe-action",
      "blocks": ["fanblower:lathe-*"], "work": "turning",
      "seats": { "chock": {}, "chockshaped": {},
        "arbor": { "parent": "Table", "scale": 0.5, "centres": true,
          "hides": ["Table", "Stop"] } },
      "data": { "ratedSpeed": 1 } }
    """;

  private const string Gear = """
    { "schema": 1, "id": "fanblower:lathe/gear", "machine": "fanblower:lathe",
      "inputs": [{ "type": "item", "code": "fanblower:blank" }],
      "outputs": [{ "type": "item", "code": "fanblower:gear" }],
      "show": { "seat": "chock", "outputSeat": "chockshaped" } }
    """;

  private sealed class TurningWork : IJobWorkSchema {
    public string Id => "turning";

    public IReadOnlyList<string> Reads { get; } =
    ["show.seat", "show.outputSeat", "show.stroke", "show.tooling"];

    public bool Check(
      Job job,
      JobMachine machine,
      out string? field,
      out string? error
    ) {
      (field, error) = (null, null);
      return true;
    }

    public bool CheckMachine(
      JobMachine machine,
      out string? field,
      out string? error
    ) {
      bool rated = machine.Data?["ratedSpeed"].Exists == true;
      (field, error) = rated
        ? (null, (string?)null)
        : ("data.ratedSpeed", "is missing");
      return rated;
    }

    public int Steps(Job job) => 0;

    public void Accept(JobMachine machine, IReadOnlyList<Job> jobs) { }
  }

  private static (JobRegistry Jobs, List<string> Errors) Turn(
    string machine = Turning,
    string gear = Gear
  ) {
    var registry = new JobRegistry();
    registry.DefineSchema(new TurningWork());
    List<string> errors = JobLoader.Load(
      [("fanblower:config/jobmachines/lathe.json", machine)],
      [("fanblower:config/jobs/lathe/gear.json", gear)],
      out _,
      registry
    );
    return (registry, errors);
  }

  // Fails when a seat's parent, scale, centres or hides is lost, or a seat that sets none does not read as whole size,
  // not centred, riding on nothing and hiding nothing.
  [Fact]
  public void A_seat_holds_its_parent_scale_centres_and_hides() {
    var (jobs, errors) = Turn();

    Assert.Empty(errors);
    var seats = jobs.Machine("fanblower:lathe")!.Seats;
    Assert.Equal(
      ("Table", 0.5f, true),
      (seats["arbor"].Parent, seats["arbor"].Scale, seats["arbor"].Centres)
    );
    Assert.Equal(
      (null, 1f, false),
      (seats["chock"].Parent, seats["chock"].Scale, seats["chock"].Centres)
    );
    Assert.Equal(["Table", "Stop"], seats["arbor"].Hides);
    Assert.Null(seats["chock"].Hides);
  }

  // Fails when a seat's even axis is not read, or one that names none is not even along z.
  [Theory]
  [InlineData("\"evenAlong\": \"x\"", EnumAxis.X)]
  [InlineData("\"evenAlong\": \"y\"", EnumAxis.Y)]
  [InlineData("\"evenAlong\": \"z\"", EnumAxis.Z)]
  [InlineData("", EnumAxis.Z)]
  public void A_seat_names_the_axis_its_pieces_are_even_along(
    string field,
    EnumAxis axis
  ) {
    var (jobs, errors) = Turn(
      Turning.Replace("\"chock\": {}", $"\"chock\": {{ {field} }}")
    );

    Assert.Empty(errors);
    Assert.Equal(
      axis,
      jobs.Machine("fanblower:lathe")!.Seats["chock"].EvenAlong
    );
  }

  // Fails when another word is taken for an axis.
  [Theory]
  [InlineData("\"X\"", "is not x, y or z")]
  [InlineData("\"across\"", "is not x, y or z")]
  [InlineData("1", "is not a text")]
  public void A_seat_even_along_no_axis_is_refused(string value, string error) {
    var (jobs, errors) = Turn(
      Turning.Replace(
        "\"chock\": {}",
        $"\"chock\": {{ \"evenAlong\": {value} }}"
      )
    );

    Assert.Null(jobs.Machine("fanblower:lathe"));
    Assert.Contains(
      errors,
      e =>
        e.Contains($"seats.chock.evenAlong: {error}", StringComparison.Ordinal)
    );
  }

  // Fails when a fault in the new fields of a job is let through: an output seat the machine lacks, or tooling out of
  // frame order.
  [Theory]
  [InlineData(
    "\"chockshaped\"",
    "\"jaws\"",
    "show.outputSeat: 'jaws' is not one fanblower:lathe offers (chock, chockshaped, arbor)"
  )]
  [InlineData(
    "\"seat\": \"chock\"",
    "\"tooling\": []",
    "show.tooling: names no tool"
  )]
  [InlineData(
    "\"seat\": \"chock\"",
    "\"tooling\": [\"a\"]",
    "show.tooling[0]: is not an object"
  )]
  [InlineData(
    "\"seat\": \"chock\"",
    "\"tooling\": [{ \"tool\": \"a\" }]",
    "show.tooling[0].from: is missing"
  )]
  [InlineData(
    "\"seat\": \"chock\"",
    "\"tooling\": [{ \"from\": 0 }]",
    "show.tooling[0].tool: is missing"
  )]
  [InlineData(
    "\"seat\": \"chock\"",
    "\"tooling\": [{ \"from\": 0, \"tool\": \"a\", \"to\": 3 }]",
    "show.tooling[0].to: is not a key here (from, tool)"
  )]
  [InlineData(
    "\"seat\": \"chock\"",
    "\"tooling\": [{ \"from\": 1, \"tool\": \"a\" }]",
    "show.tooling[0].from: 1 is not 0, where the first starts"
  )]
  [InlineData(
    "\"seat\": \"chock\"",
    "\"tooling\": [{ \"from\": 0, \"tool\": \"a\" }, { \"from\": 9, \"tool\": \"b\" }, { \"from\": 4, \"tool\": \"c\" }]",
    "show.tooling[2].from: 4 is not above 9, the one before it"
  )]
  [InlineData(
    "\"seat\": \"chock\"",
    "\"tooling\": [{ \"from\": 0, \"tool\": \"a\" }, { \"from\": 0, \"tool\": \"b\" }]",
    "show.tooling[1].from: 0 is not above 0, the one before it"
  )]
  public void A_fault_in_a_machine_tools_job_is_named(
    string right,
    string wrong,
    string says
  ) {
    Assert.Contains(right, Gear);
    var (jobs, errors) = Turn(gear: Gear.Replace(right, wrong));

    Assert.StartsWith(
      $"fanblower:config/jobs/lathe/gear.json: {says}",
      Assert.Single(errors)
    );
    Assert.Empty(jobs.Jobs);
  }

  // Fails when a seat scale of 0 or a machine's data its work schema refuses is let through.
  [Theory]
  [InlineData(
    "\"scale\": 0.5",
    "\"scale\": 0",
    "seats.arbor.scale: is not above 0"
  )]
  [InlineData("\"ratedSpeed\"", "\"speed\"", "data.ratedSpeed: is missing")]
  public void A_machine_its_fields_or_schema_refuse_is_not_declared(
    string right,
    string wrong,
    string says
  ) {
    Assert.Contains(right, Turning);
    var (jobs, errors) = Turn(machine: Turning.Replace(right, wrong));

    Assert.Equal($"fanblower:config/jobmachines/lathe.json: {says}", errors[0]);
    Assert.Null(jobs.Machine("fanblower:lathe"));
  }

  // Fails when the loader accepts a key the schema files lack, or the other way round.
  [Fact]
  public void The_schema_files_hold_the_keys_the_loader_accepts() {
    JObject job = SchemaFile("jobs.1.json");
    SameKeys(JobLoader.JobKeys, job, "dependsOn");
    SameKeys(JobLoader.StackKeys, job["$defs"]!["stack"]!);
    SameKeys(JobLoader.NeedsKeys, job["$defs"]!["needs"]!);
    SameKeys(JobLoader.ShowKeys, job["$defs"]!["show"]!);
    SameKeys(JobLoader.PoseKeys, job["$defs"]!["pose"]!);
    SameKeys(JobLoader.ToolingKeys, job["$defs"]!["tooling"]!);
    SameKeys(
      JobLoader.BoxesKeys,
      job["$defs"]!["show"]!["properties"]!["boxes"]!
    );
    JObject machine = SchemaFile("jobmachines.1.json");
    SameKeys(JobLoader.MachineKeys, machine, "dependsOn");
    SameKeys(JobLoader.SeatKeys, machine["$defs"]!["seat"]!);
    Assert.Equal(
      JobLoader.Departments,
      machine["properties"]!["department"]!["enum"]!.Values<string>()
    );
  }
}
