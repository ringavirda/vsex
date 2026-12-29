using System.Collections.Generic;

namespace IronIndustryExpanded.Structures.Crafting.CastAnvil;

/// <summary>The cast anvil's face plate: the metals it is forged in, the vanilla metal whose anvil tier each takes,
/// and the steel ingots that forge the steel face.</summary>
public static class AnvilFace {
  /// <summary>The face plate's code, without a domain; the metal follows.</summary>
  public const string FaceCode = "anvilface";

  /// <summary>The key's code, without a domain.</summary>
  public const string KeyCode = "anvilkey";

  /// <summary>Material units a face represents: its three ingots.</summary>
  public const int FaceUnits = 300;

  /// <summary>Material units a key represents: the 17 voxels of its smithing pattern at 42 voxels to 100 units, rounded
  /// down to whole 5 unit bits.</summary>
  public const int KeyUnits = 40;

  /// <summary>The metal variant of the face every steel ingot in <see cref="SteelIngots"/> forges.</summary>
  public const string Steel = "steel";

  /// <summary>Face metal to the vanilla metal whose anvil tier the face takes.</summary>
  public static readonly IReadOnlyDictionary<string, string> TierMetal =
    new Dictionary<string, string> {
      ["iron"] = "iron",
      ["meteoriciron"] = "meteoriciron",
      [Steel] = "steel",
    };

  /// <summary>Face metal to the melting point in degrees C of its vanilla ingot; half of it is the face's working
  /// temperature.</summary>
  public static readonly IReadOnlyDictionary<string, int> MeltingPoint =
    new Dictionary<string, int> {
      ["iron"] = 1482,
      ["meteoriciron"] = 1476,
      [Steel] = 1502,
    };

  /// <summary>Item codes, with a domain, of the ingots that forge the steel face; one smithing definition is
  /// generated per entry. Another mod's steels are appended before definitions are collected.</summary>
  public static readonly List<string> SteelIngots =
  [
    "game:ingot-steel",
    "iiex:ingot-cruciblesteel",
  ];

  /// <summary>The face's smithing pattern: layer 0 the 16 x 6 face, layer 1 the 15 x 2 tongue on rows 2 and 3.</summary>
  public static readonly string[][] FacePattern =
  [
    [
      "################",
      "################",
      "################",
      "################",
      "################",
      "################",
    ],
    [
      "________________",
      "________________",
      "###############_",
      "###############_",
      "________________",
      "________________",
    ],
  ];

  /// <summary>The key's smithing pattern: layer 0 a row of 16, layer 1 one voxel at the head end.</summary>
  public static readonly string[][] KeyPattern =
  [
    ["################"],
    ["#_______________"],
  ];
}
