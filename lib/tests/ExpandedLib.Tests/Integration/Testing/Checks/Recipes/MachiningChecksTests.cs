using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary><see cref="MachiningChecks"/> over a world that is clean, then broken one way at a time.</summary>
public sealed class MachiningChecksTests : IDisposable {
  private readonly string _shapes = Path.Combine(
    Path.GetTempPath(),
    "machiningchecks-" + Guid.NewGuid().ToString("N")
  );

  public void Dispose() {
    if (Directory.Exists(_shapes))
      Directory.Delete(_shapes, true);
  }

  private static string Machine(
    string key,
    int across = 12,
    int length = 48,
    string seats = "{}"
  ) =>
    $$"""
      {
        "schema": 1, "machine": "{{key}}", "name": "{{key}}", "action": "{{key}}",
        "blocks": ["{{key}}block"], "work": "machining", "seats": {{seats}},
        "data": { "ratedSpeed": 4, "steps": { "drill": { "motion": "rotary", "power": 360, "tooling": "bit",
          "envelope": { "across": {{across}}, "length": {{length}} } } } }
      }
      """;

  private static string Cut(
    string machine,
    string name = "holed",
    string input = "test:blank",
    int chips = 1,
    string show = "{}"
  ) =>
    $$"""
      {
        "schema": 1, "id": "{{machine}}/{{name}}", "machine": "{{machine}}",
        "inputs": [{ "code": "{{input}}" }], "outputs": [{ "code": "test:holed" }],
        "byproducts": [{ "code": "test:chips", "quantity": {{chips}} }],
        "show": {{show}}, "work": { "step": "drill", "material": "castiron" }
      }
      """;

  private static JobRegistry Jobs(string[] machines, params string[] cuts) {
    JobRegistry registry = Load(machines, cuts, out var errors);
    Assert.Empty(errors);
    return registry;
  }

  private static JobRegistry Load(
    string[] machines,
    string[] cuts,
    out IReadOnlyList<string> errors
  ) {
    var registry = new JobRegistry();
    registry.DefineSchema(new MachiningWork());
    errors =
    [
      .. JobLoader.Load(
        [
          .. machines.Select(
            (m, i) => ($"test:config/jobmachines/{i}.json", m)
          ),
        ],
        [.. cuts.Select((c, i) => ($"test:config/jobs/{i}.json", c))],
        out _,
        registry
      ),
    ];
    return registry;
  }

  // The second of two cuts on one step, piece and diagram, which the load names.
  private static JobRegistry Doubled(string second) {
    JobRegistry registry = Load(
      [Machine("test:big")],
      [Cut("test:big"), second],
      out var errors
    );
    Assert.Contains("clashes with", Assert.Single(errors));
    return registry;
  }

  private static JobRegistry Big(params string[] cuts) =>
    Jobs([Machine("test:big")], cuts);

  private static void Add(TestWorld world, string code, int units) =>
    world.RegisterItem(code).Attributes = new JsonObject(
      new JObject { [MachiningJob.UnitsAttribute] = units }
    );

  // The blank holds 100 units and the cut takes 10 off it; its shape is 10 x 10 x 40.
  private TestWorld World(bool shape = true) {
    var world = new TestWorld();
    Add(world, "test:blank", 100);
    Add(world, "test:holed", 90);
    Add(world, "test:chips", 10);
    if (shape) {
      Directory.CreateDirectory(_shapes);
      File.WriteAllText(
        Path.Combine(_shapes, "blank.json"),
        """{ "elements": [ { "from": [0, 0, 0], "to": [10, 10, 40] } ] }"""
      );
      world.World.GetItem(new AssetLocation("test:blank")).Shape =
        new CompositeShape { Base = new AssetLocation("test:blank") };
    }
    return world;
  }

  private string Shape(string shapeBase) => Path.Combine(_shapes, "blank.json");

