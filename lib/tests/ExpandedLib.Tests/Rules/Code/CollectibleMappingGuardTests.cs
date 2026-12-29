using System.Collections.Generic;
using ExpandedLib.Testing;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The library's block entities under <see cref="CollectibleMappings"/>.</summary>
[GuardOf(
  typeof(CollectibleMappings),
  nameof(CollectibleMappings.UnmappedStacks)
)]
public class CollectibleMappingGuardTests {
  [Fact]
  public void A_block_entity_that_stores_a_stack_maps_its_collectibles() {
    IReadOnlyList<(string, string)> files = Premise.NotEmpty(
      CollectibleMappings.Sources(LibTree.Mods),
      "mod source files"
    );

    Assert.Empty(CollectibleMappings.UnmappedStacks(files));
  }

  // Fails when a stack saver without both mapping overrides, or a file that fixes more stacks than it hands on,
  // passes; or when one that maps, a block, or a MoltenCharge read is named.
  [Fact]
  [PlantedDefect(
    typeof(CollectibleMappings),
    nameof(CollectibleMappings.UnmappedStacks)
  )]
  public void A_block_entity_storing_a_stack_without_mappings_is_named() {
    const string be = "class BlockEntityKiln : BlockEntity {\n";
    const string write = "  void S() => t.SetItemstack(\"k\", s);\n";
    const string store =
      "  public override void OnStoreCollectibleMappings() { }\n";
    const string load =
      "  public override void OnLoadCollectibleMappings() { }\n";
    Assert.Equal(
      [
        "slot.cs",
        "molten.cs",
        "charge.cs",
        "hold.cs",
        "attribute.cs",
        "behavior.cs",
        "derived.cs",
        "owner.cs",
        "field.cs",
        "storeonly.cs",
        "loadonly.cs",
        "unhanded.cs",
      ],
      CollectibleMappings.UnmappedStacks([
        ("slot.cs", be + write + "}"),
        ("molten.cs", be + "  void S() => MoltenContents.Write(t, c);\n}"),
        ("charge.cs", be + "  MoltenCharge c;\n  void S() => c.ToTree(t);\n}"),
        (
          "hold.cs",
          be
            + "  void S() => h.Save(t, MoltenHoldKeys.OfStack(\"s\", \"a\"));\n}"
        ),
        (
          "attribute.cs",
          be + "  void S() => t[\"k\"] = new ItemstackAttribute(s);\n}"
        ),
        (
          "behavior.cs",
          "class BEBehaviorRack(BlockEntity be) : ExBlockEntityBehavior(be) {\n"
            + write
            + "}"
        ),
        ("derived.cs", "class Kiln : ExBlockEntity {\n" + write + "}"),
        (
          "pad.cs",
          "class Pad {\n  public void Save(ITreeAttribute t) => t.SetItemstack(\"k\", s);\n}"
        ),
        ("owner.cs", be + "  object P() => new Pad(w);\n}"),
        ("field.cs", be + "  private Pad? _pad;\n}"),
        ("storeonly.cs", be + write + store + "}"),
        ("loadonly.cs", be + write + load + "}"),
        ("mapped.cs", be + write + store + load + "}"),
        ("block.cs", "class Kiln : Block {\n" + write + "}"),
        ("read.cs", be + "  MoltenCharge c;\n}"),
        (
          "unhanded.cs",
          "class Pad {\n  void L() { a.FixMapping(); b?.FixMapping(); a.Collectible.OnLoadCollectibleMappings(); }\n}"
        ),
        (
          "handed.cs",
          "class Pad {\n  void L() { a?.FixMapping(); a?.Collectible?.OnLoadCollectibleMappings(); }\n}"
        ),
      ])
    );
  }
}
