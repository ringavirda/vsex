using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What a canal-family piece may be aimed at and stood against: no box of it reaches above what its shape draws.</summary>
public class CanalBoxGuards {
  private static IEnumerable<ExBlockDef> Pieces() =>
    new IEnumerable<ExBlockDef>[]
    {
      BlockMoltenCanal.Definitions("iiex"),
      BlockMoltenCanalStart.Definitions("iiex"),
      BlockMoltenCanalTap.Definitions("iiex"),
    }.SelectMany(d => d);

  // The top of the highest box a piece declares, in voxels; a piece declaring none has the full cube.
  private static float BoxTop(JObject def) {
    float top = 0f;
    bool any = false;
    foreach (string key in new[] { "selectionboxes", "collisionboxes" })
      foreach (JToken box in def[key] as JArray ?? []) {
        top = System.Math.Max(top, 16f * box.Value<float>("y2"));
        any = true;
      }
    return any ? top : 16f;
  }

  // Fails when a canal piece has a box (or the full cube it gets for declaring none) above the top of its shape: the
  // outline and the click reach over a piece that is lower.
  [Fact]
  public void No_canal_box_stands_above_the_shape_it_belongs_to() {
    var above = new List<string>();
    foreach (ExBlockDef piece in Pieces()) {
      JObject def = piece.ToJson();
      float boxTop = BoxTop(def);
      foreach (
        string shapeBase in ((JObject)def["shapebytype"]!)
          .Properties()
          .Select(p => (string)p.Value["base"]!)
          .Distinct()
      ) {
        float shapeTop = ShapeExtents
          .Bounds(MegablockFrames.ShapeFile(shapeBase))
          .Max[1];
        if (boxTop > shapeTop + 0.01f)
          above.Add($"{shapeBase}: box top {boxTop}, shape top {shapeTop}");
      }
    }

    Assert.Empty(above);
  }
}
