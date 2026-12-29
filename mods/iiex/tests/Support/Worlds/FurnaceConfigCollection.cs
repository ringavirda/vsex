using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Serializes every test class that writes furnace config or reads a computed heat
/// balance; <c>IiexValues</c> is a process-wide static under xUnit's parallel test classes.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public class FurnaceConfigCollection {
  public const string Name = "IiexFurnaceConfig";
}
