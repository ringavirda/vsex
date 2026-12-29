using System;
using System.Collections.Generic;
using ExpandedLib.Industry.Forming;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Machines.Stock;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace IronIndustryExpanded.Patches.Forge;

/// <summary>How many of one forgable item lie together on the vanilla forge's floor, and where each lies. Ingots and
/// plates are left to vanilla's own pile.</summary>
public static class ForgePile {
  /// <summary>A piece's drawn size, in voxels, and the metal it carries (0 when it carries none worth checking).</summary>
  /// <param name="Length">Along the floor's x.</param>
  /// <param name="Width">Across the floor.</param>
  /// <param name="Thickness">Up.</param>
  /// <param name="Units">Metal units in one piece.</param>
  public readonly record struct Size(
    float Length,
    float Width,
    float Thickness,
    double Units = 0
  );

  /// <summary>The in-game error for a held piece unlike the one in the forge.</summary>
  public const string MixedError = "iiex-forge-pilemixed";

  /// <summary>The in-game error for a held piece the forge holds no more of.</summary>
  public const string FullError = "iiex-forge-pilefull";

  /// <summary>The pile of vanilla's ingots and plates.</summary>
  public const int VanillaPile = 4;

  // The forge's floor is 10 x 10 voxels; four ingots stand 4 high and draw 4 x 3 x 2 x 7 = 168 voxels, 400 units.
  private const float PileHeight = 4f;
  private const float PileVolume = 168f;
  private const double PileUnits = 400.0;
  private const float Tolerance = 1e-3f;

  // Drawn sizes of the forgable items that are not stock; the source shape of each is named by its row.
  private static readonly Dictionary<string, Size> Sizes = new() {
    // game:shapes/item/rod.json
    ["game:rod-iron"] = new(10f, 2f, 2f),
    // game:shapes/item/ironbloom.json
    ["game:ironbloom"] = new(7f, 5f, 5f),
    [MerchantBarHalf] = Rolled("merchantbarhalf"),
    [SquareBarHalf] = Rolled("squarebarhalf"),
    // iiex:shapes/item/puddled-ironball.json
    [PuddledBall] = new(
      WroughtBallItemDefinitions.Length,
      WroughtBallItemDefinitions.Width,
      WroughtBallItemDefinitions.Height,
      WroughtBallItemDefinitions.BallUnits
    ),
  };

  private const string MerchantBarHalf = "iiex:merchantbarhalf";
  private const string SquareBarHalf = "iiex:squarebarhalf";
  private const string PuddledBall = "iiex:puddled-ironball";

  /// <summary>How many bar halves lie in the forge: the four that make a rod pile.</summary>
  public const int HalfPile = 4;

  private static Size Rolled(string code) {
    (double length, double width, double height) = RolledItemDefinitions.Sizes[
      code
    ];
    return new Size(
      (float)length,
      (float)width,
      (float)height,
      RolledItemDefinitions.UnitsOf(code)
    );
  }

  // Items that lie in the forge one at a time.
  private static readonly string[] AlonePrefixes =
  [
    "game:workitem-",
    "iiex:shingleworkitem",
    "iiex:anvilface-",
  ];

  /// <summary>Whether <paramref name="stack"/> is one of vanilla's own piled items, an ingot or a plate.</summary>
  public static bool IsVanillaPiled(ItemStack? stack) {
    string? code = stack?.Collectible?.Code?.ToString();
    return code != null
      && (
        code.StartsWith("game:ingot-", StringComparison.Ordinal)
        || code.StartsWith("game:metalplate-", StringComparison.Ordinal)
      );
  }

  /// <summary>Whether <paramref name="stack"/> is the shingle work item, which vanilla's forge does not admit.</summary>
  public static bool IsShingle(ItemStack? stack) =>
    stack
      ?.Collectible?.Code?.ToString()
      .StartsWith("iiex:shingleworkitem", StringComparison.Ordinal) == true;

  /// <summary>The piece of stock <paramref name="stack"/> is, or the rolled feedstock's stock form at its as-shingled
  /// gauge; null for anything else.</summary>
  public static WorkPiece? PieceOf(ItemStack? stack) {
    if (stack?.Collectible?.Code is not { } code)
      return null;
    if (WorkPiece.FromStack(stack) is { } piece)
      return piece;
    string text = code.ToString();
    if (
      Sizes.ContainsKey(text)
      || StockFormRegistry.Shared.EntersAs(text) is not { } entersAs
    )
      return null;
    string form = new AssetLocation(entersAs).Path.Replace("stock-", "");
    return StockFormRegistry.Shared.TryGet(form, out StockForm? found)
      ? WorkPiece.Fresh(found!)
      : null;
  }

  /// <summary>The drawn size of a forgable item that piles by fit, or null when it is alone, vanilla's, a piece too
  /// long for the floor or not forgable at all.</summary>
  public static Size? SizeOf(ItemStack? stack) {
    string? code = stack?.Collectible?.Code?.ToString();
    if (code == null)
      return null;
    if (Sizes.TryGetValue(code, out Size size))
      return size;
    if (PieceOf(stack) is not { } piece || !HandlingLimits.ForgeFits(piece))
      return null;
    return new Size(
      piece.Length,
      piece.Width,
      piece.Thickness,
      StockItemDefinitions.UnitsOf(piece.Form.Name)
    );
  }

