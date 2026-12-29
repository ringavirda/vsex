using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Tests.Machining;

/// <summary>The <c>machining</c> work schema over files made here: what it refuses, what it builds and which jobs of
/// one machine it reports and drops.</summary>
/// <remarks>Fails when a refused field is let through, a default is changed, or a clashing job is not reported or is
/// kept among the machine's cuts.</remarks>
public sealed class MachiningWorkTests {
  private const string Machine = """
    {
      "schema": 1,
      "machine": "test:tool",
      "name": "test:name",
      "action": "test:action",
      "blocks": ["test:tool-*"],
      "work": "machining",
      "seats": {
        "chuck": { "origin": [1, 2, 3], "rotation": [0, 0, 90], "parent": "Bed", "scale": 0.5 },
        "rest": {}
      },
      "data": {
        "ratedSpeed": 5,
        "spindle": { "axis": "x", "through": [0, 2, 3], "degPerSecond": 90 },
        "steps": {
          "turn": { "motion": "rotary", "power": 800, "tooling": "cutter", "envelope": { "across": 8, "length": 40 } },
          "plane": { "motion": "reciprocating", "power": 500, "tooling": "cutter" }
        }
      }
    }
    """;

  private const string Cut = """
    {
      "schema": 1,
      "id": "test:cut",
      "machine": "test:tool",
      "inputs": [{ "code": "test:blank" }],
      "outputs": [{ "code": "test:part" }],
      "show": { "seat": "chuck" },
      "work": { "step": "turn" }
    }
    """;

  private static (MachiningWork Work, List<string> Errors) Load(
    string machine,
    params string[] jobs
  ) {
    var work = new MachiningWork();
    var registry = new JobRegistry();
    registry.DefineSchema(work);
    List<string> errors = JobLoader.Load(
      [("test:config/jobmachines/tool.json", machine)],
      jobs.Select((j, i) => ($"test:config/jobs/{i}.json", j)),
      out _,
      registry
    );
    return (work, errors);
  }

  private static string With(string json, string path, string? value) {
    JObject root = JObject.Parse(json);
    string[] parts = path.Split('.');
    JObject node = root;
    foreach (string part in parts[..^1])
      node = node[part] as JObject ?? (JObject)(node[part] = new JObject());
    if (value == null)
      node.Remove(parts[^1]);
    else
      node[parts[^1]] = JToken.Parse(value);
    return root.ToString();
  }

  [Theory]
  [InlineData("data", null, "data")]
  [InlineData("data.speed", "1", "data.speed")]
  [InlineData("data.ratedSpeed", null, "data.ratedSpeed")]
  [InlineData("data.ratedSpeed", "0", "data.ratedSpeed")]
  [InlineData("data.standing", "-1", "data.standing")]
  [InlineData("data.feed", "\"hand\"", "data.feed")]
  [InlineData("data.pieceControl", "3", "data.pieceControl")]
  [InlineData("data.spindle", "1", "data.spindle")]
  [InlineData("data.spindle.rate", "1", "data.spindle.rate")]
  [InlineData("data.spindle.axis", "\"w\"", "data.spindle.axis")]
  [InlineData("data.spindle.through", "[1, 2]", "data.spindle.through")]
  [InlineData("data.spindle.degPerSecond", "0", "data.spindle.degPerSecond")]
  [InlineData("data.stroke", "2", "data.stroke")]
  [InlineData("data.stroke.length", "1", "data.stroke.length")]
  [InlineData("data.stroke.turns", "0", "data.stroke.turns")]
  [InlineData("data.stroke.turns", "\"2\"", "data.stroke.turns")]
  [InlineData("data.stroke.index", "1", "data.stroke.index")]
  [InlineData("data.stroke.index", "-0.1", "data.stroke.index")]
  [InlineData("data.stroke.index", "\"0\"", "data.stroke.index")]
  [InlineData("data.steps", "{}", "data.steps")]
  [InlineData("data.steps.turn", "1", "data.steps.turn")]
  [InlineData("data.steps.turn.anchor", "\"chuck\"", "data.steps.turn.anchor")]
  [InlineData("data.steps.turn.motion", "\"swing\"", "data.steps.turn.motion")]
  [InlineData("data.steps.turn.power", "0", "data.steps.turn.power")]
  [InlineData("data.steps.turn.tooling", null, "data.steps.turn.tooling")]
  [InlineData("data.steps.turn.envelope", "1", "data.steps.turn.envelope")]
  [InlineData(
    "data.steps.turn.envelope.wide",
    "1",
    "data.steps.turn.envelope.wide"
  )]
  [InlineData(
    "data.steps.turn.envelope.length",
    "0",
    "data.steps.turn.envelope.length"
  )]
  public void A_machine_with_a_bad_field_is_refused_by_name(
    string path,
    string? value,
    string field
  ) {
    (_, List<string> errors) = Load(With(Machine, path, value));

    Assert.StartsWith(
      $"test:config/jobmachines/tool.json: {field}: ",
      Assert.Single(errors)
    );
  }

