using System.Collections.Generic;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Forming;
using Xunit;

namespace ExpandedLib.Tests.Forming;

/// <summary>The <c>rolling</c> work schema, read from the files of a foreign mod, <c>fanblower</c>.</summary>
public sealed class RollingWorkTests {
  private const string Machine = """
    { "schema": 1, "machine": "fanblower:mill", "name": "fanblower:mill-name", "action": "fanblower:mill-action",
      "blocks": ["fanblower:mill-*"], "work": "rolling" }
    """;

  // Fails when a misspelt key of 'work' is refused without the key it most likely means.
  [Fact]
  public void A_misspelt_work_key_is_offered_the_known_one() {
    var registry = new JobRegistry();
    registry.DefineSchema(new RollingWork());

    List<string> errors = JobLoader.Load(
      [("fanblower:config/jobmachines/mill.json", Machine)],
      [
        (
          "fanblower:config/jobs/mill/a.json",
          """
          { "schema": 1, "id": "fanblower:mill/a", "machine": "fanblower:mill",
            "inputs": [{ "code": "fanblower:rod" }], "outputs": [{ "code": "fanblower:pin" }],
            "work": { "setFamly": "flat", "from": 2, "to": 1, "feeds": 1 } }
          """
        ),
      ],
      out _,
      registry
    );

    Assert.Equal(
      "fanblower:config/jobs/mill/a.json: work.setFamly: is not a key of 'work' (setFamily, from, to, feeds); "
        + "did you mean 'setFamily'?",
      Assert.Single(errors)
    );
  }
}
