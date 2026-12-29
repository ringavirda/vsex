using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Industry.Machining;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Text;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.BlockStructures.Forming;

/// <summary>The dies and cutters the fastener benches work with.</summary>
public class BenchDieItemDefinitions : IExItemDefProvider {
  /// <summary>The machine key the nail cutters' job is declared under, and the bench that reads it.</summary>
  public const string NailMachine = "nailcutter";

  /// <summary>The nail cutters' code, without a domain.</summary>
  public const string NailCuttersCode = "nailcutters";

  /// <summary>The machine key the rivet die's job is declared under.</summary>
  public const string RivetMachine = "riveter";

  /// <summary>The machine key the thread die's job is declared under.</summary>
  public const string BoltCutterMachine = "boltcutter";

  private static readonly string[] Machines =
  [
    NailMachine,
    RivetMachine,
    BoltCutterMachine,
  ];

  /// <summary>The key a bench's jobs are declared under, for its block's <c>type</c> variant.</summary>
  public static string JobMachineKey(string machine) => "iiex:" + machine;

  /// <summary>The bare machine name of a bench job, as the block's <c>type</c> variant spells it.</summary>
  public static string Bare(Job job) =>
    job.Machine[(job.Machine.IndexOf(':') + 1)..];

  /// <summary>Every job of the three benches, in machine and load order.</summary>
  public static IReadOnlyList<StrokeJob> BenchJobs(JobRegistry jobs) =>
    [
      .. Machines
        .SelectMany(m => jobs.JobsOf(JobMachineKey(m)))
        .Select(StrokeJob.Of),
    ];

  /// <summary>The bench jobs that name <paramref name="die"/> as their tool; empty for no die.</summary>
  public static IReadOnlyList<StrokeJob> JobsOfDie(
    JobRegistry jobs,
    ItemStack? die
  ) {
    IReadOnlyList<Job> named = jobs.ToolOf(die);
    return [.. BenchJobs(jobs).Where(j => named.Contains(j.Job))];
  }

  // The first bench job of the shared registry that takes the item with a full code.
  private static StrokeJob? Taking(string stock) =>
    BenchJobs(JobRegistry.Shared)
      .FirstOrDefault(j => j.Matches(stock, null, null));

  /// <summary>Strokes the riveter's bolt die makes heading one small square into four bolt blanks, one each.</summary>
  public const int BoltStrokes = 4;

  /// <summary>Strokes the riveter's rivet die makes heading one heading rod into a pile of four rivets, one each.</summary>
  public const int RivetStrokes = 4;

  /// <summary>Strokes the nail cutters make working one nail plate into one pile of nails, the plate drawn a quarter
  /// shorter each.</summary>
  public const int NailStrokes = 4;

  /// <summary>Strokes a bench works on one piece of the stock with item path <paramref name="stock"/> of this mod; 0
  /// for an item no bench takes.</summary>
  public static int StrokesOf(string stock) =>
    Taking("iiex:" + stock)?.Strokes ?? 0;

  /// <summary>The machine key of the bench with a job for <paramref name="stock"/>.</summary>
  /// <param name="stock">The full code of the stock item.</param>
  /// <returns>The bare machine key; null for an item no bench takes.</returns>
  public static string? MachineOf(AssetLocation stock) =>
    Taking(stock.ToString()) is { } job ? Bare(job.Job) : null;

  /// <summary>The thread die's code, without a domain; the metal variant follows.</summary>
  public const string ThreadDieCode = "threaddie";

  /// <summary>Strokes the bolt cutter makes threading one blank bundle.</summary>
  public const int ThreadStrokes = 4;

  /// <summary>Bundles a thread die threads before it wears out, by metal.</summary>
  public static readonly IReadOnlyDictionary<string, int> ThreadDieDurability =
    new Dictionary<string, int> {
      ["iron"] = 100,
      ["meteoriciron"] = 120,
      ["steel"] = 250,
    };

  /// <summary>Nail bundles one nail plate is cut into.</summary>
  public const int NailsPerPlate = 1;

  /// <summary>Width (vx) of the nail plate across the cut.</summary>
  public const float NailPlateWidthVx = 4f;