  [Theory]
  [InlineData("work", null, "work")]
  [InlineData("work.speed", "1", "work.speed")]
  [InlineData("work.step", null, "work.step")]
  [InlineData("work.step", "\"drill\"", "work.step")]
  [InlineData("work.material", "1", "work.material")]
  [InlineData("work.diagram", "\"\"", "work.diagram")]
  [InlineData("work.removed", "0", "work.removed")]
  [InlineData("work.length", "-1", "work.length")]
  [InlineData("work.across", "\"8\"", "work.across")]
  [InlineData("work.strokes", "0", "work.strokes")]
  [InlineData("work.teeth", "1.5", "work.teeth")]
  [InlineData("work.wear", "-1", "work.wear")]
  [InlineData("work.turnAt", "1", "work.turnAt")]
  [InlineData("work.cuts", "1", "work.cuts")]
  [InlineData("work.cuts", "[[1, 2, 0]]", "work.cuts[0]")]
  [InlineData(
    "inputs",
    "[{ \"code\": \"test:blank\", \"quantity\": 2 }]",
    "inputs"
  )]
  [InlineData(
    "outputs",
    "[{ \"code\": \"test:a\" }, { \"code\": \"test:b\" }]",
    "outputs"
  )]
  [InlineData(
    "byproducts",
    "[{ \"type\": \"metal\", \"code\": \"iron\", \"quantity\": 5 }]",
    "byproducts[0].type"
  )]
  [InlineData("show.filling", "\"test:x\"", "show.filling")]
  public void A_job_with_a_bad_field_is_refused_by_name(
    string path,
    string? value,
    string field
  ) {
    (MachiningWork work, List<string> errors) = Load(
      Machine,
      With(Cut, path, value)
    );

    Assert.StartsWith(
      $"test:config/jobs/0.json: {field}: ",
      Assert.Single(errors)
    );
    Assert.Empty(work.JobsOf("test:tool"));
  }

  [Fact]
  public void A_bare_machine_reads_its_defaults() {
    (MachiningWork work, List<string> errors) = Load(Machine, Cut);

    Assert.Empty(errors);
    MachineKind kind = work.KindOf("TEST:tool")!;
    Assert.Equal(MachineFeed.Held, kind.Feed);
    Assert.Equal(0f, kind.StandingNm);
    Assert.Null(kind.PieceControl);
    Assert.Empty(kind.Mounts);
    Assert.Equal(["turn", "plane"], kind.Steps.Select(s => s.Step));
    Assert.Equal(CutMotion.Reciprocating, kind.StepOf("plane")!.Motion);
    Assert.Null(kind.StepOf("plane")!.Envelope);
    Assert.Equal(new MachineEnvelope(8, 40), kind.StepOf("turn")!.Envelope);
    Assert.Equal(
      new MachineAnchor("chuck", new(1, 2, 3), new(0, 0, 90), 0.5f) {
        Parent = "Bed",
      },
      kind.Anchors[0]
    );
    Assert.Equal(
      new MachineAnchor("rest", default, default, 1f),
      kind.Anchors[1]
    );
    Assert.Equal(
      new MachineSpindle(
        Vintagestory.API.MathTools.EnumAxis.X,
        new(0, 2, 3),
        90
      ),
      kind.Spindle
    );
    Assert.Equal(new MachineStroke(1f, 0f), kind.Stroke);
    MachiningJob cut = Assert.Single(work.JobsOf("test:tool"));
    Assert.Equal(MachiningJob.DefaultWear, cut.Wear);
    Assert.Equal(0, cut.MinTier);
    Assert.Null(cut.Removed);
    Assert.Empty(cut.Cuts);
  }