  [Fact]
  public void A_clean_job_has_no_findings() {
    TestWorld world = World();
    JobRegistry jobs = Big(Cut("test:big"));

    Assert.Empty(MachiningChecks.Offered(jobs));
    Assert.Empty(MachiningChecks.Riding(world, jobs, Shape));
    Assert.Empty(MachiningChecks.Envelopes(world, jobs, Shape));
    Assert.Empty(MachiningChecks.CuttingsMass(world, jobs));
  }

  // Fails when a job the machine leaves out goes unreported.
  [Fact]
  [PlantedDefect(typeof(MachiningChecks), nameof(MachiningChecks.Offered))]
  public void A_second_job_on_the_same_step_piece_and_diagram_is_not_offered() {
    string finding = Assert.Single(
      MachiningChecks.Offered(Doubled(Cut("test:big", "again")))
    );

    Assert.Contains("job 'test:big/again' is not offered", finding);
  }

  // Fails when the checks read a job its machine leaves out.
  [Fact]
  public void A_job_that_is_not_offered_is_not_held_to_the_other_checks() {
    JobRegistry jobs = Doubled(Cut("test:big", "again", chips: 2));

    Assert.Empty(MachiningChecks.CuttingsMass(World(), jobs));
  }

  private const string BedShape = """
    { "elements": [
      { "name": "Bed", "from": [0, 0, 0], "to": [4, 4, 4],
        "children": [ { "name": "Tool", "from": [0, 0, 0], "to": [1, 1, 1] } ] },
      { "name": "Frame", "from": [0, 0, 0], "to": [4, 4, 4] } ],
      "animations": [ { "name": "cut", "keyframes": [
        { "frame": 0, "elements": { "Bed": { "offsetX": 0 } } },
        { "frame": 10, "elements": { "Bed": { "offsetX": 4 } } } ] } ] }
    """;

  private IReadOnlyList<string> RidingOf(string parent, bool placed = true) {
    Directory.CreateDirectory(_shapes);
    File.WriteAllText(Path.Combine(_shapes, "bed.json"), BedShape);
    var world = new TestWorld();
    if (placed) {
      Block block = TestBlocks.Configure(new Block(), "test:bedblock", 7001);
      block.Shape = new CompositeShape { Base = new AssetLocation("test:bed") };
      world.Place(new BlockPos(0, 64, 0), block);
    }
    JobRegistry jobs = Jobs(
      [
        Machine(
          "test:bed",
          seats: $$"""{ "bed": { "origin": [1, 2, 3], "parent": "{{parent}}" } }"""
        ),
      ],
      Cut("test:bed", show: """{ "seat": "bed" }""")
    );
    return MachiningChecks.Riding(
      world,
      jobs,
      _ => Path.Combine(_shapes, "bed.json")
    );
  }

  // Fails when Riding stops accepting an element, or a child of one, that a keyframe moves.
  [Theory]
  [InlineData("Bed")]
  [InlineData("Tool")]
  public void A_seat_on_an_animated_element_or_its_child_rides(string parent) =>
    Assert.Empty(RidingOf(parent));

  // Fails when a parent that names no element of the shape passes.
  [Fact]
  [PlantedDefect(typeof(MachiningChecks), nameof(MachiningChecks.Riding))]
  public void A_seat_whose_parent_names_no_element_is_found() {
    string[] findings = [.. RidingOf("MovableBed")];

    Assert.Equal(2, findings.Length);
    Assert.Contains("test:bed: test:blank rides 'MovableBed'", findings[0]);
    Assert.Contains("has no element of", findings[0]);
  }

  // Fails when an element that no keyframe moves, itself or through an ancestor, passes.
  [Fact]
  public void A_seat_whose_parent_no_clip_moves_is_found() {
    string finding = RidingOf("Frame")[0];

    Assert.Contains("rides 'Frame'", finding);
    Assert.Contains("no clip", finding);
  }

