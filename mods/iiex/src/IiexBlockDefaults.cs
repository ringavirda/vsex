using System;
using System.Linq;
using ExpandedLib.Definitions;
using Newtonsoft.Json.Linq;

namespace IronIndustryExpanded;

/// <summary>
/// Gives every iiex block def the sounds and break particles of its main material, the one it is mostly drawn of
/// (<see cref="Declared"/>), else of its <c>blockmaterial</c>, which rules mining and stays as it is.
/// </summary>
public class IiexBlockDefaults : IExBlockDefDecorator {
  /// <summary>The texture key that carries a block's main material for its break particles.</summary>
  public const string ParticleKey = "mainmaterial";

  private const string Domain = "iiex";
  private const string PathPrefix = "blocktypes/";
  private const string MarkerPrefix = "iiex:block/furnace/";

  /// <summary>Def paths (<c>furnace/casing</c>, or <c>dir/*</c> for a folder) with their main material, an
  /// <c>EnumBlockMaterial</c> name that picks the sound set, and its texture: a key of the def's own textures, or a
  /// full texture path where the shape alone draws it. The first matching row wins.</summary>
  private static readonly (
    string Path,
    string Material,
    string Texture
  )[] Declared =
  [
    ("binder", "Metal", "iron5"),
    ("hearthmetal", "Metal", "all"),
    ("manualfluidpump", "Metal", "game:block/metal/corroded/normal4"),
    ("moltenpuddle", "Metal", "metal"),
    ("steamcondenser", "Metal", "game:block/metal/corroded/normal4"),
    ("steelcrucible", "Ceramic", "game:block/clay/vessel/sides/burned"),
    ("boiler/cornish", "Brick", "game:block/clay/brick/four/running/fire1"),
    ("casting/castanvil", "Metal", "cast-iron1"),
    ("casting/floorflask", "Sand", "backing"),
    ("casting/longflask", "Sand", "game:block/stone/sand/basalt"),
    ("casting/mold", "Metal", "iiex:block/metal/castiron"),
    ("casting/sandbed", "Sand", "andesite"),
    ("casting/smallflask", "Wood", "plank"),
    ("engine/horizontal", "Metal", "game:block/metal/sheet-plain/iron5"),
    ("engine/jetcondenser", "Metal", "iiex:block/metal/castiron"),
    ("engine/watt", "Metal", "iiex:block/metal/castiron"),
    ("flue/junction", "Brick", "brick"),
    ("flue/straight", "Brick", "brick"),
    ("forming/bellyhelve", "Wood", "game:block/wood/debarked/oak"),
    ("forming/bendingmachine", "Metal", "iiex:block/metal/castiron"),
    ("forming/boltcutter", "Metal", "iiex:block/metal/castiron"),
    ("forming/drillingpress", "Metal", "iiex:block/metal/castiron"),
    ("forming/horizontalboring", "Metal", "iiex:block/metal/castiron"),
    ("forming/lathe", "Metal", "iiex:block/metal/castiron"),
    ("forming/lathemirror", "Metal", "iiex:block/metal/castiron"),
    ("forming/nailcutter", "Metal", "iiex:block/metal/castiron"),
    ("forming/nailcuttermirror", "Metal", "iiex:block/metal/castiron"),
    ("forming/planer", "Metal", "iiex:block/metal/castiron"),
    ("forming/riveter", "Metal", "iiex:block/metal/castiron"),
    ("forming/rollingmill", "Metal", "iiex:block/metal/castiron"),
    ("forming/shaper", "Metal", "iiex:block/metal/castiron"),
    ("forming/shapermirror", "Metal", "iiex:block/metal/castiron"),
    ("forming/shear", "Metal", "iiex:block/metal/castiron"),
    ("forming/shearmirror", "Metal", "iiex:block/metal/castiron"),
    ("forming/steamhammer", "Metal", "iiex:block/metal/castiron"),
    ("furnace/bandedbrick", "Brick", "front1"),
    ("furnace/bandedbricklined", "Brick", "front1"),
    ("furnace/bandedbrickplain", "Brick", "front1"),
    ("furnace/casing", "Brick", "buff1"),
    ("furnace/chargedoor", "Brick", "game:block/clay/brick/four/running/fire1"),
    ("furnace/chargelid", "Metal", "game:block/metal/sheet-plain/iron5"),
    ("furnace/chargepile", "Gravel", "coke"),
    (
      "furnace/cokechargedoor",
      "Brick",
      "game:block/clay/brick/four/running/fire1"
    ),
    ("furnace/cokeovencore", "Brick", "north"),
    (
      "furnace/coldblasthearth",
      "Brick",
      "game:block/clay/brick/four/running/cream1"
    ),
    (
      "furnace/coldblasttop",
      "Brick",
      "game:block/clay/brick/four/running/fire1"
    ),
    ("furnace/cruciblecore", "Brick", "north"),
    ("furnace/cruciblehearth", "Ceramic", "burned"),
    ("furnace/cupolahearth", "Brick", "iiex:block/furnace/refractorybuff1"),
    ("furnace/cupolatop", "Brick", "game:block/clay/brick/four/running/fire1"),
    ("furnace/firebox", "Brick", "front1"),
    ("furnace/heatingcore", "Brick", "north"),
    (
      "furnace/heatinghearth",
      "Brick",
      "game:block/clay/brick/four/running/fire1"
    ),
    ("furnace/hollowfire", "Brick", "iiex:block/furnace/refractorybuff1"),
    ("furnace/hoopedbrick", "Brick", "front1"),
    ("furnace/hoopedbricklined", "Brick", "front1"),
    ("furnace/kilncone", "Metal", "iiex:block/metal/castiron"),
    ("furnace/kilncore-black", "Brick", "all"),
    ("furnace/kilncore-brown", "Brick", "all"),
    ("furnace/kilncore-cream", "Brick", "all"),
    ("furnace/kilncore-fire", "Brick", "all"),
    ("furnace/kilncore-gray", "Brick", "all"),
    ("furnace/kilncore-orange", "Brick", "all"),
    ("furnace/kilncore-red", "Brick", "all"),
    ("furnace/kilncore-tan", "Brick", "all"),
    ("furnace/kilneye", "Metal", "iiex:block/metal/castiron"),
    ("furnace/kilnhead", "Metal", "iiex:block/metal/castiron"),
    ("furnace/puddlingfirebox", "Brick", "burned"),
    ("furnace/puddlingfireboxmirror", "Brick", "burned"),
    ("furnace/puddlinghearth", "Metal", "iiex:block/metal/castiron"),
    ("furnace/puddlinghearthmirror", "Metal", "iiex:block/metal/castiron"),
    ("furnace/puddlingpull", "Metal", "iiex:block/metal/castiron"),
    (
      "furnace/puddlingroof",
      "Brick",
      "game:block/clay/brick/four/running/fire1"
    ),
    (
      "furnace/puddlingroofmirror",
      "Brick",
      "game:block/clay/brick/four/running/fire1"
    ),
    ("furnace/puddlingtop", "Metal", "iiex:block/metal/castiron"),
    ("furnace/roofarch", "Brick", "front1"),
    ("furnace/twintubblower", "Wood", "game:block/wood/debarked/oak"),
    ("furnace/twintubblowermirror", "Wood", "game:block/wood/debarked/oak"),
    ("hopper/top", "Brick", "fire1"),
    ("molten/canal/brick/bend", "Brick", "game:block/clay/vessel/sides/burned"),
    ("molten/canal/brick/sloperunner", "Brick", "granite1"),
    (
      "molten/canal/brick/start",
      "Brick",
      "game:block/clay/vessel/sides/burned"
    ),
    ("molten/canal/brick/straight", "Brick", "granite1"),
    (
      "molten/canal/brick/tjunction",
      "Brick",
      "game:block/clay/vessel/sides/burned"
    ),
    (
      "molten/canal/brick/xjunction",
      "Brick",
      "game:block/clay/vessel/sides/burned"
    ),
    ("molten/canal/brick/tap", "Brick", "burned"),
    ("molten/ladle", "Metal", "iiex:block/metal/castiron"),
    ("molten/ladlesupport", "Metal", "iiex:block/metal/castiron"),
    ("molten/shankladle", "Metal", "game:block/metal/sheet-plain/iron5"),
    ("mpenergy/bevel", "Metal", "iiex:block/metal/castiron"),
    ("mpenergy/breastwheel", "Brick", "brick"),
    ("mpenergy/breastwheellarge", "Brick", "brick"),
    ("mpenergy/breastwheellargemirror", "Brick", "brick"),
    ("mpenergy/breastwheelmirror", "Brick", "brick"),
    ("mpenergy/disengagingcoupling", "Metal", "iiex:block/metal/castiron"),
    ("mpenergy/flywheel", "Metal", "iiex:block/metal/castiron"),
    ("mpenergy/flywheellarge", "Metal", "iiex:block/metal/castiron"),
    ("mpenergy/shaft", "Metal", "iiex:block/metal/castiron"),
    ("mpenergy/shaftlinegear", "Metal", "iiex:block/metal/castiron"),
    ("mpenergy/shaftpulley", "Metal", "iiex:block/metal/castiron"),
    ("mpenergy/takeoff", "Metal", "iiex:block/metal/castiron"),
    ("ore/beddingfloor", "Brick", "fire1"),
    ("ore/beddingfloortimber", "Wood", "oak"),
    ("ore/cracked", "Stone", "all"),
    ("ore/looseore", "Stone", "rock"),
    ("ore/seam", "Stone", "all"),
    ("pipe/fluidintake", "Metal", "game:block/metal/sheet-plain/iron2"),
    ("pipe/injector", "Metal", "iiex:block/metal/castiron"),
    ("pipe/pressurevalve", "Metal", "iiex:block/metal/castiron"),
    ("pipe/valve", "Metal", "iiex:block/metal/castiron"),
    ("smokestack/intake", "Brick", "brick"),
    ("slag/block", "Stone", "all"),
    ("slag/bricks", "Stone", "all"),
    ("slag/brickslab", "Stone", "iiex:block/slag/slag"),
    ("slag/brickstairs", "Stone", "iiex:block/slag/slag"),
    ("slag/path", "Gravel", "all"),
    ("slag/pathslab", "Gravel", "normal1"),
    ("slag/pathstairs", "Gravel", "normal1"),
    ("storage/storagerack", "Wood", "game:block/wood/planks/generic"),
    ("structural/beam", "Metal", "iron5"),
    ("structural/bracket", "Metal", "cast-iron1"),
    ("structural/column", "Metal", "cast-iron1"),
    ("structural/floor", "Brick", "fire1"),
    ("structural/grating", "Metal", "cast-iron1"),
    ("structural/railing", "Metal", "cast-iron1"),
    ("structural/rakingrailing", "Metal", "cast-iron1"),
    ("structural/stairs", "Brick", "fire1"),
    ("structural/wallbox", "Brick", "fire1"),
    ("crafting/*", "Wood", "game:block/wood/planks/generic"),
    ("mpenergy/axlewall/brick", "Brick", "wall"),
    ("mpenergy/axlewall/rock", "Stone", "wall"),
    ("mpenergy/axlewall/*", "Wood", "plank"),
    ("mpenergy/wallboxmain/*", "Metal", "cast-iron1"),
    ("pipe/cast/passthrough", "Brick", "front1"),
    ("pipe/cast/passthroughbanded", "Brick", "front1"),
    ("pipe/cast/passthroughbend", "Brick", "front1"),
    ("pipe/cast/*", "Metal", "iiex:block/metal/castiron"),
    ("pipe/riveted/passthrough", "Brick", "front1"),
    ("pipe/riveted/passthroughbanded", "Brick", "front1"),
    ("pipe/riveted/passthroughbend", "Brick", "front1"),
    ("pipe/riveted/*", "Metal", "game:block/metal/sheet/iron4"),
  ];