  [Fact]
  public void A_job_becomes_the_cut_it_declares() {
    string job = With(
      With(
        With(
          Cut,
          "work",
          """
          { "step": "turn", "material": "castiron", "removed": 1.5, "length": 30, "across": 6,
            "cuts": [[1, 9, 2.5]], "strokes": 7, "teeth": 3, "turnAt": 0.5, "diagram": "test:sheet", "wear": 2 }
          """
        ),
        "needs",
        """{ "tier": 2 }"""
      ),
      "byproducts",
      """[{ "code": "test:chips", "quantity": 4 }]"""
    );
    job = With(job, "show.clip", "\"feed\"");

    (MachiningWork work, List<string> errors) = Load(Machine, job);

    Assert.Empty(errors);
    MachiningJob cut = Assert.Single(work.JobsOf("test:tool"));
    Assert.Equal(
      ("turn", "test:blank", "test:part", 1, "castiron", 1.5f, 2, 2),
      (
        cut.Step,
        cut.Input,
        cut.Output,
        cut.Count,
        cut.Material,
        cut.Removed,
        cut.MinTier,
        cut.Wear
      )
    );
    Assert.Equal(
      ("test:sheet", "feed", 30f, 6f, 7, 3, 0.5f),
      (
        cut.Fixture,
        cut.Clip,
        cut.Length,
        cut.Across,
        cut.Strokes,
        cut.Teeth,
        cut.TurnAt
      )
    );
    Assert.Equal([new MachiningCut(1, 9, 2.5f)], cut.Cuts);
    Assert.Equal([new MachiningByproduct("test:chips", 4)], cut.Byproducts);
    Assert.Equal(["test:tool"], cut.Machines);
  }

  // The second job takes the first's part back to the machine, or takes its blank again.
  [Theory]
  [InlineData("test:part", "show.seat", "\"rest\"", "show.seat", "test:part")]
  [InlineData(
    "test:blank",
    "show.carrier",
    "\"test:dog\"",
    "show.seat",
    "test:blank"
  )]
  [InlineData(
    "test:blank",
    "show.boxes",
    "{ \"blank\": [[0, 0, 0, 1, 1, 1]] }",
    "show.seat",
    "test:blank"
  )]
  [InlineData("test:blank", "show.outputTurn", "[270, 0, 0]", null, null)]
  public void Two_jobs_that_pose_one_item_differently_are_both_named(
    string input,
    string path,
    string value,
    string? field,
    string? item
  ) {
    string second = With(
      With(
        With(
          With(Cut, "id", "\"test:again\""),
          "inputs",
          $"[{{ \"code\": \"{input}\" }}]"
        ),
        "outputs",
        "[{ \"code\": \"test:other\" }]"
      ),
      "work",
      "{ \"step\": \"plane\" }"
    );

    (MachiningWork work, List<string> errors) = Load(
      Machine,
      Cut,
      With(second, path, value)
    );

    Assert.Equal(
      field == null
        ? []
        :
        [
          $"test:config/jobs/1.json: {field}: clashes with test:config/jobs/0.json, which poses '{item}' differently; the first in load order works",
        ],
      errors
    );
    Assert.Equal(
      field == null ? ["test:part", "test:other"] : ["test:part"],
      work.JobsOf("test:tool").Select(j => j.Output)
    );
  }

