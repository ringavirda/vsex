using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Bills;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace ExpandedLib.Tests.Casting;

/// <summary>The <c>casting</c> work schema, read from the files of a foreign mod, <c>fanblower</c>.</summary>
[Collection("WorldState")]
public sealed class CastingWorkTests : IDisposable {
  public CastingWorkTests() {
    MetalRegistry.Clear();
    MetalRegistry.Register(
      new MetalDef { Code = "castiron", MoltenItem = "fanblower:ingot-iron" }
    );
  }

  public void Dispose() => MetalRegistry.Clear();

  private const string Machine = """
    { "schema": 1, "machine": "fanblower:box", "name": "fanblower:box-name", "action": "fanblower:box-action",
      "blocks": ["fanblower:box-*"], "department": "foundry", "work": "casting",
      "data": { "moulds": ["open", "closed"], "surface": "exlib:casting/filling",
        "sand": { "base": "fanblower:base", "half": "fanblower:half", "item": "fanblower:sand" } } }
    """;

  private const string Filling = "fanblower:casting/vanes";

  private const string Vanes = """
    { "schema": 1, "id": "fanblower:box/vanes", "machine": "fanblower:box",
      "inputs": [{ "type": "metal", "code": "castiron", "quantity": 200 }],
      "outputs": [{ "code": "fanblower:vane", "quantity": 2 }],
      "needs": { "tool": "fanblower:pattern-vanes", "temperature": 1300 },
      "show": { "filling": "fanblower:casting/vanes" },
      "work": { "metals": ["fanblower:ingot-iron"], "mould": "closed", "fill": "pairs", "core": "fanblower:core",
        "share": 40, "exposure": 1.5, "right": { "pieces": 1, "fill": "chain", "share": 10, "exposure": 2 } } }
    """;

  private const string Mold = """
    { "output": { "type": "item", "code": "fanblower:vane" }, "units": 100, "minPourTemp": 1300,
      "metals": ["fanblower:ingot-iron"],
      "stations": [ { "size": "fanblower:box", "shape": "fanblower:casting/vanes", "pieces": 2, "mould": "closed",
        "fill": "pairs", "core": "fanblower:core", "share": 40, "exposure": 1.5,
        "cavity": [ { "x1": 0, "y1": 0, "z1": 0, "x2": 1, "y2": 1, "z2": 1 },
                    { "x1": 2, "y1": 0, "z1": 0, "x2": 3, "y2": 1, "z2": 1 } ],
        "right": { "pieces": 1, "fill": "chain", "share": 10, "exposure": 2,
          "cavity": [ { "x1": 4, "y1": 0, "z1": 0, "x2": 5, "y2": 1, "z2": 1 } ] } } ] }
    """;

  // The boxes of the typed mold stand as the metal of the filling and of its right twin.
  private static JToken Declared() => TestFillings.Declare(JToken.Parse(Mold));

  private static (JobRegistry Jobs, List<string> Errors) Load(
    string machine,
    params string[] jobs
  ) {
    var registry = new JobRegistry();
    registry.DefineSchema(new CastingWork());
    List<string> errors = JobLoader.Load(
      [("fanblower:config/jobmachines/box.json", machine)],
      jobs.Select((json, i) => ($"fanblower:config/jobs/box/j{i}.json", json)),
      out _,
      registry
    );
    return (registry, errors);
  }

  private static string With(string json, string path, string? value) {
    JObject root = JObject.Parse(json);
    string[] steps = path.Split('.');
    JObject node = root;
    foreach (string step in steps[..^1])
      node = node[step] is JArray list
        ? (JObject)list[0]
        : (JObject)node[step]!;
    if (value == null)
      node.Remove(steps[^1]);
    else
      node[steps[^1]] = JToken.Parse(value);
    return root.ToString();
  }

