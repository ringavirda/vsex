using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Serializes every test class that writes boiler config; <c>IiexValues</c> is a
/// process-wide static under xUnit's parallel test classes.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public class BoilerConfigCollection {
  public const string Name = "IiexBoilerConfig";
}