  [Fact]
  public void A_copy_of_a_job_is_named_and_dropped() {
    (MachiningWork work, List<string> errors) = Load(
      Machine,
      Cut,
      With(Cut, "id", "\"test:again\"")
    );

    Assert.StartsWith(
      "test:config/jobs/1.json: work: clashes with test:config/jobs/0.json",
      Assert.Single(errors)
    );
    Assert.Single(work.JobsOf("test:tool"));
  }

  // The second job clashes with the first; the third clashes with the second alone.
  [Fact]
  public void A_dropped_job_stands_in_no_later_jobs_way() {
    string Under(string id, string output, string? diagram) =>
      With(
        With(
          With(Cut, "id", $"\"{id}\""),
          "outputs",
          $"[{{ \"code\": \"{output}\" }}]"
        ),
        "work.diagram",
        diagram == null ? null : $"\"{diagram}\""
      );

    (MachiningWork work, List<string> errors) = Load(
      Machine,
      Under("test:one", "test:one", "test:a"),
      Under("test:two", "test:two", null),
      Under("test:three", "test:three", "test:b")
    );

    Assert.Single(errors);
    Assert.Equal(
      ["test:one", "test:three"],
      work.JobsOf("test:tool").Select(j => j.Output)
    );
  }

  [Fact]
  public void A_finished_part_turned_two_ways_is_reported() {
    string second = With(
      With(
        With(Cut, "id", "\"test:again\""),
        "inputs",
        "[{ \"code\": \"test:other\" }]"
      ),
      "show.outputTurn",
      "[270, 0, 0]"
    );

    (_, List<string> errors) = Load(Machine, Cut, second);

    Assert.Contains(
      "test:config/jobs/1.json: show.outputSeat: clashes with test:config/jobs/0.json, which poses 'test:part' differently",
      Assert.Single(errors)
    );
  }

  // Fails when JobRegistry.Put takes a new schema without handing it the accepted jobs: in singleplayer the client's
  // mods define theirs after the server has loaded, and no machine tool would take a piece.
  [Fact]
  public void A_schema_defined_after_the_load_has_the_loaded_jobs() {
    var registry = new JobRegistry();
    registry.DefineSchema(new MachiningWork());
    JobLoader.Load(
      [("test:config/jobmachines/tool.json", Machine)],
      [("test:config/jobs/0.json", Cut)],
      out _,
      registry
    );
    var second = new MachiningWork();

    registry.DefineSchema(second);

    Assert.Same(second, registry.Schema(MachiningWork.SchemaId));
    Assert.Single(second.JobsOf("test:tool"));
  }

  [Theory]
  [InlineData(null, null, true)]
  [InlineData("test:a", null, true)]
  [InlineData("test:a", "test:a", true)]
  [InlineData("test:a", "test:b", false)]
  public void Two_cuts_of_one_piece_under_one_diagram_are_reported(
    string? one,
    string? other,
    bool clash
  ) {
    string first = one == null ? Cut : With(Cut, "work.diagram", $"\"{one}\"");
    string second = With(
      With(Cut, "id", "\"test:again\""),
      "outputs",
      "[{ \"code\": \"test:other\" }]"
    );
    if (other != null)
      second = With(second, "work.diagram", $"\"{other}\"");

    (MachiningWork work, List<string> errors) = Load(Machine, first, second);

    Assert.Equal(clash ? 1 : 2, work.JobsOf("test:tool").Count);
    Assert.Equal(
      clash
        ?
        [
          "test:config/jobs/1.json: work: clashes with test:config/jobs/0.json, which works the same piece by the same step and diagram; the first in load order works",
        ]
        : [],
      errors
    );
  }
}