  // Fails when a figure of the job or of the station's data is dropped or read into another on the way to the spec
  // (mutants: 'core' left out of the station node; units taken as the whole input).
  [Fact]
  public void A_job_builds_the_spec_the_same_figures_give_as_a_station_entry() {
    JToken mold = Declared();
    var (jobs, errors) = Load(Machine, Vanes);
    Assert.Empty(errors);
    JobMachine machine = jobs.Machine("fanblower:box")!;
    Assert.True(CastingWork.TryKind(machine, out var kind, out _, out _));
    Assert.Equal([MouldKind.Open, MouldKind.Closed], kind!.Moulds);
    Assert.Equal(
      new CastingStationKind(
        "fanblower:box",
        kind.Moulds,
        "fanblower:base",
        "fanblower:half",
        "fanblower:sand",
        "fanblower:box-name",
        "fanblower:box-*",
        "exlib:casting/filling"
      ),
      kind
    );
    Assert.True(
      CastingTestData.TryParse(
        new JsonObject(mold),
        "fanblower:box",
        jobs,
        out MoldSpec? entry,
        out string? why
      ),
      why
    );
    string[] metals = ["fanblower:ingot-iron"];
    MoldSpec parsed = entry! with {
      Metals = metals,
      Right = entry.Right! with { Metals = metals },
    };

    Assert.True(
      CastingWork.TryMold(
        jobs.Jobs.Single(),
        machine,
        out MoldSpec? built,
        out _,
        out string? error
      ),
      error
    );

    Assert.Equal(200, built!.Capacity);
    Assert.Equal(1, built.Right!.Pieces);
    Assert.Equivalent(parsed, built, strict: true);
  }

  // Fails when a check of the job is dropped: each row is refused by that check alone (mutant: an unknown mould
  // accepted).
  [Theory]
  [InlineData("inputs", """[{ "code": "fanblower:ingot" }]""", "inputs")]
  [InlineData(
    "outputs",
    """[{ "code": "fanblower:vane" }, { "code": "fanblower:vane" }]""",
    "outputs"
  )]
  [InlineData(
    "byproducts",
    """[{ "code": "fanblower:scrap" }]""",
    "byproducts"
  )]
  [InlineData("needs.tool", null, "needs.tool")]
  [InlineData("needs.tool", "\"fanblower:pattern-*\"", "needs.tool")]
  [InlineData("needs.tier", "2", "needs.tier")]
  [InlineData("show.filling", null, "show.filling")]
  [InlineData("show.filling", "\"fanblower:casting/none\"", "show.filling")]
  [InlineData("outputs.quantity", "3", "inputs[0].quantity")]
  [InlineData("work.pieces", "2", "work.pieces")]
  [InlineData("work.mould", "\"lost\"", "work.mould")]
  [InlineData("work.fill", "\"all\"", "work.fill")]
  [InlineData("work.core", "\"\"", "work.core")]
  [InlineData("work.share", "-1", "work.share")]
  [InlineData("work.exposure", "\"much\"", "work.exposure")]
  [InlineData("work.metals", "[\"iron\"]", "work.metals")]
  [InlineData("work.right.mould", "\"open\"", "work.right.mould")]
  [InlineData("work.right.pieces", "0", "work.right.pieces")]
  [InlineData("work.right.fill", "\"rows\"", "work.right.fill")]
  [InlineData("work.right.share", "-1", "work.right.share")]
  [InlineData("work.exposure", "1e39", "work.exposure")]
  [InlineData("work.right.exposure", "1e39", "work.right.exposure")]
  [InlineData("needs.temperature", "1e39", "needs.temperature")]
  [InlineData("inputs.code", "\"castrion\"", "inputs[0].code")]
  [InlineData("work.metals", "[\"fanblower:ingot-lead\"]", "work.metals")]
  public void A_bad_field_of_a_job_is_refused_by_name(
    string path,
    string? value,
    string field
  ) {
    Declared();

    var (jobs, errors) = Load(Machine, With(Vanes, path, value));

    Assert.Empty(jobs.Jobs);
    Assert.Contains($"j0.json: {field}: ", Assert.Single(errors));
  }

