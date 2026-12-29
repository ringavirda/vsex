using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Assembling;
using ExpandedLib.Industry.Creative;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The save shape of every block entity iiex declares and of the framework's that iiex's blocks use,
/// behaviour keys included.
/// </summary>
[Collection(ItemViewsCollection.Name)]
[GuardOf(typeof(TreeKeys), nameof(TreeKeys.AssertGolden))]
public class TreeKeyGoldenTests {
  private static readonly Assembly Mod = typeof(FurnaceCellRoles).Assembly;

  // Types that need more than a bare BlockEntity + TestWorld to construct; exempt from the golden.
  private static readonly HashSet<Type> AllowListed = [];

  private static readonly Type[] Framework =
  [
    typeof(BlockEntityAssembled),
    typeof(BlockEntityCreativeMpEnergy),
    typeof(BlockEntityPipePassthrough),
    typeof(BlockEntityStructureFiller),
  ];

  // Loaded with every release in force, so a withheld block's behaviours are pinned too.
  private static readonly Lazy<TestWorld> Declared = new(() => {
    var world = new TestWorld();
    try {
      return world.LoadAsGame([RepoPaths.Mod("iiex")]);
    } finally {
      ItemViewsCollection.Reseed();
    }
  });

  /// <summary>Every pinned block entity, one theory case per type name.</summary>
  public static IEnumerable<object[]> Cases() =>
    Premise
      .NotEmpty(Types(), "block entity types")
      .Select(t => new object[] { t.FullName! });

  internal static Type[] Types() =>
    ReflectionScan
      .GetCandidateTypes(Mod)
      .Where(t => typeof(BlockEntity).IsAssignableFrom(t))
      .Where(t => !AllowListed.Contains(t))
      .Concat(Framework)
      .OrderBy(t => t.FullName, StringComparer.Ordinal)
      .ToArray();

  [Theory]
  [MemberData(nameof(Cases))]
  public void Matches_its_golden(string typeName) {
    Type type = Types().Single(t => t.FullName == typeName);

    TreeKeys.AssertGolden(type, Declared.Value, "iiex");
  }
}
