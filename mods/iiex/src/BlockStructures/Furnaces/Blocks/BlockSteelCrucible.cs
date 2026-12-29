using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Registries;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.BlockStructures.Furnaces.Blocks;

/// <summary>The steel crucible: a fireclay pot that holds a charge of blister steel at 1600 C,
/// which vanilla's own clay crucible cannot.</summary>
[BlockRegister]
public partial class BlockSteelCrucible
  : BlockSmeltingContainer,
    IExBlockDefProvider {
  #region Code-first definition

  /// <summary>The burned pot's code, unqualified, for <c>emptiedBlockCode</c>; mandatory, vanilla
  /// throws on a null.</summary>
  public const string BurnedCode = "steelcrucible-burned";

  /// <summary>The burned pot as a stack reference, domain-qualified.</summary>
  private static string BurnedStack(string domain) => $"{domain}:{BurnedCode}";

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, "steelcrucible", "steelcrucible")
        .VariantGroup("type", "raw", "burned", "smelted")
        // The two vanilla chassis classes, by their bare registered names; `classByType` must be a
        // top-level key, via RootKeyByType, not AttributeByType.
        .RootKeyByType(
          "classByType",
          "*-burned",
          nameof(BlockSmeltingContainer)
        )
        // The smelted class must derive from BlockSmeltedContainer: `DoSmelt` casts without checking.
        .RootKeyByType(
          "classByType",
          "*-smelted",
          EntityRegistry.KeyFor(domain, typeof(BlockSteelCruciblePour))
        )
        .RootKeyByType("entityClassByType", "*-smelted", "SmeltedContainer")
        .Shape($"{domain}:item/steelcrucible")
        .Material(EnumBlockMaterial.Ceramic)
        // The ground-storable / unplaceable / pick-up trio vanilla's crucible carries.
        .Behavior(
          "GroundStorable",
          new
          {
            layout = "Quadrants",
            placeRemoveSound = "game:sounds/player/build",
            collisionBox = new
            {
              x1 = 0,
              y1 = 0,
              z1 = 0,
              x2 = 1,
              y2 = 0.4375,
              z2 = 1,
            },
          }
        )
        .Behavior("Unplaceable")
        .Behavior("RightClickPickup")
        // The glow a hot vessel renders with, read only by EntityShapeRenderer.
        .Attribute("tempGlowMode", 1)
        .AttributeByType("shelvableByType", "*", true)
        // Four charge slots, as vanilla's; dimensions are what a slot accepts, not a capacity.
        .AttributeByType("cookingContainerSlotsByType", "*-burned", 4)
        .AttributeByType("storageTypeByType", "*-burned", 4)
        .AttributeByType(
          "maxContentDimensionsByType",
          "*-burned",
          new
          {
            width = 0.125,
            height = 0.25,
            length = 0.125,
          }
        )
        // Declared for parity with vanilla; `maxHeatableTemp` has no reader anywhere in the open source.
        .AttributeByType("maxHeatableTempByType", "*-burned", 1600)
        // Mandatory: vanilla's AssetLocation.Create throws on a null here.
        .AttributeByType("emptiedBlockCodeByType", "*-smelted", BurnedCode)
        // The raw pot fires in a pit kiln; a clayforming recipe outputs only the `-raw` variant.
        .RootKeyByType(
          "combustiblePropsByType",
          "*-raw",
          new
          {
            meltingPoint = 600,
            meltingDuration = 45,
            smeltedRatio = 1,
            smeltingType = "fire",
            smeltedStack = new { type = "block", code = BurnedStack(domain) },
            requiresContainer = false,
          }
        )
        // Deliberately out of reach, exactly as vanilla sets it.
        .RootKeyByType(
          "combustiblePropsByType",
          "*-smelted",
          new
          {
            meltingPoint = 2400,
            meltingDuration = 45,
            smeltedRatio = 1,
            smeltingType = "bake",
            smeltedStack = new { type = "block", code = BurnedStack(domain) },
            requiresContainer = false,
          }
        )
        // No combustibleProps on the burned variant; that absence is load-bearing.
        // One pot per stack, not vanilla's four: the firing count lives on the stack.
        .MaxStackSize(1)
        .Replaceable(300)
        .Resistance(2)
        .LightAbsorption(0)
        .Sound("walk", "game:walk/stone")
        // The smelted pot is not creative-listed, as vanilla's is not.
        .CreativeCommon("*-raw", "*-burned")
        .SolidNonOpaque(),
    ];

  #endregion

  #region The firing count

  /// <summary>Smelts, then carries the pot's age across the swap.</summary>
  public override void DoSmelt(
    IWorldAccessor world,
    ISlotProvider cookingSlotsProvider,
    ItemSlot inputSlot,
    ItemSlot outputSlot
  ) {
    int firings = CrucibleFiring.Of(inputSlot?.Itemstack);
    base.DoSmelt(world, cookingSlotsProvider, inputSlot, outputSlot);
    if (outputSlot?.Itemstack != null)
      CrucibleFiring.Set(outputSlot.Itemstack, firings + 1);
  }

  #endregion
}

/// <summary>The steel crucible once it holds a heat: the pourable half of the pot, and the class
/// the pot's <c>*-smelted</c> variant names.</summary>
[BlockRegister]
public partial class BlockSteelCruciblePour : BlockSmeltedContainer {
  /// <summary>Ends the pour, and retires a pot that has given its last heat.</summary>
  public override void OnHeldInteractStop(
    float secondsUsed,
    ItemSlot slot,
    EntityAgent byEntity,
    BlockSelection blockSel,
    EntitySelection entitySel
  ) {
    int firings = CrucibleFiring.Of(slot?.Itemstack);
    base.OnHeldInteractStop(secondsUsed, slot, byEntity, blockSel, entitySel);

    if (slot?.Itemstack?.Block is not BlockSteelCrucible)
      return; // still part full; nothing was swapped

    if (!CrucibleFiring.IsSpent(firings)) {
      CrucibleFiring.Set(slot.Itemstack, firings);
      slot.MarkDirty();
      return;
    }

    // Spent: only the pot is lost.
    slot.Itemstack = null;
    slot.MarkDirty();
    if (byEntity != null)
      ExSounds.PlayAt(
        byEntity.World,
        byEntity.Pos.AsBlockPos,
        ExSounds.CeramicBreak
      );
  }
}