  // Fails when a job without a 'work' block is refused or takes other than the defaults (mutant: a missing block
  // refused).
  [Fact]
  public void A_job_without_a_work_block_takes_the_defaults() {
    // A filling without a right twin.
    const string Plain = "fanblower:casting/plain";
    TestFillings.Declare(
      JToken.Parse(
        $$"""
        { "stations": [ { "size": "box", "shape": "{{Plain}}", "pieces": 2,
          "cavity": [ { "x1": 0, "y1": 0, "z1": 0, "x2": 1, "y2": 1, "z2": 1 },
                      { "x1": 2, "y1": 0, "z1": 0, "x2": 3, "y2": 1, "z2": 1 } ] } ] }
        """
      )
    );

    var (jobs, errors) = Load(
      Machine,
      With(With(Vanes, "work", null), "show.filling", $"\"{Plain}\"")
    );

    Assert.Empty(errors);
    Assert.True(
      CastingWork.TryMold(
        jobs.Jobs.Single(),
        jobs.Machine("fanblower:box")!,
        out MoldSpec? built,
        out _,
        out string? error
      ),
      error
    );
    Assert.Equal(
      (MouldKind.Open, FillOrder.Chain, 0, 0f, null, 200),
      (
        built!.Mould,
        built.Fill,
        built.Share,
        built.Exposure,
        built.Core,
        built.Capacity
      )
    );
    Assert.Empty(built.Metals);
  }

  // Fails when a station that lists no moulds takes other than the open one (mutant: both moulds by default).
  [Fact]
  public void A_station_without_moulds_takes_the_open_one_alone() {
    var (jobs, errors) = Load(With(Machine, "data.moulds", null));

    Assert.Empty(errors);
    Assert.True(
      CastingWork.TryKind(
        jobs.Machine("fanblower:box")!,
        out CastingStationKind? kind,
        out _,
        out _
      )
    );
    Assert.Equal([MouldKind.Open], kind.Moulds);
  }

  // Fails when a casting job reaches the bills or the process text (mutants: BillsJobs true; PrintsJobs true).
  [Fact]
  public void A_casting_job_makes_no_bill_edge_and_no_process_line() {
    Declared();
    using var world = new TestWorld();
    world.RegisterItem("fanblower:vane");
    world.RegisterItem("fanblower:ingot-iron");
    world.RegisterItem("fanblower:pattern-vanes");
    var (jobs, errors) = Load(Machine, Vanes);
    Assert.Empty(errors);

    Assert.Empty(new JobBillSource(jobs).Edges(world.World));
    Assert.Empty(new JobTextSource(jobs).Edges(world.World));
  }

  // Fails when a mould the station does not list is taken (mutant: the Takes check dropped).
  [Fact]
  public void A_mould_the_station_does_not_list_is_refused() {
    Declared();

    var (jobs, errors) = Load(
      With(Machine, "data.moulds", """["open"]"""),
      Vanes
    );

    Assert.Empty(jobs.Jobs);
    Assert.Contains("j0.json: work.mould: ", Assert.Single(errors));
  }

  // Fails when a check of the station's data is dropped.
  [Theory]
  [InlineData("data", null, "data")]
  [InlineData("data.pieces", "1", "data.pieces")]
  [InlineData("data.sand", null, "data.sand")]
  [InlineData("data.sand.full", "\"fanblower:full\"", "data.sand.full")]
  [InlineData("data.sand.half", null, "data.sand.half")]
  [InlineData("data.sand.item", null, "data.sand.item")]
  [InlineData("data.surface", null, "data.surface")]
  [InlineData("data.moulds", "[]", "data.moulds")]
  [InlineData("data.moulds", "[\"lost\"]", "data.moulds")]
  public void A_bad_field_of_a_station_is_refused_by_name(
    string path,
    string? value,
    string field
  ) {
    var (jobs, errors) = Load(With(Machine, path, value));

    Assert.Null(jobs.Machine("fanblower:box"));
    Assert.Contains($"box.json: {field}: ", Assert.Single(errors));
  }

