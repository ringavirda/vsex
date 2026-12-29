using Xunit;

namespace IronIndustryExpanded.Tests.Setups;

/// <summary>Serializes the setup cases, which register placers process-wide and start the mod's
/// systems against the shared game assemblies.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public class SetupsCollection {
  public const string Name = "Setups";
}