  /// <summary>Thickness (vx) of the nail plate, the depth the nail cutters cut.</summary>
  public const float NailPlateGaugeVx = 0.25f;

  /// <summary>The nail machine's drawn blade travel at the plate (vx), the CutterRod's offset.</summary>
  public const float NailTravelVx = 1.26f;

  /// <summary>Input-shaft radians per radian of the nail machine's crank: the shaft turns once a stroke.</summary>
  public const float NailRatio = 1f;

  /// <summary>The riveter's drawn header travel at the rod (vx), the ram's stroke over the last of which a head upsets.</summary>
  public const float HeaderTravelVx = 3f;

  /// <summary>The last of the header's travel (vx) over which the head is upset.</summary>
  public const float HeaderDepthVx = 1f;

  /// <summary>Input-shaft radians per radian of the riveter's crank, through its 2:1 gears.</summary>
  public const float HeaderRatio = 2f;

  /// <summary>Volume (vx^3) one rivet head upsets: the drawn head, 4 x 4 x 1 on a 2 x 2 shank, less the shank's
  /// section, at the 1 x 1 heading rod's scale, a rod stroke each.</summary>
  public const float RivetHeadVx3 = 1.5f;

  /// <summary>Volume (vx^3) one bolt head upsets: the drawn head, 1.0 x 1.8 x 1.8, less the 1.2 x 1.2 shank's
  /// section, over the blows that head the bundle.</summary>
  public const float BoltHeadVx3 = 1.8f;

  /// <summary>Volume (vx^3) of the three drawn thread ridges on a bolt's 1.2 x 1.2 shank: 0.15 long, 1.44 square
  /// over the shank's section, each; a stroke threads one bolt.</summary>
  public const float BoltThreadVx3 = 0.285f;

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [Dies(domain), NailCutters(domain), ThreadDie(domain)];

  // The riveter's two dies, one variant each.
  private static ExItemDef Dies(string domain) =>
    ExItemDef
      .Create(domain, "die", "machined/die")
      .Shape($"{domain}:item/rivetdie")
      .VariantGroup("type", ["rivet", "bolt"])
      // Each die carries its own wear.
      .MaxStackSize(1)
      .CreativeCommon("*")
      .RootKey(
        "shapeByType",
        new Dictionary<string, object> {
          ["*-bolt"] = new { @base = $"{domain}:item/boltdie" },
        }
      );

  /// <summary>The nail cutters: a bed knife and a moving cutter fitted as one set, forged at the grid, with no
  /// wear.</summary>
  private static ExItemDef NailCutters(string domain) =>
    ExItemDef
      .Create(domain, NailCuttersCode, "machined/nailcutters")
      .Shape($"{domain}:item/nailcutters")
      .Views(ItemViewKind.Lump)
      .MaxStackSize(1)
      .CreativeCommon("*");

  /// <summary>The thread die: forged at the anvil, one itemtype per metal, wearing a point a bundle threaded and leaving a spent die at 0.
  /// Only the steel die has a recipe and is listed in the creative tabs and the handbook.</summary>
  private static ExItemDef ThreadDie(string domain) {
    ExItemDef def = ExItemDef
      .Create(domain, ThreadDieCode, "machined/threaddie")
      .Shape($"{domain}:item/threaddie")
      .Views(ItemViewKind.Lump)
      .VariantGroup("metal", [.. ThreadDieDurability.Keys])
      .MaxStackSize(1)
      .MaterialDensity(7850)
      .Attribute("materialUnits", SpentToolItemDefinitions.ToolUnits)
      .CreativeCommon("*-steel");
    foreach ((string metal, int durability) in ThreadDieDurability) {
      def.TextureByType(
          $"*-{metal}",
          "metal",
          $"game:block/metal/ingot/{metal}"
        )
        .RootKeyByType("durabilityByType", $"*-{metal}", durability);
      JObject wear = SpentToolItemDefinitions.Wear(
        $"{domain}:{SpentToolItemDefinitions.ThreadDieCode}-{metal}"
      );
      def.RootKeyByType(
        "attributesByType",
        $"*-{metal}",
        metal == "steel" ? wear : MachineCutterItemDefinitions.Unlisted(wear)
      );
    }
    return def;
  }
}