  /// <summary>How many of <paramref name="stack"/> the forge holds at once: 4 for an ingot or a plate, 1 for a work
  /// item and the other pieces that lie alone, the fit of a drawn size otherwise, 0 for anything the forge does not
  /// take.</summary>
  public static int For(ItemStack? stack) {
    if (stack?.Collectible?.Code is not { } code)
      return 0;
    if (IsVanillaPiled(stack))
      return VanillaPile;
    string text = code.ToString();
    foreach (string prefix in AlonePrefixes)
      if (text.StartsWith(prefix, StringComparison.Ordinal))
        return 1;
    if (SizeOf(stack) is not { } size)
      return 0;
    int fit = Fit(size.Length, size.Width, size.Thickness, size.Units);
    return text is MerchantBarHalf or SquareBarHalf
      ? Math.Min(fit, HalfPile)
      : fit;
  }

  /// <summary>Whether <paramref name="stack"/> can take a second piece beside the first, which decides how its first
  /// lies: a stack that piles lies at its pile's first cell whether one piece or several are there.</summary>
  public static bool Piles(ItemStack? stack) =>
    !IsVanillaPiled(stack) && SizeOf(stack) != null && For(stack) > 1;

  /// <summary>The in-game error saying why <paramref name="held"/> is not laid onto <paramref name="pile"/>, or null
  /// when it would be. Ingots and plates are vanilla's own pile of 4.</summary>
  public static string? WhyNot(
    IWorldAccessor world,
    ItemStack pile,
    ItemStack held
  ) {
    int cap = For(held);
    if (cap == 0)
      return null;
    if (!pile.Equals(world, held, GlobalConstants.IgnoredStackAttributes))
      return MixedError;
    return pile.StackSize >= cap ? FullError : null;
  }

  /// <summary>How many pieces of this size lie on the floor: the grid on the 10 x 10 floor times the layers under the
  /// pile height, held to the volume of four ingots, and where the piece carries metal and that cap is more than one
  /// piece from 400 units' worth, to the units.</summary>
  /// <param name="length">Voxels along the floor's x; positive.</param>
  /// <param name="width">Voxels across; positive.</param>
  /// <param name="thickness">Voxels up; positive.</param>
  /// <param name="units">Metal units in one piece, or 0 for no units check.</param>
  /// <returns>At least 1, or 0 when the piece is longer or wider than the floor.</returns>
  public static int Fit(
    float length,
    float width,
    float thickness,
    double units = 0
  ) {
    int cols = Cells(HandlingLimits.ForgeLength, length);
    int rows = Cells(HandlingLimits.ForgeWidth, width);
    if (cols < 1 || rows < 1)
      return 0;
    int layers = Math.Max(1, Cells(PileHeight, thickness));
    int cap = Math.Max(
      1,
      (int)Math.Floor(PileVolume / (length * width * thickness) + Tolerance)
    );
    if (units > 0) {
      int byUnits = (int)Math.Floor(PileUnits / units + Tolerance);
      if (Math.Abs(byUnits - cap) > 1)
        cap = byUnits;
    }
    return Math.Max(1, Math.Min(cols * rows * layers, cap));
  }

  private static int Cells(float room, float size) =>
    (int)Math.Floor(room / size + Tolerance);

  /// <summary>The gap between neighbouring pieces of a pile of <paramref name="stack"/>, along x and z. Balls touch
  /// along x, and the width two rows of them leave free goes evenly between and around the rows.</summary>
  internal static (float X, float Z) Gap(ItemStack stack, Size size) =>
    IsBall(stack)
      ? (0f, (HandlingLimits.ForgeWidth - 2f * size.Width) / 3f)
      : HandLaid.Spacing(size);

  private static bool IsBall(ItemStack stack) =>
    stack.Collectible?.Code?.ToString() == PuddledBall;

  /// <summary>Where piece <paramref name="index"/> of a pile lies, in voxels from the floor's centre: the grid is
  /// centred, its cells run along x then across, and each layer is raised by the piece's thickness.</summary>
  /// <param name="index">The piece, counted from 0.</param>
  /// <param name="size">The drawn size of the piece.</param>
  /// <returns>X and z offsets from the floor's centre and the rise above the floor.</returns>
  public static (float X, float Y, float Z) Offset(int index, Size size) {
    int cols = Math.Max(1, Cells(HandlingLimits.ForgeLength, size.Length));
    int rows = Math.Max(1, Cells(HandlingLimits.ForgeWidth, size.Width));
    int perLayer = cols * rows;
    int cell = index % perLayer;
    return (
      (cell % cols - (cols - 1) / 2f) * size.Length,
      index / perLayer * size.Thickness,
      (cell / cols - (rows - 1) / 2f) * size.Width
    );
  }

  /// <summary>Lays <paramref name="held"/>'s top piece onto <paramref name="pile"/> when the two are equal but for
  /// heat and the pile is under <see cref="For"/>, averaging the heat by count as vanilla does.</summary>
  /// <param name="world">The world, for the heat.</param>
  /// <param name="pile">The stack in the forge; grows by one.</param>
  /// <param name="held">The slot the piece comes from; loses one.</param>
  /// <returns>Whether a piece was laid.</returns>
  public static bool TryMerge(
    IWorldAccessor world,
    ItemStack pile,
    ItemSlot held
  ) {
    if (
      held.Itemstack is not { } stack
      || pile.StackSize >= For(stack)
      || !pile.Equals(world, stack, GlobalConstants.IgnoredStackAttributes)
    )
      return false;
    float mine = pile.Collectible.GetTemperature(world, pile);
    float his = stack.Collectible.GetTemperature(world, stack);
    pile.Collectible.SetTemperature(
      world,
      pile,
      (mine * pile.StackSize + his) / (pile.StackSize + 1)
    );
    pile.StackSize++;
    held.TakeOut(1);
    held.MarkDirty();
    return true;
  }
}
