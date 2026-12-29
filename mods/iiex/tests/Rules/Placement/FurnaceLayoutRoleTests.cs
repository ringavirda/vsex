using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// A layout is a shaft or a firebox, never both: <see cref="FurnaceCellRoles.Chargeable"/> claims a
/// burden column and <see cref="FurnaceCellRoles.Firebox"/> a fuel bed, never on the same cells. Scans
/// every iiex block def with <see cref="DefinitionGoldens.Collect"/>.
/// </summary>
public class FurnaceLayoutRoleTests {
  private static readonly Assembly Mod = typeof(FurnaceCellRoles).Assembly;

  /// <summary>Whether <paramref name="blocktype"/>'s <c>attributes.multiblockRoles</c> names both
  /// <see cref="FurnaceCellRoles.Chargeable"/> and <see cref="FurnaceCellRoles.Firebox"/>.</summary>
  public static bool MarksChargeableAndFirebox(JObject blocktype) {
    if (blocktype["attributes"]?["multiblockRoles"] is not JObject roles)
      return false;
    IEnumerable<string> names = roles.Properties().Select(p => p.Name);
    return names.Contains(FurnaceCellRoles.Chargeable.ToString())
      && names.Contains(FurnaceCellRoles.Firebox.ToString());
  }

  /// <summary>Each of <paramref name="roles"/> whose <see cref="CellRole.IsSingle"/> differs from
  /// whether <paramref name="singles"/> names it, as <c>Name.IsSingle is x, expected y.</c></summary>
  public static IReadOnlyList<string> SingleCellMismatches(
    IEnumerable<KeyValuePair<string, CellRole>> roles,
    IReadOnlyCollection<string> singles
  ) =>
    [
      .. roles
        .Where(r => r.Value.IsSingle != singles.Contains(r.Key))
        .Select(r =>
          $"FurnaceCellRoles.{r.Key}.IsSingle is {r.Value.IsSingle}, expected "
          + $"{singles.Contains(r.Key)}."
        ),
    ];

  [Fact]
  public void No_iiex_layout_marks_both_chargeable_and_firebox() {
    foreach (
      IExDef def in Premise.NotEmpty(
        DefinitionGoldens.Collect("iiex", Mod),
        "iiex definitions"
      )
    ) {
      // Only a blocktype def carries attributes; a recipe def's ToJson() has a different shape.
      if (def.ToJson() is not JObject json)
        continue;
      Assert.False(
        MarksChargeableAndFirebox(json),
        $"{def.Location} marks both Chargeable and Firebox; a furnace holds a burden column or a fuel "
          + "bed, never both."
      );
    }
  }

  /// <summary>
  /// Only <see cref="FurnaceCellRoles.MetalTap"/>, <see cref="FurnaceCellRoles.SlagTap"/> and
  /// <see cref="FurnaceCellRoles.ChargeDoor"/> are single-cell roles.
  /// </summary>
  [Fact]
  public void Only_the_taps_are_single_cell_roles() {
    var singleByName = new[]
    {
      nameof(FurnaceCellRoles.MetalTap),
      nameof(FurnaceCellRoles.SlagTap),
      nameof(FurnaceCellRoles.ChargeDoor),
    };
    var roles = typeof(FurnaceCellRoles)
      .GetFields(BindingFlags.Public | BindingFlags.Static)
      .Where(f => f.FieldType == typeof(CellRole))
      .Select(f => KeyValuePair.Create(f.Name, (CellRole)f.GetValue(null)!));
    var wrong = SingleCellMismatches(
      Premise.NotEmpty(roles, "furnace cell roles"),
      singleByName
    );

    Assert.True(wrong.Count == 0, string.Join("\n", wrong));
  }

  // Fails when MarksChargeableAndFirebox names a layout holding one of the two roles, or misses
  // one holding both.
  [Fact]
  [PlantedDefect(
    typeof(FurnaceLayoutRoleTests),
    nameof(MarksChargeableAndFirebox)
  )]
  public void A_layout_with_both_roles_is_named() {
    static JObject Layout(params string[] roles) =>
      new() {
        ["attributes"] = new JObject {
          ["multiblockRoles"] = new JObject(
            roles.Select(r => new JProperty(r, "A"))
          ),
        },
      };
    string chargeable = FurnaceCellRoles.Chargeable.ToString();
    string firebox = FurnaceCellRoles.Firebox.ToString();

    Assert.True(MarksChargeableAndFirebox(Layout(chargeable, firebox)));
    Assert.False(MarksChargeableAndFirebox(Layout(chargeable)));
    Assert.False(MarksChargeableAndFirebox(Layout(firebox)));
    Assert.False(MarksChargeableAndFirebox(new JObject()));
  }

  // Fails when SingleCellMismatches misses a single role left off the list, or a listed role that
  // is not single.
  [Fact]
  [PlantedDefect(typeof(FurnaceLayoutRoleTests), nameof(SingleCellMismatches))]
  public void A_role_whose_single_flag_disagrees_with_the_list_is_named() {
    KeyValuePair<string, CellRole>[] roles =
    [
      KeyValuePair.Create("Tap", CellRole.Of("planted.tap", single: true)),
      KeyValuePair.Create("Stray", CellRole.Of("planted.stray", single: true)),
      KeyValuePair.Create("Shaft", CellRole.Of("planted.shaft")),
      KeyValuePair.Create("Listed", CellRole.Of("planted.listed")),
    ];

    Assert.Equal(
      [
        "FurnaceCellRoles.Stray.IsSingle is True, expected False.",
        "FurnaceCellRoles.Listed.IsSingle is False, expected True.",
      ],
      SingleCellMismatches(roles, ["Tap", "Listed"])
    );
  }
}
