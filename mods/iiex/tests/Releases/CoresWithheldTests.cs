using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Crucible;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Heating;
using IronIndustryExpanded.Structures.Furnaces.Kilns;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Holds the multiblock cores out of the alpha: which iiex multiblock entities the shipped world
/// registers, and that no released block needs a withheld one in its layout.</summary>
[Collection(ItemViewsCollection.Name)]
public class CoresWithheldTests {
  private const string Domain = "iiex";

  private const string Coreless = "rebuilt coreless when its stage is built";

  private static readonly Type[] Shipped =
  [
    typeof(BlockEntityBlastFurnaceCold),
    typeof(BlockEntityCupolaFurnace),
    typeof(BlockEntityPuddlingFurnace),
  ];

  private static readonly Dictionary<Type, string> Withheld = new() {
    [typeof(BlockEntityCalciningKiln)] = Coreless,
    [typeof(BlockEntityCokeOven)] = Coreless,
    [typeof(BlockEntityCrucibleFurnace)] = Coreless,
    [typeof(BlockEntityHeatingFurnace)] = Coreless,
  };

  private sealed record Loaded(
    Dictionary<string, Type> Multiblocks,
    Dictionary<string, string[]> Cells,
    HashSet<string> Codes
  );

  private static readonly Lazy<(Loaded All, Loaded Alpha)> Worlds = new(() => {
    try {
      return (Read(shipped: false), Read(shipped: true));
    } finally {
      ItemViewsCollection.Reseed();
    }
  });

  private static Loaded Read(bool shipped) {
    using var world = new TestWorld();
    string[] mods = [RepoPaths.Mod(Domain)];
    if (shipped)
      world.LoadAsShipped(mods);
    else
      world.LoadAsGame(mods);
    Block[] blocks =
    [
      .. world.World.Blocks.Where(b => b is { Id: not 0 } && b.Code != null),
    ];
    Block[] own = [.. blocks.Where(b => b.Code.Domain == Domain)];
    return new(
      own.Where(b => b.EntityClass != null)
        .Select(b =>
          (
            Code: b.Code.ToString(),
            Type: world.Api.ClassRegistry.GetBlockEntity(b.EntityClass)
          )
        )
        .Where(p =>
          typeof(BlockEntityMultiblockStructure).IsAssignableFrom(p.Type)
        )
        .ToDictionary(p => p.Code, p => p.Type),
      own.Where(b =>
          b.Attributes?["multiblockStructure"]["blockNumbers"].Exists == true
        )
        .ToDictionary(
          b => b.Code.ToString(),
          b =>
            ((JObject)b.Attributes["multiblockStructure"]["blockNumbers"].Token)
              .Properties()
              .Select(p => p.Name)
              .ToArray()
        ),
      [.. blocks.Select(b => b.Code.ToString())]
    );
  }

  private static string[] Names(IEnumerable<Type> types) =>
    [.. types.Select(t => t.Name).Distinct().Order(StringComparer.Ordinal)];

  // Fails when a multiblock entity is in neither list, or a listed one has no block; and when a withheld
  // core registers in the alpha (its mark dropped from IiexReleases.LaterCodes).
  [Fact]
  public void Only_the_hearth_multiblocks_ship() {
    (Loaded all, Loaded alpha) = Worlds.Value;
    Assert.Equal(
      Names(Shipped.Concat(Withheld.Keys)),
      Names(all.Multiblocks.Values)
    );
    Assert.Equal(Names(Shipped), Names(alpha.Multiblocks.Values));
  }

  // Fails when a layout cell of a released block matches only blocks the alpha does not register.
  [Fact]
  public void No_released_layout_needs_a_withheld_block() {
    (Loaded all, Loaded alpha) = Worlds.Value;
    string[] released =
    [
      .. ReleasedCodes
        .Read(Path.Combine(RepoPaths.Mod(Domain), "released", "alpha.json"))
        .Blocks.Where(all.Cells.ContainsKey),
    ];
    Assert.Superset(
      Shipped.ToHashSet(),
      released
        .Where(all.Multiblocks.ContainsKey)
        .Select(c => all.Multiblocks[c])
        .ToHashSet()
    );
    AssetLocation[] codes = [.. all.Codes.Select(c => new AssetLocation(c))];
    string[] found =
    [
      .. from code in released
      from cell in all.Cells[code]
      let matches = codes
        .Where(c => WildcardUtil.Match(new AssetLocation(cell), c))
        .ToArray()
      where
        matches.Length > 0
        && !matches.Any(c => alpha.Codes.Contains(c.ToString()))
      select $"{code}: {cell}",
    ];
    Assert.True(found.Length == 0, string.Join("\n", found));
  }
}
