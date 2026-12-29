using System.Linq;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Tests;

/// <summary>An iron crowbar registered in a test world, for the tests of the holders a crowbar breaks metal out of.</summary>
internal static class CrowbarTool {
  public const int Durability = 100;

  public static ItemStack In(TestWorld world) {
    Item item = world.RegisterItem("game:crowbar-iron");
    item.Tool = EnumTool.Crowbar;
    item.Durability = Durability;
    return new ItemStack(item);
  }

  public static int Remaining(ItemStack crowbar) =>
    crowbar.Collectible.GetRemainingDurability(crowbar);

  /// <summary>How many times the player was sent the crowbar's liquid-metal refusal.</summary>
  public static int Refusals(TestPlayer player) =>
    player
      .ServerPlayer!.ReceivedCalls()
      .Count(c =>
        c.GetMethodInfo().Name == "SendIngameError"
        && Equals(c.GetArguments()[0], MoltenBar.LiquidError)
      );
}
