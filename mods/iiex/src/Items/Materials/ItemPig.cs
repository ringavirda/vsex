using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Registries;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Items.Materials;

/// <summary>
/// The pig-iron family: a cast <c>iiex:pig</c> is brittle scrap, shatterable under a helve hammer but
/// not smithable into tools. Also defines the plain <c>iiex:metalchunk-pigiron</c>.
/// </summary>
[ItemRegister]
public partial class ItemPig : Item, IAnvilWorkable, IExItemDefProvider {
  /// <summary>Material units a full pig represents (75 u = 15 x 2 x 1 = 30 vx^3 at 2.5 u/vx^3).</summary>
  public const int PigUnits = 75;

  /// <summary>The item code. <c>new</c>d against <see cref="RegistryObject.Code"/> deliberately: a
  /// same-named constant, unrelated to that instance property.</summary>
  public new const string Code = "pig";
  public const int ChunkUnits = 25;

  /// <summary>The item code of the plain chunk a pig is broken into.</summary>
  public const string ChunkCode = "metalchunk-pigiron";
  public const int BitUnits = 5;

  private const string TarnishedIron = "game:block/metal/tarnished/iron";

  #region Definitions

  // One provider for the family: the pig carries the IAnvilWorkable class; the chunk is a plain item.
  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [Pig(domain), PigChunk(domain)];

  private static ExItemDef Pig(string domain) =>
    ExItemDef
      .Create(domain, Code, "ore/pig")
      .Class<ItemPig>()
      .Shape("iiex:pig")
      // pig.json binds its single surface to the "#iron" texture code.
      .Texture("iron", TarnishedIron)
      .MaxStackSize(16)
      .StorageFlags(257)
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", PigUnits)
      // Brittle scrap: shatterable at any temperature, never anvil-formed into tools.
      .Attribute("workableTemperature", 0)
      .CreativeCommon("*");

  private static ExItemDef PigChunk(string domain) =>
    ExItemDef
      .Create(domain, ChunkCode, "ore/pigchunk")
      .Shape("iiex:item/pigchunk")
      .Texture("iron", TarnishedIron)
      .MaxStackSize(64)
      .StorageFlags(257)
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", ChunkUnits)
      .CreativeCommon("*");

  #endregion

  #region IAnvilWorkable

  public int GetRequiredAnvilTier(ItemStack stack) => 0;

  public List<SmithingRecipe> GetMatchingRecipes(ItemStack stack) =>
    api.GetSmithingRecipes()
      ?.Where(r => r.Ingredient?.SatisfiesAsIngredient(stack, true) == true)
      .ToList()
    ?? [];

  // Pig iron shatters cold; workable regardless of temperature.
  public bool CanWork(ItemStack stack) => true;

  public ItemStack? TryPlaceOn(ItemStack stack, BlockEntityAnvil beAnvil) {
    // One pig at a time: never merge into or top up another work item.
    if (beAnvil.WorkItemStack != null)
      return null;

    Item? workItem = api.World.GetItem(
      new AssetLocation(PigBreaking.WorkItemCode)
    );
    if (workItem == null)
      return null;

    var stackToPlace = new ItemStack(workItem, 1);
    stackToPlace.Collectible.SetTemperature(
      api.World,
      stackToPlace,
      stack.Collectible.GetTemperature(api.World, stack)
    );
    // Tagged: the helve patch shatters this work item, and only it, into chunks and bits.
    stackToPlace.Attributes.SetBool(PigBreaking.MarkerKey, value: true);

    CreatePigVoxels(ref beAnvil.Voxels);
    return stackToPlace;
  }

  public ItemStack GetBaseMaterial(ItemStack stack) => stack;

  // FullyWorkable makes the helve hammer away every metal voxel outside the recipe shape.
  public EnumHelveWorkableMode GetHelveWorkableMode(
    ItemStack stack,
    BlockEntityAnvil beAnvil
  ) => EnumHelveWorkableMode.FullyWorkable;

  public int VoxelCountForHandbook(ItemStack stack) => PigBreaking.PigVoxels;

  // A solid 15x2x1 = 30-voxel bar (the pig's 75 u at 2.5 u/vx^3), placed at x 0..14, z 7..8 to cover the
  // smithing/pig recipe shape; the helve sheds the other 20 voxels.
  internal static void CreatePigVoxels(ref byte[,,] voxels) {
    voxels = new byte[16, 6, 16];
    for (int x = 0; x < 15; x++)
      for (int z = 0; z < 2; z++)
        voxels[x, 0, 7 + z] = 1; // EnumVoxelMaterial.Metal
  }

  #endregion
}
