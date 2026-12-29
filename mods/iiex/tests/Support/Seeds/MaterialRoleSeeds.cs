using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Materials;

namespace IronIndustryExpanded.Tests;

/// <summary>Seeds <see cref="MaterialRoleRegistry"/> with iiex's default material-role
/// assignments, mirroring <c>assets/iiex/config/materialroles.json</c>. Called from a test
/// assembly's module initializer and again after anything that empties the registry; idempotent.</summary>
public static class MaterialRoleSeeds {
  /// <summary>Idempotently registers the iiex default roles (clearing first for a clean slate).</summary>
  public static void SeedIiexDefaults() {
    MaterialRoleRegistry.Clear();
    MaterialRoleRegistry.Register(
      new MaterialRoleDef { Role = Roles.Flux, Code = "iiex:crushed-limestone" }
    );
    MaterialRoleRegistry.Register(
      new MaterialRoleDef {
        Role = Roles.Fuel,
        Code = "game:coke",
        Value = 2f,
      }
    );
    // Carbon per unit: 0.28 against coke's 1.0. Read by
    // `BlockEntityFurnaceCore.CarbonPerUnit`; must match `assets/iiex/config/materialroles.json`.
    MaterialRoleRegistry.Register(
      new MaterialRoleDef {
        Role = Roles.Fuel,
        Code = "game:charcoal",
        Value = 0.56f,
      }
    );
    // Heat per piece against bituminous; must match `assets/iiex/config/materialroles.json`.
    foreach (
      (string code, float value) in new[]
      {
        ("game:ore-bituminouscoal", 1f),
        ("game:ore-anthracite", 1f),
        ("game:coke", 1f),
        ("game:charcoal", 0.75f),
        ("game:ore-lignite", 0.6f),
        ("game:peatbrick", 0.5f),
      }
    )
      MaterialRoleRegistry.Register(
        new MaterialRoleDef {
          Role = Roles.KilnFuel,
          Code = code,
          Value = value,
        }
      );
    MaterialRoleRegistry.Register(
      new MaterialRoleDef { Role = Roles.Scrap, Code = "game:metalbit-iron" }
    );
    MaterialRoleRegistry.Register(
      new MaterialRoleDef { Role = Roles.Scrap, Code = "game:metalbit-steel" }
    );
    // Our own bits carry the scrap role too: cast and pig iron pay out in their own bits, not vanilla's.
    MaterialRoleRegistry.Register(
      new MaterialRoleDef {
        Role = Roles.Scrap,
        Code = "iiex:metalbit-castiron",
      }
    );
    MaterialRoleRegistry.Register(
      new MaterialRoleDef { Role = Roles.Scrap, Code = "iiex:metalbit-pigiron" }
    );
    MaterialRoleRegistry.Register(
      new MaterialRoleDef {
        Role = Roles.Scrap,
        Code = "iiex:metalbit-cruciblesteel",
      }
    );
    // The pig family carries the scrap role: the cupola charges pig and scrap directly.
    MaterialRoleRegistry.Register(
      new MaterialRoleDef { Role = Roles.Scrap, Code = "iiex:pig" }
    );
    MaterialRoleRegistry.Register(
      new MaterialRoleDef {
        Role = Roles.Scrap,
        Code = "iiex:metalchunk-pigiron",
      }
    );
    // Iron set in a hearth: cupola scrap, pig or decarburized.
    foreach (
      string code in new[]
      {
        "iiex:metallump-pigiron",
        "iiex:metallump-decarburizediron",
        "iiex:metalchunk-decarburizediron",
        "iiex:metalbit-decarburizediron",
      }
    )
      MaterialRoleRegistry.Register(
        new MaterialRoleDef { Role = Roles.Scrap, Code = code }
      );
    // A face taken off the cast anvil and its key are cupola scrap.
    foreach (
      string code in new[]
      {
        "iiex:anvilface-iron",
        "iiex:anvilface-meteoriciron",
        "iiex:anvilface-steel",
        "iiex:anvilkey",
        "iiex:cuttings-castiron",
        "iiex:cuttings-iron",
      }
    )
      MaterialRoleRegistry.Register(
        new MaterialRoleDef { Role = Roles.Scrap, Code = code }
      );
    // No `charge` grant: burden is recognised by its own item identity (`Burden.IsAny`), not by a role.
    MaterialRoleRegistry.Register(
      new MaterialRoleDef { Role = Roles.IronOre, PathPrefix = "crushed-iron" }
    );
    MaterialRoleRegistry.Register(
      new MaterialRoleDef { Role = Roles.IronOre, Code = "game:crushed-iron" }
    );
    // The seam ores' crushed stages and the roasted ironstone are burden ore too.
    foreach (
      string code in new[]
      {
        "iiex:crushed-ironstone",
        "iiex:hematite-massive-crushed",
        "iiex:roasted-ironstone",
      }
    )
      MaterialRoleRegistry.Register(
        new MaterialRoleDef { Role = Roles.IronOre, Code = code }
      );
  }
}
