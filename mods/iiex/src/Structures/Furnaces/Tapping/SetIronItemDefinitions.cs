using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Materials;

namespace IronIndustryExpanded.Structures.Furnaces.Tapping;

/// <summary>
/// Itemtypes for iron set solid in a hearth: the lumps, and decarburized iron's chunk and bit. Pig iron's chunk is
/// <see cref="ItemPig.ChunkCode"/> and its bit is emitted from <c>config/metals/pigiron.json</c>.
/// </summary>
public class SetIronItemDefinitions : IExItemDefProvider {
  /// <summary>The item code of the lump of pig iron.</summary>
  public const string PigLumpCode = "metallump-pigiron";

  /// <summary>The item code of the lump of decarburized iron.</summary>
  public const string DecarburizedLumpCode = "metallump-decarburizediron";

  /// <summary>The item code of the chunk of decarburized iron.</summary>
  public const string DecarburizedChunkCode = "metalchunk-decarburizediron";

  /// <summary>The item code of the bit of decarburized iron.</summary>
  public const string DecarburizedBitCode = "metalbit-decarburizediron";

  private const string PigTexture = "game:block/metal/tarnished/iron";
  private const string DecarburizedTexture = "game:block/metal/ingot/iron";

  private const int PigMeltingPoint = 1150;
  private const int DecarburizedMeltingPoint = 1482;

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      Lump(domain, PigLumpCode, "pigiron", PigTexture, PigMeltingPoint),
      Lump(
        domain,
        DecarburizedLumpCode,
        "decarburizediron",
        DecarburizedTexture,
        DecarburizedMeltingPoint
      ),
      DecarburizedChunk(domain),
      DecarburizedBit(domain),
    ];

  private static ExItemDef Piece(
    string domain,
    string code,
    string assetPath,
    int units,
    int meltingPoint
  ) =>
    ExItemDef
      .Create(domain, code, assetPath)
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint })
      .Attribute("materialUnits", units)
      .CreativeCommon("*");

  private static ExItemDef Lump(
    string domain,
    string code,
    string metal,
    string texture,
    int meltingPoint
  ) =>
    Piece(domain, code, metal + "/metallump", ItemPig.PigUnits, meltingPoint)
      .Shape("iiex:item/metallump")
      // metallump.json binds its surfaces to the "#metal" texture code.
      .Texture("metal", texture)
      .MaxStackSize(16)
      .StorageFlags(257)
      .GuiTransform(
        new {
          translation = new {
            x = 2.4982,
            y = 0.9144,
            z = 0.0,
          },
          rotation = new {
            x = 149,
            y = 66,
            z = -180,
          },
          origin = new {
            x = 0.5018,
            y = 0.0856,
            z = 0.5373,
          },
          scale = 3.5539,
          rotate = true,
        }
      )
      .TpHandTransform(
        new {
          translation = new {
            x = -0.7831,
            y = -0.0087,
            z = -0.6868,
          },
          rotation = new {
            x = -159.5801,
            y = 150.0363,
            z = 6.6687,
          },
          origin = new {
            x = 0.5873,
            y = 0.0066,
            z = 0.5151,
          },
          scale = 0.75,
        }
      )
      .GroundTransform(
        new {
          translation = new {
            x = 0.0,
            y = 0.0822,
            z = 0.0,
          },
          rotation = new {
            x = 0,
            y = -12,
            z = 0,
          },
          origin = new {
            x = 0.5018,
            y = 0.0856,
            z = 0.5373,
          },
          scale = 4.8,
        }
      );

  private static ExItemDef DecarburizedChunk(string domain) =>
    Piece(
        domain,
        DecarburizedChunkCode,
        "decarburizediron/metalchunk",
        ItemPig.ChunkUnits,
        DecarburizedMeltingPoint
      )
      .Shape("iiex:item/metalchunk-set")
      .Texture("metal", DecarburizedTexture)
      .MaxStackSize(64)
      .StorageFlags(257)
      .GuiTransform(
        new {
          translation = new {
            x = 2.472,
            y = 0.94,
            z = 0.0,
          },
          rotation = new {
            x = 149,
            y = 44,
            z = -180,
          },
          origin = new {
            x = 0.528,
            y = 0.06,
            z = 0.5093,
          },
          scale = 5.9194,
          rotate = true,
        }
      )
      .TpHandTransform(
        new {
          translation = new {
            x = -0.7831,
            y = -0.0087,
            z = -0.6902,
          },
          rotation = new {
            x = -162.0985,
            y = 171.9092,
            z = 5.8323,
          },
          origin = new {
            x = 0.5873,
            y = 0.0066,
            z = 0.5176,
          },
          scale = 0.75,
        }
      )
      .GroundTransform(
        new {
          translation = new {
            x = 0.0,
            y = 0.0576,
            z = 0.0,
          },
          rotation = new {
            x = 0,
            y = 10,
            z = 0,
          },
          origin = new {
            x = 0.528,
            y = 0.06,
            z = 0.5093,
          },
          scale = 4.8,
        }
      );

  // Vanilla's nugget, as the pig iron bit wears it.
  private static ExItemDef DecarburizedBit(string domain) =>
    Piece(
        domain,
        DecarburizedBitCode,
        "decarburizediron/metalbit",
        ItemPig.BitUnits,
        DecarburizedMeltingPoint
      )
      .Shape("game:item/nugget")
      // The nugget shape's texture code is #ore (item/nugget.json).
      .Texture("ore", DecarburizedTexture)
      .MaxStackSize(128)
      .StorageFlags(261)
      .GuiTransform(
        new {
          translation = new {
            x = 0,
            y = 0,
            z = 0,
          },
          rotation = new {
            x = 176,
            y = 132,
            z = -21,
          },
          origin = new {
            x = 0.5,
            y = 0.07,
            z = 0.5,
          },
          scale = 5.61,
        }
      )
      .TpHandTransform(
        new {
          translation = new {
            x = -0.8,
            y = -0.1,
            z = -0.7,
          },
          rotation = new {
            x = 5,
            y = 82,
            z = 16,
          },
          origin = new {
            x = 0.5,
            y = 0.1,
            z = 0.5,
          },
          scale = 0.7,
        }
      )
      .GroundTransform(
        new {
          translation = new {
            x = 0,
            y = 0,
            z = 0,
          },
          rotation = new {
            x = 0,
            y = 0,
            z = 0,
          },
          origin = new {
            x = 0.5,
            y = 0,
            z = 0.5,
          },
          scale = 5,
        }
      );
}
