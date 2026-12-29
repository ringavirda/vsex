using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.BlockStructures.OreProcessing;

/// <summary>
/// Code-first blocktypes of the bulk ores: the seam blocks of the ironstone and massive hematite
/// bodies, the cracked block a seam collapses into, and the loose outcrop stones that mark
/// ironstone at the surface.
/// </summary>
public class BulkOreBlockDefinitions : IExBlockDefProvider {
  /// <summary>The seam block variants, the <c>type</c> states of <c>iiex:seamore-{type}</c>.</summary>
  public static readonly string[] SeamTypes = ["ironstone", "massivehematite"];

  /// <summary>Lumps one seam block drops on average; vanilla ore drops 1.25 chunks.</summary>
  public const double LumpsPerBlock = 1.25;

  /// <summary>Seam block resistance; softer than vanilla ore's 8.</summary>
  public const float Resistance = 6f;

  /// <summary>Vanilla iron ore's mining tier.</summary>
  public const int MiningTier = 3;

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [Seam(domain), Cracked(domain), Loose(domain)];

  /// <summary>The lump item a seam block of <paramref name="type"/> drops.</summary>
  public static string LumpOf(string type) =>
    type == BulkOreItemDefinitions.Ironstone
      ? $"iiex:{BulkOreItemDefinitions.LumpCode(BulkOreItemDefinitions.Ironstone)}"
      : $"iiex:{BulkOreItemDefinitions.LumpCode(BulkOreItemDefinitions.Hematite)}";

  // The four alternates of a seam face; a cracked block lays a crack overlay of the game's rock over each.
  private static JObject SeamTexture(bool cracked) {
    JObject Face(int n) {
      var face = new JObject {
        ["base"] = $"iiex:block/stone/seam/{{type}}{n}",
      };
      if (cracked)
        face["overlays"] = new JArray($"game:block/overlay/rock/cracked{n}");
      return face;
    }
    JObject texture = Face(1);
    texture["alternates"] = new JArray(Face(2), Face(3), Face(4));
    return texture;
  }

  private static ExBlockDef Common(ExBlockDef def) {
    def = def.Material(EnumBlockMaterial.Ore)
      .MiningTier(MiningTier)
      .Resistance(Resistance)
      .Replaceable(100)
      .StorageFlags(5)
      .MaxStackSize(64)
      .Shape("game:block/basic/cube")
      .DrawType("cube")
      .VariantGroup("type", SeamTypes)
      .Behavior("BreakIfFloating")
      .Sound("walk", "game:walk/stone")
      .SoundByTool(
        EnumTool.Pickaxe,
        "game:block/rock-hit-pickaxe",
        "game:block/rock-break-pickaxe"
      )
      .CreativeTab("general", "*")
      .CreativeTab("terrain", "*");
    foreach (string type in SeamTypes)
      def = def.RootKeyByType(
        "dropsByType",
        $"*-{type}",
        new[]
        {
          new
          {
            type = "item",
            code = LumpOf(type),
            quantity = new { avg = LumpsPerBlock, @var = 0 },
          },
        }
      );
    return def;
  }

  private static ExBlockDef Seam(string domain) =>
    Common(ExBlockDef.Create(domain, "seamore", "ore/seam"))
      .Attribute("propickable", true)
      .Behavior(
        "UnstableRock",
        new {
          collapsedBlock = $"{domain}:crackedore-{{type}}",
          collapseChance = 0.5,
          maxSupportDistance = 2,
          maxCollapseDistance = 1,
          impactDamageMul = 6,
        }
      )
      .Texture("all", SeamTexture(false));

  private static ExBlockDef Cracked(string domain) =>
    Common(ExBlockDef.Create(domain, "crackedore", "ore/cracked"))
      .Attribute("propickable", true)
      .Behavior("UnstableRock")
      .Texture("all", SeamTexture(true));

  // Three stone arrangements, the first and the rest turned the four ways, as vanilla's loose ores.
  private static JObject LooseShape() {
    var alternates = new JArray();
    for (int model = 1; model <= 3; model++)
      for (int turn = model == 1 ? 90 : 0; turn < 360; turn += 90)
        alternates.Add(
          new JObject {
            ["base"] = $"game:block/stone/loosestones/{{cover}}{model}",
            ["rotateY"] = turn,
          }
        );
    return new JObject {
      ["base"] = "game:block/stone/loosestones/{cover}1",
      ["alternates"] = alternates,
    };
  }

  private static ExBlockDef Loose(string domain) {
    ExBlockDef def = ExBlockDef
      .Create(domain, "looseore", "ore/looseore")
      .Material(EnumBlockMaterial.Stone)
      .VariantGroup("type", BulkOreItemDefinitions.Ironstone)
      .Resistance(0.15f)
      .Replaceable(6500)
      .VariantGroup("cover", "free", "snow")
      .Behavior("UnstableFalling")
      .Behavior(
        "RightClickPickup",
        new { dropsPickupMode = true, sound = "game:sounds/block/loosestone" }
      )
      .RootKey(
        "drops",
        new[]
        {
          new
          {
            type = "item",
            code = LumpOf(BulkOreItemDefinitions.Ironstone),
            quantity = new { avg = 1, @var = 0 },
          },
        }
      )
      .Texture("rock", $"{domain}:block/stone/seam/{{type}}1")
      .Sound("walk", "game:walk/stone*")
      .SideSolid(false)
      .LightAbsorption(0)
      .SingleSelectionBox(0, 0, 0, 1, 0.125f, 1)
      .RootKey("collisionbox", JValue.CreateNull())
      .RootKey("doNotRenderAtLod2", true)
      .RootKeyByType("drawtypeByType", "*-free", "JSON")
      .RootKeyByType("drawtypeByType", "*-snow", "JSONAndSnowLayer")
      .RootKeyByType("rainPermeableByType", "*-free", true)
      .RootKeyByType("rainPermeableByType", "*", false)
      .RootKeyByType(
        "sideopaqueByType",
        "*-snow",
        new { all = false, down = true }
      )
      .RootKeyByType("sideopaqueByType", "*", new { all = false })
      .RootKey("shape", LooseShape())
      .CreativeTab("general", "*-free");
    return def;
  }
}
