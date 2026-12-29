using ExpandedLib.Industry.Heat;
using Vintagestory.API.Datastructures;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The tree keys a charge column is saved under.</summary>
public class ChargeColumnTreeTests {
  // Fails when a tree key of the column is renamed.
  [Fact]
  public void A_written_tree_reads_back_by_its_keys() {
    var tree = new TreeAttribute();
    tree["segMaterials"] = new StringArrayAttribute([
      "game:coke",
      "iiex:burden",
    ]);
    tree["segUnits"] = new IntArrayAttribute([3, 9]);
    tree["segTemps"] = new FloatArrayAttribute([1180f, 640f]);
    tree["segMix"] = new FloatArrayAttribute([0f, 0f, 0f, 70f, 10f, 20f]);
    tree["segRounds"] = new IntArrayAttribute([1, 2]);
    tree["segOres"] = new StringArrayAttribute(["", "game:ore-hematite"]);

    var column = new ChargeColumn();
    column.FromTree(tree);

    Assert.Equal(
      [
        new ChargeSegment("game:coke", 3, 1180f, default, 1),
        new ChargeSegment(
          "iiex:burden",
          9,
          640f,
          new BurdenMix(70f, 10f, 20f),
          2,
          "game:ore-hematite"
        ),
      ],
      column.Segments
    );
  }
}