  // Fails when a misspelt key or fill is refused without the name it most likely means.
  [Theory]
  [InlineData("data.molds", "[]", "'moulds'")]
  [InlineData("data.sand.bas", "\"fanblower:base\"", "'base'")]
  public void A_misspelt_key_of_a_station_is_offered_the_known_one(
    string path,
    string value,
    string offer
  ) {
    var (_, errors) = Load(With(Machine, path, value));

    Assert.EndsWith($"; did you mean {offer}?", Assert.Single(errors));
  }

  // Fails when a misspelt key or fill is refused without the name it most likely means.
  [Theory]
  [InlineData("work.expsure", "1", "'exposure'")]
  [InlineData("work.right.peices", "1", "'pieces'")]
  [InlineData("work.fill", "\"pair\"", "'pairs'")]
  public void A_misspelt_name_of_a_job_is_offered_the_known_one(
    string path,
    string value,
    string offer
  ) {
    Declared();

    var (_, errors) = Load(Machine, With(Vanes, path, value));

    Assert.EndsWith($"; did you mean {offer}?", Assert.Single(errors));
  }

  // Fails when a filling no pattern presses is not read from the loaded assets (mutant: For without the asset read).
  [Fact]
  public void A_filling_only_a_job_names_is_read_from_the_loaded_assets() {
    var harness = FillingShapes.Fallback;
    try {
      FillingShapes.Fallback = null;
      FillingShapes.ResetForWorld();
      FillingShapes.Load(
        AssetsOf(
          ("fanblower:shapes/casting/vanes.json", Metal(2)),
          ("fanblower:shapes/casting/vanes-right.json", Metal(1))
        ),
        new JobRegistry()
      );

      var (jobs, errors) = Load(Machine, Vanes);

      Assert.Empty(errors);
      Assert.Single(jobs.Jobs);
    } finally {
      FillingShapes.Fallback = harness;
      FillingShapes.ResetForWorld();
    }
  }

  // Fails when a job's filling and its right twin are not read as the world loads.
  [Fact]
  public void A_jobs_filling_and_its_twin_are_read_as_the_world_loads() {
    var harness = FillingShapes.Fallback;
    (string, string)[] files =
    [
      ("fanblower:shapes/casting/vanes.json", Metal(2)),
      ("fanblower:shapes/casting/vanes-right.json", Metal(1)),
    ];
    try {
      FillingShapes.Fallback = null;
      FillingShapes.ResetForWorld();
      FillingShapes.Load(AssetsOf(files), new JobRegistry());
      JobRegistry jobs = Load(Machine, Vanes).Jobs;
      string shape = jobs.Jobs.Single().Show.Filling!;
      FillingShapes.ResetForWorld();

      FillingShapes.Load(AssetsOf(files), jobs);
      Array.Fill(files, ("", ""));

      Assert.NotNull(FillingShapes.For(shape, out _));
      Assert.NotNull(FillingShapes.For(FillingShapes.RightOf(shape), out _));
    } finally {
      FillingShapes.Fallback = harness;
      FillingShapes.ResetForWorld();
    }
  }

