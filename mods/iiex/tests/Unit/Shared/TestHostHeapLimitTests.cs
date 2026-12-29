using System;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The test host runs under the project's 20 GiB GC heap hard limit. Fails with the
/// <c>System.GC.HeapHardLimit</c> RuntimeHostConfigurationOption removed from the test project.</summary>
public class TestHostHeapLimitTests {
  private const long ProjectLimit = 21474836480;

  /// <summary>Skipped when the host's environment carries its own limit, which overrides the
  /// project's.</summary>
  private sealed class UnlessEnvironmentLimitFactAttribute : FactAttribute {
    public UnlessEnvironmentLimitFactAttribute() {
      if (Environment.GetEnvironmentVariable("DOTNET_GCHeapHardLimit") != null) {
        Skip = "DOTNET_GCHeapHardLimit is set in the test host's environment";
      }
    }
  }

  [UnlessEnvironmentLimitFact]
  public void Host_heap_limit_is_the_project_limit() {
    Assert.Equal(ProjectLimit, GC.GetGCMemoryInfo().TotalAvailableMemoryBytes);
  }
}
