using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Heat;
using IronIndustryExpanded.Structures.BeddingFloor;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Structures.Furnaces.Kilns;

/// <summary>
/// The calcining kiln's loose items: the kiln charge, crushed ore laid with kiln fuel, and the ore
/// clinker an over-fired band fuses into. Both draw on vanilla's crushed-ore shape.
/// </summary>
public class KilnItemDefinitions : IExItemDefProvider {
  /// <summary>The kiln charge's item code, without domain.</summary>
  public const string ChargeCode = "kilncharge";

  /// <summary>The ore clinker's item code, without domain.</summary>
  public const string ClinkerCode = "oreclinker";

  /// <summary>What a clinker crushes back to, one for one: vanilla's shared crushed iron.</summary>
  public const string ClinkerCrushesTo = "game:crushed-iron";

  /// <summary>Stack size of both items, iiex's crushed stack.</summary>
  public const int Stack = BulkOreItemDefinitions.CrushedStack;

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [Loose(domain, ChargeCode), Clinker(domain)];

  private static ExItemDef Clinker(string domain) =>
    Loose(domain, ClinkerCode)
      .RootKey(
        "crushingProps",
        new {
          crushedStack = new { type = "item", code = ClinkerCrushesTo },
          quantity = new { avg = 1 },
          hardnessTier = 3,
        }
      );

  private static ExItemDef Loose(string domain, string code) =>
    ExItemDef
      .Create(domain, code, $"ore/{code}")
      .Shape("game:item/resource/crushed/normal")
      .Texture("quartz", $"{domain}:item/resource/{code}")
      .MaxStackSize(Stack)
      .MaterialDensity(500)
      .Behavior(
        "GroundStorable",
        new {
          layout = "Messy12",
          collisionBox = new {
            x1 = 0,
            y1 = 0,
            z1 = 0,
            x2 = 1,
            y2 = 0.125,
            z2 = 1,
          },
        }
      )
      .CreativeCommon("*")
      .GuiTransform(
        new {
          translation = new {
            x = 3,
            y = 1,
            z = -25,
          },
          rotation = new {
            x = 149,
            y = 12,
            z = 0,
          },
          origin = new {
            x = 0.4,
            y = -0.1,
            z = 0.8,
          },
          scale = 2.54,
        }
      )
      .TpHandTransform(
        new {
          translation = new {
            x = -1.67,
            y = -1.1,
            z = -0.7,
          },
          rotation = new {
            x = 19,
            y = 26,
            z = -83,
          },
          scale = 0.48,
        }
      )
      .GroundTransform(
        new {
          translation = new {
            x = 0,
            y = 0.46,
            z = 0,
          },
          rotation = new {
            x = 0.1,
            y = 8,
            z = 0,
          },
          scale = 4.5,
        }
      );
}

/// <summary>Stamp helpers for the kiln charge: the fuel heat each ore unit carries and the ore it was laid from.</summary>
public static class KilnCharge {
  private const string OreKey = "ore";

  /// <summary>True when <paramref name="stack"/> is the kiln charge (<c>iiex:kilncharge</c>).</summary>
  public static bool Is([NotNullWhen(true)] ItemStack? stack) =>
    stack?.Collectible?.Code
      is { Domain: "iiex", Path: KilnItemDefinitions.ChargeCode };

  /// <summary>Stamps <paramref name="fuelPerOreUnit"/> (fuel heat value, bituminous = 1.0, per ore unit; negative
  /// reads as 0) into <see cref="BurdenMix.Fuel"/> and the laid ore's item code into the stack.</summary>
  public static void Write(
    ItemStack stack,
    float fuelPerOreUnit,
    string oreCode
  ) {
    Burden.Write(stack, new BurdenMix(1f, 0f, Math.Max(0f, fuelPerOreUnit)));
    stack.Attributes.SetString(OreKey, oreCode);
  }

  /// <summary>The fuel heat value per ore unit stamped on <paramref name="stack"/>; 0 when unstamped.</summary>
  public static float FuelPerOreUnit(ItemStack? stack) =>
    Burden.Read(stack).Fuel;

  /// <summary>The item code of the ore the charge was laid from; null when unstamped.</summary>
  public static string? OreCode(ItemStack? stack) =>
    stack?.Attributes?.GetString(OreKey);
}
