using System;
using System.Text;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.Items;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkEnergy;

/// <summary>The strain a cast shaft or gear stack carries, and what the shaft of a cell gives back.</summary>
internal static class ShaftStrain {
  /// <summary>The stack attribute holding strain, above 0 and at most 1; absent on a sound part.</summary>
  public const string Key = "strain";

  private const int BitUnits = 5;

  /// <summary>The strain of <paramref name="stack"/>; 0 for a sound part or no stack.</summary>
  public static float Read(ItemStack? stack) =>
    stack?.Attributes?.GetFloat(Key) ?? 0f;

  /// <summary>Marks <paramref name="stack"/> with <paramref name="strain"/>; a sound part is left unmarked.</summary>
  /// <returns><paramref name="stack"/>.</returns>
  public static ItemStack Write(ItemStack stack, float strain) {
    if (strain > 0f)
      stack.Attributes.SetFloat(Key, strain);
    return stack;
  }

  /// <summary>Appends the strain line of <paramref name="stack"/> under <paramref name="langKey"/>; nothing for a
  /// sound part.</summary>
  public static void Append(StringBuilder dsc, ItemStack? stack, string langKey) {
    if (Read(stack) is > 0f and var strain)
      dsc.AppendLine(Lang.Get(langKey, MathF.Round(strain * 100f)));
  }

  /// <summary>What the shaft of the cell at <paramref name="pos"/> gives back: <paramref name="sound"/> carrying the
  /// cell's strain, or, from a parted cell, its metal as cast-iron bits.</summary>
  public static ItemStack[] ShaftOf(
    IWorldAccessor world,
    BlockPos pos,
    ItemStack? sound
  ) {
    var shaft =
      world.BlockAccessor.GetBlockEntity(pos) as BlockEntityCastIronShaft;
    if (shaft?.Sheared == true)
      return
        world.GetItem(new AssetLocation("iiex:metalbit-castiron")) is { } bit
        ?
        [
          new ItemStack(
            bit,
            CastBlankItemDefinitions.MainShaftUnits / BitUnits
          ),
        ]
        : [];
    return sound == null ? [] : [Write(sound, shaft?.Strain ?? 0f)];
  }
}
