using System.Collections.Generic;
using ExpandedLib.Definitions;

namespace IronIndustryExpanded.Items.Materials;

/// <summary>The crushed blister-steel chunk, a helve hammer's shed from a cold ingot and the crucible
/// furnace's charge.</summary>
public class BlisterItemDefinitions : IExItemDefProvider {
  private const string BlisterSteel = "game:block/metal/ingot/blistersteel";

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      ExItemDef
        .Create(domain, "blisterchunk", "workitems/blisterchunk")
        // metalchunk.json binds its surfaces to the "#iron" texture code.
        .Shape("iiex:item/metalchunk")
        .Texture("iron", BlisterSteel)
        .MaxStackSize(64)
        .MaterialDensity(7720)
        // Vanilla's own melting point for the ingot this came off.
        .CombustibleProps(new { meltingPoint = 1602 })
        .Attribute("materialUnits", BlisterBreaking.ChunkUnits)
        .CreativeCommon("*"),
    ];
}
