using System;
using System.IO;
using System.Linq;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using Xunit;

namespace IronIndustryExpanded.Tests.Setups;

/// <summary>A setup's load of iiex fills the family catalogues as a running server holds them.</summary>
[Collection(SetupsCollection.Name)]
public class SetupLoadTests : IDisposable {
  public void Dispose() => ItemViewsCollection.Reseed();

  // Fails when IndustryModule.LoadCatalogues drops a loader: its registry is then empty after the load.
  [Fact]
  public void A_setup_load_fills_every_family_catalogue() {
    using SetupScene scene = Load("\"load\": [\"game:coke\"], ");

    (string Registry, bool Filled)[] catalogues =
    [
      ("metals", MetalRegistry.All.Count > 0),
      ("casting stations", CastingWork.Stations.Count > 0),
      ("mould fits", MoldFitRegistry.Shared.Count > 0),
      ("stock forms", StockFormRegistry.Shared.All.Count > 0),
      ("cutting materials", CuttingMaterialRegistry.Shared.Count > 0),
      ("machining jobs", TestCuts.Shipped.All.Count > 0),
      ("machine kinds", TestKinds.All.Count > 0),
      ("grade ladders", GradeLadders.Shared.All.Count > 0),
      ("fuel beds", FuelBedRegistry.For("game:coke") != null),
    ];
    Assert.Empty(catalogues.Where(c => !c.Filled).Select(c => c.Registry));
  }

  private static SetupScene Load(string header = "") =>
    SetupScene.Build(
      SetupFile.Parse(
        "{\"setup\": \"t\", \"description\": \"d\", \"mods\": [\"iiex\"], "
          + header
          + "\"steps\": [], \"seconds\": 10, \"record\": {}}",
        "t.json"
      ),
      [Path.Combine(RepoPaths.Root, "mods", "iiex")]
    );
}
