using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Motion;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Structures.Furnaces;

/// <summary>The one kind of brick a furnace part is built of and drawn in.</summary>
internal static class PartBrick {
  /// <summary>The stored key of the kind paid; its value is the brick's code with its domain.</summary>
  public const string Key = "common";

  /// <summary>The bricks a part may be built of.</summary>
  public static readonly string[] Codes =
  [
    "game:burnedbrick-black",
    "game:burnedbrick-brown",
    "game:burnedbrick-cream",
    "game:burnedbrick-gray",
    "game:burnedbrick-orange",
    "game:burnedbrick-red",
    "game:burnedbrick-tan",
    "game:burnedbrick-clinker",
    "game:burnedbrick-fire",
    "game:refractorybrick-fired-tier1",
    "game:refractorybrick-fired-tier2",
    "game:refractorybrick-fired-tier3",
  ];

  /// <summary>The kind of a part placed from a stack that names none, and of a part saved with none.</summary>
  public const string Default = "game:refractorybrick-fired-tier1";

  /// <summary>The kind <paramref name="stack"/> carries in its <see cref="Key"/> attribute.</summary>
  /// <returns><see cref="Default"/> for a null stack, or one with no kind or a code not among <see cref="Codes"/>.</returns>
  public static string Of(ItemStack? stack) =>
    stack?.Attributes?.GetString(Key) is { } code && Codes.Contains(code)
      ? code
      : Default;

  /// <summary>Adds a block texture <c>common-{path}</c> for each of <see cref="Codes"/>, which the
  /// construction's <c>paidTextures</c> binding <c>common-{common}</c> draws, and the <c>common</c> a part with no
  /// brick stored is drawn in.</summary>
  /// <param name="def">The part's definition.</param>
  /// <param name="bare">The brick of that <c>common</c>, the last word of one of <see cref="Codes"/>.</param>
  public static ExBlockDef Textures(ExBlockDef def, string bare = "red") {
    (string own, string[] tint) = BandedBrickDefinitions.FaceTexture(bare);
    def = def.Texture(Key, own, tint);
    foreach (string code in Codes) {
      // The last word of a code is the brick's name in BandedBrick.Bricks.
      (string baseTexture, string[] overlays) =
        BandedBrickDefinitions.FaceTexture(code[(code.LastIndexOf('-') + 1)..]);
      def = def.Texture(
        $"{Key}-{code[(code.IndexOf(':') + 1)..]}",
        baseTexture,
        overlays
      );
    }
    return def;
  }

  /// <summary>Binds texture code <paramref name="code"/> of the part's drawing to the refractory brick a stage paid under
  /// <paramref name="key"/>, among the textures <see cref="Textures"/> adds.</summary>
  /// <param name="stages">The part's construction.</param>
  /// <param name="code">A texture code of the shape, drawn as the shape names it until the stage is paid.</param>
  /// <param name="key">The key the stage's <see cref="BrickStages.RequireRefractory"/> stores the tier under.</param>
  public static ConstructionStages PaidRefractory(
    this ConstructionStages stages,
    string code,
    string key
  ) => stages.PaidTexture(code, $"{Key}-refractorybrick-fired-{{{key}}}");

  /// <summary>The textures a part's moving shape wears for the brick paid. Call on the client's main
  /// thread.</summary>
  /// <param name="construction">The part's construction.</param>
  /// <param name="tesselator">The tesselator the shape is drawn with.</param>
  public static MotionTextures Worn(
    ExRightClickConstructable construction,
    ITesselatorAPI tesselator
  ) {
    ITexPositionSource source = construction.PaidTextureSource(
      tesselator,
      out string paidKey
    );
    return new MotionTextures(paidKey, () => source);
  }
}