  // Fails when a number an int does not hold is cast as it stands, so the load throws and no job of any mod is left
  // (mutants: WholeNumber without the range; the right side's units not checked against an int).
  [Theory]
  [InlineData("inputs.quantity", "3000000000", "inputs[0].quantity")]
  [InlineData("outputs.quantity", "-3000000000", "outputs[0].quantity")]
  [InlineData("needs.tier", "1000000000000000000000000000000", "needs.tier")]
  [InlineData("work.share", "3000000000", "work.share")]
  [InlineData("work.share", "1000000000000000000000000000000", "work.share")]
  [InlineData("work.right.pieces", "3000000000", "work.right.pieces")]
  [InlineData("work.right.pieces", "2000000000", "work.right.pieces")]
  [InlineData("work.right.share", "3000000000", "work.right.share")]
  public void A_number_too_large_loses_only_its_own_job(
    string path,
    string value,
    string field
  ) {
    Declared();
    var registry = new JobRegistry();
    registry.DefineSchema(new CastingWork());
    string other = With(
      With(Vanes, "id", "\"otherblower:box/vanes\""),
      "needs.tool",
      "\"otherblower:pattern-vanes\""
    );

    List<string> errors = JobLoader.Load(
      [("fanblower:config/jobmachines/box.json", Machine)],
      [
        ("fanblower:config/jobs/box/j0.json", With(Vanes, path, value)),
        ("otherblower:config/jobs/box/j1.json", other),
      ],
      out _,
      registry
    );

    Assert.Equal("otherblower:box/vanes", Assert.Single(registry.Jobs).Id);
    Assert.Equal(
      $"fanblower:config/jobs/box/j0.json: {field}: is too large a number",
      Assert.Single(errors)
    );
  }

  private static string Metal(int pieces) =>
    new JObject {
      ["elements"] = new JArray(
        new JObject {
          ["name"] = FillingShape.MetalGroup,
          ["from"] = new JArray(0, 0, 0),
          ["to"] = new JArray(0, 0, 0),
          ["children"] = new JArray(
            Enumerable
              .Range(0, pieces)
              .Select(i => new JObject {
                ["name"] = $"Piece{i + 1}",
                ["from"] = new JArray(2 * i, 0, 0),
                ["to"] = new JArray(2 * i + 1, 1, 1),
              })
          ),
        }
      ),
    }.ToString();

  private static ICoreAPI AssetsOf(
    params (string Location, string Json)[] files
  ) {
    var assets = Substitute.For<IAssetManager>();
    assets
      .TryGet(Arg.Any<AssetLocation>(), Arg.Any<bool>())
      .Returns(call =>
        files
          .Where(f => f.Location == call.Arg<AssetLocation>().ToString())
          .Select(f =>
            ExSyntheticAsset.Create(
              new AssetLocation(f.Location),
              Encoding.UTF8.GetBytes(f.Json),
              new ExDefinitionOrigin()
            )
          )
          .FirstOrDefault()
      );
    var api = Substitute.For<ICoreAPI>();
    api.Assets.Returns(assets);
    return api;
  }

  // Fails when two jobs of one station with one pattern both load without a word (mutant: Clashes returning none).
  [Fact]
  public void A_second_job_for_a_pattern_is_named() {
    Declared();

    var (_, errors) = Load(
      Machine,
      Vanes,
      With(Vanes, "id", "\"fanblower:box/again\"")
    );

    Assert.Equal(
      "fanblower:config/jobs/box/j1.json: needs.tool: clashes with fanblower:config/jobs/box/j0.json, which presses the same pattern; the first in load order works",
      Assert.Single(errors)
    );
  }

  // Fails when a bare station word does not read as iiex's station (mutant: TryStation without the iiex fallback).
  [Fact]
  public void A_bare_station_word_reads_as_iiex() {
    var (jobs, errors) = (new JobRegistry(), new List<string>());
    jobs.DefineSchema(new CastingWork());
    errors.AddRange(
      JobLoader.Load(
        [
          (
            "iiex:config/jobmachines/box.json",
            With(Machine, "machine", "\"iiex:box\"")
          ),
        ],
        [],
        out _,
        jobs
      )
    );
    Assert.Empty(errors);

    Assert.True(CastingWork.TryStation(jobs, "box", out var kind));
    Assert.Equal("iiex:box", kind!.Code);
    Assert.False(CastingWork.TryStation(jobs, "fanblower:box", out _));
  }
}
