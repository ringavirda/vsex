using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Registries;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;

namespace ExpandedLib.Definitions;

/// <summary>Injects every registered code-first block, item and recipe definition into the
/// server's asset manager as synthetic assets for the vanilla object loader to build. A definition the
/// mod's own build wrote as a file is left to that file, unless a release override is in force.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public class ExDefinitionModSystem : ModSystem {
  // Server only: the object loader that consumes blocktypes is server-side.
  public override bool ShouldLoad(EnumAppSide side) =>
    side == EnumAppSide.Server;

  // Must run before the object loader (0.2) and after base assets are indexed (0).
  public override double ExecuteOrder() => 0.04;

  public override void AssetsLoaded(ICoreAPI api) =>
    Inject(
      api,
      fromFiles: ExReleases.Override == null && ExReleases.Env == null
    );

  /// <summary>Injects the registered definitions into <paramref name="api"/>'s assets; a server only.
  /// With <paramref name="fromFiles"/> a definition the build step wrote as a loaded file is not
  /// injected.</summary>
  internal void Inject(ICoreAPI api, bool fromFiles) {
    if (api.Side != EnumAppSide.Server)
      return;

    ExDefinitions.RunContributors(api);

    var origin = new ExDefinitionOrigin();

    // Read from the catalogue assets; ProcessRouteRegistry is only populated at AssetsFinalize.
    var routes = ProcessRouteLoader.Parse(
      ProcessRouteLoader.Read(api),
      out var routeErrors
    );
    var generated = ProcessItemEmitter.Emit(routes, out var skipped);
    foreach (ExItemDef def in generated)
      ExDefinitions.RegisterItem(def);

    foreach (string error in routeErrors)
      api.Logger.Error("[exlib] invalid stage route - " + error);
    foreach (string note in skipped)
      api.Logger.Notification(
        "[exlib] stage names a code it does not build - " + note
      );

    foreach (ExBlockDef def in ExDefinitions.Blocks)
      foreach (string key in Audit(def))
        api.Logger.Warning(
          "[exlib] {0}: root key '{1}' is not a blocktype key the game reads",
          def.QualifiedCode,
          key
        );
    foreach (ExItemDef def in ExDefinitions.Items)
      foreach (string key in Audit(def))
        api.Logger.Warning(
          "[exlib] {0}: root key '{1}' is not an itemtype key the game reads",
          def.Domain + ":" + def.Code,
          key
        );

    foreach (ExItemDef def in ExDefinitions.Items)
      def.SpreadAllTexture(shape => ShapeTextureKeys(api, shape));

    bool Stands(AssetLocation location) =>
      fromFiles && ExDefinitions.StandsInFile(location, api.Assets.AllAssets);

    (int injected, int read) Add(
      IEnumerable<(AssetLocation location, IAsset asset)> built
    ) {
      int injected = 0;
      int read = 0;
      foreach (var (location, asset) in built)
        if (Stands(location))
          read++;
        else {
          api.Assets.Add(location, asset);
          injected++;
        }
      return (injected, read);
    }

    var (blocks, readBlocks) = Add(ExDefinitions.BuildBlockAssets(origin));
    var (items, readItems) = Add(ExDefinitions.BuildItemAssets(origin));
    var (recipes, readRecipes) = Add(ExDefinitions.BuildRecipeAssets(origin));

    ExDefinitions.RecordInjected(
      ExDefinitions
        .Blocks.Select(d => d.Location)
        .Concat(ExDefinitions.Items.Select(d => d.Location))
        .Concat(ExDefinitions.Recipes.Select(d => d.Location))
    );

    if (ExDefinitions.DroppedRecipes > 0)
      api.Logger.Notification(
        "[exlib] Left out {0} code-first recipe(s) of withheld releases.",
        ExDefinitions.DroppedRecipes
      );
    if (blocks > 0)
      api.Logger.Notification(
        "[exlib] Injected {0} code-first block definition(s).",
        blocks
      );
    if (items > 0)
      api.Logger.Notification(
        "[exlib] Injected {0} code-first item definition(s).",
        items
      );
    if (recipes > 0)
      api.Logger.Notification(
        "[exlib] Injected {0} code-first recipe file(s).",
        recipes
      );
    if (readBlocks + readItems + readRecipes > 0)
      api.Logger.Notification(
        "[exlib] Read {0} block, {1} item and {2} recipe definition(s) from the mods' files.",
        readBlocks,
        readItems,
        readRecipes
      );
  }

  private static IEnumerable<string> ShapeTextureKeys(
    ICoreAPI api,
    string shapeBase
  ) {
    AssetLocation location = new AssetLocation(shapeBase)
      .WithPathPrefixOnce("shapes/")
      .WithPathAppendixOnce(".json");
    return
      api.Assets.TryGet(location)?.ToObject<JObject>()?["textures"]
        is JObject textures
      ? textures.Properties().Select(p => p.Name).ToList()
      : [];
  }

  /// <summary>The root keys of <paramref name="def"/>'s emitted JSON that are not a key the block
  /// loader reads. Empty when every key is known.</summary>
  internal static IReadOnlyList<string> Audit(ExBlockDef def) =>
    UnknownRootKeys(def.ToJson(), KnownRootKeys.IsKnownBlockKey);

  /// <summary>Item-side sibling of <see cref="Audit(ExBlockDef)"/>.</summary>
  internal static IReadOnlyList<string> Audit(ExItemDef def) =>
    UnknownRootKeys(def.ToJson(), KnownRootKeys.IsKnownItemKey);

  private static IReadOnlyList<string> UnknownRootKeys(
    JObject json,
    System.Func<string, bool> isKnown
  ) =>
    json.Properties()
      .Select(p => p.Name)
      .Where(key => !isKnown(key) && !IsByTypeSelector(key))
      .ToList();

  // A key ending "byType" is resolved generically by RegistryObjectType.solveByType, never a real
  // root key on its own; never flagged as unknown.
  private static bool IsByTypeSelector(string key) =>
    key.EndsWith("byType", System.StringComparison.OrdinalIgnoreCase);
}
