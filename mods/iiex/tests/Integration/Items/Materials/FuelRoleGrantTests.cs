using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Materials;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.BeddingFloor;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using Newtonsoft.Json;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// Registers a <c>fuel</c> grant carrying no <see cref="MaterialRoleDef.Value"/>, the shape a JSON patch
/// produces when it grants the role and omits the number. Registered from <c>ModuleInit</c> and after
/// anything that empties the registry, never from a test body: the registry is a process-wide unlocked store.
/// </summary>
internal static class FuelRoleProbe {
  /// <summary>An un-item-like code under a domain no mod ships.</summary>
  internal const string Code = "iwextest:fuel-with-no-value";

  /// <summary>Adds the probe grant in this suite's own process; run after the iiex defaults are seeded.</summary>
  internal static void Register() {
    // The guard is derived from this project's own output path.
    if (
      !AppContext
        .BaseDirectory.Replace('\\', '/')
        .Contains("/mods/iiex/tests/", StringComparison.Ordinal)
    )
      return;

    MaterialRoleRegistry.Register(
      new MaterialRoleDef { Role = Roles.Fuel, Code = Code }
    );
  }
}

/// <summary>
/// The laws that hold for every <c>fuel</c>-role grant, enumerated from the registry, not listed by name.
/// The firebox burns bituminous and anthracite without holding <c>Roles.Fuel</c>; raw coal is not granted
/// it either.
/// </summary>
public class FuelRoleGrantTests {
  #region Every fuel grant is a complete fuel

  /// <summary>Every <c>fuel</c> grant in the registry, as the material code a charge column stores.</summary>
  public static IEnumerable<object[]> FuelGrants() =>
    MaterialRoleRegistry
      .OfRole(Roles.Fuel)
      .Select(def => def.Code ?? def.PathPrefix!)
      .Where(code => !string.IsNullOrEmpty(code))
      .Distinct(StringComparer.Ordinal)
      .Select(code => new object[] { code });

  /// <summary>Granting <c>Roles.Fuel</c> must hold at every station: hopper, column band, and raceway
  /// carbon price.</summary>
  [Theory]
  [MemberData(nameof(FuelGrants))]
  public void Every_fuel_role_grant_is_chargeable_and_burnable_end_to_end(
    string code
  ) {
    // The shaft, not the base core: the base charges burden only.
    var shaft = new BlockEntityBlastFurnaceCold();

    Assert.True(
      BlockEntityFurnaceCore.IsFuelCode(code),
      $"'{code}' is granted the fuel role but IsFuelCode denies it"
    );
    Assert.True(
      shaft.IsChargeCode(code),
      $"'{code}' is a fuel the shaft cannot charge - the hopper would refuse it at the tank"
    );

    // And it must not be burden: the two are laid in a fixed order and priced by opposite rules.
    Assert.False(
      Burden.IsCode(code),
      $"'{code}' reads as both fuel and burden - the band order and the carbon accounting both break"
    );

    // Priced, not merely permitted: zero carbon is what a non-fuel scores.
    Assert.True(
      BlockEntityFurnaceCore.CarbonPerUnit(code) > 0f,
      $"'{code}' is charged as fuel but carries no carbon - it would fill the shaft and never burn"
    );
  }

  #endregion

  #region A forgotten value is charcoal, never coke

  [Fact]
  public void A_fuel_grant_with_no_Value_burns_at_the_registry_fallback_not_at_cokes() {
    // MaterialRoleRegistry.ValueOf falls back to 1.0 for a matching def with no value; CarbonPerUnit
    // divides by IiexValues.BfFuelCarbonReference, coke's own 2.0, and by the 2 units a fuel item takes.
    float probe = BlockEntityFurnaceCore.CarbonPerUnit(FuelRoleProbe.Code);

    Assert.Equal(0.25f, probe, 4);
    Assert.Equal(
      MaterialRoleRegistry.ValueOf(
        Roles.Fuel,
        new AssetLocation(FuelRoleProbe.Code)
      )
        / IiexValues.BfFuelCarbonReference
        / 2f,
      probe,
      4
    );

    // Stated against the two real grants as well.
    Assert.Equal(
      0.14f,
      BlockEntityFurnaceCore.CarbonPerUnit("game:charcoal"),
      4
    );
    Assert.Equal(
      BlockEntityFurnaceCore.CarbonPerUnit("game:coke") / 2f,
      probe,
      4
    );
    Assert.True(probe < BlockEntityFurnaceCore.CarbonPerUnit("game:coke"));

    // The fallback belongs to the registry, not to this def: the same 1.0 a valueless flux grant gets.
    Assert.Equal(
      1f,
      MaterialRoleRegistry.ValueOf(
        Roles.Flux,
        new AssetLocation("iiex:crushed-limestone")
      ),
      4
    );
  }

  #endregion

  #region The seed mirrors the shipped asset

  /// <summary>The role tokens to compare across: the <see cref="Roles"/> constants unioned with the
  /// shipped file's own roles.</summary>
  private static IEnumerable<string> RoleTokens(
    IEnumerable<MaterialRoleDef> shipped
  ) =>
    typeof(Roles)
      .GetFields(BindingFlags.Public | BindingFlags.Static)
      .Where(f => f.IsLiteral && f.FieldType == typeof(string))
      .Select(f => (string)f.GetRawConstantValue()!)
      .Concat(shipped.Select(d => d.Role))
      .Select(r => r.ToLowerInvariant())
      .Distinct(StringComparer.Ordinal);

  /// <summary>One role assignment as a comparable line; codes are domain-normalised and a missing value
  /// is spelled <c>-</c>.</summary>
  private static string Row(MaterialRoleDef def) =>
    string.Join(
      " | ",
      def.Role.ToLowerInvariant(),
      def.Code is { Length: > 0 } c ? new AssetLocation(c).ToString() : "",
      def.PathPrefix ?? "",
      def.Value.HasValue
        ? def.Value.Value.ToString("0.####", CultureInfo.InvariantCulture)
        : "-"
    );

  [Fact]
  public void Seed_matches_the_shipped_materialroles_json() {
    // MaterialRoleSeeds claims to mirror assets/iiex/config/materialroles.json entry for entry. Read
    // from the source tree; there is no copy step for this file.
    string path = Path.Combine(
      RepoPaths.Assets("iiex"),
      "config",
      "materialroles.json"
    );
    Assert.True(File.Exists(path), $"missing shipped material roles at {path}");

    List<MaterialRoleDef> shipped =
      JsonConvert
        .DeserializeObject<MaterialRoleCatalogue>(File.ReadAllText(path))
        ?.Materials
      ?? throw new InvalidOperationException($"no 'materials' array in {path}");

    List<string> fromAsset = shipped
      // Mod-gated rows are excluded on both sides: they apply only when their mod is loaded, never headless.
      .Where(def => string.IsNullOrEmpty(def.RequiresMod))
      .Select(Row)
      .OrderBy(r => r, StringComparer.Ordinal)
      .ToList();
    List<string> fromSeed = RoleTokens(shipped)
      .SelectMany(MaterialRoleRegistry.OfRole)
      // The one exclusion: FuelRoleProbe registers a synthetic valueless fuel grant at module load. It is
      // not in the shipped file and must not be.
      .Where(def => def.Code != FuelRoleProbe.Code)
      .Select(Row)
      .OrderBy(r => r, StringComparer.Ordinal)
      .ToList();

    // Set equality in both directions, not a one-way "every asset row is seeded" check.
    Assert.Equal(fromAsset, fromSeed);
  }

  #endregion
}
