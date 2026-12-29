using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Bills;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace ExpandedLib.Tests.Machining;

/// <summary>The process text and bill edges of the <c>machining</c> work schema's jobs.</summary>
[Collection("WorldState")]
public class MachiningWordsTests {
  private sealed class Other : IProcessTextSource {
    public const string SourceId = "test:other";

    public string Id => SourceId;

    public IEnumerable<ProcessEdge> Edges(IWorldAccessor world) =>
      [new("test:a", 1, "test:b", 1, SourceId, "test:p", null, false, [])];
  }

  private static string Machine(string name) =>
    $$"""
      {
        "schema": 1, "machine": "test:{{name}}", "name": "test:{{name}}", "action": "test:{{name}}",
        "blocks": ["test:{{name}}"], "work": "machining",
        "data": { "ratedSpeed": 4, "steps": { "turn": { "motion": "rotary", "power": 800, "tooling": "cutter" } } }
      }
      """;

  private static string Cut(string machine, string output) =>
    $$"""
      {
        "schema": 1, "id": "test:{{machine}}/{{output}}", "machine": "test:{{machine}}",
        "inputs": [{ "code": "test:blank" }], "outputs": [{ "code": "test:{{output}}" }],
        "work": { "step": "turn" }
      }
      """;

  // Fails when an unbuilt machine or an unknown part is worded or billed, or cuts trail other edges
  // (mutants: either test of IJobWorkWords.Text dropped; the reorder of ProcessText.Collect dropped).
  [Fact]
  public void Only_a_built_machine_and_a_known_part_are_worded() {
    using var world = new TestWorld();
    world.Register(TestBlocks.Configure(new Block(), "test:built", 6301));
    foreach (
      (string code, int id) in new[]
      {
        ("test:blank", 6302),
        ("test:part", 6303),
        ("test:blank2", 6304),
      }
    )
      world.Register(TestBlocks.Configure(new Block(), code, id));
    var registry = new JobRegistry();
    registry.DefineSchema(new MachiningWork());
    Assert.Empty(
      JobLoader.Load(
        [
          ("test:config/jobmachines/built.json", Machine("built")),
          ("test:config/jobmachines/bare.json", Machine("bare")),
        ],
        [
          ("test:config/jobs/a.json", Cut("built", "part")),
          (
            "test:config/jobs/b.json",
            Cut("built", "absent").Replace("test:blank", "test:blank2")
          ),
          ("test:config/jobs/c.json", Cut("bare", "part")),
        ],
        out _,
        registry
      )
    );

    var generated = new ProcessText();
    generated.Register(new Other());
    generated.Register(new JobTextSource(registry));
    generated.Build(world.World);
    Assert.Equal(
      ["exlib:machining", Other.SourceId],
      generated.Edges.Select(e => e.Source)
    );
    ProcessEdge text = generated.Edges[0];
    Assert.Equal(
      ("test:part", "exlib:processtext-machine-built", "exlib:machining"),
      (text.Output, text.Station, text.Source)
    );
    List<BillEdge> bills = [.. new JobBillSource(registry).Edges(world.World)];
    Assert.Equal(["test:part", "test:absent"], bills.Select(b => b.Output));
    Assert.All(bills, b => Assert.Equal("test:built", b.Station));
  }
}
