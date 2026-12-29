using System;
using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>iiex's casting machine files, read into a registry apart from the shared one.</summary>
public static class CastingStationSeeds {
  /// <summary>A new registry holding iiex's stations as the shipped files declare them, and no job. Fails the caller
  /// on a refused file or when there is none.</summary>
  public static JobRegistry Load() {
    var registry = new JobRegistry();
    registry.DefineSchema(new CastingWork());
    Assert.Empty(
      JobLoader.Load(
        Directory
          .GetFiles(Folder, "*.json")
          .Order(StringComparer.Ordinal)
          .Select(path =>
            (
              $"iiex:config/jobmachines/{Path.GetFileName(path)}",
              File.ReadAllText(path)
            )
          ),
        [],
        out _,
        registry
      )
    );
    Assert.NotEmpty(registry.Machines);
    return registry;
  }

  private static string Folder =>
    Path.Combine(RepoPaths.Assets("iiex"), "config", "jobmachines");
}
