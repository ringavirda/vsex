using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Definition for the <c>"RccSettings"</c> collection name in this assembly: its tests register
/// the process-wide broken-drops ratio.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public class RccSettingsCollection {
  public const string Name = "RccSettings";
}
