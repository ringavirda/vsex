using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Registries;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Items.Stock;

/// <summary>
/// Makes a rod anvil-workable as vanilla's ingot is: hot on an anvil it lies along it as 2 x 2 x 10 voxels,
/// becomes its metal's work item, adds its voxels to work already on the anvil, and answers every smithing recipe of
/// its metal's ingot except the rod's own.
/// </summary>
[CollectibleBehaviorRegister]
public class CollectibleBehaviorAnvilRod(CollectibleObject collObj)
  : CollectibleBehavior(collObj),
    IAnvilWorkable {
  /// <summary>Voxels along the anvil.</summary>
  public const int Length = 10;

  /// <summary>Voxels across the anvil and up from its face.</summary>
  public const int Width = 2;

  /// <summary>Metal voxels one rod lays down.</summary>
  public const int Voxels = Length * Width * Width;

  /// <summary>The in-game error a rod under working heat raises.</summary>
  public const string ColdCode = "toocold";

  private const int FirstX = 3;
  private const int FirstZ = 7;
  private const int Layers = 6;

  private ICoreAPI? _api;

  private string Metal => collObj.Variant["metal"];

  public override void OnLoaded(ICoreAPI api) {
    base.OnLoaded(api);
    _api = api;
  }

  public int GetRequiredAnvilTier(ItemStack stack) {
    int tier = 0;
    if (
      _api!
        .ModLoader.GetModSystem<SurvivalCoreSystem>()
        .metalsByCode.TryGetValue(Metal, out MetalPropertyVariant? metal)
    )
      tier = metal.Tier - 1;
    if (stack.Collectible.Attributes?["requiresAnvilTier"].Exists == true)
      tier = stack.Collectible.Attributes["requiresAnvilTier"].AsInt(tier);
    return tier;
  }

  public List<SmithingRecipe> GetMatchingRecipes(ItemStack stack) {
    var ingot = new ItemStack(
      _api!.World.GetItem(new AssetLocation($"game:ingot-{Metal}"))
    );
    return
    [
      .. _api.GetSmithingRecipes()
        .Where(r => r.Ingredient.SatisfiesAsIngredient(ingot))
        .Where(r =>
          r.Output.ResolvedItemstack.Collectible.Code != stack.Collectible.Code
        )
        .OrderBy(r => r.Output.ResolvedItemstack.Collectible.Code),
    ];
  }

  public bool CanWork(ItemStack stack) {
    float temperature = stack.Collectible.GetTemperature(_api!.World, stack);
    float melting = stack.Collectible.GetMeltingPoint(
      _api.World,
      null,
      new DummySlot(stack)
    );
    return stack.Collectible.Attributes?["workableTemperature"].Exists == true
      ? stack.Collectible.Attributes["workableTemperature"].AsFloat(melting / 2)
        <= temperature
      : temperature >= melting / 2;
  }

  public ItemStack? TryPlaceOn(ItemStack stack, BlockEntityAnvil beAnvil) {
    if (!CanWork(stack)) {
      (beAnvil.Api as ICoreClientAPI)?.TriggerIngameError(
        collObj,
        ColdCode,
        Lang.Get("Too cold to work")
      );
      return null;
    }
    Item? item = _api!.World.GetItem(
      new AssetLocation($"game:workitem-{Metal}")
    );
    if (item == null)
      return null;

    var work = new ItemStack(item);
    work.Collectible.SetTemperature(
      _api.World,
      work,
      stack.Collectible.GetTemperature(_api.World, stack)
    );

    if (beAnvil.WorkItemStack == null)
      CreateVoxels(ref beAnvil.Voxels);
    else {
      if (beAnvil.WorkItemStack.Collectible.Variant["metal"] != Metal) {
        (beAnvil.Api as ICoreClientAPI)?.TriggerIngameError(
          collObj,
          "notequal",
          Lang.Get("Must be the same metal to add voxels")
        );
        return null;
      }
      if (AddVoxels(ref beAnvil.Voxels) == 0) {
        (beAnvil.Api as ICoreClientAPI)?.TriggerIngameError(
          collObj,
          "requireshammering",
          Lang.Get("Try hammering down before adding additional voxels")
        );
        return null;
      }
    }
    return work;
  }

  public ItemStack GetBaseMaterial(ItemStack stack) => stack;

  public EnumHelveWorkableMode GetHelveWorkableMode(
    ItemStack stack,
    BlockEntityAnvil beAnvil
  ) => EnumHelveWorkableMode.NotWorkable;

  public int VoxelCountForHandbook(ItemStack stack) => Voxels;

  /// <summary>Replaces <paramref name="voxels"/> with a fresh anvil holding one rod: x 3 to 12, z 7 and 8, the two
  /// layers on the anvil face.</summary>
  public static void CreateVoxels(ref byte[,,] voxels) {
    voxels = new byte[16, Layers, 16];
    for (int x = 0; x < Length; x++)
      for (int y = 0; y < Width; y++)
        for (int z = 0; z < Width; z++)
          voxels[FirstX + x, y, FirstZ + z] = (byte)EnumVoxelMaterial.Metal;
  }

  /// <summary>Lays a rod's columns on work already on the anvil, each column taking up to two voxels in the lowest free
  /// cells.</summary>
  /// <param name="voxels">The anvil's voxels, 16 x 6 x 16.</param>
  /// <returns>The voxels added; 0 when every column is full.</returns>
  public static int AddVoxels(ref byte[,,] voxels) {
    int added = 0;
    for (int x = 0; x < Length; x++)
      for (int z = 0; z < Width; z++) {
        int column = 0;
        for (int y = 0; y < Layers && column < Width; y++)
          if (voxels[FirstX + x, y, FirstZ + z] == (byte)EnumVoxelMaterial.Empty) {
            voxels[FirstX + x, y, FirstZ + z] = (byte)EnumVoxelMaterial.Metal;
            column++;
            added++;
          }
      }
    return added;
  }
}

/// <summary>Attaches <see cref="CollectibleBehaviorAnvilRod"/> to the rods that are worked on an anvil.</summary>
public static class AnvilRods {
  /// <summary>The codes of the collectibles <see cref="Attach"/> makes anvil-workable.</summary>
  public static readonly string[] Codes = ["game:rod-iron"];

  /// <summary>Attaches the behaviour to each of <see cref="Codes"/> that is not anvil-workable already, so a mod that
  /// makes the rod workable keeps its own. Run once the items are
  /// registered, from <c>AssetsFinalize</c>, on both sides.</summary>
  /// <returns>How many collectibles gained the behaviour.</returns>
  public static int Attach(ICoreAPI api) {
    int attached = 0;
    foreach (string code in Codes) {
      Item? item = api.World.GetItem(new AssetLocation(code));
      if (item == null)
        continue;
      if (item.GetCollectibleInterface<IAnvilWorkable>() is { } other) {
        api.Logger.Notification(
          "[iiex] {0} is anvil-workable already ({1}); its rod smithing is left to that.",
          code,
          other.GetType().FullName
        );
        continue;
      }
      var behavior = new CollectibleBehaviorAnvilRod(item);
      behavior.Initialize(new JsonObject(new JObject()));
      behavior.OnLoaded(api);
      item.CollectibleBehaviors = [.. item.CollectibleBehaviors, behavior];
      attached++;
    }
    return attached;
  }
}
