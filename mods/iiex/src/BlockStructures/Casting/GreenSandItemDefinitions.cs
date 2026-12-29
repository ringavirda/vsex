using System.Collections.Generic;
using ExpandedLib.Definitions;

namespace IronIndustryExpanded.BlockStructures.Casting;

/// <summary>Green sand: the molding sand a casting cell is rammed with.</summary>
public class GreenSandItemDefinitions : IExItemDefProvider {
  /// <summary>The item code.</summary>
  public const string Code = "greensand";

  /// <summary>The texture of the item and of the cell's rammed-sand meshes.</summary>
  public const string Texture = "game:block/stone/sand/basalt";

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [GreenSand(domain)];

  private static ExItemDef GreenSand(string domain) =>
    ExItemDef
      .Create(domain, Code, "ore/greensand")
      .Shape("game:item/food/flour")
      .TextureAll(Texture)
      .MaxStackSize(64)
      .MaterialDensity(1600)
      .CreativeCommon("*")
      .GuiTransform(
        new {
          translation = new {
            x = 0,
            y = 0,
            z = 0,
          },
          rotation = new {
            x = 171,
            y = 57,
            z = -20,
          },
          origin = new {
            x = 0.46,
            y = 0.08,
            z = 0.48,
          },
          scale = 2.75,
        }
      )
      .TpHandTransform(
        new {
          translation = new {
            x = -1.87,
            y = -1.25,
            z = -0.8,
          },
          rotation = new {
            x = 70,
            y = 11,
            z = -65,
          },
          scale = 0.41,
        }
      )
      .GroundTransform(
        new {
          translation = new {
            x = 0,
            y = 0.45,
            z = 0,
          },
          rotation = new {
            x = 0.1,
            y = 8,
            z = -0.1,
          },
          scale = 4.5,
        }
      );
}
