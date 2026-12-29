using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The thermal state of every released furnace entity survives a load: the saves of
/// <see cref="AlphaTrees"/> hold each tree key the alpha wrote, at values a fresh entity lacks
/// (<see cref="AlphaTreeTests"/>), and today's entity writes them all again.</summary>
[Collection(ItemViewsCollection.Name)]
public class ThermalSaveTests {
  [Theory]
  [InlineData("iiex.BlockEntityBlastFurnaceCold")]
  [InlineData("iiex.BlockEntityCupolaFurnace")]
  [InlineData("iiex.BlockEntityHollowFire")]
  [InlineData("iiex.BlockEntityPuddlingFurnace")]
  [InlineData("iiex.BlockEntityPuddlingFirebox")]
  public void Every_released_key_is_loaded_and_saved(string classKey) {
    ReleasedCodes.Snapshot released = ReleasedCodes.Read(
      Path.Combine(RepoPaths.Mod("iiex"), "released", "alpha.json")
    );
    AlphaTrees.Saved[] saves =
    [
      .. AlphaTrees.All.Where(s => s.Class == classKey),
    ];
    Premise.NotEmpty(saves, $"saves of {classKey}");

    Assert.Empty(
      released.TreeKeys[classKey].Except(AlphaTrees.Keys()[classKey])
    );
    var lost = new List<string>();
    foreach (AlphaTrees.Saved save in saves) {
      TreeAttribute tree = AlphaTrees.Build(save.Tree, AlphaTreeTests.World);
      var held = AlphaTrees.Values(tree);
      lost.AddRange(
        AlphaTreeTests
          .Lost(
            held,
            AlphaTrees.Values(AlphaTreeTests.Rewritten(save, tree)),
            classKey == "iiex.BlockEntityCupolaFurnace"
          )
          .Select(line => $"{save.Name}: {line}")
      );
    }
    Assert.True(lost.Count == 0, string.Join("\n", lost));
  }
}
