using System.Reflection;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Checks that every <c>[Collection("...")]</c> name used in this assembly has a matching definition.</summary>
public class CollectionGuardTests {
  [Fact]
  public void Every_collection_name_has_a_definition() =>
    StaticStateCollection.EveryCollectionNameHasADefinition(
      Assembly.GetExecutingAssembly()
    );
}
