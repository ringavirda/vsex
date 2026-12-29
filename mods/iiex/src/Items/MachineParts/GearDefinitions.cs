using System.Collections.Generic;
using ExpandedLib.Definitions;

namespace IronIndustryExpanded.Items.MachineParts;

/// <summary>Itemtype definition for iiex's large gear, carried by a stand-alone provider since
/// it uses the vanilla <c>Item</c> class.</summary>
public class GearDefinitions : IExItemDefProvider {
  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [LargeGear(domain)];

  // The iron metal variant, iron density, and the shared creative tabs.
  private static ExItemDef Common(ExItemDef def) =>
    def.VariantGroup("metal", "iron")
      .MaterialDensity(7870)
      .CreativeTab("general", "*")
      .CreativeTab("items", "*")
      .CreativeTab("iiex", "*");

  private static ExItemDef LargeGear(string domain) =>
    Common(ExItemDef.Create(domain, "largegear", "machined/largegear"))
      // Mounted upright by its own rotateX; the gui/hand/ground transforms below are the flat gear's.
      .Shape("game:block/metal/mechanics/gear24")
      .Texture("metal", "game:block/metal/ingot/{metal}")
      .MaxStackSize(16)
      .GuiTransform(
        new {
          translation = new {
            x = 0,
            y = 0,
            z = 0,
          },
          rotation = new {
            x = 145,
            y = 13,
            z = 0,
          },
          origin = new {
            x = 0.47,
            y = 0.2,
            z = 0.5,
          },
          scale = 2.5,
        }
      )
      .TpHandTransform(
        new {
          translation = new {
            x = -0.4,
            y = 0.2,
            z = -0.39,
          },
          rotation = new {
            x = 4,
            y = 103,
            z = 73,
          },
          origin = new {
            x = 0.5,
            y = 0.0625,
            z = 0.5,
          },
          scale = 1,
        }
      )
      .GroundTransform(
        new {
          translation = new {
            x = 0,
            y = 0,
            z = 0,
          },
          rotation = new {
            x = 0,
            y = 0,
            z = 0,
          },
          origin = new {
            x = 0.39,
            y = 0,
            z = 0.47,
          },
          scale = 5,
        }
      );
}
