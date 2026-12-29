using System.Linq;
using System.Text;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;

namespace IronIndustryExpanded.Structures.Casting.Patterns;

/// <summary>Names a mold pattern's minimum pour temperature and its metals in its tooltip: metal poured below the
/// one, or other than the others, makes the whole cast scrap at shake-out.</summary>
[CollectibleBehaviorRegister]
public class CollectibleBehaviorPatternPourInfo(CollectibleObject collObj)
  : CollectibleBehavior(collObj) {
  /// <summary>The tooltip line, with the minimum as its argument.</summary>
  public const string LineKey = "iiex:pattern-minpour";

  /// <summary>The tooltip line, with the comma-separated metal names as its argument.</summary>
  public const string MetalsKey = "iiex:pattern-metals";

  /// <summary>The minimum pour temperature in C a pattern's casting jobs need.</summary>
  /// <returns>The minimum; 0 when the collectible is no pattern or needs none.</returns>
  public static float MinPourOf(CollectibleObject collectible) =>
    CastingWork.SpecsOf(collectible).FirstOrDefault()?.MinPourTemp ?? 0f;

  /// <summary>The molten-item codes a pattern's casting jobs list under <c>work.metals</c>.</summary>
  /// <returns>The codes in declared order; empty when there is no list.</returns>
  public static string[] MetalsOf(CollectibleObject collectible) =>
    [.. CastingWork.SpecsOf(collectible).FirstOrDefault()?.Metals ?? []];

  private static string MetalName(string code) {
    // A metal with no lang key of its own is named by its code, in English: iiex:metal- entries go first.
    string key =
      "iiex:metal-" + new AssetLocation(code).Path.Replace("ingot-", "");
    return Lang.HasTranslation(key)
      ? Lang.Get(key)
      : MoltenMetal.DisplayName(code);
  }

  public override void GetHeldItemInfo(
    ItemSlot inSlot,
    StringBuilder dsc,
    IWorldAccessor world,
    bool withDebugInfo
  ) {
    float minimum = MinPourOf(collObj);
    if (minimum > 0f)
      dsc.AppendLine(Lang.Get(LineKey, ExMeasure.Temperature(minimum)));
    string[] metals = MetalsOf(collObj);
    if (metals.Length > 0)
      dsc.AppendLine(
        Lang.Get(MetalsKey, string.Join(", ", metals.Select(MetalName)))
      );
  }

  /// <summary>Attaches the behaviour to every pattern whose casting jobs declare a minimum pour
  /// temperature or metals and that does not carry it. Run once the jobs are loaded, from <c>AssetsFinalize</c>, on both
  /// sides.</summary>
  /// <returns>How many collectibles gained the behaviour.</returns>
  public static int Attach(ICoreAPI api) {
    int attached = 0;
    foreach (CollectibleObject collectible in api.World.Collectibles) {
      if (
        collectible is not { Code: not null }
        || (MinPourOf(collectible) <= 0f && MetalsOf(collectible).Length == 0)
        || collectible.GetCollectibleBehavior<CollectibleBehaviorPatternPourInfo>(
          false
        ) != null
      )
        continue;
      var behavior = new CollectibleBehaviorPatternPourInfo(collectible);
      behavior.Initialize(new JsonObject(new JObject()));
      collectible.CollectibleBehaviors =
      [
        .. collectible.CollectibleBehaviors,
        behavior,
      ];
      attached++;
    }
    return attached;
  }
}
