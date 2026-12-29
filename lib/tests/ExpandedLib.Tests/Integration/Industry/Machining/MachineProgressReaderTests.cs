using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace ExpandedLib.Tests.Machining;

/// <summary><see cref="MachineProgressReader"/> over collectibles the game has not loaded yet.</summary>
/// <remarks>Fails when a claim reaches a collectible's api.</remarks>
public sealed class MachineProgressReaderTests {
  private const string Machine = """
    {
      "schema": 1, "machine": "test:tool", "name": "test:name", "action": "test:action",
      "blocks": ["test:tool-*"], "work": "machining",
      "data": { "ratedSpeed": 4, "steps": { "drill": { "motion": "rotary", "power": 360, "tooling": "bit" } } }
    }
    """;

  private const string Cut = """
    {
      "schema": 1, "id": "test:cut", "machine": "test:tool",
      "inputs": [{ "code": "test:blank" }], "outputs": [{ "code": "test:part" }],
      "work": { "step": "drill" }
    }
    """;

  [Fact]
  public void A_piece_with_no_api_yet_is_claimed() {
    var world = new TestWorld();
    Item blank = world.RegisterItem("test:blank");
    Item part = world.RegisterItem("test:part");
    var jobs = new JobRegistry();
    jobs.DefineSchema(new MachiningWork());
    Assert.Empty(
      JobLoader.Load(
        [("test:config/jobmachines/tool.json", Machine)],
        [("test:config/jobs/cut.json", Cut)],
        out _,
        jobs
      )
    );
    ReflectionHelpers.SetField(blank, "api", null);
    ReflectionHelpers.SetField(part, "api", null);
    var reader = new MachineProgressReader(world.World, jobs);

    Assert.True(reader.Claims(blank));
    Assert.False(reader.Claims(part));
  }
}
