using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The lathe's seats between centres and where it shows its live centre.</summary>
/// <remarks>Fails when the lathe's seats between centres are not <c>centres</c>, <c>rod</c> and <c>rolls</c>, or the
/// lathe shows its live centre elsewhere.</remarks>
[Collection(SharedIiex.Name)]
public class MachiningWorkTests(SharedIiex shared) {
  private static JobMachine Load(string name) {
    var registry = new JobRegistry();
    registry.DefineSchema(new MachiningWork());

    List<string> errors = JobLoader.Load(
      [
        (
          $"iiex:config/jobmachines/{name}.json",
          File.ReadAllText(
            Path.Combine(
              RepoPaths.Assets("iiex"),
              "config",
              "jobmachines",
              name + ".json"
            )
          )
        ),
      ],
      [],
      out _,
      registry
    );

    Assert.Empty(errors);
    return Assert.Single(registry.Machines);
  }

  [Fact]
  public void A_lathe_seat_is_between_centres_where_the_lathe_shows_its_live_centre() {
    var lathe = new BlockEntityLathe {
      Block = shared.World.World.Blocks.First(b =>
        MachineKind.Of(b)?.Code == "iiex:lathe"
      ),
      Api = shared.World.Api,
    };
    ToolJobBridge.Stock(shared.World, TestCuts.Shipped.All);
    MethodInfo centreOut = typeof(BlockEntityLathe).GetMethod(
      "IsCentreOut",
      BindingFlags.NonPublic | BindingFlags.Instance
    )!;
    JobMachine machine = Load("lathe");
    Assert.True(TestKinds.TryGet("iiex:lathe", out MachineKind? held));
    string[] between = ["centres", "rod", "rolls"];
    Assert.Equal(
      between,
      machine.Seats.Where(s => s.Value.Centres).Select(s => s.Key).Order()
    );
    Assert.Equal(
      ["chock", "faceplate", "valvebody"],
      machine.Seats.Where(s => !s.Value.Centres).Select(s => s.Key).Order()
    );
    Assert.Equal(
      machine.Seats.Keys.Order(),
      held.Mounts.Select(m => m.Anchor).Distinct().Order()
    );

    Assert.All(
      held.Mounts,
      mount =>
        Assert.True(
          between.Contains(mount.Anchor)
            != (bool)centreOut.Invoke(lathe, [lathe.PoseKey(mount.Item)])!,
          $"{mount.Item} on {mount.Anchor}"
        )
    );
  }
}