  // Fails when a machine with a parented seat that no loaded block works passes unread.
  [Fact]
  public void A_parented_seat_of_a_machine_no_block_works_is_found() {
    string finding = Assert.Single(RidingOf("Bed", placed: false));

    Assert.Contains("no loaded block", finding);
  }

  [Fact]
  [PlantedDefect(typeof(MachiningChecks), nameof(MachiningChecks.Envelopes))]
  public void A_piece_longer_than_a_machines_envelope_is_found_at_that_machine() {
    JobRegistry jobs = Jobs(
      [Machine("test:big"), Machine("test:small", 12, 20)],
      Cut("test:big"),
      Cut("test:small")
    );

    string finding = Assert.Single(
      MachiningChecks.Envelopes(World(), jobs, Shape)
    );

    Assert.Contains("at test:small", finding);
    Assert.Contains("40 x 10 voxels", finding);
  }

  [Fact]
  public void A_piece_wider_than_a_machines_envelope_is_found() {
    JobRegistry jobs = Jobs([Machine("test:big", across: 9)], Cut("test:big"));

    string finding = Assert.Single(
      MachiningChecks.Envelopes(World(), jobs, Shape)
    );

    Assert.Contains("at test:big", finding);
  }

  [Fact]
  public void An_input_with_no_shape_is_found_not_skipped() {
    string finding = Assert.Single(
      MachiningChecks.Envelopes(
        World(shape: false),
        Big(Cut("test:big")),
        Shape
      )
    );

    Assert.Contains("has no shape", finding);
  }

  [Fact]
  public void An_input_whose_shape_file_is_missing_is_found() {
    string finding = Assert.Single(
      MachiningChecks.Envelopes(
        World(),
        Big(Cut("test:big")),
        _ => Path.Combine(_shapes, "gone.json")
      )
    );

    Assert.Contains("is missing", finding);
  }

  [Fact]
  public void A_job_whose_input_is_not_loaded_is_found_at_its_envelope() {
    string finding = Assert.Single(
      MachiningChecks.Envelopes(
        World(),
        Big(Cut("test:big", input: "test:nowhere")),
        Shape
      )
    );

    Assert.Contains("no such input item", finding);
  }

  // Fails when the byproduct's count is left out of the sum: two chips of 10 units against 10 removed.
  [Fact]
  [PlantedDefect(typeof(MachiningChecks), nameof(MachiningChecks.CuttingsMass))]
  public void Cuttings_heavier_than_the_removed_units_are_found() {
    string finding = Assert.Single(
      MachiningChecks.CuttingsMass(World(), Big(Cut("test:big", chips: 2)))
    );

    Assert.Contains("hold 20 units, the cut removes 10", finding);
  }

  [Fact]
  public void A_shape_base_of_another_domain_resolves_under_that_domains_assets() {
    string path = MachiningChecks.GameShapeFile("exlib:block/x");

    Assert.EndsWith(
      Path.Combine("assets", "exlib", "shapes", "block", "x.json"),
      path
    );
  }

  [Fact]
  public void A_game_shape_base_resolves_to_the_installs_survival_file() {
    string install = ExpandedLib.Testing.VsAssemblyResolver.InstallPath!;
    string survival = Path.Combine(install, "assets", "survival", "shapes");
    string file = Directory
      .EnumerateFiles(survival, "*.json", SearchOption.AllDirectories)
      .First();
    string shapeBase =
      "game:" + Path.GetRelativePath(survival, file)[..^5].Replace('\\', '/');

    Assert.Equal(file, MachiningChecks.GameShapeFile(shapeBase));
  }

  [Fact]
  public void A_game_shape_base_the_survival_tree_lacks_falls_to_the_game_tree() {
    string install = ExpandedLib.Testing.VsAssemblyResolver.InstallPath!;

    Assert.Equal(
      Path.Combine(install, "assets", "game", "shapes", "zz", "none.json"),
      MachiningChecks.GameShapeFile("game:zz/none")
    );
  }
}