  /// <inheritdoc />
  public void Decorate(ExBlockDef def) {
    if (def.Domain != Domain)
      return;

    var json = def.ToJson();
    var main = Find(def.Location.Path);
    if (main is { } row)
      def.SoundsFromMaterial(row.Material, true);
    else
      def.SoundsFromMaterial();
    if (json["particlesTextureCode"] != null)
      return;
    if (main is { } declared)
      NameParticle(def, json, declared.Path, declared.Texture);
    else if (
      MainTexture(def.Code, (string?)json["blockmaterial"]) is { } texture
    )
      def.ParticleTexture(ParticleKey, texture);
  }

  private static (string Path, string Material, string Texture)? Find(
    string location
  ) {
    string path = location[PathPrefix.Length..^".json".Length];
    foreach (var row in Declared)
      if (
        row.Path == path
        || row.Path.EndsWith("/*") && path.StartsWith(row.Path[..^1])
      )
        return row;
    return null;
  }

  private static void NameParticle(
    ExBlockDef def,
    JObject json,
    string path,
    string texture
  ) {
    if (texture.Contains(':')) {
      def.ParticleTexture(ParticleKey, texture);
      return;
    }

    bool found = false;
    if (json["textures"]?[texture] is { } plain && Base(plain) is { } own) {
      def.Texture(ParticleKey, own, Overlays(plain));
      found = true;
    }
    if (json["texturesByType"] is JObject byType)
      foreach (var entry in byType.Properties())
        if (entry.Value[texture] is { } typed && Base(typed) is { } typedBase) {
          def.TextureByType(
            entry.Name,
            ParticleKey,
            typedBase,
            Overlays(typed)
          );
          found = true;
        }
    if (!found)
      throw new InvalidOperationException(
        $"{path} declares main texture key \"{texture}\" that its textures lack"
      );
    def.ParticleTexture(ParticleKey);
  }

  private static string? Base(JToken texture) => (string?)texture["base"];

  private static string[] Overlays(JToken texture) =>
    (texture["overlays"] as JArray)
      ?.Select(o => (string)o!)
      .Where(o => !o.StartsWith(MarkerPrefix))
      .ToArray()
    ?? [];

  private static string? MainTexture(string code, string? material) {
    if (code.StartsWith("slag-"))
      return "iiex:block/slag/slag";
    return material switch {
      "Metal" => "game:block/metal/sheet-plain/iron5",
      "Ceramic" => "game:block/clay/brick/four/running/cream1",
      "Wood" => "game:block/wood/planks/pine1",
      "Stone" => "game:block/stone/sand/basalt",
      "Ore" => "iiex:block/stone/seam/{type}1",
      "Gravel" => "iiex:block/slag/slag",
      "Soil" => "game:block/coal/coke",
      _ => null,
    };
  }
}
