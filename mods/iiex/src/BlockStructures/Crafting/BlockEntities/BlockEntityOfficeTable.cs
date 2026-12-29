using ExpandedLib.Machines;
using ExpandedLib.Registries;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;

/// <summary>The bare table's block entity: the candles' state and the drawn legs, top and candles. It holds
/// nothing and has no window.</summary>
[BlockEntityRegister]
public class BlockEntityOfficeTable : BlockEntityCandleCounter {
  /// <summary>The name of the construction stage that pays the top; the table is built once it is
  /// paid.</summary>
  public const string TopStage = "top";

  protected override MachineSlotSpec[] SlotSpecs => [];

  public override string InventoryClassName => "officetable";

  /// <inheritdoc/>
  protected override string BuiltStage => TopStage;

  /// <inheritdoc/>
  protected override string[]? Compose(string[]? built) => Compose(built, Lit);

  /// <summary>The element set the bare table draws.</summary>
  /// <param name="built">The selective elements the paid stages have added; null reads as none.</param>
  /// <param name="lit">Whether the candles are lit.</param>
  /// <returns>The built elements with the candles split into body and flames.</returns>
  public static string[] Compose(string[]? built, bool lit) {
    var elements = new System.Collections.Generic.List<string>();
    foreach (string element in built ?? []) {
      if (element != "Candles/*")
        elements.Add(element);
      else
        elements.AddRange(Candles(lit));
    }
    return [.. elements];
  }

  /// <inheritdoc/>
  protected override string DrawnKey() => $"{Lit}";

  /// <inheritdoc/>
  public override void OnInteract(IPlayer byPlayer) { }
}
