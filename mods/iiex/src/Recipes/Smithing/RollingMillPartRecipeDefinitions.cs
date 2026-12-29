using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Structures.Machines.RollingMill;

namespace IronIndustryExpanded.Recipes.Smithing;

/// <summary>Smithing (anvil) recipes for the rolling mill's screw blank, screw key, nut plate blank and screw box blank, each
/// forged from one ingot: three in iron, the screw box in brass.</summary>
public class RollingMillPartRecipeDefinitions : IExRecipeDefProvider {
  /// <summary>The screw's blank, two layers of a bar along the ingot with a square head upset at one end and the tip chamfered; 40 voxels.</summary>
  public static readonly string[][] ScrewBlankPattern =
  [
    ["###", "##_", "##_", "##_", "##_", "##_", "##_", "##_", "##_", "##_"],
    ["###", "##_", "##_", "##_", "##_", "##_", "##_", "##_", "##_", "___"],
  ];

  /// <summary>A cross of two arms with a square socket at its middle; 24 voxels.</summary>
  public static readonly string[][] ScrewKeyPattern =
  [
    [
      "_____#_____",
      "_____#_____",
      "_____#_____",
      "_____#_____",
      "____###____",
      "#####_#####",
      "____###____",
      "_____#_____",
      "_____#_____",
      "_____#_____",
      "_____#_____",
    ],
  ];

  /// <summary>A plate with its two stud holes punched; 19 voxels.</summary>
  public static readonly string[][] NutPlateBlankPattern =
  [
    ["#######", "#_###_#", "#######"],
  ];

  /// <summary>A four by four block with its bore punched through the upper two layers; 40 voxels.</summary>
  public static readonly string[][] ScrewBoxBlankPattern =
  [
    ["####", "####", "####", "####"],
    ["####", "#__#", "#__#", "####"],
    ["####", "#__#", "#__#", "####"],
  ];

  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      Part(
        domain,
        RollingMillPartItemDefinitions.ScrewBlankCode,
        "Rolling mill screw blank",
        "iron",
        ScrewBlankPattern
      ),
      Part(
        domain,
        RollingMillPartItemDefinitions.ScrewKeyCode,
        "Rolling mill screw key",
        "iron",
        ScrewKeyPattern
      ),
      Part(
        domain,
        RollingMillPartItemDefinitions.NutPlateBlankCode,
        "Rolling mill nut plate blank",
        "iron",
        NutPlateBlankPattern
      ),
      Part(
        domain,
        RollingMillPartItemDefinitions.ScrewBoxBlankCode,
        "Rolling mill screw box blank",
        "brass",
        ScrewBoxBlankPattern
      ),
    ];

  private static ExRecipeDef Part(
    string domain,
    string code,
    string name,
    string metal,
    string[][] pattern
  ) =>
    ExRecipeDef
      .Create(domain, "smithing", code)
      .Body(
        new {
          ingredient = new { type = "item", code = $"game:ingot-{metal}" },
          name,
          pattern,
          code,
          output = new { type = "item", code = $"{domain}:{code}" },
        }
      );
}
